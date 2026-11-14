using System.Globalization;
using System.Numerics;
using ImageMagick;
using ImageMagick.Drawing;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.CLI.Rendering.Map;

/// <summary>Draws the native map's bounded grid and coordinate labels, including inverted row/column numbering.</summary>
internal static class MobileMapGridPainter
{
    /// <summary>Matches MapGridRenderer's 401-line, 1,024-label bounds and strict zoom/fit thresholds.</summary>
    internal static void Draw(MagickImage canvas, MapGrid grid, MapViewportState view, MobileMapLabelPainter labels,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var near = view.ToMap(new MapPoint(0, 0));
        var far = view.ToMap(new MapPoint(view.ViewportWidth, view.ViewportHeight));
        if (!Range(near.X, far.X, view.Center.X, grid.Origin.X, grid.CellWidth, out var firstColumn, out var lastColumn) ||
            !Range(near.Y, far.Y, view.Center.Y, grid.Origin.Y, grid.CellHeight, out var firstLine, out var lastLine)) return;
        var start = view.ToScreen(new MapPoint(grid.Origin.X + firstColumn * grid.CellWidth,
            grid.Origin.Y + firstLine * grid.CellHeight));
        var end = view.ToScreen(new MapPoint(grid.Origin.X + lastColumn * grid.CellWidth,
            grid.Origin.Y + lastLine * grid.CellHeight));
        var lines = new Drawables().FillColor(MagickColors.Transparent)
            .StrokeColor(MobileMapVectorPainter.Color(new Vector4(1, 1, 1, 40 / 255f))).StrokeWidth(1);
        var paths = new List<IPath>();
        for (var column = firstColumn; column <= lastColumn; column++)
        {
            token.ThrowIfCancellationRequested();
            var x = start.X + (column - firstColumn) * grid.CellWidth * view.Scale;
            paths.Add(new PathMoveToAbs(x, start.Y));
            paths.Add(new PathLineToAbs(x, end.Y));
        }

        for (var line = firstLine; line <= lastLine; line++)
        {
            token.ThrowIfCancellationRequested();
            var y = start.Y + (line - firstLine) * grid.CellHeight * view.Scale;
            paths.Add(new PathMoveToAbs(start.X, y));
            paths.Add(new PathLineToAbs(end.X, y));
        }

        lines.Path(paths).Draw(canvas);
        token.ThrowIfCancellationRequested();
        if (!(view.Scale > grid.LabelMinimumScale) || grid.CellWidth * view.Scale < 24 ||
            grid.CellHeight * view.Scale < 24) return;
        var inset = Math.Min(grid.CellWidth, grid.CellHeight) * (50d / 4096);
        var availableWidth = (grid.CellWidth - inset * 2) * view.Scale;
        var availableHeight = (grid.CellHeight - inset * 2) * view.Scale;
        var examined = 0;
        for (var line = firstLine; line < lastLine && examined < 1024; line++)
        {
            for (var column = firstColumn; column < lastColumn && examined < 1024; column++)
            {
                token.ThrowIfCancellationRequested();
                var number = grid.InvertColumns ? -column - 1 : column;
                var row = grid.InvertRows ? -line - 1 : line;
                var text = string.Create(CultureInfo.InvariantCulture, $"{number},{row}");
                var position = view.ToScreen(new MapPoint(grid.Origin.X + column * grid.CellWidth + inset,
                    grid.Origin.Y + line * grid.CellHeight + inset));
                labels.Grid(canvas, text, position.X, position.Y, availableWidth, availableHeight, token);
                examined++;
            }
        }
    }

    /// <summary>Caps the visible grid around the view center, using the native renderer's exact integer range.</summary>
    private static bool Range(double near, double far, double center, double origin, double cell,
        out long first, out long last)
    {
        var low = Math.Floor((Math.Min(near, far) - origin) / cell) - 1;
        var high = Math.Ceiling((Math.Max(near, far) - origin) / cell) + 1;
        var middle = Math.Floor((center - origin) / cell);
        const double limit = int.MaxValue;
        first = last = 0;
        if (!(low >= -limit && high <= limit && middle >= -limit && middle <= limit)) return false;
        first = (long)low;
        last = (long)high;
        if (last - first + 1 <= 401) return true;
        first = Math.Max(first, (long)middle - 200);
        last = Math.Min(last, (long)middle + 200);
        return last > first;
    }
}
