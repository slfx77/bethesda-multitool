namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     One item of a section for banding: whether it is a row of its own (a heading's list is not), and how many of
///     its inner rows show now (0 when folded).
/// </summary>
internal readonly record struct BandItem(bool HasOwnRow, int VisibleInnerRows);

/// <summary>
///     Where an item falls: whether its own row is shaded, and the ordinal of its first inner row (inner row k is
///     shaded when <see cref="PropertyRowBanding.IsShaded" /> of FirstInnerOrdinal + k).
/// </summary>
internal readonly record struct RowBand(bool OwnRowShaded, int FirstInnerOrdinal);

/// <summary>
///     The record panel's banding (ours): shading alternates over the rows a reader sees in a section, top to bottom,
///     inner rows of an open list included; the first row under a heading is unshaded (as before); the plan is made
///     again when a list opens or closes, so two neighbors never share a shade.
/// </summary>
internal static class PropertyRowBanding
{
    /// <summary>A shaded row's band: the primary text color at this opacity over the card.</summary>
    internal const double RowBandOpacity = 0.05;

    /// <summary>A section heading's band: the primary text color at this opacity over the card.</summary>
    internal const double SectionHeaderOpacity = 0.12;

    /// <summary>
    ///     Whether the row at this ordinal of its section (0 first) is shaded: every second row, the one rule of the
    ///     Records and Dialogue tabs' content lists (RowBandPlan, R2-3).
    /// </summary>
    internal static bool IsShaded(int ordinal) => RowBandPlan.IsShadedOrdinal(ordinal);

    /// <summary>The bands of a section's items, in order.</summary>
    internal static IReadOnlyList<RowBand> Plan(IReadOnlyList<BandItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var plan = new RowBand[items.Count];
        var ordinal = 0;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            ArgumentOutOfRangeException.ThrowIfNegative(item.VisibleInnerRows);
            var ownShaded = item.HasOwnRow && IsShaded(ordinal);
            if (item.HasOwnRow)
            {
                ordinal++;
            }

            plan[i] = new RowBand(ownShaded, ordinal);
            ordinal += item.VisibleInnerRows;
        }

        return plan;
    }
}
