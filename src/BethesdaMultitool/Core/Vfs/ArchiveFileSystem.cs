using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     <see cref="IGameFileSystem" /> over a single BSA or BA2, dispatched by file magic via
///     <see cref="ArchiveReader.Open" />. Reads are lock-free and concurrent: BSA extraction is
///     memory-mapped per call and BA2 extraction reads absolute offsets from one shared read-only
///     view accessor — both proven under the 3D viewer's parallel decode workers.
///     <para>
///         Three open modes: eager-owned (<see cref="ArchiveFileSystem(string)" />), eager over a
///         registry lease (<see cref="ArchiveFileSystem(ArchiveLease)" /> — Dispose releases the
///         lease, not the shared reader), and lazy (<see cref="CreateLazy" /> — the open is
///         deferred to first access so mounting a Data folder stays cheap; a layer whose deferred
///         open fails logs once and behaves as empty, mirroring the mount-time corrupt-skip).
///         Two more serve a reader that is not a file of its own: lazy over a factory (<see cref="CreateLazyFrom" />,
///         an archive opened in memory, which the layer then owns) and borrowed (<see cref="Borrow" />, a reader
///         another owner keeps open, which Dispose leaves open).
///     </para>
/// </summary>
public sealed class ArchiveFileSystem : IGameFileSystem
{
    private readonly string _archivePath;
    private readonly Func<ArchiveHandle?>? _open;
    private readonly object _openLock = new();
    private readonly ArchiveHandleRegistry? _registry;
    private volatile bool _disposed;
    private bool _releasing;
    private IDisposable? _handle;
    private volatile bool _openAttempted;
    private ArchiveHandle? _reader;

    /// <summary>Opens <paramref name="archivePath" /> (BSA or BA2 by magic) and owns the reader.</summary>
    public ArchiveFileSystem(string archivePath)
    {
        _archivePath = archivePath;
        Label = archivePath;
        _reader = ArchiveReader.Open(archivePath);
        _handle = _reader;
        _openAttempted = true;
    }

    /// <summary>
    ///     Wraps a shared registry handle. Dispose releases the lease; the reader lives until the
    ///     last lease on it releases.
    /// </summary>
    public ArchiveFileSystem(ArchiveLease lease)
    {
        _archivePath = lease.ArchivePath;
        Label = lease.ArchivePath;
        _reader = lease.Reader;
        _handle = lease;
        _openAttempted = true;
    }

    private ArchiveFileSystem(string archivePath, ArchiveHandleRegistry? registry)
    {
        _archivePath = archivePath;
        _registry = registry;
        Label = archivePath;
        // _openAttempted stays false: the open happens on first member access.
    }

    private ArchiveFileSystem(string label, Func<ArchiveHandle?> open)
    {
        _archivePath = label;
        Label = label;
        _open = open;
        // _openAttempted stays false: open runs on first member access.
    }

    private ArchiveFileSystem(ArchiveHandle reader, string label)
    {
        _archivePath = label;
        Label = label;
        _reader = reader;
        // _handle stays null: the reader is borrowed, and Dispose leaves it open.
        _openAttempted = true;
    }

    /// <summary>
    ///     The wrapped reader, for consumers needing format-specific surfaces. Forces the open in
    ///     lazy mode and throws if it failed. When the reader came from a registry lease it is
    ///     shared state — never dispose it or enable conversion toggles on it.
    /// </summary>
#pragma warning disable S4275 // deliberate lazy-init: TryGetReader() performs the deferred open and returns _reader
    public ArchiveHandle Reader =>
        TryGetReader() ?? throw new InvalidOperationException($"Archive failed to open: {Label}");
#pragma warning restore S4275

    public string Label { get; }

    public bool Exists(string path)
    {
        return TryGetReader()?.FindEntry(path) is not null;
    }

    public GameFileEntry? TryStat(string path)
    {
        var reader = TryGetReader();
        return reader?.FindEntry(path) is { } entry ? ToEntry(reader, entry) : null;
    }

    public byte[]? TryReadAllBytes(string path)
    {
        if (TryGetReader() is not { } reader || reader.FindEntry(path) is not { } entry)
        {
            return null;
        }

        try
        {
            return reader.Extract(entry);
        }
        catch (Exception ex) when (IsExtractionFailure(ex))
        {
            // Corrupt/unsupported stored payload (truncated recovery, an unsupported codec, garbage
            // record fields): null lets a layered mount fall through to the next copy, matching
            // the per-source tolerance of the hand-rolled chains this API replaces. Log it, though —
            // silently returning null is indistinguishable from "the file isn't in this archive",
            // which is how an entire unsupported-codec archive can read as merely absent.
            Logger.Instance.Info("Vfs: archive entry failed to extract, treating as absent: {0}!{1} ({2})",
                Label, path, ex.Message);
            return null;
        }
    }

