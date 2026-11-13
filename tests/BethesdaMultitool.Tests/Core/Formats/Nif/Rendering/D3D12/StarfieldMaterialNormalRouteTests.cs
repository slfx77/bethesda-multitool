using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     SF-FAMILY-GATE test 4: one Starfield <c>.mat</c> submesh taken through the asset route (the real
///     <c>NifBrowserService.AddStarfieldNormalMapRequests</c> producer, then the real decoder with the two arguments
///     the viewer passes) and through the world route (the real decoder with no normal path), then through the real
///     <c>StarfieldMaterialNormalPolicy</c> and the real <c>ModernStandardOpaqueShaderPolicy</c>. Only the
///     Windows-only fact builder is mirrored (<c>Facts</c>). Default suite: no GPU, no retail data.
/// </summary>
public sealed class StarfieldMaterialNormalRouteTests
{
    private const string MaterialPath = @"materials\test\thing.mat";

    // Written independently of the code under test: Normalize leaves this already-rooted lower-case path as it is, and
    // the request appends the reserved slot-1 suffix.
    private const string Request = @"materials\test\thing.mat|sfmat-normal";

    private const string AuthoredNormal = @"textures\test\authored_n.dds";

    /// <summary>
    ///     Case a. Near miss: today's policy calls the asset route's own request authored, (request, true, false), so
    ///     HasBump != HasDerivedStarfieldNormal fails the Starfield gate and the variant is None.
    /// </summary>
    [Fact]
    public void AssetRouteWithTangentsSelectsTheStarfieldProgram()
    {
        var submesh = Submesh(withTangents: true);
        var decoded = DecodeAssetRoute(submesh);
        Assert.Equal(Request, decoded.NormalMapTexturePath);
        Assert.True(decoded.HasBump);

        var binding = ResolveNormal(decoded);

        Assert.Equal(Request, binding.TexturePath);
        Assert.True(binding.HasBump);
        Assert.True(binding.IsDerived);
        Assert.Equal(ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque,
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(decoded, binding)));
        Assert.Equal(4, (int)ModernStandardOpaqueShaderPolicy.Resolve(Facts(decoded, binding)));
    }

    /// <summary>
    ///     Case b, the world route: the decoder gets no normal path, the policy derives the request. Passes today and
    ///     after; it is the reference the asset route must match. Near miss: a fix that broke the derive branch (for
    ///     example by requiring a non-empty normal path) fails here.
    /// </summary>
    [Fact]
    public void WorldRouteWithTangentsSelectsTheStarfieldProgram()
    {
        var submesh = Submesh(withTangents: true);
        var decoded = DecodeWorldRoute(submesh);
        Assert.Null(decoded.NormalMapTexturePath);
        Assert.False(decoded.HasBump);

        var binding = ResolveNormal(decoded);

        Assert.Equal(Request, binding.TexturePath);
        Assert.True(binding.HasBump);
        Assert.True(binding.IsDerived);
        Assert.Equal(ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque,
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(decoded, binding)));
    }

    /// <summary>
    ///     Case c: both routes give the same normal binding (record equality) and the same variant. Near miss: today's
    ///     policy gives the asset route (request, true, false) against the world route's (request, true, true).
    /// </summary>
    [Fact]
    public void BothRoutesWithTangentsAgree()
    {
        var asset = DecodeAssetRoute(Submesh(withTangents: true));
        var world = DecodeWorldRoute(Submesh(withTangents: true));

        var assetBinding = ResolveNormal(asset);
        var worldBinding = ResolveNormal(world);

        Assert.Equal(worldBinding, assetBinding);
        Assert.Equal(
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(world, worldBinding)),
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(asset, assetBinding)));
    }

    /// <summary>
    ///     Case d, the tangentless control: the producer still writes the request (it does not look at tangents), the
    ///     decoder drops it for want of tangents, and both routes resolve to no normal and no bump, which the Starfield
    ///     gate admits today and after. Near miss: a fix that changed tangentless meshes (for example by forcing bump on
    ///     for a .mat) breaks the agreement or the variant.
    /// </summary>
    [Fact]
    public void BothRoutesWithoutTangentsKeepNoNormalAndAgree()
    {
        var assetSubmesh = Submesh(withTangents: false);
        var asset = DecodeAssetRoute(assetSubmesh);
        var world = DecodeWorldRoute(Submesh(withTangents: false));
        Assert.Null(asset.NormalMapTexturePath);
        Assert.False(asset.HasBump);
        Assert.Null(world.NormalMapTexturePath);
        Assert.False(world.HasBump);

        var assetBinding = ResolveNormal(asset);
        var worldBinding = ResolveNormal(world);

        Assert.Null(assetBinding.TexturePath);
        Assert.False(assetBinding.HasBump);
        Assert.False(assetBinding.IsDerived);
        Assert.Equal(worldBinding, assetBinding);
        Assert.Equal(ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque,
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(asset, assetBinding)));
        Assert.Equal(ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque,
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(world, worldBinding)));
    }

    /// <summary>
    ///     Case e, an authored NIF normal on a .mat shape: the producer leaves it, the decoder keeps it with bump, the
    ///     policy keeps it authored, and the Starfield gate refuses it (only the .mat slot-1 route was audited for that
    ///     program). Near miss: relaxing the gate's HasBump == HasDerivedStarfieldNormal test (design 3b alternative 3),
    ///     or a policy that derives every normal of a .mat shape, gives variant 4 here.
    /// </summary>
    [Fact]
    public void AuthoredNormalOnAMaterialStaysOffTheStarfieldProgram()
    {
        var submesh = Submesh(withTangents: true);
        submesh.NormalMapTexturePath = AuthoredNormal;
        var decoded = DecodeAssetRoute(submesh);
        Assert.Equal(AuthoredNormal, submesh.NormalMapTexturePath);
        Assert.Equal(AuthoredNormal, decoded.NormalMapTexturePath);
        Assert.True(decoded.HasBump);

        var binding = ResolveNormal(decoded);

        Assert.Equal(AuthoredNormal, binding.TexturePath);
        Assert.True(binding.HasBump);
        Assert.False(binding.IsDerived);
        Assert.Equal(ModernStandardOpaqueShaderVariant.None,
            ModernStandardOpaqueShaderPolicy.Resolve(Facts(decoded, binding)));
    }

    /// <summary>
    ///     Case f: the producer tags only a .mat diffuse. Near miss: a producer that tagged every submesh would give this
    ///     texture diffuse a normal request.
    /// </summary>
    [Fact]
    public void ProducerLeavesATextureDiffuseWithoutANormal()
    {
        var submesh = Submesh(withTangents: true, diffusePath: @"textures\test\thing_d.dds");
        var model = new NifRenderableModel();
        model.Submeshes.Add(submesh);

        NifBrowserService.AddStarfieldNormalMapRequests(model);

        Assert.Null(submesh.NormalMapTexturePath);
    }

    /// <summary>A fresh triangle with +Z normals and a plain UV set; tangents (1,0,0) and bitangents (0,1,0) on request.</summary>
    private static RenderableSubmesh Submesh(bool withTangents, string diffusePath = MaterialPath)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            DiffuseTexturePath = diffusePath,
            Tangents = withTangents ? new[] { 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f } : null,
            Bitangents = withTangents ? new[] { 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f } : null
        };
    }

    /// <summary>
    ///     The asset route: NifBrowserService adds the request after extraction, and BethesdaViewerSceneDecoder12 passes
    ///     the submesh's own diffuse and normal paths (its IncludeParticleRuntime and Flipbook reach no gate fact).
    /// </summary>
    private static DecodedSubmesh12 DecodeAssetRoute(RenderableSubmesh submesh)
    {
        var model = new NifRenderableModel();
        model.Submeshes.Add(submesh);
        var authoredBefore = submesh.NormalMapTexturePath;

        NifBrowserService.AddStarfieldNormalMapRequests(model);

        Assert.Equal(authoredBefore ?? Request, submesh.NormalMapTexturePath);
        var decoded = ReferenceSubmeshDecoder12.Decode(
            submesh,
            new ReferenceSubmeshDecodeOptions12(submesh.DiffuseTexturePath, submesh.NormalMapTexturePath));
        AssertPlainFixture(decoded);
        return decoded;
    }

    /// <summary>
    ///     The world route: ReferenceMeshDecoder12 passes the extractor's normal path, null for a .mat shape, with no
    ///     MODS override. The world route also passes the parsed NIF (for the FO3/FNV basic-shader identity), which a
    ///     synthetic submesh has none of; HasClassicBasicShader is asserted false either way.
    /// </summary>
    private static DecodedSubmesh12 DecodeWorldRoute(RenderableSubmesh submesh)
    {
        var decoded = ReferenceSubmeshDecoder12.Decode(
            submesh,
            new ReferenceSubmeshDecodeOptions12(submesh.DiffuseTexturePath, null));
        AssertPlainFixture(decoded);
        return decoded;
    }

    private static StarfieldMaterialNormalPolicy.Resolution ResolveNormal(DecodedSubmesh12 decoded) =>
        StarfieldMaterialNormalPolicy.Resolve(
            decoded.DiffuseTexturePath,
            decoded.NormalMapTexturePath,
            decoded.HasBump,
            decoded.Vertices);

    /// <summary>
    ///     The decoded values every gate fact reads for this fixture, each named, so a decoder default that differs fails
    ///     here naming the fact instead of turning the variant to None without a reason. The last group are the decoded
    ///     inputs of facts the helper keeps fixed (SpecularExponent, IsParticle, TextureFeatureMask bits 15 and 17).
    /// </summary>
    private static void AssertPlainFixture(DecodedSubmesh12 d)
    {
        Assert.Equal(MaterialPath, d.DiffuseTexturePath);
        Assert.False(d.AlphaBlend, "AlphaBlend");
        Assert.False(d.IsDecal, "IsDecal");
        Assert.False(d.IsEmissive, "IsEmissive");
        Assert.False(d.IsLighting30, "IsLighting30");
        Assert.False(d.HasEffectFalloff, "HasEffectFalloff");
        Assert.False(d.IsBillboard, "IsBillboard");
        Assert.False(d.IsLeafBillboard, "IsLeafBillboard");
        Assert.False(d.IsTallGrass, "IsTallGrass");
        Assert.True(d.SpeedTreeLod is null, "HasRuntimeSpeedTreeLod");
        Assert.True(d.ClassicBasicShaderMode == FnvClassicBasicShaderMode.None, "HasClassicBasicShader");
        Assert.True(d.SpecularMapTexturePath is null, "SpecularMapTexturePath");
        Assert.True(d.EnvironmentMapTexturePath is null, "EnvironmentMapTexturePath");
        Assert.True(d.GradientMapTexturePath is null, "GradientMapTexturePath");
        Assert.True(d.Lighting30GlowMapTexturePath is null, "Lighting30GlowMapTexturePath");
        Assert.True(d.ClassicEnvironmentMapTexturePath is null, "ClassicEnvironmentMapTexturePath");
        Assert.False(d.ClassicEnvironmentMapUsesWindowReflection, "ClassicEnvironmentMapUsesWindowReflection");
        Assert.False(d.ClassicEnvironmentMapIsSphereMap, "ClassicEnvironmentMapIsSphereMap");
        Assert.True(d.ClassicParallaxHeightMapTexturePath is null, "ClassicParallaxHeightMapTexturePath");
        Assert.True(d.EnvironmentMapScale == 0f, "ModernEnvironmentMapScale");
        Assert.False(d.ClampTextureU, "ClampTextureU");
        Assert.False(d.ClampTextureV, "ClampTextureV");
        Assert.True(IsEffectTintNeutral(d), "IsEffectTintNeutral");
        Assert.False(IsAlphaTestEnabled(d), "AlphaTestEnabled");
        Assert.False(d.DoubleSided, "DoubleSided");

        Assert.False(d.SpecularEnabled, "SpecularEnabled (SpecularExponent)");
        Assert.True(d.Fallout4Lighting is null, "Fallout4Lighting (SpecularExponent)");
        Assert.False(d.UsesOblivionOrdinarySpecularPolicy, "UsesOblivionOrdinarySpecularPolicy (SpecularExponent)");
        Assert.False(d.IsParticleCloud, "IsParticleCloud (IsParticle)");
        Assert.True(d.ParticleRuntime is null, "ParticleRuntime (IsParticle)");
        Assert.False(d.StarfieldMaterialAlpha.IsLayer0OpacityCutout, "IsLayer0OpacityCutout (TextureFeatureMask bit 15)");
        Assert.False(d.IsTreeAnimation, "IsTreeAnimation (TextureFeatureMask bit 17)");
    }

    /// <summary>
    ///     Mirrors the facts block of BethesdaViewerStaticRenderer12.ResolveOpaqueSpecialization
    ///     (<c>var facts = new ModernStandardOpaqueShaderFacts(</c>) with each cached fact taken back to the
    ///     ReferenceMeshCache12 line that produces it from the decoded submesh. Both files are <c>#if WINDOWS_GUI</c>,
    ///     so this test cannot run them; StarfieldMaterialNormalBindingSourceContractTests pins the three viewer lines
    ///     the decision rests on.
    ///     Seven facts stay fixed constants. Game Starfield, HeatmapEnabled false and IsScatteredGrass false are the
    ///     constants (or the scene's game) the viewer passes. The other four come from Windows-only cache or renderer
    ///     code: HasSoftParticle (NifSoftParticlePolicy over the model path, in the cache), IsParticle (particle centers
    ///     and live particles built in the cache), TextureFeatureMask (CachedSubmesh12.TextureState.Z) and
    ///     SpecularExponent (CachedSubmesh12.EffectiveSpecular.W, from BuildSpecular and OblivionOrdinarySpecularPolicy).
    ///     Those four are the part of the open "second failing gate" question this test cannot see; their decoded
    ///     inputs are asserted in <c>AssertPlainFixture</c>.
    /// </summary>
    private static ModernStandardOpaqueShaderFacts Facts(
        DecodedSubmesh12 d,
        StarfieldMaterialNormalPolicy.Resolution binding)
    {
        return new ModernStandardOpaqueShaderFacts(
            // Viewer: "Game: game," (the scene's game).
            Game: BethesdaGame.Starfield,
            // Viewer: "HeatmapEnabled: false,".
            HeatmapEnabled: false,
            // Viewer: "IsScatteredGrass: false,".
            IsScatteredGrass: false,
            // Cache: "AlphaBlend = sub.AlphaBlend,".
            AlphaBlend: d.AlphaBlend,
            // Cache: "IsDecal = sub.IsDecal,".
            IsDecal: d.IsDecal,
            // Cache: "IsEmissive = sub.IsEmissive,".
            IsEmissive: d.IsEmissive,
            // Cache: "IsLighting30 = sub.IsLighting30,".
            IsLighting30: d.IsLighting30,
            // Viewer: "submesh.Lighting30GlowMap is not null"; cache: "var lighting30GlowMap = sub.IsLighting30 &&
            // gradientMap is null && !string.IsNullOrEmpty(sub.Lighting30GlowMapTexturePath)".
            HasLighting30GlowMap: d.IsLighting30 &&
                                  string.IsNullOrEmpty(d.GradientMapTexturePath) &&
                                  !string.IsNullOrEmpty(d.Lighting30GlowMapTexturePath),
            // Cache: "HasEffectFalloff = sub.HasEffectFalloff,".
            HasEffectFalloff: d.HasEffectFalloff,
            // Viewer: "submesh.EffectTint == Vector3.One"; cache: "EffectTint = sub.OriginalSkyrimHairTint ??
            // (!sub.EffectTintSpecified && sub.EffectTint == default ? Vector3.One : sub.EffectTint)".
            IsEffectTintNeutral: IsEffectTintNeutral(d),
            // Fixed: "HasSoftParticle: submesh.SoftParticle.Enabled" comes from NifSoftParticlePolicy in the cache.
            HasSoftParticle: false,
            // Cache: "IsBillboard = sub.IsBillboard,".
            IsBillboard: d.IsBillboard,
            // Cache: "IsLeafBillboard = sub.IsLeafBillboard,".
            IsLeafBillboard: d.IsLeafBillboard,
            // Cache: "IsTallGrass = sub.IsTallGrass,".
            IsTallGrass: d.IsTallGrass,
            // Fixed: "IsParticle: submesh.ParticleCenters is not null || submesh.LiveParticles is not null", cache-built.
            IsParticle: false,
            // Cache: "SpeedTreeLod = sub.SpeedTreeLod,"; viewer: "submesh.SpeedTreeLod is not null".
            HasRuntimeSpeedTreeLod: d.SpeedTreeLod is not null,
            // Cache: "ClassicBasicShaderMode = sub.ClassicBasicShaderMode,".
            HasClassicBasicShader: d.ClassicBasicShaderMode != FnvClassicBasicShaderMode.None,
            // Viewer: "submesh.ClassicEnvMap is not null || submesh.ClassicEnvMask is not null ||
            // submesh.ClassicEnvMapUsesWindowReflection || submesh.ClassicEnvMapIsSphereMap"; cache: "var classicEnvMap =
            // !string.IsNullOrEmpty(sub.ClassicEnvironmentMapTexturePath) && sub.ClassicEnvironmentMapScale > 0f" and
            // "var classicEnvMask = classicEnvMap is not null && ..." (the mask exists only with the map).
            HasClassicEnvironmentMap:
                (!string.IsNullOrEmpty(d.ClassicEnvironmentMapTexturePath) && d.ClassicEnvironmentMapScale > 0f) ||
                d.ClassicEnvironmentMapUsesWindowReflection ||
                d.ClassicEnvironmentMapIsSphereMap,
            // Cache: "var classicParallaxHeightMap = !string.IsNullOrEmpty(sub.ClassicParallaxHeightMapTexturePath)".
            HasClassicParallax: !string.IsNullOrEmpty(d.ClassicParallaxHeightMapTexturePath),
            // Cache: "var gradientMap = !string.IsNullOrEmpty(sub.GradientMapTexturePath)".
            HasGradientMap: !string.IsNullOrEmpty(d.GradientMapTexturePath),
            // Cache: "var starfieldMaterialPath = sub.DiffuseTexturePath is { } materialPath &&
            // MaterialTexturePathResolver.IsStarfieldMaterialPath(materialPath) ? materialPath : null;".
            StarfieldMaterialPath: d.DiffuseTexturePath is { } materialPath &&
                                   MaterialTexturePathResolver.IsStarfieldMaterialPath(materialPath)
                ? materialPath
                : null,
            // Cache: "HasDerivedStarfieldNormal = normalBinding.IsDerived,".
            HasDerivedStarfieldNormal: binding.IsDerived,
            // Fixed: "TextureFeatureMask: (uint)MathF.Round(submesh.TextureState.Z)", built in CachedSubmesh12.
            TextureFeatureMask: 0u,
            // Cache: "HasBump = normalBinding.HasBump,".
            HasBump: binding.HasBump,
            // Cache: "var specularMap = !string.IsNullOrEmpty(sub.SpecularMapTexturePath)".
            HasSpecularMap: !string.IsNullOrEmpty(d.SpecularMapTexturePath),
            // Fixed: "SpecularExponent: submesh.EffectiveSpecular.W", built in CachedSubmesh12.
            SpecularExponent: 0f,
            // Viewer: "submesh.EnvMap is not null"; cache: "var envMap = !string.IsNullOrEmpty(sub.EnvironmentMapTexturePath)
            // && sub.EnvironmentMapScale > 0f".
            ModernEnvironmentMapDeclared: !string.IsNullOrEmpty(d.EnvironmentMapTexturePath) && d.EnvironmentMapScale > 0f,
            // Cache: "EnvMapScale = sub.EnvironmentMapScale,".
            ModernEnvironmentMapScale: d.EnvironmentMapScale,
            // Viewer: "WrapTextureU: !submesh.ClampTextureU,"; cache: "ClampTextureU = sub.ClampTextureU,".
            WrapTextureU: !d.ClampTextureU,
            // Viewer: "WrapTextureV: !submesh.ClampTextureV,"; cache: "ClampTextureV = sub.ClampTextureV,".
            WrapTextureV: !d.ClampTextureV,
            // Viewer: "submesh.AlphaState.Y >= 0f"; cache: "AlphaState = BuildAlphaState(sub)".
            AlphaTestEnabled: IsAlphaTestEnabled(d),
            // Cache: "AlphaTestFunction = sub.AlphaTestFunction,".
            AlphaTestFunction: d.AlphaTestFunction,
            // Cache: "DoubleSided = sub.DoubleSided,".
            DoubleSided: d.DoubleSided);
    }

    // Cache: "EffectTint = sub.OriginalSkyrimHairTint ?? (!sub.EffectTintSpecified && sub.EffectTint == default
    // ? Vector3.One : sub.EffectTint)"; viewer: "IsEffectTintNeutral: submesh.EffectTint == Vector3.One".
    private static bool IsEffectTintNeutral(DecodedSubmesh12 d) =>
        (d.OriginalSkyrimHairTint ??
         (!d.EffectTintSpecified && d.EffectTint == default ? Vector3.One : d.EffectTint)) == Vector3.One;

    // Cache, BuildAlphaState: "var alphaTestEnabled = (sub.AlphaRenderMode != NifAlphaRenderMode.Blend ||
    // sub.DepthWritingBlend) && sub.AlphaTest;" writes AlphaState.Y = AlphaTestFunction (a byte, so >= 0) when enabled
    // and -1 otherwise, so the viewer's "AlphaState.Y >= 0f" is exactly this flag.
    private static bool IsAlphaTestEnabled(DecodedSubmesh12 d) =>
        (d.AlphaRenderMode != NifAlphaRenderMode.Blend || d.DepthWritingBlend) && d.AlphaTest;
}
