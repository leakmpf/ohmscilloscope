namespace ohmscilloscope.Models;

/// <summary>
/// Settings that only affect the local display rendering.
/// These are never sent to the oscilloscope hardware.
/// </summary>
public class DisplaySettings
{
    public float TimebaseX { get; set; } = 1f;
    public float TimebaseY { get; set; } = 1f;
    public bool[] ChannelVisible { get; }
    public float[] ChannelOffset { get; }

    public DisplaySettings(int channelCount)
    {
        ChannelVisible = new bool[channelCount];
        ChannelOffset = new float[channelCount];
        Array.Fill(ChannelVisible, true);
        Array.Fill(ChannelOffset, 0f);
    }
}
