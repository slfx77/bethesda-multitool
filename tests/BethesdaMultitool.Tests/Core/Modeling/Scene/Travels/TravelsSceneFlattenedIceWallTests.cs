using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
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
///     The flattened ice wall in the 3D view's art, document and fade, and the per-sheet table (the wall tile design's
///     ice rule: TestOutput/mobile-20261111/TRAVELS-3D/walltex/design/DESIGN-ICE.md section 4.3, SC-1 to SC-8, with
///     RULINGS.md sections 7.5 and 8.2; SC-6, the Inspection row, is in <c>TravelsWorldFadeSourceTests</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>The table and the seams.</b> <see cref="WallFaceOf_NamesEachSheetsRule" /> is the one test that pins
///         which rule each sheet takes (<see cref="TravelsSceneArt.WallFaceOf" />). Every other test gives an art its
///         face through <see cref="TravelsSceneArt.MakeWallFace" /> and <see cref="TravelsSceneArt.WithWallFace" />, so
///         it holds whatever the table names.
///     </para>
///     <para>
///         <b>Pictures.</b> The plain Dawnstar pictures of <see cref="TravelsSceneTestPictures" /> hold nothing in the
///         side columns of <c>wallsi.png</c>, so the ice rule refuses them and the face keeps the far wall. Painted with
///         <see cref="TravelsSceneTestPictures.IceSideWall" /> (the notched synthetic side wall of
///         <c>TravelsSceneIceWallTests</c>, whose whole-wall share is under one half, drawn on <c>wallsi.png</c> 18
///         columns to the right), the ice flattens. Its numbers are not pinned here: these tests take the tile from
///         <see cref="TravelsSceneIceWall.Tile" /> and assert what the art, the document and the fade do with it. The
///         plain sheet's reference tile is (140, 60, 60) everywhere it is opaque, so B1 is 0.299 x 140 + 0.587 x 60 +
///         0.114 x 60 = 83.92, worked here.
///     </para>
///     <para>
///         <b>Documents.</b> Fixture G (<see cref="TravelsSceneGeometryTests" />) as Dawnstar map 2 and outside O: eight
///         walls, one closing face and one gate.
///     </para>
/// </remarks>
public sealed class TravelsSceneFlattenedIceWallTests
{
    private const string StormholdSheet = "newwallsnok.png";
    private const string TownSheet = "wallsr.png";
    private const string IceSheet = "wallsi.png";

    // The plain wallsi.png's reference tile, (140, 60, 60): 0.299 x 140 + 0.587 x 60 + 0.114 x 60.
    private const double PlainIceReference = 83.92;

    private const string IceRefusal = "wallsi.png: column 90 of the side wall (columns 90 to 161) holds no drawn pixel.";

    private static readonly TravelsPicture[] NoCards = [];

    // Read through fields, so that a test of the named choices is not a constant condition.
    private static readonly bool MirroredChoice = TravelsSceneIceWall.Mirrored;

    private static readonly int TilesPerCellChoice = TravelsSceneLook.IceWallTilesPerCell;

    private static readonly int IceWallRepeatChoice = TravelsSceneLook.IceWallRepeat;

    private static readonly Dictionary<string, string> NoneUnread = new(StringComparer.Ordinal);

    private static readonly TravelsMonsterRecord Bandit = new(2, 0, 2, 1, 2, "Bandit", (byte)7, (short)1);

    private static readonly TravelsChestRecord Chest = new(2, 0, 3, 1, 2, 1, 1, 12, "Iron Dagger", (short)1, 1);

    private static readonly string[] FlattenedCodes =
    [
        "bmt.travels.generated-map",
        "bmt.travels.geometry-assumed",
        "bmt.travels.derived-floor-ceiling",
        "bmt.travels.flattened-wall"
    ];

