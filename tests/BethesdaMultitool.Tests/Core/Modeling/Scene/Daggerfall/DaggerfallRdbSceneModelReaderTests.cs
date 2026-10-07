using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall RDB block scene reader on synthetic blocks: shared meshes under proper placements (the engine's own
///     image, checked on a chiral mesh), flats as FALL.EXE-sized, lifted, masked camera-plane billboards, editor flats in the
///     default-off editor layer, objects in lists FALL.EXE never loads as native rows, lights and actions as native rows,
///     the census, and pixel-free inspection. Expected values are worked out from FALL.EXE's rules (RE-26), never from the
///     reader (TestOutput/xngine-chirality-s2s3-20261006/scripts/expected_values.py).
/// </summary>
public sealed class DaggerfallRdbSceneModelReaderTests
{
    /// <summary>
    ///     Two placements of one id share one mesh; each root carries the hand-worked transform (a quarter turn at (10, -20,
    ///     30) is FALL.EXE's Ry(-Y) under Q R Q, [[0,0,1],[0,1,0],[-1,0,0]], + 256 (10, 20, 2018)), every root is a rotation
    ///     (determinant +1, where the per-placement mirror of the staged reading gave -1), and no reflected-face rule is
    ///     declared.
    /// </summary>
    [Fact]
    public void RepeatedId_SharesOneMesh_UnderProperPlacements()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName).Reference(1, DaggerfallSceneTestSupport.OtherMeshName);
        builder.AddModel(0, (10, -20, 30), (0, 512, 0), 0);
        builder.AddModel(0, (100, 0, 200), (0, 0, 0), 0);
        builder.AddModel(0, (5, 5, 5), (0, 0, 0), 1);
        var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        Assert.Equal(DaggerfallRdbSceneFormat.FormatId, document.SourceFormat);
        Assert.Equal(2, document.Meshes.Count);
        var first = DaggerfallSceneTestSupport.Root(document, "object:0");
        var second = DaggerfallSceneTestSupport.Root(document, "object:1");
        var third = DaggerfallSceneTestSupport.Root(document, "object:2");
        Bs6SceneTestSupport.MatrixMatches(first.LocalTransform,
            [0, 0, 1, 2560, 0, 1, 0, 5120, -1, 0, 0, 516608, 0, 0, 0, 1], 0);
        Assert.Equal(new Vector3(25600, 0, 473088), second.LocalTransform.Translation);
        Assert.Equal(document.Nodes[Assert.Single(first.Children)].MeshIndex,
            document.Nodes[Assert.Single(second.Children)].MeshIndex);
        Assert.NotEqual(document.Nodes[Assert.Single(first.Children)].MeshIndex,
            document.Nodes[Assert.Single(third.Children)].MeshIndex);
        Assert.All(new[] { first, second, third }, static root =>
            Assert.Equal(1, DaggerfallSceneTestSupport.Determinant(root.LocalTransform), 9));
        Assert.Equal(1.0 / 10240, document.Units!.MetersPerUnit);
        Assert.Null(document.ReflectedFaces);
    }

    /// <summary>
    ///     The composed scene is FALL.EXE's proper image, read through the cut-1c reader (which normalizes a native point n
    ///     to Q n): the chiral tetrahedron (0,0,0), (256,0,0), (0,-512,0), (0,0,128) at (10, -20, 30) under Y = 512 lands,
    ///     by w = Ry(-Y) n + 256 P (FALL.EXE) and s = Q w + 256 (0, 0, 2048) (the scene frame), at (2560, 5120, 516608),
    ///     (2560, 5120, 516352), (2560, 5632, 516608) and (2432, 5120, 516608). Rejects the scene's mirror image (z near
    ///     7,680 instead of 516,608: the frame without its z flip) and a reader that still writes (X, -Y, Z) under these
    ///     Q R Q placements (the last point at x 2,688 instead of 2,432).
    /// </summary>
    [Fact]
    public void Placement_ComposesTheEnginesProperImageOfAChiralMesh()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (10, -20, 30), (0, 512, 0), 0);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions[DaggerfallSceneTestSupport.MeshName] = DaggerfallSceneTestSupport.ChiralMesh();
        var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), companions).Document;

        var root = DaggerfallSceneTestSupport.Root(document, "object:0");
        var node = document.Nodes[Assert.Single(root.Children)];
        var world = node.LocalTransform * root.LocalTransform;
        var positions = document.Meshes[node.MeshIndex!.Value].Primitives
            .SelectMany(static primitive => primitive.Vertices)
            .Select(vertex => Vector3.Transform(vertex.Position, world)).ToList();
        foreach (var expected in new[]
                 {
                     new Vector3(2560, 5120, 516608), new Vector3(2560, 5120, 516352), new Vector3(2560, 5632, 516608),
                     new Vector3(2432, 5120, 516608)
                 })
        {
            Assert.Contains(positions, actual => Vector3.Distance(actual, expected) < 0.01f);
        }

        Assert.DoesNotContain(positions, static actual => Math.Abs(actual.X - 2688) < 0.01f);
        Assert.DoesNotContain(positions, static actual => actual.Z < 100000);
    }

    /// <summary>
    ///     A flat is FALL.EXE's quad (RE-26): a 2 x 4 sprite at scale -128 has factor 128, 128 native units either side and
    ///     512 tall, lifted 1 block unit, so its corners are (-128, 256) and (128, -256); this even-height fixture cannot tell
    ///     the lift from centering, <see cref="Flats_OddHeight_SitOnFallExesLift" /> can. Its billboard is the engine's
    ///     camera-plane aim locked about +Y (document frame, rigid, no roll, ReverseEngineered) with no legacy presentation;
    ///     its translation has no rotation and no reflection; TEXTURE.210 is unlit (drawn full bright). Its texture layout
    ///     is FALL.EXE's (RE-28, verified; <see cref="Bs6SceneTestSupport.FlatQuadLayout" />): UV (0, 0) at the (-X, top)
    ///     corner, u along +X and v down, both triangles counter-clockwise seen from +Z; a horizontally mirrored sprite or
    ///     the opposite winding fails. Inspection decodes no pixel; conversion decodes the record once, and its PNG makes
    ///     index 0 transparent while the mesh texture's PNG does not.
    /// </summary>
    [Fact]
    public void Flats_AreFallExeSizedMaskedCameraPlaneBillboards()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.OtherMeshName);
        builder.AddFlat(0, (64, -32, 128), 210, 0);
        builder.AddFlat(0, (0, 0, 0), 210, 0);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var companions = DaggerfallSceneTestSupport.Companions(-128);
        var inspected = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), companions, codec: spy).Document;

        Assert.Equal(0, spy.Calls);
        var flat = DaggerfallSceneTestSupport.Root(inspected, "flat:0");
        Assert.Equal(Matrix4x4.Identity with { M41 = 16384, M42 = 8192, M43 = 491520 }, flat.LocalTransform);
        var sprite = inspected.Nodes[Assert.Single(flat.Children)];
        var billboard = Assert.IsType<SceneBillboard>(sprite.Billboard);
        Assert.Equal(SceneBillboardAim.CameraPlane, billboard.Aim);
        Assert.Equal(Vector3.UnitY, billboard.LockedAxis);
        Assert.Equal(SceneBillboardAxisFrame.Document, billboard.LockedAxisFrame);
        Assert.Null(billboard.Roll);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, billboard.FacingProvenance);
        Assert.Null(sprite.Presentation);
        var quad = Assert.Single(inspected.Meshes[sprite.MeshIndex!.Value].Primitives);
        Assert.Equal(new Vector3(-128, 256, 0), quad.Vertices[0].Position);
        Assert.Equal(new Vector3(128, -256, 0), quad.Vertices[2].Position);
        Bs6SceneTestSupport.FlatQuadLayout(quad);
        var repeat = DaggerfallSceneTestSupport.Root(inspected, "flat:1");
        Assert.Equal(sprite.MeshIndex, inspected.Nodes[Assert.Single(repeat.Children)].MeshIndex);
        var material = inspected.Materials[quad.MaterialIndex!.Value];
        Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
        Assert.True(material.DoubleSided);
        Assert.True(material.Unlit);
        Assert.Contains(inspected.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.FlatPresentation);

        var converted = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), companions, ModelReadPurpose.Conversion,
            spy).Document;
        Assert.Equal(2, spy.TextureDecodes);
        Assert.Equal(2, spy.Encodes);
        var flatImage = Assert.Single(converted.Images, static image => image.Name == "TEXTURE.210#0");
        var png = flatImage.Source!.StandardPayload!.Payload.CopyContent();
        Assert.True(XnGineTextureTestSupport.HasTransparency(png));
        Assert.Equal(new byte[] { 0, 1, 2, 3, 0, 1, 2, 3 }, XnGineTextureTestSupport.Indices(png));
        var meshImage = Assert.Single(converted.Images, static image => image.Name != "TEXTURE.210#0");
        Assert.False(XnGineTextureTestSupport.HasTransparency(meshImage.Source!.StandardPayload!.Payload.CopyContent()));
    }

    /// <summary>
    ///     A flat outside TEXTURE.210 is lit: FALL.EXE submits only RDB TEXTURE.210 flats at its full-bright light level.
    /// </summary>
    [Fact]
    public void Flats_OutsideTexture210_AreLit()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.AddFlat(0, (0, 0, 0), 199, 0);
        var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;
        var sprite = document.Nodes[Assert.Single(DaggerfallSceneTestSupport.Root(document, "flat:0").Children)];
        var quad = Assert.Single(document.Meshes[sprite.MeshIndex!.Value].Primitives);
        Assert.False(document.Materials[quad.MaterialIndex!.Value].Unlit);
    }

    /// <summary>
    ///     <see cref="DaggerfallSceneFlats.Quad" /> is FALL.EXE's arithmetic: the width halved with a logical shift after
    ///     scaling (3 x 3 at scale 1: factor 257, 771 halved to 385, not 385.5), the full height, and the lift
    ///     floor(trunc(f h / 256) / 2) (45 x 114 at -90: factor 166, half width 3,735, height 18,924, lift 36). Where
    ///     256 + scale is not positive the factor is the engine's 16 bits: 0 at -256 (nothing drawn), and at -300 the
    ///     wrapped 65,492 while the lift keeps the signed -44 (40 x 60: half width 1,309,840, height 3,929,520, lift -5).
    /// </summary>
    [Fact]
    public void Quad_FollowsFallExe_WithTheSixteenBitFactor()
    {
        Assert.Equal((385L, 771L, 1L, 257), DaggerfallSceneFlats.Quad(3, 3, 1));
        Assert.Equal((128L, 512L, 1L, 128), DaggerfallSceneFlats.Quad(2, 4, -128));
        Assert.Equal((3735L, 18924L, 36L, 166), DaggerfallSceneFlats.Quad(45, 114, -90));
        Assert.Equal((0L, 0L, 0L, 0), DaggerfallSceneFlats.Quad(2, 4, -256));
        Assert.Equal((65492L, 261968L, 0L, 65492), DaggerfallSceneFlats.Quad(2, 4, -300));
        Assert.Equal((1309840L, 3929520L, -5L, 65492), DaggerfallSceneFlats.Quad(40, 60, -300));
        Assert.True(DaggerfallSceneFlats.FactorWraps(-256));
        Assert.False(DaggerfallSceneFlats.FactorWraps(-255));
    }

    /// <summary>
    ///     FALL.EXE draws a flat bottom-anchored after the RDB loader lifts it, so an odd-height sprite is NOT centered:
    ///     TEXTURE.210 record 1 is 3 x 3; at scale 0 it is 384 native units either side and 768 tall with its bottom one
    ///     block unit below the position (y -256 to 512, where a centered quad spans +-384); at scale -128 the lift is 0
    ///     and it stands on its position (y 0 to 384, against +-192). Rejects the centered rule and a base anchor.
    /// </summary>
    [Fact]
    public void Flats_OddHeight_SitOnFallExesLift()
    {
        foreach (var (scale, half, bottom, top) in new[] { ((short)0, 384f, -256f, 512f), ((short)-128, 192f, 0f, 384f) })
        {
            var builder = new DaggerfallTestBlockBuilder();
            builder.AddFlat(0, (0, 0, 0), 210, 1);
            var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions(scale))
                .Document;
            var sprite = document.Nodes[Assert.Single(DaggerfallSceneTestSupport.Root(document, "flat:0").Children)];
            var quad = Assert.Single(document.Meshes[sprite.MeshIndex!.Value].Primitives);
            Assert.Equal(new Vector3(-half, top, 0), quad.Vertices[0].Position);
            Assert.Equal(new Vector3(half, bottom, 0), quad.Vertices[2].Position);
        }
    }

    /// <summary>
    ///     FALL.EXE reads one scale word, the record header's +0x18 (ScaleX), for BOTH axes and never reads +0x1A: a
    ///     40 x 60 record with ScaleX 128 and ScaleY 0 is 7,680 native units either side and 23,040 tall, lifted 45 block
    ///     units (y -11,520 to 11,520), where the per-axis reading gives y +-7,680. Retail cannot separate the two words
    ///     (equal on all 6,462 readable records); this fixture can.
    /// </summary>
    [Fact]
    public void Flats_ScaleXAloneSizesBothAxes()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.AddFlat(0, (0, 0, 0), 210, 0);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["TEXTURE.210"] = DaggerfallSceneTestSupport.ScaledSprites(128, 0, (40, 60));
        var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), companions).Document;
        var sprite = document.Nodes[Assert.Single(DaggerfallSceneTestSupport.Root(document, "flat:0").Children)];
        var quad = Assert.Single(document.Meshes[sprite.MeshIndex!.Value].Primitives);
        Assert.Equal(new Vector3(-7680, 11520, 0), quad.Vertices[0].Position);
        Assert.Equal(new Vector3(7680, -11520, 0), quad.Vertices[2].Position);
    }

    /// <summary>
    ///     Where 256 + ScaleX is not positive the engine's 16-bit factor applies: at -256 it is 0, FALL.EXE draws nothing, so
    ///     the flat keeps its native row with the reason and places no quad; at -300 it wraps to 65,492 and the giant quad is
    ///     drawn at that size (2 x 4: 65,492 either side, 261,968 tall, lift 0). Both are reported, and the block's model is
    ///     still placed. Synthetic only, by necessity: retail scales run from -192 to 768.
    /// </summary>
    [Fact]
    public void NonPositiveScale_FollowsTheEnginesSixteenBitFactor()
    {
        foreach (var (scale, placed) in new[] { ((short)-256, false), ((short)-300, true) })
        {
            var builder = new DaggerfallTestBlockBuilder();
            builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
            builder.AddFlat(0, (0, 0, 0), 210, 0);
            builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
            var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(),
                DaggerfallSceneTestSupport.Companions(scale)).Document;
            Assert.Equal(placed, document.Nodes.Any(static node => node.Name == "flat:0"));
            Assert.Contains(document.Nodes, static node => node.Name == "object:1");
            Assert.Contains(document.Diagnostics,
                static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.FlatScaleWrapped);
            if (placed)
            {
                var sprite = document.Nodes[Assert.Single(DaggerfallSceneTestSupport.Root(document, "flat:0").Children)];
                var quad = Assert.Single(document.Meshes[sprite.MeshIndex!.Value].Primitives);
                Assert.Equal(new Vector3(-65492, 261968, 0), quad.Vertices[0].Position);
                Assert.Equal(new Vector3(65492, 0, 0), quad.Vertices[2].Position);
            }
            else
            {
                Assert.Contains(document.Diagnostics,
                    static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.FlatUnresolved);
                using var flats = JsonDocument.Parse(Assert.Single(document.NativeStates,
                    static row => row.Kind == DaggerfallSceneNativeState.FlatsKind).PayloadJson);
                Assert.Contains("draws it as nothing",
                    flats.RootElement.GetProperty("flats")[0].GetProperty("reason").GetString(), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     FALL.EXE's load_dungeon_block walks only the object lists j x width + i for i, j in {0, 1}: lists {0} of a 1 x 1
    ///     block, {0, 1} of 1 x 2 (j x 1 + i names 0, 1, 1 and 2, and 2 is past the table), {0, 1, 2, 3} of 2 x 3,
    ///     {0, 1, 4, 5} of 4 x 4 and {0, 1, 8, 9} of 8 x 8.
    /// </summary>
    [Fact]
    public void LoadedLists_AreTheFourFallExeWalks()
    {
        foreach (var (width, height, lists) in new[]
                 {
                     (1, 1, new[] { 0 }), (1, 2, new[] { 0, 1 }), (2, 3, new[] { 0, 1, 2, 3 }), (4, 4, new[] { 0, 1, 4, 5 }),
                     (8, 8, new[] { 0, 1, 8, 9 })
                 })
        {
            var block = DaggerfallSceneBlock.Parse(new DaggerfallTestBlockBuilder(width, height).Build(), "N0000000.RDB");
            Assert.Equal(lists, block.LoadedLists.Order());
        }
    }

    /// <summary>
    ///     A 4 x 4 block with a model in list 0, a model in list 2, a model in list 5, a flat in list 6 and a light in list
    ///     9: FALL.EXE loads lists 0, 1, 4 and 5, so object:0 and object:2 are placed, while the list-2 model and the list-6
    ///     flat keep native rows with loaded false and the reason and are not drawn, the list-9 light's row says loaded
    ///     false, the census keeps their nodes NativeOnly, the memory pre-pass counts only the two loaded models, and the
    ///     scene reports the three. Rejects a reader that walks every list (three models and a flat placed).
    /// </summary>
    [Fact]
    public void ObjectsInListsFallExeNeverLoads_StayNativeAndAreNotDrawn()
    {
        var builder = new DaggerfallTestBlockBuilder(4, 4);
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        builder.AddModel(2, (1, 0, 0), (0, 0, 0), 0);
        builder.AddModel(5, (2, 0, 0), (0, 0, 0), 0);
        builder.AddFlat(6, (3, 0, 0), 210, 0);
        builder.AddLight(9, (4, 0, 0), 10);
        var bytes = builder.Build();
        var result = DaggerfallSceneTestSupport.ReadBlock(bytes, DaggerfallSceneTestSupport.Companions());
        var document = result.Document;

        Assert.Contains(document.Nodes, static node => node.Name == "object:0");
        Assert.Contains(document.Nodes, static node => node.Name == "object:2");
        Assert.DoesNotContain(document.Nodes, static node => node.Name == "object:1");
        Assert.DoesNotContain(document.Nodes, static node => node.Name == "flat:3");
        using var placements = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.PlacementsKind).PayloadJson);
        var models = placements.RootElement.GetProperty("models");
        Assert.Equal(new[] { true, false, true }, models.EnumerateArray().Select(static row => row.GetProperty("loaded").GetBoolean()));
        Assert.Equal(2, models[1].GetProperty("list").GetInt32());
        Assert.Equal(JsonValueKind.Null, models[1].GetProperty("identity").ValueKind);
        Assert.Contains("load_dungeon_block", models[1].GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Equal(5090u, models[1].GetProperty("id").GetUInt32());
        using var flats = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.FlatsKind).PayloadJson);
        var flat = flats.RootElement.GetProperty("flats")[0];
        Assert.False(flat.GetProperty("loaded").GetBoolean());
        Assert.Contains("load_dungeon_block", flat.GetProperty("reason").GetString(), StringComparison.Ordinal);
        using var lights = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.LightsKind).PayloadJson);
        Assert.False(lights.RootElement.GetProperty("lights")[0].GetProperty("loaded").GetBoolean());
        using var blockRow = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.BlockKind).PayloadJson);
        Assert.Equal(new[] { 0, 1, 4, 5 },
            blockRow.RootElement.GetProperty("loadedLists").EnumerateArray().Select(static value => value.GetInt32()));
        var diagnostic = Assert.Single(document.Diagnostics,
            static candidate => candidate.Code == DaggerfallSceneDiagnostics.UnloadedObjects);
        var culture = CultureInfo.InvariantCulture;
        Assert.Contains("3 object(s) (1 model(s), 1 flat(s), 1 light(s))",
            diagnostic.Message.Resolve(SharedStrings.Create(culture)), StringComparison.Ordinal);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            result.Coverage.GetClassification("node@" + models[1].GetProperty("offset").GetInt32().ToString(culture)).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed,
            result.Coverage.GetClassification("node@" + models[2].GetProperty("offset").GetInt32().ToString(culture)).Kind);
        var prePass = DaggerfallSceneMemory.Measure(
            [new DaggerfallScenePlacedBlock(null, DaggerfallSceneBlock.Parse(bytes, "N0000002.RDB"), 0, 0)], true);
        Assert.Equal(2, prePass.Placements);
        Assert.Equal(0, prePass.DistinctFlatRecords);
    }

    /// <summary>
    ///     An editor flat (TEXTURE.199) is placed and its placement root is the one member of the default-off
    ///     <c>scene.editor</c> layer set; an ordinary flat is in no layer set, and the other four include sets are empty.
    /// </summary>
    [Fact]
    public void EditorFlats_JoinTheDefaultOffEditorLayer()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.AddFlat(0, (0, 0, 0), 199, 0);
        builder.AddFlat(0, (10, 0, 0), 210, 1);
        var document = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        var editor = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Editor));
        Assert.False(editor.DefaultOn);
        var root = document.Nodes.ToList().FindIndex(static node => node.Name == "flat:0");
        Assert.Equal(new[] { root }, editor.Members);
        Assert.All(document.LayerSets.Where(set => set.Id != editor.Id), static set => Assert.Empty(set.Members));
        Assert.Equal(5, document.LayerSets.Count);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallSceneDiagnostics.EditorFlats);
    }

    /// <summary>
    ///     Lights and actions are native rows with their exact source values; a model whose slot holds no numbered id is a
    ///     native row with its reason and no node; the census classifies each object's node by that outcome.
    /// </summary>
    [Fact]
    public void LightsActionsAndUnresolvedSlots_StayNative()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName).Reference(1, "AB?CD");
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0, (2, 30, 64));
        builder.AddModel(0, (1, 0, 0), (0, 0, 0), 1);
        builder.AddLight(0, (3, -4, 5), 384, 7);
        var result = DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions());
        var document = result.Document;

        Assert.DoesNotContain(document.Nodes, static node => node.Name == "object:1");
        using var placements = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.PlacementsKind).PayloadJson);
        var models = placements.RootElement.GetProperty("models");
        Assert.Equal("object:0", models[0].GetProperty("identity").GetString());
        Assert.Equal(JsonValueKind.Null, models[1].GetProperty("identity").ValueKind);
        Assert.Contains("not a numbered ARCH3D id", models[1].GetProperty("reason").GetString(), StringComparison.Ordinal);

        using var lights = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.LightsKind).PayloadJson);
        var light = lights.RootElement.GetProperty("lights")[0];
        Assert.Equal(384, light.GetProperty("radius").GetInt32());
        Assert.Equal(7u, light.GetProperty("unknown1").GetUInt32());
        Assert.Equal(new[] { 3, -4, 5 },
            light.GetProperty("position").EnumerateArray().Select(static value => value.GetInt32()));
        Assert.Equal(new[] { 768d, 1024d, 523008d },
            light.GetProperty("documentPosition").EnumerateArray().Select(static value => value.GetDouble()));

        using var actions = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallSceneNativeState.ActionsKind).PayloadJson);
        var action = Assert.Single(actions.RootElement.GetProperty("actions").EnumerateArray());
        Assert.Equal(2, action.GetProperty("axis").GetInt32());
        Assert.Equal(30, action.GetProperty("duration").GetInt32());
        Assert.Equal(64, action.GetProperty("magnitude").GetInt32());
        Assert.Equal("object:0", action.GetProperty("ownerIdentity").GetString());

        foreach (var code in new[]
                 {
                     DaggerfallSceneDiagnostics.SlotUnresolved, DaggerfallSceneDiagnostics.LightsNative,
                     DaggerfallSceneDiagnostics.ActionsNative
                 })
        {
            Assert.Contains(document.Diagnostics, diagnostic => diagnostic.Code == code);
        }

        var coverage = result.Coverage;
        var offsets = models.EnumerateArray().Select(static model => model.GetProperty("offset").GetInt32()).ToList();
        var culture = CultureInfo.InvariantCulture;
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("node@" + offsets[0].ToString(culture)).Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            coverage.GetClassification("node@" + offsets[1].ToString(culture)).Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            coverage.GetClassification("node@" + light.GetProperty("offset").GetInt32().ToString(culture)).Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            coverage.GetClassification("action@" + action.GetProperty("offset").GetInt32().ToString(culture)).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("references").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification("modelData").Kind);
        Assert.Equal(0, coverage.DroppedCount);
    }

    /// <summary>A block that places nothing is declined, and another game's option is refused.</summary>
    [Fact]
    public void NothingPlaced_AndAnotherGame_AreRefused()
    {
        var empty = new DaggerfallTestBlockBuilder();
        empty.AddLight(0, (0, 0, 0), 10);
        Assert.Throws<NotSupportedException>(() =>
            DaggerfallSceneTestSupport.ReadBlock(empty.Build(), DaggerfallSceneTestSupport.Companions()));

        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        Assert.Throws<ArgumentException>(() => DaggerfallSceneTestSupport.ReadBlock(builder.Build(),
            DaggerfallSceneTestSupport.Companions(),
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "battlespire" }));
        Assert.NotNull(DaggerfallSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions(),
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "daggerfall" }).Document);
    }

    /// <summary>
    ///     The probe is exact arithmetic on content: an RDB is Supported and Confirmed, and the same bytes with the root
    ///     offset one short, a 512-byte RDI-sized record of zeros, a BS6 level and a dungeon record are not RDB blocks; the
    ///     scene registry selects each format's own reader.
    /// </summary>
    [Fact]
    public void Probe_IsExactArithmetic_AndTheRegistrySelectsEachReader()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        var block = builder.Build();
        var dungeon = DaggerfallTestDungeonBuilder.Record("Test Hold", [new DaggerfallTestDungeonBuilder.Slot(0, 0, 0, 2)]);
        var level = new Bs6TestLevelBuilder().Build();

        var supported = DaggerfallRdbSceneModelProbe.Probe(Candidate(block));
        Assert.Equal(ModelProbeKind.Supported, supported.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, supported.Confidence);
        var shortRoot = (byte[])block.Clone();
        shortRoot[12]--;
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRdbSceneModelProbe.Probe(Candidate(shortRoot)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRdbSceneModelProbe.Probe(Candidate(new byte[512])).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRdbSceneModelProbe.Probe(Candidate(level)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, DaggerfallRdbSceneModelProbe.Probe(Candidate(dungeon)).Kind);

        var registry = BethesdaSceneRegistration.CreateReaders();
        Assert.Equal(DaggerfallRdbSceneFormat.FormatId, registry.Probe(Candidate(block)).Reader!.FormatId);
        Assert.Equal(DaggerfallDungeonSceneFormat.FormatId, registry.Probe(Candidate(dungeon)).Reader!.FormatId);
        Assert.Equal("bmt.battlespire.bs6", registry.Probe(Candidate(level)).Reader!.FormatId);
        Assert.Equal(ModelSourceSelectionKind.NotAModel, registry.Probe(Candidate(new byte[512])).Kind);
    }

    /// <summary>A complete candidate over bytes.</summary>
    internal static ModelSourceCandidate Candidate(byte[] bytes)
    {
        return new ModelSourceCandidate(new Slfx77.Multitool.Core.Assets.AssetEntry(
            new Slfx77.Multitool.Core.Assets.AssetReference("memory", "probe/candidate.bin"), bytes.Length), bytes, true);
    }
}
