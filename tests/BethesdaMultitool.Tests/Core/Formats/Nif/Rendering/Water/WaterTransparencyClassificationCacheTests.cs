using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>Exact water-query reuse, invalidation, and partition compatibility without a graphics device.</summary>
public sealed class WaterTransparencyClassificationCacheTests(ITestOutputHelper output)
{
    /// <summary>All passes preserve their ordered results and sums while avoiding repeated surface queries.</summary>
    [Theory]
    [InlineData(2, 18000)]
    [InlineData(3, 27000)]
    public void RepeatedPassesPreservePartitionsAndSurfaceTelemetryWithOneQueryPerDraw(int passes, int expectedCalls)
    {
        const int count = 6000;
        var draws = new object();
        var baseline = new RevisionedProbe();
        var cached = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        var original = new bool[count];
        for (var pass = 0; pass < passes; pass++)
        {
            cache.Begin(draws, 1, cached, 20f, count);
            var baselineSurfaceSum = 0f;
            var cachedSurfaceSum = 0f;
            for (var index = 0; index < count; index++)
            {
                var top = index % 2 == 0 ? 5f : 15f;
                var below = WaterTransparencyPartition.IsWhollyBelow(baseline, index, 0f, top, 20f);
                if (below && baseline.TryGetWaterHeightAt(index, 0f, out var oldSurface))
                {
                    baselineSurfaceSum += oldSurface;
                }
                var reused = cache.IsWhollyBelow(index, index, 0f, top, out var surface);
                if (reused)
                {
                    cachedSurfaceSum += surface;
                }
                Assert.Equal(below, reused);
                if (pass == 0)
                {
                    original[index] = reused;
                }
                else
                {
                    Assert.Equal(original[index], reused);
                }
            }
            Assert.Equal(baselineSurfaceSum, cachedSurfaceSum);
        }
        Assert.Equal(expectedCalls, baseline.Calls);
        Assert.Equal(count, cached.Calls);
        output.WriteLine($"6000 draws, {passes} passes: baseline {baseline.Calls} water queries; cached {cached.Calls}; identical classification and surface sums.");
    }

