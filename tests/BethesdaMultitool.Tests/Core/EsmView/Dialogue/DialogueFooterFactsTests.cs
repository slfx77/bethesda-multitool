using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER B.5, M2): the footer's unlocked topics and each button's source response come
///     from the STORED chain. Heirloom's responses where the first stored (0x2E56) and the first shown (0x2E91) both
///     unlock topic A, and 0x2E91 alone unlocks topic B.
/// </summary>
public sealed class DialogueFooterFactsTests
{
    private static readonly uint[] TopicsInStoredOrder = [0xA, 0xB];

    /// <summary>
    ///     An unlocked topic's source response is the first STORED one that adds it, and the topics follow the stored
    ///     order of first appearance. Near miss: the first shown (0x2E91 for A; B before A).
    /// </summary>
    [Fact]
    public void An_unlocked_topics_source_is_the_first_stored_response()
    {
        var a = new TopicDialogueNode { TopicFormId = 0xA, TopicName = "A" };
        var b = new TopicDialogueNode { TopicFormId = 0xB, TopicName = "B" };
        var nodes = F.Heirloom();
        nodes[0].AddedTopics.Add(a);
        nodes[2].AddedTopics.Add(b);
        nodes[2].AddedTopics.Add(a);
        var stored = new DialogueStoredChain(nodes);
        var story = DialogueStoryChain.Arrange(stored, F.FlagonScales(), BethesdaGame.Oblivion);
        Assert.Equal(0x2E91u, story.Nodes[0].Info.FormId);

        var unlocked = DialogueFooterFacts.UnlockedTopics(story.Source);
        var fromRows = DialogueFooterFacts.UnlockedTopics(new DialogueStoredChain(story.Nodes));

        Assert.Equal(TopicsInStoredOrder, unlocked.Select(entry => entry.Topic.TopicFormId));
        Assert.Equal(0x2E56u, unlocked[0].Source?.Info.FormId);
        Assert.Equal(0x2E91u, unlocked[1].Source?.Info.FormId);
        Assert.Equal(0x2E91u, fromRows[0].Source?.Info.FormId);
        Assert.Equal(0xBu, fromRows[0].Topic.TopicFormId);
    }

    /// <summary>
    ///     A topic only a follow-up response unlocks has no source in the chain (its button starts from the topic's
    ///     first response, as before). Near miss: the follow-up taken as the source.
    /// </summary>
    [Fact]
    public void A_topic_only_a_follow_up_unlocks_has_no_source()
    {
        var c = new TopicDialogueNode { TopicFormId = 0xC, TopicName = "C" };
        var nodes = F.Heirloom();
        var followUp = F.Node(0x2E99, "Follow-up.", F.Flagon, F.Newheim);
        followUp.AddedTopics.Add(c);
        nodes[1].FollowUpInfos.Add(followUp);

        var (topic, source) = Assert.Single(DialogueFooterFacts.UnlockedTopics(new DialogueStoredChain(nodes)));

        Assert.Equal(0xCu, topic.TopicFormId);
        Assert.Null(source);
    }
}
