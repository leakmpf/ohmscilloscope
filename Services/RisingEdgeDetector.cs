namespace ohmscilloscope.Services;

/// <summary>
/// Detects rising edges: signal crosses trigger level from below to above.
/// Strategy implementation for ITriggerDetector.
/// </summary>
public class RisingEdgeDetector : ITriggerDetector
{
    /// <summary>
    /// Finds the first transition from &lt;= triggerLevel to &gt; triggerLevel.
    /// </summary>
    public int FindEdge(ReadOnlySpan<float> samples, float previous, float triggerLevel)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            float current = samples[i];
            if (previous <= triggerLevel && current > triggerLevel)
                return i;
            previous = current;
        }

        return -1;
    }
}
