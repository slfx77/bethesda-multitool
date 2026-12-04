using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

public class ArenaHaggleTextTests
{
    [Theory]
    [InlineData(ArenaHaggleKind.Equip, 1, "EQUIP.DAT", 75)]
    [InlineData(ArenaHaggleKind.MagesGuild, 2, "MUGUILD.DAT", 75)]
    [InlineData(ArenaHaggleKind.Tavern, 3, "TAVERN.DAT", 75)]
    [InlineData(ArenaHaggleKind.Selling, 4, "SELLING.DAT", 75)]
    [InlineData(ArenaHaggleKind.Artifact1, 5, "ARTFACT1.DAT", 240)]
    [InlineData(ArenaHaggleKind.Artifact2, 6, "ARTFACT2.DAT", 240)]
    internal void Parse_KeepsTheSelectedFileAndEveryStoredRow(ArenaHaggleKind kind, int selector, string name,
        int count)
    {
        var table = ArenaHaggleText.Parse(kind, NumberedRows(count));

        Assert.Equal(selector, (int)table.Kind);
        Assert.Equal(name, ArenaHaggleText.FileNameFor(kind));
        Assert.Equal(count == 240, table.IsInformant);
        Assert.Equal(Enumerable.Range(0, count).Select(i => i.ToString(CultureInfo.InvariantCulture)), table.Lines);
    }

    [Fact]
    public void ShopLine_UsesSituationThenBandThenVariant()
    {
        var table = ArenaHaggleText.Parse(ArenaHaggleKind.Equip, NumberedRows(75));

        Assert.Equal("0", table.ShopLine(0, 0, 0));
        Assert.Equal("26", table.ShopLine(1, 3, 2)); // A band-major table would give 50.
        Assert.Equal("49", table.ShopLine(3, 1, 1));
        Assert.Equal("74", table.ShopLine(4, 4, 2));
    }

