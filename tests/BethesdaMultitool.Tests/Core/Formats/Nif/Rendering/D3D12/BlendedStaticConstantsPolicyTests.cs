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

    /// <summary>The codes are the refBlendedStaticCommit trace values the profile summarizer names.</summary>
    [Fact]
    public void CommitKindsKeepTheirTraceCodes()
    {
        Assert.Equal(0, (int)BlendedStaticCommitKind.None);
        Assert.Equal(1, (int)BlendedStaticCommitKind.Reserved);
        Assert.Equal(2, (int)BlendedStaticCommitKind.Assigned);
        Assert.Equal(3, (int)BlendedStaticCommitKind.Stale);
    }

    [Fact]
    public void AListWithoutAReservationIsAssignedInThePass()
    {
        var none = default(BlendedStaticReservation);

        Assert.Equal(BlendedStaticCommitKind.Assigned, BlendedStaticConstantsPolicy.ResolveCommit(in none, 0, 0, 0));
        Assert.Equal(BlendedStaticCommitKind.Assigned, BlendedStaticConstantsPolicy.ResolveCommit(in none, 7, 11, 40));
    }

    [Fact]
    public void AReservationThatDidNotCoverTheWholeListIsStale()
    {
        var started = BlendedStaticReservation.Start(7, 11);

        // Its draw count is still 0, so even an empty list does not make an incomplete reservation committable.
        Assert.Equal(BlendedStaticCommitKind.Stale, BlendedStaticConstantsPolicy.ResolveCommit(in started, 7, 11, 0));
        Assert.Equal(BlendedStaticCommitKind.Stale, BlendedStaticConstantsPolicy.ResolveCommit(in started, 7, 11, 40));
    }

    /// <summary>
    ///     A complete reservation is committed only when no clear (generation), no other commit (count) and no
    ///     change of the list (length) happened since it began; each one off by one in either direction is stale.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0, BlendedStaticCommitKind.Reserved)]
    [InlineData(1, 0, 0, BlendedStaticCommitKind.Stale)]
    [InlineData(-1, 0, 0, BlendedStaticCommitKind.Stale)]
    [InlineData(0, 1, 0, BlendedStaticCommitKind.Stale)]
    [InlineData(0, -1, 0, BlendedStaticCommitKind.Stale)]
    [InlineData(0, 0, 1, BlendedStaticCommitKind.Stale)]
    [InlineData(0, 0, -1, BlendedStaticCommitKind.Stale)]
    internal void ACompleteReservationIsCommittedOnlyAgainstTheSameGenerationCommitsAndLength(
        int generationOffset, int commitsOffset, int drawCountOffset, BlendedStaticCommitKind expected)
    {
        var complete = BlendedStaticReservation.Start(7, 11).Completed(40);

        var kind = BlendedStaticConstantsPolicy.ResolveCommit(
            in complete, (ulong)(7 + generationOffset), (ulong)(11 + commitsOffset), 40 + drawCountOffset);

        Assert.Equal(expected, kind);
    }

    [Fact]
    public void CompletedKeepsTheGenerationAndTheCommitsAndSetsTheDrawCountAndTheFlag()
    {
        var started = BlendedStaticReservation.Start(7, 11);
        var complete = started.Completed(40);

        Assert.True(started.Begun);
        Assert.False(started.Complete);
        Assert.Equal(0, started.DrawCount);
        Assert.True(complete.Begun);
        Assert.True(complete.Complete);
        Assert.Equal(7ul, complete.TableGeneration);
        Assert.Equal(11ul, complete.Commits);
        Assert.Equal(40, complete.DrawCount);
        Assert.False(default(BlendedStaticReservation).Begun);
    }

    private static BlendedMaterialPass12.Material Lanes(float textureY = 0f, float specularW = 0f) => new()
    {
        TextureState = new Vector4(1f, textureY, 0f, 0f),
        Specular = new Vector4(0.5f, 0.5f, 0.5f, specularW),
    };
}
