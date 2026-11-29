using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The brick rule's flattened side wall in the 3D view's art, document and fade (the wall tile design:
///     TestOutput/mobile-20261111/TRAVELS-3D/walltex/design/DESIGN.md revision 2, SW-14 and SW-15, and the refusals).
/// </summary>
/// <remarks>
///     <para>
///         <b>Whatever the table says.</b> Every art here is made by <see cref="TravelsSceneArt.Cut" /> and given its
///         face through the two seams, <see cref="TravelsSceneArt.MakeWallFace" /> with the kind
///         <see cref="TravelsSceneWallFaceKind.Flattened" /> and <see cref="TravelsSceneArt.WithWallFace" />, so these
///         tests hold whichever sheets <see cref="TravelsSceneArt.WallFaceOf" /> sends to the brick rule; the table
///         itself is pinned by <c>TravelsSceneFlattenedIceWallTests.WallFaceOf_NamesEachSheetsRule</c> alone.
///     </para>
///     <para>
///         <b>Pictures.</b> The plain pictures of <see cref="TravelsSceneTestPictures" /> hold nothing in the side
///         columns, so the flattening refuses them and their faces keep the game's cut. Painted with
///         <see cref="TravelsSceneTestPictures.SideWall" /> (the synthetic side wall of
///         <c>TravelsSceneSideWallTests</c>, on <c>wallsr.png</c> 18 columns to the right), a brick sheet flattens. The
///         point and the period the flattening finds on it are not pinned (they are expected by construction, not
///         computed, as in <c>TravelsSceneSideWallTests</c>): these tests take the tile's numbers from
///         <see cref="TravelsSceneSideWall.Tile" /> and assert what the art, the document and the fade do with them.
///     </para>
///     <para>
///         <b>Documents.</b> Fixture G (<see cref="TravelsSceneGeometryTests" />) as map 2. Stormhold has no gate
///         picture, so its documents take the outside that answers rock everywhere (ten walls, no closing face, no
///         gate).
///     </para>
/// </remarks>
public sealed class TravelsSceneFlattenedWallTests
{
    private const string StormholdSheet = "newwallsnok.png";
    private const string TownSheet = "wallsr.png";
    private const int NotchColumn = 100;

    private const string StormholdRefusal =
        "newwallsnok.png: column 72 of the side wall (columns 72 to 143) holds no drawn pixel.";

    private const string TownRefusal = "wallsr.png: column 90 of the side wall (columns 90 to 161) holds no drawn pixel.";

    private const string FirstColumnRefusal =
        "newwallsnok.png: the side wall's near end is its first column 72; the flattened tile of such a wall is not " +
        "verified, so it is not made.";

    private const string BlackReferenceRefusal =
        "newwallsnok.png: the face two cells ahead (piece 1) is black, so the side wall cannot be evened toward its " +
        "brightness; it is not flattened.";

    private static readonly TravelsPicture[] NoCards = [];

    private static readonly string[] CutCodes =
        ["bmt.travels.generated-map", "bmt.travels.geometry-assumed", "bmt.travels.derived-floor-ceiling"];

    private static readonly string[] FlattenedCodes =
    [
        "bmt.travels.generated-map",
        "bmt.travels.geometry-assumed",
        "bmt.travels.derived-floor-ceiling",
        "bmt.travels.flattened-wall"
    ];

    /// <summary>
    ///     Stormhold over the synthetic side wall, maps 1 and 2 alike, given the brick rule: the face is the flattened
    ///     side wall, its picture the tile evened (not the tile as cut), opaque, at most 256 colors, the sheet's digest,
    ///     repeated <see cref="TravelsSceneLook.FlatWallRepeat" /> times; the metrics carry that repeat and the tile's
    ///     width; the reference tile, the wall height and every other number stay the strip two cells ahead's (x 18-35,
    ///     y 9-147, 139 rows). Catches the tile as cut drawn, the repeat left at 4, the reference strip drawn, and the
    ///     metrics' width left on the strip.
    /// </summary>
    [Fact]
    public void Stormhold_FlattensItsSideWall_WhenAsked()
    {
        var pictures = TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
        var camp = Flattened(pictures, 1);
        var dungeon = Flattened(pictures, 2);
        var tile = TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet);

        foreach (var art in new[] { camp, dungeon })
        {
            AssertFlattened(art, tile, StormholdSheet, 72, 143);
            Assert.Equal(new TravelsSceneMetrics(139, tile.Width, 36, false, 0, 0, 0, TravelsSceneLook.FlatWallRepeat),
                art.Metrics);
            AssertCut(art.Wall, StormholdSheet, 18, 9, 18, 139);
            Assert.Equal(139f, art.WallHeight);
        }
    }

    /// <summary>
    ///     The brick rule's face as made (since November 20, 2026, the owner's review of the wall tiles): its picture is
    ///     the side wall flattened by its own edges (<see cref="TravelsSceneEdgeWall" />), one brick period repeated
    ///     <see cref="TravelsSceneSideWall.TilePeriods" /> times a cell, opaque, from the same sheet; it keeps the
    ///     brick-lines tile and its numbers (<see cref="TravelsSceneWallFace.Flat" />), and
    ///     <see cref="TravelsSceneWallFace.WithoutEdges" /> gives that tile back as the picture, repeated once. Catches
    ///     the edge tile not drawn, the brick-lines numbers lost with it, and a lens face left on the edge tile.
    /// </summary>
    [Fact]
    public void TheBrickFace_DrawsTheEdgeFlattenedTile_AndKeepsTheBrickLinesTile()
    {
        var pictures = TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
        var art = TravelsSceneArt.Cut(pictures, 2);
        var face = TravelsSceneArt.MakeWallFace(pictures, art.Wall, TravelsSceneWallFaceKind.Flattened);
        var tile = TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Stormhold, StormholdSheet);

        Assert.True(face.Edges is not null, "No edge-flattened tile: " + face.EdgesRefusal);
        var edges = face.Edges;
        Assert.NotNull(edges);
        Assert.Equal(StormholdSheet, edges.Picture);
        Assert.Equal((edges.Width, edges.Height), (face.Width, face.Height));
        Assert.True(face.Rgba.AsSpan().SequenceEqual(edges.Rgba), "The face is not the edge-flattened tile.");
        Assert.False(face.HasTransparency);
        Assert.Equal(TravelsSceneSideWall.TilePeriods * TravelsSceneLook.FlatWallRepeat, face.Repeat);
        Assert.NotNull(face.Flat);
        Assert.True(face.Flat.Rgba.AsSpan().SequenceEqual(tile.Rgba), "The brick-lines tile is not kept.");

        var lens = face.WithoutEdges();
        Assert.Null(lens.Edges);
        Assert.Equal((tile.Width, tile.Height), (lens.Width, lens.Height));
        Assert.True(lens.Rgba.AsSpan().SequenceEqual(tile.Rgba), "The lens face is not the brick-lines tile.");
        Assert.Equal(TravelsSceneLook.FlatWallRepeat, lens.Repeat);
        Assert.Same(lens, lens.WithoutEdges());
    }

    /// <summary>
    ///     Dawnstar's town (wallsr.png, side columns 90 to 161) over the synthetic side wall, given the brick rule: its
    ///     side wall flattened, repeated <see cref="TravelsSceneLook.FlatWallRepeat" /> times, its gate kept. Catches
    ///     the town's far wall drawn and the gate lost with the face.
    /// </summary>
    [Fact]
    public void Dawnstar_TheTownFlattensItsSideWall_WhenAsked()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.SideWall);
        var town = Flattened(pictures, 1);
        var tile = TravelsSceneSideWall.Tile(pictures, TravelsViewGame.Dawnstar, TownSheet);

        AssertFlattened(town, tile, TownSheet, 90, 161);
        Assert.Equal(tile.Width, town.Metrics.WallTileWidth);
        Assert.NotNull(town.Gate);
    }

    /// <summary>
    ///     A sheet the brick rule refuses keeps the game's cut, the art is still made, and the face keeps the refusal in
    ///     the flattening's own words: the plain pictures (no drawn pixel in the first side column) for Stormhold (its
    ///     reference strip, piece 1) and the town (its far wall, wallsr.png x 72-89, y 31-94, piece 3); the guard (the
    ///     synthetic side wall with column 100 drawn on rows 61 to 65 only, so its whole-wall share is under one half);
    ///     a wall whose near end is its first column (the synthetic side wall mirrored); and a black reference strip
    ///     (the synthetic side wall with x 18 to 35 opaque black), which the evening could not aim at and which the art
    ///     refuses in its own words before the flattening runs. Each keeps the repeat 4. Catches a refusal that throws
    ///     out of the art, a refused sheet left without a picture, and a refusal left unsaid.
    /// </summary>
    [Fact]
    public void ARefusedFlattening_KeepsTheGamesCut_AndSaysWhy()
    {
        var stormhold = Flattened(TravelsSceneTestPictures.Stormhold(), 2);
        var town = Flattened(TravelsSceneTestPictures.Dawnstar(), 1);
        var notched = Flattened(TravelsSceneTestPictures.Stormhold(named: false, change: Notched), 2);
        var mirrored = Flattened(TravelsSceneTestPictures.Stormhold(named: false, change: MirroredSideWall), 2);
        var black = Flattened(TravelsSceneTestPictures.Stormhold(named: false, change: BlackReferenceSideWall), 2);

        Assert.Equal(TravelsSceneWallFaceKind.Cut, stormhold.WallFace.Kind);
        Assert.Same(stormhold.Wall, stormhold.WallFace.Cut);
        Assert.Equal(TravelsSceneArt.ReferencePiece, stormhold.WallFacePiece);
        Assert.Equal(StormholdRefusal, stormhold.WallFace.Refusal);
        Assert.Equal(TravelsSceneLook.WallTileRepeat, stormhold.Metrics.WallRepeat);

        Assert.Equal(TravelsSceneWallFaceKind.Cut, town.WallFace.Kind);
        AssertCut(town.WallFace.Cut, TownSheet, 72, 31, 18, 64);
        Assert.Equal(TravelsSceneArt.FarWallPiece, town.WallFacePiece);
        Assert.Equal(TownRefusal, town.WallFace.Refusal);
        Assert.Equal(TravelsSceneLook.WallTileRepeat, town.Metrics.WallRepeat);

        var guard = notched.WallFace.Refusal;
        Assert.NotNull(guard);
        Assert.Same(notched.Wall, notched.WallFace.Cut);
        Assert.StartsWith("newwallsnok.png: the side wall (columns 72 to 143) seen from its point (", guard,
            StringComparison.Ordinal);
        Assert.EndsWith(" of the span of its fitted edges, under one half, so its art is not flattened.", guard,
            StringComparison.Ordinal);

        Assert.Same(mirrored.Wall, mirrored.WallFace.Cut);
        Assert.Equal(FirstColumnRefusal, mirrored.WallFace.Refusal);

        Assert.Equal(TravelsSceneWallFaceKind.Cut, black.WallFace.Kind);
        Assert.Same(black.Wall, black.WallFace.Cut);
        Assert.Equal(BlackReferenceRefusal, black.WallFace.Refusal);
    }

    /// <summary>
    ///     The document of a flattened brick face states it (design 1.11, SW-15): image 0 is the flattened tile (named
    ///     after its cut, recipe bmt.travels.flattened-side-wall/1, its payload the face's bytes as made, not mirrored),
    ///     its material opaque; every wall quad has corner A at u 0 and corner B at the repeat, so the tile's near end
    ///     stands at each face's left; the payload's wallFace gives kind, columns, cut, point and rule, its wallRepeat
    ///     the face's repeat with rule /2, its wall stays the strip two cells ahead; the geometry text names the wall
    ///     tile among the derived parts, gives the repeat as a presentation choice and never the 18-pixel count, and is
    ///     no longer than the refused sheet's text of the same map; the flattened-wall diagnostic comes last, its text
    ///     whole, within Shared's 2,048 characters. Catches the tile as cut or mirrored in the payload, a masked
    ///     material, a flattened face left in the Decoded list, the count's reason kept, and the diagnostic missing.
    /// </summary>
    [Fact]
    public void TheDocument_StatesTheFlattenedWall()
    {
        var token = TestContext.Current.CancellationToken;
        var art = Flattened(
            TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall), 2);
        var refused = Flattened(TravelsSceneTestPictures.Stormhold(named: false), 2);
        var face = art.WallFace;
        var tile = face.Flat;
        Assert.NotNull(tile);
        var repeat = TravelsSceneLook.FlatWallRepeat;

        var document = TravelsSceneDocuments.Build(StormholdInputs(art), token);
        var refusedDocument = TravelsSceneDocuments.Build(StormholdInputs(refused), token);

        var image = document.Images[0];
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"wall tile (newwallsnok.png x {tile.CutFirst}-{tile.CutLast}, flattened)"), image.Name);
        var source = image.Source;
        Assert.NotNull(source);
        Assert.Equal(SceneImageOrigin.Derived, source.Origin);
        Assert.Equal("bmt.travels.flattened-side-wall", source.Container);
        Assert.NotNull(source.Derivation);
        Assert.Equal("bmt.travels.flattened-side-wall/1", source.Derivation.Recipe);
        Assert.Equal(FlattenedReason(tile), source.Derivation.Reason);
        var decoded = PngImageDecoder.Decode(Payload(document, 0));
        Assert.Equal((face.Width, face.Height), (decoded.Width, decoded.Height));
        Assert.True(decoded.Pixels.AsSpan().SequenceEqual(face.Rgba), "Image 0 is not the evened tile as made.");
        Assert.False(Mirrored(face.Rgba, face.Width, face.Height).AsSpan().SequenceEqual(face.Rgba),
            "The tile is symmetric, so a mirrored payload would pass.");
        Assert.Equal(SceneAlphaMode.Opaque, document.Materials[0].AlphaMode);

        var walls = document.Meshes[0].Primitives[0];
        Assert.Equal("walls", walls.Name);
        Assert.Equal(40, walls.Vertices.Count);
        for (var at = 0; at < walls.Vertices.Count; at += 4)
        {
            Assert.Equal(new Vector2(0, 1), walls.Vertices[at].TexCoord);
            Assert.Equal(new Vector2(repeat, 1), walls.Vertices[at + 1].TexCoord);
            Assert.Equal(new Vector2(repeat, 0), walls.Vertices[at + 2].TexCoord);
            Assert.Equal(new Vector2(0, 0), walls.Vertices[at + 3].TexCoord);
        }

        var payload = RowPayload(document);
        var wallFace = payload["wallFace"]!;
        Assert.Equal("flattened", wallFace["kind"]!.GetValue<string>());
        Assert.Equal(StormholdSheet, wallFace["picture"]!.GetValue<string>());
        Assert.Equal(72, wallFace["columns"]![0]!.GetValue<int>());
        Assert.Equal(143, wallFace["columns"]![1]!.GetValue<int>());
        Assert.Equal(tile.CutFirst, wallFace["cut"]![0]!.GetValue<int>());
        Assert.Equal(tile.CutLast, wallFace["cut"]![1]!.GetValue<int>());
        Assert.Equal(tile.PointX, wallFace["point"]![0]!.GetValue<int>());
        Assert.Equal(tile.PointY, wallFace["point"]![1]!.GetValue<int>());
        Assert.Equal("bmt.travels.wall-face/2", wallFace["rule"]!.GetValue<string>());
        Assert.Equal("bmt.travels.flattened-side-wall/1", wallFace["recipe"]!.GetValue<string>());
        Assert.Equal(repeat, payload["wallRepeat"]!["value"]!.GetValue<int>());
        Assert.Equal("bmt.travels.wall-repeat/2", payload["wallRepeat"]!["rule"]!.GetValue<string>());
        Assert.Equal(18, payload["wall"]!["x"]!.GetValue<int>());

        var geometry = Text(document, 1);
        Assert.Contains("Decoded: the cells (a cell with the rock bit is solid, every other cell is floor). ", geometry,
            StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"; the wall tile, two brick periods of the game's side wall, flattened by this app (newwallsnok.png " +
                $"columns {tile.CutFirst} to {tile.CutLast}; diagnostic bmt.travels.flattened-wall). "), geometry,
            StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"the wall tile repeats {(repeat == 1 ? "once" : repeat + " times")} across a cell face (DERIVED, bmt.travels.wall-repeat/2), a " +
                $"presentation choice: the art cannot tell the wall's length; "), geometry, StringComparison.Ordinal);
        Assert.DoesNotContain("18-pixel columns the game's front face fills", geometry, StringComparison.Ordinal);
        Assert.DoesNotContain("the front face 2 cells ahead)", geometry, StringComparison.Ordinal);
        Assert.True(geometry.Length <= Text(refusedDocument, 1).Length,
            $"The flattened geometry text holds {geometry.Length} characters, the refused one's " +
            $"{Text(refusedDocument, 1).Length}.");

        Assert.Equal(FlattenedCodes, document.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Equal(CutCodes, refusedDocument.Diagnostics.Select(static diagnostic => diagnostic.Code));
        var flattened = Text(document, 3);
        Assert.Equal(FlattenedText(tile, repeat), flattened);
        Assert.True(flattened.Length <= 2048, "The flattened-wall diagnostic holds " + flattened.Length + ".");
    }

    /// <summary>
    ///     A face drawing the edge-flattened tile (the brick rule's face as made, the picture free roam and a model export
    ///     draw) is described as that tile everywhere the document names the wall: image 0's reason names the free
    ///     columns and one brick period, the geometry text names the edge tile and not the brick-lines tile's two
    ///     periods, and the payload's wallFace says it draws the edges and carries the edge tile's numbers and recipe,
    ///     beside the brick-lines tile's own (which the game lens draws). The same art drawing the brick-lines tile
    ///     (<see cref="TravelsSceneWallFace.WithoutEdges" />) says brick-lines with no edge object, as the control.
    ///     Catches the texts of the brick-lines tile left on an edge face (found on the 044x export: "columns 87 to
    ///     143" beside a picture of columns 72 to 136).
    /// </summary>
    [Fact]
    public void AnEdgeFlattenedFace_IsDescribedAsTheEdgeTile()
    {
        var token = TestContext.Current.CancellationToken;
        var pictures = TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
        var cut = TravelsSceneArt.Cut(pictures, 2);
        var face = TravelsSceneArt.MakeWallFace(pictures, cut.Wall, TravelsSceneWallFaceKind.Flattened);
        Assert.True(face.Edges is not null, "No edge-flattened tile: " + face.EdgesRefusal);
        var edges = face.Edges;
        Assert.NotNull(edges);
        var brick = face.Flat;
        Assert.NotNull(brick);

        var document = TravelsSceneDocuments.Build(StormholdInputs(cut.WithWallFace(face)), token);
        var control = TravelsSceneDocuments.Build(StormholdInputs(cut.WithWallFace(face.WithoutEdges())), token);

        var reason = document.Images[0].Source?.Derivation?.Reason;
        Assert.NotNull(reason);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"columns {edges.FreeFirst} to {edges.FreeLast}, flattened by this app between its own top and bottom " +
            $"edges, one brick period of it"), reason, StringComparison.Ordinal);
        Assert.DoesNotContain("two brick periods", reason, StringComparison.Ordinal);
        var geometry = Text(document, 1);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"; the wall tile, one brick period of the game's side wall flattened by this app between its own top " +
            $"and bottom edges ({StormholdSheet} columns {edges.FreeFirst} to {edges.FreeLast}; diagnostic " +
            $"bmt.travels.flattened-wall)"), geometry, StringComparison.Ordinal);
        Assert.DoesNotContain("two brick periods", geometry, StringComparison.Ordinal);
        var wallFace = RowPayload(document)["wallFace"]!;
        Assert.Equal("edges", wallFace["draws"]!.GetValue<string>());
        Assert.Equal("bmt.travels.edge-flattened-side-wall/2", wallFace["edges"]!["recipe"]!.GetValue<string>());
        Assert.Equal(edges.BorderTop, wallFace["edges"]!["border"]![0]!.GetValue<int>());
        Assert.Equal(edges.BorderBottom, wallFace["edges"]!["border"]![1]!.GetValue<int>());
        Assert.Equal(edges.FreeFirst, wallFace["edges"]!["free"]![0]!.GetValue<int>());
        Assert.Equal(edges.FreeLast, wallFace["edges"]!["free"]![1]!.GetValue<int>());
        Assert.Equal(edges.Period, wallFace["edges"]!["period"]!.GetValue<int>());
        Assert.Equal(brick.CutFirst, wallFace["cut"]![0]!.GetValue<int>());

        var controlFace = RowPayload(control)["wallFace"]!;
        Assert.Equal("brick-lines", controlFace["draws"]!.GetValue<string>());
        Assert.Null(controlFace["edges"]);
        Assert.Contains("two brick periods", Text(control, 1), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A refused brick flattening is stated in the document, which is otherwise the cut face's: Stormhold over the
    ///     plain pictures, given the brick rule, draws its strip two cells ahead (image 0 "wall tile (newwallsnok.png
    ///     x 18-35, y 9-147)", masked by its one transparent texel), its image's reason ends with the refusal, the
    ///     payload's wallFace is the cut (piece 1) with the refusal as <c>flattening</c>, the geometry text keeps the
    ///     cut among the decoded parts and the count's reason, and the three diagnostics stay three. Catches a refusal
    ///     left unsaid and a refused face described as flattened.
    /// </summary>
    [Fact]
    public void ARefusedFlattening_IsStatedInTheDocument()
    {
        var art = Flattened(TravelsSceneTestPictures.Stormhold(), 2);

        var document = TravelsSceneDocuments.Build(StormholdInputs(art), TestContext.Current.CancellationToken);

        var image = document.Images[0];
        Assert.Equal("wall tile (newwallsnok.png x 18-35, y 9-147)", image.Name);
        Assert.Equal("bmt.travels.picture-cut/1", image.Source?.Derivation?.Recipe);
        Assert.Equal("the game draws these columns of the sheet as the front face two cells ahead; not flattened: " +
                     StormholdRefusal, image.Source?.Derivation?.Reason);
        Assert.Equal(SceneAlphaMode.Mask, document.Materials[0].AlphaMode);
        var wallFace = RowPayload(document)["wallFace"]!;
        Assert.Equal("cut", wallFace["kind"]!.GetValue<string>());
        Assert.Equal(1, wallFace["piece"]!.GetValue<int>());
        Assert.Equal(18, wallFace["x"]!.GetValue<int>());
        Assert.Equal(StormholdRefusal, wallFace["flattening"]!.GetValue<string>());
        var geometry = Text(document, 1);
        Assert.Contains("and, cut from the install's own pictures, the wall tile (newwallsnok.png columns 18 to 35, " +
                        "rows 9 to 147, the front face 2 cells ahead). ", geometry, StringComparison.Ordinal);
        Assert.Contains("(DERIVED, bmt.travels.wall-repeat/2), the number of 18-pixel columns the game's front face " +
                        "fills four cells ahead", geometry, StringComparison.Ordinal);
        Assert.Equal(CutCodes, document.Diagnostics.Select(static diagnostic => diagnostic.Code));
    }

    /// <summary>
    ///     The fade takes the picture drawn (design 3, SW-14): the flattened tile has at most 256 colors, so its faded
    ///     copy palettizes (the sheet's wall face material exists and nothing is unfaded); P is the evened tile's mean
    ///     brightness over B1, the plain sheet's (180, 60, 60) = 95.88, worked here over the tile's own bytes, and not
    ///     the tile as cut's; the brick face is not its own brightness reference, so its factor's divisor is P; the fog
    ///     diagnostic states that P and 1 / P to the first stop, without the far wall's claim of its own colors at the
    ///     third; the flattened-wall diagnostic stays last after the fog's; the faded document passes Shared's palette
    ///     light validation and its structural validation. Control that must keep the claim: Dawnstar's ice far wall
    ///     cut (P 0.5), whose fog text still says "so that it shows its own colors at" the third stop.
    /// </summary>
    [Fact]
    public void TheFade_TakesTheFlattenedPicture()
    {
        var token = TestContext.Current.CancellationToken;
        var pictures = TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
        var art = Flattened(pictures, 2);
        var face = art.WallFace;
        var tile = face.Flat;
        Assert.NotNull(tile);

        var fade = TravelsSceneFade.Build(pictures, [art], [NoCards], token);
        var sheet = fade.Sheet(art);

        Assert.InRange(DistinctColors(face.Rgba), 1, 256);
        var wallMaterial = sheet.WallFace;
        Assert.NotNull(wallMaterial);
        Assert.Empty(sheet.Unfaded);
        Assert.InRange(wallMaterial.Image.Palette.Length, 1, 256);
        Assert.StartsWith("fade/newwallsnok.png/", wallMaterial.TableId, StringComparison.Ordinal);
        var picture = sheet.Shade.WallFacePicture;
        Assert.Equal(MeanLuma(face.Rgba) / 95.88, picture, 1e-9);
        Assert.True(Math.Abs(MeanLuma(tile.RawRgba) / 95.88 - picture) > 0.01,
            "P would be the same from the tile as cut.");
        Assert.True(Math.Abs(picture - 1) > 1e-9,
            string.Create(CultureInfo.InvariantCulture, $"P is {picture}: the document states no clause for it."));
        Assert.False(sheet.Shade.WallFaceIsOwnReference);
        Assert.Equal(picture, sheet.Shade.WallFaceDivisor);

        var document = TravelsSceneDocuments.Build(StormholdInputs(art) with { Fade = sheet }, token);
        ScenePaletteLightValidation.Validate(document, id => id == fade.Environment.Id ? fade.Environment : null);
        SceneValidation.ValidateStructure(document, token);

        var fog = FogText(document);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"; the wall picture, the side wall flattened and evened, is {picture:0.###} times as bright as the face " +
            $"two cells ahead, so it is drawn at {1 / picture:0.###} times its colors to " +
            $"{TravelsSceneShade.NearStop:0} units. "), fog, StringComparison.Ordinal);
        Assert.DoesNotContain("so that it shows its own colors at", fog, StringComparison.Ordinal);
        Assert.Equal(TravelsSceneDocuments.FlattenedWallDiagnostic, document.Diagnostics[^1].Code);

        var ice = TravelsSceneTestPictures.Dawnstar(named: false);
        var iceCut = TravelsSceneArt.Cut(ice, 2);
        var iceArt = iceCut.WithWallFace(TravelsSceneArt.MakeWallFace(ice, iceCut.Wall, TravelsSceneWallFaceKind.Cut));
        var iceSheet = TravelsSceneFade.Build(ice, [iceArt], [NoCards], token).Sheet(iceArt);
        var iceDocument = TravelsSceneDocuments.Build(IceInputs(iceArt) with { Fade = iceSheet }, token);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"; the wall picture is drawn at 2 times its colors to {TravelsSceneShade.NearStop:0} units, so " +
                $"that it shows its own colors at {TravelsSceneShade.FarStop:0} units of depth"), FogText(iceDocument),
            StringComparison.Ordinal);
    }

    /// <summary>A map's art given the brick rule's face through the two seams, whatever the table names.</summary>
    /// <summary>
    ///     The art with the brick rule's face drawing the brick-lines tile (<see cref="TravelsSceneWallFace.WithoutEdges" />,
    ///     the picture the game lens reads): the tests of this class pin that tile; the edge-flattened picture free roam
    ///     draws has its own test (<see cref="TheBrickFace_DrawsTheEdgeFlattenedTile_AndKeepsTheBrickLinesTile" />).
    /// </summary>
    private static TravelsSceneArt Flattened(TravelsViewPictures pictures, int map)
    {
        var art = TravelsSceneArt.Cut(pictures, map);
        return art.WithWallFace(TravelsSceneArt.MakeWallFace(pictures, art.Wall, TravelsSceneWallFaceKind.Flattened)
            .WithoutEdges());
    }

    /// <summary>A flattened art's face against the tile the flattening gives for the same pictures.</summary>
    private static void AssertFlattened(TravelsSceneArt art, TravelsSceneSideWallTile tile, string sheet, int first,
        int last)
    {
        var face = art.WallFace;
        Assert.Equal(TravelsSceneWallFaceKind.Flattened, face.Kind);
        Assert.Equal(sheet, face.Picture);
        Assert.Null(face.Cut);
        Assert.Null(face.Ice);
        Assert.Null(face.Refusal);
        Assert.Equal(0, art.WallFacePiece);
        var flat = face.Flat;
        Assert.NotNull(flat);
        Assert.Equal((first, last), (flat.First, flat.Last));
        Assert.Equal((tile.Width, tile.Height), (face.Width, face.Height));
        Assert.True(face.Rgba.AsSpan().SequenceEqual(tile.Rgba), "The face is not the evened tile.");
        Assert.False(face.Rgba.AsSpan().SequenceEqual(tile.RawRgba), "The face is the tile as cut.");
        Assert.False(face.HasTransparency);
        for (var at = 3; at < face.Rgba.Length; at += 4)
        {
            Assert.Equal(255, (int)face.Rgba[at]);
        }

        Assert.InRange(DistinctColors(face.Rgba), 1, 256);
        Assert.Equal(tile.PictureSha256, face.PictureSha256);
        Assert.Equal(TravelsSceneLook.FlatWallRepeat, face.Repeat);
        Assert.Equal(TravelsSceneLook.FlatWallRepeat, art.Metrics.WallRepeat);
        Assert.Equal(tile.Width, art.Metrics.WallTileWidth);
    }

    /// <summary>The reason image 0 must give for a flattened brick tile, written here whole.</summary>
    private static string FlattenedReason(TravelsSceneSideWallTile tile)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"the game draws the sheet's side wall, columns {tile.First} to {tile.Last}, as the walls beside the " +
            $"corridor one to four cells away; two brick periods of it, columns {tile.CutFirst} to {tile.CutLast}, " +
            $"flattened by this app");
    }

    /// <summary>The text the flattened-wall diagnostic must hold for a brick tile, written here whole.</summary>
    private static string FlattenedText(TravelsSceneSideWallTile tile, int repeat)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Derived from the install's own art: the wall tile, the game's side wall (newwallsnok.png columns 72 to " +
            $"143, the pieces the game draws beside the corridor one to four cells away) flattened by this app: its " +
            $"brick lines meet at column {tile.PointX}, row {tile.PointY}; two brick periods, columns {tile.CutFirst} " +
            $"to {tile.CutLast}, cut from its near end; its darkening along the wall taken out by a fitted gain; drawn " +
            $"{(repeat == 1 ? "once" : repeat + " times")} a cell, near end at the left (bmt.travels.wall-face/2, " +
            $"bmt.travels.flattened-side-wall/1). Every texel is a pixel of the sheet scaled in brightness; with the " +
            $"fog off, and in a model export, the wall shows this evened tile, not the sheet's own pixels. The game " +
            $"draws no flat wall.");
    }

    /// <summary>Stormhold map 2 over fixture G with the outside that answers rock everywhere.</summary>
    private static TravelsSceneInputs StormholdInputs(TravelsSceneArt art)
    {
        return new TravelsSceneInputs(TravelsViewGame.Stormhold, 2, "Hall 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 10000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.RockEverywhere, art);
    }

    /// <summary>Dawnstar map 2 over fixture G and outside O.</summary>
    private static TravelsSceneInputs IceInputs(TravelsSceneArt art)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.FixtureOutside().Read, art);
    }

    /// <summary>The synthetic side wall with column 100 drawn on rows 61 to 65 only (the guard's notch).</summary>
    private static (byte, byte, byte, byte)? Notched(string name, int x, int y)
    {
        if (name != StormholdSheet || x != NotchColumn)
        {
            return TravelsSceneTestPictures.SideWall(name, x, y);
        }

        if (y is >= 61 and <= 65)
        {
            return TravelsSceneTestPictures.SideWall(name, x, y);
        }

        return (0, 0, 0, 0);
    }

    /// <summary>
    ///     The synthetic side wall with the reference strip (newwallsnok.png x 18 to 35) opaque black wherever the
    ///     pattern draws it (rows 9 to 147, but (35, 147)).
    /// </summary>
    private static (byte, byte, byte, byte)? BlackReferenceSideWall(string name, int x, int y)
    {
        if (name == StormholdSheet && x is >= 18 and <= 35 && y is >= 9 and <= 147 && !(x == 35 && y == 147))
        {
            return (0, 0, 0, 255);
        }

        return TravelsSceneTestPictures.SideWall(name, x, y);
    }

    /// <summary>The synthetic side wall mirrored: Stormhold column x drawn as column 215 - x.</summary>
    private static (byte, byte, byte, byte)? MirroredSideWall(string name, int x, int y)
    {
        if (name == StormholdSheet && x is >= 72 and <= 143)
        {
            return TravelsSceneTestPictures.SideWall(name, 215 - x, y);
        }

        return TravelsSceneTestPictures.SideWall(name, x, y);
    }

    /// <summary>A tile mirrored left to right.</summary>
    private static byte[] Mirrored(byte[] rgba, int width, int height)
    {
        var mirrored = new byte[rgba.Length];
        for (var oy = 0; oy < height; oy++)
        {
            for (var ox = 0; ox < width; ox++)
            {
                rgba.AsSpan(4 * (oy * width + width - 1 - ox), 4).CopyTo(mirrored.AsSpan(4 * (oy * width + ox)));
            }
        }

        return mirrored;
    }

    /// <summary>The mean 0.299 R + 0.587 G + 0.114 B over the opaque texels, worked here.</summary>
    private static double MeanLuma(byte[] rgba)
    {
        var sum = 0.0;
        var count = 0;
        for (var at = 0; at < rgba.Length; at += 4)
        {
            if (rgba[at + 3] == 0)
            {
                continue;
            }

            sum += 0.299 * rgba[at] + 0.587 * rgba[at + 1] + 0.114 * rgba[at + 2];
            count++;
        }

        return sum / count;
    }

    /// <summary>The distinct RGBA values of a picture.</summary>
    private static int DistinctColors(byte[] rgba)
    {
        var colors = new HashSet<uint>();
        for (var at = 0; at < rgba.Length; at += 4)
        {
            colors.Add(((uint)rgba[at] << 24) | ((uint)rgba[at + 1] << 16) | ((uint)rgba[at + 2] << 8) |
                       rgba[at + 3]);
        }

        return colors.Count;
    }

    private static void AssertCut(TravelsSceneCut? cut, string picture, int x, int y, int width, int height)
    {
        Assert.NotNull(cut);
        Assert.Equal(picture, cut.Picture);
        Assert.Equal((x, y, width, height), (cut.X, cut.Y, cut.Width, cut.Height));
    }

    private static JsonNode RowPayload(ModelDocument document)
    {
        var payload = JsonNode.Parse(Assert.Single(document.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }

    private static byte[] Payload(ModelDocument document, int image)
    {
        var payload = document.Images[image].Source?.Derivation?.Payload;
        Assert.NotNull(payload);
        return payload.CopyContent();
    }

    private static string Text(ModelDocument document, int diagnostic)
    {
        return document.Diagnostics[diagnostic].Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static string FogText(ModelDocument document)
    {
        var diagnostic = Assert.Single(document.Diagnostics,
            static candidate => candidate.Code == TravelsSceneFog.Diagnostic);
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }
}
