using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>Arena's town conversation menus, built from a synthetic TEMPLATE.DAT.</summary>
public sealed class ArenaTownTalkTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    // The keys of each menu in menu order, as read in ACD.EXE v1.07 (ArenaTownTalk's summary).
    private static readonly int[] Who =
    [
        100, 115, 102, 101, 117, 116, 103, 118, 104, 119, 105, 120, 106, 121, 107, 122, 108, 123, 109, 124, 110, 125,
        111, 126, 112, 127, 113, 128, 114, 129
    ];

    private static readonly int[] Rumors =
    [
        159, 185, 204, 205, 206, 207, 208, 209, 210, 211, 212, 213, 214, 215, 216, 217, 218, 219, 162, 163, 164, 165,
        166, 167, 168, 160, 186, 187, 188, 189, 190, 191, 192, 193, 194
    ];

    /// <summary>Rumors topics whose titles the first test spells out.</summary>
    private static readonly int[] RumorPicks = [18, 24, 25, 26, 27, 30, 31, 34];

    /// <summary>Tavern topics whose titles the first test spells out.</summary>
    private static readonly int[] TavernPicks = [9, 10, 16];

    private static readonly int[] Tavern =
        [159, 185, 162, 163, 164, 165, 166, 167, 168, 196, 197, 198, 199, 200, 201, 202, 203];

    [Fact]
    public void EachMenuListsItsEntriesInMenuOrderBeforeTheTables()
    {
        Assert.Equal(Who, Keys(ArenaTownTalkMenu.WhoAreYou));
        Assert.Equal([261, 260, 259], Keys(ArenaTownTalkMenu.WhereIs));
        Assert.Equal(Rumors, Keys(ArenaTownTalkMenu.Rumors));
        Assert.Equal(Tavern, Keys(ArenaTownTalkMenu.TavernRumors));
        Assert.Equal([113, 128, 114, 129, 259], ArenaTownTalk.Menus.SelectMany(menu => menu.Entries)
            .Where(entry => entry.Unused).Select(entry => entry.Key));

        var keys = ArenaTownTalk.Menus.SelectMany(menu => menu.Entries).Select(entry => entry.Key).Distinct();
        var view = ArenaDialogueView.Build([], Template(keys.Select(key => (key, 2))), English,
            TestContext.Current.CancellationToken);
        var picker = DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Arena);
        Assert.Equal(["Who are you?", "Where is...", "Rumors", "Tavern keeper's rumors"],
            picker.Groups.Select(group => group.QuestName));
        Assert.Equal([30, 3, 35, 17], picker.Groups.Select(group => group.Topics.Count));
        Assert.All(picker.Groups, group => Assert.Equal("TEMPLATE.DAT", view.Names.GetEditorId(group.QuestFormId)));
        Assert.Equal(["Townsperson · First meeting", "Townsperson · Met before", "Courtesan · First meeting",
                "Courtesan · First meeting", "Courtesan · Met before", "Courtesan · Met before",
                "Jester · First meeting"],
            picker.Groups[0].Topics.Take(7).Select(entry => entry.Topic.TopicName));
        Assert.Equal(["Nearby", "Farther away", "No idea"],
            picker.Groups[1].Topics.Select(entry => entry.Topic.TopicName));
        Assert.Equal(["General · Nothing heard", "General · Town rumor", "General · Artifact 0"],
            picker.Groups[2].Topics.Take(3).Select(entry => entry.Topic.TopicName));
        Assert.Equal(["Palace news · Job 1", "Palace news · Job 7", "Work · None", "Work · Far away",
                "Work within 80 blocks · Delivery", "Work within 80 blocks · Escort",
                "Work within 40 blocks · Delivery", "Work within 40 blocks · Escort"],
            RumorPicks.Select(i => picker.Groups[2].Topics[i].Topic.TopicName));
        Assert.Equal(["Work · None at the palace", "Work · Palace job 0", "Work · Palace job 6"],
            TavernPicks.Select(i => picker.Groups[3].Topics[i].Topic.TopicName));

        var ids = new HashSet<uint>();
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);
        view.AddTo(index);
        foreach (var group in picker.Groups)
        {
            Assert.True(ids.Add(group.QuestFormId));
            foreach (var entry in DialogueQuestTopicIndex.InPickerOrder(group.Topics, entry => entry.Topic))
            {
                Assert.True(ids.Add(entry.Topic.TopicFormId));
                Assert.False(DialogueStepRules.PlayerSpeaks(entry.Topic, BethesdaGame.Arena));
                Assert.Equal(2, entry.Lines.Count);
                foreach (var row in entry.Lines)
                {
                    Assert.True(ids.Add(row.Info.FormId));
                    Assert.Same(entry.Topic, index[row.Info.FormId]);
                    Assert.Empty(row.ChoiceTopics);
                }
            }
        }

        // The town menus take the four id blocks after the six tables' (512 ids each).
        Assert.Equal(ClassicDialogueIds.Base + 1 + 6 * 512, picker.Groups[0].QuestFormId);
        Assert.All(ids,
            id => Assert.InRange(id, ClassicDialogueIds.Base + 1 + 6 * 512, ClassicDialogueIds.Base + 10 * 512));
        Assert.Equal(4 + 85 + 85 * 2, ids.Count);
    }

    [Fact]
    public void RowsShowEachVariantAndDetailsSayWhenTheGameChoosesIt()
    {
        var view = ArenaDialogueView.Build([], Template([(118, 2), (128, 1), (189, 3)]), English,
            TestContext.Current.CancellationToken);
        var groups = view.Tree.QuestTrees.Values.ToList();
        Assert.Equal(["Who are you?", "Rumors"], groups.Select(group => group.QuestName));
        var jester = groups[0].Topics[0];
        Assert.Equal("Jester · Met before", jester.TopicName);
        var rows = jester.InfoChain.Select(row => row.Info).ToList();
        Assert.Equal(["Entry 118 line 0 %n", "Entry 118 line 1 %n"],
            rows.Select(row => Assert.Single(row.Responses).Text));
        var plan = ResponseRowPlan.Build(rows, ResponseOrderSource.ScriptWalk, _ => "", _ => ResponseWhen.None,
            null, English, game: BethesdaGame.Arena);
        Assert.Equal("2 stored lines", plan.CountText);
        Assert.Equal(["0", "1"], plan.Rows.Select(row => row.NumberText));
        Assert.All(plan.Rows, row => Assert.Null(row.TextNote));
        var details = rows[1].Classic!.Details();
        Assert.Equal(["Source", "Entry", "Asked", "When", "Variant", "Template code"],
            details.Select(detail => detail.Label));
        Assert.Equal(["TEMPLATE.DAT", "#0118", "Who are you?",
                "When the block the person stands on is marked as met.", "1",
                "%n: the full name of the person spoken to"],
            details.Select(detail => detail.Value));

        // An entry no kind of person leads to keeps its rows, each marked unused.
        var cleaner = groups[0].Topics[1];
        Assert.Equal("Street cleaner · Met before", cleaner.TopicName);
        Assert.Equal("Unused. The town conversation never chooses this entry.",
            Assert.Single(cleaner.InfoChain).Info.Classic!.Note(English));

        // Ids follow each entry's place in its menu, so a missing entry moves no other topic.
        var who = ClassicDialogueIds.Base + 1 + 6 * 512;
        Assert.Equal([who + 1 + 7, who + 1 + 27], groups[0].Topics.Select(topic => topic.TopicFormId));
        var guard = Assert.Single(groups[1].Topics);
        Assert.Equal("Work within 80 blocks · Protection", guard.TopicName);
        Assert.Equal(who + 2 * 512 + 1 + 29, guard.TopicFormId);
        Assert.Equal("Work, when the nearest open job is 41 to 80 blocks away.",
            guard.InfoChain[2].Info.Classic!.Details().Single(detail => detail.Label == "When").Value);
    }

    [Fact]
    public void TheTextAfterTheLastAmpersandIsNeverShownAndBreaksBecomeSpaces()
    {
        var template = ArenaTemplateDat.ParseText(
            "#0260\r\nOh, it's  %di\r\nof here.&  That's a\r\nbit %di.&\r\nnever shown\r\n");
        var view = ArenaDialogueView.Build([], template, English, TestContext.Current.CancellationToken);
        var farther = Assert.Single(Assert.Single(view.Tree.QuestTrees.Values).Topics);
        Assert.Equal("Farther away", farther.TopicName);
        Assert.Equal(["Oh, it's %di of here.", "That's a bit %di."],
            farther.InfoChain.Select(row => Assert.Single(row.Info.Responses).Text));
        Assert.Contains("16 blocks or more", farther.Topic!.Classic!.StepDetails().Single(d => d.Label == "When").Value,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutTemplateDatOnlyTheTablesAreListed()
    {
        var view = ArenaDialogueView.Build([], null, English, TestContext.Current.CancellationToken);
        Assert.Empty(view.Tree.QuestTrees);
    }

    private static IEnumerable<int> Keys(ArenaTownTalkMenu menu) =>
        ArenaTownTalk.Menus.Single(entry => entry.Menu == menu).Entries.Select(entry => entry.Key);

    private static ArenaTemplateDat Template(IEnumerable<(int Key, int Variants)> entries) =>
        ArenaTemplateDat.ParseText(string.Concat(entries.Select(entry =>
            $"#{entry.Key:D4}\r\n" + string.Concat(Enumerable.Range(0, entry.Variants)
                .Select(v => $"Entry {entry.Key} line {v} %n&\r\n")))));
}
