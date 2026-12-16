// ORIGINAL CLEAN-ROOM TEST FIXTURE for the ORIGINAL CLEAN-ROOM Bink decoder. The bits are laid down from the
// specification exactly as BinkDecoderTests' single-frame builder lays them; NO FFmpeg- or libav-derived code or other
// third-party Bink implementation was consulted.

using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Bink;

/// <summary>
///     Builds tiny 8x8 <c>BIKi</c> movies whose every plane is one FILL block, so each frame is one flat color: under
///     neutral chroma (0x80) a luma of 0x50, 128 and 16 shows the DLL-table grays 74, 130 and 0, which follow from the
///     documented limited-range ramp trunc((Y - 16) x 255 / 219) (BinkDecoderTests pins 74 and 0).
/// </summary>
internal static class BinkMediaFixture
{
    /// <summary>One 44,100 Hz stereo 16-bit track descriptor with the decoder bit (Fallout Tactics' most common).</summary>
    internal const uint StereoTrackDescriptor = 0xE000AC44;

    private static readonly int[] FirstFrameOnly = [0];

    /// <summary>Builds the movie.</summary>
    /// <param name="lumas">One flat luma per frame.</param>
    /// <param name="dividend">The frame-rate dividend.</param>
    /// <param name="divisor">The frame-rate divisor.</param>
    /// <param name="keyFrames">The frames whose offset-table entry carries the keyframe bit; frame 0 alone when null.</param>
    /// <param name="audioTracks">Audio tracks to declare.</param>
    /// <param name="magic">The four-character magic.</param>
    /// <param name="flags">The header's video flags.</param>
    /// <param name="descriptor">The word of every audio track.</param>
    /// <param name="sounds">Each track's packet for each frame; all empty when null.</param>
    /// <returns>The whole file.</returns>
    internal static byte[] Create(byte[] lumas, uint dividend = 30000, uint divisor = 1001, int[]? keyFrames = null,
        int audioTracks = 0, string magic = "BIKi", uint flags = 0, uint descriptor = StereoTrackDescriptor,
        byte[][][]? sounds = null)
    {
        var keys = keyFrames ?? FirstFrameOnly;
        var chroma = FillPlane(0x80);
        var frames = new List<byte[]>();
        foreach (var luma in lumas)
        {
            var frame = new List<byte>();
            for (var track = 0; track < audioTracks; track++)
            {
                var packet = sounds is null ? [] : sounds[track][frames.Count];
                frame.AddRange(BitConverter.GetBytes(packet.Length));
                frame.AddRange(packet);
            }

            var y = FillPlane(luma);
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)(4 + y.Length));
            frame.AddRange(length);
            frame.AddRange(y);
            frame.AddRange(chroma);
            frame.AddRange(chroma);
            frames.Add([.. frame]);
        }

        var tableStart = 0x2C + audioTracks * 12;
        var firstFrame = tableStart + (frames.Count + 1) * 4;
        var total = firstFrame + frames.Sum(frame => frame.Length);
        var file = new byte[total];
        var span = file.AsSpan();
        _ = System.Text.Encoding.ASCII.GetBytes(magic, span);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)(total - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)frames.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x0C..], (uint)frames.Max(frame => frame.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x10..], (uint)frames.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x14..], 8);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x18..], 8);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x1C..], dividend);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x20..], divisor);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x24..], flags);
        BinaryPrimitives.WriteUInt32LittleEndian(span[0x28..], (uint)audioTracks);
        for (var track = 0; track < audioTracks; track++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[(0x2C + track * 4)..], 1 << 16);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(0x2C + audioTracks * 4 + track * 4)..], descriptor);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(0x2C + audioTracks * 8 + track * 4)..], 0);
        }

        var offset = firstFrame;
        for (var index = 0; index < frames.Count; index++)
        {
            var entry = (uint)offset | (Array.IndexOf(keys, index) >= 0 ? 1u : 0u);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(tableStart + index * 4)..], entry);
            frames[index].AsSpan().CopyTo(span[offset..]);
            offset += frames[index].Length;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(span[(tableStart + frames.Count * 4)..], (uint)total);
        return file;
    }

    /// <summary>
    ///     One 8x8 plane coded as a single FILL block: 23 tree headers of code book 0, block types "all the same" 6,
    ///     sub-block types retired, colors "all the same" with the high nibble first, the other six bundles retired.
    ///     The plane is 8 pixels wide, so bundle 1's count is 9 bits and the rest are 10.
    /// </summary>
    private static byte[] FillPlane(byte color)
    {
        var writer = new BitWriter();
        for (var tree = 0; tree < 23; tree++)
        {
            writer.Write(0, 4);
        }

        writer.Write(1, 10);
        writer.Write(1, 1);
        writer.Write(6, 4);
        writer.Write(0, 9);
        writer.Write(1, 10);
        writer.Write(1, 1);
        writer.Write((uint)(color >> 4), 4);
        writer.Write((uint)(color & 0x0F), 4);
        for (var bundle = 0; bundle < 6; bundle++)
        {
            writer.Write(0, 10);
        }

        return writer.ToWordAlignedArray();
    }

    /// <summary>An LSB-first bit writer, the inverse of the format's reader, padded to whole 32-bit words.</summary>
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bitCount;

        /// <summary>Appends the low <paramref name="bits" /> bits of <paramref name="value" />, least significant first.</summary>
        internal void Write(uint value, int bits)
        {
            for (var bit = 0; bit < bits; bit++)
            {
                var index = _bitCount >> 3;
                if (index >= _bytes.Count)
                {
                    _bytes.Add(0);
                }

                if (((value >> bit) & 1) != 0)
                {
                    _bytes[index] |= (byte)(1 << (_bitCount & 7));
                }

                _bitCount++;
            }
        }

        /// <summary>Pads to a whole 32-bit word, which is all the reader ever fetches.</summary>
        internal byte[] ToWordAlignedArray()
        {
            while ((_bitCount & 31) != 0)
            {
                Write(0, 1);
            }

            return [.. _bytes];
        }
    }
}
