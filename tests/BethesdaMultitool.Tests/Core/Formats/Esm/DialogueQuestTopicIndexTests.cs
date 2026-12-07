using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     QUEST-BROWSE: the Quest picker lists a topic under every quest that owns one of its lines, each with only that
///     quest's lines, so no line is counted under two quests. Skyrim, Fallout 4, Fallout 76 and Starfield
///     use the owning topic's DIAL QNAM when the line has no quest of its own.
/// </summary>
public sealed class DialogueQuestTopicIndexTests
{
    private const uint QuestA = 0x10;
    private const uint QuestB = 0x20;
    private const uint QuestC = 0x30;
    private const uint QuestD = 0x40;

    private static readonly uint[] ExpectedGroupOrder = [QuestA, QuestB, QuestC];
    private static readonly uint[] ExpectedLinesUnderQuestB = [2, 3];
    private static readonly uint[] ExpectedQuestsWithoutTreeNode = [QuestB, QuestC];
    private static readonly uint[] ExpectedInheritedLines = [7, 8];
    private static readonly uint[] ExpectedPickerOrder = [0x500, 0x600, 0x100];
    private static readonly uint[] ExpectedOwnQuestLines = [11];
    private static readonly uint[] ExpectedOwnAndInheritedQuestLines = [11, 12];
    private static readonly string[] ExpectedQuestBTexts = ["B seven", "B eight", "B two", "B three"];

    [Fact]
    public void A_shared_topic_is_listed_under_each_of_its_quests_with_its_own_lines()
    {
        var (tree, shared, own, _) = OblivionTree();

        var index = DialogueQuestTopicIndex.Build(tree, BethesdaGame.Oblivion);

        // Near misses: today's tree lists only quest A, leaving lines 2, 3 and 4 in no node; counting the whole chain
        // per node counts 4 + 1 + 4 + 4 = 13 lines for 6.
        Assert.Equal(ExpectedGroupOrder, index.Groups.Select(group => group.QuestFormId).ToArray());
        var a = index.Groups[0];
        Assert.Equal("Quest A", a.QuestName);
        Assert.Equal(2, a.Topics.Count);
        Assert.Same(shared, a.Topics[0].Topic);
        Assert.Equal(1u, Assert.Single(a.Topics[0].Lines).Info.FormId);
        Assert.Same(own, a.Topics[1].Topic);
        Assert.Equal(5u, Assert.Single(a.Topics[1].Lines).Info.FormId);

        var b = index.Groups[1];
        Assert.Null(b.QuestName);
        var bTopic = Assert.Single(b.Topics);
        Assert.Same(shared, bTopic.Topic);
        Assert.Equal(ExpectedLinesUnderQuestB, bTopic.Lines.Select(line => line.Info.FormId).ToArray());

        var c = index.Groups[2];
        Assert.Null(c.QuestName);
        Assert.Equal(4u, Assert.Single(Assert.Single(c.Topics).Lines).Info.FormId);

        // 1 + 1 + 2 + 1 = 5 lines under quest nodes, each once.
        Assert.Equal(5, index.Groups.Sum(group => group.Topics.Sum(topic => topic.Lines.Count)));
    }

    [Fact]
    public void Coverage_counts_each_line_once()
    {
        var (tree, _, _, _) = OblivionTree();

        var coverage = DialogueQuestTopicIndex.Build(tree, BethesdaGame.Oblivion).MeasureCoverage(tree);

        Assert.Equal(3, coverage.QuestsListed);
        Assert.Equal(2, coverage.QuestsWithoutTreeNode);
        Assert.Equal(ExpectedQuestsWithoutTreeNode, coverage.QuestsWithoutTreeNodeSample.ToArray());
        Assert.Equal(1, coverage.SharedTopics);
        Assert.Equal(6, coverage.Lines);
        Assert.Equal(5, coverage.LinesUnderQuests);
        Assert.Equal(1, coverage.LinesUnassignedOnly);
        Assert.Equal(0, coverage.LinesInNoNode);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void Lines_without_a_quest_take_their_owning_topics_quest(BethesdaGame game)
    {
        var (tree, topic) = Fallout4Tree();

        var index = DialogueQuestTopicIndex.Build(tree, game);
        var coverage = index.MeasureCoverage(tree);

        // Near miss: the Skyrim-only rule of b4cbe9e20 lists no line under quest D.
        var listed = Assert.Single(Assert.Single(index.Groups).Topics);
        Assert.Same(topic, listed.Topic);
        Assert.Equal(ExpectedInheritedLines, listed.Lines.Select(line => line.Info.FormId).ToArray());
        Assert.Equal(3, coverage.Lines);
        Assert.Equal(2, coverage.LinesUnderQuests);
        Assert.Equal(1, coverage.LinesInNoNode);
        // The viewer opens the topic with the same two lines.
        Assert.Equal(2, DialogueViewerHelper.FilterInfoChain(topic, QuestD, null, game, true).Count);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Oblivion)]
    public void Other_games_do_not_inherit_the_topic_quest(BethesdaGame game)
    {
        var (tree, topic) = Fallout4Tree();

        var index = DialogueQuestTopicIndex.Build(tree, game);
        var coverage = index.MeasureCoverage(tree);

        var listed = Assert.Single(Assert.Single(index.Groups).Topics);
        Assert.Same(topic, listed.Topic);
        Assert.Empty(listed.Lines);
        Assert.Equal(3, coverage.LinesInNoNode);
        Assert.Empty(DialogueViewerHelper.FilterInfoChain(topic, QuestD, null, game, true));
    }

