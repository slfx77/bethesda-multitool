using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     An Oblivion mobile <c>lang_N.txt</c> text table — every line of authored text in the game.
///     Original RE (2026-09-05) over all 13 retail files.
///     <para>
///         Format: records <c>"&lt;id&gt; &lt;text&gt;|"</c> joined by CRLF with NO trailing CRLF,
///         so the file ends on a <c>|</c>. The id is decimal ASCII, one space separates it from the
///         text, and the text never contains <c>|</c>, CR or LF. Ids ascend and are unique within a
///         file. There is no header, no BOM and no record count.
///     </para>
///     <para>
///         Trap — the encoding is ISO-8859-1, not UTF-8. The engine maps each byte to one char with
///         no multi-byte decoding. Every byte of all 13 retail files is below 0x80 so the shipped
///         set is plain ASCII and the two decoders agree today; they stop agreeing the moment a
///         localised build carries a high byte, where UTF-8 would either mangle a pair of Latin-1
///         characters into one or throw. Latin-1 is what the engine does, so Latin-1 is what this
///         reads.
///     </para>
///     <para>
///         What the 13 files are: NOT languages. <c>lang_0</c> is the base table (UI, items,
///         spells, help — 305 records, ids 1..574) and <c>lang_1</c>..<c>lang_12</c> are per-chapter
///         English dialogue overlays loaded by a script's LOADLANG. None of the 12 translates
///         anything: they share only 9 ids with lang_0 and all 9 are byte-identical duplicates
///         ("To Bruma" x5, "Take Artifact" x3, "You recieve the artifact" x1 — the misspelling is
///         retail). Lookup consults lang_0 first, then whichever overlay is in force; an overlay
///         stays loaded across a LOADSCR, which is how the sub-scripts that carry no LOADLANG of
///         their own resolve their ids.
///     </para>
///     <para>
///         Retail census: 546 records over 13 files — lang_0 305 (ids 1..574), then 34, 46, 9, 16,
///         6, 42, 20, 16, 30, 9, 7, 6 for overlays 1..12.
///     </para>
///     <para>
///         The China builds carry binary tables instead (<see cref="ParseBinary" />; Read in their
///         loaders, Measured on all 14 retail files, 2026-11-11): a big-endian u16 record count, then
///         per record a big-endian s16 id, a big-endian u16 byte length and that many bytes of Java
///         modified UTF-8. China 2007-9-20 ships <c>lang_0.dat</c> to <c>lang_12.dat</c> with the
///         English ids and the English counts (546 records), looked up as the text tables are: by
///         stored id, base table first, then the overlay in force. China 2007-9-10 ships one
///         <c>lang.dat</c> (574 records) that its loader reads once; its getter answers by record
///         position, 1-based, the stored ids are never read, and its LOADLANG reads its operands and
///         discards them, so no overlay is ever in force. Trap: the stored id of <c>lang.dat</c> is
///         the lookup id minus one (0..573 on the retail file), so keying it by stored id shifts every
///         text by one.
///     </para>
/// </summary>
internal sealed class OblivionMobileLang
{
    /// <summary>Ends a record's text.</summary>
    public const byte RecordTerminator = (byte)'|';

    /// <summary>Separates the decimal id from the text.</summary>
    public const byte IdSeparator = (byte)' ';

    /// <summary>
    ///     The China 2007-9-10 build's one text table, the only binary table looked up by record
    ///     position (its loader hard-codes the name).
    /// </summary>
    public const string SingleTableFileName = "lang.dat";

    /// <summary>The big-endian u16 record count that opens a binary table.</summary>
    public const int BinaryCountLength = 2;

    /// <summary>A binary record's header: a big-endian s16 id, then a big-endian u16 byte length.</summary>
    public const int BinaryRecordHeaderLength = 4;

    private readonly Dictionary<int, string> _byId;

    private OblivionMobileLang(
        string name, int index, IReadOnlyList<OblivionMobileLangString> strings, bool lookupByPosition)
    {
        Name = name;
        Index = index;
        Strings = strings;
        LookupByPosition = lookupByPosition;

        // The engine indexes a plain array by id, so a repeated id would leave the LAST text in
        // place. No retail file repeats one; this keeps the same answer if one ever does.
        _byId = new Dictionary<int, string>(strings.Count);
        foreach (var entry in strings)
        {
            _byId[entry.Id] = entry.Text;
        }
    }

