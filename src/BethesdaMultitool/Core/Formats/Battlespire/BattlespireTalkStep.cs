namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>Where a GoTo leads (sub_59bfd 0x59C9B..0x59D4E).</summary>
internal enum BattlespireTalkGoToKind
{
    /// <summary>A Saycode, found in column 1 by prefix compare from the first line.</summary>
    Step,

    /// <summary>A cell starting with "end" (3 letters, any case): the conversation ends.</summary>
    End,

    /// <summary>A cell holding <c>:</c>: a random list of <c>NN-NN: code</c> entries, r = random(1, 100).</summary>
    Random
}

/// <summary>How the game's reply walk for a step ends.</summary>
internal enum BattlespireTalkStepEnd
{
    /// <summary>At a line whose Replycode does not carry the code's characters 3 and 4.</summary>
    Normal,

    /// <summary>
    ///     It reads past the loaded file (above the first line, or after the last): what it finds there is not in the
    ///     file, so whether more replies follow is not known; the replies before it stand.
    /// </summary>
    PastFile,

    /// <summary>
    ///     Never: the line above the Saycode line is empty and its own Replycode matches, so the walk up returns the
    ///     same line forever and the game hangs on its first draw (VERIFY 2.1).
    /// </summary>
    Hang,

    /// <summary>No line's column 1 starts with the code: the find has no end test and walks past the file.</summary>
    Missing
}

/// <summary>One entry of a random GoTo or of a GotoRandom table.</summary>
/// <param name="Low">The range's first number as the game reads it.</param>
/// <param name="High">The range's last number (<c>00</c> reads as 100).</param>
/// <param name="Range">The range as stored ("01-25").</param>
/// <param name="Code">The pointer of the entry's code (in the text that holds the entry).</param>
/// <param name="Chances">How many of the 100 values of r take this entry (the first entry holding r wins).</param>
/// <param name="End">
///     Whether a GoTo list's entry names END: sub_59bfd tests the chosen code for "end" (0x59D36) after the pick stores
///     it (0x59D31), so such an entry ends the conversation. Always false in a GotoRandom table, whose code the start
///     looks up as a Saycode; no retail list holds one.
/// </param>
internal sealed record BattlespireTalkRandomEntry(int Low, int High, string Range, int Code, int Chances, bool End = false);

/// <summary>A reply's GoTo cell as a click reads it (column 8 of the reply's PC REPLY pointer).</summary>
internal sealed class BattlespireTalkGoTo
{
    /// <summary>Where it leads.</summary>
    public required BattlespireTalkGoToKind Kind { get; init; }

    /// <summary>The cell as stored.</summary>
    public required string Cell { get; init; }

    /// <summary>The code pointer of a Step GoTo (into the table); -1 otherwise.</summary>
    public int Code { get; init; } = -1;

    /// <summary>A random list's entries in the order the game tries them.</summary>
    public IReadOnlyList<BattlespireTalkRandomEntry> Entries { get; init; } = [];

    /// <summary>
    ///     The values of r no entry holds: for them the game walks on past the list (no end test). Empty on retail (all 23
    ///     lists cover 1 to 100).
    /// </summary>
    public IReadOnlyList<int> Uncovered { get; init; } = [];

    /// <summary>Reads the GoTo cell at <paramref name="cell" />.</summary>
    /// <param name="text">The table.</param>
    /// <param name="cell">The GoTo cell's pointer.</param>
    /// <returns>The GoTo.</returns>
    public static BattlespireTalkGoTo Read(BattlespireTalkText text, int cell)
    {
        ArgumentNullException.ThrowIfNull(text);
        var stored = text.Cell(cell) ?? string.Empty;
        var bytes = text.CellBytes(cell) ?? [];
        var colon = Array.IndexOf(bytes, (byte)':');
        if (colon >= 0)
        {
            var (entries, uncovered) = RandomList(text, cell + colon - 5, null);
            return new BattlespireTalkGoTo
            {
                Kind = BattlespireTalkGoToKind.Random,
                Cell = stored,
                Entries = entries,
                Uncovered = uncovered
            };
        }

        return text.StartsWith(cell, "end"u8, 3) == true
            ? new BattlespireTalkGoTo { Kind = BattlespireTalkGoToKind.End, Cell = stored }
            : new BattlespireTalkGoTo { Kind = BattlespireTalkGoToKind.Step, Cell = stored, Code = cell };
    }

