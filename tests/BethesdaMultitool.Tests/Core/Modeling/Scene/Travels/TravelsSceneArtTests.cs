using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The art cut from synthetic pictures whose every pixel names its picture, column and row
///     (<see cref="TravelsSceneTestPictures" />): which pictures and columns, the opaque-row rule, the eye, the gate's
///     rows, the derived colors, and each refusal's exact text.
/// </summary>
public sealed class TravelsSceneArtTests
{
    /// <summary>
    ///     Dawnstar map 2: the wall tile is wallsi.png x 0-35, y 10-140 (131 rows; pixel (u, v) = (u, v + 10, 4) with
    ///     alpha 0 only at (5, 40), so it is transparent), the far tile's rows 20 and 110 give a = 10, b = 30 and the eye
    ///     131 x 30 / 40 = 98.25; the gate is gate.png y 2-129 (128 rows, opaque), from Y 140 - 129 - 8 = 3 to
    ///     141 - 2 - 8 = 131; the closing face is floorIce.png y 10-140 (rows 0 and 130 green 250, the others 120);
    ///     the ceiling (18, 40, 2) is rows 0 to 9 and the floor (18, 200, 2) rows 141 to 155. Mutations that fail it: a
    ///     ceiling over rows 0 to T gives green 59; a floor over rows B to 155, or 141 to 156, gives 203; a tile cut 18
    ///     wide gives width 18; a far tile read from the reference columns gives a = 0 and refusal A6.
    /// </summary>
    [Fact]
    public void Dawnstar_ADungeon_CutsTheIceSheet()
    {
        var art = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 2);

        Assert.Same(TravelsViewGame.Dawnstar, art.Game);
        Assert.Equal(2, art.ViewerMapId);
        AssertCut(art.Wall, "wallsi.png", 0, 10, 36, 131, true);
        AssertPixels(art.Wall, static (u, v) => ((byte)u, (byte)(v + 10), 4, WallsiAlpha(u, v)));
        Assert.Equal(131f, art.WallHeight);
        Assert.Equal(20, art.FarFirstRow);
        Assert.Equal(110, art.FarLastRow);
        Assert.Equal(98.25, art.EyeHeight, 1e-4);

        Assert.NotNull(art.Gate);
        AssertCut(art.Gate, "gate.png", 0, 2, 36, 128, false);
        AssertPixels(art.Gate, static (u, v) => ((byte)u, (byte)(v + 2), 5, 255));
        Assert.Equal(3f, art.GateBottom);
        Assert.Equal(131f, art.GateTop);

