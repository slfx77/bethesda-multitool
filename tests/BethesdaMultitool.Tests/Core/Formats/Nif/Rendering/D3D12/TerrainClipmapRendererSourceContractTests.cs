using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Pins the Fallout 76 ground renderer's frame order, pass lists and draw (FO76-CLIPMAP-DRAW K2; design r2 3.1,
///     4.1, 5.7; addendum of November 15, B6, B9 and F1; part B C4; part C R2 to R4).
///     <para>
///         A source-contract test, which the repo treats as a last resort, justified on the stated exception:
///         <c>TerrainClipmapRenderer12</c> is <c>#if WINDOWS_GUI</c> D3D12 command recording (a recorder, a ring
///         buffer, root bindings, pipeline states and a live command list) that the cross-platform test TFM cannot
///         compile or run, and every defect pinned here compiles and draws silently wrong ground. What can run headless
///         runs for real elsewhere: the residency's release and switch rules (<c>TerrainClipmapResidencyTests</c>),
///         the width plan's order (the same file), the choice of the frame's set and the policies
///         (<c>TerrainClipmapViewPolicyTests</c>), the cut (<c>TerrainClipmapViewCutTests</c>), the band data
///         (<c>TerrainClipmapLevelDataTests</c>) and the store's admission, staging and retirement on WARP
///         (<c>GpuTerrainClipmapStoreTests</c>). These pins hold only the calls between them that the renderer makes.
///     </para>
/// </summary>
public sealed class TerrainClipmapRendererSourceContractTests
{
    // Calls that refill, create or plan: only the live Update (and the helpers it alone calls) may make them (B6.4).
    private static readonly string[] RefillCalls =
    [
        "Update(",
        "RunResidency(",
        "AdvanceWidths(",
        "TryStageBand(",
        "StageWorldUploads(",
        ".Plan(",
        ".Release(",
        "TryCreateSet(",
        "ReadBand("
    ];

    // Native work the renderer never does itself: the store owns every resource and every copy (B1.1, B3.1).
    private static readonly string[] NativeCreations =
    [
        "CreateCommittedResource",
        "CreatePlacedResource",
        "CopyTextureRegion",
        "CopyBufferRegion",
        "GpuMeshBufferFactory12",
        "GpuTerrainStagingRing12",
        "GpuTerrainArena12",
        ".Map("
    ];

