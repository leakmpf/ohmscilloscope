using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// UDP service to receive frame data from the oscilloscope via UDP packets.
/// Uses FrameAssembler to reconstruct complete frames from UDP packets and
/// converts them to displayable ReceivedFrame objects.
/// </summary>
public class OscilloscopeUdpService : IDisposable
{
    private UdpReceiver? _udpReceiver;
    private FrameAssembler? _frameAssembler;
    private CancellationTokenSource? _cancellationTokenSource;
    private DateTime _lastFrameTime = DateTime.MinValue;

    /// <summary>
    /// Event raised when a complete frame is successfully received and deserialized.
    /// </summary>
    public event Action<ReceivedFrame>? FrameReceived;

    /// <summary>
    /// Event raised when a connection error occurs.
    /// </summary>
    public event Action<string>? ConnectionError;

    /// <summary>
    /// Event raised when the data live status changes.
    /// </summary>
    public event Action<bool>? DataLiveStatusChanged;

    /// <summary>
    /// Gets whether data is currently being received.
    /// Data is considered live if a frame arrived within the last 500ms.
    /// </summary>
    public bool IsDataLive => (DateTime.UtcNow - _lastFrameTime).TotalMilliseconds < 500;

    /// <summary>
    /// Starts listening for UDP packets on the specified port and assembles them into frames.
    /// </summary>
    public void Start(int port)
    {
        try
        {
            _cancellationTokenSource = new CancellationTokenSource();

            _frameAssembler = new FrameAssembler();
            _frameAssembler.FrameReady += HandleFrameReady;

            _udpReceiver = new UdpReceiver(port);
            _udpReceiver.PacketReceived += _frameAssembler.ProcessPacket;
            _udpReceiver.Start();

            // Start timeout check loop on a background thread (matches ReceiveLoop's thread)
            _ = Task.Run(() => CheckTimeoutLoop(_cancellationTokenSource.Token));

            // Start data live status monitor
            _ = MonitorDataLiveStatus(_cancellationTokenSource.Token);
        }
        catch (Exception exception)
        {
            _ = ErrorLogger.LogErrorAsync($"Failed to start UDP listener on port {port}", exception);
            ConnectionError?.Invoke($"Failed to start UDP listener on port {port}: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Handles a complete assembled frame and converts it to ReceivedFrame format.
    /// </summary>
    private void HandleFrameReady(ReceiveFrame frame)
    {
        try
        {
            _lastFrameTime = DateTime.UtcNow;

            // Convert ReceiveFrame (binary format) to ReceivedFrame (display format)
            var displayFrame = new ReceivedFrame
            {
                Rate = SampleRateHz,
                Samples = new[] { ConvertToFloat(frame.Channel0), ConvertToFloat(frame.Channel1) }
            };

            // Save frame to JSON for debugging
            string json = JsonSerializer.Serialize(displayFrame);
            _ = ReceivedFrame.SaveFrame(json);

            // Raise event on main thread
            MainThread.BeginInvokeOnMainThread(() => FrameReceived?.Invoke(displayFrame));
        }
        catch (Exception exception)
        {
            _ = ErrorLogger.LogErrorAsync("Failed to process frame", exception);
            ConnectionError?.Invoke($"Failed to process frame: {exception.Message}");
        }
    }

    /// <summary>
    /// Converts 14-bit offset-binary ADC samples to normalised float values.
    /// Input range 0–16383 maps to output −1.0 … +1.0,
    /// where 0.0 = 0 V (ADC mid-scale, code 8192).
    /// </summary>
    private static float[] ConvertToFloat(short[] samples)
    {
        return samples.Select(s => (s - AdcMidCode) / AdcHalfRange).ToArray();
    }

    /// <summary>
    /// Periodically checks for frame timeouts in the assembler.
    /// </summary>
    private async Task CheckTimeoutLoop(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(10, cancellationToken);
                _frameAssembler?.CheckTimeout();
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping
        }
    }

    /// <summary>
    /// Monitors the data live status and raises events when it changes.
    /// </summary>
    private async Task MonitorDataLiveStatus(CancellationToken cancellationToken)
    {
        bool lastStatus = false;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(100, cancellationToken);

                bool currentStatus = IsDataLive;
                if (currentStatus != lastStatus)
                {
                    lastStatus = currentStatus;
                    MainThread.BeginInvokeOnMainThread(() => DataLiveStatusChanged?.Invoke(currentStatus));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping
        }
    }

    public const int SampleRateHz = 333_333;

    // ADS7853: 14-bit offset-binary output, 2.5 V internal reference.
    // Code 0 = −VREF, code 8192 = 0 V (mid-scale), code 16383 = +VREF.
    private const float AdcMidCode   = 8192f;   // 2^13 — offset-binary midpoint (0 V)
    private const float AdcHalfRange = 8192f;   // half of 14-bit full-scale

    private const string EspIp = "192.168.4.1";
    private const int ConfigPort = 12346;
    private const uint ConfigMagic = 0xCF000001;

    /// <summary>
    /// Magic the ESP sends in its ACK packet after finishing reconfiguration.
    /// ESP firmware must: reset frame_id to 0, then send 4 bytes (0x020000CF
    /// in memory, i.e. little-endian 0xCF000002) back to sender_ip:12346.
    /// </summary>
    public const uint AckMagic = 0xCF000002;
    private const int AckTimeoutMs = 3000;

    /// <summary>
    /// Sends a 9-byte config packet to the ESP, then listens on the same port (12346)
    /// for an ACK reply.  When the ACK arrives the frame assembler is reset so the
    /// new frame sequence (ESP resets frame_id to 0) is accepted immediately.
    /// If no ACK arrives within <see cref="AckTimeoutMs"/> ms (firmware not yet
    /// updated) the method returns false but the config was still sent.
    ///
    /// Config packet layout (little-endian, packed):
    ///   magic(4) + poti1(2) + poti2(2) + mux_flags(1) = 9 bytes
    /// </summary>
    public async Task<bool> SendConfigAndWaitAckAsync(ushort poti1, ushort poti2, CouplingMode ch1Coupling, CouplingMode ch2Coupling)
    {
        try
        {
            byte[] packet = new byte[9];
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(0, 4), ConfigMagic);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(4, 2), poti1);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(6, 2), poti2);
            // CouplingMode values match firmware mux_mode_t directly (DC=0, DC_50=1, AC=2, AC_50=3).
            // bits[1:0] = CH1, bits[3:2] = CH2.
            packet[8] = (byte)((byte)ch1Coupling | ((byte)ch2Coupling << 2));

            // Bind to ConfigPort so our source port is 12346.
            // The ESP sees sender = our_ip:12346 and can reply to that same port.
            using var udp = new UdpClient(ConfigPort);
            await udp.SendAsync(packet, packet.Length, EspIp, ConfigPort);

            // Wait for the ACK packet that signals the ESP has finished and
            // reset its frame counter to 0.
            using var cts = new CancellationTokenSource(AckTimeoutMs);
            while (true)
            {
                UdpReceiveResult result;
                try
                {
                    result = await udp.ReceiveAsync(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    // No ACK within timeout — firmware may not support it yet.
                    break;
                }

                if (result.Buffer.Length >= 4 &&
                    BinaryPrimitives.ReadUInt32LittleEndian(result.Buffer.AsSpan(0, 4)) == AckMagic)
                {
                    // Reset the assembler: the ESP has restarted its frame_id at 0
                    // so the very next data frame is accepted without waiting for
                    // the 1-second CheckTimeout to resync.
                    _frameAssembler?.Reset();
                    return true;
                }
                // Not our ACK (stray packet) — keep waiting until timeout.
            }
        }
        catch (Exception ex)
        {
            await ErrorLogger.LogErrorAsync("RECONFIG failed", ex);
        }

        return false;
    }

    /// <summary>
    /// Stops listening for UDP packets and cleans up resources.
    /// </summary>
    public void Stop()
    {
        _cancellationTokenSource?.Cancel();
        _udpReceiver?.Stop();
    }

    public void Dispose()
    {
        _cancellationTokenSource?.Dispose();
        _udpReceiver?.Dispose();
    }
}