    /// <summary>Source file name, for messages.</summary>
    public string Name { get; }

    /// <summary>
    ///     The <c>N</c> of <c>lang_N.txt</c> — 0 for the base table, 1..12 for a chapter overlay,
    ///     or -1 when the name does not carry one (this is a naming convention, not a field in the
    ///     file, so a renamed fixture reports -1 rather than a wrong index), and 0 for the China
    ///     2007-9-10 build's single <c>lang.dat</c>.
    /// </summary>
    public int Index { get; }

    /// <summary>
    ///     True only for the China 2007-9-10 <c>lang.dat</c>: its engine answers an id by record
    ///     position (1-based) and keeps no overlay, so every <see cref="OblivionMobileLangString.Id" />
    ///     here is a position and <see cref="OblivionMobileLangString.StoredId" /> is what the file stores.
    /// </summary>
    public bool LookupByPosition { get; }

    /// <summary>Records in file order, which is ascending id order on every retail file.</summary>
    public IReadOnlyList<OblivionMobileLangString> Strings { get; }

    /// <summary>The highest id present, or -1 when the table is empty.</summary>
    public int MaxId => Strings.Count == 0 ? -1 : Strings.Max(s => s.Id);

    /// <summary>
    ///     Reads a table. Throws <see cref="InvalidDataException" /> naming the file and the byte
    ///     position for a record with no <c>|</c> terminator, a record whose id is not decimal
    ///     ASCII, a separator between records that is not exactly CRLF, or a trailing CRLF (the
    ///     file must end on the terminator).
    /// </summary>
    public static OblivionMobileLang Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var strings = new List<OblivionMobileLangString>();
        var position = 0;
        while (position < bytes.Length)
        {
            var recordStart = position;
            var terminator = bytes[position..].IndexOf(RecordTerminator);
            if (terminator < 0)
            {
                throw new InvalidDataException(
                    $"'{name}': the record starting at byte {recordStart} has no '|' terminator before the end of the {bytes.Length}-byte file.");
            }

            terminator += position;
            strings.Add(ReadRecord(bytes[recordStart..terminator], name, recordStart));
            position = terminator + 1;
            if (position >= bytes.Length)
            {
                break;
            }

            RequireLineBreak(bytes, name, ref position);
        }

