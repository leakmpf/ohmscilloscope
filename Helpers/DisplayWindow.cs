using ohmscilloscope.Models;

namespace ohmscilloscope.Helpers;

/// <summary>
/// The part of a capture that the Y-T display shows. Shared by the drawable and the
/// measurements, so a measurement always covers exactly the visible trace.
/// </summary>
public static class DisplayWindow
{
    /// <summary>First sample index and number of samples on screen; a count of 0 means nothing to show.</summary>
    public static (int Start, int Count) Visible(int sampleCount, int sampleRateHz, DisplaySettings display)
    {
        if (sampleCount == 0 || sampleRateHz <= 0)
            return (0, 0);

        int count = (int)(DisplaySettings.GridDivisions * (double)display.TimeDivSeconds * sampleRateHz);
        count = Math.Clamp(count, 1, sampleCount);

        // No trigger: show the most recent data, anchored at the right edge.
        if (display.DisplayFromEnd)
            return (sampleCount - count, count);

        // Triggered: position the window so the trigger sits at TriggerHorizPosition.
        int preTrigger = (int)(display.TriggerHorizPosition * count);
        int start      = Math.Clamp(display.TriggerPointIndex - preTrigger, 0, Math.Max(0, sampleCount - count));
        return (start, count);
    }
}
