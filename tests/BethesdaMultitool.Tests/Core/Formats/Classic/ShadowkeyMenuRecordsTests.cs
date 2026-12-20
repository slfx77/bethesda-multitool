using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks on the Shadowkey menu records (<c>SMNU</c>): hand-built script files in a temporary application
///     directory, read through <see cref="ShadowkeyRecordSource.Populate" /> over a <see cref="LooseFileSystem" /> (a
///     0-byte <c>models.idx</c> lets the source find its root, the fixture string table is <c>stringtable.eng</c>), and the
///     total bound and the naming rule through the builds over a <see cref="MemoryGameFileSystem" />. Every fixture is an
///     invented literal (no retail script, nor its shape); every expected value is the fixture's own, counted by hand.
///     Lines count CR LF, LF and a lone CR each as one line end.
/// </summary>
public sealed class ShadowkeyMenuRecordsTests : IDisposable
{
    private const string NotKept =
        "(not kept: the menu records' 8388608-character budget is spent; the script record holds the source)";

    private const int FieldBudget = 65536;

    /// <summary>Each Shadowkey record type's one FormID domain, written out here and not read from the source.</summary>
    private static readonly Dictionary<string, byte> ExpectedDomains = new(StringComparer.Ordinal)
    {
        ["SZON"] = 0x48,
        ["SENT"] = 0x49,
        ["STRG"] = 0x4A,
        ["SSUR"] = 0x4A,
        ["SMSH"] = 0x4B,
        ["SSPR"] = 0x4B,
        ["STXT"] = 0x78,
        ["SSIM"] = 0x76,
        ["SMNU"] = 0x77
    };

    /// <summary>The Talk fixture: two methods, nested if and else blocks, items and an assignment (28 lines, LF).</summary>
    private static readonly string[] TalkLines =
    [
        "{",
        " Talk[ (p)",
        " {",
        "  if(Level.saved_Gate = 2)",
        "  {",
        "   AddStaticItem(40);",
        "   AddMenuItem(41, \"Leave\");",
        "  }",
        "  else",
        "  {",
        "   if(GetPlayer().QuestSolved(9))",
        "   {",
        "    ClearMenu();",
        "    AddStaticItem(42);",
        "    AddMenuItem(45, \"Quit\");",
        "   }",
        "   else",
        "   {",
        "    ClearMenu();",
        "    AddStaticItem(43);",
        "    AddMenuItem(44, \"Leave\");",
        "    GetPlayer().SetQuestSolved(9);",
        "    n = 1;",
        "   }",
        "  }",
        " } ]",
        " Leave[ () { Quit(); } ]",
        "}"
    ];

    private static readonly string[] TalkRecordLines =
    [
        "Talk (line 2), 3 variants:",
        "  1, line 5: when level saved_Gate = 2; no ClearMenu before",
        "    \"Gate shut.\"",
        "    > \"Leave.\" -> Leave",
        "  2, line 12: when level saved_Gate != 2 and quest 9 solved",
        "    \"Done.\"",
        "    > \"Bye.\" -> \"Quit\" (menu method: closes this menu)",
        "  3, line 18: when level saved_Gate != 2 and quest 9 not solved",
        "    \"Help us.\"",
        "    > \"Later.\" -> Leave",
        "    ! GetPlayer().SetQuestSolved(9);",
        "    (1 other statement)",
        "Leave (line 27), no item:",
        "    ! Quit();"
    ];

    private static readonly string[] TalkConditions =
    [
        "Talk.1, line 5: if (Level.saved_Gate = 2) [line 4] => when level saved_Gate = 2",
        "Talk.2, line 12: else of if (Level.saved_Gate = 2) [line 9]; if (GetPlayer().QuestSolved(9)) [line 11] => when level saved_Gate != 2 and quest 9 solved",
        "Talk.3, line 18: else of if (Level.saved_Gate = 2) [line 9]; else of if (GetPlayer().QuestSolved(9)) [line 17] => when level saved_Gate != 2 and quest 9 not solved"
    ];

    private static readonly string[] TalkItems =
    [
        "Talk.1.1, line 6: static, string 40; no ClearMenu before",
        "Talk.1.2, line 7: choice, string 41 -> Leave (member, line 27); no ClearMenu before",
        "Talk.2.1, line 14: static, string 42",
        "Talk.2.2, line 15: choice, string 45 -> \"Quit\" (menu method: closes this menu)",
        "Talk.3.1, line 20: static, string 43",
        "Talk.3.2, line 21: choice, string 44 -> Leave (member, line 27)"
    ];

    private static readonly string[] TargetLines =
    [
        "P (line 1):",
        "    > \"Leave.\" -> \"q\" (no script or native menu method found)",
        "    > \"Leave.\" -> \"B\" (a member of this name has no body, line 1)",
        "    > \"Leave.\" -> \"F\" (a field of this name, line 1)",
        "    > \"Leave.\" -> <x>",
        "Q (line 1), no item:"
    ];

