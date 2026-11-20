using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER B.5, M1): the Dialogue tab's rows are a DialogueStoryChain arranged from the
///     step's DialogueStoredChain, which the tab keeps; every plan (the first show, a theme change, the display-mode
///     redraw, Back and Forward) arranges from the stored chain. Heirloom's three responses (StoryOrderFixtures).
/// </summary>
public sealed class DialogueStoryChainTests
{
    private static readonly uint[] HeirloomStored = [0x2E56, 0x2E5A, 0x2E91];
    private static readonly uint[] HeirloomStory = [0x2E91, 0x2E5A, 0x2E56];

    /// <summary>
    ///     The design's 1, 3, 2: Heirloom's story rows arranged once more as if they were the stored order.
    /// </summary>
    private static readonly uint[] ArrangedTwice = [0x2E56, 0x2E91, 0x2E5A];

    private static readonly int[] StoredPositions = [2, 1, 0];
    private static readonly int[] CyclePositions = [2, 0, 1];
    private static readonly int[] CycleInverse = [1, 2, 0];
    private static readonly uint[] CycleStory = [0x3003, 0x3001, 0x3002];

    /// <summary>
    ///     THE DOUBLE ARRANGE: arranging the result's Source again gives the same order (the theme handler plans from
    ///     the stored chain the tab kept). Near miss: arranging the shown rows again, 1, 3, 2 in stored numbers (the
    ///     review's M1: the theme handler of HEAD passes the shown chain back).
    /// </summary>
    [Fact]
    public void Arranging_the_source_again_gives_the_same_order()
    {
        var story = Arrange(new DialogueStoredChain(F.Heirloom()));

        var again = Arrange(story.Source);
        var fromRows = Arrange(new DialogueStoredChain(story.Nodes));

        Assert.Equal(HeirloomStory, F.Ids(story.Nodes));
        Assert.Equal(HeirloomStory, F.Ids(again.Nodes));
        Assert.Equal(ArrangedTwice, F.Ids(fromRows.Nodes));
    }

    /// <summary>
    ///     Each row keeps its place in the source's order: Heirloom 3, 2, 1 (0-based 2, 1, 0), and the 3-cycle (fix
    ///     list S5; StoryOrderFixtures.Cycle derives it by hand) C, A, B with positions 2, 0, 1. Near miss: positions
    ///     equal to the rows' numbers, or the cycle's inverse 1, 2, 0 (a reversal such as Heirloom's cannot tell the
    ///     two apart).
    /// </summary>
    [Fact]
    public void Stored_positions_agree_with_the_source()
    {
        var story = Arrange(new DialogueStoredChain(F.Heirloom()));
        var cycle = Arrange(new DialogueStoredChain(F.Cycle()));

        Assert.Equal(StoredPositions, story.StoredPositions);
        Assert.Equal(CyclePositions, cycle.StoredPositions);
        Assert.NotEqual(CycleInverse, cycle.StoredPositions);
        Assert.Equal(CycleStory, F.Ids(cycle.Nodes));
        foreach (var chain in new[] { story, cycle })
        {
            for (var row = 0; row < chain.Nodes.Count; row++)
            {
                Assert.Same(chain.Source.Nodes[chain.StoredPositions[row]], chain.Nodes[row]);
            }

            Assert.NotNull(chain.Rule);
            Assert.True(chain.Arranged);
            Assert.False(chain.NotNamedKeyed);
        }
    }

    /// <summary>
    ///     The source is not modified: the topic's own chain (which FilterInfoChain hands back when no filter applies)
    ///     and the stored chain stay in stored order, and the result keeps the stored chain itself. Near miss: the
    ///     topic's InfoChain sorted in place.
    /// </summary>
    [Fact]
    public void The_source_is_not_modified()
    {
        var topic = F.Topic(F.Heirloom());
        var stored = new DialogueStoredChain(topic.InfoChain);

        var story = Arrange(stored);

        Assert.Equal(HeirloomStored, F.Ids(topic.InfoChain));
        Assert.Equal(HeirloomStored, F.Ids(stored.Nodes));
        Assert.Same(stored, story.Source);
    }

    /// <summary>
    ///     A game without story order (New Vegas here; every game but Oblivion in STORY-OB) and an Oblivion memory dump
    ///     keep the source's order, with no rule. Near miss: Heirloom's 3, 2, 1.
    /// </summary>
    [Fact]
    public void Another_game_and_a_dump_keep_the_source_order()
    {
        var stored = new DialogueStoredChain(F.Heirloom());

        var newVegas = DialogueStoryChain.Arrange(stored, F.FlagonScales(), BethesdaGame.FalloutNewVegas);
        var dump = DialogueStoryChain.Arrange(stored, F.FlagonScales(), BethesdaGame.Oblivion, memoryDump: true);

        Assert.Equal(HeirloomStored, F.Ids(newVegas.Nodes));
        Assert.Null(newVegas.Rule);
        Assert.Equal(HeirloomStored, F.Ids(dump.Nodes));
        Assert.Null(dump.Rule);
    }

    /// <summary>
    ///     Without the quest's stages no line has a key: the order is kept and Arranged is false (the count's note then
    ///     says no line needs a quest stage). Near miss: Arranged true, or 3, 2, 1 from keys made up without a scale.
    /// </summary>
    [Fact]
    public void Without_stages_nothing_moves()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(F.Heirloom()), QuestStageScales.None,
            BethesdaGame.Oblivion);

        Assert.Equal(HeirloomStored, F.Ids(story.Nodes));
        Assert.NotNull(story.Rule);
        Assert.False(story.Arranged);
    }

    /// <summary>
    ///     A big-endian (Xbox 360) master: its QUST records are not read here, so no rule applies and Heirloom keeps
    ///     the stored order and today's note (second fix list A2). Near miss: the same quest record little-endian,
    ///     which gets the rule and 3, 2, 1.
    /// </summary>
    [Fact]
    public void A_big_endian_master_gets_no_rule()
    {
        var bigEndian = DialogueStoryChain.Arrange(new DialogueStoredChain(F.Heirloom()), Scales(bigEndian: true),
            BethesdaGame.Oblivion);
        var littleEndian = DialogueStoryChain.Arrange(new DialogueStoredChain(F.Heirloom()), Scales(bigEndian: false),
            BethesdaGame.Oblivion);

        Assert.Null(bigEndian.Rule);
        Assert.Equal(HeirloomStored, F.Ids(bigEndian.Nodes));
        Assert.NotNull(littleEndian.Rule);
        Assert.Equal(HeirloomStory, F.Ids(littleEndian.Nodes));
    }

    /// <summary>Newheim's Flagon's stages as a typed quest, beside its QUST record in the given byte order.</summary>
    private static QuestStageScales Scales(bool bigEndian) =>
        QuestStageScales.Read(new RecordCollection
        {
            Game = BethesdaGame.Oblivion,
            Quests =
            [
                new QuestRecord
                {
                    FormId = F.Flagon,
                    Stages = [.. F.FlagonStages.Select(stage => new QuestStage { Index = stage })]
                }
            ],
            GenericRecords = [new GenericEsmRecord { FormId = F.Flagon, RecordType = "QUST", IsBigEndian = bigEndian }]
        });

    private static DialogueStoryChain Arrange(DialogueStoredChain stored) =>
        DialogueStoryChain.Arrange(stored, F.FlagonScales(), BethesdaGame.Oblivion);
}
