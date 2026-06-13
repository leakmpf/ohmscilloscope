namespace ohmscilloscope.Models
{
    public class ReceiveFrame
    {
        public uint FrameId { get; set; }

        public short[] Channel0 { get; set; } = Array.Empty<short>();
        public short[] Channel1 { get; set; } = Array.Empty<short>();
    }
}
