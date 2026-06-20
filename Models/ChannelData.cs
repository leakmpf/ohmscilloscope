using ohmscilloscope.Helpers; // ReceivedFrame lives here

namespace ohmscilloscope.Models;

/// <summary>
/// Raw measurement data received from the physical oscilloscope.
/// Each channel holds an array of sampled voltage values.
/// This model is read-only from the UI perspective � it is populated
/// by the data source (WiFi, serial, demo generator).
/// </summary>
public class ChannelData
{
    private readonly float[][] _samples;

    public int ChannelCount { get; }
    public int RateHz { get; set; }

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

    /// <summary>
    /// Populates this model from a received frame.
    /// Copies as many channels as both sides support.
    /// </summary>
    public void LoadFrom(ReceivedFrame frame)
    {
        RateHz = frame.Rate;

        int count = Math.Min(frame.Samples.Length, ChannelCount);
        for (int i = 0; i < count; i++)
            _samples[i] = frame.Samples[i];
    }
}
