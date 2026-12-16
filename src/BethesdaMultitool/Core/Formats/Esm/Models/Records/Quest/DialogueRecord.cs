using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

/// <summary>
///     Parsed dialogue response from INFO record.
///     Aggregates data from INFO main record header, NAM1 (response text), TRDT (emotion),
///     runtime TESTopicInfo struct (speaker, quest, flags, conversation links), and linking subrecords.
/// </summary>
public record DialogueRecord : IReflectedEsmModel
{
    // Computed properties

    internal const byte GoodbyeFlag = 0x01;
    internal const byte RandomFlag = 0x02;
    internal const byte SayOnceFlag = 0x04;
    internal const byte RunImmediatelyFlag = 0x08;
    internal const byte InfoRefusalFlag = 0x10;
    internal const byte RandomEndFlag = 0x20;
    internal const byte RunForRumorsFlag = 0x40;
    internal const byte SpeechChallengeFlag = 0x80;

    /// <summary>FormID of the INFO record.</summary>
    public uint FormId { get; init; }

    /// <summary>Plugin attribution before cross-record enrichment; null for captures/older callers.</summary>
    public DialogueLocalAttribution? LocalAttribution { get; init; }
    public string? QuestAttributionSource { get; init; }
    public string? SpeakerAttributionSource { get; init; }

    /// <summary>Editor ID of the INFO record.</summary>
    public string? EditorId { get; init; }

    /// <summary>Parent DIAL topic FormID.</summary>
    public uint? TopicFormId { get; init; }

    /// <summary>
    ///     Distinct parent DIAL FormIDs observed from raw type-7 Topic Children GRUPs for
    ///     this INFO FormID. Runtime TESTopic attribution and raw TES-file ancestry are
    ///     intentionally retained as separate evidence: dumps can contain repeated or
    ///     conflicting snapshots, while runtime structures can carry reconstructed topic
    ///     links that disagree with the raw record stream.
    /// </summary>
    public List<uint> RawParentTopicFormIds { get; init; } = [];

    /// <summary>
    ///     The raw type-7 parent when exactly one distinct candidate was observed; otherwise
    ///     null. Consumers must not guess between ambiguous raw parents.
    /// </summary>
    public uint? RawParentTopicFormId => RawParentTopicFormIds.Count == 1
        ? RawParentTopicFormIds[0]
        : null;

    /// <summary>Whether raw type-7 ancestry names more than one possible parent DIAL.</summary>
    public bool HasAmbiguousRawParentTopic => RawParentTopicFormIds.Count > 1;

    /// <summary>
    ///     Whether a unique raw type-7 parent disagrees with the resolved/runtime parent.
    ///     The converter preserves both values and leaves <see cref="TopicFormId" /> unchanged
    ///     so later dialogue-tree reasoning can make the decision with full provenance.
    /// </summary>
    public bool HasRawRuntimeTopicConflict =>
        TopicFormId is > 0
        && RawParentTopicFormId is { } rawParent
        && rawParent != TopicFormId.Value;

    /// <summary>
    ///     Number of duplicate INFO snapshots summarized by the diagnostic identity-scope
    ///     fields below. Zero means this INFO has not passed through duplicate collapsing.
    ///     These fields are classifier provenance only and are never serialized.
    /// </summary>
    public int IdentityScopeCaptureCount { get; init; }

    /// <summary>Distinct nonzero runtime/resolved topic parents seen across duplicate INFOs.</summary>
    public List<uint> IdentityScopeTopicFormIds { get; init; } = [];

    /// <summary>Whether at least one duplicate INFO lacked a runtime/resolved topic parent.</summary>
    public bool IdentityScopeObservedMissingTopic { get; init; }

    /// <summary>Distinct nonzero quest scopes seen across duplicate INFOs.</summary>
    public List<uint> IdentityScopeQuestFormIds { get; init; } = [];

    /// <summary>Whether at least one duplicate INFO lacked a quest scope.</summary>
    public bool IdentityScopeObservedMissingQuest { get; init; }

