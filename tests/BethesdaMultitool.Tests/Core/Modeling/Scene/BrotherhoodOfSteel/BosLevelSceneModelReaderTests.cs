using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 scene reader on the synthetic level (<see cref="BosLevelSceneFixture" />): one node per drawn element with
///     [R | R p / 4], a mirrored element keeping its negative determinant, a water quad at pz / 4, an untextured element,
///     markers for the placements that are positions and the light name kept native, the orientation and normal rules,
///     the native rows, the coverage and the refusals. Each rule is checked against the rival reading it rules out.
/// </summary>
public sealed class BosLevelSceneModelReaderTests
{
    private const string Untextured = BosLevelSceneWorld.UntexturedMaterialName;

    private static readonly string[] DrawnNodes = ["element:0", "element:1", "element:2", "water:3"];

    private static readonly string[] MarkerNodes = ["placement:0", "placement:2"];

    private static readonly string[] RowKinds =
    [
        BosLevelSceneNativeState.LevelKind, BosLevelSceneNativeState.WorldKind, BosLevelSceneNativeState.ElementsKind,
        BosLevelSceneNativeState.GeometryKind, BosLevelSceneNativeState.TexturesKind, BosLevelSceneNativeState.PassesKind,
        BosLevelSceneNativeState.AlphaKind, BosLevelSceneNativeState.AlphaElementsKind,
        BosLevelSceneLightingNativeState.LightingKind, BosLevelSceneLightingNativeState.LightingElementsKind,
        BosLevelSceneNativeState.WaterKind, BosLevelSceneNativeState.PlacementsKind,
        BosLevelSceneObjectNativeState.ObjectsKind, BosLevelSceneObjectNativeState.DocumentsKind
    ];

    /// <summary>
    ///     The level composes into the world root, three element nodes, the water node, the markers node and two marker
    ///     nodes, under the composer's one helper root: 9 nodes, 4 meshes (three elements and the shared water quad),
    ///     4 materials (two textured, the shared untextured, the water), 3 images and 2 palettes. Control: the element whose
    ///     texture cell is 0 has no node of its own material, and the two placements that are not positions have no node.
    /// </summary>
    [Fact]
    public void Read_ComposesOneNodePerDrawnElementTheWaterQuadAndTheMarkers()
    {
        var document = Read(Fixture.Files()).Document;

        Assert.Equal(BosLevelSceneFormat.FormatId, document.SourceFormat);
        Assert.Equal(Fixture.LongName, document.Name);
        Assert.Equal(9, document.Nodes.Count);
        Assert.Equal((4, 4, 3, 2), (document.Meshes.Count, document.Materials.Count, document.Images.Count,
            document.Palettes.Count));
        Assert.All(DrawnNodes, name => Assert.NotNull(Node(document, name).MeshIndex));
        Assert.All(MarkerNodes, name => Assert.Null(Node(document, name).MeshIndex));
        Assert.DoesNotContain(document.Nodes, node => node.Name is "placement:1" or "placement:3" or "element:3");
        var scene = document.Scenes[document.DefaultSceneIndex];
        var helper = document.Nodes[Assert.Single(scene.RootNodeIndices)];
        Assert.Equal(BosLevelSceneComposition.WorldIdentity, helper.Name);
        Assert.Equal(Matrix4x4.Identity, helper.LocalTransform);
        Assert.Equal(DrawnNodes.Length + 1, document.Nodes[Assert.Single(helper.Children)].Children.Count);
        Assert.Null(document.ReflectedFaces);
        Assert.All(document.Materials, static material => Assert.True(material.DoubleSided));
        Assert.Equal(1, document.Materials.Count(static material => material.Name == Untextured));
    }

