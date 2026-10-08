using BethesdaMultitool.Core.Worlds.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     LEVELS.TXT as the world catalog reads it (<see cref="BattlespireLevelTable" />), against lines copied from the retail
///     file (sha256 8c237b7b...e930), whose fields are separated by runs of tabs and whose names hold spaces.
/// </summary>
public sealed class BattlespireLevelTableTests
{
    /// <summary>Three retail lines (1, 11 and 12 of the file): two tabs after l1.bs6, one after dmnn.bs6 and dmkk.bs6.</summary>
    private const string RetailLines =
        "l1.bs6\t\tLv1\t\t1336\tNNF\txxxx\t\t555\t1024\tnodes.l1\t1500\t4096\t80\tThe Weir Gate\r\n" +
        "dmnn.bs6\tDm4\t\t2000\tDNC\txxxx\t\t444\t31000\tnodes.m3\t1500\t3072\t100\tDeathmatch level 4\r\n" +
        "dmkk.bs6\tCf1\t\t2000\tCNC\txxxx\t\t444\t31000\tnodes.m1\t2000\t3072\t100\tCastle flag capture (foggy)\r\n";

    /// <summary>
    ///     Each line becomes a row of twelve fields, whatever the number of tabs between them: the file, the code, far
    ///     1336, flags NNF, sky, haze 555, ambient 1024, nodes, three numbers and the name with its spaces; the label is the
    ///     code and the name, the settings the four columns GAME.EXE is known to read.
    /// </summary>
    [Fact]
    public void RetailLines_SplitOnTabRuns_KeepingTheNamesSpaces()
    {
        var table = BattlespireLevelTable.Parse(RetailLines);

        Assert.Null(table.Reason);
        Assert.Equal(3, table.Rows.Count);
        var first = table.Rows[0];
        Assert.Equal(1, first.Line);
        Assert.Equal(12, first.Fields.Count);
        Assert.Equal("l1.bs6", first.FileName);
        Assert.Equal("L1", first.Stem);
        Assert.Equal("Lv1", first.Code);
        Assert.Equal("The Weir Gate", first.Name);
        Assert.Equal("Lv1 The Weir Gate", first.Label);
        Assert.Equal("1336", first.Column(BattlespireLevelRow.FarColumn));
        Assert.Equal("far 1336, flags NNF, haze 555, ambient 1024", first.DescribeSettings());
        Assert.Null(first.Column(13));
        Assert.Null(first.Column(0));
        var second = table.Rows[1];
        Assert.Equal(12, second.Fields.Count);
        Assert.Equal("Dm4 Deathmatch level 4", second.Label);
        Assert.Equal("far 2000, flags DNC, haze 444, ambient 31000", second.DescribeSettings());
        Assert.Equal("Cf1 Castle flag capture (foggy)", table.Rows[2].Label);
        Assert.Equal("DMKK", table.Rows[2].Stem);
    }

    /// <summary>
    ///     A line whose first field names no <c>.BS6</c>, a one-field line and blank lines are not level lines; line numbers
    ///     count every physical line, so the level after them is line 5. A line without a name is labeled by its code.
    /// </summary>
    [Fact]
    public void OtherLines_AreSkipped_AndLinesKeepTheirNumbers()
    {
        var table = BattlespireLevelTable.Parse("; levels\r\n\r\nl9.bs6\r\nnotes.txt\tX1\r\nl9.bs6\tDm1\t1336\n");

        var row = Assert.Single(table.Rows);
        Assert.Equal(5, row.Line);
        Assert.Equal("Dm1", row.Label);
        Assert.Null(row.Name);
        Assert.Equal("far 1336", row.DescribeSettings());
    }

    /// <summary>A missing table has no rows and says why.</summary>
    [Fact]
    public void None_CarriesItsReason()
    {
        var table = BattlespireLevelTable.None("the install holds no LEVELS.TXT");

        Assert.Empty(table.Rows);
        Assert.Equal("the install holds no LEVELS.TXT", table.Reason);
    }
}
