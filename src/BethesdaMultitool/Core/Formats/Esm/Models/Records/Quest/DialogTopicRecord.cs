using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;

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

    /// <summary>Speaker NPC FormID from TNAM subrecord (topic-level default speaker).</summary>
    public uint? SpeakerFormId { get; init; }

    /// <summary>Topic type (0=Topic, 1=Conversation, 2=Combat, etc.).</summary>
    public byte TopicType { get; init; }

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

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Offset of the carved raw DIAL record in the dump, when present.</summary>
    public long RawRecordOffset { get; init; }

    /// <summary>Offset of the runtime TESTopic struct in the dump, when present.</summary>
    public long RuntimeStructOffset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }

    /// <summary>Human-readable topic type name.</summary>
    public string TopicTypeName => GetTopicTypeName(TopicType);

    /// <summary>Whether this is a rumor topic.</summary>
    public bool IsRumors => (Flags & 0x01) != 0;

    /// <summary>Whether this is a top-level topic.</summary>
    public bool IsTopLevel => (Flags & 0x02) != 0;

    /// <summary>Human-readable topic type name for a given type code.</summary>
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
