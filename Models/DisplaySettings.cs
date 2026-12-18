namespace ohmscilloscope.Models;

/// <summary>
/// Settings that only affect the local display rendering.
/// These are never sent to the oscilloscope hardware.
/// </summary>
public class DisplaySettings
{
    /// <summary>Grid divisions across the display, in both directions.</summary>
    public const int GridDivisions = 10;

    // Display mode and, for XY mode, which channels drive the X and Y axes.
    public DisplayMode Mode { get; set; } = DisplayMode.YT;
    public int XChannel { get; set; }
    public int YChannel { get; set; } = 1;

    public float TimeDivSeconds { get; set; } = 1e-3f;
    public bool DisplayFromEnd { get; set; } = true;

    // Trigger line: channel and level in normalised units (±1.0 = ±VRef at the input).
    public int TriggerChannel { get; set; }
    public float TriggerLevel { get; set; }

    // 0.0 = trigger at far left, 0.5 = center, 1.0 = trigger at far right
    public float TriggerHorizPosition { get; set; } = 0.5f;

    // Sample index in ChannelData where the trigger event is (used with TriggerHorizPosition)
    public int TriggerPointIndex { get; set; } = -1;

    // Sub-sample fractional offset [0, 1) — see AcquisitionResult.TriggerSubSampleOffset.
    // Zero when DisplayFromEnd (no-trigger) or when crossing lands exactly on a sample.
    public float TriggerSubSampleOffset { get; set; }

    public bool[] ChannelVisible { get; }

    // Vertical position of each channel's zero line in divisions (display = 10 div, center = 0).
    public float[] ChannelOffset { get; }
    public float[] ChannelVoltScale { get; }

    // Cursors, drawn in Y-T mode, each switched on separately. X in divisions from the
    // left edge (0–10), Y in divisions from the center (±5).
    public bool ShowCursorX1 { get; set; }
    public bool ShowCursorX2 { get; set; }
    public bool ShowCursorY1 { get; set; }
    public bool ShowCursorY2 { get; set; }
    public float CursorX1Div { get; set; }
    public float CursorX2Div { get; set; }
    public float CursorY1Div { get; set; }
    public float CursorY2Div { get; set; }

    // Math trace (see ChannelData.MathSamples), drawn in Y-T mode while it is switched on.
    // The scale is in V/div, or V²/div for a product; the offset in divisions from the center.
    public bool ShowMath { get; set; }
    public float MathUnitsPerDiv { get; set; } = 1f;
    public float MathOffsetDiv { get; set; }

    public DisplaySettings(int channelCount)
    {
        ChannelVisible   = new bool[channelCount];
        ChannelOffset    = new float[channelCount];
        ChannelVoltScale = new float[channelCount];
        Array.Fill(ChannelVisible, true);
        Array.Fill(ChannelVoltScale, 1f);
    }
}