    /// <summary>Opens a member only when its backend can stream it without first expanding it into memory.</summary>
    internal Stream? TryOpenStreamingRead(string path)
    {
        if (TryGetReader() is not { } reader || reader.FindEntry(path) is not { } entry) return null;
        return reader.Backend switch
        {
            DiscImageBackend image => image.TryOpenFileWindow(entry),
            Formats.Archives.InstallShieldSetBackend installer => installer.OpenRead(entry),
            _ => null
        };
    }

    /// <summary>
    ///     Up to <paramref name="count" /> leading bytes of a member where its backend can read them without the rest: a
    ///     classic BSA record, a disc image's file window, and a backend with its own prefix read
    ///     (<see cref="IPrefixArchiveBackend" />: the Van Buren <c>.grp</c> and the Brotherhood of Steel clump). Null for
    ///     every other backend, an absent member and one that fails to read.
    /// </summary>
    public GameFileReadResult? TryReadPrefix(string path, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (TryGetReader() is not { } reader || reader.FindEntry(path) is not { } entry)
            return null;
        try
        {
            if (reader.AsBsaExtractor is { } bsa && entry.Record is Formats.Bsa.Models.BsaFileRecord record)
                return new GameFileReadResult(ToEntry(reader, entry), bsa.ReadPrefix(record, count));
            if (reader.Backend is IPrefixArchiveBackend prefixed)
                return new GameFileReadResult(ToEntry(reader, entry), prefixed.ReadPrefix(entry, count));
            if (reader.Backend is not DiscImageBackend image) return null;
            using var stream = image.TryOpenFileWindow(entry);
            return stream is null ? null : GameFileReadResult.ReadPrefix(ToEntry(reader, entry), stream, count);
        }
        catch (Exception error) when (IsExtractionFailure(error))
        {
            return null;
        }
    }

    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, int.MaxValue);

        if (TryGetReader() is not { } reader || reader.FindEntry(path) is not { } entry ||
            entry.Size < 0 || entry.Size > maximumBytes)
        {
            return null;
        }

        try
        {
            var data = reader.ExtractBounded(entry, maximumBytes);
            return new GameFileReadResult(ToEntry(reader, entry), data);
        }
        catch (Exception ex) when (IsExtractionFailure(ex))
        {
            Logger.Instance.Info(
                "Vfs: bounded archive entry failed to extract, treating as absent: {0}!{1} ({2})",
                Label,
                path,
                ex.Message);
            return null;
        }
    }

    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => EnumerateFiles(prefix, default);

    private IEnumerable<GameFileEntry> EnumerateFiles(string? prefix, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (TryGetReader() is not { } reader)
        {
            yield break;
        }

        var normalizedPrefix = prefix is null ? null : VfsPath.Normalize(prefix);
        foreach (var entry in EnumerateArchiveEntries(reader))
        {
            token.ThrowIfCancellationRequested();
            var normalized = VfsPath.Normalize(entry.Path);
            if (VfsPath.MatchesPrefix(normalized, normalizedPrefix))
            {
                yield return entry with { Path = normalized };
            }
        }
    }

    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
        EnumerateFilesBounded(prefix, maximumEntries, default);

    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        var entries = new List<GameFileEntry>(Math.Min(maximumEntries, 4096));
        foreach (var entry in EnumerateFiles(prefix, token))
        {
            if (entries.Count == maximumEntries)
            {
                return new GameFileEnumerationPage(entries, true);
            }

            entries.Add(entry);
        }

        return new GameFileEnumerationPage(entries, false);
    }

    /// <summary>Closes read/open admission and releases the retained handle outside the open lock.</summary>
    /// <remarks>
    ///     Drain borrowed readers first. A failed release retains the exact handle for retry; the
    ///     handle must itself support retry after partial failure. Registry lease cleanup has its
    ///     own ownership contract and is not made retryable merely by retaining its wrapper here.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Another or reentrant release is still in progress.</exception>
    public void Dispose()
    {
        IDisposable? handle;
        lock (_openLock)
        {
            _disposed = true;
            _openAttempted = true; // a retired lazy mount must never open
            _reader = null; // close the read fast path before invoking external cleanup
            if (_releasing)
            {
#pragma warning disable S3877 // Overlapping or reentrant disposal cannot report success while this owner is still releasing resources.
                throw new InvalidOperationException("Archive cleanup is already in progress.");
#pragma warning restore S3877
            }

            handle = _handle;
            if (handle is null)
            {
                return;
            }

            _releasing = true;
        }

        try
        {
            handle.Dispose();
            lock (_openLock)
            {
                _handle = null;
            }
        }
        finally
        {
            lock (_openLock)
            {
                _releasing = false;
            }
        }
    }

    /// <summary>
    ///     Creates a filesystem whose archive open (parse + memory map) is deferred to the first
    ///     member access — via <paramref name="registry" /> when given, else a private open. A
    ///     failed deferred open is logged once and the filesystem behaves as empty.
    /// </summary>
    public static ArchiveFileSystem CreateLazy(string archivePath, ArchiveHandleRegistry? registry = null)
    {
        return new ArchiveFileSystem(archivePath, registry);
    }

    /// <summary>
    ///     A lazy layer whose reader <paramref name="open" /> makes on first access (an archive opened in memory, such
    ///     as a packed file, <c>ClassicPackedArchive</c>); a null reader, or a failure the lazy open tolerates, logs
    ///     once and the layer is empty. Disposing the layer disposes the reader.
    /// </summary>
    /// <param name="label">The layer's label, which every entry it lists carries as its source.</param>
    /// <param name="open">Makes the reader, which the layer then owns; null for none.</param>
    public static ArchiveFileSystem CreateLazyFrom(string label, Func<ArchiveHandle?> open)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(open);
        return new ArchiveFileSystem(label, open);
    }

    /// <summary>A layer over a reader another owner keeps open; disposing the layer leaves the reader open.</summary>
    /// <param name="reader">The borrowed reader.</param>
    /// <param name="label">The layer's label, which every entry it lists carries as its source.</param>
    internal static ArchiveFileSystem Borrow(ArchiveHandle reader, string label)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(label);
        return new ArchiveFileSystem(reader, label);
    }

    private ArchiveHandle? TryGetReader()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_openAttempted)
        {
            return _reader;
        }

        lock (_openLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_openAttempted)
            {
                return _reader;
            }

            try
            {
                if (_open is not null)
                {
                    _reader = _open();
                    _handle = _reader;
                    if (_reader is null)
                    {
                        Logger.Instance.Info("Vfs: archive holds nothing, treating as empty: {0}", Label);
                    }
                }
                else if (_registry is not null)
                {
                    var lease = _registry.Acquire(_archivePath);
                    _reader = lease.Reader;
                    _handle = lease;
                }
                else
                {
                    _reader = ArchiveReader.Open(_archivePath);
                    _handle = _reader;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException
                                           or UnauthorizedAccessException or EndOfStreamException)
            {
                // Same tolerance the eager mount applies at construction, deferred to first
                // touch: the layer stays mounted but empty so resolution falls through.
                Logger.Instance.Info("Vfs: archive failed to open, treating as empty: {0} ({1})", Label, ex.Message);
            }

            _openAttempted = true;
            return _reader;
        }
    }

    /// <summary>The failures a stored payload can raise on extraction, which every read here treats as absent.</summary>
    internal static bool IsExtractionFailure(Exception ex)
    {
        return ex is IOException or InvalidDataException or NotSupportedException or EndOfStreamException
            or ArgumentException or OverflowException;
    }

    /// <summary>
    ///     Walks the parsed BSA/BA2 records directly. Calling ArchiveReader.ListFiles here would
    ///     first allocate a format-neutral snapshot for every archive entry, defeating a bounded
    ///     prefix consumer that stops after a small UI discovery page. A nameless Morrowind Xbox
    ///     archive is the exception: its records store no paths, and the names it lists under are
    ///     the backend's (derived from the build around it), so it walks the backend listing.
    /// </summary>
    private IEnumerable<GameFileEntry> EnumerateArchiveEntries(ArchiveHandle reader)
    {
        if (reader.Bsa is { Header.IsNameless: false } bsa)
        {
            foreach (var file in bsa.AllFiles)
            {
                yield return new GameFileEntry(file.FullPath, file.Size, Label)
                {
                    HasStoredSizeOnly = bsa.Header.EmbedFileNames || bsa.Header.DefaultCompressed != file.CompressionToggle
                };
            }

            yield break;
        }

        if (reader.Ba2 is { } ba2)
        {
            foreach (var file in ba2.Files)
            {
                yield return new GameFileEntry(file.FullPath, file.RealSize, Label);
            }

            yield break;
        }

        foreach (var entry in reader.ListFiles())
        {
            yield return ToEntry(reader, entry);
        }
    }

    private GameFileEntry ToEntry(ArchiveHandle reader, ArchiveEntry entry)
    {
        return new GameFileEntry(VfsPath.Normalize(entry.FullPath), entry.Size, Label)
        {
            HasStoredSizeOnly = reader.Bsa is { } bsa
                ? bsa.Header.EmbedFileNames || entry.Compressed
                : reader.Backend is XnGineBsaBackend && entry.Compressed
        };
    }
}
