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
    /// <summary>
    ///     The measured cuts: Dawnstar's town (map 1) and a dungeon (map 2), Stormhold's map 2; for each the wall tile
    ///     (picture, columns, rows, transparency), the far rows, the eye, the gate, the closing face and the two colors.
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
                AssertDawnstar(TravelsSceneArt.Cut(pictures, 1), "wallsr.png", "floor3.png",
                    new TravelsSceneColor(106, 106, 106), new TravelsSceneColor(97, 97, 97), root);
                AssertDawnstar(TravelsSceneArt.Cut(pictures, 2), "wallsi.png", "floorIce.png",
                    new TravelsSceneColor(142, 195, 255), new TravelsSceneColor(116, 182, 255), root);
                continue;
            }

            var art = TravelsSceneArt.Cut(TravelsPictureStore.Read(TravelsViewGame.Stormhold, root), 2);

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

    private static void AssertDawnstar(TravelsSceneArt art, string wall, string floor, TravelsSceneColor ceiling,
        TravelsSceneColor floorColor, string root)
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
