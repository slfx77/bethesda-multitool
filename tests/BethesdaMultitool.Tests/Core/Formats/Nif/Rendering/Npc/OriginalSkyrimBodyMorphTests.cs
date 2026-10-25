using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Authored controls for original Skyrim position interpolation before actor skin assembly.</summary>
public sealed class OriginalSkyrimBodyMorphTests
{
    private static readonly float[] Low = [0, 0, 0, 4, 0, 0, 0, 4, 0];
    private static readonly float[] High = [8, 0, 0, 0, 8, 0, 0, 0, 8];

    /// <summary>Asymmetric weights distinguish endpoint order while both borrowed arrays remain untouched.</summary>
    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.75f)]
    public void UnpartitionedPositionsUseTheHighEndpointWeight(float weight)
    {
        var primary = Low.ToArray();
        var companion = High.ToArray();
        var actual = OriginalSkyrimBodyMorph.BlendPositions(primary, companion, weight);
        float[] expected = weight == 0.25f
            ? [2, 0, 0, 3, 2, 0, 0, 3, 2]
            : [6, 0, 0, 1, 6, 0, 0, 1, 6];
        Assert.Equal(expected, actual);
        Assert.Equal(expected[..3], OriginalSkyrimBodyMorph.BlendPositions([0, 0, 0], companion, weight));
        Assert.NotSame(primary, actual);
        Assert.NotSame(companion, actual);
        Assert.Equal(Low, primary);
        Assert.Equal(High, companion);
        actual[0] = 99;
        Assert.Equal(0, primary[0]);
        Assert.Equal(8, companion[0]);
    }

    /// <summary>The engine rounds the primary factor first, then subtracts it from one for the companion factor.</summary>
    [Fact]
    public void CompanionFactorUsesTheRoundedPrimaryComplement()
    {
        var actual = OriginalSkyrimBodyMorph.BlendPositions([0, 0, 0], [1, 0, 0], 0.1f);
        Assert.Equal(0x3DCCCCD0u, BitConverter.SingleToUInt32Bits(actual[0]));
        Assert.Equal(0, actual[1]);
        Assert.Equal(0, actual[2]);
    }

    /// <summary>A primary factor rounded to one still executes the products and addition, including signed-zero behavior.</summary>
    [Fact]
    public void RoundedUnitPrimaryFactorStillPerformsInterpolation()
    {
        float[] primary = [-0f, 4f, -8f];
        float[] companion = [1f, 2f, 3f];
        var actual = OriginalSkyrimBodyMorph.BlendPositions(primary, companion, float.Epsilon);
        Assert.Equal(0u, BitConverter.SingleToUInt32Bits(actual[0]));
        Assert.Equal(4f, actual[1]);
        Assert.Equal(-8f, actual[2]);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(primary[0]));
        Assert.Equal(new float[] { 4f, -8f }, primary[1..]);
        Assert.Equal(new float[] { 1f, 2f, 3f }, companion);
    }

    /// <summary>Repeated primary entries blend the previously written value, using each companion map in order.</summary>
    [Fact]
    public void PartitionMapsPreserveRepeatedWritesAndTheirOrder()
    {
        ushort[][] primaryMaps = [[0, 1, 2], [0]];
        ushort[][] companionMaps = [[1, 0, 2], [2]];
        var primary = Low.ToArray();
        var companion = High.ToArray();
        var actual = OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f, primaryMaps, companionMaps);
        Assert.Equal(new float[] { 0, 1.5f, 6, 7, 0, 0, 0, 1, 6 }, actual);
        var reversed = OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f,
            [primaryMaps[1], primaryMaps[0]], [companionMaps[1], companionMaps[0]]);
        Assert.Equal(new float[] { 0, 6, 1.5f, 7, 0, 0, 0, 1, 6 }, reversed);
        Assert.Equal(Low, primary);
        Assert.Equal(High, companion);
        Assert.Equal(new ushort[] { 0, 1, 2 }, primaryMaps[0]);
        Assert.Equal(new ushort[] { 1, 0, 2 }, companionMaps[0]);
    }

    /// <summary>Repeated indices within one partition must not be collapsed into a set.</summary>
    [Fact]
    public void RepeatedEntriesWithinOneMapAreNotDeduplicated()
    {
        var actual = OriginalSkyrimBodyMorph.BlendPositions(Low, High, 0.75f, [[0, 0]], [[1, 2]]);
        Assert.Equal(new float[] { 0, 1.5f, 6, 4, 0, 0, 0, 4, 0 }, actual);
    }

    /// <summary>The original 32-bit partition selection cannot process a thirty-third partition.</summary>
    [Fact]
    public void PartitionCountUsesTheCommonPrefixAndThirtyTwoBitLimit()
    {
        var primaryMaps = Enumerable.Range(0, 33).Select(index => new ushort[] { index < 31 ? (ushort)1 : (ushort)0 }).ToArray();
        var companionMaps = Enumerable.Range(0, 33).Select(index => new ushort[] { index < 31 ? (ushort)1 : (ushort)0 }).ToArray();
        var actual = OriginalSkyrimBodyMorph.BlendPositions([0, 0, 0, 4, 0, 0], [8, 0, 0, 4, 0, 0],
            0.75f, primaryMaps, companionMaps);
        Assert.Equal(new float[] { 6, 0, 0, 4, 0, 0 }, actual);
        var shorter = OriginalSkyrimBodyMorph.BlendPositions(Low, High, 0.75f, [[0], [0]], [[0]]);
        Assert.Equal(new float[] { 6, 0, 0, 4, 0, 0, 0, 4, 0 }, shorter);
    }

    /// <summary>Endpoints use the separate exact-endpoint route; this helper only accepts finite interior weights.</summary>
    [Theory]
    [InlineData(-0.1f)]
    [InlineData(0f)]
    [InlineData(1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void InvalidInteriorWeightIsRejected(float weight)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OriginalSkyrimBodyMorph.BlendPositions(Low, High, weight));
    }

    /// <summary>Incomplete vector domains and nonfinite source values cannot produce a partially valid body.</summary>
    [Fact]
    public void MalformedPositionArraysAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions([0, 1], [2, 3], 0.75f));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions(Low, [0, 0, 0], 0.75f));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions([float.NaN, 0, 0], [0, 0, 0], 0.75f));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions([0, 0, 0], [0, float.PositiveInfinity, 0], 0.75f));
    }

    /// <summary>Invalid later mappings fail without mutating earlier vertices in either borrowed input.</summary>
    [Fact]
    public void MalformedMapsCannotPartiallyMutateBorrowedPositions()
    {
        var primary = Low.ToArray();
        var companion = High.ToArray();
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f, [[0]], null));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f, null, [[0]]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f, [[0], [3]], [[0], [0]]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f, [[0], [1]], [[0], [3]]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBodyMorph.BlendPositions(primary, companion, 0.75f, [[0, 1]], [[0]]));
        Assert.Equal(Low, primary);
        Assert.Equal(High, companion);
    }

    /// <summary>Applying a body morph owns its positions and retains the primary normals, UVs and topology.</summary>
    [Fact]
    public void SceneMorphChangesPositionsWithoutRegeneratingOtherStreams()
    {
        var primaryBytes = Fixture(Low);
        var companionBytes = Fixture(High, reverseNormals: true);
        var primaryBefore = primaryBytes.ToArray();
        var companionBefore = companionBytes.ToArray();
        var primaryInfo = Assert.IsType<NifInfo>(NifParser.Parse(primaryBytes));
        var companionInfo = Assert.IsType<NifInfo>(NifParser.Parse(companionBytes));
        var primary = NifExportExtractor.Extract(primaryBytes, primaryInfo, preserveDismemberPartitions: true);
        var companion = NifExportExtractor.Extract(companionBytes, companionInfo, preserveDismemberPartitions: true);
        var sourceMesh = Assert.Single(primary.MeshParts).Submesh;
        sourceMesh.BindPosePositions = [100, 101, 102, 103, 104, 105, 106, 107, 108];
        var result = OriginalSkyrimBodyMorph.Apply(primaryBytes, primaryInfo, primary,
            companionBytes, companionInfo, companion, 0.75f);
        var mesh = Assert.Single(result.MeshParts).Submesh;
        Assert.Equal(new float[] { 6, 0, 0, 1, 6, 0, 0, 1, 6 }, mesh.Positions);
        Assert.Equal(new float[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 }, mesh.Normals);
        Assert.Equal(new float[] { 0, 0, 1, 0, 0, 1 }, mesh.UVs);
        Assert.Equal(new ushort[] { 0, 1, 2 }, mesh.Triangles);
        Assert.Equal(@"textures\weight\body.dds", mesh.DiffuseTexturePath);
        Assert.Null(mesh.BindPosePositions);
        Assert.Equal(new float[] { 100, 101, 102, 103, 104, 105, 106, 107, 108 }, sourceMesh.BindPosePositions);
        Assert.NotSame(Assert.Single(primary.MeshParts).Submesh.Positions, mesh.Positions);
        Assert.Equal(Low, Assert.Single(primary.MeshParts).Submesh.Positions);
        Assert.Equal(High, Assert.Single(companion.MeshParts).Submesh.Positions);
        Assert.Equal(primaryBefore, primaryBytes);
        Assert.Equal(companionBefore, companionBytes);
    }

    /// <summary>Raw child correspondence does not require the companion to reuse a displayed shape name.</summary>
    [Fact]
    public void ChildOrdinalPairsShapesWhoseNamesDiffer()
    {
        var result = Morph(Fixture(Low, bodyName: "PrimaryName"), Fixture(High, bodyName: "OtherName"));
        var mesh = Assert.Single(result.MeshParts);
        Assert.Equal("PrimaryName", mesh.Name);
        Assert.Equal(new float[] { 6, 0, 0, 1, 6, 0, 0, 1, 6 }, mesh.Submesh.Positions);
    }

    /// <summary>Null children occupy their authored ordinal rather than moving a later same-named shape into a match.</summary>
    [Fact]
    public void NullChildSlotsPreventCompactedPairing()
    {
        var result = Morph(Fixture(Low, rootChildren: [1, -1, 2]), Fixture(High, rootChildren: [1, 2, -1]));
        var mesh = Assert.Single(result.MeshParts).Submesh;
        Assert.Equal(Low, mesh.Positions);
        Assert.NotSame(Low, mesh.Positions);
    }

    /// <summary>Hidden primary geometry retains its raw ordinal so the next visible shape uses its actual companion.</summary>
    [Fact]
    public void HiddenShapeDoesNotShiftVisibleCompanionSelection()
    {
        var primary = Fixture(Low, hideFirst: true, secondPositions: Low);
        var companion = Fixture(High, secondPositions: [24, 16, 16, 16, 24, 16, 16, 16, 24]);
        var mesh = Assert.Single(Morph(primary, companion).MeshParts).Submesh;
        Assert.Equal(7, mesh.SourceBlockIndex);
        Assert.Equal(new float[] { 18, 12, 12, 13, 18, 12, 12, 13, 18 }, mesh.Positions);
    }

    /// <summary>A complete vertex map is not sufficient when its trailing partition fields are truncated.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PartitionReaderRequiresTheCompleteOriginalSkyrimFooter(int missingBytes)
    {
        var writer = new NifTestBlockWriter(false);
        Partition(writer);
        var complete = writer.ToArray();
        var maps = NifSkinPartitionParser.ExtractVertexMapPartitions(complete, 0, complete.Length, false, 83);
        Assert.NotNull(maps);
        Assert.Equal(new ushort[] { 0, 1, 2 }, Assert.Single(maps));
        var truncated = complete[..^missingBytes];
        Assert.Null(NifSkinPartitionParser.ExtractVertexMapPartitions(truncated, 0, truncated.Length, false, 83));
    }

    /// <summary>The partition reader respects its exact byte window and rejects unconsumed payload.</summary>
    [Fact]
    public void PartitionReaderRejectsTrailingBytesInsideItsWindow()
    {
        var writer = new NifTestBlockWriter(false);
        Partition(writer);
        var complete = writer.ToArray();
        byte[] framed = [0xA5, .. complete, 0x5A];
        var maps = NifSkinPartitionParser.ExtractVertexMapPartitions(framed, 1, complete.Length, false, 83);
        Assert.NotNull(maps);
        Assert.Equal(new ushort[] { 0, 1, 2 }, Assert.Single(maps));
        Assert.Null(NifSkinPartitionParser.ExtractVertexMapPartitions(framed, 1, complete.Length + 1, false, 83));
    }

    /// <summary>The production source resolver and actor assembler consume both endpoints before explicit skin binding.</summary>
    [Fact]
    public void IntermediateWeightReachesTheActualActorAssemblyWithoutAccumulation()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bmt-skyrim-weight-" + Guid.NewGuid().ToString("N"));
        var meshes = Path.Combine(folder, "meshes");
        Directory.CreateDirectory(meshes);
        try
        {
            var lowBytes = Fixture(Low);
            var highBytes = Fixture(High);
            var lowPath = Path.Combine(meshes, "body_0.nif");
            var highPath = Path.Combine(meshes, "body_1.nif");
            File.WriteAllBytes(lowPath, lowBytes);
            File.WriteAllBytes(highPath, highBytes);
            var source = Resolve(75);
            using var archives = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([folder]));
            var scene = Assemble(source, archives);
            var part = Assert.Single(scene.MeshParts);
            Assert.NotNull(part.Skin);
            Assert.Equal(new float[] { 6, 0, 0, 1, 6, 0, 0, 1, 6 }, part.Submesh.Positions);
            Assert.Equal(new float[] { 6, 0, 0, 1, 6, 0, 0, 1, 6 }, part.Submesh.BindPosePositions);
            Assert.Equal(@"meshes\body_0.nif", part.Submesh.SourceNifPath);
            var repeated = Assert.Single(Assemble(source, archives).MeshParts);
            Assert.Equal(new float[] { 6, 0, 0, 1, 6, 0, 0, 1, 6 }, repeated.Submesh.Positions);
            Assert.NotSame(part.Submesh.Positions, repeated.Submesh.Positions);
            Assert.Equal(lowBytes, File.ReadAllBytes(lowPath));
            Assert.Equal(highBytes, File.ReadAllBytes(highPath));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A missing required companion cannot silently fall back to the primary endpoint.</summary>
    [Fact]
    public void MissingCompanionRefusesActualAssembly()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bmt-skyrim-weight-missing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "meshes"));
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "meshes", "body_0.nif"), Fixture(Low));
            using var archives = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([folder]));
            var scene = new GlbScene();
            var bone = scene.AddNode("Bone", 0, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Skeleton);
            var source = Resolve(75);
            var error = Assert.Throws<InvalidDataException>(() => NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene,
                source.MeshPath, archives, new Dictionary<string, int> { ["Bone"] = bone }, source,
                new OriginalSkyrimBipedState([source])));
            Assert.Equal(@"Required Skyrim weight companion is unavailable: meshes\body_1.nif", error.Message);
            Assert.Empty(scene.MeshParts);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Resolves an authored high-endpoint model through the real original Skyrim armature policy.</summary>
    private static EquippedItem Resolve(float weight)
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Armors[1] = new ArmoScanEntry { AddonFormIds = [2], BipedFlags = 4 };
        index.ArmorAddons[2] = new ArmaAddonScanEntry
        {
            RaceFormId = 3, BipedFlags = 4, MaleModelPath = "body_1.nif", MaleModelCount = 2
        };
        var issues = new List<string>();
        var result = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index,
            new NpcScanEntry { RaceFormId = 3, SkinFormId = 1, Weight = weight }, null, issues));
        Assert.Empty(issues);
        return result;
    }

    /// <summary>Builds one actor body using an explicitly named skeleton joint and the source's biped selection.</summary>
    private static GlbScene Assemble(EquippedItem source, MeshArchiveSet archives)
    {
        var scene = new GlbScene();
        var bone = scene.AddNode("Bone", 0, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Skeleton);
        NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, source.MeshPath, archives,
            new Dictionary<string, int> { ["Bone"] = bone }, source, new OriginalSkyrimBipedState([source]));
        return scene;
    }

    /// <summary>Parses authored source bytes and invokes the real scene-level morph without changing either input.</summary>
    private static NifExportExtractor.ExtractedScene Morph(byte[] primaryBytes, byte[] companionBytes)
    {
        var primaryBefore = primaryBytes.ToArray();
        var companionBefore = companionBytes.ToArray();
        var primaryInfo = Assert.IsType<NifInfo>(NifParser.Parse(primaryBytes));
        var companionInfo = Assert.IsType<NifInfo>(NifParser.Parse(companionBytes));
        var primary = NifExportExtractor.Extract(primaryBytes, primaryInfo, preserveDismemberPartitions: true);
        var companion = NifExportExtractor.Extract(companionBytes, companionInfo, preserveDismemberPartitions: true);
        var result = OriginalSkyrimBodyMorph.Apply(primaryBytes, primaryInfo, primary,
            companionBytes, companionInfo, companion, 0.75f);
        Assert.Equal(primaryBefore, primaryBytes);
        Assert.Equal(companionBefore, companionBytes);
        return result;
    }

    /// <summary>Authors an independent BS83 skinned triangle with one identity partition and distinct companion normals.</summary>
    private static byte[] Fixture(float[] positions, bool reverseNormals = false, string bodyName = "Body",
        int[]? rootChildren = null, bool hideFirst = false, float[]? secondPositions = null)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var bone = builder.AddString("Bone");
        var body = builder.AddString(bodyName);
        var shader = secondPositions is null ? 7 : 9;
        builder.AddBlock("NiNode", writer => Node(writer, root, rootChildren ?? (secondPositions is null ? [1, 2] : [1, 2, 7])));
        builder.AddBlock("NiNode", writer => Node(writer, bone, []));
        builder.AddBlock("NiTriShape", writer => Shape(writer, body, 3, hideFirst, shader));
        builder.AddBlock("NiTriShapeData", writer => GeometryData(writer, positions, reverseNormals));
        builder.AddBlock("BSDismemberSkinInstance", writer =>
        {
            NifTestBlockLayouts.SkinInstance(writer, 5, 6, 0, [1]);
            NifTestBlockLayouts.DismemberTail(writer, [(0x0101, 32)]);
        });
        builder.AddBlock("NiSkinData", writer => NifTestBlockLayouts.SkinData(writer, NifTestBlockLayouts.Identity,
            (0, 0, 0), 1, true,
            [new NifTestSkinBone
            {
                Rotation = NifTestBlockLayouts.Identity, Translation = (0, 0, 0), Scale = 1,
                BoundingSphere = [0, 0, 0, 16], Weights = [(0, 1), (1, 1), (2, 1)]
            }]));
        builder.AddBlock("NiSkinPartition", Partition);
        if (secondPositions is not null)
        {
            builder.AddBlock("NiTriShape", writer => Shape(writer, body, 8, false, shader));
            builder.AddBlock("NiTriShapeData", writer => GeometryData(writer, secondPositions, reverseNormals));
        }
        builder.AddBlock("BSLightingShaderProperty", writer => Lighting(writer, shader + 1));
        builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer,
            [@"textures\weight\body.dds", "", "", "", "", "", "", "", ""]));
        return builder.Build();
    }

    /// <summary>Writes a shape referencing the fixture's common skin and its own independently authored data block.</summary>
    private static void Shape(NifTestBlockWriter writer, int name, int data, bool hidden, int shader)
    {
        NifTestBlockLayouts.ObjectNet(writer, name);
        Transform(writer, hidden);
        writer.Ref(data).Ref(4).U32(0).I32(-1).Bool(false).Ref(shader).Ref(-1);
    }

    /// <summary>Writes ordinary BS83 lighting fields so the shape is drawable rather than a shaderless helper.</summary>
    private static void Lighting(NifTestBlockWriter writer, int textureSet)
    {
        writer.U32(0);
        NifTestBlockLayouts.ObjectNet(writer, -1);
        writer.U32(0x80400001).U32(1).F32s(0, 0, 1, 1).Ref(textureSet);
        writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 10).F32s(1, 1, 1, 1).F32s(0.3f, 2);
    }

    /// <summary>Writes BS83 triangle positions and independent literal normals and UVs.</summary>
    private static void GeometryData(NifTestBlockWriter writer, float[] positions, bool reverseNormals)
    {
        writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(positions);
        writer.U16(1).U32(0).Bool(true);
        writer.F32s(reverseNormals ? [0, 0, -1, 0, 0, -1, 0, 0, -1] : [0, 0, 1, 0, 0, 1, 0, 0, 1]);
        writer.F32s(0, 0, 0, 16).Bool(false).F32s(0, 0, 1, 0, 0, 1).U16(0x4000).Ref(-1);
        NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
    }

    /// <summary>Writes one complete identity vertex-map partition, including the BS83 LOD and global-VB footer.</summary>
    private static void Partition(NifTestBlockWriter writer)
    {
        writer.U32(1).U16(3).U16(1).U16(1).U16(0).U16(1).U16(0);
        writer.Bool(true).U16(0).U16(1).U16(2).Bool(true).F32s(1, 1, 1);
        writer.Bool(true).U16(0).U16(1).U16(2).Bool(true).Bytes([0, 0, 0]).U8(0).Bool(true);
    }

    /// <summary>Writes a BS83 node using the same explicit identity transform as the authored shape.</summary>
    private static void Node(NifTestBlockWriter writer, int name, int[] children)
    {
        NifTestBlockLayouts.ObjectNet(writer, name);
        Transform(writer);
        NifTestBlockLayouts.NodeTail(writer, children);
    }

    /// <summary>Writes NiAVObject visibility flags, identity local transform and no collision object.</summary>
    private static void Transform(NifTestBlockWriter writer, bool hidden = false)
    {
        writer.U32(hidden ? 0x0Fu : 0x0Eu).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
    }
}
