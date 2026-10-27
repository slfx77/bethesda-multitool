using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>Selected Skyrim topic ownership and authored player wording, without mutating source INFO fields.</summary>
public sealed class SkyrimDialogueViewerTests
{
    [Fact]
    public void StructurallyAttachedInfosRemainVisibleUnderTheirDialQuest()
    {
        var infos = Enumerable.Range(0, 24).Select(index => Info((uint)(0x3FF66 + index))).ToArray();
        var topic = Topic(infos);
        var visible = DialogueViewerHelper.FilterInfoChain(topic, 10, null, BethesdaGame.Skyrim, strictQuestFilter: true);

        Assert.Equal(24, visible.Count);
        Assert.Same(infos[0], visible[0]);
        Assert.Equal(0x3FF66u, visible[0].Info.FormId);
        Assert.All(visible, node => Assert.Null(node.Info.QuestFormId));
        Assert.Same(infos[0].Info.Responses, visible[0].Info.Responses);
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(topic.InfoChain, 10, null, strictQuestFilter: true));
    }

    [Fact]
    public void ExplicitInfoQuestWinsWithoutLeakingConflictingOrUnparentedRows()
    {
        var inherited = Info(1);
        var authored = Info(2, quest: 10);
        var conflicting = Info(3, quest: 20);
        var anotherTopic = Info(4, parent: 0x200);
        var unparented = Info(5, parent: null);
        var topic = Topic(inherited, authored, conflicting, anotherTopic, unparented);

        Assert.Equal(new uint[] { 1, 2 }, DialogueViewerHelper.FilterInfoChain(topic, 10, null,
            BethesdaGame.Skyrim, strictQuestFilter: true).Select(node => node.Info.FormId));
        Assert.Same(conflicting, Assert.Single(DialogueViewerHelper.FilterInfoChain(topic, 20, null,
            BethesdaGame.Skyrim, strictQuestFilter: true)));
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(topic, 30, null,
            BethesdaGame.Skyrim, strictQuestFilter: true));
        Assert.Null(inherited.Info.QuestFormId);
        Assert.Equal(20u, conflicting.Info.QuestFormId);
    }

    [Fact]
    public void ReplacingOrRemovingTheWinningDialDoesNotLeaveInheritedOwnershipOnInfo()
    {
        var info = Info(1);
        var first = Topic(info);
        var replacement = first with { Topic = first.Topic! with { QuestFormId = 20 } };
        Assert.Single(DialogueViewerHelper.FilterInfoChain(first, 10, null, BethesdaGame.Skyrim, true));
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(replacement, 10, null, BethesdaGame.Skyrim, true));
        Assert.Single(DialogueViewerHelper.FilterInfoChain(replacement, 20, null, BethesdaGame.Skyrim, true));
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(first with { Topic = null }, 10, null, BethesdaGame.Skyrim, true));
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(first with
        {
            Topic = first.Topic! with { FormId = 0x200 }
        }, 10, null, BethesdaGame.Skyrim, true));
        Assert.Null(info.Info.QuestFormId);
        Assert.Null(info.Info.QuestAttributionSource);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Oblivion)]
    public void OtherGamesRetainExistingStrictInfoQuestFiltering(BethesdaGame game)
    {
        var authored = Info(2, quest: 10);
        var topic = Topic(Info(1), authored);
        Assert.Same(authored, Assert.Single(DialogueViewerHelper.FilterInfoChain(topic, 10, null, game, true)));
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(Topic(Info(1)), 10, null, game, true));
    }

    [Fact]
    public void SharedGreetingKeepsInfoSpecificQuestMembership()
    {
        var first = Info(1, quest: 10);
        var second = Info(2, quest: 20);
        var topic = Topic(first, second) with
        {
            Topic = new DialogTopicRecord { FormId = 0x100, EditorId = "GREETING" }
        };
        Assert.Same(first, Assert.Single(DialogueViewerHelper.FilterInfoChain(topic, 10, null, BethesdaGame.Skyrim, true)));
        Assert.Same(second, Assert.Single(DialogueViewerHelper.FilterInfoChain(topic, 20, null, BethesdaGame.Skyrim, true)));
    }

    [Fact]
    public void SpeakerFilteringAndLoopbackUseTheSameSelectedTopicScope()
    {
        var current = Topic(Info(1)) with { TopicFormId = 0x200, Topic = new DialogTopicRecord { FormId = 0x200, QuestFormId = 10 } };
        var first = Info(2, speaker: 100);
        var other = Info(3, speaker: 200);
        var topic = Topic(first, other);
        Assert.Same(first, Assert.Single(DialogueViewerHelper.FilterInfoChain(topic, 10, 100, BethesdaGame.Skyrim, true)));
        var tree = new DialogueTreeResult
        {
            QuestTrees = new() { [10] = new QuestDialogueNode { QuestFormId = 10, Topics = [current, topic] } }
        };
        Assert.Same(topic, Assert.Single(DialogueViewerHelper.CollectLoopbackTopicList(
            tree, null, current, 10, null, BethesdaGame.Skyrim)));
    }

    [Theory]
    [InlineData("Damn boot-lover.")]
    [InlineData("I yield. By the honor of Clan Shatter-Shield.")]
    public void NpcResponseCanLabelATopicButNeverBecomesPlayerSpeech(string response)
    {
        var info = Info(1);
        info = info with { Info = info.Info with { Responses = [new DialogueResponse { Text = response }] } };
        var topic = Topic(info);
        Assert.Equal(response, DialogueViewerHelper.ResolveTopicDisplayText(topic));
        Assert.Null(DialogueViewerHelper.ResolvePlayerPromptText(topic, info.Info));
        Assert.Equal(response, Assert.Single(info.Info.Responses).Text);
    }

    [Fact]
    public void AuthoredPlayerWordingSurvivesWithoutUsingBrowseLabelFallbacks()
    {
        var info = Info(1);
        var topic = Topic(info);
        Assert.Null(DialogueViewerHelper.ResolvePlayerPromptText(topic with { InfoChain = [] }));
        var fullName = topic with { Topic = topic.Topic! with { FullName = "What happened?" } };
        Assert.Equal("What happened?", DialogueViewerHelper.ResolvePlayerPromptText(fullName));
        var dummy = topic with { Topic = topic.Topic! with { DummyPrompt = "Tell me more." } };
        Assert.Equal("Tell me more.", DialogueViewerHelper.ResolvePlayerPromptText(dummy));
        Assert.Equal("Where next?", DialogueViewerHelper.ResolvePlayerPromptText(topic,
            info.Info with { PromptText = "Where next?" }));
        var authoredInfo = info with { Info = info.Info with { PromptText = "Why?" } };
        Assert.Equal("Why?", DialogueViewerHelper.ResolvePlayerPromptText(Topic(authoredInfo)));
    }

    [Fact]
    public void SelectedAuthoredPromptOverridesGenericTopicWording()
    {
        var info = Info(1);
        info = info with { Info = info.Info with { PromptText = "A response-specific player prompt." } };
        var topic = Topic(info);
        topic = topic with { Topic = topic.Topic! with { FullName = "Generic topic wording." } };
        Assert.Equal("A response-specific player prompt.", DialogueViewerHelper.ResolvePlayerPromptText(topic, info.Info, [info]));
        var precedingChoice = Info(2, parent: 0x200).Info with { PromptText = "An explicitly selected preceding choice." };
        Assert.Equal(precedingChoice.PromptText, DialogueViewerHelper.ResolvePlayerPromptText(topic, precedingChoice, [info]));
    }

    [Fact]
    public void FilteredOutInfosCannotSupplyPlayerWordingOnNavigationOrRerender()
    {
        var excluded = Info(1, quest: 20);
        excluded = excluded with { Info = excluded.Info with { PromptText = "Another quest's player wording." } };
        var included = Info(2);
        var topic = Topic(excluded, included);
        var visible = DialogueViewerHelper.FilterInfoChain(topic, 10, null, BethesdaGame.Skyrim, true);
        Assert.Null(DialogueViewerHelper.ResolvePlayerPromptText(topic, excluded.Info, visible));
        Assert.Null(DialogueViewerHelper.ResolvePlayerPromptText(topic, visibleInfos: visible));
        included = included with { Info = included.Info with { PromptText = "This quest's player wording." } };
        topic = Topic(excluded, included);
        Assert.Equal(included.Info.PromptText, DialogueViewerHelper.ResolvePlayerPromptText(topic, excluded.Info, [included]));
    }

    private static InfoDialogueNode Info(uint id, uint? parent = 0x100, uint? quest = null, uint? speaker = null) => new()
    {
        Info = new DialogueRecord
        {
            FormId = id, TopicFormId = parent, QuestFormId = quest, SpeakerFormId = speaker,
            Responses = [new DialogueResponse { ResponseNumber = 1, Text = "An authored NPC response." }]
        }
    };

    private static TopicDialogueNode Topic(params InfoDialogueNode[] infos) => new()
    {
        TopicFormId = 0x100, TopicName = "DGIntimidateVictoryTopic",
        Topic = new DialogTopicRecord { FormId = 0x100, EditorId = "DGIntimidateVictoryTopic", QuestFormId = 10 },
        InfoChain = infos.ToList()
    };
}
