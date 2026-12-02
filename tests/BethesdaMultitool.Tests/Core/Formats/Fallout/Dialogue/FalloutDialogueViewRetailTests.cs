using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the Dialogue tab's view of the four Fallout builds of Sample/Builds
///     (F12-DIALOGUE-GUI section 2), pinned as integers: scripts with a reached conversation (listed, unlisted), picker
///     steps, Choice steps, option topics (one per reached option), rows and speaker rows; then KILLIAN's Killian01
///     (rows 1a to 1d, nine buttons each, shared), ACNAGOR's speaker "Villager" told apart from ACJORDAN's by its
///     comment, NCJIMMYJ's Node984 (41 candidates) and BARRACUS (not in SCRIPTS.LST: no text). The CD values were
///     measured with the design's Python model, which reproduces every committed C# pin of the reader on the CDs. The
///     STEAM VALUES ARE THE MODEL'S PREDICTION, never run through the C# view before this package: a mismatch on their
///     first run is a pin to re-measure (and say so), never a test to loosen.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutDialogueViewRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout1Steam = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string Fallout2Steam = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";

    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static readonly string[] KillianLabels = ["1a", "1b", "1c", "1d"];

    private static readonly string[] KillianOptions =
    [
        "Who are you?", "How about telling me a bit about this town?", "Do you own this store?",
        "I want to buy something.", "What's there to do around here?",
        "What do you know about this Gizmo character?", "What do I have to do to help you get rid of Gizmo?",
        "I'd better go.", "Nu-uhh?"
    ];

    [Theory]
    [InlineData("fallout1-cd", 283, 273, 10, 5_518, 1_232, 8_617, 9_573)]
    [InlineData("fallout1-steam", 283, 273, 10, 5_519, 1_232, 8_618, 9_577)]
    [InlineData("fallout2-cd", 468, 381, 87, 9_445, 2_711, 24_271, 18_812)]
    [InlineData("fallout2-steam", 468, 381, 87, 9_434, 2_724, 24_274, 18_888)]
    public void TheViewHoldsTheModelsCounts(
        string build, int scripts, int listed, int unlisted, int steps, int choiceSteps, int options, int rows)
    {
        // Near misses the counts fail on: option topics keyed by target (985 and 7,818 fewer on the CDs), a speaker per
        // label (126 and 218 listed scripts share one), the unreached procedures made steps (637 and 584 more).
        var view = Read(build);
        var counts = view.Counts;

        Assert.Equal((scripts, listed, unlisted, 0), (counts.Scripts, counts.Listed, counts.Unlisted, counts.Unread));
        Assert.Equal((steps, choiceSteps, options, rows), (counts.Steps, counts.ChoiceSteps, counts.OptionTopics,
            counts.Rows));
        Assert.Equal(scripts, view.Tree.QuestTrees.Count);
        Assert.Equal(steps, view.Tree.QuestTrees.Values.Sum(quest => quest.Topics.Count));
        Assert.Equal(listed, DialogueMetadataBuilder.BuildTopicsBySpeaker(view.Tree, []).Count);
    }

    [Theory]
    [InlineData("fallout1-cd")]
    [InlineData("fallout1-steam")]
    public void KilliansKillian01OffersNineSharedChoicesUnderEachOfItsFourRows(string build)
    {
        // Drawing 1 (FalloutDialogueRetailTests pins its text): four alternatives, each offering the same nine option
        // topics, the same objects under every row. Near miss: one topic per row and option (36 objects).
        var view = Read(build);
        var killian = Script(view, "KILLIAN");
        var step = Step(view, killian, "Killian01");

        Assert.Equal(KillianLabels, step.InfoChain.Select(row => row.Info.Fallout!.Row.Label));
        Assert.Equal("Welcome to Junktown, stranger. What can I help you with?", step.TopicName);
        Assert.Equal("Killian Darkwater", killian.Label);
        Assert.Equal("Killian Darkwater", view.Tree.QuestTrees[killian.QuestFormId].QuestName);
        Assert.Equal(killian.Conversation.Name, view.SpeakerDetail(killian.SpeakerFormId!.Value));
        foreach (var row in step.InfoChain)
        {
            var buttons = DialogueViewerHelper.CollectLinkedTopics([row], step.TopicFormId);
            Assert.Equal(KillianOptions, buttons.Values.Select(choice => choice.Topic.TopicName));
            Assert.All(buttons.Values.Zip(step.InfoChain[0].ChoiceTopics),
                pair => Assert.Same(pair.Second, pair.First.Topic));
        }

        Assert.Equal(9, step.InfoChain.SelectMany(row => row.ChoiceTopics).Distinct().Count());
    }

    [Theory]
    [InlineData("fallout2-cd")]
    [InlineData("fallout2-steam")]
    public void Fallout2sSpeakersCandidatesAndUnlistedScriptsReadAsMeasured(string build)
    {
        // ACNAGOR and ACJORDAN are both labeled "Villager" (labels_fo2: ten scripts share it): two speakers, each with
        // its script identifier. NCJIMMYJ's Node984 is a run-time call with 41 candidates, each marked "candidate".
        // BARRACUS is not in SCRIPTS.LST: its Barracus03 says list 397, message 117 and never a text.
        var view = Read(build);
        var nagor = Script(view, "ACNAGOR");
        var jordan = Script(view, "ACJORDAN");
        var node984 = Step(view, Script(view, "NCJIMMYJ"), "Node984");
        var barracus = Script(view, "BARRACUS");
        var barracus03 = Step(view, barracus, "Barracus03");

        Assert.Equal(("Villager", "Villager"), (nagor.Label, jordan.Label));
        Assert.NotEqual(nagor.SpeakerFormId, jordan.SpeakerFormId);
        Assert.Equal("Villager", view.Tree.QuestTrees[nagor.QuestFormId].QuestName);
        Assert.Equal("Villager", view.Tree.QuestTrees[jordan.QuestFormId].QuestName);
        Assert.Equal(nagor.Conversation.Name, view.SpeakerDetail(nagor.SpeakerFormId!.Value));
        Assert.Equal(jordan.Conversation.Name, view.SpeakerDetail(jordan.SpeakerFormId!.Value));
        Assert.NotEqual(view.SpeakerDetail(nagor.SpeakerFormId.Value), view.SpeakerDetail(jordan.SpeakerFormId!.Value));
        Assert.NotEmpty(nagor.Conversation.Comment);

        var runTime = Assert.Single(node984.InfoChain);
        var candidates = DialogueViewerHelper.CollectLinkedTopics([runTime], node984.TopicFormId);
        Assert.Equal(FalloutStepRowKind.RunTimeCall, runTime.Info.Fallout!.Row.Kind);
        Assert.Equal(41, candidates.Count);
        Assert.All(candidates.Values, choice =>
            Assert.Equal("candidate", FalloutDialoguePane.ChoiceWords(choice.Topic, runTime, Strings)));

        Assert.False(barracus.Conversation.Listed);
        Assert.Null(barracus.SpeakerFormId);
        Assert.Equal(FalloutDialoguePane.UnlistedName(barracus.Conversation.Stem, Strings), barracus.DisplayName);
        Assert.EndsWith(" (not in SCRIPTS.LST)", barracus.DisplayName, StringComparison.Ordinal);
        var line = barracus03.InfoChain[0].Info;
        Assert.Empty(line.Responses);
        Assert.Equal("list 397, message 117", FalloutDialoguePane.Note(line.Fallout!.Row, Strings));
    }

    private static FalloutDialogueScript Script(FalloutDialogueView view, string stem)
    {
        return view.Scripts.Single(script =>
            string.Equals(script.Conversation.Stem, stem, StringComparison.OrdinalIgnoreCase));
    }

    private static TopicDialogueNode Step(FalloutDialogueView view, FalloutDialogueScript script, string procedure)
    {
        return view.Tree.QuestTrees[script.QuestFormId].Topics.Concat(view.ExtraTopics).Single(topic =>
            topic.Topic!.QuestFormId == script.QuestFormId
            && topic.Topic.Fallout!.Kind is FalloutTopicKind.Start or FalloutTopicKind.Node or FalloutTopicKind.Choice
            && topic.Topic.EditorId == procedure);
    }

    private static FalloutDialogueView Read(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(build switch
        {
            "fallout1-cd" => Fallout1Cd,
            "fallout1-steam" => Fallout1Steam,
            "fallout2-cd" => Fallout2Cd,
            _ => Fallout2Steam
        });
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        return FalloutDialogueView.Read(game, root, Strings, TestContext.Current.CancellationToken);
    }
}
