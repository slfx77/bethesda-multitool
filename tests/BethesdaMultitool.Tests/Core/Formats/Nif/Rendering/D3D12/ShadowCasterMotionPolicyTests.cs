using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class ShadowCasterMotionPolicyTests
{
    private static readonly ShadowCasterMotionFacts Plain = new(
        IsLeafBillboard: false,
        HasSpeedTree: false,
        HasSkinOrCpuPose: false,
        HasKeyframeAnimation: false,
        HasPhysicsLiteSway: false,
        HasRigidNodeAnimation: false,
        UsesTallGrassWind: false,
        UsesBendableSplineWind: false,
        HasLiveParticles: false,
        AlphaTested: false,
        HasUvScroll: false,
        HasFlipbook: false,
        HasMaterialAlphaController: false);

    [Fact]
    public void PlainOpaqueAndAlphaTestedCastersAreStatic()
    {
        Assert.False(ShadowCasterMotionPolicy.IsDynamic(Plain));
        Assert.False(ShadowCasterMotionPolicy.IsDynamic(Plain with { AlphaTested = true }));
    }

    [Theory]
    [InlineData(nameof(ShadowCasterMotionFacts.IsLeafBillboard))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasSpeedTree))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasSkinOrCpuPose))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasKeyframeAnimation))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasPhysicsLiteSway))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasRigidNodeAnimation))]
    [InlineData(nameof(ShadowCasterMotionFacts.UsesTallGrassWind))]
    [InlineData(nameof(ShadowCasterMotionFacts.UsesBendableSplineWind))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasLiveParticles))]
    public void MovingGeometryIsDynamicWhetherOrNotAlphaTested(string fact)
    {
        var facts = With(Plain, fact);
        Assert.True(ShadowCasterMotionPolicy.IsDynamic(facts));
        Assert.True(ShadowCasterMotionPolicy.IsDynamic(facts with { AlphaTested = true }));
    }

    [Theory]
    [InlineData(nameof(ShadowCasterMotionFacts.HasUvScroll))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasFlipbook))]
    [InlineData(nameof(ShadowCasterMotionFacts.HasMaterialAlphaController))]
    public void ClockDrivenCoverageIsDynamicOnlyForAlphaTestedCasters(string fact)
    {
        // The opaque depth pass has no pixel shader, so its depth ignores texture, UVs and material alpha.
        var facts = With(Plain, fact);
        Assert.False(ShadowCasterMotionPolicy.IsDynamic(facts));
        Assert.True(ShadowCasterMotionPolicy.IsDynamic(facts with { AlphaTested = true }));
    }

    [Theory]
    [InlineData(ShadowCasterSet.All, false, true)]
    [InlineData(ShadowCasterSet.All, true, true)]
    [InlineData(ShadowCasterSet.Static, false, true)]
    [InlineData(ShadowCasterSet.Static, true, false)]
    [InlineData(ShadowCasterSet.Dynamic, false, false)]
    [InlineData(ShadowCasterSet.Dynamic, true, true)]
    internal void EachCasterBelongsToExactlyOneOfTheTwoHalves(ShadowCasterSet set, bool isDynamic, bool expected)
    {
        Assert.Equal(expected, ShadowCasterMotionPolicy.Includes(set, isDynamic));
    }

    private static ShadowCasterMotionFacts With(ShadowCasterMotionFacts facts, string fact) => fact switch
    {
        nameof(ShadowCasterMotionFacts.IsLeafBillboard) => facts with { IsLeafBillboard = true },
        nameof(ShadowCasterMotionFacts.HasSpeedTree) => facts with { HasSpeedTree = true },
        nameof(ShadowCasterMotionFacts.HasSkinOrCpuPose) => facts with { HasSkinOrCpuPose = true },
        nameof(ShadowCasterMotionFacts.HasKeyframeAnimation) => facts with { HasKeyframeAnimation = true },
        nameof(ShadowCasterMotionFacts.HasPhysicsLiteSway) => facts with { HasPhysicsLiteSway = true },
        nameof(ShadowCasterMotionFacts.HasRigidNodeAnimation) => facts with { HasRigidNodeAnimation = true },
        nameof(ShadowCasterMotionFacts.UsesTallGrassWind) => facts with { UsesTallGrassWind = true },
        nameof(ShadowCasterMotionFacts.UsesBendableSplineWind) => facts with { UsesBendableSplineWind = true },
        nameof(ShadowCasterMotionFacts.HasLiveParticles) => facts with { HasLiveParticles = true },
        nameof(ShadowCasterMotionFacts.HasUvScroll) => facts with { HasUvScroll = true },
        nameof(ShadowCasterMotionFacts.HasFlipbook) => facts with { HasFlipbook = true },
        nameof(ShadowCasterMotionFacts.HasMaterialAlphaController) => facts with { HasMaterialAlphaController = true },
        _ => throw new ArgumentOutOfRangeException(nameof(fact), fact, null)
    };
}
