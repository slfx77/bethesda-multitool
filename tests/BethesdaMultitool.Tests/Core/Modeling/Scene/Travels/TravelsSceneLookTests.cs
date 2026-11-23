using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The floor and ceiling tiles of a Stormhold or Dawnstar map model (<see cref="TravelsSceneLook" />,
///     TRAVELS-3D D7): the horizon, the picture row each tile row takes, the tile's pixels from a row-coded
///     picture (<see cref="TravelsSceneRowPictures" />), the transparency flag, the clamp, the refusals and the art's
///     own two tiles.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values</b>, worked by hand with the integer recipe (design 2.1.3 and 2.1.7): tile row j
///         lies D / 216 cells ahead, D = 2 x 108 x 3 - 2 j - 1 = 647 - 2 j (647, 593, 539, 485, 433 at j = 0,
///         27, 54, 81, 107); the floor row is top + floor((H a D + 432 H b) / ((a + b) D)), the ceiling row
///         top + floor(H a (D - 432) / ((a + b) D)). The four arts (top, H, a, b): Stormhold retail
///         (8, 140, 7, 28), Dawnstar retail (8, 138, 8, 28), the synthetic Stormhold (9, 139, 7, 29) and the
///         synthetic Dawnstar dungeon (10, 131, 10, 30) of <see cref="TravelsSceneTestPictures" />. Example, the
///         synthetic dungeon at j = 0: (1,310 x 647 + 1,697,760) / (40 x 647) = 2,545,330 / 25,880 = 98.35,
///         row 108; its ceiling 1,310 x 215 / 25,880 = 10.88, row 20.
///     </para>
/// </remarks>
public sealed class TravelsSceneLookTests
{
    private static readonly int[] SampledRows = [0, 27, 54, 81, 107];

    private static readonly int[] StormholdRetailFloor = [110, 117, 125, 135, 147];

    private static readonly int[] StormholdRetailCeiling = [17, 15, 13, 11, 8];

    private static readonly int[] DawnstarRetailFloor = [110, 116, 124, 134, 145];

    private static readonly int[] DawnstarRetailCeiling = [18, 16, 14, 11, 8];

    private static readonly int[] StormholdSyntheticFloor = [110, 117, 125, 135, 147];

    private static readonly int[] StormholdSyntheticCeiling = [17, 16, 14, 11, 9];

    private static readonly int[] DawnstarDungeonFloor = [108, 114, 121, 130, 140];

    private static readonly int[] DawnstarDungeonCeiling = [20, 18, 16, 13, 10];

    /// <summary>
    ///     The floor and ceiling rows at tile rows 0, 27, 54, 81 and 107 for the four arts equal the hand-worked
    ///     lists, and the constants are the design's (288 pixels a cell, 108 rows, 36 columns three times, a
    ///     wall's tile four times). Controls that must fail, each against the code's value: (a) a linear row
    ///     mapping from the far to the near row, 108 + 32 j / 107, gives 116 at j = 27 and 124 at j = 54 (the
    ///     code: 114 and 121); (b) the horizon one row lower (top 11) gives 109 at j = 0 (the code at top 10:
    ///     108); (c) the floor's rows taken for the ceiling give 108 at j = 0 (the ceiling: 20); (d) the wall's
    ///     committed 144 / 18 = 8 repeats for an 18-texel strip.
    /// </summary>
    [Fact]
    public void Rows_FollowThePerspectiveRecipe()
    {
        Assert.Equal(288, TravelsSceneLook.FocalPixels);
        Assert.Equal(108, TravelsSceneLook.TileRows);
        Assert.Equal(36, TravelsSceneLook.TileWidth);
        Assert.Equal(3, TravelsSceneLook.TileCopies);
        Assert.Equal(4, TravelsSceneLook.WallTileRepeat);
        Assert.NotEqual(144 / 18, TravelsSceneLook.WallTileRepeat);

        Assert.Equal(StormholdRetailFloor, Rows(8, 140, 7, 28, false));
        Assert.Equal(StormholdRetailCeiling, Rows(8, 140, 7, 28, true));
        Assert.Equal(DawnstarRetailFloor, Rows(8, 138, 8, 28, false));
        Assert.Equal(DawnstarRetailCeiling, Rows(8, 138, 8, 28, true));
        Assert.Equal(StormholdSyntheticFloor, Rows(9, 139, 7, 29, false));
        Assert.Equal(StormholdSyntheticCeiling, Rows(9, 139, 7, 29, true));
        Assert.Equal(DawnstarDungeonFloor, Rows(10, 131, 10, 30, false));
        Assert.Equal(DawnstarDungeonCeiling, Rows(10, 131, 10, 30, true));

        var linear27 = 108 + 32 * 27 / 107;
        var linear54 = 108 + 32 * 54 / 107;
        Assert.Equal(116, linear27);
        Assert.Equal(124, linear54);
        Assert.NotEqual(linear27, TravelsSceneLook.FloorRow(10, 131, 10, 30, 27));
        Assert.NotEqual(linear54, TravelsSceneLook.FloorRow(10, 131, 10, 30, 54));
        var lower = TravelsSceneLook.FloorRow(11, 131, 10, 30, 0);
        var floor = TravelsSceneLook.FloorRow(10, 131, 10, 30, 0);
        Assert.Equal(109, lower);
        Assert.NotEqual(lower, floor);
        Assert.NotEqual(floor, TravelsSceneLook.CeilingRow(10, 131, 10, 30, 0));
    }

    /// <summary>
    ///     The horizon is the wall tile's first row plus the wall height less the eye height:
    ///     10 + 131 x 10 / 40 = 42.75 (exact), 9 + 139 x 7 / 36 = 36.027777777777779, 8 + 140 x 7 / 35 = 36
    ///     (exact), 8 + 138 x 8 / 36 = 38.666666666666664; the synthetic Dawnstar dungeon's art states 42.75
    ///     and agrees with <c>Wall.Y + (WallHeight - EyeHeight)</c> within 1e-4 (a consistency check: both come
    ///     from the same cut). Control that must fail: the eye measured from the top, 10 + 131 x 30 / 40 =
    ///     108.25.
    /// </summary>
    [Fact]
    public void Horizon_IsTheWallsFirstRowPlusTheWallLessTheEye()
    {
        Assert.Equal(42.75, TravelsSceneLook.Horizon(10, 131, 10, 30));
        Assert.Equal(36.027777777777779, TravelsSceneLook.Horizon(9, 139, 7, 29), 1e-12);
        Assert.Equal(36.0, TravelsSceneLook.Horizon(8, 140, 7, 28));
        Assert.Equal(38.666666666666664, TravelsSceneLook.Horizon(8, 138, 8, 28), 1e-12);

        var art = TravelsSceneArt.Cut(TravelsSceneRowPictures.Dawnstar(), 2);
        Assert.Equal(42.75, art.Horizon);
        Assert.Equal(art.Wall.Y + (art.WallHeight - art.EyeHeight), art.Horizon, 1e-4);
        Assert.NotEqual(10 + 131 * 30 / 40.0, art.Horizon);
    }

    /// <summary>
    ///     The floor tile of a row-coded 36 x 180 <c>floorIce.png</c> with the synthetic dungeon's art: 36 x 108,
    ///     far row 108, near row 140, horizon 42.75, opaque, named after the picture, the picture's digest; every
    ///     pixel (i, j) has red i, blue 77 and alpha 255 (column i is picture column i); the green of tile rows
    ///     0, 27, 54, 81 and 107 is 108, 114, 121, 130 and 140, and it never decreases down the tile (row 0 the
    ///     far edge). Controls that must fail: a tile flipped top to bottom has green 140 at row 0; a tile turned
    ///     a quarter is 108 wide.
    /// </summary>
    [Fact]
    public void FloorTile_TakesThePictureRowsOfItsDepths_FarEdgeFirst()
    {
        var picture = TravelsSceneRowPictures.Background("floorIce.png", 36, 180);

        var tile = TravelsSceneLook.FloorTile(picture, 10, 131, 10, 30);

        Assert.Equal("floorIce.png", tile.Picture);
        Assert.Equal(36, tile.Width);
        Assert.Equal(108, tile.Height);
        Assert.Equal(108, tile.FarRow);
        Assert.Equal(140, tile.NearRow);
        Assert.Equal(42.75, tile.Horizon);
        Assert.False(tile.HasTransparency);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(picture.Rgba)), tile.PictureSha256);
        AssertColumnsCoded(tile);
        Assert.Equal(DawnstarDungeonFloor, Greens(tile));
        AssertMonotonic(tile, true);
        Assert.NotEqual(Green(tile, 107), Green(tile, 0));
        Assert.Equal(140, Green(tile, 107));
        Assert.NotEqual(tile.Height, tile.Width);
    }

    /// <summary>
    ///     The ceiling tile of the same picture and art: far row 20, near row 10, the greens of the sampled rows
    ///     20, 18, 16, 13 and 10, never increasing down the tile; columns as for the floor. Control that must
    ///     fail: the floor's rows, 108 at row 0.
    /// </summary>
    [Fact]
    public void CeilingTile_TakesTheRowsAboveTheHorizon_FarEdgeFirst()
    {
        var picture = TravelsSceneRowPictures.Background("floorIce.png", 36, 180);

        var tile = TravelsSceneLook.CeilingTile(picture, 10, 131, 10, 30);

        Assert.Equal(36, tile.Width);
        Assert.Equal(108, tile.Height);
        Assert.Equal(20, tile.FarRow);
        Assert.Equal(10, tile.NearRow);
        Assert.Equal(42.75, tile.Horizon);
        AssertColumnsCoded(tile);
        Assert.Equal(DawnstarDungeonCeiling, Greens(tile));
        AssertMonotonic(tile, false);
        Assert.NotEqual(TravelsSceneLook.FloorTile(picture, 10, 131, 10, 30).FarRow, tile.FarRow);
    }

    /// <summary>
    ///     A tile's transparency flag follows its own pixels: the row-coded 36 x 180 <c>floorIce.png</c> with pixel
    ///     (5, 140) given alpha 0, and the synthetic dungeon's art. The floor tile takes row 140 at its rows 106 and
    ///     107 only (j = 106: 2,267,610 / 17,400 = 130.32, row 140; j = 105: 2,270,230 / 17,480 = 129.88, row 139),
    ///     so it has transparency, its pixel (5, 106) has alpha 0 and (5, 105) keeps 255; the ceiling tile takes rows
    ///     20 to 10 and stays opaque. Controls that must fail: a flag that is always false (the floor); a flag taken
    ///     from the whole picture, not the tile (the ceiling); a scan of the red byte instead of alpha (column 0's red
    ///     is 0 in every row, so the ceiling would be marked).
    /// </summary>
    [Fact]
    public void Tile_HasTransparency_OnlyWhenItsOwnRowsHoldATransparentPixel()
    {
        var coded = TravelsSceneRowPictures.Background("floorIce.png", 36, 180);
        var rgba = coded.Rgba.ToArray();
        rgba[4 * (140 * 36 + 5) + 3] = 0;
        var picture = new TravelsPicture("floorIce.png", 36, 180, rgba);

        var floor = TravelsSceneLook.FloorTile(picture, 10, 131, 10, 30);
        var ceiling = TravelsSceneLook.CeilingTile(picture, 10, 131, 10, 30);

        Assert.True(floor.HasTransparency);
        Assert.Equal((byte)0, floor.Rgba[4 * (106 * 36 + 5) + 3]);
        Assert.Equal((byte)255, floor.Rgba[4 * (105 * 36 + 5) + 3]);
        Assert.False(ceiling.HasTransparency);
    }

    /// <summary>
    ///     A row-coded picture of only 30 rows: every floor row of the synthetic dungeon's art (108 to 140) lies
    ///     below it, so the floor tile reads its last row, 29, everywhere (far and near 29); the ceiling rows (20
    ///     to 10) lie inside it and are unchanged. Control that must fail: without the clamp the copy would read
    ///     row 108 of a 30-row picture, which throws from the span slice and fails this test.
    /// </summary>
    [Fact]
    public void Tile_ClampsToAShortPicture()
    {
        var picture = TravelsSceneRowPictures.Background("short.png", 36, 30);

        var floor = TravelsSceneLook.FloorTile(picture, 10, 131, 10, 30);
        var ceiling = TravelsSceneLook.CeilingTile(picture, 10, 131, 10, 30);

        Assert.Equal((29, 29), (floor.FarRow, floor.NearRow));
        for (var row = 0; row < floor.Height; row++)
        {
            Assert.Equal(29, Green(floor, row));
        }

        Assert.Equal((20, 10), (ceiling.FarRow, ceiling.NearRow));
        Assert.Equal(DawnstarDungeonCeiling, Greens(ceiling));
    }

    /// <summary>
    ///     Refusals: an 18-wide picture, with its name and the columns read (the message's start; .NET appends the
    ///     parameter's name); a tile row of 108 or -1; a, b or the height 0; a top of -1; a null picture.
    /// </summary>
    [Fact]
    public void Tile_RefusesWhatTheRecipeCannotUse()
    {
        var narrow = TravelsSceneRowPictures.Background("short.png", 18, 30);

        var error = Assert.Throws<ArgumentException>("background",
            () => TravelsSceneLook.FloorTile(narrow, 10, 131, 10, 30));
        Assert.StartsWith("short.png is 18 pixels wide; a floor or ceiling tile reads its columns 0 to 35.",
            error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneLook.FloorRow(10, 131, 10, 30, 108));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneLook.CeilingRow(10, 131, 10, 30, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneLook.Horizon(10, 131, 0, 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneLook.Horizon(10, 131, 10, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneLook.Horizon(10, 0, 10, 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneLook.Horizon(-1, 131, 10, 30));
        Assert.Throws<ArgumentNullException>(() => TravelsSceneLook.CeilingTile(null!, 10, 131, 10, 30));
    }

    /// <summary>
    ///     The art cuts both tiles from its own background picture: Dawnstar's dungeon (map 2) from
    ///     <c>floorIce.png</c>, floor rows 108 to 140, ceiling 20 to 10; the town (map 1, art (10, 133, 12, 31))
    ///     from <c>floor3.png</c>, floor 111 to 142, ceiling 22 to 10, horizon 10 + 1,596 / 43 =
    ///     47.116279069767444; Stormhold's map 2 from <c>floor3.png</c>, floor 110 to 147, ceiling 17 to 9. The
    ///     row-coded pictures make each tile's first green its far row and its last its near row. Control that
    ///     must fail: a code that took one picture for both of Dawnstar's maps names the wrong picture for one.
    /// </summary>
    [Fact]
    public void Art_CutsBothTilesFromItsOwnBackground()
    {
        var dawnstar = TravelsSceneRowPictures.Dawnstar();
        var dungeon = TravelsSceneArt.Cut(dawnstar, 2);
        var town = TravelsSceneArt.Cut(dawnstar, 1);
        var stormhold = TravelsSceneArt.Cut(TravelsSceneRowPictures.Stormhold(), 2);

        AssertTile(dungeon.FloorTile, "floorIce.png", 108, 140);
        AssertTile(dungeon.CeilingTile, "floorIce.png", 20, 10);
        AssertTile(town.FloorTile, "floor3.png", 111, 142);
        AssertTile(town.CeilingTile, "floor3.png", 22, 10);
        Assert.Equal(47.116279069767444, town.Horizon, 1e-12);
        AssertTile(stormhold.FloorTile, "floor3.png", 110, 147);
        AssertTile(stormhold.CeilingTile, "floor3.png", 17, 9);
        Assert.NotEqual(dungeon.FloorTile.Picture, town.FloorTile.Picture);
    }

    /// <summary>The floor or ceiling rows of an art at the sampled tile rows.</summary>
    private static int[] Rows(int top, int height, int a, int b, bool ceiling)
    {
        var rows = new int[SampledRows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = ceiling
                ? TravelsSceneLook.CeilingRow(top, height, a, b, SampledRows[index])
                : TravelsSceneLook.FloorRow(top, height, a, b, SampledRows[index]);
        }

        return rows;
    }

    /// <summary>The green of a tile row's first pixel: its source row in a row-coded picture.</summary>
    /// <summary>
    ///     The green of a tile row as copied from the picture (<see cref="TravelsSceneTile.CopiedRgba" />): the art evens
    ///     its tiles (<see cref="TravelsSceneLook.Evened" />), and these tests pin which picture row each tile row copies.
    /// </summary>
    private static int Green(TravelsSceneTile tile, int row)
    {
        return tile.CopiedRgba[4 * tile.Width * row + 1];
    }

    /// <summary>The greens of the sampled tile rows.</summary>
    private static int[] Greens(TravelsSceneTile tile)
    {
        var greens = new int[SampledRows.Length];
        for (var index = 0; index < greens.Length; index++)
        {
            greens[index] = Green(tile, SampledRows[index]);
        }

        return greens;
    }

    /// <summary>Every pixel of a tile has red = its column, blue 77, alpha 255, and one green across its row.</summary>
    private static void AssertColumnsCoded(TravelsSceneTile tile)
    {
        for (var row = 0; row < tile.Height; row++)
        {
            var green = Green(tile, row);
            for (var column = 0; column < tile.Width; column++)
            {
                var at = 4 * (tile.Width * row + column);
                var actual = (tile.Rgba[at], tile.Rgba[at + 1], tile.Rgba[at + 2], tile.Rgba[at + 3]);
                if (actual != ((byte)column, (byte)green, TravelsSceneRowPictures.Marker, (byte)255))
                {
                    Assert.Fail($"Tile pixel ({column}, {row}) is {actual}.");
                }
            }
        }
    }

    /// <summary>The greens never decrease (a floor) or never increase (a ceiling) down the tile.</summary>
    private static void AssertMonotonic(TravelsSceneTile tile, bool rising)
    {
        for (var row = 1; row < tile.Height; row++)
        {
            var step = Green(tile, row) - Green(tile, row - 1);
            if (rising ? step < 0 : step > 0)
            {
                Assert.Fail($"Tile row {row}'s green steps by {step}.");
            }
        }
    }

    /// <summary>A tile's picture and its far and near rows, which are also its first and last greens.</summary>
    private static void AssertTile(TravelsSceneTile tile, string picture, int far, int near)
    {
        Assert.Equal(picture, tile.Picture);
        Assert.Equal((far, near), (tile.FarRow, tile.NearRow));
        Assert.Equal(far, Green(tile, 0));
        Assert.Equal(near, Green(tile, tile.Height - 1));
    }
}
