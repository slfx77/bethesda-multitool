using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     The Records tab's Quest view of one QUST record of Oblivion, Fallout 3 or New Vegas (QuestSummaryBuilder): the
///     facts the record holds, the quest's own conditions, its stages with every log entry in the record's own order
///     (stage index order, entries as stored), its objectives with their targets, the speakers of its dialogue and the
///     number of its topics, and the flat list of rows the view draws.
/// </summary>
/// <param name="Title">The quest's name (FULL), else its Editor ID, else its Form ID.</param>
/// <param name="EditorId">The quest's Editor ID, or null.</param>
/// <param name="StartGameEnabled">DATA flag 0x01 (xEdit's "Start game enabled"), or null when no DATA is read.</param>
/// <param name="Priority">DATA's priority byte, or null when no DATA is read.</param>
/// <param name="Script">The quest script's name (SCRI), or null.</param>
/// <param name="ScriptFormId">The quest script's Form ID, or null.</param>
/// <param name="Facts">The facts line above the list, in order: start game enabled, priority, script.</param>
/// <param name="Conditions">
///     The quest's own conditions (the CTDA before its first stage or objective) as lines, no truth; empty when it
///     stores none and for a quest read from its subrecords (Oblivion).
/// </param>
/// <param name="Stages">The stages in index order.</param>
/// <param name="Objectives">The objectives in index order (none for Oblivion, whose QUST has none).</param>
/// <param name="Speakers">The speakers of the quest's dialogue, as the app gathered them.</param>
/// <param name="TopicCount">The quest's topics as the Dialogue tab's Quest picker counts them, or null.</param>
/// <param name="QuestFormId">The quest's Form ID.</param>
/// <param name="Rows">The rows the view's one list draws, in order.</param>
internal sealed record QuestSummary(
    string Title,
    string? EditorId,
    bool? StartGameEnabled,
    int? Priority,
    string? Script,
    uint? ScriptFormId,
    IReadOnlyList<QuestFact> Facts,
    IReadOnlyList<ConditionLine> Conditions,
    IReadOnlyList<QuestStageView> Stages,
    IReadOnlyList<QuestObjectiveView> Objectives,
    IReadOnlyList<QuestSpeakerView> Speakers,
    int? TopicCount,
    uint QuestFormId,
    IReadOnlyList<QuestViewRow> Rows);

/// <summary>
///     One fact of the line above the list: its label, its value (null for a fact that is its label alone, "Start game
///     enabled"), the record the value links to, and the note the label's tooltip carries (null for none).
/// </summary>
internal sealed record QuestFact(string Label, string? Value, uint? LinkFormId, string? Note);

/// <summary>One stage: its index (INDX) and its log entries in stored order.</summary>
internal sealed record QuestStageView(int Index, IReadOnlyList<QuestEntryView> Entries);

/// <summary>
///     One log entry: its ordinal (0 for a stage that holds none), its log text (null when it stores none), its
///     conditions as lines (no truth: nothing is evaluated), what its script's source text does to this quest, and its
///     QSDT flags in words.
/// </summary>
internal sealed record QuestEntryView(
    int Ordinal,
    string? LogText,
    IReadOnlyList<ConditionLine> Conditions,
    IReadOnlyList<string> WhatItDoes,
    IReadOnlyList<QuestFlagWord> FlagWords);

/// <summary>A QSDT flag in words: xEdit's label (IsXEditLabel, with its note), or the value as a number.</summary>
internal sealed record QuestFlagWord(string Text, bool IsXEditLabel);

/// <summary>
///     One objective: its index (QOBJ), its text (NNAM) or null when it stores none, and its targets (QSTA) in stored
///     order.
/// </summary>
internal sealed record QuestObjectiveView(int Index, string? Text, IReadOnlyList<QuestTargetView> Targets);

