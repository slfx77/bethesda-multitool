using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using Xunit;
// Aliases, as the committed dialogue tests spell the model types (NewGameConditionRulesTests).
using DialogTopicRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogTopicRecord;
using DialogueCondition = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueCondition;
using DialogueInfoLink = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueInfoLink;
using DialogueLocalAttribution = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.DialogueLocalAttribution;
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;
using GlobalRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc.GlobalRecord;
using QuestRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.QuestRecord;
using RecordCollection = BethesdaMultitool.Core.Formats.Esm.Models.RecordCollection;
using TopicDialogueNode = BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.TopicDialogueNode;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-CHOOSE-CORE (DIALOGUE-SYSTEM-RE package D.6): New Vegas's chooser, rules 4 to 9 with rule 13 as state, walked
///     by design A.4.1 over the walk order of rules 1 to 3. Synthetic records only. On the base every test fails to
///     compile for the reason it names (the rule set, the state, the walk kinds and the result do not exist; the
///     condition rules have no conversation overload); each also asserts against its near miss, the result a plausible
///     wrong chooser gives. Results are compared as text (FormIDs in hex, verdict names), in walk order.
/// </summary>
public sealed class NewVegasDialogueRulesTests
{
    private const uint Topic = 0x00100000;
    private const uint PreviousTopic = 0x00100010;
    private const uint CombatTopic = 0x00100020;
    private const uint RumorsTopic = 0x00100030;
    private const uint OtherTopic = 0x00100040;
    private const uint QuestHigh = 0x00200001;
    private const uint QuestLow = 0x00200002;
    private const uint StoppedQuest = 0x00200003;
    private const uint Speaker = 0x00300001;
    private const uint OtherSpeaker = 0x00300002;
    private const uint GameHour = 0x00000038;

    private const byte Random = 0x02;
    private const byte SayOnce = 0x04;
    private const byte RandomEnd = 0x20;
    private const byte SayOnceADay = 0x01;
    private const byte LowIntelligence = 0x10;

    private static readonly Dictionary<string, ushort> Indices = new(StringComparer.Ordinal)
    {
        ["GetStage"] = 0x3A,
        ["GetQuestVariable"] = 0x4F,
        ["GetGlobalValue"] = 0x4A,
        ["GetIsID"] = 0x48,
        ["GetDisposition"] = 0x4C,
        ["HasFriendDisposition"] = 0x193
    };

    /// <summary>
    ///     Rule 8: the first passing non-Random response is said; later ones are not tried. Near miss: the last match
    ///     (0x12) would be said, and 0x12 would not read Not reached.
    /// </summary>
    [Fact]
    public void The_first_passing_response_is_said()
    {
        var (rules, state) = Setup([Info(0x10, QuestHigh, [Failing()]), Info(0x11, QuestHigh), Info(0x12, QuestHigh)]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Determined, choice.Kind);
        Assert.Equal("11", Ids(choice.Said));
        Assert.Equal("NotSaid,SaysThis,NotReached", Verdicts(choice));
        Assert.Equal(WalkStep.Says, choice.Reason!.Step);
    }

