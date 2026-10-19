using System.Globalization;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     What RG.EXE's sky band reads for one (sky image, world palette, HAZE table) triple: the image after the load remap,
///     the 64 x 256 HAZE table, and the palette colors, with the HAZE table mapped through the palette once so the color
///     image costs one load per pixel (docs/formats/redguard-rg-exe-sky-20261015.md sections 1 and 2).
/// </summary>
/// <remarks>
///     <para>
///         <b>Image.</b> OpenSkySystem opens frame 0 of <c>world_sky</c> (OpenBitmap(name, 0), 0xA2177); the dispatcher
///         0xA2237 draws a 512-wide image through band 0xA2571 and a 256-wide one through 0xA2293, tests nothing else, and
///         masks rows as if the image were square ([V] 17). So a 512 or 256 wide frame at least as tall as it is wide is
///         drawn from its first width rows; any other shape draws nothing in RG.EXE (MainLoop does not clear either, so
///         the screen keeps the previous frame, which has no reproduction) and is declined here.
///     </para>
///     <para>
///         <b>Load remap.</b> When the image's stored palette differs from the world palette (the COL's bytes shifted right
///         2, 0x18C64) in any of its 768 bytes (memcmp 0xBAA50 at 0xA71B9..0xA71D1), every pixel goes through the table
///         <see cref="RedguardNearestColor.RemapTable" /> builds (0xB5C90). Retail: only necrosky.gxa differs (756 of 768
///         bytes), and its 12 used entries map 82..87 to 173..168 and 242..247 to 13..8.
///     </para>
///     <para>
///         <b>Colors.</b> A pixel of palette index i is the COL's stored bytes for i (the convention of both golden frame
///         sets), packed as red | green &lt;&lt; 8 | blue &lt;&lt; 16 | 255 &lt;&lt; 24, the layout of Shared's screen
///         background rows.
///     </para>
/// </remarks>
internal sealed class RedguardSkyTables
{
    /// <summary>The width of a sky drawn through band 0xA2571.</summary>
    public const int LargeSize = 512;

    /// <summary>The width of a sky drawn through band 0xA2293.</summary>
    public const int SmallSize = 256;

    /// <summary>The HAZE table's rows.</summary>
    public const int HazeRows = RedguardShadeTable.RowCount;

    private readonly byte[] _texels;
    private readonly byte[] _haze;
    private readonly uint[] _colors;
    private readonly uint[] _hazeColors;

    private RedguardSkyTables(int size, byte[] texels, byte[] haze, uint[] colors, int remappedEntries)
    {
        Size = size;
        _texels = texels;
        _haze = haze;
        _colors = colors;
        RemappedEntries = remappedEntries;
        _hazeColors = new uint[haze.Length];
        for (var k = 0; k < haze.Length; k++)
        {
            _hazeColors[k] = colors[haze[k]];
        }
    }

    /// <summary>The sky's width and the rows drawn from it: 512 or 256.</summary>
    public int Size { get; }

    /// <summary>The texel mask the band applies to rows and columns: <see cref="Size" /> - 1.</summary>
    public int Mask => Size - 1;

    /// <summary>
    ///     The palette entries the load remap changed among those the drawn rows use, or -1 when the image's palette equals
    ///     the world palette and nothing was remapped.
    /// </summary>
    public int RemappedEntries { get; }

    /// <summary>Whether RG.EXE remaps the image when it opens it.</summary>
    public bool LoadRemap => RemappedEntries >= 0;

    /// <summary>
    ///     Tables from an image already in world palette indices and a HAZE table (synthetic states and tests); no load
    ///     remap is applied.
    /// </summary>
    /// <param name="size">The sky's width: 512 or 256.</param>
    /// <param name="texels">
    ///     At least <paramref name="size" /> rows of <paramref name="size" /> indices; the first rows are used.
    /// </param>
    /// <param name="haze">The 64 x 256 HAZE table.</param>
    /// <param name="palette">The world palette.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="ArgumentException">A size or length is wrong.</exception>
    public static RedguardSkyTables Create(int size, ReadOnlySpan<byte> texels, ReadOnlySpan<byte> haze, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (size is not (LargeSize or SmallSize))
        {
            throw new ArgumentException("A sky is 512 or 256 texels wide.", nameof(size));
        }

        if (texels.Length < size * size)
        {
            throw new ArgumentException("The sky holds fewer rows than it is wide.", nameof(texels));
        }

        if (haze.Length != RedguardShadeTable.FileLength)
        {
            throw new ArgumentException("A HAZE table is 64 rows of 256 indices.", nameof(haze));
        }

        return new RedguardSkyTables(size, texels[..(size * size)].ToArray(), haze.ToArray(), Colors(palette), -1);
    }

    /// <summary>The tables RG.EXE draws a world's sky from, or why it draws none (see the type remarks).</summary>
    /// <param name="image">The parsed sky image.</param>
    /// <param name="worldPalette">The world palette (the COL as stored).</param>
    /// <param name="haze">The world's HAZE table.</param>
    /// <param name="reason">Why the sky is declined, or null.</param>
    /// <returns>The tables, or null with <paramref name="reason" />.</returns>
    public static RedguardSkyTables? TryLoad(RedguardGxaFile image, Palette worldPalette, RedguardShadeTable haze,
        out string? reason)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(worldPalette);
        ArgumentNullException.ThrowIfNull(haze);
        var culture = CultureInfo.InvariantCulture;
        if (image.Frames.Count == 0)
        {
            reason = string.Create(culture,
                $"{image.Name} holds no frame this reader decodes ({image.CompressedFrames} in the compressed GXA form)");
            return null;
        }

