using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Wiring of the live memory census inside the D3D12-only renderer and mesh cache (both under WINDOWS_GUI, so
///     no test instantiates them). The decisions themselves run headless in ReferenceMemoryCensusPolicyTests,
///     ReferencePlacementReachTests, ReferenceMemoryCensusGathererTests and the demand tests.
/// </summary>
public sealed class ReferenceMemoryCensusSourceContractTests
{
    private static string Renderer() => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceRenderer12.cs");

    private static string MeshCache() => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceMeshCache12.cs");

    /// <summary>The drawn cull is frustum-on in every frame and carries no census term (C.7).</summary>
    [Fact]
    public void DrawnCullAlwaysPassesTheBroadphaseFrustumAndHasNoCensusTerm()
    {
        var source = Renderer();

        Assert.Equal(2, SourceContract.CountOccurrences(source, "broadphaseReach, broadphaseFrustum,"));
        // C.7: both drawn queries hand the broadphase the known resolved radii (W.1).
        Assert.Equal(2, SourceContract.CountOccurrences(source, "_meshLocalRadius, _maxMeshLocalRadius,"));
        Assert.DoesNotContain("refreshMemoryDemand", source, StringComparison.Ordinal);
        Assert.DoesNotContain("CullVerdict.MemoryOnly", source, StringComparison.Ordinal);
        Assert.DoesNotContain("_cachedSpatialMemoryDemand", source, StringComparison.Ordinal);
    }

    /// <summary>The census step runs after the cull and before the batch build's amortization decision.</summary>
    [Fact]
    public void CensusStepRunsBetweenTheCullAndTheBatchBuild()
    {
        SourceContract.AssertOrder(
            Renderer(),
            "cullMs = ElapsedMilliseconds(cullStarted);",
            "AdvanceLiveMemoryCensus(",
            "_meshCache.UpdateMemoryDemandOrigin(",
            "ReferenceBatchBuildPolicy.CanAmortize(");
    }

    /// <summary>A completed census is published, then the readers' coverage is set again for this frame.</summary>
    [Fact]
    public void CoverageIsSetAgainAfterPublication()
    {
        var advance = SourceContract.Extract(
            Renderer(),
            "private void AdvanceLiveMemoryCensus(",
            "private CensusPhase ReportedMemoryCensusPhase(");

        SourceContract.AssertOrder(
            advance,
            "_meshCache.SetMemoryDemandCoverage(",
            "_meshCache.PublishMemoryDemand(",
            "_meshCache.SetMemoryDemandCoverage(");
    }

    /// <summary>World replacement and disposal cancel the census; an exact pass does not (C.5, C.9).</summary>
    [Fact]
    public void WorldChangeAndDisposalCancelTheCensusButAnExactPassDoesNot()
    {
        var source = Renderer();
        var load = SourceContract.Extract(source, "public void LoadData(", "private Vector4 ResolveTextureState(");
        SourceContract.AssertOrder(load, "CancelLiveMemoryCensus(", "_renderCache = renderCache;");

        var dispose = SourceContract.Extract(source, "public void Dispose()", "private void DiscardBatchBuild()");
        SourceContract.AssertOrder(
            dispose,
            "VerifyDisposalAccess();",
            "CancelLiveMemoryCensus(",
            "_memoryCensus.ReleaseStorage();",
            "var retired = new RetiredResourceDisposal();");

        var policyChange = SourceContract.Extract(
            source,
            "if (_liveMemoryPolicy != liveMemoryPolicy)",
            "_meshCache.SetLiveMemoryPolicy(");
        Assert.DoesNotContain("CancelLiveMemoryCensus(", policyChange, StringComparison.Ordinal);
        Assert.DoesNotContain("_memoryCensus", policyChange, StringComparison.Ordinal);
    }

    /// <summary>The cache neither resets the census nor cancels a trim when the live policy toggles (C.9).</summary>
    [Fact]
    public void LivePolicyToggleKeepsTheCensus()
    {
        var setPolicy = SourceContract.Extract(
            MeshCache(),
            "public void SetLiveMemoryPolicy(",
            "public void ResetMemoryDemand()");

        Assert.DoesNotContain("_liveDemand.Reset()", setPolicy, StringComparison.Ordinal);
        Assert.DoesNotContain("_trimInactiveDemand = false", setPolicy, StringComparison.Ordinal);
    }

    /// <summary>Every live request, collision included, is noted before the lookup (C.2, W.5).</summary>
    [Fact]
    public void LiveRequestIsNotedBeforeTheLookup()
    {
        var source = MeshCache();
        var resolve = SourceContract.Extract(
            source,
            "private CachedNifMesh12? GetOrResolve(",
            "public void Dispose()");

        SourceContract.AssertOrder(
            resolve,
            "var cacheKey =",
            "if (_liveMemoryPolicy)",
            "_liveDemand.NoteRequest(cacheKey)",
            "_meshLru.TryGet(cacheKey");
        Assert.DoesNotContain("if (_liveMemoryPolicy && !collisionOnly)", resolve, StringComparison.Ordinal);

        // Generated meshes (splines, decal boxes) share one lookup, which notes once, before the lookup, so its hit
        // and miss paths are both covered.
        var generated = SourceContract.Extract(
            source,
            "public CachedNifMesh12? GetOrUploadGenerated(",
            "private CachedNifMesh12? GetOrUploadMade<T>(");
        Assert.Contains("GetOrUploadMade(commandList, generated.CacheKey,", generated, StringComparison.Ordinal);
        var made = SourceContract.Extract(
            source,
            "private CachedNifMesh12? GetOrUploadMade<T>(",
            "private static DecodedNifMesh12 WrapGeneratedSpline(");
        SourceContract.AssertOrder(
            made,
            "if (_liveMemoryPolicy)",
            "_liveDemand.NoteRequest(cacheKey)",
            "_meshLru.TryGet(cacheKey");
        Assert.Equal(1, SourceContract.CountOccurrences(made, "_liveDemand.NoteRequest("));
    }

    /// <summary>
    ///     BEH-9: the collision sampler's stand-in refusals are kept apart from the frame counters that
    ///     ResetFrameStats zeroes, and the renderer takes them when it writes the frame's stats.
    /// </summary>
    [Fact]
    public void CollisionRefusalsSurviveTheFrameReset()
    {
        var cache = MeshCache();
        var reset = SourceContract.Extract(
            cache, "public void ResetFrameStats()", "public void ReleaseRetiredGeometry()");
        Assert.DoesNotContain("_collisionStandInLruRefusals", reset, StringComparison.Ordinal);
        Assert.Contains("_collisionStandInLruRefusals++;", cache, StringComparison.Ordinal);

        SourceContract.AssertOrder(
            Renderer(),
            "_meshCache.ResetFrameStats();",
            "_meshCache.TakeCollisionStandInLruRefusals(",
            "LastStats.ReferenceMemoryStandInLruRefusals =");

        // FB-7: only a live frame takes them; an exact pass leaves them for the next live frame.
        var take = SourceContract.Extract(
            Renderer(), "var collisionRefusals = 0;", "LastStats.ReferenceMemoryStandInLruRefusals =");
        SourceContract.AssertOrder(take, "if (_liveMemoryPolicy)", "_meshCache.TakeCollisionStandInLruRefusals(");
    }

    /// <summary>
    ///     FB-3: a protection set that recovered withdraws its latch and the cache's overflow, at the step and
    ///     after a publication; one still full after a publication keeps its reason. A re-arm alone (the fix pass)
    ///     left the latch, and a reduction landed later for an overflow that no longer existed.
    /// </summary>
    [Fact]
    public void RecoveredProtectionOverflowIsWithdrawn()
    {
        var source = Renderer();
        var release = SourceContract.Extract(
            source,
            "private void ReleaseRecoveredProtectionOverflow()",
            "private CensusCoverage ClassifyMemoryCensus(");
        SourceContract.AssertOrder(
            release,
            "if (_meshCache.MemoryProtectionOverflow)",
            "_memoryProtectionOverflowConsumed = false;",
            "_memoryProtectionOverflowLatch = null;",
            "if (_memoryCensusOverflowLatch is null)",
            "_meshCache.ClearMemoryDemandOverflow();");

        var advance = SourceContract.Extract(
            source, "private void AdvanceLiveMemoryCensus(", "private CensusPhase ReportedMemoryCensusPhase(");
        Assert.Equal(2, SourceContract.CountOccurrences(advance, "ReleaseRecoveredProtectionOverflow();"));
        SourceContract.AssertOrder(
            advance,
            "_meshCache.PublishMemoryDemand(",
            "if (_memoryProtectionOverflowLatch is { } keptLatch && _meshCache.MemoryProtectionOverflow)",
            "_meshCache.MarkMemoryDemandOverflowed(keptLatch.Radius);",
            "ReleaseRecoveredProtectionOverflow();");
    }

    /// <summary>
    ///     FB-6 and C-2: a radius that is not finite never reaches the largest known radius or the growth terms,
    ///     and every recorded growth moves the generation the cull cache is keyed on, so a raised radius that keeps
    ///     the count re-culls. Keyed on the count alone (the fix pass), the older survivor set stayed.
    /// </summary>
    [Fact]
    public void ResolvedBoundsGrowthIsFiniteAndReCulls()
    {
        var source = Renderer();
        var growth = SourceContract.Extract(
            source, "private void RecordResolvedBoundsGrowth(", "private CensusPhase ReportedMemoryCensusPhase(");
        SourceContract.AssertOrder(
            growth,
            "if (!float.IsFinite(localRadius) || localRadius < 0f)",
            "return;",
            "_resolvedBoundsGrowthGeneration++;",
            "_maxMeshLocalRadius = MathF.Max(",
            "_inFlightBoundsGrowth = MathF.Max(");

        Assert.Contains("_cullCacheBoundsGrowthGeneration == _resolvedBoundsGrowthGeneration)", source,
            StringComparison.Ordinal);
        Assert.Contains("_cullCacheBoundsGrowthGeneration = _resolvedBoundsGrowthGeneration;", source,
            StringComparison.Ordinal);
        Assert.Contains("_cullCacheBoundsGrowthGeneration != _resolvedBoundsGrowthGeneration;", source,
            StringComparison.Ordinal);
    }
}
