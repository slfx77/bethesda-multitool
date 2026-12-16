using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;

/// <summary>
///     Builds the typed dialogue models (<see cref="DialogTopicRecord" /> / <see cref="DialogueRecord" />)
///     from Fallout 4 (FO4) DIAL and INFO subrecords, so the schema-driven reader can feed the shared,
///     game-agnostic <see cref="Handlers.DialogueTreeBuilder" /> and the Dialogue tab works for FO4.
///     <b>Fallout 76 reuses this extractor</b>: its DIAL and INFO hold the same subrecords (measured on every INFO of
///     SeventySix.esm, 2026-12-15: TRDA 20 bytes with the response number at 4 and the sound at 5, NAM1, RNAM, DNAM,
///     ANAM, 32-byte CTDA). Three things differ: the names of the DIAL DATA categories
///     (<see cref="DialogTopicCategories" />), an ANAM that names a voice type more often than a person, and an ENAM of
///     8 bytes from form version 153 on, a u32 of flags whose low byte has Fallout 4's bits.
///     <para>
///         FO4 sits on the same Skyrim-era framing (lstring text, explicit ANAM speaker, 32-byte CTDA,
///         DIAL FULL/QNAM/DATA-Category), so the topic build and condition parse mirror
///         <see cref="SkyrimDialogueExtractor" />. The INFO response struct differs: FO4 uses <c>TRDA</c>
///         (emotion is a Keyword FormID, not the old numeric enum; response number at byte 4) in place of
///         Skyrim's <c>TRDT</c>, the response flags sit in <c>ENAM</c> with FO4 bit positions (no Goodbye
///         bit), and FO4 dropped the TCLT/NAME topic-linking subrecords (flow is scene/quest driven).
///         PC plugins are little-endian; numeric reads still honor the containing record's explicit byte
///         order rather than inferring a platform from the selected game.
///     </para>
///     <para>
///         <b>Read in both games</b>: the DIAL SNAM subtype and DATA flag byte
///         (<see cref="DialogTopicRecord.Subtype4CC" />, <see cref="DialogTopicRecord.TopicFlags" />; the subtype
///         decides, Fallout 4 rule 12), the INFO RNAM prompt into <see cref="DialogueRecord.PromptText" /> (the
///         option's button text, rule 31; in SeventySix.esm 11,226 INFOs, every one with text) and DNAM into
///         <see cref="DialogueRecord.SharedInfoFormId" /> (every one names an INFO). That the game speaks a DNAM
///         line's borrowed words is Skyrim's rule, not read in Fallout 4 or Fallout 76.
///     </para>
///     <para>
///         <b>Read for Fallout 4 alone</b> (<c>context.Game == BethesdaGame.Fallout4</c>):
///         <see cref="DialogueRecord.Fallout4" />, the whole ENAM word, its reset word, the form flags, GNAM, TSCE,
///         INTV and INCC (rules 13, 19, 26, 36 and the program's flag names, scout-verify item 6). Fallout 76 keeps
///         its own as stored (<see cref="DialogueRecord.Fallout76" />): its program is not read, its flags have other
///         names from bit 8 on, and its scene links name the phase in NAM0.
///     </para>
/// </summary>
internal sealed class Fallout4DialogueExtractor : IDialogueExtractor
{
    // FO4 condition function indices (wbDefinitionsFO4 — same as Skyrim/FNV).
    private const ushort GetIsRace = 69;
    private const ushort GetInFaction = 71;
    private const ushort GetIsId = 72;
    private const ushort GetIsVoiceType = 426;
    public static readonly Fallout4DialogueExtractor Instance = new();

    private Fallout4DialogueExtractor()
    {
    }