    /// <summary>Distinct exact hard speakers seen across duplicate INFOs.</summary>
    public List<uint> IdentityScopeHardSpeakerFormIds { get; init; } = [];

    /// <summary>Whether at least one duplicate INFO lacked an exact hard-speaker binding.</summary>
    public bool IdentityScopeObservedMissingHardSpeaker { get; init; }

    /// <summary>Parent quest FormID (QSTI subrecord or runtime pOwnerQuest).</summary>
    public uint? QuestFormId { get; init; }

    /// <summary>
    ///     Speaker FormID (from ANAM subrecord or CTDA GetIsID condition): a person, or in Fallout 76, whose ANAM can
    ///     name a voice type instead, that voice type (<see cref="SpeakerIsVoiceType" />).
    /// </summary>
    public uint? SpeakerFormId { get; init; }

    /// <summary>Speaker faction FormID (from CTDA GetInFaction condition — shared/generic dialogue).</summary>
    public uint? SpeakerFactionFormId { get; init; }

    /// <summary>Speaker race FormID (from CTDA GetIsRace condition — creature/race dialogue).</summary>
    public uint? SpeakerRaceFormId { get; init; }

    /// <summary>
    ///     Speaker voice type FormID (from a CTDA GetIsVoiceType condition: generic dialogue; in Fallout 76 from an
    ///     ANAM that names a voice type).
    /// </summary>
    public uint? SpeakerVoiceTypeFormId { get; init; }

    /// <summary>
    ///     Whether the speaker is named by voice alone: the ANAM of most Fallout 76 lines that have one names a voice
    ///     type (11,626 of 18,346 in SeventySix.esm), often one that a single character has.
    /// </summary>
    internal bool SpeakerIsVoiceType => SpeakerFormId is > 0 && SpeakerFormId == SpeakerVoiceTypeFormId;

    /// <summary>Speaker animation FormID (IDLE record from SNAM subrecord — NOT the speaker NPC).</summary>
    public uint? SpeakerAnimationFormId { get; init; }

    /// <summary>All CTDA condition function indices found on this INFO (for diagnostics).</summary>
    public List<ushort> ConditionFunctions { get; init; } = [];

    /// <summary>Parsed INFO conditions from CTDA subrecords.</summary>
    public List<DialogueCondition> Conditions { get; init; } = [];

    /// <summary>Response entries (each INFO can have multiple responses).</summary>
    public List<DialogueResponse> Responses { get; init; } = [];

    /// <summary>Previous INFO FormID (PNAM link chain).</summary>
    public uint? PreviousInfo { get; init; }

    // Runtime TESTopicInfo fields (from crash dump C++ struct)

    /// <summary>Player-visible prompt text (runtime cPrompt BSStringT).</summary>
    public string? PromptText { get; init; }

    /// <summary>Ordering index within the parent topic (runtime iInfoIndex).</summary>
    public ushort InfoIndex { get; init; }

    /// <summary>
    ///     FNV TESTopicInfo flags byte: Goodbye(0x01), Random(0x02), SayOnce(0x04),
    ///     RunImmediately(0x08), InfoRefusal(0x10), RandomEnd(0x20), RunForRumors(0x40),
    ///     SpeechChallenge(0x80).
    /// </summary>
    public byte InfoFlags { get; init; }

    /// <summary>Extended info flags: SayOnceADay(0x01), AlwaysDarkened(0x02).</summary>
    public byte InfoFlagsExt { get; init; }

    /// <summary>
    ///     The INFO DATA subrecord as serialized in a Fallout 3 / New Vegas plugin (type, next speaker,
    ///     Flags 1, Flags 2), or null when the record carried none (or was not read from plugin bytes).
    ///     Presentation-only: it is never copied into <see cref="InfoFlags" /> / <see cref="InfoFlagsExt" />,
    ///     which drive conversion. A split Xbox 360 INFO keeps the first non-null value across its halves.
    /// </summary>
    public InfoSerializedData? SerializedInfoData { get; init; }

    /// <summary>Speech challenge difficulty (0=None, 1=VeryEasy, ..., 5=VeryHard).</summary>
    public uint Difficulty { get; init; }

