using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Documents;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

public sealed class DaggerfallDialogueViewTests
{
    [Theory]
    [InlineData("A0C00Y00", true)]
    [InlineData("t0C00L00", true)]
    [InlineData("10000L00", true)]
    [InlineData("s0C00Y00", false)]
    [InlineData("A0C00L00", false)]
    [InlineData("$CUREVAM", false)]
    [InlineData("GIVEQ", false)]
    public void NameSelectsTheLoadTimeOffer(string stem, bool expected)
    {
        Assert.Equal(expected, DaggerfallQuestConversation.OffersOnLoad(stem));
    }

    [Fact]
    public void RequiresReadableSameQuestProgramAndUnambiguousWrittenMessages()
    {
        var text = DaggerfallTextFixture.TextRsc((1000, "one"u8.ToArray()), (1001, "no"u8.ToArray()),
            (1001, "duplicate"u8.ToArray()), (1002, []), (1025, "unrelated prompt"u8.ToArray()));
        Assert.Null(DaggerfallQuestConversation.FromOffer(DaggerfallQuestFile.Create("A0C00Y00", text, null)));
        Assert.Null(DaggerfallQuestConversation.FromOffer(DaggerfallQuestFile.Create("A0C00Y00", text, [1])));
        Assert.Null(DaggerfallQuestConversation.FromOffer(DaggerfallQuestFile.Create("A0C00Y00", null, Program())));
        Assert.Null(DaggerfallQuestConversation.FromOffer(DaggerfallQuestFile.Create("S0C00Y00", text, Program())));

        var quest = DaggerfallQuestConversation.FromOffer(DaggerfallQuestFile.Create("A0C00Y00", text, Program()));
        var offer = Assert.Single(Assert.IsType<DaggerfallQuestConversation>(quest).Steps);
        Assert.Equal(1000, offer.MessageId);
        Assert.Equal("one", Assert.Single(offer.Variants));
        Assert.Empty(offer.NextMessages);

        var twoOffers = DaggerfallTextFixture.TextRsc((1000, "a"u8.ToArray()), (1000, "b"u8.ToArray()));
        Assert.Null(DaggerfallQuestConversation.FromOffer(
            DaggerfallQuestFile.Create("A0C00Y00", twoOffers, Program())));
    }

    [Fact]
    public void EachWrittenAlternativeHasItsOwnRowAndBackRestoresTheSelectedOffer()
    {
        var text = DaggerfallTextFixture.TextRsc((1010, "From the journal"u8.ToArray()),
            (1000, [.. "First"u8, 0xFF, .. "Second _giver_"u8]),
            (1001, [.. "No"u8, 0xFF]), (1002, [.. "Yes"u8, 0xFF, .. "Another yes"u8]));
        var file = DaggerfallQuestFile.Create("A0C00Y00", text, Program());
        var quest = Assert.IsType<DaggerfallQuestConversation>(DaggerfallQuestConversation.FromOffer(file));
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var recordId = DaggerfallRecordSource.QuestFormId(quest.Stem);
        var view = DaggerfallDialogueView.Build([quest], [DaggerfallRecordSource.BuildQuestRecord(file)], catalog,
            cancellationToken: TestContext.Current.CancellationToken);
        var picker = Assert.Single(DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Daggerfall).Groups);
        Assert.Equal("From the journal", picker.QuestName);
        Assert.Equal("From the journal", view.Names.GetBestNameWithRefChain(picker.QuestFormId));
        Assert.Equal("A0C00Y00", view.Names.ResolveEditorId(picker.QuestFormId));
        var offer = picker.Topics[0].Topic;
        var accept = picker.Topics[1].Topic;
        var decline = picker.Topics[2].Topic;
        Assert.Equal(["First", "Second _giver_"],
            offer.InfoChain.Select(n => Assert.Single(n.Info.Responses).Text));
        Assert.Equal(["Yes", "Another yes"],
            accept.InfoChain.Select(n => Assert.Single(n.Info.Responses).Text));
        Assert.Equal("No", Assert.Single(Assert.Single(decline.InfoChain).Info.Responses).Text);
        Assert.Equal("Quest offer", offer.TopicName);
        Assert.Equal("Accept", accept.TopicName);
        Assert.Equal("Decline", decline.TopicName);
        Assert.All(offer.InfoChain, row =>
        {
            Assert.Same(accept, row.ChoiceTopics[0]);
            Assert.Same(decline, row.ChoiceTopics[1]);
            Assert.Equal(2, row.ChoiceTopics.Count);
            Assert.Null(row.Info.SpeakerFormId);
        });
        Assert.Empty(DialogueMetadataBuilder.BuildTopicsBySpeaker(view.Tree, []));
        Assert.All(accept.InfoChain.Concat(decline.InfoChain), row => Assert.Empty(row.ChoiceTopics));
        var source = offer.InfoChain[1];
        var details = source.Info.Classic!.Details();
        Assert.Contains(details, d => d.LinkFormId == recordId && d.Value == quest.Stem);
        Assert.Contains(details, d => d.Value == "1000");
        Assert.Contains(details, d => d is { Label: "When", Value: "The quest loads" });

