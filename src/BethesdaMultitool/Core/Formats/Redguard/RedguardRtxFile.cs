using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Redguard's <c>ENGLISH.RTX</c> — the game's text database with the voice acting embedded:
///     every line of dialogue, examine text and menu string, keyed by the 4-character label the
///     scripts pass in their <c>07 cccc</c> immediates. Original RE, measured 2026-09-05 on the
///     184,687,877-byte retail file; the MIT exporter has no reader for it.
///     <para>
///         House IFF style once more, with an index bolted on the end. Records are
///         <c>tag + BIG-endian u32 length + payload</c> and tile the file from offset 0 with zero
///         gaps — 4,866 of them, ending exactly at a 4-byte <c>"END "</c>. After that comes the
///         index: <c>count × (tag, LE u32 payloadOffset, LE u32 length)</c> in no particular order,
///         closed by <c>"RNAV" + LE u32 indexOffset + LE u32 count</c> — twelve bytes that
///         account for the file to the byte (<c>indexOffset + 12·count + 12 == fileLength</c>).
///     </para>
///     <para>
///         A payload is <c>u16 kind</c> (big-endian: 0x0001 voiced, 0x0000 text only), a LE u32
///         text length, the text itself — the line as shown on screen — and, when voiced, the same
///         27-byte <see cref="RedguardPcmHeader" /> as <c>MAIN.SFX</c> followed by its samples;
///         <c>6 + textLength + 27 + sampleBytes == length</c> on every voiced record. Retail: 3,933
///         voiced lines, 933 text-only; 4,159 of the 4,168 distinct script labels resolve here.
///     </para>
///     <para>
///         The file is read through its index — the text and headers are gathered at open (one
///         short read per record) and samples are fetched on demand, so nothing holds 184 MB.
///     </para>
/// </summary>
internal sealed class RedguardRtxFile : IDisposable
{
    /// <summary>Retail file name.</summary>
    public const string FileName = "ENGLISH.RTX";

    /// <summary>Bytes in a record header: a 4-char tag and a big-endian length.</summary>
    public const int RecordHeaderLength = 8;

    /// <summary>Bytes in one index entry: tag, payload offset, length.</summary>
    public const int IndexEntryLength = 12;

    /// <summary>Bytes of the <c>RNAV</c> trailer: tag, index offset, entry count.</summary>
    public const int TrailerLength = 12;

    /// <summary>Bytes of payload before the text: the kind word and the text length.</summary>
    public const int PayloadPrologueLength = 6;

    /// <summary>The kind word that says a record carries a sound after its text.</summary>
    public const ushort VoicedKind = 0x0001;

    private readonly Dictionary<string, RedguardRtxEntry> _byTag;

    private readonly FileStream _stream;

    private RedguardRtxFile(string name, FileStream stream, IReadOnlyList<RedguardRtxEntry> entries)
    {
        Name = name;
        _stream = stream;
        Entries = entries;
        _byTag = new Dictionary<string, RedguardRtxEntry>(entries.Count, StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            _byTag.TryAdd(entry.Tag, entry);
        }
    }

    /// <summary>Source file name, for messages.</summary>
    public string Name { get; }

    /// <summary>Every record, in FILE order (the index's own order is not meaningful).</summary>
    public IReadOnlyList<RedguardRtxEntry> Entries { get; }

    public void Dispose()
    {
        _stream.Dispose();
    }

