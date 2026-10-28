using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     FIRE-1 part A: the TES4 lighting-mode-0 routes (design D-1 and D-2, verified against Oblivion.exe's
///     NiVertexColorProperty::LoadBinary 0x00706690 and render-state apply 0x00776880). Every case pairs the
///     engine's reading with the near miss a different reading would produce.
/// </summary>
public sealed class NifLegacyEmissiveLightingPolicyTests
{
    private const uint Oblivion20004 = 0x14000004;

    // Source bits 1 or 3 turn D3DRS_LIGHTING off (the vertex color shows); 0 or 2 keep lighting on with no lights
    // and zero ambient (the material emissive shows). The dispatch at 0x007768D6..0x007768E9 splits on bit 0.
    [Theory]
    [InlineData(0u, NifLegacyEmissiveSource.MaterialEmissive)]
    [InlineData(1u, NifLegacyEmissiveSource.VertexColors)]
    [InlineData(2u, NifLegacyEmissiveSource.MaterialEmissive)]
    [InlineData(3u, NifLegacyEmissiveSource.VertexColors)]
    internal void Resolve_Tes4LightingModeZero_SplitsOnSourceBitZero(uint vertexMode,
        NifLegacyEmissiveSource expected)
    {
        Assert.Equal(expected, NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, Property(vertexMode, 0)));
    }

    // Near miss: lighting mode 1 keeps the lit route for every source (19,448 retail shapes store vm 2 / lm 1).
    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    public void Resolve_LightingModeOne_KeepsTodaysRoute(uint vertexMode)
    {
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, Property(vertexMode, 1)));
    }

    [Fact]
    public void Resolve_OutsideTheTes4Era_KeepsTodaysRoutes()
    {
        var lightingModeZero = Property(0, 0);

        // Fallout 3 / New Vegas / Skyrim streams and Morrowind's NetImmerse stream never take the TES4 route.
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.Gamebryo202007, null, lightingModeZero));
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.NetImmerse4002, null, lightingModeZero));
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.NetImmerse4220, null, lightingModeZero));
        // The TES4 bounds themselves are inside: 10.0.1.0 and 20.0.0.5.
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.Gamebryo10010, null, lightingModeZero));
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.Gamebryo20005, null, lightingModeZero));
    }

    [Fact]
    public void Resolve_ShaderPropertyOrNoVertexColorProperty_KeepsTodaysRoutes()
    {
        var metadata = new NifShaderTextureMetadata { PropertyType = "BSShaderPPLightingProperty" };

        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, metadata, Property(0, 0)));
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, null));
    }

    // LoadBinary ORs the u32 fields unmasked (0x0070670C..0x0070675B, verdict C-2): lighting mode bit 1 spills into
    // source bit 4. No retail value is out of range; the near miss is a reader that masks each field first.
    [Fact]
    public void Resolve_OutOfRangeFields_SpillAsLoadBinaryComposesThem()
    {
        // lm 2: bit 3 clear (lighting mode 0) and bit 4 set, so source 1: the vertex-color route.
        Assert.Equal(NifLegacyEmissiveSource.VertexColors,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, Property(0, 2)));
        // lm 3: bit 3 set, so lit.
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, Property(0, 3)));
        // vm 4 and 5: only bits 0-1 reach bits 4-5.
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, Property(4, 0)));
        Assert.Equal(NifLegacyEmissiveSource.VertexColors,
            NifLegacyEmissiveLightingPolicy.Resolve(Oblivion20004, null, Property(5, 0)));
    }

    [Fact]
    public void GlowColor_VertexColorRoute_IsWhiteWhateverTheMaterialSays()
    {
        // Near miss: the FNV route would take the animated (0.5, 0.5, 0) tint.
        Assert.Equal(Vector3.One, NifLegacyEmissiveLightingPolicy.GlowColor(
            NifLegacyEmissiveSource.VertexColors, (0.5f, 0.5f, 0f), (0.2f, 0.3f, 0.4f)));
    }

    [Fact]
    public void GlowColor_MaterialRoute_KeepsBlackAndPrefersTheAnimatedEmissive()
    {
        // Near miss: the FNV route turns an authored black emissive white.
        Assert.Equal(Vector3.Zero, NifLegacyEmissiveLightingPolicy.GlowColor(
            NifLegacyEmissiveSource.MaterialEmissive, null, (0f, 0f, 0f)));
        Assert.Equal(new Vector3(0.5f, 0.25f, 0f), NifLegacyEmissiveLightingPolicy.GlowColor(
            NifLegacyEmissiveSource.MaterialEmissive, (0.5f, 0.25f, 0f), (1f, 1f, 1f)));
        Assert.Equal(new Vector3(0.2f, 0.3f, 0.4f), NifLegacyEmissiveLightingPolicy.GlowColor(
            NifLegacyEmissiveSource.MaterialEmissive, null, (0.2f, 0.3f, 0.4f)));
        Assert.Equal(Vector3.One, NifLegacyEmissiveLightingPolicy.GlowColor(
            NifLegacyEmissiveSource.MaterialEmissive, null, null));
    }

    [Fact]
    public void GlowColor_None_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NifLegacyEmissiveLightingPolicy.GlowColor(NifLegacyEmissiveSource.None, null, (1f, 1f, 1f)));
    }

    [Fact]
    public void VertexChannels_AreDroppedOnlyOnTheMaterialRoute()
    {
        Assert.False(NifLegacyEmissiveLightingPolicy.UsesVertexColorRgb(NifLegacyEmissiveSource.MaterialEmissive));
        Assert.False(NifLegacyEmissiveLightingPolicy.UsesVertexAlpha(NifLegacyEmissiveSource.MaterialEmissive));
        Assert.True(NifLegacyEmissiveLightingPolicy.UsesVertexColorRgb(NifLegacyEmissiveSource.VertexColors));
        Assert.True(NifLegacyEmissiveLightingPolicy.UsesVertexAlpha(NifLegacyEmissiveSource.VertexColors));
        Assert.True(NifLegacyEmissiveLightingPolicy.UsesVertexColorRgb(NifLegacyEmissiveSource.None));
        Assert.True(NifLegacyEmissiveLightingPolicy.UsesVertexAlpha(NifLegacyEmissiveSource.None));
    }

    [Fact]
    public void ResolveGlow_NeedsAnEmissiveSubmeshOnALegacyRoute()
    {
        var legacy = Submesh(true, NifLegacyEmissiveSource.MaterialEmissive, null, (0f, 0f, 0f));
        var shaderEmissive = Submesh(true, NifLegacyEmissiveSource.None, null, (0f, 0f, 0f));
        var notEmissive = Submesh(false, NifLegacyEmissiveSource.MaterialEmissive, null, (0f, 0f, 0f));

        Assert.Equal((Vector3?)Vector3.Zero, NifLegacyEmissiveLightingPolicy.ResolveGlow(legacy));
        Assert.Null(NifLegacyEmissiveLightingPolicy.ResolveGlow(shaderEmissive));
        Assert.Null(NifLegacyEmissiveLightingPolicy.ResolveGlow(notEmissive));
    }

    // Design review FB-R6: the CPU and GPU sprites take the world view's glow, so a black legacy emissive adds
    // nothing there either; every other shape keeps its tint and the CPU path's additive animated emissive.
    [Fact]
    public void SpriteTint_LegacyRouteMultipliesTheGlowAndDropsTheAdditiveTerm()
    {
        // A controller-driven black glow (the animated value wins over the stored white, as in the world view).
        var blackLegacy = Submesh(true, NifLegacyEmissiveSource.MaterialEmissive, (0f, 0f, 0f), (1f, 1f, 1f));
        blackLegacy.EffectTint = (0.5f, 1f, 1f);
        var vertexRoute = Submesh(true, NifLegacyEmissiveSource.VertexColors, (0.5f, 0.5f, 0f), (1f, 1f, 1f));
        vertexRoute.EffectTint = (0.5f, 1f, 1f);
        var shaderEmissive = Submesh(true, NifLegacyEmissiveSource.None, (0.5f, 0.5f, 0f), (1f, 1f, 1f));
        shaderEmissive.EffectTint = (0.5f, 1f, 1f);

        Assert.Equal((0f, 0f, 0f), NifLegacyEmissiveLightingPolicy.ResolveSpriteTint(blackLegacy));
        Assert.Equal((0f, 0f, 0f), NifLegacyEmissiveLightingPolicy.ResolveSpriteAdditiveEmissive(blackLegacy));
        Assert.Equal((0.5f, 1f, 1f), NifLegacyEmissiveLightingPolicy.ResolveSpriteTint(vertexRoute));
        Assert.Equal((0f, 0f, 0f), NifLegacyEmissiveLightingPolicy.ResolveSpriteAdditiveEmissive(vertexRoute));
        // Near miss, unchanged: the shader-property route keeps its tint and adds the animated emissive.
        Assert.Equal((0.5f, 1f, 1f), NifLegacyEmissiveLightingPolicy.ResolveSpriteTint(shaderEmissive));
        Assert.Equal((0.5f, 0.5f, 0f), NifLegacyEmissiveLightingPolicy.ResolveSpriteAdditiveEmissive(shaderEmissive));
    }

    private static NifRenderPropertyReader.VertexColorPropertyInfo Property(uint vertexMode, uint lightingMode)
    {
        return new NifRenderPropertyReader.VertexColorPropertyInfo(3, 0, vertexMode, lightingMode);
    }

    private static RenderableSubmesh Submesh(
        bool isEmissive,
        NifLegacyEmissiveSource source,
        (float R, float G, float B)? animated,
        (float R, float G, float B)? stored)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f],
            Triangles = [],
            IsEmissive = isEmissive,
            LegacyEmissiveSource = source,
            AnimatedEmissiveColor = animated,
            EmissiveColor = stored
        };
    }
}
