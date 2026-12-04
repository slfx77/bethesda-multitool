using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks on who names a Shadowkey menu (the naming fields of <c>SMNU</c> and a script record's
///     <c>Opens</c>): hand-built scripts in a temporary application directory, read through
///     <see cref="ShadowkeyRecordSource.Populate" /> over a <see cref="LooseFileSystem" />. A zone is a <c>.zon</c> with no
///     rectangle and a <c>.ent</c> of 72-byte rows (a u32 count; per row the entity id, a u32 at +28, and the 32-byte
///     script field at +40, cut at its NUL), the kinds come from an <c>entities.txt</c> (<c>id model kind name</c>), and
///     the string table is the 46-entry fixture table (all empty but 40 to 45). The binary files are LITTLE-endian (the
///     N-Gage's ARM). Every fixture is an invented literal; every expected value is the fixture's own, counted by hand,
///     and every line counts CR LF, LF and a lone CR each as one line end.
/// </summary>
public sealed class ShadowkeyMenuOpenersTests : IDisposable
{
    private const string NoOpening = "no opening call in this install's scripts";

    private const string NamedByNothing =
        "no script of this install names it in OpenMenu, CreateMenu or SetPrevMenu; whether the program opens it by name is not read; Back target unknown (stored path unknown)";

    private const string Unnamed = " (an entity keeps string 14 \"Unnamed\" when Init sets no name)";

    /// <summary>The two sentences on script names and on SetUseText and SetName in every menu record's Reading.</summary>
    private const string ReadingAdded =
        " Source references use BMT's normalized script index. The retail loader appends .s to the decoded spelling. A file in the install is evidence for a possible opening. An ordinary Back press can be consumed by the widget; otherwise the menu requests its stored filename's stem plus Back with no arguments. A SetUseText text in quotes is the stringtable.eng entry of its integer, read as a 0-based id in the same way; a SetName integer is a 0-based stringtable.eng id by the program reading.";

    /// <summary>talk.s's OpenedBy in <see cref="EachOpeningCallIsOneLineWithItsCallerFacts" />, by caller then line.</summary>
    private static readonly string[] TalkOpenedBy =
    [
        "alpha.s, EnterZone line 6 (GetPlayer().OpenMenu): zone alpha's root script; loaded by no row; within if (s = \"door\")",
        "menu.s, Go line 2: has a menu record; loaded by no row",
        "npc.s, OnUse line 3: loaded by 2 rows",
        "odd.s, M line 1: loaded by no row; within an unstructured member (see its script record)",
        "x.s, OnKilled line 3: loaded by no row"
    ];

    /// <summary>talk.s's OpenerNames there: one line per caller, in OpenedBy's order.</summary>
    private static readonly string[] TalkOpenerNames =
        ["alpha.s: no Init", "menu.s: no Init", "npc.s: SetName(40) \"Gate shut.\", line 2", "odd.s: no Init", "x.s: no Init"];

    /// <summary>talk_s_Menu's fields there, in order: Openers after Basis, the naming fields after Lines.</summary>
    private static readonly string[] TalkFieldOrder =
        ["Script", "Summary", "Basis", "Openers", "Lines", "OpenedBy", "OpenerNames", "Where", "Items", "CallsByName", "Reading"];

    /// <summary>The Where of <see cref="WhereCountsRowsByZoneAndKind" />.</summary>
    private static readonly string[] ZoneKindLines =
        ["alpha: 3 rows (entity kind 2 x2, kind 7 x1)", "beta: 1 row (entity kind 7)", "gamma: 1 row (entity kind ?)"];

    /// <summary>The OpenedBy there: two calls of one opener, its rows counted once in Where.</summary>
    private static readonly string[] TwoCallsOfOneOpener =
        ["opener.s, OnUse line 2: loaded by 5 rows", "opener.s, OnHit line 3: loaded by 5 rows"];

    /// <summary>The OpenerNames of <see cref="AnEntityWithoutSetNameStatesTheDefault" />.</summary>
    private static readonly string[] DefaultNameLines =
    [
        "bare.s: no Init" + Unnamed,
        "opener.s: SetUseText(41) \"Leave.\", line 1" + Unnamed,
        "quiet.s: SetUseText(41) \"Leave.\", line 1"
    ];

    /// <summary>The OpenedBy of <see cref="OneScriptCanOpenManyTimes" />.</summary>
    private static readonly string[] ThreeCallsOfOneScript =
        ["one.s, A line 2: loaded by no row", "one.s, B line 3: loaded by no row", "one.s, B line 4: loaded by no row"];

    /// <summary>The AlsoNamedBy of <see cref="CreateMenuAndSetPrevMenuAreNamingsButNotOpenings" />.</summary>
    private static readonly string[] PickAlsoNamedBy =
        ["main.s, Init line 2: CreateMenu(\"Pick\")", "main.s, Back line 3: SetPrevMenu(\"pick\")"];

    /// <summary>main.s's Opens there, in line order.</summary>
    private static readonly string[] MainOpens =
        ["Init line 2: CreateMenu(\"Pick\") -> pick.s", "Back line 3: SetPrevMenu(\"pick\") -> pick.s"];

    /// <summary>The naming fields a record with no OpenMenu caller never holds.</summary>
    private static readonly string[] OpenerFields = ["OpenedBy", "OpenerNames", "Where"];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "shadowkey-openers-" + Guid.NewGuid().ToString("N"));

    public ShadowkeyMenuOpenersTests()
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
    ///     Five scripts open talk.s: a zone's root script from inside an if, through a receiver; a menu script; a script
    ///     two rows load; a method that is unstructured; and a CR-only file whose call stands on its third line (the
    ///     reader's own line, LF only, is 1). OpenedBy is one line per call, by caller then line, with the caller's facts
    ///     and what stands around the call; Openers counts them; the fields stand in their order; each caller's own
    ///     record lists the call in Opens. Catches: only OnUse openers; a kind word; an unstructured member's call lost;
    ///     the reader's LF-only line printed; a head of the call's own block lost or a fact given to the wrong caller.
    /// </summary>
    [Fact]
    public void EachOpeningCallIsOneLineWithItsCallerFacts()
    {
        WriteZone("alpha", Ent(Row(10, "npc.s"), Row(10, "npc.s")));
        WriteText("entities.txt", "10 0 2 npc.s\r\n");
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{\r\n Init[ () { AddStaticItem(40); } ]\r\n}");
        WriteText("npc.s", "{\r\n Init[ () { SetName(40); } ]\r\n OnUse[ () { OpenMenu(\"Talk\"); } ]\r\n}");
        WriteText("alpha.s",
            "{\r\n EnterZone[ (s)\r\n {\r\n  if(s = \"door\")\r\n  {\r\n   GetPlayer().OpenMenu(\"talk\");\r\n  }\r\n } ]\r\n}");
        WriteText("menu.s", "{\r\n Go[ () { AddStaticItem(40); OpenMenu(\"TALK\"); } ]\r\n}");
        WriteText("x.s", "{\r\r OnKilled[ () { OpenMenu(\"talk\"); } ]\r}");
        WriteText("odd.s", "{ M[ () { if(a) OpenMenu(\"talk\"); } ] }");

        var records = Populate();

        var talk = Menu(records, "talk_s_Menu");
        Assert.Equal(TalkOpenedBy, Lines(talk, "OpenedBy").Select(SourceFacts));
        Assert.Equal("5 opening calls in 5 scripts (see OpenedBy)", talk.Fields["Openers"]);
        Assert.Equal(TalkOpenerNames, Lines(talk, "OpenerNames"));
        Assert.Equal("alpha: 2 rows (entity kind 2)", talk.Fields["Where"]);
        Assert.Equal(TalkFieldOrder, talk.Fields.Keys);
        Assert.Equal("adds items; named by a script (OpenMenu)", talk.Fields["Basis"]);
        Assert.Equal("OnUse line 3: OpenMenu(\"Talk\") -> talk.s", Script(records, "npc_s").Fields["Opens"]);
        Assert.Equal("EnterZone line 6: OpenMenu(\"talk\") -> talk.s", Script(records, "alpha_s").Fields["Opens"]);
        Assert.Equal("OnKilled line 3: OpenMenu(\"talk\") -> talk.s", Script(records, "x_s").Fields["Opens"]);
    }

    /// <summary>
    ///     One opener, called twice, loaded by two rows of kind 2 and one of kind 7 in alpha, one of kind 7 in beta, and one
    ///     in gamma whose id entities.txt lacks: Where gives each zone in visit order with its kinds ascending, the count
    ///     after a kind only when the zone holds several, and <c>?</c> for the unknown kind; the opener's rows are counted
    ///     once although two calls name the menu. Catches: rows listed one by one; rows counted once per call; a missing
    ///     kind dropped or printed as -1.
    /// </summary>
    [Fact]
    public void WhereCountsRowsByZoneAndKind()
    {
        WriteZone("alpha", Ent(Row(10, "opener.s"), Row(20, "opener.s"), Row(10, "opener.s")));
        WriteZone("beta", Ent(Row(20, "opener.s")));
        WriteZone("gamma", Ent(Row(99, "opener.s")));
        WriteText("entities.txt", "10 0 2 opener.s\r\n20 0 7 opener.s\r\n");
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("opener.s",
            "{\r\n OnUse[ () { OpenMenu(\"talk\"); } ]\r\n OnHit[ () { OpenMenu(\"talk\"); } ]\r\n}");

        var talk = Menu(Populate(), "talk_s_Menu");

        Assert.Equal(ZoneKindLines, Lines(talk, "Where"));
        Assert.Equal(TwoCallsOfOneOpener, Lines(talk, "OpenedBy").Select(SourceFacts));
        Assert.Equal("2 opening calls in 1 script (see OpenedBy)", talk.Fields["Openers"]);
    }

    /// <summary>
    ///     An Init with a SetUseText, a SetName of the player, a SetName inside an if and a last SetName: OpenerNames holds
    ///     every receiver-less one in source order, each with its text from the table, its line and, inside the if,
    ///     <c>conditional</c>. Catches: the last call only; the order changed; a call with a receiver taken.
    /// </summary>
    [Fact]
    public void OpenerNamesAreEveryInitCallInSourceOrder()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("opener.s",
            "{\r\n Init[ ()\r\n {\r\n  SetUseText(41);\r\n  GetPlayer().SetName(43);\r\n  if(a)\r\n  {\r\n   SetName(42);\r\n  }\r\n  SetName(40);\r\n } ]\r\n OnUse[ () { OpenMenu(\"talk\"); } ]\r\n}");

        var talk = Menu(Populate(), "talk_s_Menu");

        Assert.Equal(
            "opener.s: SetUseText(41) \"Leave.\", line 4; SetName(42) \"Done.\", line 8, conditional; SetName(40) \"Gate shut.\", line 10",
            talk.Fields["OpenerNames"]);
        Assert.Equal("opener.s, OnUse line 12: loaded by no row", SourceFacts((string)talk.Fields["OpenedBy"]!));
    }

    /// <summary>
    ///     A row-loaded opener whose Init sets a use text and no name, the same opener with no row, and a row-loaded opener
    ///     with no Init: the two row-loaded ones end with the default name the program gives an entity, the unloaded one
    ///     does not. Catches: a blank for an unnamed entity; the default claimed for a script no row loads.
    /// </summary>
    [Fact]
    public void AnEntityWithoutSetNameStatesTheDefault()
    {
        WriteZone("alpha", Ent(Row(10, "opener.s"), Row(10, "bare.s")));
        WriteText("entities.txt", "10 0 2 opener.s\r\n");
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("opener.s", "{ Init[ () { SetUseText(41); } ] OnUse[ () { OpenMenu(\"talk\"); } ] }");
        WriteText("quiet.s", "{ Init[ () { SetUseText(41); } ] OnUse[ () { OpenMenu(\"talk\"); } ] }");
        WriteText("bare.s", "{ OnUse[ () { OpenMenu(\"talk\"); } ] }");

        var talk = Menu(Populate(), "talk_s_Menu");

        Assert.Equal(DefaultNameLines, Lines(talk, "OpenerNames"));
    }

    /// <summary>
    ///     An Init the statement cut leaves unstructured (an if with no brace): OpenerNames lists its SetName and
    ///     SetUseText calls as the reader lists them, the one in a braced if marked conditional, and says Init is
    ///     unstructured. The SetName after the braceless if is not marked: the reader marks a call conditional only inside
    ///     a block a brace opens. Catches: no names for such an opener.
    /// </summary>
    [Fact]
    public void AnUnstructuredInitUsesTheReadersCalls()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("opener.s",
            "{\r\n Init[ ()\r\n {\r\n  if(a) SetName(40);\r\n  if(b) { SetUseText(41); }\r\n } ]\r\n OnUse[ () { OpenMenu(\"talk\"); } ]\r\n}");

        var talk = Menu(Populate(), "talk_s_Menu");

        Assert.Equal(
            "opener.s: SetName(40) \"Gate shut.\", line 4; SetUseText(41) \"Leave.\", line 5, conditional (Init is unstructured)",
            talk.Fields["OpenerNames"]);
    }

    /// <summary>
    ///     300 scripts open talk.s and the first 256 of them talk2.s too: talk's OpenedBy and OpenerNames show 256 lines
    ///     then <c>... and 44 more</c>, its Openers counts all 300; talk2's show exactly their 256 lines with no count.
    ///     Catches: a cut at 64; a silent cut; the bound compared with >=.
    /// </summary>
    [Fact]
    public void OpenedByIsBoundedAndSaysHowManyMore()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("talk2.s", "{ Init[ () { AddStaticItem(41); } ] }");
        for (var i = 0; i < 300; i++)
        {
            var calls = i < 256 ? "OpenMenu(\"talk\"); OpenMenu(\"talk2\");" : "OpenMenu(\"talk\");";
            WriteText(string.Create(CultureInfo.InvariantCulture, $"o{i:D3}.s"), "{ OnUse[ () { " + calls + " } ] }");
        }

        var records = Populate();

        var talk = Menu(records, "talk_s_Menu");
        var openedBy = Lines(talk, "OpenedBy");
        Assert.Equal(257, openedBy.Length);
        Assert.Equal("o000.s, OnUse line 1: loaded by no row", SourceFacts(openedBy[0]));
        Assert.Equal("o255.s, OnUse line 1: loaded by no row", SourceFacts(openedBy[255]));
        Assert.Equal("... and 44 more", openedBy[256]);
        var names = Lines(talk, "OpenerNames");
        Assert.Equal(257, names.Length);
        Assert.Equal("... and 44 more", names[256]);
        Assert.Equal("300 opening calls in 300 scripts (see OpenedBy)", talk.Fields["Openers"]);

        var talk2 = Lines(Menu(records, "talk2_s_Menu"), "OpenedBy");
        Assert.Equal(256, talk2.Length);
        Assert.Equal("o255.s, OnUse line 1: loaded by no row", SourceFacts(talk2[^1]));
    }

    /// <summary>
    ///     One script with three OpenMenu calls of talk.s in two members: three OpenedBy lines in line order, one
    ///     OpenerNames line, and Openers counts one script. Catches: "1 scripts"; one line per caller.
    /// </summary>
    [Fact]
    public void OneScriptCanOpenManyTimes()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("one.s",
            "{\r\n A[ () { OpenMenu(\"talk\"); } ]\r\n B[ () { OpenMenu(\"talk\");\r\n  OpenMenu(\"talk\"); } ]\r\n}");

        var talk = Menu(Populate(), "talk_s_Menu");

        Assert.Equal("3 opening calls in 1 script (see OpenedBy)", talk.Fields["Openers"]);
        Assert.Equal(ThreeCallsOfOneScript, Lines(talk, "OpenedBy").Select(SourceFacts));
        Assert.Equal("one.s: no Init", talk.Fields["OpenerNames"]);
    }

    /// <summary>
    ///     A CreateMenu and a SetPrevMenu of pick.s: two AlsoNamedBy lines with the name as written; no OpenedBy,
    ///     OpenerNames or Where; Openers says no opening call; no NamedByNothing; the caller's Opens lists both. Catches:
    ///     NamedByNothing for a script CreateMenu names; a CreateMenu counted as an opening.
    /// </summary>
    [Fact]
    public void CreateMenuAndSetPrevMenuAreNamingsButNotOpenings()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("pick.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("main.s",
            "{\r\n Init[ () { CreateMenu(\"Pick\"); } ]\r\n Back[ () { SetPrevMenu(\"pick\"); } ]\r\n}");

        var records = Populate();

        var pick = Menu(records, "pick_s_Menu");
        Assert.Equal(PickAlsoNamedBy, Lines(pick, "AlsoNamedBy").Select(SourceFacts));
        Assert.Equal(NoOpening, pick.Fields["Openers"]);
        Assert.All(OpenerFields, field => Assert.False(pick.Fields.ContainsKey(field)));
        Assert.False(pick.Fields.ContainsKey("NamedByNothing"));
        Assert.Equal(MainOpens, Lines(Script(records, "main_s"), "Opens"));
    }

    /// <summary>
    ///     The shape of a member list whose method closes its body but not its bracket: the next member's tokens are
    ///     skipped up to the next bracket, and an OpenMenu of talk.s among them. talk's record lists it apart, gains no
    ///     OpenedBy and no "named by a script" in Basis, and is not named by nothing; the caller's Opens says where it
    ///     stands. Catches: the skipped call counted as an opening or as a naming of the rule; the call lost.
    /// </summary>
    [Fact]
    public void ANamingInSkippedTokensIsListedApart()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("blan.s",
            "{\r\n Init[ (s) { } ]\r\n OnHit[ (s) { a(); }\r\n OnUse[ (s) { OpenMenu(\"talk\"); } ]\r\n OnKilled[ () { } ]\r\n}");

        var records = Populate();

        var talk = Menu(records, "talk_s_Menu");
        Assert.Equal(
            "blan.s line 4: OpenMenu in tokens BMT's reader skipped (see that script's Skipped)",
            talk.Fields["NamedInSkippedTokens"]);
        Assert.False(talk.Fields.ContainsKey("OpenedBy"));
        Assert.False(talk.Fields.ContainsKey("NamedByNothing"));
        Assert.Equal(NoOpening, talk.Fields["Openers"]);
        Assert.Equal("adds items", talk.Fields["Basis"]);
        Assert.Equal("line 4, in tokens BMT's reader skipped: OpenMenu(\"talk\") -> talk.s",
            Script(records, "blan_s").Fields["Opens"]);
    }

    /// <summary>
    ///     An OpenMenu whose name no file has: the caller's Opens says so; no menu record gains a line from it, and the
    ///     caller gets no menu record. Catches: a guessed target; a record for the name.
    /// </summary>
    [Fact]
    public void AnUnresolvedNameIsShownOnTheCallerOnly()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");
        WriteText("lost.s", "{ OnUse[ () { OpenMenu(\"nowhere\"); } ] }");

        var records = Populate();

        Assert.Equal("OnUse line 1: OpenMenu(\"nowhere\") -> no script of this name (BMT's name rule)",
            Script(records, "lost_s").Fields["Opens"]);
        var talk = Assert.Single(records, static r => r.RecordType == ShadowkeyRecordSource.MenuRecordType);
        Assert.Equal("talk_s_Menu", talk.EditorId);
        Assert.Equal(NamedByNothing, talk.Fields["NamedByNothing"]);
        Assert.False(talk.Fields.ContainsKey("OpenedBy"));
    }

    [Fact]
    public void TheRequestedFileOwnsItsBackMemberAndRetainsTheSourceReference()
    {
        WriteRootMarker();
        WriteText("first.s", """{ Go[ () { GetPlayer().OpenMenu("Dir\\\\First.Page.s"); } ] }""");
        WriteText(@"Dir\First.Page.s", "{ FirstBack[ () { } ] }");
        WriteText(@"Dir\First.Page.s.s", "{\n FirstBack[ () { AddStaticItem(1); } ] MenuBack[ () { } ] }");
        var records = Populate();
        var page = records.Single(record => record.RecordType == "SMNU" &&
            Equals(record.Fields["Script"], @"Dir\First.Page.s"));
        var opened = (string)page.Fields["OpenedBy"]!;
        Assert.Contains("""authored "Dir\\\\First.Page.s" """.TrimEnd(), opened, StringComparison.Ordinal);
        Assert.Contains("""source reference "dir\first.page.s" """.TrimEnd(), opened, StringComparison.Ordinal);
        Assert.Contains("""requested "Dir\First.Page.s.s" (install file "Dir\First.Page.s.s")""", opened, StringComparison.Ordinal);
        Assert.Contains("""Back requests "FirstBack" (script member, line 2)""", opened, StringComparison.Ordinal);
        Assert.DoesNotContain("MenuBack", opened, StringComparison.Ordinal);
        Assert.Contains("widget", (string)page.Fields["Reading"]!, StringComparison.Ordinal);
        var actual = records.Single(record => record.RecordType == "SMNU" &&
            Equals(record.Fields["Script"], @"Dir\First.Page.s.s"));
        Assert.StartsWith("no OpenMenu call targets this file by the source-reference rule", (string)actual.Fields["Openers"]!, StringComparison.Ordinal);
        Assert.Contains("Loader spelling from first.s", (string)actual.Fields["Openers"]!, StringComparison.Ordinal);
        Assert.False(actual.Fields.ContainsKey("OpenedBy"));
        Assert.Contains("source-reference rule", (string)actual.Fields["NamedByNothing"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void ReceiverAndMembershipBoundOpeningClaims()
    {
        WriteRootMarker();
        WriteText("start.s", """{ Go[ () { GetPlayer().OpenMenu("One"); } ] }""");
        WriteText("One.s", """{ Go[ () { OpenMenu("Two"); } ] }""");
        WriteText("Two.s", "{ TwoBack[ 1 ] TwoBack[ () { } ] }");
        WriteText("shadow.s", """{ Init[ 1 ] Init[ () { GetPlayer().OpenMenu("Two"); } ] }""");
        WriteText("registry.s", """{ Go[ () { CreateMenu("Screen"); SetPrevMenu("Screen"); } ] }""");
        WriteText("Screen.s", """{ Go[ () { OpenMenu("Existing"); } ] }""");
        WriteText("Existing.s", "{ MenuBack[ () { } ] }");
        var records = Populate();
        var two = Lines(Menu(records, "two_s_Menu"), "OpenedBy");
        Assert.Contains(two, line => line.Contains("menu open; Init(), then OnDisplay(); null opener", StringComparison.Ordinal) &&
            line.Contains("first declaration has no kept method, line 1", StringComparison.Ordinal));
        Assert.Contains(two, line => line.Contains("source call only; receiver route unproven", StringComparison.Ordinal) &&
            line.Contains("Back target unknown", StringComparison.Ordinal));
        Assert.Contains("existing screen selected on a hit", (string)Menu(records, "existing_s_Menu").Fields["OpenedBy"]!,
            StringComparison.Ordinal);
        var registered = (string)Menu(records, "screen_s_Menu").Fields["AlsoNamedBy"]!;
        Assert.Contains("registry miss", registered, StringComparison.Ordinal);
        Assert.Contains("no script load by this call", registered, StringComparison.Ordinal);
    }

    // The pre-existing assertions pin the author, placement and condition portions of the extended lines.
    private static string SourceFacts(string line)
    {
        var details = line.IndexOf("; source reference ", StringComparison.Ordinal);
        var condition = line.IndexOf("; within ", StringComparison.Ordinal);
        return details < 0 ? line : line[..details] + (condition > details ? line[condition..] : "");
    }

    /// <summary>
    ///     A menu script no call names: NamedByNothing states it, in words that claim nothing of the program, and Openers
    ///     says no opening call; the Reading holds the two sentences on names and on SetUseText and SetName (later
    ///     sentences may follow them). Catches: "never opened"; NamedByNothing left out; the Reading not extended.
    /// </summary>
    [Fact]
    public void NamedByNothingIsAFact()
    {
        WriteRootMarker();
        Write("stringtable.eng", Table(FixtureEntries()));
        WriteText("talk.s", "{ Init[ () { AddStaticItem(40); } ] }");

        var talk = Menu(Populate(), "talk_s_Menu");

        Assert.Equal(NamedByNothing, talk.Fields["NamedByNothing"]);
        Assert.Empty(ShadowkeyMenuRecordsTests.ForbiddenWordsIn(NamedByNothing));
        Assert.Equal(NoOpening, talk.Fields["Openers"]);
        Assert.False(talk.Fields.ContainsKey("OpenedBy"));
        Assert.Contains(ReadingAdded, (string)talk.Fields["Reading"]!, StringComparison.Ordinal);
    }

    private List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(_root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static GenericEsmRecord Menu(List<GenericEsmRecord> records, string editorId)
    {
        return records.Single(r => r.RecordType == ShadowkeyRecordSource.MenuRecordType && r.EditorId == editorId);
    }

    private static GenericEsmRecord Script(List<GenericEsmRecord> records, string editorId)
    {
        return records.Single(r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType && r.EditorId == editorId);
    }

    private static string[] Lines(GenericEsmRecord record, string field)
    {
        return ((string)record.Fields[field]!).Split('\n');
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

    /// <summary>A 0-byte <c>models.idx</c>: the file the source finds its root by when no zone is present.</summary>
    private void WriteRootMarker()
    {
        Write("models.idx", []);
    }

    /// <summary>Writes a text file below the temporary directory, one byte per character (Latin-1).</summary>
    private void WriteText(string relative, string text)
    {
        Write(relative, Encoding.Latin1.GetBytes(text));
    }

    /// <summary>Writes a file below the temporary directory; a backslash in <paramref name="relative" /> is a folder.</summary>
    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>A zone: a <c>.zon</c> with no rectangle and its <c>.ent</c>.</summary>
    private void WriteZone(string stem, byte[] ent)
    {
        Write(stem + ".zon", new byte[2]);
        Write(stem + ".ent", ent);
    }

    private static byte[] Ent(params byte[][] rows)
    {
        var bytes = new byte[4 + 72 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i].CopyTo(bytes.AsSpan(4 + i * 72));
        }

        return bytes;
    }

    /// <summary>One 72-byte <c>.ent</c> row: scale 256 at +24, the id at +28, "noname" at +32, the script at +40.</summary>
    private static byte[] Row(uint entityId, string script)
    {
        var record = new byte[72];
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(24), 256);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(26), 0xCCCC);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28), entityId);
        WriteFixedText(record.AsSpan(32, 8), "noname");
        WriteFixedText(record.AsSpan(40, 32), script);
        return record;
    }

    /// <summary>A fixed-width text field: the text, a NUL, then 0xCC fill, as the game's editor wrote them.</summary>
    private static void WriteFixedText(Span<byte> field, string text)
    {
        field.Fill(0xCC);
        var bytes = Encoding.Latin1.GetBytes(text);
        bytes.AsSpan(0, Math.Min(bytes.Length, field.Length)).CopyTo(field);
        if (bytes.Length < field.Length)
        {
            field[bytes.Length] = 0;
        }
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