    private static readonly string[] TargetItems =
    [
        "P.1.1, line 1: choice, string 41 -> \"q\" (no script or native menu method found); no ClearMenu before",
        "P.1.2, line 1: choice, string 41 -> \"B\" (a member of this name has no body, line 1); no ClearMenu before",
        "P.1.3, line 1: choice, string 41 -> \"F\" (a field of this name, line 1); no ClearMenu before",
        "P.1.4, line 1: choice, string 41 -> <x>; no ClearMenu before"
    ];

    private static readonly string[] UnfinishedLines =
    [
        "P (line 1):",
        "    > \"Leave.\" -> \"U\" (a member of this name is unfinished, line 1)"
    ];

    private static readonly string[] CaseLines =
    [
        "S (line 1), 1 variant:",
        "  1, line 1: when 1 = 1; no ClearMenu before",
        "    \"Gate shut.\"",
        "  outside its variants:",
        "    ! Quit();",
        "    (1 other statement)"
    ];

    private static readonly string[] StrayElseLines =
    [
        "E (line 1), 1 variant:",
        "  1, line 1: else; no ClearMenu before",
        "    \"Gate shut.\"",
        "  outside its variants:",
        "    (1 other statement)"
    ];

    private static readonly string[] NoTableLines =
        ["N (line 1):", "    <string 40>", "    <t = string 5>", "    <ParseActionText(7)>", "    (1 other statement)"];

    private static readonly string[] NoTableItems =
    [
        "N.1.1, line 1: static, string 40 (no table was read); no ClearMenu before",
        "N.1.2, line 1: static, bare name t = string 5 (no table was read); no ClearMenu before",
        "N.1.3, line 1: static, expression ParseActionText(7); names string 7 (no table was read); no ClearMenu before"
    ];

    /// <summary>The fields of a menu record of this package, in order (later packages may add fields between them).</summary>
    private static readonly string[] MenuFieldOrder =
        ["Script", "Summary", "Basis", "Lines", "Conditions", "Items", "CallsByName"];

    private static readonly string[] MenuScripts = ["a.s", "b.s", "d.s"];

    private static readonly string[] NamedKeysOfC = ["a.s", "b.s"];

    private static readonly string[] OpenThenCreate = ["CreateMenu", "OpenMenu"];

    /// <summary>The words no record's own wording uses (whole words, ignoring case).</summary>
    private static readonly string[] ForbiddenWords =
        ["says", "speaks", "conversation", "character", "notice", "speaker", "quits", "talks", "local"];

    /// <summary>The phrases no record's own wording uses (ignoring case).</summary>
    private static readonly string[] ForbiddenPhrases = ["the game shows", "never opened"];

    /// <summary>The heads whose parenthesized run the glue drops.</summary>
    private static readonly string[] HeadWords = ["if", "while", "for", "foreach", "switch"];

