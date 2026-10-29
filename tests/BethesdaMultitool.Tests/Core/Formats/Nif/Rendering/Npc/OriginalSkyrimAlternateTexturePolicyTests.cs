// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Literal child arrays distinguish native geometry ordinals from extraction order and shape names.</summary>
public sealed class OriginalSkyrimAlternateTexturePolicyTests
{
    /// <summary>An empty authored list does not copy or validate an otherwise unused NIF source.</summary>
    [Fact]
    public void EmptyListReturnsTheUnchangedScene()
    {
        var (data, info, scene) = Fixture();
        Assert.Same(scene, OriginalSkyrimAlternateTexturePolicy.Apply(data, info, scene, []));
    }

    /// <summary>A hidden particle geometry counts before visible clothing even though extraction omitted it.</summary>
    [Fact]
    public void UsesDepthFirstGeometryOrderIncludingHiddenNonTriangleGeometryAndIgnoresNames()
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(1, Texture("variant.dds"), "CompletelyDifferentName"));
        Assert.Equal("textures\\variant.dds", result.MeshParts[0].Submesh.DiffuseTexturePath);
        Assert.Equal("old-skin", result.MeshParts[1].Submesh.DiffuseTexturePath);
        Assert.Equal(1, result.MeshParts[0].Submesh.SourceBlockIndex);
        Assert.Equal(2, result.MeshParts[1].Submesh.SourceBlockIndex);
    }

    /// <summary>Source-order duplicate texture entries replace one another; names never create extra targets.</summary>
    [Fact]
    public void LastDuplicateTextureIndexWins()
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(1, Texture("first.dds")), Entry(1, Texture("last.dds")));
        Assert.Equal("textures\\last.dds", result.MeshParts[0].Submesh.DiffuseTexturePath);
    }

    /// <summary>The built-in null texture set removes only the mapped geometry while preserving hierarchy identity.</summary>
    [Fact]
    public void NullTextureHidesItsGeometryWithoutRenumberingLaterEntries()
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(1, null), Entry(2, Texture("skin-swap.dds")));
        Assert.Equal(2, Assert.Single(result.MeshParts).Submesh.SourceBlockIndex);
        Assert.Equal("textures\\skin-swap.dds", result.MeshParts[0].Submesh.DiffuseTexturePath);
        Assert.Equal(scene.Nodes, result.Nodes);
        Assert.Equal(2, scene.MeshParts.Count);
    }

    /// <summary>A serialized zero is discarded before duplicate replacement or target-ordinal handling.</summary>
    [Fact]
    public void WireZeroAfterValidDoesNotReplaceIt()
    {
        var (data, info, scene) = Fixture();
        var zero = new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(new("BODY", 0, 1), null);
        var invalidZero = new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(new("BODY", 0, -1), null);
        var result = Apply(data, info, scene, Entry(1, Texture("retained")), zero, invalidZero);
        Assert.Equal("textures\\retained", result.MeshParts[0].Submesh.DiffuseTexturePath);
    }

    /// <summary>Duplicate entries coalesce before application, so an earlier null-set sentinel cannot latch a hide.</summary>
    [Fact]
    public void ValidTextureAfterNullSentinelRemainsVisible()
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(1, null), Entry(1, Texture("visible")));
        Assert.Equal(2, result.MeshParts.Count);
        Assert.Equal("textures\\visible", result.MeshParts[0].Submesh.DiffuseTexturePath);
    }

    /// <summary>A swap aimed at unextracted hidden geometry must not accidentally select the first visible mesh.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HiddenTargetDoesNotFallBackToVisibleGeometry(bool hide)
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(0, hide ? null : Texture("hidden.dds")));
        Assert.Equal("old-clothing", result.MeshParts[0].Submesh.DiffuseTexturePath);
        Assert.Equal("old-skin", result.MeshParts[1].Submesh.DiffuseTexturePath);
    }

    /// <summary>Every missing replacement slot is cleared instead of retaining a stale source texture.</summary>
    [Fact]
    public void ReplacesTheWholeSetAndClearsAbsentSlots()
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(1, Texture("new.dds")));
        var mesh = result.MeshParts[0].Submesh;
        Assert.Equal("textures\\new.dds", mesh.ShaderMetadata!.TextureSlots[0]);
        Assert.Equal(9, mesh.ShaderMetadata.TextureSlots.Count);
        Assert.All(mesh.ShaderMetadata.TextureSlots.Skip(1), path => Assert.Null(path));
        Assert.Null(mesh.NormalMapTexturePath);
        Assert.Equal("old-normal", scene.MeshParts[0].Submesh.NormalMapTexturePath);
        Assert.Equal("old-slot8", scene.MeshParts[0].Submesh.ShaderMetadata!.TextureSlots[8]);
    }

    /// <summary>The original texture record order differs from the shader texture set order.</summary>
    [Fact]
    public void MapsAllEightRecordSlotsAndAlwaysClearsTheNinth()
    {
        var (data, info, scene) = Fixture();
        var texture = Texture("tx00") with
        {
            NormalTexture = "tx01", EnvironmentTexture = "tx02", GlowTexture = "tx03",
            ParallaxTexture = "tx04", EnvironmentMapTexture = "tx05", Texture06 = "tx06", Texture07 = "tx07"
        };
        var result = Apply(data, info, scene, Entry(1, texture));
        string?[] expected = ["textures\\tx00", "textures\\tx01", "textures\\tx03", "textures\\tx04",
            "textures\\tx05", "textures\\tx02", "textures\\tx06", "textures\\tx07", null];
        Assert.Equal(expected, result.MeshParts[0].Submesh.ShaderMetadata!.TextureSlots);
    }

    /// <summary>MOxS retains the NIF normal-space flag even when TXST DNAM requests the opposite value.</summary>
    [Theory]
    [InlineData(false, 4)]
    [InlineData(true, 0)]
    public void PreservesShaderFlagsInsteadOfApplyingTextureRecordFlags(bool modelSpace, int textureFlags)
    {
        var (data, info, scene) = Fixture(modelSpace: modelSpace);
        var source = scene.MeshParts[0].Submesh.ShaderMetadata!;
        var result = Apply(data, info, scene, Entry(1, Texture("diffuse") with { NormalTexture = "normal", Flags = (ushort)textureFlags }));
        var mesh = result.MeshParts[0].Submesh;
        Assert.Equal(source.ShaderFlags, mesh.ShaderMetadata!.ShaderFlags);
        Assert.Equal(source.ShaderFlags2, mesh.ShaderMetadata.ShaderFlags2);
        Assert.Equal(source.OriginalSkyrimLighting, mesh.ShaderMetadata.OriginalSkyrimLighting);
        Assert.Equal(modelSpace ? null : "textures\\normal", mesh.NormalMapTexturePath);
        Assert.Equal("textures\\normal", mesh.ShaderMetadata.NormalMapPath);
    }

    /// <summary>The later NAM0 skin selection replaces a preceding geometry swap without recoloring clothing.</summary>
    [Fact]
    public void LaterSkinSelectionWinsOnOnlyTheSkinShape()
    {
        var (data, info, scene) = Fixture();
        var result = Apply(data, info, scene, Entry(1, Texture("clothing")), Entry(2, Texture("alternate-skin")));
        var skinTexture = Texture("selected-skin") with { NormalTexture = "selected-normal" };
        foreach (var part in result.MeshParts)
            OriginalSkyrimSkinMaterialPolicy.Apply(part.Submesh, skinTexture, Vector3.One);
        Assert.Equal("textures\\clothing", result.MeshParts[0].Submesh.DiffuseTexturePath);
        Assert.Null(result.MeshParts[0].Submesh.OriginalSkyrimSkin);
        Assert.Equal("textures\\selected-skin", result.MeshParts[1].Submesh.OriginalSkyrimSkin!.DiffuseTexturePath);
        Assert.Equal("textures\\selected-normal", result.MeshParts[1].Submesh.OriginalSkyrimSkin!.NormalTexturePath);
        Assert.Null(scene.MeshParts[1].Submesh.OriginalSkyrimSkin);
    }

    /// <summary>Applying or subsequently mutating a result cannot alter bytes, geometry, skin arrays or source metadata.</summary>
    [Fact]
    public void OwnsReturnedBuffersAndSnapshotsReplacementSlots()
    {
        var (data, info, scene) = Fixture();
        var originalBytes = data.ToArray();
        var result = Apply(data, info, scene, Entry(1, Texture("new")));
        Assert.NotSame(scene.Nodes, result.Nodes);
        Assert.NotSame(scene.NamedNodeWorldTransforms, result.NamedNodeWorldTransforms);
        for (var index = 0; index < 2; index++)
        {
            Assert.NotSame(scene.MeshParts[index], result.MeshParts[index]);
            var copy = result.MeshParts[index];
            copy.Submesh.Positions[0] = 99;
            copy.Submesh.Triangles[0] = 2;
            copy.Submesh.Normals![0] = 99;
            copy.Skin!.BoneBlockIndices[0] = 99;
            copy.Skin.BoneNames[0] = "changed";
            copy.Skin.InverseBindMatrices[0] = default;
            copy.Skin.PerVertexInfluences[0][0] = (99, 0);
            Assert.Equal(0f, scene.MeshParts[index].Submesh.Positions[0]);
            Assert.Equal((ushort)0, scene.MeshParts[index].Submesh.Triangles[0]);
            Assert.Equal(0f, scene.MeshParts[index].Submesh.Normals![0]);
            Assert.Equal(0, scene.MeshParts[index].Skin!.BoneBlockIndices[0]);
            Assert.Equal("bone", scene.MeshParts[index].Skin!.BoneNames[0]);
            Assert.Equal(Matrix4x4.Identity, scene.MeshParts[index].Skin!.InverseBindMatrices[0]);
            Assert.Equal((0, 1f), scene.MeshParts[index].Skin!.PerVertexInfluences[0][0]);
        }
        Assert.Equal(originalBytes, data);
        var slots = new string?[] { "first" };
        var descriptor = scene.MeshParts[0].Submesh.ShaderMetadata!.WithTextureSlots(slots);
        slots[0] = "mutated";
        Assert.Equal("first", descriptor.TextureSlots[0]);
        Assert.Throws<NotSupportedException>(() => ((IList<string?>)descriptor.TextureSlots)[0] = "mutated");
    }

    /// <summary>Unknown classes and invalid hierarchy references cannot silently shift a numeric target.</summary>
    [Theory]
    [InlineData("unknown")]
    [InlineData("cycle")]
    [InlineData("repeated")]
    [InlineData("bad-child")]
    [InlineData("multiple-roots")]
    public void RefusesUnqualifiedHierarchy(string mutation)
    {
        var (data, info, scene) = Fixture(mutation);
        var error = Record.Exception(() => Apply(data, info, scene, Entry(1, Texture("new"))));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
        Assert.Equal("old-clothing", scene.MeshParts[0].Submesh.DiffuseTexturePath);
    }

    /// <summary>An invalid geometry index has no name-based or extraction-order fallback.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void RefusesOutOfRangeOrdinal(int index)
    {
        var (data, info, scene) = Fixture();
        Assert.Throws<InvalidDataException>(() => Apply(data, info, scene, Entry(index, Texture("new"), "BODY")));
    }

    /// <summary>A missing or mismatched selected TXST is distinct from an authored null texture.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefusesUnresolvedTextureIdentity(bool mismatch)
    {
        var (data, info, scene) = Fixture();
        var entry = new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(new("BODY", 99, 1), mismatch ? Texture("wrong") : null);
        Assert.Throws<InvalidDataException>(() => Apply(data, info, scene, entry));
    }

    /// <summary>Produces a selected record with an explicit identity and one rootless texture path.</summary>
    /// <param name="diffuse">Authored diffuse path.</param>
    /// <returns>A new immutable texture record.</returns>
    private static TextureSetRecord Texture(string diffuse) => new() { FormId = 42, DiffuseTexture = diffuse };

    /// <summary>Pairs one authored numeric override with its exact selected record.</summary>
    /// <param name="index">Native depth-first geometry ordinal.</param>
    /// <param name="texture">Selected TXST, or null for the built-in 0x28 hide sentinel.</param>
    /// <param name="name">Audit-only authored shape name.</param>
    /// <returns>A value pair consumed without mutation.</returns>
    private static KeyValuePair<AlternateTextureEntry, TextureSetRecord?> Entry(int index, TextureSetRecord? texture, string name = "Body") =>
        new(new(name, texture?.FormId ?? 0x28, index), texture);

    /// <summary>Invokes the production policy with a fixed ordered entry list.</summary>
    /// <param name="data">Borrowed fixture bytes.</param>
    /// <param name="info">Matching parsed metadata.</param>
    /// <param name="scene">Borrowed extracted parts.</param>
    /// <param name="entries">Authored entries in original order.</param>
    /// <returns>The production result.</returns>
    private static NifExportExtractor.ExtractedScene Apply(byte[] data, NifInfo info, NifExportExtractor.ExtractedScene scene,
        params KeyValuePair<AlternateTextureEntry, TextureSetRecord?>[] entries) =>
        OriginalSkyrimAlternateTexturePolicy.Apply(data, info, scene, entries);

    /// <summary>Writes a literal LE hierarchy with traversal 4,1,2, while extracted parts contain only 1,2.</summary>
    /// <param name="mutation">Optional malformed hierarchy variant.</param>
    /// <param name="modelSpace">Whether the clothing shader retains model-space normals.</param>
    /// <returns>Owned bytes, parsed metadata and independently constructed visible extraction.</returns>
    /// <remarks>Block 4 is APP_CULLED NiParticleSystem geometry; null child slots do not increment the counter.</remarks>
    private static (byte[] Data, NifInfo Info, NifExportExtractor.ExtractedScene Scene) Fixture(string? mutation = null, bool modelSpace = false)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var name = builder.AddString("BODY");
        void Header(NifTestBlockWriter writer, bool hidden = false)
        {
            NifTestBlockLayouts.ObjectNet(writer, name);
            writer.U32(hidden ? 0x0Fu : 0x0Eu).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
        }
        builder.AddBlock("NiNode", writer =>
        {
            Header(writer);
            NifTestBlockLayouts.NodeTail(writer, mutation == "bad-child" ? [99] : [3, -1, 2]);
        });
        builder.AddBlock("NiTriShape", writer => { Header(writer); writer.Ref(-1).Ref(-1).U32(0).I32(-1).Bool(false).Ref(-1).Ref(-1); });
        builder.AddBlock("NiTriShape", writer => { Header(writer); writer.Ref(-1).Ref(-1).U32(0).I32(-1).Bool(false).Ref(-1).Ref(-1); });
        builder.AddBlock("NiNode", writer =>
        {
            Header(writer);
            NifTestBlockLayouts.NodeTail(writer, mutation switch { "cycle" => [0], "repeated" => [1, 1], _ => [4, 1] });
        });
        builder.AddBlock(mutation == "unknown" ? "UnqualifiedGeometry" : "NiParticleSystem", writer => Header(writer, true));
        if (mutation == "multiple-roots") builder.WithFooterRootsOverride(0, 2);
        var data = builder.Build();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));
        return (data, info, new NifExportExtractor.ExtractedScene
        {
            Nodes = [new(0, "root", "root", null, Matrix4x4.Identity, Matrix4x4.Identity)],
            NamedNodeWorldTransforms = new(StringComparer.OrdinalIgnoreCase) { ["root"] = Matrix4x4.Identity },
            MeshParts = [Part(1, false, modelSpace), Part(2, true, false)]
        });
    }

    /// <summary>Creates independent extracted geometry and skin buffers with distinguishable original materials.</summary>
    /// <param name="block">Exact authored source block index.</param>
    /// <param name="skin">Whether this is an exposed RGB-tint skin material.</param>
    /// <param name="modelSpace">Whether original shader flags request model-space normals.</param>
    /// <returns>A new privately owned extracted part.</returns>
    private static NifExportExtractor.ExtractedMeshPart Part(int block, bool skin, bool modelSpace) => new()
    {
        Name = skin ? "BodyMale_Big04" : "BODY", ParentNodeBlockIndex = 0,
        ShapeLocalTransform = Matrix4x4.Identity, ShapeWorldTransform = Matrix4x4.Identity,
        Submesh = new RenderableSubmesh
        {
            ShapeName = skin ? "BodyMale_Big04" : "BODY", SourceBlockIndex = block,
            Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0], Triangles = [0, 1, 2], Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1],
            DiffuseTexturePath = skin ? "old-skin" : "old-clothing", NormalMapTexturePath = "old-normal",
            ShaderMetadata = new()
            {
                PropertyType = "BSLightingShaderProperty", ShaderType = skin ? 5u : 0u,
                ShaderFlags = (skin ? 1u << 21 : 0) | (modelSpace ? 1u << 12 : 0), ShaderFlags2 = 0,
                OriginalSkyrimLighting = new OriginalSkyrimLightingParameters(10, Vector3.One, 1, 1),
                TextureSlots = Enumerable.Range(0, 9).Select(index => (string?)$"old-slot{index}").ToArray()
            }
        },
        Skin = new()
        {
            BoneBlockIndices = [0], BoneNames = ["bone"], InverseBindMatrices = [Matrix4x4.Identity],
            PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]]
        }
    };
}
