using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>One view area of the game's screen and its report lines.</summary>
/// <param name="Rgba">The 176 x 156 RGBA pixels, row-major, alpha 255 everywhere.</param>
/// <param name="Report">The report, as classic screen export writes it.</param>
internal sealed record TravelsScreenFrame(ReadOnlyMemory<byte> Rgba, ImmutableArray<string> Report);

/// <summary>
///     The game's screen of one Stormhold or Dawnstar install, for any map, cell and facing: what classic screen export
///     draws and Explore &gt; Maps' game screen panel shows. Reads the install, generates every map and places every
///     map's objects once; reads the view pictures at the first picture.
/// </summary>
/// <remarks>
///     <para>
///         <b>One computation.</b> <see cref="Open" /> and <see cref="Compose" /> are the steps classic screen export
///         took itself, in the same order and with the same refusals: the install's tables
///         (<see cref="TravelsWorldInstall" />), every map's interior (<see cref="TravelsWorldInteriors" />), a map the
///         generator refuses refusing the whole world, every map's objects (<see cref="TravelsWorldObjects" />); then,
///         per picture, the player's cell read from the object grid (outside the map, or rock, a person or a monster,
///         refused), the view pictures (<see cref="TravelsPictureStore" />, read once and kept), the engine's cell read
///         of the whole world (<see cref="TravelsCellSampler" />, over the walls' grids or, with objects, the object
///         grids), the frame (<see cref="TravelsViewCompositor" />) and, with objects, the object pass
///         (<see cref="TravelsViewObjectPass" />, its pictures read for each picture) and the report
///         (<see cref="TravelsViewReport" />). The command keeps its parsers and its outputs, which the panel never
///         calls.
///     </para>
///     <para>
///         <b>Places.</b> <see cref="Locate" /> names the map, cell and facing under a 3D eye in a map's scene, the
///         maps beyond its passages included where the scene places them (<see cref="TravelsSceneNeighbors" />, over
///         the walls' grids, as the world source finds them), by <see cref="TravelsScreenPlaces.Locate" />.
///         Written from the clean-room specifications of the games' view and edges (TRAVELS-3D S5, S6), themselves
///         read from the games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
///     <para>
///         <b>The walk.</b> <see cref="Walker" /> steps over the same grids (<see cref="TravelsWalker" />);
///         <see cref="ComposeWalked" /> draws a walked state, its stand test reading the grid it draws from;
///         <see cref="Start" />, <see cref="Art" /> and <see cref="ScenePose" /> give a scene's start and the 3D pose
///         of a place by the scene's own rules (<see cref="TravelsWorldSceneBuilder" />,
///         <see cref="TravelsSceneCamera" />).
///     </para>
///     <para>Not thread-safe: one call at a time.</para>
/// </remarks>
internal sealed class TravelsScreenWorld
{
    /// <summary>The rule a matched pose of the Faithful walk names (<see cref="ScenePose" />).</summary>
    public const string WalkRule = "the Original Art walk's cell and facing";

    // The maps beyond the passages in the order they claim a scene cell (TravelsScreenPlaces.Locate): the x edges first.
    private static readonly TravelsEdge[] SnapOrder =
        [TravelsEdge.West, TravelsEdge.East, TravelsEdge.North, TravelsEdge.South];

    private readonly Dictionary<int, TravelsSceneArt> _art = new();
    private readonly TravelsWorldInteriors _interiors;
    private readonly Dictionary<int, IReadOnlyList<TravelsSceneNeighbor>> _neighbors = new();
    private readonly TravelsWorldObjects _objects;
    private readonly string _root;
    private TravelsCellSampler? _objectSampler;
    private TravelsViewPictures? _pictures;
    private TravelsCellSampler? _wallSampler;
    private TravelsWalker? _walker;
    private bool _walkerBuilt;

    private TravelsScreenWorld(BethesdaGame game, string root, TravelsGeometryTable graph,
        TravelsWorldInteriors interiors, TravelsWorldObjects objects)
    {
        Game = game;
        _root = root;
        Graph = graph;
        _interiors = interiors;
        _objects = objects;
        View = TravelsViewGame.For(game);
        Layout = TravelsDungeonLayout.Build(graph);
    }

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The game's view: its pictures and art rules.</summary>
    public TravelsViewGame View { get; }

    /// <summary>The install's parsed <c>geomin.dat</c>.</summary>
    public TravelsGeometryTable Graph { get; }