    /// <summary>Content probe: a record tag is four printable characters and the file ends in the trailer's count.</summary>
    public static bool IsRtxFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < RecordHeaderLength + 4 + TrailerLength)
            {
                return false;
            }

            Span<byte> trailer = stackalloc byte[TrailerLength];
            stream.Position = stream.Length - TrailerLength;
            stream.ReadExactly(trailer);
            return trailer[..4].SequenceEqual("RNAV"u8);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Opens the database, reading its index and every record's text and sound header.</summary>
    public static RedguardRtxFile Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = Path.GetFileName(path);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return new RedguardRtxFile(name, stream, ReadIndex(stream, name));
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>The record for a 4-character tag, or null.</summary>
    public RedguardRtxEntry? Find(string tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        return _byTag.GetValueOrDefault(tag);
    }

    /// <summary>The raw PCM of a voiced record — WAV-convention bytes at its header's depth and rate.</summary>
    public byte[] ReadSamples(RedguardRtxEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Sound is not { } sound)
        {
            throw new InvalidOperationException($"{Name}: '{entry.Tag}' is a text-only record.");
        }

        var bytes = new byte[sound.ByteLength];
        _stream.Position = entry.SampleOffset;
        _stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    ///     Reads the record tagged <paramref name="tag" /> through the index alone: the trailer, the index, then that
    ///     one record's head, checked as <see cref="Open" /> checks every head, and its samples when it is voiced.
    ///     Explore &gt; Data &gt; Records plays an <c>RTXT</c> record's line this way: a handful of reads, where
    ///     <see cref="Open" /> reads the head of every record (4,866 spread over the 184,687,877-byte retail file).
    ///     Unlike <see cref="Open" /> it does not prove that the records tile the file. A tag the index holds twice
    ///     resolves to the copy FIRST in file order, the one <see cref="Find" /> returns, and the entry's
    ///     <see cref="RedguardRtxEntry.Index" /> is its position in file order, as <see cref="Open" /> numbers it.
    /// </summary>
    /// <param name="stream">The database, readable and seekable; the caller keeps it.</param>
    /// <param name="name">The file name, for messages.</param>
    /// <param name="tag">The 4-character tag.</param>
    /// <returns>The record and its samples, or null when no record carries the tag.</returns>
    /// <exception cref="InvalidDataException">The trailer, the index or the record breaks the format.</exception>
    [SuppressMessage("Performance", "CA1859", Justification = "Tests read MemoryStream databases.")]
    public static RedguardRtxLine? ReadLine(Stream stream, string name, string tag)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(tag);

        var (index, count, recordsEnd) = ReadTrailerAndIndex(stream, name);
        var found = -1;
        long foundOffset = 0;
        for (var i = 0; i < count; i++)
        {
            var slot = index.AsSpan(i * IndexEntryLength, IndexEntryLength);
            long offset = BinaryPrimitives.ReadUInt32LittleEndian(slot[4..]);
            if (string.Equals(Encoding.ASCII.GetString(slot[..4]), tag, StringComparison.Ordinal) &&
                (found < 0 || offset < foundOffset))
            {
                found = i;
                foundOffset = offset;
            }
        }

        if (found < 0)
        {
            return null;
        }

        // The file-order position: how many records start before this one.
        var position = 0;
        for (var i = 0; i < count; i++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(i * IndexEntryLength + 4, 4)) < foundOffset)
            {
                position++;
            }
        }

        var entry = ReadRecord(stream, name, position, index.AsSpan(found * IndexEntryLength, IndexEntryLength),
            recordsEnd);
        if (entry.Sound is not { } sound)
        {
            return new RedguardRtxLine(entry, []);
        }

        var samples = new byte[sound.ByteLength];
        stream.Position = entry.SampleOffset;
        stream.ReadExactly(samples);
        return new RedguardRtxLine(entry, samples);
    }

    /// <summary>
    ///     Reads and checks the <c>RNAV</c> trailer, the <c>"END "</c> before the index and the index itself: the index
    ///     bytes, its entry count and the offset where the record area ends.
    /// </summary>
    private static (byte[] Index, uint Count, long RecordsEnd) ReadTrailerAndIndex(Stream stream, string name)
    {
        var length = stream.Length;
        if (length < RecordHeaderLength + 4 + TrailerLength)
        {
            throw new InvalidDataException($"{name}: {length} bytes is too short to be a text database.");
        }

        Span<byte> trailer = stackalloc byte[TrailerLength];
        stream.Position = length - TrailerLength;
        stream.ReadExactly(trailer);
        if (!trailer[..4].SequenceEqual("RNAV"u8))
        {
            throw new InvalidDataException($"{name}: no RNAV trailer.");
        }

        var indexOffset = BinaryPrimitives.ReadUInt32LittleEndian(trailer[4..]);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(trailer[8..]);
        if (indexOffset + (long)count * IndexEntryLength + TrailerLength != length)
        {
            throw new InvalidDataException(
                $"{name}: index at {indexOffset} with {count} entries does not account for the {length}-byte file.");
        }

        var recordsEnd = (long)indexOffset - 4;
        Span<byte> end = stackalloc byte[4];
        stream.Position = recordsEnd;
        stream.ReadExactly(end);
        if (!end.SequenceEqual("END "u8))
        {
            throw new InvalidDataException($"{name}: no \"END \" before the index.");
        }

        var index = new byte[count * IndexEntryLength];
        stream.Position = indexOffset;
        stream.ReadExactly(index);
        return (index, count, recordsEnd);
    }

    /// <summary>
    ///     Reads the record one index slot points at (its header, prologue, text and, when voiced, its sound header)
    ///     and checks it against the slot: the tag and length agree, the kind exists and the parts total the length.
    /// </summary>
    /// <param name="stream">The database.</param>
    /// <param name="name">The file name, for messages.</param>
    /// <param name="number">The entry's <see cref="RedguardRtxEntry.Index" />.</param>
    /// <param name="slot">The 12-byte index slot: tag, payload offset, length.</param>
    /// <param name="recordsEnd">Where the record area ends (the <c>"END "</c>).</param>
    private static RedguardRtxEntry ReadRecord(Stream stream, string name, int number, ReadOnlySpan<byte> slot,
        long recordsEnd)
    {
        var tag = Encoding.ASCII.GetString(slot[..4]);
        long payloadOffset = BinaryPrimitives.ReadUInt32LittleEndian(slot[4..]);
        var recordLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(slot[8..]);
        if (payloadOffset < RecordHeaderLength || payloadOffset + recordLength > recordsEnd)
        {
            throw new InvalidDataException($"{name}: index entry '{tag}' points outside the record area.");
        }

        var head = new byte[RecordHeaderLength + PayloadPrologueLength];
        stream.Position = payloadOffset - RecordHeaderLength;
        stream.ReadExactly(head);
        if (!head.AsSpan(0, 4).SequenceEqual(slot[..4]) ||
            BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(4)) != (uint)recordLength)
        {
            throw new InvalidDataException(
                $"{name}: index entry '{tag}' disagrees with the record header at {payloadOffset - 8}.");
        }

        var kind = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(8));
        var textLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(10));
        if (kind > VoicedKind || PayloadPrologueLength + textLength > recordLength)
        {
            throw new InvalidDataException(
                $"{name}: record '{tag}' has kind {kind} and a {textLength}-byte text in {recordLength} bytes.");
        }

        var textBytes = new byte[textLength];
        stream.ReadExactly(textBytes);
        var text = Encoding.Latin1.GetString(textBytes);

        RedguardPcmHeader? sound = null;
        long sampleOffset = 0;
        var consumed = PayloadPrologueLength + textLength;
        if (kind == VoicedKind)
        {
            var pcm = new byte[RedguardPcmHeader.Length];
            stream.ReadExactly(pcm);
            var header = RedguardPcmHeader.Read(pcm, $"{name}: record '{tag}'");
            consumed += RedguardPcmHeader.Length + header.ByteLength;
            sound = header;
            sampleOffset = payloadOffset + PayloadPrologueLength + textLength + RedguardPcmHeader.Length;
        }

        if (consumed != recordLength)
        {
            throw new InvalidDataException(
                $"{name}: record '{tag}' declares {recordLength} bytes but its parts total {consumed}.");
        }

        return new RedguardRtxEntry(number, tag, payloadOffset, recordLength, text, sound, sampleOffset);
    }

    private static List<RedguardRtxEntry> ReadIndex(FileStream stream, string name)
    {
        var (index, count, recordsEnd) = ReadTrailerAndIndex(stream, name);

        // Read each record's head through the index; then prove the records tile [0, END) exactly.
        var entries = new List<RedguardRtxEntry>((int)count);
        for (var i = 0; i < count; i++)
        {
            entries.Add(ReadRecord(stream, name, i, index.AsSpan(i * IndexEntryLength, IndexEntryLength),
                recordsEnd));
        }

        entries.Sort((a, b) => a.PayloadOffset.CompareTo(b.PayloadOffset));
        long expected = RecordHeaderLength;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].PayloadOffset != expected)
            {
                throw new InvalidDataException(
                    $"{name}: records do not tile — '{entries[i].Tag}' starts at {entries[i].PayloadOffset}, expected {expected}.");
            }

            expected = entries[i].PayloadOffset + entries[i].Length + RecordHeaderLength;
            entries[i] = entries[i] with { Index = i };
        }

        if (expected - RecordHeaderLength != recordsEnd)
        {
            throw new InvalidDataException(
                $"{name}: records end at {expected - RecordHeaderLength}, but \"END \" sits at {recordsEnd}.");
        }

        return entries;
    }
}

/// <summary>
///     One text-database record. <see cref="Text" /> is the line as shown on screen (upper-case
///     retail dialogue, examine text, menu strings); <see cref="Sound" /> is present on voiced lines.
/// </summary>
internal sealed record RedguardRtxEntry(
    int Index,
    string Tag,
    long PayloadOffset,
    int Length,
    string Text,
    RedguardPcmHeader? Sound,
    long SampleOffset)
{
    /// <summary>True when the record carries voice acting after its text.</summary>
    public bool IsVoiced => Sound is not null;
}

/// <summary>
///     One record read on its own (<see cref="RedguardRtxFile.ReadLine" />): the entry and its raw PCM, WAV-convention
///     bytes at the entry's depth and rate, empty for a text-only record.
/// </summary>
internal sealed record RedguardRtxLine(RedguardRtxEntry Entry, byte[] Samples);
