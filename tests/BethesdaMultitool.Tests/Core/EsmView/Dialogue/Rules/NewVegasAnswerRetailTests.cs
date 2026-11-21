using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;
using RecordCollection = BethesdaMultitool.Core.Formats.Esm.Models.RecordCollection;
using TopicDialogueNode = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.TopicDialogueNode;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ANSWER, retail (RUN_BUCKET_B=1): the sentence of DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 section 5 on the installed
///     FalloutNV.esm, a step from the NPC picker at a new game. The list's rows are the topic's own responses whose
///     SpeakerFormId is the one picked, in the records' order (the speaker filter of the pane,
///     DialogueViewerHelper.FilterInfoChain; ours here, without the tree). SpeakerFormId is the stored speaker (ANAM
///     or a GetIsID condition) OR the parser's inference (DialogueTopicMerger.PropagateQuestSpeakers), as the pane.
///     <para>
///         Doc Mitchell (build 41, November 20, 2026): 23 rows. Seven are his own; 16 are VDialogueGoodspringsGeneric's
///         GREETING responses (0x15D8A6 and on), which store no speaker and which the parser gives to Doc because the
///         quest's only attributed response is his GOODBYE 0x105BCA. The game never says them for Doc (the quest's
///         GetInFaction 0x16311A fails: he is not in it); they stand in the list, so the sentence names row 22
///         (0x10558F), not 6. The walks below took the stored speaker only (their blind spot; the pin was wrong).
///     </para>
///     <para>
///         TWO INDEPENDENT WALKS AGREE (sorted again in NV-ANSWER's fix pass, November 20, 2026): Doc Mitchell's seven
///         own rows in that order, his responses 0x107222 or 0x10558F, row 1 in view and "143 responses not listed
///         here do not pass." (the design's case_split.py on the reviewer's walk, NV-CHOOSE-CORE's sim.py on each
///         branch, and the NV-ANSWER review's port of this C# with its two-valued check over concrete worlds); King
///         Groupie 0x113645's pool of
///         three (the designer's greeting_walks.txt, case_split.txt and the review's port); Boone's topic 0x0964DB
///         "response 1 or 2" (case_split.txt and the review's port).
///     </para>
///     <para>
///         ONE PORT'S PREDICTIONS (the NV-ANSWER review's port of the C#, review/out/greetings.txt): King Groupie
///         0x113646 "response 1, 2 or 3, picked at random" with row 1 in view (the C# decides GetIsVoiceType from VTCK,
///         which both earlier helpers left open: they gave "1 of 14"; picked at random since every leaf is a pool); and
///         Boone's GREETING "1 of 23 responses, or nothing" over 31 rows (not the design's "1 of 35"). A difference at
///         the first run is the helper's: the pin is then corrected to the C# number and this doc says so.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasAnswerRetailTests
{
    private const uint Greeting = 0x000000C8;
    private const uint DocMitchell = 0x00104C0C;
    private const uint KingGroupiePool = 0x00113645;
    private const uint KingGroupieOther = 0x00113646;
    private const uint Boone = 0x00092BD2;
    private const uint BooneStory = 0x000964DB;

    /// <summary>
    ///     Doc's 23 rows in the file's order: the design's seven (rows.txt) with VDialogueGoodspringsGeneric's 16 at
    ///     rows 2 and 6 to 20 (the speaker the parser infers; see the type).
    /// </summary>
    private static readonly uint[] DocRows =
    [
        0x107222, 0x15D8A6, 0x107221, 0x107220, 0x15E13D, 0x15D8A7, 0x15D8A8, 0x15D8A9, 0x15D8AA, 0x15D8AB, 0x15D8AC,
        0x15D8AD, 0x15D8AE, 0x162CA9, 0x162CAA, 0x15D8AF, 0x15F103, 0x15F104, 0x160092, 0x15F105, 0x107223, 0x10558F,
        0x1057E8
    ];

    /// <summary>
    ///     Drawing 1 and 5: Doc Mitchell's GREETING. The sentence, row 1 brought into view, the verdicts of his rows 1,
    ///     21, 22 and 23 and of an inferred row, and the walk's second line. Near misses: the walk alone ("response 1,
    ///     21 or 22"), the stored-speaker numbering ("response 1 or 6"), the walk index ("response 144 or 146"), one
    ///     line per hidden response.
    /// </summary>
    [Fact]
    public async Task Doc_mitchell_says_response_1_or_22()
    {
        var (records, rules) = await LoadAsync();
        var (start, rows, answer) = Plan(records, rules, Greeting, DocMitchell);
        var report = Report(answer);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        Assert.Equal(DocRows, rows.Select(row => row.InfoFormId));
        Assert.True(answer.Text == "At a new game, Doc Mitchell says response 1 or 22. Play decides which.", report);
        Assert.Equal(0, answer.BringIntoView);
        Assert.False(start.Split.LeavesOpen);
        Assert.Equal("143 responses not listed here do not pass.", answer.Lines[1].Text);
        Assert.StartsWith("May be said. Play decides: ", answer.RowVerdicts[0], StringComparison.Ordinal);
        Assert.StartsWith("Not said here, whether or not ", answer.RowVerdicts[20], StringComparison.Ordinal);
        Assert.Equal("Said unless response 1 is said first.", answer.RowVerdicts[21]);
        // Row 3 (0x107221, walk 1479) fails after the walk's stop: its verdict names the condition (fix list S4).
        Assert.StartsWith("Not said here. Does not hold: ", answer.RowVerdicts[2], StringComparison.Ordinal);
        Assert.DoesNotContain("a test of this response", answer.RowVerdicts[2], StringComparison.Ordinal);
        // Row 2 (0x15D8A6, an inferred speaker): its quest's faction condition fails for Doc.
        Assert.StartsWith("Not said here. Does not hold: ", answer.RowVerdicts[1], StringComparison.Ordinal);
        Assert.Equal("Not reached: the game stops at response 22 or earlier.", answer.RowVerdicts[22]);
    }

    /// <summary>
    ///     Drawing 2: the picker's two King Groupie rows. 0x113645 says one of its three at random (agreed); 0x113646
    ///     too, a pool whose third member's joining play decides (fix list M5; ONE PORT'S PREDICTION, see the type).
    ///     Near misses: "1 of 14" (the voice type left open), "Play decides which." (play blamed for the draw).
    /// </summary>
    [Fact]
    public async Task Both_king_groupies()
    {
        var (records, rules) = await LoadAsync();
        var (_, _, pool) = Plan(records, rules, Greeting, KingGroupiePool);
        var (_, _, other) = Plan(records, rules, Greeting, KingGroupieOther);
        TestContext.Current.TestOutputHelper?.WriteLine(Report(pool) + " || " + Report(other));

        Assert.Equal("At a new game, King Groupie says response 1, 2 or 3, picked at random.", pool.Text);
        Assert.Equal(ChoiceKind.RandomPool, pool.Kind);
        Assert.Equal("At a new game, King Groupie says response 1, 2 or 3, picked at random.", other.Text);
        Assert.True(other.PickedAtRandom);
        Assert.Equal(0, other.BringIntoView);
    }

    /// <summary>
    ///     Drawing 3: Boone's topic "His story didn't add up." from the picker (the premise) and his greeting
    ///     (counted, or nothing). The topic's sentence is agreed; the greeting's is ONE PORT'S PREDICTION over 31 rows
    ///     (see the type). Near misses: the greeting's clause on the menu topic; an "or" chain on the greeting.
    /// </summary>
    [Fact]
    public async Task Boones_topic_and_greeting()
    {
        var (records, rules) = await LoadAsync();
        var (_, _, story) = Plan(records, rules, BooneStory, Boone);
        var (_, rows, greeting) = Plan(records, rules, Greeting, Boone);
        TestContext.Current.TestOutputHelper?.WriteLine(Report(story) + " || " + Report(greeting));

        Assert.Equal("Asked this at a new game, Boone says response 1 or 2. Play decides which.", story.Text);
        Assert.Equal(31, rows.Count);
        Assert.Equal("At a new game, Boone says 1 of 23 responses, or nothing. Play decides which.", greeting.Text);
    }

    /// <summary>
    ///     THE CENSUS (fix list S16): the result kinds and sentence forms over every (speaker, GREETING) pair of the
    ///     master, a speaker being a stored speaker of a GREETING response that is an NPC_ or CREA. A MEASUREMENT: it
    ///     prints the counts so the first build says how often each form appears, and pins nothing but its own sum
    ///     (every pair counted once).
    /// </summary>
    [Fact]
    public async Task Census_of_every_speakers_greeting()
    {
        var (records, rules) = await LoadAsync();
        var actors = new HashSet<uint>(records.Npcs.Select(npc => npc.FormId));
        actors.UnionWith(records.Creatures.Select(creature => creature.FormId));
        var speakers = records.Dialogues
            .Where(info => info.TopicFormId == Greeting && info.SpeakerFormId is { } id && actors.Contains(id))
            .Select(info => info.SpeakerFormId!.Value)
            .Distinct()
            .ToList();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var clock = Stopwatch.StartNew();
        foreach (var speaker in speakers)
        {
            var form = FormOf(records, rules, speaker);
            counts[form] = counts.GetValueOrDefault(form) + 1;
        }

        var lines = counts.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}: {pair.Value}"));
        var head = string.Create(CultureInfo.InvariantCulture,
            $"{speakers.Count} (speaker, GREETING) pairs in {clock.ElapsedMilliseconds} ms; ");
        TestContext.Current.TestOutputHelper?.WriteLine(head + string.Join("; ", lines));

        Assert.Equal(speakers.Count, counts.Values.Sum());
    }

    /// <summary>One pair's sentence form: the kind, named or counted, ", or nothing", or no answer at all.</summary>
    private static string FormOf(RecordCollection records, DialogueRuleSet rules, uint speaker)
    {
        var node = new TopicDialogueNode { TopicFormId = Greeting };
        if (AnswerPlanner.Start(rules, node, DialogueStepEntry.Picker, speaker) is not { } start)
        {
            return "no answer";
        }

        var answer = AnswerPlanner.Build(start, RowsOf(records, Greeting, speaker), "S", _ => null, English());
        var shape = (answer.NamedRows.Count > 0 ? "named" : "counted") + (answer.PickedAtRandom ? " at random" : "");
        var nothing = start.Split.MayBeNothing ? ", or nothing" : "";
        var open = start.Split.LeavesOpen ? " (a leaf open)" : "";
        return string.Create(CultureInfo.InvariantCulture, $"{answer.Kind} {shape}{nothing}{open}");
    }

    private static async Task<(RecordCollection Records, DialogueRuleSet Rules)> LoadAsync()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var rules = DialogueRuleSet.For(result.Records, DialogueSourceKind.Plugins, true);
        Assert.NotNull(rules);
        return (result.Records, rules);
    }

    private static (ConversationStart Start, IReadOnlyList<ResponseRow> Rows, AnswerPlan Answer) Plan(
        RecordCollection records, DialogueRuleSet rules, uint topic, uint speaker)
    {
        var start = AnswerPlanner.Start(rules, new TopicDialogueNode { TopicFormId = topic }, DialogueStepEntry.Picker,
            speaker);
        Assert.NotNull(start);
        var words = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), English());
        var name = records.Npcs.FirstOrDefault(npc => npc.FormId == speaker)?.FullName ?? "?";
        var rows = RowsOf(records, topic, speaker);
        var answer = AnswerPlanner.Build(start, rows, name, line => rules.TestWords(line, start.Order, words),
            English());
        return (start, rows, answer);
    }

    /// <summary>The topic's own responses whose stored speaker is the one picked, in the records' order, as
    ///     rows.</summary>
    private static IReadOnlyList<ResponseRow> RowsOf(RecordCollection records, uint topic, uint speaker)
    {
        List<DialogueRecord> shown = records.Dialogues
            .Where(info => info.TopicFormId == topic && info.SpeakerFormId == speaker &&
                           !info.IsSynthesizedGreetingEntry)
            .GroupBy(info => info.FormId)
            .Select(group => group.First())
            .ToList();
        return ResponseRowPlan.Build(shown, ResponseOrderSource.StoredPlugin, _ => "S", _ => ResponseWhen.None, null,
            English(), game: BethesdaGame.FalloutNewVegas).Rows;
    }

    private static string Report(AnswerPlan answer) =>
        answer.Text + " | " + string.Join(" / ", answer.Lines.Take(8).Select(line => line.Text)) + " | " +
        string.Join(" / ", answer.RowVerdicts.Take(8));

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
