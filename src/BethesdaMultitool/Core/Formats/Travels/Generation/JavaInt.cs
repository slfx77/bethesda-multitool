namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>Java's int absolute value and remainder, as the Travels wall generator depends on them.</summary>
/// <remarks>
///     <para>
///         <b>Java semantics.</b> Java int arithmetic is 32-bit and wraps; <c>Math.abs</c> of the minimum int
///         (-2,147,483,648) returns the minimum int unchanged; the remainder truncates toward zero and takes the sign of
///         the dividend, so -7 rem 4 is -3. .NET's <see cref="Math.Abs(int)" /> throws on the minimum int, so it is never
///         used for a game value.
///     </para>
///     <para>
///         <b>Positive divisors only.</b> Every bound on the wall path is positive, so <see cref="Remainder" /> refuses a
///         divisor of 0 or less instead of claiming Java's result there (C# differs: the minimum int remainder -1 can
///         throw).
///     </para>
/// </remarks>
internal static class JavaInt
{
    /// <summary>Java's <c>Math.abs(int)</c>: the negation for a negative value, the minimum int kept as it is.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The absolute value, or <see cref="int.MinValue" /> for <see cref="int.MinValue" />.</returns>
    public static int Abs(int value)
    {
        return value < 0 ? unchecked(-value) : value;
    }

    /// <summary>Java's <c>%</c> for a positive divisor: truncated toward zero, with the dividend's sign.</summary>
    /// <param name="dividend">The dividend.</param>
    /// <param name="divisor">The divisor, at least 1.</param>
    /// <returns>The remainder, from -(divisor - 1) to divisor - 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The divisor is 0 or less.</exception>
    public static int Remainder(int dividend, int divisor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(divisor);
        return dividend % divisor;
    }
}
