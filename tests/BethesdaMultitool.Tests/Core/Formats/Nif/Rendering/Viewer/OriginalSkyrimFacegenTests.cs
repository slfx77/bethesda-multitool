using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;
using static BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRendererConstants12;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Original TESV's baked-head profile, independent of actor QNAM and RGB-tint skin.</summary>
public sealed class OriginalSkyrimFacegenTests
{
    /// <summary>Preserves Addvar's authored slot roles, raw metadata, and absent normal/tangent arrays.</summary>
    [Fact]
    public void AuthoredHeadRetainsFaceTintDetailAndLightingWithoutQnam()
    {
        var source = Head();
        var metadata = source.ShaderMetadata;
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, null);
        var material = Assert.IsType<OriginalSkyrimSkinMaterial>(source.OriginalSkyrimSkin);
        Assert.True(material.IsFacegenHead);
        Assert.True(material.ModelSpaceNormals);
        Assert.True(material.SoftLightingEnabled);
        Assert.Equal(.4f, material.SoftLightingRolloff);
        Assert.Equal(33f, material.Specular.W);
        AssertClose(new Vector3(1.698392f, 2.0465108f, 2.6899996f), new Vector3(material.Specular.X, material.Specular.Y, material.Specular.Z));
        Assert.Equal(@"textures\actors\character\male\malehead.dds", material.DiffuseTexturePath);
        Assert.Equal(@"textures\actors\character\male\malehead_msn.dds", material.NormalTexturePath);
        Assert.Equal(@"textures\actors\character\male\malehead_sk.dds", material.SubsurfaceTexturePath);
        Assert.Equal(@"textures\actors\character\male\malehead_s.dds", material.SpecularTexturePath);
        Assert.Equal(@"textures\actors\character\male\maleheaddetail_rough01.dds", material.DetailTexturePath);
        Assert.Equal(@"textures\actors\character\facegendata\facetint\skyrim.esm\00013255.dds", material.TintTexturePath);
        Assert.Null(source.Normals);
        Assert.Null(source.Tangents);
        Assert.Null(source.Bitangents);
        Assert.Null(source.NormalMapTexturePath);
        Assert.Same(metadata, source.ShaderMetadata);
        Assert.Equal(4u, metadata!.ShaderType);
        Assert.Equal(0x82401703u, metadata.ShaderFlags);
        Assert.Equal(0x02008021u, metadata.ShaderFlags2);
        Assert.Equal(@"data\Textures\Actors\Character\FaceGenData\FaceTint\Skyrim.esm\00013255.dds", metadata.GetTextureSlot(6));
    }

    /// <summary>A baked tint texture remains authoritative even when the unrelated body tint is invalid.</summary>
    [Fact]
    public void BakedHeadDoesNotConsumeBodyTint()
    {
        var source = Head();
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, new Vector3(float.NaN));
        Assert.True(source.OriginalSkyrimSkin!.IsFacegenHead);
        Assert.Equal(Vector3.One, source.OriginalSkyrimSkin.TintColor);
    }

    /// <summary>Exercises the real decoder and pose materializer with no source normal or tangent streams.</summary>
    [Fact]
    public void HeadWithoutVertexNormalsUsesPosedModelAxesAndRetainsSourceOwnership()
    {
        var source = Head();
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, null);
        var scene = new BethesdaViewerScene("head", BethesdaViewerScenePurpose.NpcAppearance, null);
        var world = Matrix4x4.CreateScale(2f, 3f, 4f) * Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var node = scene.AddNode("head", 0, world, world, BethesdaViewerNodeRole.Attachment);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "head", NodeIndex = node, Submesh = source });
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        Assert.True(decoded.MeshParts[0].Submesh.HasBump);
        Assert.Equal(source.OriginalSkyrimSkin!.NormalTexturePath, decoded.MeshParts[0].Submesh.NormalMapTexturePath);
        Assert.Same(source.OriginalSkyrimSkin, decoded.MeshParts[0].Submesh.OriginalSkyrimSkin);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        var vertex = posed.Mesh.Submeshes[0].Vertices[0];
        AssertClose(new Vector3(0f, 2f, 0f), vertex.Tangent);
        AssertClose(new Vector3(-3f, 0f, 0f), vertex.Bitangent);
        AssertClose(new Vector3(0f, 0f, 4f), vertex.Normal);
        AssertClose(Vector3.Normalize(new Vector3(-3f, 1f, 1f)),
            BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(new Vector3(.75f, .625f, 1f), vertex));
        Assert.Null(source.Normals);
        Assert.Null(source.Tangents);
        Assert.Null(source.Bitangents);
        Assert.Equal(Vector3.Zero, decoded.MeshParts[0].Submesh.Vertices[0].Normal);
    }

    /// <summary>Literal expected channels distinguish texture roles, the red/blue offset, and unclamped detail.</summary>
    [Fact]
    public void FacegenEquationUsesTintThenDetailWithoutTheBodyScale()
    {
        var actual = BethesdaViewerOriginalSkyrimSkin12.FacegenOverlay(
            new Vector3(.25f, .5f, .75f), new Vector3(0f, .5f, 1f), new Vector3(0f, .25f, .5f));
        AssertClose(new Vector3(.0009765625f, .498046875f, 1.88232421875f), actual);
    }

    /// <summary>The neutral authored detail reproduces the shipped RGB scale without replacing arbitrary detail.</summary>
    [Fact]
    public void QuarterDetailRetainsTheShippedChannelOffsets()
    {
        var actual = BethesdaViewerOriginalSkyrimSkin12.FacegenOverlay(
            new Vector3(.25f, .5f, .75f), new Vector3(0f, .5f, 1f), new Vector3(.25f));
        AssertClose(new Vector3(.063232421875f, .498046875f, .948486328125f), actual);
    }

    /// <summary>A head without its own tint or detail texture is a plain head part and takes the body's color.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void HeadWithoutItsOwnMapsIsColoredLikeTheBody(int missingSlot)
    {
        var source = Head(missingSlot: missingSlot);
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, new Vector3(.5f));
        var material = Assert.IsType<OriginalSkyrimSkinMaterial>(source.OriginalSkyrimSkin);
        Assert.False(material.IsFacegenHead);
        Assert.Equal(new Vector3(.49803924560546875f), material.TintColor);
        Assert.Null(material.DetailTexturePath);
        Assert.Null(material.TintTexturePath);
    }

    /// <summary>A head without the texture for the light below the surface keeps its own maps and gets no such light.</summary>
    [Fact]
    public void HeadWithoutSubsurfaceTextureHasNoLightBelowTheSurface()
    {
        var source = Head(missingSlot: 2);
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, null);
        var material = Assert.IsType<OriginalSkyrimSkinMaterial>(source.OriginalSkyrimSkin);
        Assert.True(material.IsFacegenHead);
        Assert.False(material.SoftLightingEnabled);
        Assert.Null(material.SubsurfaceTexturePath);
    }

    /// <summary>Original Calder/Felldir scar flags retain tangent-space specular input without unused texture lanes.</summary>
    [Fact]
    public void ScarKeepsTangentNormalWithoutSubsurfaceOrSeparateSpecularMaps()
    {
        var source = Scar();
        var metadata = source.ShaderMetadata;
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, new Vector3(.5f));
        var material = Assert.IsType<OriginalSkyrimSkinMaterial>(source.OriginalSkyrimSkin);
        Assert.False(material.IsFacegenHead);
        Assert.False(material.ModelSpaceNormals);
        Assert.False(material.SoftLightingEnabled);
        Assert.Null(material.SubsurfaceTexturePath);
        Assert.Null(material.SpecularTexturePath);
        Assert.Null(material.DetailTexturePath);
        Assert.Null(material.TintTexturePath);
        Assert.Equal(33f, material.Specular.W);
        Assert.Equal(new Vector3(.49803924560546875f), material.TintColor);
        Assert.Equal(@"textures\actors\character\male\facedetails\faceleftsidegash12.dds", source.DiffuseTexturePath);
        Assert.Equal(@"textures\actors\character\male\facedetails\faceleftsidegash12_n.dds", source.NormalMapTexturePath);
        Assert.Same(metadata, source.ShaderMetadata);
        Assert.All(metadata!.TextureSlots.Skip(2), path => Assert.Equal(string.Empty, path));
        var constants = new PerDrawConstants { TextureState = new Vector4(1f, 0f, 6f, 2f) };
        BethesdaViewerOriginalSkyrimSkin12.ApplyMaterialConstants(ref constants, material,
            new TexIndexQuad(11, 12, 13, 14), 15, 16);
        Assert.Equal(0x100006u, (uint)constants.TextureState.Z);
        Assert.Equal(0f, constants.EffectFalloff.Y);
        Assert.Equal(material.Specular, constants.Specular);
    }

    /// <summary>A light whose texture is missing is switched off: light below the surface, or the shine of children's skin.</summary>
    [Theory]
    [InlineData(0u, 1u << 25)]
    [InlineData(1u << 12, 0u)]
    public void ALightWithoutItsTextureIsSwitchedOff(uint additionalFlags, uint additionalFlags2)
    {
        var source = Scar(additionalFlags, additionalFlags2);
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, Vector3.One);
        var material = Assert.IsType<OriginalSkyrimSkinMaterial>(source.OriginalSkyrimSkin);
        Assert.False(material.SoftLightingEnabled);
        Assert.Null(material.SubsurfaceTexturePath);
        Assert.Null(material.SpecularTexturePath);
        Assert.Equal(additionalFlags == 0u ? 33f : 0f, material.Specular.W);
    }

    /// <summary>Preserves refusal for programs that override or extend the supported Facegen lighting family.</summary>
    [Theory]
    [InlineData(1u << 18, 0u)]
    [InlineData(1u << 23, 0u)]
    [InlineData(0u, 1u << 26)]
    public void UnsupportedHeadProgramsRemainExplicit(uint additionalFlags, uint additionalFlags2)
    {
        var source = Head(additionalFlags: additionalFlags, additionalFlags2: additionalFlags2);
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimSkinMaterialPolicy.Apply(source, null, null));
        Assert.Null(source.OriginalSkyrimSkin);
    }

    /// <summary>A selected biped texture set still selects RGB tint and never adopts baked head maps.</summary>
    [Fact]
    public void BipedOverrideStillUsesQnamInsteadOfHeadTextures()
    {
        var source = Head();
        var textureSet = new TextureSetRecord
        {
            Flags = 4, DiffuseTexture = "body-d", NormalTexture = "body-msn",
            GlowTexture = "body-sk", Texture07 = "body-s"
        };
        OriginalSkyrimSkinMaterialPolicy.Apply(source, textureSet, new Vector3(.5f));
        var material = source.OriginalSkyrimSkin!;
        Assert.False(material.IsFacegenHead);
        Assert.Null(material.DetailTexturePath);
        Assert.Null(material.TintTexturePath);
        Assert.Equal(new Vector3(.49803924560546875f), material.TintColor);
        Assert.Equal(@"textures\body-d", material.DiffuseTexturePath);
        Assert.Equal(0x82401703u, source.ShaderMetadata!.ShaderFlags);
    }

    /// <summary>Native head constants preserve sampler flags and specular/SSS indices; RGB tint resets head-only lanes.</summary>
    [Fact]
    public void NativeConstantsKeepHeadTexturesSeparateFromSpecularAndSubsurface()
    {
        var source = Head();
        OriginalSkyrimSkinMaterialPolicy.Apply(source, null, null);
        var material = source.OriginalSkyrimSkin!;
        var constants = new PerDrawConstants { TextureState = new Vector4(1f, 0f, 6f, 2f), EnvMap = new Vector4(-1f, 0f, 0f, 0f) };
        var textures = new TexIndexQuad(11, 12, 13, 14);
        BethesdaViewerOriginalSkyrimSkin12.ApplyMaterialConstants(ref constants, material, textures, 15, 16);
        Assert.Equal(textures, constants.TexIndices);
        Assert.Equal(0x700006u, (uint)constants.TextureState.Z);
        Assert.Equal(-1f, constants.TextureState.W);
        Assert.Equal(new Vector4(.4f, 1f, 15f, 16f), constants.EffectFalloff);
        Assert.Equal(material.Specular, constants.Specular);
        Assert.Equal(0f, constants.EffectTint.W);
        Assert.Equal(new Vector4(-1f, 0f, 0f, 0f), constants.EnvMap);
        var body = material with { IsFacegenHead = false, ModelSpaceNormals = false, TintColor = new Vector3(.5f) };
        BethesdaViewerOriginalSkyrimSkin12.ApplyMaterialConstants(ref constants, body, textures, 17, 18);
        Assert.Equal(0x100006u, (uint)constants.TextureState.Z);
        Assert.Equal(new Vector4(.4f, 1f, 0f, 0f), constants.EffectFalloff);
        Assert.Equal(new Vector4(.5f, .5f, .5f, 0f), constants.EffectTint);
    }

    /// <summary>Builds a tiny geometry fixture with independently recorded Addvar shader fields and slot names.</summary>
    /// <param name="missingSlot">The authored texture slot to omit, or -1 to retain every slot.</param>
    /// <param name="additionalFlags">Additional first-word shader flags for negative controls.</param>
    /// <param name="additionalFlags2">Additional second-word shader flags for negative controls.</param>
    /// <param name="softLighting">Whether the head requests the soft-lighting program.</param>
    /// <param name="metadata">An independently recorded material to use with the same tiny geometry.</param>
    /// <returns>A submesh whose material has not yet been prepared.</returns>
    private static RenderableSubmesh Head(int missingSlot = -1, uint additionalFlags = 0, uint additionalFlags2 = 0,
        bool softLighting = true, NifShaderTextureMetadata? metadata = null)
    {
        string?[] slots =
        [
            @"Actors\Character\Male\MaleHead.dds", @"Actors\Character\Male\MaleHead_msn.dds",
            @"Actors\Character\Male\MaleHead_sk.dds", @"Actors\Character\Male\MaleHeadDetail_Rough01.dds",
            "", "", @"data\Textures\Actors\Character\FaceGenData\FaceTint\Skyrim.esm\00013255.dds",
            @"textures\actors\character\male\MaleHead_S.dds", ""
        ];
        if (missingSlot >= 0)
        {
            slots[missingSlot] = null;
        }
        return new RenderableSubmesh
        {
            Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0], Triangles = [0, 1, 2], UVs = [0, 0, 1, 0, 0, 1],
            VertexColors = [255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255], UseVertexColors = true,
            DiffuseTexturePath = "original", NormalMapTexturePath = "original-normal",
            ShaderMetadata = metadata ?? new NifShaderTextureMetadata
            {
                PropertyType = "BSLightingShaderProperty", ShaderType = 4,
                ShaderFlags = 0x82401703u | additionalFlags,
                ShaderFlags2 = (softLighting ? 0x02008021u : 0x00008021u) | additionalFlags2,
                TextureSlots = slots,
                OriginalSkyrimLighting = new OriginalSkyrimLightingParameters(
                    33f, new Vector3(.6313726f, .7607848f, 1f), 2.6899996f, .4f)
            }
        };
    }

    /// <summary>Reuses the tiny geometry with the independently recorded original scar family, flags, and empty lanes.</summary>
    /// <param name="additionalFlags">Additional normal-space flags for negative controls.</param>
    /// <param name="additionalFlags2">Additional soft-lighting flags for negative controls.</param>
    /// <returns>A tangent-space RGB-tint scar without extra material maps.</returns>
    private static RenderableSubmesh Scar(uint additionalFlags = 0, uint additionalFlags2 = 0) =>
        Head(metadata: new NifShaderTextureMetadata
        {
            PropertyType = "BSLightingShaderProperty", ShaderType = 5,
            ShaderFlags = 0x8E600303u | additionalFlags, ShaderFlags2 = 0x00008080u | additionalFlags2,
            TextureSlots = [@"Actors\Character\Male\FaceDetails\FaceLeftSideGash12.dds",
                @"Actors\Character\Male\FaceDetails\FaceLeftSideGash12_n.dds", "", "", "", "", "", "", ""],
            OriginalSkyrimLighting = new OriginalSkyrimLightingParameters(33f, Vector3.One, .5f, .3f)
        });

    /// <summary>Checks independently calculated float results within the existing native-math test tolerance.</summary>
    private static void AssertClose(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < .00001f, $"Expected {expected}, got {actual}.");
}