    /// <summary>
    ///     SC-1, the table: Stormhold's newwallsnok.png and Dawnstar's town wallsr.png draw their side walls by the brick
    ///     rule (Flattened; Stormhold since the owner's request of November 18, 2026), Dawnstar's ice wallsi.png its side
    ///     wall by the ice rule (FlattenedIce); any other sheet, a sheet of the other game and a name in other case are
    ///     Cut. The art follows the table: over pictures on which every sheet's rule would hold, Stormhold's maps and the
    ///     town draw the flattened brick with no refusal, the ice the flattened ice. The named choices: 2 brick tiles a
    ///     cell, 4 for a cut face, 2 ice tiles a cell as one mirrored pair, the rules /2. The one test a flipped table
    ///     entry moves. Catches the ice sent to the brick rule (refused there) or to the far wall, and Stormhold back on
    ///     its strip.
    /// </summary>
    [Fact]
    public void WallFaceOf_NamesEachSheetsRule()
    {
        Assert.Equal(TravelsSceneWallFaceKind.Flattened, TravelsSceneArt.WallFaceOf(TravelsViewGame.Stormhold, StormholdSheet));
        Assert.Equal(TravelsSceneWallFaceKind.Flattened, TravelsSceneArt.WallFaceOf(TravelsViewGame.Dawnstar, TownSheet));
        Assert.Equal(TravelsSceneWallFaceKind.FlattenedIce,
            TravelsSceneArt.WallFaceOf(TravelsViewGame.Dawnstar, IceSheet));
        Assert.Equal(TravelsSceneWallFaceKind.Cut, TravelsSceneArt.WallFaceOf(TravelsViewGame.Dawnstar, "gate.png"));
        Assert.Equal(TravelsSceneWallFaceKind.Cut, TravelsSceneArt.WallFaceOf(TravelsViewGame.Stormhold, TownSheet));
        Assert.Equal(TravelsSceneWallFaceKind.Cut, TravelsSceneArt.WallFaceOf(TravelsViewGame.Stormhold, IceSheet));
        Assert.Equal(TravelsSceneWallFaceKind.Cut, TravelsSceneArt.WallFaceOf(TravelsViewGame.Dawnstar, "WALLSI.PNG"));
        Assert.Equal(1, TravelsSceneLook.FlatWallRepeat);
        Assert.Equal(4, TravelsSceneLook.WallTileRepeat);
        Assert.Equal(2, TravelsSceneLook.IceWallTilesPerCell);
        Assert.Equal(1, TravelsSceneLook.IceWallRepeat);
        Assert.Equal("bmt.travels.wall-face/2", TravelsSceneArt.WallFaceRule);
        Assert.Equal("bmt.travels.wall-repeat/2", TravelsSceneLook.WallRepeatRule);

        var stormholdPictures =
            TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
        var stormhold = TravelsSceneArt.Cut(stormholdPictures, 2);
        var dawnstarPictures = TravelsSceneTestPictures.Dawnstar(named: false, change: BothDawnstarSheets);
        var town = TravelsSceneArt.Cut(dawnstarPictures, 1);
        var dungeon = TravelsSceneArt.Cut(dawnstarPictures, 2);

        Assert.Equal(TravelsSceneWallFaceKind.Flattened, stormhold.WallFace.Kind);
        Assert.Null(stormhold.WallFace.Refusal);

        // The brick face draws its edge-flattened tile, one brick period twice a cell (since November 20, 2026).
        Assert.Equal(TravelsSceneSideWall.TilePeriods * TravelsSceneLook.FlatWallRepeat, stormhold.Metrics.WallRepeat);
        Assert.Equal(TravelsSceneWallFaceKind.Flattened, town.WallFace.Kind);
        Assert.Equal(TravelsSceneWallFaceKind.FlattenedIce, dungeon.WallFace.Kind);
        Assert.Equal(TravelsSceneLook.IceWallRepeat, dungeon.Metrics.WallRepeat);
    }

    /// <summary>
    ///     SC-2: Dawnstar map 2 over the synthetic courseless side wall, given the ice rule: the face is the flattened
    ///     ice, no refusal, piece 0, its bytes the ice tile's picture (the tile followed by its mirror image), 2 W x H,
    ///     opaque, repeated once a cell; the metrics take that repeat and width, every other number the cut art's; the
    ///     town beside it draws the same face as over the plain pictures (the ice touches only wallsi.png). Catches the
    ///     tile drawn without its mirror, the pair repeated twice (four tiles a cell) and the metrics' width left at W.
    /// </summary>
    [Fact]
    public void TheIce_DrawsItsSideWallFlattened()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var cut = CutFace(pictures, 2);
        var art = IceArt(pictures, 2);
        var tile = TravelsSceneIceWall.Tile(pictures, TravelsViewGame.Dawnstar, IceSheet);
        var face = art.WallFace;

        Assert.Equal(TravelsSceneWallFaceKind.FlattenedIce, face.Kind);
        Assert.Equal(IceSheet, face.Picture);
        Assert.Null(face.Cut);
        Assert.Null(face.Flat);
        Assert.Null(face.Refusal);
        Assert.NotNull(face.Ice);
        Assert.Equal(0, art.WallFacePiece);
        Assert.True(tile.Mirrored, "The synthetic's picture is not the mirrored pair.");
        Assert.Equal((2 * tile.TileWidth, tile.Height), (face.Width, face.Height));
        Assert.True(face.Rgba.AsSpan().SequenceEqual(tile.Rgba), "The face is not the ice tile's picture.");
        Assert.False(face.HasTransparency);
        for (var at = 3; at < face.Rgba.Length; at += 4)
        {
            Assert.Equal(255, (int)face.Rgba[at]);
        }

