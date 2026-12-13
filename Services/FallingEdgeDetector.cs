namespace ohmscilloscope.Services;

/// <summary>
/// Detects falling edges: signal crosses trigger level from above to below.
/// Strategy implementation for ITriggerDetector.
/// </summary>
public class FallingEdgeDetector : ITriggerDetector
{
    /// <summary>
    /// Finds the first transition from &gt;= triggerLevel to &lt; triggerLevel.
    /// </summary>
    public int FindEdge(ReadOnlySpan<float> samples, float previous, float triggerLevel)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            float current = samples[i];
            if (previous >= triggerLevel && current < triggerLevel)
                return i;
            previous = current;
        }

        return -1;
    }
}
