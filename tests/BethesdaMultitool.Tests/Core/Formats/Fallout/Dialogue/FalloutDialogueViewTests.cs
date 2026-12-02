using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The Dialogue tab's view of a Fallout install (F12-DIALOGUE-GUI sections 3 and 9) over the fixture install of
///     <see cref="FalloutDialogueViewFixtures" />: one quest node per script with a reached conversation, its picker
///     steps in their script's order, one option topic per option call, the target's row list shared, deterministic
///     view ids, the speaker on every row of a listed script, and one speaker per listed script. The three traps the
///     design pinned each have a near miss that fails: options keyed by their target, a self link excluded, the speaker
///     only on the speaker's own lines.
/// </summary>
public sealed class FalloutDialogueViewTests
{
    private static readonly string[] PickerTitles = ["Who are you?", "Hello."];

    private static readonly string[] OptionTexts = ["Goodbye.", "Sixth.", "Again."];

    private static readonly FalloutTopicKind[] StartThenNode = [FalloutTopicKind.Start, FalloutTopicKind.Node];

    [Fact]
    public void ScriptsWithoutNamedCarriersUseTheirListedNames()
    {
        // TEST and TWIN have list comments but no named carriers. Their list names keep the source casing. STRAY is
        // "(not in SCRIPTS.LST)" with list and number only; QUIET reaches nothing and is absent. Near miss: STRAY's
        // pair resolves (TWIN, the same bytes listed, says "Hello."), so a reader giving it a text would pass the pair.
        var view = F.View();
        var test = F.Script(view, "TEST");
        var stray = F.Script(view, "STRAY");
        var twin = F.Script(view, "TWIN");

        Assert.Equal(3, view.Tree.QuestTrees.Count);
        Assert.DoesNotContain(view.Scripts, script => script.Conversation.Stem == "QUIET");
        Assert.Equal("Test", view.Names.GetDisplayName(test.QuestFormId));
        Assert.Equal("Test", view.Names.GetEditorId(test.QuestFormId));
        Assert.Equal("Twin", view.Names.GetDisplayName(twin.QuestFormId));
        Assert.Equal("STRAY (not in SCRIPTS.LST)", view.Names.GetDisplayName(stray.QuestFormId));
        Assert.Equal("STRAY", view.Names.GetEditorId(stray.QuestFormId));

        var strayRow = Assert.Single(Assert.Single(F.PickerSteps(view, "STRAY")).InfoChain).Info;
        Assert.Empty(strayRow.Responses);
        Assert.Equal("list 1, message 102", strayRow.Fallout!.Row.Message!.Words);
        Assert.Null(strayRow.SpeakerFormId);
        var twinRow = Assert.Single(Assert.Single(F.PickerSteps(view, "TWIN")).InfoChain).Info;
        Assert.Equal("Hello.", Assert.Single(twinRow.Responses).Text);
        Assert.Equal(new FalloutDialogueCounts(3, 2, 1, 0, 4, 1, 4, 0, 6), view.Counts);
    }

    [Fact]
    public void PickerStepsAreStartThenProcedureOrderAndHoldNoChoice()
    {
        // TEST's picker lists its Start ("Who are you?") and then Zulu ("Hello."), never Alpha (a Choice step) or an
        // option. Near miss: the picker's order by name alone puts "Hello." first.
        var view = F.View();
        var steps = F.PickerSteps(view, "TEST");

        var ordered = DialogueQuestTopicIndex.InPickerOrder(steps, topic => topic).ToList();
        var byName = steps.OrderBy(topic => topic.TopicName, StringComparer.OrdinalIgnoreCase).ToList();

        Assert.Equal(PickerTitles, ordered.Select(topic => topic.TopicName));
        Assert.NotEqual(PickerTitles, byName.Select(topic => topic.TopicName));
        Assert.Equal(StartThenNode, ordered.Select(topic => topic.Topic!.Fallout!.Kind));
        Assert.All(view.Tree.QuestTrees.Values.SelectMany(quest => quest.Topics), topic =>
            Assert.True(topic.Topic!.Fallout!.Kind is FalloutTopicKind.Start or FalloutTopicKind.Node));
        Assert.Contains(view.ExtraTopics, topic => topic.Topic!.Fallout!.Kind == FalloutTopicKind.Choice);
        Assert.Equal("No reply follows.", F.Step(view, "TEST", "Alpha").TopicName);
    }

