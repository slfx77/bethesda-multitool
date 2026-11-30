using BethesdaMultitool.Core.AssetBrowse;

namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     One canvas for every frame of a sprite actor's clip, in every direction, so the figure keeps its feet and its
///     size while it plays and turns. Each frame is bottom-centered on it, which is ours: the same placement Explore
///     &gt; Assets states for a Fallout FRM run ("frames bottom-centered, their stored offsets not applied (ours)"), and
///     within one Daggerfall record, whose frames all share the record's size, the same picture as the Assets pane's
///     stored offsets. The game's anchor of a moving actor is read for neither game.
/// </summary>
internal sealed class ActorSpriteCanvas
{
    /// <summary>The most one clip's frames may hold, in bytes (the Assets pane's bound for one sequence).</summary>
    internal const long MaximumClipBytes = SpriteSequenceCanvas.MaximumSequenceBytes;

    private ActorSpriteCanvas(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>The canvas width in pixels.</summary>
    internal int Width { get; }

    /// <summary>The canvas height in pixels.</summary>
    internal int Height { get; }

    /// <summary>
    ///     The canvas of a clip: as wide as its widest frame and as tall as its tallest, over every direction; null when
    ///     one canvas would exceed <see cref="AssetImagePreviewSource.MaximumFramePixels" /> pixels or the clip's placed
    ///     frames would exceed <see cref="MaximumClipBytes" /> bytes (the view states the refusal).
    /// </summary>
    /// <param name="clip">The loaded clip.</param>
    /// <returns>The canvas, or null.</returns>
    internal static ActorSpriteCanvas? For(ActorSpriteClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var width = 0;
        var height = 0;
        long frames = 0;
        foreach (var run in clip.Runs)
        {
            if (run is null)
            {
                continue;
            }

            foreach (var frame in run.Frames)
            {
                width = Math.Max(width, frame.Width);
                height = Math.Max(height, frame.Height);
                frames++;
            }
        }

        var pixels = (long)width * height;
        return width < 1 || height < 1 || pixels > AssetImagePreviewSource.MaximumFramePixels ||
               pixels * 4 * frames > MaximumClipBytes
            ? null
            : new ActorSpriteCanvas(width, height);
    }

    /// <summary>The frame's top-left corner: bottom-centered, reflected about the canvas when mirrored.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="mirrored">Whether the frame is drawn mirrored.</param>
    /// <returns>The corner.</returns>
    internal (int X, int Y) Origin(ActorSpriteFrame frame, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var x = (Width - frame.Width) / 2;
        return (mirrored ? Width - x - frame.Width : x, Height - frame.Height);
    }

    /// <summary>
    ///     The frame on a new transparent canvas: each row copied, or reversed when mirrored (the whole composite is then
    ///     the exact mirror image of the unmirrored one).
    /// </summary>
    /// <param name="frame">The frame; it fits the canvas of its clip.</param>
    /// <param name="mirrored">Whether the game draws it with u reversed.</param>
    /// <returns>Width x Height x 4 bytes of straight RGBA.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame is larger than the canvas.</exception>
    internal byte[] Compose(ActorSpriteFrame frame, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Width > Width || frame.Height > Height)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "The frame is larger than its clip's canvas.");
        }

        var (left, top) = Origin(frame, mirrored);
        var canvas = new byte[checked(4 * Width * Height)];
        var rowBytes = 4 * frame.Width;
        for (var y = 0; y < frame.Height; y++)
        {
            var source = frame.Rgba.AsSpan(y * rowBytes, rowBytes);
            var target = canvas.AsSpan(4 * ((top + y) * Width + left), rowBytes);
            if (!mirrored)
            {
                source.CopyTo(target);
                continue;
            }

            for (var x = 0; x < frame.Width; x++)
            {
                source.Slice(4 * x, 4).CopyTo(target.Slice(4 * (frame.Width - 1 - x), 4));
            }
        }

        return canvas;
    }
}
