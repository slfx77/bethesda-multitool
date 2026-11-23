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
///     The model document of fixture G (<see cref="TravelsSceneGeometryTests" />) as Dawnstar map 2 over the synthetic
///     pictures (<see cref="TravelsSceneTestPictures" />): wall height 131, the wall face the far wall (D9, 18 x 64,
///     its repeat 4 by the rule), every other cut 36 texels wide, the floor and ceiling tiles 36 x 108, the gate from
///     Y 3 to 131.
/// </summary>
public sealed class TravelsSceneDocumentsTests
{
    // The ice rule's refusal of the plain pictures, which hold no side wall (the side wall's own words).
    private const string IceRefusal = "wallsi.png: column 90 of the side wall (columns 90 to 161) holds no drawn pixel.";

    private static readonly int[] RootNodes = [0];

    private static readonly int[] RootChildren = [1, 2, 3];

    private static readonly int[] WallIndicesStart = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7];

    private static readonly string[] NodeNames =
        ["Dungeon 2", "Dungeon 2 walls", "Dungeon 2 floor (derived tile)", "Dungeon 2 ceiling (derived tile)"];

    private static readonly string[] LayerIds =
        ["scene.lights", "scene.markers", "scene.collision", "scene.editor", "scene.terrain", "scene.ceilings"];

    private static readonly string[] LayerLabels =
    [
        "lights",
        "markers",
        "collision",
        "editor",
        "terrain: the floor, a derived tile",
        "ceilings: a derived tile"
    ];

    private static readonly bool[] LayerDefaults = [false, false, false, false, false, true];

    private static readonly int[] FloorMembers = [2];

    private static readonly int[] CeilingMembers = [3];

    private static readonly string[] ImageNames =
    [
        "wall tile (wallsi.png x 72-89, y 30-93)",
        "closing face (floorIce.png x 0-35, y 10-140)",
        "floor tile (floorIce.png y 108-140, unprojected)",
        "ceiling tile (floorIce.png y 10-20, unprojected)",
        "gate (gate.png x 0-35, y 2-129)"
    ];

    private static readonly string[] ImageRecipes =
    [
        "bmt.travels.picture-cut/1",
        "bmt.travels.picture-cut/1",
        "bmt.travels.background-unprojected-evened/2",
        "bmt.travels.background-unprojected-evened/2",
        "bmt.travels.picture-cut/1"
    ];

    private static readonly SceneAlphaMode[] AlphaModes =
    [
        SceneAlphaMode.Opaque,
        SceneAlphaMode.Opaque,
        SceneAlphaMode.Opaque,
        SceneAlphaMode.Opaque,
        SceneAlphaMode.Opaque
    ];

    private static readonly string[] DiagnosticCodes =
        ["bmt.travels.generated-map", "bmt.travels.geometry-assumed", "bmt.travels.derived-floor-ceiling"];

    private static readonly string[] RockOnlyPrimitives = ["walls"];

    /// <summary>
    ///     Format, nodes, meshes and indices: format <c>bmt.travels.generated</c>; name and scene "Dungeon 2" with root
    ///     [0]; node 0 the map (children 1 to 3, no mesh), nodes 1 to 3 meshes 0 to 2; mesh 0 holds "walls" (material 0,
    ///     8 quads: 32 vertices, 48 indices), the closing faces (material 1, 4 and 6) and "gates" (material 4, 4 and 6),
    ///     mesh 1 "floor" (material 2, 16 and 24), mesh 2 "ceiling" (material 3, 16 and 24); the walls' indices begin
    ///     0 1 2 0 2 3 4 5 6 4 6 7; the walls' first quad is W1 at height 131 with uv (0, 1) (4, 1) (4, 0) (0, 0); the gate
    ///     is (144, 3, 0), (288, 3, 0), (288, 131, 0), (144, 131, 0); every primitive has flat normals; Shared's structural
    ///     validation accepts the document. A changed corner order, height or repeat fails the vertex checks. The
    ///     floor's first quad has uv (0, 1) and (3, 1) first: the tile's columns three times across a cell, the far
    ///     row on the cell's north edge (the committed u of 1 fails).
    /// </summary>
    [Fact]
    public void Document_HasItsFormatNodesMeshesAndIndices()
    {
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        Assert.Equal("bmt.travels.generated", document.SourceFormat);
        Assert.Equal("Dungeon 2", document.Name);
        Assert.Equal("travels/dawnstar/map/2", document.SourceIdentity);
        var scene = Assert.Single(document.Scenes);
        Assert.Equal("Dungeon 2", scene.Name);
        Assert.Equal(RootNodes, scene.RootNodeIndices);
        Assert.Equal(NodeNames, document.Nodes.Select(static node => node.Name));
        Assert.Equal(RootChildren, document.Nodes[0].Children);
        Assert.Null(document.Nodes[0].MeshIndex);
        Assert.Equal(0, document.Nodes[1].MeshIndex);
        Assert.Equal(1, document.Nodes[2].MeshIndex);
        Assert.Equal(2, document.Nodes[3].MeshIndex);

        Assert.Equal(3, document.Meshes.Count);
        var wallsMesh = document.Meshes[0].Primitives;
        Assert.Equal(3, wallsMesh.Count);
        AssertPrimitive(wallsMesh[0], "walls", 0, 32, 48);
        AssertPrimitive(wallsMesh[1], "closing faces (not the game's)", 1, 4, 6);
        AssertPrimitive(wallsMesh[2], "gates", 4, 4, 6);
        AssertPrimitive(Assert.Single(document.Meshes[1].Primitives), "floor", 2, 16, 24);
        AssertPrimitive(Assert.Single(document.Meshes[2].Primitives), "ceiling", 3, 16, 24);
        Assert.Equal(WallIndicesStart, wallsMesh[0].Indices.Take(12));

        var walls = wallsMesh[0].Vertices;
        Assert.Equal(new Vector3(0, 0, 144), walls[0].Position);
        Assert.Equal(new Vector3(144, 0, 144), walls[1].Position);
        Assert.Equal(new Vector3(144, 131, 144), walls[2].Position);
        Assert.Equal(new Vector3(0, 131, 144), walls[3].Position);
        Assert.Equal(new Vector2(0, 1), walls[0].TexCoord);
        Assert.Equal(new Vector2(4, 1), walls[1].TexCoord);
        Assert.Equal(new Vector2(4, 0), walls[2].TexCoord);
        Assert.Equal(new Vector2(0, 0), walls[3].TexCoord);
        // The floor's one cell lies on an odd row, which shows the tile's mirror image (since November 20, 2026): its
        // south corners take v 0.
        var floorVertices = Assert.Single(document.Meshes[1].Primitives).Vertices;
        Assert.Equal(new Vector2(0, 0), floorVertices[0].TexCoord);
        Assert.Equal(new Vector2(3, 0), floorVertices[1].TexCoord);
        Assert.All(walls.Take(4), static vertex => Assert.Equal(Vector3.UnitZ, vertex.Normal));
        var gate = wallsMesh[2].Vertices;
        Assert.Equal(new Vector3(144, 3, 0), gate[0].Position);
        Assert.Equal(new Vector3(288, 3, 0), gate[1].Position);
        Assert.Equal(new Vector3(288, 131, 0), gate[2].Position);
        Assert.Equal(new Vector3(144, 131, 0), gate[3].Position);

        Assert.All(document.Meshes.SelectMany(static mesh => mesh.Primitives),
            static primitive => Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode));
        SceneValidation.ValidateStructure(document, TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     Units, basis, layer sets and sampler: 2 / 144 m a unit, Assumed; up (0, 1, 0), forward (0, 0, 1), right
    ///     (1, 0, 0), right-handed; the six conventional layer sets in order with members [] [] [] [] [2] [3], every one
    ///     default-off but the ceilings, labels "lights" to "editor" and the two derived-tile labels, source kind
    ///     <c>bmt.scene.include</c>; one sampler (Repeat, ClampToEdge, Nearest, Nearest); the source provenance
    ///     "generated/travels-dawnstar-map-02" with the grid's digest.
    /// </summary>
    [Fact]
    public void Document_StatesItsUnitsBasisLayersAndSampler()
    {
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        Assert.NotNull(document.Units);
        Assert.Equal(2.0 / 144, document.Units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, document.Units.Provenance);
        Assert.NotNull(document.SourceBasis);
        Assert.Equal<Vector3?>(Vector3.UnitY, document.SourceBasis.Up);
        Assert.Equal<Vector3?>(Vector3.UnitZ, document.SourceBasis.Forward);
        Assert.Equal<Vector3?>(Vector3.UnitX, document.SourceBasis.Right);
        Assert.Equal(SceneHandedness.RightHanded, document.SourceBasis.Handedness);

        Assert.Equal(LayerIds, document.LayerSets.Select(static set => set.Id));
        Assert.Equal(LayerLabels, document.LayerSets.Select(static set => set.Label));
        Assert.Equal(LayerDefaults, document.LayerSets.Select(static set => set.DefaultOn));
        Assert.All(document.LayerSets, static set => Assert.Equal("bmt.scene.include", set.SourceKind));
        Assert.All(document.LayerSets.Take(4), static set => Assert.Empty(set.Members));
        Assert.Equal(FloorMembers, document.LayerSets[4].Members);
        Assert.Equal(CeilingMembers, document.LayerSets[5].Members);

        var sampler = Assert.Single(document.Samplers);
        Assert.Equal(SceneTextureWrap.Repeat, sampler.WrapU);
        Assert.Equal(SceneTextureWrap.ClampToEdge, sampler.WrapV);
        Assert.Equal(SceneTextureFilter.Nearest, sampler.MinFilter);
        Assert.Equal(SceneTextureFilter.Nearest, sampler.MagFilter);

        Assert.NotNull(document.SourceProvenance);
        Assert.Equal("generated/travels-dawnstar-map-02", document.SourceProvenance.RelativePath);
        Assert.Equal(TravelsSceneGeometryTests.FixtureGrid().Sha256, document.SourceProvenance.Sha256);
    }

    /// <summary>
    ///     Five derived images named after their cuts, each with the cut or tile recipe and a PNG payload; the wall
    ///     payload, decoded by the app's PNG decoder (not this package's code), is the far wall (D9), 18 x 64 with
    ///     every pixel (u + 72, v + 30, 4, 255); the floor tile is 36 x 108 with the band's edge row 140 in its last
    ///     two rows, the ceiling tile with row 10 in its last seven, every pixel (u, green, 2, 255); every material is
    ///     unlit, double-sided and opaque (the far wall has no transparent pixel). A cut taken from other rows or
    ///     columns (the reference tile, 36 x 131 with its hole), a recolored or rescaled payload, or a wall material
    ///     left masked fails it.
    /// </summary>
    [Fact]
    public void Images_AreDerivedCutsWithTheirPixels()
    {
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        Assert.Equal(ImageNames, document.Images.Select(static image => image.Name));
        for (var index = 0; index < document.Images.Count; index++)
        {
            var source = document.Images[index].Source;
            Assert.NotNull(source);
            Assert.Equal(SceneImageOrigin.Derived, source.Origin);
            Assert.NotNull(source.Derivation);
            Assert.Equal(ImageRecipes[index], source.Derivation.Recipe);
            Assert.Empty(source.Derivation.InputImageIndices);
            Assert.NotNull(source.Derivation.Payload);
            Assert.Equal("png", source.Derivation.Payload.Container);
        }

        var wall = PngImageDecoder.Decode(Payload(document, 0));
        Assert.Equal(18, wall.Width);
        Assert.Equal(64, wall.Height);
        for (var v = 0; v < 64; v++)
        {
            for (var u = 0; u < 18; u++)
            {
                var at = 4 * (v * 18 + u);
                var actual = (wall.Pixels[at], wall.Pixels[at + 1], wall.Pixels[at + 2], wall.Pixels[at + 3]);
                if (actual != ((byte)(u + 72), (byte)(v + 30), (byte)4, (byte)255))
                {
                    Assert.Fail($"Wall payload pixel ({u}, {v}) is {actual}.");
                }
            }
        }

        // The floor tile takes floorIce.png rows 108 to 140, row 140 (the band's edge, green 250) only at tile rows
        // 106 and 107; the ceiling tile takes rows 20 to 10, row 10 at tile rows 101 to 107 (TRAVELS-3D D7 2.1.7).
        var floor = PngImageDecoder.Decode(Payload(document, 2));
        AssertTilePixels("floor", floor.Width, floor.Height, floor.Pixels, 106);
        var ceiling = PngImageDecoder.Decode(Payload(document, 3));
        AssertTilePixels("ceiling", ceiling.Width, ceiling.Height, ceiling.Pixels, 101);

        Assert.Equal(AlphaModes, document.Materials.Select(static material => material.AlphaMode));
        Assert.All(document.Materials, static material =>
        {
            Assert.True(material.Unlit);
            Assert.True(material.DoubleSided);
        });
    }

    /// <summary>
    ///     The native row and the three diagnostics: one row of kind <c>bmt.travels.generated.map</c>, version 1, giving
    ///     map 2, size 3, seed 16000, wall height 131, eye height 98.25, faces 8 walls, 1 gate, 1 closing, 4 floors and 4
    ///     ceilings, the horizon 42.75, the wall repeat 4, the ceiling tile's rows 20 to 10 and the floor tile's 108 to
    ///     140, 36 x 108, three copies; the diagnostics' codes in the order generated, geometry, floor and ceiling; the
    ///     generated text names the seed; the geometry text starts with the disclaimer, states the repeat 4 and counts
    ///     1 closing face and 1 gate; the floor-and-ceiling text gives the horizon and both row ranges and is 1,019
    ///     characters (990 of its literals, counted by hand, and 29 of these numbers and the picture name). Control:
    ///     an outside that answers rock everywhere gives no gates primitive (only "walls"), four images, a row whose gate
    ///     is null and a geometry text without the gate. D9: the payload's wallFace is wallsi.png x 72, y 30, 18 x 64,
    ///     piece 3, kind cut, rule bmt.travels.wall-face/2 and, where the table offers wallsi.png to a flattening, the
    ///     refusal of these pictures as <c>flattening</c>, and the geometry text names it as the front face 4 cells
    ///     ahead and
    ///     takes the wall height from the face two cells ahead; control: the payload's wall stays the reference tile
    ///     (x 0).
    /// </summary>
    [Fact]
    public void NativeRowAndDiagnostics_StateWhatIsDerived()
    {
        var document = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.FixtureOutside().Read),
            TestContext.Current.CancellationToken);

        var row = Assert.Single(document.NativeStates);
        Assert.Equal("bmt.travels.generated.map", row.Kind);
        Assert.Equal(1, row.Version);
        var payload = JsonNode.Parse(row.PayloadJson);
        Assert.NotNull(payload);
        Assert.Equal(2, payload["map"]!.GetValue<int>());
        Assert.Equal(3, payload["size"]!.GetValue<int>());
        Assert.Equal(16000L, payload["seed"]!.GetValue<long>());
        Assert.Equal(131.0, payload["wallHeight"]!["value"]!.GetValue<double>());
        Assert.Equal(98.25, payload["eyeHeight"]!["value"]!.GetValue<double>());
        var faces = payload["faces"]!;
        Assert.Equal(8, faces["walls"]!.GetValue<int>());
        Assert.Equal(1, faces["gates"]!.GetValue<int>());
        Assert.Equal(1, faces["closings"]!.GetValue<int>());
        Assert.Equal(4, faces["floors"]!.GetValue<int>());
        Assert.Equal(4, faces["ceilings"]!.GetValue<int>());
        var floorNode = payload["floor"]!;
        var ceilingNode = payload["ceiling"]!;
        Assert.Equal(20, ceilingNode["farRow"]!.GetValue<int>());
        Assert.Equal(10, ceilingNode["nearRow"]!.GetValue<int>());
        Assert.Equal(108, floorNode["farRow"]!.GetValue<int>());
        Assert.Equal(140, floorNode["nearRow"]!.GetValue<int>());
        Assert.Equal(36, floorNode["width"]!.GetValue<int>());
        Assert.Equal(108, floorNode["height"]!.GetValue<int>());
        Assert.Equal(3, floorNode["copies"]!.GetValue<int>());
        Assert.Equal("bmt.travels.background-unprojected/1", floorNode["recipe"]!.GetValue<string>());
        Assert.Equal(42.75, payload["horizon"]!["value"]!.GetValue<double>());
        Assert.Equal(4, payload["wallRepeat"]!["value"]!.GetValue<int>());
        Assert.NotNull(payload["gate"]);
        var wallFace = payload["wallFace"]!;
        Assert.Equal("wallsi.png", wallFace["picture"]!.GetValue<string>());
        Assert.Equal(72, wallFace["x"]!.GetValue<int>());
        Assert.Equal(30, wallFace["y"]!.GetValue<int>());
        Assert.Equal(18, wallFace["width"]!.GetValue<int>());
        Assert.Equal(64, wallFace["height"]!.GetValue<int>());
        Assert.Equal(3, wallFace["piece"]!.GetValue<int>());
        Assert.Equal("bmt.travels.wall-face/2", wallFace["rule"]!.GetValue<string>());
        Assert.Equal("cut", wallFace["kind"]!.GetValue<string>());
        Assert.Equal(PlainIceFlattening(), wallFace["flattening"]?.GetValue<string>());
        Assert.Equal(0, payload["wall"]!["x"]!.GetValue<int>());

        Assert.Equal(DiagnosticCodes, document.Diagnostics.Select(static diagnostic => diagnostic.Code));
        Assert.Contains("Dawnstar map 2 (Dungeon 2), 3 x 3 cells", Text(document, 0), StringComparison.Ordinal);
        Assert.Contains("java.util.Random seeded with 16000", Text(document, 0), StringComparison.Ordinal);
        var geometry = Text(document, 1);
        Assert.StartsWith("This mesh is not evidence that the game's art was polygonal", geometry,
            StringComparison.Ordinal);
        Assert.Contains("1 closing faces", geometry, StringComparison.Ordinal);
        Assert.Contains("1 gates stand at the map edge", geometry, StringComparison.Ordinal);
        Assert.Contains("gate.png", geometry, StringComparison.Ordinal);
        Assert.Contains("the wall tile repeats 4 times across a cell face", geometry, StringComparison.Ordinal);
        Assert.Contains("the wall tile (wallsi.png columns 72 to 89, rows 30 to 93, the front face 4 cells ahead)",
            geometry, StringComparison.Ordinal);
        Assert.Contains("the wall 131 units high (the face two cells ahead's opaque rows)", geometry,
            StringComparison.Ordinal);
        var tiles = Text(document, 2);
        Assert.Contains("the horizon is row 42.75 of floorIce.png", tiles, StringComparison.Ordinal);
        Assert.Contains("the floor from rows 108 to 140, the ceiling from rows 20 to 10", tiles,
            StringComparison.Ordinal);
        Assert.Contains("spans only 11 picture rows", tiles, StringComparison.Ordinal);
        Assert.Equal(1172, tiles.Length);

        var rockOnly = TravelsSceneDocuments.Build(Inputs(TravelsSceneGeometryTests.RockEverywhere),
            TestContext.Current.CancellationToken);
        Assert.Equal(RockOnlyPrimitives, rockOnly.Meshes[0].Primitives.Select(static primitive => primitive.Name));
        Assert.Equal(4, rockOnly.Images.Count);
        Assert.Equal(4, rockOnly.Materials.Count);
        var rockPayload = JsonNode.Parse(Assert.Single(rockOnly.NativeStates).PayloadJson);
        Assert.NotNull(rockPayload);
        Assert.Null(rockPayload["gate"]);
        Assert.Equal(0, rockPayload["faces"]!["gates"]!.GetValue<int>());
        var rockGeometry = Text(rockOnly, 1);
        Assert.DoesNotContain("gates stand", rockGeometry, StringComparison.Ordinal);
        Assert.DoesNotContain("gate.png", rockGeometry, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The wall repeat is the wall face's (the seam of T3D-WALLREPEAT is gone): the synthetic Dawnstar ice of map 2
    ///     given its cut face is repeated 4 times, and its document draws every wall quad with uv (0, 1) (4, 1) (4, 0)
    ///     (0, 0), gives the payload's wallRepeat 4 and says "the wall tile repeats 4 times across a cell face" with the
    ///     game's count four cells ahead as its reason. The town over the synthetic side wall
    ///     (<see cref="TravelsSceneTestPictures.SideWall" />) given the brick rule's face, drawn on the same map, is a
    ///     flattened face drawing its edge-flattened tile (one brick period, since November 20, 2026) of repeat
    ///     <see cref="TravelsSceneSideWall.TilePeriods" /> x <see cref="TravelsSceneLook.FlatWallRepeat" />: uv (0, 1)
    ///     (r, 1) (r, 0) (0, 0),
    ///     wallRepeat r with rule bmt.travels.wall-repeat/2, and the reason "a presentation choice: the art cannot tell
    ///     the wall's length", never the 18-pixel count; its closing face keeps u 4 (144 / 36). In both the metrics carry
    ///     the face's repeat. The faces come through the two seams (<see cref="TravelsSceneArt.MakeWallFace" />,
    ///     <see cref="TravelsSceneArt.WithWallFace" />), so the test holds whatever the table names. Catches the repeat
    ///     read from a constant in the geometry, the payload or the geometry text, the count's reason left on a
    ///     flattened face, and the flattened repeat applied to the closing faces.
    /// </summary>
    [Fact]
    public void WallRepeat_IsTheFacesOwn()
    {
        var token = TestContext.Current.CancellationToken;
        var icePictures = TravelsSceneTestPictures.Dawnstar();
        var iceArt = TravelsSceneArt.Cut(icePictures, 2);
        var ice = iceArt.WithWallFace(
            TravelsSceneArt.MakeWallFace(icePictures, iceArt.Wall, TravelsSceneWallFaceKind.Cut));
        var townPictures = TravelsSceneTestPictures.Dawnstar(change: TravelsSceneTestPictures.SideWall);
        var townArt = TravelsSceneArt.Cut(townPictures, 1);
        var town = townArt.WithWallFace(
            TravelsSceneArt.MakeWallFace(townPictures, townArt.Wall, TravelsSceneWallFaceKind.Flattened));
        Assert.True(town.WallFace.Edges is not null, "No edge-flattened tile: " + town.WallFace.EdgesRefusal);
        var flatRepeat = TravelsSceneSideWall.TilePeriods * TravelsSceneLook.FlatWallRepeat;
        Assert.Equal(4, ice.WallFace.Repeat);
        Assert.Equal(4, ice.Metrics.WallRepeat);
        Assert.Equal(TravelsSceneWallFaceKind.Flattened, town.WallFace.Kind);
        Assert.Equal(flatRepeat, town.WallFace.Repeat);
        Assert.Equal(flatRepeat, town.Metrics.WallRepeat);

        var four = TravelsSceneDocuments.Build(ArtInputs(ice), token);
        var flat = TravelsSceneDocuments.Build(ArtInputs(town), token);

        AssertWallRepeat(four, 4);
        AssertWallRepeat(flat, flatRepeat);
        Assert.Equal(4, RowPayload(four)["wallRepeat"]!["value"]!.GetValue<int>());
        var repeat = RowPayload(flat)["wallRepeat"]!;
        Assert.Equal(flatRepeat, repeat["value"]!.GetValue<int>());
        Assert.Equal("bmt.travels.wall-repeat/2", repeat["rule"]!.GetValue<string>());
        Assert.Contains("(DERIVED, bmt.travels.wall-repeat/2), the number of 18-pixel columns the game's front face " +
                        "fills four cells ahead", Text(four, 1), StringComparison.Ordinal);
        Assert.Contains("(DERIVED, bmt.travels.wall-repeat/2), a presentation choice: the art cannot tell the " +
                        "wall's length; ", Text(flat, 1), StringComparison.Ordinal);
        Assert.DoesNotContain("18-pixel columns the game's front face fills", Text(flat, 1), StringComparison.Ordinal);
        var closing = flat.Meshes[0].Primitives[1];
        Assert.Equal("closing faces (not the game's)", closing.Name);
        Assert.Equal(new Vector2(4, 1), closing.Vertices[1].TexCoord);
    }

    /// <summary>
    ///     The plain pictures' ice face's <c>flattening</c>: the refusal where the table offers wallsi.png to a
    ///     flattening (<see cref="TravelsSceneArt.WallFaceOf" />), else none.
    /// </summary>
    private static string? PlainIceFlattening()
    {
        if (TravelsSceneArt.WallFaceOf(TravelsViewGame.Dawnstar, "wallsi.png") == TravelsSceneWallFaceKind.Cut)
        {
            return null;
        }

        return IceRefusal;
    }

    /// <summary>Dawnstar map 2 over fixture G, outside O and the given art.</summary>
    private static TravelsSceneInputs ArtInputs(TravelsSceneArt art)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.FixtureOutside().Read, art);
    }

    /// <summary>The document's one native row, parsed.</summary>
    private static JsonNode RowPayload(ModelDocument document)
    {
        var payload = JsonNode.Parse(Assert.Single(document.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }

    /// <summary>
    ///     Every wall quad of a document has uv (0, 1) (r, 1) (r, 0) (0, 0), and its geometry text says that the wall
    ///     tile repeats r times across a cell face.
    /// </summary>
    private static void AssertWallRepeat(ModelDocument document, int repeat)
    {
        var walls = document.Meshes[0].Primitives[0];
        Assert.Equal("walls", walls.Name);
        Assert.Equal(32, walls.Vertices.Count);
        for (var at = 0; at < walls.Vertices.Count; at += 4)
        {
            Assert.Equal(new Vector2(0, 1), walls.Vertices[at].TexCoord);
            Assert.Equal(new Vector2(repeat, 1), walls.Vertices[at + 1].TexCoord);
            Assert.Equal(new Vector2(repeat, 0), walls.Vertices[at + 2].TexCoord);
            Assert.Equal(new Vector2(0, 0), walls.Vertices[at + 3].TexCoord);
        }

        var sentence = repeat == 1
            ? "the wall tile repeats once across a cell face"
            : string.Create(CultureInfo.InvariantCulture, $"the wall tile repeats {repeat} times across a cell face");
        Assert.Contains(sentence, Text(document, 1), StringComparison.Ordinal);
    }

    /// <summary>Dawnstar map 2 over fixture G and the synthetic pictures, with an outside.</summary>
    private static TravelsSceneInputs Inputs(Func<int, int, TravelsCellBits> outside)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), outside,
            TravelsSceneArt.Cut(TravelsSceneTestPictures.Dawnstar(), 2));
    }

    private static void AssertPrimitive(ScenePrimitive primitive, string name, int material, int vertices, int indices)
    {
        Assert.Equal(name, primitive.Name);
        Assert.Equal(material, primitive.MaterialIndex);
        Assert.Equal(vertices, primitive.Vertices.Count);
        Assert.Equal(indices, primitive.Indices.Count);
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

    /// <summary>
    ///     A decoded tile of the named <c>floorIce.png</c>: 36 x 108, pixel (u, j) = (u, green, 2, 255), the green 250
    ///     from tile row <paramref name="edgeFrom" /> on (the band's edge row) and 120 above it.
    /// </summary>
    private static void AssertTilePixels(string what, int width, int height, byte[] pixels, int edgeFrom)
    {
        Assert.Equal(36, width);
        Assert.Equal(108, height);

        // The rows the recipe copies (red the column, green 120 or 250 by the band's edge, blue 2), then the near half
        // and its mirror, evened row by row, as the art draws them (TravelsSceneLook.Evened): the payload must be
        // exactly that.
        var copied = new byte[4 * width * height];
        for (var row = 0; row < height; row++)
        {
            byte green = 120;
            if (row >= edgeFrom)
            {
                green = 250;
            }

            for (var u = 0; u < width; u++)
            {
                var at = 4 * (row * width + u);
                (copied[at], copied[at + 1], copied[at + 2], copied[at + 3]) = ((byte)u, green, (byte)2, (byte)255);
            }
        }

        var expected = TravelsSceneLook.EvenRows(TravelsSceneLook.NearHalfMirrored(copied, width, height), width,
            height);
        Assert.NotEqual(copied, expected);
        for (var at = 0; at < expected.Length; at += 4)
        {
            var actual = (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
            if (actual != (expected[at], expected[at + 1], expected[at + 2], expected[at + 3]))
            {
                Assert.Fail($"The {what} tile's pixel ({at / 4 % width}, {at / 4 / width}) is {actual}.");
            }
        }
    }
}
