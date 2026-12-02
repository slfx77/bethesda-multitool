// SPDX-License-Identifier: 0BSD
using System.Numerics;
using ImageMagick;
using ImageMagick.Drawing;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

internal readonly record struct MarkerEdge(Vector2 Start, Vector2? Control, Vector2 End)
{
    internal MarkerEdge Reversed() => new(End, Control, Start);
}

internal readonly record struct MarkerInk(Vector4 Color, float? Stroke = null, LineCap Cap = LineCap.Round,
    LineJoin Join = LineJoin.Round, uint Miter = 4, MarkerRadialGradient? Gradient = null);

internal readonly record struct MarkerGradientStop(int Ratio, Vector4 Color);
internal sealed record MarkerRadialGradient(Matrix3x2 Matrix, MarkerGradientStop[] Stops);

/// <summary>Joins Flash's directed edges by paint style and rasterizes only the selected symbol's visible geometry.</summary>
internal sealed class MarkerFlashDrawing
{
    private sealed record Paint(MarkerInk Ink, List<MarkerEdge> Edges, Matrix3x2 Matrix, bool Winding, MarkerColorTransform Tint);
    private readonly List<Paint> paints = [];
    private Vector2 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
    private int edgeCount;

    internal void Add(MarkerInk ink, List<MarkerEdge> edges, Matrix3x2 matrix, MarkerColorTransform tint, bool winding)
    {
        var color = Vector4.Clamp(ink.Color * tint.Multiply + tint.Add, Vector4.Zero, new Vector4(255));
        if (edges.Count == 0 || (ink.Gradient is null && color.W == 0)) return;
        edgeCount += edges.Count;
        if (edgeCount > 96_000 || paints.Count >= 1024) throw new InvalidDataException("Marker drawing is too large.");
        var strokeScale = MathF.Sqrt(MathF.Abs(matrix.GetDeterminant()));
        var stroke = ink.Stroke * strokeScale;
        var margin = new Vector2((stroke ?? 0) * 0.5f * (ink.Join == LineJoin.Miter ? ink.Miter : 1));
        if (!float.IsFinite(margin.X) || margin.X > 1e8f) throw new InvalidDataException("Invalid marker stroke bounds.");
        foreach (var edge in edges)
        {
            var a = Vector2.Transform(edge.Start, matrix);
            var b = Vector2.Transform(edge.End, matrix);
            Include(a);
            Include(b);
            if (edge.Control is not { } control) continue;
            var c = Vector2.Transform(control, matrix);
            if (!float.IsFinite(c.X) || !float.IsFinite(c.Y) || MathF.Abs(c.X) > 1e8f || MathF.Abs(c.Y) > 1e8f)
                throw new InvalidDataException("Invalid marker curve control.");
            // Off-curve controls can lie far outside the painted quadratic. Bound the curve after transformation.
            var delta = a - 2 * c + b;
            if (delta.X != 0) IncludeExtremum((a.X - c.X) / delta.X);
            if (delta.Y != 0) IncludeExtremum((a.Y - c.Y) / delta.Y);

            void IncludeExtremum(float time)
            {
                if (time > 0 && time < 1)
                    Include(Vector2.Lerp(Vector2.Lerp(a, c, time), Vector2.Lerp(c, b, time), time));
            }
        }
        paints.Add(new(ink with { Color = color, Stroke = stroke }, edges, matrix, winding, tint));

        void Include(Vector2 p)
        {
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || MathF.Abs(p.X) > 1e8f || MathF.Abs(p.Y) > 1e8f)
                throw new InvalidDataException("Invalid map marker bounds.");
            min = Vector2.Min(min, p - margin);
            max = Vector2.Max(max, p + margin);
        }
    }

    internal float RegisteredHalfSpan()
    {
        if (paints.Count == 0 || min.X >= max.X || min.Y >= max.Y) return 0;
        foreach (var paint in paints)
        {
            if (paint.Ink.Gradient is { } gradient && !Matrix3x2.Invert(gradient.Matrix * paint.Matrix, out _))
                return 0;
            if (paint.Ink.Stroke is not null) continue;
            var balance = new Dictionary<Vector2, int>();
            foreach (var edge in paint.Edges)
            {
                balance[edge.Start] = balance.GetValueOrDefault(edge.Start) + 1;
                balance[edge.End] = balance.GetValueOrDefault(edge.End) - 1;
            }
            if (balance.Values.Any(count => count != 0)) return 0;
        }
        var extents = Vector2.Max(Vector2.Abs(min), Vector2.Abs(max));
        return MathF.Max(extents.X, extents.Y);
    }

    internal byte[]? ToPng(float halfSpan)
    {
        if (paints.Count == 0 || max.X <= min.X || max.Y <= min.Y) return null;
        if (!float.IsFinite(halfSpan) || halfSpan <= 0) throw new InvalidDataException("Invalid marker scale.");
        const uint width = 132, height = 132;
        var scale = 64f / halfSpan;
        var offset = new Vector2(width, height) / 2;
        // Reject malformed art that would cross the guarded canvas. All symbols use the same scale.
        var actual = Vector2.Max(Vector2.Abs(min), Vector2.Abs(max)) * scale;
        if (actual.X > width / 2f || actual.Y > height / 2f) return null;
        using var canvas = new MagickImage(MagickColors.Transparent, width, height);
        foreach (var paint in paints)
        {
            var paths = new Paths();
            // Flash interleaves edges from different contours. Each shared edge is reversed for its opposite fill.
            var next = new Dictionary<Vector2, Queue<int>>();
            for (var i = 0; i < paint.Edges.Count; i++)
            {
                if (!next.TryGetValue(paint.Edges[i].Start, out var queue))
                    next.Add(paint.Edges[i].Start, queue = new Queue<int>());
                queue.Enqueue(i);
            }
            var used = new bool[paint.Edges.Count];
            for (var i = 0; i < used.Length; i++)
            {
                if (used[i]) continue;
                var edge = paint.Edges[i];
                var origin = edge.Start;
                var start = At(origin);
                paths.MoveToAbs(start.X, start.Y);
                var index = i;
                while (true)
                {
                    used[index] = true;
                    edge = paint.Edges[index];
                    var end = At(edge.End);
                    if (edge.Control is { } c)
                    {
                        var control = At(c);
                        paths.QuadraticCurveToAbs(control.X, control.Y, end.X, end.Y);
                    }
                    else paths.LineToAbs(end.X, end.Y);
                    if (edge.End == origin) { paths.Close(); break; }
                    if (!next.TryGetValue(edge.End, out var following) || !TryNext(following, used, out index))
                    {
                        if (paint.Ink.Stroke is null) throw new InvalidDataException("Unclosed marker fill.");
                        break;
                    }
                }
            }

            var color = paint.Ink.Color;
            static ushort Q(float v) => (ushort)MathF.Round(v * 257);
            var rgba = paint.Ink.Gradient is not null ? MagickColors.White : new MagickColor(Q(color.X), Q(color.Y), Q(color.Z), Q(color.W));
            var draw = new Drawables();
            if (paint.Ink.Stroke is { } stroke)
                draw.FillColor(MagickColors.Transparent).StrokeColor(rgba).StrokeWidth(stroke == 0 ? 1d : stroke * scale)
                    .StrokeLineCap(paint.Ink.Cap).StrokeLineJoin(paint.Ink.Join).StrokeMiterLimit(paint.Ink.Miter);
            else draw.FillColor(rgba).StrokeColor(MagickColors.Transparent)
                .FillRule(paint.Winding ? FillRule.NonZero : FillRule.EvenOdd);
            draw.Path(paths);
            if (paint.Ink.Gradient is { } gradient) DrawGradient(canvas, draw, paint, gradient, scale, offset);
            else draw.Draw(canvas);

            Vector2 At(Vector2 p) => Vector2.Transform(p, paint.Matrix) * scale + offset;
        }
        canvas.ResetPage();
        return canvas.ToByteArray(MagickFormat.Png32);
    }

    private static void DrawGradient(MagickImage canvas, Drawables draw, Paint paint, MarkerRadialGradient gradient, float scale, Vector2 offset)
    {
        if (!Matrix3x2.Invert(gradient.Matrix * paint.Matrix, out var inverse))
            throw new InvalidDataException("Singular marker gradient matrix.");
        using var mask = new MagickImage(MagickColors.Transparent, canvas.Width, canvas.Height);
        draw.Draw(mask);
        byte[] rgba;
        using (var pixels = mask.GetPixels())
            rgba = pixels.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidDataException("Unreadable marker coverage.");
        var width = (int)canvas.Width;
        for (var p = 0; p < rgba.Length; p += 4)
        {
            var coverage = rgba[p + 3];
            if (coverage == 0) continue;
            var pixel = p / 4;
            var world = (new Vector2(pixel % width + 0.5f, pixel / width + 0.5f) - offset) / scale;
            var ratio = Vector2.Transform(world, inverse).Length() * (255f / 16384f);
            var stops = gradient.Stops;
            var color = stops[^1].Color;
            for (var i = 0; i < stops.Length; i++)
            {
                if (ratio >= stops[i].Ratio) continue;
                color = i == 0 ? stops[0].Color : Vector4.Lerp(stops[i - 1].Color, stops[i].Color,
                    (ratio - stops[i - 1].Ratio) / (stops[i].Ratio - stops[i - 1].Ratio));
                break;
            }
            color = Vector4.Clamp(color * paint.Tint.Multiply + paint.Tint.Add, Vector4.Zero, new Vector4(255));
            rgba[p] = (byte)MathF.Round(color.X);
            rgba[p + 1] = (byte)MathF.Round(color.Y);
            rgba[p + 2] = (byte)MathF.Round(color.Z);
            rgba[p + 3] = (byte)MathF.Round(color.W * coverage / 255f);
        }
        using var layer = new MagickImage();
        layer.ReadPixels(rgba, new PixelReadSettings(canvas.Width, canvas.Height, StorageType.Char, PixelMapping.RGBA));
        canvas.Composite(layer, CompositeOperator.Over);
    }

    private static bool TryNext(Queue<int> queue, bool[] used, out int next)
    {
        while (queue.TryDequeue(out next))
            if (!used[next]) return true;
        next = -1;
        return false;
    }
}
