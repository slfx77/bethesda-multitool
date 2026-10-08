using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>The weighted walk of 217B:0506 and the grid of 217B:0084, over synthetic lists.</summary>
public sealed class ArenaWildernessGridTests
{
    private static ArenaWildernessBlockList[] Lists(ushort firstWeight)
    {
        return [new ArenaWildernessBlockList(firstWeight, [7, 8]), new ArenaWildernessBlockList(0xFFFF, [9])];
    }

    [Fact]
    public void PickBlock_ADrawBelowTheWeightTakesThatList()
    {
        // Seed 0 draws 0 twice: 0 < 100 picks list 0, then (0 & 0xFF) % 2 = 0 picks block 7.
        Assert.Equal(7, ArenaWildernessGrid.PickBlock(new ArenaRandom(0), Lists(100)));
    }

    [Fact]
    public void PickBlock_ADrawEqualToTheWeightMovesOn()
    {
        // Seed 1 draws 0x006D = 109 first. 'sub ax, [si]; jb' only stops BELOW the weight, so a
        // weight of 109 passes it on (to list 1, block 9) and a weight of 110 keeps it (block 7 or 8).
        Assert.Equal(9, ArenaWildernessGrid.PickBlock(new ArenaRandom(1), Lists(109)));

        // The second draw is 0x2652; its low byte 0x52 = 82 is even, so block 7.
        Assert.Equal(7, ArenaWildernessGrid.PickBlock(new ArenaRandom(1), Lists(110)));
    }

    [Fact]
    public void Generate_FillsRowMajorThenWritesTheCityQuartersAtTheCenter()
    {
        ArenaWildernessBlockList[] lists = [new(0x8000, [5, 6]), new(0x9000, [9])];

        var grid = ArenaWildernessGrid.Generate(0x64636241, lists);

        Assert.Equal(4096, grid.Length);
        byte[] center = [1, 2, 3, 4];
        Assert.Equal(center, new[] { grid[31 * 64 + 31], grid[31 * 64 + 32], grid[32 * 64 + 31], grid[32 * 64 + 32] });
        byte[] start = [5, 9, 9, 9, 9, 9, 9, 9];
        Assert.Equal(start, grid[..8]);

        // The whole grid, pinned to the Python reference (wildref.wild_grid, emulator-verified).
        Assert.Equal("b834f24f25403888f0ee2fd33201deac3bf5dda4059f70cb686a69e9fbd27740",
            Convert.ToHexStringLower(SHA256.HashData(grid)));
    }
}
