namespace ohmscilloscope.Models;

/// <summary>
/// The raw ADC codes of one stream packet, as decoded by <see cref="Services.FrameAssembler"/>.
/// <see cref="Services.OscilloscopeUdpService"/> normalises them into a <see cref="ReceivedFrame"/>.
/// </summary>
public class RawFrame
{
    public uint FrameId { get; set; }

    /// <summary>True when the samples before this frame are not contiguous with it.</summary>
    public bool Discontinuity { get; set; }

    public short[] Channel0 { get; set; } = [];
    public short[] Channel1 { get; set; } = [];
}
