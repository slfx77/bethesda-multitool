using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     One log entry of a quest stage as the QUST record stores it (INDX, then QSDT, CNAM and the embedded result
///     script of each entry), in stored order. EntryOrdinal is one-based; 0 marks a stage that holds no log entry.
///     Read for Oblivion, Fallout 3 and New Vegas only: their stage scripts are embedded (SCHR/SCDA/SCTX), while
///     Skyrim, Fallout 4 and Fallout 76 name a Papyrus fragment in VMAD instead (QuestStageEntryReader.ScriptGame).
/// </summary>
public sealed record QuestStageEntry : IReflectedEsmModel
{
    /// <summary>The stage index (INDX, little-endian on every platform).</summary>
    public int StageIndex { get; init; }

    /// <summary>One-based log entry ordinal within the stage; 0 when the stage holds no log entry.</summary>
    public int EntryOrdinal { get; init; }

    /// <summary>The entry's QSDT flags byte.</summary>
    public byte Flags { get; init; }

    /// <summary>The entry's CNAM log text, or null when it has none.</summary>
    public string? LogText { get; init; }

    /// <summary>The entry's embedded result script blocks (normally one), as INFO result scripts are built.</summary>
    public List<DialogueResultScript> ResultScripts { get; init; } = [];
}
