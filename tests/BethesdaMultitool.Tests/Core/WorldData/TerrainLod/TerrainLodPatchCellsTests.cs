using System.Collections;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>Clipped cell enumeration and bounded storage for the per-frame terrain ring plan.</summary>
public sealed class TerrainLodPatchCellsTests
{
    /// <summary>A clipped negative-origin patch enumerates south rows first and supports the same indexed order.</summary>
    [Fact]
    public void ClippedPatch_PreservesRowMajorCoordinates()
    {
        var cells = new TerrainLodPatchCells(new TerrainLodPatchKey(2, -4, -4),
            new TerrainLodExtent(-3, -2, -2, 0));
        (int X, int Y)[] expected = [(-3, -2), (-2, -2), (-3, -1), (-2, -1)];

        Assert.Equal(expected.Length, cells.Count);
        Assert.Equal(expected, cells);
        Assert.Equal(expected, Enumerable.Range(0, cells.Count).Select(index => cells[index]));
        Assert.Equal(expected, ((IEnumerable)cells).Cast<(int X, int Y)>());
        Assert.Throws<ArgumentOutOfRangeException>(() => cells[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => cells[cells.Count]);
    }

    /// <summary>Clipping on either axis can produce no cells; an empty rectangle never divides by its zero width.</summary>
    [Theory]
    [InlineData(4, 0, 5, 3)]
    [InlineData(0, 4, 3, 5)]
    [InlineData(-4, -4, -1, -1)]
    public void DisjointExtent_IsEmpty(int minX, int minY, int maxX, int maxY)
    {
        var cells = new TerrainLodPatchCells(new TerrainLodPatchKey(2, 0, 0),
            new TerrainLodExtent(minX, minY, maxX, maxY));

        Assert.Equal(0, cells.Count);
        Assert.Empty(cells);
        Assert.Throws<ArgumentOutOfRangeException>(() => cells[0]);
    }

    /// <summary>The maximum BTD LOD patch retains all 256 cells, including the inclusive terrain edge.</summary>
    [Fact]
    public void CoarsestPatch_IncludesBothEdges()
    {
        var cells = new TerrainLodPatchCells(new TerrainLodPatchKey(4, 85, 85),
            new TerrainLodExtent(-100, -100, 100, 100));

        Assert.Equal(256, cells.Count);
        Assert.Equal((85, 85), cells[0]);
        Assert.Equal((100, 85), cells[15]);
        Assert.Equal((85, 86), cells[16]);
        Assert.Equal((100, 100), cells[^1]);
        Assert.Equal(256, cells.Distinct().Count());
    }

    /// <summary>Storage per patch is independent of cell count, eliminating the per-frame coordinate arrays.</summary>
    [Fact]
    public void ConstructionAllocation_DoesNotGrowWithCellCount()
    {
        var extent = new TerrainLodExtent(-100, -100, 100, 100);
        var small = new TerrainLodPatchKey(1, 0, 0);
        var large = new TerrainLodPatchKey(4, 0, 0);
        _ = Allocate(small, extent);
        _ = Allocate(large, extent);

        var smallBytes = Allocate(small, extent);
        var largeBytes = Allocate(large, extent);

        Assert.True(smallBytes > 0);
        Assert.Equal(smallBytes, largeBytes);
    }

    private static long Allocate(TerrainLodPatchKey key, TerrainLodExtent extent)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 128; i++)
        {
            GC.KeepAlive(new TerrainLodPatchCells(key, extent));
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
