using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.Level2D;

namespace BethesdaMultitool.CLI.Rendering.Map;

/// <summary>
///     Renders a Van Buren level to PNG through <see cref="VanBurenMapLevel2DSource" /> — the walk
///     grid as <c>&lt;stem&gt;_walk.png</c> and the placement plan as <c>&lt;stem&gt;_plan.png</c>.
///     <para>
///         ⚠ The walk-grid colours are DIAGNOSTIC, a stable hue per cell value with the border
///         value 47 dark; the values' meaning is not established and no real art is drawn here.
///         <c>--world-entry van-buren/level/&lt;name&gt;</c> draws the level's own triangles.
///     </para>
/// </summary>
internal static class VanBurenMapRenderer
{
    /// <summary>Writes the level's layers and returns what was written.</summary>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> RenderLevel(VanBurenMapLevel level, string outputDir,
        int scale)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(outputDir);

        Directory.CreateDirectory(outputDir);
        var source = new VanBurenMapLevel2DSource(level, scale);
        var results = new List<ArenaMapRenderer.RenderedLayer>(2);
        foreach (var layer in source.Layers)
        {
            if (source.Render(layer) is not { } render)
            {
                continue;
            }

            var suffix = layer == Level2DLayer.Floor ? "_walk" : "_plan";
            var path = Path.Combine(outputDir, level.Stem + suffix + ".png");
            PngWriter.SaveRgba(render.Rgba, render.Width, render.Height, path);
            var report = layer == Level2DLayer.Floor && level.WalkGrid is { } grid
                ? DescribeWalkGrid(grid)
                : string.Create(CultureInfo.InvariantCulture, $"{level.Map.Entities.Count:N0} placed objects");
            results.Add(new ArenaMapRenderer.RenderedLayer(
                path, layer == Level2DLayer.Floor ? "WALK GRID" : "PLAN", render.Width, render.Height, 0, report));
        }

        return results;
    }

    /// <summary>What an export prints about a walk grid: how many of its cells are blocked.</summary>
    /// <param name="grid">The grid.</param>
    /// <returns>The text.</returns>
    internal static string DescribeWalkGrid(VanBurenWalkGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var blocked = grid.Cells.Count(static cell => cell == VanBurenWalkGrid.Blocked);
        return string.Create(CultureInfo.InvariantCulture,
            $"{blocked:N0} of {grid.Cells.Length:N0} cells blocked, {grid.Cells.Distinct().Count()} cell values");
    }
}
