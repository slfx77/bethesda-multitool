using BethesdaMultitool.Core.Formats.Travels.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary><see cref="JavaInt" />: Java's int absolute value and remainder (Java language rules).</summary>
public sealed class JavaIntTests
{
    /// <summary>
    ///     The absolute value keeps the minimum int, as Java's does. Control: a port that calls <c>Math.Abs</c> throws on
    ///     the fourth value. The last assertion checks the base library, not owned code: it documents why
    ///     <c>Math.Abs</c> is not used (a consistency check that no change to this repository can fail).
    /// </summary>
    [Fact]
    public void Abs_KeepsTheMinimumInt()
    {
        Assert.Equal(5, JavaInt.Abs(5));
        Assert.Equal(7, JavaInt.Abs(-7));
        Assert.Equal(0, JavaInt.Abs(0));
        Assert.Equal(int.MinValue, JavaInt.Abs(int.MinValue));
        Assert.Throws<OverflowException>(() => Math.Abs(int.MinValue));
    }

    /// <summary>
    ///     The remainder truncates toward zero and takes the dividend's sign; at the minimum int 2^31 is 2 modulo 3, 0
    ///     modulo 4 and 16 modulo 28 (worked by hand). Control: a floored modulo gives 1 for (-7, 4) and positive
    ///     values at the minimum int.
    /// </summary>
    [Theory]
    [InlineData(-7, 4, -3)]
    [InlineData(7, 4, 3)]
    [InlineData(int.MinValue, 3, -2)]
    [InlineData(int.MinValue, 4, 0)]
    [InlineData(int.MinValue, 28, -16)]
    public void Remainder_TakesTheDividendsSign(int dividend, int divisor, int expected)
    {
        Assert.Equal(expected, JavaInt.Remainder(dividend, divisor));
    }

    /// <summary>A divisor of 0 or less is refused. Control: a helper that forwards to <c>%</c>.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Remainder_RefusesADivisorOfZeroOrLess(int divisor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => JavaInt.Remainder(1, divisor));
    }
}
