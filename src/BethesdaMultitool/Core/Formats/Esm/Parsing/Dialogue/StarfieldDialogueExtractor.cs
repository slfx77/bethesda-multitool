using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;

/// <summary>Starfield's DIAL category and ordered INFO list, and its localized Wwise-backed response records.</summary>
internal sealed class StarfieldDialogueExtractor : IDialogueExtractor
{
    public static readonly StarfieldDialogueExtractor Instance = new();

    private StarfieldDialogueExtractor()
    {
    }

    public DialogTopicRecord BuildTopic(uint formId, string? editorId, IReadOnlyList<RawSubrecord> subs,
        bool isBigEndian, RecordParserContext context)
    {
        string? fullName = null;
        uint? quest = null;
        float priority = 0;
        byte category = 0;
        byte? flags = null;
        ushort? subtype = null;
        string? subtypeName = null;
        uint[] order = [];
        foreach (var sub in subs)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "FULL":
                    fullName = context.ReadFullName(data);
                    break;
                case "PNAM" when data.Length == 4:
                    priority = BinaryUtils.ReadFloat(data, 0, isBigEndian);
                    break;
                case "QNAM" when data.Length == 4:
                    quest = FormId(data, isBigEndian);
                    break;
                case "DATA" when data.Length == 4:
                    flags = data[0];
                    category = data[1];
                    subtype = BinaryUtils.ReadUInt16(data, 2, isBigEndian);
                    break;
                case "SNAM" when data.Length == 4:
                    subtypeName = System.Text.Encoding.ASCII.GetString(data);
                    break;
                case "TIFL" when data.Length % 4 == 0:
                    order = new uint[data.Length / 4];
                    for (var i = 0; i < order.Length; i++)
                    {
                        order[i] = BinaryUtils.ReadUInt32(data, i * 4, isBigEndian);
                    }

                    break;
            }
        }

        return new DialogTopicRecord
        {
            FormId = formId,
            EditorId = editorId,
            FullName = fullName,
            Priority = priority,
            QuestFormId = quest,
            TopicType = category,
            CategoryGame = BethesdaGame.Starfield,
            TopicFlags = flags,
            StarfieldSubtype = subtype,
            Subtype4CC = subtypeName,
            StarfieldInfoOrder = order,
            ResponseCount = order.Length,
            IsBigEndian = isBigEndian
        };
    }

    public DialogueRecord BuildInfo(uint formId, string? editorId, uint? topicFormId, ushort infoIndex,
        IReadOnlyList<RawSubrecord> subs, bool isBigEndian, RecordParserContext context)
    {
        return BuildInfo(formId, editorId, topicFormId, infoIndex, subs, isBigEndian, context, 0);
    }

    internal static DialogueRecord BuildInfo(uint formId, string? editorId, uint? topicFormId, ushort infoIndex,
        IReadOnlyList<RawSubrecord> subs, bool isBigEndian, RecordParserContext context, uint recordFlags)
    {
        StarfieldResponseData? response = null;
        string? prompt = null;
        uint? explicitSpeaker = null;
        uint? shared = null;
        uint? group = null;
        ushort flags = 0;
        ushort reset = 0;
        var responses = new List<DialogueResponse>();
        var conditions = new List<DialogueCondition>();
        var strings = new ConditionStringSiblingBinder();
        foreach (var sub in subs)
        {
            var data = sub.Data;
            if (strings.TryConsume(sub.Signature, data))
            {
                continue;
            }

            switch (sub.Signature)
            {
                case "TRDA":
                    // The middle word is a Wwise media ID. Fallout 4's byte response number and sound FormID do not apply.
                    response = data.Length == 12 ? new StarfieldResponseData(
                        BinaryUtils.ReadUInt32(data, 0, isBigEndian),
                        BinaryUtils.ReadUInt32(data, 4, isBigEndian),
                        BinaryUtils.ReadFloat(data, 8, isBigEndian)) : null;
                    break;
                case "NAM1":
                    responses.Add(new DialogueResponse { Text = context.ReadDialogueText(data), Starfield = response });
                    response = null;
                    break;
                case "RNAM":
                    prompt = context.ReadPromptText(data);
                    break;
                case "ANAM" when data.Length == 4:
                    explicitSpeaker = FormId(data, isBigEndian);
                    break;
                case "DNAM" when data.Length == 4:
                    shared = FormId(data, isBigEndian);
                    break;
                case "GNAM" when data.Length == 4:
                    group = FormId(data, isBigEndian);
                    break;
                case "ENAM" when data.Length == 4:
                    flags = BinaryUtils.ReadUInt16(data, 0, isBigEndian);
                    reset = BinaryUtils.ReadUInt16(data, 2, isBigEndian);
                    break;
                case "CTDA" when data.Length == 32:
                    conditions.Add(CtdaParser.Decode(data, isBigEndian));
                    strings.Begin(conditions);
                    break;
            }
        }

        // A required positive predicate on the subject can identify it. An OR choice, alias, package data,
        // negation or target condition cannot name the speaker; competing requirements stay in Conditions.
        var groups = ConditionGroups.Split(conditions);
        uint? SubjectRestriction(ushort function, string recordType)
        {
            uint? candidate = null;
            foreach (var (start, count) in groups)
            {
                var c = conditions[start];
                if (count != 1 || c.FunctionIndex != function || c.RunOn != 0 || (c.Type & 0x1F) != 0 ||
                    ConditionPhrases.Polarity(c) != true)
                {
                    continue;
                }

                if (candidate.HasValue && candidate != c.Parameter1)
                {
                    return null;
                }

                candidate = c.Parameter1;
            }

            return candidate is > 0 && context.GetRecord(candidate.Value)?.RecordType == recordType ? candidate : null;
        }

        var sharedFlags = DialogueRecord.RandomFlag | DialogueRecord.RandomEndFlag;
        if ((recordFlags & 0x40) == 0)
        {
            sharedFlags |= DialogueRecord.SayOnceFlag;
        }

        return new DialogueRecord
        {
            FormId = formId,
            EditorId = editorId,
            TopicFormId = topicFormId,
            InfoIndex = infoIndex,
            Responses = responses,
            Conditions = conditions,
            ConditionFunctions = conditions.Select(condition => condition.FunctionIndex).ToList(),
            SpeakerFormId = explicitSpeaker ?? SubjectRestriction(72, "NPC_"),
            SpeakerFactionFormId = SubjectRestriction(71, "FACT"),
            SpeakerRaceFormId = SubjectRestriction(69, "RACE"),
            SpeakerVoiceTypeFormId = SubjectRestriction(426, "VTYP"),
            PromptText = string.IsNullOrEmpty(prompt) ? null : prompt,
            SharedInfoFormId = shared,
            Starfield = new StarfieldInfoData(flags, reset, recordFlags, group),
            InfoFlags = (byte)(flags & sharedFlags),
            IsBigEndian = isBigEndian
        };
    }

    private static uint? FormId(byte[] data, bool bigEndian)
    {
        var value = BinaryUtils.ReadUInt32(data, 0, bigEndian);
        return value == 0 ? null : value;
    }
}
