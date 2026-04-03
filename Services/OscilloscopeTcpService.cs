using System.Net.Sockets;
using System.Text;
using ohmscilloscope.Helpers;

namespace ohmscilloscope.Services;

/// <summary>
/// TCP service to connect to the oscilloscope and receive frame data.
/// Receives JSON-encoded frames and deserializes them using <see cref="ReceivedFrame"/>.
/// </summary>
public class OscilloscopeTcpService
{
    private TcpClient _tcpClient;
    private NetworkStream _networkStream;
    private CancellationTokenSource _cancellationTokenSource;

    /// <summary>
    /// Event raised when a frame is successfully received and deserialized.
    /// </summary>
    public event Action<ReceivedFrame>? FrameReceived;

    /// <summary>
    /// Event raised when a connection error occurs.
    /// </summary>
    public event Action<string>? ConnectionError;

    /// <summary>
    /// Connects to the oscilloscope server asynchronously and starts listening for frames.
    /// </summary>
    public async Task ConnectAsync(string ipAddress, int port)
    {
        try
        {
            _tcpClient = new TcpClient();
            await _tcpClient.ConnectAsync(ipAddress, port);
            _networkStream = _tcpClient.GetStream();

            _cancellationTokenSource = new CancellationTokenSource();

            // Start listening for frames in background
            _ = ListenForFramesAsync(_cancellationTokenSource.Token);
        }
        catch (Exception exception)
        {
            ConnectionError?.Invoke($"Failed to connect to {ipAddress}:{port}: {exception.Message}");
            throw;
        }
    }

    /// <summary>
    /// Listens for incoming frame data and deserializes them.
    /// Runs until cancellation is requested or connection is lost.
    /// </summary>
    private async Task ListenForFramesAsync(CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];

        try
        {
            while (!cancellationToken.IsCancellationRequested && _networkStream.CanRead)
            {
                int bytesRead = await _networkStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken);

                if (bytesRead == 0)
                {
                    // Connection closed by server
                    ConnectionError?.Invoke("Server closed the connection.");
                    break;
                }

                string jsonFrame = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                await ReceivedFrame.SaveFrame(jsonFrame); // Save raw frame for debugging

                try
                {
                    ReceivedFrame frame = ReceivedFrame.FromJson(jsonFrame);
                    FrameReceived?.Invoke(frame);
                }
                catch (Exception deserializationException)
                {
                    ConnectionError?.Invoke($"Failed to deserialize frame: {deserializationException.Message}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when disconnecting
        }
        catch (Exception exception)
        {
            ConnectionError?.Invoke($"Error while listening for frames: {exception.Message}");
        }
    }

    /// <summary>
    /// Disconnects from the server and cleans up resources.
    /// </summary>
    public async Task DisconnectAsync()
    {
        _cancellationTokenSource?.Cancel();
        _networkStream?.Dispose();
        _tcpClient?.Dispose();

        await Task.CompletedTask;
    }

    /// <summary>
    /// Sends a JSON-encoded message to the server.
    /// </summary>
    public async Task SendMessageAsync(string messageJson)
    {
        if (_networkStream != null && _networkStream.CanWrite)
        {
            byte[] data = Encoding.UTF8.GetBytes(messageJson);
            await _networkStream.WriteAsync(data, 0, data.Length);
        }
    }

    /// <summary>
    /// Gets the current connection state.
    /// </summary>
    public bool IsConnected => _tcpClient?.Connected ?? false;
}
