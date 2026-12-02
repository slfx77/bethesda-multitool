using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map export's one planner: the readout, the live preview and the run take the same plan, which never
///     upscales past the layer's source detail and tiles or scales down to fit the GPU texture limit. Near miss: the
///     readout's former estimate ignored the source-detail cap and the run's tiling, so a typed long edge above
///     132 (or 528) px per cell read differently from what the run wrote.
/// </summary>
public sealed class WorldMapExportPlannerTests
{
    private const int MaxTile = 16_384;

    /// <summary>The long edge sets the px per cell, capped at the layer's source detail.</summary>
    [Fact]
    public void The_long_edge_sets_the_scale_up_to_the_source_detail()
    {
        Assert.Equal(new WorldMapExportTiling(50, MaxTile / 50, false),
            WorldMapExportPlanner.Resolve(100, 5_000, 132, tiled: true, MaxTile));

        // 100 cells at 100,000 px asks for 1,000 px per cell; the heightmap family has 132.
        Assert.Equal(new WorldMapExportTiling(132, MaxTile / 132, false),
            WorldMapExportPlanner.Resolve(100, 100_000, 132, tiled: true, MaxTile));
    }

    /// <summary>A long edge below one pixel per cell still renders one.</summary>
    [Fact]
    public void A_tiny_long_edge_renders_one_pixel_per_cell()
    {
        Assert.Equal(1, WorldMapExportPlanner.Resolve(200, 32, 132, tiled: false, MaxTile).PixelsPerCell);
        Assert.Equal(1, WorldMapExportPlanner.Resolve(0, 0, 0, tiled: true, MaxTile).PixelsPerCell);
    }

    /// <summary>A single image spans the whole grid and is scaled down, flagged, when it would exceed one texture.</summary>
    [Fact]
    public void A_single_image_is_one_tile_scaled_to_fit()
    {
        var fits = WorldMapExportPlanner.Resolve(100, 10_000, 132, tiled: false, MaxTile);
        Assert.Equal(new WorldMapExportTiling(100, 100, false), fits);

        var capped = WorldMapExportPlanner.Resolve(200, 26_400, 132, tiled: false, MaxTile);
        Assert.Equal(new WorldMapExportTiling(MaxTile / 200, 200, true), capped);
    }

    /// <summary>The plan is the checked plan for the resolved tiling: tiles, seams and image size agree with the run.</summary>
    [Fact]
    public void The_plan_is_the_checked_plan_of_the_resolved_tiling()
    {
        Assert.True(WorldMapExportPlan.TryCreateGridBounds(-60, 59, -50, 49, out var grid, out _));

        Assert.True(WorldMapExportPlanner.TryPlan(grid, 120 * 528, 528, tiled: true, MaxTile, 4_096f,
            out var plan, out var tiling, out var error));

        Assert.Equal(string.Empty, error);
        Assert.NotNull(plan);
        Assert.Equal(528, tiling.PixelsPerCell);
        Assert.Equal(MaxTile / 528, plan.CellsPerTile);
        Assert.Equal(528, plan.PixelsPerCell);
        Assert.Equal((120 + plan.CellsPerTile - 1) / plan.CellsPerTile, plan.Columns);
        Assert.Equal((100 + plan.CellsPerTile - 1) / plan.CellsPerTile, plan.Rows);
        Assert.Equal(120L * 528, plan.ImageWidth);
        Assert.Equal(100L * 528, plan.ImageHeight);
    }

    /// <summary>A single image of a grid wider than one texture at one pixel per cell is refused, as the run refuses it.</summary>
    [Fact]
    public void An_unrenderable_single_image_is_refused_with_the_plans_reason()
    {
        Assert.True(WorldMapExportPlan.TryCreateGridBounds(0, 20_000, 0, 0, out var grid, out _));

        Assert.False(WorldMapExportPlanner.TryPlan(grid, 40_000, 132, tiled: false, MaxTile, 4_096f,
            out var plan, out var tiling, out var error));

        Assert.Null(plan);
        Assert.Equal(1, tiling.PixelsPerCell);
        Assert.Contains("GPU texture", error, StringComparison.Ordinal);
    }
}
