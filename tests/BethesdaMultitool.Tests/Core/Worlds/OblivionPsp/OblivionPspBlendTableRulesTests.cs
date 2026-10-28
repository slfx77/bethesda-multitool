using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The deferred blend table 0x2E38B0 as the game's flush draws it, per build family (psp-zone-export; binding verifier
///     verify/VERDICT.txt claims re-blend-1 to -6, -9 and -16): the standard compile and the June 2006 one.
/// </summary>
public sealed class OblivionPspBlendTableRulesTests
{
    /// <summary>
    ///     Standard: 0 inherited, 1 alpha, 2 and 3 additive, 4 opaque, 5 additive, 6 the fade; an index outside 0..6 reads
    ///     entry 0. Near miss: the "the GU call changes the blend" reading, which draws entry 3 like entry 1, fails on 3;
    ///     an unclamped index 7 would call 0xFFFFFFFF.
    /// </summary>
    [Fact]
    public void Standard_TablesMapAsTheFlushDraws()
    {
        var rules = OblivionPspBlendTableRules.Standard;

        Assert.Equal(OblivionPspTableBlend.Inherited, rules.Blend(0));
        Assert.Equal(OblivionPspTableBlend.Alpha, rules.Blend(1));
        Assert.Equal(OblivionPspTableBlend.Additive, rules.Blend(2));
        Assert.Equal(OblivionPspTableBlend.Additive, rules.Blend(3));
        Assert.NotEqual(rules.Blend(1), rules.Blend(3));
        Assert.Equal(OblivionPspTableBlend.Opaque, rules.Blend(4));
        Assert.Equal(OblivionPspTableBlend.Additive, rules.Blend(5));
        Assert.Equal(OblivionPspTableBlend.Fade, rules.Blend(6));
        Assert.Equal(OblivionPspTableBlend.Inherited, rules.Blend(7));
        Assert.Equal(OblivionPspTableBlend.Inherited, rules.Blend(-1));
        Assert.Equal("standard", rules.Family);
    }

    /// <summary>
    ///     June 2006: entry 0 sets SRCALPHA / INVSRCALPHA itself, entry 2 adds, entry 3 subtracts, and no deferred atomic
    ///     inherits the flush blend. Near miss: the standard rule on a 2006-6-9 pack draws entry 3 additive and entry 0
    ///     inherited.
    /// </summary>
    [Fact]
    public void June2006_EntryZeroIsExplicitAndEntryThreeSubtracts()
    {
        var june = OblivionPspBlendTableRules.June2006;
        var tableZero = Draw(1, 0, materialAlpha: true);
        var tableThree = Draw(1, 3);

        Assert.Equal(OblivionPspTableBlend.Alpha, june.Blend(0));
        Assert.Equal(OblivionPspTableBlend.Additive, june.Blend(2));
        Assert.Equal(OblivionPspTableBlend.Subtractive, june.Blend(3));
        Assert.Equal(OblivionPspTableBlend.Opaque, june.Blend(4));
        Assert.False(june.InheritsFlushBlend(tableZero));
        Assert.True(june.IsSubtractive(tableThree));
        Assert.False(june.IsAdditive(tableThree));
        Assert.True(OblivionPspBlendTableRules.Standard.InheritsFlushBlend(tableZero));
        Assert.True(OblivionPspBlendTableRules.Standard.IsAdditive(tableThree));
        Assert.False(OblivionPspBlendTableRules.Standard.IsSubtractive(tableThree));
    }

    /// <summary>
    ///     The family follows the pack's persistent-stream row: 2006-6-9 the June 2006 column; every other row and a pack
    ///     the table does not recognize the standard one. Near miss: taking a missing row for June 2006 fails the null case.
    /// </summary>
    [Fact]
    public void For_PicksTheFamilyFromThePackRow()
    {
        var rows = OblivionPspPersistentStreamTable.Retail.Lists.ToDictionary(static row => row.Build);

        Assert.Same(OblivionPspBlendTableRules.June2006, OblivionPspBlendTableRules.For(rows["2006-6-9"]));
        Assert.Same(OblivionPspBlendTableRules.Standard, OblivionPspBlendTableRules.For(rows["2006-11-21"]));
        Assert.Same(OblivionPspBlendTableRules.Standard, OblivionPspBlendTableRules.For(rows["2007-1-31"]));
        Assert.Same(OblivionPspBlendTableRules.Standard, OblivionPspBlendTableRules.For(rows["2007-4-27"]));
        Assert.Same(OblivionPspBlendTableRules.Standard, OblivionPspBlendTableRules.For(null));
        Assert.Equal(6, rows.Count);
    }

    /// <summary>
    ///     Only atomics that draw through the table take its blend: in place, the default callback and an emitter take
    ///     none, and an in-place-table atomic through entry 0 keeps the world's classes (review R-7), while one through
    ///     entry 2 is additive. Near miss: "every atomic with a table entry" would make the 0x10000 atomic inherited.
    /// </summary>
    [Fact]
    public void Of_TakesTheTableOnlyWhereTheGameDoes()
    {
        var rules = OblivionPspBlendTableRules.Standard;

        Assert.Null(rules.Of(Draw(1, 0)));
        Assert.Null(rules.Of(OblivionPspAtomicDrawClass.Of(null, null, null, false)));
        Assert.Null(rules.Of(OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(1, 2), 0, 0, false)));
        Assert.Null(rules.Of(Draw(1, 0x10000)));
        Assert.Equal(OblivionPspTableBlend.Additive, rules.Of(Draw(1, 0x10002)));
        Assert.Equal(OblivionPspTableBlend.Inherited, rules.Of(Draw(0, 9)));
        Assert.False(rules.InheritsFlushBlend(Draw(1, 0x10000)));
    }

    private static OblivionPspAtomicDrawClass Draw(int a, int b, bool materialAlpha = false)
    {
        return OblivionPspAtomicDrawClass.Of(new OblivionPspAtomicDrawWords(a, b), -1, 0, materialAlpha);
    }
}
