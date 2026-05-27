using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Software trigger engine for oscilloscope display synchronization.
/// Uses strategy pattern to support different trigger edge modes (rising, falling, etc.).
/// When an edge matching the selected mode is detected, a new frame is emitted starting from the edge point.
/// </summary>
public class TriggerEngine
{
    private float[] _previousSampleBuffer = [];
    private bool _isTriggered;
    private int _framesSinceLastTrigger;
    private ITriggerDetector _currentDetector;

    /// <summary>
    /// Event raised when an edge matching the trigger mode is detected and a new frame should be displayed.
    /// The emitted frame starts from the trigger point.
    /// </summary>
    public event Action<ReceivedFrame>? TriggeredFrameReady;

    /// <summary>
    /// Gets whether the trigger condition has been met and a frame is currently displayed.
    /// </summary>
    public bool IsTriggered => _isTriggered;

    /// <summary>
    /// Gets the number of frames received since the last trigger event.
    /// Useful for debugging and UI feedback.
    /// </summary>
    public int FramesSinceLastTrigger => _framesSinceLastTrigger;

    public TriggerEngine()
    {
        _isTriggered = false;
        _framesSinceLastTrigger = 0;
        _currentDetector = new RisingEdgeDetector(); // Default to rising edge
    }

    /// <summary>
    /// Processes an incoming frame and evaluates trigger conditions using the current strategy.
    /// When a matching edge is detected, emits a frame that starts at the edge point.
    /// Once triggered, continues to emit frames until the opposite edge is detected,
    /// at which point it waits for the next trigger edge.
    /// </summary>
    public void ProcessFrame(ReceivedFrame frame, DeviceSettings deviceSettings)
    {
        if (frame.Samples.Length == 0)
            return;

        // Update detector strategy if trigger mode changed
        UpdateDetectorStrategy(deviceSettings.TriggerEdgeMode);

        int triggerChannelIndex = Math.Clamp(deviceSettings.TriggerChannel, 0, frame.Samples.Length - 1);
        float[] triggerChannelData = frame.Samples[triggerChannelIndex];

        if (triggerChannelData.Length == 0)
            return;

        // Apply coupling mode
        float[] processedData = ApplyCoupling(triggerChannelData, deviceSettings.Coupling);

        // Detect edge using current strategy
        int edgeIndex = _currentDetector.FindEdge(processedData, _previousSampleBuffer, deviceSettings.TriggerValue);
        bool oppositeEdgeDetected = DetectOppositeEdge(processedData, deviceSettings.TriggerValue, deviceSettings.TriggerEdgeMode);

        // If already triggered and opposite edge detected, reset and wait for next trigger edge
        if (oppositeEdgeDetected && _isTriggered)
        {
            _isTriggered = false;
            _framesSinceLastTrigger = 0;
        }

        // If trigger edge detected, always emit a new frame from the edge point
        if (edgeIndex >= 0)
        {
            // Edge detected - create and emit frame starting from edge point
            _isTriggered = true;
            _framesSinceLastTrigger = 0;

            // Create a new frame that starts from the edge point
            ReceivedFrame triggeredFrame = CreateFrameFromTriggerPoint(frame, edgeIndex, triggerChannelIndex);
            TriggeredFrameReady?.Invoke(triggeredFrame);
        }
        else if (_isTriggered)
        {
            // No edge detected, but already triggered - continue emitting frames
            _framesSinceLastTrigger++;
            TriggeredFrameReady?.Invoke(frame);
        }

        // Store current data for next iteration's edge detection
        _previousSampleBuffer = processedData;
    }

    /// <summary>
    /// Resets the trigger state. Call this when trigger settings change or connection is lost.
    /// </summary>
    public void Reset()
    {
        _isTriggered = false;
        _framesSinceLastTrigger = 0;
        _previousSampleBuffer = [];
    }

    /// <summary>
    /// Updates the detector strategy based on the current trigger edge mode.
    /// This allows dynamic switching between rising and falling edge detection.
    /// </summary>
    private void UpdateDetectorStrategy(TriggerEdgeMode edgeMode)
    {
        _currentDetector = edgeMode switch
        {
            TriggerEdgeMode.Rising => new RisingEdgeDetector(),
            TriggerEdgeMode.Falling => new FallingEdgeDetector(),
            _ => new RisingEdgeDetector() // Default fallback
        };
    }

    /// <summary>
    /// Detects the opposite edge of the current trigger mode.
    /// Used for hysteresis: after triggering on the selected edge, waits for the opposite edge.
    /// </summary>
    private bool DetectOppositeEdge(float[] samples, float triggerLevel, TriggerEdgeMode triggerMode)
    {
        if (samples.Length == 0)
            return false;

        // Opposite edge detection
        if (triggerMode == TriggerEdgeMode.Rising)
        {
            // For rising trigger, detect falling edge
            for (int i = 1; i < samples.Length; i++)
            {
                if (samples[i - 1] >= triggerLevel && samples[i] < triggerLevel)
                    return true;
            }
        }
        else // Falling trigger mode
        {
            // For falling trigger, detect rising edge
            for (int i = 1; i < samples.Length; i++)
            {
                if (samples[i - 1] <= triggerLevel && samples[i] > triggerLevel)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Creates a new frame that starts from the trigger point.
    /// All channels are synchronized to start from the same trigger point index.
    /// </summary>
    private static ReceivedFrame CreateFrameFromTriggerPoint(ReceivedFrame originalFrame, int triggerPointIndex, int triggerChannelIndex)
    {
        if (triggerPointIndex < 0 || triggerPointIndex >= originalFrame.Samples[triggerChannelIndex].Length)
            return originalFrame; // Return original if index is invalid

        var triggeredFrame = new ReceivedFrame
        {
            Rate = originalFrame.Rate,
            Samples = new float[originalFrame.Samples.Length][]
        };

        // For each channel, create a slice starting from the trigger point
        for (int channelIndex = 0; channelIndex < originalFrame.Samples.Length; channelIndex++)
        {
            float[] originalSamples = originalFrame.Samples[channelIndex];
            int remainingSamples = originalSamples.Length - triggerPointIndex;

            if (remainingSamples > 0)
            {
                triggeredFrame.Samples[channelIndex] = new float[remainingSamples];
                Array.Copy(originalSamples, triggerPointIndex, triggeredFrame.Samples[channelIndex], 0, remainingSamples);
            }
            else
            {
                triggeredFrame.Samples[channelIndex] = [];
            }
        }

        return triggeredFrame;
    }

    /// <summary>
    /// Applies AC or DC coupling to the signal.
    /// DC coupling: signal as-is
    /// AC coupling: removes DC offset (mean value)
    /// </summary>
    private static float[] ApplyCoupling(float[] samples, CouplingMode coupling)
    {
        if (coupling == CouplingMode.DC || samples.Length == 0)
            return samples;

        // Calculate mean
        float mean = 0;
        for (int i = 0; i < samples.Length; i++)
            mean += samples[i];
        mean /= samples.Length;

        // Remove DC offset
        var acData = new float[samples.Length];
        for (int i = 0; i < samples.Length; i++)
            acData[i] = samples[i] - mean;

        return acData;
    }
}
