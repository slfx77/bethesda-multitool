using System.Numerics;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Draws a speech frame's bound part poses on the CPU, for headless inspection of what each sample moved.</summary>
/// <remarks>
///     <para>
///         This is a diagnostic view, not the game's renderer: every part is drawn in its bound geometry block's local
///         frame (shape and node transforms, skinning, textures and materials are not applied), as flat-shaded,
///         double-sided triangles in one fixed color per part kind, lit from the camera side, through a depth buffer
///         in which a larger Y is nearer. That frame is shared by the shipped Fallout 3/New Vegas face parts, which are
///         authored in one head-local space; a part from another space would be drawn where its own coordinates put it.
///     </para>
///     <para>
///         Rendering is deterministic for a given rig, frame and view: parts are drawn in the rig's order, triangles in
///         TRI order, and a later fragment replaces an earlier one only when strictly nearer.
///     </para>
/// </remarks>
internal static class ActorSpeechFrameRenderer
{
    /// <summary>The smallest accepted image edge.</summary>
    internal const int MinimumSize = 32;

    /// <summary>The largest accepted image edge.</summary>
    internal const int MaximumSize = 4096;

    /// <summary>The fraction of the framed extent left empty on each side.</summary>
    private const float Margin = 0.1f;

    /// <summary>The background color, opaque.</summary>
    internal static readonly (byte R, byte G, byte B) Background = (24, 24, 28);

    /// <summary>The direction toward the light: from the camera side (+Y) and a little above (+Z).</summary>
    private static readonly Vector3 _light = Vector3.Normalize(new Vector3(0f, 1f, 0.35f));

    /// <summary>Frames the bound parts' rest poses for every frame of a run.</summary>
    /// <param name="rig">The rig whose bound parts are framed.</param>
    /// <param name="width">The image width, <see cref="MinimumSize" /> to <see cref="MaximumSize" />.</param>
    /// <param name="height">The image height, <see cref="MinimumSize" /> to <see cref="MaximumSize" />.</param>
    /// <returns>The fixed view.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is outside the accepted range.</exception>
    /// <exception cref="InvalidOperationException">The rig has no bound part.</exception>
    internal static ActorSpeechRenderView CreateView(ActorSpeechRig rig, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ValidateSize(width, nameof(width));
        ValidateSize(height, nameof(height));
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var part in rig.Parts)
        {
            if (part.Status != ActorSpeechPartStatus.Bound)
            {
                continue;
            }

            foreach (var vertex in part.RestPose.Span)
            {
                minimum = Vector3.Min(minimum, vertex);
                maximum = Vector3.Max(maximum, vertex);
            }
        }

        if (!float.IsFinite(minimum.X))
        {
            throw new InvalidOperationException("The rig has no bound part to frame.");
        }

