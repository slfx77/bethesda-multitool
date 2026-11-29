using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspItemTableFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for the Oblivion PSP item reader (<see cref="OblivionPspItemReader" />), written by
///     <see cref="OblivionPspItemTableFixtures" /> from the tables of <c>TestOutput/mobile-20261111/PSP-ITEMS/layout/LAYOUT.md</c>
///     sections 2, 3.2 and 3.5 and the I lines of <c>PSP-ITEMS/checks/checks2-2007-4-27.txt</c> and
///     <c>checks2-2006-11-21.txt</c>: the worked records of both families read value for value, 17 controls that must be
///     REFUSED (12 desynchronizations: a record size or a field place changed, another family's layout, a header or a pair
///     moved; 5 rule refusals: the family markers, an empty table, another type word) and 19 controls that must be READ with
///     the written values (two neighboring fields with different values, the edges of the field widths, the findings).
/// </summary>
public sealed class OblivionPspItemReaderTests
{
    private static readonly byte[] UnwrittenFill = [0xCD, 0xCD];
    private static readonly byte[] ZeroFill = [0x00, 0x00];

    /// <summary>
    ///     R212, four records typed from the I lines (K2-2007-4-27 lines 144, 145, 155 and 442): every stored value read back,
    ///     the block offsets 8 + 212 x i, the measured hashes of UNDEFINED, GOLDCOIN, MISC and ICON_GOLDCOIN (LAYOUT.md lines
    ///     113 to 115, Measured by the main session), no finding. Catches a wrong offset of any field, a lost string named
    ///     three times, a tail read at R176's offset, a C8 finding on record 0.
    /// </summary>
    [Fact]
    public void R212_ReadsEveryStoredValue()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, FourR212()).Payload());

        Assert.Equal(OblivionPspItemFamily.R212, resource.Family);
        Assert.Empty(resource.Findings);
        Assert.Empty(resource.Container.Notes);
        Assert.Equal(UnwrittenFill, resource.HeaderFill.ToArray());
        Assert.Equal(4, resource.Items.Count);

        var undefined = resource.Items[0];
        Assert.Equal((0, 8), (undefined.Index, undefined.BlockOffset));
        Assert.Equal(0x41E88872u, undefined.Name.StoredHash);
        Assert.Equal("UNDEFINED", undefined.Name.Name);
        Assert.Equal("UNDEFINED", undefined.Class.Name);
        Assert.Equal("UNDEFINED", undefined.Category.Name);
        Assert.Equal("UNDEFINED", undefined.Icon.Name);
        Assert.NotNull(undefined.Element);
        Assert.Equal("UNDEFINED", undefined.Element.Name);
        Assert.Null(undefined.Asset);
        Assert.Null(undefined.RuleOnEnter);
        Assert.Null(undefined.RuleOnLeave);
        Assert.Null(undefined.RuleOnUse);
        AssertNumbers(undefined, 0, 0, 0, 0, 0);
        Assert.Equal(0u, undefined.Tail);

        var gold = resource.Items[1];
        Assert.Equal((1, 220), (gold.Index, gold.BlockOffset));
        Assert.Equal(0x7DB7732Fu, gold.Name.StoredHash);
        Assert.Equal("GOLDCOIN", gold.Name.Name);
        Assert.True(gold.Name.NameTerminated);
        Assert.Equal(32, gold.Name.Buffer.Length);
        Assert.Equal(0x002B7AACu, gold.Class.StoredHash);
        Assert.Equal("MISC", gold.Class.Name);
        Assert.Equal("MISC", gold.Category.Name);
        Assert.Equal("psp_item_goldcoin", gold.Asset);
        Assert.Equal(0x0C84AFD7u, gold.Icon.StoredHash);
        Assert.Equal("ICON_GOLDCOIN", gold.Icon.Name);
        Assert.NotNull(gold.Element);
        Assert.Equal(0u, gold.Element.StoredHash);
        Assert.Equal(string.Empty, gold.Element.Name);
        AssertNumbers(gold, 0, 1, 0, 0, 1);
        Assert.Equal(UnwrittenFill, gold.Fill.ToArray());
        Assert.Equal(string.Empty, gold.RuleOnEnter);
        Assert.Equal(string.Empty, gold.RuleOnLeave);
        Assert.Equal(string.Empty, gold.RuleOnUse);
        Assert.Equal(0u, gold.Tail);

        var flesh = resource.Items[2];
        Assert.Equal((2, 432), (flesh.Index, flesh.BlockOffset));
        Assert.Equal("M_FLESH", flesh.Name.Name);
        Assert.Equal("ALCHEMY", flesh.Class.Name);
        Assert.Equal("INGREDIENTS", flesh.Category.Name);
        Assert.Equal("psp_item_mort_flesh", flesh.Asset);
        Assert.Equal("ICON_MORTFLESH", flesh.Icon.Name);
        AssertNumbers(flesh, 15, 25, 0, 0, 1);
        Assert.Equal(string.Empty, flesh.RuleOnEnter);
        Assert.Equal(string.Empty, flesh.RuleOnLeave);
        Assert.Equal("Mod(This.Health,This.Health-5)", flesh.RuleOnUse);
        Assert.Equal(1u, flesh.Tail);

        var demoralize = resource.Items[3];
        Assert.Equal((3, 644), (demoralize.Index, demoralize.BlockOffset));
        Assert.Equal("MGK_DEMORALIZE", demoralize.Name.Name);
        Assert.Equal("TARGETMAGIC", demoralize.Class.Name);
        Assert.Equal("ILLUSION", demoralize.Category.Name);
        Assert.Equal("spell_Demoralize", demoralize.Asset);
        Assert.Equal("ICON_COMMANDILLUSION", demoralize.Icon.Name);
        AssertNumbers(demoralize, 0, 8, 20, 0, 50);
        Assert.Equal("<enter rule>", demoralize.RuleOnEnter);
        Assert.Equal("<enter rule>", demoralize.RuleOnLeave);
        Assert.Equal("Mod(This.Magicka,This.Magicka-8)", demoralize.RuleOnUse);
        Assert.Equal(0u, demoralize.Tail);
    }

    /// <summary>
    ///     R176, UNDEFINED and CHEATBLADE (K2-2006-11-21 line 309): no element, the numbers at +0x94, the rules at +0xA0, the
    ///     record at block offset 184. Catches the R212 tables on this family.
    /// </summary>
    [Fact]
    public void R176_ReadsEveryStoredValue()
    {
        var resource = Read(Items(OblivionPspItemFamily.R176, TwoR176()).Payload());

        Assert.Equal(OblivionPspItemFamily.R176, resource.Family);
        Assert.Empty(resource.Findings);
        Assert.Equal(2, resource.Items.Count);
        Assert.Null(resource.Items[0].Element);
        Assert.Null(resource.Items[0].Asset);
        var blade = resource.Items[1];
        Assert.Equal((1, 184), (blade.Index, blade.BlockOffset));
        Assert.Equal("CHEATBLADE", blade.Name.Name);
        Assert.Equal("ALCHEMY", blade.Class.Name);
        Assert.Equal("POTIONS", blade.Category.Name);
        Assert.Equal("cht_ptn_blade", blade.Asset);
        Assert.Equal("POTION", blade.Icon.Name);
        Assert.Null(blade.Element);
        AssertNumbers(blade, 1, 1, 0, 0, 1);
        Assert.Equal(UnwrittenFill, blade.Fill.ToArray());
        Assert.Equal(string.Empty, blade.RuleOnEnter);
        Assert.Equal(string.Empty, blade.RuleOnLeave);
        Assert.Equal("Mod(This.blade_growth,This.blade_growth+40)", blade.RuleOnUse);
        Assert.Equal(0u, blade.Tail);
    }

    /// <summary>
    ///     Names X, Y, X: the lookup from index 1 gives 2 for X, 1 for Y, 0 for Z; a table whose only X is record 0 gives 0.
    ///     Catches a lookup from index 0 and a last-wins lookup.
    /// </summary>
    [Fact]
    public void FirstIndexWithNameHash_StartsAtOne()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, [Simple("X"), Simple("Y"), Simple("X")]).Payload());

        Assert.Equal(2, resource.FirstIndexWithNameHash(Fold31("X")));
        Assert.Equal(1, resource.FirstIndexWithNameHash(Fold31("Y")));
        Assert.Equal(0, resource.FirstIndexWithNameHash(Fold31("Z")));
        var onlyFirst = Read(Items(OblivionPspItemFamily.R212, [Simple("X"), Simple("Y")]).Payload());
        Assert.Equal(0, onlyFirst.FirstIndexWithNameHash(Fold31("X")));
    }

    /// <summary>The same pairs in reverse order give the same model (the reader uses the pairs, never their order).</summary>
    [Fact]
    public void PairsReversed_GiveTheSameModel()
    {
        var fixture = Items(OblivionPspItemFamily.R212, FourR212());
        var expected = Describe(Read(fixture.Payload()));

        fixture.Pairs.Reverse();

        Assert.Equal(expected, Describe(Read(fixture.Payload())));
    }

    /// <summary>The pool strings written in the reverse order give the same model (strings are read through their pairs).</summary>
    [Fact]
    public void PoolOrderPermuted_GivesTheSameModel()
    {
        var expected = Describe(Read(Items(OblivionPspItemFamily.R212, FourR212()).Payload()));

        var permuted = Describe(Read(Items(OblivionPspItemFamily.R212, FourR212(), reversePool: true).Payload()));

        Assert.Equal(expected, permuted);
    }

    /// <summary>
    ///     The fixture's own fold gives the hashes the main session measured (LAYOUT.md lines 113 to 115 and 364), so that a
    ///     wrong fixture fold cannot pass the C10 tests.
    /// </summary>
    [Fact]
    public void FixtureFold_GivesTheMeasuredHashes()
    {
        Assert.Equal(0x41E88872u, Fold31("UNDEFINED"));
        Assert.Equal(0x7DB7732Fu, Fold31("GOLDCOIN"));
        Assert.Equal(0x002B7AACu, Fold31("MISC"));
        Assert.Equal(0x0C84AFD7u, Fold31("ICON_GOLDCOIN"));
        Assert.Equal(0x567EFA1Fu, Fold31("RM_UR_NULL"));
        Assert.Equal(0u, Fold31(string.Empty));
    }

    /// <summary>
    ///     DESYNCHRONIZATIONS 1 to 4 of 12: every record 4 bytes shorter or longer (R212 at 208 and 216, R176 at 172 and 180;
    ///     the study's C20C size controls, K2-2007-4-27 lines 47 and 48). The unchanged fixture reads first (the near miss).
    ///     Catches a record size taken from the count and B.
    /// </summary>
    [Theory]
    [InlineData(OblivionPspItemFamily.R212, -4)]
    [InlineData(OblivionPspItemFamily.R212, 4)]
    [InlineData(OblivionPspItemFamily.R176, -4)]
    [InlineData(OblivionPspItemFamily.R176, 4)]
    internal void Desynchronized_RecordSizeChanged_IsRefused(OblivionPspItemFamily family, int delta)
    {
        var items = family == OblivionPspItemFamily.R212 ? FourR212() : TwoR176();
        _ = Read(Items(family, items).Payload());

        _ = Refused(Items(family, items, recordSizeDelta: delta).Payload());
    }

    /// <summary>
    ///     DESYNCHRONIZATION 7 of 12: R212 data read through the family overload with R176 is refused, and with R212 it
    ///     reads (the near miss). Walked by hand: record 0's names and its asset (field 0x74, which has a pair) read, then
    ///     its rule1 at 8 + 0xA0 = 0xA8 has no pair in R212 data, whole text. Catches the study's C20C mistake of reading
    ///     212-byte data with the 176-byte tables (K2-2007-4-27 line 49).
    /// </summary>
    [Fact]
    public void Desynchronized_R212DataWithTheR176Layout_IsRefused()
    {
        var payload = Items(OblivionPspItemFamily.R212, FourR212()).Payload();
        Assert.NotNull(OblivionPspItemReader.TryRead(payload, OblivionPspItemFamily.R212, out var ownError));
        Assert.Null(ownError);

        Assert.Null(OblivionPspItemReader.TryRead(payload, OblivionPspItemFamily.R176, out var error));
        Assert.Equal("The pointer field at block offset 0xA8 has no fixup pair.", error);
    }

    /// <summary>
    ///     DESYNCHRONIZATION 8 of 12: the icon name at +0x6C and the asset pointer at +0x90 (C20C K2-2007-4-27 line 50):
    ///     refused by the pointer set. Catches swapped fields.
    /// </summary>
    [Fact]
    public void Desynchronized_IconAndAssetSwapped_IsRefused()
    {
        _ = Refused(Items(OblivionPspItemFamily.R212, FourR212(), swapIconAndAsset: true).Payload());
    }

    /// <summary>
    ///     DESYNCHRONIZATION 9 of 12: the array pointer before the count, as a quest header holds it (C20C K2-2007-4-27 line
    ///     54): there is no pair at block offset 4. Catches a quest-style header read.
    /// </summary>
    [Fact]
    public void Desynchronized_ArrayPointerBeforeTheCount_IsRefused()
    {
        var error = Refused(Items(OblivionPspItemFamily.R212, FourR212(), pointerFirst: true).Payload());

        Assert.Equal("The item table has no array pointer at block offset 4.", error);
    }

    /// <summary>
    ///     DESYNCHRONIZATION 10 of 12: the array at block offset 12 with four zero bytes before it and the header pair naming
    ///     12: refused by the header with the whole target text (the claims would also refuse it).
    /// </summary>
    [Fact]
    public void Desynchronized_ArrayAfterFourMoreBytes_IsRefusedByTheHeader()
    {
        var error = Refused(Items(OblivionPspItemFamily.R212, FourR212(), arrayStart: 12).Payload());

        Assert.Equal("The array pointer at block offset 4 names 0xC; the array follows the 8-byte header at 0x8.", error);
    }

    /// <summary>
    ///     DESYNCHRONIZATION 12 of 12 (by the design's numbering): a count one more than written, refused by the fit check
    ///     before any record list is allocated, whole text. By hand: B = 8 + 4 x 212 + 133 = 989 (the pool: 18 + 1 + 20 + 31
    ///     + 17 + 13 + 33 bytes), and 8 + 5 x 212 = 1068 is larger; the expected text takes B from the fixture. Catches a
    ///     reader trusting the count, and one without the fit check (the claims' bound would refuse it with another text).
    /// </summary>
    [Fact]
    public void Desynchronized_CountOneMore_IsRefused()
    {
        var fixture = Items(OblivionPspItemFamily.R212, FourR212(), storedCount: 5);

        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"5 records of 212 bytes do not fit the {fixture.Block.Length}-byte block after its 8-byte header."),
            Refused(fixture.Payload()));
    }

    /// <summary>
    ///     DESYNCHRONIZATION 15 (by the design's numbering): GOLDCOIN's asset pair names one byte into its string, which no
    ///     other pointer names: its first byte is unclaimed. Catches string reads that are not claimed.
    /// </summary>
    [Fact]
    public void Desynchronized_PairOneByteIntoAString_IsRefused()
    {
        var fixture = Items(OblivionPspItemFamily.R212, FourR212());
        var start = fixture.StringOffsets["psp_item_goldcoin"];

        fixture.SetPairTarget(0xDC + 0x6C, (uint)(start + 1));

        _ = Refused(fixture.Payload());
    }

    /// <summary>
    ///     DESYNCHRONIZATION 16: GOLDCOIN's rule2 pair dropped (block offset 0xDC + 0xC8 = 0x1A4): the whole text. Catches a
    ///     reader that takes a field without a pair as null.
    /// </summary>
    [Fact]
    public void Desynchronized_ARulePairDropped_IsRefused()
    {
        var fixture = Items(OblivionPspItemFamily.R212, FourR212());

        fixture.RemovePair(0x1A4);

        Assert.Equal("The pointer field at block offset 0x1A4 has no fixup pair.", Refused(fixture.Payload()));
    }

    /// <summary>
    ///     DESYNCHRONIZATION 17: an extra pair at +0x24 of record 1 (block offset 0x100, inside the class name): the whole
    ///     text of the closing pointer-set check. Catches a reader that ignores pairs it did not ask for.
    /// </summary>
    [Fact]
    public void Desynchronized_AnExtraPair_IsRefused()
    {
        var fixture = Items(OblivionPspItemFamily.R212, FourR212());

        fixture.AddPair(0xDC + 0x24, (uint)fixture.StringOffsets["psp_item_goldcoin"]);

        Assert.Equal("The fixup pair at field 0x100 names no pointer field of the layout.", Refused(fixture.Payload()));
    }

    /// <summary>
    ///     RULE REFUSALS 5 and 6 of 5 (by the design's numbering): both marker pairs, then neither, the whole family text,
    ///     which only a reader that chooses the family by the pairs gives (one that chooses by size reaches another check).
    /// </summary>
    [Fact]
    public void Rule_BothOrNeitherMarkerPair_NamesNoLayout()
    {
        var both = Items(OblivionPspItemFamily.R212, FourR212());
        both.AddPair(0xA8, (uint)both.StringOffsets[string.Empty]);
        var neither = Items(OblivionPspItemFamily.R212, FourR212());
        neither.RemovePair(0xCC);

        Assert.Equal("The item table names no layout: a pair at 0xCC is present and at 0xA8 present.", Refused(both.Payload()));
        Assert.Equal("The item table names no layout: a pair at 0xCC is absent and at 0xA8 absent.", Refused(neither.Payload()));
    }

    /// <summary>RULE REFUSAL 11: a table of 0 records (its array pointer null) names no layout.</summary>
    [Fact]
    public void Rule_CountZero_IsRefused()
    {
        var error = Refused(Items(OblivionPspItemFamily.R212, Array.Empty<FixtureItem>()).Payload());

        Assert.Equal("The item table holds 0 records, which names no layout.", error);
    }

    /// <summary>RULE REFUSALS 13 and 14: the rule and the icon type words.</summary>
    [Theory]
    [InlineData(RulesWord, "The type word is 0x1104; an item table holds 0x1101.")]
    [InlineData(IconsWord, "The type word is 0x1400; an item table holds 0x1101.")]
    public void Rule_AnotherTypeWord_IsRefused(uint typeWord, string expected)
    {
        Assert.Equal(expected, Refused(Items(OblivionPspItemFamily.R212, FourR212()).Payload(typeWord)));
    }

    /// <summary>READ 1 of 19: n1 to n5 = 1, 2, 3, 4, 5 each in its member. Catches a shifted or reordered split.</summary>
    [Fact]
    public void Read_FiveNumbers_EachInItsMember()
    {
        var gold = GoldCoin() with
        {
            N1 = 1,
            N2 = 2,
            N3 = 3,
            N4 = 4,
            N5 = 5
        };

        AssertNumbers(ReadOne(gold), 1, 2, 3, 4, 5);
    }

    /// <summary>READ 2 of 19: a price of 0xFFFE is 65,534. Catches a signed read.</summary>
    [Fact]
    public void Read_PriceAboveTheSignedRange_IsUnsigned()
    {
        Assert.Equal(65534, ReadOne(GoldCoin() with { N2 = 0xFFFE }).Price);
    }

    /// <summary>READ 3 of 19: a level needed of 0x0100 is 256. Catches a one-byte n5 (no retail value is over 100).</summary>
    [Fact]
    public void Read_LevelNeededOverOneByte_IsSixteenBits()
    {
        Assert.Equal(256, ReadOne(GoldCoin() with { N5 = 0x0100 }).LevelNeeded);
    }

    /// <summary>READ 4 of 19: class AMMO and category WEAPONS are not swapped.</summary>
    [Fact]
    public void Read_ClassAndCategory_AreNotSwapped()
    {
        var item = ReadOne(GoldCoin() with
        {
            Class = N("AMMO"),
            Category = N("WEAPONS")
        });

        Assert.Equal("AMMO", item.Class.Name);
        Assert.Equal("WEAPONS", item.Category.Name);
    }

    /// <summary>READ 5 of 19: icon ICON_X and element FIRE are not swapped.</summary>
    [Fact]
    public void Read_IconAndElement_AreNotSwapped()
    {
        var item = ReadOne(GoldCoin() with
        {
            Icon = N("ICON_X"),
            Element = N("FIRE")
        });

        Assert.Equal("ICON_X", item.Icon.Name);
        Assert.NotNull(item.Element);
        Assert.Equal("FIRE", item.Element.Name);
    }

    /// <summary>READ 6 of 19: rule1 A, rule2 B, rule3 C. Catches a reversed rule order.</summary>
    [Fact]
    public void Read_ThreeRules_InTheirOrder()
    {
        var item = ReadOne(GoldCoin() with
        {
            Rule1 = "A",
            Rule2 = "B",
            Rule3 = "C"
        });

        Assert.Equal("A", item.RuleOnEnter);
        Assert.Equal("B", item.RuleOnLeave);
        Assert.Equal("C", item.RuleOnUse);
    }

    /// <summary>READ 7 of 19: the asset and rule3 name one string: both read, the string claimed once (the read closes).</summary>
    [Fact]
    public void Read_AssetAndRuleNamingOneString_BothRead()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Rule3 = "psp_item_goldcoin" }])
            .Payload());

        var gold = resource.Items[1];
        Assert.Equal("psp_item_goldcoin", gold.Asset);
        Assert.Equal("psp_item_goldcoin", gold.RuleOnUse);
        Assert.True(resource.Container.TryGetFixup(0xDC + 0x6C, out var asset));
        Assert.True(resource.Container.TryGetFixup(0xDC + 0xCC, out var rule));
        Assert.Equal(asset.TargetOffset, rule.TargetOffset);
        Assert.Empty(resource.Findings);
    }

    /// <summary>READ 8 of 19: a tail of 1 at +0xD0 (R212) and at +0xAC (R176), 0 on the record beside it. Catches the other family's tail offset.</summary>
    [Fact]
    public void Read_TailWord_AtEachFamilysOffset()
    {
        var r212 = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Tail = 1 }]).Payload());
        var r176 = Read(Items(OblivionPspItemFamily.R176, [Undefined(), CheatBlade() with { Tail = 1 }]).Payload());

        Assert.Equal(0u, r212.Items[0].Tail);
        Assert.Equal(1u, r212.Items[1].Tail);
        Assert.Equal(0u, r176.Items[0].Tail);
        Assert.Equal(1u, r176.Items[1].Tail);
    }

    /// <summary>READ 9 of 19: a record's two unwritten bytes 00 00 are read as stored with one C9 finding at block 0xDC + 0xC2.</summary>
    [Fact]
    public void Read_RecordFillZero_OneFinding()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Fill = ZeroFill }]).Payload());

        Assert.Equal(ZeroFill, resource.Items[1].Fill.ToArray());
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(("C9", OblivionPspFindingClass.ValueFinding), (finding.Check, finding.Class));
        Assert.Equal("The two unwritten bytes at block 0x19E are 00 00; every measured resource holds CD CD.", finding.Text);
    }

    /// <summary>READ 10 of 19: the type header's two unwritten bytes 00 00: read, one C9 finding at block 0x2.</summary>
    [Fact]
    public void Read_HeaderFillZero_OneFinding()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, FourR212(), headerFill: ZeroFill).Payload());

        Assert.Equal(ZeroFill, resource.HeaderFill.ToArray());
        var finding = Assert.Single(resource.Findings);
        Assert.Equal("The two unwritten bytes at block 0x2 are 00 00; every measured resource holds CD CD.", finding.Text);
    }

    /// <summary>
    ///     READ 11 of 19: GOLDCOIN's stored hash one more than its fold (0x7DB77330 against 0x7DB7732F, LAYOUT.md line 114):
    ///     read, the stored hash kept, one C10 finding. The study's "hash after the name" control is of this kind, mis-valued
    ///     only (C20C K2-2007-4-27 line 53).
    /// </summary>
    [Fact]
    public void Read_StoredHashNotTheFold_KeptWithOneFinding()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Name = new FixtureName("GOLDCOIN", 0x7DB77330) }])
            .Payload());

        Assert.Equal(0x7DB77330u, resource.Items[1].Name.StoredHash);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal("C10", finding.Check);
        Assert.Equal("Record 1: the stored hash 0x7DB77330 of the name \"GOLDCOIN\" is not the fold of its name, 0x7DB7732F; the stored hash is used.",
            finding.Text);
    }

    /// <summary>
    ///     READ 12 of 19: a name buffer "AB", 0x00, "Z", zeros reads "AB" with one C11 finding; 32 'A' and no 0x00 read 32
    ///     characters, <see cref="OblivionPspHashedName.NameTerminated" /> false, one C11 finding.
    /// </summary>
    [Fact]
    public void Read_NameBufferFill_OneFindingEach()
    {
        var withRemains = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Name = new FixtureName("AB", Buffer: AbThenZ()) }])
            .Payload());
        var full = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Name = N(new string('A', 32)) }])
            .Payload());

        Assert.Equal("AB", withRemains.Items[1].Name.Name);
        Assert.True(withRemains.Items[1].Name.NameTerminated);
        var remains = Assert.Single(withRemains.Findings);
        Assert.Equal("C11", remains.Check);
        Assert.StartsWith("Record 1: the name buffer holds bytes after its name (5A 00 00 ", remains.Text, StringComparison.Ordinal);
        Assert.Equal(new string('A', 32), full.Items[1].Name.Name);
        Assert.False(full.Items[1].Name.NameTerminated);
        var unterminated = Assert.Single(full.Findings);
        Assert.Equal("Record 1: the name buffer holds no 0x00; its 32 bytes are read as the name.", unterminated.Text);
    }

    /// <summary>READ 13 of 19: a count of 300 (0x012C) with 300 records reads 300. Catches a one-byte count, which reads 44 and is then refused.</summary>
    [Fact]
    public void Read_ThreeHundredRecords_CountIsSixteenBits()
    {
        var items = new List<FixtureItem> { Undefined() };
        for (var index = 1; index < 300; index++)
        {
            items.Add(Simple("ITEM" + index.ToString("D3", CultureInfo.InvariantCulture)));
        }

        var resource = Read(Items(OblivionPspItemFamily.R212, items).Payload());

        Assert.Equal(300, resource.Items.Count);
        Assert.Equal("ITEM299", resource.Items[299].Name.Name);
        Assert.Equal(8 + 299 * 212, resource.Items[299].BlockOffset);
        Assert.Empty(resource.Findings);
    }

    /// <summary>READ 14 of 19: a null asset pointer on GOLDCOIN (not UNDEFINED): null, one C8 finding. Catches a reader that refuses nulls or maps them to "".</summary>
    [Fact]
    public void Read_NullAssetOutsideUndefined_NullWithOneFinding()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Asset = null }]).Payload());

        Assert.Null(resource.Items[1].Asset);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal("Record 1 (GOLDCOIN) has a null asset pointer; every measured null pointer is in a record named UNDEFINED.",
            finding.Text);
    }

    /// <summary>READ 15 of 19: two items named GOLDCOIN: both read, one C14 value finding. Catches a dictionary that drops one.</summary>
    [Fact]
    public void Read_TwoItemsOfOneName_BothKeptWithOneFinding()
    {
        var resource = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin(), GoldCoin()]).Payload());

        Assert.Equal(3, resource.Items.Count);
        Assert.Equal("GOLDCOIN", resource.Items[2].Name.Name);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(("C14", OblivionPspFindingClass.ValueFinding), (finding.Check, finding.Class));
        Assert.Equal("Records 1 and 2 share the name hash 0x7DB7732F; every measured item and rule table holds each once.",
            finding.Text);
    }

    /// <summary>READ 16 of 19: a pool string holding the byte 0x1F: read as stored, one C16 finding at its block offset.</summary>
    [Fact]
    public void Read_StringWithAControlByte_ReadWithOneFinding()
    {
        var asset = "psp" + (char)0x1F + "x";
        var fixture = Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Asset = asset }]);

        var resource = Read(fixture.Payload());

        Assert.Equal(asset, resource.Items[1].Asset);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"The string at block 0x{fixture.StringOffsets[asset]:X} holds the byte 0x1F; every measured string is printable ASCII."),
            finding.Text);
    }

    /// <summary>
    ///     READ 19 of 19: a class name holding the byte 0x1F ("MI", 0x1F, "SC") on GOLDCOIN: read as stored, one C16
    ///     finding at the name buffer's block offset 0xDC + 0x24 + 4 = 0x104 (the stored hash is the fold of the same bytes,
    ///     so no C10). Catches a reader that checks pool strings only (design 2: C16 per string or name).
    /// </summary>
    [Fact]
    public void Read_NameWithAControlByte_ReadWithOneFinding()
    {
        var name = "MI" + (char)0x1F + "SC";

        var resource = Read(Items(OblivionPspItemFamily.R212, [Undefined(), GoldCoin() with { Class = N(name) }]).Payload());

        Assert.Equal(name, resource.Items[1].Class.Name);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(("C16", OblivionPspFindingClass.ValueFinding), (finding.Check, finding.Class));
        Assert.Equal("The string at block 0x104 holds the byte 0x1F; every measured string is printable ASCII.", finding.Text);
    }

    /// <summary>
    ///     READ 17 of 19: GOLDCOIN's asset field stores the word 0 while its pair names the string: the container notes it,
    ///     and the string is read through the pair. Catches a reader that treats a stored 0 as null.
    /// </summary>
    [Fact]
    public void Read_SetPairWithStoredZero_ReadThroughThePair()
    {
        var fixture = Items(OblivionPspItemFamily.R212, FourR212());
        fixture.SetStoredWord(0xDC + 0x6C, 0);

        var resource = Read(fixture.Payload());

        Assert.Equal("psp_item_goldcoin", resource.Items[1].Asset);
        _ = Assert.Single(resource.Container.Notes);
        Assert.Empty(resource.Findings);
    }

    /// <summary>
    ///     READ 18 of 19: an R176 table of 2 records whose pool is long enough that 2 x 212 bytes would fit the block after
    ///     the header, read through the public overload: R176 and the R176 values. Catches a family chosen by whether the R212
    ///     size fits.
    /// </summary>
    [Fact]
    public void Read_R176WhereR212WouldFit_IsR176()
    {
        const string longRule = "Mod(This.blade_growth,This.blade_growth+40);Mod(This.Health,This.Health+20)";
        var resource = Read(Items(OblivionPspItemFamily.R176, [Undefined(), CheatBlade() with { Rule3 = longRule }]).Payload());

        Assert.True(resource.Container.BlockLength >= 8 + 2 * 212, "the control's premise: 2 x 212 bytes fit");
        Assert.Equal(OblivionPspItemFamily.R176, resource.Family);
        Assert.Equal("CHEATBLADE", resource.Items[1].Name.Name);
        Assert.Equal(longRule, resource.Items[1].RuleOnUse);
        AssertNumbers(resource.Items[1], 1, 1, 0, 0, 1);
    }

    private static OblivionPspItemResource Read(byte[] payload)
    {
        var resource = OblivionPspItemReader.TryRead(payload, out var error);
        Assert.True(resource is not null, error);
        Assert.NotNull(resource);
        Assert.Null(error);
        return resource;
    }

    private static OblivionPspItem ReadOne(FixtureItem item)
    {
        return Read(Items(OblivionPspItemFamily.R212, [Undefined(), item]).Payload()).Items[1];
    }

    private static string Refused(byte[] payload)
    {
        var resource = OblivionPspItemReader.TryRead(payload, out var error);
        Assert.Null(resource);
        Assert.NotNull(error);
        TestContext.Current.TestOutputHelper?.WriteLine(error);
        return error;
    }

    private static void AssertNumbers(OblivionPspItem item, int weight, int price, int damage, int armourRating, int levelNeeded)
    {
        Assert.Equal((weight, price, damage, armourRating, levelNeeded),
            ((int)item.Weight, (int)item.Price, (int)item.Damage, (int)item.ArmourRating, (int)item.LevelNeeded));
    }

    private static byte[] AbThenZ()
    {
        var buffer = new byte[32];
        buffer[0] = (byte)'A';
        buffer[1] = (byte)'B';
        buffer[3] = (byte)'Z';
        return buffer;
    }

    /// <summary>Every value of every record as one text (names, hashes, strings, numbers, fill, tail, offsets), for the order controls.</summary>
    private static string Describe(OblivionPspItemResource resource)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{resource.Family} {resource.Items.Count} {resource.Findings.Count}\n");
        foreach (var item in resource.Items)
        {
            var element = item.Element is null ? "none" : Name(item.Element);
            var fill = OblivionPspBlockResource.HexBytes(item.Fill.Span);
            text.Append(CultureInfo.InvariantCulture,
                $"{item.Index} {item.BlockOffset} {Name(item.Name)} {Name(item.Class)} {Name(item.Category)} [{item.Asset ?? "null"}] {Name(item.Icon)} {element} {item.Weight} {item.Price} {item.Damage} {item.ArmourRating} {item.LevelNeeded} {fill} [{item.RuleOnEnter ?? "null"}] [{item.RuleOnLeave ?? "null"}] [{item.RuleOnUse ?? "null"}] {item.Tail}\n");
        }

        return text.ToString();
    }

    private static string Name(OblivionPspHashedName name)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{name.Name}#{name.StoredHash:X8}");
    }
}
