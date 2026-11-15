using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>The window of cells the view reads (TRAVELS-3D S6 4), with values worked out by hand.</summary>
public sealed class TravelsViewWindowTests
{
    /// <summary>
    ///     The cell at L -1, F 2 from (10, 12) turns with the facing (S6 4.2): north (9, 10), east (12, 11), south (11, 14),
    ///     west (8, 13). Control (mutation 7, west the wrong way): facing 4 gives (8, 11).
    /// </summary>
    [Fact]
    public void Cell_RotatesWithTheFacing()
    {
        Assert.Equal((9, 10), TravelsViewWindow.Cell(10, 12, 1, -1, 2));
        Assert.Equal((12, 11), TravelsViewWindow.Cell(10, 12, 2, -1, 2));
        Assert.Equal((11, 14), TravelsViewWindow.Cell(10, 12, 3, -1, 2));
        Assert.Equal((8, 13), TravelsViewWindow.Cell(10, 12, 4, -1, 2));
    }

    /// <summary>
    ///     Every written slot reads back the cell it was filled from: at (0, 0) facing north cell (L, -F) answers
    ///     (L + 4) + 9 F, and window[L, F] is that value for L in the slots the table writes at F (F 1: -2 to 2; F 2: -3
    ///     to 3; F 3 and 4: -4 to 4). Control (mutation 12, depth 4 read at L + 5): window[-4, 4] gives 37 (the slot of
    ///     L -3), not 36.
    /// </summary>
    [Fact]
    public void Indexer_ReadsTheSlotOfTheAskedCell()
    {
        var window = TravelsViewWindow.Fill(static (x, y) => (TravelsCellBits)(x + 4 + 9 * -y), 0, 0, 1);
        for (var forward = 1; forward <= 4; forward++)
        {
            var reach = Math.Min(forward + 1, 4);
            for (var lateral = -reach; lateral <= reach; lateral++)
            {
                Assert.Equal((TravelsCellBits)(lateral + 4 + 9 * forward), window[lateral, forward]);
            }
        }

        Assert.Equal((TravelsCellBits)36, window[-4, 4]);
    }

    /// <summary>
    ///     The fill asks 5 + 7 + 9 + 9 = 30 cells, none at F = 0. S6 4.1 fills F = 0 as well; this window leaves it out
    ///     because the wall pass never reads it (S6 5.4). Control: a fill that also asks F = 0 makes 33 calls.
    /// </summary>
    [Fact]
    public void Fill_AsksTheCellsTheWallPassReads()
    {
        var calls = 0;
        var atZero = 0;
        _ = TravelsViewWindow.Fill((x, y) =>
        {
            calls++;
            if (y == 0)
            {
                atZero++;
            }

            return TravelsCellBits.Open;
        }, 0, 0, 1);
        Assert.Equal(30, calls);
        Assert.Equal(0, atZero);
    }

    /// <summary>
    ///     A facing of 0 or 5 is refused by <see cref="TravelsViewWindow.Fill" /> and <see cref="TravelsViewWindow.Cell" />,
    ///     and the cell read is never called. Control: the game's own behavior (S6 4.1: write nothing and keep the
    ///     window) would return a window without an exception.
    /// </summary>
    /// <param name="facing">The facing.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void AFacingOutsideOneToFour_IsRefused(int facing)
    {
        var calls = 0;
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsViewWindow.Fill((_, _) =>
        {
            calls++;
            return TravelsCellBits.Open;
        }, 0, 0, facing));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsViewWindow.Cell(0, 0, facing, 0, 1));
        Assert.Equal(0, calls);
    }
}
