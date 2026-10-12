using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Owns the ordinary BMT archive source while bounding extraction before Shared probes or estimates a scene.
///     The stream-level reader bound alone is too late for compressed entries, whose source opens materialize bytes.
///     S1 uses the Battlespire level bound; future scene readers must supply their own reviewed source bound. Since slice
///     S4 of the BoS level plan a disc image (<see cref="SceneDiscImage" />) opens with the Brotherhood of Steel level
///     file's 1 MiB bound, and its clumps, which are far larger, are served by the level's own companion source through
///     <see cref="FileSystem" />, never through this bounded source.
/// </summary>
internal sealed class SceneArchiveSource : IAssetSource, IClassicContainerFactsSource
{
    private readonly BethesdaBrowseSource _source;
    private readonly int _maximumBytes;
    private bool _disposed;

    /// <summary>Opens and owns one archive, using the existing game-aware source and path precedence.</summary>
    /// <param name="archivePath">The input archive path.</param>
    /// <param name="maximumBytes">The maximum stored or expanded size of each scene entry.</param>
    internal SceneArchiveSource(string archivePath, int maximumBytes = Bs6SceneFormat.MaximumSourceBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        _maximumBytes = maximumBytes;
        _source = BethesdaModelWorkflow.OpenArchive(archivePath);
    }

    /// <inheritdoc />
    public string Id => _source.Id;

    /// <inheritdoc />
    public string DisplayName => _source.DisplayName;

    /// <inheritdoc />
    public StringComparer PathComparer => _source.PathComparer;

    /// <summary>
    ///     The archive's file system, which the Brotherhood of Steel companion source reads level clumps through with its
    ///     own bound; borrowed, and valid until this source is disposed.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The source has been disposed.</exception>
    internal IGameFileSystem FileSystem
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _source.Session.FileSystem;
        }
    }

    /// <inheritdoc />
    public IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        return _source.EnumerateAsync(prefix, cancellationToken);
    }

    /// <summary>Extracts only within the bound, before returning any stream to probing or admission.</summary>
    /// <param name="reference">The path reference issued by this source.</param>
    /// <param name="cancellationToken">Cancels before and immediately after bounded synchronous extraction.</param>
    /// <returns>The detached bounded payload.</returns>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateReference(reference);
        var read = _source.Session.FileSystem.TryReadAllBytesBounded(reference.Path, _maximumBytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (read is null)
        {
            throw new InvalidDataException("The scene entry is absent, unreadable, or exceeds its extraction bound.");
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(read.Data, writable: false));
    }

    /// <inheritdoc />
    public ClassicContainerFacts? TryGetContainerFacts(AssetReference reference)
    {
        ValidateReference(reference);
        return _source.TryGetContainerFacts(reference);
    }

    /// <summary>Releases the owned archive source exactly once.</summary>
    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        return _source.DisposeAsync();
    }

    /// <summary>Rejects another source, a retired opening, or any occurrence token this path-only source did not issue.</summary>
    private void ValidateReference(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) || reference.OccurrenceId is not null)
        {
            throw new ArgumentException("The reference was not issued by this scene source.", nameof(reference));
        }
    }
}
