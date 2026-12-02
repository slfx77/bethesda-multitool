// SPDX-License-Identifier: 0BSD
using System.Numerics;
using ImageMagick;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Reads solid and radial fills, quadratic contours and strokes in the retail marker symbol definitions.</summary>
internal static class MarkerFlashShape
{
    private sealed record Style(MarkerInk Ink, List<MarkerEdge> Edges);

    internal static void Paint(MarkerFlashBits bits, int kind, Matrix3x2 matrix, MarkerColorTransform tint,
        MarkerFlashDrawing picture)
    {
        bits.SkipRectangle();
        var winding = false;
        if (kind == 83)
        {
            bits.SkipRectangle();
            winding = (bits.Byte() & 4) != 0;
        }

        Style[] fills = [], lines = [];
        var ordered = new List<Style>();
        var fillBits = 0;
        var lineBits = 0;
        Styles();
        Style? left = null, right = null, line = null;
        var point = Vector2.Zero;
        for (var record = 0; record < 65_536; record++)
        {
            if (bits.Unsigned(1) == 0)
            {
                var flags = bits.Unsigned(5);
                if (flags == 0)
                {
                    foreach (var style in ordered) picture.Add(style.Ink, style.Edges, matrix, tint, winding);
                    return;
                }
                if ((flags & 1) != 0)
                {
                    var n = bits.Unsigned(5);
                    point = new(bits.Signed(n), bits.Signed(n));
                }
                if ((flags & 2) != 0) left = Select(fills, bits.Unsigned(fillBits));
                if ((flags & 4) != 0) right = Select(fills, bits.Unsigned(fillBits));
                if ((flags & 8) != 0) line = Select(lines, bits.Unsigned(lineBits));
                // This record selects from its old bank. Later style indices address the newly appended bank.
                if ((flags & 16) != 0) Styles();
                continue;
            }

            var straight = bits.Unsigned(1) != 0;
            var width = bits.Unsigned(4) + 2;
            var start = point;
            Vector2? control = null;
            if (!straight)
            {
                control = start + new Vector2(bits.Signed(width), bits.Signed(width));
                point = control.Value + new Vector2(bits.Signed(width), bits.Signed(width));
            }
            else if (bits.Unsigned(1) != 0) point += new Vector2(bits.Signed(width), bits.Signed(width));
            else if (bits.Unsigned(1) != 0) point.Y += bits.Signed(width);
            else point.X += bits.Signed(width);

            var edge = new MarkerEdge(start, control, point);
            if (!ReferenceEquals(left, right))
            {
                left?.Edges.Add(edge.Reversed());
                right?.Edges.Add(edge);
            }
            line?.Edges.Add(edge);
        }
        throw new InvalidDataException("Too many marker shape records.");

        void Styles()
        {
            var count = StyleCount();
            fills = new Style[count];
            for (var i = 0; i < count; i++) fills[i] = new(Fill(), []);
            lines = new Style[StyleCount()];
            for (var i = 0; i < lines.Length; i++)
            {
                var strokeWidth = bits.Word();
                var cap = LineCap.Round;
                var join = LineJoin.Round;
                var limit = 4u;
                var filled = false;
                if (kind == 83)
                {
                    cap = bits.Unsigned(2) switch
                    {
                        0 => LineCap.Round,
                        1 => LineCap.Butt,
                        2 => LineCap.Square,
                        _ => throw new InvalidDataException("Invalid marker stroke cap.")
                    };
                    join = bits.Unsigned(2) switch
                    {
                        0 => LineJoin.Round,
                        1 => LineJoin.Bevel,
                        2 => LineJoin.Miter,
                        _ => throw new InvalidDataException("Invalid marker stroke join.")
                    };
                    filled = bits.Unsigned(1) != 0;
                    bits.Unsigned(11);
                    if (join == LineJoin.Miter) limit = Math.Max(1u, (uint)Math.Ceiling(bits.Word() / 256d));
                }
                var ink = filled ? Fill() : new MarkerInk(bits.Color(kind is 32 or 83));
                lines[i] = new(ink with { Stroke = strokeWidth, Cap = cap, Join = join, Miter = limit }, []);
            }
            if (ordered.Count + fills.Length + lines.Length > 2048)
                throw new InvalidDataException("Too many marker shape styles.");
            ordered.AddRange(fills);
            ordered.AddRange(lines);
            fillBits = bits.Unsigned(4);
            lineBits = bits.Unsigned(4);
        }

        int StyleCount()
        {
            var count = bits.Byte();
            if (count == 255 && kind != 2) count = bits.Word();
            if (count > 512) throw new InvalidDataException("Too many marker paint styles.");
            return count;
        }

        MarkerInk Fill()
        {
            var type = bits.Byte();
            if (type == 0) return new(bits.Color(kind is 32 or 83));
            if (type != 0x12) throw new InvalidDataException("Unsupported marker fill.");
            var gradientMatrix = bits.Matrix();
            var flags = bits.Byte();
            if (flags is < 1 or > 15)
                throw new InvalidDataException("Unsupported radial gradient spread, interpolation or stop count.");
            var stops = new MarkerGradientStop[flags];
            for (var i = 0; i < stops.Length; i++)
            {
                var ratio = bits.Byte();
                if (i > 0 && ratio < stops[i - 1].Ratio) throw new InvalidDataException("Unsorted gradient stops.");
                stops[i] = new(ratio, bits.Color(kind is 32 or 83));
            }
            return new(new Vector4(255), Gradient: new(gradientMatrix, stops));
        }

    }

    private static Style? Select(Style[] styles, int index)
    {
        if (index == 0) return null;
        if (index < 1 || index > styles.Length) throw new InvalidDataException("Missing marker paint style.");
        return styles[index - 1];
    }
}
