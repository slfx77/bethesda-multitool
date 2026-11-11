namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

/// <summary>
///     An optional sink for <see cref="SchemaRecordDecoder.Decode" /> that counts, per record type, member path and
///     <see cref="SchemaDecodeIssue" />, what the decode left unexplained (SF-SCHEMA rule R-D8). It is filled only for
///     Starfield records (the other games decode exactly as before and report nothing), and it never changes the decoded
///     tree. The admission test of the Starfield gate (R-G2) requires Unmatched, Leftover and Truncated to stay zero over
///     every record of a gated type; Opaque, OutOfOrder and GroupEnded are reported, not failures.
///     <para>Not thread-safe: use one sink per decoding thread.</para>
/// </summary>
public sealed class SchemaDecodeDiagnostics
{
    private readonly Dictionary<(string RecordType, string Path, SchemaDecodeIssue Issue), Entry> _entries = new();

    /// <summary>Every (record type, path, issue) seen, with its occurrence count and the bytes involved.</summary>
    public IReadOnlyDictionary<(string RecordType, string Path, SchemaDecodeIssue Issue), Entry> Entries => _entries;

    /// <summary>Counts one occurrence; <paramref name="bytes" /> is the payload size the issue concerns (0 when none).</summary>
    public void Record(string recordType, string path, SchemaDecodeIssue issue, int bytes)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        ArgumentNullException.ThrowIfNull(path);
        var key = (recordType, path, issue);
        _entries[key] = _entries.TryGetValue(key, out var entry)
            ? entry with { Count = entry.Count + 1, Bytes = entry.Bytes + Math.Max(bytes, 0) }
            : new Entry(1, Math.Max(bytes, 0));
    }

    /// <summary>The total occurrences of one issue, over every record type and path.</summary>
    public long Count(SchemaDecodeIssue issue)
    {
        return _entries.Where(e => e.Key.Issue == issue).Sum(e => e.Value.Count);
    }

    /// <summary>The total occurrences of one issue for one record type.</summary>
    public long Count(string recordType, SchemaDecodeIssue issue)
    {
        return _entries.Where(e => e.Key.Issue == issue &&
                                   string.Equals(e.Key.RecordType, recordType, StringComparison.Ordinal))
            .Sum(e => e.Value.Count);
    }

    /// <summary>Adds every count of <paramref name="other" /> into this sink.</summary>
    public void Add(SchemaDecodeDiagnostics other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (var (key, value) in other._entries)
        {
            _entries[key] = _entries.TryGetValue(key, out var entry)
                ? entry with { Count = entry.Count + value.Count, Bytes = entry.Bytes + value.Bytes }
                : value;
        }
    }

    /// <summary>One counter: how often the issue occurred and the bytes it concerned.</summary>
    public sealed record Entry(long Count, long Bytes);
}
