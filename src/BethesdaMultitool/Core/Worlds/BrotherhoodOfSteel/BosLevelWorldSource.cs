using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Fallout: Brotherhood of Steel adapter of the one world viewer: the catalog of an install's levels (either disc:
///     the PS2 build folder or disc image, the Xbox <c>extracted</c> folder or disc image), and per level its map document
///     (the game's own automap and the level's starts, <see cref="BosLevelWorldMapBuilder" />) and its scene document (the
///     scene reader's composed level by key, the start pose, the walk and the engine's floor search and wall sweep as the
///     collision, <see cref="BosLevelWorldSceneBuilder" />), in one frame (<see cref="BosLevelWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Levels are found by the S1 locator and their files read by the BoS format readers
///         (<c>Core/Formats/BrotherhoodOfSteel</c>: the level file, the string database, the clump, the world, the placement
///         list); the start, the ground and the walls come from the S1 loader's world (<see cref="BosLevelWorldLevel" />)
///         and the engine's floor search and wall sweep over its ground tables; 2D is the automap that world holds, decoded
///         by <see cref="BosAutomap" /> (the one decode path for both consoles); 3D is the scene reader <see cref="BosLevelSceneModelReader" /> (<c>bmt.bos.level</c>, owner ruling
///         D2) over the level file, its clumps resolved by the <c>scene</c> command's companion source
///         (<see cref="BosLevelSceneCompanionSource" />), exactly as <c>scene info</c> and the Assets preview read a level.
///         No new parser.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the root's existence;
///         <see cref="LoadCatalogAsync" /> opens the install (mounting a disc image), reads every level's file and string
///         database once (and, on a loose tree, its level clump's header and table) and builds the catalog once. Loads run one
///         at a time on the thread pool, observe cancellation, and keep the last <see cref="CachedLevels" /> loaded levels.
///         The source is immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new
///         source with a new generation.
///     </para>
///     <para>
///         <b>Cost.</b> The catalog reads at most 1 MiB of level file and 1 MiB of string database a level (retail: 54 levels,
///         at most 260,096 and 16,384 bytes). A scene load reads the level file and the level clump (on a loose tree its
///         header, table, world and placement list; on a disc image the clump whole, at most 5,824,512 bytes). The model,
///         loaded once per level by the presenter, is the scene reader's own read: on a loose tree the clumps by header, table
///         and section, on a disc image each clump whole within 64 MiB (the largest retail <c>_T</c> clump is 38,250,496
///         bytes, Xbox CRB_1a); the document stays within the reader's budgets of 4 Mi vertices and 128 Mi texels (retail
///         at most 762,806 vertices, PS2 LAB_2B, and 51,196,863 texels, PS2 LAB_1; <c>BosLevelSceneMemory</c>). A map load
///         reads what a scene load reads (the same cached level) and decodes the automap from the world in memory (at most
///         995 x 851 texels, PS2 LAB_2B: 3.4 MB of RGBA, held twice while the raster is built). The walk
///         reads nothing: its collision queries the loaded world's ground tables in memory, a floor search gathering at
///         most 63 records and scanning at most 14 x 14 samples of each, a sweep at most 255 records over the samples
///         along its path.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="BosLevelWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map document a <c>WorldMapPresentation</c> wraps,
///         <see cref="LoadSceneAsync" /> the scene document a <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class BosLevelWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    /// <summary>How many loaded levels are kept (a level holds its world section, at most 3,269,344 bytes on retail).</summary>
    public const int CachedLevels = 4;

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<BosLevelWorldLevel> _levels = new();
    private volatile BosLevelWorldCatalogResult? _catalog;
    private bool _disposed;
    private BosLevelWorldInstall? _install;

    private BosLevelWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
        Content = new BosLevelWorldSceneContent(this);
    }

    /// <summary>The install root: a directory or a disc image.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal BosLevelWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an install; nothing is read until the catalog loads.</summary>
    /// <param name="root">The install root: a directory (the PS2 build folder, the Xbox <c>extracted</c> folder) or a disc image.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    public static BosLevelWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full) && !File.Exists(full))
        {
            throw new DirectoryNotFoundException("The Brotherhood of Steel install does not exist: " + root);
        }

        return new BosLevelWorldSource(full, generation);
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
    internal async ValueTask<BosLevelWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= BosLevelWorldInstall.Open(Root);
                return BosLevelWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out BosLevelWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>
    ///     Loads the map of an entry of the loaded catalog: the level's automap and starts (<see cref="BosLevelWorldMapBuilder" />)
    ///     over the same loaded level its scene uses.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="NotSupportedException">
    ///     The level does not load (a disc image's level without a world: Xbox LAB_2b), or its automap does not decode (the
    ///     decoder's reason).
    /// </exception>
    public async ValueTask<BosLevelWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var summary = Resolve(entry, WorldCapabilities.Map2D);
        if (summary is null)
        {
            return null;
        }

        return await RunAsync(
            token => BosLevelWorldMapBuilder.Build(Level(summary, token), this, CurrentGeneration, token),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="NotSupportedException">The level does not load (a disc image's level without a world: Xbox LAB_2b).</exception>
    public async ValueTask<BosLevelWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var summary = Resolve(entry, WorldCapabilities.Scene3D);
        if (summary is null)
        {
            return null;
        }

        return await RunAsync(token => BosLevelWorldSceneBuilder.Build(Level(summary, token), Content),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a level of the loaded catalog, the input of its scene document.</summary>
    /// <param name="levelId">A level identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold as a level with a scene.</returns>
    internal async ValueTask<BosLevelWorldLevel?> LoadLevelAsync(string levelId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        if (_catalog is not { } catalog || !catalog.Levels.TryGetValue(levelId, out var summary) || !summary.HasScene)
        {
            return null;
        }

        return await RunAsync(token => Level(summary, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names: the level's composition by the scene reader, with decoded
    ///     textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    /// <param name="modelKey">A level identity.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold as a level with a scene.</returns>
    /// <exception cref="NotSupportedException">The scene reader refuses the level (its own reason).</exception>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !catalog.Levels.TryGetValue(modelKey, out var summary) || !summary.HasScene)
        {
            return null;
        }

        return await RunTaskAsync(token => ReadModelAsync(summary, token), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        BosLevelWorldInstall? install;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _levels.Clear();
            install = _install;
            _install = null;
        }
        finally
        {
            _gate.Release();
        }

        if (install is not null)
        {
            await install.DisposeAsync().ConfigureAwait(false);
        }
    }

    private BosLevelWorldInstall Install =>
        _install ?? throw new InvalidOperationException("The Brotherhood of Steel world catalog has not been loaded.");

    private BosLevelWorldSummary? Resolve(WorldEntry entry, WorldCapabilities capability)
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

    private async ValueTask<T> RunAsync<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask<T> RunTaskAsync<T>(Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A loaded level, from the cache of the last few.</summary>
    private BosLevelWorldLevel Level(BosLevelWorldSummary summary, CancellationToken cancellationToken)
    {
        for (var node = _levels.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.Summary.Id, summary.Id, StringComparison.Ordinal))
            {
                _levels.Remove(node);
                _levels.AddFirst(node);
                return node.Value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var level = BosLevelWorldLevel.Load(Install, summary, cancellationToken);
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    /// <summary>
    ///     Reads one level through the scene reader: the level file as the install's item (<see cref="BosLevelWorldInstall.CreateLevelItem" />),
    ///     its clumps through the <c>scene</c> command's companion source with no extra data root, and a fresh cache scope.
    /// </summary>
    private async Task<ModelDocument> ReadModelAsync(BosLevelWorldSummary summary, CancellationToken cancellationToken)
    {
        var install = Install;
        var directory = summary.Directory;
        var bytes = install.ReadBounded(directory.DataFilePath, BosLevelWorldInstall.MaximumDataFileBytes,
                        out var reason) ??
                    throw new NotSupportedException(reason);
        var item = install.CreateLevelItem(directory, bytes.LongLength);
        var companions = new BosLevelSceneCompanionSource([]);
        await using (companions.ConfigureAwait(false))
        {
            var cache = BethesdaModelRegistration.CreateCache();
            try
            {
                using var input = new MemoryStream(bytes, false);
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                    companions.ResolveAsync, ModelReadPurpose.Preview);
                return new BosLevelSceneModelReader().Read(item, context, cancellationToken).Document;
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
