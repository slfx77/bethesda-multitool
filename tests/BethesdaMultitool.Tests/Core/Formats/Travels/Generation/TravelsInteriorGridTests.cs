using BethesdaMultitool.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsInteriorGrid" />: the engine's storage order (cell (x, y) is byte size x + y), the refusals and
///     the two value readers. The digest function is pinned by the shipped digests of
///     <see cref="TravelsWallGeneratorTests" />, not here.
/// </summary>
public sealed class TravelsInteriorGridTests
{
    private static readonly byte[] FourValues = [1, 0, 8, 32];
    private static readonly byte[] ThreeBytes = [1, 1, 1];
    private static readonly byte[] NoBytes = [];
    private static readonly byte[] RockMonsterOpenWarp = [1, 3, 0, 8];

    /// <summary>
    ///     A 2 x 2 grid reads its bytes column by column: byte 1 is cell (0, 1), byte 2 cell (1, 0). Control: a row-major
    ///     reader gives (0, 1) Warp and (1, 0) Open.
    /// </summary>
    [Fact]
    public void Cells_AreStoredColumnByColumn()
    {
        var grid = new TravelsInteriorGrid(2, FourValues);

        Assert.Equal(TravelsCellBits.Rock, grid[0, 0]);
        Assert.Equal(TravelsCellBits.Open, grid[0, 1]);
        Assert.Equal(TravelsCellBits.Warp, grid[1, 0]);
        Assert.Equal(TravelsCellBits.Person, grid[1, 1]);
        Assert.Equal(FourValues, grid.Cells.ToArray());
        Assert.Equal(599, TravelsInteriorGrid.Offset(35, 17, 4));
    }

    /// <summary>A wrong length and a size of 0 are refused. Control: a constructor that pads or truncates.</summary>
    [Fact]
    public void Constructor_RefusesAWrongLength()
    {
        var wrong = Assert.Throws<ArgumentException>(() => new TravelsInteriorGrid(2, ThreeBytes));
        Assert.Contains("A 2 x 2 grid holds 4 cells; 3 were given.", wrong.Message, StringComparison.Ordinal);
        Assert.Equal("cells", wrong.ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(() => new TravelsInteriorGrid(0, NoBytes));
    }

    /// <summary>
    ///     A cell outside the grid is refused by the indexer and by <see cref="TravelsInteriorGrid.IsRock" />. Control:
    ///     an unchecked index, where (0, 2) would read cell (1, 0).
    /// </summary>
    [Fact]
    public void Indexer_RefusesACellOutsideTheGrid()
    {
        var grid = new TravelsInteriorGrid(2, FourValues);

        Assert.Throws<ArgumentOutOfRangeException>(() => grid[-1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid[0, 2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid[2, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => grid.IsRock(0, 2));
    }

    /// <summary>
    ///     <see cref="TravelsInteriorGrid.IsRock" /> tests bit 1 and <see cref="TravelsInteriorGrid.Count" /> counts
    ///     equal values. Control: rock read as "value equals 1" fails on 3; a count by bit test gives 2 for rock.
    /// </summary>
    [Fact]
    public void IsRockAndCount_ReadTheValues()
    {
        var grid = new TravelsInteriorGrid(2, RockMonsterOpenWarp);

        Assert.True(grid.IsRock(0, 0));
        Assert.True(grid.IsRock(0, 1));
        Assert.False(grid.IsRock(1, 0));
        Assert.False(grid.IsRock(1, 1));
        Assert.Equal(1, grid.Count(TravelsCellBits.Rock));
        Assert.Equal(1, grid.Count(TravelsCellBits.Warp));
        Assert.Equal(0, grid.Count(TravelsCellBits.Person));
    }
}
