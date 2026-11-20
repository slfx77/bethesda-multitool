using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER B.5, M2): the header's quest, the player's line's prompt and the speech
///     challenge come from the STORED chain whatever order the rows stand in. Heirloom's responses with a prompt and a
///     speech challenge on the first STORED response (0x2E56) and on the first SHOWN one (0x2E91). The tab draws the
///     header from the stored chain it keeps after a theme change (DialogueStoryChain.Source) and from a fresh stored
///     chain after a display-mode change (FilterInfoChain again): both give the same facts.
/// </summary>
public sealed class DialogueHeaderFactsTests
{
    private const uint QuestTreeId = 0x0003_0000;

    /// <summary>The speech challenge flag as StoredInfoFlags reads an Oblivion response's model flags.</summary>
    private const byte Challenge = DialogueRecord.SpeechChallengeFlag;

    /// <summary>
    ///     The prompt and the challenge are the first STORED response's after a theme change and after a display-mode
    ///     change; the quest is the first stored response's under a filter. Near miss: the story chain's first,
    ///     0x2E91.
    /// </summary>
    [Fact]
    public void The_header_reads_the_stored_chain()
    {
        var topic = F.Topic(Prompted());
        var stored = new DialogueStoredChain(DialogueViewerHelper.FilterInfoChain(topic, F.Flagon, null,
            BethesdaGame.Oblivion, strictQuestFilter: true));
        var story = DialogueStoryChain.Arrange(stored, F.FlagonScales(), BethesdaGame.Oblivion);
        Assert.Equal(0x2E91u, story.Nodes[0].Info.FormId);

        var first = For(stored, topic);
        var afterTheme = For(story.Source, topic);
        var afterDisplayMode = For(new DialogueStoredChain(DialogueViewerHelper.FilterInfoChain(topic, F.Flagon,
            null, BethesdaGame.Oblivion, strictQuestFilter: true)), topic);
        var fromRows = For(new DialogueStoredChain(story.Nodes), topic);

        foreach (var facts in new[] { first, afterTheme, afterDisplayMode })
        {
            Assert.Equal(F.Flagon, facts.Quest);
            Assert.Equal(0x2E56u, facts.PromptInfo?.FormId);
            Assert.Equal(0x2E56u, facts.Challenge?.Info.FormId);
            Assert.Equal(0x2E56u, facts.Visible[0].Info.FormId);
        }

        Assert.Equal(0x2E91u, fromRows.PromptInfo?.FormId);
        Assert.Equal(0x2E91u, fromRows.Challenge?.Info.FormId);
    }

    /// <summary>
    ///     Without a filter the quest is the quest tree's that holds the topic, as before; without a tree, none. Near
    ///     miss: the first response's quest.
    /// </summary>
    [Fact]
    public void Without_a_filter_the_quest_is_the_trees()
    {
        var topic = F.Topic(Prompted());
        var tree = new DialogueTreeResult();
        tree.QuestTrees[QuestTreeId] = new QuestDialogueNode
        {
            QuestFormId = QuestTreeId,
            QuestName = "Tree quest",
            Topics = [topic]
        };
        var stored = new DialogueStoredChain(topic.InfoChain);

        Assert.Equal(QuestTreeId, DialogueHeaderFacts.For(stored, topic, tree, false, BethesdaGame.Oblivion).Quest);
        Assert.Null(DialogueHeaderFacts.For(stored, topic, null, true, BethesdaGame.Oblivion).Quest);
    }

    private static DialogueHeaderFacts For(DialogueStoredChain stored, TopicDialogueNode topic) =>
        DialogueHeaderFacts.For(stored, topic, new DialogueTreeResult(), true, BethesdaGame.Oblivion);

    /// <summary>Heirloom with a prompt and the speech challenge flag on 0x2E56 and on 0x2E91.</summary>
    private static InfoDialogueNode[] Prompted()
    {
        var nodes = F.Heirloom();
        return
        [
            nodes[0] with { Info = nodes[0].Info with { PromptText = "Stored prompt", InfoFlags = Challenge } },
            nodes[1],
            nodes[2] with { Info = nodes[2].Info with { PromptText = "Story prompt", InfoFlags = Challenge } }
        ];
    }
}
