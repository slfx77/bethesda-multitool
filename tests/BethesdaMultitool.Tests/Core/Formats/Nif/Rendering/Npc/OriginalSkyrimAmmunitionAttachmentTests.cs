// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original rigid quivers retain source child transforms and apply native visibility ordering without source mutation.</summary>
public sealed class OriginalSkyrimAmmunitionAttachmentTests
{
    /// <summary>The model root alone resets; child transforms and the sibling arrow retain their distinct ancestry.</summary>
    [Fact]
    public void ResetsOnlyModelRootAndPreservesRigidHierarchyAndSourceIdentity()
    {
        var data = Fixture();
        var original = data.ToArray();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var (scene, bones, mountWorld) = Destination();
        OriginalSkyrimAmmunitionAttachment.Add(scene, Visual(12), data, info, bones);
        Assert.Equal(4, scene.MeshParts.Count);
        var root = Assert.Single(scene.Nodes, node => node.SourceBlockIndex == 0);
        var quiver = Assert.Single(scene.Nodes, node => node.SourceBlockIndex == 1);
        var arrow = Assert.Single(scene.Nodes, node => node.SourceBlockIndex == 2);
        var sibling = Assert.Single(scene.Nodes, node => node.SourceBlockIndex == 5);
        Assert.Equal(bones["QUIVER"], root.ParentIndex);
        Assert.Equal(Matrix4x4.Identity, root.LocalTransform);
        Assert.Equal(mountWorld, root.WorldTransform);
        var quiverLocal = new Matrix4x4(0, 2, 0, 0, -2, 0, 0, 0, 0, 0, 2, 0, 4, 5, 6, 1);
        Assert.Equal(quiverLocal, quiver.LocalTransform);
        Assert.Equal(quiverLocal * mountWorld, quiver.WorldTransform);
        Assert.Equal(Matrix4x4.CreateTranslation(1, 2, 3), arrow.LocalTransform);
        Assert.Equal(arrow.LocalTransform * quiver.WorldTransform, arrow.WorldTransform);
        Assert.Equal(scene.Nodes.IndexOf(root), sibling.ParentIndex);
        Assert.Equal(Matrix4x4.CreateTranslation(17, 18, 19) * mountWorld, sibling.WorldTransform);
        Assert.All(scene.MeshParts, part =>
        {
            Assert.Null(part.Skin);
            Assert.Equal("meshes/test-quiver.nif", part.Submesh.SourceNifPath);
            Assert.Equal(new float[] { 0, 0, 0, 2, 0, 0, 0, 3, 0 }, part.Submesh.Positions);
            Assert.Equal(new ushort[] { 0, 1, 2 }, part.Submesh.Triangles);
            Assert.Equal(GlbNodeKind.Attachment, scene.Nodes[part.NodeIndex!.Value].Kind);
            Assert.Null(scene.Nodes[part.NodeIndex.Value].LookupName);
        });
        Assert.Equal(original, data);
        Assert.Single(bones);
    }

    /// <summary>Count selects existing numbered arrow objects and never creates copies or culls the root-level sibling.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(12, 4)]
    public void CountChangesOnlyAuthoredArrowVisibility(int count, int expectedParts)
    {
        var data = Fixture();
        var (scene, bones, _) = Destination();
        OriginalSkyrimAmmunitionAttachment.Add(scene, Visual(count), data, Assert.IsType<NifInfo>(NifParser.Parse(data)), bones);
        Assert.Equal(expectedParts, scene.MeshParts.Count);
        Assert.Contains(scene.MeshParts, part => part.Submesh.SourceBlockIndex == 4);
        Assert.Contains(scene.MeshParts, part => part.Submesh.SourceBlockIndex == 5);
        Assert.Equal(count > 1, scene.MeshParts.Any(part => part.Submesh.SourceBlockIndex == 2));
        Assert.Equal(count > 2, scene.MeshParts.Any(part => part.Submesh.SourceBlockIndex == 3));
    }

    /// <summary>Count unculls a numbered arrow after a null-set swap but cannot uncull the unaddressed quiver body.</summary>
    [Fact]
    public void CountRunsAfterNullTextureSetVisibilityAndRetainsRestoredSourceTextures()
    {
        var data = Fixture();
        var (scene, bones, _) = Destination();
        var visual = Visual(12, Swap(0, null), Swap(2, null));
        OriginalSkyrimAmmunitionAttachment.Add(scene, visual, data, Assert.IsType<NifInfo>(NifParser.Parse(data)), bones);
        var arrow = Assert.Single(scene.MeshParts, part => part.Submesh.SourceBlockIndex == 2);
        Assert.Equal("textures\\quiver-source.dds", arrow.Submesh.DiffuseTexturePath);
        Assert.DoesNotContain(scene.MeshParts, part => part.Submesh.SourceBlockIndex == 4);
        Assert.Contains(scene.MeshParts, part => part.Submesh.SourceBlockIndex == 5);
    }

