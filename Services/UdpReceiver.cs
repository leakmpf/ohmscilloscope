using System.Net.Sockets;

namespace ohmscilloscope.Services
{
    public class UdpReceiver : IDisposable
    {
        private readonly UdpClient _udpClient;
        private CancellationTokenSource? _cts;

        public event Action<byte[]>? PacketReceived;

        public UdpReceiver(int port)
        {
            _udpClient = new UdpClient(port);
        }

        public void Start()
        {
            if (_cts != null) return;

            _cts = new CancellationTokenSource();
            // Run on a background thread so UDP receive + packet processing
            // never block the UI dispatcher thread.
            _ = Task.Run(() => ReceiveLoop(_cts.Token));
        }

        public void Stop()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }

        private async Task ReceiveLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var result = await _udpClient.ReceiveAsync(token);
                    PacketReceived?.Invoke(result.Buffer);
                }
                catch (OperationCanceledException)
                {
                    // Expected when stopping
                    break;
                }
                catch
                {
                    // Ignore socket errors and continue
                }
            }
        }

        public void Dispose()
        {
            Stop();
            _udpClient?.Dispose();
        }
    }
}
