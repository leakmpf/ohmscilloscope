namespace ohmscilloscope.Models;

/// <summary>
/// The samples currently shown on the display, one array per channel, in normalised
/// units (see <see cref="VoltsPerUnit"/>). Filled by the ViewModel from each acquisition
/// result; the drawable only reads it.
/// </summary>
public class ChannelData
{
    /// <summary>
    /// Volts of a normalised sample of 1.0. A display unit chosen by the app: ±1.0 fills the
    /// display at the default 0.5 V/div.
    /// </summary>
    public const float VoltsPerUnit = 2.5f;

    private readonly float[][] _samples;

    public int ChannelCount { get; }
    public int RateHz { get; set; }

    /// <summary>
    /// The math trace, computed from two channels (see <see cref="MathOperation"/>). Unlike the
    /// channels it is in volts, or square volts for a product, because it is not a received signal.
    /// Empty while math is off.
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
