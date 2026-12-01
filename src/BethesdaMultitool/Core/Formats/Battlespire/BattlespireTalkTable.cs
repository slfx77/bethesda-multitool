namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One stored row of a talk table: its cells by the game's column numbers, a cell that holds a line break kept
///     whole (<see cref="BattlespireTalkTable" />).
/// </summary>
/// <param name="Line">The 1-based line the row starts on.</param>
/// <param name="LastLine">The 1-based line it ends on (a later line when a cell holds a line break).</param>
/// <param name="Start">The row's first byte in the loaded file.</param>
/// <param name="Cells">The cells from column 0, as stored; trailing empty cells dropped.</param>
internal sealed record BattlespireTalkRow(int Line, int LastLine, int Start, IReadOnlyList<string> Cells)
{
    /// <summary>The cell of a column, or empty past the row's last stored cell.</summary>
    /// <param name="column">The column, 0 to 12.</param>
    /// <returns>The cell.</returns>
    public string Cell(int column)
    {
        return column >= 0 && column < Cells.Count ? Cells[column] : string.Empty;
    }
}

/// <summary>
///     A Battlespire talk table (a <c>TXT.BSA</c> entry named <c>XXnT.TXT</c>) as GAME.EXE reads it
///     (docs/formats/battlespire-game-exe-talk-20261201.md section 4): the columns are FIXED NUMBERS counted from each
///     line's first byte, 1 Saycode, 2 NPC SAY, 3 Replycode, 4 to 6 CHECK1 to CHECK3, 7 PC REPLY, 8 GoTo, 9 DO THIS
///     ACTION, 10 SET1. The game never reads the header line, column 0, SET2 (11) or SET3 (12), so GH2T and TF1T,
///     whose headers put Saycode in column 0, are read as every other table (and no level asks for them).
/// </summary>
/// <remarks>
///     <para>
///         <b>Rows (ours, for the Records view).</b> The rows after the header, one per stored spreadsheet row: a line
///         holding only tabs and spaces is none; a line that does not start with a tab, while the row above holds
///         fewer tabs than the header, continues that row's last cell (a cell with a line break). Measured on retail:
///         1,520 lines after the headers, 20 of them continuations in six tables (WR1T 5, KA1T 5, VM1T 3, SK2T 3,
///         SK3T 3, ZN1T 1), so 1,500 rows; a DN1T row with ten tabs is a row (the next line starts with a tab). The
///         game itself has no rows: its column reads cross the line break, its line steps stop at it
///         (<see cref="BattlespireTalkStep" />).
///     </para>
///     <para>
///         <b>Text.</b> Every cell is the loaded text (<see cref="BattlespireTalkText" />: tabs made NUL, 0x92 made a
///         quote, as the game draws it), Windows-1252.
///     </para>
/// </remarks>
internal sealed class BattlespireTalkTable
{
    /// <summary>The last column the game reads (SET1).</summary>
    public const int LastColumnRead = 10;

    /// <summary>
    ///     The column words by number, as 71 of the 76 retail headers store them (the game reads none of them; column 0
    ///     has none).
    /// </summary>
    public static IReadOnlyList<string> ColumnNames { get; } =
    [
        string.Empty, "Saycode", "NPC SAY", "Replycode", "CHECK1", "CHECK2", "CHECK3", "PC REPLY", "GoTo",
        "DO THIS ACTION", "SET1", "SET2", "SET3"
    ];

    private BattlespireTalkTable(BattlespireTalkText text, string title, List<string> header,
        List<BattlespireTalkRow> rows)
    {
        Text = text;
        Title = title;
        Header = header;
        Rows = rows;
    }

    /// <summary>The loaded file.</summary>
    public BattlespireTalkText Text { get; }

    /// <summary>The title as the game draws it (the text after the file's second NUL).</summary>
    public string Title { get; }

    /// <summary>The header line's cells as stored (line 2).</summary>
    public IReadOnlyList<string> Header { get; }

    /// <summary>The rows after the header, in file order.</summary>
    public IReadOnlyList<BattlespireTalkRow> Rows { get; }