    public DialogTopicRecord BuildTopic(
        uint formId, string? editorId, IReadOnlyList<RawSubrecord> subs, bool isBigEndian,
        RecordParserContext context)
    {
        string? fullName = null;
        byte category = 0;
        uint? questFormId = null;
        var priority = 0f;
        string? subtype = null;
        byte? topicFlags = null;

        foreach (var sub in subs)
        {
            switch (sub.Signature)
            {
                case "FULL":
                    fullName = context.ReadFullName(sub.Data);
                    break;
                case "QNAM" when sub.Data.Length >= 4:
                    questFormId = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                case "PNAM" when sub.Data.Length >= 4:
                    priority = BinaryUtils.ReadFloat(sub.Data, 0, isBigEndian);
                    break;
                // DATA: Topic Flags (u8) + Category (u8) + Subtype (u16).
                case "DATA" when sub.Data.Length >= 2:
                    topicFlags = sub.Data[0];
                    category = sub.Data[1];
                    break;
                // SNAM: the subtype 4CC (rule 12: the 4CC decides, never the DATA word).
                case "SNAM" when sub.Data.Length >= 4:
                    subtype = System.Text.Encoding.ASCII.GetString(sub.Data, 0, 4);
                    break;
            }
        }

        return new DialogTopicRecord
        {
            FormId = formId,
            EditorId = editorId,
            FullName = fullName,
            TopicType = category,
            CategoryGame = context.Game == BethesdaGame.Fallout76 ? BethesdaGame.Fallout76 : BethesdaGame.Fallout4,
            Priority = priority,
            QuestFormId = questFormId is > 0 ? questFormId : null,
            Subtype4CC = subtype,
            TopicFlags = topicFlags,
            IsBigEndian = isBigEndian
        };
    }

    /// <summary>
    ///     Builds one INFO without its record header's form flags (read as 0); see the overload with them.
    /// </summary>
    public DialogueRecord BuildInfo(
        uint formId, string? editorId, uint? topicFormId, ushort infoIndex,
        IReadOnlyList<RawSubrecord> subs, bool isBigEndian, RecordParserContext context)
    {
        return BuildInfo(formId, editorId, topicFormId, infoIndex, subs, isBigEndian, context, 0);
    }

