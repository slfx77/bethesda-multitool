using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One of the two name tables of a Fallout <c>.INT</c> (BIG-endian): a u32 size, then entries of a u16 length and
///     that many bytes of NUL-padded text (the length is even on all 21,261 Fallout and 66,678 Fallout 2 identifier
///     entries), then the terminator word FFFFFFFF. The string table may instead be the single word FFFFFFFF, its form
///     when a script has no strings (830 of 952 Fallout scripts, 451 of 1,443 Fallout 2 scripts).
///     <para>
///         An entry is addressed by the offset of its TEXT relative to the table's size word: a procedure's name and
///         the name operand of 0x8014 to 0x8017 are relative to the identifier table (T), a 9001 operand to the string
///         table's size word (S + 4, where S = T + 4 + the identifier table's size is the identifier terminator).
///         Read in FALLOUTW 0x45ba68 (T at prog+0x34, S at prog+0x2C) and the string getter 0x45bb0c (REPORT.md part 1;
///         VERIFY.md V1).
///     </para>
///     <para>
///         An entry's text is decoded as the games' font draws text (<see cref="FalloutText" />), as a message file's
///         is. No identifier or string of the 952 Fallout and 1,443 Fallout 2 scripts of the six installs measured
///         holds a byte from 0x80, and the only control bytes are 156 line feeds in Fallout 2 strings, kept
///         (F12-TEXT-GLYPHS measure/g7), so every shipped entry reads as it read as Latin-1.
///     </para>
/// </summary>
internal sealed class FalloutScriptTable
{
    /// <summary>The terminator word, and the whole of a string table that holds no strings.</summary>
    public const uint Terminator = 0xFFFFFFFF;

    private readonly Dictionary<int, string> _entries;

    private FalloutScriptTable(int offset, uint? size, Dictionary<int, string> entries, bool terminatorStands, int end)
    {
        Offset = offset;
        Size = size;
        _entries = entries;
        TerminatorStands = terminatorStands;
        End = end;
    }

    /// <summary>The file offset of the table's size word.</summary>
    public int Offset { get; }

    /// <summary>The size word; null when the table is the single word FFFFFFFF.</summary>
    public uint? Size { get; }

    /// <summary>The entries by the offset of their text relative to <see cref="Offset" />, in file order.</summary>
    public IReadOnlyDictionary<int, string> Entries => _entries;

    /// <summary>How many entries the table holds.</summary>
    public int Count => _entries.Count;

    /// <summary>Whether the word after the entries is FFFFFFFF (true for the single-word form).</summary>
    public bool TerminatorStands { get; }

    /// <summary>The file offset after the table: after its terminator word, or after the single word.</summary>
    public int End { get; }

    /// <summary>The entry whose text starts at <paramref name="relativeOffset" />, or null.</summary>
    /// <param name="relativeOffset">An offset relative to the table's size word.</param>
    /// <returns>The text up to its first NUL, or null when no entry starts there.</returns>
    public string? Find(long relativeOffset)
    {
        return relativeOffset is >= 0 and <= int.MaxValue && _entries.TryGetValue((int)relativeOffset, out var text)
            ? text
            : null;
    }

    /// <summary>
    ///     Reads a table at <paramref name="offset" />; fails only when it cannot be located inside the file.
    /// </summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="offset">The size word's offset.</param>
    /// <param name="allowSingleWord">Whether the single-word form (no entries) is accepted.</param>
    /// <param name="table">The table.</param>
    /// <param name="error">Why it could not be read.</param>
    /// <returns>True when the table was read.</returns>
    public static bool TryRead(
        ReadOnlySpan<byte> bytes, int offset, bool allowSingleWord, out FalloutScriptTable table, out string error)
    {
        table = null!;
        if (offset < 0 || (long)offset + 4 > bytes.Length)
        {
            error = $"the table at 0x{offset:X} starts past the end of the file ({bytes.Length} bytes)";
            return false;
        }

        var size = BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);
        if (size == Terminator)
        {
            if (!allowSingleWord)
            {
                error = $"the table at 0x{offset:X} is the single word FFFFFFFF, which this table cannot be";
                return false;
            }

            table = new FalloutScriptTable(offset, null, [], true, offset + 4);
            error = string.Empty;
            return true;
        }

        var end = (long)offset + 4 + size;
        if (end + 4 > bytes.Length)
        {
            error = $"the table at 0x{offset:X} declares {size} bytes, past the end of the file ({bytes.Length} bytes)";
            return false;
        }

        var entries = new Dictionary<int, string>();
        var position = offset + 4;
        while (position < end)
        {
            if (position + 2 > end)
            {
                error = $"the entry at 0x{position:X} has no room for its length inside the table";
                return false;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[position..]);
            if (position + 2 + length > end)
            {
                error = $"the entry at 0x{position:X} ({length} bytes) runs past the table's end 0x{end:X}";
                return false;
            }

            var text = bytes.Slice(position + 2, length);
            var nul = text.IndexOf((byte)0);
            entries[position + 2 - offset] = FalloutText.Decode(nul < 0 ? text : text[..nul]);
            position += 2 + length;
        }

        var terminatorStands = BinaryPrimitives.ReadUInt32BigEndian(bytes[(int)end..]) == Terminator;
        table = new FalloutScriptTable(offset, size, entries, terminatorStands, (int)end + 4);
        error = string.Empty;
        return true;
    }
}
