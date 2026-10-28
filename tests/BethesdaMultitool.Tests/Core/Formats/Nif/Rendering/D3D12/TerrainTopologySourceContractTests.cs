using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Pins where the 3D terrain gets its triangle topology (docs/formats/landscape-triangulation-20261027.md). A
///     source-contract test, which the repo treats as a last resort, justified on the stated exception:
///     <c>TerrainRenderer12</c> and the windowless world capture are <c>#if WINDOWS_GUI</c> and need a D3D12 device, so
///     the default test project cannot run them, and the defect guarded is silent. A renderer that drew the fixed
///     diagonal on every path, or a capture that kept its cache-less load, would pass every behavioral test (the
///     topology rule itself is pinned by TerrainSurfaceTopologyTests) and show only in live captures.
/// </summary>
public sealed class TerrainTopologySourceContractTests
{
    private static string Renderer => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "TerrainRenderer12.cs");

    private static string Capture => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldTerrainNativeCapture12.cs");

    [Fact]
    public void TheRendererDrawsTheTopologyItsLoaderChose()
    {
        // The cache-carrying load (the live view, both profilers) names its game through the render cache; the explicit
        // load (the capture) states its topology; the grid pass adopts what it is given. Near miss: the pre-change
        // file, whose grid pass derived the topology from _renderCache on its own.
        var loads = SourceContract.Extract(
            Renderer,
            "public void LoadData(Dictionary<(int gx, int gy), CellRecord> cells)",
            "private void EnsureGridSize(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "=> LoadCells(cells, spatialIndex, renderCache, TerrainSurfaceTopology.ForRenderCache(renderCache));",
            loads);
        SourceContract.AssertContainsIgnoringWhitespace(
            "internal void LoadData(Dictionary<(int gx, int gy), CellRecord> cells, TerrainTriangleTopology topology)",
            loads);
        SourceContract.AssertContainsIgnoringWhitespace(
            "=> LoadCells(cells, spatialIndex: null, renderCache: null, topology);", loads);
        Assert.Equal(1, SourceContract.CountOccurrences(Renderer, "EnsureGridSize(cells, topology);"));

        var gridPass = SourceContract.Extract(Renderer, "private void EnsureGridSize(", "public int Render(");
        Assert.Contains("TerrainTriangleTopology topology)", gridPass, StringComparison.Ordinal);
        Assert.DoesNotContain("_renderCache", gridPass, StringComparison.Ordinal);
        Assert.DoesNotContain("ForGame", gridPass, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWindowlessCaptureDrawsWhatTheLiveViewDraws()
    {
        // The capture loads without a render cache, which alone draws the fixed diagonal; it states the live view's
        // topology for its game instead (capture = live renderer). Near miss: the cache-less load it used before.
        Assert.Contains("_terrain.LoadData(sourceCells, TerrainSurfaceTopology.ForGame(game));", Capture,
            StringComparison.Ordinal);
        Assert.DoesNotContain("_terrain.LoadData(sourceCells);", Capture, StringComparison.Ordinal);
    }
}
