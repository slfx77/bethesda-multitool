using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The 2x2 chunk window (217B:03C0 / 217B:0189) over synthetic chunks, and the game's arithmetic for the corners its
///     window rule gives (-1 to 63): a wrapped edge window reads the neighboring grid row, a window read outside the grid is
///     refused with its reason (TestOutput/arena-random-dungeon-re-verify-20261012 claim 5).
/// </summary>
public sealed class ArenaWildernessWindowTests
{
    private const ushort Frame = 0xE000;
    private static readonly ushort[] QuarterOffsets = [0x0000, 0x0080, 0x4000, 0x4080];

    /// <summary>Window (-1, 40)'s grid offsets: (63, 39), (0, 40), (63, 40), (0, 41) read as y * 64 + x.</summary>
    private static readonly int[] WestEdgeOffsets = [2559, 2560, 2623, 2624];

    /// <summary>Window (63, 0)'s grid offsets: (63, 0), then (0, 1), (63, 1), (0, 2).</summary>
    private static readonly int[] EastEdgeOffsets = [63, 64, 127, 128];

    /// <summary>Window (5, -1)'s grid offsets: two before the grid, then (5, 0), (6, 0).</summary>
    private static readonly int[] NorthEdgeOffsets = [-59, -58, 5, 6];

    /// <summary>The chunk numbers planted at window (-1, 40)'s four offsets.</summary>
    private static readonly int[] WestEdgeChunks = [11, 12, 13, 14];

    /// <summary>A raw .RMD (declared length 0) whose floor word 1, MAP1 word 0 and MAP2 word 0 carry the chunk number.</summary>
    private static ArenaRmdFile Chunk(int number)
    {
        var bytes = new byte[ArenaRmdFile.UncompressedFileLength];
        bytes[2] = (byte)number;
        bytes[ArenaRmdFile.BytesPerLayer] = (byte)(0x10 + number);
        bytes[2 * ArenaRmdFile.BytesPerLayer] = (byte)(0x20 + number);
        return ArenaRmdFile.Parse(bytes, $"C{number}.RMD");
    }

