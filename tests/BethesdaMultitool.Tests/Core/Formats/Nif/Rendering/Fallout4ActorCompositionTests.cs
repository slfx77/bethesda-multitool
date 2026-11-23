using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

public sealed class Fallout4ActorCompositionTests
{
    [Theory]
    [InlineData(0f, true)]
    [InlineData(.5f, true)]
    [InlineData(float.NaN, false)]
    public void StoredBindReaderDoesNotApplyRuntimeScaleVectors(float scale, bool finite)
    {
        var (data, nif) = SkinFile(scale);
        if (!finite)
        {
            Assert.Throws<InvalidDataException>(() => Fallout4ActorSkin.Read(data, nif, 0, default));
            return;
        }
        var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(Fallout4ActorSkin.Read(data, nif, 0, default));
        Assert.Equal(Matrix4x4.Identity, Assert.Single(skin.InverseBindMatrices));
        Assert.Equal((0, 1f), Assert.Single(Assert.Single(skin.PerVertexInfluences)));
    }

    [Fact]
    public void FlattenedClothBoneKeepsItsAuthoredFrameRatherThanAnInventedHeadParent()
    {
        var scene = new GlbScene();
        var head = scene.AddNode("HEAD", 0, Matrix4x4.CreateTranslation(0, 0, 120),
            Matrix4x4.CreateTranslation(0, 0, 120), GlbNodeKind.Skeleton, "HEAD");
        NifExportExtractor.ExtractedNode[] nodes =
        [
            new(2, "Hair_Cloth", "Hair_Cloth", 0, Matrix4x4.CreateTranslation(1, 2, 122), Matrix4x4.CreateTranslation(1, 2, 122)),
            new(1, "HEAD", "HEAD", 0, Matrix4x4.CreateTranslation(0, 0, 118), Matrix4x4.CreateTranslation(0, 0, 118)),
            new(0, "Root", null, null, Matrix4x4.Identity, Matrix4x4.Identity)
        ];
        var worlds = FalloutActorSkeleton.AddSourceNodes(scene, nodes,
            new Dictionary<string, int> { ["HEAD"] = head }, "head.nif", default);
        Assert.Equal(new Vector3(1, 2, 122), worlds["Hair_Cloth"].Translation);
        Assert.Equal(new Vector3(0, 0, 120), worlds["HEAD"].Translation);
        Assert.NotEqual(head, scene.Nodes.Single(static node => node.LookupName == "Hair_Cloth").ParentIndex);
    }

    [Fact]
    public void SupplementalBoneWithAnAuthoredHeadParentUsesTheSelectedSkeletonParent()
    {
        var scene = new GlbScene();
        var head = scene.AddNode("HEAD", 0, Matrix4x4.CreateTranslation(0, 0, 120),
            Matrix4x4.CreateTranslation(0, 0, 120), GlbNodeKind.Skeleton, "HEAD");
        NifExportExtractor.ExtractedNode[] nodes =
        [
            new(2, "Hair_Cloth", "Hair_Cloth", 1, Matrix4x4.CreateTranslation(1, 2, 3), Matrix4x4.CreateTranslation(1, 2, 121)),
            new(1, "HEAD", "HEAD", null, Matrix4x4.CreateTranslation(0, 0, 118), Matrix4x4.CreateTranslation(0, 0, 118))
        ];
        var worlds = FalloutActorSkeleton.AddSourceNodes(scene, nodes,
            new Dictionary<string, int> { ["HEAD"] = head }, "head.nif", default);
        Assert.Equal(new Vector3(1, 2, 123), worlds["Hair_Cloth"].Translation);
        Assert.Equal(head, scene.Nodes.Single(static node => node.LookupName == "Hair_Cloth").ParentIndex);
    }