    /// <summary>
    ///     Builds one INFO. <paramref name="recordFlags" /> is the record header's form flags, kept in
    ///     <see cref="Fallout4InfoData.RecordFlags" /> for Fallout 4 (0x40 an INFO group, Fallout 4 rule 19) and in
    ///     <see cref="Fallout76InfoData.RecordFlags" /> for Fallout 76.
    /// </summary>
    internal static DialogueRecord BuildInfo(
        uint formId, string? editorId, uint? topicFormId, ushort infoIndex,
        IReadOnlyList<RawSubrecord> subs, bool isBigEndian, RecordParserContext context, uint recordFlags)
    {
        ArgumentNullException.ThrowIfNull(subs);
        ArgumentNullException.ThrowIfNull(context);
        var fallout4 = context.Game == BethesdaGame.Fallout4;
        var fallout76 = context.Game == BethesdaGame.Fallout76;
        ushort enamWord = 0;
        uint fallout76Flags = 0;
        string? startPhaseName = null;
        ushort? resetWord = null;
        string? prompt = null;
        uint? sharedInfo = null;
        uint? group = null;
        uint? startScene = null;
        uint? startPhase = null;
        uint? challenge = null;
        uint? previousInfo = null;
        byte infoFlags = 0;
        var responses = new List<DialogueResponse>();
        var conditionFunctions = new List<ushort>();
        var conditions = new List<DialogueCondition>();
        uint? speakerFormId = null;
        uint? speakerFactionFormId = null;
        uint? speakerRaceFormId = null;
        uint? speakerVoiceTypeFormId = null;

        // Each response is a TRDA (metadata) followed by NAM1 (lstring/inline text); emit on NAM1 using
        // the last TRDA seen.
        var haveTrda = false;
        byte responseNumber = 0;
        uint? soundFormId = null;
        var pendingConditionIndex = -1;

        foreach (var sub in subs)
        {
            if (sub.Signature is not ("CIS1" or "CIS2"))
            {
                pendingConditionIndex = -1;
            }

            switch (sub.Signature)
            {
                // ENAM: response flags (u16) + reset word (u16). Decode the word before taking its
                // low byte so big-endian records do not select the high byte. FO4 bit positions differ
                // from Oblivion/Skyrim (bit 0 is "Start Scene on End", not Goodbye), so remap explicitly.
                case "ENAM" when sub.Data.Length >= 2:
                    enamWord = BinaryUtils.ReadUInt16(sub.Data, 0, isBigEndian);
                    infoFlags = RemapInfoFlags((byte)enamWord);
                    resetWord = sub.Data.Length >= 4 ? BinaryUtils.ReadUInt16(sub.Data, 2, isBigEndian) : null;
                    // Fallout 76 from form version 153 on: flags (u32), reset word (u16), two bytes.
                    fallout76Flags = sub.Data.Length >= 8 ? BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian) : enamWord;
                    break;
                case "RNAM" when prompt is null:
                    prompt = context.ReadPromptText(sub.Data);
                    break;
                case "DNAM" when sub.Data.Length >= 4 && sharedInfo is null:
                    sharedInfo = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                // These go into the game's own data (Fallout 4 rules 13, 19, 36; Fallout 76 as stored).
                case "GNAM" when sub.Data.Length >= 4 && group is null:
                    group = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                case "TSCE" when sub.Data.Length >= 4 && startScene is null:
                    startScene = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                case "INTV" when sub.Data.Length >= 4 && startPhase is null:
                    startPhase = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                case "NAM0" when fallout76 && startPhaseName is null:
                    startPhaseName = EsmStringUtils.ReadNullTermString(sub.Data);
                    break;
                case "INCC" when fallout4 && sub.Data.Length >= 4 && challenge is null:
                    challenge = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                case "PNAM" when sub.Data.Length >= 4:
                    previousInfo = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    break;
                case "ANAM" when sub.Data.Length >= 4:
                    var anam = BinaryUtils.ReadUInt32(sub.Data, 0, isBigEndian);
                    if (anam != 0)
                    {
                        speakerFormId ??= anam;
                        // Fallout 76 alone names voice types here; Fallout 4's 2,555 are all people.
                        if (context.Game == BethesdaGame.Fallout76 && context.GetRecord(anam)?.RecordType == "VTYP")
                        {
                            speakerVoiceTypeFormId = anam;
                        }
                    }

                    break;
                // TRDA: Emotion (Keyword FormID) @0, Response number @4, Sound File (FormID) @5, ...
                // The emotion is a keyword rather than the old numeric enum, so leave EmotionType neutral.
                case "TRDA" when sub.Data.Length >= 5:
                    responseNumber = sub.Data[4];
                    soundFormId = sub.Data.Length >= 9
                        ? BinaryUtils.ReadUInt32(sub.Data, 5, isBigEndian)
                        : null;
                    haveTrda = true;
                    break;
                case "NAM1":
                    responses.Add(new DialogueResponse
                    {
                        Text = context.ReadDialogueText(sub.Data),
                        ResponseNumber = haveTrda ? responseNumber : (byte)0,
                        SoundFormId = haveTrda && soundFormId is > 0 ? soundFormId : null
                    });
                    haveTrda = false;
                    soundFormId = null;
                    break;
                case "CTDA" when sub.Data.Length == 32:
                    ParseCondition(sub.Data, isBigEndian, conditions, conditionFunctions,
                        ref speakerFormId, ref speakerFactionFormId, ref speakerRaceFormId,
                        ref speakerVoiceTypeFormId);
                    pendingConditionIndex = conditions.Count - 1;
                    break;
                case "CIS1" when pendingConditionIndex >= 0:
                    conditions[pendingConditionIndex] = conditions[pendingConditionIndex] with
                    {
                        Parameter1String = EsmStringUtils.ReadNullTermString(sub.Data)
                    };
                    break;
                case "CIS2" when pendingConditionIndex >= 0:
                    conditions[pendingConditionIndex] = conditions[pendingConditionIndex] with
                    {
                        Parameter2String = EsmStringUtils.ReadNullTermString(sub.Data)
                    };
                    pendingConditionIndex = -1;
                    break;
            }
        }

