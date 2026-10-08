using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     The Oblivion mobile adapter of the one world viewer (slice S6, 2D only): the catalog of an install's levels (the
///     <c>.jtm</c> tile maps of the MIDlet JAR, or of the directory it was unpacked into), and per level its map document
///     (the classic 2D pane's tile art and passability pictures at their screen positions, the diamond cell grid, the live
///     object tiles and half-cell blockers as structured markers, the legend) in the level's frame
///     (<see cref="OblivionMobileWorldFrame" />). There is no scene: Oblivion mobile is a two-dimensional game.
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Levels, atlases and scripts are read by the BMT readers in
///         <c>Core/Formats/Travels/OblivionMobile</c> (<c>OblivionMobileTileMap</c>, <c>OblivionMobileAtlas</c>,
///         <c>OblivionMobileScript</c>, the pairing <c>OblivionMobileAtlasPairing</c>), the install through the BMT virtual
///         file system as Explore mounts it (<see cref="OblivionMobileWorldInstall" />), and the pictures are the classic 2D
///         pane's (<see cref="OblivionMobileLevel2DSource" />, which decodes the PNG sheets through the app's one PNG
///         decoder). No new parser. Every multi-byte field is BIG-endian (Java <c>DataInputStream</c>).
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the path's existence;
///         <see cref="LoadCatalogAsync" /> mounts the install, reads every script, level and paired atlas once and builds
///         the catalog once; a map load reads the level's PNG sheets and builds its pictures. Loads run one at a time on the
///         thread pool and observe cancellation. The source owns the mounted install and releases it when disposed. It is
///         immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new source with a new
///         generation.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="OblivionMobileWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map document a <c>WorldMapPresentation</c>
///         wraps; a scene request is only checked (<see cref="CheckSceneEntry" />), as no entry offers a 3D view.
///     </para>
/// </remarks>
internal sealed class OblivionMobileWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile OblivionMobileWorldCatalogResult? _catalog;
    private bool _disposed;
    private OblivionMobileWorldInstall? _install;

    private OblivionMobileWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
    }

    /// <summary>The install: the JAR's full path, or the full path of the directory it was unpacked into.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal OblivionMobileWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an install; nothing is read until the catalog loads.</summary>
    /// <param name="root">
    ///     The MIDlet JAR (the install root Explore detects for a JAR, <c>AssetBrowseSession.TryOpenGameArchive</c>), or the
    ///     directory it was unpacked into (<c>AssetBrowseSession.TryOpenGameRoot</c>).
    /// </param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static OblivionMobileWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            throw new FileNotFoundException("The Oblivion mobile install (a JAR or the directory it was unpacked into) " +
                                            "does not exist: " + root, full);
        }

        return new OblivionMobileWorldSource(full, generation);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Builds the catalog once (see the type remarks) and returns it with every entry's target.</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled build can be repeated.</param>
    /// <returns>The catalog result.</returns>
    internal async ValueTask<OblivionMobileWorldCatalogResult> LoadCatalogResultAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_catalog is { } cached)
            {
                return cached;
            }

            var built = await Task.Run(() =>
            {
                var install = _install ??= OblivionMobileWorldInstall.Open(Root);
                return OblivionMobileWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
            _catalog = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>What an entry of the loaded catalog opens, or why it opens nothing.</summary>
    /// <param name="entryId">The entry identity.</param>
    /// <param name="target">The target when the entry is in the loaded catalog.</param>
    /// <returns>False before the catalog loads, or for an identity it does not hold.</returns>
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out OblivionMobileWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>Loads the map of an entry of the loaded catalog.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<OblivionMobileWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var level = Resolve(entry, WorldCapabilities.Map2D);
        if (level is null)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var install = _install ?? throw new InvalidOperationException("The Oblivion mobile catalog has not been loaded.");
            return await Task.Run(() => OblivionMobileWorldMapBuilder.Build(level, install, this, CurrentGeneration,
                cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     Checks an entry as <see cref="LoadMapAsync" /> does, for a scene request: Oblivion mobile is a two-dimensional
    ///     game, so no entry offers a 3D view and a valid entry simply has none.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    public void CheckSceneEntry(WorldEntry entry)
    {
        _ = Resolve(entry, WorldCapabilities.Scene3D);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        OblivionMobileWorldInstall? install;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            install = _install;
            _install = null;
        }
        finally
        {
            _gate.Release();
        }

        install?.Dispose();
    }

    private OblivionMobileWorldLevel? Resolve(WorldEntry entry, WorldCapabilities capability)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (entry.SourceGeneration != CurrentGeneration)
        {
            throw new ArgumentException("The entry belongs to another source generation.", nameof(entry));
        }

        if (!TryGetTarget(entry.Id, out var target))
        {
            throw new ArgumentException("The entry is not part of this source's loaded catalog.", nameof(entry));
        }

        return (entry.Capabilities & capability) == 0 ? null : target.Level;
    }
}
