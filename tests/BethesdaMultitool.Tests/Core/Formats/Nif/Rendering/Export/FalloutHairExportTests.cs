using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using ImageMagick;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     DESIGN-2 test (m): one prepared material for FO3/FNV hair, read by both independent writers (the native GLB
///     writer and the shared scene model the .blend writer reads). The slot-2 LayerMap is baked into the base color as
///     lerp(Base, Layer, Layer.a) (SM3003.pso:249-251) before the tint bake, and is never also exported as emission.
/// </summary>
public sealed class FalloutHairExportTests
{
    private static readonly byte[] BasePixels = [100, 120, 140, 255, 100, 120, 140, 255];
    private static readonly byte[] LayerPixels = [200, 40, 60, 255, 10, 20, 30, 0];

    /// <summary>
    ///     HCLR (0.25, 0.5, 0.75) bakes as clamp(2 * HCLR) = (0.5, 1, 1): a texel with Layer.a 1 is Layer.rgb times it,
    ///     one with Layer.a 0 is Base.rgb times it, and coverage stays the base alpha.
    /// </summary>
    [Fact]
    public void TintedEyebrow_BakesTheLayerUnderTheTint()
    {
        using var resolver = Resolver(FalloutHairTestData.Diffuse, FalloutHairTestData.Layer);
        var eyebrow = TintedEyebrow();

        var prepared = Prepare(eyebrow, resolver);

        Assert.Equal(new byte[] { 100, 40, 60, 255, 50, 120, 140, 255 }, Pixels(prepared.BaseColorImage!.Png));
        Assert.Equal(FalloutHairTestData.Layer, prepared.Key.FalloutHairLayerPath);
        Assert.Null(prepared.EmissiveImage);
        Assert.False(prepared.HasEmission);
    }

    /// <summary>Two eyebrows that differ only in their layer path never share a prepared material.</summary>
    [Fact]
    public void DifferentLayers_NeverShareAKey()
    {
        const string otherLayer = @"textures\characters\hair\EyebrowAlt_hl.dds";
        using var resolver = Resolver(FalloutHairTestData.Diffuse, FalloutHairTestData.Layer, otherLayer);
        var cache = new Dictionary<NifMaterialCacheKey, NifPreparedMaterial>();
        var first = TintedEyebrow();
        var second = TintedEyebrow(otherLayer);

        var firstPrepared = NifMaterialPreparation.Prepare(first, resolver, cache, default);
        var secondPrepared = NifMaterialPreparation.Prepare(second, resolver, cache, default);

        Assert.NotEqual(firstPrepared.Key, secondPrepared.Key);
        Assert.NotSame(firstPrepared, secondPrepared);
        Assert.Equal(2, cache.Count);
        Assert.Same(firstPrepared, NifMaterialPreparation.Prepare(TintedEyebrow(), resolver, cache, default));
    }

    /// <summary>
    ///     One decoded base and layer bake once, in memory: a second NPC with the same hair gets the same layered
    ///     instance, another layer over the same base gets its own, and the base stays unmodified.
    /// </summary>
    [Fact]
    public void SameBaseAndLayer_BakeOnce()
    {
        const string otherLayer = @"textures\characters\hair\EyebrowAlt_hl.dds";
        using var resolver = Resolver(FalloutHairTestData.Diffuse, FalloutHairTestData.Layer, otherLayer);
        var baseTexture = Assert.IsType<DecodedTexture>(resolver.GetTexture(FalloutHairTestData.Diffuse));
        var basePixels = baseTexture.Pixels.ToArray();

        var first = FalloutHairLayerBaker.Bake(TintedEyebrow(), baseTexture, resolver);
        var second = FalloutHairLayerBaker.Bake(TintedEyebrow(), baseTexture, resolver);
        var other = FalloutHairLayerBaker.Bake(TintedEyebrow(otherLayer), baseTexture, resolver);

        Assert.NotNull(first);
        Assert.NotSame(baseTexture, first);
        Assert.Same(first, second);
        Assert.NotNull(other);
        Assert.NotSame(first, other);
        Assert.Equal(new byte[] { 200, 40, 60, 255, 100, 120, 140, 255 }, first.Pixels);
        Assert.Equal(basePixels, baseTexture.Pixels);
    }

    /// <summary>
    ///     The scene model's base color image (NifNeutralSceneAdapter, read by the .blend writer) and the image the GLB
    ///     writer embeds carry the same baked pixels, each written from the prepared material.
    /// </summary>
    [Fact]
    public void BothWriters_CarryTheSameBakedBaseColor()
    {
        using var resolver = Resolver(FalloutHairTestData.Diffuse, FalloutHairTestData.Layer);
        var scene = Scene(TintedEyebrow());
        byte[] expected = [100, 40, 60, 255, 50, 120, 140, 255];

        var document = Adapt(scene, resolver);
        var neutral = Assert.Single(document.Materials);
        var neutralImage = Assert.NotNull(neutral.Texture);
        Assert.Null(neutral.EmissiveTexture);
        Assert.Equal(expected, Pixels(document.Images[neutralImage.ImageIndex].CopyContent()));

        var native = Assert.Single(Native(scene, resolver).LogicalMaterials);
        Assert.Equal(expected, Pixels(Channel(native, "BaseColor").Texture!.PrimaryImage.Content.Content.ToArray()));
        Assert.Null(native.FindChannel("Emissive")?.Texture);
    }

    /// <summary>
    ///     Untinted, the eyebrow's vertex RGB (0.2, 1, 1) exports as white in the GLB and in the scene model (only
    ///     COLOR0.g is read and the untinted tint is 1, DESIGN-2 OPEN 4); a non-hair shape keeps the same colors.
    /// </summary>
    [Fact]
    public void UntintedEyebrow_ExportsWhiteVertexColorsAndANonHairShapeKeepsItsOwn()
    {
        using var resolver = Resolver(FalloutHairTestData.Diffuse, FalloutHairTestData.Layer);
        byte[] colors = [51, 255, 255, 255, 51, 255, 255, 255, 51, 255, 255, 255];
        var hair = FalloutHairTestData.Eyebrow(vertexColors: colors);
        var ordinary = FalloutHairTestData.Eyebrow(FalloutHairTestData.NonHairShaderFlags, vertexColors: colors);
        Assert.NotNull(hair.FalloutHair);
        Assert.Null(ordinary.FalloutHair);

        AssertVertexColors(hair, resolver, Vector4.One);
        AssertVertexColors(ordinary, resolver, new Vector4(51f / 255f, 1f, 1f, 1f));
    }

    /// <summary>
    ///     A Hair-flagged shape with no hair hint in its name or paths takes the hair PBR profile and no emission, its
    ///     base color the layer bake; with Hair cleared the same shape keeps the slot-2 map as its emissive image and no
    ///     bake, as today (catches the layer exported both baked and as self-illumination).
    /// </summary>
    [Fact]
    public void UnhintedHairShape_TakesTheHairProfileAndNoEmission()
    {
        const string diffuse = @"textures\x.dds";
        const string layer = @"textures\y.dds";
        using var resolver = Resolver(diffuse, layer);

        var hair = Unhinted(FalloutHairTestData.EyebrowShaderFlags, diffuse, layer);
        Assert.NotNull(hair.FalloutHair);
        var hairPrepared = Prepare(hair, resolver);
        Assert.InRange(hairPrepared.RoughnessFactor, 0.95f, 1f);
        Assert.InRange(NpcGlbMaterialTuning.Derive(hair, null).SpecularFactor, 0f, 0.08f);
        Assert.Null(hairPrepared.EmissiveImage);
        Assert.Equal(new byte[] { 200, 40, 60, 255, 100, 120, 140, 255 }, Pixels(hairPrepared.BaseColorImage!.Png));
        var hairScene = Scene(hair);
        Assert.Null(Assert.Single(Adapt(hairScene, resolver).Materials).EmissiveTexture);
        Assert.Null(Assert.Single(Native(hairScene, resolver).LogicalMaterials).FindChannel("Emissive")?.Texture);

        var plain = Unhinted(FalloutHairTestData.NonHairShaderFlags, diffuse, layer);
        Assert.Null(plain.FalloutHair);
        var plainPrepared = Prepare(plain, resolver);
        Assert.True(plainPrepared.RoughnessFactor < 0.95f);
        // The slot-2 map's opaque texel; its transparent texel's color is not compared through PNG.
        Assert.Equal(LayerPixels[..4], Pixels(plainPrepared.EmissiveImage!.Png)[..4]);
        Assert.Equal(BasePixels, Pixels(plainPrepared.BaseColorImage!.Png));
        Assert.Null(plainPrepared.Key.FalloutHairLayerPath);
    }

    /// <summary>TES4 hair never resolves FalloutHair, so its export takes only today's tint bake and key.</summary>
    [Fact]
    public void OblivionHair_KeepsTodaysTintBake()
    {
        using var resolver = Resolver(OblivionHairLayerTestData.Diffuse, OblivionHairLayerTestData.Layer);
        var hair = OblivionHairLayerTestData.Create();
        hair.TintColor = (0.25f, 0.5f, 0.75f);
        Assert.Null(hair.FalloutHair);

        var prepared = Prepare(hair, resolver);

        Assert.Null(prepared.Key.FalloutHairLayerPath);
        Assert.Equal(new byte[] { 50, 120, 140, 255, 50, 120, 140, 255 }, Pixels(prepared.BaseColorImage!.Png));
    }

    /// <summary>
    ///     HAIRLINE: a blended hair-program shape (retail hair alpha 0x12ED: blend 6/7, GREATER 0) over a mostly binary
    ///     base left alpha to coverage for the engine's blend in the viewer. Both writers carry what they carried
    ///     for coverage: the prepared material, the scene model the .blend writer reads and the GLB writer's material are
    ///     BLEND and single sided, with no MASK cutoff.
    /// </summary>
    [Fact]
    public void BlendedHair_KeepsBlendInBothWriters()
    {
        using var resolver = Resolver(FalloutHairTestData.Diffuse, FalloutHairTestData.Layer);
        var hair = FalloutHairTestData.Eyebrow();
        hair.HasAlphaBlend = true;
        hair.HasAlphaTest = true;
        hair.AlphaTestThreshold = 0;
        hair.AlphaTestFunction = 4;
        hair.SrcBlendMode = 6;
        hair.DstBlendMode = 7;
        Assert.NotNull(hair.FalloutHair);

        var packed = NpcGlbAlphaTexturePacker.Prepare(hair,
            Assert.IsType<DecodedTexture>(resolver.GetTexture(FalloutHairTestData.Diffuse)));
        Assert.Equal(NifAlphaRenderMode.Blend, packed.RenderMode);
        Assert.Equal(SceneAlphaMode.Blend, Prepare(hair, resolver).AlphaMode);

        var scene = Scene(hair);
        Assert.Equal(SceneAlphaMode.Blend, Assert.Single(Adapt(scene, resolver).Materials).AlphaMode);
        var native = Assert.Single(Native(scene, resolver).LogicalMaterials);
        Assert.Equal(AlphaMode.BLEND, native.Alpha);
        Assert.False(native.DoubleSided);
    }

    private static RenderableSubmesh TintedEyebrow(string layer = FalloutHairTestData.Layer)
    {
        var eyebrow = FalloutHairTestData.Eyebrow(layer: layer);
        eyebrow.TintColor = (0.25f, 0.5f, 0.75f);
        return eyebrow;
    }

    private static RenderableSubmesh Unhinted(uint shaderFlags, string diffuse, string layer)
    {
        var metadata = new NifShaderTextureMetadata
        {
            PropertyType = "BSShaderPPLightingProperty",
            ShaderType = 1u,
            ShaderFlags = shaderFlags,
            ShaderFlags2 = FalloutHairTestData.EyebrowShaderFlags2,
            TextureSlots = [diffuse, null, layer]
        };
        return new RenderableSubmesh
        {
            ShapeName = "Plane01",
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            DiffuseTexturePath = diffuse,
            ShaderMetadata = metadata,
            FalloutHair = FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(), metadata)
        };
    }

    private static void AssertVertexColors(RenderableSubmesh part, NifTextureResolver resolver, Vector4 expected)
    {
        var scene = Scene(part);
        var document = Adapt(scene, resolver);
        Assert.All(document.Meshes[0].Primitives[0].Vertices, vertex => VectorAssert.Equal(expected, vertex.Color));
        var primitive = Assert.Single(Assert.Single(Native(scene, resolver).LogicalMeshes).Primitives);
        var accessor = primitive.GetVertexAccessor("COLOR_0");
        Assert.NotNull(accessor);
        var encoded = accessor.AsVector4Array();
        Assert.Equal(3, encoded.Count);
        Assert.All(encoded, color => VectorAssert.Equal(expected, color));
    }

    /// <summary>
    ///     Serves <see cref="BasePixels" /> for the first path and <see cref="LayerPixels" /> for every other listed path
    ///     (2 x 1 each, so the bake's resample reads each layer texel exactly); any other path, the normal map included,
    ///     is missing.
    /// </summary>
    private static NifTextureResolver Resolver(string basePath, params string[] layerPaths)
    {
        var baseKey = NifTexturePathUtility.Normalize(basePath);
        var layerKeys = layerPaths.Select(NifTexturePathUtility.Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new NifTextureResolver(path =>
            string.Equals(path, baseKey, StringComparison.OrdinalIgnoreCase) ? Texture(BasePixels) :
            layerKeys.Contains(path) ? Texture(LayerPixels) : null);
    }

    private static NifPreparedMaterial Prepare(RenderableSubmesh part, NifTextureResolver resolver) =>
        NifMaterialPreparation.Prepare(part, resolver, [], default);

    private static GlbScene Scene(RenderableSubmesh part)
    {
        var scene = new GlbScene();
        var node = scene.AddNode(part.ShapeName!, GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, part.ShapeName!);
        scene.MeshParts.Add(new GlbMeshPart { Name = part.ShapeName!, Submesh = part, NodeIndex = node });
        return scene;
    }

    private static ModelDocument Adapt(GlbScene scene, NifTextureResolver resolver)
    {
        Assert.True(NifNeutralSceneAdapter.TryAdapt(scene, resolver, "fixture", out var document,
            out var reason, TestContext.Current.CancellationToken), reason);
        return document!;
    }

    private static ModelRoot Native(GlbScene scene, NifTextureResolver resolver) =>
        ModelRoot.ParseGLB(GlbWriter.WriteToBytes(scene, resolver));

    private static DecodedTexture Texture(byte[] pixels) =>
        DecodedTexture.FromBaseLevel(pixels.ToArray(), pixels.Length / 4, 1, false);

    private static byte[] Pixels(byte[] png)
    {
        using var decoded = new MagickImage(png);
        using var pixelView = decoded.GetPixels();
        return Assert.IsType<byte[]>(pixelView.ToByteArray(PixelMapping.RGBA));
    }

    private static MaterialChannel Channel(Material material, string name) => material.FindChannel(name)!.Value;
}