    /// <summary>Whether an entry name is a talk table's: three characters, then T, then .TXT (any case).</summary>
    /// <param name="name">The entry's name.</param>
    /// <returns>True for <c>XXnT.TXT</c>.</returns>
    public static bool IsTableName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return IsTalkName(name) && char.ToUpperInvariant(name[3]) == 'T';
    }

    /// <summary>Whether an entry name is a talkcheck file's: three characters, then B, M or F, then .TXT.</summary>
    /// <param name="name">The entry's name.</param>
    /// <returns>True for <c>XXnB.TXT</c>, <c>XXnM.TXT</c>, <c>XXnF.TXT</c>.</returns>
    public static bool IsCheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return IsTalkName(name) && char.ToUpperInvariant(name[3]) is 'B' or 'M' or 'F';
    }

    /// <summary>The table of a talk table entry, or null for any other name.</summary>
    /// <param name="name">The entry's name.</param>
    /// <param name="bytes">The entry's bytes.</param>
    /// <returns>The table, or null.</returns>
    public static BattlespireTalkTable? TryRead(string name, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(bytes);
        if (!IsTableName(name))
        {
            return null;
        }

        var text = new BattlespireTalkText(name, bytes);
        var starts = text.LineStarts;
        var header = starts.Length > 1 ? Cells(text, starts[1], EndOf(text, starts[1])) : new List<string>();
        var headerTabs = Math.Max(header.Count - 1, 0);
        var rows = new List<BattlespireTalkRow>();
        var i = 2;
        while (i < starts.Length)
        {
            var start = starts[i];
            var end = EndOf(text, start);
            if (IsBlank(text, start, end))
            {
                i++;
                continue;
            }

            var tabs = Tabs(text, start, end);
            var last = i;
            while (tabs < headerTabs && last + 1 < starts.Length && text.At(starts[last + 1]) > 0 &&
                   !IsBlank(text, starts[last + 1], EndOf(text, starts[last + 1])))
            {
                last++;
                end = EndOf(text, starts[last]);
                tabs += Tabs(text, starts[last], end);
            }

            var cells = Cells(text, start, end);
            while (cells.Count > 0 && cells[^1].Length == 0)
            {
                cells.RemoveAt(cells.Count - 1);
            }

            rows.Add(new BattlespireTalkRow(i + 1, last + 1, start, cells));
            i = last + 1;
        }

        return new BattlespireTalkTable(text, TitleOf(text), header, rows);
    }

    /// <summary>
    ///     What a click on the row reads when the game offers it as a reply (the row's Replycode, column 3, as the walk
    ///     points at it), or null for a row with no Replycode.
    /// </summary>
    /// <param name="row">One of <see cref="Rows" />.</param>
    /// <returns>The reply, or null.</returns>
    public BattlespireTalkReply? ReplyOf(BattlespireTalkRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Cell(3).Length > 0 && Text.Column(row.Start, 3, 0) is { } column
            ? BattlespireTalkReply.Read(Text, column, 0)
            : null;
    }

    private static bool IsTalkName(string name)
    {
        return name.Length == 8 && name.EndsWith(".TXT", StringComparison.OrdinalIgnoreCase) &&
               name.Take(3).All(char.IsAsciiLetterOrDigit);
    }

    private static string TitleOf(BattlespireTalkText text)
    {
        var p = 0;
        for (var terminators = 0; terminators < 2; terminators++)
        {
            while (text.At(p) > 0)
            {
                p++;
            }

            if (text.At(p) < 0)
            {
                return string.Empty;
            }

            p++;
        }

        return text.Cell(p) ?? string.Empty;
    }

    /// <summary>The offset of the CR ending the line at <paramref name="start" />, or the file's length.</summary>
    private static int EndOf(BattlespireTalkText text, int start)
    {
        var p = start;
        while (text.At(p) >= 0 && text.At(p) != BattlespireTalkText.CarriageReturn)
        {
            p++;
        }

        return p;
    }

    private static bool IsBlank(BattlespireTalkText text, int start, int end)
    {
        for (var p = start; p < end; p++)
        {
            if (text.At(p) is not (BattlespireTalkText.Terminator or 0x20))
            {
                return false;
            }
        }

        return true;
    }

    private static int Tabs(BattlespireTalkText text, int start, int end)
    {
        var count = 0;
        for (var p = start; p < end; p++)
        {
            if (text.At(p) == BattlespireTalkText.Terminator)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>The cells between two offsets, split at each NUL (a former tab); a line break inside one is kept.</summary>
    private static List<string> Cells(BattlespireTalkText text, int start, int end)
    {
        var cells = new List<string>();
        var from = start;
        for (var p = start; p <= end; p++)
        {
            if (p == end || text.At(p) == BattlespireTalkText.Terminator)
            {
                cells.Add(text.Text(from, p));
                from = p + 1;
            }
        }

        return cells;
    }
}
