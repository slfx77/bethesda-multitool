using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One talk file of <c>TXT.BSA</c> as GAME.EXE holds it, and the game's own helpers over it
///     (docs/formats/battlespire-game-exe-talk-20261201.md sections 3.3 and 4). The loader (0x5868A..0x586AF and
///     0x586E7..0x5870C) makes every tab a NUL and every 0x92 a quote, nothing else; a "pointer" here is an offset into
///     those bytes. The helpers are the game's, byte for byte: a column is counted from a line's start across NULs only,
///     never stopping at a CR, so a cell holding a line break, or a line with fewer tabs, is read on into the next line;
///     the line steps stop at CRs; <see cref="Find" /> has no end test. Where the game would read memory past the
///     loaded file (no lower bound on <see cref="PreviousLine" />, no end on <see cref="Find" /> and the walks), the
///     helper returns null: what the game reads there is not in the file, so it is not known.
/// </summary>
/// <remarks>
///     The bound is the game's scan bound <c>[0x4026B4]</c>: <see cref="Column" /> scans back to it at most and adds no
///     2 there; <see cref="Find" /> sets it to its start (so the GotoRandom search, which starts at the GotoRandom
///     cell, never meets the lines above). Every routine takes it from its caller, as the game keeps it in a global.
/// </remarks>
internal sealed class BattlespireTalkText
{
    /// <summary>The line end every step stops at (CR; an LF always follows it in the retail files).</summary>
    public const byte CarriageReturn = 0x0D;

    /// <summary>The byte a stored tab becomes (0x5868A: <c>tab -> NUL</c>).</summary>
    public const byte Terminator = 0;

    private readonly byte[] _bytes;
    private int[]? _lineStarts;

