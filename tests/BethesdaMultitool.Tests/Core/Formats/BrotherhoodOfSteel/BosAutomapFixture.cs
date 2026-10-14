using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Hand-built Brotherhood of Steel automaps (docs/formats/bos-level-worlds.md 13.4; the V-PSMT4 verifier's brief), written
///     from an index raster and a palette by code of its own: no production writer or table produces any byte of them.
/// </summary>
/// <remarks>
///     <para>
///         <b>PS2.</b> The header (+0 w, +2 h, +4 the GS allocation 32 (TBW / 2) ceil(h / 128) + 5, +6 the GIF qwords, +8
///         flags 0x2450, +0xC TEX0's low word TBW | 0x14 &lt;&lt; 6 | TW &lt;&lt; 12 | TH &lt;&lt; 16 | TCC 1 &lt;&lt; 20,
///         +0x10 the GIF offset), then at the GIF offset: an A+D packet of four registers (BITBLTBUF DBW 1 DPSM 0, TRXPOS 0,
///         TRXREG 8 x 2, TRXDIR 0) and the 64-byte CLUT image; an A+D packet of three (BITBLTBUF, TRXREG, TRXDIR) and the
///         texel image, split over two IMAGE packets when asked. So the two BITBLTBUF writes sit at GIF +0x10 and +0xB0, as
///         on every retail automap.
///     </para>
///     <para>
///         <b>Direct</b> texels: the indices as one PSMT4 raster stream, low nibble first, padded with zero to whole
///         qwords. <b>Swizzled</b> texels: the GS memory model of the public GS User's Manual ("Local Memory"), written here
///         from the V-PSMT4 investigator's section 2.1: each texel is stored at its PSMT4 nibble address with TEX0's TBW,
///         then the PSMCT32 rectangle 64 DBW x 32 ceil(h / 128) (DBW = TBW / 2) is read back word by word through PSMCT32
///         addressing in raster order, which is what the game uploads. The decoder under test uses the investigator's closed
///         form instead, so a decode that matches is two derivations agreeing, as the verifier found on all 44 retail levels.
///     </para>
/// </remarks>
internal static class BosAutomapFixture
{
    /// <summary>The PS2 automap flags.</summary>
    public const ushort Flags = 0x2450;

    private static readonly int[,] Ct32Block =
    {
        { 0, 1, 4, 5, 16, 17, 20, 21 },
        { 2, 3, 6, 7, 18, 19, 22, 23 },
        { 8, 9, 12, 13, 24, 25, 28, 29 },
        { 10, 11, 14, 15, 26, 27, 30, 31 }
    };

    private static readonly int[,] Ct32ColumnWord =
    {
        { 0, 1, 4, 5, 8, 9, 12, 13 },
        { 2, 3, 6, 7, 10, 11, 14, 15 }
    };

    private static readonly int[,] T4Block =
    {
        { 0, 2, 8, 10 },
        { 1, 3, 9, 11 },
        { 4, 6, 12, 14 },
        { 5, 7, 13, 15 },
        { 16, 18, 24, 26 },
        { 17, 19, 25, 27 },
        { 20, 22, 28, 30 },
        { 21, 23, 29, 31 }
    };

    /// <summary>TEX0 TBW for a width: 2 ceil(w / 128).</summary>
    /// <param name="width">The width in texels.</param>
    /// <returns>TBW.</returns>
    public static int TextureBufferWidth(int width)
    {
        return 2 * ((width + 127) / 128);
    }

    /// <summary>A direct (PSMT4 transfer) PS2 automap.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="indices">Row-major indices, 0..15.</param>
    /// <param name="clut">16 entries, <c>R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24</c>.</param>
    /// <param name="gifOffset">The GIF offset, 0x40 or 0x80.</param>
    /// <returns>The automap bytes.</returns>
    public static byte[] Direct(int width, int height, byte[] indices, uint[] clut, int gifOffset = 0x80)
    {
        var tbw = TextureBufferWidth(width);
        var stream = new byte[16 * ((width * height + 31) / 32)];
        for (var k = 0; k < width * height; k++)
        {
            stream[k >> 1] |= (byte)((indices[k] & 0xF) << (4 * (k & 1)));
        }

        return Build(width, height, clut, gifOffset, new TexelUpload(BitbltDirect(tbw), width, height, stream), 0);
    }

    /// <summary>A swizzled (PSMCT32 page image) PS2 automap, its texels written through the GS model.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="indices">Row-major indices, 0..15.</param>
    /// <param name="clut">16 entries.</param>
    /// <param name="firstPacketQwords">The qwords of the first texel IMAGE packet, or 0 for one packet.</param>
    /// <param name="gifOffset">The GIF offset.</param>
    /// <returns>The automap bytes.</returns>
    public static byte[] Swizzled(int width, int height, byte[] indices, uint[] clut, int firstPacketQwords,
        int gifOffset = 0x40)
    {
        var dbw = TextureBufferWidth(width) / 2;
        var upload = new TexelUpload((ulong)dbw << 48, 64 * dbw, 32 * ((height + 127) / 128),
            SwizzledTexels(width, height, indices));
        return Build(width, height, clut, gifOffset, upload, firstPacketQwords);
    }

    /// <summary>
    ///     The texel data a swizzled automap uploads: each texel written at its PSMT4 nibble address, the PSMCT32 rectangle
    ///     64 DBW x 32 ceil(h / 128) read back in raster order, little-endian words.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="indices">Row-major indices, 0..15.</param>
    /// <returns>The IMAGE data, 4 RRW RRH bytes.</returns>
    public static byte[] SwizzledTexels(int width, int height, byte[] indices)
    {
        var tbw = TextureBufferWidth(width);
        var dbw = tbw / 2;
        var rrw = 64 * dbw;
        var rrh = 32 * ((height + 127) / 128);
        var memory = new uint[rrw * rrh];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                var address = Psmt4NibbleAddress(u, v, tbw);
                var shift = 4 * (address & 7);
                memory[address >> 3] |= (uint)(indices[v * width + u] & 0xF) << shift;
            }
        }

        var data = new byte[4 * rrw * rrh];
        for (var y = 0; y < rrh; y++)
        {
            for (var x = 0; x < rrw; x++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4 * (y * rrw + x)),
                    memory[Psmct32WordAddress(x, y, dbw)]);
            }
        }

        return data;
    }

    /// <summary>An Xbox automap: a P8 texture, header (w, h, flags 0xC454, data offset 0x38), palette, indices.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="indices">Row-major indices.</param>
    /// <param name="palette">256 entries, stored R, G, B, A.</param>
    /// <returns>The automap bytes.</returns>
    public static byte[] Xbox(int width, int height, byte[] indices, uint[] palette)
    {
        var b = new byte[0x38 + 1024 + width * height];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)height);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 0xC454);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x38);
        for (var i = 0; i < 256; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x38 + 4 * i), palette[i]);
        }

        indices.CopyTo(b, 0x38 + 1024);
        return b;
    }

    /// <summary>Where the texel transfer's BITBLTBUF data sits, from the automap's start.</summary>
    /// <param name="gifOffset">The GIF offset.</param>
    /// <returns>gif + 0xB0.</returns>
    public static int TexelBitbltbuf(int gifOffset)
    {
        return gifOffset + 0xB0;
    }

    /// <summary>
    ///     PSMT4 nibble address of texel (u, v) in a buffer TBW 64-texel units wide (TBW / 2 pages of 128 x 128): page, the
    ///     4 x 8 block grid of the PSMCT16 arrangement, column c = (v &gt;&gt; 2) &amp; 3 and row r = v &amp; 3, the PSMCT32
    ///     column word moved 8 words when (r &gt;&gt; 1) differs from (c &amp; 1), nibble 2 ((u &gt;&gt; 3) &amp; 3) + (r &gt;&gt; 1).
    /// </summary>
    /// <param name="u">The column.</param>
    /// <param name="v">The row.</param>
    /// <param name="tbw">TBW.</param>
    /// <returns>The nibble address: word = address &gt;&gt; 3, nibble = address &amp; 7.</returns>
    public static int Psmt4NibbleAddress(int u, int v, int tbw)
    {
        var page = (v >> 7) * (tbw / 2) + (u >> 7);
        var block = T4Block[(v >> 4) & 7, (u >> 5) & 3];
        var column = (v >> 2) & 3;
        var row = v & 3;
        var word = Ct32ColumnWord[row & 1, u & 7] ^ (((row >> 1) ^ (column & 1)) == 1 ? 8 : 0);
        var nibble = 2 * ((u >> 3) & 3) + (row >> 1);
        return 8 * (2048 * page + 64 * block + 16 * column + word) + nibble;
    }

    /// <summary>PSMCT32 word address of pixel (x, y) in a buffer BW pages (64 pixels) wide.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="bw">The buffer width in pages.</param>
    /// <returns>The word address.</returns>
    public static int Psmct32WordAddress(int x, int y, int bw)
    {
        var page = (y >> 5) * bw + (x >> 6);
        return 2048 * page + 64 * Ct32Block[(y >> 3) & 3, (x >> 3) & 7] + 16 * ((y >> 1) & 3) +
               Ct32ColumnWord[y & 1, x & 7];
    }

    /// <summary>A GIF tag: NLOOP, FLG, NREG and the REGS word.</summary>
    public static (ulong Low, ulong High) Tag(int loops, int format, int registers, ulong regs)
    {
        return ((uint)loops | ((ulong)(uint)format << 58) | ((ulong)(uint)registers << 60), regs);
    }

    private static ulong BitbltDirect(int tbw)
    {
        return (0x14UL << 56) | ((ulong)tbw << 48);
    }

    private static byte[] Build(int width, int height, uint[] clut, int gifOffset, TexelUpload upload,
        int firstPacketQwords)
    {
        var gif = new List<byte>();
        AddTag(gif, Tag(4, 0, 1, 0xE));
        AddWrite(gif, 0x50, 1UL << 48);
        AddWrite(gif, 0x51, 0);
        AddWrite(gif, 0x52, 8UL | (2UL << 32));
        AddWrite(gif, 0x53, 0);
        AddTag(gif, Tag(4, 2, 0, 0));
        foreach (var color in clut)
        {
            var word = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(word, color);
            gif.AddRange(word);
        }

        AddTag(gif, Tag(3, 0, 1, 0xE));
        AddWrite(gif, 0x50, upload.Bitblt);
        AddWrite(gif, 0x52, (uint)upload.TransferWidth | ((ulong)(uint)upload.TransferHeight << 32));
        AddWrite(gif, 0x53, 0);
        var texels = upload.Data;
        var total = texels.Length / 16;
        var first = firstPacketQwords > 0 && firstPacketQwords < total ? firstPacketQwords : total;
        AddTag(gif, Tag(first, 2, 0, 0));
        gif.AddRange(texels.AsSpan(0, 16 * first).ToArray());
        if (first < total)
        {
            AddTag(gif, Tag(total - first, 2, 0, 0));
            gif.AddRange(texels.AsSpan(16 * first).ToArray());
        }

        var tbw = TextureBufferWidth(width);
        var bytes = new byte[gifOffset + gif.Count];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)(32 * (tbw / 2) * ((height + 127) / 128) + 5));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), (ushort)(gif.Count / 16));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), Flags);
        var packed = (uint)tbw | (0x14u << 6) | ((uint)Log2Ceiling(width) << 12) | ((uint)Log2Ceiling(height) << 16) |
                     (1u << 20);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0xC), packed);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x10), (uint)gifOffset);
        gif.CopyTo(bytes, gifOffset);
        return bytes;
    }

    private static int Log2Ceiling(int value)
    {
        var log = 0;
        while (1 << log < value)
        {
            log++;
        }

        return log;
    }

    private static void AddTag(List<byte> gif, (ulong Low, ulong High) tag)
    {
        var bytes = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, tag.Low);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(8), tag.High);
        gif.AddRange(bytes);
    }

    private static void AddWrite(List<byte> gif, int register, ulong value)
    {
        var bytes = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        bytes[8] = (byte)register;
        gif.AddRange(bytes);
    }

    /// <summary>The texel transfer: its BITBLTBUF, TRXREG width and height, and its IMAGE data.</summary>
    private readonly record struct TexelUpload(ulong Bitblt, int TransferWidth, int TransferHeight, byte[] Data);
}
