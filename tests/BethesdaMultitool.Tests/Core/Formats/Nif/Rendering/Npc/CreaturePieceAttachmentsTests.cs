using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Saws, screens and domes of creatures hang on the node that their models name.</summary>
public sealed class CreaturePieceAttachmentsTests
{
    private static readonly Matrix4x4 Foot = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(10, 20, 30);

    /// <summary>The piece stands on its bone; the case of the name does not matter.</summary>
    [Theory]
    [InlineData("Bip01 R Foot 01")]
    [InlineData("bip01 r foot 01")]
    public void APieceStandsOnTheBoneItNames(string named)
    {
        var place = Assert.NotNull(Find(new CreaturePieceAttachments(Plan()), Piece("Saw", named)));
        Assert.True(place.Found);
        Assert.Equal(Foot, place.World);
        Assert.Equal(named, place.Bone);
    }

    /// <summary>A model without the string has no place of its own, one with an unknown node is left out.</summary>
    [Fact]
    public void AnUnknownNodeLeavesThePieceOut()
    {
        var attachments = new CreaturePieceAttachments(Plan());
        Assert.Null(Find(attachments, Piece("Eyes", null)));
        Assert.Null(Find(attachments, Piece("Eyes", " ")));
        Assert.False(Assert.NotNull(Find(attachments, Piece("Brain", "DomeRoot"))).Found);
    }

    /// <summary>A node of an earlier piece carries the next one; both follow the bone of the first.</summary>
    [Fact]
    public void APieceCanHangOnAnotherPiece()
    {
        var attachments = new CreaturePieceAttachments(Plan());
        Find(attachments, Piece("DomeRoot", "Bip01 R Foot 01", (1, 0, 0)));
        var place = Assert.NotNull(Find(attachments, Piece("Brain", "DomeRoot")));
        Assert.True(Vector3.Distance(new Vector3(10, 21, 30), place.World.Translation) < 1e-5f);
        Assert.Equal("Bip01 R Foot 01", place.Bone);
    }

    /// <summary>Both ways of drawing a creature put the piece there.</summary>
    [Fact]
    public void BothDrawingsPutThePieceOnItsBone()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bmt-creature-pieces-" + Guid.NewGuid().ToString("N"));
        try
        {
            Write(folder, "meshes\\creatures\\robot\\skeleton.nif", Skeleton());
            Write(folder, "meshes\\creatures\\robot\\saw.nif", Piece("Saw", "Bip01 R Foot 01"));
            Write(folder, "meshes\\creatures\\robot\\lost.nif", Piece("Lost", "Bip01 Absent"));
            using var archives = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([folder]));
            using var textures = new NifTextureResolver();
            var plan = Plan("meshes\\creatures\\robot\\saw.nif", "meshes\\creatures\\robot\\lost.nif");

            var scene = Assert.IsType<BethesdaMultitool.Core.Formats.Nif.Rendering.Export.GlbScene>(
                NpcCompositionExportAdapter.BuildCreature(plan, archives));
            var part = Assert.Single(scene.MeshParts);
            Assert.Equal("Bip01 R Foot 01", part.FollowBoneName);
            AssertStandsOnTheFoot(part.Submesh);
            var model = Assert.IsType<NifRenderableModel>(NpcCompositionRenderAdapter.BuildCreature(plan, archives, textures));
            AssertStandsOnTheFoot(Assert.Single(model.Submeshes));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void AssertStandsOnTheFoot(RenderableSubmesh submesh)
    {
        var corner = new Vector3(submesh.Positions[3], submesh.Positions[4], submesh.Positions[5]);
        Assert.True(Vector3.Distance(new Vector3(10, 22, 30), corner) < 1e-4f, corner.ToString());
    }

    private static CreaturePiecePlace? Find(CreaturePieceAttachments attachments, byte[] data) =>
        attachments.Find(data, Assert.IsType<NifInfo>(NifParser.Parse(data)));

    private static CreatureCompositionPlan Plan(params string[] pieces) => new()
    {
        Creature = new CreatureScanEntry("Robot", null, null, null, null, null, 0),
        Options = new CreatureCompositionOptions(),
        SkeletonNifPath = "meshes\\creatures\\robot\\skeleton.nif",
        BodyModelPaths = pieces,
        BoneTransforms = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase) { ["Bip01 R Foot 01"] = Foot },
        HeadAttachmentTransform = Matrix4x4.CreateTranslation(0, 0, 100)
    };

    private static byte[] Skeleton()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var root = builder.AddString("Scene Root");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, []));
        return builder.Build();
    }

    /// <summary>A model of one triangle whose second corner lies at x = 2.</summary>
    private static byte[] Piece(string rootName, string? named, (float X, float Y, float Z) at = default)
    {
        var builder = new NifTestFileBuilder(false, 34);
        var root = builder.AddString(rootName);
        var shape = builder.AddString("Shape");
        var prn = builder.AddString("Prn");
        var target = builder.AddString(named ?? "Absent");
        builder.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, root, named is null ? [] : [1]);
            NifTestBlockLayouts.AvObject(writer, 34, 0x0E, at, NifTestBlockLayouts.Identity, 1);
            NifTestBlockLayouts.NodeTail(writer, [2]);
        });
        builder.AddBlock("NiStringExtraData", writer => writer.StringIndex(prn).StringIndex(target));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, shape, 3, properties: [4]));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("BSShaderPPLightingProperty", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, -1);
            NifTestBlockLayouts.ShaderLightingPrefix(writer, 1, 1, 0x82000000, 1, 1f, 3);
            writer.Ref(-1).F32(0f).I32(0).F32(4f).F32(1f);
        });
        return builder.Build();
    }

    private static void Write(string folder, string path, byte[] data)
    {
        var target = Path.Combine(folder, path.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, data);
    }
}
