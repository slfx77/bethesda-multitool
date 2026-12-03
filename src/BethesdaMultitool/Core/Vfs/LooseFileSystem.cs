using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     <see cref="IGameFileSystem" /> over a loose-file root (typically a game <c>Data</c>
///     directory). Stateless over the OS filesystem, so inherently safe for concurrent reads.
///     Virtual paths are resolved relative to the root; anything escaping it (<c>..</c>, rooted
///     paths) does not resolve.
/// </summary>
public sealed class LooseFileSystem : IGameFileSystem
{
    private readonly string _root;

    public LooseFileSystem(string rootDirectory)
    {
        _root = Path.GetFullPath(rootDirectory);
        Label = _root;
    }

    public string Label { get; }

    public bool Exists(string path)
    {
        return Resolve(path) is { } full && File.Exists(full);
    }

    public GameFileEntry? TryStat(string path)
    {
        if (Resolve(path) is not { } full)
        {
            return null;
        }

        var info = new FileInfo(full);
        return info.Exists
            ? new GameFileEntry(VfsPath.Normalize(path), info.Length, Label) { LastWriteTimeUtc = info.LastWriteTimeUtc }
            : null;
    }

    public byte[]? TryReadAllBytes(string path)
    {
        if (Resolve(path) is not { } full || !File.Exists(full))
        {
            return null;
        }

        try
        {
            return File.ReadAllBytes(full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Locked/unreadable loose file: null lets a layered mount fall through to an archive
            // copy, matching the hand-rolled loose→archive chains this API replaces.
            return null;
        }
    }

    public GameFileReadResult? TryReadPrefix(string path, int count)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (Resolve(path) is not { } full)
        {
            return null;
        }
        try
        {
            using var stream = File.OpenRead(full);
            var entry = new GameFileEntry(VfsPath.Normalize(path), stream.Length, Label);
            return GameFileReadResult.ReadPrefix(entry, stream, count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, int.MaxValue);

        if (Resolve(path) is not { } full)
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(
                full,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                64 * 1024,
                FileOptions.SequentialScan);
            var length = stream.Length;
            if (length < 0 || length > maximumBytes)
            {
                return null;
            }

            var data = new byte[checked((int)length)];
            stream.ReadExactly(data);
            if (stream.Length != length)
            {
                return null;
            }

            return new GameFileReadResult(
                new GameFileEntry(VfsPath.Normalize(path), length, Label),
                data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => EnumerateFiles(prefix, default);

    private IEnumerable<GameFileEntry> EnumerateFiles(string? prefix, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Directory.Exists(_root))
        {
            yield break;
        }

        var normalizedPrefix = prefix is null ? null : VfsPath.Normalize(prefix);
        var roots = EnumerationRoots(normalizedPrefix);
        foreach (var file in roots.SelectMany(root => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)))
        {
            token.ThrowIfCancellationRequested();
            var relative = VfsPath.Normalize(Path.GetRelativePath(_root, file));
            if (VfsPath.MatchesPrefix(relative, normalizedPrefix))
            {
                // One FileInfo answers both: its first property read fills every attribute at once.
                var info = new FileInfo(file);
                yield return new GameFileEntry(relative, info.Length, Label) { LastWriteTimeUtc = info.LastWriteTimeUtc };
            }
        }
    }

    private string[] EnumerationRoots(string? prefix)
    {
        string[] roots = [_root];
        if (!HostPath.HostIgnoresCase || prefix?.EndsWith('\\') != true) return roots;

        // An exact directory prefix (the KF family search) can descend directly. Enumerating each
        // level preserves the actual spelling and the same directory access and link behavior.
        foreach (var segment in prefix[..^1].Split('\\'))
        {
            roots = roots.SelectMany(parent => Directory.EnumerateDirectories(parent))
                .Where(child => VfsPath.Comparer.Equals(Path.GetFileName(child), segment)).ToArray();
            if (roots.Length == 0) break;
        }
        return roots;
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

    /// <summary>A complete catalog requires every physical traversal step to finish within this allowance.</summary>
    internal sealed class TraversalBudget
    {
        internal TraversalBudget(int maximumSteps)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(maximumSteps);
            Remaining = maximumSteps;
        }

        internal int Remaining { get; private set; }

        internal bool TryTake()
        {
            if (Remaining == 0)
            {
                return false;
            }

            Remaining--;
            return true;
        }
    }

    /// <summary>Incomplete observation includes exhausted work or an untraversed reparse directory.</summary>
    internal sealed record FileObservation(IReadOnlyList<GameFileEntry> Entries, bool IsComplete);

    /// <summary>
    /// Observes physical directories with a budget shared by the caller's loose layers. Each directory
    /// open and iterator advance (including an end probe) consumes one step. The existing VFS page API
    /// keeps its narrower known-omission contract. Cancellation is cooperative between filesystem calls.
    /// </summary>
    internal FileObservation ObserveFilesBounded(string? prefix, int maximumEntries,
        TraversalBudget budget, CancellationToken cancellationToken) =>
        ObserveFilesBounded(prefix, maximumEntries, budget,
            static directory => directory.EnumerateFileSystemInfos("*", new EnumerationOptions
            {
                RecurseSubdirectories = false,
                IgnoreInaccessible = false,
                AttributesToSkip = 0,
                ReturnSpecialDirectories = false
            }), cancellationToken);

    /// <summary>The directory operation is supplied separately so its cancellation and disposal can be controlled.</summary>
    internal FileObservation ObserveFilesBounded(string? prefix, int maximumEntries,
        TraversalBudget budget, Func<DirectoryInfo, IEnumerable<FileSystemInfo>> enumerateDirectory,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(enumerateDirectory);
        cancellationToken.ThrowIfCancellationRequested();
        var entries = new List<GameFileEntry>(Math.Min(maximumEntries, 4096));
        var normalizedPrefix = prefix is null ? null : VfsPath.Normalize(prefix);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(_root));
        while (pending.Count != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!budget.TryTake())
            {
                return new FileObservation(entries, false);
            }

            var directory = pending.Pop();
            // Refresh at descent as well as observing enumeration metadata. An unvisited link never
            // becomes complete negative evidence, including when the selected root itself is a link.
            var attributes = File.GetAttributes(directory.FullName);
            cancellationToken.ThrowIfCancellationRequested();
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                return new FileObservation(entries, false);
            }

            using var children = enumerateDirectory(directory).GetEnumerator();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!budget.TryTake())
                {
                    return new FileObservation(entries, false);
                }

                var hasNext = children.MoveNext();
                cancellationToken.ThrowIfCancellationRequested();
                if (!hasNext)
                {
                    break;
                }

                var child = children.Current;
                var childAttributes = child.Attributes;
                cancellationToken.ThrowIfCancellationRequested();
                if ((childAttributes & FileAttributes.Directory) != 0)
                {
                    if ((childAttributes & FileAttributes.ReparsePoint) != 0)
                    {
                        return new FileObservation(entries, false);
                    }

                    pending.Push(new DirectoryInfo(child.FullName));
                    continue;
                }

                var relative = VfsPath.Normalize(Path.GetRelativePath(_root, child.FullName));
                if (!VfsPath.MatchesPrefix(relative, normalizedPrefix))
                {
                    continue;
                }

                if (entries.Count == maximumEntries)
                {
                    return new FileObservation(entries, false);
                }

                var file = child as FileInfo ?? new FileInfo(child.FullName);
                entries.Add(new GameFileEntry(relative, file.Length, Label) { LastWriteTimeUtc = file.LastWriteTimeUtc });
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new FileObservation(entries, true);
    }

    public void Dispose()
    {
        // Nothing owned: purely a view over the OS filesystem.
    }

    /// <summary>Root-relative resolution; null when the path is rooted or contains a parent segment.</summary>
    private string? Resolve(string path)
    {
        var normalized = VfsPath.Normalize(path);
        if (normalized.Length == 0 || Path.IsPathRooted(normalized))
        {
            return null;
        }

        // Reject any `..` segment outright rather than trusting full-path round-tripping: a
        // traversal that happens to re-enter the root is still not a valid virtual path.
        foreach (var segment in normalized.Split('\\'))
        {
            if (segment == "..")
            {
                return null;
            }
        }

        // Virtual paths are backslash-normalized, but '\' is not a separator on Unix (the CLI
        // TFM runs on Linux CI) — HostPath re-spells it before combining, or a multi-segment path
        // like "Strings\X.STRINGS" becomes one bogus filename.
        var full = Path.GetFullPath(HostPath.Combine(_root, normalized));
        if (!full.StartsWith(_root, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Windows has already answered case. Elsewhere an exact miss may be a case-only miss —
        // "videos/anchors.smk" for a file spelled ANCHORS.SMK, which the game's own convention
        // accepts — so re-resolve segment by segment ignoring case; an absent path stays `full`,
        // exactly what the callers' own File.Exists / FileInfo probes expect to reject.
        if (HostPath.HostIgnoresCase || File.Exists(full))
        {
            return full;
        }

        return HostPath.TryResolveExisting(_root, normalized) is { } spelled ? Path.GetFullPath(spelled) : full;
    }
}
