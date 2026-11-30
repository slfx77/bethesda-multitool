using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     One direction of a sprite actor's clip: its frames in play order, the rate the game plays them at and where that
///     rate comes from (<see cref="SpriteFrameRate" />, the words Explore &gt; Assets already states), and whether the
///     game draws the direction as stored art with its columns reversed.
/// </summary>
internal sealed class ActorSpriteRun
{
    /// <summary>Creates a run.</summary>
    /// <param name="frames">The frames in play order; at least one.</param>
    /// <param name="rate">The rate; a run of two or more frames needs a playable one.</param>
    /// <param name="mirrored">
    ///     True when the game draws this direction from stored art with u reversed. Only a read of the game's own draw may
    ///     set it (Daggerfall's draw-entry bit 0x20, for example); no adapter infers it.
    /// </param>
    /// <param name="source">What the frames are, for the status line: "HMWARRAB.FRM", "TEXTURE.255 record 3".</param>
    /// <exception cref="ArgumentException">No frames, or a blank source.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Two or more frames with a rate that times no frame.</exception>
    internal ActorSpriteRun(IReadOnlyList<ActorSpriteFrame> frames, SpriteFrameRate rate, bool mirrored, string source)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (frames.Count == 0)
        {
            throw new ArgumentException("A run holds at least one frame.", nameof(frames));
        }

        if (frames.Count > 1 && !rate.IsPlayable)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), "Several frames need a rate that times a frame.");
        }

        Frames = frames;
        Rate = rate;
        Mirrored = mirrored;
        Source = source;
    }

    /// <summary>The frames, in play order.</summary>
    internal IReadOnlyList<ActorSpriteFrame> Frames { get; }

    /// <summary>The rate and its source.</summary>
    internal SpriteFrameRate Rate { get; }

    /// <summary>Whether the game draws this direction mirrored (u reversed).</summary>
    internal bool Mirrored { get; }

    /// <summary>The file or record the frames come from.</summary>
    internal string Source { get; }

    /// <summary>The bytes the run's frames hold.</summary>
    internal long ByteCount => Frames.Sum(static frame => frame.ByteCount);
}
