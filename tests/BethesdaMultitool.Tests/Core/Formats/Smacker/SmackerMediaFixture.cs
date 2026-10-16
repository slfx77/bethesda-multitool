// ORIGINAL CLEAN-ROOM TEST FIXTURE for the ORIGINAL CLEAN-ROOM Smacker decoder. The bits are laid down field by field
// from the specification as SmackerDecoderTests lays them; NO FFmpeg- or libav-derived code or other third-party
// Smacker implementation was consulted.

using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Smacker;

/// <summary>
///     Builds tiny 4x4 Smacker movies of one solid block in palette index 5, so a frame's color is whatever its palette
///     chunk last set entry 5 to, and any audio chunk the test supplies for track 0.
/// </summary>
/// <remarks>
///     The TYPE tree is a single leaf 0x0503 (solid, run 1, color 5) and the other three trees are absent, so the video
///     chunk is empty. A palette chunk keeps entries 0 to 4, sets entry 5 from three 6-bit components and keeps the other
///     250, so its color is the executable's ramp at those components (0x41 at 16, 0x82 at 32, 0xC3 at 48, 0xFF at 63).
///     A frame with an entry 0 color sets entry 0 too and keeps entries 1 to 4, so the lines a black-line interlaced
///     movie never writes show that color rather than black.
/// </remarks>
internal static class SmackerMediaFixture
{
    /// <summary>Raw (uncompressed) 8-bit mono at 1,000 Hz: present (bit 30) and the rate.</summary>
    internal const uint RawMono8 = 0x4000_03E8;

    /// <summary>Huffman/DPCM 8-bit mono at 1,000 Hz: compressed (bit 31), present (bit 30) and the rate.</summary>
    internal const uint CompressedMono8 = 0xC000_03E8;

    /// <summary>Huffman/DPCM 8-bit STEREO at 1,000 Hz (bit 28 set).</summary>
    internal const uint CompressedStereo8 = 0xD000_03E8;

    /// <summary>Raw 16-bit (bit 29) stereo (bit 28) at 1,000 Hz.</summary>
    internal const uint RawStereo16 = 0x7000_03E8;

