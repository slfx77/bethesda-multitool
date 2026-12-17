using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

public sealed class RedguardDialogueViewTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
    private static readonly RedguardTalkEnd[] Over = [new(null, [])];

    [Fact]
    public void OptionsLeadToTheirOwnLinesAndOnlyStoredTagsLinkToRecords()
    {
        var offer = new RedguardTalkChoice(7, "?ask", "Where is the ship?", 0xA001, "shipseen = 1",
        [
            new RedguardTalkLine("aask", "At the dock.", 0xA002, true, false, 0x240),
            new RedguardTalkLine("cask", "Thank you.", 0xA003, false, true, 0x258)
        ])
        {
            ReplyComplete = true,
            Ends = Over
        };
        var empty = new RedguardTalkChoice(19, "?end", "Farewell", 0xA004, null, [])
        {
            ReplyComplete = true,
            Ends = Over
        };
        RedguardTalkMenu[] menus = [new("ISLAND", "Sailor", 0x180, [offer, empty])];
        var view = RedguardDialogueView.Build(menus, English, TestContext.Current.CancellationToken);
        var group = Assert.Single(DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Redguard).Groups);
        Assert.Equal("Sailor (ISLAND)", group.QuestName);
        Assert.Equal("Talker", ClassicDialogueTopic.BrowseWord(BethesdaGame.Redguard, English));
        var menu = Assert.Single(group.Topics).Topic;
        var controls = Assert.Single(menu.InfoChain);
        Assert.Empty(controls.Info.Responses);
        var answer = controls.ChoiceTopics[0];
        var end = controls.ChoiceTopics[1];
        Assert.Equal("Where is the ship?", answer.TopicName);
        Assert.Equal("Farewell", end.TopicName);
        var option = Assert.IsType<RedguardDialogueTopic>(answer.Topic!.Classic);
        Assert.False(option.PlayerSpeaks);
        Assert.Equal("when shipseen = 1", option.ChoiceWords(answer, controls, English));
        Assert.Contains(option.ChoiceDetails(controls.Info.Classic),
            detail => detail.Label == "Option text record" && detail.Value == "?ask" && detail.LinkFormId == 0xA001);
        Assert.Contains(option.StepDetails(), detail => detail.Label == "Selection value" && detail.Value == "7");

        Assert.Equal(2, answer.InfoChain.Count);
        var npc = answer.InfoChain[0].Info;
        var player = answer.InfoChain[1].Info;
        Assert.Equal("At the dock.", Assert.Single(npc.Responses).Text);
        Assert.Equal("Thank you.", Assert.Single(player.Responses).Text);
        Assert.Equal("Sailor", view.Names.ResolveDisplayName(npc.SpeakerFormId!.Value));
        Assert.Equal("ISLAND", view.SpeakerDetail(npc.SpeakerFormId.Value));
        Assert.Equal("Cyrus", view.Names.ResolveDisplayName(player.SpeakerFormId!.Value));
        var line = Assert.IsType<RedguardDialogueLine>(npc.Classic);
        Assert.Same(menus[0], line.Menu);
        Assert.Same(offer.Lines[0], line.Line);
        Assert.True(line.Line!.Voiced);
        Assert.Contains(line.Details(), detail => detail.Value == "aask" && detail.LinkFormId == 0xA002);
        Assert.Contains(line.Details(), detail => detail.Label == "Line instruction offset" && detail.Value == "0x240");
        Assert.Null(line.EndLine(English));
        Assert.Empty(line.Conditions().Lines);
        Assert.Equal("The script ends the conversation here.", player.Classic!.EndLine(English));
        Assert.Empty(end.InfoChain);
        Assert.Equal("This answer ends the conversation without a spoken line.",
            DialogueEmptyStepLine.Text(end, ResponseOrderSource.ScriptWalk, English));

        var index = new Dictionary<uint, TopicDialogueNode> { [end.TopicFormId] = menu };
        view.AddTo(index);
        Assert.Same(menu, index[end.TopicFormId]);
        Assert.Same(answer, index[npc.FormId]);
        Assert.Same(answer, index[player.FormId]);
        Assert.Same(answer, index[answer.TopicFormId]);
        Assert.InRange(npc.FormId, ClassicDialogueIds.Base + 1, ClassicDialogueIds.Last);
        Assert.False(index.ContainsKey(0xA001));
        Assert.False(index.ContainsKey(0xA002));
    }

    /// <summary>
    ///     A line under a condition shows it; with two ways to end, each end is a row of its own under its condition,
    ///     and only the one that opens a menu offers that menu's options.
    /// </summary>
    [Fact]
    public void BranchesShowTheirConditionsAndEachEndIsARow()
    {
        var branched = new RedguardTalkChoice(1, "?try", "Buy a chance", 0xA001, null,
        [
            new("poor", "Come back with gold.", 0xA002, false, false, 50)
                { Conditions = ["HaveItem(2, GOLD) < 100", "local1 = 2"] },
            new("rich", "Here you go.", 0xA003, false, false, 70) { Conditions = ["HaveItem(2, GOLD) >= 100"] }
        ])
        {
            ReplyComplete = true,
            Ends = [new(null, ["HaveItem(2, GOLD) < 100"]), new(10, ["HaveItem(2, GOLD) >= 100"])]
        };
        var view = RedguardDialogueView.Build([new("ISLAND", "Sailor", 10, [branched])], English,
            TestContext.Current.CancellationToken);
        var menu = Assert.Single(Assert.Single(view.Tree.QuestTrees.Values).Topics);
        var answer = Assert.Single(Assert.Single(menu.InfoChain).ChoiceTopics);
        Assert.Equal(4, answer.InfoChain.Count);
        var rows = answer.InfoChain.Select(row => Assert.IsType<RedguardDialogueLine>(row.Info.Classic)).ToList();

        Assert.Equal(
            ["HaveItem(2, GOLD) < 100 / local1 = 2", "HaveItem(2, GOLD) >= 100", "HaveItem(2, GOLD) < 100",
                "HaveItem(2, GOLD) >= 100"],
            rows.Select(row => string.Join(" / ", row.Conditions().Lines.Select(line => line.Text))));
        Assert.Equal([null, null, "The script ends the conversation here.", "The script returns to a dialogue menu."],
            rows.Select(row => row.Note(English)));
        Assert.All(rows, row => Assert.Null(row.EndLine(English)));
        Assert.Equal("2 dialogue lines", rows[0].CountLine(rows, English));
        Assert.Equal([0, 0, 0, 1], answer.InfoChain.Select(row => row.ChoiceTopics.Count));
        Assert.Same(answer, Assert.Single(answer.InfoChain[3].ChoiceTopics));
    }

    /// <summary>
    ///     The end of an answer whose last line is not always spoken stands on a row of its own, and a line another
    ///     object of the map speaks is that object's, the same one whose own menus the map has.
    /// </summary>
    [Fact]
    public void ConditionalLastLineLeavesTheEndToItsOwnRowAndAnotherObjectSpeaksAsItself()
    {
        var bye = new RedguardTalkChoice(1, "?bye", "Bye", 0xA001, null,
        [
            new("obya", "Farewell, friend.", 0xA002, false, false, 50)
                { Conditions = ["CyrusFriend = 0"], Speaker = "Coyle" }
        ])
        {
            ReplyComplete = true,
            Ends = Over
        };
        var view = RedguardDialogueView.Build(
            [new("ISLAND", "Guard", 10, [bye]), new("ISLAND", "COYLE", 20, [bye])], English,
            TestContext.Current.CancellationToken);

        var speakers = new HashSet<uint?>();
        foreach (var group in view.Tree.QuestTrees.Values)
        {
            var answer = Assert.Single(Assert.Single(Assert.Single(group.Topics).InfoChain).ChoiceTopics);
            Assert.Equal(2, answer.InfoChain.Count);
            Assert.Null(answer.InfoChain[0].Info.Classic!.EndLine(English));
            Assert.Equal("The script ends the conversation here.", answer.InfoChain[1].Info.Classic!.Note(English));
            Assert.Empty(answer.InfoChain[1].Info.Classic!.Conditions().Lines);
            speakers.Add(answer.InfoChain[0].Info.SpeakerFormId);
        }

        Assert.Equal("COYLE", view.Names.ResolveDisplayName(Assert.Single(speakers)!.Value));
    }

    [Fact]
    public void ReturnsOfferTheDestinationChoicesAndUnresolvedBranchesOfferNone()
    {
        var loop = new RedguardTalkChoice(1, "?ask", "Ask again", 0xA001, null,
            [new("line", "Yes.", 0xA002, false, false, 50)])
        {
            Ends = [new(10, [])],
            ReplyComplete = true
        };
        var jump = new RedguardTalkChoice(2, "?new", "Next topic", 0xA003, null, [])
        {
            Ends = [new(20, [])],
            ReplyComplete = true
        };
        var cut = new RedguardTalkChoice(3, "?cut", "Wait", 0xA004, null,
            [new("line", "Yes.", 0xA002, false, false, 88)]);
        var noLine = new RedguardTalkChoice(4, "?alt", "Ask someone else", 0xA005, null, []);
        RedguardTalkMenu[] menus =
        [
            new("ISLAND", "Sailor", 10, [loop, jump, cut, noLine]),
            new("ISLAND", "Sailor", 20, [noLine]),
            new("ISLAND", "Guard", 10, [noLine]),
            new("CAVERN", "Sailor", 10, [noLine])
        ];
        var view = RedguardDialogueView.Build(menus, English, TestContext.Current.CancellationToken);
        Assert.Equal(3, view.Tree.QuestTrees.Count);
        var group = Assert.Single(view.Tree.QuestTrees.Values, quest => quest.QuestName == "Sailor (ISLAND)");
        var first = Assert.Single(group.Topics[0].InfoChain);
        var second = Assert.Single(group.Topics[1].InfoChain);
        Assert.Equal(4, first.ChoiceTopics.Count);
        var repeated = first.ChoiceTopics[0];
        var offeredAgain = DialogueViewerHelper.CollectLinkedTopics(repeated.InfoChain, repeated.TopicFormId);
        Assert.Equal(4, offeredAgain.Count);
        Assert.Same(repeated, offeredAgain[repeated.TopicFormId].Topic);
        Assert.Null(Assert.Single(repeated.InfoChain).Info.Classic!.EndLine(English));
        var silentReturn = Assert.Single(first.ChoiceTopics[1].InfoChain);
        Assert.Empty(silentReturn.Info.Responses);
        Assert.Same(Assert.Single(second.ChoiceTopics), Assert.Single(silentReturn.ChoiceTopics));
        var unresolved = Assert.Single(first.ChoiceTopics[2].InfoChain);
        Assert.Empty(unresolved.ChoiceTopics);
        Assert.Equal("Further script steps are unresolved.", unresolved.Info.Classic!.EndLine(English));
        Assert.NotEqual(unresolved.Info.FormId, Assert.Single(repeated.InfoChain).Info.FormId);
        Assert.Equal("No line has been identified on this answer path.",
            DialogueEmptyStepLine.Text(first.ChoiceTopics[3], ResponseOrderSource.ScriptWalk, English));
    }

    [Fact]
    public void MissingOrAmbiguousReturnTargetsCannotLinkIntoAnotherMapOrActor()
    {
        var jump = new RedguardTalkChoice(6, "?hop", "Return", 0xA001, null, [])
        {
            Ends = [new(20, [])],
            ReplyComplete = true
        };
        RedguardTalkMenu[] menus =
        [
            new("ISLAND", "Sailor", 10, [jump]),
            new("ISLAND", "Guard", 20, [jump]),
            new("CAVERN", "Sailor", 20, [jump]),
            new("CAVERN", "Sailor", 20, [jump])
        ];
        var view = RedguardDialogueView.Build(menus, English, TestContext.Current.CancellationToken);
        var missing = Assert.Single(view.Tree.QuestTrees.Values, quest => quest.QuestName == "Sailor (ISLAND)");
        var ambiguous = Assert.Single(view.Tree.QuestTrees.Values, quest => quest.QuestName == "Sailor (CAVERN)");
        foreach (var menu in missing.Topics.Concat(ambiguous.Topics))
        {
            var answer = Assert.Single(Assert.Single(menu.InfoChain).ChoiceTopics);
            Assert.Empty(answer.InfoChain);
        }
        Assert.Throws<OperationCanceledException>(() =>
            RedguardDialogueView.Build(menus, English, new CancellationToken(true)));
    }
}
