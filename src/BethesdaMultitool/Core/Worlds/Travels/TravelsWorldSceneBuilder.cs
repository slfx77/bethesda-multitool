using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>Where a map's scene opens: a cell of the map's own grid, a facing and the rule that chose them.</summary>
/// <param name="X">The column, 0 the west.</param>
/// <param name="Y">The row, 0 the north.</param>
/// <param name="Facing">The game's facing: 1 north, 2 east, 3 south, 4 west.</param>
/// <param name="Rule">Why this cell and facing, in words.</param>
internal sealed record TravelsSceneStart(int X, int Y, int Facing, string Rule);

/// <summary>A built map scene with what the Inspection panel describes of it.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="Size">The map's cells along each side.</param>
/// <param name="Art">The art cut for the map, which gives its wall and eye heights.</param>
/// <param name="Start">The start cell and facing.</param>
internal sealed record TravelsWorldSceneResult(
    WorldSceneDocument Document,
    int MapId,
    int Size,
    TravelsSceneArt Art,
    TravelsSceneStart Start)
{
    /// <summary>
    ///     The maps the scene places beyond the map's passages (<see cref="TravelsSceneNeighbors" />), in edge order
    ///     north, east, south, west; empty for a scene of the map alone.
    /// </summary>
    public IReadOnlyList<TravelsSceneNeighbor> Neighbors { get; init; } = Array.Empty<TravelsSceneNeighbor>();

    /// <summary>
    ///     The fade of the scene's map (D9), or null when the source has no palette light publisher attached or its
    ///     fade was refused.
    /// </summary>
    public TravelsSceneShade? Shade { get; init; }

    /// <summary>Why an attached source draws no fade (its tables exceed Shared's bounds), or null.</summary>
    public string? FadeRefusal { get; init; }

    /// <summary>
    ///     The pictures of the map's wall sheet left unfaded (more colors than a palette holds); empty for none.
    /// </summary>
    public IReadOnlyList<string> Unfaded { get; init; } = Array.Empty<string>();

    /// <summary>
    ///     What the UI thread's rules read of the scene (<see cref="TravelsSceneSnapshot" />, design d20 D28), or null
    ///     for a result built without a source.
    /// </summary>
    public TravelsSceneSnapshot? Snapshot { get; init; }

    /// <summary>
    ///     Whether the scene was built under the game's depth scale (<see cref="TravelsGameLens" />): a level start that
    ///     faces a side, the game's own background in place of the floor and ceiling (<see cref="TravelsGameBackground" />).
    /// </summary>
    public bool GameLens { get; init; }

    /// <summary>
    ///     Whether the scene's fade has an art map that reads the wall face's side art
    ///     (<see cref="TravelsSceneLensArt" />): the game lens at full strength with a palette light environment; false
    ///     without a fade.
    /// </summary>
    public bool ReadsSideArt { get; init; }
}

