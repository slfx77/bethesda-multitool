using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     WinUI lifecycle seams for the deterministic live-profile epilogue. The platform-neutral test
///     target cannot construct MainWindow, so these contracts pin ordering around the unit-tested
///     option and artifact-writing components.
/// </summary>
public sealed class ProfileEndCaptureSourceContractTests
{
    [Fact]
    public void BenchmarkConfigurationIsRetainedBeforeMotionAndTimedScoringStart()
    {
        var source = SourceContract.ReadSource("src", "BethesdaRendererProfiler", "MainWindow.cs");
        var loaded = SourceContract.Extract(
            source,
            "private async void OnWorldViewLoaded",
            "private RendererProfilerCameraPose ApplyRequestedFraming");

        SourceContract.AssertOrder(
            loaded,
            "ApplyRequestedFraming(\"Profiler\")",
            "RenderDistance = renderDistanceCells * _worldView.Profiler_CellWorldSize",
            "Profiler_BeginProfileWindow()",
            "_profileEndCapturePose = _worldView.Profiler_CameraPose",
            "_profileEndCaptureFovDegrees = _worldView.Profiler_CameraFovDegrees",
            "_profileEndCaptureViewport = _worldView.Profiler_ViewportPixelSize",
            "Renderer3DScenario.Start",
            "StartTimedExitIfRequested()");

        var profiling = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "WorldView3D",
            "WorldView3DControl.Profiling.cs");
        var viewport = SourceContract.Extract(
            profiling,
            "Profiler_ViewportPixelSize",
            "Profiler_CellWorldSize");
        Assert.Contains("_surface12", viewport, StringComparison.Ordinal);
        Assert.DoesNotContain("ActualWidth", viewport, StringComparison.Ordinal);
    }

    [Fact]
    public void TimedExitAwaitsCaptureAndAlwaysUsesHistoricalShutdownReason()
    {
        var source = SourceContract.ReadSource("src", "BethesdaRendererProfiler", "MainWindow.cs");
        var handler = SourceContract.Extract(
            source,
            "private async void OnTimedExitTimerTick",
            "private async Task<int> CaptureProfileEndFrameAsync");
        SourceContract.AssertOrder(
            handler,
            "sender.Stop()",
            "await CaptureProfileEndBackBufferAsync()",
            "await _worldView.Profiler_StopRenderingAsync()",
            "await CaptureProfileEndFrameAsync()",
            "finally",
            "completion.TrySetResult()",
            "ExitProfilerAfterTimedBoundary(reason, exitCode)");
        Assert.Contains(
            "BethesdaRendererProfiler: duration elapsed ({0}s); exiting.",
            handler,
            StringComparison.Ordinal);
        Assert.Equal(
            1,
            source.Split(
                "BethesdaRendererProfiler: duration elapsed ({0}s); exiting.").Length - 1);
        Assert.Contains("catch (Exception ex)", handler, StringComparison.Ordinal);

        var capture = SourceContract.Extract(
            source,
            "private async Task<int> CaptureProfileEndFrameAsync",
            "private void ExitProfilerAfterTimedBoundary");
        SourceContract.AssertOrder(
            capture,
            "scoringEndFrame = _worldView.Profiler_FrameIndex",
            "var currentPose = _worldView.Profiler_CameraPose",
            "var currentFovDegrees = _worldView.Profiler_CameraFovDegrees",
            "var currentViewport = _worldView.Profiler_ViewportPixelSize",
            "var currentCensus = _worldView.Profiler_CaptureSceneCensus",
            "ProfileEndCaptureStateGuard.TryValidate(",
            "_scenario?.Dispose()",
            "Profiler_SetCameraPose(benchmarkPose)",
            "Profiler_SetCameraFov(_profileEndCaptureFovDegrees)",
            "Visibility = Visibility.Collapsed",
            "await _worldView.Profiler_CaptureSceneAsync(",
            "ProfileEndCaptureArtifactWriter.Save(",
            "fields[\"pixelSha256\"]",
            "fields[\"pngSha256\"]",
            "RendererProfilerTrace.Event(\"profile-end-capture\", fields)");

        var release = SourceContract.Extract(
            source,
            "private async Task ReleaseWindowOwnersAsync",
            "private Grid BuildLayout");
        SourceContract.AssertOrder(
            release,
            "Profiler_CancelBackBufferReadback()",
            "var renderBoundary = _worldView.Profiler_StopRenderingAsync()",
            "await DrainAsync(_startupTask)",
            "await DrainAsync(_timedCompletionTask)",
            "await DrainAsync(renderBoundary)",
            "await DrainAsync(readback)",
            "await _worldView.DisposeAsync()",
            "_disposed = _worldView.RenderResourcesRetired");
        Assert.Contains("new WindowLifetime(this, _worldView, ReleaseWindowOwnersAsync, ReportShutdownFailure", source,
            StringComparison.Ordinal);
        Assert.Contains("() => _disposed, ReleaseWindowOwnersAsync", source, StringComparison.Ordinal);

        var closed = SourceContract.Extract(source, "private async void OnClosed", "private async void OnWorldViewLoaded");
        SourceContract.AssertOrder(closed, "await _lifetime.DisposeAsync()", "if (!_disposed)", "CompleteProfilerExit()");
        var shutdown = SourceContract.Extract(
            source,
            "private void CompleteProfilerExit",
            "private static void TryWriteTimedExitFailure");
        SourceContract.AssertOrder(
            shutdown,
            "CloseProfilerTrace(_exitReason)",
            "Log.CloseLogFile",
            "Complete (exit code {_exitCode})",
            "Environment.ExitCode = _exitCode",
            "Application.Current.Exit()");
        Assert.Contains("_exitCode = 1", shutdown, StringComparison.Ordinal);
        Assert.DoesNotContain("Environment.Exit(1)", source, StringComparison.Ordinal);

        var request = SourceContract.Extract(source, "private void ExitProfiler(string", "private void CloseProfilerTrace");
        Assert.Contains("_ = _lifetime.CloseAsync()", request, StringComparison.Ordinal);
        Assert.DoesNotContain("Application.Current.Exit()", request, StringComparison.Ordinal);
        Assert.DoesNotContain("_worldView.Dispose()", source, StringComparison.Ordinal);

        var traceClose = SourceContract.Extract(
            source,
            "private void CloseProfilerTrace",
            "private void SetStatus");
        SourceContract.AssertOrder(
            traceClose,
            "try",
            "RendererProfilerTrace.Event(\"shutdown\"",
            "finally",
            "RendererProfilerTrace.Close()");
    }

    [Fact]
    public void BackBufferWorkerPublishesCompletionAfterNativeRelease()
    {
        var source = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "Gpu", "D3D12", "GpuBackBufferReadback12.cs");
        var worker = SourceContract.Extract(source, "private void CompleteAfterFence", "private byte[] ReadPixels");
        SourceContract.AssertOrder(worker, "ReadPixels()", "failure = ex", "finally", "CompleteAfterRelease(result, failure)");
        Assert.DoesNotContain("_completion.TrySet", worker, StringComparison.Ordinal);
        var completion = SourceContract.Extract(source, "private Exception? CompleteAfterRelease", "private void ReleaseNativeReferences");
        SourceContract.AssertOrder(completion, "ReleaseNativeReferences()", "new AggregateException(failure, exception)",
            "_completion.TrySetException(failure)", "_completion.TrySetResult(result!)");

        var profiling = SourceContract.ReadSource("src", "BethesdaMultitool", "App", "Controls", "WorldView3D",
            "WorldView3DControl.Profiling.cs");
        var arm = SourceContract.Extract(profiling, "internal Task<GpuBackBufferReadbackResult> Profiler_ReadBackNextPresentedFrameAsync",
            "internal bool Profiler_CancelBackBufferReadback");
        SourceContract.AssertOrder(arm, "new GpuBackBufferReadback12()",
            "_renderRetirement.RetainReadback(request.Completion, request)",
            "_profilerBackBufferReadback = request", "return request.Completion");
    }
}
