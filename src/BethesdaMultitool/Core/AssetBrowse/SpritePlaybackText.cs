using BethesdaMultitool.Core.Media.Sprite;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The words of sprite playback: status line, rate source, placement and sequence.</summary>
internal static class SpritePlaybackText
{
    /// <summary>The status line while a sequence plays.</summary>
    internal const string PlayingKey = "AssetPreview_SpritePlaying";

    /// <summary>The status line when a sequence's canvas exceeds the pane's bounds.</summary>
    internal const string TooLargeKey = "AssetPreview_SpritePlayTooLarge";

    /// <summary>The status line of a stepped frame shown placed on its sequence's canvas.</summary>
    internal const string SteppedPlacedKey = "AssetPreview_SpriteSteppedPlaced";

    /// <summary>Every key this class and the toggle use, for the resource test.</summary>
    internal static IReadOnlyList<string> Keys { get; } =
    [
        PlayingKey,
        TooLargeKey,
        SteppedPlacedKey,
        "AssetPreview_SpriteRateStored",
        "AssetPreview_SpriteRateOurs",
        "AssetPreview_SpriteRateEngineDefault",
        "AssetPreview_SpriteRateSequencesNotApplied",
        "AssetPreview_SpriteRateStoredPeriod",
        "AssetPreview_SpriteRateNoStoredPeriod",
        "AssetPreview_SpriteRateGameTimer",
        "AssetPreview_SpriteRateTimerNotRead",
        "AssetPreview_SpriteRateBiosTicks",
        "AssetPreview_SpriteRateNotClockTimed",
        "AssetPreview_SpriteRateSteppedBySwing",
        "AssetPreview_SpritePlacementStored",
        "AssetPreview_SpritePlacementBottomCenter",
        "AssetPreview_SpriteSequenceWhole",
        "AssetPreview_SpriteSequenceDirection",
        "AssetPreview_SpriteSequenceRecord",
        "AssetPreview_SpriteSequenceImage",
        "AssetPreview_SpriteSequenceAnimation",
        "AssetPreview_SpritePlay.Content",
        "AssetPreview_SpritePlay.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"
    ];

    /// <summary>
    ///     The key of the words naming a rate and where it comes from; its value takes the frames per second {0}, the
    ///     period in milliseconds {1}, the stored period {2} and the frames a second played {3}
    ///     (<see cref="RateWords" />).
    /// </summary>
    /// <param name="source">The rate's source.</param>
    /// <returns>The resource key.</returns>
    internal static string RateKey(SpriteRateSource source) => source switch
    {
        SpriteRateSource.Stored => "AssetPreview_SpriteRateStored",
        SpriteRateSource.OursUnread => "AssetPreview_SpriteRateOurs",
        SpriteRateSource.EngineDefault => "AssetPreview_SpriteRateEngineDefault",
        SpriteRateSource.OursSequencesNotApplied => "AssetPreview_SpriteRateSequencesNotApplied",
        SpriteRateSource.StoredPeriodMilliseconds => "AssetPreview_SpriteRateStoredPeriod",
        SpriteRateSource.OursNoStoredPeriod => "AssetPreview_SpriteRateNoStoredPeriod",
        SpriteRateSource.GameTimerPeriod => "AssetPreview_SpriteRateGameTimer",
        SpriteRateSource.OursTimerNotRead => "AssetPreview_SpriteRateTimerNotRead",
        SpriteRateSource.GameBiosTicks => "AssetPreview_SpriteRateBiosTicks",
        SpriteRateSource.OursNeverClockTimed => "AssetPreview_SpriteRateNotClockTimed",
        SpriteRateSource.OursSteppedBySwing => "AssetPreview_SpriteRateSteppedBySwing",
        _ => throw new ArgumentOutOfRangeException(nameof(source))
    };

    /// <summary>A rate in words: its number (per second or a period) and where it comes from.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="rate">The rate.</param>
    /// <returns>The words.</returns>
    internal static string RateWords(IStringCatalog catalog, SpriteFrameRate rate)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Format(RateKey(rate.Source), rate.FramesPerSecond, rate.PeriodMilliseconds, rate.StoredPeriod,
            rate.PlayedFramesPerSecond);
    }

    /// <summary>The key of the words naming how frames are placed.</summary>
    /// <param name="placement">The placement rule.</param>
    /// <returns>The resource key.</returns>
    internal static string PlacementKey(SpriteFramePlacement placement) => placement switch
    {
        SpriteFramePlacement.StoredOffsets => "AssetPreview_SpritePlacementStored",
        SpriteFramePlacement.BottomCenter => "AssetPreview_SpritePlacementBottomCenter",
        _ => throw new ArgumentOutOfRangeException(nameof(placement))
    };

    /// <summary>The words naming a sequence (a direction, record, image or animation).</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="key">The sequence's key.</param>
    /// <returns>The label.</returns>
    internal static string SequenceLabel(IStringCatalog catalog, SpriteSequenceKey key)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return key.Kind switch
        {
            SpriteSequenceKind.Whole => catalog.GetString("AssetPreview_SpriteSequenceWhole"),
            SpriteSequenceKind.Direction => catalog.Format("AssetPreview_SpriteSequenceDirection", key.Index),
            SpriteSequenceKind.Record => catalog.Format("AssetPreview_SpriteSequenceRecord", key.Index),
            SpriteSequenceKind.Image => catalog.Format("AssetPreview_SpriteSequenceImage", key.Index),
            SpriteSequenceKind.Animation => catalog.Format("AssetPreview_SpriteSequenceAnimation", key.Index,
                key.Name ?? string.Empty, key.Direction),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
    }

    /// <summary>The status line while a sequence plays.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="width">The shown frame's stored width.</param>
    /// <param name="height">The shown frame's stored height.</param>
    /// <param name="index">The shown frame's index in decode order.</param>
    /// <param name="count">The decode's frame count.</param>
    /// <param name="animation">The decode's animation.</param>
    /// <param name="sequence">The playing sequence's index.</param>
    /// <param name="position">The shown frame's position in that sequence.</param>
    /// <returns>The status line.</returns>
    internal static string Status(IStringCatalog catalog, int width, int height, int index, int count,
        SpriteAnimation animation, int sequence, int position)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(animation);
        var playing = animation.Sequences[sequence];
        return catalog.Format(PlayingKey, width, height, index, count, SequenceLabel(catalog, playing.Key), position,
            playing.Frames.Count, RateWords(catalog, animation.RateOf(sequence)),
            catalog.GetString(PlacementKey(animation.Placement)));
    }

    /// <summary>
    ///     The status line of a frame stepped by hand and shown placed on its sequence's canvas (owner decision O3):
    ///     the stored frame's size, the canvas's and the placement words, so an FRM's bottom-centering says it is ours.
    /// </summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="width">The frame's stored width.</param>
    /// <param name="height">The frame's stored height.</param>
    /// <param name="canvasWidth">The canvas width.</param>
    /// <param name="canvasHeight">The canvas height.</param>
    /// <param name="index">The frame's index in decode order.</param>
    /// <param name="count">The decode's frame count.</param>
    /// <param name="placement">The placement rule.</param>
    /// <returns>The status line.</returns>
    internal static string Stepped(IStringCatalog catalog, int width, int height, int canvasWidth, int canvasHeight,
        int index, int count, SpriteFramePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Format(SteppedPlacedKey, width, height, canvasWidth, canvasHeight,
            catalog.GetString(PlacementKey(placement)), index, count);
    }
}
