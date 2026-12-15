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
            none with { HasMaterialGlow = true },
            none with { IsGrass = true },
            none with { IsTallGrass = true },
            none with { HasLiveParticles = true },
            none with { HasParticleCenters = true },
            none with { HasFlipbook = true },
            none with { IsLeafBillboard = true },
            none with { SoftParticleEnabled = true },
            none with { HasSkin = true },
        };

        Assert.Equal(13, single.Distinct().Count());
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

    /// <summary>
    ///     The FO3/FNV SM3003 hair tag (-8) takes the specular fade with Specular.w 0, so its lanes follow the camera
    ///     while the fade is enabled; SM3002 (-7, also a demoted -8) draws no lobe and stays eligible.
    /// </summary>
    [Fact]
    public void FalloutHairAnisoLobeMakesLanesIneligibleOnlyWhenTheFadeIsEnabled()
    {
        Assert.False(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureW: -8f), true));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureW: -8f), false));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureW: -7f), true));
        Assert.True(BlendedStaticConstantsPolicy.AreLanesEligible(Lanes(textureW: -1f), true));
    }

    /// <summary>
    ///     A set assigned at 5 against table generation 3 with 10 draws is a hint source only while the generation
    ///     and the count still match and the assignment in progress is 1 to kept assignments later.
    /// </summary>
    [Theory]
    [InlineData(0ul, 0ul, 0, 1ul, 2, 0ul, 0, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 2, 4ul, 10, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 2, 2ul, 10, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 2, 3ul, 11, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 2, 3ul, 9, false)]
    [InlineData(5ul, 3ul, 10, 5ul, 2, 3ul, 10, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 2, 3ul, 10, true)]
    [InlineData(5ul, 3ul, 10, 7ul, 2, 3ul, 10, true)]
    [InlineData(5ul, 3ul, 10, 8ul, 2, 3ul, 10, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 1, 3ul, 10, true)]
    [InlineData(5ul, 3ul, 10, 7ul, 1, 3ul, 10, false)]
    [InlineData(5ul, 3ul, 10, 4ul, 2, 3ul, 10, false)]
    [InlineData(5ul, 3ul, 10, 6ul, 0, 3ul, 10, false)]
    public void CanHintFromAcceptsOnlyAnUnchangedSetAssignedOneToKeptAssignmentsBack(ulong stampAssignment,
        ulong stampGeneration, int stampCount, ulong assignment, int kept, ulong generation, int count,
        bool expected)
    {
        var stamp = new BlendedStaticAssignmentStamp(stampAssignment, stampGeneration, stampCount);

        Assert.Equal(expected,
            BlendedStaticConstantsPolicy.CanHintFrom(in stamp, assignment, kept, generation, count));
    }

    [Fact]
    public void TheDefaultStampIsNeverAHintSource()
    {
        for (ulong assignment = 0; assignment < 4; assignment++)
        {
            Assert.False(BlendedStaticConstantsPolicy.CanHintFrom(
                default(BlendedStaticAssignmentStamp), assignment, 2, 0, 0));
        }
    }

    private static BlendedMaterialPass12.Material Lanes(float textureY = 0f, float specularW = 0f,
        float textureW = 0f) => new()
    {
        TextureState = new Vector4(1f, textureY, 0f, textureW),
        Specular = new Vector4(0.5f, 0.5f, 0.5f, specularW),
    };
}
