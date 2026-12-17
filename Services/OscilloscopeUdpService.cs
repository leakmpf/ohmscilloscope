using System.Buffers.Binary;
using System.Net.Sockets;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>Receive counters since start, for the diagnostics line in the UI.</summary>
/// <param name="PacketsPerSecond">Valid packets in the last second (~1100 at 400 kSPS).</param>
/// <param name="Lost">Frame ids that never reached the app (WiFi or socket buffer).</param>
/// <param name="QueueDrops">Packets received but dropped because processing was too slow.</param>
/// <param name="Late">Late or duplicate packets.</param>
/// <param name="Invalid">Packets with a wrong magic or length.</param>
/// <param name="SocketErrors">Errors reported by the socket.</param>
public readonly record struct UdpStreamStats(
    int PacketsPerSecond, long Lost, long QueueDrops, long Late, long Invalid, long SocketErrors);

/// <summary>
/// UDP service to receive frame data from the oscilloscope via UDP packets.
/// FrameAssembler validates the packets and checks their order; this service converts
/// the samples and hands them on. All of this runs on the UdpReceiver process task,
/// never on the main thread.
/// </summary>
public class OscilloscopeUdpService : IDisposable
{
    /// <summary>
    /// ADC sample rate per channel. Must match SAMPLE_RATE in the ESP firmware
    /// (adc_com_interface.h): 16 MHz BCLK / 40 BCLK per TDM frame = 400 kHz.
    /// </summary>
    public const int SampleRateHz = 400_000;

    /// <summary>
    /// Magic of the ESP's ACK. The ACK is 5 bytes: magic(4) + status(1, see <see cref="ConfigStatus"/>).
    /// Older firmware sends only the 4-byte magic, which counts as <see cref="ConfigStatus.Ok"/>.
    /// </summary>
    public const uint AckMagic = 0xCF000002;

    // ADS7853: 14-bit offset-binary output, 2.5 V internal reference.
    // Code 0 = −VREF, code 8192 = 0 V (mid-scale), code 16383 = +VREF.
    private const float AdcMidCode   = 8192f;   // 2^13 — offset-binary midpoint (0 V)
    private const float AdcHalfRange = 8192f;   // half of 14-bit full-scale

    /// <summary>Port the ESP streams its sample frames to.</summary>
    public const int DataPort = 12345;

    private const string EspIp        = "192.168.4.1";
    private const int    ConfigPort   = 12346;
    private const uint   ConfigMagic  = 0xCF000001;
    private const int    AckTimeoutMs = 3000;

    private const int DataLiveTimeoutMs      = 500;    // no frame for this long = not live
    private const int MonitorIntervalMs      = 100;
    private const int StatsIntervalMs        = 1000;
    private const int MaxLoggedProcessErrors = 10;

    private readonly SemaphoreSlim _configLock = new(1, 1);

    // Reused for every frame; only touched on the process task.
    private readonly ReceivedFrame _frame = new() { Rate = SampleRateHz, Samples = [new float[512], new float[512]] };

    // Gain correction per channel (see GainCalibration). Written by the main thread,
    // read once per frame on the process task.
    private readonly float[] _gainCorrection = [1f, 1f];

    private UdpReceiver? _udpReceiver;
    private FrameAssembler? _frameAssembler;
    private CancellationTokenSource? _cancellationTokenSource;
    private bool _disposed;

    private long _lastFrameTick;    // Environment.TickCount64 of the last valid frame, 0 = none yet
    private long _frameCount;
    private int  _processErrors;    // process task only

    /// <summary>
    /// Raised on the UdpReceiver process task (a single thread) for every valid packet.
    /// The frame and its buffers are reused: use them only during the call.
    /// <see cref="ReceivedFrame.Discontinuity"/> is set when samples before the frame are missing.
    /// </summary>
    public event Action<ReceivedFrame>? FrameReceived;

    /// <summary>
    /// Raised on the process task when a received frame could not be processed.
    /// The error has been logged already.
    /// </summary>
    public event Action<string>? ConnectionError;

    /// <summary>
    /// Event raised on the main thread when the data live status changes.
    /// </summary>
    public event Action<bool>? DataLiveStatusChanged;

