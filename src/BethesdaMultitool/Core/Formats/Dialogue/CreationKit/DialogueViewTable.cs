namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

/// <summary>An authored table; widths are serialized values, not normalized proportions.</summary>
/// <remarks>The observed Diagram 12 profile uses row-major cells, including empty covered cells.
/// Unknown style values remain available here and in OriginalXml; this is not a full MindFusion renderer.</remarks>
public sealed record DialogueViewTable(string Caption, double CaptionHeight, IReadOnlyList<double> RowHeights,
    IReadOnlyList<DialogueViewColumn> Columns, IReadOnlyList<DialogueViewCell> Cells,
    DialogueViewTextStyle CaptionStyle, DialogueViewFont Font, bool StyledText,
    IReadOnlyList<string> UninterpretedStyles)
{
    /// <summary>Admits only the observed fixed-layout profile; unknown column/collapse/scroll rules stay inspectable.</summary>
    public bool SupportsNativeLayout(DialogueViewBounds bounds)
        => Columns.All(column => column.Style == "0") &&
           Columns.Take(Columns.Count - 1).Sum(column => column.Width) <= bounds.Width &&
           !UninterpretedStyles.Any(style => style.StartsWith("DiagramVersion=", StringComparison.Ordinal)) &&
           !UninterpretedStyles.Contains("RowHeaderOrCollapse", StringComparer.Ordinal) &&
           !UninterpretedStyles.Contains("TableScrolling", StringComparer.Ordinal) &&
           CaptionHeight <= bounds.Height && RowHeights.Sum() <= bounds.Height - CaptionHeight;

    /// <summary>Places cells in authored units. The final column fills the remaining table width.</summary>
    /// <remarks>MindFusion documents rightmost-fill, not proportional rescaling of saved column widths.
    /// Covered cells remain retained but have no second drawing rectangle.</remarks>
    public IReadOnlyList<DialogueViewCellPlacement> PlaceCells(double width)
    {
        if (!double.IsFinite(width) || width < 0 || !double.IsFinite(CaptionHeight) || CaptionHeight < 0)
        {
            throw new InvalidDataException("Invalid table width or caption height.");
        }
        if (Columns.Count == 0 || RowHeights.Count == 0 || (long)Columns.Count * RowHeights.Count != Cells.Count || Cells.Count > 4096)
        {
            throw new InvalidDataException("Invalid table grid.");
        }
        var xs = new double[Columns.Count + 1];
        for (var column = 0; column < Columns.Count - 1; column++)
        {
            if (!double.IsFinite(Columns[column].Width) || Columns[column].Width < 0) { throw new InvalidDataException("Invalid table column."); }
            xs[column + 1] = xs[column] + Columns[column].Width;
            if (!double.IsFinite(xs[column + 1]) || xs[column + 1] > width)
            {
                throw new InvalidDataException("Table columns exceed the authored width.");
            }
        }
        xs[^1] = width;
        var ys = new double[RowHeights.Count + 1];
        ys[0] = CaptionHeight;
        for (var row = 0; row < RowHeights.Count; row++)
        {
            if (!double.IsFinite(RowHeights[row]) || RowHeights[row] < 0) { throw new InvalidDataException("Invalid table row."); }
            ys[row + 1] = ys[row] + RowHeights[row];
            if (!double.IsFinite(ys[row + 1])) { throw new InvalidDataException("Table rows exceed finite geometry."); }
        }
        var covered = new bool[Cells.Count];
        var result = new List<DialogueViewCellPlacement>();
        for (var index = 0; index < Cells.Count; index++)
        {
            var cell = Cells[index];
            if (covered[index])
            {
                if (cell.Text.Length != 0 || cell.RowSpan != 1 || cell.ColumnSpan != 1)
                {
                    throw new InvalidDataException("A covered table cell contains independent content or spans.");
                }
                continue;
            }
            var row = index / Columns.Count;
            var column = index % Columns.Count;
            if (cell.RowSpan <= 0 || cell.RowSpan > RowHeights.Count - row || cell.ColumnSpan <= 0 || cell.ColumnSpan > Columns.Count - column)
            {
                throw new InvalidDataException("Invalid table cell span.");
            }
            for (var r = row; r < row + cell.RowSpan; r++)
            {
                for (var c = column; c < column + cell.ColumnSpan; c++)
                {
                    var occupied = r * Columns.Count + c;
                    if (covered[occupied]) { throw new InvalidDataException("Table cell spans overlap."); }
                    covered[occupied] = true;
                }
            }
            result.Add(new DialogueViewCellPlacement(index, row, column, cell.RowSpan, cell.ColumnSpan,
                new DialogueViewBounds(xs[column], ys[row], xs[column + cell.ColumnSpan] - xs[column],
                    ys[row + cell.RowSpan] - ys[row])));
        }
        return result;
    }
}

/// <summary>A saved column width and its uninterpreted legacy style value.</summary>
public sealed record DialogueViewColumn(double Width, string Style);

/// <summary>A cell at its original flat ordinal, including covered empty cells.</summary>
public sealed record DialogueViewCell(string Text, int RowSpan, int ColumnSpan, DialogueViewTextStyle Style);

/// <summary>Authored text alignment, optional ARGB colors and the uninterpreted format flags.</summary>
public sealed record DialogueViewTextStyle(int Alignment, int LineAlignment, uint? Foreground, uint? Background, string Format);

/// <summary>The inherited authored font. Unit is retained rather than silently converted.</summary>
public sealed record DialogueViewFont(string Name, double Size, bool Bold, bool Italic, bool Underline, string Unit)
{
    /// <summary>The explicit authored strikeout flag; absent flags retain the legacy unstruck default.</summary>
    public bool Strikeout { get; init; }
}

/// <summary>A visible cell rectangle in the node's original coordinate system.</summary>
public sealed record DialogueViewCellPlacement(int Index, int Row, int Column, int RowSpan, int ColumnSpan, DialogueViewBounds Bounds);
