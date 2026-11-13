using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Pins the Windows-only upload wiring. Pure policy and cache-key behavior are exercised by
///     platform-neutral tests; constructing the live cache would require a D3D12 device.
/// </summary>
public sealed class StarfieldMaterialNormalBindingSourceContractTests
{
    [Fact]
    public void ReferenceUploadBindsDerivedNormalAndEnablesBothBumpFlags()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceMeshCache12.cs");

        Assert.Contains("StarfieldMaterialNormalPolicy.Resolve(", source, StringComparison.Ordinal);
        Assert.Contains("resources.AcquireTexture(() => ResolveTexture(normalBinding.TexturePath!, isNormalMap: true))", source,
            StringComparison.Ordinal);
        var resolveTexture = SourceContract.Extract(source,
            "GpuTextureCache12.Entry ResolveTexture(", "var started =");
        SourceContract.AssertOrder(resolveTexture,
            "decoded.GeneratedTextures?.TryGetValue(NifTexturePathUtility.Normalize(path), out generated);",
            "return textureCache.GetOrUpload(path, isNormalMap, generated);");
        Assert.Contains("RenderState = BuildRenderState(sub, normalBinding.HasBump)", source,
            StringComparison.Ordinal);
        Assert.Contains("HasBump = normalBinding.HasBump", source, StringComparison.Ordinal);
        Assert.Contains("StarfieldMaterialPath = starfieldMaterialPath", source,
            StringComparison.Ordinal);
        Assert.Contains("HasDerivedStarfieldNormal = normalBinding.IsDerived", source,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CachedSubmeshAndRendererCarryExactStarfieldMaterialFacts()
    {
        var cachedSubmesh = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "CachedSubmesh12.cs");
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceRenderer12.cs");

        Assert.Contains("public required string? StarfieldMaterialPath { get; init; }", cachedSubmesh,
            StringComparison.Ordinal);
        Assert.Contains("public required bool HasDerivedStarfieldNormal { get; init; }", cachedSubmesh,
            StringComparison.Ordinal);
        Assert.Contains("Game: _renderCache?.Game ?? Core.Games.BethesdaGame.Unknown", renderer,
            StringComparison.Ordinal);
        Assert.Contains("StarfieldMaterialPath: sub.StarfieldMaterialPath", renderer,
            StringComparison.Ordinal);
        Assert.Contains("HasDerivedStarfieldNormal: sub.HasDerivedStarfieldNormal", renderer,
            StringComparison.Ordinal);
        Assert.Contains("SpecularExponent: sub.EffectiveSpecular.W", renderer, StringComparison.Ordinal);
        Assert.Contains("TryResolveStarfieldDiffuseLitVariant(variant", renderer,
            StringComparison.Ordinal);
        Assert.Contains("_pipelines.TryGetStarfieldDiffuseLitPso(alphaGreater, doubleSided", renderer,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            renderer,
            "_pipelines.TryGetStarfieldDiffuseLitPso(alphaGreater, doubleSided",
            "usesModernStandardShader = true;",
            "return starfieldPso!;");
        Assert.Contains(
            "ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque => (false, false)",
            renderer,
            StringComparison.Ordinal);
        Assert.Contains(
            "ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedOpaque => (false, true)",
            renderer,
            StringComparison.Ordinal);
        Assert.Contains(
            "ModernStandardOpaqueShaderVariant.StarfieldSingleSidedGreaterCutout => (true, false)",
            renderer,
            StringComparison.Ordinal);
        Assert.Contains(
            "ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedGreaterCutout => (true, true)",
            renderer,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     SF-FAMILY-GATE test 5: the viewer's family facts (Windows-only, so pinned as text) take the three facts the
    ///     joined route test (StarfieldMaterialNormalRouteTests) mirrors from the cached submesh, inside the one facts
    ///     block. Near miss: a viewer that built HasBump or HasDerivedStarfieldNormal from anything but the cached
    ///     policy result would make that test's mirror describe a different decision.
    /// </summary>
    [Fact]
    public void ViewerFamilyFactsTakeTheCachedNormalBinding()
    {
        var viewer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerStaticRenderer12.cs");

        var facts = SourceContract.Extract(viewer,
            "var facts = new ModernStandardOpaqueShaderFacts(",
            "var variant = ModernStandardOpaqueShaderPolicy.Resolve(in facts);");
        SourceContract.AssertOrder(
            facts,
            "StarfieldMaterialPath: submesh.StarfieldMaterialPath,",
            "HasDerivedStarfieldNormal: submesh.HasDerivedStarfieldNormal,",
            "HasBump: submesh.HasBump,");
    }

    [Fact]
    public void NullEnvironmentMapIsTerminalForStaticPacketEligibility()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceRenderer12.cs");

        Assert.Contains("var environmentTerminal = sub.EnvMap is null ||", renderer,
            StringComparison.Ordinal);
    }

    [Fact]
    public void SpecializedOpaqueTelemetryReflectsEitherMaterialFamily()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceRenderer12.cs");

        Assert.Contains(
            "BethesdaGame.Fallout4 or BethesdaGame.Fallout76 =>\n" +
            "                _pipelines.ModernStandardOpaqueAvailable,\n" +
            "            BethesdaGame.Starfield => _pipelines.StarfieldDiffuseLitOpaqueAvailable",
            renderer,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ResolverSelectsNormalSlotWithoutAliasingDiffuseCacheIdentity()
    {
        var cache = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Gpu", "D3D12",
            "GpuTextureCache12.cs");
        var resolver = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Gpu", "D3D12",
            "NifGpuTextureResolver.cs");

        Assert.Contains("NormalizeCacheKey(path, isNormalMap)", cache, StringComparison.Ordinal);
        Assert.Contains("BuildStarfieldNormalMapRequest(normalizedPath)", cache, StringComparison.Ordinal);
        Assert.Contains("!_resolver.IsUnauthoredStarfieldNormalMap(BethesdaMultitool.Core.Assets.AssetCacheIdentity.PathOf(cacheKey))", cache,
            StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "MaterialTexturePathResolver.ResolveStarfieldSlot(path, _sources, starfieldNormalMap)", resolver);
        // The key is now built in BuildPersistentCacheKey with two arms — a paired Xbox normal
        // gets a revision suffix, everything else keeps the bare identity|path form. Both arms
        // still start from _sourceSetIdentity, which is the property under test: the cache key is
        // scoped to the source set so a normal never aliases a diffuse from a different set.
        Assert.Contains("string.Concat(_sourceSetIdentity, \"|\", cachePath)", resolver,
            StringComparison.Ordinal);
    }
}
