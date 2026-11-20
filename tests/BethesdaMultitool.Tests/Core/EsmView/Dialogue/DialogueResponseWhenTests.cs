using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name (as in
// DialogueRecordDetailBuilderTests).
using DialogueCondition = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueCondition;
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI package 2: a response's condition lines and new-game mark. The owner's Oblivion example
///     (Newheim's Flagon, topic Heirloom 0x00035680) is the first case: its three INFOs' quest and conditions as
///     Oblivion.esm stores them (measured by the design's census helper and the behavior review): the quest
///     FGC03Flagon has DATA flags 0, so its gate line comes first and fails. Strings come from the embedded English
///     catalog, so a missing key fails (the catalog returns the key itself).
/// </summary>
public sealed class DialogueResponseWhenTests
{
    private const uint FlagonQuest = 0x00002E60;
    private const uint ThievesQuest = 0x00035715;
    private const uint RunningQuest = 0x00012345;
    private const uint MissingQuest = 0x00099999;
    private const uint SpeakerQuest = 0x00054321;
    private const uint Heirloom = 0x00002E90;
    private const uint Newheim = 0x00035740;
    private const uint Player = 0x00000007;
    private const uint FightersGuild = 0x00022296;
    private const uint SkyrimQuest = 0x0001A2B3;
    private const string FlagonGateFails = "Not true at a new game: Newheim's Flagon is running.";

    private static readonly PhrasePart[] LinkedSentence =
    [
        new("Stage of "),
        new("Den of Thieves", ThievesQuest),
        new(" is 24 or more")
    ];

    private static readonly PhrasePart[] ComposedInFormatOrder =
    [
        new("Stage 20 of "),
        new("Q", 5),
        new(" is done")
    ];

    private static readonly string[] FirstResponseLines =
    [
        "Newheim's Flagon is running",
        "Listener's count of Newheim's Heirloom is 95"
    ];

    private static readonly ConditionTruth?[] FirstResponseTruths = [ConditionTruth.False, ConditionTruth.Unknown];

    private static readonly string[] SecondResponseLines =
    [
        "Newheim's Flagon is running",
        "Stage of Newheim's Flagon is 33",
        "Listener's count of Newheim's Heirloom is above 0"
    ];

    private static readonly ConditionTruth?[] SecondResponseTruths =
    [
        ConditionTruth.False,
        ConditionTruth.False,
        ConditionTruth.Unknown
    ];

    private static readonly string[] ThirdResponseLines =
    [
        "Newheim's Flagon is running",
        "Stage of Newheim's Flagon is 0",
        "Stage of Den of Thieves is below 100",
        "Stage of Den of Thieves is 24 or more"
    ];

    private static readonly ConditionTruth?[] ThirdResponseTruths =
    [
        ConditionTruth.False,
        ConditionTruth.True,
        ConditionTruth.True,
        ConditionTruth.False
    ];

    private static readonly string[] SharedBlockLines =
    [
        "Fighters Guild Quest is running",
        "Stage of Den of Thieves is 24 or more"
    ];

    private static readonly ResponseListItem[] SharedPlan =
    [
        new(ResponseListItemKind.Label, "3 responses"),
        new(ResponseListItemKind.SharedQuestBlock, "For every response here:"),
        new(ResponseListItemKind.Card, Card: 0),
        new(ResponseListItemKind.Card, Card: 1),
        new(ResponseListItemKind.Card, Card: 2)
    ];

    private static readonly ConditionOutcome[] ThirdResponseOutcomes =
    [
        new(ConditionTruth.True, 0),
        new(ConditionTruth.True, 0),
        new(ConditionTruth.False, 0),
        new(ConditionTruth.True, 1)
    ];

    private static readonly string[] GatedLines =
    [
        "Fighters Guild Quest is running",
        "Stage of Den of Thieves is 24 or more",
        "Stage of Newheim's Flagon is 0"
    ];

    private static readonly ConditionTruth?[] GatedTruths =
    [
        ConditionTruth.True,
        ConditionTruth.False,
        ConditionTruth.True
    ];

    /// <summary>
    ///     INFO 0x00002E91, "Took my flagon, they did!": its quest Newheim's Flagon does not run at a new game (DATA
    ///     flags 0), stage of the Flagon == 0 (holds), stage of Den of Thieves &lt; 100 (holds) and &gt;= 24 (stage 0
    ///     does not), GetIsID Newheim (the established speaker, hidden). Not said; the reason names the gate, the first
    ///     false line. Near misses: no gate (the reason would name Den of Thieves), a GetStage left Unknown.
    /// </summary>
    [Fact]
    public void Heirloom_third_response_is_not_said()
    {
        DialogueCondition[] conditions =
        [
            Make("GetStage", "==", 0, FlagonQuest),
            Make("GetStage", "<", 100, ThievesQuest),
            Make("GetStage", ">=", 24, ThievesQuest),
            Make("GetIsID", "==", 1, Newheim)
        ];
        var context = OblivionContext();
        var outcomes = conditions
            .Select(condition => OblivionNewGameConditionRules.Instance.Evaluate(condition, context.State!, Newheim))
            .ToList();
        Assert.Equal(ThirdResponseOutcomes, outcomes);

        var responseWhen = DialogueResponseWhen.Describe(Info(conditions, FlagonQuest), context);
        Assert.Equal(NewGameMark.NotSaid, responseWhen.Mark);
        Assert.Equal("Not said at a new game", responseWhen.MarkText);
        Assert.Equal(FlagonGateFails, responseWhen.Reason);
        Assert.Equal(ThirdResponseLines, responseWhen.Lines.Select(line => line.Text));
        Assert.Equal(ThirdResponseTruths, responseWhen.Lines.Select(line => line.Truth));
        Assert.Equal(FlagonQuest, responseWhen.Lines[0].Parts[0].FormId);
    }

    /// <summary>
    ///     INFO 0x00002E5A, "Ah, you've got it!": the gate fails, stage of the Flagon == 33 fails, the listener's count
    ///     of the Heirloom &gt; 0 (run on the Target) is play's. Near miss: the Target condition judged on the speaker.
    /// </summary>
    [Fact]
    public void Heirloom_second_response_is_not_said()
    {
        DialogueCondition[] conditions =
        [
            Make("GetStage", "==", 33, FlagonQuest),
            Make("GetItemCount", ">", 0, Heirloom, flags: 0x02),
            Make("GetIsID", "==", 1, Newheim)
        ];
        var responseWhen = DialogueResponseWhen.Describe(Info(conditions, FlagonQuest), OblivionContext());
        Assert.Equal(NewGameMark.NotSaid, responseWhen.Mark);
        Assert.Equal(FlagonGateFails, responseWhen.Reason);
        Assert.Equal(SecondResponseLines, responseWhen.Lines.Select(line => line.Text));
        Assert.Equal(SecondResponseTruths, responseWhen.Lines.Select(line => line.Truth));
    }

    /// <summary>
    ///     INFO 0x00002E56, "I can't thank you enough": the gate fails; the listener carries exactly 95 Heirlooms
    ///     (legacy Run On Target, type bit 0x02) is play's; GetIsID Newheim holds (hidden). Not said at a new game,
    ///     because its quest does not run. Near miss: without the gate it would read Depends on play.
    /// </summary>
    [Fact]
    public void Heirloom_first_response_is_not_said_because_its_quest_does_not_run()
    {
        DialogueCondition[] conditions =
        [
            Make("GetItemCount", "==", 95, Heirloom, flags: 0x02),
            Make("GetIsID", "==", 1, Newheim)
        ];
        var context = OblivionContext();
        Assert.Equal(ConditionTruth.Unknown,
            OblivionNewGameConditionRules.Instance.Evaluate(conditions[0], context.State!, Newheim).Truth);

        var responseWhen = DialogueResponseWhen.Describe(Info(conditions, FlagonQuest), context);
        Assert.Equal(NewGameMark.NotSaid, responseWhen.Mark);
        Assert.Equal(FlagonGateFails, responseWhen.Reason);
        Assert.Equal(FirstResponseLines, responseWhen.Lines.Select(line => line.Text));
        Assert.Equal(FirstResponseTruths, responseWhen.Lines.Select(line => line.Truth));

        var ungated = DialogueResponseWhen.Describe(Info(conditions), context);
        Assert.Equal(NewGameMark.DependsOnPlay, ungated.Mark);
        Assert.Equal("Only play decides: Listener's count of Newheim's Heirloom is 95.", ungated.Reason);
    }

    /// <summary>
    ///     A running quest's gate holds, its own conditions are lines before the response's, and a false one decides.
    ///     Near misses: the quest's conditions skipped (the mark would be Said), or put after the response's lines.
    /// </summary>
    [Fact]
    public void Quest_conditions_are_lines_before_the_response()
    {
        var responseWhen = DialogueResponseWhen.Describe(
            Info([Make("GetStage", "==", 0, FlagonQuest)], RunningQuest), OblivionContext());
        Assert.Equal(GatedLines, responseWhen.Lines.Select(line => line.Text));
        Assert.Equal(GatedTruths, responseWhen.Lines.Select(line => line.Truth));
        Assert.Equal(NewGameMark.NotSaid, responseWhen.Mark);
        Assert.Equal("Not true at a new game: Stage of Den of Thieves is 24 or more.", responseWhen.Reason);
    }

    /// <summary>A quest not in the load order: the gate is Unknown, so the mark depends on play.</summary>
    [Fact]
    public void Quest_not_in_the_load_order_depends_on_play()
    {
        var responseWhen = DialogueResponseWhen.Describe(Info([], MissingQuest), OblivionContext());
        Assert.Equal(NewGameMark.DependsOnPlay, responseWhen.Mark);
        Assert.Equal(ConditionTruth.Unknown, Assert.Single(responseWhen.Lines).Truth);
    }

    /// <summary>
    ///     B1: the header's speaker comes from a GetIsID run on the Target (the Player, 0x7) and is never judged: the
    ///     Subject GetInFaction is Unknown, not False; the Target line is shown, and the mark depends on play. Near
    ///     miss: judging DialogueRecord.SpeakerFormId (GetInFaction False, Not said).
    /// </summary>
    [Fact]
    public void Header_speaker_from_a_target_getisid_is_not_judged()
    {
        DialogueCondition[] conditions =
        [
            Make("GetInFaction", "==", 1, FightersGuild),
            Make("GetIsID", "==", 1, Player, flags: 0x02)
        ];
        var info = Info(conditions) with { SpeakerFormId = Player };
        var responseWhen = DialogueResponseWhen.Describe(info, OblivionContext());
        Assert.Equal(NewGameMark.DependsOnPlay, responseWhen.Mark);
        Assert.Equal(ConditionTruth.Unknown, responseWhen.Lines[0].Truth);
        Assert.Equal(2, responseWhen.Lines.Count);
    }

    /// <summary>
    ///     B1: GetIsID A OR GetIsID B establishes no speaker, so GetInFaction is Unknown. Near miss: judging A, the
    ///     parser's first positive GetIsID (False: Newheim is in no faction).
    /// </summary>
    [Fact]
    public void Or_pair_of_getisids_establishes_no_speaker()
    {
        DialogueCondition[] conditions =
        [
            Make("GetIsID", "==", 1, Newheim, flags: 0x01),
            Make("GetIsID", "==", 1, Player),
            Make("GetInFaction", "==", 1, FightersGuild)
        ];
        var responseWhen = DialogueResponseWhen.Describe(Info(conditions), OblivionContext());
        Assert.Equal(NewGameMark.DependsOnPlay, responseWhen.Mark);
        Assert.Equal(ConditionTruth.Unknown, responseWhen.Lines[^1].Truth);
    }

    /// <summary>
    ///     An OR group of a stage test and a GetIsID: without an established speaker the GetIsID is Unknown, the stage
    ///     test is False (stage 0 is not 10), so the group depends on play. Near miss: OR read as AND (False).
    /// </summary>
    [Fact]
    public void Or_group_without_a_true_member_depends_on_play()
    {
        DialogueCondition[] conditions =
        [
            Make("GetStage", "==", 10, FlagonQuest, flags: 0x01),
            Make("GetIsID", "==", 1, Newheim)
        ];
        var responseWhen = DialogueResponseWhen.Describe(Info(conditions), OblivionContext());
        var line = Assert.Single(responseWhen.Lines);
        Assert.Equal("Stage of Newheim's Flagon is 10 or Speaker is Newheim the Portly", line.Text);
        Assert.Equal(ConditionTruth.Unknown, line.Truth);
        Assert.Equal(NewGameMark.DependsOnPlay, responseWhen.Mark);
    }

    /// <summary>
    ///     An OR group with a true member holds: stage == 0 OR GetDisposition &gt;= 50. Near miss: OR read as AND.
    /// </summary>
    [Fact]
    public void Or_group_is_true_when_one_member_holds()
    {
        DialogueCondition[] conditions =
        [
            Make("GetStage", "==", 0, FlagonQuest, flags: 0x01),
            Make("GetDisposition", ">=", 50)
        ];
        var responseWhen = DialogueResponseWhen.Describe(Info(conditions), OblivionContext());
        Assert.Equal(ConditionTruth.True, Assert.Single(responseWhen.Lines).Truth);
        Assert.Equal(NewGameMark.Said, responseWhen.Mark);
        Assert.Equal("Every condition holds at a new game.", responseWhen.Reason);
    }

    /// <summary>
    ///     A lone GetIsID that names the header's speaker is the established speaker: its line is hidden, and still
    ///     counts. Near miss: dropping the group from the judgment (the "no conditions" reason).
    /// </summary>
    [Fact]
    public void Own_speaker_line_is_hidden_but_counts()
    {
        var responseWhen = DialogueResponseWhen.Describe(Info([Make("GetIsID", "==", 1, Newheim)]),
            OblivionContext());
        Assert.Empty(responseWhen.Lines);
        Assert.Equal(NewGameMark.Said, responseWhen.Mark);
        Assert.Equal("Every condition holds at a new game.", responseWhen.Reason);
    }

    /// <summary>
    ///     The header shows a speaker the data does not establish (a heuristic): the GetIsID line that names it is
    ///     shown, not hidden. Near miss: hiding it as today (the reader would not see the one line deciding the mark).
    /// </summary>
    [Fact]
    public void Header_speaker_not_established_keeps_its_line()
    {
        DialogueCondition[] conditions =
        [
            Make("GetIsID", "==", 1, Newheim),
            Make("GetIsID", "==", 1, Player)
        ];
        var responseWhen = DialogueResponseWhen.Describe(Info(conditions), OblivionContext());
        Assert.Equal(2, responseWhen.Lines.Count);
        Assert.Equal("Speaker is Newheim the Portly", responseWhen.Lines[0].Text);
    }

    /// <summary>A response without a quest or conditions is said, with its reason, meaning and assumption.</summary>
    [Fact]
    public void No_conditions_is_said()
    {
        var responseWhen = DialogueResponseWhen.Describe(Info([]), OblivionContext());
        Assert.Equal(NewGameMark.Said, responseWhen.Mark);
        Assert.Equal("Said at a new game", responseWhen.MarkText);
        Assert.Equal("It has no conditions.", responseWhen.Reason);
        Assert.Equal(
            "It has no conditions. The mark judges this response's conditions and its quest, not which response the "
            + "game picks. A new game here: the plugins as stored, before any script runs, every quest at stage 0.",
            responseWhen.Detail);
    }

    /// <summary>
    ///     A game without rules (Skyrim) gets plain lines, no gate line and no mark. Near miss: a family switch that
    ///     gives Skyrim New Vegas's rules (the line would carry a truth, the quest a gate line).
    /// </summary>
    [Fact]
    public void Game_without_rules_shows_lines_only()
    {
        var records = new RecordCollection { Game = BethesdaGame.Skyrim };
        var resolver = Resolver(new Dictionary<uint, string> { [SkyrimQuest] = "Q" });
        var context = DialogueResponseWhen.CreateContext(records, resolver, English());
        Assert.Null(context.Rules);
        Assert.Null(context.State);
        var stage = new DialogueCondition
        {
            Type = 0x60,
            ComparisonValue = 2,
            FunctionIndex = NewGameIndex(BethesdaGame.Skyrim, 0x3A, "GetStage"),
            Parameter1 = SkyrimQuest
        };
        var responseWhen = DialogueResponseWhen.Describe(Info([stage], SkyrimQuest), context);
        var line = Assert.Single(responseWhen.Lines);
        Assert.Equal("Stage of Q is 2 or more", line.Text);
        Assert.Null(line.Truth);
        Assert.Null(responseWhen.Mark);
        Assert.Null(responseWhen.MarkText);
        Assert.Null(responseWhen.Reason);
    }

    /// <summary>A Morrowind INFO gets nothing: its view shows its filters.</summary>
    [Fact]
    public void Morrowind_info_gets_none()
    {
        var info = new DialogueRecord
        {
            FormId = 0x11,
            Tes3 = new Tes3InfoDetail { Id = "1" },
            Conditions = [Make("GetStage", "==", 0, FlagonQuest)]
        };
        Assert.Same(ResponseWhen.None, DialogueResponseWhen.Describe(info, OblivionContext()));
    }

    /// <summary>
    ///     A record name stays a link inside the sentence. Near miss: formatting the whole sentence as one text part
    ///     (no FormID).
    /// </summary>
    [Fact]
    public void Links_survive_the_sentence()
    {
        var parts = ConditionPhrases.Member(Make("GetStage", ">=", 24, ThievesQuest), OblivionContext());
        Assert.Equal(LinkedSentence, parts);
    }

    /// <summary>
    ///     Arguments go where the format names them, adjacent text joined. Near miss: substituting in argument order
    ///     ("Stage Q of 20 is done").
    /// </summary>
    [Fact]
    public void Compose_keeps_argument_order()
    {
        var parts = ConditionPhrases.Compose("Stage {1} of {0} is done", [new PhrasePart("Q", 5)],
            [new PhrasePart("20")]);
        Assert.Equal(ComposedInFormatOrder, parts);
    }

    /// <summary>
    ///     A function the phrase table does not name keeps today's compact text as a Raw part (the window sets it in
    ///     Consolas), without the "[OR]" qualifier: GetDisposition &gt;= 50 OR stage == 0 is one line. Near misses:
    ///     keeping the qualifier, or merging the raw text into the plain words around it.
    /// </summary>
    [Fact]
    public void Unknown_function_keeps_todays_text()
    {
        DialogueCondition[] conditions =
        [
            Make("GetDisposition", ">=", 50, flags: 0x01),
            Make("GetStage", "==", 0, FlagonQuest)
        ];
        var context = OblivionContext();
        Assert.Equal(ConditionTruth.Unknown,
            OblivionNewGameConditionRules.Instance.Evaluate(conditions[0], context.State!, Newheim).Truth);
        var line = Assert.Single(DialogueResponseWhen.Describe(Info(conditions), context).Lines);
        Assert.Equal("GetDisposition >= 50 or Stage of Newheim's Flagon is 0", line.Text);
        Assert.Equal(new PhrasePart("GetDisposition >= 50", Raw: true), line.Parts[0]);
        Assert.Equal(new PhrasePart(" or Stage of "), line.Parts[1]);
        Assert.Equal(ConditionTruth.True, line.Truth);
    }

    /// <summary>
    ///     Yes-or-no functions read their polarity: == 0 is the negative phrase, GetIsSex names the sex, the Target is
    ///     the "Listener", a quest variable without a name reads by its index. Near misses: the positive phrase for
    ///     "== 0"; "Player" for the Target; "var 3".
    /// </summary>
    [Fact]
    public void Negative_sex_listener_and_variable_phrases()
    {
        var context = OblivionContext();
        Assert.Equal("Speaker is not in Fighters Guild", Text(Make("GetInFaction", "==", 0, FightersGuild), context));
        Assert.Equal("Listener is female", Text(Make("GetIsSex", "==", 1, 1, flags: 0x02), context));
        Assert.Equal("Speaker is female", Text(Make("GetIsSex", "==", 0, 0), context));
        var variable = NewGameConditionRulesTests.Make(BethesdaGame.Oblivion, "GetQuestVariable", "==", 1, ThievesQuest,
            3);
        Assert.Equal("Variable 3 of Den of Thieves is 1", Text(variable, context));
    }

    /// <summary>The polarity of a yes-or-no comparison; a global comparison or another value has none.</summary>
    [Theory]
    [InlineData("==", 1f, true)]
    [InlineData(">=", 1f, true)]
    [InlineData(">", 0f, true)]
    [InlineData("!=", 0f, true)]
    [InlineData("==", 0f, false)]
    [InlineData("<", 1f, false)]
    [InlineData("<=", 0f, false)]
    [InlineData("!=", 1f, false)]
    [InlineData("==", 2f, null)]
    [InlineData(">", 1f, null)]
    public void Polarity_of_a_comparison(string comparisonOperator, float value, bool? expected)
    {
        Assert.Equal(expected, ConditionPhrases.Polarity(Make("GetIsID", comparisonOperator, value, Newheim)));
    }

    /// <summary>
    ///     Three responses of one running quest share its block (the gate "is running", the quest's own condition): it
    ///     is planned once, under the count and the lead-in, and each card keeps only its own lines; the marks and
    ///     their reasons stay as they were (the block still decides them). Near misses: no hoisting (each card would
    ///     start with the two lines), or the block dropped from the marks (Said instead of Not said).
    /// </summary>
    [Fact]
    public void Shared_quest_block_is_planned_once()
    {
        var context = OblivionContext();
        var whens = new[]
        {
            DialogueResponseWhen.Describe(Info([Make("GetStage", "==", 0, FlagonQuest)], RunningQuest), context),
            DialogueResponseWhen.Describe(Info([Make("GetStage", "==", 33, FlagonQuest)], RunningQuest), context),
            DialogueResponseWhen.Describe(Info([Make("GetIsID", "==", 1, Newheim)], RunningQuest), context)
        };
        var shared = ResponseListLayout.SharedQuestBlock(whens);
        Assert.NotNull(shared);
        Assert.Equal(SharedBlockLines, shared.Select(line => line.Text));
        Assert.Equal(SharedPlan, ResponseListLayout.Plan(3, 3, 25, false, English(), shared is not null));

        var cards = whens.Select(item => item.WithoutQuestBlock()).ToList();
        Assert.Equal("Stage of Newheim's Flagon is 0", Assert.Single(cards[0].Lines).Text);
        Assert.Equal("Stage of Newheim's Flagon is 33", Assert.Single(cards[1].Lines).Text);
        Assert.Empty(cards[2].Lines);
        Assert.All(cards, card => Assert.Equal(NewGameMark.NotSaid, card.Mark));
        Assert.All(cards,
            card => Assert.Equal("Not true at a new game: Stage of Den of Thieves is 24 or more.", card.Reason));
    }

    /// <summary>Two quests in one topic, or one response without a quest: nothing is hoisted.</summary>
    [Fact]
    public void Different_quest_blocks_are_not_hoisted()
    {
        var context = OblivionContext();
        var running = DialogueResponseWhen.Describe(Info([], RunningQuest), context);
        var flagon = DialogueResponseWhen.Describe(Info([], FlagonQuest), context);
        var none = DialogueResponseWhen.Describe(Info([]), context);
        Assert.Null(ResponseListLayout.SharedQuestBlock([running, flagon]));
        Assert.Null(ResponseListLayout.SharedQuestBlock([running, running, none]));
        Assert.Null(ResponseListLayout.SharedQuestBlock([none, none]));
    }

    /// <summary>
    ///     The same quest, but its own condition (GetIsID Newheim) holds for one response, whose established speaker
    ///     is Newheim, and is play's for the other, which establishes none: the same text in another state, so nothing
    ///     is hoisted. Near miss: comparing the lines' text alone (it would hoist a line whose state differs by card).
    /// </summary>
    [Fact]
    public void Same_quest_in_another_state_is_not_hoisted()
    {
        var context = OblivionContext();
        var withSpeaker = DialogueResponseWhen.Describe(Info([Make("GetIsID", "==", 1, Newheim)], SpeakerQuest),
            context);
        var withoutSpeaker = DialogueResponseWhen.Describe(Info([], SpeakerQuest), context);
        Assert.Equal(withSpeaker.QuestBlock.Select(line => line.Text),
            withoutSpeaker.QuestBlock.Select(line => line.Text));
        Assert.Equal(ConditionTruth.True, withSpeaker.QuestBlock[1].Truth);
        Assert.Equal(ConditionTruth.Unknown, withoutSpeaker.QuestBlock[1].Truth);
        Assert.Null(ResponseListLayout.SharedQuestBlock([withSpeaker, withoutSpeaker]));
    }

    /// <summary>A single response keeps its block on its card. Near miss: hoisting a block of one.</summary>
    [Fact]
    public void Single_response_keeps_its_block()
    {
        var alone = DialogueResponseWhen.Describe(Info([], RunningQuest), OblivionContext());
        Assert.Equal(2, alone.QuestLineCount);
        Assert.Null(ResponseListLayout.SharedQuestBlock([alone]));
    }

    private static string Text(DialogueCondition condition, ResponseWhenContext context) =>
        string.Concat(ConditionPhrases.Member(condition, context).Select(part => part.Text));

    private static DialogueCondition Make(string function, string comparisonOperator, float value,
        uint parameter1 = 0, byte flags = 0) =>
        NewGameConditionRulesTests.Make(BethesdaGame.Oblivion, function, comparisonOperator, value, parameter1,
            flags: flags);

    private static ushort NewGameIndex(BethesdaGame game, ushort index, string function)
    {
        Assert.Equal(function, ConditionFunctionTable.For(game).GetName(index));
        return index;
    }

    /// <summary>An INFO whose header speaker is Newheim (as the extractor sets it), with the given quest.</summary>
    private static DialogueRecord Info(DialogueCondition[] conditions, uint? quest = null) => new()
    {
        FormId = 0x00002E91,
        SpeakerFormId = Newheim,
        QuestFormId = quest,
        Conditions = [.. conditions]
    };

    private static ResponseWhenContext OblivionContext()
    {
        var resolver = Resolver(new Dictionary<uint, string>
        {
            [FlagonQuest] = "Newheim's Flagon",
            [ThievesQuest] = "Den of Thieves",
            [RunningQuest] = "Fighters Guild Quest",
            [SpeakerQuest] = "Newheim's Errand",
            [Heirloom] = "Newheim's Heirloom",
            [Newheim] = "Newheim the Portly",
            [Player] = "Player",
            [FightersGuild] = "Fighters Guild"
        });
        var state = new NewGameState
        {
            Game = BethesdaGame.Oblivion,
            Facts = new LoadOrderStartFacts(
                new Dictionary<uint, byte>
                {
                    [FlagonQuest] = 0x00,
                    [ThievesQuest] = 0x00,
                    [RunningQuest] = 0x01,
                    [SpeakerQuest] = 0x01
                },
                new Dictionary<uint, IReadOnlyList<DialogueCondition>>
                {
                    [RunningQuest] = [Make("GetStage", ">=", 24, ThievesQuest)],
                    [SpeakerQuest] = [Make("GetIsID", "==", 1, Newheim)]
                },
                new Dictionary<uint, float>(),
                new Dictionary<uint, ActorStartFacts>
                {
                    [Newheim] = new(false, new Dictionary<uint, sbyte>(), null, null, null, false,
                        new Dictionary<uint, int>(), ActorTemplateSources.None)
                },
                new HashSet<uint>())
        };
        return new ResponseWhenContext(BethesdaGame.Oblivion, resolver,
            ConditionDisplayContext.ForResolver(resolver, BethesdaGame.Oblivion), English(), state,
            OblivionNewGameConditionRules.Instance);
    }

    private static FormIdResolver Resolver(Dictionary<uint, string> names) => new([], names);

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