    /// <summary>
    ///     Placement rule 5.1, world = R (v + p) / 4 with z only divided: every vertex of every drawn element lies inside
    ///     the element's own stored box. The mirrored element (rotation code 1) keeps a determinant -1 transform and the
    ///     quarter-turned one a determinant +1. Controls on the same vertices: dropping the mirror puts element 1 at x 50 to
    ///     66, outside its box (-66 to -50); rotating before adding the position, (R v + p) / 4, puts element 2's
    ///     (64, 0) vertex at (4, 24), outside its box.
    /// </summary>
    [Fact]
    public void Read_PlacesElementsBy_R_Of_V_Plus_P_OverFour_AndKeepsTheMirror()
    {
        var document = Read(Fixture.Files()).Document;

        Assert.Equal(1f, World(document, NodeIndex(document, "element:0")).GetDeterminant(), 5);
        Assert.Equal(-1f, World(document, NodeIndex(document, "element:1")).GetDeterminant(), 5);
        Assert.Equal(1f, World(document, NodeIndex(document, "element:2")).GetDeterminant(), 5);
        AssertInsideBox(document, "element:0", new Vector3(10, 20, 3), new Vector3(26, 36, 3));
        AssertInsideBox(document, "element:1", new Vector3(-66, 10, 2), new Vector3(-50, 26, 2));
        AssertInsideBox(document, "element:2", new Vector3(-24, 4, 1), new Vector3(-8, 20, 1));

        // ⛔ Control 1: the same vertices placed without the mirror, (v + p) / 4, land at x 50 to 66.
        var local = Positions(document, "element:1");
        Assert.All(local, static v => Assert.InRange((v.X * 4 + 200) / 4, 50f, 66f));

        // ⛔ Control 2: (R v + p) / 4 with R the quarter turn (x, y) -> (-y, x): R (64, 0) = (0, 64), plus p = (16, 32),
        // puts stored (64, 0) at (4, 24), right of the box.
        var rival = (new Vector2(0, 64) + new Vector2(16, 32)) / 4;
        Assert.Equal(new Vector2(4, 24), rival);
        Assert.False(rival.X is >= -24 and <= -8);
    }

    /// <summary>
    ///     The water element is a flat quad over (round(minX), round(minY)) with side round(maxX - minX) at pz / 4: its
    ///     corners land at (100, 200, 30) and (220, 320, 30), bound to the slot-7 texture through a blend material.
    ///     Control: the stored z, 120, is four times the drawn height, and the box's own z (30) agrees only with pz / 4.
    /// </summary>
    [Fact]
    public void Read_DrawsWaterAsAFlatQuadAtPzOverFourWithABlendMaterial()
    {
        var document = Read(Fixture.Files()).Document;
        var index = NodeIndex(document, "water:3");
        var world = World(document, index);

        Assert.Equal(new Vector3(100, 200, 30), Vector3.Transform(Vector3.Zero, world));
        Assert.Equal(new Vector3(220, 320, 30), Vector3.Transform(new Vector3(1, 1, 0), world));
        var mesh = document.Meshes[document.Nodes[index].MeshIndex!.Value];
        var material = document.Materials[Assert.Single(mesh.Primitives).MaterialIndex!.Value];
        Assert.Equal(BosLevelSceneWorld.WaterName, material.Name);
        Assert.Equal(SceneAlphaMode.Blend, material.AlphaMode);
        var binding = Assert.NotNull(material.Texture);
        Assert.NotNull(document.Images[binding.ImageIndex].Source?.Derivation?.Payload);

        // ⛔ Control: pz itself would float the quad 90 units above the element's stored box.
        Assert.NotEqual(Fixture.WaterZ, (short)world.M43);
        Assert.Equal(30f, world.M43);
    }

    /// <summary>
    ///     The element naming texture cell 0 draws with the shared untextured material (no texture), its UVs in texel
    ///     units over 16 (no width normalizes them), and the diagnostic says so; the two textured elements, plain (flags
    ///     0x0001), each bind their own image with a palette and a PNG payload through an OPAQUE material, the source and
    ///     the PNG declaring Opaque alpha (slice S10: a plain element's alpha only darkens). Control: a 16 x 16
    ///     normalization would put slot 3's U (49) at 49 / 256, not 49 / 16.
    /// </summary>
    [Fact]
    public void Read_BindsTheCellZeroElementToTheUntexturedMaterial()
    {
        var document = Read(Fixture.Files()).Document;
        var primitive = Primitive(document, "element:2");
        var material = document.Materials[primitive.MaterialIndex!.Value];

        Assert.Equal(Untextured, material.Name);
        Assert.Null(material.Texture);
        Assert.Contains(primitive.Vertices, static v => Math.Abs(v.TexCoord.X - 49f / 16f) < 1e-6);
        Assert.DoesNotContain(primitive.Vertices, static v => Math.Abs(v.TexCoord.X - 49f / 256f) < 1e-6);
        Assert.Contains("1 element(s) drawn with the untextured material: 1 name texture cell 0",
            Diagnostic(document, BosLevelSceneDiagnostics.Untextured), StringComparison.Ordinal);
        foreach (var name in new[] { "element:0", "element:1" })
        {
            var textured = document.Materials[Primitive(document, name).MaterialIndex!.Value];
            Assert.Equal(SceneAlphaMode.Opaque, textured.AlphaMode);
            var image = document.Images[Assert.NotNull(textured.Texture).ImageIndex].Source!;
            Assert.Equal(SceneImageOrigin.Derived, image.Origin);
            Assert.NotNull(image.PaletteIndex);
            Assert.Equal(BosLevelSceneTextures.PngContainer, image.Derivation!.Payload!.Container);
            Assert.Equal(SceneAlphaMeaning.Opaque, image.Descriptor.AlphaMeaning);
            Assert.Equal(SceneAlphaMeaning.Opaque, image.Derivation.Descriptor!.AlphaMeaning);
        }
    }

