namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>Which part of the talkcheck file a start comes from.</summary>
internal enum BattlespireTalkStartKind
{
    /// <summary>A line after <c>talkcheck</c>: the first whose condition reads true chooses.</summary>
    Talkcheck,

    /// <summary>A row after <c>talktable</c> (First, Second, Third, Fourth +), taken by the talker kind's counter.</summary>
    TalkTable,

    /// <summary>A range row under <c>random</c>, taken when a talktable row reads GotoRandom.</summary>
    Random
}

/// <summary>What the game does with a start's code.</summary>
internal enum BattlespireTalkStartOutcome
{
    /// <summary>The conversation screen opens on the step.</summary>
    Conversation,

    /// <summary>The NPC line opens with <c>[</c>: the game shows it as one status message and opens no conversation.</summary>
    StatusLine,

    /// <summary>No line of the table holds the code: the find walks past the file (VM3B's 11-20 row, VM3A22).</summary>
    Missing
}

/// <summary>One way a conversation can start, in the game's order.</summary>
internal sealed record BattlespireTalkStart
{
    /// <summary>Where it comes from.</summary>
    public required BattlespireTalkStartKind Kind { get; init; }

    /// <summary>
    ///     A talkcheck line's place (1 on), a talktable row's counter value (0 First, 1 Second, 2 Third, 3 Fourth +), or
    ///     the counter value of the talktable row whose GotoRandom led to a random row.
    /// </summary>
    public required int Order { get; init; }

    /// <summary>
    ///     A talkcheck line's condition cell, a talktable row's column 1 ("First"), or a random row's range ("01-10"), as
    ///     stored.
    /// </summary>
    public required string Label { get; init; }

    /// <summary>The 1-based line in the talkcheck file.</summary>
    public required int Line { get; init; }

    /// <summary>A talkcheck line's condition (column 1); null for the other kinds.</summary>
    public BattlespireTalkCheck? Condition { get; init; }

    /// <summary>A random row's range and chances; null for the other kinds.</summary>
    public BattlespireTalkRandomEntry? Range { get; init; }

    /// <summary>The code as the find copies it.</summary>
    public required string Code { get; init; }

    /// <summary>What the game does with it.</summary>
    public required BattlespireTalkStartOutcome Outcome { get; init; }

    /// <summary>The line the column-1 lookup found in the talk table, or zero when no line matched.</summary>
    public int TableLine { get; init; }

    /// <summary>The status message a StatusLine start shows (the brackets removed as the game removes them).</summary>
    public string? Status { get; init; }

    /// <summary>The key of the step a Conversation start opens; null for the others.</summary>
    public string? Step { get; init; }
}

/// <summary>
///     The two files a talker's prefix opens (0x585C5..0x58644): a FindFirst/FindNext walk of TXT.BSA's directory in
///     directory order for <c>&lt;prefix&gt;*.txt</c> (both upper-cased, <c>*</c> matched without backtracking); a
///     name whose fourth character is the player's sex letter (M, F) or B is the talkcheck file, T the table, and a later
///     match overwrites an earlier one. So ZN1B, after ZN1F and ZN1M in the directory, is read for both sexes.
/// </summary>
/// <param name="Check">The talkcheck file's name, or null.</param>
/// <param name="Table">The table's name, or null.</param>
internal sealed record BattlespireTalkFiles(string? Check, string? Table)
{
    /// <summary>The files the game opens for a prefix and a sex letter.</summary>
    /// <param name="names">TXT.BSA's entry names in directory order.</param>
    /// <param name="prefix">The talker's prefix as stored (any case; an empty one matches every .TXT).</param>
    /// <param name="sex">'M' or 'F'.</param>
    /// <returns>The files.</returns>
    public static BattlespireTalkFiles Choose(IReadOnlyList<string> names, string prefix, char sex)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(prefix);
        var pattern = prefix.ToUpperInvariant() + "*.TXT";
        string? check = null;
        string? table = null;
        foreach (var name in names)
        {
            var upper = name.ToUpperInvariant();
            if (!Matches(pattern, upper) || upper.Length < 4)
            {
                continue;
            }

            if (upper[3] == sex || upper[3] == 'B')
            {
                check = name;
            }
            else if (upper[3] == 'T')
            {
                table = name;
            }
        }

