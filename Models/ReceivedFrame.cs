namespace ohmscilloscope.Models;

/// <summary>
/// Processed samples delivered from the UDP pipeline to the acquisition engine.
/// Populated by <see cref="Services.OscilloscopeUdpService"/>, which reuses the instance and
/// its buffers: the contents are only valid during the FrameReceived call.
/// </summary>
public class ReceivedFrame
{
    public int Rate { get; set; }

    /// <summary>Samples per channel in volts. Only the first <see cref="Count"/> entries are valid.</summary>
    public float[][] Samples { get; set; } = [];

    /// <summary>Number of valid samples in each channel buffer.</summary>
    public int Count { get; set; }

    /// <summary>True when samples before this frame are not contiguous with it
    /// (lost packets, device restart or a new configuration).</summary>
    public bool Discontinuity { get; set; }
}
