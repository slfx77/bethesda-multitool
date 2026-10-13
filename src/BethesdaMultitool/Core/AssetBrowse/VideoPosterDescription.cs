using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What a movie's gallery tile says beside its poster: the stored frame size, the display frame count, the player's
///     running time and the audio tracks its decoder describes. <see cref="AssetVideoPosterSource" /> reads it off the
///     player's decoder when the movie is opened, and <see cref="VideoPosterDescriptionStore" /> keeps it beside the
///     stored poster, so a later visit that finds both shows the tile without opening the movie.
/// </summary>
internal sealed record VideoPosterDescription
{
    /// <summary>Records one opened movie's description, refusing values no tile can show.</summary>
    /// <param name="width">The stored frame width in pixels, positive.</param>
    /// <param name="height">The stored frame height in pixels, positive.</param>
    /// <param name="frameCount">The display frames the player steps through, positive.</param>
    /// <param name="duration">The player's running time, nonnegative, or null when the decoder states none.</param>
    /// <param name="audioTrackCount">The audio tracks the decoder describes, played or not.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size or count is out of range, or the duration is negative.</exception>
    internal VideoPosterDescription(int width, int height, int frameCount, TimeSpan? duration, int audioTrackCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfNegative(audioTrackCount);
        if (duration < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), duration, "A movie's running time is never negative.");
        }

        Width = width;
        Height = height;
        FrameCount = frameCount;
        Duration = duration;
        AudioTrackCount = audioTrackCount;
    }

    /// <summary>Stored frame width in pixels, as the player presents it.</summary>
    internal int Width { get; }

    /// <summary>Stored frame height in pixels, as the player presents it (Smacker's doubled height included).</summary>
    internal int Height { get; }

    /// <summary>Display frames, the count the player steps through.</summary>
    internal int FrameCount { get; }

    /// <summary>The player's running time, or null when the decoder states none.</summary>
    internal TimeSpan? Duration { get; }

    /// <summary>Audio tracks the decoder describes, played or not.</summary>
    internal int AudioTrackCount { get; }

    /// <summary>The caption's description: the stored frame size and the frame count.</summary>
    internal AssetImageInfo ImageInfo => new(Width, Height, FrameCount);

    /// <summary>The browse metadata a gallery tile keeps beside the poster: one video track, its size and duration.</summary>
    internal MediaFileMetadata Metadata => new(Duration, AudioTrackCount, 1, Width, Height);
}
