using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Software trigger engine for oscilloscope display synchronization.
/// Implements rising-edge detection on a selected channel to synchronize frame display,
/// mimicking real oscilloscope behavior where the display is triggered when the signal
/// crosses the trigger level with an upward slope.
/// 
/// When a rising edge is detected, a new frame is emitted starting from the trigger point.
/// The frame contains the trigger point and all subsequent samples within the frame.
/// </summary>
public class TriggerEngine
{
    private float[] _previousSampleBuffer = [];
    private bool _isTriggered;
    private int _framesSinceLastTrigger;

    /// <summary>
    /// Event raised when a rising edge is detected and a new frame should be displayed.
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
    }

    /// <summary>
    /// Processes an incoming frame and evaluates trigger conditions.
    /// When a rising edge is detected, emits a frame that starts at the trigger point.
    /// Once triggered, continues to emit frames until a falling edge is detected,
    /// at which point it waits for the next rising edge.
    /// </summary>
    public void ProcessFrame(ReceivedFrame frame, DeviceSettings deviceSettings)
    {
        if (frame.Samples.Length == 0)
            return;

        int triggerChannelIndex = Math.Clamp(deviceSettings.TriggerChannel, 0, frame.Samples.Length - 1);
        float[] triggerChannelData = frame.Samples[triggerChannelIndex];

        if (triggerChannelData.Length == 0)
            return;

        // Apply coupling mode
        float[] processedData = ApplyCoupling(triggerChannelData, deviceSettings.Coupling);

        // Detect rising edge on trigger channel
        int risingEdgeIndex = FindRisingEdge(processedData, deviceSettings.TriggerValue);
        bool fallingEdgeDetected = DetectFallingEdge(processedData, deviceSettings.TriggerValue);

        // If already triggered and signal falls below level, reset and wait for next rising edge
        if (fallingEdgeDetected && _isTriggered)
        {
            _isTriggered = false;
            _framesSinceLastTrigger = 0;
        }

        // If rising edge detected, always emit a new frame from the trigger point
        if (risingEdgeIndex >= 0)
        {
            // Rising edge detected - create and emit frame starting from trigger point
            _isTriggered = true;
            _framesSinceLastTrigger = 0;

            // Create a new frame that starts from the rising edge point
            ReceivedFrame triggeredFrame = CreateFrameFromTriggerPoint(frame, risingEdgeIndex, triggerChannelIndex);
            TriggeredFrameReady?.Invoke(triggeredFrame);
        }
        else if (_isTriggered)
        {
            // No rising edge, but already triggered - continue emitting frames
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
    /// Finds the index of a rising edge in the current frame.
    /// Checks both within the current frame and across the boundary with the previous frame.
    /// Returns the index where the rising edge occurs, or -1 if none found.
    /// </summary>
    private int FindRisingEdge(float[] samples, float triggerLevel)
    {
        if (samples.Length == 0)
            return -1;

        // Check within current frame
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i - 1] <= triggerLevel && samples[i] > triggerLevel)
                return i;
        }

        // Check boundary with previous frame
        if (_previousSampleBuffer.Length > 0)
        {
            float lastPrevious = _previousSampleBuffer[_previousSampleBuffer.Length - 1];
            if (lastPrevious <= triggerLevel && samples[0] > triggerLevel)
                return 0; // Rising edge at the start of current frame
        }

        return -1;
    }

    /// <summary>
    /// Detects a falling edge: transition from above or equal to trigger level to below trigger level.
    /// Used for hysteresis - allows detecting the next rising edge after the signal falls back below.
    /// </summary>
    private bool DetectFallingEdge(float[] samples, float triggerLevel)
    {
        if (samples.Length == 0)
            return false;

        // Check within current frame
        for (int i = 1; i < samples.Length; i++)
        {
            if (samples[i - 1] >= triggerLevel && samples[i] < triggerLevel)
                return true;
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
