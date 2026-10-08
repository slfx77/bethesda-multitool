using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>The 2x2 chunk window (217B:03C0 / 217B:0189) over synthetic chunks.</summary>
public sealed class ArenaWildernessWindowTests
{
    private const ushort Frame = 0xE000;
    private static readonly ushort[] QuarterOffsets = [0x0000, 0x0080, 0x4000, 0x4080];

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
}