    /// <summary>
    ///     Each placement that is a position (Player1 and the record placement) is a non-drawing Marker node at its x, y, z
    ///     under the markers node, the one member of the default-off <c>scene.markers</c> set; charAmbient_Light and the
    ///     name that keys no record stay native rows. Control: the light entry's row carries its kind and no node.
    /// </summary>
    [Fact]
    public void Read_MakesMarkersOfPositionsAndKeepsTheLightNameNative()
    {
        var result = Read(Fixture.Files());
        var document = result.Document;

        var markers = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Markers));
        Assert.False(markers.DefaultOn);
        var holder = Assert.Single(markers.Members);
        Assert.Equal(BosLevelSceneWorld.MarkersNodeName, document.Nodes[holder].Name);
        Assert.Equal(MarkerNodes, document.Nodes[holder].Children.Select(child => document.Nodes[child].Name));
        Assert.All(document.Nodes[holder].Children,
            child => Assert.Equal(SceneNodeRole.Marker, document.Nodes[child].Role));
        Assert.Equal(new Vector3(10, 20, 30), Node(document, "placement:0").LocalTransform.Translation);
        Assert.Equal(new Vector3(40, 50, 60), Node(document, "placement:2").LocalTransform.Translation);
        Assert.All(document.LayerSets.Where(set => set.Id != markers.Id),
            static set => Assert.Empty(set.Members));

        var entries = Row(document, BosLevelSceneNativeState.PlacementsKind)["entries"]!.AsArray();
        Assert.Equal(4, entries.Count);
        Assert.Equal("Light", entries[1]!["kind"]!.GetValue<string>());
        Assert.Equal("charAmbient_Light", entries[1]!["name"]!.GetValue<string>());
        Assert.Null(entries[1]!["node"]);
        Assert.Equal("Unresolved", entries[3]!["kind"]!.GetValue<string>());
        Assert.Equal(0, entries[2]!["record"]!["class"]!.GetValue<int>());
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("placement:1").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("placement:2").Kind);
    }

    /// <summary>
    ///     Orientation by vertex normals: of each packet's two strip triangles the first agrees with the +Z normals and the
    ///     second, wound against them, is emitted with its corners 2 and 3 swapped, so every emitted triangle faces +Z.
    ///     Control: the strip order itself winds the second triangle to -Z.
    /// </summary>
    [Fact]
    public void Read_OrientsEveryKeptTriangleByItsVertexNormals()
    {
        var document = Read(Fixture.Files()).Document;
        var primitive = Primitive(document, "element:0");

        Assert.Equal(2, primitive.Indices.Count / 3);
        for (var i = 0; i < primitive.Indices.Count; i += 3)
        {
            Assert.True(Facing(primitive.Vertices, primitive.Indices[i], primitive.Indices[i + 1],
                primitive.Indices[i + 2]) > 0);
        }

        // ⛔ Control: the strip's own second triangle, pool vertices (1, 2, 3), faces -Z.
        Vector3[] pool = [Vector3.Zero, new(16, 0, 0), new(0, 16, 0), new(16, 16, 0)];
        Assert.True(Vector3.Cross(pool[2] - pool[1], pool[3] - pool[1]).Z < 0);
        var arrays = Row(document, BosLevelSceneNativeState.GeometryKind)["arrays"]!.AsArray();
        Assert.Equal(2, arrays.Count);
        Assert.All(arrays, static row =>
        {
            Assert.Equal(1, row![5]!.GetValue<int>());
            Assert.Equal(1, row[6]!.GetValue<int>());
        });
    }

    /// <summary>
    ///     A stored zero normal (packet B's pool vertex 2) is recomputed from its incident triangles, (0, 0, 1) here, and
    ///     counted; every emitted normal is a unit vector. Control: the stored normal itself is (0, 0, 0).
    /// </summary>
    [Fact]
    public void Read_RepairsAZeroStoredNormalFromItsFaces()
    {
        var document = Read(Fixture.Files()).Document;
        var primitive = Primitive(document, "element:2");

        Assert.All(primitive.Vertices, static v => Assert.Equal(1f, v.Normal.Length(), 5));
        Assert.All(primitive.Vertices, static v => Assert.Equal(Vector3.UnitZ, v.Normal));
        var arrays = Row(document, BosLevelSceneNativeState.GeometryKind)["arrays"]!.AsArray();
        var untextured = Assert.Single(arrays, static row => row![1]!.GetValue<int>() == 0);
        Assert.Equal((1, 1, 0), (untextured![10]!.GetValue<int>(), untextured[12]!.GetValue<int>(),
            untextured[13]!.GetValue<int>()));
        Assert.Contains("1 zero and 0 short stored normals: 1 recomputed", Diagnostic(document,
            BosLevelSceneDiagnostics.Normals), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each distinct packet is decoded once and its arrays built once per texture size: elements 0 and 1 name packet A
    ///     with two 16 x 16 textures and share one array set; element 2 builds its own. The two meshes of elements 0 and 1
    ///     carry identical vertices.
    /// </summary>
    [Fact]
    public void Read_DecodesEachPacketOnceAndReusesItsArrays()
    {
        var document = Read(Fixture.Files()).Document;
        var geometry = Row(document, BosLevelSceneNativeState.GeometryKind);

        Assert.Equal(2, geometry["packets"]!.AsArray().Count);
        Assert.Equal(2, geometry["arrays"]!.AsArray().Count);
        Assert.Equal(Primitive(document, "element:0").Vertices, Primitive(document, "element:1").Vertices);
        Assert.NotSame(document.Meshes[Node(document, "element:0").MeshIndex!.Value],
            document.Meshes[Node(document, "element:1").MeshIndex!.Value]);
    }

    /// <summary>An inspection read decodes no pixel and builds the same nodes, meshes, materials and bindings.</summary>
    [Fact]
    public void Read_InspectionBuildsTheSameDocumentWithoutPixels()
    {
        var conversion = Read(Fixture.Files()).Document;
        var inspection = Read(Fixture.Files(), purpose: ModelReadPurpose.Inspection).Document;

        Assert.Equal(conversion.Nodes.Select(static n => n.Name), inspection.Nodes.Select(static n => n.Name));
        Assert.Equal(conversion.Materials.Select(static m => (m.Name, m.Texture?.ImageIndex)),
            inspection.Materials.Select(static m => (m.Name, m.Texture?.ImageIndex)));
        Assert.All(inspection.Images.Where(static image => image.Name != "water"),
            static image => Assert.Null(image.Source!.Derivation!.Payload));
        Assert.All(conversion.Images.Where(static image => image.Name != "water"),
            static image => Assert.NotNull(image.Source!.Derivation!.Payload));
    }

    /// <summary>
    ///     The native rows: one of each kind for this small level, the S4 kinds then, since slice S9b, the two object rows
    ///     (the fixture's 24-byte class-0 record is a drawn-class placement refused as too short for the actor fields, see
    ///     BosLevelSceneObjectTests); the element row records element 1's determinant -1 and element 2's outcome; with full
    ///     native detail the level, world and pack rows retain their raw bytes and no object row holds any.
    /// </summary>
    [Fact]
    public void Read_KeepsTheNativeRows()
    {
        var metadata = Read(Fixture.Files()).Document;
        var full = Read(Fixture.Files(), detail: ModelNativeDetail.Full).Document;

        Assert.Equal(RowKinds, metadata.NativeStates.Select(static row => row.Kind));
        Assert.All(metadata.NativeStates, static row => Assert.False(row.HasRawContent));
        Assert.Equal(3, full.NativeStates.Count(static row => row.HasRawContent));
        var elements = Row(metadata, BosLevelSceneNativeState.ElementsKind)["elements"]!.AsArray();
        Assert.Equal(-1d, elements[Fixture.MirroredElement]![10]!.GetValue<double>());
        Assert.Equal("Untextured", elements[Fixture.UntexturedElement]![2]!.GetValue<string>());
        Assert.Equal("Water", elements[Fixture.WaterElement]![2]!.GetValue<string>());
    }

    /// <summary>
    ///     The coverage declares the 2 records, the 8 regions of the world's census (header, the region at 0xB8, the kd-tree,
    ///     the elements, two packets, the water record and the cell table), the 4 elements, the 2 descriptors and the 4
    ///     placements, and classifies each once: 14 typed, 6 native only (the class-0 record, the region at 0xB8, the
    ///     kd-tree, the water record, the light and the unresolved placement), none dropped.
    /// </summary>
    [Fact]
    public void Read_ClassifiesEveryCensusElementOnce()
    {
        var coverage = Read(Fixture.Files()).Coverage;

        Assert.Equal((20, 14, 6, 0), (coverage.TotalCount, coverage.TypedCount, coverage.NativeOnlyCount,
            coverage.DroppedCount));
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("record:0").Kind);
        Assert.Contains("1 placement(s) name it", coverage.GetClassification("record:1").Reason,
            StringComparison.Ordinal);
        Assert.Equal(ModelSourceCoverageKind.Typed,
            coverage.GetClassification("descriptor:" + Fixture.Cell + "@" + Fixture.FirstDescriptor).Kind);
        Assert.All(Enumerable.Range(0, 4),
            k => Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("element:" + k).Kind));
    }

    /// <summary>
    ///     The diagnostics: the frame, orientation, mirrored, untextured, water, markers and collision codes, the alpha
    ///     and the Assumed lighting notes (slice S10), and the load note naming the clumps the source does not hold; no
    ///     non-unit rotation (element 2 stores a unit quarter turn), no pass (no flag-0x10 element) and no refusal.
    /// </summary>
    [Fact]
    public void Read_RaisesOneDiagnosticPerCode()
    {
        var document = Read(Fixture.Files()).Document;
        var codes = document.Diagnostics.Select(static d => d.Code).ToList();

        Assert.Equal(codes.Distinct(StringComparer.Ordinal), codes);
        Assert.Contains(BosLevelSceneDiagnostics.Frame, codes);
        foreach (var code in new[] { BosLevelSceneDiagnostics.Frame, BosLevelSceneDiagnostics.Orientation,
                     BosLevelSceneDiagnostics.Mirrored })
        {
            Assert.Equal(SceneDiagnosticSeverity.Information,
                Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == code).Severity);
        }

        foreach (var code in new[] { BosLevelSceneDiagnostics.Load, BosLevelSceneDiagnostics.Alpha,
                     BosLevelSceneDiagnostics.Lighting, BosLevelSceneDiagnostics.Water, BosLevelSceneDiagnostics.Markers })
        {
            Assert.Equal(SceneDiagnosticSeverity.Warning,
                Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == code).Severity);
        }
        Assert.Contains(BosLevelSceneDiagnostics.Alpha, codes);
        Assert.Contains(BosLevelSceneDiagnostics.Lighting, codes);
        Assert.Contains("1 mirrored element(s)", Diagnostic(document, BosLevelSceneDiagnostics.Mirrored),
            StringComparison.Ordinal);
        Assert.Contains("1 of 1 water element(s)", Diagnostic(document, BosLevelSceneDiagnostics.Water),
            StringComparison.Ordinal);
        Assert.Contains("2 of 4 placements are marker nodes", Diagnostic(document, BosLevelSceneDiagnostics.Markers),
            StringComparison.Ordinal);
        Assert.Contains(Fixture.Code + "_S.CLP: not found", Diagnostic(document, BosLevelSceneDiagnostics.Load),
            StringComparison.Ordinal);
        Assert.DoesNotContain(BosLevelSceneDiagnostics.NonUnitRotation, codes);
        Assert.DoesNotContain(BosLevelSceneDiagnostics.Passes, codes);
        Assert.DoesNotContain(BosLevelSceneDiagnostics.RefusedElements, codes);
    }

    /// <summary>
    ///     A level file with two level records is a master table: refused (NotSupported) with the locator's message, the
    ///     shape ALL.DDF's refusal takes. Control: the one-record file reads.
    /// </summary>
    [Fact]
    public void Read_RefusesAMasterTable()
    {
        var error = Assert.Throws<NotSupportedException>(() => Read(Fixture.Files(2)));

        Assert.Equal(Fixture.Code + ".DDF: master table, not a level (2 level records: open a level's own .DDF).",
            error.Message);
        Assert.NotNull(Read(Fixture.Files()).Document);
    }

    /// <summary>The game option: absent, auto, bos and the enum name read; another game is refused.</summary>
    [Fact]
    public void Read_AcceptsOnlyItsOwnGameOption()
    {
        foreach (var value in new[] { "auto", "bos", "FalloutBrotherhoodOfSteel" })
        {
            Assert.NotNull(Read(Fixture.Files(), options: Options(value)).Document);
        }

        Assert.Throws<ArgumentException>(() => Read(Fixture.Files(), options: Options("battlespire")));
    }

    /// <summary>
    ///     The probe: the level file (complete in the prefix, one class-8 record) is Supported Tentative; the two-record
    ///     file is Unsupported Confirmed with the read's own wording; and neither the BS6 probe nor this one claims the
    ///     other's file.
    /// </summary>
    [Fact]
    public void Probe_SupportsALevelFileAndRefusesAMasterTable()
    {
        var level = Probe(Fixture.DataFile());
        var master = Probe(Fixture.DataFile(2));

        Assert.Equal((ModelProbeKind.Supported, ModelProbeConfidence.Tentative), (level.Kind, level.Confidence));
        Assert.Equal((ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed), (master.Kind, master.Confidence));
        Assert.Equal(Fixture.Code + ".DDF: master table, not a level (2 level records: open a level's own .DDF).",
            master.Reason);
        Assert.Equal(ModelProbeKind.NotAModel,
            new BethesdaMultitool.Core.Modeling.Scene.Battlespire.Bs6SceneModelReader()
                .Probe(Candidate(Fixture.DataFile())).Kind);
    }

    /// <summary>
    ///     The registry holds the reader once and claims a level file only through it (one match, so no other registered
    ///     probe also recognizes it); zero bytes are no model; the reader declares 3D.
    /// </summary>
    [Fact]
    public void Registry_ClaimsALevelFileOnlyThroughThisReader()
    {
        var registry = BethesdaSceneRegistration.CreateReaders();
        Assert.Single(registry.Registrations, static r => r.FormatId == BosLevelSceneFormat.FormatId);

        var selection = registry.Probe(Candidate(Fixture.DataFile()), TestContext.Current.CancellationToken);

        Assert.Equal(ModelSourceSelectionKind.Supported, selection.Kind);
        Assert.Equal(BosLevelSceneFormat.FormatId, Assert.Single(selection.Matches).FormatId);
        Assert.IsType<BosLevelSceneModelReader>(selection.Reader);
        Assert.Equal(ModelSourceSelectionKind.NotAModel,
            registry.Probe(Candidate(new byte[1024]), TestContext.Current.CancellationToken).Kind);
        Assert.Equal(SceneDimension.ThreeD, SceneDimension.Describe(new BosLevelSceneModelReader().FormatMetadata));
    }

    private static ModelProbeResult Probe(byte[] bytes)
    {
        return new BosLevelSceneModelReader().Probe(Candidate(bytes));
    }

    private static ModelSourceCandidate Candidate(byte[] bytes)
    {
        var entry = new Slfx77.Multitool.Core.Assets.AssetEntry(
            new Slfx77.Multitool.Core.Assets.AssetReference("probe", Fixture.DataFilePath), bytes.Length);
        return new ModelSourceCandidate(entry, bytes, isComplete: true);
    }

    private static Dictionary<string, string> Options(string game)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal) { [BethesdaModelRegistration.GameOption] = game };
    }

    private static ScenePrimitive Primitive(ModelDocument document, string name)
    {
        return Assert.Single(document.Meshes[Node(document, name).MeshIndex!.Value].Primitives);
    }

    private static List<Vector3> Positions(ModelDocument document, string name)
    {
        return [.. Primitive(document, name).Vertices.Select(static v => v.Position)];
    }

    private static void AssertInsideBox(ModelDocument document, string name, Vector3 min, Vector3 max)
    {
        var world = World(document, NodeIndex(document, name));
        foreach (var position in Positions(document, name))
        {
            var placed = Vector3.Transform(position, world);
            Assert.InRange(placed.X, min.X - 1e-4f, max.X + 1e-4f);
            Assert.InRange(placed.Y, min.Y - 1e-4f, max.Y + 1e-4f);
            Assert.InRange(placed.Z, min.Z - 1e-4f, max.Z + 1e-4f);
        }
    }

    private static float Facing(IReadOnlyList<SceneVertex> vertices, int a, int b, int c)
    {
        var p = vertices[a].Position;
        return Vector3.Dot(Vector3.Cross(vertices[b].Position - p, vertices[c].Position - p), vertices[a].Normal);
    }
}
