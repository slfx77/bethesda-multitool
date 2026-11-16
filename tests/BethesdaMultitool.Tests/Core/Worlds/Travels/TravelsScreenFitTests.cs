using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The whole scale of the Faithful view's picture (<see cref="TravelsScreenPlaces.Fit" />): the largest at which
///     the 176 x 156 view area fits both the width and the height in device pixels, 1 to 16.
/// </summary>
public sealed class TravelsScreenFitTests
{
    /// <summary>
    ///     Worked by hand: (1000, 700) at 1.0: across floor(5.68) = 5, down floor(4.49) = 4, so 4; at 1.5: 1500 / 176 =
    ///     8.52 and 1050 / 156 = 6.73, so 6; (352, 312): both exactly 2; (351.9, 312): across 1.9994, so 1; (176, 155.9):
    ///     down 0.999, clamped to 1; (5000, 5000): 28 and 32, capped at 16; a width, height or scale that is not finite
    ///     or not positive: 1. Control: the width-only rule (<see cref="TravelsScreenPlaces.Factor" />) gives 5 for the
    ///     first row, checked below.
    /// </summary>
    /// <param name="width">The available width in device-independent pixels.</param>
    /// <param name="height">The available height in device-independent pixels.</param>
    /// <param name="scale">The device pixels per device-independent pixel.</param>
    /// <param name="expected">The whole scale.</param>
    [Theory]
    [InlineData(1000.0, 700.0, 1.0, 4)]
    [InlineData(1000.0, 700.0, 1.5, 6)]
    [InlineData(352.0, 312.0, 1.0, 2)]
    [InlineData(351.9, 312.0, 1.0, 1)]
    [InlineData(176.0, 155.9, 1.0, 1)]
    [InlineData(5000.0, 5000.0, 1.0, 16)]
    [InlineData(double.NaN, 700.0, 1.0, 1)]
    [InlineData(double.PositiveInfinity, 700.0, 1.0, 1)]
    [InlineData(1000.0, 0.0, 1.0, 1)]
    [InlineData(1000.0, 700.0, 0.0, 1)]
    [InlineData(-1000.0, 700.0, 1.0, 1)]
    public void Fit_IsTheLargestWholeScaleOfBothSides(double width, double height, double scale, int expected)
    {
        Assert.Equal(expected, TravelsScreenPlaces.Fit(width, height, scale));
    }

    /// <summary>
    ///     The control of the theory above: for (1000, 700) the width alone gives 5, one more than the height allows,
    ///     so a Fit that ignored the height would fail the first case.
    /// </summary>
    [Fact]
    public void Fit_IsNotTheWidthAlone()
    {
        Assert.Equal(5, TravelsScreenPlaces.Factor(1000, 1.0));
        Assert.Equal(4, TravelsScreenPlaces.Fit(1000, 700, 1.0));
    }
}