    /// <summary>
    ///     A random list from its first entry: for each r in 1 to 100 the entries are tried in order (sub_59168: past
    ///     spaces, two characters, <c>strchr('-')</c>, two characters, <c>00</c> as 100, low &lt;= r &lt;= high), each
    ///     entry's code the text after its six characters and spaces. A GoTo list steps to the next entry past the code
    ///     and spaces (<paramref name="nextLine" /> null); a GotoRandom table steps a line (its codes in column 2).
    ///     Entries are read until every r is held or the walk leaves the file.
    /// </summary>
    /// <param name="text">The text holding the list.</param>
    /// <param name="first">The first entry's pointer.</param>
    /// <param name="nextLine">For a table, the scan bound its line steps use; null for a GoTo list.</param>
    /// <returns>The entries and the values of r none holds.</returns>
    internal static (List<BattlespireTalkRandomEntry> Entries, List<int> Uncovered) RandomList(
        BattlespireTalkText text, int first, int? nextLine)
    {
        var entries = new List<BattlespireTalkRandomEntry>();
        var taken = new int[101];
        var open = 100;
        int? q = first;
        while (open > 0 && q is { } entry && entries.Count < 100)
        {
            if (Range(text, entry) is not { } range)
            {
                break;
            }

            int? code = nextLine is { } bound ? text.Column(entry, 2, bound) : text.SkipSpace(entry + 6);
            if (code is null)
            {
                break;
            }

            var chances = 0;
            for (var r = range.Low; r <= Math.Min(range.High, 100); r++)
            {
                if (r >= 1 && taken[r] == 0)
                {
                    taken[r] = entries.Count + 1;
                    chances++;
                    open--;
                }
            }

            var end = nextLine is null && text.StartsWith(code.Value, "end"u8, 3) == true;
            entries.Add(new BattlespireTalkRandomEntry(range.Low, range.High, range.Text, code.Value, chances, end));
            q = nextLine is { } lineBound ? text.NextLine(entry, 1, lineBound) : NextEntry(text, code.Value);
        }

        var uncovered = new List<int>();
        for (var r = 1; r <= 100; r++)
        {
            if (taken[r] == 0)
            {
                uncovered.Add(r);
            }
        }

        return (entries, uncovered);
    }

    /// <summary>sub_59168's reading of a range, or null when it reads past the file or finds no <c>-</c>.</summary>
    private static (int Low, int High, string Text)? Range(BattlespireTalkText text, int pointer)
    {
        if (text.SkipSpace(pointer) is not { } p)
        {
            return null;
        }

        var dash = p;
        while (text.At(dash) is >= 0 and not 0x2D)
        {
            if (text.At(dash) == BattlespireTalkText.Terminator)
            {
                return null;
            }

            dash++;
        }

        if (text.At(dash) < 0 || text.At(dash + 1) < 0 || text.At(dash + 2) < 0)
        {
            return null;
        }

        var low = TwoDigits(text, p);
        var high = TwoDigits(text, dash + 1);
        return (low, high == 0 ? 100 : high, text.Text(p, dash + 3));
    }

    /// <summary>atoi of the two characters copied from <paramref name="pointer" />.</summary>
    private static int TwoDigits(BattlespireTalkText text, int pointer)
    {
        var p = pointer;
        var end = pointer + 2;
        while (p < end && text.At(p) is 0x20 or (>= 0x09 and <= 0x0D))
        {
            p++;
        }

        var value = 0;
        while (p < end && text.At(p) is >= 0x30 and <= 0x39)
        {
            value = (value * 10) + (text.At(p) - 0x30);
            p++;
        }

        return value;
    }

    /// <summary>A GoTo list's next entry: past the code's word, then spaces (0x59CF3..0x59D1A).</summary>
    private static int? NextEntry(BattlespireTalkText text, int code)
    {
        var p = code;
        while (text.At(p) > 0x20)
        {
            p++;
        }

        return text.At(p) < 0 ? null : text.SkipSpace(p);
    }
}

