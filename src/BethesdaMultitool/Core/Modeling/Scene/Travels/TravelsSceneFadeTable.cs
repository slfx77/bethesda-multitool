using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>A palettized picture for a faded material: its indices, palette, key, PNG and digest.</summary>
/// <param name="Name">The picture's name, for messages.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Indices">One palette index a pixel, row-major, top row first.</param>
/// <param name="Palette">The entries, in order of first appearance (after the transparent entry when keyed).</param>
/// <param name="TransparentIndex">0 when the picture is keyed (its entry 0 is transparent), else null.</param>
/// <param name="Png">The 8-bit palettized PNG Shared's encoder writes.</param>
/// <param name="Sha256">The lowercase hexadecimal SHA-256 of <paramref name="Png" />.</param>
/// <param name="Decoded">The PNG decoded as Shared's palette light route reads it.</param>
internal sealed record TravelsSceneFadeImage(
    string Name,
    int Width,
    int Height,
    byte[] Indices,
    ScenePaletteEntry[] Palette,
    int? TransparentIndex,
    byte[] Png,
    string Sha256,
    ScenePaletteIndexImage Decoded);

/// <summary>The fade's row table, its row and program, and the palettizing of a picture (D9 rulings 2, 4 and 16).</summary>
/// <remarks>
///     <para>
///         <b>The table.</b> One row per <see cref="DepthStep" /> units of view depth, from the eye to the first row
///         whose whole span is black: <see cref="Rows" /> = ceil(<see cref="TravelsSceneShade.EndStop" /> / 4) + 1, so
///         the row count follows the camera's lens. Row r stands for depth (<see cref="Rows" /> - 1 - r) x 4: the last
///         row the eye, row 0 the first multiple of 4 at or past the black stop and every depth beyond. Entry (r, t) is
///         the 15-bit color code of
///         palette entry t multiplied by f = <see cref="TravelsSceneShade.Level" /> of that depth over P, each channel on
///         its own: c' = min(255, floor(c f + 0.5)), then the code (R' &gt;&gt; 3) &lt;&lt; 10 | (G' &gt;&gt; 3)
///         &lt;&lt; 5 | (B' &gt;&gt; 3) (Shared's X555 layout, red in bits 10 to 14). The output widens each 5-bit field
///         as (v &lt;&lt; 3) | (v &gt;&gt; 2), so with the fog on every channel keeps 5 bits (134 shows as 132, 249 as
///         255); the plain copy keeps every color exact. The transparent entry and the unused columns hold 0: the
///         program discards the transparent texel before the table. <see cref="Rows" /> rows of 256 two-byte codes,
///         little-endian (<see cref="Encoding" />). Shared bounds such a ColorCodes table only by its bytes: whole rows
///         of 16-bit codes, and at most <see cref="ScenePaletteLightEnvironment.MaximumTableBytes" /> over all the
///         tables of one environment (<see cref="TravelsSceneFade" /> refuses the fade above it); its validation checks
///         that every row the program's clamp can reach lies inside the table.
///     </para>
///     <para>
///         <b>The row.</b> L = R - floor(floor(z) / 4), R = <see cref="Rows" /> - 1 and z the view depth along the
///         camera's forward axis (planar, as Shared's ViewDepthLinear term reads it), clamped to 0 to R: the curve is
///         the table's, the term only steps through it. <see cref="DepthStep" /> is a presentation choice. The level is
///         keyed to the width 144 F / z (F the lens), which changes fastest at the first stop, z = F: a row there spans
///         576 / F pixels of width, so the level falls by at most 576 / (36 F), about 0.06, of a segment's drop in one
///         row. On the retail sheets' measured ratios that is at most about 0.012 of level a row, and a Dawnstar wall
///         face's factor (the level over P) at most about 0.018, which moves a channel by at most one 5-bit step a
///         row (Inferred from the ratios in docs/formats/reference/travels-mobile.md).
///     </para>
///     <para>
///         <b>Palettizing.</b> A keyed (masked) picture puts the transparent entry (0, 0, 0, 0) at index 0 and takes a
///         pixel as transparent when its alpha is below 128, as the plain material's 0.5 cutoff draws it; every other
///         pixel takes its color in order of first appearance, alpha 255. An unkeyed picture keys nothing. More than
///         256 entries is refused (<see cref="Index(string, int, int, ReadOnlySpan{byte}, bool)" />) or left
///         unfaded (<see cref="TryIndex(string, int, int, ReadOnlySpan{byte}, bool)" />).
///     </para>
/// </remarks>
internal static class TravelsSceneFadeTable
{
    /// <summary>The view depth a table row spans, in units.</summary>
    public const int DepthStep = 4;

