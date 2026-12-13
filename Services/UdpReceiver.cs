using System.Net.Sockets;
using System.Threading.Channels;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Services;

/// <summary>
/// Receives datagrams on one task and hands them to a second task through a bounded
/// queue, so slow packet processing can never stall the socket and overflow its buffer.
/// </summary>
public class UdpReceiver : IDisposable
{
    private const int ReceiveBufferBytes = 4 * 1024 * 1024;   // ~2800 packets of 1.4 KB
    private const int QueueCapacity      = 4096;

    private readonly UdpClient _udpClient;
    private readonly Channel<byte[]> _queue;
    private CancellationTokenSource? _cts;

    // Counters: written on the receive task, read by the stats monitor.
    private long _queueDrops;
    private long _socketErrors;

    /// <summary>Raised on the process task for every received datagram.</summary>
    public event Action<byte[]>? PacketReceived;

    /// <summary>Packets dropped because processing could not keep up.</summary>
    public long QueueDrops => Interlocked.Read(ref _queueDrops);

    /// <summary>Socket errors seen by the receive loop.</summary>
    public long SocketErrors => Interlocked.Read(ref _socketErrors);

    /// <summary>Binds the port. Throws <see cref="SocketException"/> when it is in use.</summary>
    public UdpReceiver(int port)
    {
        _udpClient = new UdpClient(port);
        _udpClient.Client.ReceiveBufferSize = ReceiveBufferBytes;

        _queue = Channel.CreateBounded<byte[]>(
            new BoundedChannelOptions(QueueCapacity)
            {
                FullMode     = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = true,
            },
            _ => Interlocked.Increment(ref _queueDrops));
    }

    public void Start()
    {
        if (_cts != null) return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        // Both loops run on background threads, never on the UI dispatcher.
        _ = Task.Run(() => ReceiveLoop(token));
        _ = Task.Run(() => ProcessLoop(token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose()
    {
        Stop();
        _udpClient.Dispose();
    }

    /// <summary>Only receives and queues; never waits on processing.</summary>
    private async Task ReceiveLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var result = await _udpClient.ReceiveAsync(token);
                _queue.Writer.TryWrite(result.Buffer);   // drops the oldest when full
            }
            catch (OperationCanceledException)
            {
                break;   // expected when stopping
            }
            catch (ObjectDisposedException)
            {
                break;   // socket closed
            }
            catch (SocketException ex)
            {
                if (Interlocked.Increment(ref _socketErrors) <= 10)
                    _ = ErrorLogger.LogErrorAsync("UDP receive error", ex);
            }
        }
    }

    private async Task ProcessLoop(CancellationToken token)
    {
        try
        {
            await foreach (var packet in _queue.Reader.ReadAllAsync(token))
                PacketReceived?.Invoke(packet);
        }
        catch (OperationCanceledException)
        {
            // expected when stopping
        }
    }
}
