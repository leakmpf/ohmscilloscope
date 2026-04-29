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

            // Start timeout check loop
            _ = CheckTimeoutLoop(_cancellationTokenSource.Token);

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
                Rate = 4096, // Default rate, adjust if needed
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
    /// Converts signed short samples to float for display.
    /// </summary>
    private static float[] ConvertToFloat(short[] samples)
    {
        return samples.Select(s => (float)s / 32768f).ToArray();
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
