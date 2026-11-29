using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspItemTableFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for the Oblivion PSP rule and icon readers (<see cref="OblivionPspRuleReader" />,
///     <see cref="OblivionPspIconReader" />), written by <see cref="OblivionPspItemTableFixtures.NamedText" /> from
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/layout/LAYOUT.md</c> sections 2, 4 and 5 and the U and N lines of
///     <c>PSP-ITEMS/checks/checks2-2007-4-27.txt</c>: the worked records, 9 controls that must be REFUSED (6
///     desynchronizations: 36- and 44-byte records, the string pointer before the name, in each type; 3 rule refusals:
///     each reader on the other's type word, a header pair at 0) and 8 that must be READ (a name held twice in each type,
///     two icon names under one hash, a null and an empty text, an empty table, and 257 records of each type).
/// </summary>
public sealed class OblivionPspNamedTextReaderTests
{
    private const uint ScrollHash = 0x5C0CD9D7;
    private const uint NullRuleHash = 0x567EFA1F;
    private const string FireballCost = "Mod(Player.Magicka,Player.Magicka+2);Mod(Player.Fatigue,Player.Fatigue+10)";

    private static readonly byte[] UnwrittenFill = [0xCD, 0xCD];
    private static readonly int[] ScrollRecords = [3, 5];
    private static readonly int[] NullRuleRecords = [0, 2];

    /// <summary>
    ///     RM_UR_NULL with the empty text and RM_UR_FIREBALLPLAYERCOST with its text (U lines K2-2007-4-27 583 and 584;
    ///     RM_UR_NULL's hash 0x567EFA1F, LAYOUT.md line 364): every value, block offsets 8 and 48, no finding.
    /// </summary>
    [Fact]
    public void Rules_ReadEveryStoredValue()
    {
        var resource = ReadRules(NamedText(RulesWord, TwoRules()).Payload());

        Assert.Empty(resource.Findings);
        Assert.Empty(resource.Container.Notes);
        Assert.Equal(UnwrittenFill, resource.HeaderFill.ToArray());
        Assert.Equal(2, resource.Rules.Count);
        var nullRule = resource.Rules[0];
        Assert.Equal((0, 8), (nullRule.Index, nullRule.BlockOffset));
        Assert.Equal(NullRuleHash, nullRule.Name.StoredHash);
        Assert.Equal("RM_UR_NULL", nullRule.Name.Name);
        Assert.Equal(string.Empty, nullRule.Text);
        var cost = resource.Rules[1];
        Assert.Equal((1, 48), (cost.Index, cost.BlockOffset));
        Assert.Equal("RM_UR_FIREBALLPLAYERCOST", cost.Name.Name);
        Assert.Equal(FireballCost, cost.Text);
    }

    /// <summary>
    ///     UNDEFINED with a null picture, iname with "image", ICON_GOLDCOIN with "MiniIconCoin" (N lines K2-2007-4-27 444 to
    ///     446; the hashes of UNDEFINED and ICON_GOLDCOIN, LAYOUT.md lines 113 to 115): every value, no finding (the null
    ///     pointer is UNDEFINED's).
    /// </summary>
    [Fact]
    public void Icons_ReadEveryStoredValue()
    {
        var resource = ReadIcons(NamedText(IconsWord, ThreeIcons()).Payload());

        Assert.Empty(resource.Findings);
        Assert.Equal(3, resource.Icons.Count);
        Assert.Equal((0, 8), (resource.Icons[0].Index, resource.Icons[0].BlockOffset));
        Assert.Equal(0x41E88872u, resource.Icons[0].Name.StoredHash);
        Assert.Equal("UNDEFINED", resource.Icons[0].Name.Name);
        Assert.Null(resource.Icons[0].Picture);
        Assert.Equal("iname", resource.Icons[1].Name.Name);
        Assert.Equal("image", resource.Icons[1].Picture);
        Assert.Equal((2, 88), (resource.Icons[2].Index, resource.Icons[2].BlockOffset));
        Assert.Equal(0x0C84AFD7u, resource.Icons[2].Name.StoredHash);
        Assert.Equal("ICON_GOLDCOIN", resource.Icons[2].Name.Name);
        Assert.Equal("MiniIconCoin", resource.Icons[2].Picture);
    }

    /// <summary>
    ///     DESYNCHRONIZATIONS 1 to 4 of 6: 36- and 44-byte records in each type (the study's C20C size controls,
    ///     K2-2007-4-27 lines 55, 56, 62 and 63). The unchanged fixture reads first (the near miss).
    /// </summary>
    [Theory]
    [InlineData(RulesWord, -4)]
    [InlineData(RulesWord, 4)]
    [InlineData(IconsWord, -4)]
    [InlineData(IconsWord, 4)]
    public void Desynchronized_RecordSizeChanged_IsRefused(uint typeWord, int delta)
    {
        var records = typeWord == RulesWord ? ThreeRules() : ThreeIcons();
        Assert.Null(RefusalOf(typeWord, NamedText(typeWord, records).Payload()));

        Assert.NotNull(RefusalOf(typeWord, NamedText(typeWord, records, recordSizeDelta: delta).Payload()));
    }

    /// <summary>
    ///     DESYNCHRONIZATIONS 5 and 6 of 6: the string pointer before the hashed name in each type (C20C K2-2007-4-27 lines
    ///     58 and 65): the pair at +0x24 is missing. Catches swapped fields.
    /// </summary>
    [Theory]
    [InlineData(RulesWord)]
    [InlineData(IconsWord)]
    public void Desynchronized_TextPointerFirst_IsRefused(uint typeWord)
    {
        var records = typeWord == RulesWord ? ThreeRules() : ThreeIcons();

        Assert.NotNull(RefusalOf(typeWord, NamedText(typeWord, records, textPointerFirst: true).Payload()));
    }

    /// <summary>
    ///     RULE REFUSALS 1 and 2 of 3: the rule reader on an icon payload and the icon reader on a rule payload, the only
    ///     difference between the two layouts (LAYOUT.md section 5; C20C K2-2007-4-27 lines 57 and 64).
    /// </summary>
    [Fact]
    public void Rule_EachReaderOnTheOthersTypeWord_IsRefused()
    {
        Assert.Null(OblivionPspRuleReader.TryRead(NamedText(IconsWord, ThreeIcons()).Payload(), out var ruleError));
        Assert.Equal("The type word is 0x1400; a rule table holds 0x1104.", ruleError);
        Assert.Null(OblivionPspIconReader.TryRead(NamedText(RulesWord, ThreeRules()).Payload(), out var iconError));
        Assert.Equal("The type word is 0x1104; an icon table holds 0x1400.", iconError);
    }

    /// <summary>RULE REFUSAL 3 of 3: a pair at block offset 0, where the header holds the count.</summary>
    [Fact]
    public void Rule_HeaderPairAtZero_IsRefused()
    {
        var fixture = NamedText(RulesWord, ThreeRules());
        fixture.AddPair(0, HeaderBytes);

        Assert.Equal("The rule table has a pointer at block offset 0; its header holds the count there.",
            RefusalOf(RulesWord, fixture.Payload()));
    }

    /// <summary>
    ///     READ 1 of 8: ICON_SCROLL at records 3 and 5 (its hash 0x5C0CD9D7, C14I K2-2007-4-27 line 30): both kept, the lookup
    ///     from index 1 gives 3, both indexes listed, one C14 content note of the stored facts. Catches last-wins and a merge.
    /// </summary>
    [Fact]
    public void Read_IconNameTwice_BothKeptWithOneContentNote()
    {
        FixtureNamedText[] icons =
        [
            .. ThreeIcons(),
            new(N("ICON_SCROLL"), "IconScroll1"),
            new(N("ICON_ARROW"), "inv_weapon_arrow"),
            new(N("ICON_SCROLL"), "IconScroll1")
        ];

        var resource = ReadIcons(NamedText(IconsWord, icons).Payload());

        Assert.Equal(6, resource.Icons.Count);
        Assert.Equal("ICON_SCROLL", resource.Icons[5].Name.Name);
        Assert.Equal(3, resource.FirstIndexWithNameHash(ScrollHash));
        Assert.Equal(ScrollRecords, resource.IndexesWithNameHash(ScrollHash));
        var note = Assert.Single(resource.Findings);
        Assert.Equal(("C14", OblivionPspFindingClass.ContentNote), (note.Check, note.Class));
        Assert.Equal("Records 3 and 5 both hold \"ICON_SCROLL\" (0x5C0CD9D7).", note.Text);
    }

    /// <summary>
    ///     READ 8 of 8: ICON_SCROLL at record 3 and ICON_OTHER at record 4 storing ICON_SCROLL's hash 0x5C0CD9D7: both kept,
    ///     one C10 (ICON_OTHER's stored hash is not its fold) and one C14 VALUE finding naming both names, no content note.
    ///     Catches a note that says both records hold the later record's name (the retail repeats hold equal names: C14I
    ///     K2-2007-4-27 lines 29 to 34, each name line beside its hash line for the same records).
    /// </summary>
    [Fact]
    public void Read_TwoIconNamesOfOneHash_ValueFindingNamingBoth()
    {
        FixtureNamedText[] icons =
        [
            .. ThreeIcons(),
            new(N("ICON_SCROLL"), "IconScroll1"),
            new(new FixtureName("ICON_OTHER", ScrollHash), "IconScroll1")
        ];

        var resource = ReadIcons(NamedText(IconsWord, icons).Payload());

        Assert.Equal(5, resource.Icons.Count);
        Assert.DoesNotContain(resource.Findings, static finding => finding.Class == OblivionPspFindingClass.ContentNote);
        var repeat = Assert.Single(resource.Findings, static finding => finding.Check == "C14");
        Assert.Equal(OblivionPspFindingClass.ValueFinding, repeat.Class);
        Assert.Equal("Records 3 (\"ICON_SCROLL\") and 4 (\"ICON_OTHER\") share the name hash 0x5C0CD9D7; every measured icon name held twice is the same name.",
            repeat.Text);
        _ = Assert.Single(resource.Findings, static finding => finding.Check == "C10");
    }

    /// <summary>READ 2 of 8: RM_UR_NULL at records 0 and 2: both kept, both indexes listed, one C14 value finding.</summary>
    [Fact]
    public void Read_RuleNameTwice_BothKeptWithOneFinding()
    {
        FixtureNamedText[] rules = [.. TwoRules(), new(N("RM_UR_NULL"), string.Empty)];

        var resource = ReadRules(NamedText(RulesWord, rules).Payload());

        Assert.Equal(3, resource.Rules.Count);
        Assert.Equal(NullRuleRecords, resource.IndexesWithNameHash(NullRuleHash));
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(("C14", OblivionPspFindingClass.ValueFinding), (finding.Check, finding.Class));
        Assert.Equal("Records 0 and 2 share the name hash 0x567EFA1F; every measured item and rule table holds each once.",
            finding.Text);
    }

    /// <summary>READ 3 of 8: a null rule text outside a record named UNDEFINED: null, one C8 finding.</summary>
    [Fact]
    public void Read_NullRuleText_NullWithOneFinding()
    {
        FixtureNamedText[] rules = [new(N("RM_UR_NULL"), string.Empty), new(N("RM_UR_FIREBALLPLAYERCOST"), null)];

        var resource = ReadRules(NamedText(RulesWord, rules).Payload());

        Assert.Null(resource.Rules[1].Text);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal("Record 1 (RM_UR_FIREBALLPLAYERCOST) has a null text pointer; every measured null pointer is in a record named UNDEFINED.",
            finding.Text);
    }

    /// <summary>READ 4 of 8: an empty rule text is the empty string, not null (14 such texts in each 2007 build, V lines).</summary>
    [Fact]
    public void Read_EmptyRuleText_IsEmptyNotNull()
    {
        var rule = ReadRules(NamedText(RulesWord, TwoRules()).Payload()).Rules[0];

        Assert.NotNull(rule.Text);
        Assert.Equal(string.Empty, rule.Text);
    }

    /// <summary>READ 5 of 8: a rule table of 0 records (its array pointer null) is read: no record, no finding.</summary>
    [Fact]
    public void Read_EmptyRuleTable_IsRead()
    {
        var resource = ReadRules(NamedText(RulesWord, Array.Empty<FixtureNamedText>()).Payload());

        Assert.Empty(resource.Rules);
        Assert.Empty(resource.Findings);
    }

    /// <summary>
    ///     READ 6 and 7 of 8: 257 records (count word 0x0101) of each type read 257. Catches a one-byte count, which reads 1
    ///     and is then refused by the claims; every retail count is under 256, so the study's one-byte count controls were
    ///     blind there (C20C K2-2007-4-27 lines 59 and 66).
    /// </summary>
    [Theory]
    [InlineData(RulesWord)]
    [InlineData(IconsWord)]
    public void Read_257Records_CountIsSixteenBits(uint typeWord)
    {
        var payload = NamedText(typeWord, Numbered(257)).Payload();

        if (typeWord == RulesWord)
        {
            var rules = ReadRules(payload);
            Assert.Equal(257, rules.Rules.Count);
            Assert.Equal("R256", rules.Rules[256].Name.Name);
        }
        else
        {
            var icons = ReadIcons(payload);
            Assert.Equal(257, icons.Icons.Count);
            Assert.Equal("R256", icons.Icons[256].Name.Name);
        }
    }

    private static FixtureNamedText[] TwoRules()
    {
        return [new(N("RM_UR_NULL"), string.Empty), new(N("RM_UR_FIREBALLPLAYERCOST"), FireballCost)];
    }

    private static FixtureNamedText[] ThreeRules()
    {
        return [.. TwoRules(), new(N("RM_UR_STLTHPLAYERCOST"), "Mod(Player.Athletics,Player.Athletics+0.01)")];
    }

    private static FixtureNamedText[] ThreeIcons()
    {
        return
        [
            new(N("UNDEFINED"), null),
            new(N("iname"), "image"),
            new(N("ICON_GOLDCOIN"), "MiniIconCoin")
        ];
    }

    private static OblivionPspRuleResource ReadRules(byte[] payload)
    {
        var resource = OblivionPspRuleReader.TryRead(payload, out var error);
        Assert.True(resource is not null, error);
        Assert.NotNull(resource);
        Assert.Null(error);
        return resource;
    }

    private static OblivionPspIconResource ReadIcons(byte[] payload)
    {
        var resource = OblivionPspIconReader.TryRead(payload, out var error);
        Assert.True(resource is not null, error);
        Assert.NotNull(resource);
        Assert.Null(error);
        return resource;
    }

    /// <summary>The reader of the type word on the payload: null when it reads, else its refusal (written to the test output).</summary>
    private static string? RefusalOf(uint typeWord, byte[] payload)
    {
        string? error;
        bool read;
        if (typeWord == RulesWord)
        {
            read = OblivionPspRuleReader.TryRead(payload, out error) is not null;
        }
        else
        {
            read = OblivionPspIconReader.TryRead(payload, out error) is not null;
        }

        if (read)
        {
            Assert.Null(error);
            return null;
        }

        Assert.NotNull(error);
        TestContext.Current.TestOutputHelper?.WriteLine(error);
        return error;
    }
}
