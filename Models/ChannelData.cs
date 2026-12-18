namespace ohmscilloscope.Models;

/// <summary>
/// The samples currently shown on the display, one array per channel, in volts.
/// Filled by the ViewModel from each acquisition result; the drawable only reads it.
/// </summary>
public class ChannelData
{
    private readonly float[][] _samples;

    public int ChannelCount { get; }
    public int RateHz { get; set; }

    /// <summary>
    /// The math trace, computed from two channels (see <see cref="MathOperation"/>): in
    /// volts, or square volts for a product. Empty while math is off.
    /// </summary>
    public float[] MathSamples { get; set; } = [];

    public ChannelData(int channelCount)
    {
        ChannelCount = channelCount;
        _samples = new float[channelCount][];

        for (int i = 0; i < channelCount; i++)
            _samples[i] = [];
    }

    public float[] this[int channel]
    {
        get => _samples[channel];
        set => _samples[channel] = value;
    }
}
