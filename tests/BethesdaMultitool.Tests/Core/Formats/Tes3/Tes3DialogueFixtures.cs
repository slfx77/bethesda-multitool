using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using DialogueResponse = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.DialogueResponse;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Synthetic Morrowind dialogue for the dialogue tests: topics and INFOs as the parser builds them, each INFO
///     with its <see cref="Tes3InfoDetail" />.
/// </summary>
internal static class Tes3DialogueFixtures
{
    private static Tes3InfoDetail JournalLine(string response)
    {
        return new Tes3InfoDetail
        {
            Id = "j20",
            DialogType = Tes3DialogType.Journal,
            DispositionOrIndex = 20,
            Response = response
        };
    }

    internal const uint MurderFormId = 0x00000010;
    internal const uint BackgroundFormId = 0x00000020;

    /// <summary>A stored <c>Choice = n</c> condition (SCVR "01500" and an INTV of n).</summary>
    internal static Tes3InfoCondition ChoiceCondition(int number)
    {
        return new Tes3InfoCondition
        {
            Stored = "01500",
            Slot = 0,
            TypeCode = "1",
            FunctionCode = "50",
            OperatorCode = "0",
            IntValue = number
        };
    }

    internal static DialogTopicRecord Topic(uint formId, string name,
        Tes3DialogType type = Tes3DialogType.RegularTopic)
    {
        return new DialogTopicRecord
        {
            FormId = formId,
            EditorId = name,
            FullName = name,
            Tes3DialogType = type
        };
    }

    internal static DialogueRecord Info(uint formId, uint topicFormId, Tes3InfoDetail detail)
    {
        var responses = new List<DialogueResponse>();
        if (!string.IsNullOrEmpty(detail.Response))
        {
            responses.Add(new DialogueResponse { Text = detail.Response });
        }

        return new DialogueRecord
        {
            FormId = formId,
            EditorId = detail.Id,
            TopicFormId = topicFormId,
            Responses = responses,
            Tes3 = detail
        };
    }

    /// <summary>
    ///     Two plugins: the master's journal topic "MV_DeadTaxman" (0x30) with the line "j20" (0x31, index 20), and
    ///     the expansion's (stamp 0x01) redefinition of both, whose "j20" (0x01000031) replaces it.
    /// </summary>
    internal static RecordCollection ReplacedJournalFixture()
    {
        return new RecordCollection
        {
            IsTes3 = true,
            DialogTopics =
            [
                Topic(0x00000030, "MV_DeadTaxman", Tes3DialogType.Journal),
                Topic(0x01000030, "MV_DeadTaxman", Tes3DialogType.Journal)
            ],
            Dialogues =
            [
                Info(0x00000031, 0x00000030, JournalLine("Old.")),
                Info(0x01000031, 0x01000030, JournalLine("New."))
            ]
        };
    }

    /// <summary>
    ///     "murder": x (0x11) offers Choice 1 "Yes" and 2 "No"; y (0x12) holds Choice = 1, z (0x13) Choice = 2, w
    ///     (0x14) neither; "background" (0x20) has one line (0x21). Each INFO's PNAM names the one before it.
    /// </summary>
    internal static RecordCollection ChoiceFixture()
    {
        return new RecordCollection
        {
            IsTes3 = true,
            DialogTopics = [Topic(MurderFormId, "murder"), Topic(BackgroundFormId, "background")],
            Dialogues =
            [
                Info(0x00000011, MurderFormId, new Tes3InfoDetail
                {
                    Id = "1",
                    Response = "Did you find it?",
                    ResultText = "Choice \"Yes\" 1 \"No\" 2",
                    Choices =
                    [
                        new Tes3InfoChoice { Number = 1, Text = "Yes" },
                        new Tes3InfoChoice { Number = 2, Text = "No" }
                    ]
                }),
                Info(0x00000012, MurderFormId, new Tes3InfoDetail
                {
                    Id = "2",
                    PreviousId = "1",
                    Response = "Good.",
                    Conditions = [ChoiceCondition(1)]
                }),
                Info(0x00000013, MurderFormId, new Tes3InfoDetail
                {
                    Id = "3",
                    PreviousId = "2",
                    Response = "Too bad.",
                    Conditions = [ChoiceCondition(2)]
                }),
                Info(0x00000014, MurderFormId, new Tes3InfoDetail
                {
                    Id = "4",
                    PreviousId = "3",
                    Response = "Hello."
                }),
                Info(0x00000021, BackgroundFormId, new Tes3InfoDetail
                {
                    Id = "5",
                    Response = "I grew up in Balmora."
                })
            ]
        };
    }
}
