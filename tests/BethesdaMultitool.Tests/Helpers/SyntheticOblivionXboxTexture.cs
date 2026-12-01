using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Hand-laid Oblivion Xbox 360 texture containers (XDDO, XDDC), written from the layout OB-X360-MEASURE measured
///     (TestOutput/matrix-plan-20261116/OB-X360-MEASURE, MEASURE.md and verify/VERIFY.md) without any BMT code: the
///     mark, a big-endian path length, the path, then per texture the fixed 16-byte head, the six big-endian words of
///     the Xenos fetch constant and (in a set) a big-endian payload size, then the payload. A payload is laid out by
///     this helper's own statement of the measured rule: elements in 32 x 32-element tiles by the Xenos 2D address
///     (<see cref="TiledIndex" />, in the row-and-column form, checked against fixed addresses the verifier's Python
///     computed), every surface rounded up to 4 KB, levels 1 to T - 1 one surface each and one tail surface for the
///     rest (T = max(0, ceil(log2(min edge)) - 4)), a tail level at the XG offset written out here in texels, then the
///     byte order (16-bit words swapped for endian 1, 32-bit words reversed for endian 2). A linear surface has rows of
///     256 bytes. A test compares a rebuild with the PC-order elements it built the container from, never with the
///     reader's own output.
/// </summary>
internal static class SyntheticOblivionXboxTexture
{
    /// <summary>Xenos k_DXT1.</summary>
    public const int Dxt1 = 0x12;

    /// <summary>Xenos k_DXT2_3.</summary>
    public const int Dxt3 = 0x13;

    /// <summary>Xenos k_DXT4_5.</summary>
    public const int Dxt5 = 0x14;

    /// <summary>Xenos k_DXN.</summary>
    public const int Dxn = 0x31;

    /// <summary>Xenos k_DXT5A.</summary>
    public const int Dxt5A = 0x3B;

    /// <summary>Xenos k_8.</summary>
    public const int K8 = 0x02;

    /// <summary>Xenos k_5_6_5.</summary>
    public const int K565 = 0x04;

    /// <summary>Xenos k_8_8_8_8.</summary>
    public const int K8888 = 0x06;

    /// <summary>The 16 bytes before every fetch constant.</summary>
    public static byte[] Head => [0x00, 0x03, 0x00, 0x01, 0, 0, 0, 0, 0xFF, 0xFF, 0, 0, 0xFF, 0xFF, 0, 0];

    /// <summary>A stored format: its code, byte order, tiling, element edge in texels and element bytes.</summary>
    public sealed record Format(int Code, int Endian, bool Tiled, int UnitEdge, int ElementBytes);

    /// <summary>The build's formats, as the measurement found them stored.</summary>
    public static Format Of(int code) => code switch
    {
        Dxt1 => new Format(Dxt1, 1, true, 4, 8),
        Dxt3 => new Format(Dxt3, 1, true, 4, 16),
        Dxt5 => new Format(Dxt5, 1, true, 4, 16),
        Dxn => new Format(Dxn, 1, true, 4, 16),
        Dxt5A => new Format(Dxt5A, 1, true, 4, 8),
        K8 => new Format(K8, 0, true, 1, 1),
        K565 => new Format(K565, 1, true, 1, 2),
        K8888 => new Format(K8888, 2, false, 1, 4),
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };

    /// <summary>
    ///     The element index of (x, y) on a tiled surface <paramref name="pitch" /> elements wide (rounded up to 32),
    ///     for elements of <paramref name="elementBytes" /> bytes: the Xenos 2D address, row part then column part.
    /// </summary>
    public static int TiledIndex(int x, int y, int pitch, int elementBytes)
    {
        var log2 = BitOperations.Log2((uint)elementBytes);
        var macroRow = ((y >> 5) * ((pitch + 31) >> 5)) << (log2 + 7);
        var microRow = ((y & 6) << 2) << log2;
        var rowBase = macroRow + ((microRow & ~15) << 1) + (microRow & 15) + ((y & 8) << (3 + log2)) + ((y & 1) << 4);
        var macroColumn = (x >> 5) << (log2 + 7);
        var microColumn = (x & 7) << log2;
        var offset = rowBase + macroColumn + ((microColumn & ~15) << 1) + (microColumn & 15);
        var address = ((offset & ~511) << 3) + ((offset & 448) << 2) + (offset & 63) + ((y & 16) << 7) +
                      (((((y & 8) >> 2) + (x >> 3)) & 3) << 6);
        return address >> log2;
    }

    /// <summary>The first level kept in the packed tail.</summary>
    public static int TailBase(int width, int height) => Math.Max(0, CeilLog2(Math.Min(width, height)) - 4);

