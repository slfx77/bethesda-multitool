namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     What a QBN diagnostic reports. None of them refuses the file: a refusal is <c>DaggerfallQbnFile.TryParse</c>
///     returning false.
/// </summary>
internal enum DaggerfallQbnDiagnosticKind
{
    /// <summary>The section offsets differ from the compiler's writer order (the file still tiles).</summary>
    SectionOrder,

    /// <summary>Section 1, 2 or 5 holds records; no 1.07 code reads them.</summary>
    UnusedSectionPopulated,

    /// <summary>Header byte 0x0F bit 0 and the presence of a symbol table disagree (they agree on 232/232 retail files).</summary>
    SymbolFlagDisagrees,

    /// <summary>A record's leading u16 is not its position in its section (4,521/4,521 agree on retail).</summary>
    RecordIndexMismatch,

    /// <summary>An action's opcode has no entry in the operand-count table.</summary>
    OpcodeOutsideTable,

    /// <summary>An action's stored operand count differs from COUNT.DAT's, which the loader writes over it.</summary>
    OperandCountDiffers,

    /// <summary>An operand count outside 0..5 was clamped to the five slots.</summary>
    OperandCountOutOfRange,

    /// <summary>A reference's stored section word (+5) differs from the section its packed reference decodes to.</summary>
    OperandSectionDisagrees,

    /// <summary>A reference's stored index (+7) differs from the index its packed reference decodes to.</summary>
    OperandIndexDisagrees,

    /// <summary>A reference's stored index is 256 or more and its low byte is the packed index: the packing aliases it.</summary>
    OperandIndexAliases,

    /// <summary>A reference's decoded index is past the end of its section.</summary>
    OperandIndexOutOfRange,

    /// <summary>A reference decodes to a section outside 0..9, or to one with no typed records (1, 2, 5 or 8).</summary>
    OperandSectionInvalid,

    /// <summary>A place's scope byte is not 0, 1 or 2.</summary>
    PlaceScopeUnknown,

    /// <summary>A clock's kind is past the six-entry tables (0..5).</summary>
    ClockKindUnknown,

    /// <summary>A clock endpoint its kind uses is outside the section its flags select.</summary>
    ClockEndpointOutOfRange,

    /// <summary>No state carries the clock's hash, so its expiry sets nothing (3 retail clocks).</summary>
    ClockWithoutState,

    /// <summary>A symbol name fills its 20 bytes with no NUL.</summary>
    SymbolNameUnterminated,

    /// <summary>A symbol names a section or index that holds no named record.</summary>
    SymbolOutOfRange,

    /// <summary>COUNT.DAT gives an opcode a count different from the baked table of the chosen build.</summary>
    CountTableDiffers,

    /// <summary>A COUNT.DAT byte is not an operand count '0'..'5'; the baked value is used.</summary>
    CountTableEntryInvalid,

    /// <summary>COUNT.DAT is shorter than the build's opcode table; the baked values fill the rest.</summary>
    CountTableShort,

    /// <summary>The quest's QBN did not parse (its bytes stay available raw).</summary>
    ProgramUnreadable,

    /// <summary>A QBN without a QRC of the same name: the game finds no text for it.</summary>
    TextMissing,

    /// <summary>A message id the program uses is absent from the paired QRC.</summary>
    MessageMissing,

    /// <summary>A QRC macro whose name hash matches no item, place, NPC, foe or clock (the game's lookup order).</summary>
    MacroUnresolved,

    /// <summary>Bytes follow the counted sections of a demo program.</summary>
    TrailingBytes
}

/// <summary>One finding about a quest program, its opcode table or its pairing.</summary>
/// <param name="Kind">What is reported.</param>
/// <param name="Message">The specifics, in plain text.</param>
internal sealed record DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind Kind, string Message);
