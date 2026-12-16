using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>An effect model with two nodes below its root, each with one triangle at (5, 0, 0) from the node.</summary>
public sealed class SkyrimWornEffectTests
{
    private const string Path = @"meshes\smoke.nif";

    private static readonly Vector3 RootPlace = new(100, 0, 0);
    private static readonly Vector3 NodePlace = new(0, 10, 0);
    private static readonly Vector3 ShapePlace = new(5, 0, 0);
    private static readonly Vector3 HeadPlace = new(0, 0, 120);

    [Fact]
    public void Each_child_hangs_on_its_bone_without_its_own_place()
    {
        var scene = Hang("MultiTechnique", "NamedNode&Head", "NamedNode&Head");

        Assert.Equal(2, scene.MeshParts.Count);
        Assert.All(scene.MeshParts, part => Assert.Equal(HeadPlace + ShapePlace, Place(scene, part)));
        Assert.All(scene.MeshParts, static part => Assert.Equal("Head", part.FollowBoneName));
    }

    [Fact]
    public void A_child_without_its_bone_stays_where_the_model_has_it()
    {
        var scene = Hang("MultiTechnique", "NamedNode&Head", "NamedNode&Tail");

        Assert.Equal(HeadPlace + ShapePlace, Place(scene, scene.MeshParts[0]));
        Assert.Equal(RootPlace + NodePlace + ShapePlace, Place(scene, scene.MeshParts[1]));
        Assert.Null(scene.MeshParts[1].FollowBoneName);
    }

    [Fact]
    public void One_child_without_a_way_leaves_the_whole_model_at_the_root()
    {
        var scene = Hang("MultiTechnique", "NamedNode&Head", null);

        Assert.All(scene.MeshParts, part => Assert.Equal(RootPlace + NodePlace + ShapePlace, Place(scene, part)));
    }

    [Fact]
    public void A_root_with_a_bone_hangs_there_with_every_place_kept()
    {
        var scene = Hang("NamedNode&Head", null, null);

        Assert.All(scene.MeshParts, part => Assert.Equal(HeadPlace + RootPlace + NodePlace + ShapePlace, Place(scene, part)));
    }

    [Fact]
    public void A_model_without_a_way_stands_at_the_root()
    {
        var scene = Hang(null, null, null);

        Assert.All(scene.MeshParts, part => Assert.Equal(RootPlace + NodePlace + ShapePlace, Place(scene, part)));
    }

    [Fact]
    public void A_file_gets_the_shapes_and_not_the_clouds()
    {
        var scene = Hang("NamedNode&Head", null, null);
        scene.MeshParts[0].Submesh.IsParticleCloud = true;

        Assert.Same(scene, scene.WithoutParticleClouds());
        Assert.False(Assert.Single(scene.MeshParts).Submesh.IsParticleCloud);
    }

    private static GlbScene Hang(string? root, string? first, string? second)
    {
        var data = Model(root, first, second);
        var scene = new GlbScene();
        var head = Matrix4x4.CreateTranslation(HeadPlace);
        var bones = new Dictionary<string, int> { ["Head"] = scene.AddNode("Head", 0, head, head, GlbNodeKind.Skeleton) };
        SkyrimWornEffect.Add(scene, bones, Path, data, NifParser.Parse(data)!);
        return scene;
    }

    private static Vector3 Place(GlbScene scene, GlbMeshPart part) =>
        Vector3.Transform(new Vector3(part.Submesh.Positions.AsSpan(0, 3)), scene.Nodes[part.NodeIndex!.Value].WorldTransform);

    private static readonly string[] Names = ["Root", "First", "Second", "Shape", "AttachT"];

    private static byte[] Model(string? root, string? first, string? second)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var names = Names.Select(builder.AddString).ToArray();
        void Node(int name, int way, bool hasWay, Vector3 place, int[] children) => builder.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, names[name], hasWay ? [way] : []);
            writer.U32(0x0E).F32s(place.X, place.Y, place.Z).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, children);
        });
        void Shape() => builder.AddBlock("NiTriShape", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, names[3]);
            writer.U32(0x0E).F32s(ShapePlace.X, ShapePlace.Y, ShapePlace.Z).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            writer.Ref(5).Ref(-1).U32(0).I32(-1).Bool(false).Ref(6).Ref(-1);
        });
        void Way(string? text) => builder.AddBlock("NiStringsExtraData", writer =>
        {
            writer.StringIndex(names[4]).U32(1).U32((uint)(text ?? string.Empty).Length);
            foreach (var letter in text ?? string.Empty)
            {
                writer.U8((byte)letter);
            }
        });
        Node(0, 8, root is not null, RootPlace, [1, 3]);
        Node(1, 9, first is not null, NodePlace, [2]);
        Shape();
        Node(2, 10, second is not null, NodePlace, [4]);
        Shape();
        builder.AddBlock("NiTriShapeData", static writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("BSLightingShaderProperty", static writer =>
        {
            writer.U32(0);
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0).U32(0x20).F32s(0, 0, 1, 1).Ref(7);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", static writer => NifTestBlockLayouts.TextureSet(writer,
            "textures\\smoke.dds", "", "", "", "", "", "", "", ""));
        Way(root);
        Way(first);
        Way(second);
        return builder.Build();
    }
}
