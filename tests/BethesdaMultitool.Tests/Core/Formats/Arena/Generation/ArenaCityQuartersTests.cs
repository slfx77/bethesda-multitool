using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>The city quarters of 217B:027A: the layer rules and the out-of-level zeroing.</summary>
public sealed class ArenaCityQuartersTests
{
    private const ushort Frame = 0xE000;
    private static readonly ushort[] QuarterOffsets = [0x0000, 0x0080, 0x4000, 0x4080];

    [Theory]
    [InlineData(0x2F2F, 0x0000, 0x3030, 0x3030)]
    [InlineData(0x2F2F, 0x8001, 0x3030, 0xB030)]
    [InlineData(0x2D2D, 0x0080, 0x2F2F, 0x30B0)]
    [InlineData(0x2E2E, 0x0000, 0x2E2E, 0x3030)]
    [InlineData(0x2C2C, 0x0000, 0, 0)]
    [InlineData(0x2F30, 0x0000, 0, 0)]
    [InlineData(0x0000, 0x8080, 0, 0)]
    [InlineData(0xA3A3, 0x0000, 0, 0)]
    public void Layers_KeepOnlyWallsGatesAndTheirUpperBits(int map1, int nextMap2, int walls, int upper)
    {
        Assert.Equal(((ushort)walls, (ushort)upper), ArenaCityQuarters.Layers((ushort)map1, (ushort)nextMap2));
    }

    [Fact]
    public void Build_ZeroesOutsideTheLevelAndStripsTheFrameFromFloors()
    {
        var planes = new ArenaMemoryPlanes(100, 90, Frame);
        planes.Floor[3 * 128 + 4] = Frame + 0x1234;
        planes.Map1[3 * 128 + 4] = 0x2F2F;
        planes.Map2[3 * 128 + 5] = 0x8000;
        planes.Map1[0 * 128 + 110] = 0x2F2F;   // column past the width: zeroed first
        planes.Map1[95 * 128 + 10] = 0x2E2E;   // row past the depth: zeroed first

        var quarters = ArenaCityQuarters.Build(planes, QuarterOffsets);

        Assert.Equal(4, quarters.Length);
        Assert.All(quarters, q => Assert.Equal(ArenaCityQuarters.WordsPerQuarter, q.Length));
        var at = 3 * 64 + 4;
        Assert.Equal(0x0234, quarters[0][at]);
        Assert.Equal(0x3030, quarters[0][ArenaRmdFile.VoxelsPerLayer + at]);
        Assert.Equal(0xB030, quarters[0][2 * ArenaRmdFile.VoxelsPerLayer + at]);

        // Plane column 110 is quarter 2's column 46; plane row 95 is quarter 3's row 31.
        Assert.Equal(0, quarters[1][ArenaRmdFile.VoxelsPerLayer + 46]);
        Assert.Equal(0, quarters[2][ArenaRmdFile.VoxelsPerLayer + 31 * 64 + 10]);

        // The city's own planes are left as they were.
        Assert.Equal(0x2F2F, planes.Map1[110]);
    }

    [Fact]
    public void Build_LastCellReadsZeroPastTheMap2Block()
    {
        var planes = new ArenaMemoryPlanes(128, 128, Frame);
        planes.Map1[0x3FFF] = 0x2F2F;

        var quarters = ArenaCityQuarters.Build(planes, QuarterOffsets);

        Assert.Equal(0x3030, quarters[3][2 * ArenaRmdFile.VoxelsPerLayer + 63 * 64 + 63]);
    }
}
