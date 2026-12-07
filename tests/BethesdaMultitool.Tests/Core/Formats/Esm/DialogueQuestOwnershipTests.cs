using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     QUEST-BROWSE: the quest an INFO takes from its topic (DIAL QNAM) in Skyrim, Fallout 4 and Fallout 76, and the
///     INFO panel's Quest row that says so. The rule is ours, not read in an executable, so the row names its source.
/// </summary>
public sealed class DialogueQuestOwnershipTests
{
    private const uint TopicId = 0x400;
    private const uint TopicQuest = 0x40;
    private const uint OwnQuest = 0x20;

    [Theory]
    [InlineData(BethesdaGame.Fallout4, TopicQuest)]
    [InlineData(BethesdaGame.Fallout76, TopicQuest)]
    [InlineData(BethesdaGame.Skyrim, TopicQuest)]
    [InlineData(BethesdaGame.FalloutNewVegas, null)]
    [InlineData(BethesdaGame.Fallout3, null)]
    [InlineData(BethesdaGame.Oblivion, null)]
    [InlineData(BethesdaGame.Starfield, TopicQuest)]
    public void TopicQuestFor_returns_the_topics_quest_only_for_lines_without_their_own(BethesdaGame game,
        uint? expected)
    {
        var topic = Topic();
        var topics = new Dictionary<uint, DialogTopicRecord> { [TopicId] = topic.Topic! };
        Assert.Equal(expected, DialogueQuestOwnership.EffectiveQuest(Record(7, TopicId, null), topics, game));
        Assert.Equal(OwnQuest, DialogueQuestOwnership.EffectiveQuest(Record(7, TopicId, OwnQuest), topics, game));
        Assert.Null(DialogueQuestOwnership.EffectiveQuest(Record(9, 0x999, null), topics, game));

        Assert.Equal(expected, DialogueQuestOwnership.TopicQuestFor(Record(7, TopicId, null), topic, game));
        // A line of another topic, and a line with a quest of its own, take nothing from this topic.
        Assert.Null(DialogueQuestOwnership.TopicQuestFor(Record(9, 0x999, null), topic, game));
        Assert.Null(DialogueQuestOwnership.TopicQuestFor(Record(10, TopicId, OwnQuest), topic, game));
        Assert.Null(DialogueQuestOwnership.TopicQuestFor(Record(7, TopicId, null), null, game));
    }

    [Fact]
    public void The_INFO_panel_names_a_quest_taken_from_the_topic()
    {
        var inherited = DialogueRecordDetailBuilder.BuildRecordDetailRows(Record(7, TopicId, null), null,
            id => $"Q{id:X}", _ => "speaker", topicQuestFormId: TopicQuest);
        var own = DialogueRecordDetailBuilder.BuildRecordDetailRows(Record(10, TopicId, OwnQuest), null,
            id => $"Q{id:X}", _ => "speaker", topicQuestFormId: TopicQuest);

        // Near miss: the inherited quest shown without saying where it came from.
        var inheritedQuest = Assert.Single(inherited, row => row.Label == "Quest");
        Assert.Equal("Q40 (from its topic, DIAL QNAM)", inheritedQuest.Value);
        Assert.Equal(TopicQuest, inheritedQuest.LinkFormId);

        // The INFO's own quest wins and is shown as before.
        var ownQuest = Assert.Single(own, row => row.Label == "Quest");
        Assert.Equal("Q20", ownQuest.Value);
        Assert.Equal(OwnQuest, ownQuest.LinkFormId);
    }

    private static DialogueRecord Record(uint id, uint topic, uint? quest) => new()
    {
        FormId = id,
        TopicFormId = topic,
        QuestFormId = quest
    };

    private static TopicDialogueNode Topic() => new()
    {
        TopicFormId = TopicId,
        TopicName = "MQ101Topic",
        Topic = new DialogTopicRecord
        {
            FormId = TopicId,
            EditorId = "MQ101Topic",
            QuestFormId = TopicQuest
        },
        InfoChain = []
    };
}