    /// <summary>The fields of the forbidden-word fixture whose whole text is the record's own wording.</summary>
    private static readonly string[] OwnWordingFields = ["Summary", "Basis"];

    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    private static readonly string[] NoStems = [];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "shadowkey-menus-" + Guid.NewGuid().ToString("N"));

    public ShadowkeyMenuRecordsTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    /// <summary>
    ///     a.s adds an item; b.s is named by c.s's OpenMenu; d.s calls CreatePopupMenu (an assigned call is a call
    ///     statement); c.s only names and e.s holds nothing: menu records for a, b and d only, each Basis the one fact that
    ///     holds. Catches: menu records for items only; a record for every script; the naming caller made a menu.
    /// </summary>
    [Fact]
    public void EveryMenuScriptGetsOneRecordAndOthersNone()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        Write("a.s", "{ A[ () { AddStaticItem(40); } ] }"u8.ToArray());
        Write("b.s", "{ B[ () { x(); } ] }"u8.ToArray());
        Write("c.s", "{ C[ () { OpenMenu(\"B\"); } ] }"u8.ToArray());
        Write("d.s", "{ D[ () { p = CreatePopupMenu(1); } ] }"u8.ToArray());
        Write("e.s", "{ E[ () { } ] }"u8.ToArray());

        var menus = Menus(Populate());

        Assert.Equal(MenuScripts, menus.Select(static r => (string)r.Fields["Script"]!));
        Assert.Equal("adds items", ByScript(menus, "a.s").Fields["Basis"]);
        Assert.Equal("named by a script (OpenMenu)", ByScript(menus, "b.s").Fields["Basis"]);
        Assert.Equal("calls CreatePopupMenu", ByScript(menus, "d.s").Fields["Basis"]);
        Assert.Equal("no member adds an item; 1 member", ByScript(menus, "b.s").Fields["Summary"]);
        Assert.Equal("Gate shut.", ByScript(menus, "a.s").FullName);
        Assert.Equal("b.s", ByScript(menus, "b.s").FullName);
    }

    /// <summary>
    ///     a.s's menu record: FormID domain 0x77 and the 24-bit hash of <c>a.s</c>, composed here from the hash
    ///     primitive; EditorID <c>a_s_Menu</c>; the same low 24 bits as its script record. Catches: an index by position;
    ///     another domain; an EditorID without the extension.
    /// </summary>
    [Fact]
    public void IdentityIsTheScriptsHashInDomain0x77()
    {
        WriteRootMarker();
        Write("a.s", "{ A[ () { AddStaticItem(40); } ] }"u8.ToArray());
        Write("z.s", "{ Z[ () { AddStaticItem(41); } ] }"u8.ToArray());

        var records = Populate();
        var menu = ByScript(Menus(records), "a.s");
        var script = records.Single(static r =>
            r.RecordType == ShadowkeyRecordSource.ScriptRecordType && (string?)r.Fields["File"] == "a.s");

        Assert.Equal((0x77u << 24) | ClassicNameHash.Of("a.s", 24), menu.FormId);
        Assert.Equal("a_s_Menu", menu.EditorId);
        Assert.Equal(ShadowkeyRecordSource.MenuRecordType, menu.RecordType);
        Assert.Equal(script.FormId & 0xFFFFFFu, menu.FormId & 0xFFFFFFu);
    }

    /// <summary>
    ///     The Talk script's whole menu record: FULL, Script, Summary, Basis, Lines (the variant headers as readings,
    ///     the else and the if beside it merged into one "when"), Conditions (each stored head, then the reading),
    ///     Items and CallsByName exactly, no Notes, no Reading, the fields in order. Catches: any
    ///     wording drift; ids read 1-based; an else paired with the wrong if; head calls left out of CallsByName; the
    ///     stored heads replaced in Conditions; adjacent readings not merged.
    /// </summary>
    [Fact]
    public void TheTalkRecord()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        Write("talk.s", Encoding.Latin1.GetBytes(string.Join("\n", TalkLines) + "\n"));

        var record = Assert.Single(Menus(Populate()));

        Assert.Equal("Gate shut.", record.FullName);
        Assert.Equal("talk.s", record.Fields["Script"]);
        Assert.Equal("1 page, 3 variants, 6 items, 1 effect; 1 other member", record.Fields["Summary"]);
        Assert.Equal("adds items", record.Fields["Basis"]);
        Assert.Equal(TalkRecordLines, LinesOf(record, "Lines"));
        Assert.Equal(TalkConditions, LinesOf(record, "Conditions"));
        Assert.Equal(TalkItems, LinesOf(record, "Items"));
        Assert.Equal("AddMenuItem 3, AddStaticItem 3, ClearMenu 2, GetPlayer 2, Quit 1", record.Fields["CallsByName"]);
        Assert.False(record.Fields.ContainsKey("Notes"));
        Assert.False(record.Fields.ContainsKey("Reading"));
        Assert.True(IsSubsequence(MenuFieldOrder, record.Fields.Keys.ToList()),
            string.Join(", ", record.Fields.Keys));
    }

    [Fact]
    public void DialogueFollowsLocalCallbacksAndKeepsUnresolvedOptionsDistinct()
    {
        WriteRootMarker();
        Write("paths.s", Encoding.Latin1.GetBytes("""
            {
              Init[ () {
                AddStaticItem("Start.");
                AddMenuItem("Inspect conditions.", "Choose");
                AddMenuItem("Native exit.", "Quit");
                AddMenuItem("Unresolved.", "Absent");
                return;
                AddMenuItem("After return.", "Init");
              } ]
              Choose[ () {
                if (GetPlayer().QuestSolved(9)) {
                  AddStaticItem("Solved.");
                  AddMenuItem("Back.", "Init");
                }
                else {
                  AddStaticItem("Unsolved.");
                }
              } ]
            }
            """));
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var view = ShadowkeyDialogueView.Build(Populate(), strings, TestContext.Current.CancellationToken);
        var menu = Assert.Single(view.Tree.QuestTrees).Value;
        var start = menu.Topics[0];
        Assert.Equal("paths.s", menu.QuestName);
        Assert.False(start.Topic!.Classic!.PlayerSpeaks);
        Assert.Null(start.InfoChain[0].Info.SpeakerFormId);
        Assert.Equal("Start.", Assert.Single(start.InfoChain[0].Info.Responses).Text);
        var choices = start.InfoChain.SelectMany(row => row.ChoiceTopics).ToArray();
        Assert.Equal(["Inspect conditions.", "Native exit.", "Unresolved."], choices.Select(choice => choice.TopicName));
        Assert.Contains(start.InfoChain, row => row.Info.Classic?.Note(strings)?.Contains("After return.",
            StringComparison.Ordinal) == true);
        var variants = Assert.Single(choices[0].InfoChain).ChoiceTopics;
        Assert.Equal(2, variants.Count);
        Assert.Equal("quest 9 solved", variants[0].InfoChain[0].Info.Classic!.Conditions().Lines[0].Text);
        var loop = Assert.Single(variants[0].InfoChain.SelectMany(row => row.ChoiceTopics));
        Assert.Equal("Start.", Assert.Single(loop.InfoChain[0].Info.Responses).Text);
        Assert.Equal("Dialogue_Shadowkey_Close", choices[1].Topic!.Classic!.EmptyStepKey);
        Assert.Equal("Dialogue_Shadowkey_Unresolved", choices[2].Topic!.Classic!.EmptyStepKey);
        var index = new Dictionary<uint, TopicDialogueNode>();
        view.AddTo(index);
        Assert.Same(loop, index[loop.InfoChain[0].Info.FormId]);
    }

    /// <summary>
    ///     One page of 400 items whose text is a bare name assigned a 200-character literal: Lines and Items pass the
    ///     65,536-character field budget, so each is cut at a line end and its last line says how many lines are not
    ///     shown; the kept lines are the field's first lines exactly, the whole stays within the budget, and one more line
    ///     would not fit. Catches: a cut mid-line; a silent cut; a cut earlier than the budget asks; a count of the wrong
    ///     lines.
    /// </summary>
    [Fact]
    public void AFieldPastItsBudgetIsCutAtALineEnd()
    {
        var literal = new string('x', 200);
        var script = new StringBuilder("{\n M[ () {\n  t = \"").Append(literal).Append("\";\n");
        for (var i = 0; i < 400; i++)
        {
            script.Append("  AddStaticItem(t);\n");
        }

        script.Append(" } ]\n}\n");
        WriteRootMarker();
        Write("long.s", Encoding.Latin1.GetBytes(script.ToString()));

        var record = Assert.Single(Menus(Populate()));

        var expected = new List<string> { "M (line 2):" };
        for (var i = 0; i < 400; i++)
        {
            expected.Add("    <t = \"" + literal + "\">");
        }

        expected.Add("    (1 other statement)");
        var lines = (string)record.Fields["Lines"]!;
        Assert.True(lines.Length <= FieldBudget, lines.Length.ToString(CultureInfo.InvariantCulture));
        var shown = lines.Split('\n');
        var kept = shown.Length - 1;
        Assert.InRange(kept, 1, expected.Count - 1);
        Assert.Equal(expected.Take(kept), shown.Take(kept));
        Assert.Equal(CutLine(expected.Count - kept), shown[^1]);
        var oneMore = string.Join("\n", expected.Take(kept + 1)).Length + 1 + CutLine(expected.Count - kept - 1).Length;
        Assert.True(oneMore > FieldBudget, oneMore.ToString(CultureInfo.InvariantCulture));

        var items = (string)record.Fields["Items"]!;
        Assert.True(items.Length <= FieldBudget);
        Assert.EndsWith(" more lines not shown (the field's 65536-character budget; the script record holds the source)",
            items, StringComparison.Ordinal);
        Assert.Equal(new string('x', 59) + (char)0x2026, record.FullName);
    }

    /// <summary>
    ///     The internal build with a total of 100 characters over a.s and talk.s (key order): a.s's three fields fit and
    ///     are kept; talk.s's Lines, Conditions and Items each read the budget sentence, which names the constant, while
    ///     its other fields stay. Catches: a partial record; the test's bound printed in the sentence; the record dropped.
    /// </summary>
    [Fact]
    public void TheTotalBudgetIsStatedPerRecord()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem(
            "test",
            ("a.s", "{ A[ () { AddStaticItem(40); } ] }"u8.ToArray()),
            ("talk.s", Encoding.Latin1.GetBytes(string.Join("\n", TalkLines) + "\n")));
        var context = Context(install, FixtureEntries(), token);

        var records = ShadowkeyMenuRecords.Build(context, 100, token);

        Assert.Equal(2, records.Count);
        var a = ByScript(records, "a.s");
        Assert.Equal("A (line 1):\n    \"Gate shut.\"", a.Fields["Lines"]);
        var talk = ByScript(records, "talk.s");
        Assert.Equal(NotKept, talk.Fields["Lines"]);
        Assert.Equal(NotKept, talk.Fields["Conditions"]);
        Assert.Equal(NotKept, talk.Fields["Items"]);
        Assert.Equal("1 page, 3 variants, 6 items, 1 effect; 1 other member", talk.Fields["Summary"]);
    }

    /// <summary>
    ///     The naming rule over c.s: OpenMenu("B") names b.s, an OpenMenu with a receiver in an if head and CreateMenu("A")
    ///     name a.s, SetPrevMenu("nowhere") names no file; c.s's CreateMenu and SetPrevMenu call statements are its markers,
    ///     in Basis order. Catches: a receiver or a head call left out; an unresolved name kept; the markers in call order.
    /// </summary>
    [Fact]
    public void NamingsResolveByTheNameRule()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem(
            "test",
            ("a.s", "{ A[ () { } ] }"u8.ToArray()),
            ("b.s", "{ B[ () { } ] }"u8.ToArray()),
            ("c.s", "{ C[ () { OpenMenu(\"B\"); if(GetPlayer().OpenMenu(\"a\")) { } SetPrevMenu(\"nowhere\"); CreateMenu(\"A\"); } ] }"u8.ToArray()));
        var context = Context(install, FixtureEntries(), token);

        Assert.Equal(NamedKeysOfC, ShadowkeyMenuRecords.NamedKeys(context.Scripts, context.Keys, token).Order(StringComparer.Ordinal));
        var namings = ShadowkeyMenuRecords.NamingsByTarget(context.Scripts, context.Keys, token);
        Assert.Equal(OpenThenCreate, namings["a.s"].Order(StringComparer.Ordinal));

        var records = ShadowkeyMenuRecords.Build(context, token);
        Assert.Equal("named by a script (OpenMenu, CreateMenu)", ByScript(records, "a.s").Fields["Basis"]);
        Assert.Equal("named by a script (OpenMenu)", ByScript(records, "b.s").Fields["Basis"]);
        Assert.Equal("calls CreateMenu, SetPrevMenu", ByScript(records, "c.s").Fields["Basis"]);
    }

    /// <summary>
    ///     Every target form in Lines and Items (a member written in another case; a member with no body, a field and an
    ///     unfinished member, each with its reason; a target that is not a string), a case variant read in its header as
    ///     its switch's atom (x = 1 with x replaced by the literal its one assignment gives, C3 and C4) and stored with
    ///     its switch in Conditions, the effects and other statements outside the variants, and an else that follows no
    ///     if (no reading: it stays "else"). Catches: a form that drifts from the stated text; a skipped member printed
    ///     as "no member"; a case stored without its switch; Outside entries printed as if they were the last variant's;
    ///     an unpaired else printed as the else of some if, or read as a negation.
    /// </summary>
    [Fact]
    public void TheTargetCaseAndElseFormsArePrinted()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem(
            "test",
            ("p.s", "{ P[ () { AddMenuItem(41, \"q\"); AddMenuItem(41, \"B\"); AddMenuItem(41, \"F\"); AddMenuItem(41, x); } ] Q[ () { } ] B[ (s) ; ] F[ 1 ] }"u8.ToArray()),
            ("s.s", "{ S[ () { x = 1; switch(x) { case 1 { AddStaticItem(40); } } Quit(); } ] }"u8.ToArray()),
            ("u.s", "{ P[ () { AddMenuItem(41, \"U\"); } ] U[ (s ] }"u8.ToArray()),
            ("broken.s", "{ P[ () { AddMenuItem(41, \"U\"); } ] U[ (s"u8.ToArray()),
            ("e.s", "{ E[ () { x(); else { AddStaticItem(40); } } ] }"u8.ToArray()));

        var records = ShadowkeyMenuRecords.Build(Context(install, FixtureEntries(), token), token);

        var p = ByScript(records, "p.s");
        Assert.Equal(TargetLines, LinesOf(p, "Lines"));
        Assert.Equal(TargetItems, LinesOf(p, "Items"));
        Assert.Equal(UnfinishedLines, LinesOf(ByScript(records, "u.s"), "Lines"));
        Assert.DoesNotContain(records, record => (string?)record.Fields["Script"] == "broken.s");
        var s = ByScript(records, "s.s");
        Assert.Equal(CaseLines, LinesOf(s, "Lines"));
        Assert.Equal("S.1, line 1: case 1 of switch (x) [line 1] => when 1 = 1", s.Fields["Conditions"]);
        Assert.Equal("S.1.1, line 1: static, string 40; no ClearMenu before", s.Fields["Items"]);
        var e = ByScript(records, "e.s");
        Assert.Equal(StrayElseLines, LinesOf(e, "Lines"));
        Assert.Equal("E.1, line 1: else [line 1] => else", e.Fields["Conditions"]);
        Assert.Equal("else at line 1 follows no if block", e.Fields["Notes"]);
    }

    /// <summary>
    ///     With no string table: a string id, a bare name holding an integer and an expression naming an id print
    ///     without a text, each saying that no table was read, and the notes say so once; FULL is the path. Catches: a
    ///     missing table read as an empty one (texts printed as ""); the note repeated per item.
    /// </summary>
    [Fact]
    public void ItemsWithNoTableSaySo()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem(
            "test",
            ("n.s", "{ N[ () { AddStaticItem(40); t = 5; AddStaticItem(t); AddStaticItem(ParseActionText(7)); } ] }"u8.ToArray()));

        var record = Assert.Single(ShadowkeyMenuRecords.Build(Context(install, null, token), token));

        Assert.Equal(NoTableLines, LinesOf(record, "Lines"));
        Assert.Equal(NoTableItems, LinesOf(record, "Items"));
        Assert.Equal("no string table was read", record.Fields["Notes"]);
        Assert.Equal("n.s", record.FullName);
    }

    /// <summary>
    ///     A head of 2,048 characters prints as stored; one of 2,049 prints as the sentence that names its length and line,
    ///     as a header part and as a suffix part. Catches: the bound compared with >=; a long head cut mid-text.
    /// </summary>
    [Fact]
    public void AHeadPastTheBoundIsNamedByItsLength()
    {
        var edge = new ShadowkeyMenuHead(1, ShadowkeySimkinBlockKind.If, new string('a', 2048), 7, null, null);
        var past = new ShadowkeyMenuHead(1, ShadowkeySimkinBlockKind.If, new string('a', 2049), 7, null, null);

        Assert.Equal("if (" + new string('a', 2048) + ")", ShadowkeyMenuRecords.HeaderPart(edge));
        Assert.Equal("(a condition of 2049 characters at line 7; the script record holds it)",
            ShadowkeyMenuRecords.HeaderPart(past));
        Assert.Equal("(a condition of 2049 characters at line 7; the script record holds it)",
            ShadowkeyMenuRecords.SuffixPart(past));
    }

    /// <summary>
    ///     257 receiver-less call names list the first 256 by count then name and say one more; 65 notes keep 64 lines
    ///     and say one more. Catches: a silent cut; a bound compared with >=; the singular lost ("1 more names").
    /// </summary>
    [Fact]
    public void CallNamesAndNotesAreBounded()
    {
        var token = TestContext.Current.CancellationToken;
        var calls = new StringBuilder("{ M[ () { AddStaticItem(40); ");
        for (var i = 0; i < 256; i++)
        {
            calls.Append(CultureInfo.InvariantCulture, $"f{i}(); ");
        }

        calls.Append("} ] }");
        var notes = new StringBuilder("{ M[ () { ");
        for (var i = 100; i < 165; i++)
        {
            notes.Append(CultureInfo.InvariantCulture, $"AddStaticItem({i}); ");
        }

        notes.Append("} ] }");
        using var install = new MemoryGameFileSystem(
            "test",
            ("calls.s", Encoding.Latin1.GetBytes(calls.ToString())),
            ("notes.s", Encoding.Latin1.GetBytes(notes.ToString())));

        var records = ShadowkeyMenuRecords.Build(Context(install, FixtureEntries(), token), token);

        var names = (string)ByScript(records, "calls.s").Fields["CallsByName"]!;
        Assert.StartsWith("AddStaticItem 1, f0 1, f1 1, f10 1, ", names, StringComparison.Ordinal);
        Assert.EndsWith(", ... and 1 more name", names, StringComparison.Ordinal);
        Assert.Equal(257, names.Split(", ").Length);
        var lines = LinesOf(ByScript(records, "notes.s"), "Notes");
        Assert.Equal(65, lines.Length);
        Assert.Equal("string 100 is past the table's 46 entries", lines[0]);
        Assert.Equal("string 163 is past the table's 46 entries", lines[63]);
        Assert.Equal("... and 1 more", lines[64]);
    }

    /// <summary>
    ///     A collision ignoring case between a script record and a placement record throws, naming both FormIDs; two zone
    ///     and mesh records sharing an EditorID, null and empty EditorIDs, and a collision before the start index do not.
    ///     Catches: a silent duplicate; the check catching today's shared mesh names; a check over the caller's earlier
    ///     records.
    /// </summary>
    [Fact]
    public void ALaneEditorIdCollisionThrowsNamingBoth()
    {
        List<GenericEsmRecord> colliding = [Record("SSIM", 0x76000001u, "x_s"), Record("SENT", 0x49000001u, "X_S")];
        List<GenericEsmRecord> shared = [Record("SMSH", 0x4B000001u, "azra"), Record("SZON", 0x48000001u, "azra")];
        List<GenericEsmRecord> unnamed = [Record("SSIM", 0x76000002u, null), Record("SSIM", 0x76000003u, "")];

        var error = Assert.Throws<InvalidDataException>(() => ShadowkeyRecordSource.CheckLaneEditorIds(colliding, 0));

        Assert.Contains("0x76000001", error.Message, StringComparison.Ordinal);
        Assert.Contains("0x49000001", error.Message, StringComparison.Ordinal);
        ShadowkeyRecordSource.CheckLaneEditorIds(shared, 0);
        ShadowkeyRecordSource.CheckLaneEditorIds(unnamed, 0);
        ShadowkeyRecordSource.CheckLaneEditorIds(colliding, 1);
    }

    /// <summary>
    ///     A zone, the string table and a.s: every record sits in its literal domain, the one menu record in 0x77 and last.
    ///     Catches: a menu domain inside 0x48 to 0x4B or equal to another lane's; menus emitted before the scripts.
    /// </summary>
    [Fact]
    public void MenusSitInDomain0x77()
    {
        Write("gate.zon", new byte[2]);
        Write("stringtable.eng", Table(FixtureEntries()));
        Write("a.s", "{ A[ () { AddStaticItem(40); } ] }"u8.ToArray());

        var records = Populate();

        Assert.All(records, r => Assert.Equal(ExpectedDomains[r.RecordType], ClassicFormIdScheme.DomainOf(r.FormId)));
        var menu = Assert.Single(Menus(records));
        Assert.Equal((byte)0x77, ClassicFormIdScheme.DomainOf(menu.FormId));
        Assert.Same(menu, records[^1]);
    }

    /// <summary>
    ///     A menu whose only text is "He says hi.", whose page is named Conversation with a choice to a member Talks and
    ///     an effect <c>GetPlayer().Speaks();</c>: the glue of every Lines line and the record's own fields hold no
    ///     forbidden word, while the whole Lines field does (the texts and names the glue drops), and the glue of a
    ///     member line with "quits" holds it. Catches: an exclusion too wide (glue never seen) or too narrow (texts and
    ///     names fail the wording test).
    /// </summary>
    [Fact]
    public void TheForbiddenWordTestSeesGlueOnly()
    {
        var entries = new string[41];
        Array.Fill(entries, string.Empty);
        entries[40] = "He says hi.";
        WriteRootMarker();
        Write("stringtable.eng", Table(entries));
        Write("conv.s",
            "{ Conversation[ () { AddStaticItem(40); AddMenuItem(40, \"Talks\"); GetPlayer().Speaks(); } ] Talks[ () { } ] }"u8
                .ToArray());

        var record = Assert.Single(Menus(Populate()));

        var lines = (string)record.Fields["Lines"]!;
        Assert.Contains("says", lines, StringComparison.Ordinal);
        Assert.All(lines.Split('\n'), line => Assert.Empty(ForbiddenWordsIn(Glue(line))));
        foreach (var field in OwnWordingFields)
        {
            Assert.Empty(ForbiddenWordsIn((string)record.Fields[field]!));
        }

        Assert.Contains("quits", ForbiddenWordsIn(Glue("Talk (line 2), quits:")));
    }

    /// <summary>
    ///     The glue of one Lines line (the design's helper, applied in this order): every run from a quotation mark to the
    ///     next is removed; every run from <c>&lt;</c> to the next <c>&gt;</c>; on a line whose first non-blank characters
    ///     are <c>! </c>, everything after them; after each of if, while, for, foreach and switch followed by <c> (</c>, the
    ///     parenthesized run to its matching parenthesis; the word after <c>case </c>; the line's first word and the word
    ///     after each <c>-&gt; </c>. What remains is the record's own wording.
    /// </summary>
    internal static string Glue(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var text = RemoveRuns(line, '"', '"');
        text = RemoveRuns(text, '<', '>');
        var blanks = text.Length - text.TrimStart(' ').Length;
        if (text.AsSpan(blanks).StartsWith("! ", StringComparison.Ordinal))
        {
            text = text[..(blanks + 2)];
        }

        foreach (var word in HeadWords)
        {
            text = RemoveParenthesizedAfter(text, word + " (");
        }

        text = RemoveWordAfter(text, "case ");
        text = RemoveFirstWord(text);
        return RemoveWordAfter(text, "-> ");
    }

    /// <summary>The forbidden words (whole words, ignoring case) and phrases a text holds.</summary>
    internal static List<string> ForbiddenWordsIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var found = new List<string>();
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var isLetter = i < text.Length && char.IsLetter(text[i]);
            if (isLetter && start < 0)
            {
                start = i;
            }
            else if (!isLetter && start >= 0)
            {
                var word = text[start..i];
                found.AddRange(ForbiddenWords.Where(w => string.Equals(w, word, StringComparison.OrdinalIgnoreCase)));
                start = -1;
            }
        }

        found.AddRange(ForbiddenPhrases.Where(p => text.Contains(p, StringComparison.OrdinalIgnoreCase)));
        return found;
    }

    private static string RemoveRuns(string text, char open, char close)
    {
        var builder = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] != open)
            {
                builder.Append(text[i]);
                i++;
                continue;
            }

            var end = text.IndexOf(close, i + 1);
            if (end < 0)
            {
                builder.Append(text, i, text.Length - i);
                break;
            }

            i = end + 1;
        }

        return builder.ToString();
    }

    private static string RemoveParenthesizedAfter(string text, string marker)
    {
        var from = 0;
        while (from < text.Length)
        {
            var at = text.IndexOf(marker, from, StringComparison.Ordinal);
            if (at < 0)
            {
                break;
            }

            if (at > 0 && char.IsLetterOrDigit(text[at - 1]))
            {
                from = at + 1;
                continue;
            }

            var open = at + marker.Length - 1;
            var depth = 0;
            var close = text.Length - 1;
            for (var k = open; k < text.Length; k++)
            {
                if (text[k] == '(')
                {
                    depth++;
                }
                else if (text[k] == ')')
                {
                    depth--;
                    if (depth == 0)
                    {
                        close = k;
                        break;
                    }
                }
            }

            text = text[..open] + text[(close + 1)..];
            from = open;
        }

        return text;
    }

    private static string RemoveWordAfter(string text, string marker)
    {
        var from = 0;
        while (from < text.Length)
        {
            var at = text.IndexOf(marker, from, StringComparison.Ordinal);
            if (at < 0)
            {
                break;
            }

            var start = at + marker.Length;
            var end = text.IndexOf(' ', start);
            if (end < 0)
            {
                end = text.Length;
            }

            text = text[..start] + text[end..];
            from = start;
        }

        return text;
    }

    private static string RemoveFirstWord(string text)
    {
        var blanks = text.Length - text.TrimStart(' ').Length;
        var space = text.IndexOf(' ', blanks);
        return space < 0 ? text[..blanks] : text[..blanks] + text[space..];
    }

    private static string CutLine(int rest)
    {
        return "... " + rest.ToString(CultureInfo.InvariantCulture) +
               " more lines not shown (the field's 65536-character budget; the script record holds the source)";
    }

    /// <summary>Whether <paramref name="expected" /> appears in <paramref name="actual" /> in order, gaps allowed.</summary>
    private static bool IsSubsequence(string[] expected, List<string> actual)
    {
        var next = 0;
        foreach (var key in actual)
        {
            if (next < expected.Length && string.Equals(key, expected[next], StringComparison.Ordinal))
            {
                next++;
            }
        }

        return next == expected.Length;
    }

    [Fact]
    public void ExactInitAlsoControlsOpenerNamingAndBothTargetLists()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem("test",
            ("lower.s", Encoding.Latin1.GetBytes("{ init[ () { SetName(20); } ] Use[ () { OpenMenu(\"page\"); } ] }")),
            ("shadow.s", Encoding.Latin1.GetBytes("{ Init[ 1 ] Init[ () { SetName(30); } ] Use[ () { OpenMenu(\"page\"); } ] }")),
            ("exact.s", Encoding.Latin1.GetBytes("{ Init[ () { SetName(40); } ] Use[ () { OpenMenu(\"page\"); } ] }")),
            ("page.s", Encoding.Latin1.GetBytes("{ P[ () { AddMenuItem(1,\"CreateMenu\"); AddMenuItem(1,\"GetOpener\"); } ]\nCreateMenu[ () { } ] }")));
        var page = ByScript(ShadowkeyMenuRecords.Build(Context(install, FixtureEntries(), token), token), "page.s");
        var names = LinesOf(page, "OpenerNames");
        Assert.Contains(names, line => line.Contains("lower.s", StringComparison.Ordinal) && line.Contains("no Init", StringComparison.Ordinal));
        Assert.Contains(names, line => line.Contains("shadow.s", StringComparison.Ordinal) && line.Contains("no Init", StringComparison.Ordinal));
        Assert.Contains(names, line => line.Contains("exact.s", StringComparison.Ordinal) && line.Contains("40", StringComparison.Ordinal));
        foreach (var key in new[] { "Lines", "Items" })
        {
            Assert.Contains(LinesOf(page, key), line => line.Contains(
                "\"CreateMenu\" (registered-screen method; script member on ordinary menu, line 2)", StringComparison.Ordinal));
            Assert.Contains(LinesOf(page, key), line => line.Contains("\"GetOpener\" (menu method)", StringComparison.Ordinal));
        }
    }

    /// <summary>The menu context of an in-memory install: every script parsed and cut by the script records' build.</summary>
    private static ShadowkeyMenuContext Context(MemoryGameFileSystem install, string[]? english,
        CancellationToken cancellationToken)
    {
        var scripts = ShadowkeyScriptInventory.List(install, "", cancellationToken);
        var parsed = new List<ShadowkeyParsedScript>();
        _ = ShadowkeyScriptRecords.Build(install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes,
            ShadowkeyScriptRecords.MaximumSourceBytes, parsed, cancellationToken);
        var keys = scripts.Select(static s => s.Key).ToHashSet(StringComparer.Ordinal);
        return new ShadowkeyMenuContext(parsed, keys, english, NoStems, NoRows);
    }

    private static GenericEsmRecord Record(string type, uint formId, string? editorId)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = type,
            EditorId = editorId
        };
    }

    /// <summary>The fixture string table: 46 entries, all empty but 40 to 45.</summary>
    private static string[] FixtureEntries()
    {
        var entries = new string[46];
        Array.Fill(entries, string.Empty);
        entries[40] = "Gate shut.";
        entries[41] = "Leave.";
        entries[42] = "Done.";
        entries[43] = "Help us.";
        entries[44] = "Later.";
        entries[45] = "Bye.";
        return entries;
    }

    private List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(_root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Menus(List<GenericEsmRecord> records)
    {
        return records.Where(static r => r.RecordType == ShadowkeyRecordSource.MenuRecordType).ToList();
    }

    private static GenericEsmRecord ByScript(List<GenericEsmRecord> records, string script)
    {
        return records.Single(r => (string?)r.Fields["Script"] == script);
    }

    private static string[] LinesOf(GenericEsmRecord record, string field)
    {
        return ((string)record.Fields[field]!).Split('\n');
    }

    /// <summary>A 0-byte <c>models.idx</c>: the file the source finds its root by when no zone is present.</summary>
    private void WriteRootMarker()
    {
        Write("models.idx", []);
    }

    /// <summary>Writes a file below the temporary directory; a backslash in <paramref name="relative" /> is a folder.</summary>
    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>A string table: a u32 count, then per entry a u32 count of UTF-16 units with the terminator and the units.</summary>
    private static byte[] Table(params string[] entries)
    {
        var bytes = new List<byte>();
        AppendUInt32(bytes, (uint)entries.Length);
        foreach (var entry in entries)
        {
            AppendUInt32(bytes, (uint)(entry.Length + 1));
            bytes.AddRange(Encoding.Unicode.GetBytes(entry));
            bytes.Add(0);
            bytes.Add(0);
        }

        return [.. bytes];
    }

    private static void AppendUInt32(List<byte> bytes, uint value)
    {
        bytes.Add((byte)value);
        bytes.Add((byte)(value >> 8));
        bytes.Add((byte)(value >> 16));
        bytes.Add((byte)(value >> 24));
    }
}