    /// <summary>
    ///     The table's rows: depth 0 in steps of <see cref="DepthStep" /> to the first row at or past
    ///     <see cref="TravelsSceneShade.EndStop" />, ceil(EndStop / DepthStep) + 1.
    /// </summary>
    public static int Rows { get; } = (int)Math.Ceiling(TravelsSceneShade.EndStop / DepthStep) + 1;

    /// <summary>The table's columns: one per palette index.</summary>
    public const int Columns = ScenePaletteLightTable.IndexColumns;

    /// <summary>The table bytes' declared encoding: u16le[rows][256] x555, the rows <see cref="Rows" />.</summary>
    public static string Encoding { get; } =
        string.Create(CultureInfo.InvariantCulture, $"u16le[{Rows}][{Columns}] x555");

    /// <summary>The table bytes' declared container.</summary>
    public const string Container = "bmt.travels.distance-fade";

    /// <summary>The most entries a palette holds.</summary>
    public const int MaximumEntries = 256;

    private const int Channel = 255;

    /// <summary>The rule every faded material's program states.</summary>
    public static SceneMaterialRule MaterialRule { get; } = new(TravelsSceneShade.Rule, SceneValueProvenance.Assumed,
        "a fade to black by view depth, keyed to the width the lens gives a face one cell wide: its levels the " +
        "install's own wall art darkening with distance, at the widths the game draws that face two, " +
        "three and four cells ahead and at the far edge of the fourth; not the game's: the games have no fog or " +
        "light");

    /// <summary>The view depth a row stands for: (<see cref="Rows" /> - 1 - row) x 4.</summary>
    /// <param name="row">The row, 0 to <see cref="Rows" /> - 1.</param>
    /// <returns>The depth in units.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside 0 to <see cref="Rows" /> - 1.</exception>
    public static int DepthOfRow(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(row, Rows - 1);
        return (Rows - 1 - row) * DepthStep;
    }

    /// <summary>The X555 code of a color times a factor, each channel scaled, rounded and clamped on its own.</summary>
    /// <param name="red">Red.</param>
    /// <param name="green">Green.</param>
    /// <param name="blue">Blue.</param>
    /// <param name="factor">The factor, finite and not negative.</param>
    /// <returns>The code: red bits 10 to 14, green 5 to 9, blue 0 to 4.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The factor is negative or not finite.</exception>
    public static int Code(byte red, byte green, byte blue, double factor)
    {
        if (!double.IsFinite(factor) || factor < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "A factor is finite and not negative.");
        }