/// <summary>A reply's SET1 as a click reads it (column 10 of its PC REPLY pointer; sub_595ac).</summary>
internal sealed class BattlespireTalkSet
{
    /// <summary>The cell the game reads, as stored (it may hold a line end: the next line's first word is set).</summary>
    public required string Cell { get; init; }

    /// <summary>The 1-based line of the cell's first byte.</summary>
    public required int Line { get; init; }

    /// <summary>The flag the click sets to 1: the cell's first word, one <c>&amp;</c> dropped.</summary>
    public required string Flag { get; init; }

    /// <summary>The flag's hash.</summary>
    public required uint Hash { get; init; }

    /// <summary>The 1-based line the set name stands on (another line than <see cref="Line" /> for a short row).</summary>
    public required int FlagLine { get; init; }

    /// <summary>The further words of the cell that name flags (<c>&amp;B</c> in <c>&amp;A AND &amp;B</c>): never set.</summary>
    public IReadOnlyList<string> Ignored { get; init; } = [];
}

/// <summary>One reply the game offers under a step, and what a click on it does.</summary>
internal sealed class BattlespireTalkReply
{
    /// <summary>What separates the words of a SET1 cell (a space or a line end).</summary>
    private static readonly char[] WordBreaks = [' ', '\r', '\n'];

    /// <summary>The 1-based line of the walk's column-3 pointer.</summary>
    public required int Line { get; init; }

    /// <summary>Column 3 as the walk reads it.</summary>
    public required string Replycode { get; init; }

    /// <summary>CHECK1, CHECK2 and CHECK3 (columns 4 to 6); the reply is shown when all three read true.</summary>
    public required IReadOnlyList<BattlespireTalkCheck> Checks { get; init; }

    /// <summary>PC REPLY, column 7: the button's text.</summary>
    public required string Text { get; init; }

    /// <summary>The 1-based line of PC REPLY's first byte.</summary>
    public required int TextLine { get; init; }

    /// <summary>The flag a click sets, or null when the SET1 cell the game reads is empty.</summary>
    public BattlespireTalkSet? Set { get; init; }

    /// <summary>Whether reading SET1 left the file (ZZ1T's last line ends before its column 10).</summary>
    public bool SetPastFile { get; init; }

    /// <summary>The action a click runs.</summary>
    public required BattlespireTalkAction Action { get; init; }

    /// <summary>Where a click leads.</summary>
    public required BattlespireTalkGoTo GoTo { get; init; }

    /// <summary>SET2 and SET3 as stored on the reply's own line, when not empty: the game never reads them.</summary>
    public IReadOnlyList<string> Unread { get; init; } = [];

    /// <summary>Reads the reply whose walk pointer (column 3) is <paramref name="pointer" />.</summary>
    /// <param name="text">The table.</param>
    /// <param name="pointer">The column-3 pointer.</param>
    /// <param name="bound">The scan bound (the table's start).</param>
    /// <returns>The reply, or null when the cells it needs lie past the file.</returns>
    public static BattlespireTalkReply? Read(BattlespireTalkText text, int pointer, int bound)
    {
        ArgumentNullException.ThrowIfNull(text);
        var checks = new List<BattlespireTalkCheck>(3);
        for (var column = 4; column <= 6; column++)
        {
            if (text.Column(pointer, column, bound) is not { } cell)
            {
                return null;
            }

            checks.Add(BattlespireTalkCheck.Read(text, cell));
        }

        if (text.Column(pointer, 7, bound) is not { } reply || text.Column(reply, 8, bound) is not { } goTo)
        {
            return null;
        }

        var set = text.Column(reply, 10, bound);
        BattlespireTalkSet? flag = null;
        if (set is { } setCell && text.At(setCell) > 0 && text.FlagAt(setCell) is { } named)
        {
            var namePointer = text.SkipSpace(setCell) ?? setCell;
            flag = new BattlespireTalkSet
            {
                Cell = text.Cell(setCell) ?? string.Empty,
                Line = text.LineOf(setCell),
                Flag = named.Name,
                Hash = named.Hash,
                FlagLine = text.LineOf(namePointer),
                Ignored = IgnoredNames(text.Cell(setCell) ?? string.Empty)
            };
        }

        return new BattlespireTalkReply
        {
            Line = text.LineOf(pointer),
            Replycode = text.Cell(pointer) ?? string.Empty,
            Checks = checks,
            Text = text.Cell(reply) ?? string.Empty,
            TextLine = text.LineOf(reply),
            Set = flag,
            SetPastFile = set is null || (text.At(set.Value) > 0 && text.FlagAt(set.Value) is null),
            Action = set is { } setPointer
                ? BattlespireTalkAction.Read(text, setPointer, bound)
                : BattlespireTalkAction.PastFile,
            GoTo = BattlespireTalkGoTo.Read(text, goTo),
            Unread = UnreadCells(text, pointer, bound)
        };
    }