    /// <summary>
    ///     The place of tail level <paramref name="i" /> in its surface, in texels: 16 >> i along x for i below 3
    ///     (along y when the width is the wider edge), then the wider edge's power of two >> (i - 2) along the other
    ///     axis.
    /// </summary>
    public static (int X, int Y) TailTexels(int i, int tailWidth, int tailHeight)
    {
        var widthWider = CeilLog2(tailHeight) < CeilLog2(tailWidth);
        if (i < 3)
        {
            var offset = 16 >> i;
            return widthWider ? (0, offset) : (offset, 0);
        }

        var shifted = (1 << CeilLog2(widthWider ? tailWidth : tailHeight)) >> (i - 2);
        return widthWider ? (shifted, 0) : (0, shifted);
    }

    /// <summary>One surface's bytes: 32 x 32 elements (a linear row 256 bytes), rounded up to 4 KB.</summary>
    public static int SurfaceBytes(int width, int height, Format format)
    {
        var columns = Elements(width, format.UnitEdge);
        var rows = Elements(height, format.UnitEdge);
        var rowBytes = format.Tiled
            ? Align(columns, 32) * format.ElementBytes
            : Align(columns * format.ElementBytes, 256);
        return Align(rowBytes * Align(rows, 32), 4096);
    }

    /// <summary>A level's element count along an edge.</summary>
    public static int Elements(int texels, int unitEdge) => Math.Max(1, (texels + unitEdge - 1) / unitEdge);

