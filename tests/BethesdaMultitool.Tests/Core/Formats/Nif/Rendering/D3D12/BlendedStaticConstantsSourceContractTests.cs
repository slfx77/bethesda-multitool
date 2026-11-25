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
            "_blendedStatic.BeginPass(frameIndex, _publishedBatchSet, _stagingBatchSet);");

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
        // A clear grows the table generation, so no set assigned before it is a hint source afterwards.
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

        var batchSet = D3D12Source("ReferenceBatchSet.cs");
        var clearDraws = SourceContract.Extract(batchSet, "public void ClearBlendedDraws()", "\n    }\n");
        Assert.Contains("BlendedStaticPublication = 0;", clearDraws, StringComparison.Ordinal);
        Assert.Contains("BlendedStaticAssignedAt = default;", clearDraws, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The first pass after a publication copies a slot and a material entry from the set the publication
    ///     replaced only for a draw with the same identity, and only while that set is unchanged since its own
    ///     assignment at most two assignments back. Pins every premise of the lemma that makes the copy exact: the
    ///     stamp is checked and written around the assignment, both tables count assignments together, a clear
    ///     voids every stamp, the static class reads only immutable facts, nothing writes an identity field of a
    ///     listed draw, and the compare and the lookup build the identity in one place.
    /// </summary>
    [Fact]
    public void AHintedAssignmentCopiesOnlyFromAnUnchangedDrawnSet()
    {
        var statics = D3D12Source("BlendedStaticConstants12.cs");
        var assign = SourceContract.Extract(statics, "private void AssignSlots(",
            "internal static bool IsStaticClass(");
        SourceContract.AssertOrderIgnoringWhitespace(assign,
            "_slots.BeginAssignment();",
            "_materials.BeginAssignment();",
            "BlendedStaticConstantsPolicy.CanHintFrom(",
            "AssignmentsKept",
            "BlendedStaticAssignment.Run(",
            "_slots.EndAssignment();",
            "_materials.EndAssignment();",
            "batch.BlendedStaticPublication = _publication;",
            "batch.BlendedStaticAssignedAt = new BlendedStaticAssignmentStamp(" +
            "_slots.Assignment, _tableGeneration, count);");
        SourceContract.AssertContainsIgnoringWhitespace("!ReferenceEquals(previous, batch)", assign);
        Assert.Equal(2, SourceContract.CountOccurrences(statics, "BeginAssignment();"));
        Assert.Equal(2, SourceContract.CountOccurrences(statics, "EndAssignment();"));
        Assert.Equal(1, SourceContract.CountOccurrences(statics, "_tableGeneration++;"));
        var clear = SourceContract.Extract(statics, "internal void Clear()", "\n    }\n");
        Assert.Contains("_tableGeneration++;", clear, StringComparison.Ordinal);

        // The static class is a function of the submesh object and the grass flag, and the submesh's facts are
        // init-only on a sealed class.
        var staticClass = SourceContract.Extract(statics, "internal static bool IsStaticClass(", "\n    }\n");
        Assert.Contains("IsGrass: draw.IsGrass,", staticClass, StringComparison.Ordinal);
        Assert.Equal(
            SourceContract.CountOccurrences(staticClass, "draw.Submesh")
            + SourceContract.CountOccurrences(staticClass, "draw.IsGrass"),
            SourceContract.CountOccurrences(staticClass, "draw."));
        var submesh = D3D12Source("CachedSubmesh12.cs");
        Assert.Contains("internal sealed class CachedSubmesh12", submesh, StringComparison.Ordinal);
        foreach (var fact in new[]
                 {
                     "public required bool IsBillboard { get; init; }",
                     "public NifRigidNodeAnimation? RigidNodeAnimation { get; init; }",
                     "public PhysicsLiteSwayDescriptor? PhysicsLiteSway { get; init; }",
                     "public NifMaterialAlphaController? MaterialAlphaController { get; init; }",
                     "public bool IsTallGrass { get; init; }",
                     "public LiveParticleOwner12? LiveParticles { get; init; }",
                     "public Vector3[]? ParticleCenters { get; init; }",
                     "public NifFlipbook? Flipbook { get; init; }",
                     "public GpuTextureCache12.Entry[]? FlipFrames { get; init; }",
                     "public bool IsLeafBillboard { get; init; }",
                     "public NifSoftParticleSettings SoftParticle { get; init; }",
                     "public BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning.NifSubmeshSkin? Skin " +
                     "{ get; init; }",
                 })
        {
            Assert.Contains(fact, submesh, StringComparison.Ordinal);
        }

        // EffectiveParticleCenters differs from ParticleCenters only with live particles, a fact of its own.
        SourceContract.AssertContainsIgnoringWhitespace(
            "public Vector3[]? EffectiveParticleCenters => LiveParticles is { HasLiveFrame: true } live " +
            "? live.ParticleCenters : ParticleCenters;",
            submesh);

        // A listed draw's identity fields are written only when the draw is added; the refresh rewrites placement.
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var refresh = SourceContract.Extract(renderer, "private void RefreshBlendedDrawList(",
            "private Matrix4x4 ApplyRigidNodeAnimation(");
        // The draw is written once, by the with expression, whose initializer sets placement fields only (a local
        // such as sampledSourceWorld would match "SourceWorld =" too, so the initializer is read alone).
        Assert.Contains("draw = draw with", refresh, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(refresh, "draw = "));
        Assert.DoesNotContain("new BlendedReferenceDraw(", refresh, StringComparison.Ordinal);
        var initializer = SourceContract.Extract(refresh, "draw = draw with", "};");
        foreach (var field in new[]
                 {
                     "SourceWorld =", "Submesh =", "PhysicsLiteSeed =", "ExternalEmittanceFormId =", "AlphaState =",
                     "RenderState =", "IsGrass =",
                 })
        {
            Assert.DoesNotContain(field, initializer, StringComparison.Ordinal);
        }

        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "ref var draw = ref span["));
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "AddBlendedDraw("));
        var main = SourceContract.Extract(renderer, "private void ProcessMainBatchReference(",
            "private void TraceReferenceTextureOverrides(");
        Assert.Contains("AddBlendedDraw(", main, StringComparison.Ordinal);

        // One place builds the identity, so the hinted compare and the lookup cannot disagree on it.
        var root = SourceContract.RepoRoot;
        var identities = SourceContract.ProductionSourcePaths
            .Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(static path => !path.Contains("/bin/", StringComparison.Ordinal) &&
                                  !path.Contains("/obj/", StringComparison.Ordinal))
            .Sum(path => SourceContract.CountOccurrences(
                SourceContract.ReadSourceFile(Path.Combine(root, path)), "new BlendedStaticDrawIdentity("));
        Assert.Equal(1, identities);
        var draws = D3D12Source("ReferenceBlendedStaticDraws.cs");
        Assert.Contains("new BlendedStaticDrawIdentity(", draws, StringComparison.Ordinal);
        Assert.DoesNotContain("new BlendedStaticDrawIdentity(", statics, StringComparison.Ordinal);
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
