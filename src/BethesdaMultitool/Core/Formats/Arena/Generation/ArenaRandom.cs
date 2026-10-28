namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Arena's random number generator, read off the executable (ACD.EXE v1.07 0000:6E10, the same
///     routine in A.EXE v1.06 at 0000:6DD2 and v1.04 at 0000:6E6A).
///     <para>
///         The state is a u32 at DGROUP:91F6. Each call multiplies it by <see cref="Multiplier" />
///         modulo 2^32 and returns the NEW state's high word. There is no additive constant: the
///         routine is three 16-bit <c>mul</c> instructions and two stores, nothing else
///         (0000:6E13..0000:6E31). A seed of 0 therefore stays 0 forever, which generation never
///         hits because every generation seed is a coordinate pair or name bytes; the exterior sky's
///         loader does: every High Rock location seeds its horizon images with 0 (its record's +0x34
///         word is gy x province), so the generator returns 0 until the date is added (verifier V-7,
///         <see cref="ArenaSkyLoader" />).
///     </para>
///     <para>
///         0000:6EA8 is the public entry; it also has a buffered mode (DGROUP:91F0) that hands out
///         precomputed words, which generation never enables, so it is not modeled. 0000:6EEE
///         (<see cref="NextInRange" />) draws <c>low + r % (high - low)</c> with a 16-bit
///         <c>div</c>.
///     </para>
/// </summary>
internal sealed class ArenaRandom
{
    /// <summary>The multiplier 0000:6E10 applies (immediates 0x2D and 0x6D at 0000:6E13 and 0000:6E18).</summary>
    public const uint Multiplier = 0x006D002D;

    /// <summary>Starts the generator at <paramref name="seed" /> (the game stores the seed straight into DGROUP:91F6).</summary>
    public ArenaRandom(uint seed)
    {
        State = seed;
    }

    /// <summary>The current u32 state (DGROUP:91F6).</summary>
    public uint State { get; private set; }

    /// <summary>Draws taken so far; a census, not part of the game's state.</summary>
    public int Calls { get; private set; }

    /// <summary>One draw (0000:6E10): <c>state *= 0x006D002D</c>, returning the new high word.</summary>
    public ushort Next()
    {
        State = unchecked(State * Multiplier);
        Calls++;
        return (ushort)(State >> 16);
    }

    /// <summary>
    ///     0000:6EEE: <c>low + Next() % (high - low)</c>, the span taken as an unsigned 16-bit word as
    ///     the routine's <c>sub bx, cx</c> / <c>div bx</c> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The span is 0, where the game's <c>div</c> would fault.</exception>
    public ushort NextInRange(int low, int high)
    {
        var span = (ushort)(high - low);
        if (span == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(high), high, "The range is empty; the game's division would fault.");
        }

        return (ushort)(low + Next() % span);
    }
}