        return new DialogueRecord
        {
            FormId = formId,
            EditorId = editorId,
            TopicFormId = topicFormId,
            PreviousInfo = previousInfo is > 0 ? previousInfo : null,
            InfoFlags = infoFlags,
            InfoIndex = infoIndex,
            Responses = responses,
            ConditionFunctions = conditionFunctions,
            Conditions = conditions,
            SpeakerFormId = speakerFormId,
            SpeakerFactionFormId = speakerFactionFormId,
            SpeakerRaceFormId = speakerRaceFormId,
            SpeakerVoiceTypeFormId = speakerVoiceTypeFormId,
            PromptText = string.IsNullOrEmpty(prompt) ? null : prompt,
            SharedInfoFormId = sharedInfo is > 0 ? sharedInfo : null,
            Fallout4 = fallout4
                ? new Fallout4InfoData
                {
                    Flags = enamWord,
                    ResetWord = resetWord,
                    RecordFlags = recordFlags,
                    GroupFormId = group is > 0 ? group : null,
                    StartSceneFormId = startScene is > 0 ? startScene : null,
                    StartScenePhase = startPhase,
                    ChallengeLevel = challenge
                }
                : null,
            Fallout76 = fallout76
                ? new Fallout76InfoData
                {
                    Flags = fallout76Flags,
                    RecordFlags = recordFlags,
                    GroupFormId = group is > 0 ? group : null,
                    StartSceneFormId = startScene is > 0 ? startScene : null,
                    StartScenePhaseName = string.IsNullOrEmpty(startPhaseName) ? null : startPhaseName,
                    StartScenePhase = startPhase
                }
                : null,
            IsBigEndian = isBigEndian
        };
    }

    /// <summary>
    ///     Parses one FO4 CTDA condition and, when it positively asserts the speaker's identity, records
    ///     the FormID. The layout matches Skyrim's 32-byte CTDA: Type@0 / Function@8 / Parameter #1@12 /
    ///     Parameter #2@16 / Run On@20 / Reference storage@24 / signed Parameter #3@28, with numeric fields
    ///     decoded in the containing record's byte order. The shared dialogue model retains all three
    ///     trailing fields; semantic consumers decide whether offset 24 is a Reference FormID. Only a condition
    ///     that runs on the subject is about the speaker (one on the target or a quest alias is about somebody
    ///     else). The conditions come before ANAM in the record, so a person they name goes before ANAM's.
    /// </summary>
    private static void ParseCondition(
        byte[] data,
        bool isBigEndian,
        List<DialogueCondition> conditions,
        List<ushort> conditionFunctions,
        ref uint? speaker,
        ref uint? faction,
        ref uint? race,
        ref uint? voiceType)
    {
        if (!CtdaParser.TryDecode(data, isBigEndian, out var condition, out _))
        {
            return;
        }

        var typeByte = condition.Type;
        var usesGlobal = (typeByte & 0x04) != 0;
        var comparisonValue = condition.ComparisonValue;
        var functionIndex = condition.FunctionIndex;
        var param1 = condition.Parameter1;

        conditionFunctions.Add(functionIndex);
        conditions.Add(condition);

        var compOp = (typeByte >> 5) & 0x7;
        var isPositive = !usesGlobal && condition.RunOn == 0 &&
                         ((compOp is 0 or 3 && comparisonValue >= 0.99f) ||
                          (compOp is 1 or 2 && comparisonValue < 0.01f));
        if (!isPositive || param1 == 0)
        {
            return;
        }

        switch (functionIndex)
        {
            case GetIsId:
                speaker ??= param1;
                break;
            case GetInFaction:
                faction ??= param1;
                break;
            case GetIsRace:
                race ??= param1;
                break;
            case GetIsVoiceType:
                voiceType ??= param1;
                break;
        }
    }

    /// <summary>
    ///     Remaps the low byte of FO4's 16-bit INFO response-flags field onto the
    ///     <see cref="DialogueRecord" /> model's FNV bit layout. FO4 bits: Start Scene on End(0x01)
    ///     Random(0x02) SayOnce(0x04) RequiresPlayerActivation(0x08) Unknown(0x10) RandomEnd(0x20) — there
    ///     is no plain Goodbye bit (flow is scene driven), so only Random/SayOnce/RandomEnd carry over.
    ///     For Fallout 4 the whole word is kept in <see cref="Fallout4InfoData.Flags" /> (the program's names:
    ///     <c>Fallout4InfoFlags</c>).
    /// </summary>
    private static byte RemapInfoFlags(byte fo4)
    {
        byte flags = 0;
        if ((fo4 & 0x02) != 0) flags |= 0x02; // Random
        if ((fo4 & 0x04) != 0) flags |= DialogueRecord.SayOnceFlag;
        if ((fo4 & 0x20) != 0) flags |= DialogueRecord.RandomEndFlag;
        return flags;
    }
}