    [Fact]
    public void Search_matches_only_the_lines_a_quest_shows()
    {
        var (tree, _, _, _) = OblivionTree();
        var index = DialogueQuestTopicIndex.Build(tree, BethesdaGame.Oblivion);

        // Near miss: DialogueMetadataBuilder.FilterTopics searches the whole chain, so quest A would match line 4.
        Assert.Single(DialogueQuestTopicIndex.FilterTopics(index.Find(QuestC)!.Topics, "farewell"));
        Assert.Empty(DialogueQuestTopicIndex.FilterTopics(index.Find(QuestA)!.Topics, "farewell"));
        Assert.Equal(2, DialogueQuestTopicIndex.FilterTopics(index.Find(QuestA)!.Topics, null).Count);
    }

    /// <summary>
    ///     Typing a listed quest's name keeps the quest with every topic (seen 2026-12-07: A0C00Y00 on Daggerfall
    ///     found nothing while the quest was in the list). Near miss: only topics searched, so a quest's name matches
    ///     nothing; and a quest whose name does not match must still keep only its matching topics.
    /// </summary>
    [Fact]
    public void Search_by_a_quests_name_keeps_all_of_its_topics()
    {
        var (tree, _, own, _) = OblivionTree();
        var index = DialogueQuestTopicIndex.Build(tree, BethesdaGame.Oblivion);
        var a = index.Find(QuestA)!;

        Assert.Empty(DialogueQuestTopicIndex.FilterTopics(a.Topics, "quest a"));
        Assert.Equal(2, DialoguePickerSearch.QuestTopics(a.Topics, "quest a", a.QuestName).Count);
        Assert.Same(own, Assert.Single(DialoguePickerSearch.QuestTopics(a.Topics, "OwnTopic", a.QuestName)).Topic);
        Assert.Empty(DialoguePickerSearch.QuestTopics(a.Topics, "farewell", a.QuestName));
        Assert.Equal(2, DialoguePickerSearch.QuestTopics(a.Topics, null, a.QuestName).Count);
        // Quest B has no name in the tree: a missing name matches nothing.
        Assert.Empty(DialoguePickerSearch.QuestTopics(index.Find(QuestB)!.Topics, "quest", (string?)null));
    }

    /// <summary>
    ///     Browse by NPC: a speaker found by the name or the second text of their row keeps every topic; any other
    ///     speaker keeps the topics that match. Near miss: a blank query treated as a match of every row's name.
    /// </summary>
    [Fact]
    public void Search_by_a_speakers_name_or_second_text_keeps_all_of_their_topics()
    {
        var (_, shared, own, _) = OblivionTree();
        var topics = new List<TopicDialogueNode> { shared, own };

        Assert.Equal(2, DialoguePickerSearch.SpeakerTopics(topics, "boone", "Craig Boone", null).Count);
        Assert.Equal(2,
            DialoguePickerSearch.SpeakerTopics(topics, "sniper", "Craig Boone", "First Recon sniper").Count);
        Assert.Same(own, Assert.Single(DialoguePickerSearch.SpeakerTopics(topics, "owntopic", "Craig Boone", null)));
        Assert.Empty(DialoguePickerSearch.SpeakerTopics(topics, "veronica", "Craig Boone", null));
        Assert.False(DialoguePickerSearch.RowMatches(" ", "Craig Boone"));
        Assert.False(DialoguePickerSearch.RowMatches(null, "Craig Boone"));
    }