        Assert.Equal("floorIce.png", art.FloorPicture);
        AssertCut(art.Closing, "floorIce.png", 0, 10, 36, 131, false);
        AssertPixels(art.Closing, static (u, v) => ((byte)u, ClosingGreen(v, 130), 2, 255));
        Assert.Equal(new TravelsSceneColor(18, 40, 2), art.Ceiling);
        Assert.Equal(new TravelsSceneColor(18, 200, 2), art.Floor);
        Assert.Equal(141, art.FloorFirstRow);
        Assert.Equal(155, art.FloorLastRow);
        Assert.Equal(new TravelsSceneMetrics(131, 36, 36, true, 3, 131, 36), art.Metrics);
    }

    /// <summary>
    ///     Dawnstar map 1, the town: wallsr.png y 10-142 (133 rows), far rows 22 and 111 (a = 12, b = 31), the eye
    ///     133 x 31 / 43 = 95.884 (within 1e-3), the gate from Y 5 to 133, floor3.png with the ceiling (18, 40, 1) and
    ///     the floor (18, 200, 1) over rows 143 to 155. Control: map 2's wall and closing pictures differ from the
    ///     town's (wallsi.png and floorIce.png: the viewer's map picks them, S6 2.4), while the gate stays gate.png for
    ///     both (S6 2.3: its selector does not depend on the map).
    /// </summary>
    [Fact]
    public void Dawnstar_TheTown_CutsBrickAndFloor3()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar();
        var town = TravelsSceneArt.Cut(pictures, 1);
        var dungeon = TravelsSceneArt.Cut(pictures, 2);

        AssertCut(town.Wall, "wallsr.png", 0, 10, 36, 133, false);
        AssertPixels(town.Wall, static (u, v) => ((byte)u, (byte)(v + 10), 3, 255));
        Assert.Equal(133f, town.WallHeight);
        Assert.Equal(22, town.FarFirstRow);
        Assert.Equal(111, town.FarLastRow);
        Assert.Equal(95.884, town.EyeHeight, 1e-3);
        Assert.NotNull(town.Gate);
        Assert.Equal(5f, town.GateBottom);
        Assert.Equal(133f, town.GateTop);
        Assert.Equal("floor3.png", town.FloorPicture);
        AssertCut(town.Closing, "floor3.png", 0, 10, 36, 133, false);
        Assert.Equal(new TravelsSceneColor(18, 40, 1), town.Ceiling);
        Assert.Equal(new TravelsSceneColor(18, 200, 1), town.Floor);
        Assert.Equal(143, town.FloorFirstRow);
        Assert.Equal(155, town.FloorLastRow);

        Assert.NotEqual(dungeon.Wall.Picture, town.Wall.Picture);
        Assert.NotEqual(dungeon.Closing.Picture, town.Closing.Picture);
        Assert.NotNull(dungeon.Gate);
        Assert.Equal("gate.png", dungeon.Gate.Picture);
        Assert.Equal("gate.png", town.Gate.Picture);
    }

    /// <summary>
    ///     Stormhold, maps 1 and 2 alike: newwallsnok.png x 18-35, y 9-147 (18 x 139; alpha 0 only at (17, 138)),
    ///     far rows 16 and 118 (a = 7, b = 29), the eye 139 x 29 / 36 = 111.972 (within 1e-3), no gate (bottom and top
    ///     0), floor3.png with the ceiling (18, 40, 1) and the floor (18, 200, 1) over rows 148 to 155. Mutation that
    ///     fails it: strip 0 (x 0-17) is opaque from row 0, so a cut at X 0 would give height 176 and refusal A3.
    /// </summary>
    [Fact]
    public void Stormhold_EveryMap_CutsStripOne()
    {
        var pictures = TravelsSceneTestPictures.Stormhold();
        var camp = TravelsSceneArt.Cut(pictures, 1);
        var dungeon = TravelsSceneArt.Cut(pictures, 2);

        foreach (var art in new[] { camp, dungeon })
        {
            AssertCut(art.Wall, "newwallsnok.png", 18, 9, 18, 139, true);
            AssertPixels(art.Wall, static (u, v) => ((byte)(u + 18), (byte)(v + 9), 6, StripOneAlpha(u, v)));
            Assert.Equal(139f, art.WallHeight);
            Assert.Equal(16, art.FarFirstRow);
            Assert.Equal(118, art.FarLastRow);
            Assert.Equal(111.972, art.EyeHeight, 1e-3);
            Assert.Null(art.Gate);
            Assert.Equal(0f, art.GateBottom);
            Assert.Equal(0f, art.GateTop);
            Assert.Equal("floor3.png", art.FloorPicture);
            AssertCut(art.Closing, "floor3.png", 0, 9, 36, 139, false);
            Assert.Equal(new TravelsSceneColor(18, 40, 1), art.Ceiling);
            Assert.Equal(new TravelsSceneColor(18, 200, 1), art.Floor);
            Assert.Equal(148, art.FloorFirstRow);
            Assert.Equal(155, art.FloorLastRow);
        }

        Assert.True(camp.Wall.Rgba.SequenceEqual(dungeon.Wall.Rgba), "Stormhold's maps cut different wall bytes.");
        Assert.True(camp.Closing.Rgba.SequenceEqual(dungeon.Closing.Rgba), "Stormhold's maps cut different closings.");
    }

    /// <summary>
    ///     Each refusal with its exact text: A1 (wallsi.png x 0-35 transparent), A3 (wallsi.png opaque from row 0 in
    ///     x 0-35), A4 (wallsi.png x 0-35 opaque down to row 155), A6 (x 36-71 given rows 10-140, the reference
    ///     tile's), A7 (gate.png opaque in rows 0 to 137: its bottom 140 - 137 - 8 = -5 is below 0 and its top
    ///     141 - 0 - 8 = 133 above the wall's 131; one text either way), and A7 on each condition alone: rows 0 to 129
    ///     (bottom 140 - 129 - 8 = 3, top 133 above 131) and rows 2 to 137 (bottom -5, top 141 - 2 - 8 = 131).
    /// </summary>
    [Fact]
    public void Refusals_NameTheirCause()
    {
        AssertRefused(static (name, x, y) => Transparent(name == "wallsi.png" && x <= 35, x, y),
            "wallsi.png draws nothing in columns 0 to 35: Dawnstar's wall tile two cells ahead has no opaque " +
            "pixel there.");
        AssertRefused(static (name, x, y) => Opaque(name == "wallsi.png" && x <= 35 && y < 10, x, y),
            "The wall tile starts at row 0 of wallsi.png, so no background row lies above it to give the ceiling " +
            "color.");
        AssertRefused(static (name, x, y) => Opaque(name == "wallsi.png" && x <= 35 && y is > 140 and <= 155, x, y),
            "The wall tile ends at row 155 of wallsi.png; floorIce.png has no row below it within the view's 156 " +
            "rows to give the floor color.");
        AssertRefused(static (name, x, y) => FarAsReference(name, x, y),
            "The faces two and three cells ahead (rows 10 to 140 and 10 to 140 of wallsi.png) do not narrow toward " +
            "a horizon, so no eye height follows from them.");
        AssertRefused(static (name, x, y) => Opaque(name == "gate.png" && x <= 35 && y <= 137, x, y),
            "gate.png rows 0 to 137, drawn 8 rows down, reach outside the wall's rows 10 to 140.");
        AssertRefused(static (name, x, y) => Opaque(name == "gate.png" && x <= 35 && y <= 129, x, y),
            "gate.png rows 0 to 129, drawn 8 rows down, reach outside the wall's rows 10 to 140.");
        AssertRefused(static (name, x, y) => Opaque(name == "gate.png" && x <= 35 && y is >= 2 and <= 137, x, y),
            "gate.png rows 2 to 137, drawn 8 rows down, reach outside the wall's rows 10 to 140.");
    }

    /// <summary>
    ///     The floor color is the mean over every row of its range: with floorIce.png row 150 set to green 0, the floor
    ///     rows 141 to 155 give green (14 x 36 x 200 + 270) / 540 = 101070 / 540, rounded down 187, while a mean over
    ///     one row of the range gives 200 or 0 (every other row of a band is the same). The ceiling stays (18, 40, 2).
    /// </summary>
    [Fact]
    public void Dawnstar_TheFloorColor_MeansEveryRowOfItsRange()
    {
        var art = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(change: FloorIceRow150), 2);

        Assert.Equal(new TravelsSceneColor(18, 187, 2), art.Floor);
        Assert.Equal(new TravelsSceneColor(18, 40, 2), art.Ceiling);
        Assert.Equal(141, art.FloorFirstRow);
        Assert.Equal(155, art.FloorLastRow);
    }

    // floorIce.png row 150 in green 0, every other pixel the pattern's.
    private static (byte, byte, byte, byte)? FloorIceRow150(string name, int x, int y)
    {
        if (name != "floorIce.png" || y != 150)
        {
            return null;
        }

        return ((byte)x, 0, 2, 255);
    }

    private static void AssertRefused(Func<string, int, int, (byte, byte, byte, byte)?> change, string message)
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(change: change);
        var error = Assert.Throws<InvalidDataException>(() => TravelsSceneArt.Cut(pictures, 2));
        Assert.Equal(message, error.Message);
    }

    private static (byte, byte, byte, byte)? Transparent(bool applies, int x, int y)
    {
        if (!applies)
        {
            return null;
        }

        return ((byte)x, (byte)y, 4, 0);
    }

    private static (byte, byte, byte, byte)? Opaque(bool applies, int x, int y)
    {
        if (!applies)
        {
            return null;
        }

        return ((byte)x, (byte)y, 4, 255);
    }

    // x 36-71 of wallsi.png opaque exactly in rows 10 to 140, the reference tile's rows.
    private static (byte, byte, byte, byte)? FarAsReference(string name, int x, int y)
    {
        if (name != "wallsi.png" || x is < 36 or > 71)
        {
            return null;
        }

        byte alpha = 0;
        if (y is >= 10 and <= 140)
        {
            alpha = 255;
        }

        return ((byte)x, (byte)y, 4, alpha);
    }

    private static byte WallsiAlpha(int u, int v)
    {
        if (u == 5 && v == 40)
        {
            return 0;
        }

        return 255;
    }

    private static byte StripOneAlpha(int u, int v)
    {
        if (u == 17 && v == 138)
        {
            return 0;
        }

        return 255;
    }

    private static byte ClosingGreen(int v, int last)
    {
        if (v == 0 || v == last)
        {
            return 250;
        }

        return 120;
    }

    private static void AssertCut(TravelsSceneCut? cut, string picture, int x, int y, int width, int height,
        bool transparent)
    {
        Assert.NotNull(cut);
        Assert.Equal(picture, cut.Picture);
        Assert.Equal(x, cut.X);
        Assert.Equal(y, cut.Y);
        Assert.Equal(width, cut.Width);
        Assert.Equal(height, cut.Height);
        Assert.Equal(transparent, cut.HasTransparency);
        Assert.Equal(4 * width * height, cut.Rgba.Length);
        Assert.Equal(64, cut.PictureSha256.Length);
    }

    private static void AssertPixels(TravelsSceneCut? cut, Func<int, int, (byte, byte, byte, byte)> expected)
    {
        Assert.NotNull(cut);
        for (var v = 0; v < cut.Height; v++)
        {
            for (var u = 0; u < cut.Width; u++)
            {
                var at = 4 * (v * cut.Width + u);
                var actual = (cut.Rgba[at], cut.Rgba[at + 1], cut.Rgba[at + 2], cut.Rgba[at + 3]);
                if (actual != expected(u, v))
                {
                    Assert.Fail($"{cut.Picture} cut pixel ({u}, {v}) is {actual}, not {expected(u, v)}.");
                }
            }
        }
    }
}
