using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

/// <summary>
///     Parsed Quest record.
///     Aggregates data from QUST main record header, stages, objectives, etc.
/// </summary>
public record QuestRecord : IReflectedEsmModel
{
    /// <summary>FormID of the quest record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID (e.g., "vDialogueGoodsprings").</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name (e.g., "Ain't That a Kick in the Head").</summary>
    public string? FullName { get; init; }

    /// <summary>Quest flags from DATA subrecord.</summary>
    public byte Flags { get; init; }

    /// <summary>Quest priority from DATA subrecord.</summary>
    public byte Priority { get; init; }

    /// <summary>Quest delay in game hours between repeated stages (DATA bytes 4-7).</summary>
    public float QuestDelay { get; init; }

    /// <summary>Quest script FormID (SCRI subrecord).</summary>
    public uint? Script { get; init; }

    /// <summary>Quest stages (INDX + log entries).</summary>
    public List<QuestStage> Stages { get; init; } = [];

    /// <summary>
    ///     Every stage's log entries with their log text and result scripts, in stored order (Oblivion, Fallout 3 and
    ///     New Vegas plugins; empty for runtime-only quests and for games whose stage scripts are Papyrus fragments).
    /// </summary>
    public List<QuestStageEntry> StageEntries { get; init; } = [];

    /// <summary>Quest objectives (QOBJ + display text).</summary>
    public List<QuestObjective> Objectives { get; init; } = [];

    /// <summary>
    ///     Top-level quest conditions (CTDA* with optional CIS1/CIS2 string parameters).
    ///     Per-stage and per-objective conditions are deferred to a future phase.
    /// </summary>
    public List<DialogueCondition> Conditions { get; init; } = [];

    /// <summary>Script local variables from the quest's SCPT record (cross-referenced via SCRI).</summary>
    public List<ScriptVariableInfo> Variables { get; init; } = [];

    /// <summary>NPC FormIDs that speak in this quest's dialogue (populated from QSTI reverse lookup).</summary>
    public List<uint> RelatedNpcFormIds { get; init; } = [];

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}
