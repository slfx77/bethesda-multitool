using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-MW (DIALOGUE-STORY-ORDER M.2, D.2): Morrowind's story key, the earliest entry of the slice's most tested
///     journal at which a response's Journal filters can hold, with the operators '0' to '5' as Morrowind rule 9 reads
///     them (=, !=, &gt;, &gt;=, &lt;, &lt;=) and the journal's entries plus 0 as the scale. Every case fails on
///     today's code (Tes3JournalKey does not exist) and states its near miss.
/// </summary>
public sealed class Tes3JournalKeyTests
{
    private const string Journal = "A1_Test";
    private static readonly int[] Entries = [10, 50, 60, 100];
    private static readonly int[] TreeEntries = [10, 20];

    /// <summary>"Journal &gt;= 50": key 50. Near miss: 0 (the operator read as an upper bound) or 60.</summary>
    [Fact]
    public void At_or_later_gives_that_entry()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Key, 50), Key(Filter("3", 50)));
    }

    /// <summary>"Journal &lt; 50": an upper bound only, key 0 (Upper). Near miss: 50, or no key.</summary>
    [Fact]
    public void Before_is_an_upper_bound_with_key_zero()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Upper, 0), Key(Filter("4", 50)));
    }

    /// <summary>"Journal == 60": key 60; "== 55", no such entry: Impossible. Near miss: 55's next entry, 60.</summary>
    [Fact]
    public void At_is_exact()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Key, 60), Key(Filter("0", 60)));
        Assert.Equal(new StageKey(StageKeyStatus.Impossible, null), Key(Filter("0", 55)));
    }

    /// <summary>
    ///     Operator '2' is "greater than" (Morrowind rule 9): "&gt; 50" gives 60. Near miss: '2' read as "less than",
    ///     which gives Upper 0.
    /// </summary>
    [Fact]
    public void Operator_two_is_greater_than()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Key, 60), Key(Filter("2", 50)));
    }

    /// <summary>
    ///     Two filters on the journal are a hard AND (rule 9): "&gt;= 20" and "&lt; 60" leave 50. Near miss: the
    ///     union's smallest, 0.
    /// </summary>
    [Fact]
    public void Two_filters_intersect()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Key, 50), Key(Filter("3", 20), Filter("4", 60)));
    }

    /// <summary>
    ///     Only a type '4' filter on the journal counts: another journal, a function of type '1' on the same name, an
    ///     FLTV value and an operator character outside '0' to '5' give no key. Near miss: any of them read as the
    ///     journal's filter (key 50).
    /// </summary>
    [Fact]
    public void Other_conditions_give_no_key()
    {
        Assert.Equal(StageKey.NoKey, Key(Filter("3", 50, journal: "A1_Other")));
        Assert.Equal(StageKey.NoKey, Key(Filter("3", 50) with { TypeCode = "1" }));
        Assert.Equal(StageKey.NoKey, Key(Filter("3", 50) with { IntValue = null, FloatValue = 50 }));
        Assert.Equal(StageKey.NoKey, Key(Filter("6", 50)));
        Assert.Equal(StageKey.NoKey, Tes3JournalKey.For(Info(Filter("3", 50)), Journal, null));
    }

    /// <summary>
    ///     The journal tested most in the slice, each response counted once per journal; a tie goes to the journal the
    ///     earliest response tests: B (responses 1 and 2) and A (2 and 3) tie at two, B is tested first. Near miss:
    ///     the name's order, A.
    /// </summary>
    [Fact]
    public void The_most_tested_journal_breaks_a_tie_by_the_first_response()
    {
        DialogueRecord[] slice =
        [
            Info(Filter("3", 10, journal: "B_Journal")),
            Info(Filter("3", 10, journal: "A_Journal"), Filter("4", 50, journal: "b_journal")),
            Info(Filter("3", 10, journal: "A_Journal"))
        ];

        Assert.Equal("b_journal", Tes3JournalKey.MostTested(slice));
        Assert.Null(Tes3JournalKey.MostTested([Info()]));
    }

    /// <summary>
    ///     The scales read a Journal topic's entry indexes from the tree the tab shows, by its name with case ignored;
    ///     a topic of another kind is not a journal. Near miss: null for "a1_test", or the regular topic's indexes.
    /// </summary>
    [Fact]
    public void The_scales_read_the_journal_topics_of_the_tree()
    {
        var tree = new DialogueTreeResult
        {
            OrphanTopics = [Topic(Journal, Tes3DialogType.Journal, 10, 20), Topic("A1_Topic", null, 30)]
        };

        var scales = QuestStageScales.Read(new(), tree);

        Assert.Equal(TreeEntries, scales.ForJournal("a1_test"));
        Assert.Null(scales.ForJournal("A1_Topic"));
        Assert.Null(scales.ForJournal(null));
    }

    private static StageKey Key(params Tes3InfoCondition[] conditions) =>
        Tes3JournalKey.For(Info(conditions), Journal.ToLowerInvariant(), Entries);

    private static Tes3InfoCondition Filter(string op, int value, string journal = Journal) =>
        new()
        {
            Stored = "04JX" + op + journal,
            TypeCode = "4",
            FunctionCode = "JX",
            OperatorCode = op,
            Variable = journal,
            IntValue = value
        };

    private static DialogueRecord Info(params Tes3InfoCondition[] conditions) =>
        new() { FormId = 1, Tes3 = new Tes3InfoDetail { Conditions = conditions } };

    private static TopicDialogueNode Topic(string name, Tes3DialogType? type, params int[] indexes) =>
        new()
        {
            Topic = new DialogTopicRecord { FormId = 0x100, EditorId = name, Tes3DialogType = type },
            TopicFormId = 0x100,
            TopicName = name,
            InfoChain =
            [
                .. indexes.Select(index => new InfoDialogueNode
                {
                    Info = new DialogueRecord { Tes3 = new Tes3InfoDetail { DispositionOrIndex = index } }
                })
            ]
        };
}
