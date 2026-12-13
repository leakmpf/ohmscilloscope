namespace ohmscilloscope.Models;

/// <summary>
/// Settings that only affect the local display rendering.
/// These are never sent to the oscilloscope hardware.
/// </summary>
public class DisplaySettings
{
    // Display mode and, for XY mode, which channels drive the X and Y axes.
    public DisplayMode Mode { get; set; } = DisplayMode.YT;
    public int XChannel { get; set; }
    public int YChannel { get; set; } = 1;

    public float TimeDivSeconds { get; set; } = 1e-3f;
    public bool DisplayFromEnd { get; set; } = true;

    // Trigger line: channel and level in normalised ADC units (±1.0 = ±VRef).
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

    public DisplaySettings(int channelCount)
    {
        ChannelVisible   = new bool[channelCount];
        ChannelOffset    = new float[channelCount];
        ChannelVoltScale = new float[channelCount];
        Array.Fill(ChannelVisible, true);
        Array.Fill(ChannelVoltScale, 1f);
    }
}
