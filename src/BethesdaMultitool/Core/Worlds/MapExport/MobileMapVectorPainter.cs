using System.Numerics;
using ImageMagick;
using ImageMagick.Drawing;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.MapExport;

/// <summary>Paints the native map's shape and marker vocabulary at fixed screen-space widths.</summary>
internal static class MobileMapVectorPainter
{
    /// <summary>Rounds normalized channels to the same RGBA8 values as the native map before Q16 conversion.</summary>
    internal static MagickColor Color(Vector4 value, double opacity = 1)
    {
        static ushort Channel(double value) => (ushort)(Math.Round(Math.Clamp(value, 0, 1) * 255) * 257);
        return new MagickColor(Channel(value.X), Channel(value.Y), Channel(value.Z), Channel(value.W * opacity));
    }

    /// <summary>Draws each shape in order, using alternate polygon fill and the native default flat/miter strokes.</summary>
    internal static void DrawShape(MagickImage canvas, MapShape shape, MapViewportState view, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var points = new PointD[shape.Points.Count];
        for (var index = 0; index < points.Length; index++)
        {
            if ((index & 1023) == 0) token.ThrowIfCancellationRequested();
            var point = view.ToScreen(shape.Points[index]);
            points[index] = new PointD(point.X, point.Y);
        }

        var draw = new Drawables().FillColor(shape.Fill is { } fill ? Color(fill) : MagickColors.Transparent)
            .StrokeColor(shape.StrokeWidth > 0 ? Color(shape.Stroke) : MagickColors.Transparent)
            .StrokeWidth(shape.StrokeWidth).StrokeLineCap(LineCap.Butt).StrokeLineJoin(LineJoin.Miter)
            .FillRule(FillRule.EvenOdd);
        switch (shape.Kind)
        {
            case MapShapeKind.Polyline:
                if (points.Length == 2)
                    draw.Line(points[0].X, points[0].Y, points[1].X, points[1].Y);
                else
                    draw.Polyline(points);
                break;
            case MapShapeKind.Polygon:
                draw.Polygon(points);
                break;
            case MapShapeKind.Rectangle:
                draw.Rectangle(Math.Min(points[0].X, points[1].X), Math.Min(points[0].Y, points[1].Y),
                    Math.Max(points[0].X, points[1].X), Math.Max(points[0].Y, points[1].Y));
                break;
            case MapShapeKind.Ellipse:
                draw.Ellipse((points[0].X + points[1].X) / 2, (points[0].Y + points[1].Y) / 2,
                    Math.Abs(points[1].X - points[0].X) / 2, Math.Abs(points[1].Y - points[0].Y) / 2, 0, 360);
                break;
            default:
                throw new NotSupportedException($"Unsupported map shape '{shape.Kind}'.");
        }

        draw.Draw(canvas);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Draws the plan's category-colored dot or rotated footprint, then its admitted label.</summary>
    internal static void DrawMarker(MagickImage canvas, MapMarkerDrawItem item, MobileMapLabelPainter labels,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Span<MapPoint> corners = stackalloc MapPoint[4];
        var radius = item.Radius;
        if (item.DrawsFootprint && item.TryGetFootprintCorners(corners))
        {
            var color = item.IsApproximateFootprint ? new Vector4(1, 100 / 255f, 100 / 255f, 180 / 255f) : item.Color;
            var outline = new Drawables().FillColor(MagickColors.Transparent).StrokeColor(Color(color, item.Opacity))
                .StrokeWidth(1);
            for (var index = 0; index < 4; index++)
                outline.Line(corners[index].X, corners[index].Y, corners[(index + 1) & 3].X, corners[(index + 1) & 3].Y);
            outline.Draw(canvas);
            Circle(canvas, item, 6, item.Opacity);
            radius = Math.Max(radius, 6);
        }
        else Circle(canvas, item, radius, item.Opacity * 200 / 255);

        if (item.DrawsLabel) labels.Marker(canvas, item.Marker.Label, item.Center, radius, item.Opacity, token);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>The center dot's fill opacity differs from the white outline's opacity.</summary>
    private static void Circle(MagickImage canvas, MapMarkerDrawItem item, double radius, double fillOpacity)
    {
        new Drawables().FillColor(Color(item.Color, fillOpacity)).StrokeColor(Color(Vector4.One, item.Opacity))
            .StrokeWidth(1).Circle(item.Center.X, item.Center.Y, item.Center.X + radius, item.Center.Y).Draw(canvas);
    }
}
