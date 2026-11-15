using BethesdaMultitool.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The fixed tables of the Stormhold and Dawnstar view (TRAVELS-3D S6 5 and 6.1), typed again here from the
///     specification.
/// </summary>
public sealed class TravelsViewTableTests
{
    /// <summary>The 30 rows of S6 5.2, entry by entry, as (front, depth, lateral, forward).</summary>
    private static readonly (bool Front, int Depth, int Lateral, int Forward)[][] ColumnTable =
    [
        [(true, 0, 0, 1), (false, 0, -1, 1), (true, 1, -1, 2), (true, 2, -1, 3), (false, 2, -2, 3), (true, 3, -2, 4)],
        [(true, 0, 0, 1), (true, 1, 0, 2), (false, 1, -1, 2), (true, 2, -1, 3), (true, 3, -1, 4), (true, 3, -1, 4)],
        [(true, 0, 0, 1), (true, 1, 0, 2), (true, 2, 0, 3), (false, 2, -1, 3), (true, 3, -1, 4), (true, 3, -1, 4)],
        [(true, 0, 0, 1), (true, 1, 0, 2), (true, 2, 0, 3), (true, 3, 0, 4), (false, 3, -1, 4), (false, 3, -1, 4)],
        [(true, 0, 0, 1), (true, 1, 0, 2), (true, 2, 0, 3), (true, 3, 0, 4), (true, 3, 0, 4), (true, 3, 0, 4)]
    ];

    /// <summary>
    ///     The column table is the game's, row by row (a consistency check: the table typed twice from S6 5.2).
    ///     Control: a swapped row.
    /// </summary>
    [Fact]
    public void Entries_AreTheGamesColumnTable()
    {
        Assert.Equal(ColumnTable.Length, TravelsViewTable.Entries.Length);
        for (var entry = 0; entry < ColumnTable.Length; entry++)
        {
            Assert.Equal(TravelsViewTable.RowsPerColumn, TravelsViewTable.Entries[entry].Length);
            for (var row = 0; row < TravelsViewTable.RowsPerColumn; row++)
            {
                var expected = ColumnTable[entry][row];
                var actual = TravelsViewTable.Entries[entry][row];
                Assert.Equal(expected, (actual.Front, actual.Depth, actual.Lateral, actual.Forward));
            }
        }
    }

    /// <summary>
    ///     Every row's depth is its forward distance less one (S6 5.2). A consistency check only.
    /// </summary>
    [Fact]
    public void Depth_IsForwardLessOne()
    {
        foreach (var entry in TravelsViewTable.Entries)
        {
            foreach (var row in entry)
            {
                Assert.Equal(row.Forward - 1, row.Depth);
            }
        }
    }

    /// <summary>
    ///     The right half reads entry 9 - c with the sideways offset negated (S6 5.3): Row(9, 1) = (side, 0, 1, 1);
    ///     Row(5, 0) = (front, 0, 0, 1); Row(8, 3) = (front, 2, 1, 3); Row(0, 4) = (side, 2, -2, 3). Control (mutation 1,
    ///     the offset not negated): Row(9, 1) keeps -1.
    /// </summary>
    [Fact]
    public void RightHalf_MirrorsTheLeftWithLNegated()
    {
        Assert.Equal(new TravelsViewRow(false, 0, 1, 1), TravelsViewTable.Row(9, 1));
        Assert.Equal(new TravelsViewRow(true, 0, 0, 1), TravelsViewTable.Row(5, 0));
        Assert.Equal(new TravelsViewRow(true, 2, 1, 3), TravelsViewTable.Row(8, 3));
        Assert.Equal(new TravelsViewRow(false, 2, -2, 3), TravelsViewTable.Row(0, 4));
    }

    /// <summary>
    ///     The 12 cells of S6 6.1: a front face at depth d is piece d (0 to 3); a left side face 8 + d (8 to 11); a right
    ///     side face 7 - d (7, 6, 5, 4). Control: mutation 6 (left and right swapped); mutation 29 (right = 4 + d).
    /// </summary>
    [Fact]
    public void Piece_FollowsTheFaceAndTheSide()
    {
        for (var depth = 0; depth < 4; depth++)
        {
            var front = new TravelsViewRow(true, depth, 0, depth + 1);
            var side = new TravelsViewRow(false, depth, -1, depth + 1);
            Assert.Equal(depth, TravelsViewTable.Piece(front, -1));
            Assert.Equal(depth, TravelsViewTable.Piece(front, 1));
            Assert.Equal(8 + depth, TravelsViewTable.Piece(side, -1));
            Assert.Equal(7 - depth, TravelsViewTable.Piece(side, 1));
        }
    }

    /// <summary>
    ///     Columns 0 to 4 are the left half and 5 to 9 the right (S6 5.3). Control: a split at column 4 or 6 (the phase
    ///     carried across the middle, mutation 3, is caught by the compositor tests).
    /// </summary>
    [Fact]
    public void Side_SplitsAtColumnFive()
    {
        for (var column = 0; column < 5; column++)
        {
            Assert.Equal(-1, TravelsViewTable.Side(column));
        }

        for (var column = 5; column < 10; column++)
        {
            Assert.Equal(1, TravelsViewTable.Side(column));
        }
    }
}
