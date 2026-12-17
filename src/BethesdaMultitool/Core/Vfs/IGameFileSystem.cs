namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     One resolvable game file. <see cref="Path" /> is the normalized Data-relative virtual path
///     (backslash separators). <see cref="Size" /> is the size as stored in the source — the
///     on-disk size for loose files, the uncompressed size for BA2 entries, and the stored
///     (possibly compressed) payload size for BSA entries, whose true uncompressed size is only
///     known at extraction. <see cref="Source" /> labels where the winning copy lives (archive
///     path or loose root) for diagnostics. <see cref="LastWriteTimeUtc" /> is that copy's last
///     write time when the source states one: a loose file's listing and stat do, from the file
///     information they already read; an archive entry has none.
/// </summary>
public sealed record GameFileEntry(string Path, long Size, string Source)
{
    /// <summary>
    ///     The winning copy's last write time in UTC, or null when the source states none: an archive
    ///     entry, and a bounded read's result, which describes the bytes read rather than restating
    ///     the listing.
    /// </summary>
    public DateTime? LastWriteTimeUtc { get; init; }

    /// <summary>True when Size includes archive framing or compression and cannot describe the decoded stream.</summary>
    public bool HasStoredSizeOnly { get; init; }

    /// <summary>
    ///     The address that opens this entry as a model of a container, where its path is only a name to show: a model
    ///     inside a member of an Oblivion PSP pack. Null for every file.
    /// </summary>
    public string? ModelAddress { get; init; }
}

/// <summary>
///     One successfully bounded payload or prefix read together with the exact layer that supplied it.
///     Keeping provenance beside the bytes prevents a layered read that falls through an
///     unextractable override from being mislabeled with the earlier layer's metadata.
/// </summary>
public sealed record GameFileReadResult(GameFileEntry Entry, byte[] Data)
{
    internal static GameFileReadResult ReadPrefix(GameFileEntry entry, Stream stream, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var head = new byte[(int)Math.Min(stream.Length, count)];
        stream.ReadExactly(head);
        return new GameFileReadResult(entry, head);
    }
}

/// <summary>
///     A deterministic prefix page. <see cref="IsTruncated" /> means at least one matching entry
///     was deliberately not materialized, so callers that require a complete subtree must fail
///     closed instead of treating <see cref="Entries" /> as a complete catalog.
/// </summary>
public sealed record GameFileEnumerationPage(
    IReadOnlyList<GameFileEntry> Entries,
    bool IsTruncated);

/// <summary>
///     A read-only virtual filesystem over game assets — one BSA, one BA2, a loose-file Data
///     directory, or an ordered layering of all three (see <see cref="LayeredGameFileSystem" />).
///     This is the shared API the archive formats are parsed through, so consumers stop caring
///     which container a path lives in.
///     <para>
///         <b>Read thread-safety contract:</b> after construction and before retirement, reads are
///         safe for concurrent use from any number of threads without external locking. Archive implementations sit on
///         memory-mapped files with position-independent reads (the same substrate the 3D viewer's
///         parallel mesh/texture workers already rely on), so N threads may read N different files
///         at once. Implementations must not add locks around reads.
///     </para>
///     <para>
///         <b>Required ownership contract:</b> the owner drains all borrowed filesystem/reader
///         users before disposal; concurrent reads and disposal are not a supported lifetime.
///         Retirement must close new read/open admission independently of cleanup success. A
///         failed release must retain the same resource identity for explicit retry, and callers
///         must retain the disposing owner until cleanup succeeds. A synchronous overlapping or
///         reentrant release may reject as in-progress; returning successfully must not imply
///         settlement while another release still runs. No external cleanup runs under ownership
///         locks. These are obligations, not an assertion that every existing implementation has
///         been qualified: registry-backed archive lease cleanup is a separately tracked backlog.
///     </para>
///     <para>
///         Paths are case-insensitive and accept <c>/</c> or <c>\</c>. Opening/parsing an archive
///         is the expensive part — construct off the UI thread and share one instance.
///     </para>
/// </summary>
public interface IGameFileSystem : IDisposable
{
    /// <summary>Human-readable identity for diagnostics (archive path, loose root, or layer summary).</summary>
    string Label { get; }

    /// <summary>Whether <paramref name="path" /> resolves, without touching payload bytes.</summary>
    bool Exists(string path);

    /// <summary>Metadata for <paramref name="path" /> without extracting it, or null when absent.</summary>
    GameFileEntry? TryStat(string path);

    /// <summary>
    ///     The full decompressed payload of <paramref name="path" />, or null when absent
    ///     <b>or unextractable</b> (corrupt entry, unsupported codec, locked loose file) — so
    ///     <see cref="Exists" /> may be true where this returns null, and a layered filesystem
    ///     falls through to the next layer's copy instead of propagating the failure.
    /// </summary>
    byte[]? TryReadAllBytes(string path);

    /// <summary>
    ///     Reads at most <paramref name="maximumBytes" /> decompressed bytes, or returns null when
    ///     absent, unextractable, or over budget. Implementations must reject both stored and
    ///     expanded sizes before allocating an over-budget payload. The result identifies the
    ///     actual readable layer rather than a possibly-unreadable stat-first override.
    /// </summary>
    GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes);

    /// <summary>Returns up to <paramref name="count"/> leading bytes without extracting the entire entry,
    /// or null if this filesystem has no ranged reader for the listed file.</summary>
    GameFileReadResult? TryReadPrefix(string path, int count) => null;

    /// <summary>
    ///     Enumerates entries, optionally filtered to virtual paths starting with
    ///     <paramref name="prefix" /> (case-insensitive, separator-normalized).
    /// </summary>
    IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null);

    /// <summary>
    ///     Materializes no more than <paramref name="maximumEntries" /> matching entries. This is
    ///     the bounded alternative for automatic UI discovery, where enumerating an entire broad
    ///     archive family would otherwise block publication of the selected model.
    /// </summary>
    GameFileEnumerationPage EnumerateFilesBounded(
        string? prefix,
        int maximumEntries);

    /// <summary>Enumerates a bounded page for a cancelable browser request.</summary>
    GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var page = EnumerateFilesBounded(prefix, maximumEntries);
        token.ThrowIfCancellationRequested();
        return page;
    }
}

/// <summary>Path normalization shared by every <see cref="IGameFileSystem" /> implementation.</summary>
internal static class VfsPath
{
    /// <summary>Comparer for virtual-path keys.</summary>
    public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>Normalizes separators to <c>\</c> and trims any leading separator.</summary>
    public static string Normalize(string path)
    {
        return path.Replace('/', '\\').TrimStart('\\');
    }

    /// <summary>Whether a normalized path starts with a normalized prefix (null/empty = match all).</summary>
    public static bool MatchesPrefix(string normalizedPath, string? normalizedPrefix)
    {
        return string.IsNullOrEmpty(normalizedPrefix)
               || normalizedPath.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase);
    }
}
