namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>Where a playback rate comes from.</summary>
internal enum SpriteRateSource
{
    /// <summary>The file stores it (a Fallout FRM's non-zero fps word).</summary>
    Stored,

    /// <summary>Ours: the game program's clock is not read.</summary>
    OursUnread,

    /// <summary>Ours: the file stores 0, the engine's default, which is not read.</summary>
    OursEngineDefaultUnread,

    /// <summary>Ours, frames in stored order: a Tactics file's sequences and Anim Rates not applied.</summary>
    OursSequencesNotApplied,

    /// <summary>
    ///     The image's stored frame period in milliseconds (Battlespire BHDR +0x10): GAME.EXE's clock is milliseconds
    ///     and its frame is (clock / period) mod frames, read for the sky and water; that the same field times every
    ///     other animated image is inferred.
    /// </summary>
    StoredPeriodMilliseconds,

    /// <summary>Ours: the file stores no frame period here (0).</summary>
    OursNoStoredPeriod,

    /// <summary>
    ///     Ours: the record stores a frame period the game divides its timer by (a TEXTURE.nnn descriptor +0x16), but
    ///     the timer's unit is not read, so the period is not applied.
    /// </summary>
    OursPeriodUnitUnread,

    /// <summary>
    ///     Ours: Redguard divides a timer (measured at about 800 units a second, not read) by a period stored per
    ///     image; which field of a TEXBSI image holds it is not established.
    /// </summary>
    OursTimerNotRead
}
