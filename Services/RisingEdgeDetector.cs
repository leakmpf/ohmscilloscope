namespace ohmscilloscope.Services;

/// <summary>
/// Detects rising edges: signal crosses trigger level from below to above.
/// Strategy implementation for ITriggerDetector.
/// </summary>
public class RisingEdgeDetector : ITriggerDetector
{
    /// <summary>
    /// Finds a rising edge where signal transitions from ≤ triggerLevel to > triggerLevel.
    /// </summary>
    public int FindEdge(float[] currentSamples, float[] previousSamples, float triggerLevel)
    {
        if (currentSamples.Length == 0)
            return -1;

        // Check within current frame
        for (int i = 1; i < currentSamples.Length; i++)
        {
            if (currentSamples[i - 1] <= triggerLevel && currentSamples[i] > triggerLevel)
                return i;
        }

        // Check boundary with previous frame
        if (previousSamples.Length > 0)
        {
            float lastPrevious = previousSamples[previousSamples.Length - 1];
            if (lastPrevious <= triggerLevel && currentSamples[0] > triggerLevel)
                return 0; // Rising edge at the start of current frame
        }

        return -1;
    }
}
