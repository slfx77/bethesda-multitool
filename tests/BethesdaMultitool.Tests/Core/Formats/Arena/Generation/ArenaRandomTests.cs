using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     Vectors for <see cref="ArenaRandom" /> (0000:6E10): <c>state *= 0x006D002D</c>, no increment,
///     returning the new high word.
/// </summary>
public sealed class ArenaRandomTests
{
    [Fact]
    public void Next_FromSeedOne_ReturnsTheMultiplierHighWordFirst()
    {
        var random = new ArenaRandom(1);

        // 1 * 0x006D002D = 0x006D002D: the high word is the multiplier's, 0x006D. The next three
        // come from the Python reference (cityref.ArenaRng), which matches the emulated game.
        Assert.Equal(0x006D, random.Next());
        Assert.Equal(0x2652, random.Next());
        Assert.Equal(0x1AA0, random.Next());
        Assert.Equal(0x3D82, random.Next());
        Assert.Equal(0x3D829211u, random.State);
        Assert.Equal(4, random.Calls);
    }

    [Fact]
    public void Next_HasNoAdditiveConstant()
    {
        // A linear congruential generator with an increment would leave 0 on its first step; the
        // game's multiplies only, so a zero state stays zero.
        var random = new ArenaRandom(0);

        Assert.Equal(0, random.Next());
        Assert.Equal(0, random.Next());
        Assert.Equal(0u, random.State);
    }

    [Fact]
    public void NextInRange_DrawsLowPlusTheRemainderOfTheSpan()
    {
        var random = new ArenaRandom(0x12345678);
        int[] expected = [3, 4, 7, 5];

        Assert.Equal(expected, Enumerable.Range(0, 4).Select(_ => (int)random.NextInRange(3, 10)).ToArray());
    }

    [Fact]
    public void NextInRange_EmptySpan_Throws()
    {
        var random = new ArenaRandom(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInRange(4, 4));
    }
}
