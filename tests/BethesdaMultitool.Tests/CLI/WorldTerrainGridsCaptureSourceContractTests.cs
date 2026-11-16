// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Pins the Windows-only path of <c>render world-terrain --view perspective</c> (FO76-GROUND-CLI design D4, D5 and
///     D7). A source-contract test, the repo's last resort, on the stated exception: WorldTerrainNativeCapture12, the
///     grids' renderer (TerrainClipmapRenderer12) and RunAsync are <c>#if WINDOWS_GUI</c> code that needs a D3D12
///     device, so the test project cannot run them, and each defect guarded is silent: a loop that cuts before the
///     refill or the far plane draws a frame with a stale or short cut and still writes a PNG; a gate that skipped the
///     settlement check publishes a half-filled ground; a near-ground fallback writes a plausible picture of the wrong
///     renderer. The pure pieces are tested for real (TerrainClipmapCaptureCameraTests,
///     TerrainClipmapCaptureSourcesTests, WorldTerrainGridsViewTests).
/// </summary>
public sealed class WorldTerrainGridsCaptureSourceContractTests
{
    private static string Capture => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldTerrainNativeCapture12.cs");

    private static string Command => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "CLI", "Commands", "Render", "WorldTerrainNativeCaptureCommand.cs");

    /// <summary>
    ///     The grids' loop keeps the live frame's order (WorldView3DControl.Frame.cs): Update at the eye, the far plane
    ///     from the reach, the live pass's cut, the draw; then the existing settlement gate over this frame's stats
    ///     with patches listed, three ready frames, readback, and the width check before the result. Near misses: the
    ///     far plane set before Update (a reach of the previous frame), PrepareLivePass before the far plane, a gate
    ///     read before Render (truncation of the draw unseen), a pure gate class of its own, and a readback published
    ///     without the width check.
    /// </summary>
    [Fact]
    public void TheGridsLoopKeepsTheLiveFramesOrderAndTheExistingGate()
    {
        var loop = SourceContract.Extract(Capture, "private WorldTerrainCaptureResult RecordGrids(",
            "/// <summary>Rejects a thread change");
        SourceContract.AssertOrderIgnoringWhitespace(loop,
            "graphics.WaitForGpuIdle();",
            "using (var recording = graphics.BeginFrame())",
            "BethesdaViewerFrameConstants12.Bind(commands, graphics.Recorder.FrameIndex, graphics.RingBuffer);",
            "clipmap.Update(eyeXY);",
            "camera.FarPlane = TerrainClipmapViewPolicy.PerspectiveFarPlane(renderDistanceUnits, eye.Z, CellSize, " +
            "clipmap.Reach);",
            "clipmap.PrepareLivePass(camera, TerrainClipmapCaptureCamera.Aspect, camera.FarPlane);",
            "var viewProjection = TerrainClipmapCaptureCamera.ViewProjection(camera);",
            "clipmap.Render(viewProjection, Vector3.Zero);",
            "captured = StreamingQuiescence.IsQuiesced(null, null, strict: true, " +
            "terrainClipmap: clipmap.LastStats) && clipmap.LastStats.TerrainDraws > 0;",
            "readyFrames = captured ? readyFrames + 1 : 0;",
            "captured &= readyFrames >= 3;",
            "gpuTarget.RecordReadback(graphics.Recorder);",
            "var pixels = gpuTarget.ReadbackToBytes();",
            "if (clipmap.Level0Width != level0Width)",
            "Grids = grids");
        Assert.Equal(1, SourceContract.CountOccurrences(loop, "clipmap.Update("));
        Assert.Equal(1, SourceContract.CountOccurrences(loop, "StreamingQuiescence.IsQuiesced("));
        // One frame, one live pass: never RenderCapture (which draws the last live frame's set without a refill).
        Assert.DoesNotContain("RenderCapture(", loop, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The world loads into the grids before the loop, a world the grids did not load fails, and no near terrain,
    ///     placed-object pipeline or water is created on this path. Near misses: the loop entered with IsLoaded false
    ///     (the gate would time out, or a later load draw nothing), and the near terrain renderer created as a
    ///     fallback.
    /// </summary>
    [Fact]
    public void TheGridsLoadBeforeTheLoopAndNothingElseIsDrawn()
    {
        var core = SourceContract.Extract(Capture, "private WorldTerrainCaptureResult CaptureGridsCore(",
            "private WorldTerrainCaptureResult RecordGrids(");
        SourceContract.AssertOrderIgnoringWhitespace(core,
            "_textures = new TerrainTextureResolver12(_graphics.Gpu, _graphics.Recorder, _graphics.DescriptorHeap, " +
            "_graphics.DeletionQueue, landTextures, textureSets, [], game, texturePlan);",
            "_clipmap = new TerrainClipmapRenderer12(_graphics.Gpu, _graphics.Recorder, _graphics.RingBuffer, " +
            "_graphics.RootSignature, _graphics.DescriptorHeap, _graphics.DeletionQueue, _textures, level0Width);",
            "_clipmap.LoadWorld(btdPath, lodSettings);",
            "if (!_clipmap.IsLoaded)",
            "throw new InvalidOperationException(",
            "return RecordGrids(");
        Assert.DoesNotContain("TerrainRenderer12(", core.Replace("TerrainClipmapRenderer12(", string.Empty,
            StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("WorldReferenceNativeCapture12", core, StringComparison.Ordinal);
        Assert.DoesNotContain("WorldWaterNativeCapture12", core, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The grids' renderer retires at stage 0 with the target, before the texture resolver it borrows (stage 1),
    ///     the graphics (2) and the source (3). Near miss: the renderer added at a stage after the resolver it reads.
    /// </summary>
    [Fact]
    public void TheGridsRetireBeforeTheirBorrowedTextureResolver()
    {
        var dispose = SourceContract.Extract(Capture, "public void Dispose()", "_retirement.Dispose();");
        SourceContract.AssertOrderIgnoringWhitespace(dispose,
            "_retirement.Add(_clipmap, \"native terrain grids renderer\");",
            "_retirement.Add(_target, \"native terrain offscreen target\");",
            "_retirement.Add(_textures, \"native terrain texture sources\", 1);",
            "_retirement.Add(_graphics, \"native terrain graphics\", 2);",
            "_retirement.Add(_sourceLifetime, \"terrain semantic source\", 3);");
    }

    /// <summary>
    ///     The orthographic path (Capture, CaptureCore, Record) names nothing of the grids and keeps its own draw and
    ///     gate. Near miss: the grids wired into the existing capture, which would change every existing command line.
    /// </summary>
    [Fact]
    public void TheOrthographicPathIsUntouched()
    {
        var orthographic = SourceContract.Extract(Capture, "internal static WorldTerrainCaptureResult Capture(",
            "///     Draws ONE perspective frame of Fallout 76's ground grids");
        Assert.DoesNotContain("lipmap", orthographic, StringComparison.Ordinal);
        Assert.DoesNotContain("StreamingQuiescence", orthographic, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(orthographic,
            "result = owner.CaptureCore(cells, game, landTextures, textureSets, texturePlan, imageSize, x, y, " +
            "cellCount, imageSpace, deadline.Token, references, water, atmosphere);",
            "_terrain.LoadData(sourceCells, TerrainSurfaceTopology.ForGame(game));",
            "terrain.Render(camera.ViewProjection, cylinder);",
            "captured &= _references is null || readyFrames >= 3;");
    }

    /// <summary>Both Windows-only entry points retain failed source releases before attempting capture admission.</summary>
    [Fact]
    public void FailedAdmissionKeepsItsPreallocatedSourceRetryPath()
    {
        foreach (var signature in new[]
                 {
                     "internal static WorldTerrainCaptureResult Capture(",
                     "internal static WorldTerrainCaptureResult CaptureGrids("
                 })
        {
            var entry = SourceContract.Extract(Capture, signature, "using var deadline =");
            SourceContract.AssertOrderIgnoringWhitespace(entry,
                "var owner = new WorldTerrainNativeCapture12(sourceLifetime);",
                "try", "WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();",
                "lock (CaptureGate)", "token.ThrowIfCancellationRequested();",
                "if (_retained is { } previous)", "previous.Dispose();", "_retained = owner;");
        }

        foreach (var source in new[] { "loaded", "owned" })
        {
            SourceContract.AssertOrderIgnoringWhitespace(Command,
                $"var transferredSource = {source} is null ? null : new WorldTerrainCaptureSourceLease({source});",
                $"{source} = null;",
                "var captured = WorldTerrainNativeCapture12.");
        }
    }

    /// <summary>
    ///     The command branches to the grids before its orthographic resolve, refuses another game there with exit 2,
    ///     resolves once for a perspective view, fails when the grids' inputs are absent, and prints the receipt with
    ///     the draw distance and the grids' scope line; it never calls the orthographic capture for this view. Near
    ///     misses: the orthographic resolve reused (Ground detail at the game's width), a near-ground fallback after an
    ///     absence, and a receipt with renderDistanceUnits null.
    /// </summary>
    [Fact]
    public void TheCommandRoutesThePerspectiveViewToTheGridsAlone()
    {
        var run = SourceContract.Extract(Command, "private static async Task<int> RunAsync(",
            "private static async Task<int> RunGridsAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(run,
            "ValidateStandaloneFallout76Source(loaded!, token);",
            "if (view == DetailView.Perspective)",
            "throw new NotSupportedException(CliText.Format(\"Cli_WorldTerrain_GridsGame\", records.Game));",
            "return await RunGridsAsync(",
            "var detail = ResolveDetail(detailMode, records.Game, detailSettings, Console.Error.WriteLine);");

        var start = Command.IndexOf("private static async Task<int> RunGridsAsync(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var grids = Command[start..];
        SourceContract.AssertOrderIgnoringWhitespace(grids,
            "var detail = ResolveDetail(detailMode, records.Game, detailSettings, Console.Error.WriteLine, " +
            "DetailView.Perspective);",
            "var level0Width = GroundDetail.Level0Width(detail);",
            "var renderDistanceUnits = TerrainClipmapCaptureCamera.RenderDistanceUnits(detail);",
            "using var grids = TerrainClipmapCaptureSources.Locate(input, world.EditorId, token);",
            "if (!grids.IsFound)",
            "throw new InvalidOperationException(CliText.Format(\"Cli_WorldTerrain_GridsAbsent\", grids.Absence));",
            "WorldTerrainNativeCapture12.CaptureGrids(",
            "Console.WriteLine(DetailReceipt.Line(captured.Detail ?? detail, renderDistanceUnits: renderDistanceUnits,",
            "Console.WriteLine(CliText.Get(\"Cli_WorldTerrain_GridsScope\"));");
        Assert.DoesNotContain("WorldTerrainNativeCapture12.Capture(", grids, StringComparison.Ordinal);
    }
}