    /// <summary>Every pass-domain input participates in reuse admission.</summary>
    [Theory]
    [InlineData("recording")]
    [InlineData("draws")]
    [InlineData("probe")]
    [InlineData("camera")]
    [InlineData("count")]
    [InlineData("revision")]
    public void AChangedPassDomainCannotReuseEarlierClassification(string change)
    {
        var cache = new WaterTransparencyClassificationCache();
        var draws = new object();
        var probe = new RevisionedProbe();
        cache.Begin(draws, 1, probe, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        if (change == "revision")
        {
            probe.Revision++;
            probe.Height = 2f;
        }
        var nextProbe = change == "probe" ? new RevisionedProbe { Height = 2f } : probe;
        cache.Begin(change == "draws" ? new object() : draws,
            change == "recording" ? 2UL : 1UL, nextProbe,
            change == "camera" ? 0f : 20f, change == "count" ? 2 : 1);
        var below = cache.IsWhollyBelow(0, 0f, 0f, 5f, out _);
        Assert.Equal(change is not ("camera" or "revision" or "probe"), below);
        Assert.Equal(change == "probe" ? 1 : 2, nextProbe.Calls);
    }

    /// <summary>A reused list or slot cannot conceal changed spatial inputs.</summary>
    [Theory]
    [InlineData(1f, 0f, 5f)]
    [InlineData(0f, 1f, 5f)]
    [InlineData(0f, 0f, 15f)]
    public void ChangedOrReorderedDrawBoundsAreQueriedAgain(float x, float y, float top)
    {
        var probe = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(new object(), 1, probe, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(top < 10f, cache.IsWhollyBelow(0, x, y, top, out _));
        Assert.Equal(2, probe.Calls);
    }

    /// <summary>Unknown lifetimes always take the original live query path.</summary>
    [Fact]
    public void MutableAndUnversionedProbesAlwaysObserveCurrentRegions()
    {
        var cache = new WaterTransparencyClassificationCache();
        var unversioned = new MutableProbe();
        cache.Begin(new object(), 1, unversioned, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        unversioned.Height = 2f;
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(2, unversioned.Calls);

        var revisioned = new RevisionedProbe { Revision = null };
        cache.Begin(new object(), 1, revisioned, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        revisioned.Height = 2f;
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(2, revisioned.Calls);
    }

    /// <summary>A query that mutates the domain cannot publish its result or preserve earlier entries.</summary>
    [Fact]
    public void RevisionChangesDuringQueriesInvalidateEarlierEntries()
    {
        var probe = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(new object(), 1, probe, 20f, 2);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        probe.OnQuery = () => { probe.Revision++; probe.Height = 2f; };
        Assert.False(cache.IsWhollyBelow(1, 1f, 0f, 5f, out _));
        probe.OnQuery = null;
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(3, probe.Calls);
    }

    /// <summary>Mid-pass invalidation is observed before consulting a cached draw.</summary>
    [Fact]
    public void ARevisionChangedBetweenDrawsIsObservedWithoutAnotherBegin()
    {
        var probe = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(new object(), 1, probe, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        probe.Revision = null;
        probe.Height = 2f;
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(2, probe.Calls);
    }

    /// <summary>Invalid bounds preserve the original no-query complement.</summary>
    [Theory]
    [InlineData(float.NaN, 0f, 5f)]
    [InlineData(0f, float.PositiveInfinity, 5f)]
    [InlineData(0f, 0f, float.NaN)]
    public void NonFiniteBoundsRemainInTheComplementWithoutProbing(float x, float y, float top)
    {
        var probe = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(new object(), 1, probe, 20f, 1);
        Assert.False(cache.IsWhollyBelow(0, x, y, top, out var surface));
        Assert.True(float.IsNaN(surface));
        Assert.False(cache.IsWhollyBelow(0, x, y, top, out _));
        Assert.Equal(0, probe.Calls);
    }

    /// <summary>Missing water, nonfinite water, and invalid camera height remain conservatively unsplit.</summary>
    [Fact]
    public void MissingOrNonFiniteWaterAndNanCameraNeverBecomeSubmerged()
    {
        var probe = new RevisionedProbe { Found = false };
        var cache = new WaterTransparencyClassificationCache();
        var draws = new object();
        cache.Begin(draws, 1, probe, 20f, 1);
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        probe.Found = true;
        probe.Height = float.NaN;
        probe.Revision++;
        cache.Begin(draws, 1, probe, 20f, 1);
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        probe.Height = 10f;
        probe.Revision++;
        cache.Begin(draws, 1, probe, float.NaN, 1);
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
    }

    /// <summary>Above-water routing is independent of the cached local-surface predicate.</summary>
    [Fact]
    public void AboveWaterClassUsesEachPassMaximumIncludingLegacyNan()
    {
        var draws = new object();
        var probe = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(draws, 1, probe, 20f, 1);
        var below = cache.IsWhollyBelow(0, 0f, 0f, 16f, out _);
        Assert.False(below);
        Assert.False(!below && WaterTransparencyPartition.IsWhollyAboveAllWater(15f, 20f, float.NaN));
        Assert.True(!below && WaterTransparencyPartition.IsWhollyAboveAllWater(15f, 20f, 10f));
        Assert.False(!below && WaterTransparencyPartition.IsWhollyAboveAllWater(15f, 20f, 17f));
        cache.Begin(draws, 1, probe, 20f, 1);
        Assert.False(cache.IsWhollyBelow(0, 0f, 0f, 16f, out _));
        Assert.Equal(1, probe.Calls);
    }

    /// <summary>Empty domains and final release discard earlier ownership and classifications.</summary>
    [Fact]
    public void EmptyPassAndClearCannotReuseEarlierEntries()
    {
        var draws = new object();
        var probe = new RevisionedProbe();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(draws, 1, probe, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        cache.Begin(draws, 1, probe, 20f, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        cache.Clear();
        cache.Begin(draws, 1, probe, 20f, 1);
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(2, probe.Calls);
    }

    /// <summary>A failed query remains retryable and never creates an authoritative cache entry.</summary>
    [Fact]
    public void FailedQueryIsNotPublished()
    {
        var probe = new RevisionedProbe { OnQuery = () => throw new InvalidOperationException("query failed") };
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(new object(), 1, probe, 20f, 1);
        Assert.Throws<InvalidOperationException>(() => cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        probe.OnQuery = null;
        Assert.True(cache.IsWhollyBelow(0, 0f, 0f, 5f, out _));
        Assert.Equal(2, probe.Calls);
    }

    /// <summary>Streaming growth must not reallocate the entire classification set for each arriving draw.</summary>
    [Fact]
    public void GradualStreamingGrowthKeepsAllocationBounded()
    {
        var probe = new RevisionedProbe();
        var draws = new object();
        var cache = new WaterTransparencyClassificationCache();
        cache.Begin(draws, 1, probe, 20f, 1);
        cache.IsWhollyBelow(0, 0f, 0f, 5f, out _);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var count = 2; count <= 1000; count++)
        {
            cache.Begin(draws, (ulong)count, probe, 20f, count);
            cache.IsWhollyBelow(count - 1, count, 0f, 5f, out _);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.InRange(allocated, 1, 256 * 1024);
        Assert.Equal(1000, probe.Calls);
    }

    private sealed class RevisionedProbe : IRevisionedWaterHeightProbe
    {
        internal long? Revision { get; set; } = 1;
        internal float Height { get; set; } = 10f;
        internal bool Found { get; set; } = true;
        internal int Calls { get; private set; }
        internal Action? OnQuery { get; set; }
        public long? WaterHeightRevision => Revision;

        public bool TryGetWaterHeightAt(float worldX, float worldY, out float height)
        {
            Calls++;
            OnQuery?.Invoke();
            height = Height;
            return Found;
        }
    }

    private sealed class MutableProbe : IWaterHeightProbe
    {
        internal float Height { get; set; } = 10f;
        internal int Calls { get; private set; }

        public bool TryGetWaterHeightAt(float worldX, float worldY, out float height)
        {
            Calls++;
            height = Height;
            return true;
        }
    }
}
