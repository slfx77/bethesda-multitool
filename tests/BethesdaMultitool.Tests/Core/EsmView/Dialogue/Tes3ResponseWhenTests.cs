using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Slfx77.Multitool.Core.Localization;
using Xunit;
// This test namespace ends in `.Dialogue` (as in DialogueRecordDetailBuilderTes3Tests).
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI P3-1 (design 2.6, M4, S11): a Morrowind response's When lines as data, built from what its
///     INFO stores, on a synthetic load order shaped like "murder of Processus Vitellius" and the journal
///     MV_DeadTaxman (design/p3/mw-processus.txt, mw-journal-deadtaxman.txt). Every line has no state; the operator,
///     Choice and function lines say in their tooltip what is ours. Strings are the embedded English catalog.
/// </summary>
public sealed class Tes3ResponseWhenTests
{
    private const uint Murder = 0x10;
    private const uint Journal = 0x30;
    private const string FoundSeptims = "Yes, I found 200 septims on his body.";
    private const string NoLongerHave = "Yes, but I no longer have the money.";

    private static readonly string[] FilterLines =
    [
        "Race: Dark Elf",
        "Faction: Imperial Legion, rank 2",
        "Sex: Female",
        "Cell: Seyda Neen, Census and Excise Office",
        "Disposition: 30",
        "Dead count of Foryn Gilnith is above 0",
        "Count of Gold is 200 or more"
    ];

    private const string Entry40 =
        "I decided to keep the truth about the 200 gold I found on Processus Vitellius to myself.";

    /// <summary>
    ///     A journal condition reads the journal's QSTN name, the comparison in words and the entry cut at 60, with the
    ///     whole entry and the operator note in the tooltip. Near miss: the journal id when a QSTN entry exists, or an
    ///     uncut entry.
    /// </summary>
    [Fact]
    public void Journal_condition_names_the_quest_and_cuts_the_entry()
    {
        var line = Assert.Single(Describe(0x11).Lines);

        Assert.Equal("Journal The Death of a Taxman is at 40: \"" + Tes3ResponseWhen.Cut(Entry40) + "\"", line.Text);
        Assert.Equal(60, Tes3ResponseWhen.Cut(Entry40).Length);
        Assert.EndsWith("...", Tes3ResponseWhen.Cut(Entry40), StringComparison.Ordinal);
        Assert.Equal(Journal, line.Parts.Single(part => part.FormId is not null).FormId);
        Assert.StartsWith(English().GetString("Dialogue_Tes3_OperatorNote"), line.Tooltip, StringComparison.Ordinal);
        Assert.Contains(Entry40, line.Tooltip, StringComparison.Ordinal);
        Assert.Null(line.Truth);

        // P3-MINIMAL B.2: the short form names the journal and its index; the entry stays in the line and its tooltip.
        Assert.Equal("Journal The Death of a Taxman is at 40",
            string.Concat(line.ShortParts!.Select(part => part.Text)));
        Assert.Equal("Journal The Death of a Taxman is at 40", ConditionShortForm.Words(line, English()));
    }

    /// <summary>
    ///     The journal operators read by the measured table: at, at or later, past, before, at or earlier, not at; the
    ///     journal id when it has no QSTN entry. Near miss: xEdit's label for '2' (Less Than).
    /// </summary>
    [Theory]
    [InlineData("0", "Journal MV_Other is at 10")]
    [InlineData("1", "Journal MV_Other is not at 10")]
    [InlineData("2", "Journal MV_Other is past 10")]
    [InlineData("3", "Journal MV_Other is at 10 or later")]
    [InlineData("4", "Journal MV_Other is before 10")]
    [InlineData("5", "Journal MV_Other is at 10 or earlier")]
    public void Journal_operators_and_the_id_fallback(string op, string expected)
    {
        var info = Info(0x60, Murder, "x", "", "Line.", [Condition("4", "", op, "MV_Other", 10)]);

        Assert.Equal(expected, Assert.Single(Tes3ResponseWhen.Describe(info, Context()).Lines).Text);
    }