        var extentRight = MathF.Max(maximum.X - minimum.X, 1e-3f) * (1f + 2f * Margin);
        var extentUp = MathF.Max(maximum.Z - minimum.Z, 1e-3f) * (1f + 2f * Margin);
        var scale = MathF.Min(width / extentRight, height / extentUp);
        return new ActorSpeechRenderView(width, height, -(minimum.X + maximum.X) / 2f, (minimum.Z + maximum.Z) / 2f,
            scale, minimum, maximum);
    }

    /// <summary>The fixed base color of a part kind.</summary>
    internal static (byte R, byte G, byte B) BaseColor(ActorSpeechPartKind kind) => kind switch
    {
        ActorSpeechPartKind.Head => (214, 170, 140),
        ActorSpeechPartKind.Mouth => (128, 48, 52),
        ActorSpeechPartKind.TeethLower or ActorSpeechPartKind.TeethUpper => (236, 232, 214),
        ActorSpeechPartKind.Tongue => (196, 96, 102),
        _ => (226, 228, 236)
    };

    /// <summary>Draws one frame's bound part poses into a new opaque RGBA image.</summary>
    /// <param name="rig">The rig the frame was evaluated by; supplies the parts' triangles and order.</param>
    /// <param name="frame">The evaluated frame.</param>
    /// <param name="view">The run's fixed view.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    /// <returns>Width x height RGBA bytes, rows from the top.</returns>
    internal static byte[] Render(ActorSpeechRig rig, ActorSpeechFrame frame, ActorSpeechRenderView view,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(view);
        if (!ReferenceEquals(frame.Rig, rig)) throw new ArgumentException("The frame belongs to another immutable actor rig.", nameof(frame));
        ValidateSize(view.Width, nameof(view));
        ValidateSize(view.Height, nameof(view));
        var pixels = new byte[view.Width * view.Height * 4];
        for (var index = 0; index < pixels.Length; index += 4)
        {
            pixels[index] = Background.R;
            pixels[index + 1] = Background.G;
            pixels[index + 2] = Background.B;
            pixels[index + 3] = 255;
        }

        var depth = new float[view.Width * view.Height];
        Array.Fill(depth, float.NegativeInfinity);
        foreach (var part in rig.Parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (part.Status != ActorSpeechPartStatus.Bound)
            {
                continue;
            }

            var color = BaseColor(part.Kind);
            var vertices = frame.GetPose(part).Span;
            var triangles = part.Triangles.Span;
            for (var offset = 0; offset + 2 < triangles.Length; offset += 3)
            {
                DrawTriangle(pixels, depth, view, vertices[triangles[offset]], vertices[triangles[offset + 1]],
                    vertices[triangles[offset + 2]], color);
            }
        }

        return pixels;
    }

    /// <summary>Rejects an image edge outside the accepted range.</summary>
    private static void ValidateSize(int size, string name)
    {
        if (size is < MinimumSize or > MaximumSize)
        {
            throw new ArgumentOutOfRangeException(name, size, "The image edge must be 32 to 4096 pixels.");
        }
    }

    /// <summary>Fills one flat-shaded, double-sided triangle at pixel centers, keeping strictly nearer fragments.</summary>
    private static void DrawTriangle(byte[] pixels, float[] depth, ActorSpeechRenderView view, Vector3 a, Vector3 b,
        Vector3 c, (byte R, byte G, byte B) color)
    {
        var normal = Vector3.Cross(b - a, c - a);
        var length = normal.Length();
        if (!(length > 0f))
        {
            return;
        }

        var shade = 0.3f + 0.7f * MathF.Abs(Vector3.Dot(normal / length, _light));
        var red = (byte)MathF.Round(color.R * shade);
        var green = (byte)MathF.Round(color.G * shade);
        var blue = (byte)MathF.Round(color.B * shade);
        var p0 = Project(view, a);
        var p1 = Project(view, b);
        var p2 = Project(view, c);
        var area = Edge(p0, p1, p2);
        if (MathF.Abs(area) < 1e-12f)
        {
            return;
        }

        var minX = Math.Max(0, (int)MathF.Floor(MathF.Min(p0.X, MathF.Min(p1.X, p2.X))));
        var maxX = Math.Min(view.Width - 1, (int)MathF.Ceiling(MathF.Max(p0.X, MathF.Max(p1.X, p2.X))));
        var minY = Math.Max(0, (int)MathF.Floor(MathF.Min(p0.Y, MathF.Min(p1.Y, p2.Y))));
        var maxY = Math.Min(view.Height - 1, (int)MathF.Ceiling(MathF.Max(p0.Y, MathF.Max(p1.Y, p2.Y))));
        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var sample = new Vector2(x + 0.5f, y + 0.5f);
                var w0 = Edge(p1, p2, sample) / area;
                var w1 = Edge(p2, p0, sample) / area;
                var w2 = Edge(p0, p1, sample) / area;
                if (w0 < 0f || w1 < 0f || w2 < 0f)
                {
                    continue;
                }

                var index = y * view.Width + x;
                var nearness = w0 * a.Y + w1 * b.Y + w2 * c.Y;
                if (!(nearness > depth[index]))
                {
                    continue;
                }

                depth[index] = nearness;
                pixels[index * 4] = red;
                pixels[index * 4 + 1] = green;
                pixels[index * 4 + 2] = blue;
            }
        }
    }

    /// <summary>Projects a model point to pixel coordinates: right is -X, up is +Z, rows grow downward.</summary>
    private static Vector2 Project(ActorSpeechRenderView view, Vector3 point) =>
        new((-point.X - view.CenterRight) * view.PixelsPerUnit + view.Width / 2f,
            view.Height / 2f - (point.Z - view.CenterUp) * view.PixelsPerUnit);

    /// <summary>The signed doubled area of the triangle a, b, p.</summary>
    private static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
}