/// <summary>
///     One objective target as the QUST stores it (QSTA, then its own CTDA): its one-based ordinal within the
///     objective, the record it points at and that record's name, its condition lines (no truth: nothing is
///     evaluated) and its QSTA flag byte in words (xEdit's label, or the value as a number).
/// </summary>
internal sealed record QuestTargetView(
    int Ordinal,
    uint FormId,
    string Name,
    IReadOnlyList<ConditionLine> Conditions,
    IReadOnlyList<QuestFlagWord> FlagWords);

/// <summary>One speaker of the quest's dialogue: the record and its name.</summary>
internal sealed record QuestSpeakerView(uint FormId, string Name);

/// <summary>What a row of the Quest view's list is.</summary>
internal enum QuestViewRowKind
{
    /// <summary>A section's header: "Stages" or "Objectives" with its count.</summary>
    SectionHeader,

    /// <summary>One log entry of a stage (or a stage that holds none).</summary>
    StageEntry,

    /// <summary>One objective.</summary>
    Objective,

    /// <summary>The speakers of the quest's dialogue.</summary>
    Speakers,

    /// <summary>The quest's topics in the Dialogue tab.</summary>
    Dialogue,

    /// <summary>The quest's own conditions, as When lines, under the Conditions header.</summary>
    Conditions,

    /// <summary>One target of an objective, after the objective's row.</summary>
    ObjectiveTarget
}

/// <summary>
///     One row of the Quest view's list (Records.QuestSummary), every text already in the display language. The view
///     draws Number, EntryLabel, Text (secondary when TextIsPlaceholder), the When lines, WhatItDoesText and the flag
///     words; a section header draws NameLead and CountText; the speakers and dialogue rows draw NameLead as their
///     label. Its accessible name is its ToString (RowAccessibleName.Columns): "Stage 10, entry 2, Use the left stick
///     to move around. The right stick turns you., When: Speaker is ...; What it does: shows objective 10".
/// </summary>
/// <param name="Kind">What the row is.</param>
/// <param name="NameLead">The row's lead for its name: "Stages", "Stage 10, entry 2", "Objective 40", a label.</param>
internal sealed record QuestViewRow(QuestViewRowKind Kind, string NameLead)
{
    /// <summary>The number in the first column: the stage index on a stage's first row, an objective's index.</summary>
    public string? Number { get; init; }

    /// <summary>
    ///     "Entry 2" when the stage holds two or more log entries, "Target 1" on an objective target's row; else null.
    /// </summary>
    public string? EntryLabel { get; init; }

    /// <summary>The log text, the objective text, a target's name, the speakers' names or the topic count.</summary>
    public string? Text { get; init; }

    /// <summary>True when Text is ours and says that nothing is stored ("No log entry").</summary>
    public bool TextIsPlaceholder { get; init; }

    /// <summary>A section header's count.</summary>
    public string? CountText { get; init; }

    /// <summary>The entry's condition lines.</summary>
    public IReadOnlyList<ConditionLine> When { get; init; } = [];

    /// <summary>"When: " and the condition lines joined by "; ", for the row's name; null without conditions.</summary>
    public string? WhenText { get; init; }

    /// <summary>"What it does: shows objective 10, ..."; null when the script text holds no recognized line.</summary>
    public string? WhatItDoesText { get; init; }

    /// <summary>The entry's QSDT flags in words.</summary>
    public IReadOnlyList<QuestFlagWord> Flags { get; init; } = [];

    /// <summary>The flag words joined by ", ", for the row's name; null without flags.</summary>
    public string? FlagText { get; init; }

    /// <summary>The speakers row's speakers, each a link.</summary>
    public IReadOnlyList<QuestSpeakerView> Speakers { get; init; } = [];

    /// <summary>True on a stage's first row (the view makes it a heading).</summary>
    public bool StartsStage { get; init; }

    /// <summary>The dialogue row's quest, which its link opens in the Dialogue tab.</summary>
    public uint? QuestFormId { get; init; }

    /// <summary>The screen-reader name: the texts the row shows, in display order.</summary>
    public override string ToString() =>
        RowAccessibleName.Columns(NameLead, CountText, Text, WhenText, WhatItDoesText, FlagText);
}
