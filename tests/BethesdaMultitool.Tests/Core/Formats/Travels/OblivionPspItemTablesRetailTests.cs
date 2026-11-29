using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the item, rule and icon readers on the five Oblivion PSP prototype builds
///     that hold those tables, against outputs that share no code with the readers: the container test's first run
///     (<c>TestOutput/mobile-20261111/BUILDS/test-041-retail-stxt-block.log</c>, LOG), the measure script's per-build
///     files (<c>TestOutput/mobile-20261111/PSP-ITEMS/measure/out/sr-&lt;build&gt;.txt</c>, SR, <c>psp_items_sr.py</c>) and
///     the layout study's round-2 checks (<c>TestOutput/mobile-20261111/PSP-ITEMS/checks/checks2-&lt;build&gt;.txt</c>, K2,
///     <c>psp_items_checks.py</c>). Every pin names its file and line. Counts are of model objects of the one resource of
///     each type. Each test first writes what it read to the test output: per resource its family or refusal, its counts,
///     every finding and every container note, so that the first run can be read whatever it shows.
/// </summary>
/// <remarks>
///     June 2006 (2006-6-9) holds none of the three types (pinned by <c>OblivionPspBlockResourceScanRetailTests</c>; LOG line
///     25); it has no row here. Cost: each build's scan reads every entry-shaped member of its pack once (39 to 216 MB); one
///     read per build is kept.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspItemTablesRetailTests
{
    private const string ItemsType = "rwID_ITEMS";
    private const string RulesType = "rwID_RULES";
    private const string IconsType = "rwID_ICONS";
    private const uint IconScrollHash = 0x5C0CD9D7;

    private static readonly Dictionary<string, BuildTables> ReadBuilds = new(StringComparer.Ordinal);
    private static readonly Lock ReadLock = new();
    private static readonly byte[] UnwrittenPair = [0xCD, 0xCD];
    private static readonly int[] IconScrollRecords = [3, 71];

    /// <summary>C14I K2-2007-1-11, K2-2007-1-31 and K2-2007-2-1 lines 26 and 27: ICON_SCROLL (0x5C0CD9D7) in records 3 and 71.</summary>
    private static readonly string[] OneIconNameTwice = ["Records 3 and 71 both hold \"ICON_SCROLL\" (0x5C0CD9D7)."];

    /// <summary>C14I K2-2007-4-27 lines 29 to 34: ICON_SCROLL 3 and 71 (0x5C0CD9D7), ICON_POTION 7 and 83 (0x55E785A1), ICON_LOCKPICK 12 and 91 (0x15551CB8).</summary>
    private static readonly string[] ThreeIconNamesTwice =
    [
        "Records 3 and 71 both hold \"ICON_SCROLL\" (0x5C0CD9D7).",
        "Records 7 and 83 both hold \"ICON_POTION\" (0x55E785A1).",
        "Records 12 and 91 both hold \"ICON_LOCKPICK\" (0x15551CB8)."
    ];

    /// <summary>
    ///     Per resource: the only one of its type in the build, at GlobalStream's ordinal; its payload (= L, the wrapper's
    ///     length word), B, N and type word; no container note. LOG lines 5 to 20 (the container's own first run) and the W
    ///     lines of SR (the second witness: SR-2007-4-27 lines 30 to 32, SR-2007-1-11, SR-2007-1-31 and SR-2007-2-1 lines 30
    ///     to 32, SR-2006-11-21 lines 29 and 30; WT SR-2007-4-27 line 83 and SR-2006-11-21 line 54, notEqual 0). Catches a
    ///     payload taken with its slack (the study's 81,840 for 81,837), an ordinal counting the registry, B or N from the
    ///     wrong word.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="type">The wrapper's type name.</param>
    /// <param name="ordinal">The resource ordinal in GlobalStream.</param>
    /// <param name="payload">The payload length, L.</param>
    /// <param name="block">B.</param>
    /// <param name="fixups">N.</param>
    /// <param name="typeWord">The type word.</param>
    [Theory]
    [InlineData("2006-11-21", ItemsType, 3, 68383, 58803, 1193, 0x1101u)]
    [InlineData("2006-11-21", RulesType, 2, 13869, 12393, 180, 0x1104u)]
    [InlineData("2007-1-11", ItemsType, 2, 75005, 66097, 1109, 0x1101u)]
    [InlineData("2007-1-11", RulesType, 3, 13934, 12458, 180, 0x1104u)]
    [InlineData("2007-1-11", IconsType, 4, 6061, 5265, 95, 0x1400u)]
    [InlineData("2007-1-31", ItemsType, 2, 75005, 66097, 1109, 0x1101u)]
    [InlineData("2007-1-31", RulesType, 3, 13934, 12458, 180, 0x1104u)]
    [InlineData("2007-1-31", IconsType, 4, 6061, 5265, 95, 0x1400u)]
    [InlineData("2007-2-1", ItemsType, 2, 75005, 66097, 1109, 0x1101u)]
    [InlineData("2007-2-1", RulesType, 3, 13934, 12458, 180, 0x1104u)]
    [InlineData("2007-2-1", IconsType, 4, 6061, 5265, 95, 0x1400u)]
    [InlineData("2007-4-27", ItemsType, 4, 81837, 72193, 1201, 0x1101u)]
    [InlineData("2007-4-27", RulesType, 8, 13928, 12452, 180, 0x1104u)]
    [InlineData("2007-4-27", IconsType, 7, 9152, 7996, 140, 0x1400u)]
    public void Containers_HaveTheMeasuredLengthsAndTypeWords(string build, string type, int ordinal, int payload,
        int block, int fixups, uint typeWord)
    {
        var tables = ReadBuild(build);

        var found = Assert.Single(tables.Set.Of(type));
        Assert.Equal(("GlobalStream", ordinal), (found.MemberName, found.ResourceOrdinal));
        Assert.Equal(payload, found.Payload.Length);
        Assert.Equal(payload, found.Wrapper.PayloadLength);
        var container = OblivionPspBlockResource.TryRead(found.Payload.Span, out var error);
        Assert.Null(error);
        Assert.NotNull(container);
        Assert.Equal((payload, block, fixups, typeWord),
            (container.DeclaredLength, container.BlockLength, container.Fixups.Count, container.TypeWord));
        Assert.Empty(container.Notes);
    }

    /// <summary>2006-11-21 has no icon resource (K2-2006-11-21 line 1, <c>rwID_ICONS=0</c>; no W line of that type in SR-2006-11-21).</summary>
    [Fact]
    public void Icons_2006_11_21_AreAbsent()
    {
        Assert.Empty(ReadBuild("2006-11-21").Set.Of(IconsType));
    }

    /// <summary>
    ///     The item table: its family and record count (R lines: K2-2006-11-21 line 5, K2-2007-1-11, K2-2007-1-31 and
    ///     K2-2007-2-1 line 4, K2-2007-4-27 line 4; the M lines of SR, line 18 or 17), its null pointers (T lines: K2-2006-11-21
    ///     line 974, K2-2007-1-x and K2-2007-2-1 line 1035, K2-2007-4-27 line 1145), the records whose tail word is 1 and the
    ///     rest 0 (V lines: K2-2006-11-21 line 63, K2-2007-1-x and K2-2007-2-1 line 69, K2-2007-4-27 line 76), the header's
    ///     unwritten bytes CD CD, and no finding (C8 to C11, C14 and C16 pass: K2-2007-4-27 lines 18 to 21, 28 and 37;
    ///     K2-2007-1-x and K2-2007-2-1 lines 18 to 21, 25 and 30; K2-2006-11-21 lines 17 to 20, 24 and 27). Catches a one-byte count
    ///     (300 reads 44), a hash read after the name (C10 findings), the other family's tail offset. A family by the date
    ///     cannot fail here (one family a build): the synthetic family controls can.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="family">The family's name.</param>
    /// <param name="records">The records.</param>
    /// <param name="nullPointers">The null pointers among the four pointer fields of every record.</param>
    /// <param name="tailOnes">The records whose tail word is 1.</param>
    [Theory]
    [InlineData("2006-11-21", "R176", 298, 4, 8)]
    [InlineData("2007-1-11", "R212", 277, 4, 3)]
    [InlineData("2007-1-31", "R212", 277, 4, 3)]
    [InlineData("2007-2-1", "R212", 277, 4, 3)]
    [InlineData("2007-4-27", "R212", 300, 4, 4)]
    public void Items_ReadWithTheMeasuredFamilyCountsAndNoFinding(string build, string family, int records,
        int nullPointers, int tailOnes)
    {
        var resource = Items(build);

        Assert.Equal(family, resource.Family.ToString());
        Assert.Equal(records, resource.Items.Count);
        Assert.Equal(nullPointers, NullPointers(resource));
        Assert.Equal(tailOnes, resource.Items.Count(static item => item.Tail == 1));
        Assert.Equal(records - tailOnes, resource.Items.Count(static item => item.Tail == 0));
        Assert.Equal(UnwrittenPair, resource.HeaderFill.ToArray());
        Assert.Empty(resource.Findings);
        Assert.Empty(resource.Container.Notes);
    }

    /// <summary>
    ///     The item censuses, as the V lines list them (name x count; "(empty)" is the empty name): class and category
    ///     (K2-2006-11-21 lines 59 and 60; K2-2007-1-11, K2-2007-1-31 and K2-2007-2-1 lines 64 and 65; K2-2007-4-27 lines 71
    ///     and 72), element (K2-2007-1-x and K2-2007-2-1 line 67, K2-2007-4-27 line 74; 2006-11-21 has no element field, so
    ///     every element is null there), and the fifth number (K2-2006-11-21 line 62; K2-2007-1-x and K2-2007-2-1 line 68;
    ///     K2-2007-4-27 line 75). Catches the class read at the category's offset, the element read in R176, and a one-byte
    ///     n5 only through the synthetic control (no retail value is over 255).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="classes">The class census.</param>
    /// <param name="categories">The category census.</param>
    /// <param name="elements">The element census, or empty when the family has no element.</param>
    /// <param name="levels">The census of the fifth number.</param>
    [Theory]
    [InlineData("2006-11-21",
        "MISC x 121; ALCHEMY x 29; SELFMAGIC x 27; AMMO x 23; ONE_HANDED_BLADE x 21; ARMOUR x 15; TARGETMAGIC x 14; SHIELD x 12; ONE_HANDED_BLUNT x 11; BOW_HANDED_WEAPON x 8; TWO_HANDED_BLUNT x 8; TWO_HANDED_BLADE x 5; B_DAGGER x 1; B_NOTE x 1; NO_WEAPON x 1; UNDEFINED x 1",
        "WEAPONS x 62; POTIONS x 59; MISC x 28; APPAREL x 27; INGREDIENTS x 27; BOOKS x 22; DESTRUCTION x 16; ALTERATION x 11; ILLUSION x 9; STONES x 9; KEYS x 8; CONJURATION x 7; RESTORATION x 7; MYSTICISM x 5; UNDEFINED x 1",
        "",
        "1 x 258; 100 x 11; 50 x 10; 75 x 10; 25 x 8; 0 x 1")]
    [InlineData("2007-1-11",
        "MISC x 122; SELFMAGIC x 26; ALCHEMY x 24; AMMO x 21; ONE_HANDED_BLADE x 16; TARGETMAGIC x 13; ARMOUR x 12; ONE_HANDED_BLUNT x 11; SHIELD x 11; TWO_HANDED_BLUNT x 7; BOW_HANDED_WEAPON x 6; TWO_HANDED_BLADE x 4; B_DAGGER x 1; B_NOTE x 1; NO_WEAPON x 1; UNDEFINED x 1",
        "POTIONS x 54; WEAPONS x 53; MISC x 28; INGREDIENTS x 27; APPAREL x 23; BOOKS x 22; DESTRUCTION x 12; ALTERATION x 11; ILLUSION x 11; STONES x 9; KEYS x 8; CONJURATION x 7; RESTORATION x 6; MYSTICISM x 5; UNDEFINED x 1",
        "(empty) x 276; UNDEFINED x 1",
        "1 x 235; 50 x 12; 10 x 11; 75 x 10; 25 x 8; 0 x 1")]
    [InlineData("2007-1-31",
        "MISC x 122; SELFMAGIC x 26; ALCHEMY x 24; AMMO x 21; ONE_HANDED_BLADE x 16; TARGETMAGIC x 13; ARMOUR x 12; ONE_HANDED_BLUNT x 11; SHIELD x 11; TWO_HANDED_BLUNT x 7; BOW_HANDED_WEAPON x 6; TWO_HANDED_BLADE x 4; B_DAGGER x 1; B_NOTE x 1; NO_WEAPON x 1; UNDEFINED x 1",
        "POTIONS x 54; WEAPONS x 53; MISC x 28; INGREDIENTS x 27; APPAREL x 23; BOOKS x 22; DESTRUCTION x 12; ALTERATION x 11; ILLUSION x 11; STONES x 9; KEYS x 8; CONJURATION x 7; RESTORATION x 6; MYSTICISM x 5; UNDEFINED x 1",
        "(empty) x 276; UNDEFINED x 1",
        "1 x 235; 50 x 12; 10 x 11; 75 x 10; 25 x 8; 0 x 1")]
    [InlineData("2007-2-1",
        "MISC x 122; SELFMAGIC x 26; ALCHEMY x 24; AMMO x 21; ONE_HANDED_BLADE x 16; TARGETMAGIC x 13; ARMOUR x 12; ONE_HANDED_BLUNT x 11; SHIELD x 11; TWO_HANDED_BLUNT x 7; BOW_HANDED_WEAPON x 6; TWO_HANDED_BLADE x 4; B_DAGGER x 1; B_NOTE x 1; NO_WEAPON x 1; UNDEFINED x 1",
        "POTIONS x 54; WEAPONS x 53; MISC x 28; INGREDIENTS x 27; APPAREL x 23; BOOKS x 22; DESTRUCTION x 12; ALTERATION x 11; ILLUSION x 11; STONES x 9; KEYS x 8; CONJURATION x 7; RESTORATION x 6; MYSTICISM x 5; UNDEFINED x 1",
        "(empty) x 276; UNDEFINED x 1",
        "1 x 235; 50 x 12; 10 x 11; 75 x 10; 25 x 8; 0 x 1")]
    [InlineData("2007-4-27",
        "MISC x 128; SELFMAGIC x 28; ALCHEMY x 25; AMMO x 23; ONE_HANDED_BLADE x 22; ONE_HANDED_BLUNT x 15; TARGETMAGIC x 15; ARMOUR x 13; SHIELD x 11; TWO_HANDED_BLUNT x 7; BOW_HANDED_WEAPON x 6; TWO_HANDED_BLADE x 5; NO_WEAPON x 1; UNDEFINED x 1",
        "WEAPONS x 64; POTIONS x 54; MISC x 32; INGREDIENTS x 28; APPAREL x 24; BOOKS x 22; ILLUSION x 13; DESTRUCTION x 12; ALTERATION x 11; STONES x 9; KEYS x 8; MYSTICISM x 8; CONJURATION x 7; RESTORATION x 7; UNDEFINED x 1",
        "(empty) x 295; FIRE x 2; FROST x 2; UNDEFINED x 1",
        "1 x 253; 75 x 14; 50 x 13; 10 x 11; 25 x 8; 0 x 1")]
    public void Items_Censuses_AreTheMeasuredOnes(string build, string classes, string categories, string elements,
        string levels)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(levels);

        var items = Items(build).Items;

        Assert.Equal(Canonical(classes), CensusOf(items.Select(static item => item.Class.Name)));
        Assert.Equal(Canonical(categories), CensusOf(items.Select(static item => item.Category.Name)));
        Assert.Equal(Canonical(levels),
            CensusOf(items.Select(static item => item.LevelNeeded.ToString(CultureInfo.InvariantCulture))));
        if (elements.Length == 0)
        {
            Assert.All(items, static item => Assert.Null(item.Element));
        }
        else
        {
            Assert.Equal(Canonical(elements), CensusOf(items.Select(static item => item.Element?.Name ?? "(no element)")));
        }
    }

    /// <summary>
    ///     2007-4-27 records as the I lines list them (K2-2007-4-27): 0 UNDEFINED with four null pointers (line 144); 1
    ///     GOLDCOIN with the hash 0x7DB7732F (line 145; LAYOUT.md line 114); 11 M_FLESH tail 1 (line 155); 38 MGK_FLARE element
    ///     FIRE and three rule texts (line 182); 182 WPN_IRONDAGGER 115, 6, 15, 0, 1 (line 326; its place: LP SR-2007-4-27
    ///     line 731); 241 ARM_LIGHTFUR 115, 35, 0, 14, 1 (line 385; LP line 732); 298 MGK_DEMORALIZE 0, 8, 20, 0, 50 with two
    ///     "&lt;enter rule&gt;" (line 442). Catches n1 and n3 swapped (115 and 15), n2 and n4 swapped (35 and 14), the rule
    ///     order (MGK_FLARE), and the five numbers read as u32, u32, u16 (WPN_IRONDAGGER's n1 would be 393,331).
    /// </summary>
    [Fact]
    public void Items_2007_4_27_SingleRecords_ReadAsListed()
    {
        var items = Items("2007-4-27").Items;

        var undefined = items[0];
        Assert.Equal("UNDEFINED", undefined.Name.Name);
        Assert.Null(undefined.Asset);
        Assert.Null(undefined.RuleOnEnter);
        Assert.Null(undefined.RuleOnLeave);
        Assert.Null(undefined.RuleOnUse);
        Assert.Equal(0x7DB7732Fu, items[1].Name.StoredHash);
        Assert.Equal("GOLDCOIN", items[1].Name.Name);
        Assert.Equal("M_FLESH", items[11].Name.Name);
        Assert.Equal(1u, items[11].Tail);
        var flare = items[38];
        Assert.Equal("MGK_FLARE", flare.Name.Name);
        Assert.Equal("FIRE", flare.Element?.Name);
        Assert.Equal("Mod(This.fire_damage, This.fire_damage+20)", flare.RuleOnEnter);
        Assert.Equal("Mod(This.fire_damage, This.fire_damage-20)", flare.RuleOnLeave);
        Assert.Equal("Mod(This.Magicka,This.Magicka-16)", flare.RuleOnUse);
        AssertItem(items[182], "WPN_IRONDAGGER", "ONE_HANDED_BLADE", "WEAPONS", "ICON_IRONLONGSWORD", "wpn_irondagger",
            115, 6, 15, 0, 1);
        AssertItem(items[241], "ARM_LIGHTFUR", "ARMOUR", "APPAREL", "ICON_SHIELD", "arm_lightfur", 115, 35, 0, 14, 1);
        var demoralize = items[298];
        AssertItem(demoralize, "MGK_DEMORALIZE", "TARGETMAGIC", "ILLUSION", "ICON_COMMANDILLUSION", "spell_Demoralize",
            0, 8, 20, 0, 50);
        Assert.Equal("<enter rule>", demoralize.RuleOnEnter);
        Assert.Equal("<enter rule>", demoralize.RuleOnLeave);
        Assert.Equal("Mod(This.Magicka,This.Magicka-8)", demoralize.RuleOnUse);
        Assert.Equal(0u, demoralize.Tail);
        Assert.Equal(string.Empty, demoralize.Element?.Name);
    }

    /// <summary>
    ///     2007-1-11, 2007-1-31 and 2007-2-1 records as the I lines list them: 2 WPN_DAEDRICCLAYMORE 80, 400, 36, 0, 1 with
    ///     the icon IRONLONGSWORD (K2 line 142 of each); 15 B_NOTE whose class is B_NOTE (K2 line 155 of each).
    /// </summary>
    /// <param name="build">The build's date.</param>
    [Theory]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    public void Items_2007_1_And_2007_2_SingleRecords_ReadAsListed(string build)
    {
        var items = Items(build).Items;

        AssertItem(items[2], "WPN_DAEDRICCLAYMORE", "TWO_HANDED_BLADE", "WEAPONS", "IRONLONGSWORD", "wpn_daedricclaymore",
            80, 400, 36, 0, 1);
        AssertItem(items[15], "B_NOTE", "B_NOTE", "MISC", "GOLDCOIN", "psp_item_Blood_note", 15, 25, 0, 0, 1);
    }

    /// <summary>
    ///     2006-11-21 records as the I lines list them: 1 CHEATBLADE 1, 1, 0, 0, 1 with its rule3 (K2-2006-11-21 line 309); 49
    ///     B_NOTE whose class is B_NOTE, with three "&lt;enter rule&gt;" (line 357); no element (R176).
    /// </summary>
    [Fact]
    public void Items_2006_11_21_SingleRecords_ReadAsListed()
    {
        var items = Items("2006-11-21").Items;

        var blade = items[1];
        AssertItem(blade, "CHEATBLADE", "ALCHEMY", "POTIONS", "POTION", "cht_ptn_blade", 1, 1, 0, 0, 1);
        Assert.Equal(string.Empty, blade.RuleOnEnter);
        Assert.Equal(string.Empty, blade.RuleOnLeave);
        Assert.Equal("Mod(This.blade_growth,This.blade_growth+40)", blade.RuleOnUse);
        Assert.Null(blade.Element);
        var note = items[49];
        AssertItem(note, "B_NOTE", "B_NOTE", "MISC", "GOLDCOIN", "psp_item_Blood_note", 1, 25, 0, 0, 1);
        Assert.Equal("<enter rule>", note.RuleOnEnter);
        Assert.Equal("<enter rule>", note.RuleOnLeave);
        Assert.Equal("<enter rule>", note.RuleOnUse);
    }

    /// <summary>
    ///     The rule table: 179 records (R lines), no null text (T lines: nullPointers=0), the empty texts (V lines: K2-2006-11-21
    ///     line 54, 4; K2-2007-1-x and K2-2007-2-1 line 78, 14; K2-2007-4-27 line 87, 14), 165 ranked names (L lines:
    ///     K2-2006-11-21 line 971, K2-2007-1-x and K2-2007-2-1 line 1033, K2-2007-4-27 line 1143), records 0, 1 and 178 as the U
    ///     lines list them (K2-2006-11-21 lines 129, 130, 307; K2-2007-1-x and K2-2007-2-1 lines 417, 418, 595; K2-2007-4-27
    ///     lines 583, 584, 761), RM_UR_NOVICE_BLADE_HIT at 72 (LP lines: SR-2006-11-21 line 565, SR-2007-1-x and SR-2007-2-1
    ///     line 668, SR-2007-4-27 line 734), no finding. Catches a one-byte count only through the synthetic 257-record
    ///     controls (every retail count is under 256).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="emptyTexts">The rules whose text is empty.</param>
    [Theory]
    [InlineData("2006-11-21", 4)]
    [InlineData("2007-1-11", 14)]
    [InlineData("2007-1-31", 14)]
    [InlineData("2007-2-1", 14)]
    [InlineData("2007-4-27", 14)]
    public void Rules_ReadAsMeasured(string build, int emptyTexts)
    {
        var resource = Rules(build);
        var rules = resource.Rules;

        Assert.Equal(179, rules.Count);
        Assert.All(rules, static rule => Assert.NotNull(rule.Text));
        Assert.Equal(emptyTexts, rules.Count(static rule => rule.Text is ""));
        Assert.Equal(165, rules.Count(static rule => OblivionPspRuleName.TryParse(rule.Name.Name, out _)));
        Assert.Equal("RM_UR_NULL", rules[0].Name.Name);
        Assert.Equal(string.Empty, rules[0].Text);
        Assert.Equal("RM_UR_FIREBALLPLAYERCOST", rules[1].Name.Name);
        Assert.Equal("Mod(Player.Magicka,Player.Magicka+2);Mod(Player.Fatigue,Player.Fatigue+10)", rules[1].Text);
        Assert.Equal("RM_UR_LAVA_DAMAGE", rules[178].Name.Name);
        Assert.Equal("ModTimePeriodic(This.Health,This.Health-10,999999,1)", rules[178].Text);
        Assert.Equal("RM_UR_NOVICE_BLADE_HIT", rules[72].Name.Name);
        Assert.True(OblivionPspRuleName.TryParse(rules[72].Name.Name, out var ranked));
        Assert.Equal((OblivionPspRuleRank.Novice, "BLADE_HIT"), (ranked.Rank, ranked.Action));
        Assert.Empty(resource.Findings);
        Assert.Empty(resource.Container.Notes);
    }

    /// <summary>
    ///     The icon table: its records (R lines: K2-2007-1-x and K2-2007-2-1 line 6, 94; K2-2007-4-27 line 5, 139), one null
    ///     picture (T lines: K2-2007-1-x and K2-2007-2-1 line 1037, K2-2007-4-27 line 1146), records 0 to 2 as the N lines list
    ///     them (K2-2007-1-x and K2-2007-2-1 lines 596 to 598: UNDEFINED, iname "image", GOLDCOIN "MiniIconCoin"; K2-2007-4-27
    ///     lines 444 to 446 with ICON_GOLDCOIN), ICON_SCROLL's stored hash (C14I lines) found first at 3 from index 1 and held
    ///     by records 3 and 71 (C14I K2-2007-4-27 lines 29 and 30, K2-2007-1-x and K2-2007-2-1 lines 26 and 27; LP SR-2007-1-31
    ///     lines 670 and 671), no value finding. Catches a last-wins lookup (71) and a merge or drop of the second record.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="records">The records.</param>
    /// <param name="coinIcon">The name of record 2.</param>
    [Theory]
    [InlineData("2007-1-11", 94, "GOLDCOIN")]
    [InlineData("2007-1-31", 94, "GOLDCOIN")]
    [InlineData("2007-2-1", 94, "GOLDCOIN")]
    [InlineData("2007-4-27", 139, "ICON_GOLDCOIN")]
    public void Icons_ReadAsMeasured(string build, int records, string coinIcon)
    {
        var resource = Icons(build);
        var icons = resource.Icons;

        Assert.Equal(records, icons.Count);
        Assert.Equal(1, icons.Count(static icon => icon.Picture is null));
        Assert.Equal("UNDEFINED", icons[0].Name.Name);
        Assert.Null(icons[0].Picture);
        Assert.Equal("iname", icons[1].Name.Name);
        Assert.Equal("image", icons[1].Picture);
        Assert.Equal(coinIcon, icons[2].Name.Name);
        Assert.Equal("MiniIconCoin", icons[2].Picture);
        Assert.Equal(3, resource.FirstIndexWithNameHash(IconScrollHash));
        Assert.Equal(IconScrollRecords, resource.IndexesWithNameHash(IconScrollHash));
        Assert.DoesNotContain(resource.Findings, static finding => finding.Class == OblivionPspFindingClass.ValueFinding);
        Assert.Empty(resource.Container.Notes);
    }

    /// <summary>The icon names held twice, as C14 content notes, from the C14I lines (each line's records and hash).</summary>
    /// <param name="build">The build's date.</param>
    [Theory]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void Icons_NamesHeldTwice_AreTheMeasuredContentNotes(string build)
    {
        var notes = Icons(build).Findings
            .Where(static finding => finding.Class == OblivionPspFindingClass.ContentNote)
            .Select(static finding => finding.Text)
            .ToList();

        Assert.Equal(build == "2007-4-27" ? ThreeIconNamesTwice : OneIconNameTwice, notes);
    }

    private static void AssertItem(OblivionPspItem item, string name, string itemClass, string category, string icon,
        string asset, int weight, int price, int damage, int armourRating, int levelNeeded)
    {
        Assert.Equal(name, item.Name.Name);
        Assert.Equal(itemClass, item.Class.Name);
        Assert.Equal(category, item.Category.Name);
        Assert.Equal(icon, item.Icon.Name);
        Assert.Equal(asset, item.Asset);
        Assert.Equal((weight, price, damage, armourRating, levelNeeded),
            ((int)item.Weight, (int)item.Price, (int)item.Damage, (int)item.ArmourRating, (int)item.LevelNeeded));
    }

    private static int NullPointers(OblivionPspItemResource resource)
    {
        return resource.Items.Sum(static item =>
            (item.Asset is null ? 1 : 0) + (item.RuleOnEnter is null ? 1 : 0) + (item.RuleOnLeave is null ? 1 : 0)
            + (item.RuleOnUse is null ? 1 : 0));
    }

    /// <summary>A V line's census (<c>NAME x n; ...</c>, "(empty)" the empty name) in one canonical order.</summary>
    private static string Canonical(string line)
    {
        var parts = new List<(string Key, int Count)>();
        foreach (var part in line.Split("; ", StringSplitOptions.None))
        {
            var at = part.LastIndexOf(" x ", StringComparison.Ordinal);
            var key = part[..at];
            parts.Add((key == "(empty)" ? string.Empty : key, int.Parse(part[(at + 3)..], CultureInfo.InvariantCulture)));
        }

        return Join(parts);
    }

    /// <summary>A census of the model's values in the same canonical order.</summary>
    private static string CensusOf(IEnumerable<string> values)
    {
        return Join(values.GroupBy(static value => value, StringComparer.Ordinal)
            .Select(static group => (Key: group.Key, Count: group.Count()))
            .ToList());
    }

    private static string Join(List<(string Key, int Count)> parts)
    {
        return string.Join("; ", parts.OrderBy(static part => part.Key, StringComparer.Ordinal)
            .Select(static part => string.Create(CultureInfo.InvariantCulture, $"[{part.Key}] x {part.Count}")));
    }

    private static OblivionPspItemResource Items(string build)
    {
        return Resource(ReadBuild(build).Items);
    }

    private static OblivionPspRuleResource Rules(string build)
    {
        return Resource(ReadBuild(build).Rules);
    }

    private static OblivionPspIconResource Icons(string build)
    {
        return Resource(ReadBuild(build).Icons);
    }

    private static T Resource<T>(Place<T>[] places)
        where T : class
    {
        var place = Assert.Single(places);
        var resource = place.Resource;
        Assert.True(resource is not null, place.Name + ": " + place.Error);
        Assert.NotNull(resource);
        return resource;
    }

    /// <summary>The build's three tables, each read, written to the test output; a skip names a build that is not staged.</summary>
    private static BuildTables ReadBuild(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        BuildTables tables;
        lock (ReadLock)
        {
            if (!ReadBuilds.TryGetValue(build, out var known))
            {
                using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
                Assert.NotNull(pack);
                var set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
                known = new BuildTables(set,
                    set.Of(OblivionPspBlockResourceScan.ItemsType).Select(ReadItems).ToArray(),
                    set.Of(OblivionPspBlockResourceScan.RulesType).Select(ReadRules).ToArray(),
                    set.Of(OblivionPspBlockResourceScan.IconsType).Select(ReadIcons).ToArray());
                ReadBuilds[build] = known;
            }

            tables = known;
        }

        WriteBuild(build, tables);
        return tables;
    }

    private static Place<OblivionPspItemResource> ReadItems(OblivionPspBlockPayload payload)
    {
        var resource = OblivionPspItemReader.TryRead(payload.Payload, out var error);
        return new Place<OblivionPspItemResource>(payload, resource, error);
    }

    private static Place<OblivionPspRuleResource> ReadRules(OblivionPspBlockPayload payload)
    {
        var resource = OblivionPspRuleReader.TryRead(payload.Payload, out var error);
        return new Place<OblivionPspRuleResource>(payload, resource, error);
    }

    private static Place<OblivionPspIconResource> ReadIcons(OblivionPspBlockPayload payload)
    {
        var resource = OblivionPspIconReader.TryRead(payload.Payload, out var error);
        return new Place<OblivionPspIconResource>(payload, resource, error);
    }

    private static void WriteBuild(string build, BuildTables tables)
    {
        var output = TestContext.Current.TestOutputHelper;
        if (output is null)
        {
            return;
        }

        var lines = new List<string>();
        foreach (var place in tables.Items)
        {
            if (place.Resource is not { } items)
            {
                lines.Add(build + " " + place.Name + " items: refused: " + place.Error);
                continue;
            }

            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{build} {place.Name} items: family {items.Family}, records {items.Items.Count}, null pointers {NullPointers(items)}, tail 1 on {items.Items.Count(static item => item.Tail == 1)}, header fill {OblivionPspBlockResource.HexBytes(items.HeaderFill.Span)}, findings {items.Findings.Count}, container notes {items.Container.Notes.Count}"));
            AddFindings(lines, build, place.Name, items.Findings, items.Container.Notes);
        }

        foreach (var place in tables.Rules)
        {
            if (place.Resource is not { } rules)
            {
                lines.Add(build + " " + place.Name + " rules: refused: " + place.Error);
                continue;
            }

            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{build} {place.Name} rules: records {rules.Rules.Count}, null texts {rules.Rules.Count(static rule => rule.Text is null)}, empty texts {rules.Rules.Count(static rule => rule.Text is "")}, ranked names {rules.Rules.Count(static rule => OblivionPspRuleName.TryParse(rule.Name.Name, out _))}, findings {rules.Findings.Count}, container notes {rules.Container.Notes.Count}"));
            AddFindings(lines, build, place.Name, rules.Findings, rules.Container.Notes);
        }

        foreach (var place in tables.Icons)
        {
            if (place.Resource is not { } icons)
            {
                lines.Add(build + " " + place.Name + " icons: refused: " + place.Error);
                continue;
            }

            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{build} {place.Name} icons: records {icons.Icons.Count}, null pictures {icons.Icons.Count(static icon => icon.Picture is null)}, findings {icons.Findings.Count}, container notes {icons.Container.Notes.Count}"));
            AddFindings(lines, build, place.Name, icons.Findings, icons.Container.Notes);
        }

        foreach (var line in lines)
        {
            output.WriteLine(line);
        }
    }

    private static void AddFindings(List<string> lines, string build, string place,
        IReadOnlyList<OblivionPspFinding> findings, IReadOnlyList<string> notes)
    {
        foreach (var finding in findings)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{build} {place} {finding.Class} {finding.Check} at 0x{finding.BlockOffset:X}: {finding.Text}"));
        }

        foreach (var note in notes)
        {
            lines.Add(build + " " + place + " container: " + note);
        }
    }

    /// <summary>One build's scan and its three tables as read.</summary>
    /// <param name="Set">The scan.</param>
    /// <param name="Items">The item resources and what the reader made of each.</param>
    /// <param name="Rules">The rule resources.</param>
    /// <param name="Icons">The icon resources.</param>
    private sealed record BuildTables(
        OblivionPspBlockResourceSet Set,
        Place<OblivionPspItemResource>[] Items,
        Place<OblivionPspRuleResource>[] Rules,
        Place<OblivionPspIconResource>[] Icons);

    /// <summary>One resource of a build and what its reader made of it.</summary>
    /// <param name="Payload">The scan's payload.</param>
    /// <param name="Resource">The read resource, or null.</param>
    /// <param name="Error">The refusal, or null.</param>
    private sealed record Place<T>(OblivionPspBlockPayload Payload, T? Resource, string? Error)
        where T : class
    {
        public string Name => Payload.MemberName + " R" + Payload.ResourceOrdinal.ToString(CultureInfo.InvariantCulture);
    }
}
