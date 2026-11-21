using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Slfx77.Multitool.Core.Localization;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name.
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI P3-MINIMAL B.2 and B.3: the short condition line, our mechanical rule (the line the fewest
///     shown rows hold, ties to the first stored; an OR group by its first member; a Morrowind journal line without its
///     entry), on the real rows the design lists (B.5): Oblivion's Heirloom, Morrowind's "murder of Processus
///     Vitellius" (design/p3/mw-processus.txt), New Vegas's Hard Luck Blues GREETING and Skyrim's "There's a ghost
///     haunting you." (both seen in the 2026-11-16 looks). Each would fail on a first-line rule, a mark on the line
///     (R2-4: no collapsed row and no header shows a mark) or a dropped count. Strings are the embedded English
///     catalog (a missing key fails: the catalog returns the key).
/// </summary>
public sealed class ConditionShortFormTests
{
    private const uint Murder = 0x10;
    private const uint Journal = 0x30;
    private const uint FlagonQuest = 0x00002E60;
    private const uint Newheim = 0x00035740;

    private const string Entry40 =
        "I decided to keep the truth about the 200 gold I found on Processus Vitellius to myself.";

    private static readonly ConditionLine FlagonRunning =
        new([new PhrasePart("Newheim's Flagon", FlagonQuest), new PhrasePart(" is running")], ConditionTruth.False);

    private static readonly ConditionLine ScriptOne = new([new PhrasePart("GetIsID(1) == 0", Raw: true)], null);
    private static readonly ConditionLine ScriptTwo = new([new PhrasePart("GetDead(0) == 0", Raw: true)], null);

    /// <summary>
    ///     Heirloom (B.5): the header names the first phrased shared line and says no mark (R2-4: the shared mark is
    ///     said in the count's Info note and the opened row's When); rows 2 and 3 name their first stored line (all
    ///     lines are held by one row: a tie). Near miss: the shared gate repeated on every row, or the header named
    ///     "Not said at a new game, Every response: ..." as before R2-4.
    /// </summary>
    [Fact]
    public void Heirloom_rows_and_its_header()
    {
        var notSaid = new ResponseWhen([], NewGameMark.NotSaid, "Not said at a new game", "reason", "meaning",
            "assumption");
        var whens = new Dictionary<uint, ResponseWhen>
        {
            [1] = notSaid with
            {
                Lines = [FlagonRunning, ScriptOne, ScriptTwo, Line("Listener's count of " +
                "Newheim's Heirloom is 95", ConditionTruth.Unknown)]
            },
            [2] = notSaid with
            {
                Lines = [FlagonRunning, ScriptOne, ScriptTwo,
                Line("Stage of Newheim's Flagon is 33", ConditionTruth.False),
                Line("Listener's count of Newheim's Heirloom is above 0", ConditionTruth.Unknown)]
            },
            [3] = notSaid with
            {
                Lines = [FlagonRunning, ScriptOne, ScriptTwo,
                Line("Stage of Newheim's Flagon is 0", ConditionTruth.True),
                Line("Stage of Den of Thieves is below 100", ConditionTruth.True),
                Line("Stage of Den of Thieves is 24 or more", ConditionTruth.False)]
            }
        };

        var plan = ResponseRowPlan.Build([Info(1), Info(2), Info(3)], ResponseOrderSource.StoredPlugin, Name,
            info => whens[info.FormId], null, English());

        var header = Assert.IsType<ShortWhen>(plan.SharedShort);
        Assert.Equal("Every response: Newheim's Flagon is running and 2 more", header.Text);
        Assert.Equal("Every response: Newheim's Flagon is running", header.Head);
        Assert.Equal(" and 2 more", header.Tail);
        Assert.Equal("Every response: Newheim's Flagon is running and 2 more", header.Name);
        Assert.Equal("Listener's count of Newheim's Heirloom is 95", plan.Rows[0].Short?.Text);
        Assert.Equal("Stage of Newheim's Flagon is 33 and 1 more", plan.Rows[1].Short?.Text);
        Assert.Equal("Stage of Newheim's Flagon is 0 and 2 more", plan.Rows[2].Short?.Text);
        Assert.Equal("When: Stage of Newheim's Flagon is 0 and 2 more", plan.Rows[2].Short?.Name);
    }

    /// <summary>
    ///     Processus rows 1 to 4 (B.5) through Tes3ResponseWhen on records with the stored SCVR fields, with rows 14
    ///     and 19, which also hold "at 48 or later": row 1 drops its journal entry (the tooltip keeps it), row 2 tells
    ///     itself from row 1 (the same words), row 4 names "before 85", not its first line. Near miss: a first-line
    ///     rule ("Journal MV_DeadTaxman is at 48 or later and 2 more"), or the entry text in the short line.
    /// </summary>
    [Fact]
    public void Processus_rows_name_the_line_that_tells_them_apart()
    {
        var records = Tes3Records();
        var context = new Tes3WhenContext(Tes3DialogueContext.For(records), English());
        var whens = records.Dialogues.Where(info => info.TopicFormId == Murder)
            .Select(info => Tes3ResponseWhen.Describe(info, context)).ToList();
        var counts = ConditionShortForm.Counts(whens);

        var shorts = whens.Take(4).Select(when => ConditionShortForm.For(when, counts, English())).ToList();

        Assert.Equal("Journal MV_DeadTaxman is at 40", shorts[0]?.Text);
        var tooltip = shorts[0]?.Tooltip;
        Assert.NotNull(tooltip);
        Assert.Contains(Entry40, tooltip, StringComparison.Ordinal);
        Assert.Equal("Journal MV_DeadTaxman is at 100 or later", shorts[1]?.Text);
        Assert.Equal("Dead count of Foryn Gilnith is above 0 and 2 more", shorts[2]?.Text);
        Assert.Equal("Journal MV_DeadTaxman is before 85 and 2 more", shorts[3]?.Text);
        Assert.Equal(3, counts[ResponseListLayout.LineKey(whens[3].Lines[0])]);
    }

    /// <summary>
    ///     New Vegas, Hard Luck Blues GREETING rows 3 to 16 (B.5): row 10 names its variable line (held by 4 rows),
    ///     rows 6 to 9 the variable's other value, rows 14 to 16 "VStoryHouseState is 62". The marks differ (Said,
    ///     Depends on play, Not said), and still no collapsed row's line says one (R2-4: the opened row's When does):
    ///     row 10 is named "When: Variable ...". Near misses: "Speaker is not Horowitz and 3 more" on the eleven rows 6
    ///     to 16, a first-line rule's line; "Depends on play, When: Variable ..." (HEAD before R2-4, the mark leading
    ///     the line).
    /// </summary>
    [Fact]
    public void Hard_luck_blues_rows_six_to_sixteen_differ()
    {
        var gate = Line("Hard Luck Blues is running", ConditionTruth.True);
        var notHorowitz = Line("Speaker is not Horowitz", ConditionTruth.Unknown);
        var inVault = Line("Speaker is in Vault 34 Dwellers", ConditionTruth.Unknown);
        var not62 = Line("VStoryHouseState is not 62", ConditionTruth.True);
        var is62 = Line("VStoryHouseState is 62", ConditionTruth.False);
        var is1 = Line("Variable bHorowitzTalksVault34 of Hard Luck Blues is 1", ConditionTruth.Unknown);
        var not1 = Line("Variable bHorowitzTalksVault34 of Hard Luck Blues is not 1", ConditionTruth.Unknown);
        var said = new ResponseWhen([], NewGameMark.Said, "Said at a new game", "all hold", "meaning", "assumption");
        var depends = new ResponseWhen([], NewGameMark.DependsOnPlay, "Depends on play", "play", "meaning",
            "assumption");
        var notSaid = new ResponseWhen([], NewGameMark.NotSaid, "Not said at a new game", "false", "meaning",
            "assumption");
        ResponseWhen WhenOf(uint row) => row switch
        {
            <= 5 => said with { Lines = [gate, not62] },
            <= 9 => depends with { Lines = [gate, notHorowitz, inVault, not62, not1] },
            <= 13 => depends with { Lines = [gate, notHorowitz, inVault, not62, is1] },
            _ => notSaid with { Lines = [gate, notHorowitz, inVault, is62] }
        };
        uint[] numbers = [3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];

        var plan = ResponseRowPlan.Build(numbers.Select(Info).ToList(), ResponseOrderSource.StoredPlugin, Name,
            info => WhenOf(info.FormId), null, English());
        ShortWhen? Of(uint row) => plan.Rows[Array.IndexOf(numbers, row)].Short;

        Assert.Equal("Variable bHorowitzTalksVault34 of Hard Luck Blues is 1 and 3 more", Of(10)?.Text);
        Assert.Equal("Variable bHorowitzTalksVault34 of Hard Luck Blues is not 1 and 3 more", Of(6)?.Text);
        Assert.Equal("VStoryHouseState is 62 and 2 more", Of(14)?.Text);
        Assert.Equal("VStoryHouseState is not 62", Of(3)?.Text);
        Assert.All(plan.Rows, row => Assert.DoesNotContain("Horowitz and", row.Short?.Text ?? "",
            StringComparison.Ordinal));
        Assert.Equal("Every response: Hard Luck Blues is running", plan.SharedShort?.Text);
        Assert.Equal("When: Variable bHorowitzTalksVault34 of Hard Luck Blues is 1 and 3 more", Of(10)?.Name);
        Assert.All(plan.Rows, row =>
        {
            var spoken = row.Short?.Name ?? "";
            Assert.StartsWith("When: ", spoken, StringComparison.Ordinal);
            Assert.DoesNotContain("new game", spoken, StringComparison.Ordinal);
            Assert.DoesNotContain("Depends on play", spoken, StringComparison.Ordinal);
            Assert.DoesNotContain("Depends on play", row.ToString(), StringComparison.Ordinal);
        });
        Assert.Equal("Depends on play", plan.Rows[Array.IndexOf(numbers, 10u)].MarkText);
    }

    /// <summary>
    ///     Skyrim's ghost topic rows 1 and 2 (B.5), through the real Build (the review): the two lines every row stores
    ///     (GetVMQuestVariable, GetIsAliasRef) are shared and, being in script terms, draw no header line (R1); each
    ///     row's only phrased line is an OR group, named by its first stored member and "or 7 others" / "or 1 other";
    ///     its three own lines in script terms are counted. Near miss: the whole OR group of eight voices, the script
    ///     lines left out of the count, the shared lines counted on each row, or "Every response: 2 conditions in
    ///     script terms".
    /// </summary>
    [Fact]
    public void Skyrim_or_groups_read_their_first_member_and_script_lines_count()
    {
        ConditionLine[] shared =
        [
            Script("GetVMQuestVariable(WIKill02, \"::pGhostState_var\") >= 2"),
            Script("GetIsAliasRef(2) == 1")
        ];
        var commoner = new ConditionLine([new PhrasePart("Speaker's voice is MaleCommoner or Speaker's voice is " +
            "MaleCommonerAccented or ...")], null)
        {
            Alternatives = 8,
            ShortParts = [new PhrasePart("Speaker's voice is MaleCommoner")]
        };
        var child = new ConditionLine([new PhrasePart("Speaker's voice is MaleChild or Speaker's voice is " +
            "FemaleChild")], null)
        {
            Alternatives = 2,
            ShortParts = [new PhrasePart("Speaker's voice is MaleChild")]
        };
        var whens = new Dictionary<uint, ResponseWhen>
        {
            [1] = new([.. shared, Script("HasAssociationType(ParentChild) == 1"),
                Script("HasParentRelationship(2) == 1"), Script("GetIsSex(1) == 1"), commoner], null, null, null,
                null, null),
            [2] = new([.. shared, Script("HasAssociationType(Sibling) == 1"),
                Script("HasParentRelationship(1) == 1"), Script("GetIsSex(0) == 1"), child], null, null, null,
                null, null)
        };

        var plan = ResponseRowPlan.Build([Info(1), Info(2)], ResponseOrderSource.StoredPlugin, Name,
            info => whens[info.FormId], null, English());

        Assert.Equal(2, plan.SharedLines.Count);
        Assert.Null(plan.SharedShort);
        Assert.Equal("Speaker's voice is MaleCommoner or 7 others and 3 more", plan.Rows[0].Short?.Text);
        Assert.Equal("Speaker's voice is MaleChild or 1 other and 3 more", plan.Rows[1].Short?.Text);
    }

    /// <summary>
    ///     R1: a row whose own conditions are all in script terms has no short line (one that names no condition in
    ///     words says nothing), the header draws none for shared lines all in script terms, and the plan's Info note
    ///     still says once that such rows may have conditions; a shared mark alone is said as "Every response: not
    ///     said at a new game", in words only. Near miss: "3 conditions in script terms" on a row, an empty line drawn,
    ///     a line named with its mark ("Depends on play, When: ...", HEAD before R2-4).
    /// </summary>
    [Fact]
    public void Script_only_rows_draw_no_short_line()
    {
        var strings = English();
        var scriptOnly = new ResponseWhen([ScriptOne, ScriptTwo, ScriptOne with { Truth = ConditionTruth.True }],
            NewGameMark.DependsOnPlay, "Depends on play", "r", "m", "a");
        var counts = ConditionShortForm.Counts([scriptOnly]);
        var notSaid = new ResponseWhen([], NewGameMark.NotSaid, "Not said at a new game", "r", "m", "a");
        var phrased = Line("Stage of Newheim's Flagon is 0", ConditionTruth.True);

        Assert.Null(ConditionShortForm.For(scriptOnly, counts, strings));
        Assert.Null(ConditionShortForm.For(ResponseWhen.None, counts, strings));
        Assert.Equal("When: Stage of Newheim's Flagon is 0 and 1 more",
            ConditionShortForm.For(scriptOnly with { Lines = [ScriptOne, phrased] }, counts, strings)?.Name);
        Assert.Null(ConditionShortForm.ForShared([ScriptOne, ScriptTwo], null, strings));
        Assert.Equal("Every response: not said at a new game",
            ConditionShortForm.ForShared([ScriptOne, ScriptTwo], notSaid, strings)?.Text);
        var shared = ConditionShortForm.ForShared([], notSaid, strings);
        Assert.Equal("Every response: not said at a new game", shared?.Text);
        Assert.Equal("Every response: not said at a new game", shared?.Name);
        Assert.Null(ConditionShortForm.ForShared([], null, strings));

        var plan = ResponseRowPlan.Build([Info(1), Info(2)], ResponseOrderSource.StoredPlugin, Name,
            info => info.FormId == 1 ? scriptOnly : scriptOnly with
            {
                Mark = NewGameMark.Said,
                MarkText = "Said",
                Reason = "all",
                Lines = [ScriptTwo]
            }, null, strings);
        Assert.All(plan.Rows, row => Assert.Null(row.Short));
        Assert.True(plan.Rows[0].ShowMark);
        Assert.Equal(strings.GetString("Dialogue_Short_Note"), plan.InfoNote);
    }

    /// <summary>
    ///     An OR group's line keeps its member count and its first stored member's phrase (DialogueResponseWhen), so
    ///     the short form says "Stage of Newheim's Flagon is 10 or 1 other". Near miss: the group's whole text, or the
    ///     group read as one condition.
    /// </summary>
    [Fact]
    public void An_or_group_line_keeps_its_first_member()
    {
        var resolver = new FormIdResolver([], new Dictionary<uint, string>
        {
            [FlagonQuest] = "Newheim's Flagon",
            [Newheim] = "Newheim the Portly"
        });
        var context = new ResponseWhenContext(BethesdaGame.Oblivion, resolver,
            ConditionDisplayContext.ForResolver(resolver, BethesdaGame.Oblivion), English(), null, null);
        var info = new DialogueRecord
        {
            FormId = 0x2E91,
            SpeakerFormId = Newheim,
            Conditions =
            [
                NewGameConditionRulesTests.Make(BethesdaGame.Oblivion, "GetStage", "==", 10, FlagonQuest,
                    flags: 0x01),
                NewGameConditionRulesTests.Make(BethesdaGame.Oblivion, "GetIsID", "==", 1, Newheim)
            ]
        };

        var line = Assert.Single(DialogueResponseWhen.Describe(info, context).Lines);

        Assert.Equal(2, line.Alternatives);
        Assert.Equal("Stage of Newheim's Flagon is 10", string.Concat(line.ShortParts!.Select(part => part.Text)));
        Assert.Equal("Stage of Newheim's Flagon is 10 or 1 other", ConditionShortForm.Words(line, English()));
    }

    private static ConditionLine Line(string text, ConditionTruth truth) => new([new PhrasePart(text)], truth);

    private static ConditionLine Script(string text) => new([new PhrasePart(text, Raw: true)], null);

    private static DialogueRecord Info(uint formId) =>
        new()
        {
            FormId = formId,
            SpeakerFormId = 9,
            Responses = [new DialogueResponse { Text = string.Create(CultureInfo.InvariantCulture, $"Line {formId}") }]
        };

    private static string Name(uint? formId) => string.Create(CultureInfo.InvariantCulture, $"Speaker {formId}");

    /// <summary>
    ///     Processus rows 1 to 4, 14 and 19 as mw-processus.txt stores their SCVR conditions (19's script-term pair
    ///     left out), and the journal MV_DeadTaxman without a QSTN entry (it is named by its id), entry 40 stored.
    /// </summary>
    private static RecordCollection Tes3Records() =>
        new()
        {
            IsTes3 = true,
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = 0x40,
                    RecordType = "NPC_",
                    EditorId = "foryn gilnith",
                    FullName = "Foryn Gilnith",
                    Tes3 = Tes3RecordData.Empty
                }
            ],
            DialogTopics =
            [
                Tes3DialogueFixtures.Topic(Murder, "murder of Processus Vitellius"),
                Tes3DialogueFixtures.Topic(Journal, "MV_DeadTaxman", Tes3DialogType.Journal)
            ],
            Dialogues =
            [
                Tes3DialogueFixtures.Info(0x31, Journal, new Tes3InfoDetail
                {
                    Id = "j0", PreviousId = "", DialogType = Tes3DialogType.Journal, DispositionOrIndex = 0,
                    Response = "The Death of a Taxman"
                }),
                Tes3DialogueFixtures.Info(0x32, Journal, new Tes3InfoDetail
                {
                    Id = "j40", PreviousId = "j0", DialogType = Tes3DialogType.Journal, DispositionOrIndex = 40,
                    Response = Entry40
                }),
                Murdered(0x11, "1", "", [Scvr("4", "0", "MV_DeadTaxman", 40)]),
                Murdered(0x12, "2", "1", [Scvr("4", "3", "MV_DeadTaxman", 100)]),
                Murdered(0x13, "3", "2",
                [
                    Scvr("6", "2", "foryn gilnith", 0), Scvr("4", "3", "MV_DeadTaxman", 70),
                    Scvr("4", "4", "MV_DeadTaxman", 100)
                ]),
                Murdered(0x14, "4", "3",
                [
                    Scvr("4", "3", "MV_DeadTaxman", 48), Scvr("4", "4", "MV_DeadTaxman", 85),
                    Scvr("6", "0", "foryn gilnith", 0)
                ]),
                Murdered(0x15, "14", "4", [Scvr("4", "3", "MV_DeadTaxman", 48), Scvr("4", "5", "MV_DeadTaxman", 50)]),
                Murdered(0x16, "19", "14", [Scvr("4", "3", "MV_DeadTaxman", 48), Scvr("4", "5", "MV_DeadTaxman", 70)])
            ]
        };

    private static DialogueRecord Murdered(uint formId, string id, string previous, Tes3InfoCondition[] conditions) =>
        Tes3DialogueFixtures.Info(formId, Murder, new Tes3InfoDetail
        {
            Id = id,
            PreviousId = previous,
            Response = "Line " + id,
            Conditions = conditions
        });

    private static Tes3InfoCondition Scvr(string type, string op, string variable, int value) =>
        new()
        {
            Stored = "0" + type + "X" + op + variable,
            TypeCode = type,
            FunctionCode = "",
            OperatorCode = op,
            Variable = variable,
            IntValue = value
        };

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
