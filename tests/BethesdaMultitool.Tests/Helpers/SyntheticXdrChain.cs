using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Builds engine-valid 3XDR files from KNOWN mip chains for the DDX gate tests: the BMT-side equivalent of
///     DDXConv's <c>DDXConv.Tests/Support/SyntheticXdrChain.cs</c> (internal to that project, which this one does not
///     reference). Every level is tiled into its slot of the GPU footprint with this file's own transcription of the
///     decompiled Xenon addressing (<see cref="TiledOffset" />, <see cref="TailLevelOffsetBlocks" />), the footprint is
///     gathered into the stream through this file's own copy of the engine's rectangle table
///     (<c>NiXenonSourceTextureData::pTextureTileRectsA</c> at 0x83257734 in the MemDebug XEX), and the header carries
///     every field DDXConv's guards read, as the retail files do. Nothing here comes from DDXConv's code, so a chain
///     that comes back equal to the known mips was decoded, not echoed.
/// </summary>
internal static class SyntheticXdrChain
{
    private const int HeaderSize = 0x44;
    private const int SlotPitchBlocks = 32;

    private static readonly Rect[][] Dxt1Rows =
    [
        [new(0, 0, 128, 8), new(128, 16, 128, 8)],
        [new(0, 0, 64, 8)],
        [new(0, 0, 64, 4)]
    ];

    private static readonly Rect[][] DxnRows =
    [
        [new(0, 0, 128, 8), new(0, 16, 128, 8), new(128, 32, 128, 8), new(128, 48, 128, 8)],
        [new(0, 0, 64, 8), new(0, 16, 64, 8)],
        [new(0, 0, 64, 8)]
    ];

    private static readonly Rect[][] Dxt35Rows =
    [
        [
            new(0, 0, 128, 4), new(256, 0, 128, 4), new(0, 8, 128, 4), new(256, 8, 128, 4),
            new(128, 16, 128, 4), new(384, 16, 128, 4), new(128, 24, 128, 4), new(384, 24, 128, 4)
        ],
        [new(0, 0, 64, 4), new(256, 0, 64, 4), new(0, 8, 64, 4), new(256, 8, 64, 4)],
        [new(0, 0, 64, 4), new(256, 0, 64, 4)]
    ];

    /// <summary>One rectangle of the engine's table: rows of bytes at a byte column and row of the slot.</summary>
    private readonly record struct Rect(int X, int Y, int Wide, int Rows);

    /// <summary>
    ///     A complete 3XDR of <paramref name="size" /> x <paramref name="size" /> texels declaring
    ///     <paramref name="levels" /> levels (1, or the full chain: 7 for 64, 6 for 32), whose stream is the known
    ///     <paramref name="mips" /> tiled and gathered the engine's way.
    /// </summary>
    /// <param name="format">DXT1 (0x52), DXT3 (0x53), DXT5 (0x54) or ATI2 (0x71).</param>
    /// <param name="size">32 or 64.</param>
    /// <param name="levels">The declared level count.</param>
    /// <param name="mips">The known mips in PC block order, level 0 first.</param>
    /// <param name="reverseTail">Reverse the tail slot's 32 stored blocks, which puts data in its 9 padding blocks.</param>
    /// <param name="mutateHeader">The last word on the 0x44 header bytes.</param>
    public static byte[] Build(byte format, int size, int levels, out byte[][] mips, bool reverseTail = false,
        Action<byte[]>? mutateHeader = null)
    {
        var row = RowOf(format);
        var blockBytes = format is SyntheticDdxFiles.Dxt1 or SyntheticDdxFiles.Ati1 ? 8 : 16;
        var advance = row == 1 ? 8192 : 16384;
        mips = StampedMips(size, levels, blockBytes);
        var footprint = Footprint(mips, size, levels, blockBytes, advance);
        var stream = Gather(footprint, row, size, levels);
        if (reverseTail)
        {
            ReverseTailBlocks(stream, row, blockBytes);
        }

        using var payload = new MemoryStream();
        SyntheticDdxFiles.WriteStream(payload, stream);
        var header = Header(format, size, levels, footprint.Length, (int)payload.Length, advance);
        mutateHeader?.Invoke(header);
        return [.. header, .. payload.ToArray()];
    }

