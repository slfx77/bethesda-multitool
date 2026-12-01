namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The 24 verbs of the action dispatch, in the order GAME.EXE tests them (0x59F4B..0x5A3D4;
///     docs/formats/battlespire-game-exe-talk-20261201.md section 9.2).
/// </summary>
internal enum BattlespireTalkVerb
{
    /// <summary>Drops the player's ready weapon, if any, and says so.</summary>
    DropReadyWeapon,

    /// <summary>Does nothing (the handler jumps to the end).</summary>
    PcAttack,

    /// <summary>The talker's AI state becomes 8.</summary>
    MonsterAttack,

    /// <summary>The talker's AI state becomes 0xE.</summary>
    MonsterWander,

    /// <summary>The talker's AI state becomes 0xE.</summary>
    MonsterFlee,

    /// <summary>Four monsters of the talker's kind are created.</summary>
    MonsterRally,

    /// <summary>The talker's AI state becomes 0xD.</summary>
    MonsterWait,

    /// <summary>The talker's AI state becomes 8.</summary>
    MonsterSeek,

    /// <summary>Does nothing.</summary>
    MonsterGuard,

    /// <summary>Does nothing.</summary>
    MonsterLead,

    /// <summary>The player's health is halved.</summary>
    HealthHalf,

    /// <summary>Does nothing.</summary>
    PainSfx,

    /// <summary>The talker is hidden when the conversation ends.</summary>
    Kill,

    /// <summary>The talker joins the player's team (tested on 4 letters, <c>PCTE</c>).</summary>
    PcTeam,

    /// <summary>Never reached: PCTEAM's 4-letter test takes it first.</summary>
    PcTeamAll,

    /// <summary>The second argument's count of monsters of the first argument's kind are created.</summary>
    Summon,

    /// <summary>Every monster of the first argument's kind takes the second argument as its AI state.</summary>
    CommandAll,

    /// <summary>The talker takes the second argument as its AI state.</summary>
    Command,

    /// <summary>An item of type arg1, id arg2 is created and dropped to the floor.</summary>
    Put,

    /// <summary>As PUT, then moved to the talker's place.</summary>
    Drop,

    /// <summary>The player's first item of type arg1, id arg2 is taken away.</summary>
    Take,

    /// <summary>
    ///     Every object a STRU 0x68 record links with value arg1 gets the call the talk starts make before talking
    ///     (sub_4aba1(object, 0x10), doc 9.2; what that call does is not read, doc 15).
    /// </summary>
    DialogLink,

    /// <summary>The conversation ends and chop2.smk plays.</summary>
    EndFrame,

    /// <summary>The talker is hidden; with arg1 above 0 it comes back after arg1 seconds.</summary>
    Teleport
}

/// <summary>What a verb's argument holds.</summary>
internal enum BattlespireTalkArgumentKind
{
    /// <summary>Nothing wrote it: the stack holds whatever an earlier call left (arg1 and arg2 are never set to 0).</summary>
    Leftover,

    /// <summary>A number <c>atoi</c> read.</summary>
    Number,

    /// <summary>A monster kind, the index of the two-letter code (SUMMON, COMMAND, COMMANDALL).</summary>
    KindCode,

    /// <summary>Read from memory past the loaded file: not known.</summary>
    PastFile
}

/// <summary>One argument of a verb call as the parser leaves it.</summary>
/// <param name="Kind">What it holds.</param>
/// <param name="Value">The number or the kind's index; 0 for a leftover.</param>
/// <param name="Line">The 1-based line it was read from; 0 for a leftover.</param>
/// <param name="PastCell">Whether it was read from text after the action cell (a later cell or line).</param>
internal readonly record struct BattlespireTalkArgument(
    BattlespireTalkArgumentKind Kind,
    int Value,
    int Line,
    bool PastCell)
{
    /// <summary>The argument nothing wrote.</summary>
    public static BattlespireTalkArgument Leftover { get; } = new(BattlespireTalkArgumentKind.Leftover, 0, 0, false);

    /// <summary>An argument read past the loaded file.</summary>
    public static BattlespireTalkArgument PastFile { get; } = new(BattlespireTalkArgumentKind.PastFile, 0, 0, true);
}

/// <summary>One verb call of an action chain.</summary>
/// <param name="Word">The word as stored, up to <c>_</c>, a space or the cell's end.</param>
/// <param name="Verb">The verb the dispatch takes, or null: no handler takes the word, so nothing happens.</param>
/// <param name="First">The first argument.</param>
/// <param name="Second">The second argument.</param>
/// <param name="Line">The 1-based line the word stands on.</param>
/// <param name="InActionCell">
///     Whether the word stands in the action cell; false for a call the chain ran from text after it (the chain skips
///     NULs and line ends and runs on while the text there starts with "and").
/// </param>
/// <param name="StaleVerb">
///     The verb the dispatch would take instead if the scratch buffer still held the letters of that longer verb from
///     an earlier call (the copy writes no terminator), or null.
/// </param>
internal sealed record BattlespireTalkVerbCall(
    string Word,
    BattlespireTalkVerb? Verb,
    BattlespireTalkArgument First,
    BattlespireTalkArgument Second,
    int Line,
    bool InActionCell,
    BattlespireTalkVerb? StaleVerb);

/// <summary>The dispatch table: each verb's name and the letters its test compares.</summary>
internal static class BattlespireTalkVerbs
{
    /// <summary>The verbs in test order with their names (the strings at 0xD6B09..0xD6BFB) and tested letters.</summary>
    public static IReadOnlyList<(BattlespireTalkVerb Verb, string Name, int Letters)> Dispatch { get; } =
    [
        (BattlespireTalkVerb.DropReadyWeapon, "DROPREADYWEAPON", 15),
        (BattlespireTalkVerb.PcAttack, "PCATTACK", 8),
        (BattlespireTalkVerb.MonsterAttack, "MONSTERATTACK", 13),
        (BattlespireTalkVerb.MonsterWander, "MONSTERWANDER", 13),
        (BattlespireTalkVerb.MonsterFlee, "MONSTERFLEE", 11),
        (BattlespireTalkVerb.MonsterRally, "MONSTERRALLY", 12),
        (BattlespireTalkVerb.MonsterWait, "MONSTERWAIT", 11),
        (BattlespireTalkVerb.MonsterSeek, "MONSTERSEEK", 11),
        (BattlespireTalkVerb.MonsterGuard, "MONSTERGUARD", 12),
        (BattlespireTalkVerb.MonsterLead, "MONSTERLEAD", 11),
        (BattlespireTalkVerb.HealthHalf, "HEALTHHALF", 10),
        (BattlespireTalkVerb.PainSfx, "PAINSFX", 7),
        (BattlespireTalkVerb.Kill, "KILL", 4),
        (BattlespireTalkVerb.PcTeam, "PCTEAM", 4),
        (BattlespireTalkVerb.PcTeamAll, "PCTEAMALL", 4),
        (BattlespireTalkVerb.Summon, "SUMMON", 6),
        (BattlespireTalkVerb.CommandAll, "COMMANDALL", 10),
        (BattlespireTalkVerb.Command, "COMMAND", 7),
        (BattlespireTalkVerb.Put, "PUT", 3),
        (BattlespireTalkVerb.Drop, "DROP", 4),
        (BattlespireTalkVerb.Take, "TAKE", 4),
        (BattlespireTalkVerb.DialogLink, "DIALOGLINK", 10),
        (BattlespireTalkVerb.EndFrame, "ENDFRAME", 8),
        (BattlespireTalkVerb.Teleport, "TELEPORT", 8)
    ];

    /// <summary>
    ///     The 16 monster kinds' two-letter codes, by kind (the pointer table at 0xF1C86 to the string at 0xD6A44):
    ///     SUMMON's and COMMAND's first argument, the static prefix table's kinds and a monster's talk animation.
    /// </summary>
    public static IReadOnlyList<string> KindCodes { get; } =
        ["SK", "VM", "DR", "SD", "SN", "GH", "WR", "MD", "FR", "FT", "MA", "CF", "SR", "DS", "ML", "DL"];

    /// <summary>The verb's name as the game spells it.</summary>
    /// <param name="verb">The verb.</param>
    /// <returns>The name.</returns>
    public static string NameOf(BattlespireTalkVerb verb)
    {
        return Dispatch[(int)verb].Name;
    }

    /// <summary>Whether the verb's handler does nothing (PCATTACK, MONSTERGUARD, MONSTERLEAD, PAINSFX).</summary>
    /// <param name="verb">The verb.</param>
    /// <returns>True for a handler with no effect.</returns>
    public static bool DoesNothing(BattlespireTalkVerb verb)
    {
        return verb is BattlespireTalkVerb.PcAttack or BattlespireTalkVerb.MonsterGuard or
            BattlespireTalkVerb.MonsterLead or BattlespireTalkVerb.PainSfx;
    }

    /// <summary>Which arguments the verb's handler reads (READ 9.2).</summary>
    /// <param name="verb">The verb.</param>
    /// <returns>Whether it reads the first and the second.</returns>
    public static (bool First, bool Second) ArgumentsRead(BattlespireTalkVerb verb)
    {
        return verb switch
        {
            BattlespireTalkVerb.Summon or BattlespireTalkVerb.CommandAll or BattlespireTalkVerb.Put or
                BattlespireTalkVerb.Drop or BattlespireTalkVerb.Take => (true, true),
            BattlespireTalkVerb.Command => (false, true),
            BattlespireTalkVerb.PcTeamAll or BattlespireTalkVerb.DialogLink or BattlespireTalkVerb.EndFrame or
                BattlespireTalkVerb.Teleport => (true, false),
            _ => (false, false)
        };
    }

    /// <summary>
    ///     The verb the dispatch takes for <paramref name="buffer" />'s letters (each test compares its own letter
    ///     count, A to Z folded), or null.
    /// </summary>
    /// <param name="buffer">The scratch buffer's bytes.</param>
    /// <returns>The verb, or null.</returns>
    public static BattlespireTalkVerb? Match(ReadOnlySpan<byte> buffer)
    {
        foreach (var (verb, name, letters) in Dispatch)
        {
            if (Agrees(buffer, name, letters))
            {
                return verb;
            }
        }

        return null;
    }

    /// <summary>
    ///     The first verb, tested before <paramref name="word" />'s own (or any, when it matches none), whose name the
    ///     word begins and whose test compares more letters than the word has: the verb a stale tail would make of it.
    /// </summary>
    /// <param name="word">The word's bytes.</param>
    /// <returns>The verb, or null.</returns>
    public static BattlespireTalkVerb? StaleMatch(ReadOnlySpan<byte> word)
    {
        Span<byte> clean = stackalloc byte[32];
        clean.Clear();
        word[..Math.Min(word.Length, clean.Length)].CopyTo(clean);
        var own = Match(clean);
        foreach (var (verb, name, letters) in Dispatch)
        {
            if (own is { } taken && verb == taken)
            {
                return null;
            }

            if (word.Length < letters && word.Length > 0 && Agrees(word, name, word.Length))
            {
                return verb;
            }
        }

        return null;
    }

    private static bool Agrees(ReadOnlySpan<byte> buffer, string name, int letters)
    {
        for (var i = 0; i < letters; i++)
        {
            var a = i < buffer.Length ? buffer[i] : 0;
            var b = i < name.Length ? name[i] : 0;
            var foldedA = a is >= 0x61 and <= 0x7A ? a - 32 : a;
            var foldedB = b is >= 0x61 and <= 0x7A ? b - 32 : b;
            if (foldedA != foldedB)
            {
                return false;
            }

            if (foldedA == 0)
            {
                return true;
            }
        }

        return true;
    }
}

/// <summary>
///     A reply's DO THIS ACTION as a click runs it (sub_59bfd 0x59C37..0x59C99 and sub_59d62 0x59D62..0x5A41B): the cell
///     is column 9 counted from the SET1 cell's line (so a line break in cells 7 to 9, or a row with fewer tabs, moves
///     it; VERIFY 2.2 and 2.3); a verb is copied up to NUL, <c>_</c> or a byte at or below 0x20 into a buffer with no
///     terminator; then the parser skips spaces AND NULs and line ends, reads a kind code (SUMMON, COMMAND) or a
///     number, then a second number; and the chain runs on while the text after the call, past spaces, NULs and line
///     ends, starts with "and". Arguments nothing writes keep the stack's leftovers. A verb's one-word first argument
///     (<c>_n</c>, <c>_word</c> or <c> n</c>) before AND swallows the next verb: the first-argument path (0x59E70..
///     0x59E8C) leaves the pointer on the argument, so the second-argument scan (0x59ECF..0x59F49) steps one byte,
///     skips the argument's word, reads AND as the second number and skips it; the chain then meets the next verb,
///     not "and", and never runs it (<c>Teleport_0 AND Summon VM_2</c>: BS-TALK-VIEW measure m6, 7 ZN1T replies, and
///     TA1T's and SV1T's; READ and VERIFY count both verbs). A verb whose argument scan reaches the file's end still
///     runs: its arguments are past the file.
/// </summary>
internal sealed class BattlespireTalkAction
{
    private BattlespireTalkAction(string cell, int cellLine, List<BattlespireTalkVerbCall> calls,
        bool readsPastFile, string notRun = "")
    {
        Cell = cell;
        CellLine = cellLine;
        Calls = calls;
        ReadsPastFile = readsPastFile;
        NotRun = notRun;
    }

    /// <summary>The action of a reply whose SET1 cell lies past the loaded file: nothing about it is known.</summary>
    public static BattlespireTalkAction PastFile { get; } = new(string.Empty, 0, [], true);

    /// <summary>The action cell the game reads, as stored (empty for none).</summary>
    public string Cell { get; }

    /// <summary>The 1-based line of the action cell the game reads; 0 when it lies past the file.</summary>
    public int CellLine { get; }

    /// <summary>The verb calls in the order the game runs them.</summary>
    public IReadOnlyList<BattlespireTalkVerbCall> Calls { get; }

    /// <summary>Whether a read left the loaded file (the chain's end there is not known).</summary>
    public bool ReadsPastFile { get; }

    /// <summary>
    ///     The rest of the action cell the game never runs: the text from where the chain stopped (no "and" there) to
    ///     the cell's end, when the chain stopped inside the cell; empty otherwise. A verb a one-word argument swallowed
    ///     stands here, the verb before it having read the AND as its second number ("Summon VM_2" of
    ///     <c>Teleport_0 AND Summon VM_2</c>; BS-TALK-VIEW-2).
    /// </summary>
    public string NotRun { get; }

    /// <summary>The action a click reads from a reply's SET1 pointer (column 10 of its PC REPLY pointer).</summary>
    /// <param name="text">The table.</param>
    /// <param name="setPointer">The SET1 pointer.</param>
    /// <param name="bound">The scan bound.</param>
    /// <returns>The action.</returns>
    public static BattlespireTalkAction Read(BattlespireTalkText text, int setPointer, int bound)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Column(setPointer, 9, bound) is not { } cell)
        {
            return new BattlespireTalkAction(string.Empty, 0, [], true);
        }

        var stored = text.Cell(cell) ?? string.Empty;
        var cellEnd = cell + (text.CellBytes(cell)?.Length ?? 0);
        var calls = new List<BattlespireTalkVerbCall>();
        var buffer = new byte[64];
        var parser = new Parser(text, cellEnd, buffer, calls);
        var p = parser.One(cell);
        while (p is { } at)
        {
            if (text.SkipSpace(at) is not { } next)
            {
                return new BattlespireTalkAction(stored, text.LineOf(cell), calls, true);
            }

            var and = text.StartsWith(next, "and"u8, 3);
            if (and is null)
            {
                return new BattlespireTalkAction(stored, text.LineOf(cell), calls, true);
            }

            if (!and.Value)
            {
                var rest = next < cellEnd ? text.Text(next, cellEnd) : string.Empty;
                return new BattlespireTalkAction(stored, text.LineOf(cell), calls, false, rest);
            }

            p = text.SkipSpace(next + 4) is { } verb ? parser.One(verb) : null;
        }

        return new BattlespireTalkAction(stored, text.LineOf(cell), calls, true);
    }

    /// <summary>sub_59d62 on one verb; each call appended to the list, the scratch buffer carried across calls.</summary>
    private sealed class Parser(BattlespireTalkText text, int cellEnd, byte[] buffer, List<BattlespireTalkVerbCall> calls)
    {
        /// <summary>Parses the verb at <paramref name="pointer" />; the pointer after it, or null past the file.</summary>
        public int? One(int pointer)
        {
            var p = pointer;
            if (text.At(p) < 0)
            {
                return null;
            }

            if (text.At(p) == BattlespireTalkText.Terminator)
            {
                return p;
            }

            var start = p;
            var length = 0;
            while (text.At(p) is > 0x20 and not 0x5F)
            {
                if (length < buffer.Length)
                {
                    buffer[length] = (byte)text.At(p);
                }

                length++;
                p++;
            }

            var word = text.Text(start, start + length);
            if (text.At(p) < 0 || text.SkipSpace(p) is not { } after)
            {
                // The verb still runs: the dispatch does not wait on its arguments, which come from past the file.
                Add(word, start, length, BattlespireTalkArgument.PastFile, BattlespireTalkArgument.PastFile);
                return null;
            }

            p = after;
            var first = BattlespireTalkArgument.Leftover;
            var second = BattlespireTalkArgument.Leftover;
            if (Agrees("SUMMON", 6) || Agrees("COMMAND", 7))
            {
                for (var kind = 0; kind < BattlespireTalkVerbs.KindCodes.Count; kind++)
                {
                    if (text.StartsWith(p, BattlespireTalkText.Bytes(BattlespireTalkVerbs.KindCodes[kind]), 2) == true)
                    {
                        first = new BattlespireTalkArgument(BattlespireTalkArgumentKind.KindCode, kind,
                            text.LineOf(p), p >= cellEnd);
                    }
                }

                p++;
            }
            else if (text.At(p) is 0x5F or 0x20)
            {
                first = Number(p + 1);
            }
            else if (text.At(p) is >= 0x30 and <= 0x39)
            {
                first = Number(p);
            }

            if (text.At(p) < 0 || text.StartsWith(p, "AND"u8, 3) is null)
            {
                Add(word, start, length, first, BattlespireTalkArgument.PastFile);
                return null;
            }

            if (text.At(p) != BattlespireTalkText.Terminator && text.StartsWith(p, "AND"u8, 3) == false)
            {
                p++;
                p = SkipWord(p);
                if (text.At(p) is 0x5F or 0x20)
                {
                    second = Number(p + 1);
                }

                p++;
                p = SkipWord(p);
            }

            Add(word, start, length, first, second);
            return text.At(p) < 0 ? null : p;
        }

        private void Add(string word, int start, int length, BattlespireTalkArgument first,
            BattlespireTalkArgument second)
        {
            calls.Add(new BattlespireTalkVerbCall(word, BattlespireTalkVerbs.Match(buffer), first, second,
                text.LineOf(start), start < cellEnd,
                BattlespireTalkVerbs.StaleMatch(buffer.AsSpan(0, Math.Min(length, buffer.Length)))));
        }

        private bool Agrees(string name, int letters)
        {
            for (var i = 0; i < letters; i++)
            {
                var a = buffer[i];
                var b = name[i];
                var folded = a is >= 0x61 and <= 0x7A ? a - 32 : a;
                if (folded != b)
                {
                    return false;
                }
            }

            return true;
        }

        private int SkipWord(int pointer)
        {
            var p = pointer;
            while (text.At(p) is > 0x20 and not 0x5F)
            {
                p++;
            }

            return p;
        }

        /// <summary>The C library's atoi from <paramref name="pointer" />: spaces, a sign, then digits.</summary>
        private BattlespireTalkArgument Number(int pointer)
        {
            var p = pointer;
            while (text.At(p) is 0x20 or (>= 0x09 and <= 0x0D))
            {
                p++;
            }

            var sign = 1;
            if (text.At(p) is 0x2B or 0x2D)
            {
                sign = text.At(p) == 0x2D ? -1 : 1;
                p++;
            }

            var value = 0;
            while (text.At(p) is >= 0x30 and <= 0x39)
            {
                value = unchecked((value * 10) + (text.At(p) - 0x30));
                p++;
            }

            return new BattlespireTalkArgument(BattlespireTalkArgumentKind.Number, sign * value, text.LineOf(pointer),
                pointer >= cellEnd);
        }
    }
}
