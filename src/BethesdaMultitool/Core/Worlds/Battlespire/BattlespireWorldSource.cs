using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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
///     scene reader's composed geometry by key, the start pose and GAME.EXE's walk), sharing one frame
///     (<see cref="BattlespireWorldFrame" />).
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
///         the same reader's composition read for inspection (no pixel decoded), and the scene's start drop
///         (<see cref="BattlespireStartDrop" />) is found in that same read, cached with the plan, so a level opened in 2D
///         first drops its start with no second decode; the scene's model is the same read with decoded textures
///         (<see cref="ModelReadPurpose.Preview" />). No new parser.
///     </para>
///     <para>
///         <b>Light</b> (plan slice B10, owner decision OD-6). The scene's model is read lit by the level's LEVELS.TXT line
///         (<see cref="BattlespireLevelLight.FromLevelsTxt" />: the 7th token's ambient), every face and drawn flat at the
///         HTBL row GAME.EXE gives it from that ambient and the level's LITD point lights (faces sampled once, at their
///         centroid); the model key names the line (<see cref="LoadModelAsync" />). A
///         level no line names has no ambient in the game (GAME.EXE loads levels through LEVELS.TXT) and is read unlit, as
///         before. The floor plan, the <c>scene</c> registry's non-export reads and the Assets pane never read lit, nor
///         does any export but a <c>scene convert</c> with <c>--light game</c> (the default), which reads lit through
///         <see cref="Bs6SceneModelReader" />'s export light (the level's own LEVELS.TXT line, LIT-EXPORT stage 1).
///     </para>
///     <para>
///         <b>Palette light programs</b> (palette light Stage A, adoption 7.4). When a palette light publisher is attached
///         (<see cref="AttachPaletteLights" />: Explore &gt; Maps and the capture), a lit model is drawn by Shared palette
///         light programs instead of the baked variants (<see cref="Bs6ScenePaletteLight" />): per pixel, per placement, with
///         the line's haze and the under-water state, from the same line settings (<see cref="BattlespireEnvironmentSettings" />)
///         and the same loaded haze tables (<see cref="BattlespireWorldEnvironment.HazeTableAsync" />) the sky and water use;
///         each read publishes its environment. A line whose haze table does not read keeps the variants and its notes say why.
///     </para>
///     <para>
///         <b>Environment</b> (2026-10-27, docs/formats/battlespire-game-exe-sky-water-20261027.md). A scene whose LEVELS.TXT
///         line turns on a sky sheet or a water plane (retail lines 2 to 7) declares GAME.EXE's view beyond the geometry as
///         its screen background (<see cref="BattlespireEnvironmentBackground" />): <see cref="BattlespireWorldEnvironment" />
///         reads the sky image, WATER2, WATER.001 and the haze tables through the same classic companions the model read
///         uses, once per source; a line whose files do not read keeps its solid clear and says why. The scene of a level no
///         line reaches carries the door zone records of the reached levels that name it
///         (<see cref="BattlespireWorldSceneResult.ZoneReferences" />, an index built once from the catalog's summaries), for
///         the Inspection panel; the scene itself stays the level as loaded alone (owner call O-6).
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
    private readonly BattlespireWorldEnvironment _environment = new();
    private volatile BattlespireWorldCatalogResult? _catalog;
    private ClassicModelCompanions? _companions;
    private bool _disposed;
    private BattlespireWorldInstall? _install;
    private volatile Action<ScenePaletteLightEnvironment>? _paletteLights;
    private IReadOnlyDictionary<string, IReadOnlyList<BattlespireZoneReference>>? _zoneIndex;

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

    /// <summary>Whether a palette light publisher is attached, so lit models are drawn by palette light programs.</summary>
    internal bool DrawsPaletteLights => _paletteLights is not null;

    /// <summary>
    ///     Attaches the publisher every later lit model read registers its palette light environment through; the first
    ///     attachment wins.
    /// </summary>
    /// <param name="publish">Registers one environment; thread-safe.</param>
    /// <exception cref="ArgumentNullException">The publisher is null.</exception>
    /// <exception cref="InvalidOperationException">Another publisher is already attached.</exception>
    internal void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish)
    {
        ArgumentNullException.ThrowIfNull(publish);
        if (Interlocked.CompareExchange(ref _paletteLights, publish, null) is { } attached &&
            !ReferenceEquals(attached, publish))
        {
            throw new InvalidOperationException("The Battlespire world source already publishes its palette lights.");
        }
    }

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
        var level = Resolve(entry, WorldCapabilities.Map2D)?.Level;
        if (level is null)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var loaded = Level(level, token);
            var plan = await PlanAsync(level, loaded, token).ConfigureAwait(false);
            return BattlespireWorldMapBuilder.Build(loaded, plan.Plan, plan.Reason, this, CurrentGeneration, token);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />. A
    ///     level's entry draws it lit by its first LEVELS.TXT line (its only one, except on DMKK), a LEVELS.TXT line's entry
    ///     by that line, and a level no line names unlit; the same line gives the scene its frame clear
    ///     (<see cref="BattlespireWorldSceneBuilder.FrameClear" />) and, when it turns on a sky sheet or a water plane, its
    ///     environment background (<see cref="BattlespireWorldEnvironment" />). The start drop reads the level's composition
    ///     for inspection (the floor plan's read, cached with it) when the level has a LoadMap marker.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<BattlespireWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var target = Resolve(entry, WorldCapabilities.Scene3D);
        if (target?.Level is not { } level)
        {
            return null;
        }

        var catalog = _catalog ?? throw new InvalidOperationException("The Battlespire world catalog has not been loaded.");
        var line = string.Equals(entry.Id, level.DocumentId, StringComparison.Ordinal) ? null : target.Row?.Line;
        var row = LineOf(catalog, level, line);
        var light = row is null ? null : LightOf(row);
        var frameClear = BattlespireWorldSceneBuilder.FrameClear(row, level.Repeat != 0);
        var modelKey = line is { } own ? BattlespireWorldIds.RowModel(level.DocumentId, own) : level.DocumentId;
        return await RunTaskAsync(async token =>
        {
            var loaded = Level(level, token);
            var geometry = await PlanAsync(level, loaded, token).ConfigureAwait(false);
            var (environment, environmentReason) = await EnvironmentAsync(level, loaded, row, token)
                .ConfigureAwait(false);
            var scene = BattlespireWorldSceneBuilder.Build(loaded, Content, modelKey, light, geometry.Drop, frameClear,
                environment, environmentReason);
            return row is null && level.Repeat == 0 && ZoneIndex(catalog).TryGetValue(level.Stem, out var references)
                ? scene with { ZoneReferences = references }
                : scene;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The light of a LEVELS.TXT line: its 7th token as GAME.EXE reads the level ambient.</summary>
    /// <param name="row">The line.</param>
    /// <returns>The light.</returns>
    internal static BattlespireLevelLight LightOf(BattlespireLevelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return BattlespireLevelLight.FromLevelsTxt(row.Line, row.Code, row.Column(BattlespireLevelRow.AmbientColumn));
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
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />), lit by the key's LEVELS.TXT line: the line a
    ///     <see cref="BattlespireWorldIds.RowModel" /> key names, else the first line naming the level; unlit when no line
    ///     names it (see the type remarks).
    /// </summary>
    /// <param name="modelKey">A level's identity, or <see cref="BattlespireWorldIds.RowModel" /> of one of its lines.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    ///     The model, or null for a key the loaded catalog does not hold as a level with a 3D view, or whose line does not
    ///     name that level.
    /// </returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !BattlespireWorldIds.TryParseModel(modelKey, out var levelId, out var line) ||
            !catalog.Levels.TryGetValue(levelId, out var level) || !level.HasScene)
        {
            return null;
        }

        var row = LineOf(catalog, level, line);
        if (line is not null && row is null)
        {
            return null;
        }

        var light = row is null ? null : LightOf(row);
        var publish = _paletteLights;
        return await RunTaskAsync(async token =>
        {
            var paletteLight = row is not null && publish is not null
                ? await PaletteLightAsync(level, row, publish, token).ConfigureAwait(false)
                : null;
            return await ReadModelAsync(level, ModelReadPurpose.Preview, light, paletteLight, token)
                .ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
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
            _environment.Clear();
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

    /// <summary>The classic companions over GAMEDATA, opened on first use and shared by the model read and the environment.</summary>
    private ClassicModelCompanions Companions =>
        _companions ??= ClassicModelCompanions.OpenDataRoots([Install.GameData], Bs6SceneMemory.MeshCompanionAllowance);

    private BattlespireWorldTarget? Resolve(WorldEntry entry, WorldCapabilities capability)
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

        return (entry.Capabilities & capability) == 0 ? null : target;
    }

    /// <summary>
    ///     The LEVELS.TXT line a level is drawn lit by: <paramref name="line" /> when it names the level, else (no line given)
    ///     the first line naming it; null when no line names it, or for a later level of a taken name, which LEVELS.TXT does
    ///     not reach.
    /// </summary>
    private static BattlespireLevelRow? LineOf(BattlespireWorldCatalogResult catalog, BattlespireWorldLevelSummary level,
        int? line)
    {
        if (level.Repeat != 0)
        {
            return null;
        }

        foreach (var row in catalog.Table.Rows)
        {
            if (string.Equals(row.Stem, level.Stem, StringComparison.Ordinal) && (line is null || row.Line == line))
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>
    ///     The door zone records of the levels LEVELS.TXT reaches, by the upper-case stem of the sub-level each names, built
    ///     once from the catalog's summaries (<see cref="BattlespireWorldLevelSummary.Zones" />), under the gate. Only a
    ///     reached level's records count: a record of a sub-level (retail CATCOM's naming INTOMB) is behind a door the
    ///     player reaches only from another zone, which owner call O-6's follow-up decides. Each level is visited once, under
    ///     its first line.
    /// </summary>
    private IReadOnlyDictionary<string, IReadOnlyList<BattlespireZoneReference>> ZoneIndex(
        BattlespireWorldCatalogResult catalog)
    {
        if (_zoneIndex is { } built)
        {
            return built;
        }

        var index = new Dictionary<string, List<BattlespireZoneReference>>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in catalog.Table.Rows)
        {
            if (!catalog.Levels.TryGetValue(BattlespireWorldIds.Level(row.Stem), out var reached) ||
                !visited.Add(reached.DocumentId))
            {
                continue;
            }

            foreach (var zone in reached.Zones)
            {
                if (string.IsNullOrWhiteSpace(zone.SubLevel))
                {
                    continue;
                }

                var stem = BattlespireWorldIds.Stem(zone.SubLevel);
                if (!index.TryGetValue(stem, out var references))
                {
                    references = [];
                    index[stem] = references;
                }

                references.Add(new BattlespireZoneReference(row.Line, row.Code, reached.Stem, zone));
            }
        }

        var frozen = index.ToDictionary(static pair => pair.Key,
            static pair => (IReadOnlyList<BattlespireZoneReference>)pair.Value.AsReadOnly(), StringComparer.Ordinal);
        _zoneIndex = frozen;
        return frozen;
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
    ///     A level's floor plan and start drop from the cache of the last few, or found in the scene reader's composition read
    ///     for inspection; a level the reader declines, or whose composition holds no up-facing surface, has no plan and says
    ///     why, and a level whose composition does not read, or which has no LoadMap marker, has no drop.
    /// </summary>
    private async Task<PlanEntry> PlanAsync(BattlespireWorldLevelSummary level, BattlespireWorldLevel loaded,
        CancellationToken cancellationToken)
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
            entry = new PlanEntry(level.DocumentId, null, "the scene reader declines the level: " + sceneReason, null);
        }
        else
        {
            try
            {
                var model = await ReadModelAsync(level, ModelReadPurpose.Inspection, null, null, cancellationToken)
                    .ConfigureAwait(false);
                var plan = BattlespireWorldPlanRaster.Build(model, cancellationToken);
                BattlespireStartDropResult? drop = loaded.StartMarker is { } marker
                    ? BattlespireStartDrop.Drop(model, loaded.File.Flats[marker.FlatOrdinal].Position, cancellationToken)
                    : null;
                entry = new PlanEntry(level.DocumentId, plan,
                    plan is null ? "the composed level holds no up-facing surface" : null, drop);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException
                                              or ArgumentException)
            {
                entry = new PlanEntry(level.DocumentId, null, "the scene reader declines the level: " + error.Message,
                    null);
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
    ///     The palette light inputs of a lit model (see the type remarks), read under the gate: the line's settings over the
    ///     loaded level, its HAZE.nnn and HAZE.666 through the environment's table cache; a line whose own haze table does not
    ///     read gives a refused request, which keeps the variants and names the reason.
    /// </summary>
    private async Task<Bs6ScenePaletteLightRequest> PaletteLightAsync(BattlespireWorldLevelSummary level,
        BattlespireLevelRow row, Action<ScenePaletteLightEnvironment> publish, CancellationToken cancellationToken)
    {
        var loaded = Level(level, cancellationToken);
        var settings = BattlespireEnvironmentSettings.From(row, loaded.File);
        var (lineHaze, lineReason) = await _environment.HazeTableAsync(settings.Haze.FileName,
            (name, token) => ReadCompanionAsync(level, name, token), cancellationToken).ConfigureAwait(false);
        var (underWater, underReason) = await _environment.HazeTableAsync(BattlespireWorldEnvironment.UnderWaterHazeName,
            (name, token) => ReadCompanionAsync(level, name, token), cancellationToken).ConfigureAwait(false);
        return new Bs6ScenePaletteLightRequest(publish, row.Line, settings.Haze, lineHaze, underWater,
            settings.WaterLevel)
        {
            UnderWaterReason = underReason is null ? null : "no under-water state: " + underReason,
            Refusal = lineHaze is null ? "the line's haze table does not read: " + lineReason : null
        };
    }

    /// <summary>
    ///     Reads one level through the Battlespire scene reader: the level's bytes as the item (a one-entry source), the
    ///     classic companions over GAMEDATA, and a fresh cache scope; lit by <paramref name="light" /> when it is given, by
    ///     palette light programs when <paramref name="paletteLight" /> draws.
    /// </summary>
    private async Task<ModelDocument> ReadModelAsync(BattlespireWorldLevelSummary level, ModelReadPurpose purpose,
        BattlespireLevelLight? light, Bs6ScenePaletteLightRequest? paletteLight, CancellationToken cancellationToken)
    {
        var companions = Companions;
        var source = new BattlespireWorldAssetSource(level.FileName, level.Bytes, level.DescribeSource());
        var item = new ModelSourceItem(source, source.Entry);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            using var input = new MemoryStream(level.Bytes, false);
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, purpose);
            return new Bs6SceneModelReader(light, paletteLight).Read(item, context, cancellationToken).Document;
        }
        finally
        {
            await cache.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     The environment a scene's LEVELS.TXT line draws (<see cref="BattlespireWorldEnvironment" />), or why it keeps its
    ///     solid clear; nothing for a level no line names or a line that turns on neither a sky sheet nor a water plane
    ///     (owner call O-5 (a)), whose name-encoding problem, if any, is the reason.
    /// </summary>
    private async Task<(BattlespireEnvironmentBackground? Background, string? Reason)> EnvironmentAsync(
        BattlespireWorldLevelSummary level, BattlespireWorldLevel loaded, BattlespireLevelRow? row,
        CancellationToken cancellationToken)
    {
        if (row is null)
        {
            return (null, null);
        }

        var settings = BattlespireEnvironmentSettings.From(row, loaded.File);
        if (!settings.HasEnvironment)
        {
            return (null, settings.SkyReason);
        }

        return await _environment.LoadAsync(settings, (name, token) => ReadCompanionAsync(level, name, token),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Reads one environment file through the classic companions (a findfirst pattern through BSI.BSA's first match in
    ///     directory order, a table from GAMEDATA without regard to case), the level's bytes as the owner item, as
    ///     <see cref="ReadModelAsync" /> builds it; a missing, ambiguous or unreadable file gives its reason.
    /// </summary>
    private async ValueTask<(byte[]? Bytes, string? Name, string? Reason)> ReadCompanionAsync(
        BattlespireWorldLevelSummary level, string name, CancellationToken cancellationToken)
    {
        var source = new BattlespireWorldAssetSource(level.FileName, level.Bytes, level.DescribeSource());
        var owner = new ModelSourceItem(source, source.Entry);
        try
        {
            var found = await Companions.ResolveAsync(owner, name, cancellationToken).ConfigureAwait(false);
            if (found.Count != 1)
            {
                return (null, null, found.Count == 0
                    ? "the install holds no " + name
                    : string.Create(CultureInfo.InvariantCulture, $"{found.Count} files answer {name}"));
            }

            var item = found[0];
            await using var stream = await item.OpenReadAsync(cancellationToken).ConfigureAwait(false);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
            return (copy.ToArray(), NameOf(item.Reference.Path), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                          or NotSupportedException)
        {
            return (null, null, name + " does not read: " + error.Message);
        }
    }

    /// <summary>The last segment of a companion's virtual path: the file or archive entry name.</summary>
    private static string NameOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? path : path[(slash + 1)..];
    }

    /// <summary>A cached floor plan, or why a level has none, and the start drop found in the same read.</summary>
    /// <param name="DocumentId">The level's identity.</param>
    /// <param name="Plan">The plan, or null.</param>
    /// <param name="Reason">Why there is no plan, or null.</param>
    /// <param name="Drop">
    ///     The LoadMap marker's start drop (<see cref="BattlespireStartDrop" />), or null when the composition did not read or
    ///     the level has no such marker.
    /// </param>
    private sealed record PlanEntry(string DocumentId, BattlespireWorldPlan? Plan, string? Reason,
        BattlespireStartDropResult? Drop);
}
