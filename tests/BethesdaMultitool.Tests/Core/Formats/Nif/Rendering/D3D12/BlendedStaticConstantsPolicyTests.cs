using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Games;
using System.Numerics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class BlendedStaticConstantsPolicyTests
{
    [Fact]
    public void OnlyMorrowindKeepsStaticConstants()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.Equal(game == BethesdaGame.Morrowind, BlendedStaticConstantsPolicy.IsEnabled(game));
        }

        Assert.False(BlendedStaticConstantsPolicy.IsEnabled((BethesdaGame)int.MaxValue));
    }

    [Fact]
    public void ADrawWithNoFactSetIsStaticClass()
    {
        Assert.True(BlendedStaticConstantsPolicy.IsStaticClass(default(BlendedStaticDrawFacts)));
    }

    [Fact]
    public void EachFactAloneMakesADrawDynamic()
    {
        var none = default(BlendedStaticDrawFacts);
        var single = new[]
        {
            none with { IsBillboard = true },
            none with { HasRigidNodeAnimation = true },
            none with { HasPhysicsLiteSway = true },
            none with { HasMaterialAlphaController = true },
            none with { IsGrass = true },
            none with { IsTallGrass = true },
            none with { HasLiveParticles = true },
            none with { HasParticleCenters = true },
            none with { HasFlipbook = true },
            none with { IsLeafBillboard = true },
            none with { SoftParticleEnabled = true },
            none with { HasSkin = true },
        };

        Assert.Equal(12, single.Distinct().Count());
        foreach (var facts in single)
        {
            Assert.False(BlendedStaticConstantsPolicy.IsStaticClass(facts));
        }
    }

    [Fact]
    public void LeafLaneMakesLanesIneligible()
    {
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureY: 0f), false));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureY: 0.5f), false));
        Assert.False(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureY: 0.5000001f), false));
        Assert.False(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureY: 1f), false));
        Assert.False(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureY: float.NaN), false));
    }

    [Fact]
    public void SpecularFadeMakesLanesIneligibleOnlyWhenEnabledAndSpecularIsPositive()
    {
        Assert.False(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(specularW: 0.25f), true));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(specularW: 0.25f), false));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(specularW: 0f), true));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(specularW: -1f), true));
        Assert.False(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(specularW: float.NaN), true));
    }

    private static BlendedMaterialPass12.Material Lanes(float textureY = 0f, float specularW = 0f) => new()
    {
        TextureState = new Vector4(1f, textureY, 0f, 0f),
        Specular = new Vector4(0.5f, 0.5f, 0.5f, specularW),
    };
}