    [Fact]
    public void Chunks_AreTopLeftTopRightBottomLeftBottomRight()
    {
        var grid = new byte[64 * 64];
        grid[20 * 64 + 10] = 1;
        grid[20 * 64 + 11] = 2;
        grid[21 * 64 + 10] = 3;
        grid[21 * 64 + 11] = 4;

        int[] expected = [1, 2, 3, 4];
        Assert.Equal(expected, ArenaWildernessWindow.Chunks(grid, 10, 20));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaWildernessWindow.Chunks(grid, 63, 0));
    }

    [Fact]
    public void Assemble_PlacesEachChunkInItsQuarterWithTheFloorAddend()
    {
        var grid = new byte[64 * 64];
        grid[0] = 5;
        grid[1] = 6;
        grid[64] = 7;
        grid[65] = 8;

        var planes = ArenaWildernessWindow.Assemble(grid, 0, 0, Chunk, QuarterOffsets, Frame);

        Assert.Equal(Frame + 5, planes.Floor[1]);
        Assert.Equal(Frame + 6, planes.Floor[64 + 1]);
        Assert.Equal(Frame + 7, planes.Floor[64 * 128 + 1]);
        Assert.Equal(Frame + 8, planes.Floor[64 * 128 + 64 + 1]);
        Assert.Equal(0x16, planes.Map1[64]);
        Assert.Equal(0x28, planes.Map2[64 * 128 + 64]);

        var level = planes.ToLevelPlanes();
        Assert.Equal((128, 128), (level.Width, level.Depth));
        Assert.Equal(6, level.Floor[65]);
    }

    /// <summary>
    ///     The game's corners run from -1 to 63; only those off the 0..62 square are edge windows, and only the ones whose
    ///     offsets leave the 4,096-byte grid are undefined (before it for a row of -1, after it for row 63).
    /// </summary>
    [Fact]
    public void GridOffsets_AreTheGamesUnboundedArithmetic()
    {
        Assert.Equal(WestEdgeOffsets, ArenaWildernessWindow.GridOffsets(-1, 40));
        Assert.Equal(EastEdgeOffsets, ArenaWildernessWindow.GridOffsets(63, 0));
        Assert.Equal(NorthEdgeOffsets, ArenaWildernessWindow.GridOffsets(5, -1));

        Assert.False(ArenaWildernessWindow.IsEdge(0, 0));
        Assert.False(ArenaWildernessWindow.IsEdge(62, 62));
        Assert.True(ArenaWildernessWindow.IsEdge(-1, 40));
        Assert.True(ArenaWildernessWindow.IsEdge(63, 0));
        Assert.True(ArenaWildernessWindow.IsEdge(5, -1));

        Assert.Null(ArenaWildernessWindow.UndefinedReason(-1, 40));
        Assert.Null(ArenaWildernessWindow.UndefinedReason(63, 0));
        Assert.Null(ArenaWildernessWindow.UndefinedReason(62, 62));
        Assert.Contains("-59, -58, before", ArenaWildernessWindow.UndefinedReason(5, -1), StringComparison.Ordinal);
        Assert.Contains("-1, before", ArenaWildernessWindow.UndefinedReason(-1, 0), StringComparison.Ordinal);
        Assert.Contains("4096, 4097, after", ArenaWildernessWindow.UndefinedReason(0, 63), StringComparison.Ordinal);

        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaWildernessWindow.GridOffsets(-2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaWildernessWindow.GridOffsets(0, 64));
    }

    /// <summary>
    ///     Window (-1, 40) reads the previous row's east end for its west chunks, (63, 39) and (63, 40), as y * 64 + x does;
    ///     reading each axis on its own (wrapping the column to 63 in the window's own rows) would read (63, 40) and
    ///     (63, 41), which hold other chunks here. The strict reader refuses the corner; a window before the grid is refused
    ///     with its reason.
    /// </summary>
    [Fact]
    public void GameChunks_WrapToTheNeighboringRowOnAnEdgeWindow()
    {
        var grid = new byte[64 * 64];
        grid[39 * 64 + 63] = 11;
        grid[40 * 64] = 12;
        grid[40 * 64 + 63] = 13;
        grid[41 * 64] = 14;
        grid[41 * 64 + 63] = 15;

        Assert.Equal(WestEdgeChunks, ArenaWildernessWindow.GameChunks(grid, -1, 40));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaWildernessWindow.Chunks(grid, -1, 40));
        var refused = Assert.Throws<InvalidDataException>(() => ArenaWildernessWindow.GameChunks(grid, 5, -1));
        Assert.Contains("before the 4,096-byte wilderness grid", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>An edge window assembles as the game assembles it: its west quarters hold the wrapped row's chunks.</summary>
    [Fact]
    public void Assemble_LoadsAWrappedEdgeWindow()
    {
        var grid = new byte[64 * 64];
        grid[39 * 64 + 63] = 5;
        grid[40 * 64] = 6;
        grid[40 * 64 + 63] = 7;
        grid[41 * 64] = 8;

        var planes = ArenaWildernessWindow.Assemble(grid, -1, 40, Chunk, QuarterOffsets, Frame);

        Assert.Equal(Frame + 5, planes.Floor[1]);
        Assert.Equal(Frame + 6, planes.Floor[64 + 1]);
        Assert.Equal(Frame + 7, planes.Floor[64 * 128 + 1]);
        Assert.Equal(Frame + 8, planes.Floor[64 * 128 + 64 + 1]);
        Assert.Throws<InvalidDataException>(() =>
            ArenaWildernessWindow.Assemble(grid, 10, 63, Chunk, QuarterOffsets, Frame));
    }

    /// <summary>
    ///     A wilderness name's seed is two 16-bit window words, so an edge window's cell -1 is 0xFFFF in its half: cell
    ///     (-1, 40) seeds 0x0028FFFF, not the sign-extended 0xFFFFFFFF; on-grid cells are unchanged ((31, 29) seeds
    ///     0x001D001F, the verifier's Queen's Dagger cell).
    /// </summary>
    [Fact]
    public void WildernessSeed_IsTwoSixteenBitWords()
    {
        Assert.Equal(0x0028FFFFu, ArenaBuildingNames.WildernessSeed(-1, 40));
        Assert.Equal(0xFFFF0005u, ArenaBuildingNames.WildernessSeed(5, -1));
        Assert.Equal(0x001D001Fu, ArenaBuildingNames.WildernessSeed(31, 29));
    }
}
