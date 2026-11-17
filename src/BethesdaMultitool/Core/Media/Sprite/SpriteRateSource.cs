namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>Where a playback rate comes from.</summary>
internal enum SpriteRateSource
{
    /// <summary>
    ///     The file stores it (a Fallout FRM's non-zero fps word), played as the game's whole-millisecond delay
    ///     (<see cref="SpriteFrameRate.Delay" />).
    /// </summary>
    Stored,

    /// <summary>Ours: the game program's clock is not read.</summary>
    OursUnread,

    /// <summary>
    ///     The game's default for a file that stores 0: Fallout 1 and 2 read 0 as 10 frames a second (0x41976F and
    ///     0x418F43: <c>mov eax, 0xa</c>), a 100 ms delay.
    /// </summary>
    EngineDefault,

    /// <summary>Ours, frames in stored order: a Tactics file's sequences and Anim Rates not applied.</summary>
    OursSequencesNotApplied,

    /// <summary>
    ///     The image's stored frame period in milliseconds (Battlespire BHDR +0x10): GAME.EXE's clock gains 5 ms 200
    ///     times a second and a texture draw takes frame ((clock mod 100,000) / period) mod frames from the image's
    ///     own BHDR copy (0x8A0E3..0x8A106), read and confirmed.
    /// </summary>
    StoredPeriodMilliseconds,

    /// <summary>Ours: the file stores no frame period here (0).</summary>
    OursNoStoredPeriod,

    /// <summary>
    ///     The record's stored frame period (a TEXTURE.nnn descriptor +0x16) over FALL.EXE's game timer, read and
    ///     confirmed (<see cref="SpriteAnimation.DaggerfallTimerUnitsPerSecond" />).
    /// </summary>
    GameTimerPeriod,

    /// <summary>
    ///     Ours: Redguard divides a timer (measured at about 800 units a second, not read) by a period stored per
    ///     image; which field of a TEXBSI image holds it is not established.
    /// </summary>
    OursTimerNotRead,

    /// <summary>
    ///     Two BIOS ticks a frame: FALL.EXE draws Daggerfall's riding view picture (BIOS tick &gt;&gt; 1) &amp; 3
    ///     (0x107CA..0x107D8), read and confirmed (<see cref="SpriteAnimation.DaggerfallHorseHeadFrameTicks" />).
    /// </summary>
    GameBiosTicks,

    /// <summary>
    ///     Ours: the image stores a frame period of 0, which Battlespire's clock cannot time (GAME.EXE divides the
    ///     clock by the period at 0x8A0F2 with no guard); no retail multi-frame image stores 0.
    /// </summary>
    OursNeverClockTimed,

    /// <summary>
    ///     Ours: FALL.EXE steps a weapon's pictures with its state, so they have no rate of their own: a melee swing's
    ///     picture lasts 3 x (115 - a character value) timer units (0x731E3..0x73202, confirmed); the script at
    ///     0x1875B7 (inferred to be the bow) steps one picture a rendered frame (read, not repeated).
    /// </summary>
    OursSteppedBySwing
}