    /// <summary>Perk or actor value FormID for speech challenges (runtime pPerkSkillStat).</summary>
    public uint? PerkSkillStatFormId { get; init; }

    /// <summary>
    ///     True when this INFO was fabricated by <c>GreetingEntrySynthesizer</c> as a
    ///     topic-tree entry point (single empty response + TCLT links, speaker-bound).
    ///     The master-topic empty-stub gate exempts these — the deliberately-silent
    ///     greeting is the designed entry mechanism, unlike runtime menu-stub
    ///     reconstructions which must stay dropped.
    /// </summary>
    public bool IsSynthesizedGreetingEntry { get; init; }

    /// <summary>
    ///     True when this INFO was safely rehomed from prototype-only dialogue that could
    ///     not remain under a shared retail system topic. Rehomed INFOs deliberately carry
    ///     only their scoped conditions and response text; retail links and result scripts
    ///     are never copied onto the new top-level topic.
    /// </summary>
    public bool IsRehomedCutDialogue { get; init; }

    /// <summary>
    ///     Conversion-only fail-closed marker for a shared retail INFO whose captured
    ///     prototype conditions could not be proven safe. The retail overlay still emits
    ///     from master bytes; only prototype-derived cut dialogue is forbidden.
    /// </summary>
    public bool SuppressPrototypeDerivedDialogue { get; init; }

    /// <summary>
    ///     Original prototype INFO FormID used to locate source voice rows when this INFO
    ///     is emitted under a different allocated FormID. Null for ordinary INFOs whose
    ///     source identity is simply <see cref="FormId" />.
    /// </summary>
    public uint? AudioSourceInfoFormId { get; init; }

    /// <summary>
    ///     Original prototype parent DIAL for rehomed cut dialogue. Retained so exact
    ///     diagnostics that keep a master DIAL can suppress every derived child too.
    /// </summary>
    public uint? AudioSourceTopicFormId { get; init; }

    /// <summary>
    ///     Original prototype response numbers, positionally aligned with
    ///     <see cref="Responses" />. Rehomed cut responses are densely renumbered for the
    ///     emitted INFO while retaining these source slots for audio lookup.
    /// </summary>
    public List<byte> AudioSourceResponseNumbers { get; init; } = [];

    // ESM linking subrecords

    /// <summary>
    ///     Skyrim, Fallout 4 and Starfield DNAM: the INFO whose lines this response shares (it usually stores no NAM1 of its own);
    ///     null when not stored and for every other game, Fallout 76 included (QUEST-DIALOGUE-UI P3-1; xEdit "Shared
    ///     INFO"; read for Fallout 4 by F4-SCENE-READ). That Fallout 4 speaks the shared words is Skyrim's rule, not
    ///     read in Fallout 4.
    /// </summary>
    public uint? SharedInfoFormId { get; init; }

    /// <summary>Native ENAM, record flags and group link when read from a Starfield INFO.</summary>
    public StarfieldInfoData? Starfield { get; init; }

    /// <summary>Topics this INFO links TO (TCLT subrecords — choosing this response leads to these topics).</summary>
    public List<uint> LinkToTopics { get; init; } = [];

    /// <summary>Topics this INFO links FROM (TCLF subrecords — these topics can lead here).</summary>
    public List<uint> LinkFromTopics { get; init; } = [];

    /// <summary>Topics unlocked by saying this INFO (NAME subrecords).</summary>
    public List<uint> AddTopics { get; init; } = [];

    /// <summary>Follow-up INFO records from runtime TESConversationData.m_listFollowUpInfos (DMP only).</summary>
    public List<uint> FollowUpInfos { get; init; } = [];

    /// <summary>
    ///     Whether this INFO has a result script: the Fallout 3 and New Vegas readers set it on any SCHR subrecord
    ///     (every New Vegas INFO stores one). The schema games' extractors leave it false, Oblivion's although its
    ///     scripts are in <see cref="ResultScripts" /> (OblivionDialogueExtractor says why). The Dialogue tab's end
    ///     line reads it.
    /// </summary>
    public bool HasResultScript { get; init; }