    /// <summary>
    ///     Filters are labeled pairs, names linked when they resolve (else the stored id); Dead and Item counts use the
    ///     comparison words, without "has died". Near miss: "has died", or the stored ids where a name resolves.
    /// </summary>
    [Fact]
    public void Filters_are_pairs_and_counts_use_comparison_words()
    {
        var lines = Describe(0x12).Lines;

        Assert.Equal(FilterLines, lines.Select(line => line.Text));
        Assert.Equal(0x43u, lines[0].Parts.Single(part => part.FormId is not null).FormId);
        Assert.All(lines[3].Parts, part => Assert.Null(part.FormId));
        Assert.DoesNotContain(lines, line => line.Text.Contains("has died", StringComparison.Ordinal));
        Assert.All(lines, line => Assert.Null(line.Truth));
    }

    /// <summary>
    ///     Choice = 1 lists every text the topic's INFOs offer for 1 (two differ here, as rows 10 and 11 of the
    ///     measured topic), an unresolved number reads "Choice 4"; Not ID stays raw; a function reads xEdit's name and
    ///     says so. Near miss: the first text only (M4), or "Function Talked To PC = 0".
    /// </summary>
    [Fact]
    public void Choice_raw_and_function_lines()
    {
        var lines = Describe(0x13).Lines;

        Assert.Equal("Choice 1: \"" + FoundSeptims + "\" or \"" + NoLongerHave + "\"", lines[0].Text);
        Assert.Contains(English().Format("Dialogue_Tes3_ChoiceNote", "1"), lines[0].Tooltip, StringComparison.Ordinal);
        Assert.Equal("Choice 4", lines[1].Text);
        Assert.True(lines[2].Parts.All(part => part.Raw));
        Assert.Equal("Talked To PC is 0", lines[3].Text);
        Assert.True(lines[0].IsChoice);
        Assert.True(lines[1].IsChoice);
        Assert.False(lines[3].IsChoice);
        Assert.Contains(English().GetString("Dialogue_Tes3_FunctionNote"), lines[3].Tooltip,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A speaker rank stored without a faction (9 INFOs of Morrowind.esm) is said as a pair, not dropped (the
    ///     review's S4). Near miss: the rank silently missing.
    /// </summary>
    [Fact]
    public void A_rank_without_a_faction_is_said()
    {
        Assert.Equal("Rank: 3", Assert.Single(Describe(0x15).Lines).Text);
    }

    /// <summary>
    ///     A journal topic's own row keeps its index ("Entry 40") and its quest flags in xEdit's words with a tooltip.
    ///     Near miss: the index read as a disposition.
    /// </summary>
    [Fact]
    public void Journal_rows_keep_their_index_and_flags()
    {
        var named = Describe(0x31).Lines;
        var entry = Describe(0x32).Lines;

        Assert.Equal("Entry 0", named[0].Text);
        Assert.Equal("Names the quest", named[1].Text);
        Assert.Equal(English().GetString("Dialogue_XEditLabelNote"), named[1].Tooltip);
        Assert.Equal("Entry 40", Assert.Single(entry).Text);
    }

    /// <summary>
    ///     DialogueResponseWhen routes a Morrowind INFO here only when the context carries Morrowind's dialogue (the
    ///     Dialogue tab); the CLI's context (none) keeps None, so `dialogue topic` is unchanged (S8). Near miss: None
    ///     in the tab, or lines in the CLI.
    /// </summary>
    [Fact]
    public void Routing_through_DialogueResponseWhen()
    {
        var records = Records();
        var info = records.Dialogues.Single(entry => entry.FormId == 0x12);
        var strings = English();

        var tab = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), strings,
            Tes3DialogueContext.For(records));
        var cli = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), strings);