    private static string Renderer => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "TerrainClipmapRenderer12.cs");

    private static string UpdateBody => SourceContract.Extract(
        Renderer, "public void Update(Vector2 cameraXY", "public void PrepareLivePass(");

    private static string RunResidencyBody => SourceContract.Extract(
        Renderer, "private int RunResidency(", "private bool AdvanceWidths(");

    private static string PrepareLivePassBody => SourceContract.Extract(
        Renderer, "public void PrepareLivePass(", "public int Render(Matrix4x4 viewProj");

    private static string RenderBody => SourceContract.Extract(
        Renderer, "public int Render(Matrix4x4 viewProj", "public int RenderCapture(");

    private static string RenderCaptureBody => SourceContract.Extract(
        Renderer, "public int RenderCapture(", "public int RenderMirror(");

    private static string RenderMirrorBody => SourceContract.Extract(
        Renderer, "public int RenderMirror(", "public int RenderShadowDepth(");

    private static string RenderShadowDepthBody => SourceContract.Extract(
        Renderer, "public int RenderShadowDepth(", "public int LevelsPendingFor(");

    private static string TryCutBody => SourceContract.Extract(
        Renderer, "private bool TryCut(", "private int DrawPass(");

    private static string DrawPassBody => SourceContract.Extract(
        Renderer, "private int DrawPass(", "private void WriteDrawBlock(");

    private static string WriteDrawBlockBody => SourceContract.Extract(
        Renderer, "private void WriteDrawBlock(", "private TerrainClipmapTextureEntries<GpuTextureCache12.Entry>");

    /// <summary>
    ///     F1 and part C R3: the live Update returns retired memory and publishes this frame's hold before the store
    ///     stages anything, stages the world's own uploads before any band, runs the game-width residency first (it
    ///     takes the ring bytes it needs), then the width plan, then the wider and the candidate residencies, and only
    ///     then chooses the frame's set. Near misses: a band staged under the previous frame's policy (the hold
    ///     published after the copies); a wider residency run first, which leaves the game-width fallback stale; a set
    ///     chosen before this frame's switches.
    /// </summary>
    [Fact]
    public void Update_PublishesTheHoldFirst_ThenRunsTheGameWidthSetBeforeTheWiderOnes()
    {
        SourceContract.AssertOrderIgnoringWhitespace(
            UpdateBody,
            "ReleaseRetiredGeometry();",
            "_store.SetLiveMemoryAdmission(liveMemoryPolicy, liveMemoryPolicy && liveMemoryGrowthBlocked);",
            "if (_store.StageWorldUploads(cmd))",
            "uploads += RunResidency(cmd, _game);",
            "growthHeld = AdvanceWidths();",
            "uploads += RunResidency(cmd, wider);",
            "uploads += RunResidency(cmd, candidate);",
            "ChooseSet();");
        Assert.Equal(3, SourceContract.CountOccurrences(UpdateBody, "RunResidency(cmd,"));
        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "_store.StageWorldUploads("));
    }

    /// <summary>
    ///     Part C R2: each residency plans, is released with the bytes the store's ring can still serve, copies its
    ///     released bands (read, staged by the store, applied, completed) and switches before anything is drawn. A
    ///     reservation the ring refuses stops the copies (the residency hides that level): no log, no failure, no
    ///     other staging. Near misses: a band completed before its copy is recorded (the level switches over a texel
    ///     the GPU never received); a full ring turned into an error; a switch skipped in a frame without copies (a
    ///     first generation would never be drawn).
    /// </summary>
    [Fact]
    public void RunResidency_PlansReleasesCopiesAndSwitches_AndAFullRingOnlyStopsTheCopies()
    {
        SourceContract.AssertOrderIgnoringWhitespace(
            RunResidencyBody,
            "residency.Plan(_cameraX, _cameraY)",
            "residency.Release(_store.ReservableBytes);",
            "while (residency.TryPeekBand(out var band))",
            "levelData.ReadBand(_btd!, band.TexelX, band.TexelY, band.Width, band.Height, _bandData);",
            "if (!_store.TryStageBand(cmd, state.Set, band, _bandData))",
            "break;",
            "levelData.Apply(_bandData);",
            "residency.CompleteBand();",
            "if (residency.TrySwitch())");
        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "_store.TryStageBand("));

        var refused = SourceContract.Extract(RunResidencyBody, "if (!_store.TryStageBand(", "levelData.Apply(");
        Assert.DoesNotContain("Log.", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("throw", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("_failed", Renderer, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Addendum B1.1, B3.1 and F1: the renderer creates no native resource and records no copy; the store does
    ///     both. Near misses: a texture or a staging buffer created here, outside the store's admission and charges; a
    ///     transient upload under a hold.
    /// </summary>
    [Fact]
    public void TheRendererCreatesNoNativeResourceAndRecordsNoCopy()
    {
        var renderer = Renderer;
        foreach (var creation in NativeCreations)
        {
            Assert.DoesNotContain(creation, renderer, StringComparison.Ordinal);
        }

        Assert.Contains("_store = new GpuTerrainClipmapStore12(gpu, cbvSrvUavHeap, deletionQueue);", renderer,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Addendum B6.4 and F1: the capture, the mirror, the shadow pass and the live draw never refill, plan,
    ///     release, read, create or stage: only the live Update records copies. Near miss: a capture that refills
    ///     (no upload list is open there, and the gate has already waited for the capture camera's levels).
    /// </summary>
    [Fact]
    public void NoPassButTheLiveUpdateRefills()
    {
        string[] passes =
        [
            PrepareLivePassBody,
            RenderBody,
            RenderCaptureBody,
            RenderMirrorBody,
            RenderShadowDepthBody,
            DrawPassBody,
            WriteDrawBlockBody
        ];
        foreach (var pass in passes)
        {
            foreach (var call in RefillCalls)
            {
                Assert.DoesNotContain(call, pass, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     Design 9.2 and F1: the instance lists come from <c>TerrainClipmapViewCut.Cut</c> and nothing else, written
    ///     in one place into the store's list of the pass and frame slot, and the draw binds that same list. Near
    ///     misses: a list filled by hand (another rule than the game's cut); a draw binding another pass's list.
    /// </summary>
    [Fact]
    public void TheListsComeFromTheViewCutOnly_AndEachDrawBindsItsOwnPassList()
    {
        var renderer = Renderer;
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "TerrainClipmapViewCut.Cut("));
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "ListEntries("));
        Assert.DoesNotContain("TerrainClipmapViewCut.Pack(", renderer, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "cut = TerrainClipmapViewCut.Cut(frame, outline, state.Set.ListEntries(pass, _recorder.FrameIndex));",
            TryCutBody);
        SourceContract.AssertContainsIgnoringWhitespace(
            "cmd.SetGraphicsRootShaderResourceView((uint)GpuRootSignature12.Slots.ReferenceInstanceSrv," +
            "state.Set.ListGpuAddress(pass, frameIndex));",
            DrawPassBody);
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "ListGpuAddress("));
    }

    /// <summary>
    ///     R2-30: every pass cuts with its OWN camera, aspect and far plane into its OWN list: the live pass and the
    ///     captures with their camera, the mirror with the camera reflected about the water plane, the shadow pass
    ///     with no outline (ring and clamp only). Near misses: the capture given the live frame's list or aspect (a
    ///     4:3 capture of a 16:9 window drops ground at its sides); the mirror cut with the unmirrored camera.
    /// </summary>
    [Fact]
    public void EveryPassCutsWithItsOwnCameraAspectAndFarIntoItsOwnList()
    {
        const string ownOutline =
            "BuildOutline(camera.Position, camera.Forward, camera.Up, camera.Right, camera.FovYRadians, aspect, " +
            "farPlane);";
        SourceContract.AssertContainsIgnoringWhitespace(ownOutline, PrepareLivePassBody);
        SourceContract.AssertContainsIgnoringWhitespace(
            "TryCut(GpuTerrainClipmapPass.LiveColor, state, frame, outline, out var cut)", PrepareLivePassBody);

        SourceContract.AssertContainsIgnoringWhitespace(ownOutline, RenderCaptureBody);
        SourceContract.AssertOrderIgnoringWhitespace(
            RenderCaptureBody,
            "var pass = profilerCapture ? GpuTerrainClipmapPass.ProfilerCapture : GpuTerrainClipmapPass.GuiCapture;",
            "TryCut(pass, state, frame, outline, out var cut)",
            "DrawPass(pass, state, frame, cut.Written, viewProj, renderOrigin, _colorPso);");

        SourceContract.AssertOrderIgnoringWhitespace(
            RenderMirrorBody,
            "var mirroredPosition = new Vector3(position.X, position.Y, (2f * mirrorPlaneHeight) - position.Z);",
            "var mirroredForward = new Vector3(forward.X, forward.Y, -forward.Z);",
            "var mirroredUp = new Vector3(up.X, up.Y, -up.Z);",
            "BuildOutline(mirroredPosition, mirroredForward, mirroredUp, camera.Right, camera.FovYRadians, aspect, " +
            "farPlane);",
            "TryCut(GpuTerrainClipmapPass.Mirror, state, frame, outline, out var cut)",
            "DrawPass(GpuTerrainClipmapPass.Mirror, state, frame, cut.Written, mirrorViewProj, renderOrigin, " +
            "_mirrorPso);");

        SourceContract.AssertOrderIgnoringWhitespace(
            RenderShadowDepthBody,
            "TryCut(GpuTerrainClipmapPass.Shadow, state, frame, null, out var cut)",
            "DrawPass(GpuTerrainClipmapPass.Shadow, state, frame, cut.Written, lightViewProj, renderOrigin, " +
            "_shadowPso);");
    }

    /// <summary>
    ///     Part C R3: the frame's one set is chosen in one place by the tested policy, and every pass (live, capture,
    ///     mirror, shadow) draws that choice and no other set. Near misses: a pass drawing the game-width set while the
    ///     color pass drew the wider one (shadows and reflections of another ground); a second rule for the choice.
    /// </summary>
    [Fact]
    public void EveryPassDrawsTheSetTheLiveFrameChose()
    {
        var renderer = Renderer;
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "TerrainClipmapViewPolicy.DrawsWiderSet("));
        string[] passes = [PrepareLivePassBody, RenderCaptureBody, RenderMirrorBody, RenderShadowDepthBody];
        foreach (var pass in passes)
        {
            Assert.Contains("TryGetDrawable(out var state)", pass, StringComparison.Ordinal);
            Assert.DoesNotContain("_game", pass, StringComparison.Ordinal);
            Assert.DoesNotContain("_wider", pass, StringComparison.Ordinal);
            Assert.DoesNotContain("_candidate", pass, StringComparison.Ordinal);
        }

        SourceContract.AssertContainsIgnoringWhitespace(
            "state = _liveChoice!;", SourceContract.Extract(renderer, "private bool TryGetDrawable(", "}"));
    }

    /// <summary>
    ///     Part C R4 and FO76-GROUND-SEAMS D1: a level's seam comes from the next DRAWN coarser level of the frame
    ///     being drawn, never "level + 1", its finer link from <c>TerrainClipmapFrame.FinerClipLevel</c> (tested for
    ///     real in <c>TerrainClipmapFinerClipTests</c>), and the block is written by the factory in the shaders'
    ///     layout. Near misses: level + 1 while a level is hidden or absent at a wider level 0 (a seam sampling a
    ///     texture that holds nothing of that window); the previous drawn level written as the link for every level
    ///     (every coarser level clipped the finer window by its pixel centers, the dotted level edges).
    /// </summary>
    [Fact]
    public void TheDrawBlockTakesTheNextDrawnLevels_NeverLevelPlusOne()
    {
        var block = WriteDrawBlockBody;
        SourceContract.AssertContainsIgnoringWhitespace(
            "TerrainClipmapRings.NextDrawnLevel(frame, level) ?? -1", block);
        SourceContract.AssertContainsIgnoringWhitespace("frame.FinerClipLevel(level),", block);
        Assert.DoesNotContain("PreviousDrawnLevel", block, StringComparison.Ordinal);
        Assert.DoesNotContain("level + 1", block, StringComparison.Ordinal);
        Assert.DoesNotContain("level - 1", block, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "TerrainPipelineFactory12.WriteClipmapDrawConstants(destination, levels, world, _slotDiffuse);", block);
    }

    /// <summary>
    ///     Design 3.1: one instanced draw of the store's fixed patch per pass over its list, with b0, b1, the list at
    ///     t8 and the bindless tables bound first. Near misses: a draw per patch; a vertex buffer bound for a program
    ///     that has no input layout; the draw before its list's binding.
    /// </summary>
    [Fact]
    public void EachPassIsOneInstancedDrawOfThePatchOverItsList()
    {
        SourceContract.AssertOrderIgnoringWhitespace(
            DrawPassBody,
            "cmd.SetPipelineState(pipeline);",
            "cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);",
            "cmd.IASetIndexBuffer(_store.PatchIndexBufferView);",
            "GpuRootSignature12.Slots.PerFrameCbv, perFrame.GpuAddress",
            "GpuRootSignature12.Slots.PerDrawCbv, perDraw.GpuAddress",
            "GpuRootSignature12.Slots.ReferenceInstanceSrv",
            "GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);",
            "cmd.DrawIndexedInstanced(GpuTerrainClipmapStore12.PatchIndexCount, (uint)written, 0, 0, 0);");
        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "DrawIndexedInstanced("));
        Assert.DoesNotContain("IASetVertexBuffers", Renderer, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Part B C4 and the main session's ruling: a failed bootstrap writes exactly one error line, at the load, and
    ///     leaves the grids unloaded so the near ground draws; a Starfield-style file is refused through
    ///     <c>TerrainLodWorldSupport.Refusal</c>. Near misses: a failure reported as held or pending (logged every
    ///     frame, or the grids loaded over a floor that does not exist).
    /// </summary>
    [Fact]
    public void ABootstrapFailureLogsOneLineAndLeavesTheGridsUnloaded()
    {
        var renderer = Renderer;
        SourceContract.AssertContainsIgnoringWhitespace(
            "Log.Error(\"Fallout 76 ground: the game-width grids could not be created ({0}); the near ground draws " +
            "instead\", _store.BootstrapFailure);",
            renderer);
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "could not be created"));
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "_store.BootstrapFailure"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "TerrainClipmapViewPolicy.ClipmapLoaded(_worldLoaded, _store.HasFailedBootstrap)", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "var refusal = TerrainLodWorldSupport.Refusal(btd.IsStarfield);", renderer);
    }

    /// <summary>
    ///     Addendum B5, B7 and part B C5: the memory members forward the store's state, the budget is never
    ///     unreachable (the store has no hard cap), and retirement is swept every frame through the store. Near misses:
    ///     an unreachable flag that shortens the radius for clipmap-only work; a retirement flag that ignores the
    ///     store's retiring sets.
    /// </summary>
    [Fact]
    public void TheMemoryMembersAreTheStores_AndTheBudgetIsNeverUnreachable()
    {
        var renderer = Renderer;
        SourceContract.AssertContainsIgnoringWhitespace("public bool MemoryBudgetUnreachable => false;", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "public bool MemoryRetirementPending => !_disposed && _store.MemoryRetirementPending;", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "public bool MemoryChargeRetirementPending => !_disposed && _store.MemoryChargeRetirementPending;",
            renderer);
        SourceContract.AssertContainsIgnoringWhitespace("_store.ReleaseRetiredGeometry();", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_store.SetLiveMemoryAdmission(enabled, growthBlocked);", renderer);
    }

    /// <summary>
    ///     Review C-4: the demand is complete only in a frame whose world uploads were staged, so that the width
    ///     plan ran and checked the wider set's admission. Near miss: <c>MemoryDemandComplete = true</c> after a frame
    ///     in which <c>StageWorldUploads</c> returned false (the ground policy then settles on a demand never
    ///     enumerated).
    /// </summary>
    [Fact]
    public void TheDemandIsCompleteOnlyInAFrameWhoseWidthPlanRan()
    {
        SourceContract.AssertOrderIgnoringWhitespace(
            UpdateBody,
            "var demandEnumerated = false;",
            "if (_store.StageWorldUploads(cmd))",
            "demandEnumerated = true;",
            "growthHeld = AdvanceWidths();",
            "MemoryDemandComplete = demandEnumerated;");
        Assert.DoesNotContain("MemoryDemandComplete = true", Renderer, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Review BEH-1 part b: the band loop asks the pure pacing rule before reading each band, with the band's own
    ///     progressive flag, the ring's reservable bytes, the frame's time budget and whether a released strip level
    ///     still waits; the budget starts once a live frame before the first residency, scaled from the smoothed frame
    ///     time. Near misses: a strip level cut off by the budget (the clock tested before or without the progressive
    ///     flag); a budget started per residency (three times the time); a progressive band ahead of a released strip
    ///     stopped by the clock.
    /// </summary>
    [Fact]
    public void TheBandLoop_PacesOnlyProgressiveBands_WithOneBudgetAFrame()
    {
        var loop = SourceContract.Extract(RunResidencyBody, "while (residency.TryPeekBand(", "levelData.ReadBand(");
        SourceContract.AssertOrderIgnoringWhitespace(
            loop,
            "var progressive = residency.IsProgressive(band.Level);",
            "if (progressive && TerrainClipmapBandPacing.StopsBefore(progressive, band.StagingBytes," +
            "_store.ReservableBytes, _progressiveBudget.IsExpired, StripReleasedPending(residency)))",
            "break;");
        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "IsExpired"));
        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "StartProgressiveBudget();"));
        SourceContract.AssertOrderIgnoringWhitespace(
            UpdateBody, "StartProgressiveBudget();", "uploads += RunResidency(cmd, _game);");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_progressiveBudget = new FrameTimeBudget(TerrainClipmapBandPacing.BudgetMilliseconds(" +
            "_smoothedFrameSeconds));",
            Renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "residency.IsReleased(level) && !residency.IsProgressive(level) && !residency.IsReady(level)",
            SourceContract.Extract(Renderer, "private static bool StripReleasedPending(", "return false;"));
    }

    /// <summary>
    ///     Review BEH-6: the frame's choice takes the count of consecutive live frames in which the wider set had drawn
    ///     with no hidden level, reset when the wider set changes or is retired and when a level is hidden; and a
    ///     candidate whose creation did not happen is dropped by the width plan's own member. Near misses: a count
    ///     never reset after a hidden level (the wide ground blinks again at every generation); the old workaround
    ///     (Request at the drawn width, one Advance, Request again) that rests on how the plan's code behaves.
    /// </summary>
    [Fact]
    public void TheChoiceWaitsForTheWiderSetToSettle_AndAFailedCandidateIsAbandoned()
    {
        var choose = SourceContract.Extract(Renderer, "private void ChooseSet()", "private bool IsCurrent(");
        SourceContract.AssertOrderIgnoringWhitespace(
            choose,
            "if (!ReferenceEquals(wider, _widerCounted))",
            "_widerWholeFrames = 0;",
            "if (wider is not { Residency.HasDrawn: true, Residency.HiddenLevels: 0 })",
            "_widerWholeFrames = 0;",
            "_widerWholeFrames++;",
            "TerrainClipmapViewPolicy.DrawsWiderSet(_widthPlan.DrawnWidth, wider?.Residency.HasDrawn == true," +
            "wider?.Residency.HiddenLevels ?? 0, _widerWholeFrames);");

        // The gate (StatsFor and the live stats read LevelsPendingFor): the set asked for is pending until the live
        // frame draws it (TerrainClipmapGatePending). Near miss: the residency's 0 returned in the first frames a
        // wider set is whole, while every pass still draws the game-width fallback.
        var pending = SourceContract.Extract(
            Renderer, "public int LevelsPendingFor(Vector2", "public WorldRenderStats StatsFor(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "return TerrainClipmapGatePending.LevelsPending(state.Residency.LevelsPendingFor(cameraXY.X, cameraXY.Y)," +
            "_widthPlan.RequestedWidth > GameWidth, ReferenceEquals(_liveChoice, state));",
            pending);
        SourceContract.AssertContainsIgnoringWhitespace(
            "stats.TerrainClipmapLevelsPending = LevelsPendingFor(cameraXY);",
            SourceContract.Extract(Renderer, "public WorldRenderStats StatsFor(", "public float ReachFor("));

        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "_widthPlan.AbandonCandidate();"));
        Assert.DoesNotContain("ForgetCandidate", Renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("_widthPlan.Request(_widthPlan.DrawnWidth)", Renderer, StringComparison.Ordinal);
    }
}
