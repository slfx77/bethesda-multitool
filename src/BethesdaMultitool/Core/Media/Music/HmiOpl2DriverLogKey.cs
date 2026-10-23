namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     What an <see cref="HmiOpl2Driver" /> run depended on that capture E's DRO did not check, by name
///     (<see cref="HmiOpl2DriverLog" />): A1 the session assumption [Assumed], A2 rules read from fmmidi.com and
///     checked against a second reading but never against the game (capture E exercised a key only where the FMOVER_S
///     run counts it above 0), A3 messages the driver ignores.
/// </summary>
internal enum HmiOpl2DriverLogKey
{
    /// <summary>
    ///     A1 [Assumed: DESIGN.md:62]: the song is the first after the music starts: a fresh driver, its init, the
    ///     stream's Init phase, then MELODIC.BNK and DRUM.BNK.
    /// </summary>
    FirstSong,

    /// <summary>A2 D6: no free voice, a voice was stolen (0x1ED7..0x1F7B).</summary>
    Steal,

    /// <summary>A2 D12: a note-off deferred by CC 64 (0x15B4..0x168A).</summary>
    Sustain,

    /// <summary>A2 D12: a note-off acting at once because 32 are already deferred on its channel.</summary>
    SustainOverflow,

    /// <summary>
    ///     A2 D11: a melodic note-on with the re-tune gate closed (the channel never received a pitch bend, or the
    ///     global bend switch is 0), so no re-tune.
    /// </summary>
    RetuneGate,

    /// <summary>A2 D9/D13: a note levelled with the channel volume CC 121 set (no CC 7 since that CC 121).</summary>
    VolumeFromCc121,

    /// <summary>
    ///     A2 D1/D9: a note levelled with the image's initial channel volume (no CC 7 or CC 121 since load).
    /// </summary>
    VolumeFromImage,

    /// <summary>
    ///     A2 D5: a program change while a voice of its channel sounds: a later CC 7 tests the NEW program's connection
    ///     (0x17F9).
    /// </summary>
    ProgramLive,

    /// <summary>A2 D11: a non-center pitch bend computed.</summary>
    BendNonCenter,

    /// <summary>A2 D14: a pitch bend under a sounding voice.</summary>
    BendLive,

    /// <summary>A2 D13: CC 7 under a sounding voice (0x237F).</summary>
    Cc7Live,

    /// <summary>A2 D13: CC 121 under a sounding voice (0x174F..0x17D2).</summary>
    Cc121Live,

    /// <summary>A2 D13: CC 121 while note-offs are deferred (they stay deferred).</summary>
    Cc121Deferred,

    /// <summary>A2 D13: CC 123 under a sounding voice (0x16E9..0x174A).</summary>
    Cc123Live,

    /// <summary>A2 D8/D9: a connection-1 (additive) record keyed: C0 bit 0 set, both operators levelled.</summary>
    AdditiveRecord,

    /// <summary>A2 D9: a drum modulator levelled through channel 9's melodic program (0x13BC..0x13E0).</summary>
    DrumModulator,

    /// <summary>A2 D3: an unconverted record (125 to 127) used.</summary>
    UnconvertedRecord,

    /// <summary>A2 D1/D10/D11: a frequency read past its table (key below 12 or above 114).</summary>
    FrequencyOutsideTable,

    /// <summary>A2 D1/D9: a volume read past its table (level index 64 or more).</summary>
    VolumeOutsideTable,

    /// <summary>A2 D6/D10: key 0 keyed: its voice reads as free.</summary>
    KeyZero,

    /// <summary>A2 D9/D13: a controller data byte of 0x80 or more kept raw (128 levels as 127: Inferred).</summary>
    DataByte128,

    /// <summary>A2 D5: a program byte of 0x80 or more stored.</summary>
    ProgramByte128,

    /// <summary>A3 D4: a message status the driver ignores.</summary>
    IgnoredStatus,

    /// <summary>A3 D13: a controller the driver ignores.</summary>
    IgnoredController,

    /// <summary>A3 D14: a pitch bend on channel 9, ignored.</summary>
    IgnoredDrumBend,
}