    [Fact]
    public void InformantLine_UsesArtifactThenSituationThenVariantAndSkipsTheDealRoll()
    {
        var table = ArenaHaggleText.Parse(ArenaHaggleKind.Artifact2, NumberedRows(240));

        Assert.Equal("0", table.InformantLine(0, 0, 0));
        Assert.Equal("56", table.InformantLine(3, 3, 2));
        Assert.Equal("223", table.InformantLine(14, 4, 1));
        Assert.Equal("239", table.InformantLine(15, 4, 2));

        Assert.Equal("108", table.InformantLine(7, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.InformantLine(7, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.InformantLine(7, 1, 2));
        Assert.Equal("109", table.StoredInformantLine(7, 1, 1));
        Assert.Equal("110", table.StoredInformantLine(7, 1, 2));
    }

    [Theory]
    [InlineData(0, 255)]
    [InlineData(1, 0)]
    [InlineData(20, 0)]
    [InlineData(21, 1)]
    [InlineData(40, 1)]
    [InlineData(41, 2)]
    [InlineData(60, 2)]
    [InlineData(61, 3)]
    [InlineData(80, 3)]
    [InlineData(81, 4)]
    [InlineData(100, 4)]
    [InlineData(101, 5)]
    [InlineData(255, 12)]
    public void BandOf_UsesTheMerchantsByteIncludingTheUnderflow(int merchant, int expected)
    {
        Assert.Equal(expected, (int)ArenaHaggleText.BandOf((byte)merchant));
    }

    [Fact]
    public void Lookup_RefusesOtherTableFamiliesAndCoordinatesThatWouldAliasAdjacentRows()
    {
        var shop = ArenaHaggleText.Parse(ArenaHaggleKind.MagesGuild, NumberedRows(75));
        var informant = ArenaHaggleText.Parse(ArenaHaggleKind.Artifact1, NumberedRows(240));

        Assert.Throws<InvalidOperationException>(() => shop.InformantLine(0, 0, 0));
        Assert.Throws<InvalidOperationException>(() => informant.ShopLine(0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => shop.ShopLine(0, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => shop.ShopLine(0, 5, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => shop.ShopLine(5, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => shop.ShopLine(0, 0, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => informant.InformantLine(16, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => informant.StoredInformantLine(3, 5, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => informant.StoredInformantLine(3, 0, -1));
    }

    [Theory]
    [InlineData(ArenaHaggleKind.Equip, 74)]
    [InlineData(ArenaHaggleKind.Equip, 76)]
    [InlineData(ArenaHaggleKind.Artifact2, 239)]
    [InlineData(ArenaHaggleKind.Artifact2, 241)]
    internal void Parse_RefusesWrongCounts(ArenaHaggleKind kind, int count)
    {
        Assert.Throws<InvalidDataException>(() => ArenaHaggleText.Parse(kind, NumberedRows(count)));
    }

    [Fact]
    public void Parse_RefusesMissingTerminatorAndTrailingData()
    {
        var rows = NumberedRows(75);

        Assert.Throws<InvalidDataException>(() => ArenaHaggleText.Parse(ArenaHaggleKind.Tavern, rows.AsSpan(..^1)));
        Assert.Throws<InvalidDataException>(() => ArenaHaggleText.Parse(ArenaHaggleKind.Tavern, [.. rows, 1]));
        Assert.Throws<InvalidDataException>(() => ArenaHaggleText.Parse(ArenaHaggleKind.Tavern, [.. rows, 0]));
        Assert.Throws<InvalidDataException>(() => ArenaHaggleText.Parse(ArenaHaggleKind.Tavern, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaHaggleText.Parse((ArenaHaggleKind)0, rows));
    }

    [Fact]
    public void Parse_RequiresEachSkippedRowToFitTheGamesNulScan()
    {
        var first = new string('x', 2999);
        var otherRows = NumberedRows(74);
        var table = ArenaHaggleText.Parse(ArenaHaggleKind.Tavern, [.. Encoding.ASCII.GetBytes(first), 0, .. otherRows]);

        Assert.Equal(first, table.ShopLine(0, 0, 0));
        Assert.Equal("0", table.ShopLine(0, 0, 1));
        Assert.Throws<InvalidDataException>(() =>
            ArenaHaggleText.Parse(ArenaHaggleKind.Tavern, [.. Encoding.ASCII.GetBytes(first), 65, 0, .. otherRows]));
    }

    [Fact]
    public void Parse_PreservesDosGlyphsWhitespaceEmptyRowsAndLiteralPlaceholders()
    {
        byte[] firstRows = [32, 0x82, 0xB3, 13, 10, 9, 32, 0, 0, (byte)'?', 0, (byte)'!', 0];
        var table = ArenaHaggleText.Parse(ArenaHaggleKind.Equip, [.. firstRows, .. NumberedRows(71)]);

        Assert.Equal(" é│\r\n\t ", table.Lines[0]);
        Assert.Equal(string.Empty, table.Lines[1]);
        Assert.Equal("?", table.Lines[2]);
        Assert.Equal("!", table.Lines[3]);
    }

    [Fact]
    public void Codes_PreservesFirstUseOrderDigitSuffixAndUnexpandedSourceText()
    {
        const string text = "%cn2 %cn / %mm %i\n%n,%c %cn2 %1 %";
        var table = ArenaHaggleText.Parse(ArenaHaggleKind.Artifact1,
            [.. Encoding.ASCII.GetBytes(text), 0, .. NumberedRows(239)]);

        Assert.Equal(text, table.Lines[0]);
        Assert.Equal(["%cn2", "%cn", "%mm", "%i", "%n", "%c"], ArenaHaggleText.Codes(table.Lines[0]));
    }

    private static byte[] NumberedRows(int count)
    {
        var rows = Enumerable.Range(0, count).Select(i => i.ToString(CultureInfo.InvariantCulture));
        return Encoding.ASCII.GetBytes(string.Join("\0", rows) + "\0");
    }
}