    /// <summary>The <c>&amp;</c> words of a SET1 cell after its first word, which the game never sets.</summary>
    private static List<string> IgnoredNames(string cell)
    {
        var words = cell.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries);
        return [.. words.Skip(1).Where(static word => word.StartsWith('&')).Select(static word => word[1..])];
    }

    /// <summary>SET2 and SET3 (columns 11 and 12) when they stand on the reply's own line and are not empty.</summary>
    private static List<string> UnreadCells(BattlespireTalkText text, int pointer, int bound)
    {
        var cells = new List<string>();
        var line = text.LineOf(pointer);
        for (var column = 11; column <= 12; column++)
        {
            if (text.Column(pointer, column, bound) is { } cell && text.LineOf(cell) == line &&
                text.Cell(cell) is { Length: > 0 } value && !value.Contains('\r'))
            {
                cells.Add(value);
            }
        }

        return cells;
    }
}

/// <summary>
///     One step of a conversation as the game draws it (sub_5922c 0x5922C..0x5944D): the line the code finds in column
///     1, its NPC line, its voice, and the replies the game offers: the contiguous run of lines around it whose column 3
///     carries, at characters 3 and 4, the code's characters 3 and 4 (case-sensitive bytes; the prefix and the last
///     character are not compared), found by walking up by line steps while the line above matches, then down while each
///     line matches. The line steps stop at CRs and the column reads do not, which is where the game parts from the
///     spreadsheet's rows: a reply whose cell holds a line break ends the walk at it, a line above that is empty hangs
///     the game, a walk past the last line reads past the file.
/// </summary>
internal sealed class BattlespireTalkStep
{
    /// <summary>The two codes the game never voices (0x59314..0x59344; the 1997 CD's executable knows only the first).</summary>
    public static IReadOnlyList<string> SilentCodes { get; } = ["jm1a11", "jm1a21"];

    /// <summary>The step's key: the code's word upper-cased, then its characters 3 and 4 as stored.</summary>
    public required string Key { get; init; }

    /// <summary>The code as the find copies it (up to a byte at or below 0x20, quotes dropped).</summary>
    public required string Code { get; init; }

    /// <summary>How the reply walk ends.</summary>
    public required BattlespireTalkStepEnd End { get; init; }

    /// <summary>The 1-based line the code finds; 0 when it finds none.</summary>
    public int Line { get; init; }

    /// <summary>The found line's column 1 (its Saycode) as stored.</summary>
    public string Saycode { get; init; } = string.Empty;

    /// <summary>The NPC line (column 2) as stored, line breaks kept.</summary>
    public string NpcLine { get; init; } = string.Empty;

    /// <summary>Whether the NPC line opens with <c>[[</c>: narration, drawn with no voice.</summary>
    public bool Narration { get; init; }

    /// <summary>The voice the game plays from WAVES.BSA (<c>&lt;code&gt;.WAV</c>), or null for none.</summary>
    public string? Voice { get; init; }

    /// <summary>The replies in the order the game offers them (before a hang: none).</summary>
    public IReadOnlyList<BattlespireTalkReply> Replies { get; init; } = [];

