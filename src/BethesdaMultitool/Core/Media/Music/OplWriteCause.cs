namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     Why <see cref="HmiOpl2Driver" /> made a register write (the rule it belongs to, for receipts and tests).
/// </summary>
internal enum OplWriteCause
{
    /// <summary>D2: driver init (0x01, B0-B8, BD).</summary>
    Init,

    /// <summary>D7: the release-rate kill of a voice's carrier, before its instrument.</summary>
    KillCarrier,

    /// <summary>D7: the release-rate kill of a voice's modulator.</summary>
    KillModulator,

    /// <summary>D8: the modulator's 0x20 byte.</summary>
    RestoreModulator20,

    /// <summary>D8: the modulator's 0x40 byte (the bank's KSL and TL).</summary>
    RestoreModulator40,

    /// <summary>D8: the modulator's 0x60 byte.</summary>
    RestoreModulator60,

    /// <summary>D8: the modulator's 0x80 byte.</summary>
    RestoreModulator80,

    /// <summary>D8: C0, feedback &lt;&lt; 1 | connection.</summary>
    RestoreC0,

    /// <summary>D8: the modulator's wave select.</summary>
    RestoreModulatorE0,

    /// <summary>D8: the carrier's 0x20 byte.</summary>
    RestoreCarrier20,

    /// <summary>D8: the carrier's 0x60 byte.</summary>
    RestoreCarrier60,

    /// <summary>D8: the carrier's 0x80 byte.</summary>
    RestoreCarrier80,

    /// <summary>D8: the carrier's wave select.</summary>
    RestoreCarrierE0,

    /// <summary>D9: a note's modulator level (additive connection only).</summary>
    LevelModulator,

    /// <summary>D9: a note's carrier level.</summary>
    LevelCarrier,

    /// <summary>D10: the F-number's low byte.</summary>
    FrequencyA0,

    /// <summary>D10: B0 with the key bit clear, before the key-on.</summary>
    FrequencyKeyOff,

    /// <summary>D10: B0 with the key bit set.</summary>
    FrequencyKeyOn,

    /// <summary>D11: a re-tuned or bent F-number's low byte.</summary>
    BendA0,

    /// <summary>D11: a re-tuned or bent B0, key bit set.</summary>
    BendB0,

    /// <summary>D12: a note-off's key-off.</summary>
    KeyOff,

    /// <summary>D6/D12: the key-off of a voice taken for a new note.</summary>
    StealKeyOff,

    /// <summary>D13: CC 123's key-off.</summary>
    AllNotesOffKeyOff,

    /// <summary>D13: CC 7's re-level of a sounding voice's modulator (additive connection only).</summary>
    VolumeModulator,

    /// <summary>D13: CC 7's re-level of a sounding voice's carrier.</summary>
    VolumeCarrier,
}
