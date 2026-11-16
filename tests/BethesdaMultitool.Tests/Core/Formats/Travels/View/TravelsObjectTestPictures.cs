using BethesdaMultitool.Core.Formats.Travels.Dawnstar;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     Synthetic object pictures for the Stormhold and Dawnstar object-layer tests: decoded pictures in the pattern of
///     <see cref="TravelsViewTestPictures" />, <c>.cus</c> files written byte by byte from the reader's documented
///     BIG-endian layout, and installs that carry object pictures.
/// </summary>
/// <remarks>
///     <para>
///         <b>Pixels.</b> Pixel (u, v) of a picture is (u, v, tag, 255), alpha 0 where (u + 2 v) mod 7 is 3 (the
///         pattern of <see cref="TravelsViewTestPictures.Picture" />; <see cref="Opaque" /> has no transparent pixel).
///         The object tests use tags 30 and up, so no tag of the view pictures (10 to 14, 20, 21) is reused.
///     </para>
/// </remarks>
internal static class TravelsObjectTestPictures
{
    /// <summary>A decoded picture of the pattern with its transparent pixels.</summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="tag">The blue byte of every pixel.</param>
    /// <returns>The picture.</returns>
    public static TravelsPicture Picture(string name, int width, int height, byte tag)
    {
        return TravelsViewTestPictures.Picture(name, width, height, tag, true);
    }

    /// <summary>A decoded picture of the pattern with no transparent pixel.</summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="tag">The blue byte of every pixel.</param>
    /// <returns>The picture.</returns>
    public static TravelsPicture Opaque(string name, int width, int height, byte tag)
    {
        return TravelsViewTestPictures.Picture(name, width, height, tag, false);
    }

    /// <summary>The expected RGBA of a pattern pixel.</summary>
    /// <param name="u">The picture column.</param>
    /// <param name="v">The picture row.</param>
    /// <param name="tag">The picture's tag.</param>
    /// <returns>(u, v, tag, 255).</returns>
    public static byte[] Expected(int u, int v, byte tag)
    {
        return [(byte)u, (byte)v, tag, 255];
    }

    /// <summary>The RGBA of one pixel of a 176 x 156 view area.</summary>
    /// <param name="rgba">The view area's bytes.</param>
    /// <param name="x">The screen column.</param>
    /// <param name="y">The screen row.</param>
    /// <returns>A copy of the four bytes.</returns>
    public static byte[] Pixel(ReadOnlyMemory<byte> rgba, int x, int y)
    {
        var at = 4 * (y * TravelsViewTable.Width + x);
        return rgba.Span.Slice(at, 4).ToArray();
    }

    /// <summary>
    ///     A <c>.cus</c> file: BE i32 width, BE i32 height, the flag byte, the BE u16 key color, the palette count byte,
    ///     BE u16 palette entries, then width x height index bytes, row-major.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="keyed">Whether the transparency flag is set.</param>
    /// <param name="key">The key color, 0RGB 4:4:4.</param>
    /// <param name="palette">The palette entries, 0RGB 4:4:4.</param>
    /// <param name="indices">The index bytes.</param>
    /// <returns>The file.</returns>
    public static byte[] Cus(int width, int height, bool keyed, ushort key, IReadOnlyList<ushort> palette,
        IReadOnlyList<byte> indices)
    {
        Assert.Equal(width * height, indices.Count);
        var bytes = new List<byte>
        {
            (byte)(width >> 24),
            (byte)(width >> 16),
            (byte)(width >> 8),
            (byte)width,
            (byte)(height >> 24),
            (byte)(height >> 16),
            (byte)(height >> 8),
            (byte)height,
            keyed ? (byte)1 : (byte)0,
            (byte)(key >> 8),
            (byte)key,
            (byte)palette.Count
        };
        foreach (var entry in palette)
        {
            bytes.Add((byte)(entry >> 8));
            bytes.Add((byte)entry);
        }

        bytes.AddRange(indices);
        return [.. bytes];
    }

    /// <summary>
    ///     A pattern <c>.cus</c>: 16 entries, entry i = 0RGB (i, 15 - i, i / 2), key color entry 0 (flag set); the index
    ///     of (u, v) is 0 where the pattern is transparent, else 1 + u mod 5.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The file.</returns>
    public static byte[] PatternCus(int width, int height)
    {
        var palette = new ushort[16];
        for (var i = 0; i < palette.Length; i++)
        {
            palette[i] = (ushort)((i << 8) | ((15 - i) << 4) | (i / 2));
        }

        var indices = new byte[width * height];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                var index = 1 + u % 5;
                if (TravelsViewTestPictures.IsPatternTransparent(u, v))
                {
                    index = 0;
                }

                indices[v * width + u] = (byte)index;
            }
        }

        return Cus(width, height, true, palette[0], palette, indices);
    }

    /// <summary>
    ///     Adds object pictures to an install's files: Dawnstar's as new members of the <c>imgfiles.lmp</c> already in
    ///     the files (written by <see cref="TravelsViewTestPictures.WithPictures" /> or the install's placeholder lump),
    ///     after its members; Stormhold's as loose pattern <c>.cus</c> files.
    /// </summary>
    /// <param name="files">The install's files by relative path; changed and returned.</param>
    /// <param name="game">The game.</param>
    /// <param name="pictures">The pictures: name, width and height.</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> WithObjectPictures(Dictionary<string, byte[]> files, TravelsViewGame game,
        IReadOnlyList<(string Name, int Width, int Height)> pictures)
    {
        if (game.Game != BethesdaGame.Dawnstar)
        {
            foreach (var (name, width, height) in pictures)
            {
                files[name] = PatternCus(width, height);
            }

            return files;
        }

        var lump = DawnstarLumpArchive.Parse(files[TravelsPictureStore.DawnstarPictureLump],
            TravelsPictureStore.DawnstarPictureLump);
        var members = new List<(string Name, byte[] Bytes)>();
        foreach (var entry in lump.Entries)
        {
            members.Add((entry.Name, lump.Read(entry).ToArray()));
        }

        foreach (var (name, width, height) in pictures)
        {
            var png = TravelsViewTestPictures.Png(width, height, 0);
            // TravelsWorldTestData.Lump writes each member's length as a u16, unchecked.
            Assert.True(png.Length < 65536, $"{name} is {png.Length} bytes, too long for a lump member.");
            members.Add((name, png));
        }

        files[TravelsPictureStore.DawnstarPictureLump] = TravelsWorldTestData.Lump(members);
        return files;
    }
}
