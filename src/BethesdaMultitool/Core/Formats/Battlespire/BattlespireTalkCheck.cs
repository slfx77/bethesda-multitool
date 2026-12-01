namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>What a word of a CHECK cell is to sub_58d4e (docs/formats/battlespire-game-exe-talk-20261201.md 7.1).</summary>
internal enum BattlespireTalkTokenKind
{
    /// <summary>A word starting with <c>&amp;</c>: the flag's value (true when its name starts with "true").</summary>
    Flag,

    /// <summary>A word starting with "true" (any case): always true.</summary>
    True,

    /// <summary>A word starting with "and": the next operand combines with AND.</summary>
    And,

    /// <summary>A word starting with "or": the next operand combines with OR.</summary>
    Or,

    /// <summary>A word starting with "not": the next operand is negated.</summary>
    Not,

    /// <summary>Any other word: skipped, with no value (a bare flag name without <c>&amp;</c> included).</summary>
    Skipped
}

/// <summary>What a CHECK cell can be, BMT holding no game state.</summary>
internal enum BattlespireTalkVerdict
{
    /// <summary>True whatever any flag holds (an empty cell, TRUE).</summary>
    Always,

    /// <summary>False whatever any flag holds (only skipped words, or a flag the game forces to 0).</summary>
    Never,

    /// <summary>Its value depends on flags BMT cannot know.</summary>
    DependsOnFlags
}

/// <summary>One word of a CHECK cell as the game classifies it.</summary>
/// <param name="Kind">What the word is.</param>
/// <param name="Text">The word as stored (a flag's name without its <c>&amp;</c>).</param>
/// <param name="Hash">A flag's hash (<see cref="BattlespireTalkText.Hash(ReadOnlySpan{byte})" />); 0 otherwise.</param>
internal readonly record struct BattlespireTalkToken(BattlespireTalkTokenKind Kind, string Text, uint Hash);

/// <summary>
///     A CHECK cell (a reply's CHECK1 to CHECK3, or a talkcheck line's column 1) as sub_58d4e reads it (0x58D4E..
///     0x58F12): an empty cell is true; otherwise past leading bytes at or below 0x20 (a skip that crosses NULs, so a
///     cell of spaces only would read the next cell), word by word to the cell's NUL. A word starting with
///     <c>&amp;</c> or "true" is an operand (<c>&amp;</c> dropped; true when it then starts with "true", else the
///     flag's value); else "or" (2 letters), "and" (3), "not" (3) by prefix; any other word is skipped. The fold is
///     strictly left to right with no precedence: an operand with no operator before it sets the result while no
///     operator has been seen, then combines by the last operator seen; "not" negates the next operand; the result
///     starts false.
/// </summary>
internal sealed class BattlespireTalkCheck
{
    private BattlespireTalkCheck(string cell, bool isEmpty, bool crossesCell, bool readsPastFile,
        List<BattlespireTalkToken> tokens)
    {
        Cell = cell;
        IsEmpty = isEmpty;
        CrossesCell = crossesCell;
        ReadsPastFile = readsPastFile;
        Tokens = tokens;
    }

    /// <summary>The cell as stored, from its first byte to its NUL (empty for an empty cell).</summary>
    public string Cell { get; }

    /// <summary>Whether the cell is empty: the game reads true.</summary>
    public bool IsEmpty { get; }

    /// <summary>
    ///     Whether the leading skip crossed the cell's NUL (a cell of spaces only), so the words come from the text
    ///     after it. No retail cell does.
    /// </summary>
    public bool CrossesCell { get; }

    /// <summary>Whether the read left the loaded file (nothing is known past it); the tokens stop there.</summary>
    public bool ReadsPastFile { get; }

    /// <summary>The words in order, as the game classifies them.</summary>
    public IReadOnlyList<BattlespireTalkToken> Tokens { get; }

    /// <summary>The operand flags, each once by hash, in first-use order.</summary>
    public IReadOnlyList<BattlespireTalkToken> Flags =>
        [.. Tokens.Where(static token => token.Kind == BattlespireTalkTokenKind.Flag).DistinctBy(token => token.Hash)];

    /// <summary>The words the game skips with no value (a bare name such as <c>PCFemale</c>).</summary>
    public IReadOnlyList<string> SkippedWords =>
        [.. Tokens.Where(static token => token.Kind == BattlespireTalkTokenKind.Skipped).Select(token => token.Text)];

    /// <summary>Reads the cell at <paramref name="pointer" /> as the game does.</summary>
    /// <param name="text">The loaded file.</param>
    /// <param name="pointer">The cell's first byte.</param>
    /// <returns>The check.</returns>
    public static BattlespireTalkCheck Read(BattlespireTalkText text, int pointer)
    {
        ArgumentNullException.ThrowIfNull(text);
        var stored = text.Cell(pointer) ?? string.Empty;
        var first = text.At(pointer);
        if (first < 0)
        {
            return new BattlespireTalkCheck(stored, false, false, true, []);
        }

        if (first == BattlespireTalkText.Terminator)
        {
            return new BattlespireTalkCheck(stored, true, false, false, []);
        }

        var tokens = new List<BattlespireTalkToken>();
        if (text.SkipSpace(pointer) is not { } p)
        {
            return new BattlespireTalkCheck(stored, false, false, true, tokens);
        }

        var own = text.CellBytes(pointer);
        var crosses = own is not null && p > pointer + own.Length;
        while (true)
        {
            var current = text.At(p);
            if (current < 0)
            {
                return new BattlespireTalkCheck(stored, false, crosses, true, tokens);
            }

            if (current == BattlespireTalkText.Terminator)
            {
                return new BattlespireTalkCheck(stored, false, crosses, false, tokens);
            }

            if (Word(text, p) is not { } word)
            {
                return new BattlespireTalkCheck(stored, false, crosses, true, tokens);
            }

            tokens.Add(Classify(text, p, word));
            p += word.Length;
            while (text.At(p) is > 0 and <= 0x20)
            {
                p++;
            }
        }
    }