        Assert.Equal(7, DialogueResponseWhen.Describe(info, tab).Lines.Count);
        Assert.Same(ResponseWhen.None, DialogueResponseWhen.Describe(info, cli));
        Assert.Same(ResponseWhen.None, Tes3ResponseWhen.Describe(new DialogueRecord { FormId = 1 }, Context()));
    }

    private static ResponseWhen Describe(uint formId)
    {
        var records = Records();
        return Tes3ResponseWhen.Describe(records.Dialogues.Single(info => info.FormId == formId),
            new Tes3WhenContext(Tes3DialogueContext.For(records), English()));
    }

    private static Tes3WhenContext Context() => new(Tes3DialogueContext.For(Records()), English());

    private static RecordCollection Records() =>
        new()
        {
            IsTes3 = true,
            GenericRecords =
            [
                Record("NPC_", 0x40, "foryn gilnith", "Foryn Gilnith"),
                Record("FACT", 0x41, "Imperial Legion", "Imperial Legion"),
                Record("MISC", 0x42, "Gold_001", "Gold"),
                Record("RACE", 0x43, "Dark Elf", "Dark Elf")
            ],
            DialogTopics =
            [
                Tes3DialogueFixtures.Topic(Murder, "murder of Processus Vitellius"),
                Tes3DialogueFixtures.Topic(Journal, "MV_DeadTaxman", Tes3DialogType.Journal)
            ],
            Dialogues =
            [
                JournalInfo(0x31, "j0", "", 0, "The Death of a Taxman", questNamed: true),
                JournalInfo(0x32, "j40", "j0", 40, Entry40, questNamed: null),
                Info(0x11, Murder, "1", "", "Quite a shame.", [Condition("4", "", "0", "MV_DeadTaxman", 40)],
                    new Tes3InfoChoice { Number = 1, Text = FoundSeptims }),
                Tes3DialogueFixtures.Info(0x12, Murder, new Tes3InfoDetail
                {
                    Id = "2",
                    PreviousId = "1",
                    Response = "Hope you'll bring that murderer to justice soon.",
                    Race = "Dark Elf",
                    Faction = "Imperial Legion",
                    SpeakerRank = 2,
                    Sex = 1,
                    Cell = "Seyda Neen, Census and Excise Office",
                    DispositionOrIndex = 30,
                    Conditions =
                    [
                        Condition("6", "", "2", "foryn gilnith", 0),
                        Condition("5", "", "3", "Gold_001", 200)
                    ]
                }),
                Info(0x13, Murder, "3", "2", "You did?",
                [
                    Tes3DialogueFixtures.ChoiceCondition(1),
                    Tes3DialogueFixtures.ChoiceCondition(4),
                    Condition("7", "X", "0", "socucius ergalla", 0),
                    Condition("1", "63", "0", "", 0)
                ]),
                Info(0x14, Murder, "4", "3", "Hmm.", [], new Tes3InfoChoice { Number = 1, Text = NoLongerHave }),
                Tes3DialogueFixtures.Info(0x15, Murder, new Tes3InfoDetail
                {
                    Id = "5",
                    PreviousId = "4",
                    Response = "A rank without a faction.",
                    SpeakerRank = 3
                })
            ]
        };

    private static GenericEsmRecord Record(string type, uint formId, string editorId, string name) =>
        new()
        {
            FormId = formId,
            RecordType = type,
            EditorId = editorId,
            FullName = name,
            Tes3 = Tes3RecordData.Empty
        };

    private static DialogueRecord JournalInfo(uint formId, string id, string previous, int index, string text,
        bool? questNamed) =>
        Tes3DialogueFixtures.Info(formId, Journal, new Tes3InfoDetail
        {
            Id = id,
            PreviousId = previous,
            DialogType = Tes3DialogType.Journal,
            DispositionOrIndex = index,
            Response = text,
            QuestNamed = questNamed
        });

    private static DialogueRecord Info(uint formId, uint topic, string id, string previous, string text,
        Tes3InfoCondition[] conditions, params Tes3InfoChoice[] choices) =>
        Tes3DialogueFixtures.Info(formId, topic, new Tes3InfoDetail
        {
            Id = id,
            PreviousId = previous,
            Response = text,
            Conditions = conditions,
            Choices = choices
        });

    private static Tes3InfoCondition Condition(string type, string function, string op, string variable,
        int value) =>
        new()
        {
            Stored = "0" + type + (function.Length == 0 ? "X" : function) + op + variable,
            TypeCode = type,
            FunctionCode = function,
            OperatorCode = op,
            Variable = variable,
            IntValue = value
        };

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
