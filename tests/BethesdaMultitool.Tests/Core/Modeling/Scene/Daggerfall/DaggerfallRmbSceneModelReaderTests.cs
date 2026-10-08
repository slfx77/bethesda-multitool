using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall RMB exterior block scene reader (cut-2 slice S4) on synthetic blocks written by an independent writer
///     (<see cref="DaggerfallTestRmbBuilder" />): FALL.EXE's sub-block composition (the far-edge reflection, offsets turned
///     by Ry(-yaw), the mesh by Ry(-(model yaw + sub-block yaw))) equal to the legacy assembler's, the block's own models
///     and flats at the far-edge origin, flats neither lifted nor full bright, sub-block flats, interiors and ground kept
///     native, an empty block read as an empty scene, the probe's exact arithmetic, and the location composition. Expected
///     values are worked out from FALL.EXE's rules (RE-26) and checked by an independent Python walk
///     (TestOutput/daggerfall-rmb-scene-reader-20261008/scripts/synthetic_expected.py), never from the reader.
/// </summary>
public sealed class DaggerfallRmbSceneModelReaderTests
{
    /// <summary>
    ///     A model at (100, -8, 200), yaw 512, in a sub-block at slot (1000, 500) turned 512 lands where FALL.EXE puts it:
    ///     X = 1000 + (0 x 100 - 1 x 200) = 800, Z = 4096 - 500 + (1 x 100 + 0 x 200) = 3696, so 256 (800, 8, 4096 - 3696) =
    ///     (204800, 2048, 102400), its mesh turned by Ry(-1024), diag(-1, 1, -1) under Q R Q; a model at the origin, yaw
    ///     512, in an unturned sub-block at (2000, 3000) lands at (512000, 0, 768000) turned [[0,0,1],[0,1,0],[-1,0,0]].
    ///     Both are rotations, and both equal the legacy assembler's transforms carried into the document frame. Rejects
    ///     Ry(+yaw) for the offset (X 1,200) and a sub-block position without the far-edge reflection (z 894,976).
    /// </summary>
    [Fact]
    public void SubBlockModels_LandWhereFallExeComposesThem_AndMatchTheLegacyAssembler()
    {
        var builder = new DaggerfallTestRmbBuilder();
        var turned = builder.AddSubBlock(1000, 500, 512);
        builder.AddExteriorModel(turned, DaggerfallRmbSceneTestSupport.MeshId, (100, -8, 200), 512);
        var plain = builder.AddSubBlock(2000, 3000, 0);
        builder.AddExteriorModel(plain, DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0), 512);
        var bytes = builder.Build();
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, DaggerfallSceneTestSupport.Companions()).Document;

        Assert.Equal(DaggerfallRmbSceneFormat.FormatId, document.SourceFormat);
        var first = DaggerfallRmbSceneTestSupport.Root(document, "sub:0/model:0");
        var second = DaggerfallRmbSceneTestSupport.Root(document, "sub:1/model:0");
        Bs6SceneTestSupport.MatrixMatches(first.LocalTransform,
            [-1, 0, 0, 204800, 0, 1, 0, 2048, 0, 0, -1, 102400, 0, 0, 0, 1], 0);
        Bs6SceneTestSupport.MatrixMatches(second.LocalTransform,
            [0, 0, 1, 512000, 0, 1, 0, 0, -1, 0, 0, 768000, 0, 0, 0, 1], 0);
        Assert.NotEqual(1200f * 256, first.LocalTransform.M41);
        Assert.NotEqual(894976f, first.LocalTransform.M43);
        Assert.All(new[] { first, second }, static root =>
            Assert.Equal(1, DaggerfallSceneTestSupport.Determinant(root.LocalTransform), 9));
        Assert.Equal(document.Nodes[Assert.Single(first.Children)].MeshIndex,
            document.Nodes[Assert.Single(second.Children)].MeshIndex);
        Assert.Null(document.ReflectedFaces);

        var parsed = DaggerfallRmbBlock.Parse(bytes, "TESTAA00.RMB");
        var mesh = new XnGineTriangleMesh(1, 1f, Vector3.One,
            [new XnGineSubMesh(0, 0, [new XnGineVertex(Vector3.Zero, Vector3.UnitY, Vector2.Zero)], [0, 0, 0])]);
        var legacy = DaggerfallBlockSceneAssembler.Assemble("TESTAA00.RMB", parsed.SubRecords, _ => mesh);
        Assert.Equal(2, legacy.Instances.Count);
        foreach (var (instance, root) in legacy.Instances.Zip(new[] { first, second }))
        {
            var (linear, translation) = DaggerfallRmbSceneTestSupport.Difference(root.LocalTransform,
                DaggerfallRmbSceneTestSupport.LegacyInDocument(instance.Transform));
            Assert.True(linear < 1e-5 && translation < 0.1,
                string.Create(CultureInfo.InvariantCulture, $"{root.Name}: linear {linear}, translation {translation}"));
        }
    }

    /// <summary>
    ///     The sub-block's position is the engine's one reflection, about the block's far edge (sub_1E854: Z = Z0 - slot.z
    ///     with Z0 = 4096): a model at the origin of a sub-block at slot z = 1000 sits at engine Z 3096, document z
    ///     256 x 1000 = 256,000; a model offset z = 1000 in a sub-block at slot z = 0 is added unreflected, engine Z 5096,
    ///     document z -256,000. A reading that also reflects the offset would put both at 256,000.
    /// </summary>
    [Fact]
    public void SubBlockPosition_IsReflectedAboutTheFarEdge_AndTheOffsetIsNot()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddExteriorModel(builder.AddSubBlock(0, 1000, 0), DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0));
        builder.AddExteriorModel(builder.AddSubBlock(0, 0, 0), DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 1000));
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        Assert.Equal(new Vector3(0, 0, 256000),
            DaggerfallRmbSceneTestSupport.Root(document, "sub:0/model:0").LocalTransform.Translation);
        Assert.Equal(new Vector3(0, 0, -256000),
            DaggerfallRmbSceneTestSupport.Root(document, "sub:1/model:0").LocalTransform.Translation);
    }

    /// <summary>
    ///     A block with no sub-block reads its own scenery: the misc model at (3000, -40, -500), yaw -512, sits at
    ///     (X0 + x, y, Z0 + z) = (3000, -40, 3596) natively, 256 (3000, 40, 500) in the document, turned by Ry(512) under
    ///     Q R Q, [[0,0,-1],[0,1,0],[1,0,0]] as column rows; the TEXTURE.210 flat at (100, -4, -200) sits at (25600, 1024,
    ///     51200) with no rotation, a 2 x 4 quad NOT lifted (its bottom on the stored point: corners (-256, 1024) and
    ///     (256, 0), where the RDB rule would hang it one block unit lower) and lit (the RDB rule draws TEXTURE.210 unlit);
    ///     the TEXTURE.199 flat joins the default-off editor layer set; and the misc-rotation inference and the vertical
    ///     rule are reported.
    /// </summary>
    [Fact]
    public void ZeroSubBlockBlock_ReadsItsOwnModelsAndFlats()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (3000, -40, -500), -512);
        builder.AddMiscFlat((100, -4, -200), 210, 0);
        builder.AddMiscFlat((0, 0, -100), 199, 0);
        var result = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions());
        var document = result.Document;

        Bs6SceneTestSupport.MatrixMatches(DaggerfallRmbSceneTestSupport.Root(document, "misc/model:0").LocalTransform,
            [0, 0, -1, 768000, 0, 1, 0, 10240, 1, 0, 0, 128000, 0, 0, 0, 1], 0);
        var flat = DaggerfallRmbSceneTestSupport.Root(document, "misc/flat:0");
        Assert.Equal(Matrix4x4.Identity with { M41 = 25600, M42 = 1024, M43 = 51200 }, flat.LocalTransform);
        var sprite = document.Nodes[Assert.Single(flat.Children)];
        var quad = Assert.Single(document.Meshes[sprite.MeshIndex!.Value].Primitives);
        Assert.Equal(new Vector3(-256, 1024, 0), quad.Vertices[0].Position);
        Assert.Equal(new Vector3(256, 0, 0), quad.Vertices[2].Position);
        Bs6SceneTestSupport.FlatQuadLayout(quad);
        Assert.False(document.Materials[quad.MaterialIndex!.Value].Unlit);
        Assert.Equal(SceneBillboardAim.CameraPlane, Assert.IsType<SceneBillboard>(sprite.Billboard).Aim);

        var editor = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor));
        Assert.False(editor.DefaultOn);
        var editorRoot = document.Nodes.ToList().FindIndex(static node => node.Name == "misc/flat:1");
        Assert.Equal(new[] { editorRoot }, editor.Members);
        foreach (var code in new[]
                 {
                     DaggerfallRmbSceneDiagnostics.MiscRotationInferred, DaggerfallRmbSceneDiagnostics.VerticalNotModeled,
                     DaggerfallRmbSceneDiagnostics.GroundNative, DaggerfallSceneDiagnostics.FlatPresentation,
                     DaggerfallSceneDiagnostics.EditorFlats
                 })
        {
            Assert.Contains(document.Diagnostics, diagnostic => diagnostic.Code == code);
        }

        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.NothingPlaced);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("misc/model:0").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("misc/flat:0").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("ground").Kind);
        Assert.Equal(0, result.Coverage.DroppedCount);
    }

    /// <summary>
    ///     The same TEXTURE.210 sprite under the RDB rule (an RDB flat) hangs from the RDB loader's lift and is unlit, under
    ///     the RMB rule (a misc flat) stands on its point and is lit: the two styles of one flat builder differ only there.
    /// </summary>
    [Fact]
    public void FlatStyles_DifferOnlyInLiftAndBrightness()
    {
        var rdb = new DaggerfallTestBlockBuilder();
        rdb.AddFlat(0, (0, 0, 0), 210, 0);
        var rdbDocument = DaggerfallSceneTestSupport.ReadBlock(rdb.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;
        var rmb = new DaggerfallTestRmbBuilder();
        rmb.AddMiscFlat((0, 0, 0), 210, 0);
        var rmbDocument = DaggerfallRmbSceneTestSupport.ReadBlock(rmb.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        var rdbSprite = rdbDocument.Nodes[Assert.Single(DaggerfallSceneTestSupport.Root(rdbDocument, "flat:0").Children)];
        var rmbSprite = rmbDocument.Nodes[Assert.Single(DaggerfallRmbSceneTestSupport.Root(rmbDocument, "misc/flat:0").Children)];
        var rdbQuad = Assert.Single(rdbDocument.Meshes[rdbSprite.MeshIndex!.Value].Primitives);
        var rmbQuad = Assert.Single(rmbDocument.Meshes[rmbSprite.MeshIndex!.Value].Primitives);
        Assert.Equal(new Vector3(256, -512, 0), rdbQuad.Vertices[2].Position);
        Assert.Equal(new Vector3(256, 0, 0), rmbQuad.Vertices[2].Position);
        Assert.True(rdbDocument.Materials[rdbQuad.MaterialIndex!.Value].Unlit);
        Assert.False(rmbDocument.Materials[rmbQuad.MaterialIndex!.Value].Unlit);
        Assert.Contains(rmbDocument.NativeStates, static row => row.Kind == DaggerfallSceneFlatStyle.RmbBlock.SpriteKind);
        Assert.DoesNotContain(rmbDocument.NativeStates, static row => row.Kind == DaggerfallSceneFlats.SpriteKind);
    }

    /// <summary>
    ///     A block that places nothing (retail: 22 blocks with no sub-block, model or flat) is read, not declined: its
    ///     document holds an empty scene, the block row and the nothing-placed and ground diagnostics.
    /// </summary>
    [Fact]
    public void EmptyBlock_ReadsAsAnEmptyScene()
    {
        var result = DaggerfallRmbSceneTestSupport.ReadBlock(new DaggerfallTestRmbBuilder().Build(),
            DaggerfallSceneTestSupport.Companions());
        var document = result.Document;

        Assert.Empty(document.Meshes);
        Assert.Empty(Assert.Single(document.Scenes).RootNodeIndices);
        Assert.Contains(document.NativeStates, static row => row.Kind == DaggerfallRmbSceneNativeState.BlockKind);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.NothingPlaced);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.GroundNative);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("header").Kind);
    }

    /// <summary>
    ///     A sub-block's exterior flat keeps its native row with the reason (FALL.EXE's composition of it was not read) and
    ///     no root; its interior set is counted in the block row and never resolved (the interior model's id is not asked
    ///     for, so the scene holds one mesh); both are NativeOnly in the census and reported.
    /// </summary>
    [Fact]
    public void SubBlockFlatsAndInteriors_StayNative()
    {
        var builder = new DaggerfallTestRmbBuilder();
        var sub = builder.AddSubBlock(512, 512, 0);
        builder.AddExteriorModel(sub, DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0));
        builder.AddExteriorFlat(sub, (10, 0, 10), 210, 0);
        builder.AddInteriorModel(sub, DaggerfallRmbSceneTestSupport.OtherMeshId, (0, 0, 0));
        var result = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions());
        var document = result.Document;

        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "sub:0/flat:0"));
        Assert.True(DaggerfallRmbSceneTestSupport.HasNode(document, "sub:0/model:0"));
        Assert.Single(document.Meshes);
        using var flats = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.FlatsKind).PayloadJson);
        var row = Assert.Single(flats.RootElement.GetProperty("flats").EnumerateArray());
        Assert.Equal(nameof(DaggerfallRmbSceneObjectKind.SubBlockFlat), row.GetProperty("kind").GetString());
        Assert.Equal(DaggerfallRmbSceneNativeState.SubBlockFlatReason, row.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("identity").ValueKind);
        using var block = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static candidate => candidate.Kind == DaggerfallRmbSceneNativeState.BlockKind).PayloadJson);
        var sets = Assert.Single(block.RootElement.GetProperty("subBlockSets").EnumerateArray());
        Assert.Equal(1, sets.GetProperty("interior").GetProperty("models").GetInt32());
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("sub:0/flat:0").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("sub:0/interior").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("sub:0/model:0").Kind);
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.SubBlockFlatsNative);
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.InteriorsNative);
    }

    /// <summary>
    ///     An id that resolves to nothing keeps its native row with the reason and no root; the rest is placed; the
    ///     pre-pass counts every model and the block's own flats, never a sub-block flat. Inspection decodes no pixel, a
    ///     conversion read decodes the mesh's and the sprite's records.
    /// </summary>
    [Fact]
    public void UnresolvedIds_StayNative_AndInspectionDecodesNoPixel()
    {
        var builder = new DaggerfallTestRmbBuilder();
        var sub = builder.AddSubBlock(0, 0, 0);
        builder.AddExteriorModel(sub, DaggerfallRmbSceneTestSupport.OtherMeshId, (0, 0, 0));
        builder.AddExteriorModel(sub, 77777, (0, 0, 0));
        builder.AddExteriorFlat(sub, (0, 0, 0), 210, 1);
        builder.AddMiscFlat((0, 0, -10), 210, 0);
        var bytes = builder.Build();
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, DaggerfallSceneTestSupport.Companions(), codec: spy)
            .Document;

        Assert.Equal(0, spy.Calls);
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "sub:0/model:1"));
        using var placements = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.PlacementsKind).PayloadJson);
        var models = placements.RootElement.GetProperty("models");
        Assert.Equal("sub:0/model:0", models[0].GetProperty("identity").GetString());
        Assert.Equal(77777u, models[1].GetProperty("id").GetUInt32());
        Assert.Contains("77777", models[1].GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.MeshUnresolved);
        var prePass = DaggerfallRmbSceneMemory.Measure(
            [new DaggerfallRmbScenePlacedBlock(null, DaggerfallRmbSceneBlock.Parse(bytes, "TESTAA00.RMB"), 0, 0)], true);
        Assert.Equal(new DaggerfallScenePrePass(1, 0, 2, 1, 1, 3), prePass);

        DaggerfallRmbSceneTestSupport.ReadBlock(bytes, DaggerfallSceneTestSupport.Companions(), ModelReadPurpose.Conversion,
            spy);
        Assert.Equal(2, spy.TextureDecodes);
    }

    /// <summary>
    ///     The memory pre-pass reaches the shell: <see cref="DaggerfallSceneMemory.TryEstimate" /> recognizes an RMB item and
    ///     charges its counts at the RDB scene's bounds (one mesh, one flat file, one sprite, two placements).
    /// </summary>
    [Fact]
    public async Task Estimate_RecognizesAnRmbBlock()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddExteriorModel(builder.AddSubBlock(0, 0, 0), DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0));
        builder.AddMiscFlat((0, 0, -10), 210, 0);
        var bytes = builder.Build();
        await using var source = new InMemoryAssetSource("rmb-estimate");
        var item = new ModelSourceItem(source, source.Add("TESTAA00.RMB", bytes));
        var input = ModelInputItem.File(item, Path.Combine(Path.GetTempPath(), "TESTAA00.RMB"));

        Assert.True(DaggerfallSceneMemory.TryEstimate(input, out var estimate, null, TestContext.Current.CancellationToken));
        Assert.Equal(bytes.Length + 128L * 1024, estimate!.SourceBytes);
        Assert.Equal(2L * 1024 * 1024 + 4L * 1024 * 1024 + 1024L * 1024 + 4096 + 4L * 1024 * 1024 + 2 * 4096L +
                     BethesdaModelWorkflow.WriterWorkspaceBytes, estimate.CompanionBytes);
    }

    /// <summary>
    ///     The probe is exact arithmetic on content: a block is Supported and Confirmed; one extra byte, a name that is not
    ///     text and a sub-block size under 34 are not RMB blocks (the extra byte still passes the content test alone, which
    ///     is why the probe adds the exact length); a block of unknown length is Tentative; an RDB block, 512 zero bytes, a
    ///     dungeon record and a BS6 level are not RMB blocks, and the RDB probe does not claim the RMB; the scene registry
    ///     selects the RMB reader alone.
    /// </summary>
    [Fact]
    public void Probe_IsExactArithmetic_AndTheRegistrySelectsTheRmbReader()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddExteriorModel(builder.AddSubBlock(0, 0, 0), DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0));
        builder.AddMiscFlat((0, 0, -10), 210, 0);
        var block = builder.Build();

        var supported = DaggerfallRmbSceneModelProbe.Probe(Candidate(block));
        Assert.Equal(ModelProbeKind.Supported, supported.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, supported.Confidence);
        var longer = block.Concat(new byte[] { 0 }).ToArray();
        Assert.True(DaggerfallRmbBlock.IsRmb(longer));
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRmbSceneModelProbe.Probe(Candidate(longer)).Kind);
        var unnamed = (byte[])block.Clone();
        unnamed[DaggerfallTestRmbBuilder.NameOffset] = 7;
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRmbSceneModelProbe.Probe(Candidate(unnamed)).Kind);
        var tiny = (byte[])block.Clone();
        tiny[DaggerfallTestRmbBuilder.SizesOffset] = 33;
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRmbSceneModelProbe.Probe(Candidate(tiny)).Kind);
        var unknown = new ModelSourceCandidate(new AssetEntry(new AssetReference("memory", "probe/candidate.bin"), null),
            block.AsSpan(0, DaggerfallTestRmbBuilder.FldLength));
        Assert.Equal(ModelProbeConfidence.Tentative, DaggerfallRmbSceneModelProbe.Probe(unknown).Confidence);

        var rdbBuilder = new DaggerfallTestBlockBuilder();
        rdbBuilder.AddFlat(0, (0, 0, 0), 210, 0);
        var rdb = rdbBuilder.Build();
        var dungeon = DaggerfallTestDungeonBuilder.Record("Test Hold", [new DaggerfallTestDungeonBuilder.Slot(0, 0, 0, 2)]);
        var level = new Bs6TestLevelBuilder().Build();
        foreach (var other in new[] { rdb, new byte[512], dungeon, level, new byte[DaggerfallTestRmbBuilder.FldLength] })
        {
            Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRmbSceneModelProbe.Probe(Candidate(other)).Kind);
        }

        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRdbSceneModelProbe.Probe(Candidate(block)).Kind);
        var registry = BethesdaSceneRegistration.CreateReaders();
        Assert.Single(registry.Registrations, static registration => registration.FormatId == DaggerfallRmbSceneFormat.FormatId);
        var selection = registry.Probe(Candidate(block));
        Assert.Equal(ModelSourceSelectionKind.Supported, selection.Kind);
        Assert.Equal(DaggerfallRmbSceneFormat.FormatId, Assert.Single(selection.Matches).FormatId);
        Assert.Equal(DaggerfallRdbSceneFormat.FormatId, registry.Probe(Candidate(rdb)).Reader!.FormatId);
        Assert.Equal(SceneDimension.ThreeD, SceneDimension.Describe(new DaggerfallRmbSceneModelReader().FormatMetadata));
    }

    /// <summary>Another game's option is refused; Daggerfall's and auto pass.</summary>
    [Fact]
    public void AnotherGame_IsRefused()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (0, 0, -10));
        var bytes = builder.Build();
        Assert.Throws<ArgumentException>(() => DaggerfallRmbSceneTestSupport.ReadBlock(bytes,
            DaggerfallSceneTestSupport.Companions(),
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "battlespire" }));
        Assert.NotNull(DaggerfallRmbSceneTestSupport.ReadBlock(bytes, DaggerfallSceneTestSupport.Companions(),
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "daggerfall" }).Document);
    }

    /// <summary>
    ///     A location layout: block A (a misc model at (10, 0, -20)) at cells (0, 0) and (2, 0), block B (a sub-block model at
    ///     its slot's origin) at (1, 2), and a missing block at (3, 3). Each cell places its block at load_city_blocks'
    ///     origin, (4096 column, 0, -4096 row) x 256 in the document: A's model at (2560, 0, 5120) and (2099712, 0, 5120),
    ///     B's at (1048576, 0, -2097152), which is also <see cref="DaggerfallRmbSceneUnits.BlockOffset" /> (1, 2) applied to
    ///     B read alone; identities are prefixed by the cell; the missing cell stays a native row with a diagnostic; the
    ///     provenance hash is the documented layout text's.
    /// </summary>
    [Fact]
    public void Location_PlacesEachCellAtItsGridCell()
    {
        var a = new DaggerfallTestRmbBuilder { Name = "AAAA0000.RMB" };
        a.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (10, 0, -20));
        var b = new DaggerfallTestRmbBuilder { Name = "BBBB0000.RMB" };
        b.AddExteriorModel(b.AddSubBlock(0, 0, 0), DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0));
        var files = DaggerfallSceneTestSupport.Companions();
        files["AAAA0000.RMB"] = a.Build();
        files["BBBB0000.RMB"] = b.Build();
        var layout = new DaggerfallRmbSceneLayout("Test Town",
        [
            new DaggerfallRmbSceneCell("AAAA0000.RMB", 0, 0), new DaggerfallRmbSceneCell("BBBB0000.RMB", 1, 2),
            new DaggerfallRmbSceneCell("AAAA0000.RMB", 2, 0), new DaggerfallRmbSceneCell("MISSING0.RMB", 3, 3)
        ]);
        var result = DaggerfallRmbSceneTestSupport.ReadLocation(layout, files);
        var document = result.Document;

        Assert.Equal(new Vector3(2560, 0, 5120),
            DaggerfallRmbSceneTestSupport.Root(document, "block:0/misc/model:0").LocalTransform.Translation);
        Assert.Equal(new Vector3(2099712, 0, 5120),
            DaggerfallRmbSceneTestSupport.Root(document, "block:2/misc/model:0").LocalTransform.Translation);
        var cellB = DaggerfallRmbSceneTestSupport.Root(document, "block:1/sub:0/model:0").LocalTransform;
        Assert.Equal(new Vector3(1048576, 0, -2097152), cellB.Translation);
        var alone = DaggerfallRmbSceneTestSupport.ReadBlock(files["BBBB0000.RMB"], DaggerfallSceneTestSupport.Companions())
            .Document;
        Assert.Equal(cellB,
            DaggerfallRmbSceneTestSupport.Root(alone, "sub:0/model:0").LocalTransform *
            DaggerfallRmbSceneUnits.BlockOffset(1, 2));
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.BlockUnresolved);
        using var location = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.LocationKind).PayloadJson);
        var missing = location.RootElement.GetProperty("cells")[3];
        Assert.False(missing.GetProperty("resolved").GetBoolean());
        Assert.Contains("MISSING0.RMB", missing.GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("cell:3").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("cell:2").Kind);

        var hashA = Convert.ToHexStringLower(SHA256.HashData(files["AAAA0000.RMB"]));
        var hashB = Convert.ToHexStringLower(SHA256.HashData(files["BBBB0000.RMB"]));
        var text = "Test Town\n0,0,0,AAAA0000.RMB," + hashA + "\n1,1,2,BBBB0000.RMB," + hashB + "\n2,2,0,AAAA0000.RMB," +
                   hashA + "\n3,3,3,MISSING0.RMB,-\n";
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))),
            document.SourceProvenance!.Sha256);
    }

    /// <summary>
    ///     A layout is validated before anything is read: a repeated cell, a cell outside the 16 x 16 grid, a name that is
    ///     not an RMB basename and an empty layout are refused; a location whose cells all fail to resolve is declined.
    /// </summary>
    [Fact]
    public void Location_RefusesABadLayout_AndDeclinesOneThatPlacesNoBlock()
    {
        Assert.Throws<ArgumentException>(() => new DaggerfallRmbSceneLayout("Town",
            [new DaggerfallRmbSceneCell("A.RMB", 0, 0), new DaggerfallRmbSceneCell("B.RMB", 0, 0)]));
        Assert.Throws<ArgumentException>(() => new DaggerfallRmbSceneLayout("Town",
            [new DaggerfallRmbSceneCell("A.RMB", DaggerfallRmbSceneUnits.MaximumGridSide, 0)]));
        Assert.Throws<ArgumentException>(() => new DaggerfallRmbSceneLayout("Town", [new DaggerfallRmbSceneCell("A.RDB", 0, 0)]));
        Assert.Throws<ArgumentException>(() => new DaggerfallRmbSceneLayout("Town",
            [new DaggerfallRmbSceneCell("dir/A.RMB", 0, 0)]));
        Assert.Throws<ArgumentException>(() => new DaggerfallRmbSceneLayout("Town", []));
        var layout = new DaggerfallRmbSceneLayout("Town", [new DaggerfallRmbSceneCell("NONE0000.RMB", 0, 0)]);
        Assert.Throws<NotSupportedException>(() =>
            DaggerfallRmbSceneTestSupport.ReadLocation(layout, DaggerfallSceneTestSupport.Companions()));
    }

    /// <summary>
    ///     The composition helpers on their own: a sub-block model's yaw is its own plus its sub-block's, reduced to one
    ///     turn (-512 + 1536 = 1024; 2047 + 1 = 0); a block offset is (4096 column, 0, -4096 row) x 256; the engine position
    ///     of a model at (300, 0, -700) in a sub-block at slot (0, 0) turned 1300 is FALL.EXE's sub_8302D turn within the
    ///     engine's fixed-point unit (-723, 238), the legacy assembler test's emulated vector.
    /// </summary>
    [Fact]
    public void Units_ComposeYawsOffsetsAndTurns()
    {
        var model = new DaggerfallRmbModel(0, 0, 0, 0, 0, 0, 0, 0, 0, 300, 0, -700, -512, 0, 0);
        var sub = new DaggerfallRmbSubRecord
        {
            Index = 0, XPos = 0, ZPos = 0, YRotation = 1536, DeclaredSize = 34,
            Exterior = new DaggerfallRmbBlockData([], [], [], [], [], []),
            Interior = new DaggerfallRmbBlockData([], [], [], [], [], []), TrailingByte = null
        };
        Assert.Equal(1024, DaggerfallRmbSceneUnits.SubBlockModelYaw(sub, model));
        var wrap = new DaggerfallRmbModel(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2047, 0, 0);
        var one = new DaggerfallRmbSubRecord
        {
            Index = 0, XPos = 0, ZPos = 0, YRotation = 1, DeclaredSize = 34,
            Exterior = new DaggerfallRmbBlockData([], [], [], [], [], []),
            Interior = new DaggerfallRmbBlockData([], [], [], [], [], []), TrailingByte = null
        };
        Assert.Equal(0, DaggerfallRmbSceneUnits.SubBlockModelYaw(one, wrap));
        Assert.Equal(new Vector3(1048576, 0, -2097152), DaggerfallRmbSceneUnits.BlockOffset(1, 2).Translation);

        var turned = new DaggerfallRmbSubRecord
        {
            Index = 0, XPos = 0, ZPos = 0, YRotation = 1300, DeclaredSize = 34,
            Exterior = new DaggerfallRmbBlockData([], [], [], [], [], []),
            Interior = new DaggerfallRmbBlockData([], [], [], [], [], []), TrailingByte = null
        };
        var (x, _, z) = DaggerfallRmbSceneUnits.SubBlockModelPosition(turned, model);
        Assert.Equal(-723, x, 1.0);
        Assert.Equal(4096 + 238, z, 1.0);
    }

    private static ModelSourceCandidate Candidate(byte[] bytes)
    {
        return DaggerfallRdbSceneModelReaderTests.Candidate(bytes);
    }
}