    /// <summary>Parsed result-script blocks from SCHR/SCDA/SCTX/SCRO/NEXT subrecords.</summary>
    public List<DialogueResultScript> ResultScripts { get; init; } = [];

    /// <summary>
    ///     Every serialized result-script block of the record in order (Begin, then End), INCLUDING the
    ///     blocks that carry nothing but an SCHR header. <see cref="ResultScripts" /> drops those, so it
    ///     cannot say which slot a script occupies or that an empty slot exists; this list can. Each entry
    ///     points at its <see cref="ResultScripts" /> element, or at none when the block was empty.
    ///     <para>
    ///         Empty when the blocks were not read from plugin bytes (runtime or fragment recovery), or when
    ///         the slot-to-script mapping could not be proven (for example after two split-INFO halves both
    ///         carried result scripts). Consumers then fall back to <see cref="ResultScripts" /> alone.
    ///     </para>
    /// </summary>
    public List<InfoResultScriptBlock> ResultScriptBlocks { get; init; } = [];

    /// <summary>
    ///     The Morrowind (TES3) INFO as stored (filters, SCVR conditions, result text and its commands); null for every
    ///     other game.
    /// </summary>
    public Tes3InfoDetail? Tes3 { get; init; }

    /// <summary>
    ///     The Fallout 4 INFO as stored beyond the shared fields (the whole ENAM word, the form flags, GNAM, TSCE,
    ///     INTV, INCC); null for every other game, Fallout 76 included.
    /// </summary>
    public Fallout4InfoData? Fallout4 { get; init; }

    /// <summary>
    ///     The Fallout 76 INFO as stored beyond the shared fields (the ENAM flags, the form flags, GNAM, TSCE and the
    ///     phase that scene starts at); null for every other game.
    /// </summary>
    public Fallout76InfoData? Fallout76 { get; init; }

    /// <summary>
    ///     The classic install's conversation row this record stands for in the Dialogue tab (a view row, never a stored
    ///     record: it is in no record collection): a Fallout or Fallout 2 row of FalloutDialogueView or a Battlespire row
    ///     of BattlespireDialogueView; null for every other game. Every Dialogue pane reads a view row through it
    ///     (BS-TALK-VIEW-2).
    /// </summary>
    public BethesdaMultitool.Core.EsmView.Dialogue.ClassicDialogueLine? Classic { get; init; }

    /// <summary>
    ///     <see cref="Classic" /> as a Fallout or Fallout 2 row, or null: the Fallout view's own name for it, which its
    ///     builder and its tests read and write. Internal, so the reflective walkers see <see cref="Classic" /> only.
    /// </summary>
    internal FalloutLineDetail? Fallout
    {
        get => Classic as FalloutLineDetail;
        init => Classic = value;
    }

    /// <summary>Whether this INFO was already said by the player (runtime bSaidOnce — DMP only).</summary>
    public bool SaidOnce { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Offset of the carved raw INFO record in the dump, when present.</summary>
    public long RawRecordOffset { get; init; }

    /// <summary>
    ///     The file offsets of the other stored INFO records of this FormID that the typed parse read into this one
    ///     (DialogueConditionParser.MergeSplitInfoRecords), in file order: every merged record but the one at this
    ///     record's <see cref="Offset" />, the record the merge started from (the one with the most lines), and only
    ///     when every merged record was read big-endian. The Fallout 3 and New Vegas Xbox 360 and PS3 masters store
    ///     every INFO as two big-endian records with one FormID, the INFO without its responses in its topic's group
    ///     and the responses at a higher offset (at the top level or in TOFT data), so on an INFO with lines it names
    ///     the record without them (the lower one, which <see cref="RawRecordOffset" /> keeps); empty for an INFO
    ///     stored once (every PC master) and for a little-endian INFO stored twice, which stays an ambiguous winner.
    ///     The load-order selection view leaves these headers out of its index (ConsoleSplitInfo.MergedRecordOffsets),
    ///     or the FormID would hold two records of one plugin, an ambiguous winner, and the INFO would leave the view;
    ///     the version it keeps is then the header at <see cref="Offset" />, as FalloutDialogueSpeakers requires. The
    ///     typed path's counterpart of the schema path's GenericEsmRecord.SplitResponseDescriptor. Internal, so the
    ///     reflective copies (the FormID rebaser's clone, RecordModelUnion, the property panel) neither show nor carry
    ///     it: it is read from a plugin's own parse, before any load-order merge.
    /// </summary>
    internal long[] MergedRecordOffsets { get; init; } = [];

    /// <summary>Offset of the runtime TESTopicInfo struct in the dump, when present.</summary>
    public long RuntimeStructOffset { get; init; }

    /// <summary>Runtime TESTopicInfo logical TES-file offset (iFileOffset), when present.</summary>
    public uint TesFileOffset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }

    /// <summary>Whether this INFO ends the conversation.</summary>
    public bool IsGoodbye => (InfoFlags & GoodbyeFlag) != 0;

    /// <summary>Whether this INFO is randomly selected from alternatives.</summary>
    public bool IsRandom => (InfoFlags & RandomFlag) != 0;

    /// <summary>Whether this INFO can only be said once.</summary>
    public bool IsSayOnce => (InfoFlags & SayOnceFlag) != 0;

    /// <summary>Whether result scripts run when the conversation is generated.</summary>
    public bool IsRunImmediately => (InfoFlags & RunImmediatelyFlag) != 0;

    /// <summary>Whether this INFO is a refusal response.</summary>
    public bool IsInfoRefusal => (InfoFlags & InfoRefusalFlag) != 0;

    /// <summary>Whether this INFO ends a random selection group.</summary>
    public bool IsRandomEnd => (InfoFlags & RandomEndFlag) != 0;

    /// <summary>Whether result scripts run for rumor responses.</summary>
    public bool IsRunForRumors => (InfoFlags & RunForRumorsFlag) != 0;

    /// <summary>Whether this INFO is a speech challenge option.</summary>
    public bool IsSpeechChallenge => (InfoFlags & SpeechChallengeFlag) != 0;

    /// <summary>Human-readable difficulty name for speech challenges.</summary>
    public string DifficultyName => Difficulty switch
    {
        0 => "None",
        1 => "Very Easy",
        2 => "Easy",
        3 => "Average",
        4 => "Hard",
        5 => "Very Hard",
        _ => $"Unknown ({Difficulty})"
    };
}

/// <summary>
///     One serialized result-script block of an INFO record (<c>SCHR</c> ... up to <c>NEXT</c> or the next
///     block), in record order. Kept beside <see cref="DialogueRecord.ResultScripts" /> so a presenter can name
///     the Begin/End slot of every block, including one that holds no compiled code.
/// </summary>
public sealed record InfoResultScriptBlock : IReflectedEsmModel
{
    /// <summary>0-based position among the record's result-script blocks (0 = Begin, 1 = End).</summary>
    public required int Slot { get; init; }

    /// <summary>Whether the block opened with an SCHR subrecord (well-formed or short).</summary>
    public required bool HasSchrHeader { get; init; }

    /// <summary>Compiled size the SCHR header declares, or null when there is no complete (20-byte) header.</summary>
    public uint? DeclaredCompiledSize { get; init; }

    /// <summary>Reference count (SCRO + SCRV) the SCHR header declares, or null without a complete header.</summary>
    public uint? DeclaredReferenceCount { get; init; }

    /// <summary>Local-variable count the SCHR header declares, or null without a complete header.</summary>
    public uint? DeclaredVariableCount { get; init; }

    /// <summary>Whether a NEXT separator closed the block.</summary>
    public required bool HasNextSeparator { get; init; }

    /// <summary>
    ///     Index of this block's script in <see cref="DialogueRecord.ResultScripts" />, or null when the block
    ///     carried no source, bytecode, locals or references (and so has no entry there).
    /// </summary>
    public int? ResultScriptIndex { get; init; }
}
