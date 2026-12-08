using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     WEATHER-ALIGN-1: the width the record panel's PropertyWidthStrut asks for, holding a swatched value's column at
///     the measured width of the widest value of the row's kind. 165.55 epx stood for the earlier widest value,
///     "R 255, G 255, B 255, A 255", in the Body style at 100 % text size (161.55 epx of glyph advances in Segoe UI
///     Variable at 14 epx, read from the font file, plus the value's right padding of 4; kerning and layout rounding
///     left out: the panel measures the real text, now "RGB(255,255,255) #DDDDDD" (WEATHER-RGB-1), and this rule only
///     bounds it, so any width serves). The text scale reaches this rule through that measurement, not as an argument.
/// </summary>
public sealed class PropertyValueSlotTests
{
    private const double EarlierWidestValue = 165.55;

    /// <summary>
    ///     With room, the column is the widest value's width on every line, not the room (near miss: a column stretched
    ///     to the panel, which would put every swatch at the panel's right edge).
    /// </summary>
    [Theory]
    [InlineData(600.0)]
    [InlineData(1920.0)]
    [InlineData(EarlierWidestValue)]
    public void A_panel_with_room_holds_the_column_at_the_widest_value(double available)
    {
        Assert.Equal(EarlierWidestValue, PropertyValueSlot.Width(available, EarlierWidestValue));
    }

    /// <summary>
    ///     A narrow panel gives the column only its room, so the value wraps in it as it did before and the swatch
    ///     stays beside it (near miss: a fixed column of the widest value's width, which would push the swatch past the
    ///     panel's edge and keep the value from wrapping).
    /// </summary>
    [Theory]
    [InlineData(120.0)]
    [InlineData(40.5)]
    [InlineData(1.0)]
    public void A_narrow_panel_gives_the_column_only_its_room(double available)
    {
        Assert.Equal(available, PropertyValueSlot.Width(available, EarlierWidestValue));
    }

    /// <summary>An unbounded measure (a column with no width limit) takes the widest value's width.</summary>
    [Fact]
    public void An_unbounded_measure_takes_the_widest_value()
    {
        Assert.Equal(EarlierWidestValue, PropertyValueSlot.Width(double.PositiveInfinity, EarlierWidestValue));
    }

    /// <summary>
    ///     A width that is no width asks for nothing, so the column falls back to the value's own width, as with no
    ///     strut: no room, a negative or NaN room, or a measured text of no width, a negative, NaN or infinite one.
    /// </summary>
    [Theory]
    [InlineData(0.0, EarlierWidestValue)]
    [InlineData(-1.0, EarlierWidestValue)]
    [InlineData(double.NaN, EarlierWidestValue)]
    [InlineData(double.NegativeInfinity, EarlierWidestValue)]
    [InlineData(600.0, 0.0)]
    [InlineData(600.0, -3.0)]
    [InlineData(600.0, double.NaN)]
    [InlineData(600.0, double.PositiveInfinity)]
    public void A_width_that_is_no_width_asks_for_nothing(double available, double widest)
    {
        Assert.Equal(0.0, PropertyValueSlot.Width(available, widest));
    }
}
