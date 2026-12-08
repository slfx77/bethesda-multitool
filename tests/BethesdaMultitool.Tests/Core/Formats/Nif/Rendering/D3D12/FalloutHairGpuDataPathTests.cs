using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     DESIGN-2 test (i): the FO3/FNV hair flag travels from the submesh through the decoder and the pose materializer
///     to the cached draw state. CachedSubmesh12 needs live cache entries, so its chain and residency are checked
///     through FalloutHairMaterialPolicy (the methods it calls) and pinned in its source.
/// </summary>
public sealed class FalloutHairGpuDataPathTests
{
    /// <summary>The eyebrow packs no generic specular, carries its layer and the AnisoMap, and tags -8.</summary>
    [Fact]
    public void Eyebrow_DecodesWithoutGenericSpecularAndWithLayerAndAniso()
    {
        var source = FalloutHairTestData.Eyebrow(specularColor: (1f, 1f, 1f));

        var decoded = Decode(source);

        // ReferenceMeshCache12.BuildSpecular packs Vector4.Zero (vSpecular.w 0) for a non-emissive shape whose
        // SpecularEnabled is false.
        Assert.False(decoded.SpecularEnabled);
        Assert.False(decoded.IsEmissive);
        Assert.True(decoded.HasBump);
        var hair = Assert.NotNull(decoded.FalloutHair);
        Assert.Equal(FalloutHairTestData.Layer, decoded.FalloutHairLayerTexturePath);
        Assert.Equal(FalloutHairMaterialPolicy.AnisoTexturePath, decoded.FalloutHairAnisoTexturePath);
        Assert.Null(decoded.OblivionHairLayerTexturePath);
        Assert.Equal(-8f, FalloutHairMaterialPolicy.ResolveTextureState(hair));
    }

    /// <summary>Specular bit cleared: SM3002, -7, the layer still bound and no AnisoMap.</summary>
    [Fact]
    public void SpecularBitCleared_DecodesSm3002WithoutAniso()
    {
        var decoded = Decode(FalloutHairTestData.Eyebrow(FalloutHairTestData.NoSpecularShaderFlags));

        var hair = Assert.NotNull(decoded.FalloutHair);
        Assert.Equal(FalloutHairTestData.Layer, decoded.FalloutHairLayerTexturePath);
        Assert.Null(decoded.FalloutHairAnisoTexturePath);
        Assert.Equal(-7f, FalloutHairMaterialPolicy.ResolveTextureState(hair));
    }

    /// <summary>
    ///     A Hair shape with neither the Specular bit nor a slot-2 path has no texture that could mark it, yet it is
    ///     still SM3002 (-7, not the -1 sentinel), and the materializer keeps its raw vertex colors under an actor tint
    ///     so COLOR0.g reaches the shader. Near miss: the same shape without Hair is whitened as today.
    /// </summary>
    [Fact]
    public void HairWithoutLayerOrSpecular_IsStillTaggedAndKeepsRawVertexColors()
    {
        var hairShape = Tinted(FalloutHairTestData.NoSpecularShaderFlags);
        var hair = Assert.NotNull(hairShape.FalloutHair);
        Assert.Null(hair.LayerTexturePath);
        Assert.Equal(-7f, FalloutHairMaterialPolicy.ResolveTextureState(hair));

        var decoded = Decode(hairShape);
        Assert.NotNull(decoded.FalloutHair);
        Assert.Null(decoded.FalloutHairLayerTexturePath);
        Assert.Null(decoded.FalloutHairAnisoTexturePath);

        var posedHair = Assert.Single(Materialize(hairShape).Mesh.Submeshes);
        Assert.NotNull(posedHair.FalloutHair);
        Assert.All(posedHair.Vertices,
            vertex => VectorAssert.Equal(new Vector4(51f / 255f, 1f, 1f, 1f), vertex.VertexColor));

        var ordinary = Tinted(0x82000100u);
        Assert.Null(ordinary.FalloutHair);
        var posedOrdinary = Assert.Single(Materialize(ordinary).Mesh.Submeshes);
        Assert.All(posedOrdinary.Vertices, vertex => Assert.Equal(Vector4.One, vertex.VertexColor));
    }

    /// <summary>A FO3 PP specular shape without Hair keeps its generic specular and no hair state.</summary>
    [Fact]
    public void NonHairSpecularShape_KeepsGenericSpecular()
    {
        var decoded = Decode(FalloutHairTestData.Eyebrow(FalloutHairTestData.NonHairShaderFlags,
            specularColor: (1f, 1f, 1f)));

        Assert.True(decoded.SpecularEnabled);
        Assert.True(decoded.Glossiness > 0f);
        Assert.Null(decoded.FalloutHair);
        Assert.Null(decoded.FalloutHairLayerTexturePath);
        Assert.Null(decoded.FalloutHairAnisoTexturePath);
    }

    /// <summary>aniso.dds is BC3 (256 x 256, 9 mips), a format the shared residency test admits.</summary>
    [Fact]
    public void AnisoMap_IsAdmittedAsAResidentLayerFormat()
    {
        Assert.True(OblivionHairLayerPolicy.IsResidentLayer(FalloutHairMaterialPolicy.AnisoTexturePath, true, false,
            GpuTexturePayloadFormat.BC3));
        Assert.False(OblivionHairLayerPolicy.IsResidentLayer(FalloutHairMaterialPolicy.AnisoTexturePath, false, false,
            GpuTexturePayloadFormat.BC3));
    }