    /// <summary>The key of a step from its code's word and its characters 3 and 4.</summary>
    /// <param name="word">The word the find copies.</param>
    /// <param name="third">The code's byte 3 (-1 past the file).</param>
    /// <param name="fourth">The code's byte 4.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(byte[] word, int third, int fourth)
    {
        ArgumentNullException.ThrowIfNull(word);
        return System.Text.Encoding.Latin1.GetString(word).ToUpperInvariant() + "|" +
               third.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
               fourth.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Draws the step a code opens: the code at <paramref name="code" /> in <paramref name="source" />.</summary>
    /// <param name="table">The talk table.</param>
    /// <param name="source">The text holding the code (the talkcheck file for a start, else the table).</param>
    /// <param name="code">The code's pointer.</param>
    /// <returns>The step.</returns>
    public static BattlespireTalkStep Read(BattlespireTalkText table, BattlespireTalkText source, int code)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(source);
        var word = source.WordAt(code) ?? [];
        var third = source.At(code + 3);
        var fourth = source.At(code + 4);
        var key = KeyOf(word, third, fourth);
        var codeText = System.Text.Encoding.Latin1.GetString(word);
        if (table.Find(0, 1, word) is not { } found)
        {
            return new BattlespireTalkStep { Key = key, Code = codeText, End = BattlespireTalkStepEnd.Missing };
        }

        var npc = table.Column(found, 2, 0);
        var npcLine = npc is { } npcCell ? table.Cell(npcCell) ?? string.Empty : string.Empty;
        var narration = npc is { } opening && table.StartsWith(opening, "[["u8, 2) == true;
        var silent = SilentCodes.Any(silentCode =>
            source.StartsWith(code, BattlespireTalkText.Bytes(silentCode), silentCode.Length) == true);
        var replies = new List<BattlespireTalkReply>();
        var end = Walk(table, found, third, fourth, replies);
        return new BattlespireTalkStep
        {
            Key = key,
            Code = codeText,
            End = end,
            Line = table.LineOf(found),
            Saycode = table.Cell(found) ?? string.Empty,
            NpcLine = npcLine,
            Narration = narration,
            Voice = narration || silent || word.Length == 0 ? null : codeText + ".WAV",
            Replies = replies
        };
    }

    /// <summary>0x59361..0x59409: the walk up, then down, each matching line's reply read.</summary>
    private static BattlespireTalkStepEnd Walk(BattlespireTalkText table, int found, int third, int fourth,
        List<BattlespireTalkReply> replies)
    {
        if (table.Column(found, 3, 0) is not { } down || table.PreviousLine(found, 3, 0) is not { } up)
        {
            return BattlespireTalkStepEnd.PastFile;
        }

        while (Carries(table, up, third, fourth) is { } matches)
        {
            if (!matches)
            {
                while (Carries(table, down, third, fourth) is { } shown)
                {
                    if (!shown)
                    {
                        return BattlespireTalkStepEnd.Normal;
                    }

                    if (BattlespireTalkReply.Read(table, down, 0) is not { } reply)
                    {
                        return BattlespireTalkStepEnd.PastFile;
                    }

                    replies.Add(reply);
                    if (table.NextLine(down, 3, 0) is not { } next)
                    {
                        return BattlespireTalkStepEnd.PastFile;
                    }

                    down = next;
                }

                return BattlespireTalkStepEnd.PastFile;
            }

            down = up;
            if (table.PreviousLine(up, 3, 0) is not { } above)
            {
                return BattlespireTalkStepEnd.PastFile;
            }

            if (above == up)
            {
                return BattlespireTalkStepEnd.Hang;
            }

            up = above;
        }

        return BattlespireTalkStepEnd.PastFile;
    }

    /// <summary>Whether the column-3 pointer's bytes 3 and 4 are the code's; null when they lie past the file.</summary>
    private static bool? Carries(BattlespireTalkText table, int pointer, int third, int fourth)
    {
        var a = table.At(pointer + 3);
        var b = table.At(pointer + 4);
        if (a < 0 || b < 0)
        {
            return null;
        }

        return a == third && b == fourth;
    }
}
