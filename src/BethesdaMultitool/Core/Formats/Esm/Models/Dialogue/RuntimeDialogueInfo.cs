using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     Data extracted from a runtime TESTopicInfo C++ struct in the crash dump.
///     Intermediate record used during dialogue parsing before merging with ESM data.
/// </summary>
public record RuntimeDialogueInfo : IReflectedEsmModel
{
    /// <summary>FormID from the runtime struct (validated against hash table).</summary>
    public uint FormId { get; init; }

    /// <summary>Ordering index within the parent topic.</summary>
    public ushort InfoIndex { get; init; }

    /// <summary>Topic type from TOPIC_INFO_DATA.type.</summary>
    public byte TopicType { get; init; }

    /// <summary>Next speaker enum from TOPIC_INFO_DATA.nextSpeaker.</summary>
    public byte NextSpeaker { get; init; }

    /// <summary>
    ///     Info flags: Goodbye(0x01), Random(0x02), SayOnce(0x04), RunImmediately(0x08),
    ///     InfoRefusal(0x10), RandomEnd(0x20), RunForRumors(0x40), SpeechChallenge(0x80).
    /// </summary>
    public byte InfoFlags { get; init; }

    /// <summary>Extended info flags: SayOnceADay(0x01), AlwaysDarkened(0x02).</summary>
    public byte InfoFlagsExt { get; init; }

    /// <summary>Speaker NPC FormID (from pSpeaker pointer).</summary>
    public uint? SpeakerFormId { get; init; }

    /// <summary>Speech challenge difficulty (0=None, 1=VeryEasy, ..., 5=VeryHard).</summary>
    public uint Difficulty { get; init; }

    /// <summary>Perk or actor value FormID for speech challenges (from pPerkSkillStat pointer at +80).</summary>
    public uint? PerkSkillStatFormId { get; init; }

    /// <summary>Parent quest FormID (from pOwnerQuest pointer).</summary>
    public uint? QuestFormId { get; init; }

    /// <summary>
    ///     Parent DIAL for an INFO that was recovered from a coverage gap, established from an
    ///     independently-built topic→info map rather than from this record's own pointers, and only
    ///     set when that map agreed with the record's decode. Null for INFOs found the normal way,
    ///     whose parentage comes from the topic walk.
    /// </summary>
    public uint? RecoveredTopicFormId { get; init; }

    /// <summary>Speaker NPC FormID inferred from runtime conditions (e.g. GetIsID).</summary>
    public uint? ConditionSpeakerFormId { get; init; }

    /// <summary>Speaker faction FormID inferred from runtime conditions (e.g. GetInFaction).</summary>
    public uint? SpeakerFactionFormId { get; init; }

    /// <summary>Speaker race FormID inferred from runtime conditions (e.g. GetIsRace).</summary>
    public uint? SpeakerRaceFormId { get; init; }

    /// <summary>Speaker voice type FormID inferred from runtime conditions (e.g. GetIsVoiceType).</summary>
    public uint? SpeakerVoiceTypeFormId { get; init; }

    /// <summary>Player-visible prompt text (from cPrompt BSStringT).</summary>
    public string? PromptText { get; init; }

    /// <summary>EditorID from TESForm.cFormEditorID BSStringT at +16 (Release build field).</summary>
    public string? FormEditorId { get; init; }

    /// <summary>File offset in the dump where the TESTopicInfo struct was read.</summary>
    public long DumpOffset { get; init; }

    /// <summary>Topics added to NPC's general menu (from runtime m_listAddTopics BSSimpleList).</summary>
    public List<uint> AddTopicFormIds { get; init; } = [];

    /// <summary>Topics this INFO links FROM (runtime TESConversationData.m_listLinkFrom).</summary>
    public List<uint> LinkFromTopicFormIds { get; init; } = [];

    /// <summary>Topics this INFO links TO (runtime TESConversationData.m_listLinkTo).</summary>
    public List<uint> LinkToTopicFormIds { get; init; } = [];

    /// <summary>Follow-up INFO records from runtime TESConversationData.m_listFollowUpInfos.</summary>
    public List<uint> FollowUpInfoFormIds { get; init; } = [];

    /// <summary>All condition function indices found on this INFO's runtime TESCondition list.</summary>
    public List<ushort> ConditionFunctions { get; init; } = [];

    /// <summary>Runtime conditions read from TESTopicInfo.objConditions.</summary>
    public List<DialogueCondition> Conditions { get; init; } = [];

    /// <summary>Whether this INFO was already said by the player (runtime bSaidOnce flag).</summary>
    public bool SaidOnce { get; init; }

    /// <summary>
    ///     TES-file logical offset of this INFO record (from TESTopicInfo.iFileOffset at +92).
    ///     Used to locate serialized INFO data inside dump-resident TES-file pages.
    /// </summary>
    public uint TesFileOffset { get; init; }

    /// <summary>
    ///     Compatibility alias for older code that still refers to the runtime TESTopicInfo
    ///     logical source offset as an ESM offset.
    /// </summary>
    public uint EsmFileOffset
    {
        get => TesFileOffset;
        init => TesFileOffset = value;
    }
}
