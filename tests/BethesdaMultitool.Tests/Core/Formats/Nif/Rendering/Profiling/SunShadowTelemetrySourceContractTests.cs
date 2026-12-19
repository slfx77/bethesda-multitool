using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Pins the shadow-loss diagnostic seam. Captured batch count is not submitted work: every
///     cascade filters that list independently, and terrain has a separate resident-only replay.
/// </summary>
public sealed class SunShadowTelemetrySourceContractTests
{
    [Fact]
    public void RefitCountersFollowActualWorkAfterDeferralAndTheCascadeCap()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        SourceContract.AssertOrder(frame,
            "private void ResetShadowPassTelemetry()",
            "_lastShadowRefits = default;",
            "private void RecordSunShadowPass(",
            "refitCauses[i] = ShadowRefitTelemetry.Classify(",
            "if (_lastShadowReferenceExtentChanged || captureSunChanged || diagnosticDefer)",
            "sceneCenter, poseKeys[i], contentKey, slices, refitCauses[i]",
            "cascadeDue[leastOverdue] = false;",
            "if (i == slicedCascade || cascadeDue[i])",
            "_lastShadowRefits.Record(i, i == slicedCascade ? build.Cause : refitCauses[i]);",
            "RecordShadowRefitSlice(cmd, i, terrainCasts, drawsClipmap, lastRadius)");
        var profiling = SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs");
        Assert.Contains("_lastShadowRefits.WriteTo(fields);", profiling, StringComparison.Ordinal);
        SourceContract.AssertOrder(profiling, "TryCollectCompleted(out var timings)",
            "timings.ShadowRefits.WriteTo(fields);", "RendererProfilerTrace.Event(\"gpu-frame\", fields);");
    }

    [Fact]
    public void ReferenceReplayReportsExactPostFilterDrawsAndInstances()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceRenderer12.cs");
        // Window ends at the caster census that follows the shadow replay (HasShadowCasters legitimately
        // returns true on its first caster: it answers a question, it submits nothing).
        var method = SourceContract.Extract(
            source, "public bool RenderShadowDepth(", "public bool HasShadowCasters(");

        SourceContract.AssertOrder(method,
            "LastShadowSubmittedDrawCount = 0;",
            "LastShadowSubmittedInstanceCount = 0;",
            "LastShadowReplayCompleted = false;",
            "var cascadeInstances = ShadowCascadeSubmissionPolicy.ClampInstanceCount(",
            "if (cascadeInstances <= 0)",
            "cmd.DrawIndexedInstanced",
            "LastShadowSubmittedDrawCount++;",
            "LastShadowSubmittedInstanceCount += cascadeInstances;",
            "LastShadowReplayCompleted = true;",
            "return LastShadowSubmittedDrawCount > 0;");
        Assert.DoesNotContain("return true;", method, StringComparison.Ordinal);
    }

    [Fact]
    public void FrameTelemetryResetsOnSkippedPassesAndRetainsEachCascadeSeparately()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var reset = SourceContract.Extract(
            frame, "private void ResetShadowPassTelemetry()", "private void RecordSunShadowPass(");
        var method = SourceContract.Extract(
            frame, "private void RecordSunShadowPass(", "private void RenderFrameD3D12(");

        SourceContract.AssertOrder(reset,
            "_lastShadowMode = ShadowPassMode.Skipped;",
            "Array.Clear(_lastShadowReferenceDrawsByCascade);",
            "Array.Clear(_lastShadowReferenceInstancesByCascade);",
            "Array.Clear(_lastShadowTerrainCellDrawsByCascade);");
        SourceContract.AssertOrder(method,
            "ResetShadowPassTelemetry();",
            "var terrainCasts = _showTerrain");
        Assert.True(SourceContract.CountOccurrences(frame, "ResetShadowPassTelemetry();") >= 2,
            "Both the live-frame gate and RecordSunShadowPass must clear stale telemetry.");

        // A near cascade replays twice (static cache, moving casters), so each replay adds its counts.
        Assert.Contains(
            "_lastShadowReferenceDrawsByCascade[i] += _references!.LastShadowSubmittedDrawCount;",
            frame, StringComparison.Ordinal);
        Assert.Contains(
            "_lastShadowReferenceInstancesByCascade[i] += _references.LastShadowSubmittedInstanceCount;",
            frame, StringComparison.Ordinal);
        Assert.Contains("AddShadowReplayTelemetry(i);", method, StringComparison.Ordinal);
        Assert.Contains(
            "referenceReplayCompleted = _references.LastShadowReplayCompleted;",
            method, StringComparison.Ordinal);
        Assert.Contains("_lastShadowTerrainCellDrawsByCascade[i] = terrainCellDraws;",
            method, StringComparison.Ordinal);
        Assert.Contains(
            "terrainReplayCompleted = _terrain!.LastShadowReplayCompleted;",
            method, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A cascade's PUBLISHED availability must stay a function of what was actually SUBMITTED:
    ///     <c>drewCascade</c> is the sole carrier, produced from the replays' post-filter draw counts
    ///     widened only by resident terrain cells (a whole replay's <c>drewStatic</c>, a static cache's
    ///     recorded fill plus the moving casters drawn over its copy, or a spread refit's finished slices),
    ///     and consumed unmodified by all three publication calls. A future edit that publishes a literal, or re-derives availability from
    ///     the captured batch list, reintroduces the 2026-08-13 defect where a cleared cascade was
    ///     advertised as populated.
    ///     <para>
    ///         ⚠ This pins SUBMISSION, which is NOT the same as RASTERIZATION, and the gap is a live
    ///         defect rather than a hypothetical: measured 2026-08-14 at the user's yaw-pair poses,
    ///         cascade 0 was published ENABLED (Params0.x = 1) after 24 reference draws and 4 terrain
    ///         cells were submitted, yet its map came back with <b>0 of 16,777,216 texels written</b> —
    ///         every submitted caster was clipped by the ortho box. Since <c>ShadowFactor</c> has no
    ///         fallback once a cascade's geometric test passes, that is a fully-lit hole. Do not read
    ///         this test as proof that an available cascade has content; it only proves availability
    ///         cannot be decoupled from submission behind our back.
    ///     </para>
    /// </summary>
    [Fact]
    public void CascadePublishedAvailabilityIsDerivedFromSubmittedWork()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var method = SourceContract.Extract(
            frame, "private void RecordSunShadowPass(", "private void RenderFrameD3D12(");

        SourceContract.AssertOrder(method,
            "var drewCascade = false;",
            "var drewStatic = _references.RenderShadowDepth(frustums[i], i, ShadowRefitCasterSet(i));",
            "terrainCellDraws = _terrain!.RenderShadowDepth(",
            "drewStatic |= terrainCellDraws > 0;",
            "_shadowMap.EndStaticCache(cmd, i, drewStatic,",
            "drewCascade = drewStatic;",
            "drewDynamic = _references.RenderShadowDepth(",
            "drewCascade = _shadowMap.StaticCacheHasDraws(i) || drewDynamic;",
            "drewCascade = build.Drew;",
            "cascadeHasDraws[i] = drewCascade;",
            "_shadowMap.SetCascadeAvailability(i, drewCascade);",
            "_shadowMap.PublishCascade(i, frustums[i], renderOrigin, drewCascade);",
            "_shadowMap.Publish(frustums, renderOrigin, cascadeHasDraws);");

        // The three producers above and the initial false, nothing else: no literal true, no other variable.
        Assert.Equal(4, SourceContract.CountOccurrences(method, "drewCascade ="));
        Assert.Equal(0, SourceContract.CountOccurrences(method, "drewCascade |="));
        Assert.DoesNotContain("drewCascade = true", method, StringComparison.Ordinal);

        // A spread refit's availability accumulates its slices' submitted draws and terrain cells.
        var slice = SourceContract.Extract(
            frame, "private bool RecordShadowRefitSlice(", "private void RecordSunShadowPass(");
        SourceContract.AssertOrder(slice,
            "var drew = _references!.RenderShadowDepth(build.Frustum, i, ShadowRefitCasterSet(i), slice);",
            "drew |= cells > 0;",
            "if (!build.Advance(drew, completed))",
            "_shadowMap.CompleteBackIntoStaticCache(cmd, i, build.Drew);");

        // Every availability publication passes that flag — never a literal or a second variable.
        Assert.Equal(
            SourceContract.CountOccurrences(method, "SetCascadeAvailability("),
            SourceContract.CountOccurrences(method, "SetCascadeAvailability(i, drewCascade)"));
        Assert.Equal(
            SourceContract.CountOccurrences(method, "PublishCascade("),
            SourceContract.CountOccurrences(
                method, "PublishCascade(i, frustums[i], renderOrigin, drewCascade)"));
    }

    /// <summary>
    ///     The terrain shadow gather must distinguish an AUTHORITATIVE zero (no terrain loaded, or no
    ///     resident cell in the cylinder) from a gather that could not RUN (ring allocation failed).
    ///     Its <c>int</c> return collapses all three into 0, so the host cannot tell an empty cascade
    ///     it may cache from a failed one it must retry — which is why that renderer's own
    ///     "the host ... retries" comment was never honoured.
    /// </summary>
    [Fact]
    public void TerrainShadowGatherDistinguishesAnAuthoritativeZeroFromAFailedRun()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "TerrainRenderer12.cs");
        var method = SourceContract.Extract(
            source, "public int RenderShadowDepth(Matrix4x4 lightViewProj",
            "private IEnumerable<(int gx, int gy)> EnumerateCellKeysInCylinder(");

        SourceContract.AssertOrder(method,
            "LastShadowReplayCompleted = false;",
            "LastShadowReplayCompleted = true;", // no terrain loaded at all — an authoritative zero
            "if (!_ringBuffer.TryAllocate(",
            "return 0; // the host disables this cleared cascade and retries",
            "LastShadowReplayCompleted = true;", // the gather ran to completion
            "return drawn;");

        // Exactly two authoritative sites: the ring-failure return BETWEEN them must not be one.
        Assert.Equal(2, SourceContract.CountOccurrences(method, "LastShadowReplayCompleted = true;"));
        Assert.Equal(1, SourceContract.CountOccurrences(method, "LastShadowReplayCompleted = false;"));
    }

    [Fact]
    public void CaptureLogsPostPassCascadeTruthAndProfilerExportsTheSameFields()
    {
        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        SourceContract.AssertOrder(capture,
            "[Capture] shadow state pass={0}",
            "RecordSunShadowPass(cmd, captureRenderOrigin, captureInputs.CameraPosition,",
            "[Capture] shadow result pass={0}");
        Assert.Contains("refDraws=[{4}] refInstances=[{5}] terrainCells=[{6}]", capture,
            StringComparison.Ordinal);
        Assert.Contains("animatedLeaves={7} animatedMeshes={8}", capture, StringComparison.Ordinal);

        var profiling = SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs");
        foreach (var field in new[]
                 {
                     "shadowCapturedBatchCount",
                     "shadowReferenceDrawsByCascade",
                     "shadowReferenceInstancesByCascade",
                     "shadowTerrainCellDrawsByCascade"
                 })
        {
            Assert.Contains($"fields[\"{field}\"]", profiling, StringComparison.Ordinal);
        }
    }
}