        return new OblivionMobileLang(name, IndexFromName(name), strings, false);
    }

    /// <summary>
    ///     Reads a binary table of a China build (<c>lang_N.dat</c> or <c>lang.dat</c>; layout in the
    ///     class summary). The rule comes from the file name, because each loader hard-codes its own:
    ///     a file named exactly <c>lang.dat</c> is keyed by 1-based record position, with index 0 and
    ///     <see cref="LookupByPosition" /> true; any other name is keyed by its stored ids, with the
    ///     index of its <c>lang_N</c> name (or -1). Each record's offset is its first text byte.
    ///     Stricter than the engine in three stated ways: bytes after the last record throw (the engine
    ///     stops reading), a header or text that runs past the end throws, and a malformed text throws
    ///     (for both the engine's loader stops and keeps what it has read). Throws
    ///     <see cref="InvalidDataException" /> naming the file for a file too short for its count, a header or
    ///     text that runs past the end, trailing bytes, or a text that is not Java modified UTF-8.
    /// </summary>
    public static OblivionMobileLang ParseBinary(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (bytes.Length < BinaryCountLength)
        {
            throw new InvalidDataException(
                $"'{name}': the {bytes.Length}-byte file is too short for the {BinaryCountLength}-byte record count.");
        }

        var byPosition = Path.GetFileName(name).Equals(SingleTableFileName, StringComparison.OrdinalIgnoreCase);
        int count = BinaryPrimitives.ReadUInt16BigEndian(bytes);
        var strings = new List<OblivionMobileLangString>(count);
        var position = BinaryCountLength;
        for (var record = 0; record < count; record++)
        {
            if (position + BinaryRecordHeaderLength > bytes.Length)
            {
                throw new InvalidDataException(
                    $"'{name}': record {record} of {count} needs its {BinaryRecordHeaderLength}-byte header at byte "
                    + $"{position}, past the {bytes.Length}-byte file.");
            }

            int storedId = BinaryPrimitives.ReadInt16BigEndian(bytes.Slice(position, 2));
            int length = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(position + 2, 2));
            position += BinaryRecordHeaderLength;
            if (position + length > bytes.Length)
            {
                throw new InvalidDataException(
                    $"'{name}': record {record} of {count} declares {length} text bytes at byte {position}, past the "
                    + $"{bytes.Length}-byte file.");
            }

            var text = DecodeModifiedUtf8(bytes.Slice(position, length), name, record, position);
            strings.Add(new OblivionMobileLangString(byPosition ? record + 1 : storedId, text, position, storedId));
            position += length;
        }

        if (position != bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': {bytes.Length - position} byte(s) follow the last of the {count} record(s), at byte "
                + $"{position}; a table ends on its last record.");
        }

        return new OblivionMobileLang(name, byPosition ? 0 : IndexFromName(name), strings, byPosition);
    }

    /// <summary>
    ///     Reads <c>start.txt</c>, the pre-table boot strings: <c>|</c>-terminated entries with no
    ///     line breaks at all, indexed by ordinal. Retail carries 5 ("Loading", "Press any key",
    ///     "Resume game?", "Yes", "Exit"). Same throws as <see cref="Parse" /> for a missing
    ///     terminator; entries here have no id, so nothing is parsed as a number.
    /// </summary>
    public static IReadOnlyList<string> ParseStartText(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var entries = new List<string>();
        var position = 0;
        while (position < bytes.Length)
        {
            var terminator = bytes[position..].IndexOf(RecordTerminator);
            if (terminator < 0)
            {
                throw new InvalidDataException(
                    $"'{name}': the entry starting at byte {position} has no '|' terminator before the end of the {bytes.Length}-byte file.");
            }

            terminator += position;
            entries.Add(Encoding.Latin1.GetString(bytes[position..terminator]));
            position = terminator + 1;
        }

        return entries;
    }

    /// <summary>The text for <paramref name="id" />, or null when this table does not carry it.</summary>
    public string? Find(int id)
    {
        return _byId.GetValueOrDefault(id);
    }

    /// <summary>
    ///     True when this table carries <paramref name="id" />. On a miss <paramref name="text" />
    ///     is the empty string, which is what the engine's array-of-strings lookup yields.
    /// </summary>
    public bool TryGetText(int id, out string text)
    {
        if (_byId.TryGetValue(id, out var found))
        {
            text = found;
            return true;
        }

        text = string.Empty;
        return false;
    }

    private static OblivionMobileLangString ReadRecord(ReadOnlySpan<byte> record, string name, int recordStart)
    {
        var digits = 0;
        while (digits < record.Length && record[digits] is >= (byte)'0' and <= (byte)'9')
        {
            digits++;
        }

        if (digits == 0)
        {
            throw new InvalidDataException(
                $"'{name}': the record at byte {recordStart} does not start with a decimal id.");
        }

        var id = int.Parse(Encoding.Latin1.GetString(record[..digits]), CultureInfo.InvariantCulture);
        var textStart = digits;
        if (textStart < record.Length && record[textStart] == IdSeparator)
        {
            textStart++;
        }
        else if (textStart < record.Length)
        {
            throw new InvalidDataException(
                $"'{name}': the record at byte {recordStart} has '{(char)record[textStart]}' after its id where a single space belongs.");
        }

        var text = record[textStart..];
        var breakAt = text.IndexOfAny((byte)'\r', (byte)'\n');
        if (breakAt >= 0)
        {
            throw new InvalidDataException(
                $"'{name}': the record at byte {recordStart} contains a line break at byte {recordStart + textStart + breakAt}, before its '|'.");
        }

        return new OblivionMobileLangString(id, Encoding.Latin1.GetString(text), recordStart + textStart, id);
    }

    /// <summary>
    ///     Decodes Java's modified UTF-8 (the published <c>DataInput.readUTF</c> form): one UTF-16
    ///     unit per group, a byte below 0x80 (0x00 included) alone, <c>110xxxxx 10xxxxxx</c>, or
    ///     <c>1110xxxx 10xxxxxx 10xxxxxx</c>. A lead <c>10xxxxxx</c> or <c>1111xxxx</c>, a bad
    ///     continuation byte and a group cut by the end of the text are malformed; overlong forms
    ///     pass, as in the engine's reader. Unlike <see cref="Encoding.UTF8" />, <c>C0 80</c> is
    ///     U+0000 and a surrogate is carried as its own three-byte group.
    /// </summary>
    private static string DecodeModifiedUtf8(ReadOnlySpan<byte> text, string name, int record, int offset)
    {
        var units = new char[text.Length];
        var count = 0;
        var index = 0;
        while (index < text.Length)
        {
            int lead = text[index];
            var size = (lead >> 4) switch
            {
                <= 7 => 1,
                12 or 13 => 2,
                14 => 3,
                _ => 0
            };
            if (size == 0
                || index + size > text.Length
                || (size >= 2 && (text[index + 1] & 0xC0) != 0x80)
                || (size == 3 && (text[index + 2] & 0xC0) != 0x80))
            {
                throw new InvalidDataException(
                    $"'{name}': the text of record {record} is not Java modified UTF-8 at byte {offset + index}.");
            }

            units[count++] = size switch
            {
                1 => (char)lead,
                2 => (char)(((lead & 0x1F) << 6) | (text[index + 1] & 0x3F)),
                _ => (char)(((lead & 0x0F) << 12) | ((text[index + 1] & 0x3F) << 6) | (text[index + 2] & 0x3F))
            };
            index += size;
        }

        return new string(units, 0, count);
    }

    private static void RequireLineBreak(ReadOnlySpan<byte> bytes, string name, ref int position)
    {
        if (position + 2 > bytes.Length || bytes[position] != (byte)'\r' || bytes[position + 1] != (byte)'\n')
        {
            throw new InvalidDataException(
                $"'{name}': records are joined by CRLF, but byte {position} starts {Describe(bytes, position)}.");
        }

        position += 2;
        if (position >= bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}': the file ends with a trailing CRLF at byte {position - 2}; it must end on the last record's '|'.");
        }
    }

    private static string Describe(ReadOnlySpan<byte> bytes, int position)
    {
        return position + 1 < bytes.Length
            ? $"{bytes[position]:X2} {bytes[position + 1]:X2}"
            : $"{bytes[position]:X2} at the end of the file";
    }

    /// <summary>Recognizes the numbered chapter tables and the positional Chinese table by leaf name.</summary>
    public static bool IsTableFileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var extension = Path.GetExtension(name);
        return name.Equals(SingleTableFileName, StringComparison.OrdinalIgnoreCase) ||
               ((extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".dat", StringComparison.OrdinalIgnoreCase)) && IndexFromName(name) >= 0);
    }

    private static int IndexFromName(string name)
    {
        var fileName = Path.GetFileNameWithoutExtension(name);
        const string prefix = "lang_";
        return fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
               && int.TryParse(fileName.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                   out var index)
            ? index
            : -1;
    }
}

/// <summary>One text record.</summary>
/// <param name="Id">
///     The id the scripts look up: the stored id, except in the China 2007-9-10 <c>lang.dat</c>, where it is the
///     record's 1-based position.
/// </param>
/// <param name="Text">
///     The text, decoded as ISO-8859-1 from a <c>lang_N.txt</c> table, as Java modified UTF-8 from a <c>.dat</c> table.
/// </param>
/// <param name="Offset">
///     Byte offset of the first text byte (in a <c>.txt</c> table past the id and its space, in a <c>.dat</c> table past
///     the record's 4-byte header).
/// </param>
/// <param name="StoredId">
///     The id the file stores; equal to <paramref name="Id" /> except in <c>lang.dat</c>, whose engine never reads it
///     (<paramref name="Id" /> minus 1 on the retail file).
/// </param>
internal sealed record OblivionMobileLangString(int Id, string Text, int Offset, int StoredId);