    /// <summary>Raised on the main thread once per second.</summary>
    public event Action<UdpStreamStats>? StatsUpdated;

    /// <summary>
    /// Gets whether data is currently being received.
    /// Data is considered live if a frame arrived within the last 500 ms.
    /// </summary>
    public bool IsDataLive
    {
        get
        {
            long last = Volatile.Read(ref _lastFrameTick);
            return last != 0 && Environment.TickCount64 - last < DataLiveTimeoutMs;
        }
    }

    /// <summary>
    /// Starts listening for UDP packets on <see cref="DataPort"/>.
    /// Throws <see cref="SocketException"/> when the port cannot be bound.
    /// </summary>
    public void Start()
    {
        _cancellationTokenSource = new CancellationTokenSource();

        _frameAssembler = new FrameAssembler();
        _frameAssembler.FrameReady += HandleFrameReady;

        _udpReceiver = new UdpReceiver(DataPort);
        _udpReceiver.PacketReceived += _frameAssembler.ProcessPacket;
        _udpReceiver.Start();

        // Start data live status monitor, off the main thread so a busy UI cannot delay it
        var token = _cancellationTokenSource.Token;
        _ = Task.Run(() => MonitorDataLiveStatus(token));
    }

    /// <summary>
    /// Sets the gain correction factor of one channel. Any thread; applies from the next frame on.
    /// The factor is applied while normalising, so trigger, display and measurements all see
    /// the corrected samples.
    /// </summary>
    public void SetGainCorrection(int channelIndex, float factor) =>
        Volatile.Write(ref _gainCorrection[channelIndex], factor);

    /// <summary>
    /// Stops listening for UDP packets.
    /// </summary>
    public void Stop()
    {
        _cancellationTokenSource?.Cancel();
        _udpReceiver?.Stop();
    }