    /// <summary>Builds the movie.</summary>
    /// <param name="frames">
    ///     Each frame's optional palette color (6-bit components for entry 5, and optionally entry 0) and optional audio
    ///     chunk.
    /// </param>
    /// <param name="audioDescriptor">Track 0's header descriptor, or 0 for no audio.</param>
    /// <param name="rateField">The signed frame-rate field.</param>
    /// <param name="flags">The header flags (2 = Y-interlaced, 4 = Y-doubled).</param>
    /// <param name="magic">The four-character magic.</param>
    /// <returns>The whole file.</returns>
    internal static byte[] Create(SmackerFixtureFrame[] frames, uint audioDescriptor, int rateField = 100, uint flags = 0,
        string magic = "SMK2")
    {
        var trees = Trees();
        var data = new List<byte[]>();
        foreach (var frame in frames)
        {
            var bytes = new List<byte>();
            if (frame.PaletteColor is { } color)
            {
                bytes.AddRange(Palette(color, frame.EntryZeroColor));
            }

            if (frame.AudioChunk is { } chunk)
            {
                bytes.AddRange(chunk);
            }

            if (bytes.Count % 4 != 0)
            {
                throw new ArgumentException("A Smacker frame must be whole 4-byte units.", nameof(frames));
            }

            data.Add([.. bytes]);
        }

        var header = new byte[104];
        _ = System.Text.Encoding.ASCII.GetBytes(magic, header);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 4);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), frames.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), rateField);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), (uint)data.Max(frame => frame.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(52), (uint)trees.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(72), audioDescriptor);
        var sizes = new byte[frames.Length * 4];
        var types = new byte[frames.Length];
        for (var index = 0; index < frames.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(sizes.AsSpan(index * 4), (uint)data[index].Length);
            types[index] = (byte)((frames[index].PaletteColor is null ? 0 : 1) | (frames[index].AudioChunk is null ? 0 : 2));
        }

        return [.. header, .. sizes, .. types, .. trees, .. data.SelectMany(frame => frame)];
    }

    /// <summary>A raw audio chunk: its u32 length (counting itself) then the PCM verbatim.</summary>
    /// <param name="pcm">Whole sample frames; the chunk must come out whole 4-byte units.</param>
    /// <returns>The chunk.</returns>
    internal static byte[] RawChunk(byte[] pcm)
    {
        var chunk = new byte[4 + pcm.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(chunk, (uint)chunk.Length);
        pcm.AsSpan().CopyTo(chunk.AsSpan(4));
        return chunk;
    }

    /// <summary>
    ///     A compressed chunk: u32 length, u32 unpacked count, then data-present, the layout bits, one single-leaf 8-bit tree
    ///     per channel holding the delta, the base sample(s) as raw bytes (right channel first for stereo) and no delta bits,
    ///     padded to whole 4-byte units. Output: base, base + delta, base + 2 x delta, ... per channel, wrapping in 8 bits.
    /// </summary>
    /// <param name="baseSample">The first sample of every channel.</param>
    /// <param name="delta">Each later sample's delta.</param>
    /// <param name="frames">The sample frames the chunk declares.</param>
    /// <param name="stereo">Whether the chunk's own layout bit says stereo.</param>
    /// <returns>The chunk.</returns>
    internal static byte[] CompressedChunk(byte baseSample, byte delta, int frames, bool stereo)
    {
        var writer = new BitWriter();
        writer.Write(1, 1);
        writer.Write(stereo ? 1u : 0u, 1);
        writer.Write(0, 1);
        for (var channel = 0; channel < (stereo ? 2 : 1); channel++)
        {
            writer.Write(1, 1);
            writer.Write(0, 1);
            writer.Write(delta, 8);
            writer.Write(0, 1);
        }

        for (var channel = 0; channel < (stereo ? 2 : 1); channel++)
        {
            writer.Write(baseSample, 8);
        }

        var bits = writer.ToArray();
        var length = (8 + bits.Length + 3) / 4 * 4;
        var chunk = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(chunk, (uint)length);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)(frames * (stereo ? 2 : 1)));
        bits.AsSpan().CopyTo(chunk.AsSpan(8));
        return chunk;
    }

    /// <summary>MMAP, MCLR and FULL absent; TYPE a single leaf 0x0503 (low tree leaf 0x03, high tree leaf 0x05).</summary>
    private static byte[] Trees()
    {
        var writer = new BitWriter();
        writer.Write(0, 1);
        writer.Write(0, 1);
        writer.Write(0, 1);
        writer.Write(1, 1);
        Leaf(writer, 0x03);
        Leaf(writer, 0x05);
        writer.Write(0xFFFF, 16);
        writer.Write(0xFFFE, 16);
        writer.Write(0xFFFD, 16);
        writer.Write(0, 1);
        writer.Write(0, 1);
        return writer.ToArray();
    }

    /// <summary>An 8-bit tree with one leaf: present, leaf, the value, end.</summary>
    private static void Leaf(BitWriter writer, byte value)
    {
        writer.Write(1, 1);
        writer.Write(0, 1);
        writer.Write(value, 8);
        writer.Write(0, 1);
    }

    /// <summary>
    ///     Keep 5 (0x84), entry 5 explicit, keep 128 (0xFF) and 122 (0xF9): seven bytes padded to two units. With an entry 0
    ///     color: entry 0 explicit, keep 4 (0x83), entry 5, keep 128 and 122: ten bytes padded to three units.
    /// </summary>
    private static byte[] Palette(byte[] color, byte[]? entryZero) => entryZero is null
        ? [2, 0x84, color[0], color[1], color[2], 0xFF, 0xF9, 0]
        : [3, entryZero[0], entryZero[1], entryZero[2], 0x83, color[0], color[1], color[2], 0xFF, 0xF9, 0, 0];

    /// <summary>An LSB-first bit writer, the inverse of the format's reader.</summary>
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bit;

        /// <summary>Appends the low <paramref name="count" /> bits of <paramref name="value" />, least significant first.</summary>
        internal void Write(uint value, int count)
        {
            for (var index = 0; index < count; index++)
            {
                if (_bit == 0)
                {
                    _bytes.Add(0);
                }

                if (((value >> index) & 1) != 0)
                {
                    _bytes[^1] |= (byte)(1 << _bit);
                }

                _bit = (_bit + 1) & 7;
            }
        }

        /// <summary>The bits written so far, padded to whole bytes.</summary>
        internal byte[] ToArray() => [.. _bytes];
    }
}
