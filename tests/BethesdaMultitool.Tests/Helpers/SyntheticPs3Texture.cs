using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Hand-laid PC DDS files and New Vegas PlayStation 3 containers (mark <c>3PZO</c>) made from them, written from
///     the layout the PS3-3PZO reports measured (TestOutput/matrix-plan-20261116/PS3-3PZO, re/REPORT.md and
///     verify/VERIFY.md) without any BMT code: the mark, three tag bytes, the version byte 4, the DDS magic and its
///     124-byte header as 32 big-endian words, a big-endian split (stream 0's compressed length, or 0), then the zlib
///     streams; with two streams stream 0 holds mip levels 1 and smaller and stream 1 the top level. A test compares
///     the reader's rebuild with the DDS it built the container from, never with the reader's own output.
/// </summary>
internal static class SyntheticPs3Texture
{
    /// <summary>The size of the container's fixed part before the first stream.</summary>
    public const int HeaderBytes = 0x8C;

    /// <summary>The offset of the big-endian split word.</summary>
    public const int SplitOffset = 0x88;

    /// <summary>
    ///     A PC DDS with a FourCC format (DXT1, DXT3, DXT5, or any other four letters for a refusal): magic, header,
    ///     payload. A <paramref name="mipCount" /> of 0 writes neither the MIPMAPCOUNT flag nor a count, as the build's
    ///     1,842 single-level textures do; <paramref name="flagCount" /> false writes the count without the flag.
    /// </summary>
    public static byte[] FourCc(string fourCc, int width, int height, int mipCount, byte[] payload,
        bool flagCount = true, uint caps2 = 0)
    {
        var header = Header(width, height, mipCount, flagCount, caps2);
        Write(header, 80, 0x4);
        Encoding.ASCII.GetBytes(fourCc).CopyTo(header, 84);
        return [.. header, .. payload];
    }

    /// <summary>
    ///     A PC DDS of uncompressed RGB: 24 bits (masks FF0000, FF00, FF) or 32 bits (plus alpha FF000000).
    /// </summary>
    public static byte[] Rgb(int bits, int width, int height, int mipCount, byte[] payload)
    {
        var header = Header(width, height, mipCount, true, 0);
        Write(header, 80, bits == 32 ? 0x41u : 0x40u);
        Write(header, 88, (uint)bits);
        Write(header, 92, 0x00FF0000);
        Write(header, 96, 0x0000FF00);
        Write(header, 100, 0x000000FF);
        Write(header, 104, bits == 32 ? 0xFF000000 : 0);
        return [.. header, .. payload];
    }

    /// <summary>The bytes of one block-compressed level, a level smaller than a block padded to one block.</summary>
    public static int BlockLevelBytes(int width, int height, int blockBytes) =>
        Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * blockBytes;

    /// <summary>The bytes of a whole block-compressed chain of <paramref name="levels" /> levels.</summary>
    public static int BlockChainBytes(int width, int height, int levels, int blockBytes)
    {
        var total = 0;
        for (var level = 0; level < levels; level++)
        {
            total += BlockLevelBytes(Math.Max(1, width >> level), Math.Max(1, height >> level), blockBytes);
        }

        return total;
    }

    /// <summary>
    ///     Bytes that differ from position to position and from seed to seed, so every level is distinct.
    /// </summary>
    public static byte[] Stamped(int length, int seed)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 37) + (i >> 8) + seed);
        }

        return bytes;
    }

    /// <summary>
    ///     The container of a PC DDS. With <paramref name="twoStreams" />, stream 0 is the payload after the top level
    ///     and stream 1 the top level (<paramref name="topLevelBytes" /> long); else one stream holds the payload.
    /// </summary>
    /// <param name="dds">The PC DDS (128-byte header, then the payload).</param>
    /// <param name="topLevelBytes">The top level's size, for two streams.</param>
    /// <param name="twoStreams">Whether to split the chain into two streams.</param>
    /// <param name="version">The byte at offset 7 (4 in every shipped container).</param>
    /// <param name="swapHeader">
    ///     False leaves the header little-endian: the near miss of a reader that forgets the swap.
    /// </param>
    public static byte[] Container(byte[] dds, int topLevelBytes = 0, bool twoStreams = false, byte version = 4,
        bool swapHeader = true)
    {
        var header = new byte[HeaderBytes];
        "3PZO"u8.CopyTo(header);
        header[4] = 0x01;
        header[7] = version;
        for (var word = 0; word < 32; word++)
        {
            var value = BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(word * 4));
            if (swapHeader)
            {
                BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(8 + (word * 4)), value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8 + (word * 4)), value);
            }
        }

        if (!twoStreams)
        {
            return [.. header, .. Zlib(dds.AsSpan(128))];
        }

        var stream0 = Zlib(dds.AsSpan(128 + topLevelBytes));
        var stream1 = Zlib(dds.AsSpan(128, topLevelBytes));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(SplitOffset), (uint)stream0.Length);
        return [.. header, .. stream0, .. stream1];
    }

    /// <summary>A zlib stream (RFC 1950) of the data.</summary>
    public static byte[] Zlib(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>
    ///     Overwrites one big-endian word of a container (its offset counted from the container's start).
    /// </summary>
    public static byte[] WithWord(byte[] container, int offset, uint value)
    {
        var copy = container.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset), value);
        return copy;
    }

    private static byte[] Header(int width, int height, int mipCount, bool flagCount, uint caps2)
    {
        var header = new byte[128];
        "DDS "u8.CopyTo(header);
        Write(header, 4, 124);
        Write(header, 8, 0x1u | 0x2u | 0x4u | 0x1000u | (mipCount > 0 && flagCount ? 0x20000u : 0u));
        Write(header, 12, (uint)height);
        Write(header, 16, (uint)width);
        Write(header, 28, (uint)mipCount);
        Write(header, 76, 32);
        Write(header, 108, 0x1000u | (mipCount > 1 ? 0x400008u : 0u));
        Write(header, 112, caps2);
        return header;
    }

    private static void Write(byte[] buffer, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), value);
}
