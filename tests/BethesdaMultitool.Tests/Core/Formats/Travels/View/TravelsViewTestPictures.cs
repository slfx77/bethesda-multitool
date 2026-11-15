using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     Synthetic view pictures for the Stormhold and Dawnstar view tests: decoded pictures whose every pixel names its
///     picture and its source column and row, the expected frame read independently from the specification, and
///     palette PNGs for the picture store.
/// </summary>
/// <remarks>
///     <para>
///         <b>Pixels.</b> Pixel (u, v) of a picture is (u, v, tag, a): red the source column, green the source row, blue
///         the picture's tag (Dawnstar floor3 10, floorIce 11, wallsr 12, wallsi 13, gate 14; Stormhold floor3 20,
///         newwallsnok 21; no tag is 0, so black is no picture). A picture with transparency has alpha 0 wherever
///         (u + 2v) % 7 is 3, else 255. Every column is at most 230 and every row at most 209, so both fit a byte.
///     </para>
/// </remarks>
internal static class TravelsViewTestPictures
{
    /// <summary>The bytes the test lump keeps beside the pictures, as the test install's own placeholder.</summary>
    private static readonly byte[] IconPlaceholder = [0x50, 0x48];

    /// <summary>A decoded picture of the pattern (see the type remarks).</summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="tag">The blue byte of every pixel.</param>
    /// <param name="transparent">Whether the pattern's transparent pixels have alpha 0.</param>
    /// <returns>The picture.</returns>
    public static TravelsPicture Picture(string name, int width, int height, byte tag, bool transparent)
    {
        var rgba = new byte[width * height * 4];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                var at = 4 * (v * width + u);
                rgba[at] = (byte)u;
                rgba[at + 1] = (byte)v;
                rgba[at + 2] = tag;
                rgba[at + 3] = 255;
                if (transparent && IsPatternTransparent(u, v))
                {
                    rgba[at + 3] = 0;
                }
            }
        }

        return new TravelsPicture(name, width, height, rgba);
    }

    /// <summary>Whether pixel (u, v) of a picture with transparency is transparent in the pattern.</summary>
    /// <param name="u">The column.</param>
    /// <param name="v">The row.</param>
    /// <returns>True when (u + 2v) % 7 is 3.</returns>
    public static bool IsPatternTransparent(int u, int v)
    {
        return (u + 2 * v) % 7 == 3;
    }

    /// <summary>The tag of a picture of a game.</summary>
    /// <param name="game">The game.</param>
    /// <param name="name">The picture's name.</param>
    /// <returns>The tag.</returns>
    public static byte Tag(TravelsViewGame game, string name)
    {
        if (game.Game == BethesdaGame.Dawnstar)
        {
            return name switch
            {
                "floor3.png" => 10,
                "floorIce.png" => 11,
                "wallsr.png" => 12,
                "wallsi.png" => 13,
                "gate.png" => 14,
                _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a Dawnstar view picture.")
            };
        }

        return name switch
        {
            "floor3.png" => 20,
            "newwallsnok.png" => 21,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not a Stormhold view picture.")
        };
    }

    /// <summary>Every picture of a game's view in the pattern, each with its tag and the transparency of its spec.</summary>
    /// <param name="game">The game.</param>
    /// <returns>The pictures.</returns>
    public static TravelsViewPictures For(TravelsViewGame game)
    {
        var pictures = new List<TravelsPicture>();
        foreach (var spec in game.Pictures)
        {
            pictures.Add(Picture(spec.Name, spec.Width, spec.Height, Tag(game, spec.Name), spec.HasTransparency));
        }

        return new TravelsViewPictures(game, pictures);
    }

    /// <summary>
    ///     The test's own reading of the floor copies and the column copy (TRAVELS-3D S6 3 and 7.2), written without
    ///     the production copy: pixel (X, Y) starts as the floor's (X mod 36, Y) (every floor is opaque and taller than
    ///     156 rows); in column c = X / 18 with an entry, k = X - 18c, u = Start + k (Start - k mirrored), v = Y - Top;
    ///     when (u, v) lies inside the picture and is not a pattern transparent pixel, the pixel is (u, v, tag, 255).
    /// </summary>
    /// <param name="pictures">The pictures (for their sizes and the game).</param>
    /// <param name="floor">The floor picture's name.</param>
    /// <param name="columns">Ten entries, null for a column that draws nothing.</param>
    /// <returns>The 176 x 156 RGBA bytes.</returns>
    public static byte[] ExpectedFrame(TravelsViewPictures pictures, string floor, IReadOnlyList<ExpectedColumn?> columns)
    {
        Assert.Equal(TravelsViewTable.ColumnCount, columns.Count);
        var game = pictures.Game;
        var floorTag = Tag(game, floor);
        var frame = new byte[TravelsViewTable.Width * TravelsViewTable.Height * 4];
        for (var y = 0; y < TravelsViewTable.Height; y++)
        {
            for (var x = 0; x < TravelsViewTable.Width; x++)
            {
                var at = 4 * (y * TravelsViewTable.Width + x);
                frame[at] = (byte)(x % 36);
                frame[at + 1] = (byte)y;
                frame[at + 2] = floorTag;
                frame[at + 3] = 255;
                if (columns[x / 18] is not { } column)
                {
                    continue;
                }

                var k = x - 18 * (x / 18);
                var u = column.Start + k;
                if (column.Mirrored)
                {
                    u = column.Start - k;
                }

                var v = y - column.Top;
                var picture = pictures[column.Picture];
                if (u < 0 || u >= picture.Width || v < 0 || v >= picture.Height || IsPatternTransparent(u, v))
                {
                    continue;
                }

                frame[at] = (byte)u;
                frame[at + 1] = (byte)v;
                frame[at + 2] = Tag(game, column.Picture);
            }
        }

        return frame;
    }

    /// <summary>
    ///     An 8-bit palette PNG: 16 entries, entry i = (16 i, 255 - 16 i, 7 i); the index of (u, v) is the transparent
    ///     entry where the pattern is transparent, else (max(entry, 0) + 1 + u % 5) % 16; a tRNS of 16 bytes, 255 but 0
    ///     at the transparent entry, or none for -1.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="transparentEntry">The transparent palette entry, or -1 for an opaque picture.</param>
    /// <returns>The PNG file.</returns>
    public static byte[] Png(int width, int height, int transparentEntry)
    {
        var palette = new byte[16 * 3];
        for (var i = 0; i < 16; i++)
        {
            palette[3 * i] = (byte)(16 * i);
            palette[3 * i + 1] = (byte)(255 - 16 * i);
            palette[3 * i + 2] = (byte)(7 * i);
        }

        var indices = new byte[width * height];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                var index = (Math.Max(transparentEntry, 0) + 1 + u % 5) % 16;
                if (transparentEntry >= 0 && IsPatternTransparent(u, v))
                {
                    index = transparentEntry;
                }

                indices[v * width + u] = (byte)index;
            }
        }

        if (transparentEntry < 0)
        {
            return IndexedPngEncoder.Encode(width, height, indices, palette);
        }

        var alpha = new byte[16];
        Array.Fill(alpha, (byte)255);
        alpha[transparentEntry] = 0;
        return IndexedPngEncoder.Encode(width, height, indices, palette, alpha);
    }

    /// <summary>
    ///     Adds a game's view pictures to an install's files: Stormhold's two loose; Dawnstar's five as members of a new
    ///     <c>imgfiles.lmp</c> after the test install's placeholder <c>icon.png</c>. Transparent entries as the games':
    ///     0 in Dawnstar's sheets and gate, 7 in Stormhold's sheet, none in a floor.
    /// </summary>
    /// <param name="files">The install's files by relative path; changed and returned.</param>
    /// <param name="game">The game.</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> WithPictures(Dictionary<string, byte[]> files, TravelsViewGame game)
    {
        var dawnstar = game.Game == BethesdaGame.Dawnstar;
        var sheetEntry = 7;
        if (dawnstar)
        {
            sheetEntry = 0;
        }

        var members = new List<(string Name, byte[] Bytes)> { ("icon.png", IconPlaceholder) };
        foreach (var spec in game.Pictures)
        {
            var entry = -1;
            if (spec.HasTransparency)
            {
                entry = sheetEntry;
            }

            var png = Png(spec.Width, spec.Height, entry);
            if (dawnstar)
            {
                // TravelsWorldTestData.Lump writes each member's length as a u16, unchecked.
                Assert.True(png.Length < 65536, $"{spec.Name} is {png.Length} bytes, too long for a lump member.");
                members.Add((spec.Name, png));
            }
            else
            {
                files[spec.Name] = png;
            }
        }

        if (dawnstar)
        {
            files[TravelsPictureStore.DawnstarPictureLump] = TravelsWorldTestData.Lump(members);
        }

        return files;
    }

    /// <summary>One column of an expected frame.</summary>
    /// <param name="Picture">The picture drawn from.</param>
    /// <param name="Start">The picture column of the column's first screen column.</param>
    /// <param name="Mirrored">Whether the picture columns are read right to left.</param>
    /// <param name="Top">The screen row the picture's row 0 lands on.</param>
    internal sealed record ExpectedColumn(string Picture, int Start, bool Mirrored, int Top);
}