    /// <summary>
    ///     <c>XGAddress2DTiledOffset</c> (the 2026-09-29 decompile, <c>3xdr_decompiled.txt</c> lines 10308-10320),
    ///     in elements: the tiled position of block (x, y) in a surface of the given block pitch.
    /// </summary>
    internal static int TiledOffset(int x, int y, int pitch, int elementBytes)
    {
        var k = 31 - int.LeadingZeroCount(elementBytes);
        var micro = (((y & 6) * 4) + (x & 7)) << k;
        var off = ((((pitch + 0x1F) >> 5) * (y >> 5) + (x >> 5)) << (k + 7))
                  + (((y & 1) * 8 + (micro & 0xFFFFFF0)) * 2)
                  + ((y & 8) << (k + 3))
                  + (micro & 0xF);
        var res = ((((y & 0x10) * 0x10 + (off & 0x7FFFE00)) * 2 + (off & 0x1C0)) * 4)
                  + ((((y & 0x7FFFFF8) * 2 + x) & 0x18) * 8)
                  + (off & 0x3F);
        return res >> k;
    }

    /// <summary>
    ///     <c>D3D::GetMipTailLevelOffsetCoords</c> (lines 11578-11620) in 4x4-block units for a square tail of 16
    ///     texels: level 0 at (4,0), 1 at (2,0), 2 at (1,0), 3 at (0,2), 4 at (0,1).
    /// </summary>
    internal static (int X, int Y) TailLevelOffsetBlocks(int level, int tailWidth, int tailHeight)
    {
        var wide = CeilLog2(tailHeight) < CeilLog2(tailWidth);
        int offX = 0, offY = 0;
        if (level < 3)
        {
            var v = 16 >> level;
            if (wide)
            {
                offY = v;
            }
            else
            {
                offX = v;
            }
        }
        else
        {
            var wp = 1 << CeilLog2(tailWidth);
            var hp = 1 << CeilLog2(tailHeight);
            if (wide)
            {
                offX = wp >> (level - 2);
            }
            else
            {
                offY = hp >> (level - 2);
            }
        }

        return (offX / 4, offY / 4);
    }

    private static int CeilLog2(int value)
    {
        return value <= 1 ? 0 : 32 - int.LeadingZeroCount(value - 1);
    }

