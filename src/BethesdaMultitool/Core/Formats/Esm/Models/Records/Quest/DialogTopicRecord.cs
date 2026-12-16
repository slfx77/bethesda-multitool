using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

/// <summary>
///     Parsed Dialog Topic record.
///     Aggregates data from ESM DIAL record and runtime TESTopic struct.
/// </summary>
public record DialogTopicRecord : IReflectedEsmModel
{
    /// <summary>FormID of the dialog topic record.</summary>
    public uint FormId { get; init; }

    /// <summary>Plugin fields before cross-record prompt and quest enrichment.</summary>
    public DialogueLocalAttribution? LocalAttribution { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name (TESFullName).</summary>
    public string? FullName { get; init; }

    /// <summary>Parent quest FormID.</summary>
    public uint? QuestFormId { get; init; }

    /// <summary>
    ///     The quests of the DIAL's QSTI subrecords in stored order, each once (Fallout 3 and New Vegas plugins; empty
    ///     elsewhere). New Vegas creates one response group per quest in this order before its priority sort (New
    ///     Vegas rule 1). <see cref="QuestFormId" /> keeps the LAST QSTI, as before.
    /// </summary>
    public List<uint> QuestOrder { get; init; } = [];

    /// <summary>
    ///     The DIAL's INFC subrecords in stored order, each with the quest of the QSTI before it and the INFX after
    ///     it (Fallout 3 and New Vegas plugins; empty elsewhere): the responses New Vegas walks in this topic although
    ///     they live in another (New Vegas rule 3).
    /// </summary>
    public List<DialogueInfoLink> InfoLinks { get; init; } = [];

    /// <summary>Speaker NPC FormID from TNAM subrecord (topic-level default speaker).</summary>
    public uint? SpeakerFormId { get; init; }

    /// <summary>
    ///     DIAL DATA's type or category byte as stored: a topic type (0 Topic, 1 Conversation, 2 Combat, ...) in
    ///     Oblivion, Fallout 3 and New Vegas, a category of <see cref="CategoryGame" /> where that is set.
    /// </summary>
    public byte TopicType { get; init; }

    /// <summary>
    ///     The game whose category <see cref="TopicType" /> is (Skyrim, Fallout 4, Fallout 76, Starfield:
    ///     <see cref="DialogTopicCategories" />), or null where it is a topic type. Internal, so the reflective
    ///     walkers see only what the file stores.
    /// </summary>
    internal BethesdaGame? CategoryGame { get; init; }

    /// <summary>Raw Starfield DIAL DATA subtype, with its native category in TopicType.</summary>
    public ushort? StarfieldSubtype { get; init; }

    /// <summary>Starfield TIFL, the ordered child INFO FormIDs. Physical group order can differ.</summary>
    public IReadOnlyList<uint> StarfieldInfoOrder { get; init; } = [];

    /// <summary>Topic flags (bit0=Rumors, bit1=TopLevel).</summary>
    public byte Flags { get; init; }

    /// <summary>Number of INFO responses under this topic.</summary>
    public int ResponseCount { get; init; }

    /// <summary>Topic ordering priority (runtime m_fPriority).</summary>
    public float Priority { get; init; }

    /// <summary>Journal index (runtime m_iJournalIndex).</summary>
    public int JournalIndex { get; init; }

    /// <summary>Fallback prompt text when no INFO-specific prompt exists (runtime cDummyPrompt).</summary>
    public string? DummyPrompt { get; init; }

    /// <summary>The stored TES3 dialog type; null for other games. TopicType keeps the folded value.</summary>
    public Tes3DialogType? Tes3DialogType { get; init; }

    /// <summary>
    ///     Fallout 4 DIAL SNAM, the topic's subtype 4CC as stored ("GREE", "SCEN", ...): the subtype the program
    ///     reads (Fallout 4 rule 12: the 4CC table decides, never the DATA word). Also read from Fallout 76 and
    ///     Starfield SNAM. Null for other games or when absent.
    /// </summary>
    public string? Subtype4CC { get; init; }

    /// <summary>
    ///     Fallout 4 DIAL DATA byte 0, the topic flags as stored (bit 0 the topic's Do All Before Repeating, Fallout 4
    ///     rule 23). Kept apart from <see cref="Flags" />, which holds the older games' Rumors and TopLevel bits. Null
    ///     for other games and when not stored; Fallout 76 and Starfield also keep their DATA flag byte here.
    /// </summary>
    public byte? TopicFlags { get; init; }

    /// <summary>
    ///     The classic install's view topic this topic stands for in the Dialogue tab (never a stored record): a Fallout
    ///     or Fallout 2 step, option or candidate of FalloutDialogueView, or a Battlespire start list, step or reply of
    ///     BattlespireDialogueView; null for every other game. Every Dialogue pane reads a view topic through it
    ///     (BS-TALK-VIEW-2).
    /// </summary>
    public BethesdaMultitool.Core.EsmView.Dialogue.ClassicDialogueTopic? Classic { get; init; }

    /// <summary>
    ///     <see cref="Classic" /> as a Fallout or Fallout 2 topic, or null: the Fallout view's own name for it, which its
    ///     builder and its tests read and write. Internal, so the reflective walkers see <see cref="Classic" /> only.
    /// </summary>
    internal FalloutTopicDetail? Fallout
    {
        get => Classic as FalloutTopicDetail;
        init => Classic = value;
    }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Offset of the carved raw DIAL record in the dump, when present.</summary>
    public long RawRecordOffset { get; init; }

    /// <summary>Offset of the runtime TESTopic struct in the dump, when present.</summary>
    public long RuntimeStructOffset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }

    /// <summary>The name of the topic's type or, where its game stores one, of its category.</summary>
    public string TopicTypeName => CategoryGame is { } game
        ? DialogTopicCategories.NameOf(game, TopicType)
        : GetTopicTypeName(TopicType);

    /// <summary>Whether this is a rumor topic.</summary>
    public bool IsRumors => (Flags & 0x01) != 0;

    /// <summary>Whether this is a top-level topic.</summary>
    public bool IsTopLevel => (Flags & 0x02) != 0;

    /// <summary>
    ///     The name of a topic type of Oblivion, Fallout 3 and New Vegas. Not for a category: the later games number
    ///     other things the same way (<see cref="TopicTypeName" /> names either).
    /// </summary>
    public static string GetTopicTypeName(byte topicType)
    {
        return topicType switch
        {
            0 => "Topic",
            1 => "Conversation",
            2 => "Combat",
            3 => "Persuasion",
            4 => "Detection",
            5 => "Service",
            6 => "Miscellaneous",
            7 => "Radio",
            _ => $"Unknown ({topicType})"
        };
    }
}