    [Fact]
    public void SelectQuest_prints_one_quests_lines()
    {
        var (tree, shared, _, _) = OblivionTree();

        var selected = DialogueQuestTopicIndex.SelectQuest(tree, QuestB, BethesdaGame.Oblivion, _ => "Quest B");

        Assert.NotNull(selected);
        var (questId, quest) = Assert.Single(selected.QuestTrees);
        Assert.Equal(QuestB, questId);
        Assert.Equal("Quest B", quest.QuestName);
        var topic = Assert.Single(quest.Topics);
        Assert.Equal(ExpectedLinesUnderQuestB, topic.InfoChain.Select(line => line.Info.FormId).ToArray());
        Assert.Empty(selected.OrphanTopics);
        // The source node is copied, never changed.
        Assert.Equal(4, shared.InfoChain.Count);
        Assert.Null(DialogueQuestTopicIndex.SelectQuest(tree, 0x99, BethesdaGame.Oblivion, _ => "Quest 99"));
    }

    [Fact]
    public void SelectQuest_prints_linked_topics_with_the_quests_lines_in_the_pickers_order()
    {
        var shared = Topic(0x100, "SharedTopic", QuestA,
            Line(1, 0x100, QuestA, "A one"),
            Line(2, 0x100, QuestB, "B two"),
            Line(3, 0x100, QuestB, "B three"),
            Line(4, 0x100, QuestC, "C four"));
        var linkingLine = Line(7, 0x500, QuestB, "B seven") with
        {
            ChoiceTopics = [shared]
        };
        var alpha = Topic(0x500, "AlphaTopic", QuestB, linkingLine);
        var beta = Topic(0x600, "BetaTopic", QuestB, Line(8, 0x600, QuestB, "B eight"));
        var tree = new DialogueTreeResult
        {
            QuestTrees = new Dictionary<uint, QuestDialogueNode>
            {
                [QuestA] = new QuestDialogueNode
                {
                    QuestFormId = QuestA,
                    QuestName = "Quest A",
                    Topics = [shared]
                },
                [QuestB] = new QuestDialogueNode
                {
                    QuestFormId = QuestB,
                    QuestName = "Quest B",
                    Topics = [beta, alpha]
                }
            }
        };
        var unfilteredBefore = GeckDialogueWriter.GenerateDialogueTreeReport(tree, FormIdResolver.Empty);

        var selected = DialogueQuestTopicIndex.SelectQuest(tree, QuestB, BethesdaGame.Oblivion);

        Assert.NotNull(selected);
        var topics = Assert.Single(selected.QuestTrees).Value.Topics;
        // Near miss: the build order (BetaTopic, AlphaTopic, SharedTopic) instead of the picker's.
        Assert.Equal(ExpectedPickerOrder, topics.Select(topic => topic.TopicFormId).ToArray());
        var link = Assert.Single(Assert.Single(topics[0].InfoChain).ChoiceTopics);
        Assert.Same(topics[2], link);

        // Near miss: today's SelectQuest links to the original SharedTopic, which prints A's and C's lines too.
        var report = GeckDialogueWriter.GenerateDialogueTreeReport(selected, FormIdResolver.Empty);
        foreach (var text in ExpectedQuestBTexts)
        {
            Assert.Contains(text, report, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("A one", report, StringComparison.Ordinal);
        Assert.DoesNotContain("C four", report, StringComparison.Ordinal);

        // Near miss: a remap that changes the shared nodes changes the report without -q.
        Assert.Same(shared, Assert.Single(linkingLine.ChoiceTopics));
        Assert.Equal(4, shared.InfoChain.Count);
        Assert.Equal(unfilteredBefore, GeckDialogueWriter.GenerateDialogueTreeReport(tree, FormIdResolver.Empty));
    }

    [Theory]
    [InlineData(BethesdaGame.Starfield, true)]
    [InlineData(BethesdaGame.Oblivion, false)]
    public void The_quest_picker_and_viewer_agree_on_explicit_and_inherited_lines(BethesdaGame game, bool inheritsTopicQuest)
    {
        // A topic whose DIAL names quest A, with a line of A and a line without a quest of its own.
        var topic = Topic(0x700, "StarTopic", QuestA,
            Line(11, 0x700, QuestA, "Own quest"),
            Line(12, 0x700, null, "No quest"));
        var tree = new DialogueTreeResult
        {
            QuestTrees = new Dictionary<uint, QuestDialogueNode>
            {
                [QuestA] = new QuestDialogueNode
                {
                    QuestFormId = QuestA,
                    QuestName = "Quest A",
                    Topics = [topic]
                }
            }
        };

        var listed = Assert.Single(DialogueQuestTopicIndex.Build(tree, game).Find(QuestA)!.Topics);

        var expected = inheritsTopicQuest ? ExpectedOwnAndInheritedQuestLines : ExpectedOwnQuestLines;
        Assert.Equal(expected, listed.Lines.Select(line => line.Info.FormId).ToArray());
        Assert.Equal(expected, DialogueViewerHelper.FilterInfoChain(topic, QuestA, null, game, true)
            .Select(line => line.Info.FormId).ToArray());
    }

    [Fact]
    public void Loopback_under_a_quest_without_a_tree_node_uses_the_index()
    {
        var (tree, shared, _, loose) = OblivionTree();
        var index = DialogueQuestTopicIndex.Build(tree, BethesdaGame.Oblivion);

        var withIndex = DialogueViewerHelper.CollectLoopbackTopicList(tree, null, loose, QuestB, null,
            BethesdaGame.Oblivion, index.TopicsByQuest);
        var withoutIndex = DialogueViewerHelper.CollectLoopbackTopicList(tree, null, loose, QuestB, null,
            BethesdaGame.Oblivion);

        Assert.Same(shared, Assert.Single(withIndex));
        // Without the index the scope is the orphan list less the current topic: nothing.
        Assert.Empty(withoutIndex);
    }

    /// <summary>
    ///     Quests A, B, C. SharedTopic (DIAL quest A) holds lines 1 (A), 2 (B), 3 (B), 4 (C, "Farewell, friend.");
    ///     OwnTopic (A) holds line 5 (A); LooseTopic (no quest) holds line 6 (none). The tree lists A with both
    ///     topics and LooseTopic as an orphan, as DialogueTreeBuilder places them.
    /// </summary>
    private static (DialogueTreeResult Tree, TopicDialogueNode Shared, TopicDialogueNode Own,
        TopicDialogueNode Loose) OblivionTree()
    {
        var shared = Topic(0x100, "SharedTopic", QuestA,
            Line(1, 0x100, QuestA),
            Line(2, 0x100, QuestB),
            Line(3, 0x100, QuestB),
            Line(4, 0x100, QuestC, "Farewell, friend."));
        var own = Topic(0x200, "OwnTopic", QuestA, Line(5, 0x200, QuestA));
        var loose = Topic(0x300, "LooseTopic", null, Line(6, 0x300, null));
        var tree = new DialogueTreeResult
        {
            QuestTrees = new Dictionary<uint, QuestDialogueNode>
            {
                [QuestA] = new QuestDialogueNode
                {
                    QuestFormId = QuestA,
                    QuestName = "Quest A",
                    Topics = [shared, own]
                }
            },
            OrphanTopics = [loose]
        };
        return (tree, shared, own, loose);
    }

    /// <summary>
    ///     MQ101Topic (DIAL quest D) holds lines 7 and 8 of its own topic and line 9 of another topic, none with a
    ///     quest of its own, as a Fallout 4 INFO has none.
    /// </summary>
    private static (DialogueTreeResult Tree, TopicDialogueNode Topic) Fallout4Tree()
    {
        var topic = Topic(0x400, "MQ101Topic", QuestD,
            Line(7, 0x400, null),
            Line(8, 0x400, null),
            Line(9, 0x999, null));
        var tree = new DialogueTreeResult
        {
            QuestTrees = new Dictionary<uint, QuestDialogueNode>
            {
                [QuestD] = new QuestDialogueNode
                {
                    QuestFormId = QuestD,
                    QuestName = "Quest D",
                    Topics = [topic]
                }
            }
        };
        return (tree, topic);
    }

    private static InfoDialogueNode Line(uint id, uint topic, uint? quest, string? response = null)
    {
        var responses = new List<DialogueResponse>();
        if (response is not null)
        {
            responses.Add(new DialogueResponse
            {
                ResponseNumber = 1,
                Text = response
            });
        }

        return new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = id,
                TopicFormId = topic,
                QuestFormId = quest,
                Responses = responses
            }
        };
    }

    private static TopicDialogueNode Topic(uint id, string editorId, uint? dialQuest,
        params InfoDialogueNode[] lines) =>
        new()
        {
            TopicFormId = id,
            TopicName = editorId,
            Topic = new DialogTopicRecord
            {
                FormId = id,
                EditorId = editorId,
                QuestFormId = dialQuest
            },
            InfoChain = lines.ToList()
        };
}