    [Fact]
    public void PackedWeightsRetainAllFourStoredLanesWithoutNormalization()
    {
        var bytes = Lanes(.25f, .25f, .25f, .125f);
        var lanes = Assert.Single(Fallout4ActorSkin.ReadInfluences(bytes, Shape(), 4, false, default));
        Assert.Equal(new[] { .25f, .25f, .25f, .125f }, lanes.Select(static lane => lane.Weight));
        Assert.Equal(new[] { 0, 1, 2, 3 }, lanes.Select(static lane => lane.BoneIdx));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidStoredFourthLaneIsRejected(float fourth)
    {
        Assert.Throws<InvalidDataException>(() =>
            Fallout4ActorSkin.ReadInfluences(Lanes(.25f, .25f, .25f, fourth), Shape(), 4, false, default));
    }

    [Fact]
    public void ZeroWeightUnusedJointDoesNotRequireAPaletteEntry()
    {
        var bytes = Lanes(1f, 0f, 0f, 0f);
        bytes[9] = 255;
        var lanes = Assert.Single(Fallout4ActorSkin.ReadInfluences(bytes, Shape(), 1, false, default));
        Assert.Equal((0, 1f), Assert.Single(lanes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void WeightedInvalidJointOrEmptyWeightsAreRejected(int mode)
    {
        var bytes = mode == 0 ? Lanes(0, 0, 0, 0) : Lanes(1, 0, 0, 0);
        bytes[8] = (byte)mode;
        Assert.Throws<InvalidDataException>(() =>
            Fallout4ActorSkin.ReadInfluences(bytes, Shape(), 1, false, default));
    }

    [Fact]
    public void BindBakeUsesStoredInverseThenTheSelectedRaceSkeletonWorld()
    {
        var mesh = Mesh();
        var skin = Skin(Matrix4x4.CreateTranslation(-3, 0, 0));
        FalloutActorBindPose.Bake(mesh, skin, new Dictionary<string, Matrix4x4>
        {
            ["HEAD"] = Matrix4x4.CreateTranslation(0, 0, 120)
        }, default);
        Assert.Equal(new[] { -2f, 2f, 123f }, mesh.Positions);
        Assert.Null(mesh.BindPosePositions);
        Assert.Null(mesh.LocalBounds);
    }

    [Fact]
    public void MissingRaceJointCannotBecomeRigidGeometry()
    {
        var mesh = Mesh();
        Assert.Throws<NotSupportedException>(() => FalloutActorBindPose.Bake(
            mesh, Skin(Matrix4x4.Identity), new Dictionary<string, Matrix4x4>(), default));
        Assert.Equal(new[] { 1f, 2f, 3f }, mesh.Positions);
    }

    [Fact]
    public void PackedLaneDecodeHonorsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => Fallout4ActorSkin.ReadInfluences(
            Lanes(1, 0, 0, 0), Shape(), 1, false, cancellation.Token));
    }

    [Fact]
    public void ActualArmatureSlotsReplaceBodyAndHandsWithoutDroppingTheCap()
    {
        var body = Part("body", 0x00c00008);
        var hands = Part("hands", 0x30);
        var clothes = Part("clothes", 0x40000008);
        var gloves = Part("gloves", 0x00200030);
        var cap = Part("cap", 1);
        var appearance = new NpcAppearance
        {
            SkinParts = [body, hands], EquippedItems = [clothes, gloves, cap]
        };
        Assert.Equal(new[] { clothes, gloves, cap }, FalloutActorParts.Select(appearance, true));
        Assert.Equal(new[] { body, hands }, FalloutActorParts.Select(appearance, false));
    }

    [Fact]
    public void CompetingOutfitArmaturesAreNotResolvedByEnumerationOrder()
    {
        var appearance = new NpcAppearance { EquippedItems = [Part("a", 8), Part("b", 8)] };
        Assert.Throws<NotSupportedException>(() => FalloutActorParts.Select(appearance, true));
    }

    [Fact]
    public void InlineSkinTextureSetRetainsMaterialLightingAndUsesFallout4Slots()
    {
        var mesh = Mesh();
        mesh.Fallout4Material = Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts
        {
            Flags1 = Fallout4MaterialPrecedence.SpecularFlag1, Smoothness = .6f,
            SpecularStrength = .7f, TextureSet = ["old-d", "old-n"]
        }, null);
        mesh = FalloutActorParts.ApplyInlineSkin(mesh, new TextureSetRecord
        {
            DiffuseTexture = "body_d.dds", NormalTexture = "body_n.dds", Texture07 = "body_s.dds"
        });
        Assert.Equal("body_d.dds", mesh.DiffuseTexturePath);
        Assert.Equal("body_n.dds", mesh.NormalMapTexturePath);
        Assert.Equal("body_s.dds", mesh.SpecularMapTexturePath);
        var material = Assert.IsType<Fallout4ResolvedLightingMaterial>(mesh.Fallout4Material);
        Assert.Equal(.6f, material.Smoothness);
        Assert.Equal(.7f, material.SpecularScale);
        Assert.Equal("body_s.dds", material.Slot(7));
    }

    private static EquippedItem Part(string path, uint slots) => new()
    {
        MeshPath = path, BipedFlags = slots, FalloutArmature = new FalloutActorArmature(1, 2, null, null)
    };

    private static RenderableSubmesh Mesh() => new()
    {
        Positions = [1, 2, 3], Normals = [0, 0, 1], Triangles = [0, 0, 0]
    };

    private static NifExportExtractor.ExtractedSkinBinding Skin(Matrix4x4 inverse) => new()
    {
        BoneBlockIndices = [1], BoneNames = ["HEAD"], InverseBindMatrices = [inverse],
        PerVertexInfluences = [[(0, 1f)]]
    };

    private static NifSceneGraphBlockReader.BsTriShapeInfo Shape() =>
        new(0, 0, -1, 3UL | (64UL << 44), 1, 0, 0, 12);

    private static byte[] Lanes(float first, float second, float third, float fourth)
    {
        var bytes = new byte[12];
        float[] weights = [first, second, third, fourth];
        for (var i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2, 2),
                BitConverter.HalfToUInt16Bits((Half)weights[i]));
            bytes[8 + i] = (byte)i;
        }
        return bytes;
    }

    private static (byte[] Data, NifInfo Nif) SkinFile(float scale)
    {
        // BS130's 118-byte shape header, one 32-byte vertex and one triangle, followed by
        // named root/bone nodes and a one-bone BSSkin instance with an optional scale vector.
        var data = new byte[268];
        I(8, -1);
        F(28, 1); F(44, 1); F(60, 1); F(64, 1);
        I(68, -1); I(88, 2); I(92, -1); I(96, -1);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(100), 8UL | (5UL << 28) | (0x41UL << 44));
        I(108, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(112), 1);
        I(114, 38);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(138), BitConverter.HalfToUInt16Bits((Half)1));
        I(156, 1); I(192, 2);
        I(160, 1); I(164, 4); I(168, 1); I(172, 3); I(176, 1);
        F(180, scale); F(184, 1); F(188, 1);
        I(196, 1);
        F(216, 1); F(232, 1); F(248, 1); F(264, 1);
        var nif = new NifInfo { BinaryVersion = NifVersions.Gamebryo202007, BsVersion = 130, BlockCount = 5 };
        nif.Strings.AddRange(["Shape", "Root", "HEAD"]);
        nif.Blocks.AddRange(
        [
            new() { Index = 0, TypeName = "BSTriShape", DataOffset = 0, Size = 156 },
            new() { Index = 1, TypeName = "NiNode", DataOffset = 156, Size = 4 },
            new() { Index = 2, TypeName = "BSSkin::Instance", DataOffset = 160, Size = 32 },
            new() { Index = 3, TypeName = "NiNode", DataOffset = 192, Size = 4 },
            new() { Index = 4, TypeName = "BSSkin::BoneData", DataOffset = 196, Size = 72 }
        ]);
        return (data, nif);

        void I(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);
        void F(int offset, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset), value);
    }
}
