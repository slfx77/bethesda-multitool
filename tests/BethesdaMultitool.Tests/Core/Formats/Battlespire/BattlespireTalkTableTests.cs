using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The Records view's reading of a talk table (BattlespireTalkTable): GAME.EXE's fixed column numbers, never the
///     header's words, and the stored rows with a line break inside a cell kept in its row
///     (docs/formats/battlespire-game-exe-talk-20261201.md section 4).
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

    private static readonly int[] RowLines = [3, 4, 7];

    private static readonly string[] SecondRow =
        ["", "", "", "SR3A1B", "&JacielName", "", "", "Look.", "END", "PCTeam", "&Buddy"];

    /// <summary>
    ///     A table as SR3T.TXT stores it: the title as the game draws it (the text after the second NUL), the header kept
    ///     as stored, three rows on lines 3, 4 and 7 (the blank lines skipped, not the table's end); cells by column
    ///     number from 0, untrimmed (" TRUE "), a quote kept, trailing empty cells dropped; a row with a Replycode reads
    ///     as the game's click reads it. Near misses: splitting on runs of tabs (SR3A1B in column 1), trimming, a title
    ///     from the third cell.
    /// </summary>
    [Fact]
    public void ARetailShapedTable_KeepsEveryCellInItsColumn()
    {
        var table = BattlespireTalkTable.TryRead("SR3T.TXT", BattlespireTalkText.Bytes(SeducerTalk));

        Assert.NotNull(table);
        Assert.Equal("Seducer Oathkin", table.Title);
        Assert.Equal("Saycode", table.Header[1]);
        Assert.Equal(RowLines, table.Rows.Select(row => row.Line));
        Assert.Equal("SR3A11", table.Rows[0].Cell(1));
        Assert.Equal(SecondRow, table.Rows[1].Cells);
        Assert.Equal("Frozen in slavepast", table.Rows[2].Cell(0));
        Assert.Equal("\"Lying DOGS!", table.Rows[2].Cell(2));
        Assert.Equal(" TRUE ", table.Rows[2].Cell(4));
        Assert.Equal(string.Empty, table.Rows[2].Cell(40));
        Assert.Equal("Buddy", table.ReplyOf(table.Rows[1])!.Set!.Flag);
        Assert.Equal(BattlespireTalkVerb.PcTeam, Assert.Single(table.ReplyOf(table.Rows[1])!.Action.Calls).Verb);
    }

    /// <summary>
    ///     A cell holding a line break stays in its row: the row starts on line 3 and ends on line 5, its PC REPLY is the
    ///     three lines, its GoTo the next cell (VERIFY's 20 such lines in six tables are folded the same way). A short row
    ///     followed by a line that starts with a tab is a row of its own (DN1T's ten-tab rows). Near misses: three rows
    ///     (one per line), the next row folded into the short one.
    /// </summary>
    [Fact]
    public void ALineBreakInACell_KeepsTheCellInItsRow()
    {
        var table = BattlespireTalkTable.TryRead("WR1T.TXT", BattlespireTalkText.Bytes(
            "\t\tWraith\r\n" +
            "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
            "\t\t\tWR1A2D\t&RestBook\t\t\tFrom fifty Fathers\r\n" +
            "Frozen in slavepast\r\n" +
            "Hold firm\tEND\tKill\t\t\t\r\n" +
            "\tWR1A31\tShort.\tWR1A3A\tTRUE\t\t\tYes.\tEND\t\t\r\n" +
            "\t\t\tWR1A3B\tTRUE\t\t\tNo.\tEND\t\t\t\t\r\n"));

        Assert.NotNull(table);
        Assert.Equal(3, table.Rows.Count);
        Assert.Equal((3, 5), (table.Rows[0].Line, table.Rows[0].LastLine));
        Assert.Equal("From fifty Fathers\r\nFrozen in slavepast\r\nHold firm", table.Rows[0].Cell(7));
        Assert.Equal("END", table.Rows[0].Cell(8));
        Assert.Equal((6, 6), (table.Rows[1].Line, table.Rows[1].LastLine));
        Assert.Equal("WR1A3B", table.Rows[2].Cell(3));
    }

    /// <summary>
    ///     The game's columns are fixed numbers: TF1T.TXT's header puts Saycode in column 0, but the game reads column 1,
    ///     so its rows' Saycode is "Check this flag." (the game never reads that table: no level asks for TF1). Near miss:
    ///     the column found by the header word (TF1A11).
    /// </summary>
    [Fact]
    public void AHeaderInTheFirstColumn_DoesNotMoveTheColumns()
    {
        var table = BattlespireTalkTable.TryRead("TF1T.TXT", BattlespireTalkText.Bytes(
            "Test Flags\t\t\t\t\t\tfile tf1t.xls 0710\r\n" +
            "Saycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2" +
            "\tSET3\r\n" +
            "TF1A11\tCheck this flag.\tTF1A1A\t\t\t\t&PCFemale\tTF1A11\t\t&PCFemale\t\t\r\n"));

        Assert.NotNull(table);
        var row = Assert.Single(table.Rows);
        Assert.Equal("Check this flag.", row.Cell(1));
        Assert.Equal("TF1A11", row.Cell(0));
        Assert.Null(table.ReplyOf(row));
    }

    /// <summary>
    ///     Only a talk table's name is read as one (XXnT.TXT, any case); talkcheck names are B, M or F; an item table,
    ///     prose and other names are none. Near misses: a gate on the header's words (an item table with a "Saycode"
    ///     line), MG2_SPC.TXT taken for a talk name.
    /// </summary>
    [Theory]
    [InlineData("SR3T.TXT", true, false)]
    [InlineData("sr3t.txt", true, false)]
    [InlineData("SK1B.TXT", false, true)]
    [InlineData("ZN1F.TXT", false, true)]
    [InlineData("MG2_SPC.TXT", false, false)]
    [InlineData("TALKCHK.EXE", false, false)]
    [InlineData("SR3X.TXT", false, false)]
    public void TheNames_DecideTheKind(string name, bool table, bool check)
    {
        Assert.Equal(table, BattlespireTalkTable.IsTableName(name));
        Assert.Equal(check, BattlespireTalkTable.IsCheckName(name));
        Assert.Equal(table, BattlespireTalkTable.TryRead(name, "\tSaycode\tGoTo\r\n"u8.ToArray()) is not null);
    }
}
