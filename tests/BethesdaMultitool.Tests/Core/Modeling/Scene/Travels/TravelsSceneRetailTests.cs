using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the art cut from the retail installs: both Stormhold JARs and the
///     unpacked tree, the Dawnstar JAR and its unpacked tree, each that is staged, read through
///     <see cref="TravelsPictureStore" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Every row and column literal is Measured on 2026-11-15 by an independent reader of
///         the PNG files (TRAVELS-3D/measure/strip_rows-result.txt, the line given beside it); the eye, the gate's Y and
///         the colors are worked out by hand from those rows with the rules of design 2.3; none is the cutter's output. The colors
///         are allowed 1 per channel: the measurement prints each row's mean rounded down (strip_rows.py line 135), so
///         the mean of the printed row means lies less than 1 below the mean over every pixel, and the two rounded
///         values differ by at most 1.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsSceneRetailTests
{
    // The tile rows checked and the picture rows they take, worked by hand from the measured art (TRAVELS-3D D7
    // 2.1.7): Stormhold top 8, wall 140, a 7, b 28; Dawnstar (town and dungeon) top 8, wall 138, a 8, b 28.
    private static readonly int[] SampledRows = [0, 27, 54, 81, 107];

    private static readonly int[] StormholdFloorRows = [110, 117, 125, 135, 147];

    private static readonly int[] StormholdCeilingRows = [17, 15, 13, 11, 8];

    private static readonly int[] DawnstarFloorRows = [110, 116, 124, 134, 145];

    private static readonly int[] DawnstarCeilingRows = [18, 16, 14, 11, 8];

    /// <summary>
    ///     The measured cuts: Dawnstar's town (map 1) and a dungeon (map 2), Stormhold's map 2; for each the wall tile
    ///     (picture, columns, rows, transparency), the far rows, the eye, the gate, the closing face and the two colors;
    ///     the horizon (Stormhold 8 + 140 x 7 / 35 = 36, Dawnstar 8 + 138 x 8 / 36 = 38.667) and the two tiles,
    ///     36 x 108, each sampled row equal to its picture row's columns 0 to 35 (Stormhold floor 110 to 147, ceiling
    ///     17 to 8;
    ///     Dawnstar floor 110 to 145, ceiling 18 to 8, the town's from floor3.png, the dungeon's from floorIce.png).
    ///     A wrong piece, width, row rule or picture choice fails it.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailArt_HasTheMeasuredCuts(bool dawnstar)
    {
        foreach (var root in Roots(dawnstar))
        {
            if (dawnstar)
            {
                var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, root);
                AssertDawnstar(TravelsSceneArt.Cut(pictures, 1), pictures, "wallsr.png", "floor3.png",
                    new TravelsSceneColor(106, 106, 106), new TravelsSceneColor(97, 97, 97), root);
                AssertDawnstar(TravelsSceneArt.Cut(pictures, 2), pictures, "wallsi.png", "floorIce.png",
                    new TravelsSceneColor(142, 195, 255), new TravelsSceneColor(116, 182, 255), root);
                continue;
            }

            var stormhold = TravelsPictureStore.Read(TravelsViewGame.Stormhold, root);
            var art = TravelsSceneArt.Cut(stormhold, 2);

            // Measured (strip_rows-result.txt lines 666-668): newwallsnok.png x 18-19 rows 8..146, x 20-34 rows
            // 8..147, x 35 rows 8..146, so the cut is x 18-35, y 8-147 and holds transparent texels.
            AssertCut(art.Wall, "newwallsnok.png", 18, 8, 18, 140, true, root);
            Assert.Equal(140f, art.WallHeight);

            // Measured (lines 669-671): x 36 rows 15..118, x 37-52 rows 15..119, x 53 rows 24..88.
            Assert.Equal(15, art.FarFirstRow);
            Assert.Equal(119, art.FarLastRow);
            Assert.Equal(112.0, art.EyeHeight, 1e-3);
            Assert.Null(art.Gate);
            Assert.Equal("floor3.png", art.FloorPicture);
            AssertCut(art.Closing, "floor3.png", 0, 8, 36, 140, false, root);

            // Measured (lines 754-761, rows 0 to 7; lines 902-909, rows 148 to 155).
            AssertNear(new TravelsSceneColor(107, 107, 107), art.Ceiling, root);
            AssertNear(new TravelsSceneColor(98, 98, 98), art.Floor, root);
            Assert.Equal(148, art.FloorFirstRow);
            Assert.Equal(155, art.FloorLastRow);

            // Worked by hand (TRAVELS-3D D7 2.1.7): horizon 36; floor rows 110 to 147, ceiling 17 to 8.
            Assert.Equal(36.0, art.Horizon, 1e-9);
            AssertTile(art.FloorTile, stormhold["floor3.png"], 110, 147, StormholdFloorRows, root);
            AssertTile(art.CeilingTile, stormhold["floor3.png"], 17, 8, StormholdCeilingRows, root);
        }
    }

    /// <summary>
    ///     The JAR's and the tree's art (and both Stormhold JARs') are equal in every number and every cut byte, for
    ///     maps 1 and 2: a consistency check only, which tells nothing about the rule. Skips when fewer than two roots
    ///     are staged.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailArt_JarAndTreeCutTheSame(bool dawnstar)
    {
        var roots = Roots(dawnstar);
        Assert.SkipWhen(roots.Count < 2, "Only one root of the game is staged; nothing to compare.");
        var game = TravelsViewGame.Stormhold;
        if (dawnstar)
        {
            game = TravelsViewGame.Dawnstar;
        }

        var first = TravelsPictureStore.Read(game, roots[0]);
        foreach (var root in roots.Skip(1))
        {
            var other = TravelsPictureStore.Read(game, root);
            for (var map = 1; map <= 2; map++)
            {
                AssertSameArt(TravelsSceneArt.Cut(first, map), TravelsSceneArt.Cut(other, map),
                    roots[0] + " | " + root);
            }
        }
    }

    private static void AssertDawnstar(TravelsSceneArt art, TravelsViewPictures pictures, string wall, string floor,
        TravelsSceneColor ceiling, TravelsSceneColor floorColor, string root)
    {
        // Measured (strip_rows-result.txt line 6 for wallsi.png, line 122 for wallsr.png): x 0-35 rows 8..145,
        // 138 drawn rows, equal to the span: Measured, no transparent texel in the cut (strip_rows.py line 109
        // counts the opaque rows of each column).
        AssertCut(art.Wall, wall, 0, 8, 36, 138, false, root);
        Assert.Equal(138f, art.WallHeight);

        // Measured (lines 7 and 123): x 36-71 rows 16..117.
        Assert.Equal(16, art.FarFirstRow);
        Assert.Equal(117, art.FarLastRow);
        Assert.Equal(107.333, art.EyeHeight, 1e-3);

        // Measured (line 241): gate.png x 0-35 rows 0..137, drawn 8 rows down: Y 145 - 137 - 8 = 0 to 146 - 0 - 8.
        // 138 drawn rows, equal to the span: Measured, no transparent texel in the cut.
        AssertCut(art.Gate, "gate.png", 0, 0, 36, 138, false, root);
        Assert.Equal(0f, art.GateBottom);
        Assert.Equal(138f, art.GateTop);
        Assert.Equal(floor, art.FloorPicture);
        AssertCut(art.Closing, floor, 0, 8, 36, 138, false, root);

        // Measured: floorIce.png rows 0-7 at lines 260-267 and rows 146-155 at lines 406-415; floor3.png rows 0-7 at
        // lines 450-457 and rows 146-155 at lines 596-605.
        AssertNear(ceiling, art.Ceiling, root);
        AssertNear(floorColor, art.Floor, root);
        Assert.Equal(146, art.FloorFirstRow);
        Assert.Equal(155, art.FloorLastRow);

        // Worked by hand (TRAVELS-3D D7 2.1.7): horizon 38.667; floor rows 110 to 145, ceiling 18 to 8.
        Assert.Equal(38.666666666666664, art.Horizon, 1e-9);
        AssertTile(art.FloorTile, pictures[floor], 110, 145, DawnstarFloorRows, root);
        AssertTile(art.CeilingTile, pictures[floor], 18, 8, DawnstarCeilingRows, root);
    }

    private static void AssertTile(TravelsSceneTile tile, TravelsPicture picture, int far, int near, int[] rows,
        string root)
    {
        var where = root + ": " + picture.Name;
        Assert.True(string.Equals(picture.Name, tile.Picture, StringComparison.Ordinal),
            where + " is " + tile.Picture);
        Assert.True((36, 108, far, near) == (tile.Width, tile.Height, tile.FarRow, tile.NearRow),
            $"{where}: a {tile.Width} x {tile.Height} tile of rows {tile.FarRow} to {tile.NearRow}.");
        for (var index = 0; index < SampledRows.Length; index++)
        {
            var row = SampledRows[index];
            var expected = picture.Rgba.Slice(4 * rows[index] * picture.Width, 4 * 36);
            Assert.True(tile.Rgba.AsSpan(4 * 36 * row, 4 * 36).SequenceEqual(expected),
                $"{where}: tile row {row} is not picture row {rows[index]}.");
        }
    }

    private static void AssertCut(TravelsSceneCut? cut, string picture, int x, int y, int width, int height,
        bool transparent, string root)
    {
        Assert.NotNull(cut);
        var where = root + ": " + picture;
        Assert.True(string.Equals(picture, cut.Picture, StringComparison.Ordinal), where + " is " + cut.Picture);
        Assert.True((x, y, width, height) == (cut.X, cut.Y, cut.Width, cut.Height),
            $"{where} is cut at ({cut.X}, {cut.Y}), {cut.Width} x {cut.Height}.");
        Assert.True(transparent == cut.HasTransparency, $"{where}: transparent {cut.HasTransparency}.");
    }

    private static void AssertNear(TravelsSceneColor expected, TravelsSceneColor actual, string root)
    {
        var near = Math.Abs(expected.R - actual.R) <= 1 && Math.Abs(expected.G - actual.G) <= 1 &&
                   Math.Abs(expected.B - actual.B) <= 1;
        Assert.True(near, $"{root}: the color is {actual}, the measured {expected} (within 1).");
    }

    private static void AssertSameArt(TravelsSceneArt expected, TravelsSceneArt actual, string where)
    {
        AssertSameCut(expected.Wall, actual.Wall, where);
        AssertSameCut(expected.Closing, actual.Closing, where);
        Assert.Equal(expected.Gate is null, actual.Gate is null);
        if (expected.Gate is not null && actual.Gate is not null)
        {
            AssertSameCut(expected.Gate, actual.Gate, where);
        }

        Assert.Equal(expected.Metrics, actual.Metrics);
        Assert.Equal(expected.EyeHeight, actual.EyeHeight);
        Assert.Equal(expected.FarFirstRow, actual.FarFirstRow);
        Assert.Equal(expected.FarLastRow, actual.FarLastRow);
        Assert.Equal(expected.FloorPicture, actual.FloorPicture);
        Assert.Equal(expected.FloorFirstRow, actual.FloorFirstRow);
        Assert.Equal(expected.FloorLastRow, actual.FloorLastRow);
        Assert.Equal(expected.Ceiling, actual.Ceiling);
        Assert.Equal(expected.Floor, actual.Floor);
        Assert.Equal(expected.Horizon, actual.Horizon);
        AssertSameTile(expected.FloorTile, actual.FloorTile, where);
        AssertSameTile(expected.CeilingTile, actual.CeilingTile, where);
    }

    // Field by field, as a cut: a tile is a record holding a byte array.
    private static void AssertSameTile(TravelsSceneTile expected, TravelsSceneTile actual, string where)
    {
        Assert.Equal(expected.Picture, actual.Picture);
        Assert.Equal((expected.FarRow, expected.NearRow), (actual.FarRow, actual.NearRow));
        Assert.Equal(expected.PictureSha256, actual.PictureSha256);
        Assert.True(expected.Rgba.SequenceEqual(actual.Rgba), where + ": the " + expected.Picture + " tiles differ.");
    }

    // Field by field: a cut is a record holding a byte array, and record equality compares the array by reference.
    private static void AssertSameCut(TravelsSceneCut expected, TravelsSceneCut actual, string where)
    {
        Assert.Equal(expected.Picture, actual.Picture);
        Assert.Equal((expected.X, expected.Y, expected.Width, expected.Height),
            (actual.X, actual.Y, actual.Width, actual.Height));
        Assert.Equal(expected.HasTransparency, actual.HasTransparency);
        Assert.Equal(expected.PictureSha256, actual.PictureSha256);
        Assert.True(expected.Rgba.SequenceEqual(actual.Rgba), where + ": the " + expected.Picture + " cuts differ.");
    }

    /// <summary>The game's staged roots (JARs, then the unpacked tree); skips when none is staged.</summary>
    private static List<string> Roots(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        if (dawnstar)
        {
            var dawnstarRoots = new[]
            {
                RealAssetPaths.Travels.DawnstarJar(),
                RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                    "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))
            }.OfType<string>().ToList();
            Assert.SkipWhen(dawnstarRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
            return dawnstarRoots;
        }

        var stormholdRoots = new[]
        {
            RealAssetPaths.Travels.StormholdJar(),
            RealAssetPaths.Travels.StormholdAlternateJar(),
            RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))
        }.OfType<string>().ToList();
        Assert.SkipWhen(stormholdRoots.Count == 0, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        return stormholdRoots;
    }
}