    /// <summary>
    ///     A texture's payload from its levels' elements in PC order (row-major, PC byte order), laid out by the
    ///     measured rule; with <paramref name="untile" /> false the elements are written in row order from each level's
    ///     origin instead (the near miss of a reader that does not untile), with <paramref name="swap" /> false in PC
    ///     byte order (the near miss of one that does not swap).
    /// </summary>
    /// <returns>The payload and the fetch constant's mip address.</returns>
    public static (byte[] Payload, long MipAddress) Payload(Format format, int width, int height,
        IReadOnlyList<byte[]> levels, bool untile = true, bool swap = true)
    {
        var tail = TailBase(width, height);
        var surfaces = new List<(int Offset, int Bytes, int SurfaceWidth)>();
        var places = new List<(int Surface, int X, int Y)>();
        var total = 0;
        if (tail == 0)
        {
            surfaces.Add((0, SurfaceBytes(width, height, format), width));
            total = surfaces[0].Bytes;
            for (var level = 0; level < levels.Count; level++)
            {
                var (x, y) = TailTexels(level, width, height);
                places.Add((0, x, y));
            }
        }
        else
        {
            for (var level = 0; level < Math.Min(levels.Count, tail); level++)
            {
                var levelWidth = Math.Max(1, width >> level);
                var bytes = SurfaceBytes(levelWidth, Math.Max(1, height >> level), format);
                surfaces.Add((total, bytes, levelWidth));
                places.Add((surfaces.Count - 1, 0, 0));
                total += bytes;
            }

            if (levels.Count > tail)
            {
                var tailWidth = Math.Max(1, width >> tail);
                var tailHeight = Math.Max(1, height >> tail);
                surfaces.Add((total, SurfaceBytes(tailWidth, tailHeight, format), tailWidth));
                total += surfaces[^1].Bytes;
                for (var level = tail; level < levels.Count; level++)
                {
                    var (x, y) = TailTexels(level - tail, tailWidth, tailHeight);
                    places.Add((surfaces.Count - 1, x, y));
                }
            }
        }

        var payload = new byte[total];
        for (var level = 0; level < levels.Count; level++)
        {
            var (surfaceIndex, originX, originY) = places[level];
            var surface = surfaces[surfaceIndex];
            var columns = Elements(Math.Max(1, width >> level), format.UnitEdge);
            var rows = Elements(Math.Max(1, height >> level), format.UnitEdge);
            var pitch = Align(Elements(surface.SurfaceWidth, format.UnitEdge), 32);
            var rowBytes = Align(Elements(surface.SurfaceWidth, format.UnitEdge) * format.ElementBytes, 256);
            var source = levels[level];
            if (source.Length != columns * rows * format.ElementBytes)
            {
                throw new ArgumentException(
                    $"Level {level} holds {source.Length} bytes, not {columns * rows * format.ElementBytes}.");
            }

            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    var ex = x + (originX / format.UnitEdge);
                    var ey = y + (originY / format.UnitEdge);
                    int target;
                    if (!untile)
                    {
                        target = surface.Offset + ((y * columns) + x) * format.ElementBytes;
                    }
                    else if (format.Tiled)
                    {
                        target = surface.Offset +
                                 (TiledIndex(ex, ey, pitch, format.ElementBytes) * format.ElementBytes);
                    }
                    else
                    {
                        target = surface.Offset + (ey * rowBytes) + (ex * format.ElementBytes);
                    }

                    var element = source.AsSpan(((y * columns) + x) * format.ElementBytes, format.ElementBytes)
                        .ToArray();
                    if (swap)
                    {
                        Order(element, format.Endian);
                    }

                    element.CopyTo(payload, target);
                }
            }
        }

        var mipAddress = tail > 0 && levels.Count > 1 ? surfaces[0].Bytes / 4096 : 0;
        return (payload, mipAddress);
    }

    /// <summary>The six big-endian words of a fetch constant.</summary>
    public static byte[] Fetch(Format format, int width, int height, int levels, long mipAddress, int type = 2,
        int dimension = 1, bool packed = true)
    {
        var words = new uint[6];
        words[0] = (format.Tiled ? 0x80000000u : 0u) | (uint)type;
        words[1] = (uint)format.Code | ((uint)format.Endian << 6);
        words[2] = (uint)(width - 1) | ((uint)(height - 1) << 13);
        words[3] = 0x688u << 1;
        words[4] = (uint)(levels - 1) << 6;
        words[5] = ((uint)dimension << 9) | (packed ? 1u << 11 : 0u) | ((uint)mipAddress << 12);
        var bytes = new byte[24];
        for (var i = 0; i < 6; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * 4), words[i]);
        }

        return bytes;
    }

    /// <summary>An XDDO: mark, path length, path, head, fetch constant, payload.</summary>
    public static byte[] Xddo(string path, byte[] fetch, byte[] payload)
    {
        var name = Encoding.Latin1.GetBytes(path);
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)name.Length);
        return [.. "XDDO"u8.ToArray(), .. length, .. name, .. Head, .. fetch, .. payload];
    }

    /// <summary>
    ///     An XDDC: mark, path length, path, n and k, the n suffixes (length byte, text), the k kinds, then each
    ///     texture as head, fetch constant, big-endian payload size, payload.
    /// </summary>
    public static byte[] Xddc(string path, IReadOnlyList<string> suffixes, IReadOnlyList<byte> kinds,
        IReadOnlyList<(byte[] Fetch, byte[] Payload)> textures)
    {
        var bytes = new List<byte>();
        bytes.AddRange("XDDC"u8.ToArray());
        var name = Encoding.Latin1.GetBytes(path);
        var word = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word, (uint)name.Length);
        bytes.AddRange(word);
        bytes.AddRange(name);
        bytes.Add((byte)suffixes.Count);
        bytes.Add((byte)kinds.Count);
        foreach (var suffix in suffixes)
        {
            var text = Encoding.Latin1.GetBytes(suffix);
            bytes.Add((byte)text.Length);
            bytes.AddRange(text);
        }

        bytes.AddRange(kinds);
        foreach (var (fetch, payload) in textures)
        {
            bytes.AddRange(Head);
            bytes.AddRange(fetch);
            BinaryPrimitives.WriteUInt32BigEndian(word, (uint)payload.Length);
            bytes.AddRange(word);
            bytes.AddRange(payload);
        }

        return [.. bytes];
    }

    /// <summary>One texture of a set or an XDDO, laid out from its PC-order levels.</summary>
    public static (byte[] Fetch, byte[] Payload) Texture(int code, int width, int height, params byte[][] levels)
    {
        var format = Of(code);
        var (payload, mipAddress) = Payload(format, width, height, levels);
        return (Fetch(format, width, height, levels.Length, mipAddress), payload);
    }

    /// <summary>
    ///     <paramref name="count" /> BC1 blocks, each a solid color (both endpoints the same, every index 0): block i
    ///     is the 5:6:5 value i x 37 + seed x 101, so no two blocks of one call are equal.
    /// </summary>
    public static byte[] SolidBc1(int count, int seed)
    {
        var blocks = new byte[count * 8];
        for (var i = 0; i < count; i++)
        {
            var color = (ushort)((i * 37) + (seed * 101));
            BinaryPrimitives.WriteUInt16LittleEndian(blocks.AsSpan(i * 8), color);
            BinaryPrimitives.WriteUInt16LittleEndian(blocks.AsSpan((i * 8) + 2), color);
        }

        return blocks;
    }

    /// <summary>
    ///     One BC4 block that decodes to <paramref name="value" /> everywhere (both endpoints, every index 0).
    /// </summary>
    public static byte[] SolidBc4(byte value) => [value, value, 0, 0, 0, 0, 0, 0];

    /// <summary><paramref name="count" /> copies of a block.</summary>
    public static byte[] Repeat(byte[] block, int count)
    {
        var bytes = new byte[block.Length * count];
        for (var i = 0; i < count; i++)
        {
            block.CopyTo(bytes, i * block.Length);
        }

        return bytes;
    }

    /// <summary>
    ///     Applies the console's byte order to one element in place (endian 1, 16-bit swap; 2, 32-bit reversal).
    /// </summary>
    public static void Order(Span<byte> element, int endian)
    {
        if (endian == 1)
        {
            for (var i = 0; i + 1 < element.Length; i += 2)
            {
                (element[i], element[i + 1]) = (element[i + 1], element[i]);
            }
        }
        else if (endian == 2)
        {
            for (var i = 0; i + 3 < element.Length; i += 4)
            {
                element.Slice(i, 4).Reverse();
            }
        }
    }

    private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;

    private static int CeilLog2(int value) => value <= 1 ? 0 : 32 - BitOperations.LeadingZeroCount((uint)(value - 1));
}