    /// <summary>The layout the graph places (the frame of every scene).</summary>
    public TravelsDungeonLayout Layout { get; }

    /// <summary>
    ///     Reads an install, generates every map and places every map's objects (see the type remarks), refusing as
    ///     classic screen export refuses.
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="root">The game's JAR, or the folder it was unpacked into.</param>
    /// <param name="cancellationToken">
    ///     Checked between the steps and handed to the generation and the placement.
    /// </param>
    /// <returns>The world.</returns>
    /// <exception cref="ArgumentException">The root is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="InvalidOperationException">
    ///     The install offers no maps, a map's interior was refused, or the objects do not place.
    /// </exception>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the root.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static TravelsScreenWorld Open(BethesdaGame game, string root, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar share this engine.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var world = TravelsWorldGame.For(game);
        var data = TravelsWorldInstall.Read(world, root, cancellationToken);
        if (data.Refusal is { } refusal)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The {world.Title} install offers no maps: {refusal.TrimEnd('.')}."));
        }

        var graph = data.Graph!;
        cancellationToken.ThrowIfCancellationRequested();

        var interiors = TravelsWorldInteriors.Build(world, graph, cancellationToken);
        foreach (var map in interiors.Maps)
        {
            if (!map.IsGenerated)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {map.MapId}'s interior was refused by the generator ({map.Provenance.Refusal}); the game's " +
                    $"own load stops at such a map, so it never shows a screen."));
            }
        }

        var objects = TravelsWorldObjects.Build(world, graph, interiors, data.ObjectTables, cancellationToken);
        return new TravelsScreenWorld(game, root, graph, interiors, objects);
    }

    /// <summary>
    ///     Draws the view area of one map, cell and facing and writes its report, as classic screen export does (see
    ///     the type remarks).
    /// </summary>
    /// <param name="mapId">The map, 1 (the hub) to 37.</param>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="drawObjects">Whether the monsters, chests and people in view are drawn.</param>
    /// <param name="cancellationToken">
    ///     Checked before the cell is read, after the view pictures and after the object pictures.
    /// </param>
    /// <returns>The picture and its report.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The map id is not 1 to 37, the facing not 1 to 4, or a cell coordinate is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The cell is outside the map, or the game refuses a step onto it.
    /// </exception>
    /// <exception cref="InvalidDataException">A picture is missing or not the game's.</exception>
    /// <exception cref="IOException">The install cannot be read.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsScreenFrame Compose(int mapId, int x, int y, int facing, bool drawObjects,
        CancellationToken cancellationToken)
    {
        CheckPlace(mapId, x, y, facing);
        cancellationToken.ThrowIfCancellationRequested();
        return ComposeOn(_objects.Map(mapId).Grid ?? _interiors.Map(mapId).Grid!, true, mapId, x, y, facing,
            drawObjects, cancellationToken);
    }

    /// <summary>
    ///     Draws the view area of one map, cell and facing for the Faithful walk: as <see cref="Compose" />, but the
    ///     player's cell is read from the grid the picture is drawn from (the object grid with objects, the walls' grid
    ///     without) and, without objects, only for rock, so a monster's or a person's cell is refused only while the
    ///     objects are drawn, as by the walk's own test (<see cref="TravelsWalker.Blocking" />).
    /// </summary>
    /// <param name="mapId">The map, 1 (the hub) to 37.</param>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="drawObjects">Whether the monsters, chests and people in view are drawn (and block).</param>
    /// <param name="cancellationToken">As <see cref="Compose" />'s.</param>
    /// <returns>The picture and its report.</returns>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="Compose" />'s.</exception>
    /// <exception cref="InvalidOperationException">
    ///     The cell is outside the map, or holds rock, or (with objects) a person or a monster.
    /// </exception>
    /// <exception cref="InvalidDataException">A picture is missing or not the game's.</exception>
    /// <exception cref="IOException">The install cannot be read.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsScreenFrame ComposeWalked(int mapId, int x, int y, int facing, bool drawObjects,
        CancellationToken cancellationToken)
    {
        CheckPlace(mapId, x, y, facing);
        cancellationToken.ThrowIfCancellationRequested();
        var standGrid = _interiors.Map(mapId).Grid!;
        if (drawObjects)
        {
            standGrid = _objects.Map(mapId).Grid ?? standGrid;
        }

        return ComposeOn(standGrid, drawObjects, mapId, x, y, facing, drawObjects, cancellationToken);
    }

    /// <summary>
    ///     The steps of the Faithful walk over every map's walls' grid and object grid (the object grid where objects
    ///     were placed, else the walls'), built on the first read; null when the layout does not place.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     A grid is not the size its map is placed at (not kept: thrown again on each read).
    /// </exception>
    public TravelsWalker? Walker
    {
        get
        {
            if (_walkerBuilt)
            {
                return _walker;
            }

            if (!Layout.IsPlaced)
            {
                _walkerBuilt = true;
                return null;
            }

            var walls = new List<TravelsInteriorGrid>(_interiors.Maps.Count);
            var objects = new List<TravelsInteriorGrid>(_interiors.Maps.Count);
            foreach (var map in _interiors.Maps)
            {
                var grid = map.Grid!;
                walls.Add(grid);
                objects.Add(_objects.Map(map.MapId).Grid ?? grid);
            }

            // Kept only once the constructor returns: a failure is not cached and reaches the caller each time.
            _walker = new TravelsWalker(Game, Layout, walls, objects);
            _walkerBuilt = true;
            return _walker;
        }
    }

    /// <summary>A map's art (<see cref="TravelsSceneArt.Cut" />), cut once, as the world source cuts it.</summary>
    /// <param name="mapId">The map, 1 to 37.</param>
    /// <returns>The art.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The map id is not 1 to 37.</exception>
    /// <exception cref="InvalidDataException">A picture is missing or not the game's, or does not cut.</exception>
    /// <exception cref="IOException">The install cannot be read.</exception>
    public TravelsSceneArt Art(int mapId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mapId, TravelsGeometryTable.RowCount);
        if (!_art.TryGetValue(mapId, out var art))
        {
            art = TravelsSceneArt.Cut(_pictures ??= TravelsPictureStore.Read(View, _root), mapId);
            _art[mapId] = art;
        }

        return art;
    }

    /// <summary>Where a map's 3D scene starts (<see cref="TravelsWorldSceneBuilder.Start" />).</summary>
    /// <param name="sceneMapId">The map whose scene it is.</param>
    /// <returns>The start cell and facing.</returns>
    /// <exception cref="InvalidOperationException">The map is not placed.</exception>
    /// <exception cref="InvalidDataException">No cell of the map is walkable, or its art does not cut.</exception>
    /// <exception cref="IOException">The install cannot be read.</exception>
    public TravelsSceneStart Start(int sceneMapId)
    {
        if (!Layout.IsPlaced || Layout.Map(sceneMapId) is not { } placed)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"Map {sceneMapId} is not placed: the install's maps do not place on one plane."));
        }

        var collision = new TravelsGridCollision(_interiors.Map(sceneMapId).Grid!,
            TravelsWorldSceneBuilder.Origin(placed), Art(sceneMapId).WallHeight);
        return TravelsWorldSceneBuilder.Start(Game, placed, Layout, collision);
    }

    /// <summary>
    ///     The 3D pose of a place in a map's scene by the scene's start rule
    ///     (<see cref="TravelsSceneCamera.StartPose" />), the place's map standing where the scene places it; null when
    ///     the scene shows no such map.
    /// </summary>
    /// <param name="sceneMapId">The map whose scene it is.</param>
    /// <param name="place">The place.</param>
    /// <param name="gameLens">
    ///     Whether the scene draws the game's depth scale: the pose then looks level along the facing, unturned, as the
    ///     scene's own start does under the scale (<see cref="TravelsSceneCamera.StartPose" />).
    /// </param>
    /// <returns>The pose, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The place's map id or facing is outside the game's ranges.
    /// </exception>
    /// <exception cref="InvalidDataException">The place's art does not cut.</exception>
    /// <exception cref="IOException">The install cannot be read.</exception>
    public CameraPose? ScenePose(int sceneMapId, TravelsScreenPlace place, bool gameLens = false)
    {
        if (!Layout.IsPlaced || Layout.Map(sceneMapId) is not { } shown)
        {
            return null;
        }

        Vector3 origin;
        if (place.MapId == sceneMapId)
        {
            origin = TravelsWorldSceneBuilder.Origin(shown);
        }
        else if (Neighbors(sceneMapId).FirstOrDefault(neighbor => neighbor.MapId == place.MapId) is { } beyond)
        {
            origin = new Vector3(TravelsSceneUnits.CellUnits * beyond.OriginX, 0f,
                TravelsSceneUnits.CellUnits * beyond.OriginY);
        }
        else
        {
            return null;
        }

        return TravelsSceneCamera.StartPose(origin, new TravelsSceneStart(place.X, place.Y, place.Facing, WalkRule),
            Art(place.MapId), gameLens);
    }

    /// <summary>Refuses a map, cell or facing outside the game's ranges, as <see cref="Compose" /> documents.</summary>
    /// <param name="mapId">The map.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="facing">The facing.</param>
    private static void CheckPlace(int mapId, int x, int y, int facing)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mapId, TravelsGeometryTable.RowCount);
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfLessThan(facing, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(facing, 4);
    }

    /// <summary>
    ///     The steps of <see cref="Compose" /> after the argument checks, on a given grid for the player's cell: the cell
    ///     checks, the pictures, the frame and, with objects, the object pass and the report. Without
    ///     <paramref name="objectsStand" /> only the cell's rock bit refuses it.
    /// </summary>
    /// <param name="grid">The grid the player's cell is read from.</param>
    /// <param name="objectsStand">Whether a person or a monster on the cell refuses it too.</param>
    /// <param name="mapId">The map.</param>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing.</param>
    /// <param name="drawObjects">Whether the objects in view are drawn.</param>
    /// <param name="cancellationToken">As <see cref="Compose" />'s.</param>
    /// <returns>The picture and its report.</returns>
    private TravelsScreenFrame ComposeOn(TravelsInteriorGrid grid, bool objectsStand, int mapId, int x, int y,
        int facing, bool drawObjects, CancellationToken cancellationToken)
    {
        if (x >= grid.Size || y >= grid.Size)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"Cell ({x}, {y}) is outside map {mapId}, which is {grid.Size} x {grid.Size} cells (x and y from 0 to " +
                $"{grid.Size - 1})."));
        }

        var stand = grid[x, y];
        if (!objectsStand)
        {
            // The Faithful walk without objects: only rock refuses the player's own cell (TravelsWalker.Blocking).
            stand &= TravelsCellBits.Rock;
        }

        if (Blocking(stand) is { } what)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The player cannot stand on cell ({x}, {y}) of map {mapId}: it holds {what}, and the game refuses a " +
                $"step onto rock, a monster or a person."));
        }

        var pictures = _pictures ??= TravelsPictureStore.Read(View, _root);
        cancellationToken.ThrowIfCancellationRequested();

        var sampler = SamplerOf(drawObjects);
        Func<int, int, TravelsCellBits> sample = (cellX, cellY) => sampler.Sample(mapId, cellX, cellY);
        var frame = TravelsViewCompositor.Compose(pictures, sample, mapId, x, y, facing);
        if (!drawObjects)
        {
            return new TravelsScreenFrame(frame.Rgba, TravelsViewReport.LinesWithoutObjects(frame));
        }

        var plan = TravelsViewObjectPass.Plan(View, _objects.Map(mapId), sample, mapId, x, y, facing);
        var objectPictures = TravelsObjectPictures.Read(View, _root, plan.PictureNames);
        cancellationToken.ThrowIfCancellationRequested();
        return new TravelsScreenFrame(TravelsViewObjectPass.Draw(frame, plan, objectPictures).Rgba,
            TravelsViewReport.Lines(frame, plan));
    }

    /// <summary>
    ///     The maps a map's 3D scene shows beyond its passages (<see cref="TravelsSceneNeighbors.Find" />, over the
    ///     walls' grids, as the world source finds them), found once per map; empty when the layout or the map is not
    ///     placed.
    /// </summary>
    /// <param name="mapId">The map whose scene it is.</param>
    /// <returns>The neighbors in edge order.</returns>
    public IReadOnlyList<TravelsSceneNeighbor> Neighbors(int mapId)
    {
        if (_neighbors.TryGetValue(mapId, out var cached))
        {
            return cached;
        }

        if (!Layout.IsPlaced || Layout.Map(mapId) is not { } placed)
        {
            return Array.Empty<TravelsSceneNeighbor>();
        }

        var sampler = SamplerOf(false);
        var found = TravelsSceneNeighbors.Find(placed, _interiors.Map(mapId).Grid!, Layout,
            (cellX, cellY) => sampler.Sample(mapId, cellX, cellY));
        _neighbors[mapId] = found;
        return found;
    }

    /// <summary>
    ///     The map, cell and facing under a 3D eye in a map's scene (<see cref="TravelsScreenPlaces.Locate" />), or
    ///     null when the eye stands in no map's cell or the scene's map is not placed.
    /// </summary>
    /// <param name="sceneMapId">The map whose scene the eye is in.</param>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The eye's forward direction.</param>
    /// <returns>The place, or null.</returns>
    public TravelsScreenPlace? Locate(int sceneMapId, Vector3 eye, Vector3 forward)
    {
        if (!Layout.IsPlaced || Layout.Map(sceneMapId) is not { } placed)
        {
            return null;
        }

        return TravelsScreenPlaces.Locate(placed, Neighbors(sceneMapId), eye, forward);
    }

    /// <summary>
    ///     The place nearest a 3D eye in a map's scene that a test accepts (<see cref="TravelsGameSnap.Nearest" />), over
    ///     the scene's map and the maps beyond its passages in <see cref="TravelsScreenPlaces.Locate" />'s claiming order
    ///     (west, east, north, south), or null when the scene's map is not placed, the eye is not finite or no cell is
    ///     accepted.
    /// </summary>
    /// <param name="sceneMapId">The map whose scene the eye is in.</param>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The eye's forward direction.</param>
    /// <param name="usable">Whether a map's cell (map id, x, y) is a place the caller accepts.</param>
    /// <returns>The place, or null.</returns>
    /// <exception cref="ArgumentNullException">The test is null.</exception>
    public TravelsScreenPlace? Snap(int sceneMapId, Vector3 eye, Vector3 forward, Func<int, int, int, bool> usable)
    {
        ArgumentNullException.ThrowIfNull(usable);
        if (!Layout.IsPlaced || Layout.Map(sceneMapId) is not { } placed)
        {
            return null;
        }

        var neighbors = Neighbors(sceneMapId);
        var parts = new List<TravelsSnapPart>(neighbors.Count + 1)
        {
            new(placed.Id, placed.OriginX, placed.OriginY, placed.Size)
        };
        foreach (var edge in SnapOrder)
        {
            foreach (var neighbor in neighbors)
            {
                if (neighbor.Edge == edge)
                {
                    parts.Add(new TravelsSnapPart(neighbor.MapId, neighbor.OriginX, neighbor.OriginY, neighbor.Size));
                }
            }
        }

        return TravelsGameSnap.Nearest(CollectionsMarshal.AsSpan(parts), eye, forward, usable);
    }

    /// <summary>
    ///     What the player's cell holds that the game refuses a step onto, in the order rock, a person, a monster, or
    ///     null when a step may end there.
    /// </summary>
    /// <param name="value">The cell's value.</param>
    /// <returns>The words for the refusal, or null.</returns>
    private static string? Blocking(TravelsCellBits value)
    {
        if ((value & TravelsCellBits.Rock) != 0)
        {
            return "rock";
        }

        if ((value & TravelsCellBits.Person) != 0)
        {
            return "a person";
        }

        if ((value & TravelsCellBits.Monster) != 0)
        {
            return "a monster";
        }

        return null;
    }

    /// <summary>
    ///     The engine's cell read of the whole world, built once each: over every map's walls' grid, or, with objects,
    ///     over every map's object grid where its objects were placed (else its walls' grid).
    /// </summary>
    /// <param name="objects">Whether the cells carry the object bits.</param>
    /// <returns>The sampler.</returns>
    private TravelsCellSampler SamplerOf(bool objects)
    {
        if (objects)
        {
            return _objectSampler ??= BuildSampler(true);
        }

        return _wallSampler ??= BuildSampler(false);
    }

    /// <summary>A cell sampler over every map's grid in map order (see <see cref="SamplerOf" />).</summary>
    /// <param name="objects">Whether to take the object grids.</param>
    /// <returns>The sampler.</returns>
    private TravelsCellSampler BuildSampler(bool objects)
    {
        var grids = new List<TravelsInteriorGrid>(_interiors.Maps.Count);
        foreach (var map in _interiors.Maps)
        {
            var grid = map.Grid!;
            if (objects)
            {
                grid = _objects.Map(map.MapId).Grid ?? grid;
            }

            grids.Add(grid);
        }

        return new TravelsCellSampler(Game, Graph, grids);
    }
}
