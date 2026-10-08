using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The Battlespire adapter of the one world viewer (slice S6): the catalog of a Battlespire install's levels, and per
///     level its map document (floor plan, structured row markers, legend, reference grid) and its scene document (the
///     scene reader's composed geometry by key and the start pose), sharing one frame (<see cref="BattlespireWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Levels parse through <see cref="Bs6File" /> (and <see cref="Bs6SceneLevel" /> for chunk
///         locations), BS6.BSA opens through BMT's archive reader with the scene reader's level bound
///         (<see cref="Bs6SceneFormat.MaximumSourceBytes" />), the marker tests are <see cref="Bs6FlatRules" />, and 3D is the
///         scene reader <see cref="Bs6SceneModelReader" /> (<c>bmt.battlespire.bs6</c>, owner ruling D2) with the classic
///         companions over GAMEDATA (<see cref="ClassicModelCompanions" />: 3D.BSA, then 3D.BS6, then a loose .3D, and
///         BSI.BSA), each companion bounded as the scene reader's retail verification and <c>scene info</c> bound a
///         Battlespire companion (<see cref="Bs6SceneMemory.MeshCompanionAllowance" />). The map's floor plan is drawn from
///         the same reader's composition read for inspection (no pixel decoded); the scene's model is the same read with
///         decoded textures (<see cref="ModelReadPurpose.Preview" />). No new parser.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> reads LEVELS.TXT, BS6.BSA and every loose level once and keeps their bytes
///         (under 3 MB on retail). Loads run one at a time on the thread pool, observe cancellation, and keep the last four
///         loaded levels and floor plans. The source is immutable for its <see cref="CurrentGeneration" />; a host that
///         reloads the install opens a new source with a new generation.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="BattlespireWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map a <c>WorldMapPresentation</c> wraps, and
///         <see cref="LoadSceneAsync" /> the scene a <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class BattlespireWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    private const int CachedLevels = 4;
    private const int CachedPlans = 4;

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<BattlespireWorldLevel> _levels = new();
    private readonly LinkedList<PlanEntry> _plans = new();
    private volatile BattlespireWorldCatalogResult? _catalog;
    private ClassicModelCompanions? _companions;
    private bool _disposed;
    private BattlespireWorldInstall? _install;

    private BattlespireWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
        Content = new BattlespireWorldSceneContent(this);
    }

    /// <summary>The directory the source was opened at: the install root, or GAMEDATA itself.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal BattlespireWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over a Battlespire install; nothing is read until the catalog loads.</summary>
    /// <param name="root">The install root (holding GAMEDATA) or GAMEDATA itself.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static BattlespireWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Battlespire install directory does not exist: " + root);
        }

        return new BattlespireWorldSource(full, generation);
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
    internal async ValueTask<BattlespireWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= BattlespireWorldInstall.Open(Root);
                return BattlespireWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out BattlespireWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>Loads the map of an entry of the loaded catalog, its floor plan included.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<BattlespireWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var level = Resolve(entry, WorldCapabilities.Map2D);
        if (level is null)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var loaded = Level(level, token);
            var plan = await PlanAsync(level, token).ConfigureAwait(false);
            return BattlespireWorldMapBuilder.Build(loaded, plan.Plan, plan.Reason, this, CurrentGeneration, token);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<BattlespireWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var level = Resolve(entry, WorldCapabilities.Scene3D);
        if (level is null)
        {
            return null;
        }

        return await RunAsync(token => BattlespireWorldSceneBuilder.Build(Level(level, token), Content),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a level of the loaded catalog, the input of both of its views.</summary>
    /// <param name="documentId">A level's document identity.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold.</returns>
    internal async ValueTask<BattlespireWorldLevel?> LoadLevelAsync(string documentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        if (_catalog is not { } catalog || !catalog.Levels.TryGetValue(documentId, out var level))
        {
            return null;
        }

        return await RunAsync(token => Level(level, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names: the level's composition by the Battlespire scene reader, with
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    /// <param name="modelKey">A level's identity.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold as a level with a 3D view.</returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !catalog.Levels.TryGetValue(modelKey, out var level) || !level.HasScene)
        {
            return null;
        }

        return await RunTaskAsync(token => ReadModelAsync(level, ModelReadPurpose.Preview, token), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _levels.Clear();
            _plans.Clear();
            if (_companions is not null)
            {
                await _companions.DisposeAsync().ConfigureAwait(false);
                _companions = null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private BattlespireWorldInstall Install =>
        _install ?? throw new InvalidOperationException("The Battlespire world catalog has not been loaded.");

    private BattlespireWorldLevelSummary? Resolve(WorldEntry entry, WorldCapabilities capability)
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
    private BattlespireWorldLevel Level(BattlespireWorldLevelSummary summary, CancellationToken cancellationToken)
    {
        for (var node = _levels.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.DocumentId, summary.DocumentId, StringComparison.Ordinal))
            {
                _levels.Remove(node);
                _levels.AddFirst(node);
                return node.Value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var level = BattlespireWorldLevel.Load(summary);
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    /// <summary>
    ///     A level's floor plan from the cache of the last few, or drawn from the scene reader's composition read for
    ///     inspection; a level the reader declines, or whose composition holds no up-facing surface, has none and says why.
    /// </summary>
    private async Task<PlanEntry> PlanAsync(BattlespireWorldLevelSummary level, CancellationToken cancellationToken)
    {
        for (var node = _plans.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.DocumentId, level.DocumentId, StringComparison.Ordinal))
            {
                _plans.Remove(node);
                _plans.AddFirst(node);
                return node.Value;
            }
        }

        PlanEntry entry;
        if (level.SceneReason is { } sceneReason)
        {
            entry = new PlanEntry(level.DocumentId, null, "the scene reader declines the level: " + sceneReason);
        }
        else
        {
            try
            {
                var model = await ReadModelAsync(level, ModelReadPurpose.Inspection, cancellationToken)
                    .ConfigureAwait(false);
                var plan = BattlespireWorldPlanRaster.Build(model, cancellationToken);
                entry = new PlanEntry(level.DocumentId, plan,
                    plan is null ? "the composed level holds no up-facing surface" : null);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException
                                              or ArgumentException)
            {
                entry = new PlanEntry(level.DocumentId, null, "the scene reader declines the level: " + error.Message);
            }
        }

        _plans.AddFirst(entry);
        while (_plans.Count > CachedPlans)
        {
            _plans.RemoveLast();
        }

        return entry;
    }

    /// <summary>
    ///     Reads one level through the Battlespire scene reader: the level's bytes as the item (a one-entry source), the
    ///     classic companions over GAMEDATA, and a fresh cache scope.
    /// </summary>
    private async Task<ModelDocument> ReadModelAsync(BattlespireWorldLevelSummary level, ModelReadPurpose purpose,
        CancellationToken cancellationToken)
    {
        var companions = _companions ??=
            ClassicModelCompanions.OpenDataRoots([Install.GameData], Bs6SceneMemory.MeshCompanionAllowance);
        var source = new BattlespireWorldAssetSource(level.FileName, level.Bytes, level.DescribeSource());
        var item = new ModelSourceItem(source, source.Entry);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            using var input = new MemoryStream(level.Bytes, false);
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, purpose);
            return new Bs6SceneModelReader().Read(item, context, cancellationToken).Document;
        }
        finally
        {
            await cache.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>A cached floor plan, or why a level has none.</summary>
    /// <param name="DocumentId">The level's identity.</param>
    /// <param name="Plan">The plan, or null.</param>
    /// <param name="Reason">Why there is no plan, or null.</param>
    private sealed record PlanEntry(string DocumentId, BattlespireWorldPlan? Plan, string? Reason);
}
