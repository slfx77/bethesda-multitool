using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

public sealed class ArenaDialogueViewTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    [Fact]
    public void SixTablesProduce180ListedTopicsAnd780DistinctStoredRows()
    {
        var tables = Enum.GetValues<ArenaHaggleKind>().Reverse().Select(kind => Table(kind)).ToArray();
        var view = ArenaDialogueView.Build(tables, English, TestContext.Current.CancellationToken);
        var picker = DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Arena);
        Assert.Equal("Table", ClassicDialogueTopic.BrowseWord(BethesdaGame.Arena, English));
        Assert.Equal(["Equipment store", "Mages Guild", "Tavern", "Selling to a merchant", "Artifact informant",
            "Artifact informant on return"], picker.Groups.Select(group => group.QuestName));
        Assert.Equal([5, 5, 5, 5, 80, 80], picker.Groups.Select(group => group.Topics.Count));
        Assert.Equal(["Opening offer", "Deal", "Refusal", "Walk away", "Counter-offer"],
            picker.Groups[0].Topics.Select(entry => entry.Topic.TopicName));
        Assert.Equal(ClassicDialogueIds.Base + 1, picker.Groups[0].QuestFormId);
        var allIds = new HashSet<uint>();
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);
        view.AddTo(index);
        foreach (var group in picker.Groups)
        {
            Assert.True(allIds.Add(group.QuestFormId));
            Assert.Equal(group.QuestName, view.Names.GetDisplayName(group.QuestFormId));
            var expectedIndex = 0;
            foreach (var entry in DialogueQuestTopicIndex.InPickerOrder(group.Topics, entry => entry.Topic))
            {
                var topic = entry.Topic;
                Assert.True(allIds.Add(topic.TopicFormId));
                Assert.Same(topic, index[topic.TopicFormId]);
                Assert.Equal(group.Topics.Count == 5 ? 15 : 3, entry.Lines.Count);
                Assert.False(DialogueStepRules.PlayerSpeaks(topic, BethesdaGame.Arena));
                foreach (var row in entry.Lines)
                {
                    var expected = expectedIndex.ToString(CultureInfo.InvariantCulture);
                    Assert.Equal(expected, row.Info.Classic!.Label);
                    Assert.Equal(expected, Assert.Single(row.Info.Responses).Text);
                    Assert.Equal(topic.TopicFormId, row.Info.TopicFormId);
                    Assert.Equal(group.QuestFormId, row.Info.QuestFormId);
                    Assert.True(allIds.Add(row.Info.FormId));
                    Assert.Same(topic, index[row.Info.FormId]);
                    Assert.Null(row.Info.SpeakerFormId);
                    Assert.Empty(row.ChoiceTopics);
                    expectedIndex++;
                }
            }
        }

        Assert.Equal(966, allIds.Count);
        Assert.All(allIds, id => Assert.InRange(id, ClassicDialogueIds.Base + 1, ClassicDialogueIds.Last));
        Assert.Empty(view.Tree.OrphanTopics);
        Assert.Empty(DialogueMetadataBuilder.BuildTopicsBySpeaker(view.Tree, []));
    }

    [Fact]
    public void ShopRowKeepsFormatterTokensAndTheExactStoredWhitespaceInDetails()
    {
        const string stored = "  %n\r\n%i %mm %c %q %i\t ";
        var table = Table(ArenaHaggleKind.Equip, i => i == 23 ? stored : "?");
        var view = ArenaDialogueView.Build([table], English, TestContext.Current.CancellationToken);
        var topic = Assert.Single(view.Tree.QuestTrees.Values).Topics[1];
        Assert.Equal("Deal", topic.TopicName);
        var row = topic.InfoChain[8].Info;
        var display = Assert.Single(row.Responses);
        Assert.Equal("  %n  %i %mm %c %q %i\t ", display.Text);
        var details = row.Classic!.Details();
        Assert.Contains(details, detail => detail is { Label: "Stored text", Value: stored });
        Assert.Contains(details, detail => detail is { Label: "Source", Value: "EQUIP.DAT" });
        Assert.Contains(details, detail => detail is { Label: "Stored string index", Value: "23" });
        Assert.Contains(details, detail => detail is { Label: "Situation index", Value: "1" });
        Assert.Contains(details, detail => detail is { Label: "Merchant band", Value: "2" });
        Assert.Contains(details, detail => detail is { Label: "Variant", Value: "2" });
        Assert.Equal(["Name code", "Item code", "Price code", "Class code", "Shop code"],
            details.Where(detail => detail.Value?.StartsWith('%') == true).Select(detail => detail.Label));
        Assert.Equal(["%n", "%i", "%mm", "%c", "%q"],
            details.Where(detail => detail.Value?.StartsWith('%') == true).Select(detail => detail.Value));
        Assert.Null(row.Classic.Note(English));
        Assert.Equal("?", Assert.Single(topic.InfoChain[4].Info.Responses).Text);
        Assert.Null(topic.InfoChain[4].Info.Classic!.Note(English));
    }

    [Fact]
    public void InformantDealNotesFollowTheEngineSlotEvenWhenTheStoredWordsChange()
    {
        var informant = Table(ArenaHaggleKind.Artifact2, i => i switch
        {
            108 => "!",
            109 => "A stored line",
            110 => "!",
            _ => "%cn2 %n %cn2"
        });
        var view = ArenaDialogueView.Build([informant], English, TestContext.Current.CancellationToken);
        var quest = Assert.Single(view.Tree.QuestTrees.Values);
        var deal = quest.Topics[36];
        Assert.Equal("Artifact 7 · Deal", deal.TopicName);
        var rows = deal.InfoChain.Select(row => row.Info).ToList();
        var plan = ResponseRowPlan.Build(rows, ResponseOrderSource.ScriptWalk, _ => "", _ => ResponseWhen.None,
            null, English, game: BethesdaGame.Arena);
        Assert.Equal("3 stored lines", plan.CountText);
        Assert.Equal(["108", "109", "110"], plan.Rows.Select(row => row.NumberText));
        Assert.Equal(["!", "A stored line", "!"], plan.Rows.Select(row => row.LineText));
        Assert.Null(plan.Rows[0].TextNote);
        Assert.Equal("Unused. Arena selects only variant 0 when an informant agrees to a deal.", plan.Rows[1].TextNote);
        Assert.Equal(plan.Rows[1].TextNote, plan.Rows[2].TextNote);
        var details = quest.Topics[35].InfoChain[0].Info.Classic!.Details();
        Assert.Contains(details, detail => detail is { Label: "Artifact index", Value: "7" });
        Assert.Equal(["%cn2: the nearest place of the same kind", "%n: the full name of the person spoken to"],
            details.Where(detail => detail.Label == "Template code").Select(d => d.Value));
        Assert.DoesNotContain(details, detail => detail.Label is "Merchant band" or "Name code");
    }

    [Fact]
    public void HistoryRestoresTheExactVariantWhenASiblingTableIsMissingAndLabelsChange()
    {
        var guild = Table(ArenaHaggleKind.MagesGuild, _ => "?");
        var full = ArenaDialogueView.Build([guild, Table(ArenaHaggleKind.Equip)], English,
            TestContext.Current.CancellationToken);
        var original = full.Tree.QuestTrees.Values.Single(group => group.QuestName == "Mages Guild");
        var topic = original.Topics[4];
        var rowId = topic.InfoChain[5].Info.FormId;
        var selected = DialogueStepRules.WithSelection(DialogueStepRules.Picker(topic, original.QuestFormId, null), rowId);
        var history = new RecordNavigationHistory<DialogueStep>();
        history.Push(selected, 1);
        var other = DialogueStepRules.Picker(original.Topics[1], original.QuestFormId, null);
        Assert.True(history.TryBack(other, 1, out var back));

        var pseudo = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"), pseudoLocalize: true);
        var partial = ArenaDialogueView.Build([guild], pseudo, TestContext.Current.CancellationToken);
        var updated = Assert.Single(partial.Tree.QuestTrees.Values);
        Assert.NotEqual(original.QuestName, updated.QuestName);
        Assert.NotEqual(topic.TopicName, updated.Topics[4].TopicName);
        Assert.Equal("MUGUILD.DAT", partial.Names.GetEditorId(updated.QuestFormId));
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(partial.Tree);
        partial.AddTo(index);
        var restored = DialogueStepRules.Resolve(Assert.IsType<DialogueStep>(back), index);
        Assert.Same(updated.Topics[4], restored.Topic);
        Assert.Same(updated.Topics[4].InfoChain[5], restored.Selected);
        Assert.Equal("?", Assert.Single(restored.Selected!.Info.Responses).Text);
        Assert.True(history.TryForward(back, 1, out var forward));
        Assert.Same(updated.Topics[1], DialogueStepRules.Resolve(Assert.IsType<DialogueStep>(forward), index).Topic);
    }

    [Fact]
    public void EmptySelectionAndCancellationAreHandledBeforeProjectingRows()
    {
        Assert.Empty(ArenaDialogueView.Build([], English, TestContext.Current.CancellationToken).Tree.QuestTrees);
        Assert.Throws<OperationCanceledException>(() => ArenaDialogueView.Build([], English, new CancellationToken(true)));
    }

    private static ArenaHaggleText Table(ArenaHaggleKind kind, Func<int, string>? text = null)
    {
        var count = kind is ArenaHaggleKind.Artifact1 or ArenaHaggleKind.Artifact2 ? 240 : 75;
        var values = Enumerable.Range(0, count).Select(i => text?.Invoke(i) ?? i.ToString(CultureInfo.InvariantCulture));
        return ArenaHaggleText.Parse(kind, Encoding.ASCII.GetBytes(string.Join("\0", values) + "\0"));
    }
}
