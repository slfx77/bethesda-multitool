using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena map scene reader on synthetic maps whose planes are real LZHUF streams: the frame A.EXE draws (column 0
///     east, row 0 north), every face fronting the room, the slots textured through the .INF and PAL.COL (and no pixel
///     decoded by inspection), the markers, one scene per level, the stated units and basis, and the census.
/// </summary>
public sealed class ArenaMifSceneModelReaderTests
{
    /// <summary>The fixture wall: high byte equal to low byte, texture id 2 - 1 = slot 1 (WALL.IMG).</summary>
    private const ushort WallVoxel = 0x0202;

    /// <summary>The images the fixture .INF names: the floor (slot 0) and the wall (slot 1).</summary>
    private static readonly string[] FixtureImageNames = ["FLOOR.IMG", "WALL.IMG"];

    /// <summary>The marker kinds in row order: the header's start, LOCK, TRIG and TARG, then the MAP1 scan.</summary>
    private static readonly string[] ExpectedMarkerKinds = ["start", "lock", "trigger", "target", "levelUp", "door"];

    /// <summary>The start point (x 320, z 160) in the document frame.</summary>
    private static readonly float[] ExpectedStartPosition = [192f, 0f, 160f];

    /// <summary>The lock's voxel center (column 1, row 2) in the document frame.</summary>
    private static readonly float[] ExpectedLockPosition = [320f, 0f, 320f];

    /// <summary>The door's voxel center (column 3, row 2) in the document frame.</summary>
    private static readonly float[] ExpectedDoorPosition = [64f, 0f, 320f];

    /// <summary>The scenes of a two-level TEST.MIF, labeled as the 3D pane labels its levels.</summary>
    private static readonly string[] TwoLevelSceneNames = ["TEST_L00", "TEST_L01"];

    /// <summary>A two-level map's meshes: each level's faces, then each level's ceiling after every other mesh.</summary>
    private static readonly string[] TwoLevelMeshNames = ["TEST_L00", "TEST_L01", "TEST_L00 ceiling", "TEST_L01 ceiling"];

    /// <summary>
    ///     A single wall at column 0, row 0 of a 4 x 3 map stands at the north-east corner: X from 128 (4 - 1 - 0) = 384 to
    ///     512 and Z from 0 to 128, 100 native units tall (no *CEILING). The map is asymmetric, so a mirrored reading
    ///     (column 0 at the west edge, X 0 to 128) or a north-south flip (Z 256 to 384) fails here, and the level's own
    ///     extent pins X to 0..512.
    /// </summary>
    [Fact]
    public void Frame_PutsColumn0OnTheEastEdgeAndRow0OnTheNorthEdge()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions()).Document;

        var wall = Positions(document, "WALL.IMG");
        Assert.NotEmpty(wall);
        Assert.Equal(384f, wall.Min(static p => p.X));
        Assert.Equal(512f, wall.Max(static p => p.X));
        Assert.Equal(0f, wall.Min(static p => p.Z));
        Assert.Equal(128f, wall.Max(static p => p.Z));
        Assert.Equal(0f, wall.Min(static p => p.Y));
        Assert.Equal(100f, wall.Max(static p => p.Y));
        var all = document.Meshes.SelectMany(static mesh => mesh.Primitives).SelectMany(static p => p.Vertices)
            .Select(static v => v.Position).ToList();
        Assert.Equal(0f, all.Min(static p => p.X));
        Assert.Equal(512f, all.Max(static p => p.X));
        Assert.Equal(384f, all.Max(static p => p.Z));
    }

    /// <summary>
    ///     A 3 x 3 ring of walls around one open voxel: the 12 triangles that bound the room (four wall faces, the floor
    ///     and the ceiling) all front the room's center, (192, 50, 192). The control, the same triangles with their second
    ///     and third corner exchanged (the legacy GLB export's order), fronts it with none.
    /// </summary>
    [Fact]
    public void Winding_EveryFaceBoundingTheRoomFrontsIt()
    {
        var map = new ArenaSceneTestData.Map(3, 3);
        var level = map.AddLevel();
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                if (column != 1 || row != 1)
                {
                    level.SetMap1Voxel(column, row, WallVoxel);
                }
            }
        }

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions()).Document;

        var center = new Vector3(192, 50, 192);
        var fronting = 0;
        var reversed = 0;
        var bounding = 0;
        foreach (var primitive in document.Meshes.SelectMany(static mesh => mesh.Primitives))
        {
            Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
            for (var i = 0; i < primitive.Indices.Count; i += 3)
            {
                var a = primitive.Vertices[primitive.Indices[i]].Position;
                var b = primitive.Vertices[primitive.Indices[i + 1]].Position;
                var c = primitive.Vertices[primitive.Indices[i + 2]].Position;
                var centroid = (a + b + c) / 3f;
                if (!Inside(centroid, new Vector3(128, 0, 128), new Vector3(256, 100, 256)))
                {
                    continue;
                }

                bounding++;
                fronting += Vector3.Dot(Vector3.Cross(b - a, c - a), center - centroid) > 0 ? 1 : 0;
                reversed += Vector3.Dot(Vector3.Cross(c - a, b - a), center - centroid) > 0 ? 1 : 0;
            }
        }

        Assert.Equal(12, bounding);
        Assert.Equal(12, fronting);
        Assert.Equal(0, reversed);
    }

    /// <summary>
    ///     A conversion read textures the floor (slot 0, FLOOR.IMG) and the wall (slot 1, WALL.IMG) through PAL.COL: two
    ///     images, each an indexed PNG decoded once through the codec, one palette, and every primitive bound to a textured
    ///     material named by its slot. The images' originals are the 4,096-byte files.
    /// </summary>
    [Fact]
    public void Textures_ResolveThroughTheInfAndPalCol_OnAConversionRead()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);
        var spy = new ArenaSceneTestData.SpyCodec();

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions(),
            purpose: ModelReadPurpose.Conversion, codec: spy).Document;

        Assert.Equal(FixtureImageNames, document.Images.Select(static image => image.Name).Order());
        Assert.All(document.Images, static image =>
        {
            Assert.NotNull(image.Source!.StandardPayload);
            Assert.Equal(4096, image.Source.Original!.ByteLength);
            Assert.Equal(64, image.Source.Descriptor.Width);
            Assert.Equal(0, image.Source.PaletteIndex);
        });
        Assert.Equal(2, spy.Decodes);
        Assert.Equal(2, spy.Encodes);
        Assert.Equal("PAL.COL", Assert.Single(document.Palettes).Name);
        foreach (var primitive in document.Meshes.SelectMany(static mesh => mesh.Primitives))
        {
            var material = document.Materials[primitive.MaterialIndex!.Value];
            Assert.NotNull(material.Texture);
            Assert.Contains(material.Name, FixtureImageNames);
            Assert.Equal(material.Name, document.Images[material.Texture.Value.ImageIndex].Name);
        }
    }

    /// <summary>An inspection read describes the same images from their layout and never reaches the codec.</summary>
    [Fact]
    public void Textures_InspectionDecodesNoPixel()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);
        var spy = new ArenaSceneTestData.SpyCodec();

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions(),
            purpose: ModelReadPurpose.Inspection, codec: spy).Document;

        Assert.Equal(2, document.Images.Count);
        Assert.All(document.Images, static image => Assert.Null(image.Source!.StandardPayload));
        Assert.Equal(0, spy.Decodes);
        Assert.Equal(0, spy.Encodes);
        Assert.True(new ArenaMifSceneModelReader().SupportsInspectionWithoutPixelDecoding);
    }

    /// <summary>
    ///     An .INF stored enciphered (as GLOBAL.BSA holds every one) is deciphered by its content and textures the level
    ///     exactly as the plain form does; its row records the decision.
    /// </summary>
    [Fact]
    public void Textures_AnEncipheredInfReadsLikeAPlainOne()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);

        var plain = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions()).Document;
        var enciphered = ArenaSceneTestData.Read(map.Build(),
            companions: ArenaSceneTestData.Companions(enciphered: true)).Document;

        Assert.Equal(plain.Materials.Select(static m => m.Name), enciphered.Materials.Select(static m => m.Name));
        Assert.Equal(plain.Images.Count, enciphered.Images.Count);
        Assert.False(Row(plain, ArenaSceneNativeState.InfKind)["encrypted"]!.GetValue<bool>());
        Assert.True(Row(enciphered, ArenaSceneNativeState.InfKind)["encrypted"]!.GetValue<bool>());
    }

    /// <summary>
    ///     The markers row lists one of each kind with its voxel and document position: the start point (x 320, z 160) at
    ///     (128 x 4 - 320, 0, 160) = (192, 0, 160); the lock at column 1, row 2, the voxel center (320, 0, 320); the
    ///     trigger with @TEXT 0's text; the target; then the MAP1 scan, row by row: the *LEVELUP wall (texture id 2, voxel
    ///     0x0303) at column 1, row 0, and the door at column 3, row 2, center (64, 0, 320).
    /// </summary>
    [Fact]
    public void Markers_ListStartsLocksTriggersTargetsDoorsAndTransitions()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.StartPoints.Add((320, 160));
        var level = map.AddLevel();
        level.SetMap1Voxel(1, 0, 0x0303).SetMap1Voxel(3, 2, 0xB001);
        level.Locks.Add((1, 2, 7));
        level.Triggers.Add((2, 0, 0, -1));
        level.Targets.Add((3, 1));

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions()).Document;

        var row = Row(document, ArenaSceneNativeState.MarkersKind);
        var markers = row["markers"]!.AsArray().Select(static node => node!.AsObject()).ToList();
        Assert.Equal(ExpectedMarkerKinds, markers.Select(static marker => marker["kind"]!.GetValue<string>()));
        Assert.Equal(ExpectedStartPosition, Position(markers[0]));
        Assert.Equal(2, markers[0]["column"]!.GetValue<int>());
        Assert.Equal(1, markers[0]["row"]!.GetValue<int>());
        Assert.Equal(ExpectedLockPosition, Position(markers[1]));
        Assert.Equal(7, markers[1]["lockLevel"]!.GetValue<int>());
        Assert.True(markers[2]["text"]!["hasText"]!.GetValue<bool>());
        Assert.Equal(-1, markers[2]["soundIndex"]!.GetValue<int>());
        Assert.Equal(3, markers[3]["column"]!.GetValue<int>());
        Assert.Equal(1, markers[4]["column"]!.GetValue<int>());
        Assert.Equal(0, markers[4]["row"]!.GetValue<int>());
        Assert.Equal(2, markers[4]["textureId"]!.GetValue<int>());
        Assert.Equal(ExpectedDoorPosition, Position(markers[5]));
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.MarkersNative);
        var markerLayer = Assert.Single(document.LayerSets,
            static layer => layer.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Markers));
        Assert.Empty(markerLayer.Members);
    }

    /// <summary>
    ///     Each level is its own scene with its own node and mesh, labeled as the 3D pane labels it, and the starting level
    ///     (MHDR +18) is the default scene; a starting level past the last is clamped, as the 3D and 2D panes clamp it. Both
    ///     levels are interiors without MAP2, so each also builds its interior ceiling, a mesh of its own on its node's last
    ///     child (2026-10-09; the document held two meshes before): the two level meshes come first, the two ceilings last.
    /// </summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    [InlineData(5, 1)]
    public void Levels_EachIsASceneAndTheStartingLevelIsTheDefault(int startingLevel, int expected)
    {
        var map = new ArenaSceneTestData.Map(2, 2) { StartingLevel = startingLevel };
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);
        map.AddLevel().SetMap1Voxel(1, 1, WallVoxel);

        var document = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions()).Document;

        Assert.Equal(TwoLevelSceneNames, document.Scenes.Select(static scene => scene.Name));
        Assert.Equal(expected, document.DefaultSceneIndex);
        Assert.Equal(4, document.Meshes.Count);
        Assert.Equal(TwoLevelMeshNames, document.Meshes.Select(static mesh => mesh.Name));
        Assert.Equal(2, document.NativeStates.Count(static state => state.Kind == ArenaSceneNativeState.LevelKind));
        Assert.All(document.Scenes, scene => Assert.NotNull(document.Nodes[Assert.Single(scene.RootNodeIndices)].MeshIndex));
    }

    /// <summary>
    ///     Without its .INF the level still builds every face, untextured (white), and says why; a level without INFO asks
    ///     for the city default, TCN.INF, and says that it is a default.
    /// </summary>
    [Fact]
    public void Inf_AMissingInfLeavesTheLevelUntexturedAndADefaultIsStated()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);
        var city = new ArenaSceneTestData.Map(4, 3);
        city.AddLevel(null).SetMap1Voxel(0, 0, WallVoxel);

        var missing = ArenaSceneTestData.Read(map.Build()).Document;
        var defaulted = ArenaSceneTestData.Read(city.Build()).Document;

        Assert.NotEmpty(missing.Meshes);
        Assert.All(missing.Materials, static material => Assert.Null(material.Texture));
        Assert.Empty(missing.Images);
        Assert.Contains(missing.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.InfUnavailable);
        Assert.DoesNotContain(missing.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.DefaultInf);
        Assert.Equal("TCN.INF", Row(defaulted, ArenaSceneNativeState.InfKind)["requested"]!.GetValue<string>());
        Assert.Contains(defaulted.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.DefaultInf);
    }

    /// <summary>Another game named by the game option is refused; Arena (any case) and auto pass.</summary>
    [Fact]
    public void Game_AnotherGameIsRefused_ArenaAndAutoPass()
    {
        var bytes = MapWithOneWall();
        Assert.Throws<ArgumentException>(() => ArenaSceneTestData.Read(bytes,
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "daggerfall" }));
        foreach (var game in new[] { "arena", "Arena", "auto" })
        {
            Assert.NotEmpty(ArenaSceneTestData.Read(bytes,
                options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = game }).Document.Meshes);
        }
    }

    /// <summary>
    ///     The document states 1/64 m per native unit (Assumed) and the A.EXE basis (up +Y, forward -Z, right -X,
    ///     right-handed, reverse engineered), carries the map's provenance, the six conventional layer sets (the five
    ///     include sets empty and default-off; the default-on ceilings set listing the interior level's one ceiling node,
    ///     2026-10-09), and no reflected-face rule.
    /// </summary>
    [Fact]
    public void Document_StatesItsUnitsBasisProvenanceAndLayers()
    {
        var bytes = MapWithOneWall();

        var document = ArenaSceneTestData.Read(bytes).Document;

        Assert.Equal(ArenaSceneFormat.MifFormatId, document.SourceFormat);
        Assert.Equal(1.0 / 64, document.Units!.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, document.Units.Provenance);
        Assert.Equal(Vector3.UnitY, document.SourceBasis!.Up);
        Assert.Equal(-Vector3.UnitZ, document.SourceBasis.Forward);
        Assert.Equal(-Vector3.UnitX, document.SourceBasis.Right);
        Assert.Equal(SceneHandedness.RightHanded, document.SourceBasis.Handedness);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, document.SourceBasis.Provenance);
        Assert.Equal(ArenaSceneTestData.MapName, document.SourceProvenance!.RelativePath);
        Assert.Equal(SceneLayerKinds.All.Select(SceneLayerKinds.LayerId), document.LayerSets.Select(static l => l.Id));
        Assert.All(document.LayerSets.Take(5), static layer =>
        {
            Assert.Empty(layer.Members);
            Assert.False(layer.DefaultOn);
        });
        var ceilings = document.LayerSets[^1];
        Assert.True(ceilings.DefaultOn);
        Assert.Equal(ArenaSceneGeometry.CeilingName("TEST"), document.Nodes[Assert.Single(ceilings.Members)].Name);
        Assert.Null(document.ReflectedFaces);
        Assert.Equal(SceneDimension.ThreeDWithTwoD, SceneDimension.Describe(new ArenaMifSceneModelReader().FormatMetadata));
    }

    /// <summary>
    ///     The census names every chunk once: MHDR, LEVL, INFO and MAP1 typed; LOCK (markers) and the undecoded FLAT native
    ///     only, the FLAT listed in the level row. A MAP1 flat voxel whose index is past the .INF's @FLATS list (the fixture
    ///     .INF declares none) draws nothing: the level's flats row lists it, at its voxel with its index and the reason, and
    ///     no billboard node is built.
    /// </summary>
    [Fact]
    public void Coverage_ClassifiesEveryChunk_AndAFlatPastTheListDrawsNothing()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        var level = map.AddLevel();
        level.SetMap1Voxel(0, 0, WallVoxel).SetMap1Voxel(2, 1, 0x8003);
        level.Locks.Add((0, 0, 1));
        level.Extra.Add(("FLAT", [1, 2, 3]));

        var result = ArenaSceneTestData.Read(map.Build(), companions: ArenaSceneTestData.Companions());

        var kinds = result.Coverage.Elements.Zip(result.Coverage.Classifications,
            static (element, row) => (element.Kind, row.Kind)).ToList();
        Assert.Equal(new[]
        {
            ("MHDR", ModelSourceCoverageKind.Typed), ("LEVL", ModelSourceCoverageKind.Typed),
            ("INFO", ModelSourceCoverageKind.Typed), ("MAP1", ModelSourceCoverageKind.Typed),
            ("LOCK", ModelSourceCoverageKind.NativeOnly), ("FLAT", ModelSourceCoverageKind.NativeOnly)
        }, kinds);
        var flats = Row(result.Document, ArenaSceneNativeState.FlatsKind);
        Assert.Empty(flats["flats"]!.AsArray());
        var flat = Assert.Single(flats["unresolved"]!.AsArray())!.AsArray();
        Assert.Equal("map1", flat[0]!.GetValue<string>());
        Assert.Equal(2, flat[1]!.GetValue<int>());
        Assert.Equal(1, flat[2]!.GetValue<int>());
        Assert.Equal(3, flat[4]!.GetValue<int>());
        Assert.Contains("past the 0 @FLATS entries", flat[6]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(result.Document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.FlatsUnresolved);
        Assert.DoesNotContain(result.Document.Nodes, static node => node.Billboard is not null);
        var levelRow = Row(result.Document, ArenaSceneNativeState.LevelKind);
        Assert.Equal("FLAT", Assert.Single(levelRow["undecodedChunks"]!.AsArray())!["tag"]!.GetValue<string>());
        Assert.Equal(1, levelRow["census"]!["flats"]!.GetValue<int>());
    }

    private static byte[] MapWithOneWall()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, WallVoxel);
        return map.Build();
    }

    /// <summary>Every vertex position of the primitives drawn with the named material.</summary>
    private static List<Vector3> Positions(ModelDocument document, string material)
    {
        return document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(primitive => document.Materials[primitive.MaterialIndex!.Value].Name == material)
            .SelectMany(static primitive => primitive.Vertices).Select(static vertex => vertex.Position).ToList();
    }

    private static bool Inside(Vector3 point, Vector3 min, Vector3 max)
    {
        const float slack = 0.01f;
        return point.X >= min.X - slack && point.X <= max.X + slack && point.Y >= min.Y - slack &&
               point.Y <= max.Y + slack && point.Z >= min.Z - slack && point.Z <= max.Z + slack;
    }

    /// <summary>The payload of the document's single row of a kind.</summary>
    internal static JsonObject Row(ModelDocument document, string kind)
    {
        return JsonNode.Parse(Assert.Single(document.NativeStates, state => state.Kind == kind).PayloadJson)!.AsObject();
    }

    private static float[] Position(JsonObject marker)
    {
        return marker["documentPosition"]!.AsArray().Select(static value => value!.GetValue<float>()).ToArray();
    }
}
