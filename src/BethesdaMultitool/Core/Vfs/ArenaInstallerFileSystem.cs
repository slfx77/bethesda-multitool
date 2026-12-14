using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     Mounts the Arena v1.04 floppy installer (Disk 1's image or <c>ARENA.H1</c>) as the directory it installs: the files
///     under the installer's own directory record (<c>ARENA</c>) at the root, then the GLOBAL.BSA stored among them, read
///     out whole within <see cref="ImageDataRoot.ArchiveAllowanceBytes" /> and opened in memory on first touch. A loose
///     file shadows a GLOBAL.BSA entry of the same name, the precedence the game applies and
///     <see cref="ArenaLevelLibrary" /> reads the same installer by, so Explore lists the sprites, sounds and levels the
///     archive holds beside PAL.COL, as it does for the CD's installed directory. The installer's other entries are not
///     mounted; an installer whose directory holds no GLOBAL.BSA is not mounted here (<see cref="TryOpen" />). Listing and
///     extraction of the unmodified installer keep <see cref="ArchiveReader" />.
/// </summary>
internal sealed class ArenaInstallerFileSystem : IGameFileSystem
{
    private readonly ArchiveFileSystem _installer;
    private readonly ArchiveHandle _reader;
    private readonly Dictionary<string, ArchiveEntry> _loose = new(VfsPath.Comparer);
    private readonly ArchiveFileSystem _global;
    private volatile bool _retired;

    private ArenaInstallerFileSystem(ArchiveFileSystem installer, string root, ArchiveEntry global)
    {
        _installer = installer;
        _reader = installer.Reader;
        Label = installer.Label;
        var prefix = root.Length == 0 ? string.Empty : VfsPath.Normalize(root).TrimEnd('\\') + "\\";
        foreach (var entry in _reader.ListFiles())
        {
            var path = VfsPath.Normalize(entry.FullPath);
            if (path.Length > prefix.Length && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                // The first of each name, as ImageDataRoot.FilesIn and the level library take it. Reads extract this
                // recorded entry, never its path: the installer's path index keeps the last of a repeated name.
                _loose.TryAdd(path[prefix.Length..], entry);
            }
        }

        var reader = _reader;
        _global = ArchiveFileSystem.CreateLazyFrom(NestedArchiveLabel.Format(Label, global.FullPath),
            () => ImageDataRoot.OpenArchive(ArchiveReader.Opener, reader, global));
    }

    /// <summary>
    ///     The installed directory of an Arena installer whose directory record holds GLOBAL.BSA; null for any other
    ///     archive, which the caller keeps as it is. The installer passes to the returned file system, which disposes it.
    /// </summary>
    /// <param name="installer">The opened archive.</param>
    /// <returns>The mount, or null.</returns>
    internal static ArenaInstallerFileSystem? TryOpen(ArchiveFileSystem installer)
    {
        ArgumentNullException.ThrowIfNull(installer);
        if (installer.Reader.Backend is not ArenaInstallerBackend backend)
        {
            return null;
        }

        var root = backend.InstallDirectory;
        return ImageDataRoot.Find(installer.Reader.ListFiles(), root, ArenaLevelLibrary.GlobalArchiveName) is { } global
            ? new ArenaInstallerFileSystem(installer, root, global)
            : null;
    }

    /// <inheritdoc />
    public string Label { get; }

    /// <inheritdoc />
    public bool Exists(string path) => TryStat(path) is not null;

    /// <inheritdoc />
    public GameFileEntry? TryStat(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = VfsPath.Normalize(path);
        return _loose.TryGetValue(normalized, out var loose)
            ? Describe(normalized, loose)
            : _global.TryStat(normalized);
    }

    /// <inheritdoc />
    public byte[]? TryReadAllBytes(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = VfsPath.Normalize(path);
        if (!_loose.TryGetValue(normalized, out var loose))
        {
            return _global.TryReadAllBytes(normalized);
        }

        try
        {
            return _reader.Extract(loose);
        }
        catch (Exception error) when (ArchiveFileSystem.IsExtractionFailure(error))
        {
            Logger.Instance.Info("Vfs: installer entry failed to extract, treating as absent: {0}!{1} ({2})", Label,
                loose.FullPath, error.Message);
            return null;
        }
    }

    /// <inheritdoc />
    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, int.MaxValue);
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = VfsPath.Normalize(path);
        if (!_loose.TryGetValue(normalized, out var loose))
        {
            return _global.TryReadAllBytesBounded(normalized, maximumBytes);
        }

        if (loose.Size < 0 || loose.Size > maximumBytes)
        {
            return null;
        }

        try
        {
            return new GameFileReadResult(Describe(normalized, loose), _reader.ExtractBounded(loose, maximumBytes));
        }
        catch (Exception error) when (ArchiveFileSystem.IsExtractionFailure(error))
        {
            Logger.Instance.Info("Vfs: bounded installer entry failed to extract, treating as absent: {0}!{1} ({2})",
                Label, loose.FullPath, error.Message);
            return null;
        }
    }

    /// <summary>
    ///     A GLOBAL.BSA member's leading bytes as the archive reads them; null for an installed file, since the
    ///     installer reads no file in part (the caller falls back to a bounded whole read, as for the plain installer).
    /// </summary>
    public GameFileReadResult? TryReadPrefix(string path, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = VfsPath.Normalize(path);
        return _loose.ContainsKey(normalized) ? null : _global.TryReadPrefix(normalized, count);
    }

    /// <inheritdoc />
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = prefix is null ? null : VfsPath.Normalize(prefix);
        var seen = new HashSet<string>(VfsPath.Comparer);
        foreach (var (path, entry) in _loose)
        {
            if (VfsPath.MatchesPrefix(path, normalized) && seen.Add(path))
            {
                yield return Describe(path, entry);
            }
        }

        foreach (var entry in _global.EnumerateFiles(normalized))
        {
            if (seen.Add(entry.Path))
            {
                yield return entry;
            }
        }
    }

    /// <inheritdoc />
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        var entries = new List<GameFileEntry>(Math.Min(maximumEntries, 4096));
        foreach (var entry in EnumerateFiles(prefix))
        {
            if (entries.Count == maximumEntries)
            {
                return new GameFileEnumerationPage(entries, true);
            }

            entries.Add(entry);
        }

        return new GameFileEnumerationPage(entries, false);
    }

    /// <summary>Retires the mount, then releases GLOBAL.BSA's bytes and the installer.</summary>
    public void Dispose()
    {
        _retired = true;
        try
        {
            _global.Dispose();
        }
        finally
        {
            _installer.Dispose();
        }
    }

    private GameFileEntry Describe(string path, ArchiveEntry entry) => new(path, entry.Size, Label);
}