        // A reply's Details name its message only (look 130: the quest link stood under each reply too).
        var replies = source.ChoiceTopics.Select(t => Assert.Single(
            DialogueRecordDetailBuilder.BuildTopicDetailRows(t, source, _ => "")));
        Assert.Equal(["Message number 1002", "Message number 1001"], replies.Select(r => $"{r.Label} {r.Value}"));
        Assert.Equal("2 written alternatives", ClassicDialogueLine.CountLineOf([.. offer.InfoChain.Select(n => n.Info)],
            catalog));

        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);
        view.AddTo(index);
        var selected = DialogueStepRules.WithSelection(DialogueStepRules.Picker(offer, picker.QuestFormId, null),
            source.Info.FormId);
        var history = new RecordNavigationHistory<DialogueStep>();
        history.Push(selected, 1);
        var reply = DialogueStepRules.Reply(accept, DialogueViewerHelper.ResolvePromptText(source, accept), source.Info,
            picker.QuestFormId, null);
        var reached = DialogueStepRules.Resolve(reply, index);
        Assert.Same(accept, reached.Topic);
        Assert.Same(source.Info, reached.Source);
        Assert.Null(DialogueStepRules.Draw(reply, accept, reached.Source, accept.InfoChain, BethesdaGame.Daggerfall,
            reached.SourceTopic));
        Assert.True(history.TryBack(reply, 1, out var back));
        var restored = DialogueStepRules.Resolve(Assert.IsType<DialogueStep>(back), index);
        Assert.Same(offer, restored.Topic);
        Assert.Same(source, restored.Selected);
    }

    [Fact]
    public void RecordEntryMatchesTheQuestAndMessageAndRejectsAnAmbiguousReturn()
    {
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var source = new DaggerfallQuestConversation("B0B71Y03", "Quest", [
            new DaggerfallConversationStep(1000, DocumentText.Raw("Offer"), ["Offer"], [1002]),
            new DaggerfallConversationStep(1002, DocumentText.Raw("Accept"), ["Yes"], [])]);
        var record = new GenericEsmRecord
        {
            FormId = DaggerfallRecordSource.QuestFormId(source.Stem), EditorId = source.Stem,
            RecordType = DaggerfallRecordSource.QuestRecordType,
            Fields = new Dictionary<string, object?> { [DaggerfallDialogueView.EntryMessageField] = 1000 }
        };
        var view = DaggerfallDialogueView.Build([source], [record], strings);
        var topic = Assert.IsType<TopicDialogueNode>(DaggerfallDialogueView.RecordEntry(view.Tree, record));
        var step = DialogueStepRules.RecordLink(topic, topic.TopicFormId);
        Assert.Equal(DialogueStepEntry.RecordLink, step.Entry);
        Assert.Equal(record.FormId, Assert.IsType<DaggerfallDialogueTopic>(topic.Topic!.Classic).RecordId);
        Assert.Null(DaggerfallDialogueView.RecordEntry(view.Tree, record with { EditorId = "A0C00Y00" }));
        Assert.Null(DaggerfallDialogueView.RecordEntry(view.Tree, record with { RecordType = "DLOC" }));
        Assert.Null(DaggerfallDialogueView.RecordEntry(view.Tree, record with
        {
            Fields = new Dictionary<string, object?> { [DaggerfallDialogueView.EntryMessageField] = 1010 }
        }));
        var ambiguous = DaggerfallDialogueView.Build([source], [record, record with { EditorId = "OTHER" }], strings);
        Assert.Null(DaggerfallDialogueView.RecordEntry(ambiguous.Tree, record));
    }

    [Fact]
    public void MatchingTitlesKeepSeparateQuestsAndOnlyLinkToTheirOwnRecord()
    {
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var step = new DaggerfallConversationStep(1000, DocumentText.Raw("Offer"), ["The same opening"], []);
        var first = new DaggerfallQuestConversation("A0C00Y00", "A0C00Y00", [step]);
        var second = first with { Stem = "A0C00Y01", Title = "A0C00Y01" };
        var firstRecord = new GenericEsmRecord
        {
            RecordType = DaggerfallRecordSource.QuestRecordType, FormId = DaggerfallRecordSource.QuestFormId(first.Stem),
            EditorId = first.Stem, FullName = "The same opening"
        };
        var secondId = DaggerfallRecordSource.QuestFormId(second.Stem);
        var view = DaggerfallDialogueView.Build([first, second],
            [firstRecord, firstRecord with { FormId = secondId, FullName = "A different quest" },
                firstRecord with { RecordType = "DLOC", FormId = secondId, EditorId = second.Stem }],
            catalog, cancellationToken: TestContext.Current.CancellationToken);
        var groups = view.Tree.QuestTrees.Values.ToDictionary(q => view.Names.ResolveEditorId(q.QuestFormId));
        Assert.Equal(2, groups.Count);
        Assert.All(groups.Values, q => Assert.Equal("The same opening", q.QuestName));
        var firstTopic = Assert.IsType<DaggerfallDialogueTopic>(Assert.Single(groups[first.Stem].Topics).Topic!.Classic);
        var secondTopic = Assert.IsType<DaggerfallDialogueTopic>(Assert.Single(groups[second.Stem].Topics).Topic!.Classic);
        Assert.Equal(firstRecord.FormId, firstTopic.RecordId);
        Assert.Null(secondTopic.RecordId);
    }

    [Fact]
    public void NamedTopicAloneIsBrowsableWithoutAReplyOrRecordTarget()
    {
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"), pseudoLocalize: true);
        var step = new DaggerfallConversationStep(261, DocumentText.Raw("Authored topic"), [], []);
        var view = DaggerfallDialogueView.Build([new DaggerfallQuestConversation("N0000002", "Guild", [step])],
            [], catalog, cancellationToken: TestContext.Current.CancellationToken);
        var group = Assert.Single(DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Daggerfall).Groups);
        Assert.Equal("Guild", group.QuestName);
        var topic = Assert.Single(group.Topics);
        Assert.Equal("Authored topic", topic.Topic.TopicName);
        Assert.Empty(topic.Lines);
        Assert.Empty(topic.Topic.InfoChain);
        Assert.False(DialogueStepRules.PlayerSpeaks(topic.Topic, BethesdaGame.Daggerfall));
        Assert.All(topic.Topic.Topic!.Classic!.StepDetails(), d => Assert.Null(d.LinkFormId));
    }

    /// <summary>
    ///     Look 130: a 1995 question's Details read "When | State 3 is on", not "When | When state 3 is on". Fails on a
    ///     value that repeats its label.
    /// </summary>
    [Fact]
    public void ADemoQuestionsWhenRowNamesItsStateOnce()
    {
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var question = new DaggerfallConversationStep(2004, DocumentText.Resource("Dialogue_Daggerfall_DemoQuestion"),
            ["Please answer the question?"], [], DocumentText.Resource("Dialogue_Daggerfall_DemoWhenState", 3));
        var view = DaggerfallDialogueView.Build([new DaggerfallQuestConversation("STARTUP", "STARTUP", [question])],
            [], catalog, cancellationToken: TestContext.Current.CancellationToken);
        var topic = Assert.Single(Assert.Single(view.Tree.QuestTrees.Values).Topics);

        var when = Assert.Single(topic.Topic!.Classic!.StepDetails(), d => d.Label == "When");
        Assert.Equal("State 3 is on", when.Value);
    }

    /// <summary>
    ///     Look 130 (nov95): a named topic with no written line ends with the November demo's own sentence when the
    ///     view is built with its key; built without it (October 1995, whose handler is not read) it keeps the shared
    ///     "in the file" sentence. A step with a written line never takes the key. Fails on a rule keyed on the
    ///     missing line alone (October) or on every step.
    /// </summary>
    [Fact]
    public void ANovemberDemoTopicSaysItsProgramPresentsNoReply()
    {
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        DaggerfallConversationStep[] steps =
        [
            new(202, DocumentText.Raw("Requirements"), [], []),
            new(2004, DocumentText.Raw("Question"), ["Please answer the question?"], [])
        ];
        var quest = new DaggerfallQuestConversation("N0000002", "N0000002", steps);
        var november = Assert.Single(DaggerfallDialogueView.Build([quest], [], catalog,
            "Dialogue_Daggerfall_DemoNoReply", TestContext.Current.CancellationToken).Tree.QuestTrees.Values).Topics;
        var october = Assert.Single(DaggerfallDialogueView.Build([quest], [], catalog,
            cancellationToken: TestContext.Current.CancellationToken).Tree.QuestTrees.Values).Topics;

        Assert.Equal("The demo's program presents no reply for this topic.",
            DialogueEmptyStepLine.Text(november[0], ResponseOrderSource.ScriptWalk, catalog));
        Assert.Equal("This topic has no responses in the file.",
            DialogueEmptyStepLine.Text(october[0], ResponseOrderSource.ScriptWalk, catalog));
        Assert.Null(november[1].Topic!.Classic!.EmptyStepKey);
    }

    [Fact]
    public void BadOrMissingPairsLeaveAReadableSiblingAndHonorCancellation()
    {
        using var folder = new CliExeRunner.TempDirectory();
        var text = DaggerfallTextFixture.TextRsc((1000, "Offer"u8.ToArray()));
        var stems = new[] { "A0000Y00", "A0000Y01", "A0000Y02", "A0000Y03" };
        foreach (var stem in stems)
        {
            File.WriteAllBytes(Path.Combine(folder.Path, stem + ".QBN"), Program());
        }

        File.WriteAllBytes(Path.Combine(folder.Path, stems[0] + ".QRC"), [0, 0]);
        File.WriteAllBytes(Path.Combine(folder.Path, stems[1] + ".QRC"),
            new byte[DaggerfallQuestPreviewLimits.HalfBytes + 1]);
        File.WriteAllBytes(Path.Combine(folder.Path, stems[3] + ".QRC"), text);
        var quests = DaggerfallQuestConversation.ReadOffers(folder.Path, stems, DaggerfallQbnBuild.Release107,
            TestContext.Current.CancellationToken);
        Assert.Equal(stems[3], Assert.Single(quests).Stem);
        Assert.Throws<OperationCanceledException>(() => DaggerfallQuestConversation.ReadOffers(folder.Path, stems,
            DaggerfallQbnBuild.Release107, new CancellationToken(true)));
    }

    private static byte[] Program() =>
        DaggerfallQbnFixture.Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>());
}
