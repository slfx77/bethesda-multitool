using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Shadowkey menu records (<c>SMNU</c>) on the retail application
///     directory, mounted through <see cref="LooseFileSystem" /> as <c>ShadowkeyRecordSourceRetailTests</c> mounts it.
///     Every expected value is a measurement by census scripts whose member walk copies the reader's and whose statement
///     cut is their own, written and run apart from this code, under <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/</c>:
///     reader-walk.txt (R2), menu-totals.txt (R3), editor-ids-r8.txt (R8), review-r10.txt to review-r14.txt (R10 to
///     R14) and strings-eng.tsv (M1: line n + 1 holds id n), cited at each pin; the two whole records of DESIGN-R4.md
///     section 1.3.1 are held to those outputs line by line. Every pin waits for the first
///     real-data run of the BUILT package; a difference there is investigated against the rule, never repinned to what
///     the product prints. None is exposed to the one unstructured method (crypt1\brazier.s OnUse, review-r11.txt line
///     15): brazier.s holds no item and no marker call (menu-totals.txt lines 40 to 539 and 959 to 997 do not list it),
///     and its one naming call is counted by the reader's Calls, as the census counts it. Lines count CR LF, LF and a
///     lone CR each as one line end.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyMenuRecordsRetailTests
{
    /// <summary>The 18 scripts of the union that hold no item statement (menu-totals.txt lines 21 to 38).</summary>
    private static readonly string[] NoItemScripts =
    [
        "actionqueue.s",
        "buysell.s",
        "charactermanager.s",
        "configkeys.s",
        @"dstar_e\pit_boss_battle.s",
        @"glcrcrwl\loot3.s",
        "inventory.s",
        @"menus\choosecharactermenu.s",
        @"menus\chooseportraitmenu.s",
        @"menus\chooseracemenu.s",
        @"menus\classsummary.s",
        @"menus\dropgoldmenu.s",
        @"menus\loadingscreen.s",
        @"menus\namechar.s",
        "questlog.s",
        "removequeue.s",
        "statsscreen.s",
        @"twilite\loot4.s"
    ];

    /// <summary>The five files the reader refuses (reader-walk.txt lines 107 to 111).</summary>
    private static readonly string[] RefusedScripts =
    [
        @"delfhide\chest_verminbomb.s",
        @"delfhide\chest_warpaint.s",
        @"delfhide\lockeddoor_10.s",
        @"delfhide\lockeddoor_5.s",
        @"erthcave\skyrim.s"
    ];

    /// <summary>Choices with neither a native nor an exact script target.</summary>
    private static readonly (string EditorId, string Target)[] OtherMissingTargets =
    [
        ("menus_hostgamemenu_s_Menu", "-> \"ExitMenu\" ("),
        ("twilite_noloot_s_Menu", "-> \"MenuQuit\" ("),
        ("villagerconvo_s_Menu", "-> \"YesResponse\" (")
    ];

    /// <summary>The fields whose whole text is the record's own wording.</summary>
    private static readonly string[] OwnFields = ["Summary", "Basis", "Notes", "NamedByNothing"];

    /// <summary>The fields the budgets cut.</summary>
    private static readonly string[] CutFields = ["Lines", "Conditions", "Items"];

    /// <summary>The items in the else of an if on a return's path (review-r14.txt lines 4 to 29), by key, member and line.</summary>
    private static readonly (string Key, string Member, int Line)[] ElseOfReturnItems =
    [
        ("heather_locket_convo.s", "Init", 47),
        ("heather_locket_convo.s", "Init", 48),
        ("heather_locket_convo.s", "Init", 49),
        ("heather_locket_convo.s", "Init", 58),
        ("heather_locket_convo.s", "Init", 59),
        ("heather_locket_convo.s", "Init", 60),
        ("heather_locket_convo.s", "Init", 66),
        ("heather_locket_convo.s", "Init", 67),
        ("heather_locket_convo.s", "Init", 68),
        ("heather_locket_convo.s", "Init", 69),
        (@"dstar_e\thief_lootmenu.s", "UpdateMenu", 44),
        (@"dstar_e\thief_lootmenu.s", "UpdateMenu", 45),
        ("lootmenu.s", "UpdateMenu", 56),
        ("lootmenu.s", "UpdateMenu", 57),
        (@"lothna\get_quest44_convo.s", "Init", 23),
        (@"lothna\get_quest44_convo.s", "Init", 24),
        (@"lothna\get_quest44_convo.s", "Init", 25),
        (@"lothna\get_quest44_convo.s", "Init", 26),
        (@"raiders\shadowlootaxe.s", "UpdateMenu", 47),
        (@"raiders\shadowlootaxe.s", "UpdateMenu", 48),
        (@"raiders\shadowlootmana.s", "UpdateMenu", 46),
        (@"raiders\shadowlootmana.s", "UpdateMenu", 47),
        (@"raiders\shadowlootmenu.s", "UpdateMenu", 46),
        (@"raiders\shadowlootmenu.s", "UpdateMenu", 47),
        (@"twilite\lootmenu1.s", "UpdateMenu", 49),
        (@"twilite\lootmenu1.s", "UpdateMenu", 50)
    ];

    /// <summary>The six of those items whose else lies inside their variant, the body (review-r15.txt lines 14 to 17, 26, 27).</summary>
    private static readonly HashSet<(string Key, int Line)> ElseInsideTheVariant =
    [
        (@"dstar_e\thief_lootmenu.s", 44),
        (@"dstar_e\thief_lootmenu.s", 45),
        ("lootmenu.s", 56),
        ("lootmenu.s", 57),
        (@"raiders\shadowlootmenu.s", 46),
        (@"raiders\shadowlootmenu.s", 47)
    ];

    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    /// <summary>
    ///     almatheaconvo.s's Lines (DESIGN-R4.md section 1.3.1, worked example 1). Member lines: review-r10.txt lines 25
    ///     to 30; keyword lines and heads: lines 32 to 54; the lines of the opening braces: lines 33 to 55; the item and
    ///     ClearMenu lines: lines 56 to 105; every statement of each method: review-r11.txt lines 18 to 74; the texts:
    ///     strings-eng.tsv lines 179 to 200, 835, 3986 and 3987. The headers are the readings of those heads (C2 and C5,
    ///     merged): the six ifs and five elses of Init, each else paired with the if whose close it follows, are those of
    ///     review-r10.txt lines 32 to 55, and the whole file is SK-MENU-CONDITIONS/measure/almatheaconvo.s.txt (its
    ///     lines 7 to 72): every head is GetPlayer().saved_EndGame = 1 or one GetPlayer() quest call alone.
    /// </summary>
    private static readonly string[] AlmatheaLines =
    [
        "Init (line 3), 7 variants:",
        "  1, line 6: when player saved_EndGame = 1; no ClearMenu before",
        "    \"It feels as if a great burden has been lifted from our shoulders. Dragonstar is prospering, and in return so are we. I have a feeling you've had something to do with it...\"",
        "    \"-----\"",
        "    > \"More\" -> End1",
        "  2, line 14: when player saved_EndGame != 1 and quest 2 completed",
        "    \"Northblade blood runs swiftly within you. All blessings to you.\"",
        "    \"-----\"",
        "    > \"And blessings to you.\" -> MenuQuit",
        "  3, line 23: when player saved_EndGame != 1 and quest 2 not completed and quest 2 solved; no ClearMenu before",
        "    \"The whole village owes you a debt of gratitude, but this is all our temple can afford.\"",
        "    \"-----\"",
        "    > \"More\" -> MoreResponse",
        "  4, line 31: when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 assigned",
        "    \"Rest if you must, but the villagers' lives hang by a thread.\"",
        "    \"-----\"",
        "    > \"I will save them.\" -> MenuQuit",
        "  5, line 41: when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 not assigned and quest 1 solved",
        "    \"Bandits have taken many of our villagers. Can you rescue them?\"",
        "    \"-----\"",
        "    > \"I can try.\" -> YesResponse",
        "    > \"Not now, sorry.\" -> MenuQuit",
        "  6, line 51: when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 not assigned and quest 1 not solved and quest 1 assigned",
        "    \"Acolyte Menlin has put her faith in you. Blessings on your hunt for our herbs.\"",
        "    \"-----\"",
        "    > \"Thanks, Priestess.\" -> MenuQuit",
        "  7, line 60: when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 not assigned and quest 1 not solved and quest 1 not assigned",
        "    \"We could use your help returning herbs to the temple. Please talk to Menlin.\"",
        "    \"-----\"",
        "    > \"Talk it is then.\" -> MenuQuit",
        "End1 (line 73):",
        "    \"We are grateful to have you back. Thank you for everything you've done for us.\"",
        "    \"-----\"",
        "    > \"My pleasure.\" -> \"Quit\" (menu method: closes this menu)",
        "MoreResponse (line 81):",
        "    \"Azra's Crossing lives again.\"",
        "    \"You gain 1500 experience.\"",
        "    \"You gain 500 gold.\"",
        "    \"-----\"",
        "    > \"Great!\" -> MenuQuit",
        "    ! GetPlayer().StatModXP(1500);",
        "    ! GetPlayer().StatModGold(500);",
        "    ! GetPlayer().SetQuestCompleted(2);",
        "YesResponse (line 94):",
        "    ! GetPlayer().SetQuestAssigned(2,true);",
        "    \"Delfran will surely kill them if you cannot rescue them.\"",
        "    \"-----\"",
        "    > \"Where is Delfran?\" -> WhereResponse",
        "    > \"I'm on it.\" -> MenuQuit",
        "WhereResponse (line 104):",
        "    \"Delfran's Hideout is rumored to be northwest of here. If you reach Ghast's Pass, you've gone too far.\"",
        "    \"-----\"",
        "    > \"I'm on it.\" -> MenuQuit",
        "MenuQuit (line 112), no item:",
        "    ! Quit();"
    ];

    /// <summary>
    ///     almatheaconvo.s's Conditions (the keyword lines: review-r10.txt lines 32 to 54), each stored head and, after
    ///     =&gt;, the reading its Lines header prints (without "no ClearMenu before").
    /// </summary>
    private static readonly string[] AlmatheaConditions =
    [
        "Init.1, line 6: if (GetPlayer().saved_EndGame = 1) [line 5] => when player saved_EndGame = 1",
        "Init.2, line 14: else of if (GetPlayer().saved_EndGame = 1) [line 11]; if (GetPlayer().QuestCompleted(2)) [line 13] => when player saved_EndGame != 1 and quest 2 completed",
        "Init.3, line 23: else of if (GetPlayer().saved_EndGame = 1) [line 11]; else of if (GetPlayer().QuestCompleted(2)) [line 20]; if (GetPlayer().QuestSolved(2)) [line 22] => when player saved_EndGame != 1 and quest 2 not completed and quest 2 solved",
        "Init.4, line 31: else of if (GetPlayer().saved_EndGame = 1) [line 11]; else of if (GetPlayer().QuestCompleted(2)) [line 20]; else of if (GetPlayer().QuestSolved(2)) [line 28]; if (GetPlayer().QuestAssigned(2)) [line 30] => when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 assigned",
        "Init.5, line 41: else of if (GetPlayer().saved_EndGame = 1) [line 11]; else of if (GetPlayer().QuestCompleted(2)) [line 20]; else of if (GetPlayer().QuestSolved(2)) [line 28]; else of if (GetPlayer().QuestAssigned(2)) [line 37]; if (GetPlayer().QuestSolved(1)) [line 40] => when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 not assigned and quest 1 solved",
        "Init.6, line 51: else of if (GetPlayer().saved_EndGame = 1) [line 11]; else of if (GetPlayer().QuestCompleted(2)) [line 20]; else of if (GetPlayer().QuestSolved(2)) [line 28]; else of if (GetPlayer().QuestAssigned(2)) [line 37]; else of if (GetPlayer().QuestSolved(1)) [line 48]; if (GetPlayer().QuestAssigned(1)) [line 50] => when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 not assigned and quest 1 not solved and quest 1 assigned",
        "Init.7, line 60: else of if (GetPlayer().saved_EndGame = 1) [line 11]; else of if (GetPlayer().QuestCompleted(2)) [line 20]; else of if (GetPlayer().QuestSolved(2)) [line 28]; else of if (GetPlayer().QuestAssigned(2)) [line 37]; else of if (GetPlayer().QuestSolved(1)) [line 48]; else of if (GetPlayer().QuestAssigned(1)) [line 59] => when player saved_EndGame != 1 and quest 2 not completed and quest 2 not solved and quest 2 not assigned and quest 1 not solved and quest 1 not assigned"
    ];

    /// <summary>almatheaconvo.s's Items (the call lines and arguments: review-r10.txt lines 56 to 105).</summary>
    private static readonly string[] AlmatheaItems =
    [
        "Init.1.1, line 7: static, string 3985; no ClearMenu before",
        "Init.1.2, line 8: static, string 179; no ClearMenu before",
        "Init.1.3, line 9: choice, string 182 -> End1 (member, line 73); no ClearMenu before",
        "Init.2.1, line 16: static, string 178",
        "Init.2.2, line 17: static, string 179, then false",
        "Init.2.3, line 18: choice, string 180 -> MenuQuit (member, line 112)",
        "Init.3.1, line 24: static, string 181; no ClearMenu before",
        "Init.3.2, line 25: static, string 179, then false; no ClearMenu before",
        "Init.3.3, line 26: choice, string 182 -> MoreResponse (member, line 81); no ClearMenu before",
        "Init.4.1, line 33: static, string 183",
        "Init.4.2, line 34: static, string 179, then false",
        "Init.4.3, line 35: choice, string 184 -> MenuQuit (member, line 112)",
        "Init.5.1, line 43: static, string 185",
        "Init.5.2, line 44: static, string 179, then false",
        "Init.5.3, line 45: choice, string 186 -> YesResponse (member, line 94)",
        "Init.5.4, line 46: choice, string 187 -> MenuQuit (member, line 112)",
        "Init.6.1, line 54: static, string 188",
        "Init.6.2, line 55: static, string 179, then false",
        "Init.6.3, line 56: choice, string 189 -> MenuQuit (member, line 112)",
        "Init.7.1, line 62: static, string 190",
        "Init.7.2, line 63: static, string 179, then false",
        "Init.7.3, line 64: choice, string 191 -> MenuQuit (member, line 112)",
        "End1.1.1, line 76: static, string 3986",
        "End1.1.2, line 77: static, string 179",
        "End1.1.3, line 78: choice, string 834 -> \"Quit\" (menu method: closes this menu)",
        "MoreResponse.1.1, line 84: static, string 192",
        "MoreResponse.1.2, line 85: static, string 193",
        "MoreResponse.1.3, line 86: static, string 194",
        "MoreResponse.1.4, line 87: static, string 179, then false",
        "MoreResponse.1.5, line 88: choice, string 195 -> MenuQuit (member, line 112)",
        "YesResponse.1.1, line 98: static, string 196",
        "YesResponse.1.2, line 99: static, string 179, then false",
        "YesResponse.1.3, line 100: choice, string 197 -> WhereResponse (member, line 104)",
        "YesResponse.1.4, line 101: choice, string 198 -> MenuQuit (member, line 112)",
        "WhereResponse.1.1, line 107: static, string 199",
        "WhereResponse.1.2, line 108: static, string 179, then false",
        "WhereResponse.1.3, line 109: choice, string 198 -> MenuQuit (member, line 112)"
    ];

    /// <summary>
    ///     lootmenu.s's Lines (DESIGN-R4.md section 1.3.1, worked example 2), every part Measured: every statement, head,
    ///     else and item argument with its line and its source on one line, review-r12.txt lines 3 to 50; the blocks
    ///     (which brace closes which, the statement each block holds: the body holds the AddMenuItem of line 74 after the
    ///     while, line 71 stands inside the while), review-r13.txt lines 2 to 55, and every else follows the close of an
    ///     if of the same parent, lines 13, 43 and 50; the texts: strings-eng.tsv lines 529, 715 and 4080. The readings:
    ///     no rule reads the heads of review-r12.txt lines 10, 20, 28 and 37 (calls, and a name followed by a dot), so
    ///     those ifs keep their stored form and their elses (lines 12, 32 and 39) read "not (head)" by C5; the while
    ///     (source line 61, review-r12.txt line 36) reads Item as a bare name, since its last assignment before the while
    ///     is an assigned call (source line 60, review-r12.txt line 35) and the statement of source line 71
    ///     (review-r12.txt line 41; review-r13.txt line 52), inside the while, assigns it again.
    /// </summary>
    private static readonly string[] LootmenuLines =
    [
        "Init (line 2), no item:",
        "    ! UpdateMenu();",
        "    (2 other statements)",
        "LootExit (line 10), no item:",
        "    ! QuitAndDestroyOpener();  (in if ((GetOpener().GetFirst() = null) and (GetOpener().GetDestroy())))",
        "    ! QueryDestroy();  (when not ((GetOpener().GetFirst() = null) and (GetOpener().GetDestroy())))",
        "SelectItem (line 24), no item:",
        "    ! GetPlayer().PickupItem( Object );",
        "    ! GetOpener().RemoveObject( Object );",
        "    ! GetPlayer().PlaySound( 101 );  (in if (GetOpener().GetTemplate() != 306))",
        "    ! UpdateMenu();",
        "    ! return;",
        "    (2 other statements)",
        "UpdateMenu (line 42):",
        "    ! LootExit();  (in if (Opener.GetFirst() = null))",
        "    ! return;  (in if (Opener.GetFirst() = null))",
        "    \"Select item to Pickup\"  (when not (Opener.GetFirst() = null))",
        "    \" \"  (when not (Opener.GetFirst() = null))",
        "    > <Item.GetQuantity() # \" \" # Item.GetName()> -> SelectItem  (repeated while Item (a bare name) != null; in if (Item.GetQuantity() != 1); after the return at line 52)",
        "    > <Item.GetName()> -> SelectItem  (repeated while Item (a bare name) != null; when not (Item.GetQuantity() != 1); after the return at line 52)",
        "    > \"Okay\" -> LootExit  (after the return at line 52)",
        "    (4 other statements)",
        "LootMenuBack (line 77), no item:",
        "    ! Quit();"
    ];

    /// <summary>
    ///     517 menu records (menu-totals.txt line 19); Basis names "adds items" on 499 (line 8), "named by a script" on
    ///     418 (line 9) and a marker call or the OnDisplay member on 38 (line 13); the 18 whose Summary says that no member
    ///     adds an item are exactly those of lines 21 to 38. Catches: menus for items only (499); the first walk's 500;
    ///     named scripts left out; a marker rule that counts heads or receivers.
    /// </summary>
    [Fact]
    public void TheMenuRecordsAreTheUnionOfTheRule()
    {
        var menus = Menus(Populate());

        Assert.Equal(517, menus.Count);
        Assert.Equal(499, menus.Count(static r => Basis(r).Contains("adds items", StringComparison.Ordinal)));
        Assert.Equal(418, menus.Count(static r => Basis(r).Contains("named by a script", StringComparison.Ordinal)));
        Assert.Equal(38, menus.Count(static r => Basis(r).Contains("calls ", StringComparison.Ordinal) ||
                                                 Basis(r).Contains("has a member named OnDisplay", StringComparison.Ordinal)));
        var noItem = menus
            .Where(static r => ((string)r.Fields["Summary"]!).StartsWith("no member adds an item;",
                StringComparison.Ordinal))
            .Select(KeyOf)
            .Order(StringComparer.Ordinal);
        Assert.Equal(NoItemScripts.Order(StringComparer.Ordinal), noItem);
    }

    /// <summary>
    ///     517 distinct FormIDs, each in domain 0x77 with the low 24 bits of its script's record, and 517 EditorIDs
    ///     distinct ignoring case among themselves and from every other record's (editor-ids-r8.txt lines 59 and 60).
    ///     Catches: an index by position; another domain; an EditorID equal to a zone's or a mesh's.
    /// </summary>
    [Fact]
    public void EveryMenuHasItsScriptsIndexAndAUniqueEditorId()
    {
        var records = Populate();
        Assert.Equal(16562, records.Count);
        Assert.Equal(1535, records.Count(record => record.RecordType == ShadowkeyRecordSource.ScriptRecordType));
        Assert.Equal(4082, records.Count(record => record.RecordType == ShadowkeyRecordSource.StringRecordType));
        var menus = Menus(records);
        var scripts = records.Where(static r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType)
            .ToDictionary(static r => ShadowkeyScriptFiles.Normalize((string)r.Fields["File"]!), StringComparer.Ordinal);
        var others = new HashSet<string>(
            records.Where(static r => r.RecordType != ShadowkeyRecordSource.MenuRecordType && r.EditorId is not null)
                .Select(static r => r.EditorId!),
            StringComparer.OrdinalIgnoreCase);

        Assert.Equal(517, menus.Select(static r => r.FormId).Distinct().Count());
        Assert.All(menus, static r => Assert.Equal((byte)0x77, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(menus, r => Assert.Equal(scripts[KeyOf(r)].FormId & 0xFFFFFFu, r.FormId & 0xFFFFFFu));
        Assert.Equal(517, menus.Select(static r => r.EditorId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Empty(menus.Where(r => others.Contains(r.EditorId!)).Select(static r => r.EditorId));
    }

    /// <summary>
    ///     The member header lines of pages over all menu records (a line with no leading blank that ends with a colon and
    ///     is not a no-item or unstructured header) number 1,293; erthcave\skelosteeth.s's Init holds 96 items; cheatmenu.s
    ///     prints 65 member lines (reader-walk.txt line 170). Catches: the first walk's 1,291; a page per variant.
    /// </summary>
    [Fact]
    public void ThePagesFollowTheCensus()
    {
        var menus = Menus(Populate());

        Assert.Equal(1293, menus.Sum(static r => Lines(r, "Lines").Count(IsPageHeader)));
        Assert.Equal(96, Lines(ByEditorId(menus, "erthcave_skelosteeth_s_Menu"), "Items")
            .Count(static line => line.StartsWith("Init.", StringComparison.Ordinal)));
        Assert.Equal(65, Lines(ByEditorId(menus, "cheatmenu_s_Menu"), "Lines")
            .Count(static line => line.Length > 0 && line[0] != ' '));
    }

    /// <summary>
    ///     No Lines, Conditions or Items field of a retail menu record is cut, nor stands in for the total budget
    ///     (Inferred, not measured: of the order of 1 to 3 million characters in all before the readings, DESIGN-R4.md
    ///     section 1.3.8; each Conditions line now adds its reading, which about doubles that field, and a Lines header's
    ///     reading is of the order of the stored head it replaces, so the total stays below twice that (under about 2 to
    ///     6 million) against the 8,388,608 bound; whether one field passes 65,536 is not known); the largest field length
    ///     is written to the test output. The page, target and text pins above rest on it. Catches: a field cut on retail
    ///     that would hide lines from those pins.
    /// </summary>
    [Fact]
    public void NoRetailFieldIsCut()
    {
        var menus = Menus(Populate());
        var largest = 0;
        var cut = new List<string>();

        foreach (var record in menus)
        {
            foreach (var field in CutFields)
            {
                if (record.Fields.GetValueOrDefault(field) is not string text)
                {
                    continue;
                }

                largest = Math.Max(largest, text.Length);
                if (text.Contains(" more lines not shown (the field's", StringComparison.Ordinal) ||
                    text.StartsWith("(not kept: ", StringComparison.Ordinal))
                {
                    cut.Add(record.EditorId + " " + field);
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            "largest Lines, Conditions or Items field: " + largest.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(517, menus.Count);
        Assert.Empty(cut);
    }

    /// <summary>
    ///     The (record, member) pairs with an item not cleared number 227 (reader-walk.txt line 171: members that add an
    ///     item with no ClearMenu statement before it in the same or an enclosing block). Catches: a variant-level rule; a
    ///     ClearMenu in a sibling block counted.
    /// </summary>
    [Fact]
    public void UnclearedItemsFollowTheCensus()
    {
        var menus = Menus(Populate());

        var pairs = menus.SelectMany(static r => Lines(r, "Items")
                .Where(static line => line.EndsWith("; no ClearMenu before", StringComparison.Ordinal))
                .Select(line => (r.EditorId, Member: line[..line.IndexOf('.', StringComparison.Ordinal)])))
            .Distinct()
            .Count();
        Assert.Equal(227, pairs);
    }

    /// <summary>The retail choices split into 2,009 authored targets, 292 native calls, and three unknowns.</summary>
    [Fact]
    public void TargetsFollowTheCensus()
    {
        var menus = Menus(Populate());
        var items = menus.SelectMany(static r => Lines(r, "Items")).ToList();

        Assert.Equal(2304, items.Count(static line => KindOf(line).StartsWith("choice, ", StringComparison.Ordinal)));
        Assert.Equal(2009, items.Count(static line => line.Contains(" (member, line ", StringComparison.Ordinal)));
        foreach (var field in new[] { "Items", "Lines" })
        {
            var lines = menus.SelectMany(record => Lines(record, field)).ToArray();
            Assert.Equal(289, lines.Count(line => line.Contains("\"Quit\" (menu method: closes this menu)", StringComparison.Ordinal)));
            Assert.Equal(2, lines.Count(line => line.Contains("\"QuitToMenu\" (menu method: requests a menu transition)", StringComparison.Ordinal)));
            Assert.Single(lines, line => line.Contains("\"ActuallySaveGame\" (menu method: requests a save)", StringComparison.Ordinal));
            Assert.Equal(3, lines.Count(line => line.Contains("(no script or native menu method found)", StringComparison.Ordinal)));
            foreach (var (editorId, target) in OtherMissingTargets)
            {
                Assert.Contains(Lines(ByEditorId(menus, editorId), field),
                    line => line.Contains(target + "no script or native menu method found)", StringComparison.Ordinal));
            }
        }
        var undriel = Lines(ByEditorId(menus, "undrielconvo1_s_Menu"), "Items");
        foreach (var name in new[] { "MoreResponse", "Trinket2", "Azraspeak", "MenuQuit" })
        {
            Assert.Contains(undriel, line => line.Contains("-> " + name + " (member, line ", StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     Static items 3,824, of which 57 with a string literal; choices with a string literal text 12 (reader-walk.txt
    ///     lines 155 to 168). Catches: a literal read as an expression; the unclosed call counted (3,825).
    /// </summary>
    [Fact]
    public void TextKindsFollowTheCensus()
    {
        var items = Menus(Populate()).SelectMany(static r => Lines(r, "Items")).Select(KindOf).ToList();

        Assert.Equal(3824, items.Count(static kind => kind.StartsWith("static, ", StringComparison.Ordinal)));
        Assert.Equal(57, items.Count(static kind => kind.StartsWith("static, literal \"", StringComparison.Ordinal)));
        Assert.Equal(12, items.Count(static kind => kind.StartsWith("choice, literal \"", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     almatheaconvo.s's whole record: FULL (string 3985 summarized: 59 characters and an ellipsis), Script, Summary,
    ///     Basis (one OpenMenu names it, no CreateMenu or SetPrevMenu: review-r13.txt lines 56 and 233), Lines, Conditions,
    ///     Items, CallsByName, no Notes, no Reading. Catches: ids off by one; an else paired with
    ///     the wrong if; head calls missing from CallsByName; a ClearMenu counted as an entry.
    /// </summary>
    [Fact]
    public void AlmatheaconvoIsReadMemberByMember()
    {
        var record = ByEditorId(Menus(Populate()), "almatheaconvo_s_Menu");

        Assert.Equal("It feels as if a great burden has been lifted from our shou" + (char)0x2026, record.FullName);
        Assert.Equal("almatheaconvo.s", record.Fields["Script"]);
        Assert.Equal("5 pages, 11 variants, 37 items, 4 effects; 1 other member", record.Fields["Summary"]);
        Assert.Equal("adds items; named by a script (OpenMenu)", record.Fields["Basis"]);
        Assert.Equal(AlmatheaLines, Lines(record, "Lines"));
        Assert.Equal(AlmatheaConditions, Lines(record, "Conditions"));
        Assert.Equal(AlmatheaItems, Lines(record, "Items"));
        Assert.Equal("AddStaticItem 24, AddMenuItem 13, GetPlayer 10, ClearMenu 9, Quit 1", record.Fields["CallsByName"]);
        Assert.False(record.Fields.ContainsKey("Notes"));
        Assert.False(record.Fields.ContainsKey("Reading"));
    }

    /// <summary>
    ///     lootmenu.s's FULL, Summary and Lines: one page whose body is its only variant, items in an else and in a loop,
    ///     the else items without "after the return" (it is the else of the very if that returns) and the later items
    ///     with it. Catches: a loop printed as a condition; the return rule applied to the else of its own if.
    /// </summary>
    [Fact]
    public void LootmenuReadsItsLoopAndItsReturn()
    {
        var record = ByEditorId(Menus(Populate()), "lootmenu_s_Menu");

        Assert.Equal("Select item to Pickup", record.FullName);
        Assert.Equal("1 page, 1 variant, 5 items, 2 effects; 4 other members", record.Fields["Summary"]);
        Assert.Equal(LootmenuLines, Lines(record, "Lines"));
    }

    /// <summary>
    ///     The 26 items the census places in the else of an if on a return's path (Measured positions: review-r14.txt
    ///     lines 2 to 29; review-r15.txt lines 4 to 29) all read with no after-the-return line. For six of them (the
    ///     body is their variant and the else lies inside it: review-r15.txt lines 14 to 17, 26 and 27) the item's Within
    ///     holds that Else head, so a reading with NO exception would write the suffix there: the pin catches that. For
    ///     the other twenty the return lies outside the variant under any rule (ten whose else is the variant itself,
    ///     ten of heather_locket_convo.s Init whose variants are inner blocks below the outer else: lines 4 to 13, 18 to
    ///     25, 28 and 29), so they are a null check only. No retail item tells the direct-if-only exception from the
    ///     every-if exception; that difference is pinned by the synthetic
    ///     <c>ShadowkeyMenuReaderTests.TheElseOfAnOuterIfAroundTheReturnIsNotAfterTheReturn</c> only. Catches: no
    ///     exception (the six would carry "after the return").
    /// </summary>
    [Fact]
    public void ItemsInTheElseOfAReturningIfFollowNoReturn()
    {
        var parsed = Parsed();
        var token = TestContext.Current.CancellationToken;

        foreach (var (key, member, line) in ElseOfReturnItems)
        {
            var script = parsed.Single(p => p.Key == key);
            var menu = ShadowkeyMenuReader.Read(script, null, token);
            var item = Assert.Single(menu.Members.Single(m => m.Name == member).Variants
                .SelectMany(static v => v.Entries)
                .Where(e => e.Kind != ShadowkeyMenuEntryKind.Effect && e.Line == line));
            if (ElseInsideTheVariant.Contains((key, line)))
            {
                Assert.Contains(item.Within, static h => h.Kind == ShadowkeySimkinBlockKind.Else);
            }

            Assert.Null(item.AfterReturnLine);
        }
    }

    /// <summary>
    ///     dstar_e\chest_loota.s's Notes name its later MenuQuit with both lines (review-r10.txt line 158: kept at 12,
    ///     later at 26). Catches: the later member matched as the target; the note missing.
    /// </summary>
    [Fact]
    public void ALaterMemberIsNamedInTheNotes()
    {
        var record = ByEditorId(Menus(Populate()), "dstar_e_chest_loota_s_Menu");

        Assert.Contains(
            "a later member 'MenuQuit' (line 26) is not read; the first declaration is at line 12",
            Lines(record, "Notes"));
    }

    /// <summary>
    ///     None of the five files the reader refuses has a menu record (reader-walk.txt lines 107 to 111). Catches: a
    ///     record for a file whose walk kept nothing.
    /// </summary>
    [Fact]
    public void NoRefusedFileHasAMenuRecord()
    {
        var keys = Menus(Populate()).Select(KeyOf).ToList();

        Assert.Equal(517, keys.Count);
        Assert.All(RefusedScripts, key => Assert.DoesNotContain(key, keys));
    }

    /// <summary>
    ///     Over every menu record, the fields Summary, Basis, Notes and NamedByNothing whole, and the glue of
    ///     every Lines line (<see cref="ShadowkeyMenuRecordsTests.Glue" />), hold none of the forbidden words or phrases
    ///     (the design's section 4). Catches: a record's own wording that names a kind the scripts do not hold.
    /// </summary>
    [Fact]
    public void NoRecordWordingUsesAForbiddenWord()
    {
        var menus = Menus(Populate());
        var found = new List<string>();

        foreach (var record in menus)
        {
            foreach (var field in OwnFields)
            {
                if (record.Fields.GetValueOrDefault(field) is string text &&
                    ShadowkeyMenuRecordsTests.ForbiddenWordsIn(text).Count > 0)
                {
                    found.Add(record.EditorId + " " + field + ": " + text);
                }
            }

            foreach (var line in Lines(record, "Lines"))
            {
                if (ShadowkeyMenuRecordsTests.ForbiddenWordsIn(ShadowkeyMenuRecordsTests.Glue(line)).Count > 0)
                {
                    found.Add(record.EditorId + ": " + line);
                }
            }
        }

        Assert.Equal(517, menus.Count);
        Assert.Empty(found);
    }

    private static bool IsPageHeader(string line)
    {
        return line.Length > 0 && line[0] != ' ' && line.EndsWith(':') &&
               !line.Contains(", no item:", StringComparison.Ordinal) &&
               !line.Contains(", unstructured:", StringComparison.Ordinal);
    }

    /// <summary>The text of an Items line after its <c>Member.k.n, line L: </c> prefix.</summary>
    private static string KindOf(string line)
    {
        var colon = line.IndexOf(": ", StringComparison.Ordinal);
        return colon < 0 ? line : line[(colon + 2)..];
    }

    private static string Basis(GenericEsmRecord record)
    {
        return (string)record.Fields["Basis"]!;
    }

    private static string[] Lines(GenericEsmRecord record, string field)
    {
        return record.Fields.GetValueOrDefault(field) is string text ? text.Split('\n') : [];
    }

    private static string KeyOf(GenericEsmRecord record)
    {
        return ShadowkeyScriptFiles.Normalize((string)record.Fields["Script"]!);
    }

    private static GenericEsmRecord ByEditorId(List<GenericEsmRecord> menus, string editorId)
    {
        return menus.Single(r => r.EditorId == editorId);
    }

    private static List<GenericEsmRecord> Menus(List<GenericEsmRecord> records)
    {
        return records.Where(static r => r.RecordType == ShadowkeyRecordSource.MenuRecordType).ToList();
    }

    /// <summary>The parsed scripts of the internal script-record build over the retail script index (1,535 files).</summary>
    private static List<ShadowkeyParsedScript> Parsed()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.s")),
            RealAssetPaths.SkipMessage("Shadowkey script files"));

        var token = TestContext.Current.CancellationToken;
        using var install = new LooseFileSystem(root);
        var scripts = ShadowkeyScriptInventory.List(install, "", token);
        var parsed = new List<ShadowkeyParsedScript>();
        _ = ShadowkeyScriptRecords.Build(install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes,
            ShadowkeyScriptRecords.MaximumSourceBytes, parsed, token);
        Assert.Equal(1535, parsed.Count);
        return parsed;
    }

    [Fact]
    public async Task DialogueFollowsTheOriginalAlmatheaQuestBranches()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        var token = TestContext.Current.CancellationToken;
        using var result = await ClassicGameAnalyzer.LoadAsync(root, token);
        Assert.Equal(BethesdaGame.Shadowkey, result.Records.Game);

        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var view = ShadowkeyDialogueView.Build(result.Records.GenericRecords, strings, token);
        var almathea = Assert.Single(view.Tree.QuestTrees.Values, menu => menu.QuestName == "almatheaconvo.s");
        Assert.Equal(11, almathea.Topics.Count);

        var solved = almathea.Topics[2];
        var more = Assert.Single(solved.InfoChain.SelectMany(row => row.ChoiceTopics));
        Assert.Equal("More", more.TopicName);
        Assert.Contains(more.InfoChain.SelectMany(row => row.Info.Responses), line => line.Text == "You gain 500 gold.");
        Assert.Contains(more.InfoChain, row => row.Info.Classic?.Note(strings)?.Contains(
            "GetPlayer().StatModGold(500);", StringComparison.Ordinal) == true);

        var assign = almathea.Topics[4];
        var accept = Assert.Single(assign.InfoChain.SelectMany(row => row.ChoiceTopics)
            .Where(reply => reply.TopicName == "I can try."));
        var where = Assert.Single(accept.InfoChain.SelectMany(row => row.ChoiceTopics)
            .Where(reply => reply.TopicName == "Where is Delfran?"));
        Assert.Contains(where.InfoChain.SelectMany(row => row.Info.Responses),
            line => line.Text?.StartsWith("Delfran's Hideout", StringComparison.Ordinal) == true);
        Assert.All(where.InfoChain, row => Assert.Null(row.Info.SpeakerFormId));
    }

    private static List<GenericEsmRecord> Populate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.s")),
            RealAssetPaths.SkipMessage("Shadowkey script files"));

        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }
}
