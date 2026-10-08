using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The block plan (1194:0292 with 1194:04BE) and block names (1194:03A2) over synthetic tables.
/// </summary>
public sealed class ArenaCityPlannerTests
{
    private static readonly ArenaBlockThreshold[] Thresholds =
    [
        new(0x4000, 6),
        new(0x8000, 4),
        new(0xFFFF, 2)
    ];

    [Theory]
    [InlineData(0x0000, 6)]
    [InlineData(0x4000, 6)]
    [InlineData(0x4001, 4)]
    [InlineData(0x8000, 4)]
    [InlineData(0x8001, 2)]
    [InlineData(0xFFFF, 2)]
    public void PickBlockType_ADrawEqualToAThresholdTakesThatEntry(int draw, int expected)
    {
        Assert.Equal(expected, ArenaCityPlanner.PickBlockType((ushort)draw, Thresholds));
    }

    [Fact]
    public void MakePlan_MatchesTheReferenceAndHonorsTheReservedRules()
    {
        var random = new ArenaRandom(0x00640032);

        // Cell 4 is listed twice, so it counts 2 and is cleared: NOT reserved. Cell 7 stays 1.
        var plan = ArenaCityPlanner.MakePlan(3, [4, 4, 7], Thresholds, random);

        // From the Python reference (cityref.make_plan, emulator-verified) on the same inputs.
        byte[] expected = [4, 5, 6, 3, 4, 2, 6, 1, 7];
        Assert.Equal(expected, plan);
        Assert.Equal(38, random.Calls);
        Assert.Equal(0x639410A2u, random.State);

        // The six fixed placements: every block type 0-5 (cell values 2-7) appears.
        Assert.All(Enumerable.Range(2, 6), value => Assert.Contains((byte)value, plan));
    }

    [Fact]
    public void MakePlan_TooSmallForTheFixedPlacements_IsRefused()
    {
        // A 2x2 plan has four cells and the game places six blocks: it would loop forever.
        Assert.Throws<InvalidOperationException>(() =>
            ArenaCityPlanner.MakePlan(2, [], Thresholds, new ArenaRandom(1)));
    }

    [Theory]
    [InlineData(13, "abQZ8b.dat", 8)]
    [InlineData(10, "abQZ1b.dat", 0)]
    [InlineData(97, "abQZ13b.dat", 13)]
    public void NameBlock_DrawsRotationThenVariationAndPatchesTheTemplates(int variations, string expected, int variation)
    {
        // Seed 1 draws 0x006D (109 & 3 = 1, rotation 'b') then 0x2652 (9810): 9810 % 13 = 8;
        // 9810 % 10 = 0, written as 1 in a one-digit name; 9810 % 97 = 13, the two-digit template.
        var codes = Enumerable.Repeat("ab", 7).ToArray();
        var counts = Enumerable.Repeat((ushort)variations, 7).ToArray();

        var (name, drawn, rotation) = ArenaCityPlanner.NameBlock(3, codes, counts, "xxQZxxx.dat", "xxQZxx.dat", new ArenaRandom(1));

        Assert.Equal(expected, name);
        Assert.Equal(variation, drawn);
        Assert.Equal('b', rotation);
    }
}
