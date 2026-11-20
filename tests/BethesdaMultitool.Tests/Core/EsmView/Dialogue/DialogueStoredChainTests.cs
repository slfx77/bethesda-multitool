using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB, second fix list A1: the Details line names a row's place in its topic's WHOLE chain, counted before
///     any filter, never its place among the rows a filter left (Browse by NPC, a strict quest filter, a Morrowind
///     Choice step). The topic here is Heirloom with one more line before it, of another speaker (0x2E40); the step
///     shows Newheim's three lines only. Every case fails on today's code (the whole-chain places do not exist).
/// </summary>
public sealed class DialogueStoredChainTests
{
    private static readonly string[] WholeDetails =
        ["4th of 4 in the file.", "3rd of 4 in the file.", "2nd of 4 in the file."];

    private static readonly string[] ShownOnlyDetails =
        ["3rd of 3 in the file.", "2nd of 3 in the file.", "1st of 3 in the file."];

    private static readonly int?[] WholePlaces = [2, 3, 4];

    /// <summary>
    ///     A speaker-filtered step of Heirloom: story order 0x2E91, 0x2E5A, 0x2E56, whose places in the whole topic are
    ///     4, 3 and 2 of 4. Near miss: their places among the shown three, "3rd of 3", "2nd of 3", "1st of 3".
    /// </summary>
    [Fact]
    public void A_filtered_step_names_the_place_in_the_whole_topic()
    {
        var whole = Whole();
        var stored = new DialogueStoredChain(whole.Skip(1), F.Topic([.. whole]), whole);

        var plan = Build(DialogueStoryChain.Arrange(stored, F.FlagonScales(), BethesdaGame.Oblivion));

        Assert.Equal(4, stored.WholeCount);
        Assert.Equal(WholePlaces, Enumerable.Range(0, stored.Count).Select(stored.WholePlaceOf));
        Assert.Equal(WholeDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.NotEqual(ShownOnlyDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.Equal(1, plan.Rows[0].Number);
    }

    /// <summary>
    ///     A path that cannot know the whole chain (none given, or a shown line that is not in it) draws NO Details
    ///     line, though the order is still arranged. Near miss: the shown-only places.
    /// </summary>
    [Fact]
    public void Without_the_whole_chain_no_line_is_drawn()
    {
        var whole = Whole();
        var unknown = new DialogueStoredChain(whole.Skip(1), null, null);
        var missing = new DialogueStoredChain(whole.Skip(1), null, [whole[0], whole[1]]);

        var unknownPlan = Build(DialogueStoryChain.Arrange(unknown, F.FlagonScales(), BethesdaGame.Oblivion));
        var missingPlan = Build(DialogueStoryChain.Arrange(missing, F.FlagonScales(), BethesdaGame.Oblivion));

        Assert.Null(unknown.WholeCount);
        Assert.Null(missing.WholeCount);
        Assert.Equal(TestOrderKind.None, unknownPlan.TestOrder);
        Assert.All(unknownPlan.Rows, row => Assert.Null(row.TestOrderText));
        Assert.All(missingPlan.Rows, row => Assert.Null(row.TestOrderText));
        Assert.Equal(0x2E91u, unknownPlan.Rows[0].InfoFormId);
    }

    /// <summary>
    ///     Nodes given alone ARE their topic's whole chain (each place its own); outside Morrowind the whole chain of a
    ///     topic is its own InfoChain. Near miss: no places, or another list.
    /// </summary>
    [Fact]
    public void Nodes_alone_are_the_whole_chain()
    {
        var stored = new DialogueStoredChain(F.Heirloom());
        var topic = F.Topic(F.Heirloom());

        Assert.Equal(3, stored.WholeCount);
        Assert.Equal(1, stored.WholePlaceOf(0));
        Assert.Same(topic.InfoChain, DialogueStoredChain.WholeChainOf(topic, null));
    }

    /// <summary>Heirloom with Rulf's line (another speaker, no stage test) stored before it.</summary>
    private static InfoDialogueNode[] Whole() =>
    [
        F.Node(0x2E40, "Rulf's line.", F.Flagon, 0x00035741, F.Condition(F.GetIsId, F.Equal, 1, 0x00035741)),
        .. F.Heirloom()
    ];

    private static ResponseListPlan Build(DialogueStoryChain story) =>
        ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(), ResponseOrderSource.StoredPlugin,
            id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"), _ => ResponseWhen.None, null,
            ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")), game: BethesdaGame.Oblivion, story: story);
}
