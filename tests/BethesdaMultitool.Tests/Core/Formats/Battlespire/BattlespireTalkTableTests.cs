using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The talk-table reader (BattlespireTalkTable) over tables written as TXT.BSA's spreadsheet exports write them: a
///     title line, a header of column names, rows whose cells keep their column through empty cells, empty lines
///     between rows.
/// </summary>
public sealed class BattlespireTalkTableTests
{
    private const string SeducerTalk =
        "\t\tSeducer Oathkin\t\t\t\t\tfile SR3T.xls\t\t\tGood Seducer Talk\t\t\r\n" +
        "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "\tSR3A11\tI SPIT on you.\tSR3A1A\tTRUE\t\t\tWait.\tSR3A21\t\t\t\t\r\n" +
        "\t\t\tSR3A1B\t&JacielName\t\t\tLook.\tEND\tPCTeam\t&Buddy\t\t\r\n" +
        "\t\t\t\t\t\t\t\t\t\t\t\t\r\n" +
        "\r\n" +
        "Frozen in slavepast\tSR3A21\t\"Lying DOGS!\tSR3A2A\t TRUE \t\t\tWait.\tEND\tMonsterAttack\t&Dog\t\t\r\n" +
        "\t\t\t\t\t\t\t\t\t\t\t\t\r\n";

    private static readonly string[] Title = ["Seducer Oathkin", "file SR3T.xls", "Good Seducer Talk"];

    private static readonly string[] SecondRow =
        ["", "", "", "SR3A1B", "&JacielName", "", "", "Look.", "END", "PCTeam", "&Buddy"];

    private static readonly int[] RowLines = [3, 4, 7];

    /// <summary>
    ///     A table as SR3T.TXT stores it: the title's non-empty cells, the header on line 2 naming each column by its
    ///     position (Saycode in the second column, after the empty first), three rows on lines 3, 4 and 7. A row that
    ///     adds a reply keeps its cells in their columns (Replycode in the fourth), the cell under the header's empty
    ///     first column stays at position 0, a cell is trimmed, a quote that opens a cell is kept as stored, trailing
    ///     empty cells go, and the two empty lines between rows are skipped, not the end of the table. Near misses:
    ///     splitting on runs of tabs (the second row's Replycode in the second column), stopping at the first empty
    ///     line (two rows), dropping the verse cell, stripping the quote.
    /// </summary>
    [Fact]
    public void ARetailShapedTable_KeepsEveryCellInItsColumn()
    {
        var table = BattlespireTalkTable.TryParse(SeducerTalk);

        Assert.NotNull(table);
        Assert.Equal(Title, table.Title);
        Assert.Equal(2, table.HeaderLine);
        Assert.Equal(1, table.ColumnOf(BattlespireTalkTable.SaycodeColumn));
        Assert.Equal(3, table.ColumnOf("Replycode"));
        Assert.Equal(8, table.ColumnOf(BattlespireTalkTable.GoToColumn));
        Assert.Equal(-1, table.ColumnOf("saycode"));
        Assert.Equal(RowLines, table.Rows.Select(row => row.Line));
        Assert.Equal("SR3A11", table.Rows[0].Cell(1));
        Assert.Equal(SecondRow, table.Rows[1].Cells);
        Assert.Equal(string.Empty, table.Rows[1].Cell(1));
        Assert.Equal("Frozen in slavepast", table.Rows[2].Cell(0));
        Assert.Equal("\"Lying DOGS!", table.Rows[2].Cell(2));
        Assert.Equal("TRUE", table.Rows[2].Cell(4));
        Assert.Equal(string.Empty, table.Rows[2].Cell(40));
    }

    /// <summary>
    ///     The header is found by its two words, wherever it stands: TF1T.TXT's opens in the first column, so Saycode
    ///     is column 0 there and the rows read from column 0. Near miss: a fixed second column (every row read one
    ///     column off).
    /// </summary>
    [Fact]
    public void AHeaderInTheFirstColumn_NamesColumnsFromZero()
    {
        var table = BattlespireTalkTable.TryParse(
            "Test Flags\t\t\t\t\t\tfile tf1t.xls 0710\r\n" +
            "Saycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2" +
            "\tSET3\r\n" +
            "TF1A11\tCheck this flag.\tTF1A1A\t\t\t\t&PCFemale\tTF1A11\t\t&PCFemale\t\t\r\n");

        Assert.NotNull(table);
        Assert.Equal(0, table.ColumnOf(BattlespireTalkTable.SaycodeColumn));
        Assert.Equal("TF1A11", Assert.Single(table.Rows).Cell(0));
        Assert.Equal("&PCFemale", table.Rows[0].Cell(9));
    }

    /// <summary>
    ///     Text with no header line is no talk table: prose, an item table, and a line naming Saycode without GoTo.
    ///     Near miss: a gate on the word Saycode alone, or on tabs.
    /// </summary>
    [Theory]
    [InlineData("Where the waters rise.\r\nNothing here.\r\n")]
    [InlineData("Name\tof Lord Methats\r\nID#\t1011\r\nItem\t0\r\n")]
    [InlineData("\tSaycode\tNPC SAY\tReplycode\r\n\tSR3A11\tHello.\tSR3A1A\r\n")]
    public void TextWithoutAHeader_IsNoTalkTable(string text)
    {
        Assert.Null(BattlespireTalkTable.TryParse(text));
    }
}
