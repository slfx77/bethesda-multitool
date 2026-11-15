namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     <c>java.util.Random</c> as far as Stormhold and Dawnstar call it on the wall path: the constructor that takes a
///     64-bit seed and <c>nextInt()</c> with no argument, nothing else.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> The algorithm is the public Java API specification of <c>java.util.Random</c>, a 48-bit
///         linear congruential generator, not a listing of either game: seeding with s sets the state to (s XOR
///         0x5DEECE66D) AND (2^48 - 1); each <c>nextInt()</c> sets the state to (state x 0x5DEECE66D + 0xB) AND
///         (2^48 - 1) and returns bits 47 to 16 of the new state read as a signed 32-bit int. The games' classes, read
///         with <c>javap</c> as a behavior oracle (clean room: nothing is transliterated), call no other member of the
///         class on the wall path.
///     </para>
///     <para>
///         <b>Arithmetic.</b> The product is formed in signed 64-bit arithmetic that wraps; its low 64 bits are those of
///         the unsigned product, and 2^48 divides 2^64, so the masked state is exact. The returned value is the
///         state's bits 47 to 16 cast to int without a check, which keeps them as a signed 32-bit value.
///     </para>
///     <para>
///         <b>Assumed.</b> That the phones' CLDC <c>java.util.Random</c> follows the documented contract is not
///         settled by anything here: the contract is the same, and only a device or an emulator whose Random is not a
///         desktop JVM's can confirm it. Precedent for a ported game generator in this tree:
///         <see cref="BethesdaMultitool.Core.Formats.Arena.Generation.ArenaRandom" />.
///     </para>
/// </remarks>
internal sealed class JavaRandom
{
    /// <summary>The multiplier of the linear congruential step (the Java specification's 0x5DEECE66D).</summary>
    public const long Multiplier = 0x5DEECE66DL;

    /// <summary>The increment of the linear congruential step (0xB).</summary>
    public const long Increment = 0xBL;

    /// <summary>The 48 bits the state keeps.</summary>
    public const long StateMask = (1L << 48) - 1;

    /// <summary>Starts the generator as <c>new java.util.Random(seed)</c> does: the seed scrambled and masked.</summary>
    /// <param name="seed">The 64-bit seed.</param>
    public JavaRandom(long seed)
    {
        State = (seed ^ Multiplier) & StateMask;
    }

    /// <summary>The 48-bit state, 0 to 2^48 - 1.</summary>
    public long State { get; private set; }

    /// <summary>Draws taken so far; a census, not part of the game's state.</summary>
    public int DrawCount { get; private set; }

    /// <summary>One <c>nextInt()</c>: steps the state and returns its bits 47 to 16 as a signed int.</summary>
    /// <returns>The draw, any int value.</returns>
    public int NextInt()
    {
        State = unchecked(State * Multiplier + Increment) & StateMask;
        DrawCount++;
        return unchecked((int)(State >> 16));
    }
}
