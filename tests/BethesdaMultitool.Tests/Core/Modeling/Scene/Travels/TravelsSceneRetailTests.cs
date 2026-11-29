using System.Security.Cryptography;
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

    // The lower-case hex SHA-256 of TravelsSceneArt.FarWall(wallsr.png, Dawnstar).Rgba, the town's far wall (wallsr.png
    // x 72-89, y 25-88), which its faces drew before the side wall was flattened and draw again where the flattening is
    // refused. Pinned November 16, 2026 from the first opt-in run of RetailArt_HasTheMeasuredCuts, and equal to a
    // SHA-256 worked outside this code over the same rectangle of the decoded picture (R, G, B, A a pixel, rows
    // from the top; no pixel of the rectangle is transparent). The same holds for the two digests below.
    private const string DawnstarBrickFaceSha256 =
        "18d00c3243020633a2b42933ecffe4d3d69d0d9f51ead9600985b4ecbfba73a2";

    // The same digest for a Dawnstar dungeon's far wall, TravelsSceneArt.FarWall(wallsi.png, Dawnstar).Rgba (wallsi.png
    // x 72-89, y 24-87), which its faces drew before the ice was flattened and draw again where the ice rule is refused.
    private const string DawnstarIceFaceSha256 =
        "e0c2b0d8c8dafd6f9ab90cc68c120de834dd0291a2cc7f2fe7171ebb53309ef0";

    // The lower-case hex SHA-256 of TravelsSceneArt.FarWall(newwallsnok.png, Stormhold).Rgba, the block
    // x 53-70, y 24-88.
    private const string StormholdFarBlockSha256 =
        "a7f786c592e3934bdedbed1a94569b6f07aede809857491669bca03b313a20d4";

    // The lower-case hex SHA-256 of the flattened, evened brick side wall tile of Stormhold's newwallsnok.png and of
    // Dawnstar's town wallsr.png (TravelsSceneWallFace.Flat.Rgba, the brick-lines tile the game lens reads; the face
    // draws the edge-flattened tile since November 20, 2026). Since November 20, 2026 the scene's tile holds two
    // brick periods (TravelsSceneSideWall.TilePeriods): these digests are this code's own output for it, pinned so that
    // a change shows. The one-period tile is still checked against the wall tile design's measuring script, a reader
    // outside this code (TRAVELS-3D/walltex/sr-003/sr2.txt lines 51 and 101), in TravelsSceneSideWallRetailTests.
    private const string StormholdBrickTileSha256 =
        "bf5178cd4c7827964c60688d93db735a5faedd8d73be886fffe06cb53621dd2b";

    private const string DawnstarTownTileSha256 =
        "e579e91aa7470838bc509eb153dcdf78c767b0c326a28a9c3f0c4bb0a62f18df";

    // The same for the flattened ice side wall of wallsi.png, the ice rule's reference script giving them
    // (TRAVELS-3D/walltex/ice-003/ice.txt): the picture drawn, the tile followed by its mirror image
    // (TravelsSceneArt.WallFace.Rgba, line 33), and the tile alone (TravelsSceneIceWallTile.TileRgba, line 32); every
    // float margin is above 4.5e-3 there (lines 37 to 42).
    private const string DawnstarIcePairSha256 =
        "6c7d22a62c2cb5cb3451ea123c0d61d8d866a10c0a3644848b7b0ab6a99f16ea";

    private const string DawnstarIceTileSha256 =
        "6eda5b38d89d6c90f59abea99bc92854572a6eeefa66fc6d71ddcc1818d14a92";

    /// <summary>
    ///     The measured cuts: Dawnstar's town (map 1) and a dungeon (map 2), Stormhold's map 2; for each the wall tile
    ///     (picture, columns, rows, transparency), the far rows, the eye, the gate, the closing face and the two colors;
    ///     the horizon (Stormhold 8 + 140 x 7 / 35 = 36, Dawnstar 8 + 138 x 8 / 36 = 38.667) and the two tiles,
    ///     36 x 108, each sampled row equal to its picture row's columns 0 to 35 (Stormhold floor 110 to 147, ceiling
    ///     17 to 8;
    ///     Dawnstar floor 110 to 145, ceiling 18 to 8, the town's from floor3.png, the dungeon's from floorIce.png).
    ///     A wrong piece, width, row rule or picture choice fails it. D9: Dawnstar's far wall is wallsi.png x 72-89,
    ///     y 24-87 and wallsr.png x 72-89, y 25-88 (brick row 24 left out), 18 x 64 without a transparent texel. The
    ///     wall faces by the table: the town's brick draws its side wall flattened by its brick lines, the ice its side
    ///     wall flattened by its own edges with its mirror image, pinned by the side columns, the point, the cut, the
    ///     sizes, the colors and the digests that walltex/sr-003/sr2.txt and walltex/ice-003/ice.txt give, each printed
    ///     before it is asserted; Stormhold's wall face is its side wall flattened by the brick rule (sr2.txt), and its
    ///     far block, cut but not drawn, is x 53-70, y 24-88, 18 x 65 without a transparent texel
    ///     (Measured: TRAVELS-3D/d9/MEASURE.md section 5, d9/re/READING.md B.2 to B.4); a far wall at the game's cut
    ///     x 54-71 fails it. The cuts' digests are pinned (the constants above).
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
                var town = TravelsSceneArt.Cut(pictures, 1);
                var dungeon = TravelsSceneArt.Cut(pictures, 2);
                AssertDawnstar(town, pictures, "wallsr.png", "floor3.png", new TravelsSceneColor(106, 106, 106),
                    new TravelsSceneColor(97, 97, 97), 25, root);
                AssertDawnstar(dungeon, pictures, "wallsi.png", "floorIce.png", new TravelsSceneColor(142, 195, 255),
                    new TravelsSceneColor(116, 182, 255), 24, root);

                // The town's brick draws its side wall flattened by its brick lines (walltex/sr-003/sr2.txt lines 52,
                // 54, 78, 82, 83); the ice its side wall flattened by its own edges, the tile followed by its mirror
                // image (walltex/ice-003/ice.txt lines 1, 18, 20, 23, 24).
                AssertFlattened(town.WallFace, "wallsr.png", (90, 161), (80, 41), (108, 161), (87, 172), root);
                AssertEdges(town.WallFace, (90, 157), 173, 17, 73, (2, 5), root);
                AssertFlattenedIce(dungeon.WallFace, root);

                // The wall faces' and the far walls' digests (the constants' comments), printed before they are
                // asserted; each failure prints them whole.
                var townDigest = Digest(town.WallFace.Flat?.Rgba ?? Array.Empty<byte>());
                var dungeonDigest = Digest(dungeon.WallFace.Rgba);
                var iceTileDigest = Digest(dungeon.WallFace.Ice?.TileRgba ?? Array.Empty<byte>());
                var farBrickDigest =
                    Digest(TravelsSceneArt.FarWall(pictures["wallsr.png"], TravelsViewGame.Dawnstar).Rgba);
                var farIceDigest =
                    Digest(TravelsSceneArt.FarWall(pictures["wallsi.png"], TravelsViewGame.Dawnstar).Rgba);
                var digests = $"town {townDigest}, dungeon {dungeonDigest}, ice tile {iceTileDigest}, town far wall " +
                              $"{farBrickDigest}, ice far wall {farIceDigest}";
                TestContext.Current.TestOutputHelper?.WriteLine(root + ": wall face digests: " + digests);
                Assert.True(string.Equals(DawnstarTownTileSha256, townDigest, StringComparison.Ordinal),
                    $"wall face digests: {digests}");
                Assert.True(string.Equals(DawnstarIcePairSha256, dungeonDigest, StringComparison.Ordinal),
                    $"wall face digests: {digests}");
                Assert.True(string.Equals(DawnstarIceTileSha256, iceTileDigest, StringComparison.Ordinal),
                    $"wall face digests: {digests}");
                Assert.True(string.Equals(DawnstarBrickFaceSha256, farBrickDigest, StringComparison.Ordinal),
                    $"wall face digests: {digests}");
                Assert.True(string.Equals(DawnstarIceFaceSha256, farIceDigest, StringComparison.Ordinal),
                    $"wall face digests: {digests}");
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

            // Since November 18, 2026 (the owner's request), Stormhold's wall face is its side wall flattened by its
            // brick lines (walltex/sr-003/sr2.txt lines 1, 3, 28, 32, 33; tile digest line 51). The far block is still
            // measured (TRAVELS-3D/d9/MEASURE.md section 5, d9/re/READING.md B.3): x 53-70 rows 24..88 in every column,
            // x 71 rows 32..56 only (the side kite's column, 40 of the cut's 65 rows transparent), so the far block is
            // x 53-70, y 24-88, not the cut x 54-71.
            AssertFlattened(art.WallFace, "newwallsnok.png", (72, 143), (58, 41), (87, 143), (91, 175), root);
            AssertEdges(art.WallFace, (72, 136), 174, 16, 70, (3, 5), root);
            var tileDigest = Digest(art.WallFace.Flat?.Rgba ?? Array.Empty<byte>());
            TestContext.Current.TestOutputHelper?.WriteLine(root + ": Stormhold wall face digest: " + tileDigest);
            Assert.True(string.Equals(StormholdBrickTileSha256, tileDigest, StringComparison.Ordinal),
                $"wall face digest: {tileDigest}");
            var far = TravelsSceneArt.FarWall(stormhold["newwallsnok.png"], TravelsViewGame.Stormhold);
            AssertCut(far, "newwallsnok.png", 53, 24, 18, 65, false, root);

            // The far block's digest (the constant's comment); a failure prints it whole.
            var farDigest = Digest(far.Rgba);
            Assert.True(string.Equals(StormholdFarBlockSha256, farDigest, StringComparison.Ordinal),
                $"far block digest: {farDigest}");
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
        TravelsSceneColor ceiling, TravelsSceneColor floorColor, int faceY, string root)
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

        // D9 ruling 1. Measured (TRAVELS-3D/d9/MEASURE.md section 5, d9/re/READING.md B.2 and B.4): x 72-89, ice rows
        // 24..87 in every column; brick x 72 rows 24..88 and x 73-89 rows 25..88, so its row 24 is left out. The far
        // wall is that block, 18 x 64 without a transparent texel: the picture a face of either sheet draws where its
        // flattening is refused (the faces' flattened pictures are asserted by the caller).
        AssertCut(TravelsSceneArt.FarWall(pictures[wall], TravelsViewGame.Dawnstar), wall, 72, faceY, 18, 64, false,
            root);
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
            Assert.True(tile.CopiedRgba.AsSpan(4 * 36 * row, 4 * 36).SequenceEqual(expected),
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

    /// <summary>The lower-case hex SHA-256 of a picture's RGBA bytes.</summary>
    private static string Digest(byte[] rgba)
    {
        return Convert.ToHexStringLower(SHA256.HashData(rgba));
    }

    /// <summary>
    ///     A flattened brick face against the measured tile: what it holds is printed first, then its kind, its picture,
    ///     the side columns, the point, the cut, the size, the repeat and its opacity are asserted.
    /// </summary>
    private static void AssertFlattened(TravelsSceneWallFace face, string picture, (int First, int Last) columns,
        (int X, int Y) point, (int First, int Last) cut, (int Width, int Height) size, string root)
    {
        var where = root + ": " + picture;
        var tile = face.Flat;
        TestContext.Current.TestOutputHelper?.WriteLine(tile is null
            ? $"{where}: {face.Kind} {face.Picture}, refusal {face.Refusal}"
            : $"{where}: {face.Kind}, columns {tile.First} {tile.Last}, point {tile.PointX} {tile.PointY}, cut " +
              $"{tile.CutFirst} {tile.CutLast}, W {face.Width}, H {face.Height}, repeat {face.Repeat}");
        Assert.True(tile is not null, $"{where} is not flattened: {face.Refusal}");
        Assert.NotNull(tile);
        Assert.Equal(TravelsSceneWallFaceKind.Flattened, face.Kind);
        Assert.True(string.Equals(picture, face.Picture, StringComparison.Ordinal), where + " is " + face.Picture);
        Assert.True(columns == (tile.First, tile.Last), $"{where}: side columns {tile.First} to {tile.Last}.");
        Assert.True(point == (tile.PointX, tile.PointY), $"{where}: point ({tile.PointX}, {tile.PointY}).");
        Assert.True(cut == (tile.CutFirst, tile.CutLast), $"{where}: cut {tile.CutFirst} to {tile.CutLast}.");
        Assert.True(size == (tile.Width, tile.Height), $"{where}: {tile.Width} x {tile.Height}.");

        // Since November 20, 2026 the face draws the side wall flattened by its own edges (TravelsSceneEdgeWall); the
        // brick-lines tile above stays for the game lens. Its numbers are printed, then asserted by the caller.
        var edges = face.Edges;
        TestContext.Current.TestOutputHelper?.WriteLine(edges is null
            ? $"{where}: no edge-flattened tile: {face.EdgesRefusal}"
            : $"{where}: edges free {edges.FreeFirst} {edges.FreeLast}, strip {edges.StripWidth} x {edges.Rows}, " +
              $"measured {edges.MeasureColumns}, mortar {edges.Mortar.First:0.00} {edges.Mortar.Second:0.00} " +
              $"{edges.Mortar.Third:0.00}, start {edges.Start}, period {edges.Period}, gains {edges.GainMin:0.000} " +
              $"{edges.GainMax:0.000}, clamped {edges.Clamped}, picture {face.Width} x {face.Height}, repeat " +
              $"{face.Repeat}");
        Assert.True(edges is not null, $"{where} has no edge-flattened tile: {face.EdgesRefusal}");
        Assert.NotNull(edges);
        Assert.True((edges.Width, edges.Height) == (face.Width, face.Height), $"{where}: the picture is not the tile.");
        Assert.Equal(TravelsSceneSideWall.TilePeriods * TravelsSceneLook.FlatWallRepeat, face.Repeat);
        Assert.False(face.HasTransparency, where + " has a transparent texel.");
    }

    /// <summary>
    ///     The edge-flattened tile's numbers: this code's own output (2026-11-20), pinned so that a change shows; the
    ///     prototype outside this code (TRAVELS-3D/d13 edge_flatten.py, mortar_flatten.py) found the same free columns
    ///     and edges, and joints 16 to 17 and 83 to 89 apart on Stormhold, 18 to 19 and 88 on Dawnstar's town wall.
    ///     Since recipe /2 (2026-11-29) also the rows of the dark border at the top and at the bottom, the same in
    ///     every column (this code's own output, pinned so that a change shows; the prototype outside this code,
    ///     TRAVELS-3D/d15 proto_even_border.py with stand-in mortar rows, found 3 and 4 on Stormhold), and that the
    ///     darkening line of every channel rises with the wall's height.
    /// </summary>
    private static void AssertEdges(TravelsSceneWallFace face, (int First, int Last) free, int rows, int start,
        int period, (int Top, int Bottom) border, string root)
    {
        var edges = face.Edges;
        Assert.NotNull(edges);
        var where = root + ": " + face.Picture;
        Assert.True(free == (edges.FreeFirst, edges.FreeLast), $"{where}: free columns {edges.FreeFirst} to {edges.FreeLast}.");
        Assert.True((rows, start, period) == (edges.Rows, edges.Start, edges.Period),
            $"{where}: {edges.Rows} rows, start {edges.Start}, period {edges.Period}.");
        Assert.True(edges.Mortar.First < edges.Mortar.Second && edges.Mortar.Second < edges.Mortar.Third,
            $"{where}: mortar rows out of order.");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{where}: border {edges.BorderTop} {edges.BorderBottom}, darkening " +
            string.Join(" ", edges.Darkening.Select(static line => $"({line.A:0.00}, {line.B:0.00})")) +
            $", gain levels {edges.GainLevels}");
        Assert.True(border == (edges.BorderTop, edges.BorderBottom),
            $"{where}: border {edges.BorderTop} rows at the top, {edges.BorderBottom} at the bottom.");
        Assert.Equal(3, edges.Darkening.Length);
        Assert.All(edges.Darkening, line => Assert.True(line.B > 0, $"{where}: a darkening line falls with the height."));
    }

    /// <summary>
    ///     The ice's flattened face against the measured tile (walltex/ice-003/ice.txt): what it holds is printed first,
    ///     then its kind, its picture, the side columns (line 1), the cut (line 20), the tile's width (line 18), the
    ///     picture's size (line 23), its colors (line 24), the mirror, the repeat and its opacity are asserted.
    /// </summary>
    private static void AssertFlattenedIce(TravelsSceneWallFace face, string root)
    {
        var where = root + ": wallsi.png";
        var ice = face.Ice;
        TestContext.Current.TestOutputHelper?.WriteLine(ice is null
            ? $"{where}: {face.Kind} {face.Picture}, refusal {face.Refusal}"
            : $"{where}: {face.Kind}, columns {ice.First} {ice.Last}, cut {ice.CutFirst} {ice.CutLast}, tile W " +
              $"{ice.TileWidth}, picture {face.Width} x {face.Height}, colors {ice.Colors}, repeat {face.Repeat}");
        Assert.True(ice is not null, $"{where} is not flattened: {face.Refusal}");
        Assert.NotNull(ice);
        Assert.Equal(TravelsSceneWallFaceKind.FlattenedIce, face.Kind);
        Assert.True(string.Equals("wallsi.png", face.Picture, StringComparison.Ordinal), where + " is " + face.Picture);
        Assert.True((90, 161) == (ice.First, ice.Last), $"{where}: side columns {ice.First} to {ice.Last}.");
        Assert.True((127, 161) == (ice.CutFirst, ice.CutLast), $"{where}: cut {ice.CutFirst} to {ice.CutLast}.");
        Assert.Equal(45, ice.TileWidth);
        Assert.True((90, 176) == (face.Width, face.Height), $"{where}: {face.Width} x {face.Height}.");
        Assert.Equal(50, ice.Colors);
        Assert.True(ice.Mirrored, where + " is not the tile and its mirror image.");
        Assert.Equal(TravelsSceneLook.IceWallRepeat, face.Repeat);
        Assert.False(face.HasTransparency, where + " has a transparent texel.");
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
        Assert.Equal(expected.WallFace.Kind, actual.WallFace.Kind);
        Assert.True(expected.WallFace.Rgba.SequenceEqual(actual.WallFace.Rgba), where + ": the wall faces differ.");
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
