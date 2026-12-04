using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     One log entry of a quest stage as the QUST record stores it (INDX, then QSDT, CTDA, CNAM and the embedded
///     result script of each entry), in stored order. EntryOrdinal is one-based; 0 marks a stage that holds no log
///     entry.
///     Starfield also retains its authored stage logs here. Oblivion, Fallout 3 and New Vegas embed scripts (SCHR/SCDA/SCTX), while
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

    /// <summary>
    ///     The entry's own conditions (the CTDA, with their CIS1/CIS2 strings, xEdit's wbConditions between the
    ///     entry's QSDT and its CNAM), in stored order; empty when it stores none. The CLI's Stages section does not
    ///     print them; the Records tab's Quest view shows them as When lines.
    /// </summary>
    public List<DialogueCondition> Conditions { get; init; } = [];

    /// <summary>The entry's embedded result script blocks (normally one), as INFO result scripts are built.</summary>
    public List<DialogueResultScript> ResultScripts { get; init; } = [];

    internal QuestStageReferenceOrigin? ReferenceOrigin { get; init; }
}