    /// <summary>Only the last accepted duplicate swap affects visibility or textures; serialized zero is ignored.</summary>
    [Fact]
    public void CoalescesTextureSwapsBeforeCountAndPreservesUnrelatedMaterials()
    {
        var data = Fixture();
        var (scene, bones, _) = Destination();
        var replacement = new TextureSetRecord { FormId = 0x123, DiffuseTexture = "quiver-variant.dds" };
        var zero = new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(new("unused", 0, 2), null);
        OriginalSkyrimAmmunitionAttachment.Add(scene, Visual(12, Swap(2, null), Swap(2, replacement), zero),
            data, Assert.IsType<NifInfo>(NifParser.Parse(data)), bones);
        Assert.Equal("textures\\quiver-variant.dds", Assert.Single(scene.MeshParts,
            part => part.Submesh.SourceBlockIndex == 4).Submesh.DiffuseTexturePath);
        Assert.All(scene.MeshParts.Where(part => part.Submesh.SourceBlockIndex != 4),
            part => Assert.Equal("textures\\quiver-source.dds", part.Submesh.DiffuseTexturePath));
    }

    /// <summary>Unsupported transforms, skin or controllers are rejected even when count would hide their shape.</summary>
    [Theory]
    [InlineData("missing-prn")]
    [InlineData("wrong-prn")]
    [InlineData("duplicate-prn")]
    [InlineData("root-controller")]
    [InlineData("child-controller")]
    [InlineData("hidden-controller")]
    [InlineData("shader-controller")]
    [InlineData("alternate-parent")]
    [InlineData("skin")]
    [InlineData("cycle")]
    [InlineData("nonfinite")]
    public void RefusesBeforeAnyDestinationMutation(string mutation)
    {
        var data = Fixture(mutation);
        var original = data.ToArray();
        var (scene, bones, _) = Destination();
        var originalNodes = scene.Nodes.ToArray();
        var error = Record.Exception(() => OriginalSkyrimAmmunitionAttachment.Add(scene, Visual(1), data,
            Assert.IsType<NifInfo>(NifParser.Parse(data)), bones));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
        Assert.Equal(originalNodes, scene.Nodes);
        Assert.Empty(scene.MeshParts);
        Assert.Equal(original, data);
    }

    /// <summary>Missing actor mount and invalid source selection fail without partially attaching a model.</summary>
    [Theory]
    [InlineData("missing-mount")]
    [InlineData("bad-mount")]
    [InlineData("wrong-mount-name")]
    [InlineData("zero-count")]
    [InlineData("zero-form")]
    [InlineData("wrong-revision")]
    [InlineData("bad-swap")]
    public void RejectsInvalidAdmissionWithoutPublishing(string mutation)
    {
        var data = Fixture();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var (scene, bones, _) = Destination();
        var visual = Visual(12);
        if (mutation == "missing-mount") bones.Clear();
        if (mutation == "bad-mount") bones["QUIVER"] = 99;
        if (mutation == "wrong-mount-name") bones["QUIVER"] = 0;
        if (mutation == "zero-count") visual = visual with { Count = 0 };
        if (mutation == "zero-form") visual = visual with { FormId = 0 };
        if (mutation == "wrong-revision")
        {
            info.BsVersion = 84;
        }

        if (mutation == "bad-swap") visual = Visual(12,
            new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(new("unused", 0x123, 0), null));
        var error = Record.Exception(() => OriginalSkyrimAmmunitionAttachment.Add(scene, visual, data, info, bones));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
        Assert.Equal(2, scene.Nodes.Count);
        Assert.Empty(scene.MeshParts);
    }

    /// <summary>Repeated preparation owns separate geometry and never rewrites source root transforms or cull flags.</summary>
    [Fact]
    public void RepeatedAttachmentOwnsIndependentGeometryWithoutPatchingBytes()
    {
        var data = Fixture();
        var original = data.ToArray();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var (first, firstBones, _) = Destination();
        var (second, secondBones, _) = Destination();
        OriginalSkyrimAmmunitionAttachment.Add(first, Visual(12), data, info, firstBones);
        OriginalSkyrimAmmunitionAttachment.Add(second, Visual(12), data, info, secondBones);
        first.MeshParts[0].Submesh.Positions[0] = 100;
        first.MeshParts[0].Submesh.Triangles[0] = 2;
        Assert.Equal(0f, second.MeshParts[0].Submesh.Positions[0]);
        Assert.Equal((ushort)0, second.MeshParts[0].Submesh.Triangles[0]);
        Assert.Equal(original, data);
    }

