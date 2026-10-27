namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's C runtime random numbers: Watcom's rand (0x9DC25, its state the dword at 0x1889F0, 1 before any srand,
///     in the 1.07 and 1.0 CD builds alike) and srand (0x9DC49). rand advances the state as state x 0x41C64E6D + 0x3039
///     (mod 2^32) and returns (state &gt;&gt; 16) &amp; 0x7FFF; srand(seed) sets the state to the seed, which is what a new
///     instance is. <see cref="Range" /> is FALL.EXE's rand_range (0x7D6AE): low + rand() % (high - low + 1). Read and
///     emulated (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md, S12 and S28).
/// </summary>
/// <remarks>
///     A class, not a struct, so a copy can never advance a state the caller keeps. <see cref="DaggerfallTextureVariants" />
///     keeps its own inline copy of the same generator for the dungeon table.
/// </remarks>
internal sealed class DaggerfallRandom
{
    /// <summary>The C runtime's state before any srand (0x1889F0).</summary>
    public const uint InitialState = 1;

    /// <summary>srand(<paramref name="seed" />).</summary>
    /// <param name="seed">The seed, which becomes the state.</param>
    public DaggerfallRandom(uint seed)
    {
        State = seed;
    }

    /// <summary>The current state.</summary>
    public uint State { get; private set; }

    /// <summary>rand: advances the state and returns its bits 16 to 30.</summary>
    /// <returns>0 to 32,767.</returns>
    public int Next()
    {
        State = unchecked(State * 0x41C64E6Du + 0x3039u);
        return (int)((State >> 16) & 0x7FFF);
    }

    /// <summary>rand_range(low, high): low + rand() % (high - low + 1).</summary>
    /// <param name="low">The smallest result.</param>
    /// <param name="high">The largest result, at least <paramref name="low" />.</param>
    /// <returns><paramref name="low" /> to <paramref name="high" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="low" /> exceeds <paramref name="high" />.</exception>
    public int Range(int low, int high)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(low, high);
        return low + Next() % (high - low + 1);
    }
}
