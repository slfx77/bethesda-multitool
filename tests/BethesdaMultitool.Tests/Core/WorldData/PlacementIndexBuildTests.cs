using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>Building many cells' placement indexes at once gives what building them one by one gives.</summary>
public sealed class PlacementIndexBuildTests
{
    private const int CellCount = 49;

    /// <summary>Same placements in the same order, and the same memory charged, whatever the worker count.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(200)]
    public void BuildingAheadChangesNoAnswer(int workers)
    {
        var cells = Enumerable.Range(0, CellCount).Select(Cell).ToArray();
        var ahead = new WorldRenderCache();
        var onDemand = new WorldRenderCache();

        Assert.Equal(CellCount, ahead.BuildMissingPlacementIndexes(cells, workers));
        Assert.All(cells, cell => Assert.True(ahead.HasPlacementIndex(cell)));

        foreach (var cell in cells)
        {
            Assert.False(onDemand.HasPlacementIndex(cell));
            Assert.Equal(Query(onDemand, cell), Query(ahead, cell));
        }

        Assert.Equal(onDemand.GetStats().EstimatedBytes, ahead.GetStats().EstimatedBytes);
    }

    /// <summary>Only the cells without an index are built.</summary>
    [Fact]
    public void ACellWithAnIndexIsLeftAlone()
    {
        var cells = Enumerable.Range(0, 3).Select(Cell).ToArray();
        var cache = new WorldRenderCache();
        Query(cache, cells[1]);

        Assert.Equal(2, cache.BuildMissingPlacementIndexes(cells, 8));
        Assert.Equal(0, cache.BuildMissingPlacementIndexes(cells, 8));
        Assert.Equal(0, cache.BuildMissingPlacementIndexes([], 8));
    }

    private static List<(uint FormId, string? Model)> Query(WorldRenderCache cache, CellRecord cell)
    {
        var found = new List<RenderableReference>();
        cache.QueryPlacementCandidates(cell, 0f, 0f, 1_000_000f, null, 0f, found);
        Assert.NotEmpty(found);
        return found.ConvertAll(r => (r.FormId, r.ModelPath));
    }

    private static CellRecord Cell(int number)
    {
        var placed = new List<PlacedReference>();
        for (var i = 0; i < 40; i++)
        {
            placed.Add(new PlacedReference
            {
                FormId = (uint)((number * 0x100) + i + 1),
                BaseFormId = 0x3000,
                ModelPath = $@"meshes\clutter\crate{i % 5}.nif",
                X = (number * 4096f) + (i * 97f % 4096f),
                Y = i * 211f % 4096f,
                Z = 0f,
                Scale = 1f,
                Bounds = new ObjectBounds { X1 = -32, Y1 = -32, Z1 = -32, X2 = 32, Y2 = 32, Z2 = 32 }
            });
        }

        return new CellRecord
        {
            FormId = (uint)(0x9000 + number), GridX = number, GridY = 0, PlacedObjects = placed
        };
    }
}
