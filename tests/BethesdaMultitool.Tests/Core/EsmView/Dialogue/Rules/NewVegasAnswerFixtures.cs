using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
// Aliases, as the committed dialogue tests spell the model types (NewGameConditionRulesTests).
using DialogTopicRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogTopicRecord;
using DialogueCondition = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueCondition;
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;
using DialogueResponse = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.DialogueResponse;
using GlobalRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc.GlobalRecord;
using QuestRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.QuestRecord;
using RecordCollection = BethesdaMultitool.Core.Formats.Esm.Models.RecordCollection;
using TopicDialogueNode = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.TopicDialogueNode;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ANSWER's synthetic New Vegas records (the pattern of NV-CHOOSE-CORE's NewVegasDialogueRulesTests): a menu
///     topic and GREETING, two running quests and a stopped one, one speaker, the clock global GameHour stored as 12.
///     Every condition is made by its function's NAME, its index checked against New Vegas's table first.
/// </summary>
internal static class NewVegasAnswerFixtures
{
    internal const uint Topic = 0x00100000;
    internal const uint Greeting = 0x000000C8;
    internal const uint QuestHigh = 0x00200001;
    internal const uint QuestLow = 0x00200002;
    internal const uint StoppedQuest = 0x00200003;
    internal const uint Speaker = 0x00300001;
    internal const uint GameHour = 0x00000038;

    internal const byte Random = 0x02;
    internal const byte RandomEnd = 0x20;
    internal const byte LowIntelligence = 0x10;

    /// <summary>The OR flag of a CTDA's type byte: the condition binds to the next one.</summary>
    internal const byte Or = 0x01;

    /// <summary>A comparison against a global: the comparison value holds the global's FormID.</summary>
    internal const byte AgainstGlobal = 0x04;

    private static readonly Dictionary<string, ushort> Indices = new(StringComparer.Ordinal)
    {
        ["GetStage"] = 0x3A,
        ["GetQuestVariable"] = 0x4F,
        ["GetGlobalValue"] = 0x4A,
        ["GetIsID"] = 0x48,
        ["GetRandomPercent"] = 0x4D
    };

    /// <summary>The rule set of the records and the speaker's new-game state.</summary>
    internal static (NewVegasDialogueRules Rules, NewVegasConversationState State) Setup(List<DialogueRecord> infos,
        uint topic = Topic)
    {
        var records = Records(infos, topic);
        var rules = Assert.IsType<NewVegasDialogueRules>(
            DialogueRuleSet.For(records, DialogueSourceKind.Plugins, true));
        var state = Assert.IsType<NewVegasConversationState>(rules.NewGame(Speaker, SpeakerSource.NpcPicker));
        return (rules, state);
    }

    internal static RecordCollection Records(List<DialogueRecord> infos, uint topic = Topic)
    {
        List<DialogTopicRecord> topics = [Dial(topic)];
        if (topic != Topic)
        {
            topics.Add(Dial(Topic));
        }

        return new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Quests =
            [
                new QuestRecord { FormId = QuestHigh, Flags = 0x01, Priority = 60 },
                new QuestRecord { FormId = QuestLow, Flags = 0x01, Priority = 40 },
                new QuestRecord { FormId = StoppedQuest, Flags = 0x00, Priority = 50 }
            ],
            Globals = [new GlobalRecord { FormId = GameHour, EditorId = "GameHour", ValueType = 'f', Value = 12 }],
            DialogTopics = topics,
            Dialogues = infos
        };
    }

    internal static DialogTopicRecord Dial(uint formId) =>
        new() { FormId = formId, EditorId = "Synthetic", TopicType = 0, QuestOrder = [QuestHigh, QuestLow] };

    internal static TopicDialogueNode Node(uint topic = Topic) => new() { TopicFormId = topic };

    /// <summary>A response of the topic in QuestHigh's group, said by the speaker, with one line of text.</summary>
    internal static DialogueRecord Info(uint formId, DialogueCondition[]? conditions = null, byte flags1 = 0,
        byte flags2 = 0, uint topic = Topic, uint quest = QuestHigh)
    {
        return new DialogueRecord
        {
            FormId = formId,
            TopicFormId = topic,
            QuestFormId = quest,
            SpeakerFormId = Speaker,
            InfoFlags = flags1,
            InfoFlagsExt = flags2,
            Responses = [new DialogueResponse { Text = "Line " + formId.ToString("X", CultureInfo.InvariantCulture) }],
            Conditions = [Make("GetIsID", "==", 1, Speaker), .. (conditions ?? [])]
        };
    }

    /// <summary>GetStage of a running quest is 0 at a new game: "== 5" is decided False.</summary>
    internal static DialogueCondition Failing() => Make("GetStage", "==", 5, QuestHigh);

    /// <summary>A quest variable no plugin stores a start value for: decided by play (or a statement) only.</summary>
    internal static DialogueCondition Variable(uint index, string comparisonOperator = "==", float value = 0,
        byte flags = 0) => Make("GetQuestVariable", comparisonOperator, value, QuestHigh, index, flags);

    /// <summary>GetRandomPercent below 50: a new value at each call, never a fact.</summary>
    internal static DialogueCondition Drawn() => Make("GetRandomPercent", "<", 50);

    /// <summary>A Subject CTDA of New Vegas's table, its index checked by name first.</summary>
    internal static DialogueCondition Make(string function, string comparisonOperator, float value,
        uint parameter1 = 0, uint parameter2 = 0, byte flags = 0)
    {
        var index = Indices[function];
        Assert.Equal(function, ConditionFunctionTable.For(BethesdaGame.FalloutNewVegas).GetName(index));
        var operatorBits = comparisonOperator switch
        {
            "==" => 0,
            "!=" => 1,
            ">" => 2,
            ">=" => 3,
            "<" => 4,
            "<=" => 5,
            _ => throw new ArgumentOutOfRangeException(nameof(comparisonOperator))
        };
        return new DialogueCondition
        {
            Type = (byte)((operatorBits << 5) | flags),
            ComparisonValue = value,
            FunctionIndex = index,
            Parameter1 = parameter1,
            Parameter2 = parameter2
        };
    }

    /// <summary>The list's rows of <paramref name="shown" />, in that order (numbers 1, 2, ...).</summary>
    internal static ResponseListPlan Rows(IReadOnlyList<DialogueRecord> shown) =>
        ResponseRowPlan.Build(shown, ResponseOrderSource.StoredPlugin, _ => "Doc", _ => ResponseWhen.None, null,
            English(), game: BethesdaGame.FalloutNewVegas);

    /// <summary>The When context of the records, names from a resolver of a few quests.</summary>
    internal static ResponseWhenContext Words(RecordCollection records)
    {
        var resolver = new FormIdResolver([], new Dictionary<uint, string>
        {
            [QuestHigh] = "High Quest",
            [QuestLow] = "Low Quest",
            [StoppedQuest] = "Stopped Quest",
            [Speaker] = "Doc"
        });
        return DialogueResponseWhen.CreateContext(records, resolver, English());
    }

    /// <summary>Words for any line that names a condition group: "the test" (the planner's own tests).</summary>
    internal static IReadOnlyList<PhrasePart>? PlainWords(WalkLine line) =>
        line.Group is { Count: > 0 } ? [new PhrasePart("the test")] : null;

    internal static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
