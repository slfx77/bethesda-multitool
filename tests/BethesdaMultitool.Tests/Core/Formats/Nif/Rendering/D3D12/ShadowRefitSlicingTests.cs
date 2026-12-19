using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class ShadowRefitSlicingTests
{
    private static readonly SunShadowMath.ShadowKey PoseA = new(1, 2, 3, 4, 5, 6, 7, 0);
    private static readonly SunShadowMath.ShadowKey PoseB = PoseA with { CenterX = 5 };

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(16)]
    public void EveryOwnerDrawsInExactlyOneSliceOfABuild(int count)
    {
        var owners = Enumerable.Range(0, 2000).Select(_ => new object()).ToArray();
        foreach (var owner in owners)
        {
            var slices = Enumerable.Range(0, count).Count(i => new ShadowSlice(i, count).Includes(owner));
            Assert.Equal(1, slices);
        }
    }

    [Fact]
    public void AnOwnerKeepsItsSliceForItsLifetime()
    {
        var owner = new object();
        var first = Enumerable.Range(0, 14).Single(i => new ShadowSlice(i, 14).Includes(owner));
        GC.Collect();
        Assert.True(new ShadowSlice(first, 14).Includes(owner));
    }

    [Fact]
    public void ACasterWithoutAnOwnerDrawsInTheLastSliceOnly()
    {
        Assert.False(new ShadowSlice(0, 4).Includes(null));
        Assert.False(new ShadowSlice(2, 4).Includes(null));
        Assert.True(new ShadowSlice(3, 4).Includes(null));
    }

    [Fact]
    public void TheDefaultSliceIsTheWholeReplay()
    {
        var whole = default(ShadowSlice);
        Assert.True(whole.IsWhole);
        Assert.True(whole.IsLast);
        Assert.True(whole.Includes(new object()));
        Assert.True(whole.Includes(null));
    }

    [Fact]
    public void SequentialIdentitiesSpreadEvenlyOverTheSlices()
    {
        const int count = 14;
        const int owners = 21_000;
        var perSlice = new int[count];
        for (var hash = 0; hash < owners; hash++)
        {
            perSlice[ShadowRefitSlicePolicy.SliceOf(hash, count)]++;
        }

        var mean = owners / (double)count;
        Assert.All(perSlice, n => Assert.InRange(n, mean * 0.9, mean * 1.1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1600, 1)]
    [InlineData(1601, 2)]
    [InlineData(21_467, 14)]
    [InlineData(1_000_000, 16)]
    public void SliceCountFollowsTheDrawBudget(int draws, int expected) =>
        Assert.Equal(expected, ShadowRefitSlicePolicy.SliceCount(draws));

    [Fact]
    public void OnlyAnOrdinaryRefitOfCascadeOneOrFartherMaySlice()
    {
        Assert.True(ShadowRefitSlicePolicy.MaySlice(1, false, false, false, 0));
        Assert.True(ShadowRefitSlicePolicy.MaySlice(3, false, false, false, ShadowRefitSlicePolicy.MaxRestarts - 1));
        Assert.False(ShadowRefitSlicePolicy.MaySlice(0, false, false, false, 0));
        Assert.False(ShadowRefitSlicePolicy.MaySlice(1, true, false, false, 0));
        Assert.False(ShadowRefitSlicePolicy.MaySlice(1, false, true, false, 0));
        Assert.False(ShadowRefitSlicePolicy.MaySlice(1, false, false, true, 0));
        Assert.False(ShadowRefitSlicePolicy.MaySlice(1, false, false, false, ShadowRefitSlicePolicy.MaxRestarts));
    }

    [Fact]
    public void ABuildDrawsEachSliceOnceAndCompletesAfterTheLast()
    {
        var build = Start(3);
        Assert.Equal(new ShadowSlice(0, 3), build.CurrentSlice);
        Assert.False(build.Advance(drew: false, completed: true));
        Assert.Equal(new ShadowSlice(1, 3), build.CurrentSlice);
        Assert.False(build.Advance(drew: true, completed: true));
        Assert.True(build.Advance(drew: false, completed: true));
        Assert.False(build.Active);
        Assert.True(build.Drew);
    }

    [Fact]
    public void ASliceWhoseReplayCouldNotRunIsDrawnAgain()
    {
        var build = Start(2);
        Assert.False(build.Advance(drew: true, completed: false));
        Assert.Equal(new ShadowSlice(0, 2), build.CurrentSlice);
        Assert.False(build.Drew);
        Assert.True(build.Active);
    }

    [Fact]
    public void ABuildHoldsOnlyWhileItsPoseKeyAndOriginHold()
    {
        var build = Start(4);
        Assert.True(build.StillHolds(PoseA, Vector3.Zero));
        Assert.False(build.StillHolds(PoseB, Vector3.Zero));
        Assert.False(build.StillHolds(PoseA, new Vector3(4096f, 0f, 0f)));
    }

    [Fact]
    public void LostBuildsCountTowardsAWholeRefitAndACompletedRefitClearsThem()
    {
        var build = Start(4);
        build.Abandon(lostCoverage: true);
        Assert.False(build.Active);
        Assert.Equal(1, build.Restarts);

        Start(build, 4);
        build.Abandon(lostCoverage: false);
        Assert.Equal(1, build.Restarts);

        Start(build, 4);
        build.Abandon(lostCoverage: true);
        Assert.Equal(ShadowRefitSlicePolicy.MaxRestarts, build.Restarts);
        Assert.False(ShadowRefitSlicePolicy.MaySlice(1, false, false, false, build.Restarts));

        build.RefitCompleted();
        Assert.Equal(0, build.Restarts);

        Start(build, 2);
        build.Abandon(lostCoverage: true);
        Start(build, 2);
        build.Advance(drew: false, completed: true);
        Assert.True(build.Advance(drew: false, completed: true));
        Assert.Equal(0, build.Restarts);
    }

    [Fact]
    public void AOneSliceBuildIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Start(1));

    [Fact]
    public void ReplayedSlicesKeepTheOriginalReasonUntilReplaced()
    {
        var build = Start(3);
        Assert.False(build.Advance(drew: true, completed: true));
        Assert.False(build.Advance(drew: false, completed: false));
        Assert.Equal(ShadowRefitCause.References, build.Cause);
        build.Abandon(lostCoverage: true);
        build.Start(default, Vector3.Zero, Vector3.One, Vector3.One, PoseB, 8, 2, ShadowRefitCause.Pose);
        Assert.False(build.Advance(drew: true, completed: true));
        Assert.True(build.Advance(drew: true, completed: true));
        Assert.Equal(ShadowRefitCause.Pose, build.Cause);
    }

    private static ShadowRefitBuild<int> Start(int slices)
    {
        var build = new ShadowRefitBuild<int>();
        Start(build, slices);
        return build;
    }

    private static void Start(ShadowRefitBuild<int> build, int slices) =>
        build.Start(default, Vector3.Zero, Vector3.One, Vector3.One, PoseA, 7, slices, ShadowRefitCause.References);
}