    /// <summary>
    ///     The chain picks the tag from FalloutHair alone and first; residency is applied in WithResidentHairLayer,
    ///     outside the frozen _textureState, so a cached -8 reads -7 while the AnisoMap is not resident.
    /// </summary>
    [Fact]
    public void CachedSubmesh_ChoosesTheTagFirstAndDemotesOutsideTheFrozenChain()
    {
        var cache = ReadRenderingSource("D3D12/CachedSubmesh12.cs");
        var state = SourceContract.Extract(cache, "    public Vector4 TextureState", "    public bool TexturesReady");

        SourceContract.AssertOrder(state,
            "var textureStateW = -1f;",
            "if (FalloutHair is { } falloutHair)",
            "textureStateW = FalloutHairMaterialPolicy.ResolveTextureState(falloutHair);",
            "else if (OriginalSkyrimHairTint is not null)",
            "_textureState = state;",
            "return WithResidentHairLayer(state);",
            "private Vector4 WithResidentHairLayer(Vector4 state)",
            "state.Z = (uint)state.Z | OblivionHairLayerPolicy.TextureFlag;",
            "state.W = FalloutHairMaterialPolicy.ApplyAnisoResidency(state.W, HasResidentFalloutHairAniso);",
            "return state;");
        Assert.DoesNotContain("HasResidentFalloutHairAniso",
            SourceContract.Extract(state, "    public Vector4 TextureState", "    private Vector4 WithResidentHairLayer"),
            StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "(HasResidentFalloutHairLayer ? FalloutHairLayer!.BindlessIndex : " +
            "HasResidentOblivionHairLayer ? OblivionHairLayer!.BindlessIndex : fallbackIndex)", cache);
        Assert.Contains("cache.IsLiveAdmissionHeld(FalloutHairLayer) || cache.IsLiveAdmissionHeld(FalloutHairAniso)",
            cache, StringComparison.Ordinal);
    }

    /// <summary>
    ///     TexIndices.w carries the AnisoMap between the gradient and the glow map in every draw, the glow text kept
    ///     whole; the mesh cache acquires both textures after the TES4 layer and hands them to the cached submesh.
    /// </summary>
    [Fact]
    public void Draws_CarryTheAnisoMapInTexIndicesW()
    {
        var renderer = ReadRenderingSource("D3D12/ReferenceRenderer12.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "sub.GradientMap?.BindlessIndex ?? sub.FalloutHairAniso?.BindlessIndex ?? " +
            "sub.Lighting30GlowMap?.BindlessIndex ?? 0", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "draw.Submesh.GradientMap?.BindlessIndex ?? draw.Submesh.FalloutHairAniso?.BindlessIndex ?? " +
            "draw.Submesh.Lighting30GlowMap?.BindlessIndex ?? 0", renderer);
        var viewer = ReadRenderingSource("D3D12/Viewer/BethesdaViewerStaticRenderer12.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "submesh.FalloutHairAniso?.BindlessIndex ?? submesh.Lighting30GlowMap?.BindlessIndex ?? _neutralTextureIndex",
            viewer);

        var owner = ReadRenderingSource("D3D12/ReferenceMeshCache12.cs");
        SourceContract.AssertOrder(owner,
            "resources.AcquireTexture(() => ResolveTexture(sub.OblivionHairLayerTexturePath!))",
            "resources.AcquireTexture(() => ResolveTexture(sub.FalloutHairLayerTexturePath!))",
            "resources.AcquireTexture(() => ResolveTexture(sub.FalloutHairAnisoTexturePath!))",
            "FalloutHair = sub.FalloutHair,",
            "FalloutHairLayer = falloutHairLayer,",
            "FalloutHairAniso = falloutHairAniso,");
    }

    /// <summary>
    ///     Both world draw paths ask FalloutHairMaterialPolicy whether the specular-LOD fade applies, so a -8 hair
    ///     draw, whose Specular.w is 0, still fades its AnisoMap lobe with distance (DESIGN-2 OPEN 3); the behavior is
    ///     FalloutHairMaterialPolicyTests.SpecularTag_TakesTheClassicSpecularLodFade.
    /// </summary>
    [Fact]
    public void WorldDraws_FadeTheHairLobeWithTheClassicSpecularLod()
    {
        var renderer = ReadRenderingSource("D3D12/ReferenceRenderer12.cs");

        SourceContract.AssertContainsIgnoringWhitespace(
            "SpecularLodParams: _classicSpecularLodProfile.ShaderParameters(" +
            "specularEligible: FalloutHairMaterialPolicy.TakesSpecularLodFade(effectiveSpecular, textureState)));",
            renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "specularEligible: " +
            "FalloutHairMaterialPolicy.TakesSpecularLodFade(effectiveSpecular, material.TextureState));",
            renderer);
        Assert.DoesNotContain("specularEligible: effectiveSpecular.W > 0f", renderer, StringComparison.Ordinal);
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh source) =>
        ReferenceSubmeshDecoder12.Decode(source,
            new ReferenceSubmeshDecodeOptions12(source.DiffuseTexturePath, source.NormalMapTexturePath));

    /// <summary>
    ///     An actor-tinted eyebrow without a slot-2 path whose authored vertex colors have red 0.2 and green 1.
    /// </summary>
    private static RenderableSubmesh Tinted(uint shaderFlags)
    {
        var source = FalloutHairTestData.Eyebrow(shaderFlags, layer: null,
            vertexColors: [51, 255, 255, 255, 51, 255, 255, 255, 51, 255, 255, 255]);
        source.TintColor = (0.3f, 0.2f, 0.1f);
        return source;
    }

    private static BethesdaViewerPosedScene12 Materialize(RenderableSubmesh source)
    {
        var scene = new BethesdaViewerScene("hair", BethesdaViewerScenePurpose.NpcAppearance);
        var node = scene.AddNode("hair", BethesdaViewerScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Attachment);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "hair", NodeIndex = node, Submesh = source });
        return BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
    }

    private static string ReadRenderingSource(string relative) =>
        SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", relative);
}
