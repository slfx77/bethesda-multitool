namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The arithmetic of Stormhold's and Dawnstar's object step: the two bound forms of a draw it uses and Java's two
///     narrowings.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> The rules were read from both games' classes with <c>javap</c> as a behavior oracle and written
///         down as a specification (TRAVELS-3D S3-objects-dawnstar and S3-objects-stormhold, "Bound forms"; clean room:
///         nothing is transliterated). Java int arithmetic wraps, its remainder takes the dividend's sign, and
///         <c>Math.abs</c> of the minimum int is the minimum int (<see cref="JavaInt" />).
///     </para>
///     <para>
///         <b>Forms.</b> Form B takes the remainder first and the absolute value second, so it gives 0 to bound - 1 for
///         every draw, the minimum int included; form C is 1 + form B, 1 to bound (the games' own random helper). No
///         object draw uses form A (the absolute value first), which the room draws of the walls use. At the minimum int
///         form C gives 9 for bound 10, 49 for 100 and 649 for 1,000; form B gives 2 for bound 3 and 0 for bound 2.
///     </para>
/// </remarks>
internal static class TravelsObjectMath
{
    /// <summary>Form B of a bounded draw: the remainder, then the absolute value.</summary>
    /// <param name="draw">The draw, as <c>nextInt()</c> returns it.</param>
    /// <param name="bound">The bound, at least 1.</param>
    /// <returns>0 to bound - 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The bound is 0 or less.</exception>
    public static int FormB(int draw, int bound)
    {
        return JavaInt.Abs(JavaInt.Remainder(draw, bound));
    }

    /// <summary>Form C of a bounded draw: 1 + <see cref="FormB" />.</summary>
    /// <param name="draw">The draw, as <c>nextInt()</c> returns it.</param>
    /// <param name="bound">The bound, at least 1.</param>
    /// <returns>1 to bound.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The bound is 0 or less.</exception>
    public static int FormC(int draw, int bound)
    {
        return 1 + FormB(draw, bound);
    }

    /// <summary>Java's narrowing of an int to a byte: the low 8 bits, read as signed.</summary>
    /// <param name="value">The value.</param>
    /// <returns>-128 to 127.</returns>
    public static sbyte ToSignedByte(int value)
    {
        return unchecked((sbyte)value);
    }

    /// <summary>Java's narrowing of an int to a short: the low 16 bits, read as signed.</summary>
    /// <param name="value">The value.</param>
    /// <returns>-32,768 to 32,767.</returns>
    public static short ToShort(int value)
    {
        return unchecked((short)value);
    }
}
