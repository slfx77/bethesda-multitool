using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>Device-only seams connecting the tested cache to normal reference rendering.</summary>
public sealed class WaterTransparencyReuseSourceContractTests
{
    /// <summary>Reuse changes only the local query, preserving the existing draw and reservation sequence.</summary>
    [Fact]
    public void DrawPassKeepsItsOrderingMaximumHeightAndTelemetry()
    {
        var renderer = ReadRenderer("ReferenceRenderer12.cs");
        var selection = SourceContract.Extract(renderer, "private int SelectBlendedDrawIndices(",
            "private void DrawBlended(");
        SourceContract.AssertOrder(selection,
            "_waterClassifications.Begin(",
            "_blendedDraws, _capturedRecordingGeneration, probe, cameraZ, draws.Length",
            "_waterClassifications.IsWhollyBelow(",
            "WaterTransparencyPartition.IsWhollyAboveAllWater(",
            "surfaceSum += surface;",
            "order[selectedCount++] = drawIndex;");
        Assert.DoesNotContain("probe.TryGetWaterHeightAt(", selection, StringComparison.Ordinal);
        Assert.Contains("draw.WorldBoundsMinZ, cameraZ, maxQueuedWaterHeight", selection, StringComparison.Ordinal);
        Assert.Contains("LastBelowWaterPartitionPlane = belowCount > 0 ? surfaceSum / belowCount : float.NaN;",
            selection, StringComparison.Ordinal);
        var draw = SourceContract.Extract(renderer, "private void DrawBlended(",
            "private void DrawDepthWritingBlend(");
        SourceContract.AssertOrder(draw,
            "_capturedRecordingGeneration != _recorder.RecordingGeneration",
            "SelectBlendedDrawIndices(", "var drawIndex = order[i];",
            "sortKeys[i] = BlendedDrawDepthOrder.Pack(depth, drawIndex);", "BlendedDrawDepthOrder.Sort(",
            "ReserveNearestBlendedDrawConstants(", "order.AsSpan(0, count)");
        Assert.Contains("_waterClassifications.Clear();", renderer, StringComparison.Ordinal);
        var below = SourceContract.Extract(renderer, "public void RenderBlendedDeferredBelowWater(",
            "public void RenderBlendedDeferredAtOrAboveWater(");
        Assert.Contains("maxQueuedWaterHeight: float.NaN", below, StringComparison.Ordinal);
    }

    /// <summary>Cell changes invalidate before mutation and authored mutable regions refuse reuse.</summary>
    [Fact]
    public void OnlyUnchangedCopiedCellRegionsPromiseAStableRevision()
    {
        var water = ReadRenderer("WaterRenderer12.cs");
        Assert.Contains("Water.IRevisionedWaterHeightProbe", water, StringComparison.Ordinal);
        Assert.Contains("WaterHeightRevision => _visibleNifScratch.Count == 0 ? _waterHeightRevision : null;",
            water, StringComparison.Ordinal);
        SourceContract.AssertOrder(water,
            "_waterHeightRevision = checked(_waterHeightRevision + 1);",
            "_waterGridCellSize = spatialIndex?.CellSize ?? WorldGridConstants.CellSize;",
            "_waterCells.Clear();",
            "RebuildWaterHeightLookup();");
    }

    private static string ReadRenderer(string file) => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", file);
}
