using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Pins for the staged reference build's retry of a budget-deferred mesh upload. When the mesh cache's per-frame
///     byte or upload-time gate defers a decoded mesh, a non-urgent slice must record nothing of that reference and
///     revisit it in the next frame, instead of recording it missing for the rest of the sweep while its payload ages
///     out of the bounded decoded cache (the Fallout 4 scenes that never settled, November 30). The renderer needs a
///     device and a command recorder, so these assertions read its source.
/// </summary>
public sealed class ReferenceUploadDeferralRetrySourceContractTests
{
    private const string DeferredGuard = "if (state.UploadDeferred)";

    private static string RendererSource()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceRenderer12.cs");
    }

    private static string MeshCacheSource()
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceMeshCache12.cs");
    }

    [Fact]
    public void Only_a_non_urgent_slice_retries_and_every_advance_starts_from_its_own_baseline()
    {
        var source = RendererSource();

        var slice = SourceContract.Extract(source, "var advance = AdvanceBatchBuild(", ");");
        Assert.Contains("budgeted: buildMode == ReferenceBatchBuildMode.Slice", slice, StringComparison.Ordinal);
        Assert.Contains("retryDeferredUploads: !urgentSlice", slice, StringComparison.Ordinal);

        var synchronous = SourceContract.Extract(
            Method(source, "private bool TryCompleteSynchronousBatchBuild("), "AdvanceBatchBuild(", ");");
        Assert.Contains("budgeted: false", synchronous, StringComparison.Ordinal);
        Assert.Contains("retryDeferredUploads: false", synchronous, StringComparison.Ordinal);

        // A finish-now continuation goes through the slice call unbudgeted, so it records a deferral missing too.
        // The flag and the upload baseline belong to one advance: both are set before its first work item.
        var advance = Method(source, "private BatchBuildAdvanceResult AdvanceBatchBuild(");
        var firstWorkItem = IndexOf(advance, "while (true)");
        foreach (var entry in new[]
                 {
                     "state.RetryDeferredUploads = budgeted && retryDeferredUploads;",
                     "state.AdvanceStartGpuUploads = _meshCache.FrameGpuUploads;",
                     "state.UploadDeferred = false;",
                 })
        {
            Assert.True(IndexOf(advance, entry) < firstWorkItem,
                $"`{entry}` must run before the advance's first work item.");
        }
    }

    [Fact]
    public void A_deferred_resolve_returns_before_the_build_records_anything_of_the_mesh()
    {
        var source = RendererSource();
        var resolve = Method(source, "private BatchMeshSnapshot ResolveBatchMesh(");

        // The deferral has to be this resolve's own, so the count is read before the mesh cache is asked.
        var countRead = IndexOf(resolve, "var deferralsBefore = _meshCache.FrameByteBudgetDeferrals;");
        var deferred = IndexOf(resolve, "state.UploadDeferred = true;");
        var guardStart = resolve.LastIndexOf("if (", deferred, StringComparison.Ordinal);
        Assert.True(guardStart > countRead, "The deferral guard must follow the read of the deferral count.");
        var cacheCalls = resolve[countRead..guardStart];
        Assert.Contains("_meshCache.GetOrUpload(", cacheCalls, StringComparison.Ordinal);
        Assert.Contains("_meshCache.GetOrUploadGenerated(", cacheCalls, StringComparison.Ordinal);

        // All four terms are required: a missing mesh, a retrying slice, a deferral counted during this resolve, and
        // an upload earlier in this advance, which means a slice that stops here has moved its cursor.
        var guard = resolve[guardStart..IndexOf(resolve, "{", guardStart)];
        Assert.DoesNotContain("||", guard, StringComparison.Ordinal);
        foreach (var term in new[]
                 {
                     "mesh is null",
                     "state.RetryDeferredUploads",
                     "_meshCache.FrameByteBudgetDeferrals != deferralsBefore",
                     "_meshCache.FrameGpuUploads > state.AdvanceStartGpuUploads",
                 })
        {
            SourceContract.AssertContainsIgnoringWhitespace(term, guard);
        }

        var earlyReturn = IndexOf(resolve, "return BatchMeshSnapshot.Missing;", deferred);
        Assert.DoesNotContain("}", resolve[guardStart..earlyReturn], StringComparison.Ordinal);
        // Nothing of a deferred reference survives into the build: no snapshot (it would take a residency pin), no
        // fingerprint term, no radius or bounds record and no skinner registration.
        foreach (var record in new[]
                 {
                     "new BatchMeshSnapshot(",
                     "state.Target.AddSnapshot(",
                     "AddMeshSnapshotToFingerprint(",
                     "_meshLocalRadius",
                     "RecordResolvedBoundsGrowth(",
                     "_meshLocalBounds",
                     "PendingSkinnerRegistrations",
                 })
        {
            Assert.True(IndexOf(resolve, record) > earlyReturn, $"`{record}` must follow the deferral's early return.");
        }

        // Only the resolve raises the flag: a raise anywhere else would step the cursor back over recorded work.
        Assert.Equal(1, SourceContract.CountOccurrences(source, "UploadDeferred = true"));
    }

    [Fact]
    public void Both_passes_return_on_a_deferral_before_counting_a_miss()
    {
        var source = RendererSource();

        AssertDeferralReturnsFirst(
            Method(source, "private void ProcessMainBatchReference("),
            "state.MainMissing++", "MissingPathSet.Add(", "MissingPaths.Add(", "ResolveOpaqueBatch(");
        AssertDeferralReturnsFirst(
            Method(source, "private void ProcessShadowBatchReference("),
            "state.ShadowMissing++", "MissingPathSet.Add(", "MissingPaths.Add(", "ResolveOpaqueBatch(");
    }

    [Fact]
    public void Both_cursors_step_back_to_the_deferred_reference_and_yield_after_the_boundary_check()
    {
        var advance = Method(RendererSource(), "private BatchBuildAdvanceResult AdvanceBatchBuild(");
        var references = SourceContract.Extract(advance, "case BatchBuildPhase.References:", "case BatchBuildPhase.");
        var casters = SourceContract.Extract(advance, "case BatchBuildPhase.ShadowCasters:", "case BatchBuildPhase.");

        var mainStepBack = AssertCursorRetries(references, "ProcessMainBatchReference(", "state.ReferenceIndex");
        // A tolerant build samples its survivor Z band only for a reference it kept.
        Assert.True(IndexOf(references, "AddSurvivorZExtent(") > mainStepBack,
            "The deferred reference must leave the loop before its survivor Z extent is added.");
        AssertCursorRetries(casters, "ProcessShadowBatchReference(", "state.ShadowIndex");
    }

    [Fact]
    public void A_counted_deferral_returns_before_the_frame_upload_count_rises()
    {
        // The resolve reads "a deferral during this resolve, after an upload during this advance" as proof that an
        // earlier reference uploaded, so a slice that stops on it has moved its cursor and cannot stall on the same
        // reference. That holds while the cache has one upload count and every deferral count returns before it.
        var cache = MeshCacheSource();
        var gates = Method(cache, "private bool TryResolveFromDecodedCache(");

        Assert.Equal(1, SourceContract.CountOccurrences(cache, "FrameGpuUploads++"));
        var upload = IndexOf(gates, "FrameGpuUploads++;");
        var deferrals = SourceContract.CountOccurrences(cache, "FrameByteBudgetDeferrals++");
        Assert.True(deferrals > 0, "The mesh cache no longer counts budget deferrals.");
        Assert.Equal(deferrals, SourceContract.CountOccurrences(gates, "FrameByteBudgetDeferrals++"));
        var next = 0;
        for (var i = 0; i < deferrals; i++)
        {
            next = GuardedStatement(gates, next, "FrameByteBudgetDeferrals++;", "return ");
            Assert.True(next < upload, "A counted deferral must return before FrameGpuUploads++.");
        }
    }

    private static void AssertDeferralReturnsFirst(string method, params string[] records)
    {
        var earlyReturn = GuardedStatement(method, IndexOf(method, "ResolveBatchMesh("), DeferredGuard, "return;");
        foreach (var record in records)
        {
            Assert.True(IndexOf(method, record) > earlyReturn, $"`{record}` must follow the deferral's early return.");
        }
    }

    private static int AssertCursorRetries(string phase, string process, string cursor)
    {
        // The cursor moves once per visit and moves back once, only for the visit the resolve deferred.
        Assert.Equal(1, SourceContract.CountOccurrences(phase, cursor + "++"));
        Assert.Equal(1, SourceContract.CountOccurrences(phase, cursor + "--"));
        SourceContract.AssertOrder(phase, cursor + "++", DeferredGuard);
        var stepBack = GuardedStatement(phase, IndexOf(phase, process), DeferredGuard, cursor + "--;");
        var leaveLoop = GuardedStatement(phase, stepBack, cursor + "--;", "break;");
        // The usual boundary check (eviction, slice clock) still runs; a deferral then ends the slice.
        var boundaryReturn = IndexOf(phase, "return boundary;", IndexOf(phase, "CheckBoundary()", leaveLoop));
        GuardedStatement(phase, boundaryReturn, DeferredGuard, "return BatchBuildAdvanceResult.Incomplete;");
        return stepBack;
    }

    // A member's text, from its signature to the brace that closes it at member indentation.
    private static string Method(string source, string signature)
    {
        return SourceContract.Extract(source, signature, "\n    }\n");
    }

    private static int IndexOf(string source, string value, int start = 0)
    {
        var index = source.IndexOf(value, start, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Expected `{value}` after source offset {start}.");
        return index;
    }

    // The first `statement` after the first `guard` at or after `start`, with no block closing between them, so the
    // statement runs only when the guard holds.
    private static int GuardedStatement(string source, int start, string guard, string statement)
    {
        var guardIndex = IndexOf(source, guard, start);
        var statementIndex = IndexOf(source, statement, guardIndex + guard.Length);
        Assert.DoesNotContain("}", source[guardIndex..statementIndex], StringComparison.Ordinal);
        return statementIndex;
    }
}
