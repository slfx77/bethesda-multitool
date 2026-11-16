namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>The DIAL dialog type (xEdit wbDialogTypeEnum, wbDefinitionsTES3.pas:477-484).</summary>
public enum Tes3DialogType : byte
{
    RegularTopic = 0,
    Voice = 1,
    Greeting = 2,
    Persuasion = 3,
    Journal = 4
}

/// <summary>
///     A Morrowind INFO as stored (wbDefinitionsTES3.pas:1360-1380): its ids, DATA, speaker filters, SCVR conditions,
///     the BNAM result text and the commands read from it (<see cref="Tes3InfoDetailReader.ReadResult" />, ours).
/// </summary>
public sealed record Tes3InfoDetail
{
    /// <summary>INAM, the response id.</summary>
    public string Id { get; init; } = "";

    /// <summary>PNAM, the previous response id (empty for the first).</summary>
    public string PreviousId { get; init; } = "";

    /// <summary>NNAM, the next response id.</summary>
    public string NextId { get; init; } = "";

    /// <summary>
    ///     The INFO DATA length: 12 on PC and the 2002 Xbox master, 8 on the GOTY Xbox master (measured).
    /// </summary>
    public int DataLength { get; init; }

    /// <summary>DATA byte 0 (values 0 to 4; null for another value).</summary>
    public Tes3DialogType? DialogType { get; init; }

    /// <summary>DATA u32 at 4 (12 bytes) or u16 at 2 (8 bytes): the disposition, or a journal entry's index.</summary>
    public int DispositionOrIndex { get; init; }

    /// <summary>Speaker faction rank (s8; -1 none).</summary>
    public int SpeakerRank { get; init; } = -1;

    /// <summary>Sex (s8; -1 none).</summary>
    public int Sex { get; init; } = -1;

    /// <summary>Player faction rank (s8; -1 none).</summary>
    public int PlayerRank { get; init; } = -1;

    /// <summary>Byte 1 of the 8-byte DATA, kept as stored (its meaning is not known).</summary>
    public int? UnknownByte1 { get; init; }

    /// <summary>ONAM.</summary>
    public string? Speaker { get; init; }

    /// <summary>RNAM.</summary>
    public string? Race { get; init; }

    /// <summary>CNAM.</summary>
    public string? Class { get; init; }

    /// <summary>FNAM.</summary>
    public string? Faction { get; init; }

    /// <summary>ANAM.</summary>
    public string? Cell { get; init; }

    /// <summary>DNAM.</summary>
    public string? PlayerFaction { get; init; }

    /// <summary>SNAM.</summary>
    public string? SoundFile { get; init; }

    /// <summary>NAME, the response text.</summary>
    public string? Response { get; init; }

    /// <summary>DELE.</summary>
    public bool Deleted { get; init; }

    /// <summary>The SCVR conditions with the INTV or FLTV after each, in stored order.</summary>
    public IReadOnlyList<Tes3InfoCondition> Conditions { get; init; } = [];

    /// <summary>QSTN (byte 0 not zero); null when not stored.</summary>
    public bool? QuestNamed { get; init; }

    /// <summary>QSTF; null when not stored.</summary>
    public bool? QuestFinished { get; init; }

    /// <summary>QSTR; null when not stored.</summary>
    public bool? QuestRestarted { get; init; }

    /// <summary>BNAM, the result script source exactly as stored.</summary>
    public string? ResultText { get; init; }

    /// <summary>The <c>Choice "text" n</c> pairs of the result text, in order.</summary>
    public IReadOnlyList<Tes3InfoChoice> Choices { get; init; } = [];

    /// <summary>The <c>Journal id n</c> commands of the result text, in order.</summary>
    public IReadOnlyList<Tes3JournalUpdate> JournalUpdates { get; init; } = [];

    /// <summary>The <c>AddTopic</c> names of the result text, in order.</summary>
    public IReadOnlyList<string> AddedTopics { get; init; } = [];

    /// <summary>Whether the result text has a <c>Goodbye</c> command.</summary>
    public bool HasGoodbye { get; init; }
}

/// <summary>
///     One SCVR condition: <c>[0]</c> the slot '0' to '5', <c>[1]</c> the type, <c>[2..3]</c> the function code,
///     <c>[4]</c> the operator, <c>[5..]</c> the variable or object; the value is the INTV or FLTV after it.
/// </summary>
public sealed record Tes3InfoCondition
{
    /// <summary>The SCVR string as stored.</summary>
    public string Stored { get; init; } = "";

    /// <summary>The slot, character 0 less '0'.</summary>
    public int Slot { get; init; }

    /// <summary>Character 1.</summary>
    public string TypeCode { get; init; } = "";

    /// <summary>Characters 2 and 3.</summary>
    public string FunctionCode { get; init; } = "";

    /// <summary>Character 4.</summary>
    public string OperatorCode { get; init; } = "";

    /// <summary>Characters 5 on.</summary>
    public string Variable { get; init; } = "";

    /// <summary>The INTV after the SCVR.</summary>
    public int? IntValue { get; init; }

    /// <summary>The FLTV after the SCVR.</summary>
    public float? FloatValue { get; init; }

    /// <summary>A <c>Choice = n</c> condition: function type '1', code "50", operator '0', value n.</summary>
    internal bool IsChoice(int number)
    {
        return TypeCode == "1" && FunctionCode == "50" && OperatorCode == "0" && IntValue == number;
    }
}

/// <summary>One choice of a <c>Choice</c> command: its number and its text.</summary>
public sealed record Tes3InfoChoice
{
    /// <summary>The choice number.</summary>
    public int Number { get; init; }

    /// <summary>The choice text, without its quotes.</summary>
    public string Text { get; init; } = "";
}

/// <summary>One <c>Journal</c> command: the journal topic's id and the entry index.</summary>
public sealed record Tes3JournalUpdate
{
    /// <summary>The journal topic's id.</summary>
    public string JournalId { get; init; } = "";

    /// <summary>The entry index.</summary>
    public int Index { get; init; }
}
