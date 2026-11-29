using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspItemTableFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks of the Oblivion PSP item (OPIT), rule (OPRU) and icon (OPIC) records
///     (<see cref="OblivionPspItemRecords" />), on tables written by <see cref="OblivionPspItemTableFixtures" /> (typed from
///     the item layout study, never from the production layout). Every key, FormID and sentence expected below is a
///     literal: a key is worked out by hand in its comment from bytes the test writes, a FormID is a measured value
///     (<c>TestOutput/mobile-20261111/PSP-ITEMS/measure/out/sr-2007-4-27.txt</c> L lines 720 to 728, and the I lines of
///     <c>measure/out-i5/</c> named at each use), a sentence is the product text of the rule table
///     (<c>TestOutput/mobile-20261111/PSP-ITEMS/design/DESIGN-I2.md</c> sections 1 and 2).
/// </summary>
public sealed class OblivionPspItemRecordsTests
{
    private const string Sdb = "English__United_States_.sdb";
    private const int Member = 3;
    private const string January31 = "2007-1-31";
    private const string April27 = "2007-4-27";
    private const string November21 = "2006-11-21";
    private const string January11 = "2007-1-11";

    private static readonly string[] OrderedTypes = ["OPIT", "OPIT", "OPIT", "OPRU", "OPIC", "OPIC", "OPIC"];

    // L lines 720 to 728 of measure/out/sr-2007-4-27.txt; UNDEFINED: measure/out-i5/sr-2007-4-27.txt lines 93 and 572.
    private static readonly uint[] OrderedFormIds =
        [0x73C3DDA0, 0x730427C2, 0x730C662C, 0x74D092FE, 0x75C3DDA0, 0x754288D6, 0x7572DC17];

    private static readonly string[] ItemKeys =
        ["ShownName", "Kind", "Numbers", "HowToRead", "Rules", "Basis", "InGame", "Icon", "RuleTexts", "Name", "Index", "Asset"];

    private static readonly string[] RuleKeys =
        ["Text", "HowToRead", "Rules", "Basis", "ChosenWhen", "Name", "Index", "Resource"];

    private static readonly string[] IconKeys =
        ["Picture", "UsedBy", "HowToRead", "Rules", "Basis", "Items", "PictureRule", "Name", "Index", "Resource"];

    private static readonly (string Identity, uint Index)[] SharedIndex = [("A", 0x123456u), ("B", 0x123456u)];

    private static readonly byte[] ZeroFill = [0x00, 0x00];

    private static readonly byte[] SignedAsset = [0x61, 0xE9];

    private static readonly OblivionPspItemProgram[] Programs =
    [
        OblivionPspItemProgram.None, OblivionPspItemProgram.November21, OblivionPspItemProgram.January31,
        OblivionPspItemProgram.April27
    ];

    // The rule table of DESIGN-I2.md section 1 as DESIGN-I2-DELTA.md section 1 changes it, cell by cell (the mark of
    // each program's first row): 2006-11-21, 2007-1-31, 2007-4-27 (B both, O one, - none).
    private static readonly (OblivionPspItemRule Rule, string Cells)[] MarkTable =
    [
        (OblivionPspItemRule.ShownName, "BBB"),
        (OblivionPspItemRule.Placeholders, "BBB"),
        (OblivionPspItemRule.Description, "--O"),
        (OblivionPspItemRule.Numbers, "BBB"),
        (OblivionPspItemRule.Shield, "-B-"),
        (OblivionPspItemRule.HashOnly, "-BB"),
        (OblivionPspItemRule.Tabs, "-BB"),
        (OblivionPspItemRule.Strike, "BBB"),
        (OblivionPspItemRule.RuleTexts, "BBB"),
        (OblivionPspItemRule.Ranks, "-BB"),
        (OblivionPspItemRule.Ranks20061121, "B--"),
        (OblivionPspItemRule.Lookup, "-B-"),
        (OblivionPspItemRule.Icons, "-BB"),
        (OblivionPspItemRule.Icons20061121, "O--"),
        (OblivionPspItemRule.Census, "BBB")
    ];

    // The parts only one reader read (review M1 and M5; DESIGN-I2-DELTA.md section 1; the second reader's page,
    // TestOutput/matrix-plan-20261116/PSP-PROGRAM-READS/items-0427-verify/VERIFY.md lines 81 to 83, 104 to 110, 138
    // to 142, 166).
    private static readonly (OblivionPspItemRule Rule, string Part)[] OneReaderParts =
    [
        (OblivionPspItemRule.Tabs, "in the 2007-1-31 program, that every spell list compares the category only, and the coin rule"),
        (OblivionPspItemRule.Tabs, "in the 2007-4-27 program, that the menu's own data sets the GOLDCOIN flag"),
        (OblivionPspItemRule.Strike, "in the 2007-1-31 program, the bow hit's MARKSMAN_HIT rule"),
        (OblivionPspItemRule.Strike, "in the 2006-11-21 program, the stealth test of the striker"),
        (OblivionPspItemRule.RuleTexts, "in the 2007-4-27 program, the test of a missing or short text"),
        (OblivionPspItemRule.Ranks, "in the 2007-4-27 program, for the block"),
        (OblivionPspItemRule.Icons, "in the 2007-1-31 and 2007-4-27 programs, the read at address 0 and the cut at the last '.'")
    ];

