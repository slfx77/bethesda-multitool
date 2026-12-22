using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     Hook points of the profiler's <c>scene-load</c> milestones and process-memory fields. The World tab control and
///     the profiler window are WinUI sources the platform-neutral test target cannot compile, so these contracts pin
///     where they call the separately unit-tested <c>ProfileSceneLoadTimeline</c> and
///     <c>RendererProcessMemorySampler</c>.
/// </summary>
public sealed class SceneLoadInstrumentationSourceContractTests
{
    [Fact]
    public void FirstDeviceMountBindsTheCompletedExteriorAndLeavesYieldedSelectionsToTheirHandler()
    {
        var lifecycle = SourceContract.ReadAppSource("WorldView3DControl.Lifecycle.cs");
        SourceContract.AssertOrder(lifecycle, "if (firstInit && _data is not null)", "RebuildAssetPipelines();",
            "if (_yieldingWorldspaceGeneration != _sceneSelectionGeneration)", "TryBuildCellGrid(bindPreparedExterior: true);");

        var cells = SourceContract.ReadAppSource("WorldView3DControl.Cells.cs");
        SourceContract.AssertOrder(cells, "_yieldingWorldspaceGeneration = selectionGeneration;", "Task.Yield();",
            "if (!IsCurrentSceneSelection(selectionGeneration)) return;", "_yieldingWorldspaceGeneration = null;",
            "TryBuildCellGrid();", "MarkSceneSelectionReady(selectionGeneration);");

        var exterior = SourceContract.Extract(cells, "var pickerIndex = WorldspaceComboBox.SelectedIndex;",
            "private void LoadDistantTerrain(");
        SourceContract.AssertOrderIgnoringWhitespace(exterior,
            "if (!bindPreparedExterior || _sceneReadyGeneration != _sceneSelectionGeneration ||",
            "_preparedExteriorIndex != pickerIndex || _spatialIndex is null || _cellGridLookup is null)",
            "WorldSpatialIndex.BuildFor3D(", "_cellGridLookup = _spatialIndex.CellsByGrid.ToDictionary(",
            "_worldZExtent = ComputeGridZExtent(cellList);", "cells = cellList; }",
            "_cellGrid?.LoadData(cells, _spatialIndex);", "_cellGrid?.SetWorldZExtent(",
            "_terrain?.LoadData(", "_water?.LoadData(", "_references?.LoadData(");
    }

    [Fact]
    public void ASelectionThatReplacesAYieldedOneFramesTheCameraInItsPlace()
    {
        var ensure = SourceContract.Extract(SourceContract.ReadAppSource("WorldView3DControl.Cells.cs"),
            "private bool EnsureActiveExteriorWorldspace(", "private bool EnsureActiveInteriorCell(");
        SourceContract.AssertOrder(ensure,
            "var framesInsteadOfYieldedSelection = _yieldingWorldspaceGeneration is not null;",
            "_yieldingWorldspaceGeneration = null;", "BeginSceneSelection();", "TryBuildCellGrid();",
            "if (framesInsteadOfYieldedSelection) ResetCameraToDataCentroid();");
    }

    [Fact]
    public void Control_StampsReadyAndFirstPresentedFramePerSceneSelection()
    {
        var profiling = SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs");
        var begin = SourceContract.Extract(
            profiling, "private int BeginSceneSelection()", "private bool IsCurrentSceneSelection");
        SourceContract.AssertOrder(
            begin,
            "_sceneReadyTimestamp = 0;",
            "_sceneFirstPresentedFrame = 0;",
            "_sceneFirstPresentedTimestamp = 0;",
            "return unchecked(++_sceneSelectionGeneration);");

        var mark = SourceContract.Extract(
            profiling, "private void MarkSceneSelectionReady", "private void LatchSceneFirstPresentedFrame");
        SourceContract.AssertOrder(
            mark,
            "if (IsCurrentSceneSelection(generation))",
            "_sceneReadyGeneration = generation;",
            "_sceneReadyTimestamp = Stopwatch.GetTimestamp();");

        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        SourceContract.AssertOrder(
            frame,
            "surface.Present();",
            "var frameCompletedTimestamp = Stopwatch.GetTimestamp();",
            "_lastFrameCompletionTimestamp = frameCompletedTimestamp;",
            "LatchSceneFirstPresentedFrame(frameNumber, frameCompletedTimestamp);");
        Assert.Equal(1, SourceContract.CountOccurrences(frame, "LatchSceneFirstPresentedFrame("));
    }

    [Fact]
    public void Control_SamplesProcessMemoryOnlyWhenAnAggregateFlushes()
    {
        var profiling = SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs");
        var aggregate = SourceContract.Extract(
            profiling, "private void MaybeLogProfile", "private int BeginSceneSelection");

        SourceContract.AssertOrder(
            aggregate,
            "if (_profileAccumulator.TryFlush(",
            "RendererProcessMemorySampler.Sample()",
            "processMemory.AddTo(fields);",
            "RendererProfilerTrace.Event(\"frame-aggregate\", fields);");
        Assert.Equal(1, SourceContract.CountOccurrences(profiling, "RendererProcessMemorySampler"));
        Assert.DoesNotContain(
            "RendererProcessMemorySampler",
            SourceContract.ReadAppSource("WorldView3DControl.Frame.cs"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Profiler_MarksDataLoadBeforeTheLoaderAndQuiescenceAtTheSettledCensus()
    {
        var source = SourceContract.ReadSource("src", "BethesdaRendererProfiler", "MainWindow.cs");
        var loaded = SourceContract.Extract(
            source,
            "private async void OnWorldViewLoaded",
            "private RendererProfilerCameraPose ApplyRequestedFraming");
        SourceContract.AssertOrder(
            loaded,
            "EmitSceneLoad(_sceneLoad.MarkDataLoadStart(Stopwatch.GetTimestamp()));",
            "RendererProfilerDataLoader.LoadAsync(_options, progress)",
            "MarkSceneLoadDataLoaded(data);",
            "_worldView.LoadData(data);",
            "await WaitForProfileSceneReadyAsync();",
            "MarkSceneLoadCellGridBuilt();",
            "WaitForProfileSceneSettledAsync",
            "Profiler_BeginProfileWindow()",
            "RendererProcessMemorySampler.Sample().AddTo(fields);",
            "RendererProfilerTrace.Event(\"profile-window\", fields);");

        var settlement = SourceContract.Extract(
            source,
            "private async Task<bool> WaitForProfileSceneSettledAsync",
            "private async Task RunTopDownBatchCaptureAsync");
        SourceContract.AssertOrder(
            settlement,
            "if (tracker.Observe(in census))",
            "var quiescentTimestamp = Stopwatch.GetTimestamp();",
            "[\"phase\"] = \"settled\"",
            "RendererProcessMemorySampler.Sample().AddTo(settledFields);",
            "MarkSceneLoadStreamingQuiescent(quiescentTimestamp, frame, tracker.Consecutive);",
            "return true;");
        Assert.Equal(3, SourceContract.CountOccurrences(settlement, "RendererProcessMemorySampler.Sample()"));
    }
}
