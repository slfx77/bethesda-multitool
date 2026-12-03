using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     Ordered first-hit-wins layering of <see cref="IGameFileSystem" /> instances — the
///     engine-faithful composition: loose files first (runtime override rules), then BSAs in
///     alphabetical filename order (the FNV <c>SArchiveList</c> convention already mirrored by
///     <c>DataFolderIndex</c>), then BA2s. Build one via
///     <see cref="GameFileSystem.OpenDataFolder" />. Reads inherit each layer's lock-free
///     concurrency; the layer list is immutable after construction.
/// </summary>
public sealed class LayeredGameFileSystem : IGameFileSystem
{
    private readonly object _disposeGate = new();
    private readonly bool _ownsLayers;
    private readonly IGameFileSystem[] _layers;
    private readonly RetiredResourceDisposal _pendingReleases = new();
    private volatile bool _retired;
    private bool _releasing;
    private bool _released;
    private int _registeredLayers;

    /// <summary>Creates a layered VFS over the given layers.</summary>
    /// <param name="layers">Resolution order: earlier layers shadow later ones.</param>
    /// <param name="ownsLayers">When true (default), disposing this disposes every layer.</param>
    public LayeredGameFileSystem(IReadOnlyList<IGameFileSystem> layers, bool ownsLayers = true)
    {
        ArgumentNullException.ThrowIfNull(layers);
        _layers = layers.ToArray();
        Layers = Array.AsReadOnly(_layers);
        _ownsLayers = ownsLayers;
        Label = $"layered[{string.Join(" > ", _layers.Select(l => Path.GetFileName(l.Label.TrimEnd('\\', '/'))))}]";
    }

    /// <summary>The layers in resolution order (diagnostics / format-specific escape hatch).</summary>
    public IReadOnlyList<IGameFileSystem> Layers { get; }

    public string Label { get; }

    public bool Exists(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        return Layers.Any(l => l.Exists(path));
    }

    public GameFileEntry? TryStat(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        return Layers.Select(l => l.TryStat(path)).FirstOrDefault(e => e is not null);
    }

    public byte[]? TryReadAllBytes(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        foreach (var layer in Layers)
        {
            // Try-read-then-fall-through: a layer that has the path but cannot extract it
            // (corrupt entry, locked loose file) returns null and the next layer's copy wins —
            // the same per-source tolerance as the hand-rolled chains this replaces. For
            // readable files this is still first-hit-wins; note Exists(path) can therefore be
            // true while the read comes from (or falls through past) a different layer than
            // TryStat reports.
            if (layer.TryReadAllBytes(path) is { } bytes)
            {
                return bytes;
            }
        }

        return null;
    }

    public GameFileReadResult? TryReadPrefix(string path, int count)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        // Only the listed copy can provide a header for that listing.
        return Layers.FirstOrDefault(layer => layer.Exists(path))?.TryReadPrefix(path, count);
    }

    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, int.MaxValue);

        foreach (var layer in Layers)
        {
            if (layer.TryReadAllBytesBounded(path, maximumBytes) is { } read)
            {
                return read;
            }
        }

        return null;
    }

    /// <summary>Enumerates the union; a path appearing in multiple layers yields only the winning copy.</summary>
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var seen = new HashSet<string>(VfsPath.Comparer);
        foreach (var layer in Layers)
        {
            foreach (var entry in layer.EnumerateFiles(prefix))
            {
                if (seen.Add(entry.Path))
                {
                    yield return entry;
                }
            }
        }
    }

    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
        EnumerateFilesBounded(prefix, maximumEntries, default);

    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_retired, this);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        var entries = new List<GameFileEntry>(Math.Min(maximumEntries, 4096));
        var seen = new HashSet<string>(VfsPath.Comparer);
        foreach (var layer in Layers)
        {
            var page = layer.EnumerateFilesBounded(prefix, maximumEntries, token);
            foreach (var entry in page.Entries)
            {
                token.ThrowIfCancellationRequested();
                if (!seen.Add(entry.Path))
                {
                    continue;
                }

                if (entries.Count == maximumEntries)
                {
                    return new GameFileEnumerationPage(entries, true);
                }

                entries.Add(entry);
            }

            // An unseen tail might contain a non-shadowed entry or a nested family boundary.
            // Without pagination there is no safe way to prove otherwise, so fail closed.
            if (page.IsTruncated)
            {
                return new GameFileEnumerationPage(entries, true);
            }
        }

        return new GameFileEnumerationPage(entries, false);
    }

    /// <summary>Closes this wrapper and attempts every independent owned child, retaining failures for retry.</summary>
    /// <remarks>
    ///     Drain borrowed users first. The immutable layer snapshot retains every owner even if
    ///     registering a release fails. Successful registration advances once; later retries do
    ///     not register or release an already successful child again. Callbacks run outside the lock.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Another or reentrant release is still in progress.</exception>
    public void Dispose()
    {
        lock (_disposeGate)
        {
            _retired = true;
            if (_released)
            {
                return;
            }

            if (_releasing)
            {
#pragma warning disable S3877 // Overlapping or reentrant disposal cannot report success while this owner is still releasing resources.
                throw new InvalidOperationException("Layered filesystem cleanup is already in progress.");
#pragma warning restore S3877
            }

            _releasing = true;
        }

        try
        {
            if (_ownsLayers)
            {
                // RetiredResourceDisposal is owner-thread state: only this admitted attempt
                // accesses it. Add failure leaves the index and original owner unchanged.
                while (_registeredLayers < _layers.Length)
                {
                    _pendingReleases.Add(_layers[_registeredLayers], "Owned filesystem layer");
                    _registeredLayers++;
                }

                _pendingReleases.Dispose();
            }

            lock (_disposeGate)
            {
                _released = true;
            }
        }
        finally
        {
            lock (_disposeGate)
            {
                _releasing = false;
            }
        }
    }

    /// <summary>
    ///     Reads the first available candidate while preserving layer precedence: each layer is
    ///     tried against the candidates, in caller order, before resolution moves to the next layer.
    ///     This is distinct from calling <see cref="TryReadAllBytes(string)" /> once per candidate,
    ///     which is path-major and can let a later archive beat an earlier layer merely because it
    ///     contains the caller's preferred spelling.
    /// </summary>
    public byte[]? TryReadFirstAvailable(IReadOnlyList<string> candidatePaths)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        foreach (var layer in Layers)
        {
            foreach (var path in candidatePaths)
            {
                if (layer.TryReadAllBytes(path) is { } bytes)
                {
                    return bytes;
                }
            }
        }

        return null;
    }
}
