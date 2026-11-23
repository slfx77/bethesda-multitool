using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The flattened ice wall (<see cref="TravelsSceneIceWall" />) on synthetic sheets, ICE-1 to ICE-13 of the ice rule
///     (TestOutput/mobile-20261111/TRAVELS-3D/walltex/design/DESIGN-ICE.md section 4.3).
/// </summary>
/// <remarks>
///     <para>
///         <b>Sheet S</b> (DESIGN.md 5.1), 40 x 48, transparent except columns 16 to 31: column x is opaque from
///         ceil((237 - 6 x) / 8) to min(47, x + 16); pixel (x, y) is (8 x, 5 y, 7, 255), so a texel's red names its
///         column and its green its row. Columns 20, 24 and 31 draw rows 15 to 36, 12 to 40 and 7 to 47. The fixture is
///         built here again with the same bytes as in <c>TravelsSceneSideWallTests</c>, whose helpers are private.
///     </para>
///     <para>
///         <b>The synthetic side wall</b> on Stormhold's plain <c>newwallsnok.png</c>, columns 72 to 143, with its
///         notched and mirrored variants, is also built again with the same bytes as in
///         <c>TravelsSceneSideWallTests</c> (see that class's remarks): brick courses level as seen from (58, 42),
///         edges meeting near column 60.5, row 36.5. The brick rule flattens the plain wall and refuses the notched
///         one by its share; the ice rule does the reverse.
///     </para>
///     <para>
///         <b>Trapezoids</b> (ICE-3, ICE-4, ICE-13): sheets whose side columns are drawn between two exact lines in
///         gray (100, 100, 100, 255), so the edge fit is exact and every number of the layout is worked by hand.
///     </para>
/// </remarks>
public sealed class TravelsSceneIceWallTests
{
    private const string SideName = "side.png";
    private const string StormholdSheet = "newwallsnok.png";
    private const int SideFirst = 72;
    private const int SideLast = 143;
    private const int NotchColumn = 100;

    // ICE-2: the tile columns tried and the sheet columns they read.
    private static readonly int[] SpacingOx = [0, 4, 8, 15];
    private static readonly int[] SpacingColumns = [31, 27, 24, 20];

    // ICE-5: the tile column each pair column shows.
    private static readonly int[] PairColumns = [0, 1, 2, 2, 1, 0];

    private enum Side
    {
        Bricks,
        Notch,
        Mirrored
    }

