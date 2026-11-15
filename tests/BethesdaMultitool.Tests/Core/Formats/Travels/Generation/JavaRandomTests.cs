using BethesdaMultitool.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="JavaRandom" />: the seed scramble, the 48-bit step, the returned bits and the draw census.
/// </summary>
public sealed class JavaRandomTests
{
    // Confirmed against the game's own generator (run of 2026-11-15): the self-test block of both dumps prints these
    // sixteen values. Retained record: docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar:
    // generated interiors'. Then the public java.util.Random algorithm; the first value of each seed is the publicly
    // known one. Dated pointer: TRAVELS-3D/mirror/out-selftest.txt lines 23 and 25, 2026-11-15.
    private static readonly int[] SeedZeroDraws =
    [
        -1155484576, -723955400, 1033096058, -1690734402, -1557280266, 1327362106, -1930858313, 502539523
    ];

    private static readonly int[] SeedFortyTwoDraws =
    [
        -1170105035, 234785527, -1360544799, 205897768, 1325939940, -248792245, 1190043011, -1255373459
    ];

    /// <summary>
    ///     The first eight draws of seeds 0 and 42. Control: without the seed scramble seed 0 would give 0 first; an
    ///     increment or a multiplier off by one changes the first value.
    /// </summary>
    [Fact]
    public void NextInt_FromSeedsZeroAndFortyTwo_GivesTheKnownStreams()
    {
        Assert.Equal(SeedZeroDraws, Draws(0, 8));
        Assert.Equal(SeedFortyTwoDraws, Draws(42, 8));
    }

    /// <summary>
    ///     The state after seeding is (seed XOR 0x5DEECE66D) AND (2^48 - 1); worked by hand from the specification for
    ///     seeds 0 and -1. Control: without the mask seed -1 leaves a negative state.
    /// </summary>
    [Fact]
    public void Seeding_ScramblesAndMasksToFortyEightBits()
    {
        Assert.Equal(0x5DEECE66DL, new JavaRandom(0).State);
        Assert.Equal(0xFFFA21131992L, new JavaRandom(-1).State);
    }

    /// <summary>
    ///     After a Stormhold map's wall draws, the next two draws are the game's (Stormhold ids 2, 24, 32 and 37: seed id
    ///     x 5,000). Control: returning bits 31 to 0 of the state, or 31 bits, gives other values.
    /// </summary>
    /// <remarks>
    ///     Confirmed against the game's own generator (run of 2026-11-15). Retained record:
    ///     docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. The skipped
    ///     counts follow from the confirmed next draws. Dated pointer: TRAVELS-3D/mirror/out-stormhold.txt lines 4, 796,
    ///     1084 and 1264, 2026-11-15.
    /// </remarks>
    [Theory]
    [InlineData(10_000L, 226, 1997891563, 72059023)]
    [InlineData(120_000L, 328, 1321647300, 2136252501)]
    [InlineData(160_000L, 160, -852306638, 1534918377)]
    [InlineData(185_000L, 243, 1851181098, 410363453)]
    public void NextInt_AfterTheWallDraws_GivesTheGamesNextDraws(long seed, int skipped, int first, int second)
    {
        var random = new JavaRandom(seed);
        for (var draw = 0; draw < skipped; draw++)
        {
            _ = random.NextInt();
        }

        Assert.Equal(first, random.NextInt());
        Assert.Equal(second, random.NextInt());
    }

    /// <summary>Every draw raises the census by one. Control: a counter that is never raised.</summary>
    [Fact]
    public void DrawCount_CountsEveryDraw()
    {
        var random = new JavaRandom(1);
        Assert.Equal(0, random.DrawCount);
        for (var draw = 0; draw < 5; draw++)
        {
            _ = random.NextInt();
        }

        Assert.Equal(5, random.DrawCount);
    }

    private static int[] Draws(long seed, int count)
    {
        var random = new JavaRandom(seed);
        var draws = new int[count];
        for (var index = 0; index < count; index++)
        {
            draws[index] = random.NextInt();
        }

        return draws;
    }
}
