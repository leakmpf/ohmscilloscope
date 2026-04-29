using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ohmscilloscope.Models 
{
    public class ReceiveFrame
    {
        public uint Magic { get; set; }
        public uint FrameId { get; set; }
        public ushort NPairs { get; set; }
        public ushort Flags { get; set; }

        public ushort[] Samples { get; set; } = Array.Empty<ushort>();

        public short[] Channel0 { get; set; } = Array.Empty<short>();
        public short[] Channel1 { get; set; } = Array.Empty<short>();

        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}
