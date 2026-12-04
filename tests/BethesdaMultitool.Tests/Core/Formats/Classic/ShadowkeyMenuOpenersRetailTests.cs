using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of who names each Shadowkey menu (the naming fields of <c>SMNU</c> and a
///     script record's <c>Opens</c>) on the retail application directory, mounted through <see cref="LooseFileSystem" />
///     as <c>ShadowkeyMenuRecordsRetailTests</c> mounts it. Every expected value is a measurement by census scripts whose
///     member walk copies the reader's, written and run apart from this code, under
///     <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/</c>: openers.txt (R4), menu-totals.txt (R3), menu-names.txt
///     (M2), menu-census.txt, conversation-placements.txt (M8), review-r10.txt (R10), review-r13.txt (R13) and
///     strings-picked.txt (M1), cited at each pin; the worked example of DESIGN-R4.md section 1.4.1 is held to them. Every
///     pin waits for the first real-data run of the BUILT package; a difference there is investigated against the rule,
///     never repinned to what the product prints. Lines count CR LF, LF and a lone CR each as one line end.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyMenuOpenersRetailTests
{
    private const string AlmatheaMenu = "almatheaconvo_s_Menu";

    private const string NoFile = "-> no script of this name (BMT's name rule)";

    /// <summary>azra.s's call of action_queue.s (openers.txt line 12), before any within part.</summary>
    private const string AzraOpener =
        "azra.s, EnterZone line 348 (GetPlayer().OpenMenu): zone azra's root script; loaded by no row";

    /// <summary>
    ///     The worked example's OpenerNames line: SetUseText(177) at line 4, then SetName(2111) at line 5 (review-r10.txt
    ///     lines 148 and 149; openers.txt line 13); the texts of 177 and 2111 (strings-picked.txt lines 7 and 17). Both
    ///     calls stand directly in Init's body, with no if, loop or else around them, so neither is conditional
    ///     (SK-MENU-OPENERS/measure/almathea.txt, the file read 2026-12-03).
    /// </summary>
    private const string AlmatheaOpenerNames =
        "monsters\\priestess_almathea.s: SetUseText(177) \"Almathea\", line 4; SetName(2111) \"Priestess Almathea\", line 5";

    /// <summary>The fields the worked record holds none of (review-r13.txt line 233: one OpenMenu, no other naming).</summary>
    private static readonly string[] NotOnAlmathea = ["AlsoNamedBy", "NamedInSkippedTokens", "NamedByNothing"];

    /// <summary>
    ///     Every opening call is one OpenedBy line, none cut (the largest list holds 176): 940 (openers.txt line 11).
    ///     Catches: the skipped call counted (941); a CreateMenu or SetPrevMenu counted.
    /// </summary>
    [Fact]
    public void EveryOpeningCallIsOneOpenedByLine()
    {
        var lines = Menus(Populate()).SelectMany(static menu => Lines(menu, "OpenedBy")).ToList();

        Assert.Equal(940, lines.Count);
        Assert.DoesNotContain(lines, static line => line.StartsWith("... and ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Of the OpenedBy lines, 577 stand in a member OnUse, over 271 records, and 121 in EnterZone, over 83
    ///     (openers.txt lines 955 and 956). Catches: a member taken from a block or a head.
    /// </summary>
    [Fact]
    public void OpeningCallsCountByMember()
    {
        var byMember = Menus(Populate())
            .SelectMany(static menu => Lines(menu, "OpenedBy").Select(line => (Menu: menu.EditorId, Member: MemberOf(line))))
            .ToList();

        var onUse = byMember.Where(static call => call.Member == "OnUse").ToList();
        Assert.Equal(577, onUse.Count);
        Assert.Equal(271, onUse.Select(static call => call.Menu).Distinct(StringComparer.Ordinal).Count());
        var enterZone = byMember.Where(static call => call.Member == "EnterZone").ToList();
        Assert.Equal(121, enterZone.Count);
        Assert.Equal(83, enterZone.Select(static call => call.Menu).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     The three largest by opening calls (openers.txt lines 1219, 1220 and 1224): lootmenu.s, 176 calls from 176
    ///     scripts whose rows number 300, 63 of them in delfhide; noloot.s, 62 from 52, 67 rows, 12 in crypt1;
    ///     crypt1\checkpass.s, 14 from 1 script that no row loads. Catches: rows counted once per call; "1 scripts".
    /// </summary>
    [Fact]
    public void TheLargestMenusCountTheirOpenersAndRows()
    {
        var menus = Menus(Populate());

        var loot = ByEditorId(menus, "lootmenu_s_Menu");
        Assert.Equal("176 opening calls in 176 scripts (see OpenedBy)", loot.Fields["Openers"]);
        Assert.Equal(176, Lines(loot, "OpenedBy").Length);
        var lootWhere = Lines(loot, "Where");
        Assert.Equal(300, lootWhere.Sum(RowsOf));
        Assert.Contains(lootWhere, static line => line.StartsWith("delfhide: 63 rows ", StringComparison.Ordinal));

        var noLoot = ByEditorId(menus, "noloot_s_Menu");
        Assert.Equal("62 opening calls in 52 scripts (see OpenedBy)", noLoot.Fields["Openers"]);
        var noLootWhere = Lines(noLoot, "Where");
        Assert.Equal(67, noLootWhere.Sum(RowsOf));
        Assert.Contains(noLootWhere, static line => line.StartsWith("crypt1: 12 rows ", StringComparison.Ordinal));

        var checkPass = ByEditorId(menus, "crypt1_checkpass_s_Menu");
        Assert.Equal("14 opening calls in 1 script (see OpenedBy)", checkPass.Fields["Openers"]);
        Assert.Equal("no row loads an opener", checkPass.Fields["Where"]);
    }

    /// <summary>
    ///     The worked record of DESIGN-R4.md section 1.4.1: almatheaconvo.s is opened once, by
    ///     monsters\priestess_almathea.s OnUse at line 31 (review-r13.txt line 56; openers.txt line 13), which one row of
    ///     entity kind 2 in azra loads (conversation-placements.txt line 6; openers.txt line 13); its opener's names; no
    ///     other naming (review-r13.txt line 233); and the opener's own record lists the call. The call stands directly in
    ///     OnUse's body with no block around it, written <c>OpenMenu("AlmatheaConvo")</c>, the script's only naming call
    ///     (SK-MENU-OPENERS/measure/almathea.txt, the file read 2026-12-03). lootmenu.s is named by OpenMenu calls only
    ///     (review-r13.txt line 234). Catches: SetName and SetUseText swapped; a row counted twice.
    /// </summary>
    [Fact]
    public void TheWorkedRecordReadsAsMeasured()
    {
        var records = Populate();
        var menus = Menus(records);

        var almathea = ByEditorId(menus, AlmatheaMenu);
        Assert.Equal("1 opening call: monsters\\priestess_almathea.s OnUse", almathea.Fields["Openers"]);
        Assert.StartsWith("monsters\\priestess_almathea.s, OnUse line 31: loaded by 1 row; source reference ", (string)almathea.Fields["OpenedBy"]!, StringComparison.Ordinal);
        Assert.Equal(AlmatheaOpenerNames, almathea.Fields["OpenerNames"]);
        Assert.Equal("azra: 1 row (entity kind 2)", almathea.Fields["Where"]);
        Assert.All(NotOnAlmathea, field => Assert.False(almathea.Fields.ContainsKey(field)));
        Assert.False(ByEditorId(menus, "lootmenu_s_Menu").Fields.ContainsKey("AlsoNamedBy"));

        var opener = records.Single(static r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType &&
                                                 r.EditorId == "monsters_priestess_almathea_s");
        Assert.Equal("OnUse line 31: OpenMenu(\"AlmatheaConvo\") -> almatheaconvo.s", opener.Fields["Opens"]);
    }

    /// <summary>
    ///     The SetName and SetUseText of two more openers' Init (openers.txt lines 14 and 19). Catches: SetName and
    ///     SetUseText swapped; an Init call lost.
    /// </summary>
    [Fact]
    public void OpenerNamesReadEachOpenersInit()
    {
        var menus = Menus(Populate());

        var azra = Lines(ByEditorId(menus, "azra_convo2_s_Menu"), "OpenerNames")
            .Single(static line => line.StartsWith("monsters\\azra_incrossing.s: ", StringComparison.Ordinal));
        Assert.Contains("SetName(552)", azra, StringComparison.Ordinal);
        Assert.Contains("SetUseText(552)", azra, StringComparison.Ordinal);

        var branson = Lines(ByEditorId(menus, "broken1_branson_convo_s_Menu"), "OpenerNames")
            .Single(static line => line.StartsWith("monsters\\branson.s: ", StringComparison.Ordinal));
        Assert.Contains("SetName(2038)", branson, StringComparison.Ordinal);
        Assert.Contains("SetUseText(2039)", branson, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A caller's facts stand on its own call: azra.s, the root script of zone azra, opens action_queue.s through the
    ///     player at line 348 (openers.txt line 12); deathmenu.s, a menu script, opens cheatmenu.s at line 59 (line 56);
    ///     crypt1\brazier.s opens crypt1\agility.s from the one unstructured method of retail (line 62; reader-walk.txt
    ///     line 207). Catches: facts mixed between callers; the call dropped with the structure.
    /// </summary>
    [Fact]
    public void CallerFactsStandOnTheirCall()
    {
        var menus = Menus(Populate());

        Assert.Contains(Lines(ByEditorId(menus, "action_queue_s_Menu"), "OpenedBy"), static line =>
            line.StartsWith(AzraOpener + "; source reference ", StringComparison.Ordinal) &&
            line.Contains("opener is the player", StringComparison.Ordinal));
        Assert.Contains(Lines(ByEditorId(menus, "cheatmenu_s_Menu"), "OpenedBy"), static line =>
            line.StartsWith("deathmenu.s, MenuCheat line 59: has a menu record; loaded by no row",
                StringComparison.Ordinal));
        Assert.Contains(Lines(ByEditorId(menus, "crypt1_agility_s_Menu"), "OpenedBy"), static line =>
            line.StartsWith("crypt1\\brazier.s, OnUse line 29: loaded by no row; source reference ", StringComparison.Ordinal) &&
            line.Contains("source call only; receiver route unproven", StringComparison.Ordinal) &&
            line.EndsWith("; within an unstructured member (see its script record)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The one naming in tokens the reader skipped, delfhide\blanden_grizzle.s line 44 (openers.txt lines 952 and
    ///     953), is listed apart and is no OpenedBy line; the same menu's kept opener monsters\blanden_grizzle.s stands at
    ///     line 44 of a file whose lines end in a lone CR (the reader's own line is 1; openers.txt line 157); the skipped
    ///     caller's record lists the call. Catches: the skipped call made an opening; the reader's LF-only line printed.
    /// </summary>
    [Fact]
    public void TheOneNamingInSkippedTokensIsListedApart()
    {
        var records = Populate();
        var menus = Menus(records);

        var blanden = ByEditorId(menus, "delfhide_blanden_convo_s_Menu");
        Assert.Equal(
            "delfhide\\blanden_grizzle.s line 44: OpenMenu in tokens BMT's reader skipped (see that script's Skipped)",
            blanden.Fields["NamedInSkippedTokens"]);
        var openedBy = Lines(blanden, "OpenedBy");
        Assert.DoesNotContain(openedBy, static line =>
            line.StartsWith("delfhide\\blanden_grizzle.s, ", StringComparison.Ordinal));
        Assert.Contains(openedBy, static line => line.StartsWith(
            "monsters\\blanden_grizzle.s, OnUse line 44 (GetPlayer().OpenMenu): loaded by 1 row",
            StringComparison.Ordinal));
        Assert.Single(menus, static menu => menu.Fields.ContainsKey("NamedInSkippedTokens"));

        var caller = records.Single(static r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType &&
                                                 r.EditorId == "delfhide_blanden_grizzle_s");
        Assert.Contains(Lines(caller, "Opens"), static line =>
            line.StartsWith("line 44, in tokens BMT's reader skipped: OpenMenu(\"", StringComparison.Ordinal) &&
            line.EndsWith("\") -> delfhide\\blanden_convo.s", StringComparison.Ordinal));
    }

    /// <summary>
    ///     lothcav.s line 88 names <c>lothna\\Entrance</c> as read (two backslashes), which no file has; it is the one call
    ///     of the install that names no file (menu-names.txt lines 9 and 10). Catches: a guessed target.
    /// </summary>
    [Fact]
    public void LothcavLine88NamesNoFile()
    {
        var scripts = Populate().Where(static r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType).ToList();

        var opens = scripts.SelectMany(static script => Lines(script, "Opens")).ToList();
        Assert.Contains(Lines(ByEditorId(scripts, "lothcav_s"), "Opens"), static line => line.Contains(
            "line 88: OpenMenu(\"lothna\\\\Entrance\") " + NoFile, StringComparison.Ordinal));
        Assert.Single(opens, static line => line.EndsWith(NoFile, StringComparison.Ordinal));
    }

    /// <summary>
    ///     NamedByNothing stands on 99 records: the 517 menu records less the 418 a naming call names (menu-totals.txt
    ///     lines 9 and 19; Inferred: a subtraction). Catches: NamedByNothing from OpenMenu only.
    /// </summary>
    [Fact]
    public void NinetyNineMenusAreNamedByNothing()
    {
        var menus = Menus(Populate());

        Assert.Equal(517, menus.Count);
        Assert.Equal(99, menus.Count(static menu => menu.Fields.ContainsKey("NamedByNothing")));
    }

    /// <summary>
    ///     The AlsoNamedBy lines number 34: 19 CreateMenu calls, all in mainmenu.s (menu-names.txt line 6; menu-census.txt
    ///     line 23: 19 calls in 1 file; menu-totals.txt line 971), and 15 SetPrevMenu calls (menu-names.txt line 8);
    ///     they name 19 and 8 targets (menu-totals.txt lines 11 and 12), some shared, which is printed, not pinned.
    ///     Inferred: menu-names.txt counts calls anywhere in the text and the records count calls in methods the reader
    ///     kept; all are kept, since the kept methods hold CreateMenu calls naming 19 targets (menu-totals.txt line 11)
    ///     and SetPrevMenu statements in 15 scripts (line 17), as many as there are calls.
    ///     Catches: an opening listed as another naming; a naming lost.
    /// </summary>
    [Fact]
    public void TheOtherNamingsAreCreateMenuAndSetPrevMenu()
    {
        var lines = Menus(Populate()).SelectMany(static menu => Lines(menu, "AlsoNamedBy")).ToList();

        Assert.Equal(34, lines.Count);
        var create = lines.Where(static line => line.Contains(": CreateMenu(\"", StringComparison.Ordinal)).ToList();
        Assert.Equal(19, create.Count);
        Assert.All(create, static line => Assert.StartsWith("mainmenu.s, ", line, StringComparison.Ordinal));
        Assert.Equal(15, lines.Count(static line => line.Contains(": SetPrevMenu(\"", StringComparison.Ordinal)));
    }

    [Fact]
    public void StoredRequestsKeepTheTwoAbsentSuffixesAndTheExactDropGoldMember()
    {
        var records = Populate();
        var menus = Menus(records);
        Assert.Equal(16562, records.Count);
        Assert.Equal(517, menus.Count);
        foreach (var (key, suffix) in new[] { ("glcrcrwl_loot3_s_Menu", "3"), ("glcrcrwl_loot4_s_Menu", "4") })
        {
            var row = (string)ByEditorId(menus, key).Fields["OpenedBy"]!;
            Assert.Contains($"source reference \"glcrcrwl\\loot{suffix}.s\"", row, StringComparison.Ordinal);
            Assert.Contains($"requested \"glcrcrwl\\loot{suffix}.s.s\" (file absent from this install)", row, StringComparison.Ordinal);
            Assert.Contains("Back target unknown", row, StringComparison.Ordinal);
        }

        var dropGold = (string)ByEditorId(menus, "menus_dropgoldmenu_s_Menu").Fields["OpenedBy"]!;
        Assert.Contains(@"requested ""Menus\DropGoldMenu.s""", dropGold, StringComparison.Ordinal);
        Assert.Contains("entity open; Init(); opener is the player", dropGold, StringComparison.Ordinal);
        Assert.Contains("Back requests \"DropGoldMenuBack\" (script member, line 110)", dropGold, StringComparison.Ordinal);
    }

    /// <summary>The member of an OpenedBy line: the text between the caller's <c>, </c> and <c> line </c>.</summary>
    private static string MemberOf(string line)
    {
        var start = line.IndexOf(", ", StringComparison.Ordinal) + 2;
        var end = line.IndexOf(" line ", start, StringComparison.Ordinal);
        return line[start..end];
    }

    /// <summary>The row count of a Where line: the number after the zone's <c>: </c>.</summary>
    private static int RowsOf(string line)
    {
        var start = line.IndexOf(": ", StringComparison.Ordinal) + 2;
        var end = line.IndexOf(' ', start);
        return int.Parse(line[start..end], CultureInfo.InvariantCulture);
    }

    private static string[] Lines(GenericEsmRecord record, string field)
    {
        return record.Fields.GetValueOrDefault(field) is string text ? text.Split('\n') : [];
    }

    private static GenericEsmRecord ByEditorId(List<GenericEsmRecord> records, string editorId)
    {
        return records.Single(r => r.EditorId == editorId);
    }

    private static List<GenericEsmRecord> Menus(List<GenericEsmRecord> records)
    {
        return records.Where(static r => r.RecordType == ShadowkeyRecordSource.MenuRecordType).ToList();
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