    [Fact]
    public void TwoOptionsOfOneRowWithOneTargetStayTwoButtons()
    {
        // The Start row offers "Goodbye." and "Again.", both to Zulu, and "Sixth." to Alpha: three buttons. Near miss:
        // choices keyed by their target merge the two Zulu options into one button.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var row = start.InfoChain[0];

        var buttons = DialogueViewerHelper.CollectLinkedTopics([row], start.TopicFormId);
        var byTarget = row.ChoiceTopics.GroupBy(topic => topic.Topic!.Fallout!.Option!.Target).Count();

        Assert.Equal(OptionTexts, buttons.Values.Select(choice => choice.Topic.TopicName));
        Assert.Equal(2, byTarget);
        Assert.NotSame(F.Option(view, "TEST", "Goodbye."), F.Option(view, "TEST", "Again."));
    }

    [Fact]
    public void AnOptionTopicHoldsItsTargetsOwnRowList()
    {
        // The option's rows ARE Zulu's row list (one object, so a selection restores in either), and building the
        // tab's indexes over the tree changes it in nothing. Near miss: a copy of Zulu's rows, which a later edit of
        // one would leave behind the other.
        var view = F.View();
        var zulu = F.Step(view, "TEST", "Zulu");
        var option = F.Option(view, "TEST", "Again.");
        var before = zulu.InfoChain.ToList();

        _ = DialogueMetadataBuilder.BuildTopicsBySpeaker(view.Tree, []);
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);
        view.AddTo(index);
        var questIndex = DialogueQuestTopicIndex.Build(view.Tree, BethesdaGame.Fallout2);
        _ = DialogueQuestTopicIndex.SelectQuest(view.Tree, F.Script(view, "TEST").QuestFormId, BethesdaGame.Fallout2);

