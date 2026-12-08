using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

public sealed class OblivionReflectionWaterPlaneTests
{
    [Fact]
    public void CurrentWetCellWinsEvenBesideTheHigherTamrielLake()
    {
        // Tamriel CELL 0x5E29 and 0x5E0A share the Y=22*4096 boundary on both retail masters.
        var cells = new Dictionary<(int, int), float> { [(22, 21)] = 4900f, [(22, 22)] = 5200f };
        var northEdge = new Vector3(22 * 4096 + 2048, 22 * 4096, 6000);
        Assert.True(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, northEdge - Vector3.UnitY, out var south));
        Assert.Equal(4900f, south);
        Assert.True(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, northEdge, out var north));
        Assert.Equal(5200f, north);
    }

    [Fact]
    public void DrySubunitAtGridRoundingBoundaryDefersToTheCaller()
    {
        var cells = new Dictionary<(int, int), float> { [(0, 0)] = 10f };
        Assert.False(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, new Vector3(-0.25f, 2048f, 20f), out _));
        Assert.True(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, new Vector3(-1f, 2048f, 20f), out _));
    }

    [Fact]
    public void DryCornerSearchesXThenYThenDiagonalAtInclusiveStockRadius()
    {
        var cells = new Dictionary<(int, int), float> { [(-2, -1)] = 30f, [(-1, 0)] = 50f, [(-2, 0)] = 90f };
        var viewer = new Vector3(-4096 + 1000, -1000, 100);
        Assert.True(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, viewer, out var west));
        Assert.Equal(30f, west);
        cells.Remove((-2, -1));
        Assert.True(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, viewer, out var north));
        Assert.Equal(50f, north);
        cells.Remove((-1, 0));
        Assert.True(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, viewer, out var diagonal));
        Assert.Equal(90f, diagonal);
        Assert.False(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, viewer + Vector3.UnitX, out _));
        Assert.False(OblivionReflectionWaterPlane.TryGetNearCellHeight(cells, viewer - Vector3.UnitY, out _));
    }
}
