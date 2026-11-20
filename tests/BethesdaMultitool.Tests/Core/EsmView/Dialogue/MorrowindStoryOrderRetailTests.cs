using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-MW, retail (RUN_BUCKET_B=1): story order on the installed Morrowind.esm loaded ALONE, as the Dialogue tab
///     shows it with no load-order entries (Tes3DialogueContext.For on the one plugin: its chain order; the journals'
///     entries from that tree). Every stored order, speaker and story order here was printed by
///     STORY-MW/tools/mw_story_print.py (STORY-MW/measure/mw_story_print.txt), a reader that mirrors the app's order
///     (MW-MERGE-ORDER's Place for the first file), its speaker (the ONAM's actor) and the staged C#: they are
///     PREDICTIONS until this runs. Responses are named by their stored INAM ids.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindStoryOrderRetailTests
{
    private static readonly string[] LizardStored =
    [
        "218813236126614022", "788124170173441370", "2811822118191877957", "228318266398231471",
        "263100942239126784", "209623153927153350", "5780240082796110303", "2050727572292896028",
        "32703240341435732611"
    ];

    private static readonly string[] LizardSpeakers =
    [
        "ethys savil", "ethys savil", "ethys savil", "favel gobor", "favel gobor", "favel gobor", "urven davor",
        "urven davor", "urven davor"
    ];

    private static readonly string[] LizardStory =
    [
        "2811822118191877957", "788124170173441370", "218813236126614022", "209623153927153350",
        "263100942239126784", "228318266398231471", "32703240341435732611", "2050727572292896028",
        "5780240082796110303"
    ];

    private static readonly string[] ConspiracyStored =
    [
        "1743727191259888357", "16994673217549149", "98569073422121880", "10059168633212818068",
        "13425230692736826703"
    ];

    private static readonly string[] ConspiracyStory =
    [
        "13425230692736826703", "10059168633212818068", "98569073422121880", "16994673217549149",
        "1743727191259888357"
    ];

    private static readonly string[] ConspiracyEqualKeysStored =
    [
        "98569073422121880", "10059168633212818068", "13425230692736826703", "16994673217549149",
        "1743727191259888357"
    ];

    private static readonly string[] BrallionStored =
    [
        "29307103081346932738", "1400120501506913994", "17651282161706430281", "32082121512384521039",
        "1371514759193542281"
    ];

    private static readonly string[] BrallionStory =
    [
        "1400120501506913994", "29307103081346932738", "17651282161706430281", "32082121512384521039",
        "1371514759193542281"
    ];

    private static readonly string[] HuleeyaStored = ["877293542484232453", "337551703025419840"];

    /// <summary>
    ///     "filthy lizard": three speakers (Ethys Savil, Favel Gobor, Urven Davor), each stored "agreed" (journal 15),
    ///     "told off" (1), "insult" (no key on the journal); each reads insult, told off, agreed in its own places.
    ///     Near miss: the stored order.
    /// </summary>
    [Fact]
    public async Task Filthy_lizard_reads_insult_told_off_agreed()
    {
        var (stored, story) = await ArrangeAsync("filthy lizard");

        Assert.Equal(LizardStored, Ids(stored.Nodes));
        Assert.Equal(LizardSpeakers, stored.Nodes.Select(node => node.Info.Tes3?.Speaker ?? ""),
            StringComparer.OrdinalIgnoreCase);
        Assert.Equal(LizardStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     "conspiracy against the Emperor": General Darius's lines at 100, 50, 10, 10, 10; the three tens keep the
    ///     reversed order. Near miss: equal keys in stored order (98569..., 10059..., 13425... first).
    /// </summary>
    [Fact]
    public async Task Conspiracy_keeps_equal_keys_reversed()
    {
        var (stored, story) = await ArrangeAsync("conspiracy against the Emperor");

        Assert.Equal(ConspiracyStored, Ids(stored.Nodes));
        Assert.Equal(ConspiracyStory, Ids(story.Nodes));
        Assert.NotEqual(ConspiracyEqualKeysStored, Ids(story.Nodes));
    }

    /// <summary>
    ///     "Brallion": Gentleman Jim Stacey's two lines (no journal test) swap, the three keyed lines of three other
    ///     speakers keep their places. Near miss: Stacey's lines as stored.
    /// </summary>
    [Fact]
    public async Task Brallion_reverses_staceys_keyless_slice()
    {
        var (stored, story) = await ArrangeAsync("Brallion");

        Assert.Equal(BrallionStored, Ids(stored.Nodes));
        Assert.Equal(BrallionStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     "persecution of the Nerevarine" (Huleeya, then Mehra Milo: two speakers, one line each) keeps its order, so
    ///     the look's "Huleeya row 1 of 2" stays. Near miss: the rows swapped by key (20 against 1).
    /// </summary>
    [Fact]
    public async Task Persecution_keeps_huleeya_first()
    {
        var (stored, story) = await ArrangeAsync("persecution of the Nerevarine");

        Assert.Equal(HuleeyaStored, Ids(stored.Nodes));
        Assert.Equal(HuleeyaStored, Ids(story.Nodes));
    }

    /// <summary>
    ///     Every topic of two or more responses that is not a journal, unfiltered: the units, the keyed ones and the
    ///     ones the rule changes, exact both ways against the prediction (1,373; 822; 727; the design's M.5 counts),
    ///     with the report.
    /// </summary>
    [Fact]
    public async Task The_census_matches_the_prediction()
    {
        var (tes3, scales, game) = await LoadAsync();
        var units = 0;
        var keyed = 0;
        var changed = 0;
        foreach (var topic in tes3.Dialogue.Tree.OrphanTopics)
        {
            if (topic.Topic?.Tes3DialogType == Tes3DialogType.Journal)
            {
                continue;
            }

            var stored = Stored(topic);
            if (stored.Count < 2)
            {
                continue;
            }

            units++;
            var story = DialogueStoryChain.Arrange(stored, scales, game, orderIsRead: true);
            keyed += story.Arranged ? 1 : 0;
            changed += story.StoredPositions.Select((position, row) => position != row).Any(moved => moved) ? 1 : 0;
        }

        var report = string.Format(CultureInfo.InvariantCulture,
            "units {0} (predicted 1373), keyed {1} (predicted 822), changed {2} (predicted 727)", units, keyed,
            changed);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(units == 1373 && keyed == 822 && changed == 727, report);
    }

    private static async Task<(DialogueStoredChain Stored, DialogueStoryChain Story)> ArrangeAsync(string name)
    {
        var (tes3, scales, game) = await LoadAsync();
        var topic = tes3.Dialogue.FindTopic(name);
        Assert.NotNull(topic);
        var stored = Stored(topic);
        return (stored, DialogueStoryChain.Arrange(stored, scales, game, orderIsRead: true));
    }

    private static DialogueStoredChain Stored(TopicDialogueNode topic, Tes3DialogueView? tes3 = null) =>
        new(DialogueViewerHelper.FilterInfoChain(topic, null, null, BethesdaGame.Morrowind,
            strictQuestFilter: false), topic, DialogueStoredChain.WholeChainOf(topic, tes3));

    /// <summary>
    ///     A Choice step (second fix list A1): "antecedents of dwemer law", Choice 1, holds the topic's rows 2, 3, 4
    ///     and 9 of 17 (STORY-MW/measure/mw_choice_print.txt); in story order Baladas Demnevanni's three (reversed, no
    ///     other key: rows 4, 3, 2 of the topic) then Ethes Evos's, whose Details line reads "The game tests this
    ///     response 9th of 17.". Near miss: "4th of 4", its place among the step's rows.
    /// </summary>
    [Fact]
    public async Task A_choice_step_names_the_place_in_its_topic()
    {
        var (tes3, scales, game) = await LoadAsync();
        // Steps are keyed by (topic, number, answer text). Different answer labels can reach this same chain.
        var steps = tes3.Dialogue.ChoiceSteps.Where(candidate =>
            string.Equals(candidate.TopicName, "antecedents of dwemer law", StringComparison.OrdinalIgnoreCase) &&
            candidate.InfoChain.Count == 4 &&
            candidate.InfoChain.TrueForAll(node => node.Info.Tes3!.Conditions.Any(condition => condition.IsChoice(1))))
            .ToList();
        Assert.NotEmpty(steps);
        foreach (var step in steps)
        {
            var story = DialogueStoryChain.Arrange(Stored(step, tes3.Dialogue), scales, game, orderIsRead: true);

            var plan = ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(),
                ResponseOrderSource.PluginChain, id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"),
                _ => ResponseWhen.None, null, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")), game: game,
                story: story);

            Assert.Equal(ChoiceStory, Ids(story.Nodes));
            Assert.Equal(17, story.Source.WholeCount);
            Assert.Equal("The game tests this response 4th of 17.", plan.Rows[0].TestOrderText);
            Assert.Equal("The game tests this response 9th of 17.", plan.Rows[3].TestOrderText);
            Assert.NotEqual("The game tests this response 4th of 4.", plan.Rows[3].TestOrderText);
        }
    }

    private static readonly string[] ChoiceStory =
        ["2215819110167722493", "52686368290604787", "10228523674922289", "4344181461456621458"];

    private static async Task<(Tes3DialogueContext Tes3, QuestStageScales Scales, BethesdaGame Game)> LoadAsync()
    {
        var path = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var tes3 = Tes3DialogueContext.For(result.Records);

        // The game comes from the parse (MW-GAME-IDENTITY-P1 names a TES3 load Morrowind; before it, Unknown).
        Assert.Equal(BethesdaGame.Morrowind, result.Records.Game);
        return (tes3, QuestStageScales.Read(result.Records, tes3.Dialogue.Tree), result.Records.Game);
    }

    private static string[] Ids(IEnumerable<InfoDialogueNode> nodes) =>
        [.. nodes.Select(node => node.Info.Tes3?.Id ?? "")];
}
