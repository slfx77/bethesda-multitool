using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Pins the GPU and renderer side of persistent constants for static transparent draws: the paths that must
///     turn the feature off, the direct draw that follows a refused append, the clears that drop submesh
///     references, and the deferred retirement of a replaced persistent buffer.
/// </summary>
public sealed class BlendedStaticConstantsSourceContractTests
{
    private static string D3D12Source(string fileName)
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", fileName);
    }

    private static string Compact(string source)
    {
        return string.Concat(source.Where(static character => !char.IsWhiteSpace(character)));
    }

    /// <summary>
    ///     The heatmap and the blend trace rewrite or skip per-draw data, so they keep every draw dynamic. Every
    ///     transparent pass asks for the static path, so a capture draws with the same code as the live view.
    /// </summary>
    [Fact]
    public void PassTurnsTheStaticPathOffForHeatmapAndBlendTraceAndIsAskedByEveryCall()
    {
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var begin = SourceContract.Extract(renderer, "private bool BeginBlendedStaticPass(",
            "private void ClassifyBlendedStaticDraw(");
        SourceContract.AssertOrderIgnoringWhitespace(begin,
            "_blendedStatic is not null && !_frameHeatmapActive && BlendTraceFormId == 0 &&",
            "_blendedStatic.BeginPass(frameIndex, _publishedBatchSet);");

        var statics = D3D12Source("BlendedStaticConstants12.cs");
        var pass = SourceContract.Extract(statics, "internal bool BeginPass(", "internal bool HasSlot(");
        SourceContract.AssertOrderIgnoringWhitespace(pass,
            "if (!recorder.IsRecording || frameIndex != recorder.FrameIndex)",
            "return false;",
            "if (usedInRecording && (!_originKnown[frameSlot] || !SameOrigin(_origins[frameSlot], origin)))",
            "return false;",
            "indirect.TryPrepareStaticConstants(",
            "_slots.ForgetFrameSlot(frameSlot);",
            "PatchOrigin(frameSlot, cpuBase, origin);");

        // No call opts in or out: the inline call in Render (captures, exports, the top-down map) and the
        // deferred calls of the live view all reach the same test.
        Assert.DoesNotContain("staticConstantsAllowed", renderer, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(Compact(renderer), "BeginBlendedStaticPass(frameIndex);"));

        var blended = SourceContract.Extract(renderer, "private void DrawBlended(", "private void DrawDepthWritingBlend(");
        SourceContract.AssertOrderIgnoringWhitespace(blended,
            "var staticPass = BeginBlendedStaticPass(frameIndex);",
            "var staticClasses = staticPass ? _blendedStatic!.Classes : null;",
            "sortKeys[i] = BlendedDrawDepthOrder.Pack(depth, drawIndex);",
            "ClassifyBlendedStaticDraw(drawIndex, in draw, ref staticBlendPass);",
            "BlendedDrawDepthOrder.Sort(",
            "staticClasses);",
            "Array.Clear(reservations, 0, firstSelected);",
            "for (var i = staticPass ? 0 : firstSelected; i < count; i++)",
            "interleave.MayDrawAtOrBeyond(drawDepth)",
            "interleave.DrainDownTo(drawDepth)",
            "DrawBlendedStaticSubmesh(",
            "LastStats.ReferenceSceneDepthBlendedDraws++;",
            "DrawBlendedSubmesh(");
        var depthWriting = SourceContract.Extract(renderer, "private void DrawDepthWritingBlend(",
            "private int ReserveNearestBlendedDrawConstants(");
        Assert.DoesNotContain("BlendedStatic", depthWriting, StringComparison.Ordinal);
    }

    /// <summary>A current draw whose append is refused is flushed and drawn directly from its block.</summary>
    [Fact]
    public void RefusedAppendIsFollowedByADirectDrawWithThePersistentAddress()
    {
        var statics = D3D12Source("BlendedStaticConstants12.cs");
        var current = SourceContract.Extract(statics, "internal void DrawCurrent(",
            "internal GpuRingBuffer12.RingAllocation BeginRewrite(");
        SourceContract.AssertOrder(current,
            "command.PerDrawCbAddress = _gpuBase + ((ulong)slot * BlockBytes);",
            "if (!indirect.TryAppend(cmd, pso, in command, ref currentPso))",
            "indirect.Flush(cmd, ref currentPso);",
            "cmd.SetPipelineState(pso);",
            "cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, command.PerDrawCbAddress);",
            "cmd.IASetVertexBuffers(0, command.VertexBufferView);",
            "cmd.IASetIndexBuffer(command.IndexBufferView);",
            "cmd.DrawIndexedInstanced(command.Draw.IndexCountPerInstance, 1, 0, 0, 0);");

        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var draw = SourceContract.Extract(renderer, "private bool DrawBlendedStaticSubmesh(",
            "private int SelectBlendedDrawIndices(");
        SourceContract.AssertOrder(draw,
            "if (staticClass == BlendedStaticConstants12.Current)",
            "statics.DrawCurrent(cmd, drawIndex, ref currentPso);",
            "LastStats.ReferenceBlendedDraws++;",
            "if (draw.Submesh.OwnerMesh is { IsDisposed: true })",
            "var block = statics.BeginRewrite(drawIndex, out var pso);",
            "DrawBlendedSubmesh(cmd, frameIndex, in draw, pso, block, sceneDepthSampled, ref currentPso);",
            "statics.EndRewrite(drawIndex, in draw);");

        // Lanes come from the one function the per-pass cache also calls.
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "material = BuildBlendedMaterialLanes(in draw);"));
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "var lanes = BuildBlendedMaterialLanes(in draw);"));
        Assert.DoesNotContain("ResolveEnvMapState(", statics, StringComparison.Ordinal);
        Assert.DoesNotContain("StartTiming()", SourceContract.Extract(
            renderer, "private void DrawBlendedSubmesh(", "private void UpdateLiveParticleFrames("),
            StringComparison.Ordinal);
    }

    /// <summary>Every site that clears the published list or disposes the renderer drops both tables.</summary>
    [Fact]
    public void ClearSitesClearBothTables()
    {
        var statics = D3D12Source("BlendedStaticConstants12.cs");
        var clear = SourceContract.Extract(statics, "internal void Clear()", "\n    }\n");
        // A clear grows the table generation, which voids every reservation begun before it.
        SourceContract.AssertOrder(clear,
            "_slots.Clear();", "_materials.Clear();", "_tableGeneration++;", "AdvancePublication();");

        var renderer = D3D12Source("ReferenceRenderer12.cs");
        Assert.Contains("private void ClearBlendedStaticConstants() => _blendedStatic?.Clear();", renderer,
            StringComparison.Ordinal);
        var eviction = SourceContract.Extract(renderer, "private void ClearPublishedBatchSnapshotAfterEviction()",
            "\n    }\n");
        SourceContract.AssertOrder(eviction, "_publishedBatchSet.ClearBlendedDraws();", "ClearBlendedStaticConstants();");
        var residency = SourceContract.Extract(renderer, "private void ReleaseBatchResidency()", "\n    }\n");
        SourceContract.AssertOrder(residency, "_publishedBatchSet.ClearBlendedDraws();", "ClearBlendedStaticConstants();");
        var dispose = SourceContract.Extract(renderer, "public void Dispose()", "\n    }\n");
        SourceContract.AssertOrder(dispose,
            "retired.Add(ReleaseBatchResidency,",
            "retired.Add(ClearBlendedStaticConstants, \"reference transparent static constants\");",
            "retired.Add(_blendedIndirect, \"reference transparent indirect upload\", stage: 1);");
        Assert.Equal(3, SourceContract.CountOccurrences(dispose, "stage: 1"));

        var publish = SourceContract.Extract(renderer, "private void PublishBatchBuild(",
            "private void ClearPublishedBatchSnapshotAfterEviction()");
        SourceContract.AssertOrder(publish, "_publishedBatchSet = state.Target;", "_blendedStatic?.AdvancePublication();");
        // A publication only advances the ordinal: the reservation is committed by the first pass after it.
        Assert.DoesNotContain("Reserve", publish, StringComparison.Ordinal);
        Assert.DoesNotContain("AssignSlots", publish, StringComparison.Ordinal);

        var batchSet = D3D12Source("ReferenceBatchSet.cs");
        var clearDraws = SourceContract.Extract(batchSet, "public void ClearBlendedDraws()", "\n    }\n");
        Assert.Contains("BlendedStaticPublication = 0;", clearDraws, StringComparison.Ordinal);
        Assert.Contains("BlendedStaticReservation = default;", clearDraws, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A staged build reserves in its last phase and a reservation never frees; the only commit, the only
    ///     place where slots are freed, runs at the first pass after a publication, behind the guard against
    ///     reassignment under recorded commands, and falls back to the whole assignment when the ticket is void.
    /// </summary>
    [Fact]
    public void AReservationNeverFreesAndOnlyTheFirstPassAfterAPublicationCommits()
    {
        var statics = D3D12Source("BlendedStaticConstants12.cs");
        var pass = SourceContract.Extract(statics, "internal bool BeginPass(", "internal bool HasSlot(");
        SourceContract.AssertOrderIgnoringWhitespace(pass,
            "if (batch.BlendedStaticPublication != _publication)",
            "if (usedInRecording)",
            "return false;",
            "if (!TryCommitReservation(batch))",
            "AssignSlots(batch);");

        var reserve = SourceContract.Extract(statics, "internal int Reserve(", "private bool TryCommitReservation(");
        Assert.DoesNotContain("EndAssignment", reserve, StringComparison.Ordinal);
        Assert.DoesNotContain("_commits", reserve, StringComparison.Ordinal);
        Assert.DoesNotContain("_publication", reserve, StringComparison.Ordinal);
        Assert.DoesNotContain("SetStamp", reserve, StringComparison.Ordinal);

        var commit = SourceContract.Extract(statics, "private void Commit(", "private void AssignSlots(");
        SourceContract.AssertOrder(commit,
            "_slots.EndAssignment();",
            "_materials.EndAssignment();",
            "_commits++;",
            "batch.BlendedStaticPublication = _publication;");
        Assert.Equal(2, SourceContract.CountOccurrences(statics, "EndAssignment();"));

        var tryCommit = SourceContract.Extract(statics, "private bool TryCommitReservation(", "private void Commit(");
        Assert.Contains("BlendedStaticConstantsPolicy.ResolveCommit(", tryCommit, StringComparison.Ordinal);

        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var advance = SourceContract.Extract(renderer, "private BatchBuildAdvanceResult AdvanceBatchBuild(",
            "private BatchMeshSnapshot ResolveBatchMesh(");
        SourceContract.AssertOrder(advance,
            "case BatchBuildPhase.CascadeSort:",
            "state.Phase = BatchBuildPhase.BlendedStatics;",
            "case BatchBuildPhase.BlendedStatics:",
            "statics.BeginReservation(state.Target);",
            "statics.Reserve(",
            "statics.TryEndReservation(",
            "case BatchBuildPhase.Complete:");
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "BeginReservation("));
    }

    /// <summary>
    ///     The build places every transparent draw through the helper the refresh uses, and a recorded mesh bound
    ///     is never removed, so a publication refreshes only the moving draws, and all of them only when a recorded
    ///     bound changed while the set was staged. The moving set is exactly the camera- and clock-dependent one.
    /// </summary>
    [Fact]
    public void APublicationRefreshesTheMovingDrawsUnlessARecordedBoundChanged()
    {
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var publish = SourceContract.Extract(renderer, "private void PublishBatchBuild(",
            "private void ClearPublishedBatchSnapshotAfterEviction()");
        Assert.Contains("refreshAll: state.MeshBoundsChangeGeneration != _meshBoundsChangeGeneration", publish,
            StringComparison.Ordinal);

        var resolve = SourceContract.Extract(renderer, "private BatchMeshSnapshot ResolveBatchMesh(",
            "private static void AddMeshSnapshotToFingerprint(");
        SourceContract.AssertOrder(resolve,
            "if (!hadBounds || bounds.Min != mesh.LocalBoundsMin || bounds.Max != mesh.LocalBoundsMax)",
            "if (hadBounds)",
            "_meshBoundsChangeGeneration++;",
            "_meshBoundsVersion++;");

        var start = SourceContract.Extract(renderer, "private BatchBuildState StartBatchBuild(",
            "private bool BatchBuildMatchesCurrent(");
        Assert.Contains("MeshBoundsChangeGeneration = _meshBoundsChangeGeneration", start, StringComparison.Ordinal);

        Assert.Equal(3, SourceContract.CountOccurrences(renderer, "ResolveBlendedPlacement("));
        var main = SourceContract.Extract(renderer, "private void ProcessMainBatchReference(",
            "private void TraceReferenceTextureOverrides(");
        Assert.Equal(1, SourceContract.CountOccurrences(main, "ResolveBlendedPlacement("));
        var refresh = SourceContract.Extract(renderer, "private void RefreshBlendedDrawList(",
            "private Matrix4x4 ApplyRigidNodeAnimation(");
        Assert.Equal(1, SourceContract.CountOccurrences(refresh, "ResolveBlendedPlacement("));
        var placement = SourceContract.Extract(renderer,
            "private (Matrix4x4 World, float CenterZ, float Radius, float MaxZ, float MinZ, Vector2 CenterXY)",
            "private void RefreshBlendedDraws(");
        Assert.Equal(2, SourceContract.CountOccurrences(renderer, "BuildBillboardWorld("));
        Assert.Contains("private static Matrix4x4 BuildBillboardWorld(", renderer, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(placement, "BuildBillboardWorld("));

        // The proof that a non-moving draw needs no refresh needs records that are never removed.
        Assert.DoesNotContain("_meshLocalBounds.Remove(", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("_meshLocalBounds.Clear(", renderer, StringComparison.Ordinal);

        var batchSet = D3D12Source("ReferenceBatchSet.cs");
        var add = SourceContract.Extract(batchSet, "public void AddBlendedDraw(", "\n    }\n");
        Assert.Contains(
            "if (submesh.IsBillboard || submesh.RigidNodeAnimation is not null || submesh.PhysicsLiteSway is not null)",
            add, StringComparison.Ordinal);
    }

    /// <summary>Recorded commands may still read a replaced buffer, so it retires after the frame.</summary>
    [Fact]
    public void PersistentBufferIsRetiredAfterTheCurrentFrame()
    {
        var submission = D3D12Source("BlendedIndirectSubmission12.cs");
        Assert.DoesNotContain("GpuRingBuffer12", submission, StringComparison.Ordinal);
        var prepare = SourceContract.Extract(submission, "internal bool TryPrepareStaticConstants(",
            "public void Dispose()");
        SourceContract.AssertOrder(prepare,
            "!recorder.IsRecording",
            "var slot = recorder.FrameIndex;",
            "blocks = checked(blocks * 2);",
            "RetireStaticSlot(slot);",
            "gpu.Device.CreateCommittedResource<ID3D12Resource>(",
            "_staticBuffers[slot] = buffer;",
            "GpuFixedFootprintTracker12.NonLocalInstance.Add(",
            "buffer.Map(0, &pointer).CheckError();",
            "catch (Exception error) when (BlendedIndirectAllocationPolicy.CanFallback(error))",
            "ReleaseStaticSlot(slot);",
            "replaced = true;");
        Assert.Contains("StaticInitialBlocks = 4096;", submission, StringComparison.Ordinal);

        var retire = SourceContract.Extract(submission, "private void RetireStaticSlot(int slot)",
            "private void ReleaseStaticSlot(int slot)");
        SourceContract.AssertOrder(retire,
            "recorder.EnqueueDisposeAfterCurrentFrame(new RetiredStaticBuffer(",
            "_staticBuffers[slot] = null;",
            "_staticFootprints[slot] = null;");
        Assert.DoesNotContain(".Dispose();", retire, StringComparison.Ordinal);

        var dispose = SourceContract.Extract(submission, "public void Dispose()", "private void RetireStaticSlot(");
        SourceContract.AssertOrder(dispose,
            "_retiredResources.Add(() => ReleaseStaticSlot(slot), \"transparent static constant slot\");",
            "_retiredResources.Add(_staticFootprints[slot], \"transparent static constant accounting\", stage: 1);");
    }
}