        var frame = image.Frames[0];
        if (frame.Width is not (LargeSize or SmallSize) || frame.Height < frame.Width)
        {
            reason = string.Create(culture,
                $"{image.Name} frame 0 is {frame.Width} x {frame.Height}: RG.EXE's sky draws only a 512 or 256 wide frame at least as tall as it is wide");
            return null;
        }

        var size = frame.Width;
        var texels = frame.Indices.AsSpan(0, size * size).ToArray();
        var world = SixBit(worldPalette);
        var remapped = -1;
        if (!image.RawPalette.SequenceEqual(world))
        {
            var table = RedguardNearestColor.RemapTable(image.RawPalette, world);
            var used = new bool[RedguardNearestColor.EntryCount];
            for (var k = 0; k < texels.Length; k++)
            {
                used[texels[k]] = true;
                texels[k] = table[texels[k]];
            }

            remapped = 0;
            for (var entry = 0; entry < used.Length; entry++)
            {
                if (used[entry] && table[entry] != entry)
                {
                    remapped++;
                }
            }
        }

        var hazeBytes = new byte[RedguardShadeTable.FileLength];
        for (var row = 0; row < HazeRows; row++)
        {
            haze.Row(row).CopyTo(hazeBytes.AsSpan(row * RedguardShadeTable.RowLength));
        }

        reason = null;
        return new RedguardSkyTables(size, texels, hazeBytes, Colors(worldPalette), remapped);
    }

    /// <summary>
    ///     The world palette as RG.EXE holds it: the COL's 768 stored bytes shifted right 2 (LoadColFile, 0x18C64), the
    ///     palette the load remap compares with and searches.
    /// </summary>
    /// <param name="palette">The world palette as stored (<see cref="Palette.LoadDaggerfallCol" />).</param>
    /// <returns>768 bytes, 6 bits a channel.</returns>
    public static byte[] SixBit(Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var rgba = palette.Rgba;
        var six = new byte[RedguardNearestColor.PaletteLength];
        for (var entry = 0; entry < RedguardNearestColor.EntryCount; entry++)
        {
            six[3 * entry] = (byte)(rgba[4 * entry] >> 2);
            six[3 * entry + 1] = (byte)(rgba[4 * entry + 1] >> 2);
            six[3 * entry + 2] = (byte)(rgba[4 * entry + 2] >> 2);
        }

        return six;
    }

    /// <summary>Packs one opaque pixel: red | green &lt;&lt; 8 | blue &lt;&lt; 16 | 255 &lt;&lt; 24.</summary>
    /// <param name="red">The red byte.</param>
    /// <param name="green">The green byte.</param>
    /// <param name="blue">The blue byte.</param>
    /// <returns>The packed pixel.</returns>
    public static uint Pack(byte red, byte green, byte blue)
    {
        return red | ((uint)green << 8) | ((uint)blue << 16) | 0xFF000000u;
    }

    /// <summary>The color of palette index <paramref name="index" />.</summary>
    /// <param name="index">The palette index.</param>
    /// <returns>The packed pixel.</returns>
    public uint Color(byte index)
    {
        return _colors[index];
    }

    /// <summary>Row <paramref name="row" /> of the sky after the load remap.</summary>
    /// <param name="row">The row, 0 to <see cref="Mask" />.</param>
    /// <returns><see cref="Size" /> palette indices.</returns>
    public ReadOnlySpan<byte> TextureRow(int row)
    {
        return _texels.AsSpan(row * Size, Size);
    }

    /// <summary>The index RG.EXE draws for a texel at a HAZE row: the HAZE table's entry.</summary>
    /// <param name="hazeRow">The HAZE row, 0 to 63.</param>
    /// <param name="texel">The texel's palette index.</param>
    /// <returns>The drawn palette index.</returns>
    public byte Haze(int hazeRow, byte texel)
    {
        return _haze[(hazeRow << 8) | texel];
    }

    /// <summary>The color of <see cref="Haze" />'s index.</summary>
    /// <param name="hazeRow">The HAZE row, 0 to 63.</param>
    /// <param name="texel">The texel's palette index.</param>
    /// <returns>The packed pixel.</returns>
    public uint HazeColor(int hazeRow, byte texel)
    {
        return _hazeColors[(hazeRow << 8) | texel];
    }

    /// <summary>The palette's entries packed as <see cref="Pack" /> packs them.</summary>
    internal static uint[] Colors(Palette palette)
    {
        var rgba = palette.Rgba;
        var colors = new uint[Palette.EntryCount];
        for (var entry = 0; entry < colors.Length; entry++)
        {
            colors[entry] = Pack(rgba[4 * entry], rgba[4 * entry + 1], rgba[4 * entry + 2]);
        }

        return colors;
    }
}
