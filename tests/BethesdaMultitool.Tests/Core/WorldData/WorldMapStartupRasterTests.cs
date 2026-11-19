using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

public sealed class WorldMapStartupRasterTests
{
    [Theory]
    [InlineData(false, 248, 0)]
    [InlineData(false, 0, 248)]
    [InlineData(true, 248, 0)]
    [InlineData(true, 0, 248)]
    public void Oversized_default_world_keeps_terrain_and_water_without_a_single_bitmap(
        bool fromSave, int farX, int farY)
    {
        // 249 cells * 33 pixels = 8217: above the viewer's dimension cap, but a
        // sparse single row/column stays small even if the old eager code runs.
        var records = Records(farX, farY);

        var world = Build(records, fromSave);

        Assert.Null(world.DefaultHeightmap);
        AssertSourceTerrainAndWater(records, world);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Small_default_world_defers_the_cached_raster_until_a_dry_layer_needs_it(bool fromSave)
    {
        var records = Records(1, 0);

        var world = Build(records, fromSave);

        Assert.NotNull(world.DefaultHeightmap);
        Assert.False(world.DefaultHeightmap.IsValueCreated);
        var waterLayer = HeightmapRenderer.GetLayerHeightmap(
            world, world.Worldspaces[0], records.Cells, world.DefaultWaterHeight, null, showWater: true);
        Assert.True(waterLayer.HasValue);
        Assert.False(world.DefaultHeightmap.IsValueCreated);
        Assert.Contains(waterLayer.Value.WaterMask, coverage => coverage != 0);

        var dryLayer = HeightmapRenderer.GetLayerHeightmap(
            world, world.Worldspaces[0], records.Cells.ToList(), world.DefaultWaterHeight, null, showWater: false);
        Assert.True(dryLayer.HasValue);
        Assert.True(world.DefaultHeightmap.IsValueCreated);
        Assert.Equal(66, dryLayer.Value.Width);
        Assert.Equal(33, dryLayer.Value.Height);
        Assert.Equal(66 * 33, dryLayer.Value.Grayscale.Length);
        Assert.Equal(66 * 33, dryLayer.Value.WaterMask.Length);
        var reused = HeightmapRenderer.GetLayerHeightmap(
            world, world.Worldspaces[0], records.Cells.ToList(), world.DefaultWaterHeight, null, showWater: false);
        Assert.True(reused.HasValue);
        Assert.Same(dryLayer.Value.Grayscale, reused.Value.Grayscale);
        Assert.Same(dryLayer.Value.WaterMask, reused.Value.WaterMask);
        var waterAfterDry = HeightmapRenderer.GetLayerHeightmap(
            world, world.Worldspaces[0], records.Cells, world.DefaultWaterHeight, null, showWater: true);
        Assert.True(waterAfterDry.HasValue);
        Assert.NotSame(dryLayer.Value.WaterMask, waterAfterDry.Value.WaterMask);
        AssertSourceTerrainAndWater(records, world);
    }

    [Theory]
    [InlineData(int.MinValue, 0, int.MaxValue, 0)]
    [InlineData(0, int.MinValue, 0, int.MaxValue)]
    [InlineData(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue)]
    public void Explicit_raster_refuses_extreme_grid_spans_without_integer_overflow(
        int firstX, int firstY, int lastX, int lastY)
    {
        var cells = new List<CellRecord>
        {
            Cell(0x200, firstX, firstY),
            Cell(0x201, lastX, lastY)
        };

        Assert.Null(HeightmapRenderer.ComputeHeightmapData(cells));
    }

    private static WorldViewData Build(RecordCollection records, bool fromSave)
    {
        if (!fromSave)
        {
            return WorldMapOverlayBuilder.BuildFromRecords(records, null);
        }

        var save = new SaveFile
        {
            Header = new SaveFileHeader(),
            Statistics = new SaveStatistics(),
            LocationTable = new FileLocationTable()
        };
        return WorldMapOverlayBuilder.BuildFromSave(save, records, FormIdResolver.Empty, null);
    }

    private static RecordCollection Records(int farX, int farY)
    {
        var cells = new List<CellRecord>
        {
            Cell(0x200, 0, 0),
            Cell(0x201, farX, farY)
        };
        return new RecordCollection
        {
            Game = BethesdaGame.Fallout76,
            Cells = cells,
            Worldspaces = [new WorldspaceRecord
            {
                FormId = 0x100,
                DefaultWaterHeight = 64f,
                WaterFormId = 0x300,
                Cells = cells
            }]
        };
    }

    private static CellRecord Cell(uint id, int x, int y) => new()
    {
        FormId = id,
        WorldspaceFormId = 0x100,
        GridX = x,
        GridY = y,
        CellWorldSize = 4096,
        Flags = 0x02,
        Heightmap = new() { HeightOffset = 0, HeightDeltas = new sbyte[33 * 33] }
    };

    private static void AssertSourceTerrainAndWater(RecordCollection source, WorldViewData world)
    {
        Assert.Same(source.Worldspaces[0], Assert.Single(world.Worldspaces));
        Assert.Equal(BethesdaGame.Fallout76, world.Game);
        Assert.Equal(64f, world.DefaultWaterHeight);
        var water = world.WaterCatalog.Get(0x100);
        Assert.Equal(64f, water.Height);
        Assert.Equal(0x300u, water.WaterFormId);

        var terrain = HeightmapRenderer.GetTerrainCells(world.Worldspaces[0].Cells);
        Assert.Equal(2, terrain.Count);
        foreach (var cell in source.Cells)
        {
            Assert.Same(cell, world.CellByFormId[cell.FormId]);
            var retained = Assert.Single(terrain, item => item.Cell.FormId == cell.FormId);
            Assert.Same(cell, retained.Cell);
            Assert.Equal(0f, retained.Terrain.HeightAt(0, 0));
            Assert.Equal(64f, world.WaterCatalog.ResolveHeight(cell));
        }
    }
}
