using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP item (<c>OPIT</c>), rule (<c>OPRU</c>) and icon
///     (<c>OPIC</c>) records on the six prototype builds, through the record source that <c>stats</c>, <c>list</c>,
///     <c>show</c> and <c>diff</c> run. Every expected value names its measured file and line under
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/</c>: <c>checks/checks2-&lt;build&gt;.txt</c> (cited K2),
///     <c>measure/out/sr-&lt;build&gt;.txt</c> and <c>measure/out/union.txt</c> (SR, UN), <c>measure/out-i5/</c> (I5) and
///     <c>measure/records-&lt;build&gt;.txt</c> (RL), written by scripts that share no code with the reader.
/// </summary>
/// <remarks>
///     Cost: each build's load reads the whole pack and the boot file once for the string names, every template and
///     registry-opening member once for the spawners, and every entry-shaped member once more for the block resources
///     (13 to 216 MB a build); one record list per build is kept.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspItemRecordsRetailTests
{
    private const string NotReadSuffix = " (by BMT's key rule; not read for this build)";
    private const string NoString = "The game shows NO STRING: no text has this item's key.";
    private const string NullString = "The game shows NULL STRING: the item names no asset string.";

    private static readonly string[] BuildsWithoutClash = ["2007-1-11", "2007-1-31", "2007-2-1", "2007-4-27"];

    private static readonly string[] UnresolvedIcons =
        ["Item_MGK_FORTIFYSKILL", "Item_MGK_TELEKENESIS", "Item_MGK_TELEKENESISPROJ"];

    private static readonly string[] NotedJanuary = ["Icon_ICON_SCROLL__2"];

    private static readonly string[] NotedApril = ["Icon_ICON_LOCKPICK__2", "Icon_ICON_POTION__2", "Icon_ICON_SCROLL__2"];

    private static readonly Dictionary<string, List<GenericEsmRecord>> Loaded = new(StringComparer.Ordinal);
    private static readonly Lock LoadedLock = new();

    /// <summary>
    ///     P1: one record per item, rule and icon (K2-2006-11-21 lines 4 and 5; K2-2007-1-31 and K2-2007-4-27 lines 4 to 6;
    ///     UN lines 52, 78 and 102: 2007-1-11 and 2007-2-1 hold the 2007-1-31 sets; June 2006 has no such resource), each
    ///     FormID in its type's domain, every FormID of the build distinct. Catches a one-byte count (300 reads 44).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="items">The OPIT records.</param>
    /// <param name="rules">The OPRU records.</param>
    /// <param name="icons">The OPIC records.</param>
    [Theory]
    [InlineData("2006-6-9", 0, 0, 0)]
    [InlineData("2006-11-21", 298, 179, 0)]
    [InlineData("2007-1-11", 277, 179, 94)]
    [InlineData("2007-1-31", 277, 179, 94)]
    [InlineData("2007-2-1", 277, 179, 94)]
    [InlineData("2007-4-27", 300, 179, 139)]
    public void EveryBuild_GivesOneRecordPerItemRuleAndIcon(string build, int items, int rules, int icons)
    {
        ArgumentNullException.ThrowIfNull(build);
        var records = Load(build);

        var itemRecords = Of(records, OblivionPspRecordSource.ItemRecordType);
        var ruleRecords = Of(records, OblivionPspRecordSource.RuleRecordType);
        var iconRecords = Of(records, OblivionPspRecordSource.IconRecordType);
        Assert.Equal((items, rules, icons), (itemRecords.Count, ruleRecords.Count, iconRecords.Count));
        Assert.All(itemRecords, static record =>
            Assert.Equal(OblivionPspRecordSource.ItemDomain, ClassicFormIdScheme.DomainOf(record.FormId)));
        Assert.All(ruleRecords, static record =>
            Assert.Equal(OblivionPspRecordSource.RuleDomain, ClassicFormIdScheme.DomainOf(record.FormId)));
        Assert.All(iconRecords, static record =>
            Assert.Equal(OblivionPspRecordSource.IconDomain, ClassicFormIdScheme.DomainOf(record.FormId)));
        Assert.Equal(records.Count, records.Select(static record => record.FormId).Distinct().Count());
    }

    /// <summary>
    ///     P2: FormIDs by the name hash (SR-2007-4-27 L lines 720 to 728; GOLDCOIN as an icon of 2007-1-31: the OPIC column
    ///     of L line 721). Catches the add-fold index and the array index (WPN_IRONDAGGER is item 182 in 2007-4-27, LP line
    ///     731).
    /// </summary>
    [Fact]
    public void KnownNames_HaveTheirFormIds()
    {
        var april = Load("2007-4-27");
        Assert.Equal("Item_HAND", ByFormId(april, 0x730C662C).EditorId);
        Assert.Equal("Item_GOLDCOIN", ByFormId(april, 0x730427C2).EditorId);
        Assert.Equal("Item_WPN_IRONDAGGER", ByFormId(april, 0x73411718).EditorId);
        Assert.Equal("Item_ARM_LIGHTFUR", ByFormId(april, 0x73D6C27D).EditorId);
        Assert.Equal("Rule_RM_UR_NULL", ByFormId(april, 0x74D092FE).EditorId);
        Assert.Equal("Rule_RM_UR_NOVICE_BLADE_HIT", ByFormId(april, 0x743A9604).EditorId);
        Assert.Equal("Icon_ICON_GOLDCOIN", ByFormId(april, 0x755DD2B3).EditorId);
        Assert.Equal("Icon_ICON_SCROLL", ByFormId(april, 0x754288D6).EditorId);
        Assert.Equal("Icon_ICON_SCROLL__2", ByFormId(april, 0x7572DC17).EditorId);
        Assert.Equal("Icon_GOLDCOIN", ByFormId(Load("2007-1-31"), 0x750427C2).EditorId);
    }

    /// <summary>
    ///     P3: the one EditorID clash of retail data. 2006-11-21 item ELVEN_LONGSWORD (I5-2006-11-21 line 140: index
    ///     0xA54204) clashes, ignoring case, with the string record item_elven_longsword (I5-2006-11-21 line 1078; RL-2006-11-21
    ///     line 843), so it takes Item_A54204 and its note names that record; no item, rule or icon record of the four other
    ///     builds has a note (I5 ET lines: 2007-1-11, 2007-1-31, 2007-2-1 line 1254, 2007-4-27 line 1503, clashes=0).
    ///     Catches a case-sensitive compare (it finds no clash at all).
    /// </summary>
    [Fact]
    public void ElvenLongsword_TakesTheFallback_20061121()
    {
        var record = ByFormId(Load("2006-11-21"), 0x73A54204);

        Assert.Equal("Item_A54204", record.EditorId);
        Assert.Contains("by the OPST record item_elven_longsword", Field(record, "EditorIdNote"), StringComparison.Ordinal);
        Assert.Equal("Elven Long Sword", record.FullName);
        foreach (var build in BuildsWithoutClash)
        {
            Assert.DoesNotContain(NewRecords(Load(build)), static item => item.Fields.ContainsKey("EditorIdNote"));
        }
    }

    /// <summary>
    ///     P4: every EditorID of the load is distinct ignoring case, over OPAK, OPST, OPTM, OPAC, OPIT, OPRU and OPIC
    ///     (I5-UN line 15: 691 new EditorIDs, 0 clashes; 2006-11-21 by its fallback), so that show reaches every record.
    /// </summary>
    /// <param name="build">The build's date.</param>
    [Theory]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void EveryEditorId_IsDistinctIgnoringCase(string build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var records = Load(build);

        Assert.Equal(records.Count,
            records.Select(static record => record.EditorId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>
    ///     P5: the shown names. Texts / NO STRING / NULL STRING: 2007-4-27 281 / 18 / 1 (K2 NMT line 791; V line 78);
    ///     2007-1-31 275 / 1 / 1 (NMT line 719); 2006-11-21 296 texts, 1 NO STRING and 1 "Names no asset string." (NMT line
    ///     637); 2007-1-11 and 2007-2-1 275 texts with the not-read suffix (NMT line 719). Catches the lower-cased asset
    ///     (209 / 208 / 227 hits, K1 lines 764, 692, 608) and the name hash as key (0, K line 762).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="texts">The records whose ShownName is a text.</param>
    /// <param name="noString">The records showing NO STRING (or, unread, no text).</param>
    /// <param name="nullString">The records showing NULL STRING (or, unread or 2006-11-21, no asset string).</param>
    [Theory]
    [InlineData("2007-4-27", 281, 18, 1)]
    [InlineData("2007-1-31", 275, 1, 1)]
    [InlineData("2006-11-21", 296, 1, 1)]
    [InlineData("2007-1-11", 275, 1, 1)]
    [InlineData("2007-2-1", 275, 1, 1)]
    public void ShownNames_AreTheMeasuredOnes(string build, int texts, int noString, int nullString)
    {
        ArgumentNullException.ThrowIfNull(build);
        var shown = Of(Load(build), OblivionPspRecordSource.ItemRecordType).Select(static record => Field(record, "ShownName"))
            .ToList();
        var read = build is "2007-4-27" or "2007-1-31" or "2006-11-21";
        var missing = read ? NoString : "No text has this item's key.";
        var nulled = build is "2007-4-27" or "2007-1-31" ? NullString : "Names no asset string.";

        Assert.Equal(noString, shown.Count(name => name == missing));
        Assert.Equal(nullString, shown.Count(name => name == nulled));
        Assert.Equal(texts, shown.Count - noString - nullString);
        if (!read)
        {
            Assert.Equal(texts, shown.Count(static name => name.EndsWith(NotReadSuffix, StringComparison.Ordinal)));
        }
    }

    /// <summary>
    ///     P6: single names. GOLDCOIN "Gold Coin" (K2-2007-4-27 NM line 810); RHALTA_KEY5 NO STRING in 2007-1-31 (NM line
    ///     730: no key as stored; its lower-cased key would give "Portcullis Key") and "Portcullis Key" in 2007-4-27 (NM line
    ///     818); WPN_IRONDAGGER "Iron Dagger" (2007-1-31 NM line 906, 2007-4-27 NM line 991), "Rusty Iron Dagger"
    ///     (2006-11-21 NM line 863). Catches a fallback to the lower-cased key.
    /// </summary>
    [Fact]
    public void SingleNames_AreTheMeasuredOnes()
    {
        var april = Load("2007-4-27");
        var january = Load("2007-1-31");
        Assert.Equal("Gold Coin", ByEditorId(april, "Item_GOLDCOIN").FullName);
        var rhalta = ByEditorId(january, "Item_RHALTA_KEY5");
        Assert.Equal(NoString, Field(rhalta, "ShownName"));
        Assert.Equal("[RHALTA_KEY5]", rhalta.FullName);
        Assert.Equal("Portcullis Key", Field(ByEditorId(april, "Item_RHALTA_KEY5"), "ShownName"));
        Assert.Equal("Iron Dagger", ByEditorId(january, "Item_WPN_IRONDAGGER").FullName);
        Assert.Equal("Iron Dagger", ByEditorId(april, "Item_WPN_IRONDAGGER").FullName);
        Assert.Equal("Rusty Iron Dagger", ByEditorId(Load("2006-11-21"), "Item_WPN_IRONDAGGER").FullName);
    }

    /// <summary>
    ///     P7: the icon join by the stored hash from index 1: 296 of the items name an icon record in 2007-4-27 (SR IJT line
    ///     1827), 276 in 2007-1-11, 2007-1-31 and 2007-2-1 (IJT line 1553 each); item 0 resolves in none;
    ///     MGK_FORTIFYSKILL, MGK_TELEKENESIS and MGK_TELEKENESISPROJ name no icon record (K2-2007-4-27 C13I lines 25 to 27).
    ///     Catches a text match including record 0 (297 and 277, IJT byTextIncludingRecord0).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="resolved">The items whose Icon names an icon record.</param>
    [Theory]
    [InlineData("2007-4-27", 296)]
    [InlineData("2007-1-11", 276)]
    [InlineData("2007-1-31", 276)]
    [InlineData("2007-2-1", 276)]
    public void ItemIcons_ResolveFromIndex1(string build, int resolved)
    {
        ArgumentNullException.ThrowIfNull(build);
        var items = Of(Load(build), OblivionPspRecordSource.ItemRecordType);

        Assert.Equal(resolved, items.Count(static item => Field(item, "Icon").Contains(": icon record ", StringComparison.Ordinal)));
        Assert.Contains(": only icon record 0 holds this name", Field(ByEditorId(items, "Item_UNDEFINED"), "Icon"),
            StringComparison.Ordinal);
        if (build == "2007-4-27")
        {
            foreach (var name in UnresolvedIcons)
            {
                Assert.Contains(
                    ": no icon record has this name's hash, so when the inventory lists the item the game reads its picture name from address 0; what follows is not read (item rule 11).",
                    Field(ByEditorId(items, name), "Icon"), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     P8: the icons taken. 2007-1-31 record 15 IRONLONGSWORD: 23 items (the IJ lines with icon=15 in SR-2007-1-31,
    ///     lines 1278 to 1501; V icon line 70: IRONLONGSWORD x 23); record 71, the second ICON_SCROLL, takes none, the game
    ///     taking record 3 (IJ line 1552); 2007-4-27 record 3 ICON_SCROLL: 27 items (K2-2007-4-27 V line 77). Catches last
    ///     wins.
    /// </summary>
    [Fact]
    public void IconsTaken_AreTheMeasuredOnes()
    {
        var january = Of(Load("2007-1-31"), OblivionPspRecordSource.IconRecordType);
        var april = Of(Load("2007-4-27"), OblivionPspRecordSource.IconRecordType);

        Assert.Equal("23 items take it.", Field(ByEditorId(january, "Icon_IRONLONGSWORD"), "UsedBy"));
        Assert.Equal("No item takes it: the game takes record 3 (Icon_ICON_SCROLL) for this name.",
            Field(ByEditorId(january, "Icon_ICON_SCROLL__2"), "UsedBy"));
        Assert.Equal("27 items take it.", Field(ByEditorId(april, "Icon_ICON_SCROLL"), "UsedBy"));
    }

    /// <summary>
    ///     P9: the inventory groups. 2007-4-27: 43 in the spells group (SELFMAGIC 28 and TARGETMAGIC 15 with a school, VK
    ///     lines 111 to 122), 16 never listed (15 AMMO with a school, VK lines 94 to 98, and UNDEFINED), 15 of them with
    ///     "its category is a school"; 2007-1-31: 52 in the spells group (V line 65), 13 of them of class AMMO with "its
    ///     class is not compared" (VK lines 86 to 90), 1 never listed. Catches the 2007-1-31 rule applied to 2007-4-27 (58 and 1) and the 2007-4-27 filter applied
    ///     to 2007-1-31 (39 and 14).
    /// </summary>
    [Fact]
    public void InventoryGroups_AreTheMeasuredOnes()
    {
        var april = Of(Load("2007-4-27"), OblivionPspRecordSource.ItemRecordType);
        var january = Of(Load("2007-1-31"), OblivionPspRecordSource.ItemRecordType);

        Assert.Equal(43, Count(april, "lists it in the spells group"));
        Assert.Equal(16, Count(april, "The inventory never lists it"));
        Assert.Equal(15, Count(april, "its category is a school"));
        Assert.Equal(52, Count(january, "lists it in the spells group"));
        Assert.Equal(13, Count(january, "lists it in the spells group; its class is not compared"));
        Assert.Equal(1, Count(january, "The inventory never lists it"));
    }

    /// <summary>
    ///     P17: GOLDCOIN (class MISC, category MISC: K2-2007-1-31 I line 141, K2-2007-4-27 I line 145) carries its build's
    ///     coin sentence: two settings in 2007-1-31, the flag the menu's data sets in 2007-4-27 (the second reader's page,
    ///     VERIFY.md lines 72 to 83). Catches one coin rule for both programs.
    /// </summary>
    [Fact]
    public void GoldCoin_CarriesItsBuildsCoinRule()
    {
        Assert.Contains("only when two settings of the menu allow it",
            Field(ByEditorId(Load("2007-1-31"), "Item_GOLDCOIN"), "InGame"), StringComparison.Ordinal);
        Assert.Contains("only when a flag of the menu is set, which the menu's own data sets",
            Field(ByEditorId(Load("2007-4-27"), "Item_GOLDCOIN"), "InGame"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     P16: first wins in 2007-4-27: 54 items take icon record 7 ("OB_Icon__Potion01") and 2 record 12
    ///     ("OB_Icon__LockPick"); none takes the later records 83 or 91 of the same names (measured: the item listing
    ///     of 2007-4-27 holds 54 items with icon 7 and two with icon 12; the second reader's page reads the same
    ///     rule in the program). Catches last wins, which would give 56 items another picture.
    /// </summary>
    [Fact]
    public void April27_FirstRecordWins()
    {
        var items = Of(Load("2007-4-27"), OblivionPspRecordSource.ItemRecordType);

        Assert.Equal(54, items.Count(static item => Field(item, "Icon").Contains(": icon record 7, ", StringComparison.Ordinal)));
        Assert.Equal(2, items.Count(static item => Field(item, "Icon").Contains(": icon record 12, ", StringComparison.Ordinal)));
        Assert.Equal(0, items.Count(static item => Field(item, "Icon").Contains(": icon record 83, ", StringComparison.Ordinal)));
        Assert.Equal(0, items.Count(static item => Field(item, "Icon").Contains(": icon record 91, ", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     P10: the strike lines by class (V class lines: K2-2007-4-27 line 71, K2-2007-1-31 line 64, K2-2006-11-21 line
    ///     59): blade, blunt, unarmed and marksman lines 27 / 22 / 1 / 6 (2007-4-27), 20 / 18 / 1 / 6 (2007-1-31), 26 / 19 /
    ///     1 / 0 (2006-11-21). Catches a strike chosen by category (64 WEAPONS items in 2007-4-27).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="blade">Items with the BLADE_HIT line.</param>
    /// <param name="blunt">Items with the BLUNT_HIT line.</param>
    /// <param name="unarmed">Items with the UNARMED_HIT line.</param>
    /// <param name="marksman">Items with the MARKSMAN_HIT line.</param>
    [Theory]
    [InlineData("2007-4-27", 27, 22, 1, 6)]
    [InlineData("2007-1-31", 20, 18, 1, 6)]
    [InlineData("2006-11-21", 26, 19, 1, 0)]
    public void StrikeLines_FollowTheClass(string build, int blade, int blunt, int unarmed, int marksman)
    {
        ArgumentNullException.ThrowIfNull(build);
        var items = Of(Load(build), OblivionPspRecordSource.ItemRecordType);

        Assert.Equal(blade, Count(items, "RM_UR_<rank>_BLADE_HIT rule"));
        Assert.Equal(blunt, Count(items, "RM_UR_<rank>_BLUNT_HIT rule"));
        Assert.Equal(unarmed, Count(items, "RM_UR_<rank>_UNARMED_HIT rule"));
        Assert.Equal(marksman, Count(items, "RM_UR_<rank>_MARKSMAN_HIT rule"));
    }

    /// <summary>
    ///     P11: when a ranked rule is taken. 165 ranked names in every build (33 actions x 5 ranks, K2-2007-4-27 V lines 90
    ///     and 91); the skill range stated for 165 in 2007-1-31, for the 8 actions of the strike, the bow hit and the block
    ///     in 2007-4-27 (40), for the 6 of the strike in 2006-11-21 (30, by the division by 25), for none in 2007-1-11.
    ///     Catches one rank rule for every build.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="stated">Ranked rules whose ChosenWhen states the skill range.</param>
    /// <param name="notRead">Ranked rules whose ChosenWhen says when it is taken was not read.</param>
    [Theory]
    [InlineData("2007-1-31", 165, 0)]
    [InlineData("2007-4-27", 40, 125)]
    [InlineData("2006-11-21", 30, 135)]
    [InlineData("2007-1-11", 0, 165)]
    public void RankedRules_SayWhenTheyAreTaken(string build, int stated, int notRead)
    {
        ArgumentNullException.ThrowIfNull(build);
        var chosen = Of(Load(build), OblivionPspRecordSource.RuleRecordType)
            .Select(static rule => rule.Fields.TryGetValue("ChosenWhen", out var value) ? value as string : null)
            .ToList();

        Assert.Equal(stated, chosen.Count(static text => text?.StartsWith("Taken when the action ", StringComparison.Ordinal) == true));
        Assert.Equal(notRead, chosen.Count(static text => text?.EndsWith("when it is taken: not read for this build.", StringComparison.Ordinal) == true));
    }

    /// <summary>
    ///     P11, the marks: a 2006-11-21 ranked rule quotes the 2006-11-21 rank rule as read by both readers; a 2007-4-27
    ///     BLOCKING_DMGD rule quotes item rule 8 with the block read by one reader (the second reader's page, VERIFY.md
    ///     lines 123 to 126 and 147 to 148; it names no block path).
    /// </summary>
    [Fact]
    public void RankedRules_CarryTheirMarks()
    {
        Assert.StartsWith("the 2006-11-21 rank rule (read by both readers in the 2006-11-21 program): ",
            Field(ByEditorId(Load("2006-11-21"), "Rule_RM_UR_NOVICE_BLADE_HIT"), "Rules"), StringComparison.Ordinal);
        Assert.Contains("in the 2007-4-27 program, for the block: read by one reader",
            Field(ByEditorId(Load("2007-4-27"), "Rule_RM_UR_NOVICE_BLOCKING_DMGD"), "Rules"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     P12: the armor rule. 2007-1-31: every item of class ARMOUR and category APPAREL (12, K2-2007-1-31 V line 64 and
    ///     VK line 92; weights 0, VN line 134) has the light armor line; 2007-4-27: none has an armor line. Catches the
    ///     2007-1-31 rule applied to 2007-4-27.
    /// </summary>
    [Fact]
    public void ArmorLines_Are20070131Only()
    {
        var january = Of(Load("2007-1-31"), OblivionPspRecordSource.ItemRecordType);
        var april = Of(Load("2007-4-27"), OblivionPspRecordSource.ItemRecordType);

        Assert.Equal(12, Count(january, "Worn, its weight 0 is under 126, so a hit on its wearer runs RM_UR_LIGHT_ARMOUR_TAKE_DMG"));
        Assert.Equal(12, Count(january, "Worn, its weight"));
        Assert.Equal(0, Count(april, "Worn, its weight"));
    }

    /// <summary>
    ///     P13: diff pairs items by name. 2007-1-31 against 2007-2-1: all 277 + 179 + 94 records pair by FormID with equal
    ///     EditorIDs (UN lines 53, 79, 103); 2007-2-1 against 2007-4-27: 275 items pair, 2 only in 2007-2-1, 25 only in
    ///     2007-4-27 (UN line 54); 2006-11-21 against 2007-1-11: 274 pair, 24 and 3 (UN line 28). The pairs whose FULL name
    ///     changes are written to the output, not asserted. Catches an identity that holds the array index.
    /// </summary>
    [Fact]
    public void Diff_PairsByName()
    {
        var january = NewRecords(Load("2007-1-31"));
        var february = NewRecords(Load("2007-2-1"));
        var (paired, onlyJanuary, onlyFebruary) = Pair(january, february);
        Assert.Equal((277 + 179 + 94, 0, 0), (paired.Count, onlyJanuary, onlyFebruary));
        Assert.All(paired, static pair => Assert.Equal(pair.A.EditorId, pair.B.EditorId));
        TestContext.Current.TestOutputHelper?.WriteLine(
            "2007-1-31 against 2007-2-1, FULL changed: " + paired.Count(static pair => pair.A.FullName != pair.B.FullName));

        var april = Of(Load("2007-4-27"), OblivionPspRecordSource.ItemRecordType);
        var februaryItems = Of(Load("2007-2-1"), OblivionPspRecordSource.ItemRecordType);
        var (itemPairs, onlyFebruaryItems, onlyApril) = Pair(februaryItems, april);
        Assert.Equal((275, 2, 25), (itemPairs.Count, onlyFebruaryItems, onlyApril));

        var november = Of(Load("2006-11-21"), OblivionPspRecordSource.ItemRecordType);
        var januaryEleven = Of(Load("2007-1-11"), OblivionPspRecordSource.ItemRecordType);
        var (earlyPairs, onlyNovember, onlyJanuaryEleven) = Pair(november, januaryEleven);
        Assert.Equal((274, 24, 3), (earlyPairs.Count, onlyNovember, onlyJanuaryEleven));
    }

    /// <summary>
    ///     P14: the icon content notes sit on the later record of a repeated name: 2007-1-31 record 71 only (ICON_SCROLL);
    ///     2007-4-27 records 71, 83 and 91 (K2-2007-4-27 C14I lines 29 to 34). Catches a merge or a drop.
    /// </summary>
    [Fact]
    public void ContentNotes_SitOnTheLaterRecord()
    {
        Assert.Equal(NotedJanuary, WithNotes("2007-1-31"));
        Assert.Equal(NotedApril, WithNotes("2007-4-27"));
    }

    /// <summary>
    ///     P15: GlobalStream's OPAK record names its tables, one line each, with the resource ordinals of the W lines
    ///     (SR-2007-4-27 lines 30 to 32: items 4, icons 7, rules 8; SR-2007-1-31 lines 30 to 32: 2, 4, 3; SR-2006-11-21 lines
    ///     29 and 30: items 3, rules 2, no icons). Catches fields on another member.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="items">The item resource's ordinal.</param>
    /// <param name="rules">The rule resource's ordinal.</param>
    /// <param name="icons">The icon resource's ordinal, or -1 for none.</param>
    [Theory]
    [InlineData("2007-4-27", 4, 8, 7)]
    [InlineData("2007-1-31", 2, 3, 4)]
    [InlineData("2006-11-21", 3, 2, -1)]
    public void GlobalStream_NamesItsTables(string build, int items, int rules, int icons)
    {
        ArgumentNullException.ThrowIfNull(build);
        var globalStream = Assert.Single(Of(Load(build), OblivionPspRecordSource.PackEntryRecordType),
            static record => record.FullName == "GlobalStream");

        Assert.StartsWith("Resource " + items + " (rwID_ITEMS): ", Field(globalStream, OblivionPspItemRecords.ItemTableField),
            StringComparison.Ordinal);
        Assert.StartsWith("Resource " + rules + " (rwID_RULES): ", Field(globalStream, OblivionPspItemRecords.RuleTableField),
            StringComparison.Ordinal);
        Assert.DoesNotContain("\n", Field(globalStream, OblivionPspItemRecords.ItemTableField), StringComparison.Ordinal);
        if (icons < 0)
        {
            Assert.False(globalStream.Fields.ContainsKey(OblivionPspItemRecords.IconTableField));
        }
        else
        {
            Assert.StartsWith("Resource " + icons + " (rwID_ICONS): ",
                Field(globalStream, OblivionPspItemRecords.IconTableField), StringComparison.Ordinal);
        }
    }

    private static List<string> WithNotes(string build)
    {
        return Of(Load(build), OblivionPspRecordSource.IconRecordType)
            .Where(static icon => icon.Fields.ContainsKey("ContentNotes"))
            .Select(static icon => icon.EditorId!)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static (List<(GenericEsmRecord A, GenericEsmRecord B)> Paired, int OnlyA, int OnlyB) Pair(
        List<GenericEsmRecord> a, List<GenericEsmRecord> b)
    {
        var byFormId = b.ToDictionary(static record => record.FormId);
        var paired = new List<(GenericEsmRecord A, GenericEsmRecord B)>();
        foreach (var record in a)
        {
            if (byFormId.TryGetValue(record.FormId, out var other))
            {
                paired.Add((record, other));
            }
        }

        return (paired, a.Count - paired.Count, b.Count - paired.Count);
    }

    private static int Count(List<GenericEsmRecord> items, string inGameText)
    {
        return items.Count(item => item.Fields.TryGetValue("InGame", out var value) && value is string text &&
                                   text.Contains(inGameText, StringComparison.Ordinal));
    }

    private static List<GenericEsmRecord> NewRecords(List<GenericEsmRecord> records)
    {
        return records.Where(static record => record.RecordType == OblivionPspRecordSource.ItemRecordType ||
                                              record.RecordType == OblivionPspRecordSource.RuleRecordType ||
                                              record.RecordType == OblivionPspRecordSource.IconRecordType).ToList();
    }

    private static GenericEsmRecord ByFormId(List<GenericEsmRecord> records, uint formId)
    {
        return Assert.Single(records, record => record.FormId == formId);
    }

    private static GenericEsmRecord ByEditorId(List<GenericEsmRecord> records, string editorId)
    {
        return Assert.Single(records, record => string.Equals(record.EditorId, editorId, StringComparison.Ordinal));
    }

    private static string Field(GenericEsmRecord record, string field)
    {
        return Assert.IsType<string>(record.Fields[field]);
    }

    private static List<GenericEsmRecord> Of(List<GenericEsmRecord> records, string recordType)
    {
        return records.Where(record => record.RecordType == recordType).ToList();
    }

    /// <summary>The build's records, kept for the class's other cases, or a skip naming the build that is not staged.</summary>
    private static List<GenericEsmRecord> Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null || !File.Exists(Path.Combine(root, "PSP_GAME", "USRDIR", "GR.ARC")),
            RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue(build, out var records))
            {
                var collection = new RecordCollection();
                OblivionPspRecordSource.Populate(root, collection, TestContext.Current.CancellationToken);
                records = collection.GenericRecords;
                Loaded[build] = records;
            }

            return records;
        }
    }
}
