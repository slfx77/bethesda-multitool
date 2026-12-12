using System.Globalization;
using System.Numerics;
using ImageMagick;
using ImageMagick.Drawing;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.MapExport;

/// <summary>Draws the native map's grid lines and coordinate labels, including inverted row/column numbering.</summary>
internal static class MobileMapGridPainter
{
    /// <summary>
    ///     Draws what Shared's <see cref="MapGridDrawPlan" /> decides, as the native MapGridRenderer does: every line of
    ///     the planned range or none (cells under four pixels apart, over 401 lines an axis), and the planned labels
    ///     whose measured text fits the cell's inset.
    /// </summary>
    internal static void Draw(MagickImage canvas, MapGrid grid, MapViewportState view, MobileMapLabelPainter labels,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var candidates = new List<MapGridLabel>();
        var plan = MapGridDrawPlan.Build(grid, view, candidates);
        if (plan.Lines == MapGridLineState.Drawn)
        {
            DrawLines(canvas, grid, view, plan, token);
        }

        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            var text = string.Create(CultureInfo.InvariantCulture, $"{candidate.Cell.Column},{candidate.Cell.Row}");
            labels.Grid(canvas, text, candidate.Anchor.X, candidate.Anchor.Y, plan.LabelWidth, plan.LabelHeight, token);
        }
    }

    /// <summary>Strokes every line of the planned range, one pixel wide in white at alpha 40.</summary>
    private static void DrawLines(MagickImage canvas, MapGrid grid, MapViewportState view, MapGridLayout plan,
        CancellationToken token)
    {
        var start = view.ToScreen(new MapPoint(grid.Origin.X + plan.FirstColumnLine * grid.CellWidth,
            grid.Origin.Y + plan.FirstRowLine * grid.CellHeight));
        var end = view.ToScreen(new MapPoint(grid.Origin.X + plan.LastColumnLine * grid.CellWidth,
            grid.Origin.Y + plan.LastRowLine * grid.CellHeight));
        var lines = new Drawables().FillColor(MagickColors.Transparent)
            .StrokeColor(MobileMapVectorPainter.Color(new Vector4(1, 1, 1, 40 / 255f))).StrokeWidth(1);
        var paths = new List<IPath>();
        for (var column = plan.FirstColumnLine; column <= plan.LastColumnLine; column++)
        {
            token.ThrowIfCancellationRequested();
            var x = start.X + (column - plan.FirstColumnLine) * grid.CellWidth * view.Scale;
            paths.Add(new PathMoveToAbs(x, start.Y));
            paths.Add(new PathLineToAbs(x, end.Y));
        }

        for (var line = plan.FirstRowLine; line <= plan.LastRowLine; line++)
        {
            token.ThrowIfCancellationRequested();
            var y = start.Y + (line - plan.FirstRowLine) * grid.CellHeight * view.Scale;
            paths.Add(new PathMoveToAbs(start.X, y));
            paths.Add(new PathLineToAbs(end.X, y));
        }

        lines.Path(paths).Draw(canvas);
        token.ThrowIfCancellationRequested();
    }
}
