using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The shade of a wall sheet (D9 rulings 3 and 4) on the plain synthetic pictures
///     (<see cref="TravelsSceneTestPictures" />), every expected value worked by hand from the pictures' plain colors.
/// </summary>
/// <remarks>
///     <para>
///         <b>Brightness</b> is 0.299 R + 0.587 G + 0.114 B. Dawnstar's dungeon sheet (<c>wallsi.png</c>, id 4): piece 1
///         (140, 60, 60) = 41.86 + 35.22 + 6.84 = 83.92; piece 2 four fifths, (112, 48, 48) = 67.136; piece 3 one half,
///         (70, 30, 30) = 20.93 + 21.03 = 41.96. The town sheet (<c>wallsr.png</c>, id 3): (120, 60, 60) = 77.94, then
///         62.352 and 38.97. Stormhold (<c>newwallsnok.png</c>, id 6): (180, 60, 60) = 95.88; its piece 2 as the game
///         cuts it is x 36-53: x 36-52 rows 16-118 (1,751 pixels at four fifths) and x 53 rows 30-94 (65 pixels at
///         one half, the block one column left of the game's piece 3), so B2 / B1 = (1,751 x 0.8 + 65 x 0.5) / 1,816
///         = 1,433.3 / 1,816 = 0.7892621; its piece 3, x 54-71, is one half throughout.
///     </para>
/// </remarks>
public sealed class TravelsSceneShadeTests
{
    /// <summary>
    ///     Dawnstar's dungeon art (map 2): B1 83.92, B2 67.136, B3 41.96, the wall face (the far wall, every opaque pixel
    ///     of piece 3) 41.96, so the levels are 0.8 and 0.5 and P is 0.5; the town (map 1) the same ratios over 77.94.
    ///     Controls that must fail: the near piece measured as the far (B3 = B1, FarLevel 1) and pieces 2 and 3 swapped
    ///     (MiddleLevel 0.5).
    /// </summary>
    [Fact]
    public void Measure_DawnstarDungeon_GivesTheSheetsOwnRatios()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);

        var dungeon = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 2));
        Assert.Equal("wallsi.png", dungeon.Sheet);
        Assert.Equal(83.92, dungeon.Reference, 1e-9);
        Assert.Equal(67.136, dungeon.ThreeCells, 1e-9);
        Assert.Equal(41.96, dungeon.FourCells, 1e-9);
        Assert.Equal(41.96, dungeon.WallFace, 1e-9);
        Assert.Equal(0.8, dungeon.MiddleLevel, 1e-12);
        Assert.Equal(0.5, dungeon.FarLevel, 1e-12);
        Assert.Equal(0.5, dungeon.WallFacePicture, 1e-12);
        Assert.True(Math.Abs(dungeon.FarLevel - 1) > 0.4, "the far piece is measured, not the near one");
        Assert.True(Math.Abs(dungeon.MiddleLevel - 0.5) > 0.2, "piece 2 gives the middle level, piece 3 the far one");

        var town = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 1));
        Assert.Equal("wallsr.png", town.Sheet);
        Assert.Equal(77.94, town.Reference, 1e-9);
        Assert.Equal(62.352, town.ThreeCells, 1e-9);
        Assert.Equal(38.97, town.FourCells, 1e-9);
        Assert.Equal(0.8, town.MiddleLevel, 1e-12);
        Assert.Equal(0.5, town.FarLevel, 1e-12);
        Assert.Equal(0.5, town.WallFacePicture, 1e-12);
    }

    /// <summary>
    ///     Stormhold: B1 95.88; the middle level 0.7892621, counting the far block's column x 53 that the game's piece
    ///     2 cut holds; the far level 0.5; P exactly 1 (the wall face is the reference tile, every opaque pixel of it).
    ///     Control that must fail: piece 2 measured as x 36-52 only gives 0.8.
    /// </summary>
    [Fact]
    public void Measure_Stormhold_CountsTheCutsForeignColumns()
    {
        var pictures = TravelsSceneTestPictures.Stormhold(named: false);

        var shade = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 2));

        Assert.Equal("newwallsnok.png", shade.Sheet);
        Assert.Equal(95.88, shade.Reference, 1e-9);
        Assert.Equal(0.7892621, shade.MiddleLevel, 1e-6);
        Assert.Equal(0.5, shade.FarLevel, 1e-12);
        Assert.Equal(1.0, shade.WallFacePicture, 1e-12);
        Assert.True(Math.Abs(shade.MiddleLevel - 0.8) > 1e-3, "x 53 belongs to the game's piece 2 cut");
    }

    /// <summary>
    ///     The four widths are the game's, 144, 108, 72 and 36 (<see cref="TravelsSceneCamera.GameFaceWidth" /> two to
    ///     five cells ahead), and the four stops the depths at which the camera's lens, 267.3103 pixels a cell
    ///     (<see cref="TravelsSceneCamera.FocalPixels" />, worked by hand in TravelsSceneCameraTests), draws a face one
    ///     cell wide that wide: F x 144 / w = 267.3103, 356.4137, 534.6206 and 1069.2411 (1e-3), each
    ///     also equal, to 9 decimals, to FocalPixels x 144 / w computed in the product's order, so a hard-coded stop
    ///     fails. Another lens moves all four: 288 pixels a cell gives 288, 384, 576 and 1152; 144 gives 144, 192, 288 and 576. A width that is not
    ///     positive and a lens that is not positive and finite are refused. Controls that must fail: rule /1's stops, a
    ///     count of cells (288, 432, 576 and 720), each lie more than 10 away.
    /// </summary>
    [Fact]
    public void Stops_AreWhereTheLensDrawsTheGamesWidths()
    {
        Assert.Equal(144, TravelsSceneShade.NearWidth);
        Assert.Equal(108, TravelsSceneShade.MiddleWidth);
        Assert.Equal(72, TravelsSceneShade.FarWidth);
        Assert.Equal(36, TravelsSceneShade.EndWidth);
        Assert.Equal(267.3103, TravelsSceneShade.NearStop, 1e-3);
        Assert.Equal(356.4137, TravelsSceneShade.MiddleStop, 1e-3);
        Assert.Equal(534.6206, TravelsSceneShade.FarStop, 1e-3);
        Assert.Equal(1069.2411, TravelsSceneShade.EndStop, 1e-3);
        Assert.Equal(TravelsSceneCamera.FocalPixels, TravelsSceneShade.NearStop, 1e-9);
        Assert.Equal(TravelsSceneCamera.FocalPixels * 144 / 108, TravelsSceneShade.MiddleStop, 9);
        Assert.Equal(TravelsSceneCamera.FocalPixels * 144 / 72, TravelsSceneShade.FarStop, 9);
        Assert.Equal(TravelsSceneCamera.FocalPixels * 144 / 36, TravelsSceneShade.EndStop, 9);
        Assert.Equal(288.0, TravelsSceneShade.StopDepth(144, 288), 1e-9);
        Assert.Equal(384.0, TravelsSceneShade.StopDepth(108, 288), 1e-9);
        Assert.Equal(576.0, TravelsSceneShade.StopDepth(72, 288), 1e-9);
        Assert.Equal(1152.0, TravelsSceneShade.StopDepth(36, 288), 1e-9);
        Assert.Equal(144.0, TravelsSceneShade.StopDepth(144, 144), 1e-9);
        Assert.Equal(192.0, TravelsSceneShade.StopDepth(108, 144), 1e-9);
        Assert.Equal(288.0, TravelsSceneShade.StopDepth(72, 144), 1e-9);
        Assert.Equal(576.0, TravelsSceneShade.StopDepth(36, 144), 1e-9);
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneShade.StopDepth(0, 288));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneShade.StopDepth(144, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneShade.StopDepth(144, -288));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneShade.StopDepth(144, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TravelsSceneShade.StopDepth(144, double.PositiveInfinity));
        Assert.True(Math.Abs(TravelsSceneShade.NearStop - 288) > 10, "rule /1's near stop, two cells");
        Assert.True(Math.Abs(TravelsSceneShade.MiddleStop - 432) > 10, "rule /1's middle stop, three cells");
        Assert.True(Math.Abs(TravelsSceneShade.FarStop - 576) > 10, "rule /1's far stop, four cells");
        Assert.True(Math.Abs(TravelsSceneShade.EndStop - 720) > 10, "rule /1's black stop, five cells");
    }

    /// <summary>
    ///     The dungeon shade (0.8, 0.5) by the width on screen, linear in the width: 1 at 200 and 144, 0.9 at 126, 0.8
    ///     at 108, 0.65 at 90, 0.5 at 72, 0.25 at 54, 0 at 36 and 20 and for a width that is not a number. Control that
    ///     must fail: at w = 54, the depth 8 F / 3, a line in depth from the far stop (2 F, 0.5) to the black stop
    ///     (4 F, 0) gives 0.5 x (4 - 8 / 3) / 2 = 1 / 3.
    /// </summary>
    [Fact]
    public void LevelAtWidth_IsLinearInTheWidth()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        var shade = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 2));

        Assert.Equal(1.0, shade.LevelAtWidth(200), 1e-12);
        Assert.Equal(1.0, shade.LevelAtWidth(144), 1e-12);
        Assert.Equal(0.9, shade.LevelAtWidth(126), 1e-12);
        Assert.Equal(0.8, shade.LevelAtWidth(108), 1e-12);
        Assert.Equal(0.65, shade.LevelAtWidth(90), 1e-12);
        Assert.Equal(0.5, shade.LevelAtWidth(72), 1e-12);
        Assert.Equal(0.25, shade.LevelAtWidth(54), 1e-12);
        Assert.Equal(0.0, shade.LevelAtWidth(36), 1e-12);
        Assert.Equal(0.0, shade.LevelAtWidth(20), 1e-12);
        Assert.Equal(0.0, shade.LevelAtWidth(double.NaN), 1e-12);
        Assert.True(Math.Abs(shade.LevelAtWidth(54) - 1 / 3.0) > 0.05, "linear in the width, not in depth");
    }

    /// <summary>
    ///     The dungeon shade by view depth under the camera's lens (F = 267.3103, F x 144 = 38,492.68): exactly 1 at 0,
    ///     264 and the near stop; 0.9128274 at 300 (w 128.30893); 0.8 at the middle stop; 0.6224602 at 444 (w
    ///     86.69522); 0.5 at the far stop; 0.25 where w is 54 (depth 712.827); 0.0346206 at 1000 (w 38.49268); exactly
    ///     0 at the black stop, 1070 and 5000. Controls that must fail: a line in depth between the stops (0.926625 at
    ///     300, 0.652554 at 444, 0.0647575 at 1000) and rule /1's count of cells (0.9833333 at 300, 0 at 1000).
    /// </summary>
    [Fact]
    public void Level_IsKeyedToTheSizeOnScreen()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        var shade = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 2));
        var halfway = TravelsSceneShade.StopDepth(54, TravelsSceneCamera.FocalPixels);

        Assert.Equal(1.0, shade.Level(0));
        Assert.Equal(1.0, shade.Level(264));
        Assert.Equal(1.0, shade.Level(TravelsSceneShade.NearStop));
        Assert.Equal(0.9128274, shade.Level(300), 1e-5);
        Assert.Equal(0.8, shade.Level(TravelsSceneShade.MiddleStop), 1e-9);
        Assert.Equal(0.6224602, shade.Level(444), 1e-5);
        Assert.Equal(0.5, shade.Level(TravelsSceneShade.FarStop), 1e-9);
        Assert.Equal(712.827, halfway, 1e-2);
        Assert.Equal(0.25, shade.Level(halfway), 1e-9);
        Assert.Equal(0.0346206, shade.Level(1000), 1e-5);
        Assert.Equal(0.0, shade.Level(TravelsSceneShade.EndStop));
        Assert.Equal(0.0, shade.Level(1070));
        Assert.Equal(0.0, shade.Level(5000));
        Assert.True(Math.Abs(shade.Level(300) - 0.926625) > 5e-3, "linear in the width, not in depth (300)");
        Assert.True(Math.Abs(shade.Level(444) - 0.652554) > 5e-3, "linear in the width, not in depth (444)");
        Assert.True(Math.Abs(shade.Level(1000) - 0.0647575) > 5e-3, "linear in the width, not in depth (1000)");
        Assert.True(Math.Abs(shade.Level(300) - 0.9833333) > 5e-3, "rule /1's count of cells (300)");
        Assert.True(shade.Level(1000) > 0.03, "rule /1 was black from 720");
    }

    /// <summary>
    ///     Another lens moves the whole curve: under 144 pixels a cell (F x 144 = 20,736) the dungeon shade is exactly 1
    ///     at 144, 0.8857142857 at 168 (w 123.43), 0.8 at 192, 0.5 at 288, 0.25 at 384, 0.076 at 500 (w 41.472) and
    ///     exactly 0 at 576, where the camera's own lens gives 0.7353446 at 384 (w 100.24135). A lens that is not
    ///     positive and finite is refused. Control that must fail: a level that ignores the lens it is given.
    /// </summary>
    [Fact]
    public void LevelThroughLens_MovesTheCurveWithTheLens()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        var shade = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 2));

        Assert.Equal(1.0, shade.LevelThroughLens(144, 144));
        Assert.Equal(0.8857142857, shade.LevelThroughLens(168, 144), 1e-9);
        Assert.Equal(0.8, shade.LevelThroughLens(192, 144), 1e-12);
        Assert.Equal(0.5, shade.LevelThroughLens(288, 144), 1e-12);
        Assert.Equal(0.25, shade.LevelThroughLens(384, 144), 1e-12);
        Assert.Equal(0.076, shade.LevelThroughLens(500, 144), 1e-12);
        Assert.Equal(0.0, shade.LevelThroughLens(576, 144));
        Assert.Equal(0.7353446, shade.Level(384), 1e-5);
        Assert.True(Math.Abs(shade.LevelThroughLens(384, 144) - shade.Level(384)) > 0.4, "the lens given is read");
        Assert.Throws<ArgumentOutOfRangeException>(() => shade.LevelThroughLens(300, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => shade.LevelThroughLens(300, double.NaN));
    }

    /// <summary>
    ///     A piece without an opaque pixel gives no brightness and is refused with its columns named: Dawnstar's
    ///     <c>wallsi.png</c> with x 36-71 transparent everywhere. (The art no longer cuts on that sheet, its eye
    ///     reading the same columns, so the piece is measured directly.) The wall face's own refusal names it. Control
    ///     that must fail: the same piece on the plain sheet gives 67.136.
    /// </summary>
    [Fact]
    public void Measure_RefusesAPieceWithoutAnOpaquePixel()
    {
        var holed = TravelsSceneTestPictures.Dawnstar(named: false, change: static (name, x, _) => Hole(name, x));

        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneShade.PieceBrightness(holed["wallsi.png"], TravelsViewGame.Dawnstar, 2));
        Assert.Equal("wallsi.png has no opaque pixel in columns 36 to 71: Dawnstar's face 3 cells ahead gives no " +
                     "brightness.", error.Message);
        var empty = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneShade.Brightness(new byte[8], "the wall face"));
        Assert.Equal("the wall face has no opaque pixel, so it gives no brightness.", empty.Message);

        var plain = TravelsSceneTestPictures.Dawnstar(named: false);
        Assert.Equal(67.136, TravelsSceneShade.PieceBrightness(plain["wallsi.png"], TravelsViewGame.Dawnstar, 2),
            1e-9);
    }

    /// <summary>A transparent pixel in <c>wallsi.png</c>'s columns 36 to 71, else the pattern's.</summary>
    private static (byte, byte, byte, byte)? Hole(string name, int x)
    {
        if (name == "wallsi.png" && x is >= 36 and <= 71)
        {
            return (0, 0, 0, 0);
        }

        return null;
    }
}