    /// <summary>Creates an actor mount with a noncommuting world transform.</summary>
    /// <returns>A new destination and mutable test-only bone index.</returns>
    private static (GlbScene Scene, Dictionary<string, int> Bones, Matrix4x4 World) Destination()
    {
        var scene = new GlbScene();
        var world = Matrix4x4.CreateRotationX(.6f) * Matrix4x4.CreateTranslation(20, 30, 40);
        var mount = scene.AddNode("QUIVER", 0, world, world, GlbNodeKind.Skeleton, lookupName: "QUIVER");
        return (scene, new() { ["QUIVER"] = mount }, world);
    }

    /// <summary>Creates an explicitly owned source selection without external file access.</summary>
    /// <param name="count">Actual inventory count.</param>
    /// <param name="swaps">Ordered authored texture replacements.</param>
    /// <returns>A new immutable visual selection.</returns>
    private static OriginalSkyrimAmmunitionVisual Visual(int count,
        params KeyValuePair<AlternateTextureEntry, TextureSetRecord?>[] swaps) =>
        new(0x1397F, count, "meshes/test-quiver.nif", new AssetRecordOwner("Selected", "AMMO", 0x1397F,
            0x1397F, "Skyrim.esm", null, 0, 0), swaps);

    /// <summary>Pairs a numeric source-geometry target with a TXST or the built-in null-set sentinel.</summary>
    /// <param name="index">Native geometry ordinal.</param>
    /// <param name="texture">Replacement TXST; null means built-in 0x28.</param>
    /// <returns>An immutable entry pair whose shape name is deliberately irrelevant.</returns>
    private static KeyValuePair<AlternateTextureEntry, TextureSetRecord?> Swap(int index, TextureSetRecord? texture) =>
        new(new("audit-name", texture?.FormId ?? 0x28, index), texture);

    /// <summary>Authors a complete original BS83 rigid model with hidden Arrow1, visible Arrow2, body and sibling Arrow:0.</summary>
    /// <param name="mutation">Optional unsupported source variant.</param>
    /// <returns>New NIF bytes with one root, one Prn and independently authored child transforms.</returns>
    /// <remarks>Geometry is shared only through the original data-block reference; no production serializer is used.</remarks>
    private static byte[] Fixture(string? mutation = null)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var names = new[] { "Arrow", "ArrowQuiver", "Arrow1", "Arrow2", "ArrowQuiver:0", "Arrow:0", "Prn", mutation == "wrong-prn" ? "WeaponBow" : "QUIVER" }
            .Select(builder.AddString).ToArray();
        builder.AddBlock("NiNode", writer =>
        {
            int[] extra = mutation switch { "missing-prn" => [], "duplicate-prn" => [7, 7], _ => [7] };
            NifTestBlockLayouts.ObjectNet(writer, names[0], extra, mutation == "root-controller" ? 0 : -1);
            writer.U32(0x0E).F32s(91, 92, 93).F32s(0, -1, 0, 1, 0, 0, 0, 0, 1).F32(3).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, [1, 5]);
        });
        builder.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, names[1], controller: mutation == "child-controller" ? 1 : -1);
            writer.U32(mutation == "alternate-parent" ? 0x20Eu : 0x0Eu).F32s(4, 5, 6)
                .F32s(0, -1, 0, 1, 0, 0, 0, 0, 1).F32(2).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, mutation == "cycle" ? [0] : [2, 3, 4]);
        });
        void Shape(NifTestBlockWriter writer, int index, float x, float y, float z)
        {
            NifTestBlockLayouts.ObjectNet(writer, names[index], controller: mutation == "hidden-controller" && index == 3 ? 3 : -1);
            writer.U32(index == 2 ? 0x0Fu : 0x0Eu).F32s(mutation == "nonfinite" && index == 3 ? float.NaN : x, y, z)
                .F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            writer.Ref(6).Ref(mutation == "skin" && index == 3 ? 6 : -1).U32(0).I32(-1).Bool(false).Ref(8).Ref(-1);
        }
        builder.AddBlock("NiTriShape", writer => Shape(writer, 2, 1, 2, 3));
        builder.AddBlock("NiTriShape", writer => Shape(writer, 3, 7, 8, 9));
        builder.AddBlock("NiTriShape", writer => Shape(writer, 4, 11, 12, 13));
        builder.AddBlock("NiTriShape", writer => Shape(writer, 5, 17, 18, 19));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("NiStringExtraData", writer => writer.StringIndex(names[6]).StringIndex(names[7]));
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(0);
            NifTestBlockLayouts.ObjectNet(writer, -1, controller: mutation == "shader-controller" ? 8 : -1);
            writer.U32(0).U32(0x20).F32s(0, 0, 1, 1).Ref(9);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer,
            "textures\\quiver-source.dds", "", "", "", "", "", "", "", ""));
        return builder.Build();
    }
}