        Assert.Same(zulu.InfoChain, option.InfoChain);
        Assert.NotSame(zulu.InfoChain, zulu.InfoChain.ToList());
        Assert.Equal(before.Count, zulu.InfoChain.Count);
        Assert.All(before.Zip(zulu.InfoChain), pair => Assert.Same(pair.First, pair.Second));
        Assert.Same(option, index[option.TopicFormId]);
        Assert.Same(F.Step(view, "TEST", "Alpha"),
            index[F.Step(view, "TEST", "Alpha").InfoChain[0].Info.FormId]);
        Assert.NotNull(questIndex.Find(F.Script(view, "TEST").QuestFormId));
    }

    [Fact]
    public void AnOptionOfferedAgainByItsTargetStaysAButton()
    {
        // Zulu offers "Floating." to Zulu: after taking it, its own row offers it again. Near miss: the self-link rule
        // of the plugin games (the shown topic's id excluded) leaves no button.
        var view = F.View();
        var option = F.Option(view, "TEST", "Floating.");

        var buttons = DialogueViewerHelper.CollectLinkedTopics(option.InfoChain, option.TopicFormId);
        var selfExcluded = option.InfoChain.SelectMany(row => row.ChoiceTopics)
            .Where(topic => topic.TopicFormId != option.TopicFormId).ToList();

        Assert.Same(option, Assert.Single(buttons.Values).Topic);
        Assert.Empty(selfExcluded);
    }

    [Fact]
    public void IdsAreUniqueViewIdsAndTheSameOnEveryBuild()
    {
        // Every quest, speaker, topic and row id is a view id above 0xFF000000, once; two builds give one sequence,
        // the one the fixture's order fixes (traced by the package's review: STRAY 01 to 03; TEST's quest 04, speaker
        // 05, steps 06 to 08 and rows 09 to 0C; TEST's options in (procedure, offset) order, Goodbye 0D, Sixth 0E,
        // Again 0F, Floating 10; TWIN 11 to 14). Near miss: options numbered in any other order (by target, by words,
        // by a hash) give Goodbye or Floating another id.
        var view = F.View();
        var first = Ids(view);
        var second = Ids(F.View());

        Assert.Equal(first.Count, first.Distinct().Count());
        Assert.All(first, id => Assert.InRange(id, FalloutDialogueIds.Base + 1, FalloutDialogueIds.Last));
        Assert.Equal(20, first.Count);
        Assert.Equal(first, second);
        Assert.Equal(0xFF00000Du, F.Option(view, "TEST", "Goodbye.").TopicFormId);
        Assert.Equal(0xFF000010u, F.Option(view, "TEST", "Floating.").TopicFormId);
    }

    [Fact]
    public void EveryRowOfAListedScriptCarriesItsSpeaker()
    {
        // The Start step's line and its float over the player, and Alpha's "No reply follows.", all carry TEST's
        // speaker, so the NPC filter keeps both rows of the Start step. Near miss: the speaker on the speaker's own
        // lines only drops the float under the filter.
        var view = F.View();
        var test = F.Script(view, "TEST");
        var start = F.Step(view, "TEST", "talk_p_proc");
        var speaker = test.SpeakerFormId!.Value;
        var nearMiss = start with
        {
            InfoChain = start.InfoChain.Select(row => row.Info.Fallout!.Row.Kind == FalloutStepRowKind.Line
                ? row
                : row with { Info = row.Info with { SpeakerFormId = null } }).ToList()
        };

        var filtered = DialogueViewerHelper.FilterInfoChain(start, null, speaker, BethesdaGame.Fallout2);
        var filteredNearMiss = DialogueViewerHelper.FilterInfoChain(nearMiss, null, speaker, BethesdaGame.Fallout2);

        Assert.Equal(2, filtered.Count);
        Assert.Equal(FalloutStepRowKind.Float, filtered[1].Info.Fallout!.Row.Kind);
        Assert.Single(filteredNearMiss);
        Assert.Equal(speaker, F.Step(view, "TEST", "Alpha").InfoChain[0].Info.SpeakerFormId);
        Assert.All(F.PickerSteps(view, "TEST").SelectMany(step => step.InfoChain),
            row => Assert.Equal(speaker, row.Info.SpeakerFormId));
        var speakers = DialogueMetadataBuilder.BuildTopicsBySpeaker(view.Tree, []);
        Assert.Equal(2, speakers.Count);
        Assert.Equal(2, speakers[speaker].Count);
    }

    [Fact]
    public void NamedCrittersTakePrecedenceAndSharedNamesKeepDistinctScriptIds()
    {
        // The source lists prototype carriers before map placements. A named scenery prototype and an unnamed
        // critter before the named placed critter must not become the speaker.
        var view = F.View(_ =>
        [
            new FalloutCarrier(FalloutCarrierKind.Prototype, "Door", 0x02000001, null, 1),
            new FalloutCarrier(FalloutCarrierKind.Prototype, " ", 0x01000007, null, 1),
            new FalloutCarrier(FalloutCarrierKind.Placed, "Villager", 0x01000001, "Village", 1),
            new FalloutCarrier(FalloutCarrierKind.Placed, "Other villager", 0x01000002, "Village", 1)
        ]);
        var test = F.Script(view, "TEST").SpeakerFormId!.Value;
        var twin = F.Script(view, "TWIN").SpeakerFormId!.Value;

        var speakers = DialogueMetadataBuilder.BuildTopicsBySpeaker(view.Tree, []);

        Assert.NotEqual(test, twin);
        Assert.Equal(2, speakers.Count);
        Assert.Equal("Villager", view.Names.GetDisplayName(test));
        Assert.Equal("Villager", view.Names.GetDisplayName(twin));
        Assert.Equal("Test", view.SpeakerDetail(test));
        Assert.Equal("Twin", view.SpeakerDetail(twin));
        Assert.Equal("Villager", view.Tree.QuestTrees[F.Script(view, "TEST").QuestFormId].QuestName);
        Assert.Equal("Villager", view.Names.GetDisplayName(F.Script(view, "TWIN").QuestFormId));
        Assert.Single(speakers.Keys.GroupBy(id => view.Names.GetDisplayName(id)));

        // Control: without a carrier the label is the script's name.
        var plain = F.View();
        var unnamed = F.Script(plain, "TEST").SpeakerFormId!.Value;
        Assert.Equal("Test", plain.Names.GetDisplayName(unnamed));
        Assert.Null(plain.SpeakerDetail(unnamed));

        var scenery = F.View(_ => [new FalloutCarrier(FalloutCarrierKind.Prototype, "Console", 0x02000002, null, 1)]);
        Assert.Equal("Console", F.Script(scenery, "TEST").DisplayName);
    }

    [Fact]
    public void AScriptWithNoReplyMessageOrOptionIsSkippedAndTheViewIsTheSame()
    {
        // MUTE (listed last) starts the dialogue and floats a line but holds no gsay_reply, gsay_message, gsay_option
        // or giq_option: read by the conversation reader it has its float and no conversation, so the view dropped it
        // unseen; now the reader never gets it, and the view is the view without it (ids, names, scripts, counts).
        // Near miss: QUIET, whose one reply sits in a procedure nothing reaches, is still read (0 skipped without
        // MUTE), so a rule by reach or by the reader's outcome, which would skip QUIET too, fails here.
        var plain = F.View();
        var muted = F.View(withMute: true);
        using var files = F.Files(withMute: true);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var source = install.ListScripts(TestContext.Current.CancellationToken).Single(s => s.Stem == "MUTE");
        Assert.True(install.TryReadScript(source, out var file, out var error, walkStacks: false), error);

        var conversation = FalloutConversationReader.Read(file, source.Stem,
            FalloutConversationContext.Of(install, null, F.Strings));

        Assert.True(conversation.Listed);
        Assert.Single(conversation.Floats);
        Assert.False(conversation.HasConversation);
        Assert.Equal(0, plain.Skipped);
        Assert.Equal(1, muted.Skipped);
        Assert.Equal(plain.Counts, muted.Counts);
        Assert.Equal(Ids(plain), Ids(muted));
        Assert.Equal(Ids(plain).Select(id => plain.Names.GetDisplayName(id)),
            Ids(muted).Select(id => muted.Names.GetDisplayName(id)));
        Assert.Equal(plain.Scripts.Select(script => script.Conversation.Stem),
            muted.Scripts.Select(script => script.Conversation.Stem));
    }

    [Theory]
    [InlineData((ushort)0x811E, 2, 0)]
    [InlineData((ushort)0x8120, 3, 0)]
    [InlineData((ushort)0x811F, 4, 0)]
    [InlineData((ushort)0x8121, 5, 0)]
    [InlineData((ushort)0x810A, 3, 1)]
    public void OnlyAReplyMessageOrOptionInstructionSendsAScriptToTheReader(ushort word, int values, int skipped)
    {
        // gsay_reply, gsay_message, gsay_option and giq_option, each alone in a procedure nothing reaches: the script
        // goes to the reader (and no conversation comes of it). Near miss: float_msg, which the reader makes a float
        // and never a step, is skipped. A rule missing one of the four values, or taking the float, fails its row;
        // the view's counts are the same either way.
        var script = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Return())
            .Procedure("Helper", body => Values(body.Begin(), values).Word(word).Return())
            .Build();
        using var files = new MemoryGameFileSystem("memory", (@"SCRIPTS\ONE.INT", script));
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var view = FalloutDialogueView.Build(install, FalloutConversationContext.Of(install, null, F.Strings), null,
            TestContext.Current.CancellationToken);

        Assert.Equal(skipped, view.Skipped);
        Assert.Equal(new FalloutDialogueCounts(0, 0, 0, 0, 0, 0, 0, 0, 0), view.Counts);
    }

    private static FalloutScriptBody Values(FalloutScriptBody body, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            body.Int(i);
        }

        return body;
    }

    private static List<uint> Ids(FalloutDialogueView view)
    {
        var ids = new List<uint>();
        foreach (var script in view.Scripts)
        {
            ids.Add(script.QuestFormId);
            if (script.SpeakerFormId is { } speaker)
            {
                ids.Add(speaker);
            }
        }

        foreach (var topic in view.Tree.QuestTrees.Values.SelectMany(quest => quest.Topics).Concat(view.ExtraTopics))
        {
            ids.Add(topic.TopicFormId);
        }

        var rows = view.Tree.QuestTrees.Values.SelectMany(quest => quest.Topics)
            .Concat(view.ExtraTopics.Where(topic => topic.Topic!.Fallout!.Kind == FalloutTopicKind.Choice))
            .SelectMany(topic => topic.InfoChain);
        ids.AddRange(rows.Select(row => row.Info.FormId));
        return ids;
    }
}
