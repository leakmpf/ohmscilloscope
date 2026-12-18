using System.Buffers.Binary;
using System.Net.Sockets;
using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>Receive counters since start, for the diagnostics line in the UI.</summary>
/// <param name="PacketsPerSecond">Valid packets in the last second.</param>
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
    /// Magic of the device's ACK. The ACK is 5 bytes: magic(4) + status(1, see <see cref="ConfigStatus"/>).
    /// </summary>
    public const uint AckMagic = 0xCF000002;

    /// <summary>Port the device streams its sample frames to.</summary>
    public const int DataPort = 12345;

    private const string DeviceIp     = "192.168.4.1";
    private const int    ConfigPort   = 12346;
    private const uint   ConfigMagic  = 0xCF000006;
    private const int    ConfigLength = 5;
    private const int    AckLength    = 5;
    private const int    AckTimeoutMs = 3000;

    // Calibration, stored in the device (see ReadCalibrationAsync / WriteCalibrationAsync).
    private const uint CalGetMagic      = 0xCF000007;
    private const uint CalSetMagic      = 0xCF000008;
    private const uint CalReplyMagic    = 0xCF000009;
    private const int  CalReplyLength   = 8;
    private const int  CalTimeoutMs     = 1000;
    private const int  CalLockWaitMs    = 5000;                 // a RECONFIG may run first
    private const int  ConfigLockWaitMs = CalTimeoutMs + 500;   // a calibration request may run first

    /// <summary>The calibration factor travels as thousandths: 1000 = ×1.000.</summary>
    private const float CalFactorScale = 1000f;

    private const int DataLiveTimeoutMs      = 500;    // no frame for this long = not live
    private const int MonitorIntervalMs      = 100;
    private const int StatsIntervalMs        = 1000;
    private const int MaxLoggedProcessErrors = 10;

    private int _reconfigRunning;   // 1 while a RECONFIG waits for its ACK
    private readonly SemaphoreSlim _configLock = new(1, 1);

    // Reused for every frame; only touched on the process task.
    private readonly ReceivedFrame _frame = new() { Samples = [new float[512], new float[512]] };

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

        // From the start, not only while data arrives: without the lock the tablet's radio may
        // doze, the device's TX queue fills and the stream slows to a trickle, so it would never
        // count as live again. Android applies the lock only in the foreground with the screen on.
        SetStreamingPowerMode(true);

        // Start data live status monitor, off the main thread so a busy UI cannot delay it
        var token = _cancellationTokenSource.Token;
        _ = Task.Run(() => MonitorDataLiveStatus(token));
    }

    /// <summary>
    /// Stops listening for UDP packets.
    /// </summary>
    public void Stop()
    {
        _cancellationTokenSource?.Cancel();
        _udpReceiver?.Stop();
    }

    /// <summary>
    /// Sends the coupling of both channels to the device and waits for its ACK.
    ///
    /// Config packet layout (little-endian, packed): magic(4) + coupling(1) = 5 bytes.
    ///   coupling: bits[1:0] = CH1, bits[3:2] = CH2, values of <see cref="CouplingMode"/>.
    /// </summary>
    public async Task<ConfigStatus> SendConfigAndWaitAckAsync(CouplingMode ch1Coupling, CouplingMode ch2Coupling)
    {
        if (Interlocked.Exchange(ref _reconfigRunning, 1) == 1)
            return ConfigStatus.AlreadyRunning;
        if (!await _configLock.WaitAsync(ConfigLockWaitMs))
        {
            Volatile.Write(ref _reconfigRunning, 0);
            return ConfigStatus.AlreadyRunning;
        }

        try
        {
            byte[] packet = new byte[ConfigLength];
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(0, 4), ConfigMagic);
            packet[4] = (byte)((byte)ch1Coupling | ((byte)ch2Coupling << 2));

            byte[]? reply = await RequestAsync(packet, AckMagic, AckLength, AckTimeoutMs);
            if (reply == null)
                return ConfigStatus.NoAck;

            var status = (ConfigStatus)reply[4];

            // Accept the next frame whatever its id: the device may count from 0 again.
            if (status == ConfigStatus.Ok)
                _frameAssembler?.Reset();

            return status;
        }
        catch (Exception ex)
        {
            await ErrorLogger.LogErrorAsync("RECONFIG failed", ex);
            return ConfigStatus.SendFailed;
        }
        finally
        {
            _configLock.Release();
            Volatile.Write(ref _reconfigRunning, 0);
        }
    }

    /// <summary>
    /// Reads the calibration factor the device stores for one channel.
    ///
    /// CAL_GET layout (little-endian, packed): magic(4) + channel(1) = 5 bytes.
    /// Reply, also to <see cref="WriteCalibrationAsync"/>: magic(4) + status(1) + channel(1)
    /// + factor(2, thousandths) = 8 bytes. The factor is the stored one.
    /// </summary>
    public Task<CalibrationReply> ReadCalibrationAsync(int channelIndex)
    {
        byte[] packet = new byte[5];
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(0, 4), CalGetMagic);
        packet[4] = (byte)channelIndex;
        return CalibrationRequestAsync(packet, channelIndex);
    }

    /// <summary>
    /// Stores the calibration factor of one channel in the device. The device applies it to the
    /// scale in the frame preamble at once.
    ///
    /// CAL_SET layout (little-endian, packed): magic(4) + channel(1) + factor(2) = 7 bytes.
    /// </summary>
    public Task<CalibrationReply> WriteCalibrationAsync(int channelIndex, float factor)
    {
        byte[] packet = new byte[7];
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(0, 4), CalSetMagic);
        packet[4] = (byte)channelIndex;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(5, 2), (ushort)MathF.Round(factor * CalFactorScale));
        return CalibrationRequestAsync(packet, channelIndex);
    }

    /// <summary>Sends a calibration request and waits for the reply of the same channel.</summary>
    private async Task<CalibrationReply> CalibrationRequestAsync(byte[] packet, int channelIndex)
    {
        // Requests run one at a time, so a reply always belongs to the request in flight.
        if (!await _configLock.WaitAsync(CalLockWaitMs))
            return new CalibrationReply(ConfigStatus.AlreadyRunning, 0f);

        try
        {
            byte[]? reply = await RequestAsync(packet, CalReplyMagic, CalReplyLength, CalTimeoutMs);
            if (reply == null)
                return new CalibrationReply(ConfigStatus.NoAck, 0f);
            if (reply[5] != channelIndex)
                return new CalibrationReply(ConfigStatus.Invalid, 0f);

            ushort factor = BinaryPrimitives.ReadUInt16LittleEndian(reply.AsSpan(6, 2));
            return new CalibrationReply((ConfigStatus)reply[4], factor / CalFactorScale);
        }
        catch (Exception ex)
        {
            await ErrorLogger.LogErrorAsync("Calibration request failed", ex);
            return new CalibrationReply(ConfigStatus.SendFailed, 0f);
        }
        finally
        {
            _configLock.Release();
        }
    }

    /// <summary>
    /// Sends one packet to the device's config port and waits for a reply with this magic.
    /// Null on timeout. The caller holds <see cref="_configLock"/>.
    /// </summary>
    private static async Task<byte[]?> RequestAsync(byte[] packet, uint replyMagic, int minReplyLength, int timeoutMs)
    {
        // Ephemeral source port: no bind conflicts; the device replies to the port we sent from.
        using var udp = new UdpClient(0);
        await udp.SendAsync(packet, packet.Length, DeviceIp, ConfigPort);

        using var cts = new CancellationTokenSource(timeoutMs);
        while (true)
        {
            UdpReceiveResult result;
            try
            {
                result = await udp.ReceiveAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }

            if (result.Buffer.Length >= minReplyLength &&
                BinaryPrimitives.ReadUInt32LittleEndian(result.Buffer.AsSpan(0, 4)) == replyMagic)
                return result.Buffer;
            // Not our reply (stray packet): keep waiting until the timeout.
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
    // Conversion: counts -> normalised floats, in reused buffers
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

        Normalise(frame.Channel0, _frame.Samples[0], frame.YIncrement[0], frame.YOrigin[0]);
        Normalise(frame.Channel1, _frame.Samples[1], frame.YIncrement[1], frame.YOrigin[1]);
        _frame.Rate          = (int)Math.Round(1.0 / frame.XIncrement);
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

    /// <summary>
    /// Converts counts to normalised samples with the frame's preamble:
    /// volts = count × yIncrement + yOrigin, and normalised = volts / VoltsPerUnit.
    /// </summary>
    private static void Normalise(ushort[] counts, float[] target, float yIncrement, float yOrigin)
    {
        const float toNormalised = 1f / ChannelData.VoltsPerUnit;
        float scale  = yIncrement * toNormalised;
        float offset = yOrigin * toNormalised;
        for (int i = 0; i < counts.Length; i++)
            target[i] = counts[i] * scale + offset;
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

    /// <summary>Android only: keeps WiFi out of power save while the receiver runs.</summary>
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
