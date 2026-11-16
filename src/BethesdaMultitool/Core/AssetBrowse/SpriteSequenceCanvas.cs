using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One canvas for a playing sequence: its size and each frame's origin on it, in sequence order.</summary>
/// <param name="Width">The canvas width in pixels.</param>
/// <param name="Height">The canvas height in pixels.</param>
/// <param name="Origins">Each frame's top-left corner on the canvas, in sequence order.</param>
internal sealed record SpriteSequenceCanvas(int Width, int Height, IReadOnlyList<(int X, int Y)> Origins)
{
    /// <summary>The most the placed frames of one sequence may hold, in bytes.</summary>
    internal const long MaximumSequenceBytes = 64L * 1024 * 1024;

    /// <summary>The canvas of one sequence, or null when it would exceed the pane's bounds.</summary>
    /// <param name="animation">The decode's animation.</param>
    /// <param name="sequence">The sequence's index in <see cref="SpriteAnimation.Sequences" />.</param>
    /// <param name="frameSizes">Every decoded frame's stored size, in decode order.</param>
    /// <returns>The canvas, or null over <see cref="AssetImagePreviewSource.MaximumFramePixels" /> pixels or
    ///     <see cref="MaximumSequenceBytes" /> bytes of placed frames.</returns>
    internal static SpriteSequenceCanvas? For(SpriteAnimation animation, int sequence,
        (int Width, int Height)[] frameSizes)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(frameSizes);
        var frames = animation.Sequences[sequence].Frames;
        int width, height;
        var origins = new (int X, int Y)[frames.Count];
        // Owner decision O2's branch point: a third SpriteFramePlacement value (FRM offsets accumulated) goes here.
        if (animation.Placement == SpriteFramePlacement.BottomCenter)
        {
            width = frames.Max(frame => frameSizes[frame].Width);
            height = frames.Max(frame => frameSizes[frame].Height);
            for (var p = 0; p < frames.Count; p++)
            {
                var (w, h) = frameSizes[frames[p]];
                origins[p] = ((width - w) / 2, height - h);
            }
        }
        else
        {
            var left = frames.Min(frame => animation.Offsets[frame].X);
            var top = frames.Min(frame => animation.Offsets[frame].Y);
            var right = frames.Max(frame => animation.Offsets[frame].X + frameSizes[frame].Width);
            var bottom = frames.Max(frame => animation.Offsets[frame].Y + frameSizes[frame].Height);
            width = right - left;
            height = bottom - top;
            for (var p = 0; p < frames.Count; p++)
            {
                origins[p] = (animation.Offsets[frames[p]].X - left, animation.Offsets[frames[p]].Y - top);
            }
        }

        var pixels = (long)width * height;
        return width < 1 || height < 1 || pixels > AssetImagePreviewSource.MaximumFramePixels ||
               pixels * SpriteSheetComposer.BytesPerPixel * frames.Count > MaximumSequenceBytes
            ? null
            : new SpriteSequenceCanvas(width, height, origins);
    }

    /// <summary>One frame copied whole-pixel onto a new transparent canvas (any 4-byte layout).</summary>
    /// <param name="position">The frame's position in the sequence.</param>
    /// <param name="width">The frame's width.</param>
    /// <param name="height">The frame's height.</param>
    /// <param name="pixels">The frame's 4-byte pixels, rows top to bottom.</param>
    /// <returns>The canvas's pixels, the frame at its origin and every other pixel zero.</returns>
    /// <exception cref="ArgumentException">The pixels do not match the size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The frame does not fit the canvas at its origin.</exception>
    internal byte[] Compose(int position, int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if ((long)width * height * SpriteSheetComposer.BytesPerPixel != pixels.Length)
        {
            throw new ArgumentException("The frame's bytes do not match its size.", nameof(pixels));
        }

        var (x, y) = Origins[position];
        if (x < 0 || y < 0 || x + width > Width || y + height > Height)
        {
            throw new ArgumentOutOfRangeException(nameof(position), "The frame does not fit the canvas.");
        }

        var stride = Width * SpriteSheetComposer.BytesPerPixel;
        var canvas = new byte[checked(stride * Height)];
        var row = width * SpriteSheetComposer.BytesPerPixel;
        for (var line = 0; line < height; line++)
        {
            pixels.AsSpan(line * row, row)
                .CopyTo(canvas.AsSpan((y + line) * stride + x * SpriteSheetComposer.BytesPerPixel, row));
        }

        return canvas;
    }
}