    /// <summary>
    ///     Rules 3 and 4: an entry linked into a running quest's group (INFC) is gated by that GROUP's quest, never by
    ///     its own QSTI (fix list S1). Its own quest is stopped, yet it is said. Near miss: gated by its own quest
    ///     (today's ResponseQuest), the walk would find nothing passing.
    /// </summary>
    [Fact]
    public void A_linked_entry_is_gated_by_its_groups_quest()
    {
        var linked = Info(0x20, StoppedQuest, topic: OtherTopic);
        var topic = Dial(Topic, [QuestHigh], new DialogueInfoLink { QuestFormId = QuestHigh, InfoFormId = 0x20 });
        var (rules, state) = Setup([linked], topic);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Determined, choice.Kind);
        var said = Assert.Single(choice.Said);
        Assert.Equal((uint)0x20, said.Info.FormId);
        Assert.Equal(QuestHigh, said.Quest);
        Assert.Equal(OtherTopic, said.LinkedFromTopic);
        // The near miss's gate: the INFO's own quest does not run.
        Assert.Equal(StoppedQuest, NewVegasNewGameConditionRules.Instance.ResponseQuest(linked));
        Assert.False(state.Quests.IsRunning(StoppedQuest));
    }

    /// <summary>
    ///     Rule 8: passing Random responses join ONE pool across groups; the second group's Random End closes it. Near
    ///     miss: a pool per group would say 0x30 alone, from the first group.
    /// </summary>
    [Fact]
    public void The_random_pool_spans_groups()
    {
        var (rules, state) = Setup(
            [Info(0x30, QuestHigh, flags1: Random), Info(0x31, QuestLow, flags1: Random | RandomEnd)],
            Dial(Topic, [QuestLow, QuestHigh]));

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.RandomPool, choice.Kind);
        Assert.Equal("30,31", Ids(choice.Said));
        Assert.Equal("InPool,InPool", Verdicts(choice));
    }

    /// <summary>
    ///     Rule 8: a passing Random End ends the walk: the passing Random response after it is never tried. Near miss:
    ///     a pool of three.
    /// </summary>
    [Fact]
    public void Random_end_ends_the_walk()
    {
        var (rules, state) = Setup([
            Info(0x40, QuestHigh, flags1: Random), Info(0x41, QuestHigh, flags1: Random | RandomEnd),
            Info(0x42, QuestHigh, flags1: Random)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal("40,41", Ids(choice.Said));
        Assert.Equal("InPool,InPool,NotReached", Verdicts(choice));
    }

    /// <summary>
    ///     Rule 8: a failing Random End response neither joins the pool nor ends the walk. Near misses: its Random End
    ///     read before its conditions (the walk would end with nothing), or it joining (a pool of three).
    /// </summary>
    [Fact]
    public void A_failing_random_entry_neither_joins_nor_ends()
    {
        var (rules, state) = Setup([
            Info(0x50, QuestHigh, [Failing()], flags1: Random | RandomEnd), Info(0x51, QuestHigh, flags1: Random),
            Info(0x52, QuestHigh, flags1: Random | RandomEnd)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.RandomPool, choice.Kind);
        Assert.Equal("51,52", Ids(choice.Said));
        Assert.Equal("NotSaid,InPool,InPool", Verdicts(choice));
    }

    /// <summary>
    ///     Rules 5 and 13: a Say Once response whose said byte is set fails; the next is said. Near miss: without the
    ///     said mark the Say Once response itself is said (the control below).
    /// </summary>
    [Fact]
    public void A_said_say_once_response_fails()
    {
        var (rules, state) = Setup([Info(0x60, QuestHigh, flags1: SayOnce), Info(0x61, QuestHigh)]);

        Assert.Equal("60", Ids(Choose(rules, state).Said));
        var said = Choose(rules, state with { SaidInfos = [0x60] });
        Assert.Equal("61", Ids(said.Said));
        Assert.Equal("NotSaid,SaysThis", Verdicts(said));
        Assert.Equal("SayOnce", said.Walk.Single(line => line.Step == WalkStep.DoesNotPass).Text);
    }

    /// <summary>
    ///     Rule 5: Say Once a Day is per speaker: another speaker's dated entry does not block this one's. Near miss: a
    ///     list shared by every speaker would refuse 0x70 here.
    /// </summary>
    [Fact]
    public void Say_once_a_day_is_per_speaker()
    {
        var (rules, state) = Setup([Info(0x70, QuestHigh, flags2: SayOnceADay), Info(0x71, QuestHigh)]);

        Assert.Equal("70", Ids(Choose(rules, state with { SaidToday = [(OtherSpeaker, 0x70)] }).Said));
        Assert.Equal("71", Ids(Choose(rules, state with { SaidToday = [(Speaker, 0x70)] }).Said));
    }

    /// <summary>
    ///     Rule 6 (VERIFY Q4, confirmed): the game never reads ANAM; the Subject is the speaker talked to. A response
    ///     whose ANAM names another actor and whose GetIsID names the speaker is said. Near miss: judged for its ANAM
    ///     (as today's marks judge EstablishedSpeaker), GetIsID would be False.
    /// </summary>
    [Fact]
    public void Anam_is_ignored()
    {
        var info = Info(0x80, QuestHigh, [Make("GetIsID", "==", 1, Speaker)]) with
        {
            LocalAttribution = new DialogueLocalAttribution { QuestFormId = QuestHigh, SpeakerFormId = OtherSpeaker }
        };
        var (rules, state) = Setup([info]);

        Assert.Equal("80", Ids(Choose(rules, state).Said));
        var anam = NewVegasNewGameConditionRules.Instance.EstablishedSpeaker(info);
        Assert.Equal(OtherSpeaker, anam);
        Assert.Equal(ConditionTruth.False, NewVegasNewGameConditionRules.Instance
            .Evaluate(info.Conditions[0], state.Quests, anam).Truth);
    }

    /// <summary>
    ///     Design A.4.1: an entry play decides, then a passing one: either may be said; the walk certainly ends by the
    ///     second, so later entries are Not reached and nothing-passing is impossible. Near miss: a walk that skips
    ///     the undecided entry says 0x91 (Determined).
    /// </summary>
    [Fact]
    public void Unknown_before_true_is_undetermined()
    {
        var (rules, state) = Setup([
            Info(0x90, QuestHigh, [Undecided()]), Info(0x91, QuestHigh), Info(0x92, QuestHigh)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("90,91", Ids(choice.Candidates));
        Assert.False(choice.MayFallBack);
        Assert.Equal("DependsOnPlay,DependsOnPlay,NotReached", Verdicts(choice));
        Assert.Equal(WalkStep.DependsOnPlay, choice.Reason!.Step);
        Assert.Equal("GetQuestVariable", choice.Reason.Text);
    }

    /// <summary>
    ///     Fix list M1 (1): passing Random P, undecided Random R, passing non-Random T. The pool is {P} or {P, R}; T
    ///     passes after the pool began, so rule 8 discards it on every outcome: Not said. Near miss: T a candidate.
    /// </summary>
    [Fact]
    public void M1_a_passing_entry_after_a_certain_pool_is_not_said()
    {
        var (rules, state) = Setup([
            Info(0xA0, QuestHigh, flags1: Random), Info(0xA1, QuestHigh, [Undecided()], flags1: Random),
            Info(0xA2, QuestHigh)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("A0,A1", Ids(choice.Candidates));
        Assert.Equal("DependsOnPlay,DependsOnPlay,NotSaid", Verdicts(choice));
        Assert.Contains(choice.Walk, line => line.Step == WalkStep.PassesButEndsRandomRun && line.Entries[0] == 2);
    }

    /// <summary>
    ///     Fix list M1 (2): pool {P}, undecided Random End E, passing Random Q, passing non-Random T. The pool is {P,
    ///     E} or {P, Q}: Q joins on some outcomes only, so it depends on play and is never "1 of n"; T is discarded.
    ///     Near miss: Q InPool and T a candidate.
    /// </summary>
    [Fact]
    public void M1_a_member_after_an_undecided_random_end_depends_on_play()
    {
        var (rules, state) = Setup([
            Info(0xB0, QuestHigh, flags1: Random), Info(0xB1, QuestHigh, [Undecided()], flags1: Random | RandomEnd),
            Info(0xB2, QuestHigh, flags1: Random), Info(0xB3, QuestHigh)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("B0,B1,B2", Ids(choice.Candidates));
        Assert.Equal("DependsOnPlay,DependsOnPlay,DependsOnPlay,NotSaid", Verdicts(choice));
        Assert.DoesNotContain(RowVerdict.InPool, choice.Verdicts);
    }

    /// <summary>
    ///     Fix list M1 (3), with the conditional member INSIDE the run (review S5b): passing Random P, undecided Random
    ///     U, passing Random End Q. The pool is {P, Q} or {P, U, Q}: no "1 of n" holds, so the result is Undetermined
    ///     and no row is InPool. Without U the same run is a certain pool of two (RandomPool, n = 2). Near misses:
    ///     RandomPool with n = 3 (counting U) or n = 2 (ignoring U).
    /// </summary>
    [Fact]
    public void M1_a_conditional_member_inside_the_run_leaves_no_certain_pool()
    {
        var (rules, state) = Setup([
            Info(0xC0, QuestHigh, flags1: Random), Info(0xC1, QuestHigh, [Undecided()], flags1: Random),
            Info(0xC2, QuestHigh, flags1: Random | RandomEnd)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("C0,C1,C2", Ids(choice.Candidates));
        Assert.Equal("DependsOnPlay,DependsOnPlay,DependsOnPlay", Verdicts(choice));
        Assert.False(choice.MayFallBack);

        var (certainRules, certainState) = Setup([
            Info(0xC0, QuestHigh, flags1: Random), Info(0xC2, QuestHigh, flags1: Random | RandomEnd)
        ]);
        var certain = Choose(certainRules, certainState);
        Assert.Equal(ChoiceKind.RandomPool, certain.Kind);
        Assert.Equal(2, certain.Said.Count);
    }

    /// <summary>
    ///     Review S1, design A.4.1 corrected: undecided non-Random U, passing Random P, passing non-Random T. If U
    ///     passes it is said; if U fails, P is certainly pooled and T is discarded by rule 8: T is never said and the
    ///     walk never ends with nothing. Before the fix (A.4.1 as written) the candidates were {U, P, T} and T read
    ///     Depends on play. Near miss: T a candidate.
    /// </summary>
    [Fact]
    public void A_non_random_entry_after_a_pool_that_may_have_begun_is_not_said()
    {
        var (rules, state) = Setup([
            Info(0xA8, QuestHigh, [Undecided()]), Info(0xA9, QuestHigh, flags1: Random), Info(0xAA, QuestHigh)
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("A8,A9", Ids(choice.Candidates));
        Assert.Equal("DependsOnPlay,DependsOnPlay,NotSaid", Verdicts(choice));
        Assert.False(choice.MayFallBack);
        Assert.DoesNotContain(choice.Walk, line => line.Step == WalkStep.MayBeRefused);
    }

    /// <summary>
    ///     Rule 9 with the disposition stated low (fix list M5): D fails only on GetDisposition &gt;= 50 and nothing
    ///     else passes: D is kept, Refused. Near misses: Nothing (no fallback), or the other failing response kept (it
    ///     failed on its stage, not on disposition).
    /// </summary>
    [Fact]
    public void Nothing_passing_keeps_the_disposition_only_failure_refused()
    {
        var (rules, state) = Setup([
            Info(0xD0, QuestHigh, [Make("GetDisposition", ">=", 50)]), Info(0xD1, QuestHigh, [Failing()])
        ]);

        var choice = Choose(rules, state with { Dispositions = Disposition(10) });

        Assert.Equal(ChoiceKind.Refused, choice.Kind);
        Assert.Equal("D0", Ids(choice.Said));
        Assert.Equal("Refused,NotSaid", Verdicts(choice));
        Assert.Equal(9, choice.Reason!.Rule.Number);
        // Review S3: the stated disposition is read as "toward the player" by our rule, so the line says no more.
        Assert.Equal(RuleEvidence.Ours, choice.Reason.Rule.Evidence);
    }

    /// <summary>
    ///     Review S2: D fails on GetDisposition &gt;= 50 (stated low) and holds an undecided non-disposition group. If
    ///     that group passes, D failed only on disposition and is kept, Refused; if it fails, nothing is said. So the
    ///     result is Undetermined with D a candidate and the fallback open. Before the fix: a decided Nothing. Near
    ///     miss: Nothing.
    /// </summary>
    [Fact]
    public void A_disposition_failure_beside_an_undecided_group_may_be_refused()
    {
        var (rules, state) = Setup([Info(0xDC, QuestHigh, [Make("GetDisposition", ">=", 50), Undecided()])]);

        var choice = Choose(rules, state with { Dispositions = Disposition(10) });

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("DC", Ids(choice.Candidates));
        Assert.True(choice.MayFallBack);
        Assert.Equal("DependsOnPlay", Verdicts(choice));
        Assert.Contains(choice.Walk, line => line.Step == WalkStep.MayBeRefused && line.Entries[0] == 0);
    }

    /// <summary>
    ///     Review S2, the mixed undecided group: "GetDisposition &gt;= 50 OR GetQuestVariable == 0" with the
    ///     disposition stated low. If the group passes D is said; if it fails, every member failed, the disposition
    ///     test with it, so D is kept, Refused: the walk names D as the refusal it may keep. Before the fix no refusal
    ///     line was given. Near miss: no MayBeRefused line.
    /// </summary>
    [Fact]
    public void A_mixed_undecided_group_with_a_disposition_test_may_be_refused()
    {
        var either = Make("GetDisposition", ">=", 50) with { Type = (3 << 5) | 0x01 };
        var (rules, state) = Setup([Info(0xDE, QuestHigh, [either, Undecided()])]);

        var choice = Choose(rules, state with { Dispositions = Disposition(10) });

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("DE", Ids(choice.Candidates));
        Assert.True(choice.MayFallBack);
        Assert.Contains(choice.Walk, line => line.Step == WalkStep.MayBeRefused && line.Entries[0] == 0);
    }

    /// <summary>
    ///     Review S3: a line decided by the Intelligence threshold carries rule 5 no stronger than inferred (the GMST
    ///     override, VERIFY Q10-6). A response for a low-Intelligence player (flags 2, 0x10) with Intelligence 8 fails
    ///     on it. Near miss: rule 5 as read by both readers.
    /// </summary>
    [Fact]
    public void A_threshold_line_is_no_stronger_than_inferred()
    {
        var (rules, state) = Setup([Info(0xB8, QuestHigh, flags2: LowIntelligence)]);

        var choice = Choose(rules, state with { PlayerIntelligence = 8 });

        Assert.Equal(ChoiceKind.Nothing, choice.Kind);
        var line = choice.Walk.Single(walked => walked.Step == WalkStep.DoesNotPass);
        Assert.Equal("Intelligence", line.Text);
        Assert.Equal(5, line.Rule.Number);
        Assert.Equal(RuleEvidence.Inferred, line.Rule.Evidence);
        Assert.Equal(ChoiceKind.Determined, Choose(rules, state with { PlayerIntelligence = 2 }).Kind);
    }

    /// <summary>
    ///     Rule 9 with the disposition Unknown: D is said or kept as refused; nothing else can be said, and the walk
    ///     may end with nothing passing. Near miss: D Not said (the refused outcome dropped) or the result Nothing.
    /// </summary>
    [Fact]
    public void An_unknown_disposition_keeps_the_response_a_candidate()
    {
        var (rules, state) = Setup([
            Info(0xD8, QuestHigh, [Make("GetDisposition", ">=", 50)]), Info(0xD9, QuestHigh, [Failing()])
        ]);

        var choice = Choose(rules, state);

        Assert.Equal(ChoiceKind.Undetermined, choice.Kind);
        Assert.Equal("D8", Ids(choice.Candidates));
        Assert.True(choice.MayFallBack);
        Assert.Contains(choice.Walk, line => line.Step == WalkStep.MayBeRefused && line.Entries[0] == 0);
    }

    /// <summary>
    ///     Rule 9: only GetDisposition with &gt; or &gt;= (or HasFriendDisposition) sets the refusal mark: a failing
    ///     GetDisposition &lt; 50 does not, so nothing is said. Near miss: any failing disposition test kept (Refused).
    /// </summary>
    [Fact]
    public void A_failing_disposition_below_test_does_not_set_the_mark()
    {
        var (rules, state) = Setup([Info(0xDA, QuestHigh, [Make("GetDisposition", "<", 50)])]);

        var choice = Choose(rules, state with { Dispositions = Disposition(60) });

        Assert.Equal(ChoiceKind.Nothing, choice.Kind);
        Assert.Empty(choice.Said);
        Assert.Equal("NotSaid", Verdicts(choice));
    }

    /// <summary>
    ///     Rule 7, menu kind: a response with a TCLF list is Unknown while the previous topic is not stated (fix list
    ///     S2: from the picker); True when the stated topic is listed; False when stated and not listed; True when the
    ///     list names ANY (0xD3). The greeting kind applies no filter. Near miss: the response passed while not stated.
    /// </summary>
    [Fact]
    public void The_link_from_filter_needs_a_stated_previous_topic()
    {
        var listed = Info(0xE0, QuestHigh) with { LinkFromTopics = [PreviousTopic] };
        var (rules, state) = Setup([listed]);

        Assert.Equal(ChoiceKind.Undetermined, Choose(rules, state, NewVegasWalkKind.MenuWithoutPreviousTopic).Kind);
        Assert.Equal("LinkFrom", Choose(rules, state, NewVegasWalkKind.MenuWithoutPreviousTopic).Reason!.Text);
        Assert.Equal(ChoiceKind.Determined, Choose(rules, state, NewVegasWalkKind.Menu(PreviousTopic)).Kind);
        Assert.Equal(ChoiceKind.Nothing, Choose(rules, state, NewVegasWalkKind.Menu(OtherTopic)).Kind);
        Assert.Equal(ChoiceKind.Determined, Choose(rules, state, NewVegasWalkKind.Greeting).Kind);
        var stated = state with { PreviousTopic = PreviousTopic, PreviousTopicStated = true };
        Assert.Equal(ChoiceKind.Determined, Choose(rules, stated, NewVegasWalkKind.MenuIn(stated)).Kind);

        var any = Info(0xE1, QuestHigh) with { LinkFromTopics = [NewVegasDialogueRules.AnyTopic] };
        var (anyRules, anyState) = Setup([any]);
        Assert.Equal(ChoiceKind.Determined, Choose(anyRules, anyState, NewVegasWalkKind.Menu(OtherTopic)).Kind);
    }

    /// <summary>
    ///     Fix list M2: verdicts only for DIAL type 0 topics that are neither Rumors (flag 0x01) nor SpeechChallenge
    ///     Failure 0xFD nor InfoRefusal 0x118; another game's kind gets none either. Near miss: walking a combat topic
    ///     (its one response passes, so a walk would say it).
    /// </summary>
    [Fact]
    public void Choose_returns_null_for_topics_the_rules_do_not_cover()
    {
        var topics = new[]
        {
            Dial(CombatTopic, [QuestHigh]) with { TopicType = 2 },
            Dial(RumorsTopic, [QuestHigh]) with { Flags = 0x01 },
            Dial(NewVegasDialogueRules.SpeechChallengeFailureTopic, [QuestHigh]),
            Dial(NewVegasDialogueRules.InfoRefusalTopic, [QuestHigh])
        };
        var infos = topics.Select((topic, k) => Info((uint)(0xF0 + k), QuestHigh, topic: topic.FormId)).ToList();
        var (rules, state) = Setup(infos, [.. topics, Dial(Topic, [QuestHigh])]);

        foreach (var topic in topics)
        {
            Assert.Null(rules.Choose(Node(topic.FormId), state, NewVegasWalkKind.Greeting));
            Assert.NotNull(rules.Order(Node(topic.FormId)));
        }

        Assert.Null(rules.Choose(Node(Topic), state, new ForeignKind()));
    }

    /// <summary>
    ///     Fix list S10: a memory dump and a load order missing a master get no rule set; nor does any game but New
    ///     Vegas (Fallout 3 keeps today's behavior). Near miss: New Vegas's rules for a dump, or for Fallout 3.
    /// </summary>
    [Fact]
    public void Only_a_complete_new_vegas_load_order_gets_a_rule_set()
    {
        var records = Records([Info(0x10, QuestHigh)], [Dial(Topic, [QuestHigh])], BethesdaGame.FalloutNewVegas);

        Assert.IsType<NewVegasDialogueRules>(DialogueRuleSet.For(records, DialogueSourceKind.Plugins, true));
        Assert.Null(DialogueRuleSet.For(records, DialogueSourceKind.MemoryDump, true));
        Assert.Null(DialogueRuleSet.For(records, DialogueSourceKind.Plugins, false));
        foreach (var game in new[] { BethesdaGame.Fallout3, BethesdaGame.Oblivion, BethesdaGame.Morrowind })
        {
            Assert.Null(DialogueRuleSet.For(records with { Game = game }, DialogueSourceKind.Plugins, true));
        }
    }

    /// <summary>
    ///     The clock globals are Unknown for New Vegas's chooser only (fix list S11): GetGlobalValue(GameHour) and a
    ///     type bit 0x04 comparison with GameHour are Unknown with a New Vegas conversation state, and today's marks
    ///     (no conversation) keep the stored value, so no mark on screen moves. GetDisposition reads the state's stated
    ///     disposition only on the chooser's path. Near miss: the clock decided on the chooser's path (True), or
    ///     Unknown in today's marks (14 master INFOs would move).
    /// </summary>
    [Fact]
    public void The_clock_and_the_disposition_are_the_choosers_only()
    {
        var (_, state) = Setup([Info(0x10, QuestHigh)]);
        var talk = state with { Dispositions = Disposition(70) };
        var rules = NewVegasNewGameConditionRules.Instance;
        var hour = Make("GetGlobalValue", "==", 12, GameHour);
        var compared = Make("GetStage", "<", 0, QuestHigh) with
        {
            Type = (byte)((4 << 5) | 0x04),
            ComparisonValue = BitConverter.UInt32BitsToSingle(GameHour)
        };
        var disposition = Make("GetDisposition", ">=", 50);

        Assert.Equal(ConditionTruth.True, rules.Evaluate(hour, talk.Quests, Speaker).Truth);
        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(hour, talk.Quests, Speaker, talk).Outcome.Truth);
        Assert.Equal(ConditionTruth.True, rules.Evaluate(compared, talk.Quests, Speaker).Truth);
        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(compared, talk.Quests, Speaker, talk).Outcome.Truth);
        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(disposition, talk.Quests, Speaker).Truth);
        var (outcome, marksRefusal) = rules.Evaluate(disposition, talk.Quests, Speaker, talk);
        Assert.Equal(ConditionTruth.True, outcome.Truth);
        Assert.True(marksRefusal);
        Assert.True(rules.Evaluate(Make("HasFriendDisposition", "==", 1), talk.Quests, Speaker, talk).MarksRefusal);
        Assert.False(rules.Evaluate(Make("GetDisposition", "<", 50), talk.Quests, Speaker, talk).MarksRefusal);
    }

    /// <summary>
    ///     Fallout 3 keeps today's behavior until its own reading: its rules decide the clock global from the stored
    ///     value and report no refusal mark even when handed a New Vegas conversation state. Near miss: New Vegas's
    ///     chooser rules leaking into Fallout 3's class (Unknown, and the mark set).
    /// </summary>
    [Fact]
    public void Fallout3_is_unchanged()
    {
        var (_, state) = Setup([Info(0x10, QuestHigh)]);
        var fallout3 = state.Quests with { Game = BethesdaGame.Fallout3 };
        var hour = new DialogueCondition
        {
            Type = 0x00,
            ComparisonValue = 12,
            FunctionIndex = 0x4A,
            Parameter1 = GameHour
        };
        Assert.Equal("GetGlobalValue", ConditionFunctionTable.For(BethesdaGame.Fallout3).GetName(0x4A));
        var disposition = new DialogueCondition { Type = 3 << 5, ComparisonValue = 50, FunctionIndex = 0x4C };
        Assert.Equal("GetDisposition", ConditionFunctionTable.For(BethesdaGame.Fallout3).GetName(0x4C));

        var rules = Fallout3NewGameConditionRules.Instance;
        Assert.Equal(ConditionTruth.True, rules.Evaluate(hour, fallout3, Speaker, state).Outcome.Truth);
        Assert.False(rules.Evaluate(disposition, fallout3, Speaker, state).MarksRefusal);
        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(disposition, fallout3, Speaker, state).Outcome.Truth);
    }

    private sealed record ForeignKind : WalkKind;

    private static ResponseChoice Choose(NewVegasDialogueRules rules, NewVegasConversationState state,
        NewVegasWalkKind? kind = null)
    {
        var choice = rules.Choose(Node(Topic), state, kind ?? NewVegasWalkKind.Greeting);
        Assert.NotNull(choice);
        Assert.Equal(Enumerable.Range(1, choice.Walk.Count), choice.Walk.Select(line => line.Number));
        return choice;
    }

    private static (NewVegasDialogueRules Rules, NewVegasConversationState State) Setup(List<DialogueRecord> infos,
        DialogTopicRecord? topic = null)
    {
        return Setup(infos, [topic ?? Dial(Topic, [QuestHigh, QuestLow])]);
    }

    private static (NewVegasDialogueRules Rules, NewVegasConversationState State) Setup(List<DialogueRecord> infos,
        List<DialogTopicRecord> topics)
    {
        var records = Records(infos, topics, BethesdaGame.FalloutNewVegas);
        var rules = Assert.IsType<NewVegasDialogueRules>(
            DialogueRuleSet.For(records, DialogueSourceKind.Plugins, true));
        var state = Assert.IsType<NewVegasConversationState>(rules.NewGame(Speaker, SpeakerSource.NpcPicker));
        Assert.True(state.IsNewGame);
        return (rules, state);
    }

    private static RecordCollection Records(List<DialogueRecord> infos, List<DialogTopicRecord> topics,
        BethesdaGame game)
    {
        var all = topics.ToList();
        foreach (var extra in new[] { PreviousTopic, OtherTopic })
        {
            if (!all.Exists(topic => topic.FormId == extra))
            {
                all.Add(Dial(extra, []));
            }
        }

        return new RecordCollection
        {
            Game = game,
            Quests =
            [
                new QuestRecord { FormId = QuestHigh, Flags = 0x01, Priority = 60 },
                new QuestRecord { FormId = QuestLow, Flags = 0x01, Priority = 40 },
                new QuestRecord { FormId = StoppedQuest, Flags = 0x00, Priority = 50 }
            ],
            Globals = [new GlobalRecord { FormId = GameHour, EditorId = "GameHour", ValueType = 'f', Value = 12 }],
            DialogTopics = all,
            Dialogues = infos
        };
    }

    private static DialogTopicRecord Dial(uint formId, List<uint> quests, params DialogueInfoLink[] links) =>
        new() { FormId = formId, EditorId = "Synthetic", TopicType = 0, QuestOrder = quests, InfoLinks = [.. links] };

    private static TopicDialogueNode Node(uint topic) => new() { TopicFormId = topic };

    /// <summary>The speaker's stated disposition toward the player.</summary>
    private static ImmutableDictionary<uint, float> Disposition(float value) =>
        ImmutableDictionary<uint, float>.Empty.Add(Speaker, value);

    /// <summary>
    ///     A response of <paramref name="topic" /> in <paramref name="quest" />'s group, said by the speaker.
    /// </summary>
    private static DialogueRecord Info(uint formId, uint quest, DialogueCondition[]? conditions = null,
        byte flags1 = 0, byte flags2 = 0, uint topic = Topic)
    {
        return new DialogueRecord
        {
            FormId = formId,
            TopicFormId = topic,
            QuestFormId = quest,
            InfoFlags = flags1,
            InfoFlagsExt = flags2,
            Conditions = [Make("GetIsID", "==", 1, Speaker), .. (conditions ?? [])]
        };
    }

    /// <summary>GetStage of a running quest is 0 at a new game: "== 5" is decided False.</summary>
    private static DialogueCondition Failing() => Make("GetStage", "==", 5, QuestHigh);

    /// <summary>No plugin stores a quest variable's start value: decided by play only.</summary>
    private static DialogueCondition Undecided() => Make("GetQuestVariable", "==", 0, QuestHigh, 13);

    /// <summary>A Subject CTDA of New Vegas's table, its index checked by name first.</summary>
    private static DialogueCondition Make(string function, string comparisonOperator, float value,
        uint parameter1 = 0, uint parameter2 = 0)
    {
        var index = Indices[function];
        Assert.Equal(function, ConditionFunctionTable.For(BethesdaGame.FalloutNewVegas).GetName(index));
        var operatorBits = comparisonOperator switch
        {
            "==" => 0,
            ">" => 2,
            ">=" => 3,
            "<" => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(comparisonOperator))
        };
        return new DialogueCondition
        {
            Type = (byte)(operatorBits << 5),
            ComparisonValue = value,
            FunctionIndex = index,
            Parameter1 = parameter1,
            Parameter2 = parameter2
        };
    }

    private static string Ids(IEnumerable<WalkEntry> entries) =>
        string.Join(",", entries.Select(entry => entry.Info.FormId.ToString("X", CultureInfo.InvariantCulture)));

    private static string Verdicts(ResponseChoice choice) => string.Join(",", choice.Verdicts);
}