        Assert.Equal(tile.PictureSha256, face.PictureSha256);
        Assert.Equal(1, face.Repeat);
        var expected = cut.Metrics with
        {
            WallTileWidth = 2 * tile.TileWidth,
            WallRepeat = 1
        };
        Assert.Equal(expected, art.Metrics);

        var town = TravelsSceneArt.Cut(pictures, 1);
        var plainTown = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(named: false), 1);
        Assert.Equal(plainTown.WallFace.Kind, town.WallFace.Kind);
        Assert.True(town.WallFace.Rgba.AsSpan().SequenceEqual(plainTown.WallFace.Rgba),
            "The ice changed the town's wall face.");
    }

    /// <summary>
    ///     SC-3: a sheet the ice rule refuses keeps the game's far wall, the art is still made, and the face keeps the
    ///     refusal in the rule's own words: the plain pictures (no drawn pixel in the first side column): the far wall
    ///     wallsi.png x 72-89, y 30-93, piece 3, repeated 4 times, the refusal whole. The town's synthetic brick side wall
    ///     given the ice rule is refused as art that draws courses (its sentence's start and end), and the courseless
    ///     ice given the brick rule is refused by the brick rule's guard: each rule refuses the other's art. Catches a
    ///     refusal that throws out of the art, a refusal left unsaid, and one rule taking the other's art.
    /// </summary>
    [Fact]
    public void ARefusedIce_KeepsTheFarWall_AndSaysWhy()
    {
        var plain = TravelsSceneTestPictures.Dawnstar(named: false);
        var refused = IceArt(plain, 2);
        var face = refused.WallFace;

        Assert.Equal(TravelsSceneWallFaceKind.Cut, face.Kind);
        AssertCut(face.Cut, IceSheet, 72, 30, 18, 64);
        Assert.Equal(TravelsSceneArt.FarWallPiece, refused.WallFacePiece);
        Assert.Equal(TravelsSceneLook.WallTileRepeat, refused.Metrics.WallRepeat);
        Assert.Equal(IceRefusal, face.Refusal);
        Assert.Null(face.Ice);

        var townPictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.SideWall);
        var townCut = TravelsSceneArt.Cut(townPictures, 1);
        var townIce = TravelsSceneArt.MakeWallFace(townPictures, townCut.Wall, TravelsSceneWallFaceKind.FlattenedIce);
        Assert.Equal(TravelsSceneWallFaceKind.Cut, townIce.Kind);
        AssertCut(townIce.Cut, TownSheet, 72, 31, 18, 64);
        var courses = townIce.Refusal;
        Assert.NotNull(courses);
        Assert.StartsWith("wallsr.png: the side wall (columns 90 to 161) seen from its brick point (", courses,
            StringComparison.Ordinal);
        Assert.EndsWith(" one half or more, so its art draws brick courses: it takes the brick rule, not the ice rule.",
            courses, StringComparison.Ordinal);

        var icePictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var iceCut = TravelsSceneArt.Cut(icePictures, 2);
        var iceBrick = TravelsSceneArt.MakeWallFace(icePictures, iceCut.Wall, TravelsSceneWallFaceKind.Flattened);
        Assert.Equal(TravelsSceneWallFaceKind.Cut, iceBrick.Kind);
        AssertCut(iceBrick.Cut, IceSheet, 72, 30, 18, 64);
        var guard = iceBrick.Refusal;
        Assert.NotNull(guard);
        Assert.StartsWith("wallsi.png: the side wall (columns 90 to 161) seen from its point (", guard,
            StringComparison.Ordinal);
        Assert.EndsWith(" of the span of its fitted edges, under one half, so its art is not flattened.", guard,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     SC-4: the document of a flattened ice face states it. Image 0 is named after its cut "with its mirror image",
    ///     container bmt.travels.flattened-ice-wall, recipe bmt.travels.flattened-ice-wall/1, its reason whole; its PNG
    ///     decodes to the face's bytes, the pair, which differ from the tile twice (so the fixture can see a missing
    ///     mirror); material 0 opaque; every wall quad has uv (0, 1) (1, 1) (1, 0) (0, 0); the payload's wallFace holds
    ///     the ice's numbers, its ratio to the face two cells ahead (stated, its reference "own") and the rule, the
    ///     wallRepeat 1 with rule /2; the geometry text keeps the gate under Decoded but not the wall tile, names the ice
    ///     wall under Derived and says the tile and its mirror image repeat once, never "1 times", "one brick period" or
    ///     "evened"; the flattened-wall diagnostic comes last, its text whole. On the carded and faded map every
    ///     diagnostic stays within Shared's 2,048 characters. Catches the brick texts on ice, "1 times", the tile as
    ///     the payload, a masked material and the far end at u = 0.
    /// </summary>
    [Fact]
    public void TheDocument_StatesTheFlattenedIce()
    {
        var token = TestContext.Current.CancellationToken;
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var art = IceArt(pictures, 2);
        var face = art.WallFace;
        var ice = face.Ice;
        Assert.NotNull(ice);

        var document = TravelsSceneDocuments.Build(IceInputs(art), token);

        var image = document.Images[0];
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"wall tile (wallsi.png x {ice.CutFirst}-{ice.CutLast}, flattened, with its mirror image)"), image.Name);
        var source = image.Source;
        Assert.NotNull(source);
        Assert.Equal(SceneImageOrigin.Derived, source.Origin);
        Assert.Equal("bmt.travels.flattened-ice-wall", source.Container);
        Assert.NotNull(source.Derivation);
        Assert.Equal("bmt.travels.flattened-ice-wall/1", source.Derivation.Recipe);
        Assert.Equal(IceReason(ice), source.Derivation.Reason);
        var decoded = PngImageDecoder.Decode(Payload(document, 0));
        Assert.Equal((face.Width, face.Height), (decoded.Width, decoded.Height));
        Assert.True(decoded.Pixels.AsSpan().SequenceEqual(face.Rgba), "Image 0 is not the ice tile's picture.");
        Assert.False(Twice(ice.TileRgba, ice.TileWidth, ice.Height).AsSpan().SequenceEqual(face.Rgba),
            "The tile twice equals its pair, so a missing mirror would pass.");
        Assert.Equal(SceneAlphaMode.Opaque, document.Materials[0].AlphaMode);

        var walls = document.Meshes[0].Primitives[0];
        Assert.Equal("walls", walls.Name);
        Assert.Equal(32, walls.Vertices.Count);
        for (var at = 0; at < walls.Vertices.Count; at += 4)
        {
            Assert.Equal(new Vector2(0, 1), walls.Vertices[at].TexCoord);
            Assert.Equal(new Vector2(1, 1), walls.Vertices[at + 1].TexCoord);
            Assert.Equal(new Vector2(1, 0), walls.Vertices[at + 2].TexCoord);
            Assert.Equal(new Vector2(0, 0), walls.Vertices[at + 3].TexCoord);
        }

        var payload = RowPayload(document);
        var wallFace = payload["wallFace"]!;
        Assert.Equal("flattened-ice", wallFace["kind"]!.GetValue<string>());
        Assert.Equal(IceSheet, wallFace["picture"]!.GetValue<string>());
        Assert.Equal(90, wallFace["columns"]![0]!.GetValue<int>());
        Assert.Equal(161, wallFace["columns"]![1]!.GetValue<int>());
        Assert.Equal(ice.EdgeColumn, wallFace["edgePoint"]![0]!.GetValue<double>());
        Assert.Equal(ice.EdgeRow, wallFace["edgePoint"]![1]!.GetValue<double>());
        Assert.Equal(ice.DNear, wallFace["distances"]![0]!.GetValue<double>());
        Assert.Equal(ice.DFar, wallFace["distances"]![1]!.GetValue<double>());
        Assert.Equal(ice.BrickPointX, wallFace["brickPoint"]![0]!.GetValue<int>());
        Assert.Equal(ice.BrickShare, wallFace["brickShare"]!.GetValue<double>());
        Assert.Equal(0.25, wallFace["tileShare"]!.GetValue<double>());
        Assert.Equal(ice.CutFirst, wallFace["cut"]![0]!.GetValue<int>());
        Assert.Equal(ice.CutLast, wallFace["cut"]![1]!.GetValue<int>());
        Assert.Equal(ice.TileWidth, wallFace["tileWidth"]!.GetValue<int>());
        Assert.True(wallFace["mirrored"]!.GetValue<bool>());
        Assert.Equal(2 * ice.TileWidth, wallFace["width"]!.GetValue<int>());
        Assert.Equal(ice.Height, wallFace["height"]!.GetValue<int>());
        Assert.False(wallFace["transparent"]!.GetValue<bool>());
        Assert.Equal(MeanLuma(face.Rgba) / PlainIceReference, wallFace["brightnessRatio"]!.GetValue<double>(), 1e-9);
        Assert.Equal("own", wallFace["brightnessReference"]!.GetValue<string>());
        Assert.Equal("bmt.travels.flattened-ice-wall/1", wallFace["recipe"]!.GetValue<string>());
        Assert.Equal("bmt.travels.wall-face/2", wallFace["rule"]!.GetValue<string>());
        Assert.Equal(1, payload["wallRepeat"]!["value"]!.GetValue<int>());
        Assert.Equal("bmt.travels.wall-repeat/2", payload["wallRepeat"]!["rule"]!.GetValue<string>());
        Assert.Equal(0, payload["wall"]!["x"]!.GetValue<int>());

        var geometry = Text(document, 1);
        Assert.Contains("Decoded: the cells (a cell with the rock bit is solid, every other cell is floor) and, cut " +
                        "from the install's own pictures, the gate (gate.png columns 0 to 35", geometry,
            StringComparison.Ordinal);
        Assert.DoesNotContain("the front face 4 cells ahead)", geometry, StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"; the wall tile, the ice side wall flattened by this app (wallsi.png columns {ice.CutFirst} to " +
                $"{ice.CutLast}; diagnostic bmt.travels.flattened-wall). "), geometry, StringComparison.Ordinal);
        Assert.Contains("Approximate: the wall tile, followed by its mirror image, repeats once across a cell face " +
                        "(DERIVED, bmt.travels.wall-repeat/2), a presentation choice: the art cannot tell the wall's " +
                        "length; ", geometry, StringComparison.Ordinal);
        Assert.DoesNotContain("repeats 1 times", geometry, StringComparison.Ordinal);
        Assert.DoesNotContain("one brick period", geometry, StringComparison.Ordinal);
        Assert.DoesNotContain("evened", geometry, StringComparison.Ordinal);

        Assert.Equal(FlattenedCodes, document.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Equal(IceText(ice), Text(document, 3));

        var bandit = Few("ban_male_mid.png", 6, 8, true, 30);
        var chest = Few("chestmidclosed.png", 5, 4, false, 31);
        TravelsPicture[] cardPictures = [bandit, chest];
        var fade = TravelsSceneFade.Build(pictures, [art], [cardPictures], token);
        var carded = TravelsSceneDocuments.Build(IceInputs(art) with
        {
            Cards = Cards(bandit, chest),
            Fade = fade.Sheet(art)
        }, token);
        Assert.Equal(TravelsSceneDocuments.FlattenedWallDiagnostic, carded.Diagnostics[^1].Code);
        for (var index = 0; index < carded.Diagnostics.Count; index++)
        {
            var text = Text(carded, index);
            Assert.True(text.Length <= 2048,
                $"{carded.Diagnostics[index].Code} holds {text.Length} characters, over 2048.");
        }
    }

    /// <summary>
    ///     SC-5 (RULINGS.md 8.2): the fade takes the ice pair, and the ice face is its own brightness reference. P is the
    ///     pair's brightness over B1, worked here, and is far from 1 on this fixture; the shade marks the face as its own
    ///     reference, so the divisor of its factor is exactly 1 and the factor at the first stop is exactly 1; the faded
    ///     wall face's table is the table of divisor 1, not of P; the fog clause says the picture is drawn at its own
    ///     colors to the first stop and states P as a ratio not applied, with neither the far wall's claim nor "evened";
    ///     the payload states the same P; the faded document passes Shared's palette light and structural validation.
    ///     Control: the refused ice (the far wall cut) keeps the divisor P, 0.5, a factor of 2 at the first stop, its
    ///     table of P and its clause "so that it shows its own colors at" the third stop. Catches P applied to the ice
    ///     face, the divisor 1 applied to a cut face, and the far wall's clause on the ice.
    /// </summary>
    [Fact]
    public void TheFade_TakesTheIcePair()
    {
        var token = TestContext.Current.CancellationToken;
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var art = IceArt(pictures, 2);
        var fade = TravelsSceneFade.Build(pictures, [art], [NoCards], token);
        var sheet = fade.Sheet(art);
        var shade = sheet.Shade;
        var picture = shade.WallFacePicture;

        Assert.Equal(MeanLuma(art.WallFace.Rgba) / PlainIceReference, picture, 1e-9);
        Assert.True(Math.Abs(picture - 1) > 0.01,
            string.Create(CultureInfo.InvariantCulture, $"P is {picture}: the fixture cannot tell 1 from P."));
        Assert.True(shade.WallFaceIsOwnReference, "The ice face is not its own brightness reference.");
        Assert.Equal(1.0, shade.WallFaceDivisor);
        Assert.Equal(1.0, shade.Level(TravelsSceneShade.NearStop) / shade.WallFaceDivisor);
        Assert.Empty(sheet.Unfaded);
        var material = sheet.WallFace;
        Assert.NotNull(material);
        Assert.Equal(TableIdOf(material, shade, 1.0), material.TableId);
        Assert.NotEqual(TableIdOf(material, shade, picture), material.TableId);

        var document = TravelsSceneDocuments.Build(IceInputs(art) with { Fade = sheet }, token);
        ScenePaletteLightValidation.Validate(document, id => id == fade.Environment.Id ? fade.Environment : null);
        SceneValidation.ValidateStructure(document, token);
        var fog = FogText(document);
        Assert.Contains(IceClause(picture) + ". With the camera tilted", fog, StringComparison.Ordinal);
        Assert.DoesNotContain("so that it shows its own colors at", fog, StringComparison.Ordinal);
        Assert.DoesNotContain("evened", fog, StringComparison.Ordinal);
        Assert.Equal(TravelsSceneDocuments.FlattenedWallDiagnostic, document.Diagnostics[^1].Code);
        var payload = RowPayload(document);
        Assert.Equal(picture, payload["wallFace"]!["brightnessRatio"]!.GetValue<double>(), 1e-12);
        Assert.Equal(picture, payload["fog"]!["wallFacePicture"]!.GetValue<double>());

        var plain = TravelsSceneTestPictures.Dawnstar(named: false);
        var refused = IceArt(plain, 2);
        Assert.Equal(TravelsSceneWallFaceKind.Cut, refused.WallFace.Kind);
        var refusedFade = TravelsSceneFade.Build(plain, [refused], [NoCards], token);
        var refusedSheet = refusedFade.Sheet(refused);
        var refusedShade = refusedSheet.Shade;
        Assert.False(refusedShade.WallFaceIsOwnReference);
        Assert.Equal(0.5, refusedShade.WallFacePicture, 1e-12);
        Assert.Equal(refusedShade.WallFacePicture, refusedShade.WallFaceDivisor);
        Assert.Equal(2.0, refusedShade.Level(TravelsSceneShade.NearStop) / refusedShade.WallFaceDivisor, 1e-9);
        var refusedMaterial = refusedSheet.WallFace;
        Assert.NotNull(refusedMaterial);
        Assert.Equal(TableIdOf(refusedMaterial, refusedShade, refusedShade.WallFacePicture), refusedMaterial.TableId);
        var refusedDocument = TravelsSceneDocuments.Build(IceInputs(refused) with { Fade = refusedSheet }, token);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"; the wall picture is drawn at 2 times its colors to {TravelsSceneShade.NearStop:0} units, so " +
                $"that it shows its own colors at {TravelsSceneShade.FarStop:0} units of depth"),
            FogText(refusedDocument), StringComparison.Ordinal);
    }

    /// <summary>
    ///     SC-7: the ice's repeat is whole. With the mirrored pair the tiles a cell are even and the repeat is half of
    ///     them; without it the repeat is the tiles a cell; either way at least 1. Catches the near half once a cell,
    ///     every other mirrored (row (c) of the previews), set by the two constants alone: half a pair a cell, a
    ///     fractional repeat the geometry cannot draw.
    /// </summary>
    [Fact]
    public void TheIceRepeat_IsWhole()
    {
        var expected = TilesPerCellChoice;
        if (MirroredChoice)
        {
            Assert.Equal(0, TilesPerCellChoice % 2);
            expected = TilesPerCellChoice / 2;
        }

        Assert.Equal(expected, IceWallRepeatChoice);
        Assert.InRange(IceWallRepeatChoice, 1, int.MaxValue);
    }

    /// <summary>
    ///     The cost of the face (the flattening runs once per sheet of one pictures store, and only when a reader asks):
    ///     maps 2 and 3 of the synthetic ice are cut without their face being made; the ice rule's face of map 2's art
    ///     and of map 3's, made through the seam, is one instance, and so is the face each art reads when the table
    ///     sends the ice to that rule; the same pictures read again (another store) give another instance of equal
    ///     bytes. Reading an art's metrics makes its face. Catches a flattening run per map and an art that makes its
    ///     face when it is cut.
    /// </summary>
    [Fact]
    public void OneSheet_FlattensOncePerPicturesStore()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var two = TravelsSceneArt.Cut(pictures, 2);
        var three = TravelsSceneArt.Cut(pictures, 3);
        Assert.False(two.IsWallFaceMade, "Map 2's art made its face when it was cut.");
        Assert.False(three.IsWallFaceMade, "Map 3's art made its face when it was cut.");

        var twoIce = TravelsSceneArt.MakeWallFace(pictures, two.Wall, TravelsSceneWallFaceKind.FlattenedIce);
        var threeIce = TravelsSceneArt.MakeWallFace(pictures, three.Wall, TravelsSceneWallFaceKind.FlattenedIce);
        Assert.NotNull(twoIce.Ice);
        Assert.Same(twoIce, threeIce);
        if (TravelsSceneArt.WallFaceOf(TravelsViewGame.Dawnstar, IceSheet) == TravelsSceneWallFaceKind.FlattenedIce)
        {
            Assert.Same(twoIce, two.WallFace);
            Assert.Same(twoIce, three.WallFace);
        }

        var again = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var otherIce = TravelsSceneArt.MakeWallFace(again, TravelsSceneArt.Cut(again, 2).Wall,
            TravelsSceneWallFaceKind.FlattenedIce);
        Assert.NotSame(twoIce, otherIce);
        Assert.True(twoIce.Rgba.AsSpan().SequenceEqual(otherIce.Rgba), "Two stores flattened the ice differently.");

        var four = TravelsSceneArt.Cut(pictures, 4);
        _ = four.Metrics;
        Assert.True(four.IsWallFaceMade, "Reading the metrics did not make the face.");
    }

    /// <summary>
    ///     SC-8: an art given a face carries the face's repeat and width in its metrics and nothing else changes: the
    ///     ice face gives (W 2 W, repeat 1) over the cut art's numbers, the cut face given back gives the plain art's
    ///     metrics again. A face of another sheet and an undefined kind are refused. Catches the metrics disagreeing
    ///     with the face.
    /// </summary>
    [Fact]
    public void WithWallFace_KeepsTheMetricsWithTheFace()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false, change: TravelsSceneTestPictures.IceSideWall);
        var art = TravelsSceneArt.Cut(pictures, 2);
        var plain = TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(named: false), 2);
        var iceFace = TravelsSceneArt.MakeWallFace(pictures, art.Wall, TravelsSceneWallFaceKind.FlattenedIce);
        var cutFace = TravelsSceneArt.MakeWallFace(pictures, art.Wall, TravelsSceneWallFaceKind.Cut);

        var withIce = art.WithWallFace(iceFace);
        var withCut = withIce.WithWallFace(cutFace);

        Assert.Same(iceFace, withIce.WallFace);
        var expected = plain.Metrics with
        {
            WallTileWidth = iceFace.Width,
            WallRepeat = iceFace.Repeat
        };
        Assert.Equal(expected, withIce.Metrics);
        Assert.Same(cutFace, withCut.WallFace);
        Assert.Equal(plain.Metrics, withCut.Metrics);
        Assert.Null(cutFace.Refusal);
        Assert.Same(art.Wall, withCut.Wall);

        var town = TravelsSceneArt.Cut(pictures, 1);
        Assert.Throws<ArgumentException>("face", () => art.WithWallFace(town.WallFace));
        Assert.Throws<ArgumentOutOfRangeException>("kind",
            () => TravelsSceneArt.MakeWallFace(pictures, art.Wall, (TravelsSceneWallFaceKind)7));
    }

    /// <summary>A map's art given the cut face through the two seams.</summary>
    private static TravelsSceneArt CutFace(TravelsViewPictures pictures, int map)
    {
        var art = TravelsSceneArt.Cut(pictures, map);
        return art.WithWallFace(TravelsSceneArt.MakeWallFace(pictures, art.Wall, TravelsSceneWallFaceKind.Cut));
    }

    /// <summary>A map's art given the ice rule's face through the two seams, whatever the table names.</summary>
    private static TravelsSceneArt IceArt(TravelsViewPictures pictures, int map)
    {
        var art = TravelsSceneArt.Cut(pictures, map);
        return art.WithWallFace(
            TravelsSceneArt.MakeWallFace(pictures, art.Wall, TravelsSceneWallFaceKind.FlattenedIce));
    }

    /// <summary>The town's synthetic brick side wall and the ice's synthetic courseless side wall together.</summary>
    private static (byte, byte, byte, byte)? BothDawnstarSheets(string name, int x, int y)
    {
        return TravelsSceneTestPictures.SideWall(name, x, y) ?? TravelsSceneTestPictures.IceSideWall(name, x, y);
    }

    /// <summary>The reason image 0 must give for a flattened ice tile, written here whole.</summary>
    private static string IceReason(TravelsSceneIceWallTile ice)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"the game draws the sheet's side wall, columns {ice.First} to {ice.Last}, as the walls beside the " +
            $"corridor one to four cells away; the ice draws no brick courses, so the near 0.25 of its length, " +
            $"columns {ice.CutFirst} to {ice.CutLast}, is flattened by this app between its own top and bottom " +
            $"edges, followed by its mirror image");
    }

    /// <summary>The text the flattened-wall diagnostic must hold for an ice tile, written here whole.</summary>
    private static string IceText(TravelsSceneIceWallTile ice)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Derived from the install's own art: the wall tile, the game's side wall (wallsi.png columns 90 to 161, " +
            $"the pieces the game draws beside the corridor one to four cells away) flattened by this app: the ice " +
            $"draws no brick courses, so its fitted top and bottom edges straighten it; they meet at column " +
            $"{ice.EdgeColumn:0.###}, row {ice.EdgeRow:0.###}; each column's drawn rows are spread over the tile's " +
            $"height, and columns are spaced so that equal steps along the wall are equal ratios of the distance to " +
            $"that point; the near 0.25 of its length, columns {ice.CutFirst} to {ice.CutLast}, followed by its " +
            $"mirror image, drawn once a cell, near end at the left (bmt.travels.wall-face/2, " +
            $"bmt.travels.flattened-ice-wall/1). Every texel is a pixel of the sheet, its color unchanged. The game " +
            $"draws no flat wall.");
    }

    /// <summary>The fog clause of a flattened ice face (RULINGS.md 8.3), written here whole.</summary>
    private static string IceClause(double picture)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"; the wall picture, the ice side wall flattened with the sheet's own colors, is drawn at its own colors " +
            $"to {TravelsSceneShade.NearStop:0} units (it is {picture:0.###} times as bright as the face two cells " +
            $"ahead; that ratio is stated, not applied)");
    }

    /// <summary>Dawnstar map 2 over fixture G and outside O.</summary>
    private static TravelsSceneInputs IceInputs(TravelsSceneArt art)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.FixtureOutside().Read, art);
    }

    /// <summary>The bandit's card and the chest's, as a new game places them in map 2 (as TravelsSceneFadeTests).</summary>
    private static TravelsSceneCardSet Cards(TravelsPicture bandit, TravelsPicture chest)
    {
        var objects = new TravelsMapObjects(2, TravelsObjectState.NewGame, [Bandit], [Chest], [], null,
            new TravelsObjectProvenance("dawnstar.objects.1", 58, 5, null));
        return TravelsSceneCards.For(objects, TravelsObjectArt.Dawnstar, new TravelsObjectPictures([bandit, chest]),
            NoneUnread);
    }

    /// <summary>
    ///     A picture of three colors, (40 + 50 k, tag, 10 k) with k = (u + v) mod 3, its pixel (0, 0) transparent when
    ///     keyed (as TravelsSceneFadeTests).
    /// </summary>
    private static TravelsPicture Few(string name, int width, int height, bool keyed, byte tag)
    {
        var rgba = new byte[4 * width * height];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                if (keyed && u == 0 && v == 0)
                {
                    continue;
                }

                var at = 4 * (v * width + u);
                var k = (u + v) % 3;
                rgba[at] = (byte)(40 + 50 * k);
                rgba[at + 1] = tag;
                rgba[at + 2] = (byte)(10 * k);
                rgba[at + 3] = 255;
            }
        }

        return new TravelsPicture(name, width, height, rgba);
    }

    /// <summary>A tile repeated twice side by side, the wrong reading of the pair.</summary>
    private static byte[] Twice(byte[] rgba, int width, int height)
    {
        var twice = new byte[2 * rgba.Length];
        for (var oy = 0; oy < height; oy++)
        {
            for (var copy = 0; copy < 2; copy++)
            {
                rgba.AsSpan(4 * oy * width, 4 * width).CopyTo(twice.AsSpan(4 * (oy * 2 * width + copy * width)));
            }
        }

        return twice;
    }

    /// <summary>
    ///     The table id a faded surface takes when its codes are built over a divisor: the sheet, 16 hex of the image
    ///     digest and 16 hex of the codes' SHA-256 (as TravelsSceneFadeTests).
    /// </summary>
    private static string TableIdOf(TravelsSceneFadeMaterial part, TravelsSceneShade shade, double divisor)
    {
        var codes = TravelsSceneFadeTable.Codes(part.Image.Palette, part.Image.TransparentIndex, shade, divisor);
        return "fade/" + shade.Sheet + "/" + part.Image.Sha256[..16] + "/" +
               Convert.ToHexStringLower(SHA256.HashData(codes))[..16];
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