    private static int RowOf(byte format)
    {
        return format switch
        {
            SyntheticDdxFiles.Dxt1 => 1,
            SyntheticDdxFiles.Ati2 => 2,
            SyntheticDdxFiles.Dxt3 or SyntheticDdxFiles.Dxt5 => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "no engine table row")
        };
    }

    private static Rect[][] RowRects(int row)
    {
        return row switch
        {
            1 => Dxt1Rows,
            2 => DxnRows,
            _ => Dxt35Rows
        };
    }

    /// <summary>Known mips: block i of level L carries the words (L + 1) and (i + 1), so none is zero and no two are equal.</summary>
    private static byte[][] StampedMips(int size, int levels, int blockBytes)
    {
        var mips = new byte[levels][];
        for (var level = 0; level < levels; level++)
        {
            var side = Math.Max(1, (Math.Max(1, size >> level) + 3) / 4);
            var data = new byte[side * side * blockBytes];
            for (var i = 0; i < side * side; i++)
            {
                for (var b = 0; b < blockBytes; b += 4)
                {
                    data[i * blockBytes + b] = (byte)(level + 1);
                    data[i * blockBytes + b + 1] = (byte)(0x40 + level);
                    data[i * blockBytes + b + 2] = (byte)(i + 1);
                    data[i * blockBytes + b + 3] = (byte)((i + 1) >> 8);
                }
            }

            mips[level] = data;
        }

        return mips;
    }

    /// <summary>
    ///     The GPU footprint the engine builds: the k-th slot it scatters sits at k x advance; mip 0 in the first,
    ///     the 32-texel level of a 64 in the second, the tail levels in the last at their tail origins. Every block is
    ///     stored in the GPU's 8in16 byte order, which the untile swaps back.
    /// </summary>
    private static byte[] Footprint(byte[][] mips, int size, int levels, int blockBytes, int advance)
    {
        var slots = levels < 2 ? 1 : size == 64 ? 3 : 2;
        var footprint = new byte[slots * advance];
        var tailBase = size == 64 ? 2 : 1;
        for (var level = 0; level < levels; level++)
        {
            int slotOffset, ox = 0, oy = 0;
            if (level < tailBase)
            {
                slotOffset = level * advance;
            }
            else
            {
                slotOffset = (slots - 1) * advance;
                (ox, oy) = TailLevelOffsetBlocks(level - tailBase, 16, 16);
            }

            var side = Math.Max(1, (Math.Max(1, size >> level) + 3) / 4);
            for (var by = 0; by < side; by++)
            {
                for (var bx = 0; bx < side; bx++)
                {
                    var destination = slotOffset + TiledOffset(ox + bx, oy + by, SlotPitchBlocks, blockBytes) * blockBytes;
                    var source = (by * side + bx) * blockBytes;
                    for (var b = 0; b < blockBytes; b += 2)
                    {
                        footprint[destination + b] = mips[level][source + b + 1];
                        footprint[destination + b + 1] = mips[level][source + b];
                    }
                }
            }
        }

        return footprint;
    }

    /// <summary>The inverse of the loader's <c>memblt</c>: the slots' rectangles in table order, row by row.</summary>
    private static byte[] Gather(byte[] footprint, int row, int size, int levels)
    {
        var rects = RowRects(row);
        var pitch = row == 3 ? 512 : 256;
        var advance = row == 1 ? 8192 : 16384;
        var start = size == 32 ? 1 : 0;
        var end = levels < 2 ? start + 1 : 3;
        using var stream = new MemoryStream();
        var slotOffset = 0;
        for (var slot = start; slot < end; slot++)
        {
            foreach (var rect in rects[slot])
            {
                for (var line = 0; line < rect.Rows; line++)
                {
                    stream.Write(footprint, slotOffset + (rect.Y + line) * pitch + rect.X, rect.Wide);
                }
            }

            slotOffset += advance;
        }

        return stream.ToArray();
    }

    private static void ReverseTailBlocks(byte[] stream, int row, int blockBytes)
    {
        var tailBytes = RowRects(row)[2].Sum(rect => rect.Wide * rect.Rows);
        var blocks = tailBytes / blockBytes;
        var tail = stream.Length - tailBytes;
        Span<byte> swap = stackalloc byte[16];
        var temp = swap[..blockBytes];
        for (var i = 0; i < blocks / 2; i++)
        {
            var low = stream.AsSpan(tail + i * blockBytes, blockBytes);
            var high = stream.AsSpan(tail + (blocks - 1 - i) * blockBytes, blockBytes);
            low.CopyTo(temp);
            high.CopyTo(low);
            temp.CopyTo(high);
        }
    }

    /// <summary>
    ///     The header as the retail files carry it: version 4 big-endian at 6, fetch dword 0 tiled with a 32-block
    ///     pitch, dword 1 the format (8in16 endian field, BaseAddress 0), dword 2 the size, dword 4 mip-max, dword 5
    ///     2D + packed mips + MipAddress one slot on when there is a chain, the footprint size at 0x3C and the whole
    ///     payload's size at 0x40.
    /// </summary>
    private static byte[] Header(byte format, int size, int levels, int footprintBytes, int payloadBytes, int advance)
    {
        var header = new byte[HeaderSize];
        header[0] = (byte)'3';
        header[1] = (byte)'X';
        header[2] = (byte)'D';
        header[3] = (byte)'R';
        header[7] = 4;
        WriteBigEndian(header, 0x08, 3);
        WriteBigEndian(header, 0x24, 0x81000002);
        WriteBigEndian(header, 0x28, format);
        WriteBigEndian(header, 0x2C, (uint)((size - 1) | ((size - 1) << 13)));
        WriteBigEndian(header, 0x34, (uint)((levels - 1) << 6));
        var mipAddress = levels > 1 ? (uint)(advance >> 12) << 12 : 0u;
        WriteBigEndian(header, 0x38, (1u << 9) | (1u << 11) | mipAddress);
        WriteBigEndian(header, 0x3C, (uint)footprintBytes);
        WriteBigEndian(header, 0x40, (uint)payloadBytes);
        return header;
    }

    private static void WriteBigEndian(byte[] buffer, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(offset), value);
    }
}