/// <summary>
///     Builds the scene document of one Stormhold or Dawnstar map: the layout's frame, one instance of the map's model
///     at its layout offset, one of each map beyond its passages where the game's step enters it, the start pose
///     and the walk collision. The models (<see cref="TravelsSceneDocuments" />) are loaded by the instances' model
///     keys when a view first needs them.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="TravelsWorldFrame.Coordinates" />: map point (u, v) in layout cells is world point
///         (144 u, 0, 144 v), +X east, +Y up, +Z south, so the layout map and every scene share one frame. The model is
///         local (its cell (0, 0) at the model origin); the instance is translated to the map's layout cell
///         (<see cref="Origin" />), its bounds the model's own, the document's bounds the world bounds of the map and
///         of the maps beyond its passages (see <b>Neighbors</b>). The
///         instance's identity is the map's 2D marker's (<see cref="TravelsWorldLegend.MapElement" />), so a selection
///         follows a switch between the views.
///     </para>
///     <para>
///         <b>Start.</b> The first that applies, each only when the game lets the player stand on its cell (no rock,
///         person or monster: <see cref="TravelsGridCollision.IsGameStandable" />, not the free walk's rock-only rule):
///         the hub's new-game cell (Dawnstar
///         (9, 9) facing north, Stormhold (9, 10) facing north: the placement the game takes when a new game starts, S4
///         1.6 and 2.6, seen in both running games on 2026-11-15); a dungeon's return doorway cell on its edge, facing
///         inward, where the game's step across that edge puts a player coming from the hub's side (S5 2.1: the crossed
///         coordinate becomes 0 or the last, the other is kept, the facing is kept; S2 4.2: the passage at the edge's
///         middle cell); else its onward doorway cell the same way; else the walkable cell nearest the map's center,
///         facing north (a presentation default). The eye stands at the art's derived eye height above the floor, 25
///         units inside the cell's back edge, looking down to the game's horizon row, and the scene states a lens
///         fitted to the game's screen and the game's view shape, 176 / 156, in which the 3D view frames its picture by
///         default (<see cref="TravelsSceneCamera" />: the lens DERIVED, not the game's camera; the shape the game's).
///     </para>
///     <para>
///         <b>Neighbors</b> (<see cref="TravelsSceneNeighbors" />): each map beyond a passage stands flush
///         against the map's edge, its cross coordinate shifted by 8 between the hub and a dungeon (the game's step,
///         S5 2.1), so a hub neighbor stands 8 cells nearer than on the layout map; the map's own key then names
///         its open edges (<see cref="TravelsWorldIds.OpenMap" />) and each neighbor's key its edge facing the map,
///         with the shown map's id when that edge does not lead back (<see cref="TravelsWorldIds.OpenMapFrom" />).
///         Every scene's walk crosses into every map it shows beyond a passage
///         (<see cref="TravelsJoinedCollision" />; design d20 D17: walls block, doorways never); where the step puts
///         two maps beyond neighboring edges of the hub into one 8 x 8 square, the walk enters neither.
///     </para>
///     <para>
///         <b>Background.</b> The game's background picture holds a horizon drawn for its own fixed view, which a free
///         camera cannot match, so the scene states a black clear (<see cref="FrameClear" />): past the fog's end the
///         games draw nothing (D9; a presentation choice). Written from the
///         clean-room specifications of the games' movement and town (TRAVELS-3D S4, S5), themselves read from the
///         games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsWorldSceneBuilder
{
    /// <summary>The rule of Dawnstar's town start.</summary>
    public const string DawnstarHubRule = "the town's center cell (9, 9) facing north, where a new game starts";

    /// <summary>The rule of Stormhold's camp start.</summary>
    public const string StormholdHubRule = "the camp cell (9, 10) facing north, where a new game starts";

    /// <summary>The rule of the fallback start.</summary>
    public const string FallbackRule =
        "no doorway cell to stand in: the walkable cell nearest the map's center, facing north " +
        "(a presentation default)";

    /// <summary>The game's facing north (y - 1).</summary>
    public const int North = 1;

    /// <summary>The game's facing east (x + 1).</summary>
    public const int East = 2;

    /// <summary>The game's facing south (y + 1).</summary>
    public const int South = 3;

    /// <summary>The game's facing west (x - 1).</summary>
    public const int West = 4;

    /// <summary>The Inspection text of the scenes' clear.</summary>
    public const string FrameClearSummary = "black: past the fog's end the games draw nothing (derived)";

    /// <summary>The clear every map's scene states: black (see the type remarks).</summary>
    public static ClassicSolidScreenBackground FrameClear { get; } = new(0, 0, 0, FrameClearSummary);

    // The doorway kinds in the order the start tries them.
    private static readonly TravelsDoorwayKind[] DoorwayOrder = [TravelsDoorwayKind.Return, TravelsDoorwayKind.Onward];

    /// <summary>Builds the scene of a map alone, no map beyond its passages (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="map">The placed map.</param>
    /// <param name="grid">The map's cells.</param>
    /// <param name="layout">The placed layout (its doorways give the start).</param>
    /// <param name="art">The map's art (its wall and eye heights).</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The grid is not the map's size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="InvalidDataException">No cell of the map is walkable.</exception>
    public static TravelsWorldSceneResult Build(BethesdaGame game, TravelsPlacedMap map, TravelsInteriorGrid grid,
        TravelsDungeonLayout layout, TravelsSceneArt art, IWorldSceneContentProvider content)
    {
        return Build(game, map, grid, layout, art, content, Array.Empty<TravelsScenePart>());
    }

    /// <summary>Builds the scene of a map with the maps beyond its passages (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="map">The placed map.</param>
    /// <param name="grid">The map's cells.</param>
    /// <param name="layout">The placed layout (its doorways give the start).</param>
    /// <param name="art">The map's art (its wall and eye heights).</param>
    /// <param name="content">The provider that resolves the instances' model keys.</param>
    /// <param name="neighbors">
    ///     The maps beyond its passages (<see cref="TravelsSceneNeighbors.Find" />), with their grids and wall
    ///     heights (their eye heights and pictures are for the lens's snapshot; the scene does not read them); the
    ///     walk joins every one of them.
    /// </param>
    /// <param name="gameLens">Whether the source draws the game's depth scale (a level, unturned start eye).</param>
    /// <param name="background">
    ///     The screen background in place of the black clear (the game's own background under its depth scale), or null.
    /// </param>
    /// <param name="lens">
    ///     The scene's game spot (design d20 3.7), set as the document's palette-light lens control so every draw eases the
    ///     game's depth scale away from the spots the game puts the player in; null keeps the authored depth scale.
    /// </param>
    /// <returns>The scene.</returns>
    /// <exception cref="ArgumentNullException">An argument, a part, or its neighbor or grid is null.</exception>
    /// <exception cref="ArgumentException">
    ///     A grid is not its map's size, or a neighbor whose facing edge does not lead back is the map itself
    ///     (<see cref="TravelsWorldIds.OpenMapFrom" />).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Another game, or a part's wall height is not positive and finite.
    /// </exception>
    /// <exception cref="InvalidDataException">No cell of the map is walkable.</exception>
    public static TravelsWorldSceneResult Build(BethesdaGame game, TravelsPlacedMap map, TravelsInteriorGrid grid,
        TravelsDungeonLayout layout, TravelsSceneArt art, IWorldSceneContentProvider content,
        IReadOnlyList<TravelsScenePart> neighbors, bool gameLens = false,
        IScreenBackgroundSource? background = null, TravelsGameSpot? lens = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(neighbors);
        foreach (var part in neighbors)
        {
            ArgumentNullException.ThrowIfNull(part, nameof(neighbors));
        }

        if (grid.Size != map.Size)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Map {map.Id} is {map.Size} x {map.Size} cells; the grid given is {grid.Size} x {grid.Size}."),
                nameof(grid));
        }

        var origin = Origin(map);
        var own = new TravelsGridCollision(grid, origin, art.WallHeight);
        var size = (float)TravelsSceneUnits.CellUnits * grid.Size;
        var openings = TravelsSceneNeighbors.ShownOpenings(neighbors.Select(static shown => shown.Neighbor));
        var key = TravelsWorldIds.Map(map.Id);
        if (!openings.IsNone)
        {
            key = TravelsWorldIds.OpenMap(map.Id, openings);
        }

        var instances = new List<WorldSceneInstance>
        {
            new(TravelsWorldLegend.MapElement(map.Id), key, Matrix4x4.CreateTranslation(origin),
                new Bounds3(Vector3.Zero, new Vector3(size, art.WallHeight, size)))
        };
        var bounds = own.Bounds;
        var walked = new List<TravelsGridCollision> { own };
        foreach (var part in neighbors)
        {
            var neighbor = part.Neighbor;
            ArgumentNullException.ThrowIfNull(part.Grid, nameof(neighbors));
            if (part.Grid.Size != neighbor.Size)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {neighbor.MapId} is {neighbor.Size} x {neighbor.Size} cells; the grid given is " +
                    $"{part.Grid.Size} x {part.Grid.Size}."), nameof(neighbors));
            }

            var at = new Vector3(TravelsSceneUnits.CellUnits * neighbor.OriginX, 0f,
                TravelsSceneUnits.CellUnits * neighbor.OriginY);
            var span = (float)TravelsSceneUnits.CellUnits * neighbor.Size;
            instances.Add(new WorldSceneInstance(TravelsWorldLegend.MapElement(neighbor.MapId),
                neighbor.ModelKey(map.Id), Matrix4x4.CreateTranslation(at),
                new Bounds3(Vector3.Zero, new Vector3(span, part.WallHeight, span))));
            var collision = new TravelsGridCollision(part.Grid, at, part.WallHeight);
            bounds = TravelsJoinedCollision.Union(bounds, collision.Bounds);

            // Design d20 D17: every shown neighbor is walked, the hub's and a one-way neighbor included.
            walked.Add(collision);
        }

        ICameraCollisionProvider walk = own;
        if (walked.Count > 1)
        {
            walk = new TravelsJoinedCollision(walked);
        }

        // A first document with the same frame gives the unit scale the motion options are built at.
        var probe = new WorldSceneDocument(TravelsWorldFrame.Coordinates, TravelsWorldFrame.WorldUp,
            TravelsSceneUnits.Units, bounds);
        var start = Start(game, map, layout, own);
        var pose = TravelsSceneCamera.StartPose(origin, start, art, gameLens);
        var document = new WorldSceneDocument(TravelsWorldFrame.Coordinates, TravelsWorldFrame.WorldUp,
            TravelsSceneUnits.Units, bounds)
        {
            Instances = instances,
            StartPose = pose,
            Collision = walk,
            Content = content,
            MotionOptions = TravelsWalkMotion.Options(probe, art.EyeHeight),
            VerticalFieldOfViewRadians = TravelsSceneCamera.VerticalFieldOfViewRadians,
            PreferredAspectRatio = TravelsSceneCamera.PreferredAspectRatio,
            ScreenBackground = background ?? FrameClear,
            PaletteLightLens = lens
        };
        return new TravelsWorldSceneResult(document, map.Id, grid.Size, art, start)
        {
            Neighbors = neighbors.Select(static shown => shown.Neighbor).ToArray(),
            GameLens = gameLens
        };
    }

    /// <summary>The start cell and facing of a map (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="map">The placed map.</param>
    /// <param name="layout">The placed layout.</param>
    /// <param name="collision">The map's collision, which says where the game lets the player stand.</param>
    /// <returns>The start.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="InvalidDataException">No cell of the map is walkable.</exception>
    public static TravelsSceneStart Start(BethesdaGame game, TravelsPlacedMap map, TravelsDungeonLayout layout,
        TravelsGridCollision collision)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(collision);
        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.");
        }

        if (map.IsHub)
        {
            var hub = HubStart(game);
            if (collision.IsGameStandable(hub.X, hub.Y))
            {
                return hub;
            }
        }
        else
        {
            foreach (var kind in DoorwayOrder)
            {
                if (DoorwayStart(map, layout, collision, kind) is { } doorway)
                {
                    return doorway;
                }
            }
        }

        return NearestToCenter(map, collision);
    }

    /// <summary>The world position of a map's north-west floor corner: (144 OriginX, 0, 144 OriginY).</summary>
    /// <param name="map">The placed map.</param>
    /// <returns>The position.</returns>
    public static Vector3 Origin(TravelsPlacedMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new Vector3(TravelsSceneUnits.CellUnits * map.OriginX, 0f, TravelsSceneUnits.CellUnits * map.OriginY);
    }

    /// <summary>The world direction of a facing: 1 north (-Z), 2 east (+X), 3 south (+Z), 4 west (-X).</summary>
    /// <param name="facing">The game's facing, 1 to 4.</param>
    /// <returns>The unit direction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static Vector3 Forward(int facing)
    {
        return facing switch
        {
            North => -Vector3.UnitZ,
            East => Vector3.UnitX,
            South => Vector3.UnitZ,
            West => -Vector3.UnitX,
            _ => throw FacingOutOfRange(facing)
        };
    }

    /// <summary>The compass name of a facing.</summary>
    /// <param name="facing">The game's facing, 1 to 4.</param>
    /// <returns><c>north</c>, <c>east</c>, <c>south</c> or <c>west</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static string FacingName(int facing)
    {
        return facing switch
        {
            North => "north",
            East => "east",
            South => "south",
            West => "west",
            _ => throw FacingOutOfRange(facing)
        };
    }

    /// <summary>The hub's new-game cell of a game (S4 1.6 and 2.6, the placement with argument false).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The start.</returns>
    private static TravelsSceneStart HubStart(BethesdaGame game)
    {
        if (game == BethesdaGame.Dawnstar)
        {
            return new TravelsSceneStart(9, 9, North, DawnstarHubRule);
        }

        return new TravelsSceneStart(9, 10, North, StormholdHubRule);
    }

    /// <summary>
    ///     A dungeon's doorway cell on its edge, facing inward, or null when it has none or the cell is not walkable.
    /// </summary>
    /// <param name="map">The placed map.</param>
    /// <param name="layout">The placed layout.</param>
    /// <param name="collision">The map's collision.</param>
    /// <param name="kind">The return or the onward doorway.</param>
    /// <returns>The start, or null.</returns>
    private static TravelsSceneStart? DoorwayStart(TravelsPlacedMap map, TravelsDungeonLayout layout,
        TravelsGridCollision collision, TravelsDoorwayKind kind)
    {
        var doorway = layout.Doorways.FirstOrDefault(candidate => candidate.MapId == map.Id && candidate.Kind == kind);
        if (doorway is null)
        {
            return null;
        }

        // S2 4.2: a passage leaves its edge at the middle cell; S5 2.1: a step across the edge keeps the facing.
        var middle = map.Size / 2;
        var (x, y, facing) = doorway.Edge switch
        {
            TravelsEdge.North => (middle, 0, South),
            TravelsEdge.East => (map.Size - 1, middle, West),
            TravelsEdge.South => (middle, map.Size - 1, North),
            TravelsEdge.West => (0, middle, East),
            _ => throw new ArgumentOutOfRangeException(nameof(layout), doorway.Edge, "A doorway's edge is 1 to 4.")
        };
        if (!collision.IsGameStandable(x, y))
        {
            return null;
        }

        var edge = TravelsDungeonLayout.Name(doorway.Edge);
        var name = FacingName(facing);
        if (kind == TravelsDoorwayKind.Return)
        {
            return new TravelsSceneStart(x, y, facing, string.Create(CultureInfo.InvariantCulture,
                $"the return doorway's cell on the {edge} edge, facing {name}: where the game's step across that " +
                $"edge puts a player arriving from the hub's side"));
        }

        return new TravelsSceneStart(x, y, facing, string.Create(CultureInfo.InvariantCulture,
            $"the onward doorway's cell on the {edge} edge, facing {name}: where the game's step across that edge " +
            $"puts a player arriving from beyond"));
    }

    /// <summary>
    ///     The walkable cell with the smallest squared distance to the center cell ((size - 1) / 2 both ways), scanned y
    ///     outer and x inner and replaced only on a strictly smaller distance, facing north.
    /// </summary>
    /// <param name="map">The placed map.</param>
    /// <param name="collision">The map's collision.</param>
    /// <returns>The start.</returns>
    /// <exception cref="InvalidDataException">No cell is walkable.</exception>
    private static TravelsSceneStart NearestToCenter(TravelsPlacedMap map, TravelsGridCollision collision)
    {
        var center = (map.Size - 1) / 2;
        var best = -1;
        var bestX = 0;
        var bestY = 0;
        for (var y = 0; y < map.Size; y++)
        {
            for (var x = 0; x < map.Size; x++)
            {
                if (!collision.IsGameStandable(x, y))
                {
                    continue;
                }

                var distance = (x - center) * (x - center) + (y - center) * (y - center);
                if (best < 0 || distance < best)
                {
                    best = distance;
                    bestX = x;
                    bestY = y;
                }
            }
        }

        if (best < 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Map {map.Id} has no cell to stand in: every cell is rock or a person's."));
        }

        return new TravelsSceneStart(bestX, bestY, North, FallbackRule);
    }

    /// <summary>The refusal of a facing outside 1 to 4.</summary>
    /// <param name="facing">The facing.</param>
    /// <returns>The exception.</returns>
    private static ArgumentOutOfRangeException FacingOutOfRange(int facing)
    {
        return new ArgumentOutOfRangeException(nameof(facing), facing,
            "A facing is 1 to 4 (north, east, south, west).");
    }
}