        return ((Scale(red, factor) >> 3) << 10) | ((Scale(green, factor) >> 3) << 5) | (Scale(blue, factor) >> 3);
    }

    /// <summary>A picture's table: <see cref="Rows" /> x 256 two-byte codes (see the type remarks).</summary>
    /// <param name="palette">The picture's palette, at most 256 entries.</param>
    /// <param name="transparentIndex">The transparent entry, whose codes stay 0, or null.</param>
    /// <param name="shade">The sheet's shade, which gives the level by depth.</param>
    /// <param name="picture">P: the picture's brightness over the reference tile's, positive and finite.</param>
    /// <param name="unfadedFrom">
    ///     The first palette entry that does not fade: from it on every row but row 0 holds the entry's own color
    ///     (factor 1), as the game lens's side art needs (<see cref="TravelsSceneLensArt" />: the game's pictures
    ///     hold their own darkness), and row 0 (fade depth 1,072 and beyond: just past the black stop 4 F = 1,069.24,
    ///     the far edge of the fourth cell, where the game draws nothing) holds black; null when every entry fades.
    /// </param>
    /// <returns>The bytes, little-endian.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">More than 256 entries.</exception>
    /// <exception cref="ArgumentOutOfRangeException">P is not positive and finite.</exception>
    public static byte[] Codes(IReadOnlyList<ScenePaletteEntry> palette, int? transparentIndex,
        TravelsSceneShade shade, double picture, int? unfadedFrom = null)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(shade);
        if (palette.Count > Columns)
        {
            throw new ArgumentException("A palette holds at most 256 entries.", nameof(palette));
        }

        if (!double.IsFinite(picture) || picture <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(picture), picture, "P is positive and finite.");
        }

        var bytes = new byte[Rows * Columns * 2];
        for (var row = 0; row < Rows; row++)
        {
            var factor = shade.Level(DepthOfRow(row)) / picture;
            for (var index = 0; index < palette.Count; index++)
            {
                if (index == transparentIndex)
                {
                    continue;
                }

                var entry = palette[index];
                var entryFactor = factor;
                if (index >= unfadedFrom)
                {
                    entryFactor = row == 0 ? 0 : 1;
                }

                var code = Code(entry.R, entry.G, entry.B, entryFactor);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan((row * Columns + index) * 2), (ushort)code);
            }
        }

        return bytes;
    }

    /// <summary>
    ///     The fade's row: one literal base of <see cref="Rows" /> - 1, one view-depth term of 1 / 4, clamped to 0 to
    ///     <see cref="Rows" /> - 1.
    /// </summary>
    /// <param name="evaluation">Pixel for walls, faces, floor and ceiling; Instance for a card on a billboard.</param>
    /// <returns>The row.</returns>
    public static ScenePaletteLightRow Row(ScenePaletteLightEvaluation evaluation)
    {
        return new ScenePaletteLightRow(evaluation,
            [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromLiteral(Rows - 1))],
            [
                ScenePaletteLightTerm.ViewDepthLinear(ScenePaletteLightValue.FromLiteral(1),
                    ScenePaletteLightValue.FromLiteral(DepthStep), MaterialRule)
            ],
            shift: 0, minimum: 0, maximum: Rows - 1);
    }

    /// <summary>The program of a faded material.</summary>
    /// <param name="environmentId">The environment id.</param>
    /// <param name="image">The palettized picture.</param>
    /// <param name="tableId">The picture's row table id.</param>
    /// <param name="evaluation">Pixel, or Instance for a card.</param>
    /// <param name="lensDoor">
    ///     Whether the surface opens with the scene's lens fade (Shared's lens door): the floor and ceiling under the
    ///     game's depth scale only (design d20 3.7).
    /// </param>
    /// <returns>The program.</returns>
    /// <exception cref="ArgumentNullException">The image is null.</exception>
    public static ScenePaletteLightProgram Program(string environmentId, TravelsSceneFadeImage image, string tableId,
        ScenePaletteLightEvaluation evaluation, bool lensDoor = false)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new ScenePaletteLightProgram(MaterialRule, environmentId, image.Sha256, Row(evaluation),
            new ScenePaletteLightOutput(ScenePaletteLightOutputKind.X555Replicated, rule: MaterialRule),
            rowTable: tableId, transparentIndex: image.TransparentIndex, lensDoor: lensDoor);
    }

    /// <summary>Palettizes a picture (see the type remarks).</summary>
    /// <param name="name">The picture's name, for messages.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="rgba">r, g, b, a per pixel, row-major, top row first.</param>
    /// <param name="masked">Whether the plain material is masked: entry 0 is then the transparent entry.</param>
    /// <returns>The palettized picture.</returns>
    /// <exception cref="ArgumentException">The byte count is not the size's.</exception>
    /// <exception cref="InvalidDataException">More colors than a palette holds.</exception>
    public static TravelsSceneFadeImage Index(string name, int width, int height, ReadOnlySpan<byte> rgba,
        bool masked)
    {
        return TryIndex(name, width, height, rgba, masked) ??
               throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                   $"{name} needs {Entries(rgba, masked)} palette entries; a palette holds {MaximumEntries}."));
    }

    /// <summary>
    ///     As <see cref="Index(string, int, int, ReadOnlySpan{byte}, bool)" />, or null when the picture holds more
    ///     colors than a palette (its faded copy then
    ///     draws its plain material).
    /// </summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="rgba">r, g, b, a per pixel, row-major, top row first.</param>
    /// <param name="masked">Whether entry 0 is the transparent entry.</param>
    /// <returns>The palettized picture, or null.</returns>
    /// <exception cref="ArgumentException">The name is blank or the byte count is not the size's.</exception>
    public static TravelsSceneFadeImage? TryIndex(string name, int width, int height, ReadOnlySpan<byte> rgba,
        bool masked)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgba.Length != 4L * width * height)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} picture holds {4L * width * height} RGBA bytes; {rgba.Length} were given."),
                nameof(rgba));
        }

        var palette = new List<ScenePaletteEntry>();
        var lookup = new Dictionary<int, int>();
        if (masked)
        {
            palette.Add(new ScenePaletteEntry(0, 0, 0, 0));
        }

        var indices = new byte[width * height];
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            var at = 4 * pixel;
            if (masked && rgba[at + 3] < 128)
            {
                indices[pixel] = 0;
                continue;
            }

            var key = rgba[at] << 16 | rgba[at + 1] << 8 | rgba[at + 2];
            if (!lookup.TryGetValue(key, out var index))
            {
                if (palette.Count == MaximumEntries)
                {
                    return null;
                }

                index = palette.Count;
                lookup[key] = index;
                palette.Add(new ScenePaletteEntry(rgba[at], rgba[at + 1], rgba[at + 2], Channel));
            }

            indices[pixel] = (byte)index;
        }

        ScenePaletteEntry[] entries = [.. palette];
        var png = ScenePaletteIndexImage.EncodePng(width, height, indices, entries);
        var digest = Convert.ToHexStringLower(SHA256.HashData(png));
        int? transparent = masked ? 0 : null;
        return new TravelsSceneFadeImage(name, width, height, indices, entries, transparent, png, digest,
            ScenePaletteIndexImage.Decode(png));
    }

    /// <summary>
    ///     Palettizes an opaque atlas whose columns <paramref name="artFirst" /> to <paramref name="artLast" /> are the
    ///     game lens's side art: the entries of every other column (the ordinary picture and the guard columns) come
    ///     first, in order of first appearance, then the art's colors as entries of their OWN, in order of first
    ///     appearance, so that the table can leave them unfaded. A color both parts hold has two entries.
    /// </summary>
    /// <param name="name">The picture's name.</param>
    /// <param name="width">The atlas's width.</param>
    /// <param name="height">The atlas's height.</param>
    /// <param name="rgba">r, g, b, a per pixel, row-major, top row first; every pixel opaque.</param>
    /// <param name="artFirst">The atlas's first art column, at least 1.</param>
    /// <param name="artLast">The atlas's last art column, at least the first and inside the atlas.</param>
    /// <returns>The palettized atlas and its first art entry, or null when it needs more than 256 entries.</returns>
    /// <exception cref="ArgumentException">The name is blank or the byte count is not the size's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is not positive or the art columns are outside the atlas.</exception>
    public static (TravelsSceneFadeImage Image, int ArtEntry)? TryIndexAtlas(string name, int width, int height,
        ReadOnlySpan<byte> rgba, int artFirst, int artLast)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(artFirst, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(artLast, artFirst);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(artLast, width - 1);
        if (rgba.Length != 4L * width * height)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} picture holds {4L * width * height} RGBA bytes; {rgba.Length} were given."),
                nameof(rgba));
        }

        var palette = new List<ScenePaletteEntry>();
        var indices = new byte[width * height];
        var artEntry = 0;

        // The ordinary columns first, then the art's: each part with its own lookup.
        for (var part = 0; part < 2; part++)
        {
            var lookup = new Dictionary<int, int>();
            if (part == 1)
            {
                artEntry = palette.Count;
            }

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if ((x >= artFirst && x <= artLast) != (part == 1))
                    {
                        continue;
                    }

                    var at = 4 * (y * width + x);
                    var key = rgba[at] << 16 | rgba[at + 1] << 8 | rgba[at + 2];
                    if (!lookup.TryGetValue(key, out var index))
                    {
                        if (palette.Count == MaximumEntries)
                        {
                            return null;
                        }

                        index = palette.Count;
                        lookup[key] = index;
                        palette.Add(new ScenePaletteEntry(rgba[at], rgba[at + 1], rgba[at + 2], Channel));
                    }

                    indices[y * width + x] = (byte)index;
                }
            }
        }

        ScenePaletteEntry[] entries = [.. palette];
        var png = ScenePaletteIndexImage.EncodePng(width, height, indices, entries);
        var digest = Convert.ToHexStringLower(SHA256.HashData(png));
        return (new TravelsSceneFadeImage(name, width, height, indices, entries, null, png, digest,
            ScenePaletteIndexImage.Decode(png)), artEntry);
    }

    /// <summary>The palette entries a picture would need, for the refusal's message.</summary>
    private static int Entries(ReadOnlySpan<byte> rgba, bool masked)
    {
        var colors = new HashSet<int>();
        for (var at = 0; at + 3 < rgba.Length; at += 4)
        {
            if (masked && rgba[at + 3] < 128)
            {
                continue;
            }

            colors.Add(rgba[at] << 16 | rgba[at + 1] << 8 | rgba[at + 2]);
        }

        return colors.Count + (masked ? 1 : 0);
    }

    /// <summary>One channel times the factor, rounded half up and clamped to 255.</summary>
    private static int Scale(byte channel, double factor)
    {
        return (int)Math.Min(Channel, Math.Floor(channel * factor + 0.5));
    }
}
