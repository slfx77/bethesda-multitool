using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar adapter of the one world viewer: the catalog of an install's maps (the 37 rows of
///     <c>geomin.dat</c>, in the MIDlet JAR or the directory it was unpacked into), the one layout map every entry
///     opens (each map where the engine's edge rule puts it, its floor plan, its links, doorways and name;
///     <see cref="TravelsWorldMapBuilder" />), and each map's 3D scene, built from its cells and the install's own
///     view pictures (<see cref="TravelsWorldSceneBuilder" />, <see cref="TravelsSceneDocuments" />), all in the
///     layout's frame (<see cref="TravelsWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>What the games are.</b> Stormhold and Dawnstar draw a first-person view that steps cell by cell and turns
///         by a quarter (the sprites ship in near, mid and far sizes; the compass letter is drawn from the player's
///         facing), over maps that hold no 3D geometry. The maps' cells, which that view draws, are not in any data
///         file: the games generate them, <see cref="TravelsWorldInteriors" /> rebuilds their walls by the same
///         rules, and <see cref="TravelsWorldObjects" /> the monsters and chests the games' object step places and
///         the people the hub's code and Dawnstar's champion rule place (where the game puts them at the start).
///         Every entry opens the 2D layout with each map's floor plan and its objects as markers
///         (<see cref="TravelsWorldMapBuilder" />); a map's entry also offers a 3D scene when the install's view
///         pictures read (<see cref="TravelsPictureStore" />): a model of the walls' cells with the objects as upright
///         cards where the install holds their pictures (<see cref="TravelsSceneCards" />), not the game's drawing.
///     </para>
///     <para>
///         <b>Neighbors.</b> A map's scene also places the maps beyond its passages
///         (<see cref="TravelsSceneNeighbors" />), each where the game's step across that edge enters it, and loads
///         them and the map under keys with an open-edge suffix (<see cref="TravelsWorldIds.OpenMap" />),
///         whose models leave out the faces where the maps meet; a neighbor whose facing edge does not lead back is
///         loaded under that key with the shown map's id (<see cref="TravelsWorldIds.OpenMapFrom" />) and reads the
///         shown map's cells past it (design d20 D17). Each such model is built once per key and kept apart from the
///         map's own model, which the model export reads.
///     </para>
///     <para>
///         <b>One decode path.</b> The tables are read by <see cref="TravelsWorldInstall" /> through the method the
///         games' records are built from, and placed by <see cref="Formats.Travels.TravelsDungeonLayout" />; no new
///         parser. Every multi-byte field is BIG-endian (Java <c>DataInputStream</c>).
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the path's existence;
///         <see cref="LoadCatalogAsync" /> reads the tables and the view pictures once and builds the catalog
///         once; the first map, scene or model load generates every map's interior (one set per source), and the first
///         map or model load places every map's objects (one set, which the layout's markers and the models' cards
///         share); the layout document, each map's cut art and each map's model are built once and kept. Loads run one
///         at a time on the thread pool and observe cancellation. The
///         source holds no open file. It is immutable for its <see cref="CurrentGeneration" />; a host that reloads
///         the install opens a new source with a new generation. When a palette light publisher is attached
///         (<see cref="AttachPaletteLights" />), the first scene or model load also builds the fade's one environment
///         (<see cref="TravelsSceneFade" />) and publishes it before returning, and every model is built with its fog
///         (D9); a fade over Shared's bounds is refused for the source's life and the models are drawn without it.
///     </para>
/// </remarks>
internal sealed class TravelsWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<int, TravelsSceneArt> _art = new();

    // The scenes' snapshots (design d20 D28), keyed by map id; written while the gate is held, read on any thread.
    private readonly ConcurrentDictionary<int, TravelsSceneSnapshot> _snapshots = new();
    private readonly Dictionary<int, ModelDocument> _models = new();
    private readonly Dictionary<string, ModelDocument> _openModels = new(StringComparer.Ordinal);
    private volatile TravelsWorldCatalogResult? _catalog;
    private bool _disposed;
    private TravelsWorldInteriors? _interiors;
    private TravelsWorldMapResult? _map;
    private TravelsWorldObjects? _objects;
    private TravelsViewPictures? _pictures;
    private TravelsCellSampler? _sampler;
    private volatile Action<ScenePaletteLightEnvironment>? _paletteLights;
    private TravelsSceneFade? _fade;
    private string? _fadeRefusal;
    private TravelsGameLensRows? _gameLensRows;
    private TravelsSceneLensArt? _lensArt;
    private bool _lensArtTried;

    private TravelsWorldSource(TravelsWorldGame game, string root, long generation)
    {
        Game = game;
        Root = root;
        CurrentGeneration = generation;
        Content = new TravelsWorldSceneContent(this);
    }

    /// <summary>The game.</summary>
    public TravelsWorldGame Game { get; }

    /// <summary>
    ///     The strength of the game's depth scale (<see cref="TravelsGameLens" />), 0 (the default) for none; set before
    ///     the first scene loads, since the fade's environment and every start eye are built once.
    /// </summary>
    public double GameLens { get; set; }

    /// <summary>
    ///     The snapshot of a map's scene (<see cref="TravelsSceneSnapshot" />, design d20 D28), published each time the
    ///     scene has built; false before, and after disposal.
    /// </summary>
    /// <param name="mapId">The map whose scene it is.</param>
    /// <param name="snapshot">The snapshot, or null.</param>
    /// <returns>Whether the scene has loaded.</returns>
    public bool TryGetSnapshot(int mapId, [NotNullWhen(true)] out TravelsSceneSnapshot? snapshot)
    {
        return _snapshots.TryGetValue(mapId, out snapshot);
    }

    /// <summary>The install: the JAR's full path, or the full path of the directory it was unpacked into.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider that resolves this source's scene model keys (<see cref="LoadModelAsync" />).</summary>
    internal TravelsWorldSceneContent Content { get; }

    /// <summary>
    ///     The built catalog with what it opens, or null before <see cref="LoadCatalogAsync" /> completes.
    /// </summary>
    internal TravelsWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an install; nothing is read until the catalog loads.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="root">
    ///     The MIDlet JAR (the install root Explore detects for a JAR, <c>AssetBrowseSession.TryOpenGameArchive</c>),
    ///     or the directory it was unpacked into (<c>AssetBrowseSession.TryOpenGameRoot</c>).
    /// </param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldSource Open(TravelsWorldGame game, string root, long generation = 0)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            throw new FileNotFoundException("The " + game.Title + " install (a JAR or the directory it was unpacked " +
                                            "into) does not exist: " + root, full);
        }

        return new TravelsWorldSource(game, full, generation);
    }

    /// <summary>
    ///     Attaches the publisher of the fade's environment (see the type remarks); the first attachment wins, as
    ///     Shadowkey's, so the registry a source opened under keeps resolving its environment.
    /// </summary>
    /// <param name="publish">Registers one environment; thread-safe.</param>
    internal void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish)
    {
        ArgumentNullException.ThrowIfNull(publish);
        Interlocked.CompareExchange(ref _paletteLights, publish, null);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Builds the catalog once (see the type remarks) and returns it with what it opens.</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled build can be repeated.</param>
    /// <returns>The catalog result.</returns>
    internal async ValueTask<TravelsWorldCatalogResult> LoadCatalogResultAsync(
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

            var (built, pictures) = await Task.Run(() =>
            {
                var data = TravelsWorldInstall.Read(Game, Root, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                TravelsViewPictures? read = null;
                string? refusal = null;
                if (data.Graph is not null)
                {
                    (read, refusal) = ReadPictures(Game, Root);
                }

                return (TravelsWorldCatalogBuilder.Build(data, CurrentGeneration, refusal), read);
            }, cancellationToken).ConfigureAwait(false);
            _pictures = pictures;
            _catalog = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Loads the layout map an entry of the loaded catalog opens.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<TravelsWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var (catalog, own) = Resolve(entry);
        if (!own.HasMap2D || catalog.Layout is not { IsPlaced: true } layout)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_map is { } cached)
            {
                return cached;
            }

            var built = await Task.Run(() =>
            {
                var interiors = InteriorsOf(layout, cancellationToken);
                var objects = ObjectsOf(catalog, layout, interiors, cancellationToken);
                return TravelsWorldMapBuilder.Build(catalog.Data, layout, catalog.Labels, interiors, objects, this,
                    CurrentGeneration);
            }, cancellationToken).ConfigureAwait(false);
            _map = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Loads the 3D scene of a map entry of the loaded catalog (see the type remarks).</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>
    ///     The scene, or null when the entry offers none (the layout, or every map of an install without view pictures).
    /// </returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="InvalidDataException">
    ///     A map has no interior (the scene reads every map's cells past the map's edges), or the pictures of the map
    ///     or of a map beyond its passages do not cut.
    /// </exception>
    internal async ValueTask<TravelsWorldSceneResult?> LoadSceneResultAsync(WorldEntry entry,
        CancellationToken cancellationToken)
    {
        var (catalog, own) = Resolve(entry);
        if (!own.HasScene3D || catalog.Layout is not { IsPlaced: true } layout ||
            !TryParseMap(own.Id, out var mapId) || layout.Map(mapId) is not { } placed)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_pictures is not { } pictures)
            {
                return null;
            }

            return await Task.Run(() =>
            {
                var interiors = InteriorsOf(layout, cancellationToken);
                var grid = GridOf(interiors, mapId);
                var art = ArtOf(pictures, mapId);
                var sampler = SamplerOf(layout, interiors);
                var parts = new List<TravelsScenePart>();
                foreach (var neighbor in TravelsSceneNeighbors.Find(placed, grid, layout,
                             (x, y) => sampler.Sample(mapId, x, y)))
                {
                    var neighborArt = ArtOf(pictures, neighbor.MapId);
                    parts.Add(new TravelsScenePart(neighbor, GridOf(interiors, neighbor.MapId),
                        neighborArt.WallHeight, neighborArt.EyeHeight, neighborArt.FloorPicture));
                }

                var snapshot = new TravelsSceneSnapshot(placed, grid, art.EyeHeight, art.FloorPicture,
                    Array.AsReadOnly(parts.ToArray()))
                {
                    HandOffs = TravelsHandOffTable.ForScene(placed, grid, parts, layout, id => GridOf(interiors, id),
                        sampler)
                };
                var fade = FadeOf(pictures, catalog, layout, interiors, cancellationToken);
                var sheet = fade?.Sheet(art);

                // Design d20 3.7: the one spot of the scene, made before Build because the background is handed into
                // it, turns and darkens the background and is the scene's lens control for every draw.
                var spot = GameLens > 0 ? TravelsGameSpot.For(snapshot) : null;
                var result = TravelsWorldSceneBuilder.Build(Game.Game, placed, grid, layout, art, Content, parts,
                    GameLens > 0, spot is null ? null : TravelsGameBackground.For(pictures, mapId, spot), spot) with
                {
                    Shade = sheet?.Shade,
                    FadeRefusal = _fadeRefusal,
                    Unfaded = sheet?.Unfaded ?? Array.Empty<string>(),
                    ReadsSideArt = sheet?.ReadsSideArt == true,
                    Snapshot = snapshot
                };

                // D28: what the UI thread's rules read, published once the scene has built and before it returns.
                _snapshots[mapId] = snapshot;
                return result;
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     Builds, once, the model a scene's model key names: a map entry's identity; that identity with open edges
    ///     (<see cref="TravelsWorldIds.OpenMap" />), whose model leaves out the faces where the 3D view shows a
    ///     neighbor; or such a key with the id of the map whose scene shows it
    ///     (<see cref="TravelsWorldIds.OpenMapFrom" />): a neighbor whose facing edge does not lead back reads the shown
    ///     map's cells past it (<see cref="TravelsSceneNeighbors.OneWayOutside" />, design d20 D17).
    /// </summary>
    /// <param name="modelKey">The key.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>
    ///     The model, or null for a key the loaded catalog does not hold as a 3D map, for an open-edge key not written
    ///     exactly as <see cref="TravelsWorldIds.OpenMap" /> or <see cref="TravelsWorldIds.OpenMapFrom" /> writes it,
    ///     and for a key with the shown map's id that no scene writes (<see cref="TravelsSceneNeighbors.OneWay" />
    ///     gives no neighbor for it), as for any key the writer did not write.
    /// </returns>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="InvalidDataException">A map has no interior, or the pictures do not cut.</exception>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);

        // D6: a key with an open-edge suffix names the map with the faces left out where the 3D view shows a
        // neighbor; D17: a key that also names the shown map is a neighbor whose facing edge does not lead back.
        TravelsSceneOpenings? openings = null;
        var entryKey = modelKey;
        var shownMapId = 0;
        if (TravelsWorldIds.TryParseOpenMap(modelKey, out var openMapId, out var parsed))
        {
            entryKey = TravelsWorldIds.Map(openMapId);
            openings = parsed;
        }
        else if (TravelsWorldIds.TryParseOpenMapFrom(modelKey, out var oneWayMapId, out var oneWayOpenings,
                     out var oneWayShownMapId))
        {
            entryKey = TravelsWorldIds.Map(oneWayMapId);
            openings = oneWayOpenings;
            shownMapId = oneWayShownMapId;
        }

        if (_catalog is not { Layout: { IsPlaced: true } layout } catalog ||
            !catalog.Catalog.TryGetEntry(entryKey, out var entry) || !entry.HasScene3D ||
            !TryParseMap(entryKey, out var mapId) || layout.Map(mapId) is null)
        {
            return null;
        }

        // D17: checked before the cache, so a key with the shown map's id that no scene writes is never built or kept.
        TravelsSceneNeighbor? oneWay = null;
        if (shownMapId != 0 && openings is not null)
        {
            oneWay = TravelsSceneNeighbors.OneWay(layout, mapId, openings, shownMapId);
            if (oneWay is null)
            {
                return null;
            }
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (openings is null && _models.TryGetValue(mapId, out var cached))
            {
                return cached;
            }

            if (openings is not null && _openModels.TryGetValue(modelKey, out var opened))
            {
                return opened;
            }

            if (_pictures is not { } pictures)
            {
                return null;
            }

            var label = entry.Label;
            var built = await Task.Run(() =>
            {
                var interiors = InteriorsOf(layout, cancellationToken);
                var grid = GridOf(interiors, mapId);
                var sampler = SamplerOf(layout, interiors);
                var objects = ObjectsOf(catalog, layout, interiors, cancellationToken);
                var cards = CardsOf(pictures.Game, objects.Map(mapId), catalog.Data.ObjectTables is { IsRead: true });
                var art = ArtOf(pictures, mapId);
                Func<int, int, TravelsCellBits> outside = (x, y) => sampler.Sample(mapId, x, y);
                if (oneWay is not null)
                {
                    // D17: past its facing edge the neighbor reads the shown map's cells, where the scene places them.
                    outside = TravelsSceneNeighbors.OneWayOutside(oneWay, layout.Map(shownMapId)!,
                        GridOf(interiors, shownMapId), outside);
                }

                var inputs = new TravelsSceneInputs(pictures.Game, mapId, label, grid,
                    interiors.Map(mapId).Provenance, layout.Graph.Dungeons[mapId - 1], outside, art)
                {
                    Cards = cards,
                    Openings = openings,
                    Fade = FadeOf(pictures, catalog, layout, interiors, cancellationToken)?.Sheet(art),
                    FadeRefusal = _fadeRefusal,
                    Sliced = GameLens > 0
                };
                return TravelsSceneDocuments.Build(inputs, cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
            if (openings is null)
            {
                _models[mapId] = built;
            }
            else
            {
                _openModels[modelKey] = built;
            }

            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            _map = null;
            _interiors = null;
            _objects = null;
            _sampler = null;
            _pictures = null;
            _art.Clear();
            _models.Clear();
            _openModels.Clear();
            _snapshots.Clear();
            _fade = null;
            _lensArt = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The loaded catalog an entry belongs to, and the catalog's own copy of the entry.</summary>
    private (TravelsWorldCatalogResult Catalog, WorldEntry Entry) Resolve(WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (entry.SourceGeneration != CurrentGeneration)
        {
            throw new ArgumentException("The entry belongs to another source generation.", nameof(entry));
        }

        if (_catalog is not { } catalog || !catalog.Catalog.TryGetEntry(entry.Id, out var own))
        {
            throw new ArgumentException("The entry is not part of this source's loaded catalog.", nameof(entry));
        }

        return (catalog, own);
    }

    /// <summary>Every map's interior, generated once per source.</summary>
    private TravelsWorldInteriors InteriorsOf(TravelsDungeonLayout layout, CancellationToken cancellationToken)
    {
        return _interiors ??= TravelsWorldInteriors.Build(Game, layout.Graph, cancellationToken);
    }

    /// <summary>
    ///     Every map's objects, placed once per source from the install's object tables: the layout's markers and the
    ///     models' cards read the same set.
    /// </summary>
    private TravelsWorldObjects ObjectsOf(TravelsWorldCatalogResult catalog, TravelsDungeonLayout layout,
        TravelsWorldInteriors interiors, CancellationToken cancellationToken)
    {
        return _objects ??= TravelsWorldObjects.Build(Game, layout.Graph, interiors, catalog.Data.ObjectTables,
            cancellationToken);
    }

    /// <summary>
    ///     A map's objects as cards (<see cref="TravelsSceneCards" />), each card picture read from the install on its
    ///     own; null when no card stands and the install's object tables did not read, so that such a map's model is
    ///     the map alone.
    /// </summary>
    private TravelsSceneCardSet? CardsOf(TravelsViewGame game, TravelsMapObjects objects, bool tablesRead)
    {
        var art = TravelsObjectArt.For(game.Game);
        var (pictures, unread) = TravelsSceneCards.ReadPictures(game, Root,
            TravelsSceneCards.CardPictureNames(objects, art));
        var cards = TravelsSceneCards.For(objects, art, pictures, unread);
        if (cards.Cards.Length == 0 && !tablesRead)
        {
            return null;
        }

        return cards;
    }

    /// <summary>
    ///     The source's one fade (D9 ruling 14), built and published once, before the first scene or model that needs it
    ///     returns; null while no publisher is attached, and for the source's life once the fade is refused (its
    ///     tables over Shared's bounds: the scenes are drawn without it, never refused for it). Called under the gate.
    /// </summary>
    /// <exception cref="InvalidDataException">A wall sheet does not cut, or a piece has no opaque pixel.</exception>
    private TravelsSceneFade? FadeOf(TravelsViewPictures pictures, TravelsWorldCatalogResult catalog,
        TravelsDungeonLayout layout, TravelsWorldInteriors interiors, CancellationToken cancellationToken)
    {
        if (_paletteLights is not { } publish || _fadeRefusal is not null)
        {
            return null;
        }

        if (_fade is { } built)
        {
            return built;
        }

        // Every wall sheet: Dawnstar's town (map 1) and its dungeons (map 2 stands for them); Stormhold's one sheet
        // twice, which the fade joins.
        TravelsSceneArt[] arts =
            [ArtOf(pictures, TravelsDungeonLayout.HubId), ArtOf(pictures, TravelsDungeonLayout.HubId + 1)];
        var objects = ObjectsOf(catalog, layout, interiors, cancellationToken);
        var objectArt = TravelsObjectArt.For(pictures.Game.Game);

        // A card picture's tables only under the sheet whose maps name it: the hub's under the town's sheet.
        var hubNames = new List<string>();
        var dungeonNames = new List<string>();
        for (var id = 1; id <= layout.Graph.Dungeons.Length; id++)
        {
            var names = id == TravelsDungeonLayout.HubId ? hubNames : dungeonNames;
            names.AddRange(TravelsSceneCards.CardPictureNames(objects.Map(id), objectArt));
        }

        var (cards, _) = TravelsSceneCards.ReadPictures(pictures.Game, Root, [.. hubNames, .. dungeonNames]);
        try
        {
            var fade = TravelsSceneFade.Build(pictures, arts,
                [CardPicturesOf(cards, hubNames), CardPicturesOf(cards, dungeonNames)], cancellationToken,
                GameLens > 0 ? TravelsGameLens.For(GameLensRows(pictures), GameLens) : null,
                GameLens > 0 ? ArtMapSheet(pictures, arts[1]) : null);
            _fade = fade;
            publish(fade.Environment);
            return fade;
        }
        catch (NotSupportedException refusal)
        {
            // The fade is refused, never the scene; kept for the source's life.
            _fadeRefusal = refusal.Message;
            return null;
        }
    }

    /// <summary>The card pictures read of a list of names, each once; a name not read is left out, as its cards.</summary>
    private static TravelsPicture[] CardPicturesOf(TravelsObjectPictures pictures, List<string> names)
    {
        return
        [
            .. names.Distinct(StringComparer.Ordinal).Where(name => pictures.Names.Contains(name))
                .Select(name => pictures[name])
        ];
    }

    /// <summary>The engine's cell sampler over every map, built once; refused when any map has no interior.</summary>
    private TravelsCellSampler SamplerOf(TravelsDungeonLayout layout, TravelsWorldInteriors interiors)
    {
        if (_sampler is { } sampler)
        {
            return sampler;
        }

        var grids = new List<TravelsInteriorGrid>(interiors.Maps.Count);
        foreach (var interior in interiors.Maps)
        {
            grids.Add(interior.Grid ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Map {interior.MapId} has no interior ({interior.Provenance.Refusal}); the game's load stops at a ") +
                "generator failure, so no map of this install is drawn in 3D."));
        }

        _sampler = new TravelsCellSampler(Game.Game, layout.Graph, grids);
        return _sampler;
    }

    /// <summary>A map's grid, refused when the generator built none.</summary>
    private static TravelsInteriorGrid GridOf(TravelsWorldInteriors interiors, int mapId)
    {
        var interior = interiors.Map(mapId);
        return interior.Grid ?? throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"Map {mapId} has no interior: {interior.Provenance.Refusal}"));
    }

    /// <summary>
    ///     The game's vertical depth rule measured once on this install's own art (<see cref="TravelsGameLens.Measure" />),
    ///     on a dungeon map's wall sheet (map 2), with that map's art's wall and eye heights.
    /// </summary>
    private TravelsGameLensRows GameLensRows(TravelsViewPictures pictures)
    {
        if (_gameLensRows is null)
        {
            var dungeon = TravelsSceneArt.Cut(pictures, TravelsDungeonLayout.HubId + 1);
            _gameLensRows = TravelsGameLens.Measure(pictures, TravelsDungeonLayout.HubId + 1, dungeon.WallHeight,
                dungeon.EyeHeight);
        }

        return _gameLensRows;
    }

    /// <summary>
    ///     The sheet the game lens's art map reads (the dungeons' wall sheet, map 2's) and how the game's compositor
    ///     reads its side walls, or null when that cannot be read.
    /// </summary>
    private static (string Sheet, float A, float B, float MirrorX)? ArtMapSheet(TravelsViewPictures pictures,
        TravelsSceneArt art)
    {
        return TravelsGameLens.SideWallSheet(pictures, TravelsDungeonLayout.HubId + 1) is { } sheet
            ? (art.Wall.Picture, sheet.A, sheet.B, sheet.MirrorX)
            : null;
    }

    /// <summary>
    ///     The game lens's side art for an art's wall face, made once for the source: at full strength only (below it
    ///     the lens blends coordinates, which an atlas cannot follow), for the sheet the art map reads (the dungeons',
    ///     map 2's: one environment carries one art map, so Dawnstar's town keeps its lens picture), and for a
    ///     flattened, opaque face drawn once a cell. Null otherwise, and when the art cannot be made (the face then
    ///     keeps its lens picture and the art map reads what it read before).
    /// </summary>
    private TravelsSceneLensArt? LensArtOf(TravelsViewPictures pictures, TravelsSceneArt art)
    {
        var face = art.WallFace;
        if (GameLens < 1 || face.Kind == TravelsSceneWallFaceKind.Cut || face.Repeat != 1 || face.HasTransparency ||
            !string.Equals(art.Wall.Picture, pictures.Game.WallPicture(TravelsDungeonLayout.HubId + 1),
                StringComparison.Ordinal))
        {
            return null;
        }

        if (!_lensArtTried)
        {
            _lensArtTried = true;
            try
            {
                var dungeon = TravelsSceneArt.Cut(pictures, TravelsDungeonLayout.HubId + 1);
                _lensArt = TravelsGameLensArt.Build(pictures, TravelsDungeonLayout.HubId + 1, GameLensRows(pictures),
                    dungeon.WallHeight, dungeon.EyeHeight, face.Width, face.Height);
            }
            catch (InvalidDataException)
            {
                _lensArt = null;
            }
        }

        return _lensArt;
    }

    /// <summary>A map's cut art, cut once (Dawnstar's town and dungeons cut different sheets).</summary>
    private TravelsSceneArt ArtOf(TravelsViewPictures pictures, int mapId)
    {
        if (!_art.TryGetValue(mapId, out var art))
        {
            art = TravelsSceneArt.Cut(pictures, mapId);
            if (GameLens > 0)
            {
                // The game lens's faces draw the brick-lines tile (TravelsSceneSideWall), not the edge-flattened
                // picture free roam draws (TravelsSceneEdgeWall).
                art = art.WithWallFace(art.WallFace.WithoutEdges());

                // The game's depth scale takes floor and ceiling tiles by its own rows (TravelsGameLensTiles).
                art = art.WithTiles(TravelsGameLensTiles.For(pictures[art.FloorPicture], art,
                    TravelsGameLens.For(GameLensRows(pictures), 1)));

                // At full strength the side walls of the art-mapped sheet read the game's own screen
                // (TravelsSceneLensArt): the face's image becomes the atlas of its picture and that art.
                if (LensArtOf(pictures, art) is { } lensArt)
                {
                    art = art.WithWallFace(art.WallFace.WithLensArt(lensArt));
                }
            }

            _art[mapId] = art;
        }

        return art;
    }

    /// <summary>
    ///     The install's view pictures, or why they do not read: a picture the store refuses, or a file that cannot be
    ///     read. The pictures are art only the 3D view needs, so neither takes the 2D catalog down.
    /// </summary>
    private static (TravelsViewPictures? Pictures, string? Refusal) ReadPictures(TravelsWorldGame game, string root)
    {
        try
        {
            return (TravelsPictureStore.Read(TravelsViewGame.For(game.Game), root), null);
        }
        catch (InvalidDataException exception)
        {
            return (null, exception.Message);
        }
        catch (IOException exception)
        {
            return (null, exception.Message);
        }
        catch (UnauthorizedAccessException exception)
        {
            return (null, exception.Message);
        }
    }

    /// <summary>The map id of a map entry's identity (<c>travels/dungeon/N</c>), or false.</summary>
    private static bool TryParseMap(string id, out int mapId)
    {
        mapId = 0;
        return id.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.Ordinal) &&
               int.TryParse(id.AsSpan(TravelsWorldIds.MapPrefix.Length), NumberStyles.None,
                   CultureInfo.InvariantCulture, out mapId) && mapId >= 1;
    }
}
