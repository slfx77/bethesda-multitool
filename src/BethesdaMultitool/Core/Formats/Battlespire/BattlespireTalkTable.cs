namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One row of a talk table: its cells by column position, as stored (<see cref="BattlespireTalkTable" />).
/// </summary>
/// <param name="Line">The 1-based line of the entry the row was read from.</param>
/// <param name="Cells">The row's cells, each trimmed, at their column positions; trailing empty cells dropped.</param>
internal sealed record BattlespireTalkRow(int Line, IReadOnlyList<string> Cells)
{
    /// <summary>The cell at a 0-based column position, or empty past the row's last stored cell.</summary>
    /// <param name="column">The 0-based column position.</param>
    /// <returns>The cell.</returns>
    public string Cell(int column)
    {
        return column >= 0 && column < Cells.Count ? Cells[column] : string.Empty;
    }
}

/// <summary>
///     A Battlespire talk table: one <c>TXT.BSA</c> entry exported from a designer's spreadsheet (the title line names
///     it, "file SR3T.xls"), a header line of column names, then the rows. This reads the STORED cells only: what a
///     Saycode, a CHECK, a GoTo, an action or a SET does is GAME.EXE's, whose talk-table reader (the strings
///     "talktable", "talkcheck" and "GotoRandom" near 0x103D13 in the CD's GAME.EXE) is not read yet, so every rule
///     below is ours, measured on the retail file.
/// </summary>
/// <remarks>
///     <para>
///         <b>Grammar (ours).</b> Lines split at '\n' with any '\r' removed; cells split at EACH tab, so an empty cell
///         keeps its column, and each cell is trimmed of white space. The header is the first line holding the cells
///         <c>Saycode</c> and <c>GoTo</c>; its cells name the columns by position (a cell left empty names none). The
///         lines before it are the title. Every later line with a non-empty cell is a row; empty lines between rows are
///         skipped, and the table runs to the end of the entry.
///     </para>
///     <para>
///         <b>Measured</b> on the Steam and the 1997 CD TXT.BSA (byte-identical; tools/bs_talk.py of package
///         BS-RECORD-VIEWS, 2026-11-30): 76 entries hold a header, each exactly one, always on line 2 (index 1), so one
///         entry is one table; 1,520 rows, 947 with a Saycode (911 distinct), 1,385 with a PC REPLY. 71 headers read
///         <c>Saycode, NPC SAY, Replycode, CHECK1, CHECK2, CHECK3, PC REPLY, GoTo, DO THIS ACTION, SET1, SET2,
///         SET3</c>; three write <c>response CHECK1</c>, one <c>ReplyCode</c>, and SA1T.TXT leaves the Replycode column
///         unnamed (its codes stand there under an empty header cell). 42 cells stand under no named column (verse
///         lines in column 1, SA1T's codes), 87 empty lines fall between two rows (the November 30 stock-take's rough
///         parse, which read the archive as one text and ended a table at its first line without a tab, found 48
///         tables), 37 cells open with a double quote, and no cell spans two lines (one line opens a quote it never
///         closes). <c>Saycode</c> stands in the second column on 74 headers and in the
///         first on 2 (GH2T.TXT and TF1T.TXT), so a column is its header cell's position, never a fixed index. Title
///         lines hold 2 to 4 non-empty cells.
///     </para>
///     <para>
///         <b>Provisional.</b> This reader came before the read of GAME.EXE's own (BS-TALK-READ) so that the record
///         views could show the stored cells; nothing here is confirmed by the game. BS-TALK-VIEW checks the grammar
///         above (each tab a cell, cells trimmed, the header found by its two words, empty lines skipped, the table
///         running to the end of the entry) against that read and changes it there, before a conversation is built on
///         it.
///     </para>
/// </remarks>
internal sealed class BattlespireTalkTable
{
    /// <summary>The header cell that opens a talk table's speaker column.</summary>
    public const string SaycodeColumn = "Saycode";

    /// <summary>The header cell of the column naming where a reply leads.</summary>
    public const string GoToColumn = "GoTo";

    private BattlespireTalkTable(IReadOnlyList<string> title, int headerLine, IReadOnlyList<string> columns,
        IReadOnlyList<BattlespireTalkRow> rows)
    {
        Title = title;
        HeaderLine = headerLine;
        Columns = columns;
        Rows = rows;
    }

    /// <summary>
    ///     The non-empty cells of the lines before the header, in order ("Seducer Oathkin", "file SR3T.xls").
    /// </summary>
    public IReadOnlyList<string> Title { get; }

    /// <summary>The 1-based line of the header.</summary>
    public int HeaderLine { get; }

    /// <summary>The header's cells by column position, each trimmed; an empty one names no column.</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>The rows in file order.</summary>
    public IReadOnlyList<BattlespireTalkRow> Rows { get; }

    /// <summary>
    ///     The 0-based position of the first column the header names <paramref name="name" /> (ordinal), or -1.
    /// </summary>
    /// <param name="name">A header word as stored.</param>
    /// <returns>The position, or -1.</returns>
    public int ColumnOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        for (var i = 0; i < Columns.Count; i++)
        {
            if (string.Equals(Columns[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The table an entry's text holds, or null when no line is a talk-table header.</summary>
    /// <param name="text">The entry's text.</param>
    /// <returns>The table, or null.</returns>
    public static BattlespireTalkTable? TryParse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Split('\n');
        var header = Array.FindIndex(lines, static line => IsHeader(CellsOf(line)));
        if (header < 0)
        {
            return null;
        }

        var columns = CellsOf(lines[header]);
        var title = new List<string>();
        for (var i = 0; i < header; i++)
        {
            title.AddRange(CellsOf(lines[i]).Where(static cell => cell.Length > 0));
        }

        var rows = new List<BattlespireTalkRow>();
        for (var i = header + 1; i < lines.Length; i++)
        {
            var cells = CellsOf(lines[i]);
            var last = cells.Count - 1;
            while (last >= 0 && cells[last].Length == 0)
            {
                last--;
            }

            if (last >= 0)
            {
                rows.Add(new BattlespireTalkRow(i + 1, cells.Take(last + 1).ToList()));
            }
        }

        return new BattlespireTalkTable(title, header + 1, columns, rows);
    }

    /// <summary>Whether a line's cells are a header: they hold <c>Saycode</c> and <c>GoTo</c> (ordinal).</summary>
    private static bool IsHeader(List<string> cells)
    {
        return cells.Contains(SaycodeColumn, StringComparer.Ordinal) &&
               cells.Contains(GoToColumn, StringComparer.Ordinal);
    }

    /// <summary>A line's cells: split at each tab, '\r' removed, each trimmed of white space.</summary>
    private static List<string> CellsOf(string line)
    {
        return line.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\t')
            .Select(static cell => cell.Trim())
            .ToList();
    }
}