        return new BattlespireTalkFiles(check, table);
    }

    /// <summary>sub_2e30c's match: <c>*</c> takes the name up to the pattern's next character, never backtracking.</summary>
    private static bool Matches(string pattern, string name)
    {
        var i = 0;
        var j = 0;
        while (i < pattern.Length)
        {
            if (pattern[i] == '*')
            {
                i++;
                if (i == pattern.Length)
                {
                    return true;
                }

                while (j < name.Length && name[j] != pattern[i])
                {
                    j++;
                }

                if (j == name.Length)
                {
                    return false;
                }
            }
            else if (j < name.Length && pattern[i] == name[j])
            {
                i++;
                j++;
            }
            else
            {
                return false;
            }
        }

        return j == name.Length;
    }
}

/// <summary>
///     One conversation: a talkcheck file and a table as GAME.EXE reads them for one talker (sections 5 and 6 of
///     docs/formats/battlespire-game-exe-talk-20261201.md). Its starts in the game's order: the talkcheck lines (the
///     first that reads true chooses; the walk stops at the first line whose column 1 is empty), the talktable rows
///     (skipped as many as the talker kind's counter, 0 for a talker that is no monster), and for a row reading
///     GotoRandom its range rows (found from the GotoRandom cell itself, two lines past the "random" line). Its steps:
///     every step a start or a reply's GoTo reaches, each drawn once per code (<see cref="BattlespireTalkStep" />), in
///     the order a breadth-first walk from the starts meets them. Nothing is decided that needs game state: every start
///     and reply is listed with its condition.
/// </summary>
internal sealed class BattlespireTalkConversation
{
    private readonly Dictionary<string, BattlespireTalkStep> _byKey;

    private BattlespireTalkConversation(string checkName, string tableName, string title,
        List<string> declared, List<BattlespireTalkStart> starts, List<BattlespireTalkStep> steps,
        bool talkcheckMissing)
    {
        CheckName = checkName;
        TableName = tableName;
        Title = title;
        Declared = declared;
        Starts = starts;
        Steps = steps;
        TalkcheckMissing = talkcheckMissing;
        _byKey = steps.ToDictionary(static step => step.Key, StringComparer.Ordinal);
    }

    /// <summary>The talkcheck file's name.</summary>
    public string CheckName { get; }

    /// <summary>The table's name.</summary>
    public string TableName { get; }

    /// <summary>
    ///     The talker's title as the game draws it at (0x50, 0x50): the table's text after its second NUL (column 2 of
    ///     the first line, 0x589A0..0x589E1); empty when that cell is.
    /// </summary>
    public string Title { get; }

    /// <summary>
    ///     The names the talkcheck lines declare (sub_58b17): each becomes local to the talker when no global flag of its
    ///     hash exists at the talker's first conversation, value 0.
    /// </summary>
    public IReadOnlyList<string> Declared { get; }

    /// <summary>The starts in the game's order.</summary>
    public IReadOnlyList<BattlespireTalkStart> Starts { get; }

    /// <summary>The steps the starts and GoTos reach, in the order the walk meets them.</summary>
    public IReadOnlyList<BattlespireTalkStep> Steps { get; }

    /// <summary>Whether the talkcheck file holds no "talkcheck" line (the game's find would walk past it).</summary>
    public bool TalkcheckMissing { get; }

    /// <summary>The step of a key, or null.</summary>
    /// <param name="key">A step key (<see cref="BattlespireTalkStep.KeyOf" />).</param>
    /// <returns>The step, or null.</returns>
    public BattlespireTalkStep? StepOf(string key)
    {
        return _byKey.GetValueOrDefault(key);
    }

