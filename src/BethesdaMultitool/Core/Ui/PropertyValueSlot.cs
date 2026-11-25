namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The width the record panel holds a swatched value's column at (WEATHER-ALIGN-1): the measured width of the
///     widest text a value of the row's kind can have (EsmPropertyEntry.WidestValue), so that the swatch after the
///     column sits at one place on every line of a list; but never wider than the column's room, so on a narrow panel
///     the column is as wide as the panel lets it be and the value wraps in it, as it did before. The App's
///     PropertyWidthStrut asks this during its measure pass; widths are effective pixels, as the layout gives them.
/// </summary>
internal static class PropertyValueSlot
{
    /// <summary>
    ///     The column's width: <paramref name="widest" /> where <paramref name="available" /> holds it (an unbounded
    ///     measure, positive infinity, always does), else <paramref name="available" />. Zero when either is not a
    ///     usable width (negative, zero or NaN; an infinite <paramref name="widest" />): the column then takes its
    ///     other children's width, as with no slot at all.
    /// </summary>
    internal static double Width(double available, double widest)
    {
        if (!double.IsFinite(widest) || widest <= 0 || double.IsNaN(available) || available <= 0)
        {
            return 0;
        }

        return Math.Min(widest, available);
    }
}
