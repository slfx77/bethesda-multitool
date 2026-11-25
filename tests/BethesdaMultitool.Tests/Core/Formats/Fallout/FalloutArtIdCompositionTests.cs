using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     How a critter art id is composed before its name is built, against the Fallout CD's <c>FALLOUTW.EXE</c>:
///     <c>art_id</c> (<c>FUN_00419258</c>) gives a rotation field (the direction plus one) to the b series only
///     and falls back to <c>.fr0</c> and then the whole <c>.frm</c>; <c>FUN_004190c4</c> takes the alias line for eight
///     animations. Synthetic art ids and list entries only.
/// </summary>
public sealed class FalloutArtIdCompositionTests
{
    /// <summary>The rotation field is the direction plus one; 0 is no direction.</summary>
    [Fact]
    public void WithDirection_StoresTheDirectionPlusOne()
    {
        Assert.Equal(0x11140000u, FalloutArtId.WithDirection(0x01140000, 0));
        Assert.Equal(0x61140000u, FalloutArtId.WithDirection(0x31140000, 5));
        Assert.Equal(0, FalloutArtId.Direction(0x11140000));
        Assert.Equal(5, FalloutArtId.Direction(0x61140000));
        Assert.Null(FalloutArtId.Direction(0x01140000));
        Assert.Throws<ArgumentOutOfRangeException>(static () => FalloutArtId.WithDirection(0x01140000, 6));
    }

    /// <summary>
    ///     A b-series animation facing direction 3 asks <c>.fr3</c>, then <c>.fr0</c>, then <c>.frm</c>; facing 0,
    ///     <c>.fr0</c> then <c>.frm</c>. Every other animation (standing 0, 0x21 inside the range, 0x24 past it, the r
    ///     series) and every other type asks the whole file alone. ⚠ Near miss: asking a standing critter's
    ///     <c>aa.fr3</c>, a file no retail <c>CRITTER.DAT</c> holds and the game never names.
    /// </summary>
    [Fact]
    public void ArtIdsFacing_SplitsTheBSeriesOnly()
    {
        Assert.Equal([0x41140000u, 0x11140000u, 0x01140000u], FalloutArtId.ArtIdsFacing(0x01140000, 3));
        Assert.Equal([0x11140000u, 0x01140000u], FalloutArtId.ArtIdsFacing(0x01140000, 0));
        Assert.Equal([0x31230000u, 0x11230000u, 0x01230000u], FalloutArtId.ArtIdsFacing(0x51230000, 2));
        Assert.Equal([0x01000000u], FalloutArtId.ArtIdsFacing(0x01000000, 3));
        Assert.Equal([0x01210000u], FalloutArtId.ArtIdsFacing(0x01210000, 3));
        Assert.Equal([0x01240000u], FalloutArtId.ArtIdsFacing(0x01240000, 3));
        Assert.Equal([0x01350000u], FalloutArtId.ArtIdsFacing(0x01350000, 3));
        Assert.Equal([0x03000000u], FalloutArtId.ArtIdsFacing(0x03000000, 3));
    }

    /// <summary>
    ///     The alias line is the number after the entry's first comma, read as <c>atoi</c> reads it; an entry without a
    ///     comma names none.
    /// </summary>
    [Theory]
    [InlineData("hapowr,21,1", 21)]
    [InlineData("hmjmps,11", 11)]
    [InlineData("rat, 7", 7)]
    [InlineData("rat,-3", -3)]
    [InlineData("rat,x", 0)]
    [InlineData("rat", null)]
    public void AliasLine_IsTheNumberAfterTheFirstComma(string entry, int? expected)
    {
        Assert.Equal(expected, FalloutArtId.AliasLine(entry));
    }

    /// <summary>
    ///     Animation 0x37 (the r series) takes its file from the alias line (line 1 <c>rat,2</c> names line 2 <c>big</c>,
    ///     so the name is <c>bigrh.frm</c>); a standing critter, an entry without a comma, a line past the list and
    ///     another type keep their own line. ⚠ Near miss: building the 0x37 name from its own line, which on the
    ///     Fallout CD names an absent file for 22 of the 23 placed critters with an alias animation.
    /// </summary>
    [Fact]
    public void WithAlias_TakesTheAliasLineForTheAliasAnimationsOnly()
    {
        string[] names = ["reserv", "rat,2", "big,11", "plain"];

        var aliased = FalloutArtId.WithAlias(0x01370001, names);

        Assert.Equal(0x01370002u, aliased);
        Assert.Equal(["bigrh.frm"], FalloutArtId.FileNamesFor(aliased, names[FalloutArtId.Index(aliased)]).ToArray());
        Assert.Equal(0x01000001u, FalloutArtId.WithAlias(0x01000001, names));
        Assert.Equal(0x01370003u, FalloutArtId.WithAlias(0x01370003, names));
        Assert.Equal(0x01370009u, FalloutArtId.WithAlias(0x01370009, names));
        Assert.Equal(0x02370001u, FalloutArtId.WithAlias(0x02370001, names));
    }
}