    /// <summary>The key of the step a Step GoTo of <paramref name="reply" /> opens, or null for another GoTo.</summary>
    /// <param name="table">The table the reply was read from.</param>
    /// <param name="reply">The reply.</param>
    /// <returns>The key, or null.</returns>
    public static string? TargetOf(BattlespireTalkText table, BattlespireTalkReply reply)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(reply);
        return reply.GoTo.Kind == BattlespireTalkGoToKind.Step ? KeyAt(table, reply.GoTo.Code) : null;
    }

    /// <summary>The key of the code at <paramref name="pointer" /> in <paramref name="text" />.</summary>
    /// <param name="text">The text holding the code.</param>
    /// <param name="pointer">The code's pointer.</param>
    /// <returns>The key.</returns>
    public static string KeyAt(BattlespireTalkText text, int pointer)
    {
        ArgumentNullException.ThrowIfNull(text);
        return BattlespireTalkStep.KeyOf(text.WordAt(pointer) ?? [], text.At(pointer + 3), text.At(pointer + 4));
    }

    /// <summary>Reads a conversation.</summary>
    /// <param name="check">The talkcheck file.</param>
    /// <param name="table">The table.</param>
    /// <returns>The conversation.</returns>
    public static BattlespireTalkConversation Read(BattlespireTalkText check, BattlespireTalkText table)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(table);
        var queue = new Queue<(BattlespireTalkText Text, int Code)>();
        var starts = new List<BattlespireTalkStart>();
        var declared = new List<string>();
        var talkcheck = check.Find(0, 1, "talkcheck"u8);
        if (talkcheck is { } found)
        {
            ReadTalkcheck(check, table, found, starts, declared, queue);
        }

        if (check.Find(0, 1, "talktable"u8) is { } talktable)
        {
            ReadTalkTable(check, table, talktable, starts, queue);
        }

        var steps = new List<BattlespireTalkStep>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (queue.Count > 0)
        {
            var (text, code) = queue.Dequeue();
            if (!seen.Add(KeyAt(text, code)))
            {
                continue;
            }

            var step = BattlespireTalkStep.Read(table, text, code);
            steps.Add(step);
            foreach (var reply in step.Replies)
            {
                if (reply.GoTo.Kind == BattlespireTalkGoToKind.Step)
                {
                    queue.Enqueue((table, reply.GoTo.Code));
                }
                else if (reply.GoTo.Kind == BattlespireTalkGoToKind.Random)
                {
                    foreach (var entry in reply.GoTo.Entries.Where(static entry => !entry.End))
                    {
                        queue.Enqueue((table, entry.Code));
                    }
                }
            }
        }

        return new BattlespireTalkConversation(check.Name, table.Name, ReadTitle(table), declared, starts, steps,
            talkcheck is null);
    }

    /// <summary>The title: the text after the table's second NUL counted from its first byte.</summary>
    private static string ReadTitle(BattlespireTalkText table)
    {
        var p = 0;
        for (var terminators = 0; terminators < 2; terminators++)
        {
            while (table.At(p) > 0)
            {
                p++;
            }

            if (table.At(p) < 0)
            {
                return string.Empty;
            }

            p++;
        }

        return table.Cell(p) ?? string.Empty;
    }

    /// <summary>
    ///     The declare walk and the talkcheck lines: from the line after "talkcheck", each next line while its column 1
    ///     is not empty (a single empty line is stepped over, as the column read after a CR LF CR LF lands on the line
    ///     after it).
    /// </summary>
    private static void ReadTalkcheck(BattlespireTalkText check, BattlespireTalkText table, int talkcheck,
        List<BattlespireTalkStart> starts, List<string> declared, Queue<(BattlespireTalkText, int)> queue)
    {
        var line = check.NextLine(talkcheck, 1, 0);
        var order = 0;
        while (line is { } at && check.At(at) > 0)
        {
            order++;
            Declare(check, at, declared);
            var condition = BattlespireTalkCheck.Read(check, at);
            if (check.Column(at, 2, 0) is not { } code)
            {
                return;
            }

            var start = Start(BattlespireTalkStartKind.Talkcheck, order, condition.Cell, check, at, code, table, queue);
            starts.Add(start with { Condition = condition });
            line = check.NextLine(at, 1, 0);
        }
    }

    /// <summary>The talktable rows and, for a row reading GotoRandom, its range rows.</summary>
    private static void ReadTalkTable(BattlespireTalkText check, BattlespireTalkText table, int talktable,
        List<BattlespireTalkStart> starts, Queue<(BattlespireTalkText, int)> queue)
    {
        var row = check.NextLine(talktable, 2, 0);
        for (var counter = 0; counter < 4 && row is { } at; counter++)
        {
            var label = check.Column(at, 1, 0) is { } first ? check.Cell(first) ?? string.Empty : string.Empty;
            if (check.StartsWith(at, "GotoRandom"u8, 10) == true)
            {
                AddRandom(check, table, at, counter, starts, queue);
            }
            else
            {
                starts.Add(Start(BattlespireTalkStartKind.TalkTable, counter, label, check, at, at, table, queue));
            }

            row = check.NextLine(at, 2, 0);
        }
    }

    /// <summary>
    ///     0x588EF..0x58964: the find of "random" starts at the GotoRandom cell (its bound), two line steps, then the
    ///     range rows; each row's code is its column 2.
    /// </summary>
    private static void AddRandom(BattlespireTalkText check, BattlespireTalkText table, int cell, int counter,
        List<BattlespireTalkStart> starts, Queue<(BattlespireTalkText, int)> queue)
    {
        if (check.Find(cell, 1, "random"u8) is not { } found ||
            check.NextLine(found, 1, cell) is not { } header ||
            check.NextLine(header, 1, cell) is not { } first)
        {
            return;
        }

        var (entries, _) = BattlespireTalkGoTo.RandomList(check, first, cell);
        foreach (var entry in entries.Where(static entry => entry.Chances > 0))
        {
            var start = Start(BattlespireTalkStartKind.Random, counter, entry.Range, check, entry.Code, entry.Code,
                table, queue);
            starts.Add(start with { Range = entry });
        }
    }

    /// <summary>A start of a code: what the game does with it, its step queued when it opens one.</summary>
    private static BattlespireTalkStart Start(BattlespireTalkStartKind kind, int order, string label,
        BattlespireTalkText check, int where, int code, BattlespireTalkText table,
        Queue<(BattlespireTalkText, int)> queue)
    {
        var word = check.WordAt(code) ?? [];
        var codeText = System.Text.Encoding.Latin1.GetString(word);
        var start = new BattlespireTalkStart
        {
            Kind = kind,
            Order = order,
            Label = label,
            Line = check.LineOf(where),
            Code = codeText,
            Outcome = BattlespireTalkStartOutcome.Missing
        };
        if (table.Find(0, 1, word) is not { } found)
        {
            return start;
        }

        start = start with { TableLine = table.LineOf(found) };
        if (StatusText(table, found) is { } status)
        {
            return start with { Outcome = BattlespireTalkStartOutcome.StatusLine, Status = status };
        }

        queue.Enqueue((check, code));
        return start with { Outcome = BattlespireTalkStartOutcome.Conversation, Step = KeyAt(check, code) };
    }

    /// <summary>
    ///     0x58A0F..0x58A7B: a non-empty NPC line that, past spaces and double quotes, opens with <c>[</c> is a status
    ///     message: its text from the third character, the last two removed (three when a quote stood before the
    ///     bracket). Null for every other line.
    /// </summary>
    private static string? StatusText(BattlespireTalkText table, int found)
    {
        if (table.Column(found, 2, 0) is not { } npc || table.At(npc) <= 0 || table.SkipSpace(npc) is not { } p)
        {
            return null;
        }

        while (table.At(p) == '"')
        {
            p++;
        }

        if (table.At(p) != '[' || table.Cell(p + 2) is not { } rest)
        {
            return null;
        }

        var cut = table.At(p - 1) == '"' ? 3 : 2;
        return rest.Length >= cut ? rest[..^cut] : string.Empty;
    }

    /// <summary>sub_58b17 on one talkcheck line's column 1: each word, after an and/or/not word, is declared.</summary>
    private static void Declare(BattlespireTalkText check, int pointer, List<string> declared)
    {
        var p = pointer;
        while (check.At(p) > 0)
        {
            if (check.SkipSpace(p) is not { } word)
            {
                return;
            }

            p = word;
            if (check.StartsWith(p, "and"u8, 3) == true || check.StartsWith(p, "or"u8, 2) == true ||
                check.StartsWith(p, "not"u8, 3) == true)
            {
                while (check.At(p) > 0x20)
                {
                    p++;
                }
            }

            if (check.SkipSpace(p) is not { } name)
            {
                return;
            }

            p = name;
            var bytes = new List<byte>();
            while (check.At(p) > 0x20)
            {
                if (check.At(p) != '&')
                {
                    bytes.Add((byte)check.At(p));
                }

                p++;
            }

            if (bytes.Count > 0)
            {
                var hash = BattlespireTalkText.Hash(bytes.ToArray());
                var text = System.Text.Encoding.Latin1.GetString(bytes.ToArray());
                if (!declared.Exists(existing => BattlespireTalkText.Hash(existing) == hash))
                {
                    declared.Add(text);
                }
            }

            if (check.At(p) < 0)
            {
                return;
            }
        }
    }
}
