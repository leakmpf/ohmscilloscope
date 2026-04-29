using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Buffers.Binary;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services
{
    public class FrameAssembler
    {
        private const uint FRAME_MAGIC = 0xADCD0003;
        private const int HEADER_SIZE = 12;
        private const int FRAME_DATA_BYTES = 8192;
        private const int WINDOW = 64;
        private const int SAMPLES = 4096;

        private readonly ReceiveFrame?[] _buffer = new ReceiveFrame?[WINDOW];
        private readonly uint[] _ids = new uint[WINDOW];

        private uint? _expectedId;
        private DateTime _timeout;

        public event Action<ReceiveFrame>? FrameReady;

        public void ProcessPacket(byte[] data)
        {
            if (data.Length < HEADER_SIZE) return;

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4));
            if (magic != FRAME_MAGIC) return;

            uint frameId = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4, 4));
            ushort nPairs = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8, 2));
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10, 2));

            if (data.Length != HEADER_SIZE + FRAME_DATA_BYTES) return;

            var samples = new ushort[SAMPLES];
            Buffer.BlockCopy(data, HEADER_SIZE, samples, 0, FRAME_DATA_BYTES);

            var frame = new ReceiveFrame
            {
                Magic = magic,
                FrameId = frameId,
                NPairs = nPairs,
                Flags = flags,
                Samples = samples,
                Channel0 = ExtractChannel(samples, 0),
                Channel1 = ExtractChannel(samples, 1),
                Timestamp = DateTime.UtcNow
            };

            HandleFrame(frame);
        }

        private void HandleFrame(ReceiveFrame frame)
        {
            if (_expectedId == null)
            {
                _expectedId = frame.FrameId;
                _timeout = DateTime.UtcNow.AddMilliseconds(8);
            }

            if (frame.FrameId < _expectedId)
                return;

            if (frame.FrameId >= _expectedId + WINDOW)
            {
                _expectedId = frame.FrameId;
                Array.Clear(_buffer);
                Array.Clear(_ids);
            }

            int slot = (int)(frame.FrameId % WINDOW);
            _buffer[slot] = frame;
            _ids[slot] = frame.FrameId;

            Flush();

            if (_timeout == default)
                _timeout = DateTime.UtcNow.AddMilliseconds(8);
        }

        private void Flush()
        {
            while (true)
            {
                int slot = (int)(_expectedId! % WINDOW);

                if (_buffer[slot]?.FrameId != _expectedId)
                    break;

                var frame = _buffer[slot]!;
                _buffer[slot] = null;

                FrameReady?.Invoke(frame);

                _expectedId++;
                _timeout = DateTime.UtcNow.AddMilliseconds(8);
            }
        }

        public void CheckTimeout()
        {
            if (_expectedId == null) return;

            if (DateTime.UtcNow > _timeout)
            {
                _expectedId++;
                _timeout = DateTime.UtcNow.AddMilliseconds(8);
                Flush();
            }
        }

        private static short[] ExtractChannel(ushort[] samples, int channel)
        {
            int len = samples.Length / 2;
            var result = new short[len];

            for (int i = 0; i < len; i++)
                result[i] = (short)samples[i * 2 + channel];

            return result;
        }
    }
}