    /// <summary>The cell <paramref name="cell" /> read on its own (for a cell already known, and for tests).</summary>
    /// <param name="cell">The cell's text (no tab, no line break).</param>
    /// <returns>The check.</returns>
    public static BattlespireTalkCheck Parse(string cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var bytes = BattlespireTalkText.Bytes(cell + "\t");
        return Read(new BattlespireTalkText(string.Empty, bytes), 0);
    }

    /// <summary>The game's fold with each flag's value given (0x58E07..0x58E6D).</summary>
    /// <param name="flag">Whether the flag of a hash is set.</param>
    /// <returns>What the game reads.</returns>
    public bool Evaluate(Func<uint, bool> flag)
    {
        ArgumentNullException.ThrowIfNull(flag);
        if (IsEmpty)
        {
            return true;
        }

        var result = false;
        var negate = false;
        BattlespireTalkTokenKind? op = null;
        foreach (var token in Tokens)
        {
            switch (token.Kind)
            {
                case BattlespireTalkTokenKind.Flag:
                case BattlespireTalkTokenKind.True:
                    var value = token.Kind == BattlespireTalkTokenKind.True || flag(token.Hash);
                    if (negate)
                    {
                        value = !value;
                    }

                    result = op switch
                    {
                        null => value,
                        BattlespireTalkTokenKind.Or => value || result,
                        _ => value && result
                    };
                    negate = false;
                    break;
                case BattlespireTalkTokenKind.Or:
                case BattlespireTalkTokenKind.And:
                    op = token.Kind;
                    break;
                case BattlespireTalkTokenKind.Not:
                    negate = true;
                    break;
                default:
                    // A skipped word has no value and changes nothing.
                    break;
            }
        }

        return result;
    }

    /// <summary>
    ///     Whether the cell is true whatever the flags hold, false whatever they hold, or depends on them; the flags in
    ///     <paramref name="fixedFlags" /> hold their given value (SkelServe, which the game forces to 0). Every
    ///     assignment of the other flags is tried (retail cells name at most five).
    /// </summary>
    /// <param name="fixedFlags">Flags whose value is known, by hash, or null.</param>
    /// <returns>The verdict.</returns>
    public BattlespireTalkVerdict Verdict(IReadOnlyDictionary<uint, bool>? fixedFlags = null)
    {
        var free = Flags.Select(static token => token.Hash)
            .Where(hash => fixedFlags is null || !fixedFlags.ContainsKey(hash))
            .ToList();
        if (free.Count > 16)
        {
            return BattlespireTalkVerdict.DependsOnFlags;
        }

        bool? seen = null;
        for (var mask = 0; mask < 1 << free.Count; mask++)
        {
            var current = mask;
            var value = Evaluate(hash =>
            {
                var index = free.IndexOf(hash);
                return index >= 0 ? ((current >> index) & 1) == 1 : fixedFlags?.GetValueOrDefault(hash) ?? false;
            });
            if (seen is { } earlier && earlier != value)
            {
                return BattlespireTalkVerdict.DependsOnFlags;
            }

            seen = value;
        }

        return seen == true ? BattlespireTalkVerdict.Always : BattlespireTalkVerdict.Never;
    }

    /// <summary>The bytes of the word at <paramref name="pointer" /> (above 0x20), or null past the file.</summary>
    private static byte[]? Word(BattlespireTalkText text, int pointer)
    {
        var word = new List<byte>();
        var p = pointer;
        while (true)
        {
            var current = text.At(p);
            if (current < 0)
            {
                return null;
            }

            if (current <= 0x20)
            {
                return [.. word];
            }

            word.Add((byte)current);
            p++;
        }
    }

    private static BattlespireTalkToken Classify(BattlespireTalkText text, int pointer, byte[] word)
    {
        var display = text.Text(pointer, pointer + word.Length);
        if (word[0] == '&' || text.StartsWith(pointer, "true"u8, 4) == true)
        {
            var operand = word[0] == '&' ? pointer + 1 : pointer;
            if (text.StartsWith(operand, "true"u8, 4) == true)
            {
                return new BattlespireTalkToken(BattlespireTalkTokenKind.True, display, 0);
            }

            var name = word[0] == '&' ? word.AsSpan(1) : word.AsSpan();
            return new BattlespireTalkToken(BattlespireTalkTokenKind.Flag, text.Text(operand, pointer + word.Length),
                BattlespireTalkText.Hash(StripAmpersand(name)));
        }

        if (text.StartsWith(pointer, "or"u8, 2) == true)
        {
            return new BattlespireTalkToken(BattlespireTalkTokenKind.Or, display, 0);
        }

        if (text.StartsWith(pointer, "and"u8, 3) == true)
        {
            return new BattlespireTalkToken(BattlespireTalkTokenKind.And, display, 0);
        }

        return text.StartsWith(pointer, "not"u8, 3) == true
            ? new BattlespireTalkToken(BattlespireTalkTokenKind.Not, display, 0)
            : new BattlespireTalkToken(BattlespireTalkTokenKind.Skipped, display, 0);
    }

    /// <summary>sub_59457 hashes through sub_1bae9, which drops one more leading <c>&amp;</c>.</summary>
    private static ReadOnlySpan<byte> StripAmpersand(ReadOnlySpan<byte> name)
    {
        return name.Length > 0 && name[0] == '&' ? name[1..] : name;
    }
}
