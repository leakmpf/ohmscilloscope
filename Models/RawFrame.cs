namespace ohmscilloscope.Models;

/// <summary>
/// The counts and the preamble of one stream packet, as decoded by <see cref="Services.FrameAssembler"/>.
/// <see cref="Services.OscilloscopeUdpService"/> converts them into a <see cref="ReceivedFrame"/>.
/// The preamble is in physical units, so the app needs to know nothing about the hardware:
/// volts = count × YIncrement + YOrigin.
/// </summary>
public class RawFrame
{
    public uint FrameId { get; set; }

    /// <summary>True when the samples before this frame are not contiguous with it.</summary>
    public bool Discontinuity { get; set; }

    /// <summary>Seconds between two samples of a channel.</summary>
    public float XIncrement { get; set; }

    /// <summary>Volts per count, per channel.</summary>
    public float[] YIncrement { get; set; } = [];

    /// <summary>Volts at count 0, per channel.</summary>
    public float[] YOrigin { get; set; } = [];

    public ushort[] Channel0 { get; set; } = [];
    public ushort[] Channel1 { get; set; } = [];
}