    /// <summary>
    ///     T1: OPIT in array order, then OPRU, then OPIC; FormIDs by the name hash in their domains, the second ICON_SCROLL
    ///     as ICON_SCROLL#2. Catches the add-fold or array-index FormID and the two icon records merged.
    /// </summary>
    [Fact]
    public void RecordOrder_ItemsThenRulesThenIcons()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), GoldCoin(), Simple("HAND"))),
            (OblivionPspBlockResourceScan.RulesType, RulePayload(new FixtureNamedText(N("RM_UR_NULL"), "Mod(This.Health,1)"))),
            (OblivionPspBlockResourceScan.IconsType, IconPayload(
                new FixtureNamedText(N("UNDEFINED"), null),
                new FixtureNamedText(N("ICON_SCROLL"), "IconScroll1"),
                new FixtureNamedText(N("ICON_SCROLL"), "IconScroll1"))));

        var records = Build(scan, April27);

        Assert.Equal(OrderedTypes, records.Select(static record => record.RecordType));
        Assert.Equal(OrderedFormIds, records.Select(static record => record.FormId));
        Assert.Equal("Icon_ICON_SCROLL", records[5].EditorId);
        Assert.Equal("Icon_ICON_SCROLL__2", records[6].EditorId);
    }

    /// <summary>T2: two identities of one index throw, naming both and the index; nothing is renumbered.</summary>
    [Fact]
    public void EnsureUnique_Throws_NamingBoth()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            OblivionPspItemRecords.EnsureUnique("items", SharedIndex));

        Assert.Contains("'A'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'B'", error.Message, StringComparison.Ordinal);
        Assert.Contains("0x123456", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     T3: two item names that differ only in case share an index (the name hash folds case) and the load throws.
    ///     Catches a case-sensitive identity rule over a case-blind hash.
    /// </summary>
    [Fact]
    public void CaseOnlyNames_Throw()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), Simple("Ab"), Simple("AB"))));

        var error = Assert.Throws<InvalidOperationException>(() => Build(scan, January31));

        Assert.Contains("'Ab'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'AB'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>T4: an icon name the table holds twice gives two records, the second with __2; no throw.</summary>
    [Fact]
    public void IconNameTwice_IsTwoRecords()
    {
        var scan = Scan((OblivionPspBlockResourceScan.IconsType, IconPayload(
            new FixtureNamedText(N("UNDEFINED"), null),
            new FixtureNamedText(N("ICON_X"), "PicX"),
            new FixtureNamedText(N("ICON_X"), "PicX"))));

        var records = Build(scan, January31);

        Assert.Equal(3, records.Count);
        Assert.Equal("Icon_ICON_X", records[1].EditorId);
        Assert.Equal("Icon_ICON_X__2", records[2].EditorId);
        Assert.Equal("No item table in this pack.", Field(records[1], "UsedBy"));
    }

    /// <summary>
    ///     T5: the field order of each type (up front, then Rules and Basis, then the details), the read HowToRead, and the
    ///     Asset join to the string record and to the other item of the same asset. Key of "a": 0x61 (one byte).
    /// </summary>
    [Fact]
    public void FieldOrder_IsUpFrontThenRulesBasisThenDetails()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
                Item("X", "ONE_HANDED_BLADE", "WEAPONS", icon: "ICON_BADITEM"),
                Item("Y", "MISC", "MISC", icon: "ICON_BADITEM"))),
            (OblivionPspBlockResourceScan.RulesType, RulePayload(
                new FixtureNamedText(N("RM_UR_NOVICE_BLADE_HIT"), "Mod(Attacker.genpur0,1)"))),
            (OblivionPspBlockResourceScan.IconsType, IconPayload(
                new FixtureNamedText(N("UNDEFINED"), null),
                new FixtureNamedText(N("ICON_BADITEM"), "BadItem"))));
        var strings = Strings((0x61, "Ex"));
        var stringIds = new Dictionary<uint, string> { [0x61] = "a_text" };

        var records = Build(scan, January31, strings, stringIds: stringIds);

        var item = Record(records, "Item_X");
        Assert.Equal(ItemKeys, item.Fields.Keys.Take(ItemKeys.Length));
        Assert.Equal("Ex", Field(item, "ShownName"));
        Assert.Equal("Ex", item.FullName);
        Assert.Equal(
            "Field names are BMT's labels for stored fields. What this record says the game does was read in the 2007-1-31 program; each rule's mark in Rules says whether one reader or two read it. Basis names the stored fields behind the lines above.",
            Field(item, "HowToRead"));
        Assert.Equal("\"a\", key 0x00000061 (string record a_text); also the asset string of Item_Y", Field(item, "Asset"));
        Assert.Equal("Class ONE_HANDED_BLADE, category WEAPONS.", Field(item, "Kind"));
        Assert.Equal("Weight 115, price 6, damage 15, armor rating 0, level needed 1.", Field(item, "Numbers"));
        Assert.Equal("ICON_BADITEM: icon record 1, Icon_ICON_BADITEM, picture \"BadItem\" (item rule 11).",
            Field(item, "Icon"));

        Assert.Equal(RuleKeys, Record(records, "Rule_RM_UR_NOVICE_BLADE_HIT").Fields.Keys);
        var icon = Record(records, "Icon_ICON_BADITEM");
        Assert.Equal(IconKeys, icon.Fields.Keys);
        Assert.Equal("2 items take it.", Field(icon, "UsedBy"));
        Assert.Equal("Item_X\nItem_Y", Field(icon, "Items"));
    }

    /// <summary>
    ///     T6: a 2007-1-11 record carries no Rules field and says "not read for this build" in every Basis line and in
    ///     InGame, with the measured sentence on the 2007-1-31 table; the same table under 2007-1-31 carries Rules (the
    ///     control). Catches a gate on the layout alone and a 2007-1-31 rule printed for 2007-1-11.
    /// </summary>
    [Fact]
    public void NotReadBuild_CarriesNoRule()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(Undefined(), Item("BLADE", "ONE_HANDED_BLADE", "WEAPONS"))));
        var strings = Strings((0x61, "Blade text"));

        var notRead = Record(Build(scan, January11, strings), "Item_BLADE");
        var read = Record(Build(scan, January31, strings), "Item_BLADE");

        Assert.False(notRead.Fields.ContainsKey("Rules"));
        Assert.All(Field(notRead, "Basis").Split('\n'),
            static line => Assert.EndsWith("not read for this build.", line, StringComparison.Ordinal));
        Assert.Equal("What the game does with this item: not read for this build.", Field(notRead, "InGame"));
        Assert.Contains("the same 277 items", Field(notRead, "HowToRead"), StringComparison.Ordinal);
        Assert.Equal("Blade text (by BMT's key rule; not read for this build)", Field(notRead, "ShownName"));
        Assert.True(read.Fields.ContainsKey("Rules"));
        Assert.Equal("Blade text", Field(read, "ShownName"));
    }

    /// <summary>T7: a pack outside the known builds (no label) states stored values only, in two sentences.</summary>
    [Fact]
    public void NullLabel_IsNotRead()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(Undefined(), Item("BLADE", "ONE_HANDED_BLADE", "WEAPONS"))));

        var record = Record(Build(scan, null), "Item_BLADE");

        Assert.False(record.Fields.ContainsKey("Rules"));
        Assert.Equal(
            "Field names are BMT's labels for stored fields. This build's program was not read: the record states stored values only.",
            Field(record, "HowToRead"));
    }

    /// <summary>
    ///     T8: a 176-byte table under the 2007-1-31 label is not read for this layout; under 2006-11-21 it is read (the
    ///     control). Catches a gate on the label alone.
    /// </summary>
    [Fact]
    public void FamilyMismatch_IsNotReadForThisLayout()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(OblivionPspItemFamily.R176, Undefined(), Item("BLADE", "ONE_HANDED_BLADE", "WEAPONS"))));

        var mismatch = Record(Build(scan, January31), "Item_BLADE");
        var match = Record(Build(scan, November21), "Item_BLADE");

        Assert.False(mismatch.Fields.ContainsKey("Rules"));
        Assert.Equal("What the game does with this item: not read for this layout.", Field(mismatch, "InGame"));
        Assert.Contains("read for another item layout", Field(mismatch, "HowToRead"), StringComparison.Ordinal);
        Assert.True(match.Fields.ContainsKey("Rules"));
    }

    /// <summary>
    ///     T9: every ShownName case. Keys: "a" is 0x61, "b" is 0x62 (one byte each). Catches the placeholder printed for an
    ///     unread build and the NULL STRING test claimed for 2006-11-21.
    /// </summary>
    [Fact]
    public void ShownName_EveryCase()
    {
        FixtureItem[] items =
        [
            Undefined(),
            Item("FOUND", "MISC", "MISC"),
            Item("MISSING", "MISC", "MISC", "b"),
            Item("NULLED", "MISC", "MISC", null),
            Item("EMPTY", "MISC", "MISC", string.Empty)
        ];
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(items)));
        var r176 = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(OblivionPspItemFamily.R176, items)));
        var strings = Strings((0x61, "Found text"));

        var read = Build(scan, January31, strings);
        var notRead = Build(scan, January11, strings);
        var november = Build(r176, November21, strings);

        Assert.Equal("Found text", Field(Record(read, "Item_FOUND"), "ShownName"));
        Assert.Equal("The game shows NO STRING: no text has this item's key.", Field(Record(read, "Item_MISSING"), "ShownName"));
        Assert.Equal("[MISSING]", Record(read, "Item_MISSING").FullName);
        Assert.Equal("The game shows NULL STRING: the item names no asset string.",
            Field(Record(read, "Item_NULLED"), "ShownName"));
        Assert.Equal("The game shows ZERO STRING: the asset string is empty.",
            Field(Record(read, "Item_EMPTY"), "ShownName"));

        Assert.Equal("Found text (by BMT's key rule; not read for this build)",
            Field(Record(notRead, "Item_FOUND"), "ShownName"));
        Assert.Equal("No text has this item's key.", Field(Record(notRead, "Item_MISSING"), "ShownName"));
        Assert.Equal("Names no asset string.", Field(Record(notRead, "Item_NULLED"), "ShownName"));
        Assert.Equal("The asset string is empty.", Field(Record(notRead, "Item_EMPTY"), "ShownName"));

        var nulled = Record(november, "Item_NULLED");
        Assert.Equal("Names no asset string.", Field(nulled, "ShownName"));
        Assert.Contains("the 2006-11-21 program has no test for this", Field(nulled, "Basis"), StringComparison.Ordinal);

        Assert.Equal("No string database was read.", Field(Record(Build(scan, January31), "Item_FOUND"), "ShownName"));
        var juneRule = OblivionPspStringDatabase.Parse(OblivionPspStringFixtures.Database((0x61, "Found text")), "String.db");
        Assert.Equal("No text was looked up: the read string database keys its texts another way.",
            Field(Record(Build(scan, January31, juneRule), "Item_FOUND"), "ShownName"));
    }

    /// <summary>
    ///     T10: the shown-name key adds each byte as a SIGNED number. "a" then 0xE9: 0x61 x 33 = 0xC81; plus -23 (0xE9 as a
    ///     signed byte) = 0xC6A; the unsigned near miss adds 233 and gives 0xD6A. A database holding the text under 0xC6A
    ///     shows it; one holding it only under 0xD6A shows NO STRING.
    /// </summary>
    [Fact]
    public void ShownName_UsesTheSignedFold()
    {
        Assert.Equal(0xC6Au, OblivionPspItemRecords.SignedFold31(SignedAsset));
        var asset = "a" + (char)0xE9;
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(Undefined(), Item("SIGNED", "MISC", "MISC", asset))));

        var signed = Record(Build(scan, January31, Strings((0xC6A, "Signed"))), "Item_SIGNED");
        var unsigned = Record(Build(scan, January31, Strings((0xD6A, "Unsigned"))), "Item_SIGNED");

        Assert.Equal("Signed", Field(signed, "ShownName"));
        Assert.Equal("The game shows NO STRING: no text has this item's key.", Field(unsigned, "ShownName"));
    }

    /// <summary>
    ///     T11: case is kept. The asset psp_item_Rhalta5Key folds to 0x4378A4BA as stored and 0x44CB50FA lower-cased
    ///     (TestOutput/mobile-20261111/PSP-ITEMS/checks/checks2-2007-4-27.txt line 818 and checks2-2007-1-31.txt line 730):
    ///     a database holding only the lower-cased key shows NO STRING. Catches the lower-cased lookup.
    /// </summary>
    [Fact]
    public void ShownName_KeepsCase()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(Undefined(), Item("RHALTA_KEY5", "MISC", "KEYS", "psp_item_Rhalta5Key"))));

        var lowered = Record(Build(scan, January31, Strings((0x44CB50FA, "Portcullis Key"))), "Item_RHALTA_KEY5");
        var stored = Record(Build(scan, January31, Strings((0x4378A4BA, "Portcullis Key"))), "Item_RHALTA_KEY5");

        Assert.Equal("The game shows NO STRING: no text has this item's key.", Field(lowered, "ShownName"));
        Assert.Equal("Portcullis Key", Field(stored, "ShownName"));
    }

    /// <summary>
    ///     T12: the group follows the STORED category hash, never the text: the text WEAPONS under another hash is never
    ///     listed, the text XYZ under the hash of WEAPONS is listed in the WEAPONS group.
    /// </summary>
    [Fact]
    public void Kind_ComparesTheStoredHash()
    {
        var weapons = Fold31("WEAPONS");
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
            Simple("TEXTONLY") with { Category = new FixtureName("WEAPONS", weapons + 1) },
            Simple("HASHONLY") with { Category = new FixtureName("XYZ", weapons) })));

        var records = Build(scan, January31);

        Assert.Contains("The inventory never lists it (the tab rule).", Lines(Record(records, "Item_TEXTONLY"), "InGame"));
        Assert.Contains("The inventory lists it in the WEAPONS group (the tab rule).",
            Lines(Record(records, "Item_HASHONLY"), "InGame"));
    }

    /// <summary>
    ///     T13: the use order of 2007-1-31, first test that holds, with the shield's two lines and the TOUCHMAGIC case; in
    ///     2007-4-27 only the order of the tests and rule text 3 on use are stated. Catches a class-first or category-first
    ///     order and the 2007-1-31 outcomes printed for 2007-4-27.
    /// </summary>
    [Fact]
    public void UseOrder_Precedence()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
            Item("POTIONAMMO", "AMMO", "POTIONS"),
            Item("TORCH", "MISC", "MISC"),
            Item("TORCHX", "MISC", "MISC"),
            Item("CLAYMORE", "TWO_HANDED_BLADE", "WEAPONS"),
            Item("BUCKLER", "SHIELD", "APPAREL"),
            Item("TOUCH", "TOUCHMAGIC", "DESTRUCTION"))));

        var records = Build(scan, January31);
        var april = Build(scan, April27);

        Assert.Contains("Using it consumes one and runs its rule text 3 (item rule 6, item rule 7).",
            Lines(Record(records, "Item_POTIONAMMO"), "InGame"));
        Assert.Contains("Using it puts it in the weapon slot (item rule 6).", Lines(Record(records, "Item_TORCH"), "InGame"));
        Assert.Contains("Using it does nothing (item rule 6).", Lines(Record(records, "Item_TORCHX"), "InGame"));
        Assert.Contains("Using it puts it in the weapon slot and empties the shield slot (item rule 6).",
            Lines(Record(records, "Item_CLAYMORE"), "InGame"));
        var buckler = Lines(Record(records, "Item_BUCKLER"), "InGame");
        Assert.Contains("Using it puts it in the shield slot, only while the weapon held is one-handed (item rule 6).",
            buckler);
        Assert.Contains("When its wearer takes damage, the armor rating used for the shield is the worn armor's, not this item's (item rule 5).",
            buckler);
        var touch = Lines(Record(records, "Item_TOUCH"), "InGame");
        Assert.Contains(
            "Using it hands it to the spell slot, whose setter tests for SELFMAGIC or TARGETMAGIC; what it does with a TOUCHMAGIC item: not read for this build (item rule 6).",
            touch);
        Assert.DoesNotContain(touch, static line => line.StartsWith("Casting it", StringComparison.Ordinal));

        Assert.Contains(
            "Using it runs its rule text 3; whether one is consumed: not read for this build (item rule 6, item rule 7).",
            Lines(Record(april, "Item_POTIONAMMO"), "InGame"));
        Assert.Contains(
            "Using it takes the use test for class SHIELD, the first that holds; what that test does: not read for this build (item rule 6).",
            Lines(Record(april, "Item_BUCKLER"), "InGame"));
        Assert.Contains(
            "Using it takes the use test for class MISC named TORCH, the first that holds; what that test does: not read for this build (item rule 6).",
            Lines(Record(april, "Item_TORCH"), "InGame"));
    }

    /// <summary>
    ///     T14: what 2007-4-27 reads that 2007-1-31 does not, and the reverse: the spells group's class filter and the
    ///     GOLDCOIN flag (2007-4-27), the unfiltered spell lists and the two coin settings (2007-1-31), the spell slot and
    ///     the cast (2007-1-31 only, CONJURATION spelled as the data spells it), and the bow-projectile line for an AMMO
    ///     item of category WEAPONS only.
    /// </summary>
    [Fact]
    public void April27_Gates()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
            Item("SPELLAMMO", "AMMO", "DESTRUCTION"),
            Item("SPELL", "TARGETMAGIC", "DESTRUCTION"),
            Item("GOLDCOIN", "MISC", "MISC"),
            Item("SUMMON", "SELFMAGIC", "CONJURATION"),
            Item("ARROW", "AMMO", "WEAPONS"))));

        var april = Build(scan, April27);
        var january = Build(scan, January31);

        Assert.Contains(
            "The inventory never lists it: its category is a school and its class is not TARGETMAGIC, TOUCHMAGIC or SELFMAGIC (the tab rule).",
            Lines(Record(april, "Item_SPELLAMMO"), "InGame"));
        Assert.Contains("The inventory lists it in the spells group; its class is not compared (the tab rule).",
            Lines(Record(january, "Item_SPELLAMMO"), "InGame"));
        Assert.Contains(
            "Using it takes the use test for class AMMO, the first that holds; what that test does: not read for this build (item rule 6).",
            Lines(Record(april, "Item_SPELLAMMO"), "InGame"));
        Assert.DoesNotContain(Lines(Record(january, "Item_SPELLAMMO"), "InGame"),
            static line => line.StartsWith("When it hits as the projectile of a bow", StringComparison.Ordinal));
        Assert.Contains("When it hits as the projectile of a bow, its rule text 3 runs (the strike rule).",
            Lines(Record(january, "Item_ARROW"), "InGame"));
        Assert.Contains(
            "Casting it runs its rule text 3 on the caster and the caster's RM_UR_<rank>_CONJOURATION_CAST rule (item rule 6, item rule 7).",
            Lines(Record(january, "Item_SUMMON"), "InGame"));

        var aprilSpell = Lines(Record(april, "Item_SPELL"), "InGame");
        Assert.Contains("What using it does: not read for this build.", aprilSpell);
        Assert.Contains("What casting it does: not read for this build.", aprilSpell);
        var januarySpell = Lines(Record(january, "Item_SPELL"), "InGame");
        Assert.Contains("Using it puts it in the spell slot (item rule 6).", januarySpell);
        Assert.Contains(
            "Casting it runs its rule text 3 on the caster and the caster's RM_UR_<rank>_DESTRUCTION_CAST rule (item rule 6, item rule 7).",
            januarySpell);

        Assert.Contains(
            "The inventory lists it in the BOOKS, KEYS, STONES and MISC group only when a flag of the menu is set, which the menu's own data sets; which menus set it is not read (the tab rule).",
            Lines(Record(april, "Item_GOLDCOIN"), "InGame"));
        Assert.Contains(
            "The inventory lists it in the BOOKS, KEYS, STONES and MISC group only when two settings of the menu allow it; what they are is not read (the tab rule).",
            Lines(Record(january, "Item_GOLDCOIN"), "InGame"));
        Assert.Contains(
            "the tab rule (read by both readers in the 2007-1-31 and 2007-4-27 programs; in the 2007-1-31 program, that every spell list compares the category only, and the coin rule: read by one reader; in the 2007-4-27 program, that the menu's own data sets the GOLDCOIN flag: read by one reader): ",
            Field(Record(april, "Item_GOLDCOIN"), "Rules"), StringComparison.Ordinal);
    }

    /// <summary>T15: the marks are the rule table, cell by cell, and no rule is read for None.</summary>
    [Fact]
    public void RuleMarks_AreTheTable()
    {
        foreach (var (rule, cells) in MarkTable)
        {
            for (var program = 1; program < Programs.Length; program++)
            {
                var expected = cells[program - 1] switch
                {
                    'B' => OblivionPspItemRules.BothReaders,
                    'O' => OblivionPspItemRules.OneReader,
                    _ => null
                };
                Assert.Equal(expected, OblivionPspItemRules.MarkOf(rule, Programs[program]));
            }

            Assert.Null(OblivionPspItemRules.MarkOf(rule, OblivionPspItemProgram.None));
        }

        Assert.Equal(Enum.GetValues<OblivionPspItemRule>().Length, MarkTable.Length);
        foreach (var (rule, part) in OneReaderParts)
        {
            Assert.Contains(part + ": " + OblivionPspItemRules.OneReader, OblivionPspItemRules.Quote(rule),
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     T16: 2006-11-21 states the strike (both readers; its stealth test one) and the division by 25 for the strike's
    ///     actions only; the group, the use, the shot and the runner's handling of an empty text are not read there. The
    ///     armor rule names and RM_UR_NULL by build. Catches the 2007-1-31 ranks applied to 2006-11-21.
    /// </summary>
    [Fact]
    public void November21_Gates()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(OblivionPspItemFamily.R176, Undefined(),
                Item("BLADE", "ONE_HANDED_BLADE", "WEAPONS"),
                Item("BOW", "BOW_HANDED_WEAPON", "WEAPONS"))),
            (OblivionPspBlockResourceScan.RulesType, RulePayload(
                new FixtureNamedText(N("RM_UR_NULL"), string.Empty),
                new FixtureNamedText(N("RM_UR_NOVICE_BLADE_HIT"), "Mod(Attacker.genpur0,1)"),
                new FixtureNamedText(N("RM_UR_NOVICE_CREEP"), "Mod(This.genpur0,1)"),
                new FixtureNamedText(N("RM_UR_HEAVY_ARMOUR_TAKE_DMG"), "Mod(This.genpur0,1)"),
                new FixtureNamedText(N("RM_UR_LIGHT_ARMOUR_TAKE_DMG"), "Mod(This.genpur0,1)"))));

        var november = Build(scan, November21);
        var blade = Record(november, "Item_BLADE");
        var lines = Lines(blade, "InGame");

        Assert.Contains("Which inventory group lists it: not read for this build.", lines);
        Assert.Contains("What using it does: not read for this build.", lines);
        Assert.Contains(
            "A strike with it runs its rule text 3, then the striker's RM_UR_<rank>_BLADE_HIT rule on the blade skill, or STLTH_BLADE_HIT when a test of the striker says so (the strike rule).",
            lines);
        Assert.Contains("in the 2006-11-21 program, the strike without the bow hit: read by both readers",
            Field(blade, "Rules"), StringComparison.Ordinal);
        Assert.Contains("in the 2006-11-21 program, the stealth test of the striker: read by one reader",
            Field(blade, "Rules"), StringComparison.Ordinal);
        Assert.Contains("Rule text 3: empty; what the game does with it: not read for this build.",
            Lines(blade, "RuleTexts"));
        Assert.Contains("What its shot does: not read for this build.", Lines(Record(november, "Item_BOW"), "InGame"));

        Assert.Equal(
            "Taken when the action BLADE_HIT runs with a skill of 0 to 24, by arithmetic on the division by 25 (the 2006-11-21 rank rule).",
            Field(Record(november, "Rule_RM_UR_NOVICE_BLADE_HIT"), "ChosenWhen"));
        Assert.Equal("Ranked NOVICE for the action CREEP by its name; when it is taken: not read for this build.",
            Field(Record(november, "Rule_RM_UR_NOVICE_CREEP"), "ChosenWhen"));
        Assert.False(Record(november, "Rule_RM_UR_NULL").Fields.ContainsKey("ChosenWhen"));
        Assert.StartsWith("the 2006-11-21 rank rule (read by both readers in the 2006-11-21 program): ",
            Field(Record(november, "Rule_RM_UR_NOVICE_BLADE_HIT"), "Rules"), StringComparison.Ordinal);

        var january = Build(scan, January31);
        Assert.Equal("Taken when the action BLADE_HIT runs with a skill of 1 to 4 (item rule 8).",
            Field(Record(january, "Rule_RM_UR_NOVICE_BLADE_HIT"), "ChosenWhen"));
        Assert.Equal("Taken when a ranked action's skill, truncated, is outside 1 to 20 (item rule 8).",
            Field(Record(january, "Rule_RM_UR_NULL"), "ChosenWhen"));
        Assert.Equal("Run when the wearer of an armor of weight 126 or more takes damage (item rule 4).",
            Field(Record(january, "Rule_RM_UR_HEAVY_ARMOUR_TAKE_DMG"), "ChosenWhen"));
        Assert.Equal("Run when the wearer of an armor of weight under 126 takes damage (item rule 4).",
            Field(Record(january, "Rule_RM_UR_LIGHT_ARMOUR_TAKE_DMG"), "ChosenWhen"));

        var april = Build(scan, April27);
        Assert.Equal("Taken when the skill of a strike, a bow hit or a block, truncated, is outside 1 to 20 (item rule 8).",
            Field(Record(april, "Rule_RM_UR_NULL"), "ChosenWhen"));
        Assert.False(Record(april, "Rule_RM_UR_HEAVY_ARMOUR_TAKE_DMG").Fields.ContainsKey("ChosenWhen"));
        Assert.False(Record(april, "Rule_RM_UR_LIGHT_ARMOUR_TAKE_DMG").Fields.ContainsKey("ChosenWhen"));
    }

    /// <summary>
    ///     T17: the item-to-icon join by the stored hash from index 1: a name at records 2 and 3 resolves to 2 (the later
    ///     record says so); a name only at record 0 never resolves; a name no record holds; a hash of 0 by build; a name at
    ///     records 0 and 2 resolves to 2; no icon table in 2006-11-21 and outside the known builds. Catches a lookup from 0,
    ///     a last-wins lookup and a text join.
    /// </summary>
    [Fact]
    public void IconJoin_EveryCase()
    {
        var items = ItemPayload(Undefined(),
            Item("I_ZERO", "MISC", "MISC", icon: "ZERO"),
            Item("I_X", "MISC", "MISC", icon: "X"),
            Item("I_Y", "MISC", "MISC", icon: "Y"),
            Item("I_NONE", "MISC", "MISC", icon: "NOPE"),
            Simple("I_HASH0") with { Icon = new FixtureName(string.Empty, 0) });
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, items),
            (OblivionPspBlockResourceScan.IconsType, IconPayload(
                new FixtureNamedText(N("ZERO"), "Pic0"),
                new FixtureNamedText(N("X"), "PicX"),
                new FixtureNamedText(N("Y"), "PicY"),
                new FixtureNamedText(N("Y"), "PicY2"))));

        var january = Build(scan, January31);

        Assert.Equal("ZERO: only icon record 0 holds this name, and index 0 is never taken (item rule 11).",
            Field(Record(january, "Item_I_ZERO"), "Icon"));
        Assert.Equal("X: icon record 1, Icon_X, picture \"PicX\" (item rule 11).", Field(Record(january, "Item_I_X"), "Icon"));
        Assert.Equal("Y: icon record 2, Icon_Y, picture \"PicY\" (item rule 11).", Field(Record(january, "Item_I_Y"), "Icon"));
        Assert.Equal(
            "NOPE: no icon record has this name's hash, so when the inventory lists the item the game reads its picture name from address 0; what follows is not read (item rule 11).",
            Field(Record(january, "Item_I_NONE"), "Icon"));
        Assert.Equal("(empty): the icon name's hash is 0; whether a hash of 0 finds a record: not read for this build.",
            Field(Record(january, "Item_I_HASH0"), "Icon"));
        Assert.Equal("No item takes it: the game takes record 2 (Icon_Y) for this name.",
            Field(Record(january, "Icon_Y__2"), "UsedBy"));
        Assert.Equal("Records 2 and 3 both hold this name; the game takes record 2 (item rule 11).",
            Field(Record(january, "Icon_Y"), "Lookup"));
        Assert.Equal("No item takes it: index 0 is never taken.", Field(Record(january, "Icon_ZERO"), "UsedBy"));
        Assert.Equal("Index 0 is never taken by a lookup (item rule 11).", Field(Record(january, "Icon_ZERO"), "Lookup"));

        Assert.Equal(
            "(empty): the icon name's hash is 0, which finds nothing, so when the inventory lists the item the game reads its picture name from address 0; what follows is not read (item rule 11).",
            Field(Record(Build(scan, April27), "Item_I_HASH0"), "Icon"));

        var zeroAndTwo = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), Item("I_X", "MISC", "MISC", icon: "X"))),
            (OblivionPspBlockResourceScan.IconsType, IconPayload(
                new FixtureNamedText(N("X"), "PicA"),
                new FixtureNamedText(N("Q"), "PicQ"),
                new FixtureNamedText(N("X"), "PicB"))));
        Assert.Equal("X: icon record 2, Icon_X__2, picture \"PicB\" (item rule 11).",
            Field(Record(Build(zeroAndTwo, January31), "Item_I_X"), "Icon"));

        var noIcons = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(OblivionPspItemFamily.R176, Undefined(), Item("I_X", "MISC", "MISC", icon: "X"))));
        Assert.Equal(
            "X: this build has no icon table; its program looks icon names up in a table of its own (the 2006-11-21 icon rule).",
            Field(Record(Build(noIcons, November21), "Item_I_X"), "Icon"));
        Assert.Equal("X: this pack has no icon table.", Field(Record(Build(noIcons, null), "Item_I_X"), "Icon"));
    }

    /// <summary>
    ///     T18: an EditorID another record holds, ignoring case, becomes Item_ and the index (ELVEN_LONGSWORD is index
    ///     0xA54204: TestOutput/mobile-20261111/PSP-ITEMS/measure/out-i5/sr-2006-11-21.txt line 140), with the note naming
    ///     the holder; when the fallback is held too, the load throws naming both. Catches a case-sensitive check.
    /// </summary>
    [Fact]
    public void EditorIdFallback_AndItsNote()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType,
            ItemPayload(Undefined(), Item("ELVEN_LONGSWORD", "ONE_HANDED_BLADE", "WEAPONS"))));
        var taken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["item_elven_longsword"] = "the OPST record item_elven_longsword"
        };

        var record = Assert.Single(Build(scan, November21, taken: taken), static r => r.FormId == 0x73A54204);

        Assert.Equal("Item_A54204", record.EditorId);
        Assert.Equal(
            "Item_ELVEN_LONGSWORD is taken, ignoring case, by the OPST record item_elven_longsword; the record's index is used instead. Another build may give this record its own name.",
            Field(record, "EditorIdNote"));

        taken["Item_A54204"] = "the OPST record other";
        var error = Assert.Throws<InvalidOperationException>(() => Build(scan, November21, taken: taken));
        Assert.Contains("Item_ELVEN_LONGSWORD", error.Message, StringComparison.Ordinal);
        Assert.Contains("Item_A54204", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     T19: a field over the budget holds the budget sentence and the OPAK field names the record. With the default
    ///     budget the GOLDCOIN Rules field is longer than 1,000 characters (checked first, so the case is real).
    /// </summary>
    [Fact]
    public void FieldBudget_ReplacesTheField()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), GoldCoin())));
        Assert.True(Field(Record(Build(scan, January31), "Item_GOLDCOIN"), "Rules").Length > 1000);
        var memberFields = new OblivionPspMemberFields();

        var record = Record(Build(scan, January31, memberFields: memberFields, budget: 1000), "Item_GOLDCOIN");

        var rules = Field(record, "Rules");
        Assert.StartsWith("Rules: ", rules, StringComparison.Ordinal);
        Assert.EndsWith("over this field's budget of 1,000; not shown", rules, StringComparison.Ordinal);
        Assert.Contains("The record Item_GOLDCOIN holds fields over their budget of 1,000 characters: Rules",
            OpakField(memberFields, OblivionPspItemRecords.ItemTableField), StringComparison.Ordinal);
    }

    /// <summary>
    ///     T20: every form of a rule text in 2007-1-31, and the value alone in 2007-1-11. Catches a claim about what the
    ///     parser does with a text it cannot parse.
    /// </summary>
    [Fact]
    public void RuleTexts_EveryForm()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
                Simple("SHORT") with { Rule1 = null, Rule2 = string.Empty, Rule3 = "ab" },
                Simple("NAMED") with { Rule1 = "RM_UR_NULL", Rule2 = "RM_NONE", Rule3 = "<enter rule>" })),
            (OblivionPspBlockResourceScan.RulesType, RulePayload(new FixtureNamedText(N("RM_UR_NULL"), "Mod(This.Health,1)"))));

        var records = Build(scan, January31);

        Assert.Equal(
            "Rule text 1: none, so nothing runs (item rule 7).\nRule text 2: empty, so nothing runs (item rule 7).\nRule text 3: \"ab\", too short, so nothing runs (item rule 7).",
            Field(Record(records, "Item_SHORT"), "RuleTexts"));
        Assert.Equal(
            "Rule text 1: names the rule RM_UR_NULL, record Rule_RM_UR_NULL; it runs when the item is put into a slot (item rule 7).\nRule text 2: names the rule RM_NONE, which no rule of this build's table holds; it runs when the item leaves a slot, before the next item's rule text 1 (item rule 7).\nRule text 3: \"<enter rule>\"; it runs on use, on a strike, on a bow hit and on a cast, as InGame says (item rule 7).",
            Field(Record(records, "Item_NAMED"), "RuleTexts"));
        Assert.Contains("Rule text 1: \"RM_UR_NULL\"; when it runs: not read for this build.",
            Lines(Record(Build(scan, January11), "Item_NAMED"), "RuleTexts"));
        var april = Record(Build(scan, April27), "Item_SHORT");
        Assert.Contains("Rule text 2: empty, so nothing runs (item rule 7).", Lines(april, "RuleTexts"));
        Assert.Contains("in the 2007-4-27 program, the test of a missing or short text: read by one reader",
            Field(april, "Rules"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     T21: one OPAK line per item resource: a refused one, the one that makes the records, a later one that reads and
    ///     makes none. Catches records from two tables and a refusal not shown.
    /// </summary>
    [Fact]
    public void OpakFields_PerResource()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, RulePayload(new FixtureNamedText(N("RM_UR_NULL"), "x"))),
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), Simple("A"))),
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), Simple("B"))));
        var memberFields = new OblivionPspMemberFields();

        var records = Build(scan, January31, memberFields: memberFields);

        Assert.Equal(2, records.Count);
        Assert.Equal(
            "Resource 0 (rwID_ITEMS): refused: The type word is 0x1104; an item table holds 0x1101.\nResource 1 (rwID_ITEMS): 2 items read, 212-byte records; the OPIT records.\nResource 2 (rwID_ITEMS): 2 items read; no records, as resource 1 of GlobalStream made them.",
            OpakField(memberFields, OblivionPspItemRecords.ItemTableField));
    }

    /// <summary>
    ///     T22: a reader finding inside a record goes to that record, one outside every record (the type header's fill) to
    ///     the OPAK field. Catches findings lost.
    /// </summary>
    [Fact]
    public void Findings_GoToTheirRecord()
    {
        var misc = Fold31("MISC");
        FixtureItem[] items = [Undefined(), Simple("ODD") with { Class = new FixtureName("MISC", misc + 1) }];
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayloadWithFill(items, ZeroFill)));
        var memberFields = new OblivionPspMemberFields();

        var records = Build(scan, January31, memberFields: memberFields);

        Assert.Contains("Record 1: the stored hash", Field(Record(records, "Item_ODD"), "ValueFindings"),
            StringComparison.Ordinal);
        Assert.False(Record(records, "Item_UNDEFINED").Fields.ContainsKey("ValueFindings"));
        Assert.Contains("Resource 0: The two unwritten bytes at block 0x2 are 00 00; every measured resource holds CD CD.",
            OpakField(memberFields, OblivionPspItemRecords.ItemTableField).Split('\n'));
    }

    /// <summary>
    ///     T23: OPIC UsedBy follows item rule 11 in 2007-1-31 (the later record of a repeated name takes no item) and only
    ///     counts the items naming the hash in 2007-1-11. Catches the lookup rule applied to an unread build.
    /// </summary>
    [Fact]
    public void OpicUsedBy_ByLabel()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(), Item("P", "MISC", "MISC", icon: "S"))),
            (OblivionPspBlockResourceScan.IconsType, IconPayload(
                new FixtureNamedText(N("UNDEF"), "Pic0"),
                new FixtureNamedText(N("S"), "PicS"),
                new FixtureNamedText(N("S"), "PicS"))));

        var january = Build(scan, January31);
        var notRead = Build(scan, January11);

        Assert.Equal("1 item takes it.", Field(Record(january, "Icon_S"), "UsedBy"));
        Assert.Equal("No item takes it: the game takes record 1 (Icon_S) for this name.",
            Field(Record(january, "Icon_S__2"), "UsedBy"));
        Assert.Equal("1 item names it.", Field(Record(notRead, "Icon_S"), "UsedBy"));
        Assert.Equal("1 item names it.", Field(Record(notRead, "Icon_S__2"), "UsedBy"));
    }

    /// <summary>T24: the armor rule's edge (weight 125 light, 126 heavy) in 2007-1-31; no armor line in 2007-4-27.</summary>
    [Fact]
    public void ArmorLine_Weight126()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
            Item("LIGHT", "ARMOUR", "APPAREL", weight: 125),
            Item("HEAVY", "ARMOUR", "APPAREL", weight: 126))));

        var january = Build(scan, January31);
        var april = Build(scan, April27);

        Assert.Contains("Worn, its weight 125 is under 126, so a hit on its wearer runs RM_UR_LIGHT_ARMOUR_TAKE_DMG (item rule 4).",
            Lines(Record(january, "Item_LIGHT"), "InGame"));
        Assert.Contains("Worn, its weight 126 is 126 or more, so a hit on its wearer runs RM_UR_HEAVY_ARMOUR_TAKE_DMG (item rule 4).",
            Lines(Record(january, "Item_HEAVY"), "InGame"));
        Assert.DoesNotContain(Lines(Record(april, "Item_HEAVY"), "InGame"),
            static line => line.StartsWith("Worn,", StringComparison.Ordinal));
    }

    /// <summary>
    ///     T25: the picture name is cut at its LAST dot (the second reader's page, VERIFY.md lines 104 to 108) in the two
    ///     read programs; an unread build has no PictureRule. Catches the first-dot cut of the first reading.
    /// </summary>
    [Fact]
    public void PictureRule_CutsAtTheLastDot()
    {
        var scan = Scan((OblivionPspBlockResourceScan.IconsType, IconPayload(
            new FixtureNamedText(N("UNDEFINED"), null),
            new FixtureNamedText(N("ICON_X"), "PicX"))));
        const string expected =
            "The game cuts the picture name at its last '.' and compares it with case kept against the names of the loaded textures; the first equal one is drawn (item rule 11).";

        Assert.Equal(expected, Field(Record(Build(scan, January31), "Icon_ICON_X"), "PictureRule"));
        Assert.Equal(expected, Field(Record(Build(scan, April27), "Icon_ICON_X"), "PictureRule"));
        Assert.False(Record(Build(scan, January11), "Icon_ICON_X").Fields.ContainsKey("PictureRule"));
    }

    /// <summary>
    ///     T26: in 2007-1-31 a school item of a non-magic class is listed by its category alone and says so; a magic one
    ///     gets the plain sentence; in 2007-4-27 the non-magic one is never listed. Catches the 4-27 filter applied to
    ///     1-31 and a 1-31 sentence that hides the unfiltered class.
    /// </summary>
    [Fact]
    public void January31_SpellListIgnoresClass()
    {
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
            Item("PROJ", "AMMO", "DESTRUCTION"),
            Item("SPELL", "TARGETMAGIC", "DESTRUCTION"))));

        var january = Build(scan, January31);

        Assert.Contains("The inventory lists it in the spells group; its class is not compared (the tab rule).",
            Lines(Record(january, "Item_PROJ"), "InGame"));
        Assert.Contains("The inventory lists it in the spells group (the tab rule).",
            Lines(Record(january, "Item_SPELL"), "InGame"));
        Assert.StartsWith("The inventory never lists it",
            Lines(Record(Build(scan, April27), "Item_PROJ"), "InGame")[0], StringComparison.Ordinal);
    }

    /// <summary>
    ///     T27: the coin rule per build, by the STORED name hash: 2007-1-31 two settings, 2007-4-27 the flag, 2006-11-21
    ///     the not-read group line; the text GOLDCOIN under another stored hash gets the plain sentence. Catches a coin
    ///     rule by text and one coin rule for both programs.
    /// </summary>
    [Fact]
    public void CoinRule_PerBuild()
    {
        var gold = Fold31("GOLDCOIN");
        FixtureItem[] items = [Undefined(), Item("GOLDCOIN", "MISC", "MISC")];
        var scan = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(items)));
        var r176 = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(OblivionPspItemFamily.R176, items)));
        var textOnly = Scan((OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
            Item("GOLDCOIN", "MISC", "MISC") with { Name = new FixtureName("GOLDCOIN", gold + 1) })));

        var january = Build(scan, January31);

        Assert.Contains(
            "The inventory lists it in the BOOKS, KEYS, STONES and MISC group only when two settings of the menu allow it; what they are is not read (the tab rule).",
            Lines(Record(january, "Item_GOLDCOIN"), "InGame"));
        Assert.Contains(
            "The inventory lists it in the BOOKS, KEYS, STONES and MISC group only when a flag of the menu is set, which the menu's own data sets; which menus set it is not read (the tab rule).",
            Lines(Record(Build(scan, April27), "Item_GOLDCOIN"), "InGame"));
        Assert.Contains("Which inventory group lists it: not read for this build.",
            Lines(Record(Build(r176, November21), "Item_GOLDCOIN"), "InGame"));
        Assert.Contains("The inventory lists it in the BOOKS, KEYS, STONES and MISC group (the tab rule).",
            Lines(Record(Build(textOnly, January31), "Item_GOLDCOIN"), "InGame"));
    }

    /// <summary>
    ///     T28: in 2007-4-27 item rule 8's quote marks the strike and the bow hit both readers and the block one reader
    ///     (the second reader's page names no block path). Catches the block's rank raised with the strike's.
    /// </summary>
    [Fact]
    public void April27_BlockRankIsOneReader()
    {
        var scan = Scan((OblivionPspBlockResourceScan.RulesType, RulePayload(
            new FixtureNamedText(N("RM_UR_NOVICE_BLOCKING_DMGD"), "Mod(This.genpur0,1)"),
            new FixtureNamedText(N("RM_UR_NOVICE_BLADE_HIT"), "Mod(This.genpur0,1)"))));

        var april = Build(scan, April27);

        var block = Field(Record(april, "Rule_RM_UR_NOVICE_BLOCKING_DMGD"), "Rules");
        Assert.Contains("in the 2007-4-27 program, for the block: read by one reader", block, StringComparison.Ordinal);
        Assert.Contains("in the 2007-4-27 program, for the strike and the bow hit: read by both readers",
            Field(Record(april, "Rule_RM_UR_NOVICE_BLADE_HIT"), "Rules"), StringComparison.Ordinal);
        Assert.Equal("Taken when the action BLOCKING_DMGD runs with a skill of 1 to 4 (item rule 8).",
            Field(Record(april, "Rule_RM_UR_NOVICE_BLOCKING_DMGD"), "ChosenWhen"));
    }

    /// <summary>
    ///     T29: a 2007-4-27 item whose icon hash no record holds: the game reads its picture name from address 0 when the
    ///     item is listed, and nothing more is said (the page marks what follows Inferred, VERIFY.md line 110).
    /// </summary>
    [Fact]
    public void NoIconRecord_ReadsAddressZero()
    {
        var scan = Scan(
            (OblivionPspBlockResourceScan.ItemsType, ItemPayload(Undefined(),
                Item("MGK_X", "SELFMAGIC", "RESTORATION", icon: "ICON_FORTIFYSKILL"))),
            (OblivionPspBlockResourceScan.IconsType, IconPayload(
                new FixtureNamedText(N("UNDEFINED"), null),
                new FixtureNamedText(N("ICON_OTHER"), "Other"))));

        Assert.Equal(
            "ICON_FORTIFYSKILL: no icon record has this name's hash, so when the inventory lists the item the game reads its picture name from address 0; what follows is not read (item rule 11).",
            Field(Record(Build(scan, April27), "Item_MGK_X"), "Icon"));
    }

    // ----- Helpers -----

    private static FixtureItem Item(string name, string itemClass, string category, string? asset = "a",
        string icon = "ICON_X", ushort weight = 115)
    {
        return new FixtureItem(N(name), N(itemClass), N(category), asset, N(icon), N(string.Empty), weight, 6, 15, 0, 1,
            string.Empty, string.Empty, string.Empty);
    }

    private static byte[] ItemPayload(params FixtureItem[] items)
    {
        return Items(OblivionPspItemFamily.R212, items).Payload();
    }

    private static byte[] ItemPayload(OblivionPspItemFamily family, params FixtureItem[] items)
    {
        return Items(family, items).Payload();
    }

    private static byte[] ItemPayloadWithFill(FixtureItem[] items, byte[] headerFill)
    {
        return Items(OblivionPspItemFamily.R212, items, headerFill: headerFill).Payload();
    }

    private static byte[] RulePayload(params FixtureNamedText[] records)
    {
        return NamedText(RulesWord, records).Payload();
    }

    private static byte[] IconPayload(params FixtureNamedText[] records)
    {
        return NamedText(IconsWord, records).Payload();
    }

    private static OblivionPspStringDatabase Strings(params (uint Key, string Text)[] rows)
    {
        return OblivionPspStringDatabase.Parse(OblivionPspStringFixtures.Database(rows), Sdb);
    }

    /// <summary>A scan result of the payloads, all in member 3 (GlobalStream), each its own resource ordinal in order.</summary>
    private static OblivionPspBlockResourceSet Scan(params (string Type, byte[] Payload)[] payloads)
    {
        var lists = new Dictionary<string, List<OblivionPspBlockPayload>>(StringComparer.Ordinal);
        foreach (var name in OblivionPspBlockResourceScan.BlockTypeNames)
        {
            lists[name] = [];
        }

        long kept = 0;
        for (var ordinal = 0; ordinal < payloads.Length; ordinal++)
        {
            var (type, payload) = payloads[ordinal];
            var wrapper = new OblivionPspResourceWrapper(0, 0, 0, string.Empty, Guid.Empty, type, string.Empty,
                string.Empty, 0, 0, payload.Length);
            lists[type].Add(new OblivionPspBlockPayload("GlobalStream", Member, ordinal, wrapper, payload));
            kept += payload.Length;
        }

        var byType = new Dictionary<string, IReadOnlyList<OblivionPspBlockPayload>>(StringComparer.Ordinal);
        foreach (var (name, list) in lists)
        {
            byType[name] = list.AsReadOnly();
        }

        return new OblivionPspBlockResourceSet(OblivionPspBlockResourceScan.BlockTypeNames, byType, [], 1, 0, 0, kept);
    }

    private static IReadOnlyList<GenericEsmRecord> Build(OblivionPspBlockResourceSet scan, string? label,
        OblivionPspStringDatabase? strings = null, IReadOnlyDictionary<uint, string>? stringIds = null,
        IReadOnlyDictionary<string, string>? taken = null, OblivionPspMemberFields? memberFields = null,
        int budget = OblivionPspItemRecords.FieldBudget)
    {
        return OblivionPspItemRecords.Build(scan, strings, stringIds ?? new Dictionary<uint, string>(), label,
            taken ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            memberFields ?? new OblivionPspMemberFields(), budget);
    }

    private static GenericEsmRecord Record(IReadOnlyList<GenericEsmRecord> records, string editorId)
    {
        return Assert.Single(records, record => string.Equals(record.EditorId, editorId, StringComparison.Ordinal));
    }

    private static string Field(GenericEsmRecord record, string field)
    {
        return Assert.IsType<string>(record.Fields[field]);
    }

    private static string[] Lines(GenericEsmRecord record, string field)
    {
        return Field(record, field).Split('\n');
    }

    private static string OpakField(OblivionPspMemberFields memberFields, string field)
    {
        var pair = Assert.Single(memberFields.For(Member),
            pair => string.Equals(pair.Key, field, StringComparison.Ordinal));
        return Assert.IsType<string>(pair.Value);
    }
}
