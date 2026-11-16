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
    TravelsSceneStart Start);

/// <summary>
///     Builds the scene document of one Stormhold or Dawnstar map: the layout's frame, one instance of the map's model
///     at its layout offset, the start pose and the walk collision over its cells. The model itself
///     (<see cref="TravelsSceneDocuments" />) is loaded by the instance's model key, the map entry's identity, when a
///     view first needs it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="TravelsWorldFrame.Coordinates" />: map point (u, v) in layout cells is world point
///         (144 u, 0, 144 v), +X east, +Y up, +Z south, so the layout map and every scene share one frame. The model is
///         local (its cell (0, 0) at the model origin); the instance is translated to the map's layout cell
///         (<see cref="Origin" />), its bounds the model's own, the document's bounds the world bounds of the map. The
///         instance's identity is the map's 2D marker's (<see cref="TravelsWorldLegend.MapElement" />), so a selection
///         follows a switch between the views.
///     </para>
///     <para>
///         <b>Start.</b> The first that applies, each only when its cell is walkable: the hub's new-game cell (Dawnstar
///         (9, 9) facing north, Stormhold (9, 10) facing north: the placement the game takes when a new game starts, S4
///         1.6 and 2.6, seen in both running games on 2026-11-15); a dungeon's return doorway cell on its edge, facing
///         inward, where the game's step across that edge puts a player coming from the hub's side (S5 2.1: the crossed
///         coordinate becomes 0 or the last, the other is kept, the facing is kept; S2 4.2: the passage at the edge's
///         middle cell); else its onward doorway cell the same way; else the walkable cell nearest the map's center,
///         facing north (a presentation default). The eye stands at the art's derived eye height above the floor, in
///         the middle of the cell.
///     </para>
///     <para>
///         <b>No background.</b> The game's background picture holds a horizon drawn for its own fixed view, which a free
///         camera cannot match, so the scene declares none and the viewer's clear color shows. Written from the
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

    // The doorway kinds in the order the start tries them.
    private static readonly TravelsDoorwayKind[] DoorwayOrder = [TravelsDoorwayKind.Return, TravelsDoorwayKind.Onward];

    /// <summary>Builds the scene of a map (see the type remarks).</summary>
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
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(content);
        if (grid.Size != map.Size)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Map {map.Id} is {map.Size} x {map.Size} cells; the grid given is {grid.Size} x {grid.Size}."),
                nameof(grid));
        }

        var origin = Origin(map);
        var collision = new TravelsGridCollision(grid, origin, art.WallHeight);
        var size = (float)TravelsSceneUnits.CellUnits * grid.Size;
        var instance = new WorldSceneInstance(TravelsWorldLegend.MapElement(map.Id), TravelsWorldIds.Map(map.Id),
            Matrix4x4.CreateTranslation(origin), new Bounds3(Vector3.Zero, new Vector3(size, art.WallHeight, size)));

        // A first document with the same frame gives the unit scale the motion options are built at.
        var probe = new WorldSceneDocument(TravelsWorldFrame.Coordinates, TravelsWorldFrame.WorldUp,
            TravelsSceneUnits.Units, collision.Bounds);
        var start = Start(game, map, layout, collision);
        var eye = new Vector3(origin.X + TravelsSceneUnits.CellUnits * start.X + TravelsSceneUnits.HalfCell,
            art.EyeHeight, origin.Z + TravelsSceneUnits.CellUnits * start.Y + TravelsSceneUnits.HalfCell);
        var pose = new CameraPose(eye, Forward(start.Facing), TravelsWorldFrame.WorldUp);
        var document = new WorldSceneDocument(TravelsWorldFrame.Coordinates, TravelsWorldFrame.WorldUp,
            TravelsSceneUnits.Units, collision.Bounds)
        {
            Instances = [instance],
            StartPose = pose,
            Collision = collision,
            Content = content,
            MotionOptions = TravelsWalkMotion.Options(probe, art.EyeHeight)
        };
        return new TravelsWorldSceneResult(document, map.Id, grid.Size, art, start);
    }

    /// <summary>The start cell and facing of a map (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="map">The placed map.</param>
    /// <param name="layout">The placed layout.</param>
    /// <param name="collision">The map's collision, which says which cells are walkable.</param>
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
            if (collision.IsWalkable(hub.X, hub.Y))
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
        if (!collision.IsWalkable(x, y))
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
                if (!collision.IsWalkable(x, y))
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
