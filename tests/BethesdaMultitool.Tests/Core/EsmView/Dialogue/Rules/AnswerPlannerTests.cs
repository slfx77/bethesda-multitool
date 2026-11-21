using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules.NewVegasAnswerFixtures;
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ANSWER (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.2 to 2.6): the ONE sentence, each row's verdict from the JOINED
///     result, and the walk's lines of "How the game picks", planned in Core over synthetic records with the embedded
///     English catalog (a missing key fails: the catalog returns the key itself). On the base every test fails to
///     compile (AnswerPlanner and its types do not exist); each names the near miss it fails on.
/// </summary>
public sealed class AnswerPlannerTests
{
    private static readonly int[] SecondThenFirst = [1, 0];
    private static readonly int[] OneToFour = [1, 2, 3, 4];
    private static readonly string?[] NoVerdict = [null];

    private static readonly string[] HiddenRunLines =
    [
        "In the game's order: quest by quest, highest priority first.",
        "143 responses not listed here do not pass.",
        "Response 1 passes.",
        "The game says response 1; later ones are not tried."
    ];

    /// <summary>
    ///     Doc's shape with the list in ANOTHER order than the walk (rows 0x12, 0x10, 0x11): the sentence names the
    ///     rows' numbers in the order the game tries them, and the row brought into view is the first named; row 3
    ///     (0x11) reads "whether or not" (the joined result), row 1 (0x12) "Said unless". Near misses: the walk index
    ///     ("response 0 or 2"), the walk alone ("response 2, 3 or 1"), row 3's own walk verdict ("May be said").
    /// </summary>
    [Fact]
    public void The_sentence_names_the_rows_the_split_leaves()
    {
        DialogueRecord[] infos = [F.Info(0x10, [F.Variable(13)]), F.Info(0x11, [F.Variable(13)]), F.Info(0x12)];
        var (rules, _) = F.Setup([.. infos]);
        var start = AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker);
        Assert.NotNull(start);

        var answer = Build(start, [infos[2], infos[0], infos[1]]);