    /// <summary>
    ///     ICE-1: S with column 24 drawn on rows 16 to 40 only (rows 12 to 15 see-through, so its run is 16 to 40,
    ///     n = 25); <c>Flatten(runs, ex 8, dNear 24, dEnd 12, W 16, H 40)</c>. Hand arithmetic, row = top +
    ///     floor((oy + 0.5) / 40 x n): (0, 0) column 31 (run 7 to 47, n 41), 7 + floor(0.5125) = row 7, (248, 35, 7);
    ///     (0, 20) 7 + floor(21.0125) = row 28, (248, 140, 7); (0, 39) 7 + floor(40.4875) = row 47, (248, 235, 7);
    ///     (8, 0) column 24, 16 + floor(0.3125) = row 16, (192, 80, 7); (8, 20) 16 + floor(12.8125) = row 28,
    ///     (192, 140, 7); (15, 0) column 20 (run 15 to 36, n 22), row 15, (160, 75, 7); (15, 39) 15 + floor(21.725) =
    ///     row 36, (160, 180, 7); no clamp, no fill. Rules out: rows by the FITTED edges ((0, 20) would read
    ///     floor(6.375 + 0.5125 x 41.125 = 27.45) = 27, green 135; (8, 20) floor(11.625 + 0.5125 x 28.875 = 26.42) =
    ///     26, green 130; (8, 0) row 11, a see-through pixel); the brick row rule ((8, 20) reads row 27, green 135, in
    ///     SW-1); any gain (every texel is a sheet pixel exactly).
    /// </summary>
    [Fact]
    public void Flatten_ReadsEachColumnsOwnRows()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(Column24FromRow16), 16, 31);
        Assert.Equal((16, 40), (runs.Top(24), runs.Bottom(24)));
        Assert.Equal((7, 47), (runs.Top(31), runs.Bottom(31)));
        Assert.Equal((15, 36), (runs.Top(20), runs.Bottom(20)));

        var flat = TravelsSceneIceWall.Flatten(runs, 8.0, 24.0, 12.0, 16, 40);

        Assert.Equal(4 * 16 * 40, flat.Rgba.Length);
        Assert.Equal(0, flat.Clamps);
        Assert.Equal(0, flat.Fills);
        AssertTexel(flat.Rgba, 16, 0, 0, 248, 35, 7);
        AssertTexel(flat.Rgba, 16, 0, 20, 248, 140, 7);
        AssertTexel(flat.Rgba, 16, 0, 39, 248, 235, 7);
        AssertTexel(flat.Rgba, 16, 8, 0, 192, 80, 7);
        AssertTexel(flat.Rgba, 16, 8, 20, 192, 140, 7);
        AssertTexel(flat.Rgba, 16, 15, 0, 160, 75, 7);
        AssertTexel(flat.Rgba, 16, 15, 39, 160, 180, 7);
    }

    /// <summary>
    ///     ICE-2 (plain S, the same call): the sheet column of tile column ox is floor(8 + 24 x 2^(-(ox + 0.5) / 16)):
    ///     ox 0 gives 8 + 23.486 = column 31, ox 4 8 + 19.749 = 27, ox 8 8 + 16.606 = 24, ox 15 8 + 12.263 = 20, so row
    ///     0's red is 248, 216, 192 and 160. Rules out: the far end at column 0 (ox 0 would read column 20); the
    ///     game's even spacing (28 and 25 at ox 4 and 8); the camera's 1 / d spacing (26 and 23).
    /// </summary>
    [Fact]
    public void Flatten_SpacesColumnsByRatiosOfTheDistance()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(null), 16, 31);

        var flat = TravelsSceneIceWall.Flatten(runs, 8.0, 24.0, 12.0, 16, 40);

        for (var index = 0; index < SpacingOx.Length; index++)
        {
            var ox = SpacingOx[index];
            var column = SpacingColumns[index];
            Assert.Equal(column, TravelsSceneIceWall.Column(runs, 8.0, 24.0, 12.0, 16, ox));
            Assert.Equal(8 * column, (int)Texel(flat.Rgba, 16, ox, 0).R);
        }
    }

    /// <summary>
    ///     ICE-3: sheet X, 40 x 72, columns 16 to 31 drawn from row 32 - x to row 2 x + 7 (16 free columns, near end
    ///     31). The fit is exact: top 24 - (x - 8), bottom + 1 = 24 + 2 (x - 8), so the edges meet at (8, 24). The
    ///     layout at 0.25: ex 8.5, dNear 32 - 8.5 = 23.5, dFar 16 - 8.5 = 7.5, ln(47 / 15) = 3.8501476 - 2.7080502 =
    ///     1.1420974, TileLog 0.2855244, H 69 (rows 1 to 69 of column 31), W = round(0.2855244 x 23 = 6.567) = 7,
    ///     dEnd = 23.5 (15 / 47)^0.25 = 23.5 x 0.751620 = 17.663. Rules out: the point without the half column (ex 8:
    ///     dNear 24, dFar 8, W = round(0.2746531 x 23.5 = 6.454) = 6). W from dNear instead of dNear - 0.5 gives 6.71,
    ///     also 7: not claimed.
    /// </summary>
    [Fact]
    public void Layout_PutsThePointAtColumnCenters()
    {
        var runs = TravelsSceneSideWall.Runs(Trapezoid(40, 72, 16, 31, TopOfX, BottomOfX), 16, 31);
        var edges = TravelsSceneSideWall.EdgePoint(runs);
        Assert.Equal(16, edges.FreeColumns);
        Assert.Equal(8.0, edges.X, 1e-9);
        Assert.Equal(24.0, edges.Y, 1e-9);

        var layout = TravelsSceneIceWall.Layout(runs, edges, 0.25);

        Assert.Equal(8.5, layout.EdgeColumn, 1e-9);
        Assert.Equal(24.0, layout.EdgeRow, 1e-9);
        Assert.Equal(23.5, layout.DNear, 1e-9);
        Assert.Equal(7.5, layout.DFar, 1e-9);
        Assert.Equal(1.1420974, layout.LogLength, 1e-7);
        Assert.Equal(0.2855244, layout.TileLog, 1e-7);
        Assert.Equal(17.663, layout.DEnd, 1e-3);
        Assert.Equal(23.5 * Math.Pow(15.0 / 47, 0.25), layout.DEnd, 1e-9);
        Assert.Equal((7, 69), (layout.Width, layout.Height));
    }

    /// <summary>
    ///     ICE-4: sheet Y, 40 x 72, columns 16 to 31 drawn from row 40 - 2 (x - 16) to row 40 + 2 (x - 16) (column 16
    ///     one row). The fit is exact: top 72 - 2 x, bottom + 1 = 2 x + 9, so the edges meet at x = 63 / 4 = 15.75, row
    ///     40.5: ex 16.25, dFar = 16 - 16.25 = -0.25, and the layout is refused with the whole sentence. Rules out: a
    ///     missing convergence check (the log of a negative ratio).
    /// </summary>
    [Fact]
    public void Layout_RefusesEdgesThatDoNotMeetBeyondTheFarEnd()
    {
        var runs = TravelsSceneSideWall.Runs(Trapezoid(40, 72, 16, 31, TopOfY, BottomOfY), 16, 31);
        var edges = TravelsSceneSideWall.EdgePoint(runs);
        Assert.Equal(15.75, edges.X, 1e-9);

        var error = Assert.Throws<InvalidDataException>(() => TravelsSceneIceWall.Layout(runs, edges, 0.25));

        Assert.Equal("side.png: the fitted top and bottom edges of the side wall (columns 16 to 31) meet at column " +
                     "16.250000, not beyond its far edge at column 16, so they do not converge toward its far end; it " +
                     "is not flattened.", error.Message);
    }

    /// <summary>
    ///     ICE-5: a 3 x 2 tile of six distinct colors, (40 + 50 ox, 60 + 100 oy, 7, 255): the pair is 6 x 2 and its
    ///     columns show tile columns 0, 1, 2, 2, 1, 0 in both rows. Rules out: the tile twice (0, 1, 2, 0, 1, 2); the
    ///     mirror first (2, 1, 0, 0, 1, 2), which puts the far end at u = 0. Two rows, so a flip of the rows would show.
    /// </summary>
    [Fact]
    public void Pair_MirrorsTheTileAfterItself()
    {
        var tile = new byte[4 * 3 * 2];
        for (var oy = 0; oy < 2; oy++)
        {
            for (var ox = 0; ox < 3; ox++)
            {
                var at = 4 * (oy * 3 + ox);
                tile[at] = (byte)(40 + 50 * ox);
                tile[at + 1] = (byte)(60 + 100 * oy);
                tile[at + 2] = 7;
                tile[at + 3] = 255;
            }
        }

        var pair = TravelsSceneIceWall.Pair(tile, 3, 2);

        Assert.Equal(4 * 6 * 2, pair.Length);
        for (var oy = 0; oy < 2; oy++)
        {
            for (var px = 0; px < PairColumns.Length; px++)
            {
                AssertTexel(pair, 6, px, oy, 40 + 50 * PairColumns[px], 60 + 100 * oy, 7);
            }
        }
    }

    /// <summary>
    ///     ICE-6: S with pixel (20, 25) see-through (its RGB left (160, 125, 7)), column 20's run 15 to 36 kept; the
    ///     call of ICE-1. Tile columns 14 and 15 read column 20 (8 + 24 x 2^(-14.5 / 16) = 20.807 and 20.263; ox 13
    ///     reads 21.37, column 21), and rows 18 and 19 read row 15 + floor(18.5 / 40 x 22 = 10.175) and
    ///     15 + floor(10.725), row 25: those four texels take row 24 above, (160, 120, 7, 255), and the flatten counts
    ///     4 fills; row 20 reads row 15 + floor(11.275) = 26, (160, 130, 7). Rules out: copying the see-through pixel
    ///     (alpha 0, green 125); filling from below (row 26, green 130).
    /// </summary>
    [Fact]
    public void Flatten_FillsASeeThroughPixelFromTheRowAbove()
    {
        var runs = TravelsSceneSideWall.Runs(SheetS(HoleAt20By25), 16, 31);
        Assert.Equal((15, 36), (runs.Top(20), runs.Bottom(20)));

        var flat = TravelsSceneIceWall.Flatten(runs, 8.0, 24.0, 12.0, 16, 40);

        Assert.Equal(1, runs.FilledEntries);
        Assert.Equal(4, flat.Fills);
        Assert.Equal(0, flat.Clamps);
        AssertTexel(flat.Rgba, 16, 14, 18, 160, 120, 7);
        AssertTexel(flat.Rgba, 16, 14, 19, 160, 120, 7);
        AssertTexel(flat.Rgba, 16, 15, 18, 160, 120, 7);
        AssertTexel(flat.Rgba, 16, 15, 19, 160, 120, 7);
        AssertTexel(flat.Rgba, 16, 14, 20, 160, 130, 7);
    }

    /// <summary>
    ///     ICE-7: the synthetic side wall mirrored (column x drawn as column 215 - x, so column 72 is 175 rows tall and
    ///     column 143 25): the ice rule refuses it before any fit, the sentence asserted whole.
    /// </summary>
    [Fact]
    public void Tile_RefusesAWallWhoseNearEndIsItsFirstColumn()
    {
        var pictures = SidePictures(Side.Mirrored);

        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet));

        Assert.Equal("newwallsnok.png: the side wall's near end is its first column 72; the ice tile of such a wall " +
                     "is not verified, so it is not made.", error.Message);
    }

    /// <summary>
    ///     ICE-8: the synthetic brick side wall, which the brick rule flattens (its share is at least one half there,
    ///     <c>TravelsSceneSideWallTests.Tile_FlattensTheSyntheticSideWall</c>): the ice rule refuses it as art that
    ///     draws courses; the start and the end of the sentence are asserted (the point and the share between them
    ///     are the search's, not worked by hand). Rules out: the ice rule applied to brick art without a word.
    /// </summary>
    [Fact]
    public void Tile_RefusesArtThatDrawsCourses()
    {
        var pictures = SidePictures(Side.Bricks);

        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet));

        Assert.StartsWith("newwallsnok.png: the side wall (columns 72 to 143) seen from its brick point (",
            error.Message);
        Assert.EndsWith(" one half or more, so its art draws brick courses: it takes the brick rule, not the ice rule.",
            error.Message);
    }

    /// <summary>
    ///     ICE-9: the notched synthetic side wall (column 100 drawn on rows 61 to 65), which the brick rule refuses by
    ///     its share: the ice rule flattens it. The control: EdgeColumn, DNear and DFar are pinned bit for bit to the
    ///     edge fit's column plus 0.5 and to 144 and 72 less it, and the tile's bytes to Flatten at the layout's
    ///     numbers; ex is asserted not to be a whole column, so an implementation that spaces the columns about the
    ///     search's point (a whole column) fails those, wherever the search lands. Hand estimate (not pinned): the notch lifts the fitted top and
    ///     lowers the bottom by about one row near column 61, so ex is about 61.9, dNear about 82, dFar about 10,
    ///     dEnd = dNear^0.75 dFar^0.25 about 48.6 and the cut's first column about 110; over ex 60 to 63 it stays at 106
    ///     or more, above the notch, which is asserted. The picture is the pair of the flatten at the layout's numbers,
    ///     2 W x H, every texel opaque, at most 256 colors (the synthetic draws 8); the brick share under 0.5; the cut
    ///     ends at the near column 143. Rules out: a wiring slip between the steps; the brick guard applied as a
    ///     refusal on the ice path.
    /// </summary>
    [Fact]
    public void Tile_FlattensCourselessArt()
    {
        var pictures = SidePictures(Side.Notch);

        var tile = TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet);
        var runs = TravelsSceneSideWall.Runs(pictures[StormholdSheet], SideFirst, SideLast);
        var edges = TravelsSceneSideWall.EdgePoint(runs);
        var layout = TravelsSceneIceWall.Layout(runs, edges, TravelsSceneIceWall.TileShare);
        var flat = TravelsSceneIceWall.Flatten(runs, layout.EdgeColumn, layout.DNear, layout.DEnd, layout.Width,
            layout.Height);
        var pair = TravelsSceneIceWall.Pair(flat.Rgba, layout.Width, layout.Height);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"notched side wall: edge column = {tile.EdgeColumn}, brick point = {tile.BrickPointX} " +
            $"{tile.BrickPointY}, share = {tile.BrickShare}, cut = {tile.CutFirst} {tile.CutLast}, " +
            $"W = {tile.TileWidth}, H = {tile.Height}");

        Assert.Equal(StormholdSheet, tile.Picture);
        Assert.Equal((72, 143, 143), (tile.First, tile.Last, tile.NearColumn));
        Assert.Equal(BitConverter.DoubleToInt64Bits(edges.X + 0.5), BitConverter.DoubleToInt64Bits(tile.EdgeColumn));
        Assert.Equal(BitConverter.DoubleToInt64Bits(144 - tile.EdgeColumn), BitConverter.DoubleToInt64Bits(tile.DNear));
        Assert.Equal(BitConverter.DoubleToInt64Bits(72 - tile.EdgeColumn), BitConverter.DoubleToInt64Bits(tile.DFar));
        Assert.NotEqual(Math.Floor(tile.EdgeColumn), tile.EdgeColumn); // ex is not a whole column
        Assert.Equal(edges.FreeColumns, tile.FreeColumns);
        Assert.True(tile.BrickShare < 0.5, $"The brick share is {tile.BrickShare}.");
        Assert.True(tile.CutFirst > NotchColumn, $"The cut starts at column {tile.CutFirst}.");
        Assert.Equal(143, tile.CutLast);
        Assert.Equal((layout.Width, layout.Height), (tile.TileWidth, tile.Height));
        Assert.True(tile.Mirrored, "The picture is not the mirrored pair.");
        Assert.Equal(2 * tile.TileWidth, tile.Width);
        Assert.Equal((0, 0), (tile.Clamps, tile.Fills));
        Assert.Equal(4 * tile.Width * tile.Height, tile.Rgba.Length);
        Assert.True(tile.TileRgba.AsSpan().SequenceEqual(flat.Rgba), "The tile is not the flatten's.");
        Assert.True(tile.Rgba.AsSpan().SequenceEqual(pair), "The picture is not the tile's pair.");
        for (var at = 3; at < tile.Rgba.Length; at += 4)
        {
            Assert.Equal(255, (int)tile.Rgba[at]);
        }

        Assert.Equal(DistinctColors(tile.Rgba), tile.Colors);
        Assert.InRange(tile.Colors, 1, 256);
    }

    /// <summary>
    ///     ICE-10: the named choices as literals: the recipe, a quarter of the length (in (0, 0.5]), the mirrored pair
    ///     and the 256-color limit. A choice edited without this test fails here, so the edit and the test move
    ///     together.
    /// </summary>
    [Fact]
    public void TheChoices_AreNamed()
    {
        Assert.Equal("bmt.travels.flattened-ice-wall/1", TravelsSceneIceWall.Recipe);
        Assert.Equal(0.25, TravelsSceneIceWall.TileShare);
        Assert.Equal(0.5, TravelsSceneIceWall.MaximumTileShare);
        Assert.InRange(TravelsSceneIceWall.TileShare, double.Epsilon, TravelsSceneIceWall.MaximumTileShare);
        Assert.True(TravelsSceneIceWall.Mirrored, "The picture is the tile followed by its mirror image.");
        Assert.Equal(256, TravelsSceneIceWall.ColorLimit);
    }

    /// <summary>
    ///     ICE-11: the colors step on a 17 x 16 tile of 272 distinct opaque colors (texel i = (i mod 256, i / 256, 7,
    ///     255)) refuses with the sentence and 272; its near miss, a 16 x 16 tile of 256, passes with 256. Rules out:
    ///     a picture of more colors than the fade keeps passing silently; a limit of 255 or fewer.
    /// </summary>
    [Fact]
    public void Tile_RefusesOver256Colors()
    {
        var over = DistinctTile(17, 16);
        var limit = DistinctTile(16, 16);

        var error = Assert.Throws<InvalidDataException>(() => TravelsSceneIceWall.ColorCount(SideName, 20, 31, over));

        Assert.Equal("side.png: the flattened ice tile (columns 20 to 31) holds 272 colors, over the 256 the fade's " +
                     "palettized copy keeps; it is not flattened.", error.Message);
        Assert.Equal(256, TravelsSceneIceWall.ColorCount(SideName, 20, 31, limit));
    }

    /// <summary>
    ///     ICE-12: the brightness step on a 4 x 2 opaque black tile refuses with the sentence; so does a tile with no
    ///     opaque texel; its near miss, a gray (100, 100, 100, 255) tile, gives 0.299 x 100 + 0.587 x 100 + 0.114 x
    ///     100 = 100. Rules out: a black picture passed to the fade (a factor over 0) and the shade's own message in
    ///     place of the rule's.
    /// </summary>
    [Fact]
    public void Tile_RefusesABlackTile()
    {
        var black = Filled(4, 2, 0, 255);
        var clear = Filled(4, 2, 0, 0);
        var gray = Filled(4, 2, 100, 255);
        const string expected = "side.png: the flattened ice tile (columns 20 to 31) is black, so it gives no " +
                                "brightness to draw it by; it is not flattened.";

        var blackError = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneIceWall.PictureBrightness(SideName, 20, 31, black));
        var clearError = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneIceWall.PictureBrightness(SideName, 20, 31, clear));

        Assert.Equal(expected, blackError.Message);
        Assert.Equal(expected, clearError.Message);
        Assert.Equal(100.0, TravelsSceneIceWall.PictureBrightness(SideName, 20, 31, gray), 1e-9);
    }

    /// <summary>
    ///     ICE-13: a 120 x 72 sheet with columns 20 to 91 drawn from row 30 - (x - 20) / 4 to row 40 + (x - 20) / 4
    ///     (integer division; column 91 rows 13 to 57, H 45; column 20 rows 30 to 40, so the near end is 91) and edges
    ///     given at column 19.5 - 2^-20: ex = 20 - 2^-20, dFar = 2^-20 and dNear = 72 + 2^-20, all exact in doubles.
    ///     ln(72 x 2^20 + 1) = ln 72 + 20 ln 2 + 1.3e-8 = 4.2766661 + 13.8629436 = 18.1396097. At a share of 0.5,
    ///     TileLog 9.0698049 and W = round(9.0698049 x 71.5 = 648.491) = 648: a side of 648 passes alone, the picture
    ///     of 1,296 does not, and the sentence names both. Its near miss at 0.25: W = round(4.5349024 x 71.5 =
    ///     324.246) = 324, a picture of 648, passes. The tile share's own guard, (0, 0.5]: 0.5 passes it (the call above
    ///     reaches the bounds refusal), 0.0 and 0.75 are refused naming tileShare. Rules out: a bound on the tile's
    ///     width alone, which the mirrored picture doubles; a share guard missing or open at the wrong end.
    /// </summary>
    [Fact]
    public void Layout_RefusesASideOverTheBound()
    {
        var runs = TravelsSceneSideWall.Runs(Trapezoid(120, 72, 20, 91, TopOfWide, BottomOfWide), 20, 91);
        var edges = new TravelsSceneSideWallEdges(0, 0, 0, 0, 19.5 - 1.0 / 1048576, 36, 72);
        Assert.Equal((92, 20, 91), (runs.NearEdge, runs.FarEdge, runs.NearColumn));

        var error = Assert.Throws<InvalidDataException>(() => TravelsSceneIceWall.Layout(runs, edges, 0.5));
        var near = TravelsSceneIceWall.Layout(runs, edges, 0.25);
        Assert.Throws<ArgumentOutOfRangeException>("tileShare", () => TravelsSceneIceWall.Layout(runs, edges, 0.0));
        Assert.Throws<ArgumentOutOfRangeException>("tileShare", () => TravelsSceneIceWall.Layout(runs, edges, 0.75));

        Assert.Equal("side.png: the flattened ice tile would be 648 x 45 (a picture 1296 wide), outside 1 to 1024 a " +
                     "side; it is not flattened.", error.Message);
        Assert.Equal((324, 45), (near.Width, near.Height));
        Assert.Equal(1.0 / 1048576, near.DFar);
    }

    /// <summary>Sheet S of the type remarks, each pixel replaced where <paramref name="change" /> returns one.</summary>
    private static TravelsPicture SheetS(Func<int, int, (byte, byte, byte, byte)?>? change)
    {
        const int width = 40;
        const int height = 48;
        var rgba = new byte[4 * width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b, a) = PixelS(x, y);
                if (change?.Invoke(x, y) is { } replaced)
                {
                    (r, g, b, a) = replaced;
                }

                var at = 4 * (y * width + x);
                rgba[at] = r;
                rgba[at + 1] = g;
                rgba[at + 2] = b;
                rgba[at + 3] = a;
            }
        }

        return new TravelsPicture(SideName, width, height, rgba);
    }

    /// <summary>A pixel of S: (8 x, 5 y, 7, 255) inside column x's run, else see-through black.</summary>
    private static (byte R, byte G, byte B, byte A) PixelS(int x, int y)
    {
        if (x is < 16 or > 31)
        {
            return (0, 0, 0, 0);
        }

        var top = (237 - 6 * x + 7) / 8;
        var bottom = Math.Min(47, x + 16);
        if (y < top || y > bottom)
        {
            return (0, 0, 0, 0);
        }

        return ((byte)(8 * x), (byte)(5 * y), 7, 255);
    }

    /// <summary>S with column 24's rows 12 to 15 see-through, so it draws rows 16 to 40.</summary>
    private static (byte, byte, byte, byte)? Column24FromRow16(int x, int y)
    {
        if (x == 24 && y is >= 12 and <= 15)
        {
            return (0, 0, 0, 0);
        }

        return null;
    }

    /// <summary>S with pixel (20, 25) see-through, its RGB kept.</summary>
    private static (byte, byte, byte, byte)? HoleAt20By25(int x, int y)
    {
        if (x == 20 && y == 25)
        {
            return (160, 125, 7, 0);
        }

        return null;
    }

    /// <summary>A sheet named side.png whose columns first to last are gray from top(x) to bottom(x), else clear.</summary>
    private static TravelsPicture Trapezoid(int width, int height, int first, int last, Func<int, int> top,
        Func<int, int> bottom)
    {
        var rgba = new byte[4 * width * height];
        for (var x = first; x <= last; x++)
        {
            for (var y = top(x); y <= bottom(x); y++)
            {
                var at = 4 * (y * width + x);
                rgba[at] = 100;
                rgba[at + 1] = 100;
                rgba[at + 2] = 100;
                rgba[at + 3] = 255;
            }
        }

        return new TravelsPicture(SideName, width, height, rgba);
    }

    /// <summary>Sheet X's first drawn row (ICE-3).</summary>
    private static int TopOfX(int x)
    {
        return 32 - x;
    }

    /// <summary>Sheet X's last drawn row (ICE-3).</summary>
    private static int BottomOfX(int x)
    {
        return 2 * x + 7;
    }

    /// <summary>Sheet Y's first drawn row (ICE-4).</summary>
    private static int TopOfY(int x)
    {
        return 40 - 2 * (x - 16);
    }

    /// <summary>Sheet Y's last drawn row (ICE-4).</summary>
    private static int BottomOfY(int x)
    {
        return 40 + 2 * (x - 16);
    }

    /// <summary>The wide sheet's first drawn row (ICE-13).</summary>
    private static int TopOfWide(int x)
    {
        return 30 - (x - 20) / 4;
    }

    /// <summary>The wide sheet's last drawn row (ICE-13).</summary>
    private static int BottomOfWide(int x)
    {
        return 40 + (x - 20) / 4;
    }

    /// <summary>A tile of width x height distinct opaque colors: texel i is (i mod 256, i / 256, 7, 255).</summary>
    private static byte[] DistinctTile(int width, int height)
    {
        var rgba = new byte[4 * width * height];
        for (var index = 0; index < width * height; index++)
        {
            rgba[4 * index] = (byte)(index % 256);
            rgba[4 * index + 1] = (byte)(index / 256);
            rgba[4 * index + 2] = 7;
            rgba[4 * index + 3] = 255;
        }

        return rgba;
    }

    /// <summary>A tile of one gray and one alpha.</summary>
    private static byte[] Filled(int width, int height, byte gray, byte alpha)
    {
        var rgba = new byte[4 * width * height];
        for (var at = 0; at < rgba.Length; at += 4)
        {
            rgba[at] = gray;
            rgba[at + 1] = gray;
            rgba[at + 2] = gray;
            rgba[at + 3] = alpha;
        }

        return rgba;
    }

    /// <summary>Stormhold's plain pictures with the synthetic side wall in a variant (as TravelsSceneSideWallTests).</summary>
    private static TravelsViewPictures SidePictures(Side side)
    {
        return TravelsSceneTestPictures.Stormhold(named: false,
            change: (name, x, y) => SidePixel(name, x, y, side));
    }

    /// <summary>A pixel of the synthetic side wall, or null outside its columns.</summary>
    private static (byte, byte, byte, byte)? SidePixel(string name, int x, int y, Side side)
    {
        if (name != StormholdSheet || x < SideFirst)
        {
            return null;
        }

        if (side == Side.Mirrored)
        {
            return SidePixel(name, SideFirst + SideLast - x, y, Side.Bricks);
        }

        var k = 2 * x - 121;
        var top = Math.Max(0, (int)Math.Ceiling((7200 - 47 * k) / 200.0));
        var bottom = Math.Min(175, (int)Math.Floor((360 + 9 * k) / 10.0));
        if (side == Side.Notch && x == NotchColumn)
        {
            top = 61;
            bottom = 65;
        }

        if (y < top || y > bottom)
        {
            return (0, 0, 0, 0);
        }

        if (IsMortar(x, y) || IsJoint(x, y))
        {
            return (40, 30, 30, 255);
        }

        return ((byte)(160 + x % 7), 120, 110, 255);
    }

    /// <summary>The slope from V = (58, 42) to pixel (x, y)'s center.</summary>
    private static double SlopeFromV(int x, int y)
    {
        return (2 * y - 83) / (double)(2 * x - 115);
    }

    /// <summary>Whether a pixel lies within 0.02 of slope of one of the five mortar lines through V.</summary>
    private static bool IsMortar(int x, int y)
    {
        var slope = SlopeFromV(x, y);
        for (var c = 0; c <= 4; c++)
        {
            if (Math.Abs(slope - (-0.4 + 0.45 * c)) <= 0.02)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a pixel lies on a joint of its course: one every 0.5 log units, odd courses half shifted.</summary>
    private static bool IsJoint(int x, int y)
    {
        var course = (int)Math.Floor((SlopeFromV(x, y) + 0.4) / 0.45);
        var shift = 0.0;
        if ((course & 1) == 1)
        {
            shift = 0.5;
        }

        var phase = Math.Log(86.5 / (x + 0.5 - 58)) / 0.5 + shift;
        return phase - Math.Floor(phase) < 0.06;
    }

    /// <summary>One texel of a tile.</summary>
    private static (byte R, byte G, byte B, byte A) Texel(byte[] rgba, int width, int ox, int oy)
    {
        var at = 4 * (oy * width + ox);
        return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
    }

    /// <summary>Asserts one opaque texel's color.</summary>
    private static void AssertTexel(byte[] rgba, int width, int ox, int oy, int red, int green, int blue)
    {
        var texel = Texel(rgba, width, ox, oy);
        Assert.True(texel == ((byte)red, (byte)green, (byte)blue, (byte)255),
            $"Texel ({ox}, {oy}) is {texel}, not ({red}, {green}, {blue}, 255).");
    }

    /// <summary>The distinct RGBA values with alpha not 0 of a tile.</summary>
    private static int DistinctColors(byte[] rgba)
    {
        var colors = new HashSet<uint>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            if (rgba[at + 3] != 0)
            {
                colors.Add(((uint)rgba[at] << 24) | ((uint)rgba[at + 1] << 16) | ((uint)rgba[at + 2] << 8) |
                           rgba[at + 3]);
            }
        }

        return colors.Count;
    }
}
