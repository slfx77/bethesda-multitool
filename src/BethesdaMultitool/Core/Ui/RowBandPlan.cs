namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The banding of the Records and Dialogue tabs' content lists (QUEST-DIALOGUE-UI R2-3, design R2 section 4), one
///     rule: every content list is banded, the first line of each list or section unshaded; in the Fields panel and
///     the Quest view by visible line (<see cref="ByVisibleLine" />), in the conversation by the response number
///     (<see cref="ByNumber" />: even numbers shaded), an opened row's inner lines alternating inside its own frame
///     from the row's own shade; navigation trees are never banded; a code surface and a section header are not
///     lines of the alternation. The band itself is PropertyRowBanding.RowBandOpacity of the primary text color.
/// </summary>
internal static class RowBandPlan
{
    /// <summary>Whether the line at this ordinal of its list or section (0 first) is shaded: every second.</summary>
    internal static bool IsShadedOrdinal(int ordinal) => ordinal % 2 == 1;

    /// <summary>
    ///     The shade of each drawn row of a list banded by visible line: a line takes the next shade, a row of the
    ///     same line the shade of the line before it, a header and a surface none; a header starts its section again
    ///     (its first line unshaded). A row of the same line with no line before it in its section is a line.
    /// </summary>
    internal static bool[] ByVisibleLine(IReadOnlyList<BandLineKind> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var shades = new bool[rows.Count];
        var ordinal = 0;
        bool? current = null;
        for (var i = 0; i < rows.Count; i++)
        {
            switch (rows[i])
            {
                case BandLineKind.Header:
                    ordinal = 0;
                    current = null;
                    break;
                case BandLineKind.Surface:
                    break;
                case BandLineKind.SameLine when current is { } shade:
                    shades[i] = shade;
                    break;
                default:
                    current = IsShadedOrdinal(ordinal);
                    shades[i] = current.Value;
                    ordinal++;
                    break;
            }
        }

        return shades;
    }

    /// <summary>
    ///     A conversation row's shade from the number it shows (1 first: even numbers shaded) and its inner lines'
    ///     (a reply, the end line), alternating inside the row from the row's own shade: the first inner line of an
    ///     unshaded row is shaded, of a shaded row unshaded. Nothing else decides it, so opening, closing or
    ///     recycling a row changes no other row's shade.
    /// </summary>
    internal static RowShades ByNumber(int rowNumber, int innerLineCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(innerLineCount);
        var row = rowNumber % 2 == 0;
        var inner = new bool[innerLineCount];
        for (var k = 0; k < innerLineCount; k++)
        {
            inner[k] = row == (k % 2 == 1);
        }

        return new RowShades(row, inner);
    }
}
