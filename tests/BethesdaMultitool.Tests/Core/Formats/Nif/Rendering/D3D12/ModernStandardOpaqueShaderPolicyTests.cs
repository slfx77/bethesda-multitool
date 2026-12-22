using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class ModernStandardOpaqueShaderPolicyTests
{
    public enum DeniedFact
    {
        Heatmap,
        ScatteredGrass,
        AlphaBlend,
        Decal,
        Emissive,
        Lighting30,
        Lighting30Glow,
        EffectFalloff,
        NonNeutralEffectTint,
        SoftParticle,
        Billboard,
        LeafBillboard,
        TallGrass,
        Particle,
        RuntimeSpeedTreeLod,
        ClassicBasicShader,
        ClassicEnvironmentMap,
        ClassicParallax,
        GradientMap
    }

    public enum DeniedStarfieldFact
    {
        WrongGame,
        WrongGameFo76Tuple,
        MissingMaterialIdentity,
        MalformedMaterialIdentity,
        DerivedNormalWithoutBump,
        BumpWithoutDerivedNormal,
        UnsupportedTextureFeatureMask,
        SpecularMap,
        NonZeroSpecularExponent,
        DeclaredModernEnvironmentMap,
        NonZeroModernEnvironmentMapScale,
        ClampTextureU,
        ClampTextureV,
        NonGreaterAlphaFunction
    }

    [Fact]
    public void None_variant_numeric_value_remains_stable()
    {
        Assert.Equal(0, (int)ModernStandardOpaqueShaderVariant.None);
    }

    [Theory]
    [InlineData(false, false, false, false, 4)]
    [InlineData(true, true, false, false, 4)]
    [InlineData(false, false, false, true, 5)]
    [InlineData(true, true, false, true, 5)]
    [InlineData(false, false, true, false, 6)]
    [InlineData(true, true, true, false, 6)]
    [InlineData(false, false, true, true, 7)]
    [InlineData(true, true, true, true, 7)]
    public void Starfield_normal_uniform_and_alpha_mode_select_four_variants(
        bool hasBump,
        bool hasDerivedStarfieldNormal,
        bool alphaTestEnabled,
        bool doubleSided,
        int expected)
    {
        var facts = StarfieldFacts() with
        {
            HasBump = hasBump,
            HasDerivedStarfieldNormal = hasDerivedStarfieldNormal,
            AlphaTestEnabled = alphaTestEnabled,
            DoubleSided = doubleSided
        };

        Assert.Equal(
            (ModernStandardOpaqueShaderVariant)expected,
            ModernStandardOpaqueShaderPolicy.Resolve(facts));
    }

    [Fact]
    public void Starfield_cutout_admits_only_the_audited_slot2_opacity_feature_bit()
    {
        var opacityCutout = StarfieldFacts() with
        {
            TextureFeatureMask = 1u << 15,
            AlphaTestEnabled = true,
            AlphaTestFunction = 4,
            DoubleSided = false
        };

        Assert.Equal(
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedGreaterCutout,
            ModernStandardOpaqueShaderPolicy.Resolve(opacityCutout));
        Assert.Equal(
            ModernStandardOpaqueShaderVariant.None,
            ModernStandardOpaqueShaderPolicy.Resolve(
                opacityCutout with { TextureFeatureMask = (1u << 15) | 1u }));
        Assert.Equal(
            ModernStandardOpaqueShaderVariant.None,
            ModernStandardOpaqueShaderPolicy.Resolve(
                opacityCutout with { AlphaTestEnabled = false }));
    }

    [Theory]
    [InlineData(DeniedStarfieldFact.WrongGame)]
    [InlineData(DeniedStarfieldFact.WrongGameFo76Tuple)]
    [InlineData(DeniedStarfieldFact.MissingMaterialIdentity)]
    [InlineData(DeniedStarfieldFact.MalformedMaterialIdentity)]
    [InlineData(DeniedStarfieldFact.DerivedNormalWithoutBump)]
    [InlineData(DeniedStarfieldFact.BumpWithoutDerivedNormal)]
    [InlineData(DeniedStarfieldFact.UnsupportedTextureFeatureMask)]
    [InlineData(DeniedStarfieldFact.SpecularMap)]
    [InlineData(DeniedStarfieldFact.NonZeroSpecularExponent)]
    [InlineData(DeniedStarfieldFact.DeclaredModernEnvironmentMap)]
    [InlineData(DeniedStarfieldFact.NonZeroModernEnvironmentMapScale)]
    [InlineData(DeniedStarfieldFact.ClampTextureU)]
    [InlineData(DeniedStarfieldFact.ClampTextureV)]
    [InlineData(DeniedStarfieldFact.NonGreaterAlphaFunction)]
    public void Starfield_family_fails_closed_on_unaudited_material_facts(
        DeniedStarfieldFact deniedFact)
    {
        var facts = DenyOneStarfieldFact(StarfieldFacts(), deniedFact);

        Assert.Equal(
            ModernStandardOpaqueShaderVariant.None,
            ModernStandardOpaqueShaderPolicy.Resolve(facts));
    }

    [Theory]
    [InlineData(DeniedFact.Heatmap)]
    [InlineData(DeniedFact.ScatteredGrass)]
    [InlineData(DeniedFact.AlphaBlend)]
    [InlineData(DeniedFact.Decal)]
    [InlineData(DeniedFact.Emissive)]
    [InlineData(DeniedFact.Lighting30)]
    [InlineData(DeniedFact.Lighting30Glow)]
    [InlineData(DeniedFact.EffectFalloff)]
    [InlineData(DeniedFact.NonNeutralEffectTint)]
    [InlineData(DeniedFact.SoftParticle)]
    [InlineData(DeniedFact.Billboard)]
    [InlineData(DeniedFact.LeafBillboard)]
    [InlineData(DeniedFact.TallGrass)]
    [InlineData(DeniedFact.Particle)]
    [InlineData(DeniedFact.RuntimeSpeedTreeLod)]
    [InlineData(DeniedFact.ClassicBasicShader)]
    [InlineData(DeniedFact.ClassicEnvironmentMap)]
    [InlineData(DeniedFact.ClassicParallax)]
    [InlineData(DeniedFact.GradientMap)]
    public void Changing_any_single_shared_fact_fails_closed(DeniedFact deniedFact)
    {
        var facts = DenyOneFact(StarfieldFacts(), deniedFact);

        Assert.Equal(
            ModernStandardOpaqueShaderVariant.None,
            ModernStandardOpaqueShaderPolicy.Resolve(facts));
    }

    [Fact]
    public void Current_texture_residency_is_not_an_admission_fact()
    {
        var factNames = typeof(ModernStandardOpaqueShaderFacts)
            .GetProperties()
            .Select(static property => property.Name)
            .ToArray();

        Assert.DoesNotContain(
            factNames,
            static name => name.Contains("Resident", StringComparison.OrdinalIgnoreCase) ||
                           name.Contains("Ready", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(nameof(ModernStandardOpaqueShaderFacts.ModernEnvironmentMapDeclared), factNames);
        Assert.Equal(
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedGreaterCutout,
            ModernStandardOpaqueShaderPolicy.Resolve(StarfieldFacts()));
    }

    private static ModernStandardOpaqueShaderFacts Fallout76TupleFacts()
    {
        return new ModernStandardOpaqueShaderFacts(
            BethesdaGame.Fallout76,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            true,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            null,
            false,
            1u,
            true,
            true,
            16f,
            true,
            1f,
            true,
            true,
            true,
            4,
            false);
    }

    private static ModernStandardOpaqueShaderFacts StarfieldFacts()
    {
        return Fallout76TupleFacts() with
        {
            Game = BethesdaGame.Starfield,
            StarfieldMaterialPath = @"materials\architecture\wall.mat",
            HasDerivedStarfieldNormal = true,
            TextureFeatureMask = 0u,
            HasBump = true,
            HasSpecularMap = false,
            SpecularExponent = 0f,
            ModernEnvironmentMapDeclared = false,
            ModernEnvironmentMapScale = 0f
        };
    }

    private static ModernStandardOpaqueShaderFacts DenyOneFact(
        ModernStandardOpaqueShaderFacts facts,
        DeniedFact deniedFact)
    {
        return deniedFact switch
        {
            DeniedFact.Heatmap => facts with { HeatmapEnabled = true },
            DeniedFact.ScatteredGrass => facts with { IsScatteredGrass = true },
            DeniedFact.AlphaBlend => facts with { AlphaBlend = true },
            DeniedFact.Decal => facts with { IsDecal = true },
            DeniedFact.Emissive => facts with { IsEmissive = true },
            DeniedFact.Lighting30 => facts with { IsLighting30 = true },
            DeniedFact.Lighting30Glow => facts with { HasLighting30GlowMap = true },
            DeniedFact.EffectFalloff => facts with { HasEffectFalloff = true },
            DeniedFact.NonNeutralEffectTint => facts with { IsEffectTintNeutral = false },
            DeniedFact.SoftParticle => facts with { HasSoftParticle = true },
            DeniedFact.Billboard => facts with { IsBillboard = true },
            DeniedFact.LeafBillboard => facts with { IsLeafBillboard = true },
            DeniedFact.TallGrass => facts with { IsTallGrass = true },
            DeniedFact.Particle => facts with { IsParticle = true },
            DeniedFact.RuntimeSpeedTreeLod => facts with { HasRuntimeSpeedTreeLod = true },
            DeniedFact.ClassicBasicShader => facts with { HasClassicBasicShader = true },
            DeniedFact.ClassicEnvironmentMap => facts with { HasClassicEnvironmentMap = true },
            DeniedFact.ClassicParallax => facts with { HasClassicParallax = true },
            DeniedFact.GradientMap => facts with { HasGradientMap = true },
            _ => throw new ArgumentOutOfRangeException(nameof(deniedFact), deniedFact, null)
        };
    }

    private static ModernStandardOpaqueShaderFacts DenyOneStarfieldFact(
        ModernStandardOpaqueShaderFacts facts,
        DeniedStarfieldFact deniedFact)
    {
        return deniedFact switch
        {
            DeniedStarfieldFact.WrongGame => facts with { Game = BethesdaGame.Fallout76 },
            // The Fallout 76 tuple the removed Fallout family admitted, with a .mat identity: the
            // identity selects the Starfield branch, which refuses every other game.
            DeniedStarfieldFact.WrongGameFo76Tuple => Fallout76TupleFacts() with
            {
                StarfieldMaterialPath = facts.StarfieldMaterialPath
            },
            DeniedStarfieldFact.MissingMaterialIdentity => facts with { StarfieldMaterialPath = null },
            DeniedStarfieldFact.MalformedMaterialIdentity => facts with
            {
                StarfieldMaterialPath = @"materials\architecture\wall.bgsm"
            },
            DeniedStarfieldFact.DerivedNormalWithoutBump => facts with { HasBump = false },
            DeniedStarfieldFact.BumpWithoutDerivedNormal => facts with
            {
                HasDerivedStarfieldNormal = false
            },
            DeniedStarfieldFact.UnsupportedTextureFeatureMask => facts with { TextureFeatureMask = 1u },
            DeniedStarfieldFact.SpecularMap => facts with { HasSpecularMap = true },
            DeniedStarfieldFact.NonZeroSpecularExponent => facts with { SpecularExponent = 16f },
            DeniedStarfieldFact.DeclaredModernEnvironmentMap => facts with
            {
                ModernEnvironmentMapDeclared = true
            },
            DeniedStarfieldFact.NonZeroModernEnvironmentMapScale => facts with
            {
                ModernEnvironmentMapScale = 1f
            },
            DeniedStarfieldFact.ClampTextureU => facts with { WrapTextureU = false },
            DeniedStarfieldFact.ClampTextureV => facts with { WrapTextureV = false },
            DeniedStarfieldFact.NonGreaterAlphaFunction => facts with { AlphaTestFunction = 3 },
            _ => throw new ArgumentOutOfRangeException(nameof(deniedFact), deniedFact, null)
        };
    }
}