using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The in-memory planes: the skeleton copy with the FLOR addend and the out-of-level fill
///     (0000:E87C, 0000:F321), the post pass (1194:05A9), the block copy (1194:04DD/0542/051A) and
///     the adapter to the file convention every consumer reads.
/// </summary>
public sealed class ArenaMemoryPlanesTests
{
    private const ushort Frame = 0xE000;

    private static ushort[] Filled(int count, Func<int, ushort> value)
    {
        return [.. Enumerable.Range(0, count).Select(value)];
    }

    [Fact]
    public void FromLevel_AddsTheFrameToFloorsAndFillsOutsideCellsWithIt()
    {
        var floor = Filled(3 * 2, i => (ushort)(0x0100 + i));
        var map1 = Filled(3 * 2, i => (ushort)(0x0200 + i));
        var map2 = Filled(3 * 2, i => (ushort)(0x0300 + i));

        var planes = ArenaMemoryPlanes.FromLevel("T", 3, 2, floor, map1, map2, Frame);

        // Row 1, column 2 is source word 5 (pitch 3); in memory it sits at 1 * 128 + 2.
        Assert.Equal(0x0105 + Frame, planes.Floor[128 + 2]);
        Assert.Equal(0x0205, planes.Map1[128 + 2]);
        Assert.Equal(0x0305, planes.Map2[128 + 2]);

        // Column 3 of row 0 and every cell of row 2 are outside the level: the frame segment.
        Assert.Equal(Frame, planes.Floor[3]);
        Assert.Equal(Frame, planes.Map1[3]);
        Assert.Equal(Frame, planes.Map2[2 * 128]);
    }

    [Fact]
    public void FromLevel_MissingPlane_IsRefused()
    {
        var full = new ushort[6];

        Assert.Throws<InvalidDataException>(() => ArenaMemoryPlanes.FromLevel("T", 3, 2, full, full, [], Frame));
    }

    [Fact]
    public void PostPass_OrientsType9EdgesByThePositionTheRoutineComputes()
    {
        var planes = new ArenaMemoryPlanes(128, 128, Frame);
        const int firstRow = 5;
        const int interior = 3 * 128 + 5;
        const int column64 = 3 * 128 + 64;
        const int last = 0x3FFF;
        planes.Map1[firstRow] = 0x9034;
        planes.Map1[interior] = 0x9034;
        planes.Map1[column64] = 0x9035;
        planes.Map1[last] = 0x9034;
        planes.Map1[7] = 0x9036;

        planes.ApplySkeletonPostPass(0, []);

        // First row: (0x34 | 0xA500) ^ 1 | 0x80.
        Assert.Equal(0xA5B5, planes.Map1[firstRow]);

        // Interior: ^ 1 then | 0xC0.
        Assert.Equal(0xA5F5, planes.Map1[interior]);

        // The routine's "column" is (SI - 2) % width on the BYTE offset: 2 * (3 * 128 + 64) = 896
        // is a multiple of 128, so plane column 64 is treated as column 0 (| 0x40, no ^ 1).
        Assert.Equal(0xA575, planes.Map1[column64]);

        // Last row: SI = 0x8000 >= 2 * 128 * 128 - 2 * 128: unchanged form.
        Assert.Equal(0xA534, planes.Map1[last]);

        // Only low bytes 0x34 and 0x35 are type-9 edges.
        Assert.Equal(0x9036, planes.Map1[7]);
    }

    [Fact]
    public void PostPass_RemovesListedFlatsOnlyInSnow()
    {
        var clear = new ArenaMemoryPlanes(128, 128, Frame);
        clear.Map1[10] = 0x8005;
        clear.Map1[11] = 0x8006;
        clear.ApplySkeletonPostPass(0x81, [5]);
        Assert.Equal(0x8005, clear.Map1[10]);

        var snow = new ArenaMemoryPlanes(128, 128, Frame);
        snow.Map1[10] = 0x8005;
        snow.Map1[11] = 0x8006;
        snow.ApplySkeletonPostPass(0x82, [5]);
        Assert.Equal(0, snow.Map1[10]);
        Assert.Equal(0x8006, snow.Map1[11]);
    }

    [Fact]
    public void StitchBlock_CopiesTwentyByTwentyAndRemapsFloors()
    {
        var planes = new ArenaMemoryPlanes(128, 128, Frame);
        var floor = Filled(420, StitchFloorWord);
        var map1 = Filled(420, i => (ushort)(0x0C00 + i));
        var map2 = Filled(400, i => (ushort)(0x5000 + i));

        planes.StitchBlock(floor, map1, map2, 10, 30);

        // Block (1, 1) lands at plane (11, 31); source word 21 is row 1, column 1.
        Assert.Equal(0x0D00 + Frame, planes.Floor[11 * 128 + 31]);
        Assert.Equal(0x0D00 + Frame, planes.Floor[11 * 128 + 32]);
        Assert.Equal(0x0100 + 23 + Frame, planes.Floor[11 * 128 + 33]);

        // MAP1 is copied raw (the remap is dead code), even its 0x0C00.
        Assert.Equal(0x0C00, planes.Map1[10 * 128 + 30]);
        Assert.Equal(0x5000 + 399, planes.Map2[29 * 128 + 49]);

        // Nothing past the 20th row or column is written: the 21st source row is ignored.
        Assert.Equal(0, planes.Floor[30 * 128 + 30]);
        Assert.Equal(0, planes.Map1[10 * 128 + 50]);

        // Source words 21 and 22 hold the two floors the copy remaps; every other word is 0x0100 + its index.
        static ushort StitchFloorWord(int index)
        {
            if (index == 21)
            {
                return 0x0C00;
            }

            if (index == 22)
            {
                return 0x0E00;
            }

            return (ushort)(0x0100 + index);
        }
    }

    [Fact]
    public void ToLevelPlanes_RemovesTheAddendAndCropsToTheLevel()
    {
        var floor = Filled(3 * 2, i => (ushort)(0x0100 + i));
        var map1 = Filled(3 * 2, i => (ushort)(0x0200 + i));
        var map2 = Filled(3 * 2, i => (ushort)(0x0300 + i));
        var planes = ArenaMemoryPlanes.FromLevel("T", 3, 2, floor, map1, map2, Frame);

        var level = planes.ToLevelPlanes();

        Assert.Equal((3, 2), (level.Width, level.Depth));
        Assert.Equal(floor, level.Floor);
        Assert.Equal(map1, level.Map1);
        Assert.Equal(map2, level.Map2);
    }
}
