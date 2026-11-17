using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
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
    ///     The level of the dungeon shade at the stops and between them: 1 at 0 and 288, 0.9 at 360, 0.8 at 432, 0.65 at
    ///     504, 0.5 at 576, 0.25 at 648, 0 at 720 and 1000. Controls that must fail: the stops one cell later (0.9 at
    ///     504) and a far stop of 580 (0.654054 at 504).
    /// </summary>
    [Fact]
    public void Level_FollowsTheFourStops()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        var shade = TravelsSceneShade.Measure(pictures, TravelsSceneArt.Cut(pictures, 2));

        Assert.Equal(288, TravelsSceneShade.NearStop);
        Assert.Equal(432, TravelsSceneShade.MiddleStop);
        Assert.Equal(576, TravelsSceneShade.FarStop);
        Assert.Equal(720, TravelsSceneShade.EndStop);
        Assert.Equal(1.0, shade.Level(0), 1e-12);
        Assert.Equal(1.0, shade.Level(288), 1e-12);
        Assert.Equal(0.9, shade.Level(360), 1e-12);
        Assert.Equal(0.8, shade.Level(432), 1e-12);
        Assert.Equal(0.65, shade.Level(504), 1e-12);
        Assert.Equal(0.5, shade.Level(576), 1e-12);
        Assert.Equal(0.25, shade.Level(648), 1e-12);
        Assert.Equal(0.0, shade.Level(720), 1e-12);
        Assert.Equal(0.0, shade.Level(1000), 1e-12);
        Assert.True(Math.Abs(shade.Level(504) - 0.9) > 1e-3, "the stops are not a cell later");
        Assert.True(Math.Abs(shade.Level(504) - 0.654054) > 1e-3, "the far stop is 576, not 580");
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