    /// <summary>Holds a talk file as the game's loader leaves it.</summary>
    /// <param name="name">The entry's name in TXT.BSA (as stored).</param>
    /// <param name="stored">The entry's bytes as stored.</param>
    public BattlespireTalkText(string name, ReadOnlySpan<byte> stored)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        _bytes = new byte[stored.Length];
        for (var i = 0; i < stored.Length; i++)
        {
            _bytes[i] = stored[i] switch
            {
                0x09 => Terminator,
                0x92 => (byte)'\'',
                var other => other
            };
        }
    }

    /// <summary>The entry's name in TXT.BSA, as stored.</summary>
    public string Name { get; }

    /// <summary>The loaded file's length in bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>The byte at <paramref name="offset" />, or -1 outside the loaded file.</summary>
    /// <param name="offset">An offset.</param>
    /// <returns>The byte, or -1.</returns>
    public int At(int offset)
    {
        return offset >= 0 && offset < _bytes.Length ? _bytes[offset] : -1;
    }

    /// <summary>
    ///     sub_58f86 (and sub_58ffb, which only calls it): back from <paramref name="pointer" /> to the byte after the
    ///     previous CR (+2), or to <paramref name="bound" /> (no +2 there), then <paramref name="column" /> fields, each
    ///     ended by a NUL only. Null when the scan leaves the file.
    /// </summary>
    /// <param name="pointer">Any offset on the line.</param>
    /// <param name="column">The column, 0 for the line's start.</param>
    /// <param name="bound">The scan bound.</param>
    /// <returns>The column's first byte, or null.</returns>
    public int? Column(int pointer, int column, int bound)
    {
        var q = pointer;
        while (q > bound)
        {
            var current = At(q);
            if (current < 0)
            {
                return null;
            }

            if (current == CarriageReturn)
            {
                break;
            }

            q--;
        }

        if (q != bound)
        {
            q += 2;
        }

        for (var field = 0; field < column; field++)
        {
            while (true)
            {
                var current = At(q);
                if (current < 0)
                {
                    return null;
                }

                if (current == Terminator)
                {
                    break;
                }

                q++;
            }

            q++;
        }

        return q;
    }

    /// <summary>sub_59028: forward to the next CR, +2, then <see cref="Column" />. Null when it leaves the file.</summary>
    /// <param name="pointer">Any offset on the line.</param>
    /// <param name="column">The column.</param>
    /// <param name="bound">The scan bound.</param>
    /// <returns>The next line's column, or null.</returns>
    public int? NextLine(int pointer, int column, int bound)
    {
        var p = pointer;
        while (true)
        {
            var current = At(p);
            if (current < 0)
            {
                return null;
            }

            if (current == CarriageReturn)
            {
                break;
            }

            p++;
        }

        return Column(p + 2, column, bound);
    }

    /// <summary>
    ///     sub_59069: back to a CR, one byte back, back to the CR before it, +2, then <see cref="Column" />; no lower
    ///     bound. After an empty line it lands on that line's CR, which <see cref="Column" /> turns into the line it
    ///     started from: the reply walk's endless loop (VERIFY 2.1). Null when it leaves the file.
    /// </summary>
    /// <param name="pointer">Any offset on the line.</param>
    /// <param name="column">The column.</param>
    /// <param name="bound">The scan bound.</param>
    /// <returns>The previous line's column, or null.</returns>
    public int? PreviousLine(int pointer, int column, int bound)
    {
        var p = BackToReturn(pointer);
        if (p is not { } first)
        {
            return null;
        }

        var second = BackToReturn(first - 1);
        return second is { } start ? Column(start + 2, column, bound) : null;
    }

    /// <summary>
    ///     sub_590c0 with the word copied as it copies it (<see cref="WordAt" />): the scan bound becomes
    ///     <paramref name="start" />; from its line, the first line whose <paramref name="column" /> starts with the
    ///     word (<see cref="StartsWith" />, the word's length; an empty word matches the first line it meets). No end
    ///     test: null when the walk leaves the file.
    /// </summary>
    /// <param name="start">Where the search starts; also its scan bound.</param>
    /// <param name="column">The column compared.</param>
    /// <param name="word">The word (already copied).</param>
    /// <returns>The matching column, or null.</returns>
    public int? Find(int start, int column, ReadOnlySpan<byte> word)
    {
        var q = Column(start, column, start);
        while (q is { } current)
        {
            var match = StartsWith(current, word, word.Length);
            if (match is null)
            {
                return null;
            }

            if (match.Value)
            {
                return current;
            }

            q = NextLine(current, column, start);
        }

        return null;
    }

    /// <summary>
    ///     sub_870a9, the game's <c>strnicmp</c>: whether the <paramref name="length" /> bytes at
    ///     <paramref name="pointer" /> equal <paramref name="word" />'s, A to Z folded (no other letter), stopping early
    ///     where both are NUL. Null when it reads past the file.
    /// </summary>
    /// <param name="pointer">The text.</param>
    /// <param name="word">The word.</param>
    /// <param name="length">How many bytes are compared.</param>
    /// <returns>Whether they agree, or null.</returns>
    public bool? StartsWith(int pointer, ReadOnlySpan<byte> word, int length)
    {
        for (var i = 0; i < length; i++)
        {
            var a = At(pointer + i);
            if (a < 0)
            {
                return null;
            }

            var b = i < word.Length ? word[i] : 0;
            var foldedA = Fold(a);
            if (foldedA != Fold(b))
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

    /// <summary>sub_5347a: past every byte at or below 0x20, NUL, CR and LF included. Null past the file.</summary>
    /// <param name="pointer">The text.</param>
    /// <returns>The first byte above 0x20, or null.</returns>
    public int? SkipSpace(int pointer)
    {
        var p = pointer;
        while (true)
        {
            var current = At(p);
            if (current < 0)
            {
                return null;
            }

            if (current > 0x20)
            {
                return p;
            }

            p++;
        }
    }

    /// <summary>
    ///     The word sub_590c0 copies before it searches (0x590E4..0x59110): the bytes above 0x20 from
    ///     <paramref name="pointer" />, each double quote dropped. Null when it reads past the file.
    /// </summary>
    /// <param name="pointer">The text.</param>
    /// <returns>The word, or null.</returns>
    public byte[]? WordAt(int pointer)
    {
        var word = new List<byte>();
        var p = pointer;
        while (true)
        {
            var current = At(p);
            if (current < 0)
            {
                return null;
            }

            if (current <= 0x20)
            {
                return [.. word];
            }

            if (current != '"')
            {
                word.Add((byte)current);
            }

            p++;
        }
    }

    /// <summary>The bytes from <paramref name="pointer" /> to its NUL, or null when no NUL ends them in the file.</summary>
    /// <param name="pointer">The cell's first byte.</param>
    /// <returns>The bytes, or null.</returns>
    public byte[]? CellBytes(int pointer)
    {
        if (pointer < 0 || pointer > _bytes.Length)
        {
            return null;
        }

        var end = Array.IndexOf(_bytes, Terminator, pointer);
        return end < 0 ? null : _bytes[pointer..end];
    }

    /// <summary>
    ///     The cell at <paramref name="pointer" /> as text, Windows-1252 as the designers' spreadsheets exported it
    ///     (<see cref="EsmStringUtils.DecodeGameText" />), a line break inside it kept; null when no NUL ends it.
    /// </summary>
    /// <param name="pointer">The cell's first byte.</param>
    /// <returns>The text, or null.</returns>
    public string? Cell(int pointer)
    {
        return CellBytes(pointer) is { } bytes ? EsmStringUtils.DecodeGameText(bytes) : null;
    }

    /// <summary>The bytes of a range of the loaded file as text (Windows-1252).</summary>
    /// <param name="start">The first offset.</param>
    /// <param name="end">The offset after the last.</param>
    /// <returns>The text.</returns>
    public string Text(int start, int end)
    {
        return EsmStringUtils.DecodeGameText(_bytes.AsSpan(start, end - start));
    }

    /// <summary>The 1-based line of <paramref name="pointer" /> (a CR ends a line); 0 outside the file.</summary>
    /// <param name="pointer">An offset.</param>
    /// <returns>The line.</returns>
    public int LineOf(int pointer)
    {
        if (pointer < 0 || pointer > _bytes.Length)
        {
            return 0;
        }

        var starts = LineStarts;
        var index = Array.BinarySearch(starts, pointer);
        return index >= 0 ? index + 1 : ~index;
    }

    /// <summary>Each line's first offset: 0, then the byte after every CR LF that is not the file's end.</summary>
    public int[] LineStarts => _lineStarts ??= ReadLineStarts();

    /// <summary>
    ///     sub_1bae9, the flag hash, on the text at <paramref name="pointer" />: past bytes at or below 0x20, past one
    ///     <c>&amp;</c>, then <c>h = rol(h, 4) + upper(c)</c> while <c>c &gt; 0x20</c>. Null when it reads past the
    ///     file or the name is empty.
    /// </summary>
    /// <param name="pointer">The text.</param>
    /// <returns>The hash and the name as stored, or null.</returns>
    public (uint Hash, string Name)? FlagAt(int pointer)
    {
        if (SkipSpace(pointer) is not { } p)
        {
            return null;
        }

        if (At(p) == '&')
        {
            p++;
        }

        var start = p;
        while (true)
        {
            var current = At(p);
            if (current < 0)
            {
                return null;
            }

            if (current <= 0x20)
            {
                break;
            }

            p++;
        }

        return p == start ? null : (Hash(_bytes.AsSpan(start, p - start)), Text(start, p));
    }

    /// <summary>The flag hash of a name (no leading <c>&amp;</c>, no space): <see cref="FlagAt" />'s rule.</summary>
    /// <param name="name">The name's bytes.</param>
    /// <returns>The hash.</returns>
    public static uint Hash(ReadOnlySpan<byte> name)
    {
        uint hash = 0;
        foreach (var c in name)
        {
            var upper = c is >= 0x61 and <= 0x7A ? c - 32 : c;
            hash = unchecked(((hash << 4) | (hash >> 28)) + (uint)upper);
        }

        return hash;
    }

    /// <summary>The flag hash of a name written in ASCII.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The hash.</returns>
    public static uint Hash(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Hash(System.Text.Encoding.Latin1.GetBytes(name));
    }

    /// <summary>The bytes of a word as the game compares them (Latin-1, one byte per character).</summary>
    /// <param name="word">The word.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Bytes(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return System.Text.Encoding.Latin1.GetBytes(word);
    }

    private static int Fold(int value)
    {
        return value is >= 0x41 and <= 0x5A ? value + 32 : value;
    }

    private int? BackToReturn(int pointer)
    {
        var p = pointer;
        while (true)
        {
            var current = At(p);
            if (current < 0)
            {
                return null;
            }

            if (current == CarriageReturn)
            {
                return p;
            }

            p--;
        }
    }

    private int[] ReadLineStarts()
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i + 1 < _bytes.Length; i++)
        {
            if (_bytes[i] == CarriageReturn && _bytes[i + 1] == (byte)'\n' && i + 2 < _bytes.Length)
            {
                starts.Add(i + 2);
            }
        }

        return [.. starts];
    }
}
