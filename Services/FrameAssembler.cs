using System.Buffers.Binary;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Validates stream packets and checks the frame-id sequence.
/// Single-hop WiFi delivers in order, so there is no reorder buffer and no timeout:
/// a gap in the frame ids is reported as a discontinuity instead of being waited for.
///
/// Packet layout (little-endian): magic(4) frameId(4) nPairs(2) flags(2), then the preamble
/// xIncrement(4) yIncrement CH1(4) yIncrement CH2(4) yOrigin CH1(4) yOrigin CH2(4) as float32,
/// then nPairs × (CH1 uint16, CH2 uint16).
/// </summary>
public class FrameAssembler
{
    private const uint   FrameMagic        = 0xADCD0005;   // 1.4 KB unfragmented frames with preamble
    private const int    HeaderSize        = 32;
    private const int    MaxPairs          = 360;          // 32 + 360 × 4 = 1472 bytes, one 1500-byte MTU
    private const int    RestartThreshold  = 1000;         // frames; a jump back further = device restarted
    private const ushort FlagDiscontinuity = 0x0001;

    private readonly object _lock = new();
    private uint? _lastId;

    // Counters: written under the lock, read by the stats monitor without it.
    private long _lost;
    private long _late;
    private long _invalid;

    public event Action<RawFrame>? FrameReady;

    /// <summary>Frame ids that never arrived.</summary>
    public long Lost => Interlocked.Read(ref _lost);

    /// <summary>Late or duplicate frames (dropped).</summary>
    public long Late => Interlocked.Read(ref _late);

    /// <summary>Packets with a wrong magic or length.</summary>
    public long Invalid => Interlocked.Read(ref _invalid);

    public void ProcessPacket(byte[] data)
    {
        RawFrame frame;

        lock (_lock)
        {
            if (data.Length < HeaderSize)
            {
                Interlocked.Increment(ref _invalid);
                return;
            }

            uint   magic   = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4));
            uint   frameId = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4, 4));
            ushort nPairs  = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8, 2));
            ushort flags   = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10, 2));

            if (magic != FrameMagic || nPairs == 0 || nPairs > MaxPairs ||
                data.Length != HeaderSize + nPairs * 4)
            {
                Interlocked.Increment(ref _invalid);
                return;
            }

            float xIncrement  = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(12, 4));
            float yIncrement0 = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(16, 4));
            float yIncrement1 = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(20, 4));
            float yOrigin0    = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(24, 4));
            float yOrigin1    = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(28, 4));

            // A broken preamble would put garbage on screen: count the packet as invalid instead.
            if (!(xIncrement > 0f) || !float.IsFinite(xIncrement) ||
                !IsValidScale(yIncrement0, yOrigin0) || !IsValidScale(yIncrement1, yOrigin1))
            {
                Interlocked.Increment(ref _invalid);
                return;
            }

            bool discontinuity = (flags & FlagDiscontinuity) != 0;

            if (_lastId is uint last)
            {
                int delta = unchecked((int)(frameId - last));

                if (delta <= 0 && delta > -RestartThreshold)
                {
                    Interlocked.Increment(ref _late);   // late or duplicate: drop
                    return;
                }
                if (delta > 1)
                {
                    Interlocked.Add(ref _lost, delta - 1);   // gap in the stream
                    discontinuity = true;
                }
                else if (delta <= -RestartThreshold)
                {
                    discontinuity = true;                    // the device restarted its counter
                }
            }
            else
            {
                discontinuity = true;                        // first frame after start/reset
            }
            _lastId = frameId;

            frame = new RawFrame
            {
                FrameId       = frameId,
                Discontinuity = discontinuity,
                XIncrement    = xIncrement,
                YIncrement    = [yIncrement0, yIncrement1],
                YOrigin       = [yOrigin0, yOrigin1],
                Channel0      = new ushort[nPairs],
                Channel1      = new ushort[nPairs],
            };

            var payload = data.AsSpan(HeaderSize);
            for (int i = 0; i < nPairs; i++)
            {
                frame.Channel0[i] = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(i * 4, 2));
                frame.Channel1[i] = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(i * 4 + 2, 2));
            }
        }

        FrameReady?.Invoke(frame);              // outside the lock
    }

    private static bool IsValidScale(float yIncrement, float yOrigin) =>
        yIncrement != 0f && float.IsFinite(yIncrement) && float.IsFinite(yOrigin);

    /// <summary>
    /// Forgets the last frame id, so the next frame is accepted unconditionally.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _lastId = null;
        }
    }
}
