namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Float32 arithmetic as the two PS2 processors the world lighting runs on round it (slice S11, V-LIGHT): the EE FPU in a
///     chosen <see cref="BosGroundArithmetic" /> (S7's model of the EE: toward zero by default, to nearest as the V-LIGHT
///     emulator's control) and VU1, which always rounds toward zero.
/// </summary>
/// <remarks>
///     <para>
///         A product of two float32 values is exact in double (48 significant bits), so it is rounded once. A sum or a
///         difference is rounded from its exact value: an error-free two-sum gives the double sum and its remainder, and
///         the float nearest zero that does not pass their exact total is taken, so the emulation is exact for every finite
///         input (the same construction as <see cref="BosGroundQuery" />'s). A quotient is rounded to nearest in double,
///         then to float, and stepped once toward zero when the float times the divisor (exact in double) passes the
///         dividend.
///     </para>
///     <para>
///         ⚠ The V-LIGHT verifier's bit-exact recipe matched the VU1 output on 89,438 of 89,438 retail output slots with
///         the VU half toward zero; its emulator rounds the EE half to nearest, while the EE FPU itself truncates (public
///         hardware behavior; S7 measured the stored placement heights agreeing with the toward-zero answer 80 times to 1).
///         Over the 54 PS2 levels the two EE modes give a different color on 60 of 16,799,441 pool vertices (S11
///         scratch/scripts/census_s11.py).
///     </para>
/// </remarks>
internal static class BosFloat32
{
    /// <summary>a x b in the given arithmetic.</summary>
    /// <param name="a">The first factor.</param>
    /// <param name="b">The second factor.</param>
    /// <param name="arithmetic">How the result is rounded.</param>
    /// <returns>The rounded product.</returns>
    public static float Multiply(float a, float b, BosGroundArithmetic arithmetic)
    {
        return arithmetic == BosGroundArithmetic.ToNearest ? a * b : TowardZero((double)a * b, 0d);
    }

    /// <summary>a + b in the given arithmetic.</summary>
    /// <param name="a">The first term.</param>
    /// <param name="b">The second term.</param>
    /// <param name="arithmetic">How the result is rounded.</param>
    /// <returns>The rounded sum.</returns>
    public static float Add(float a, float b, BosGroundArithmetic arithmetic)
    {
        if (arithmetic == BosGroundArithmetic.ToNearest)
        {
            return a + b;
        }

        double x = a;
        double y = b;
        var sum = x + y;
        var virtualY = sum - x;
        var error = x - (sum - virtualY) + (y - virtualY);
        return TowardZero(sum, error);
    }

    /// <summary>a - b in the given arithmetic.</summary>
    /// <param name="a">The minuend.</param>
    /// <param name="b">The subtrahend.</param>
    /// <param name="arithmetic">How the result is rounded.</param>
    /// <returns>The rounded difference.</returns>
    public static float Subtract(float a, float b, BosGroundArithmetic arithmetic)
    {
        return Add(a, -b, arithmetic);
    }

    /// <summary>a / b in the given arithmetic (b not zero).</summary>
    /// <param name="a">The dividend.</param>
    /// <param name="b">The divisor, not zero.</param>
    /// <param name="arithmetic">How the result is rounded.</param>
    /// <returns>The rounded quotient.</returns>
    public static float Divide(float a, float b, BosGroundArithmetic arithmetic)
    {
        if (arithmetic == BosGroundArithmetic.ToNearest)
        {
            return a / b;
        }

        var nearest = (float)((double)a / b);
        var product = (double)nearest * b;
        if (Math.Abs(product) > Math.Abs((double)a))
        {
            return nearest > 0 ? MathF.BitDecrement(nearest) : MathF.BitIncrement(nearest);
        }

        return nearest;
    }

    /// <summary>a x b rounded toward zero (VU1).</summary>
    /// <param name="a">The first factor.</param>
    /// <param name="b">The second factor.</param>
    /// <returns>The product.</returns>
    public static float MultiplyChop(float a, float b)
    {
        return Multiply(a, b, BosGroundArithmetic.TowardZero);
    }

    /// <summary>a + b rounded toward zero (VU1).</summary>
    /// <param name="a">The first term.</param>
    /// <param name="b">The second term.</param>
    /// <returns>The sum.</returns>
    public static float AddChop(float a, float b)
    {
        return Add(a, b, BosGroundArithmetic.TowardZero);
    }

    /// <summary>a - b rounded toward zero (VU1).</summary>
    /// <param name="a">The minuend.</param>
    /// <param name="b">The subtrahend.</param>
    /// <returns>The difference.</returns>
    public static float SubtractChop(float a, float b)
    {
        return Add(a, -b, BosGroundArithmetic.TowardZero);
    }

    /// <summary>
    ///     The float nearest zero among the floats not beyond the exact value <paramref name="high" /> +
    ///     <paramref name="low" /> (a double and the error-free remainder of the operation that produced it).
    /// </summary>
    private static float TowardZero(double high, double low)
    {
        var nearest = (float)high;
        var excess = (double)nearest - high - low;
        if (high > 0 || (high >= 0 && low > 0))
        {
            return excess > 0 ? MathF.BitDecrement(nearest) : nearest;
        }

        return excess < 0 ? MathF.BitIncrement(nearest) : nearest;
    }
}