        Assert.Equal("Asked this at a new game, Doc says response 2 or 1. Play decides which.", answer.Text);
        Assert.Equal(SecondThenFirst, answer.NamedRows);
        Assert.Equal(1, answer.BringIntoView);
        Assert.Equal(2, answer.MayBeSaid);
        Assert.Equal("Said unless response 2 is said first.", answer.RowVerdicts[0]);
        Assert.Equal("May be said. Play decides: the test.", answer.RowVerdicts[1]);
        Assert.Equal("Not said here, whether or not the test.", answer.RowVerdicts[2]);
        Assert.Equal("If the test holds: the game says response 2.", answer.Lines[^2].Text);
        Assert.Equal("If it does not hold: the game says response 1.", answer.Lines[^1].Text);
        Assert.Equal(
            "The app tried both outcomes of this test (ours); each is walked by the rules above.",
            answer.Lines[^1].Provenance);
        Assert.DoesNotContain(answer.Lines,
            line => line.Text.StartsWith("The game says the first", StringComparison.Ordinal));
    }

    /// <summary>
    ///     More than three responses may be said: the counted form, no row brought into view; one that is no row of
    ///     the list: "a response this list does not hold", never "1 of 1". Near misses: an "or" chain of four, "1 of 1
    ///     responses", a row brought into view for a count.
    /// </summary>
    [Fact]
    public void More_than_three_or_one_that_is_no_row_is_counted()
    {
        DialogueRecord[] drawn =
        [
            F.Info(0x21, [F.Drawn()]), F.Info(0x22, [F.Drawn()]), F.Info(0x23, [F.Drawn()]),
            F.Info(0x24, [F.Drawn()]), F.Info(0x25)
        ];
        var (rules, _) = F.Setup([.. drawn]);
        var four = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, drawn);

        Assert.Equal("Asked this at a new game, Doc says 1 of 5 responses. Play decides which.", four.Text);
        Assert.Empty(four.NamedRows);
        Assert.Null(four.BringIntoView);

        var (alone, _) = F.Setup([F.Info(0x26)]);
        var unlistedStart = AnswerPlanner.Start(alone, F.Node(), DialogueStepEntry.Picker, F.Speaker);
        Assert.NotNull(unlistedStart);
        var unlisted = Build(unlistedStart, [F.Info(0x99)]);

        Assert.Equal("Asked this at a new game, Doc says a response this list does not hold.", unlisted.Text);
        Assert.Null(unlisted.BringIntoView);
        Assert.Equal(NoVerdict, unlisted.RowVerdicts);
    }

    /// <summary>
    ///     ", or nothing" only when the walk may end with nothing passing, and the premise only for a menu topic:
    ///     GREETING reads "At a new game". Near misses: ", or nothing" on every Undetermined sentence; the premise on
    ///     the greeting.
    /// </summary>
    [Fact]
    public void Or_nothing_only_when_nothing_may_pass_and_the_premise_only_for_a_menu_topic()
    {
        var only = F.Info(0x30, [F.Drawn()], topic: F.Greeting);
        var (rules, _) = F.Setup([only], F.Greeting);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(F.Greeting), DialogueStepEntry.Picker, F.Speaker)!,
            [only]);

        Assert.Equal("At a new game, Doc says response 1, or nothing. Play decides which.", answer.Text);
    }

    /// <summary>
    ///     A failing run of responses that are no rows of the list is ONE counted line, its tooltip the reasons by
    ///     kind; then the row's own lines and the stop line; evidence read by both readers carries no suffix. Near
    ///     miss: 143 lines, or one line a response.
    /// </summary>
    [Fact]
    public void A_failing_run_of_hidden_responses_is_one_line()
    {
        var infos = Enumerable.Range(0, 143).Select(i => F.Info((uint)(0x1000 + i), [F.Failing()])).ToList();
        var said = F.Info(0x2000);
        infos.Add(said);
        var (rules, _) = F.Setup(infos);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, [said]);

        Assert.Equal(HiddenRunLines, answer.Lines.Select(line => line.Text));
        Assert.Equal(OneToFour, answer.Lines.Select(line => line.Number ?? 0));
        Assert.StartsWith("They fail: 143 on a condition. New Vegas rule 6", answer.Lines[1].Provenance,
            StringComparison.Ordinal);
        Assert.Equal("Asked this at a new game, Doc says response 1.", answer.Text);
        Assert.Equal("The game says this response here.", answer.RowVerdicts[0]);
    }

    /// <summary>
    ///     An OR group reads as its short line (its first member and "or 1 other"), through the rule set's TestWords.
    ///     Near miss: both members joined by "or".
    /// </summary>
    [Fact]
    public void An_or_group_reads_as_its_short_line()
    {
        var either = new[] { F.Drawn() with { Type = (byte)((4 << 5) | F.Or) }, F.Make("GetRandomPercent", ">", 90) };
        var info = F.Info(0x40, either);
        var (rules, _) = F.Setup([info, F.Info(0x41)]);
        var start = AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!;
        var words = F.Words(F.Records([info, F.Info(0x41)]));

        var answer = AnswerPlanner.Build(start, F.Rows([info]).Rows, "Doc",
            line => start.Rules.TestWords(line, start.Order, words), F.English());

        Assert.EndsWith(" or 1 other.", answer.RowVerdicts[0], StringComparison.Ordinal);
        Assert.StartsWith("May be said. Play decides: ", answer.RowVerdicts[0], StringComparison.Ordinal);
    }

    /// <summary>
    ///     A line decided by the Intelligence threshold (rule 5, its GMST part inferred) ends " (inferred)"; a line
    ///     read by both readers ends without one. Near miss: no suffix (a reader taking the line as read).
    /// </summary>
    [Fact]
    public void An_inferred_line_says_so_in_its_own_words()
    {
        var low = F.Info(0x50, flags2: F.LowIntelligence);
        var (rules, state) = F.Setup([low, F.Info(0x51)]);
        var bright = state with { PlayerIntelligence = 8 };
        var kind = NewVegasWalkKind.MenuWithoutPreviousTopic;
        var split = CaseSplit.Choose(rules, F.Node(), bright, kind);
        Assert.NotNull(split);
        var start = new ConversationStart(rules, bright, kind, rules.Order(F.Node())!, split, true);
        var words = F.Words(F.Records([low, F.Info(0x51)]));

        var answer = AnswerPlanner.Build(start, F.Rows([low, F.Info(0x51)]).Rows, "Doc",
            line => start.Rules.TestWords(line, start.Order, words), F.English());

        Assert.Equal("Response 1 does not pass. Does not hold: the player's Intelligence. (inferred)",
            answer.Lines[1].Text);
        Assert.Equal("Response 2 passes.", answer.Lines[2].Text);
    }

    /// <summary>
    ///     The 20-line cut: 25 failing rows, then the one that passes. Line 1, the named row's line and the stop line
    ///     are kept, the others in walk order, and "9 more lines" stands where the first cut line stood. Near miss:
    ///     the last lines cut away (no stop line), or more than 20 lines.
    /// </summary>
    [Fact]
    public void The_stop_line_survives_the_cut()
    {
        var infos = Enumerable.Range(0, 25).Select(i => F.Info((uint)(0x3000 + i), [F.Failing()])).ToList();
        infos.Add(F.Info(0x3100));
        var (rules, _) = F.Setup(infos);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, infos);

        Assert.Equal(AnswerPlanner.MaxLines, answer.Lines.Count);
        Assert.Equal("The game says response 26; later ones are not tried.", answer.Lines[^1].Text);
        Assert.Equal("Response 26 passes.", answer.Lines[^2].Text);
        Assert.Equal("9 more lines", answer.Lines[^3].Text);
        Assert.Equal("In the game's order: quest by quest, highest priority first.", answer.Lines[0].Text);
        Assert.Equal(Enumerable.Range(1, 20), answer.Lines.Select(line => line.Number ?? 0));
    }

    /// <summary>
    ///     The plan's rows judged in the conversation's state and carrying their verdicts for Copy response, the
    ///     sentence's note naming the program; no row's accessible name gains a word. Near miss: the rows' own new-game
    ///     marks kept inside a conversation.
    /// </summary>
    [Fact]
    public void A_steps_rows_and_answer_are_planned_together()
    {
        DialogueRecord[] infos = [F.Info(0x60, [F.Variable(13)]), F.Info(0x61)];
        var records = F.Records([.. infos]);
        var (rules, _) = F.Setup([.. infos]);
        var start = AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!;
        var words = F.Words(records);

        var (rows, answer) = AnswerPlanner.ForStep(start, words, when =>
            ResponseRowPlan.Build(infos, ResponseOrderSource.StoredPlugin, _ => "Doc", when, null, F.English(),
                game: BethesdaGame.FalloutNewVegas), "Doc");

        Assert.Equal(answer.RowVerdicts, rows.Rows.Select(row => row.Verdict));
        Assert.All(rows.Rows, row => Assert.Null(row.When.Mark));
        Assert.DoesNotContain(answer.RowVerdicts[0]!, rows.Rows[0].ToString(), StringComparison.Ordinal);
        Assert.StartsWith("The line above the list is the game's pick by New Vegas rules 1 to 9, read in the game's",
            answer.Note, StringComparison.Ordinal);
        Assert.EndsWith(answer.RowVerdicts[0]!, ResponseRowPlan.CopyText(rows.Rows[0], F.English()),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Fix list M4 and M5 (King Groupie 0x113646's shape): two Random responses certainly pass and a third, Random
    ///     End, joins as play decides. Every leaf of the split is a random pool, so the sentence is the pool sentence
    ///     ("picked at random"), each certain member reads as one, and the third says whose joining play decides; the
    ///     split lines say the game picks. Near misses: "Play decides which." (play blamed for the draw), "May be said.
    ///     Play decides: a test of this response." and "Said unless response 1 is said first." on a pool member.
    /// </summary>
    [Fact]
    public void A_pool_whose_members_play_decides_is_picked_at_random()
    {
        DialogueRecord[] infos =
        [
            F.Info(0x70, flags1: F.Random, topic: F.Greeting), F.Info(0x71, flags1: F.Random, topic: F.Greeting),
            F.Info(0x72, [F.Variable(7)], F.Random | F.RandomEnd, topic: F.Greeting)
        ];
        var (rules, _) = F.Setup([.. infos], F.Greeting);
        var start = AnswerPlanner.Start(rules, F.Node(F.Greeting), DialogueStepEntry.Picker, F.Speaker);
        Assert.NotNull(start);

        var answer = Build(start, infos);

        Assert.Equal("At a new game, Doc says response 1, 2 or 3, picked at random.", answer.Text);
        Assert.True(answer.PickedAtRandom);
        Assert.Equal(0, answer.BringIntoView);
        Assert.Equal("In the random pool the game picks from here.", answer.RowVerdicts[0]);
        Assert.Equal("In the random pool the game picks from here.", answer.RowVerdicts[1]);
        Assert.Equal("May join the random pool. Play decides: the test.", answer.RowVerdicts[2]);
        Assert.Equal("If the test holds: the game picks response 1, 2 or 3 at random.", answer.Lines[^2].Text);
        Assert.Equal("If it does not hold: the game picks response 1 or 2 at random.", answer.Lines[^1].Text);
    }

    /// <summary>
    ///     Fix list M4: a non-Random response after a certain pool that play decides "may end the random run": its
    ///     passing is open, and its verdict says so. Near miss: "it passes, but only ends the random run".
    /// </summary>
    [Fact]
    public void A_response_that_may_end_the_run_is_worded_as_open()
    {
        DialogueRecord[] infos = [F.Info(0x80, flags1: F.Random), F.Info(0x81, [F.Drawn()])];
        var (rules, _) = F.Setup([.. infos]);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, infos);

        Assert.Equal("Not said here: if it passes, it only ends the random run.", answer.RowVerdicts[1]);
    }

    /// <summary>
    ///     Fix list S2: a pool of one is said as one response: the plain stop line and the plain sentence. Near miss:
    ///     "The game says one of responses 1 at random."
    /// </summary>
    [Fact]
    public void A_pool_of_one_reads_as_one_response()
    {
        DialogueRecord[] infos = [F.Info(0x90, flags1: F.Random | F.RandomEnd)];
        var (rules, _) = F.Setup([.. infos]);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, infos);

        Assert.Equal("The game says response 1; later ones are not tried.", answer.Lines[^1].Text);
        Assert.Equal("Asked this at a new game, Doc says response 1.", answer.Text);
    }

    /// <summary>
    ///     Fix list M6 (Jack 0x140E6B's shape): the split supposes the FIRST open member of an OR group, and its two
    ///     lines word that member alone, while the row's own verdict words the group. Near miss: "If {first} or 1
    ///     other holds" (false when the group holds through the other member).
    /// </summary>
    [Fact]
    public void A_split_line_words_the_supposed_member_alone()
    {
        var either = new[] { F.Variable(5, "==", 0, F.Or), F.Variable(6, "==", 1) };
        var info = F.Info(0xA0, either);
        DialogueRecord[] infos = [info, F.Info(0xA1)];
        var (rules, _) = F.Setup([.. infos]);
        var start = AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!;
        var words = F.Words(F.Records([.. infos]));

        var answer = AnswerPlanner.Build(start, F.Rows(infos).Rows, "Doc",
            line => start.Rules.TestWords(line, start.Order, words), F.English());

        Assert.StartsWith("If ", answer.Lines[^2].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(" or 1 other", answer.Lines[^2].Text, StringComparison.Ordinal);
        Assert.EndsWith(" or 1 other.", answer.RowVerdicts[0], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Fix list S4 (Doc's row 2): a response the walk passes after its stop names the condition it fails. Near
    ///     miss: "Not said here. Does not hold: a test of this response."
    /// </summary>
    [Fact]
    public void A_row_after_the_stop_names_its_failing_condition()
    {
        DialogueRecord[] infos = [F.Info(0xB0), F.Info(0xB1, [F.Failing()])];
        var (rules, _) = F.Setup([.. infos]);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, infos);

        Assert.Equal("Not said here. Does not hold: the test.", answer.RowVerdicts[1]);
    }

    /// <summary>
    ///     Fix list S3 and N7: responses that are no rows are counted as others ("1 other not listed here", several
    ///     "others"), and a count prints with its group separator ("1,200"). Near misses: "1 not listed here" (read
    ///     as a row number), "1200".
    /// </summary>
    [Fact]
    public void Hidden_responses_are_others_and_counts_carry_separators()
    {
        var hidden = F.Info(0xC1, [F.Drawn()]);
        DialogueRecord[] shown = [F.Info(0xC0, [F.Drawn()]), F.Info(0xC2)];
        var (rules, _) = F.Setup([shown[0], hidden, shown[1]]);

        var answer = Build(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, shown);

        Assert.Equal("The game says the first of responses 1, 2 and 1 other not listed here that passes.",
            answer.Lines[^1].Text);

        var many = Enumerable.Range(0, 1200).Select(i => F.Info((uint)(0x5000 + i), [F.Failing()])).ToList();
        var said = F.Info(0x6000);
        many.Add(said);
        var (large, _) = F.Setup(many);
        var counted = Build(AnswerPlanner.Start(large, F.Node(), DialogueStepEntry.Picker, F.Speaker)!, [said]);

        Assert.Equal("1,200 responses not listed here do not pass.", counted.Lines[1].Text);
    }

    /// <summary>The answer over rows planned from <paramref name="shown" /> with the plain test words.</summary>
    private static AnswerPlan Build(ConversationStart start, IReadOnlyList<DialogueRecord> shown) =>
        AnswerPlanner.Build(start, F.Rows(shown).Rows, "Doc", F.PlainWords, F.English());
}