    /// <summary>
    /// Sends a 9-byte config packet to the ESP and waits for its ACK.
    ///
    /// Config packet layout (little-endian, packed):
    ///   magic(4) + range1(2) + range2(2) + mux_flags(1) = 9 bytes
    ///   range1/range2: input range of each channel in volts; the firmware maps it to its gain setting.
    /// </summary>
    public async Task<ConfigStatus> SendConfigAndWaitAckAsync(ushort ch1RangeVolts, ushort ch2RangeVolts, CouplingMode ch1Coupling, CouplingMode ch2Coupling)
    {
        if (!await _configLock.WaitAsync(0))
            return ConfigStatus.AlreadyRunning;

        try
        {
            byte[] packet = new byte[9];
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(0, 4), ConfigMagic);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(4, 2), ch1RangeVolts);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(6, 2), ch2RangeVolts);
            // CouplingMode matches the firmware's mux_mode_t (DC = 0, AC = 2).
            // bits[1:0] = CH1, bits[3:2] = CH2.
            packet[8] = (byte)((byte)ch1Coupling | ((byte)ch2Coupling << 2));

            // Ephemeral source port: no bind conflicts; the ESP replies to the port we sent from.
            using var udp = new UdpClient(0);
            await udp.SendAsync(packet, packet.Length, EspIp, ConfigPort);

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
                    return ConfigStatus.NoAck;
                }

                if (result.Buffer.Length >= 4 &&
                    BinaryPrimitives.ReadUInt32LittleEndian(result.Buffer.AsSpan(0, 4)) == AckMagic)
                {
                    var status = result.Buffer.Length >= 5
                        ? (ConfigStatus)result.Buffer[4]
                        : ConfigStatus.Ok;

                    // Harmless with the current firmware (frame ids keep counting);
                    // needed with old firmware that resets frame_id to 0 on RECONFIG.
                    if (status == ConfigStatus.Ok)
                        _frameAssembler?.Reset();

                    return status;
                }
                // Not our ACK (stray packet): keep waiting until the timeout.
            }
        }
        catch (Exception ex)
        {
            await ErrorLogger.LogErrorAsync("RECONFIG failed", ex);
            return ConfigStatus.SendFailed;
        }
        finally
        {
            _configLock.Release();
        }
    }

    /// <summary>Stops listening and releases the socket.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        Stop();
        _cancellationTokenSource?.Dispose();
        _udpReceiver?.Dispose();
        _configLock.Dispose();
    }

    // -------------------------------------------------------------------------
    // Conversion: raw ADC codes -> normalised floats, in reused buffers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Runs on the UdpReceiver process task (a single thread), so the reused frame
    /// needs no locking.
    /// </summary>
    private void HandleFrameReady(RawFrame frame)
    {
        Volatile.Write(ref _lastFrameTick, Environment.TickCount64);
        Interlocked.Increment(ref _frameCount);

        int n = frame.Channel0.Length;
        if (_frame.Samples[0].Length < n)
            _frame.Samples = [new float[n], new float[n]];

        Normalise(frame.Channel0, _frame.Samples[0], Volatile.Read(ref _gainCorrection[0]));
        Normalise(frame.Channel1, _frame.Samples[1], Volatile.Read(ref _gainCorrection[1]));
        _frame.Count         = n;
        _frame.Discontinuity = frame.Discontinuity;

        try
        {
            FrameReceived?.Invoke(_frame);
        }
        catch (Exception exception)
        {
            // Must not escape: it would end the process task and stop the stream for good.
            if (++_processErrors <= MaxLoggedProcessErrors)
            {
                _ = ErrorLogger.LogErrorAsync("Failed to process frame", exception);
                ConnectionError?.Invoke($"Failed to process frame: {exception.Message}");
            }
        }
    }

    /// <summary>Converts ADC codes to ±1.0 = ±VRef and applies the channel's gain correction.</summary>
    private static void Normalise(short[] codes, float[] target, float gainCorrection)
    {
        float scale = gainCorrection / AdcHalfRange;
        for (int i = 0; i < codes.Length; i++)
            target[i] = (codes[i] - AdcMidCode) * scale;
    }

    // -------------------------------------------------------------------------
    // Live status and statistics
    // -------------------------------------------------------------------------

    /// <summary>
    /// Monitors the data live status and raises events when it changes.
    /// Also publishes the receive counters once per second.
    /// </summary>
    private async Task MonitorDataLiveStatus(CancellationToken cancellationToken)
    {
        bool lastStatus     = false;
        bool staleLastPoll  = false;
        long lastFrameCount = 0;
        long lastStatsTick  = Environment.TickCount64;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(MonitorIntervalMs, cancellationToken).ConfigureAwait(false);

                // "Not live" needs two polls in a row: after a pause of the whole process
                // (GC, app switch) this loop can wake up before the process task does.
                bool live      = IsDataLive;
                bool confirmed = live || staleLastPoll;
                staleLastPoll  = !live;

                if (confirmed && live != lastStatus)
                {
                    lastStatus = live;
                    SetStreamingPowerMode(live);
                    MainThread.BeginInvokeOnMainThread(() => DataLiveStatusChanged?.Invoke(live));
                }

                long elapsed = Environment.TickCount64 - lastStatsTick;
                if (elapsed >= StatsIntervalMs)
                {
                    long frames = Interlocked.Read(ref _frameCount);
                    var  stats  = ReadStats((int)((frames - lastFrameCount) * 1000 / elapsed));
                    lastFrameCount = frames;
                    lastStatsTick += elapsed;
                    MainThread.BeginInvokeOnMainThread(() => StatsUpdated?.Invoke(stats));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping
        }
        finally
        {
            SetStreamingPowerMode(false);
        }
    }

    private UdpStreamStats ReadStats(int packetsPerSecond)
    {
        long queueDrops = _udpReceiver?.QueueDrops ?? 0;

        // Packets dropped from the queue also leave a frame id gap, so the assembler
        // counts them as lost. Report them once, as queue drops.
        long lost = Math.Max(0, (_frameAssembler?.Lost ?? 0) - queueDrops);

        return new UdpStreamStats(
            packetsPerSecond,
            lost,
            queueDrops,
            _frameAssembler?.Late    ?? 0,
            _frameAssembler?.Invalid ?? 0,
            _udpReceiver?.SocketErrors ?? 0);
    }

    /// <summary>Android only: keeps WiFi out of power save while the stream is running.</summary>
    private static void SetStreamingPowerMode(bool streaming)
    {
#if ANDROID
        if (streaming)
            WifiStreamLock.Acquire();
        else
            WifiStreamLock.Release();
#endif
    }
}
