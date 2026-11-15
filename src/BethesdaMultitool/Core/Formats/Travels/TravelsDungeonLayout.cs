using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>
///     A side of a Stormhold or Dawnstar map, numbered as the engine numbers its door codes (<c>geomin.dat</c> columns
///     4 and 5) and as its compass letters them.
/// </summary>
internal enum TravelsEdge
{
    /// <summary>The y &lt; 0 side: code 1, the compass letter N.</summary>
    North = 1,

    /// <summary>The x &gt;= width side: code 2, the compass letter E.</summary>
    East = 2,

    /// <summary>The y &gt;= height side: code 3, the compass letter S.</summary>
    South = 3,

    /// <summary>The x &lt; 0 side: code 4, the compass letter W.</summary>
    West = 4
}

/// <summary>What opens a doorway in a map's edge.</summary>
internal enum TravelsDoorwayKind
{
    /// <summary>A dungeon's exit code (<c>geomin.dat</c> column 4): the doorway onward, away from the hub.</summary>
    Onward,

    /// <summary>A dungeon's return code (column 5): the doorway back toward the hub.</summary>
    Return,

    /// <summary>
    ///     One of the hub's four openings: the hub is open across its middle row and column to every edge.
    /// </summary>
    HubOpening
}

/// <summary>How a link between two maps is crossed.</summary>
internal enum TravelsLinkKind
{
    /// <summary>
    ///     Both maps open a doorway on the shared edge, at its midpoint: a passage from one map into the other.
    /// </summary>
    Passage,

    /// <summary>Only one of the two maps opens a doorway on the shared edge.</summary>
    OneSided,

    /// <summary>Neither map opens a doorway on the shared edge.</summary>
    NoDoorway
}

/// <summary>
///     A rectangle of cells in one map's own cell grid (x east, y south, from the map's north-west corner).
/// </summary>
/// <param name="X">The west column.</param>
/// <param name="Y">The north row.</param>
/// <param name="Width">The columns it spans.</param>
/// <param name="Height">The rows it spans.</param>
internal readonly record struct TravelsCellRectangle(int X, int Y, int Width, int Height);

/// <summary>One map of the layout and the slot the engine's edge rule puts it in.</summary>
/// <param name="Row">The map's <c>geomin.dat</c> row.</param>
/// <param name="SlotX">The slot column, east positive, the hub's slot 0.</param>
/// <param name="SlotY">The slot row, south positive, the hub's slot 0.</param>
internal sealed record TravelsPlacedMap(TravelsDungeonLink Row, int SlotX, int SlotY)
{
    /// <summary>The 1-based map id.</summary>
    public int Id => Row.Id;

    /// <summary>Whether this is the hub (map 1: Stormhold's camp, Dawnstar's town).</summary>
    public bool IsHub => Row.Id == TravelsDungeonLayout.HubId;

    /// <summary>The map's width and height in cells: 19 for the hub, 35 for a dungeon.</summary>
    public int Size => IsHub ? TravelsDungeonLayout.HubSize : TravelsDungeonLayout.DungeonSize;

    /// <summary>The layout column of the map's north-west cell: its slot's, the hub moved 8 cells in.</summary>
    public int OriginX => SlotX * TravelsDungeonLayout.SlotSize + (IsHub ? TravelsDungeonLayout.HubInset : 0);

    /// <summary>The layout row of the map's north-west cell.</summary>
    public int OriginY => SlotY * TravelsDungeonLayout.SlotSize + (IsHub ? TravelsDungeonLayout.HubInset : 0);
}

/// <summary>One doorway: where a map's edge opens, and the passage the engine carves behind it.</summary>
/// <param name="MapId">The map whose edge it opens.</param>
/// <param name="Kind">What opens it.</param>
/// <param name="Edge">The edge.</param>
/// <param name="Code">
///     The <c>geomin.dat</c> code that opens it (1 to 4), or 0 for a hub opening, which no code opens.
/// </param>
/// <param name="NeighborId">
///     The map beyond the edge (the row's link for that edge), or null when the row names none.
/// </param>
/// <param name="Passage">The cells the passage covers, in the map's own cells.</param>
internal sealed record TravelsDoorway(
    int MapId,
    TravelsDoorwayKind Kind,
    TravelsEdge Edge,
    int Code,
    int? NeighborId,
    TravelsCellRectangle Passage);

/// <summary>One link of the graph: leaving one map past an edge enters another.</summary>
/// <param name="FromId">The map left; for a reciprocal pair, the lower id.</param>
/// <param name="Edge">The edge of <paramref name="FromId" /> the link leaves through.</param>
/// <param name="ToId">The map entered.</param>
/// <param name="Reciprocal">Whether the entered map's opposite edge names the map left (a two-way link).</param>
/// <param name="Kind">How the shared edge is crossed.</param>
internal sealed record TravelsMapLink(int FromId, TravelsEdge Edge, int ToId, bool Reciprocal, TravelsLinkKind Kind);

/// <summary>
///     The plane Stormhold's and Dawnstar's 37 maps lie on: <c>geomin.dat</c>'s links
///     (<see cref="TravelsGeometryTable" />) placed by the engine's own edge rule, with the doorways each map's codes
///     open and how each link is crossed.
/// </summary>
/// <remarks>
///     <para>
///         <b>Engine rules</b>, read from the MIDlet's classes with <c>javap</c> as a behavior oracle (clean room:
///         nothing is transliterated; each rule is a fact stated here and checked against the data). Stormhold
///         <c>i.class</c> and Dawnstar <c>i.class</c> and <c>c.class</c> agree on every one. (1) Map 1 is the hub, 19 x
///         19 cells, built by code compiled into the MIDlet; maps 2 to 37 are dungeons of 35 x 35 cells. (2) Leaving a
///         map past an edge enters the map its row names for that edge (column N for y &lt; 0, E for x &gt;= width, S
///         for y &gt;= height, W for x &lt; 0) at the cell across the edge; a link value of 0 or less is none, as the
///         engine tests for a value above 0 and otherwise treats the edge as wall. (3) Crossing between the hub and a
///         dungeon moves the cell along the edge by (35 - 19) / 2 = 8, so the hub sits centered against its neighbor's
///         edge. (4) A dungeon's exit and return codes 1 to 4 (N, E, S, W) each carve a straight passage 5 cells deep
///         from the middle cell of that edge (cell 17); any other code carves nothing. (5) The hub is open across its
///         middle row and column (cell 9) to all four edges.
///     </para>
///     <para>
///         <b>The plane.</b> Rules 2 and 3 make the maps tile edge to edge: placing the hub's slot at (0, 0) and
///         stepping one slot per link (north is slot row - 1, as the game's compass letters the y &lt; 0 facing N) puts
///         each map in a 35-cell slot, the hub 8 cells in from its slot's corner. A layout that cannot be placed (a
///         link that reaches a placed map from the wrong side, two maps in one slot, a map no chain of links reaches
///         from the hub, or a link past map 37) lists its <see cref="Problems" /> and places nothing it cannot. Retail
///         (both games ship the same 222 bytes): 37 of 37 placed on an 11 x 11 slot grid, 0 problems, 80 directed links
///         all reciprocal (40 pairs), and no two slot neighbors left unlinked; 36 pairs are passages, and 4 (maps 2 and
///         30, 3 and 11, 12 and 20, 21 and 29) open no doorway on either side.
///     </para>
///     <para>
///         <b>Not here</b>: everything inside a map. The hub's layout is code; every dungeon's rooms and corridors
///         are generated at run time (java.util.Random seeded from the map id), as are its monsters and items, so no
///         data file holds them. The layout gives where each map lies and its doorways;
///         <see cref="Generation.TravelsWallGenerator" /> and <see cref="Generation.TravelsHubPattern" /> rebuild the
///         cells, and nothing rebuilds the monsters and items.
///     </para>
/// </remarks>
internal sealed class TravelsDungeonLayout
{
    /// <summary>The hub's map id: <c>geomin.dat</c> row 0.</summary>
    public const int HubId = 1;

    /// <summary>The cells across a dungeon (maps 2 to 37).</summary>
    public const int DungeonSize = 35;

    /// <summary>The cells across the hub.</summary>
    public const int HubSize = 19;

    /// <summary>The cells across one slot of the layout: a dungeon's size.</summary>
    public const int SlotSize = DungeonSize;

    /// <summary>The cells between the hub and its slot's edges: (35 - 19) / 2 = 8 (rule 3).</summary>
    public const int HubInset = (DungeonSize - HubSize) / 2;

    /// <summary>The depth in cells of a dungeon's doorway passage (rule 4).</summary>
    public const int DoorwayDepth = 5;

    /// <summary>The edges in the engine's code order.</summary>
    private static readonly TravelsEdge[] Edges =
        [TravelsEdge.North, TravelsEdge.East, TravelsEdge.South, TravelsEdge.West];

    private readonly Dictionary<int, TravelsPlacedMap> _byId;
    private readonly Dictionary<int, int> _steps;

    private TravelsDungeonLayout(TravelsGeometryTable graph, List<TravelsPlacedMap> maps, List<TravelsDoorway> doorways,
        List<TravelsMapLink> links, List<string> problems, Dictionary<int, int> steps)
    {
        Graph = graph;
        Maps = maps.AsReadOnly();
        Doorways = doorways.AsReadOnly();
        Links = links.AsReadOnly();
        Problems = problems.AsReadOnly();
        _byId = maps.ToDictionary(static map => map.Id);
        _steps = steps;
    }

    /// <summary>The graph the layout places.</summary>
    public TravelsGeometryTable Graph { get; }

    /// <summary>The placed maps in id order: all 37 when <see cref="IsPlaced" />.</summary>
    public IReadOnlyList<TravelsPlacedMap> Maps { get; }

    /// <summary>
    ///     Every map's doorways in map id order: the hub's four openings (north, east, south, west), then each
    ///     dungeon's onward doorway and its return doorway when its codes open them.
    /// </summary>
    public IReadOnlyList<TravelsDoorway> Doorways { get; }

    /// <summary>
    ///     Every link once, in map id then edge order: a reciprocal pair from its lower id, a one-way link from the map
    ///     it leaves.
    /// </summary>
    public IReadOnlyList<TravelsMapLink> Links { get; }

    /// <summary>Why the layout does not place on one plane, in the order found; empty when it does.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Whether every map is placed and nothing contradicts the plane.</summary>
    public bool IsPlaced => Problems.Count == 0;

    /// <summary>Places a graph by the engine's edge rule (see the type remarks).</summary>
    /// <param name="graph">The parsed <c>geomin.dat</c>.</param>
    /// <returns>The layout.</returns>
    public static TravelsDungeonLayout Build(TravelsGeometryTable graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var rows = graph.Dungeons;
        var problems = new List<string>();
        foreach (var row in rows)
        {
            foreach (var edge in Edges)
            {
                if (LinkValue(row, edge) > TravelsGeometryTable.RowCount)
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture,
                        $"map {row.Id} names map {LinkValue(row, edge)} beyond its {Name(edge)} edge, past the " +
                        $"{TravelsGeometryTable.RowCount} maps the engine allocates"));
                }
            }
        }

        var slots = Place(rows, problems);
        var maps = new List<TravelsPlacedMap>(slots.Count);
        foreach (var row in rows)
        {
            if (slots.TryGetValue(row.Id, out var slot))
            {
                maps.Add(new TravelsPlacedMap(row, slot.X, slot.Y));
            }
            else
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture,
                    $"no chain of links reaches map {row.Id} from the hub (map {HubId}), so the edge rule cannot " +
                    $"place it"));
            }
        }

        var doorways = rows.SelectMany(DoorwaysOf).ToList();
        var links = LinksOf(rows, doorways);
        return new TravelsDungeonLayout(graph, maps, doorways, links, problems, StepsFromHub(links));
    }

    /// <summary>
    ///     The map a row links to beyond an edge, or null when it names none (a value of 0 or less) or a value past 37.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="edge">The edge.</param>
    /// <returns>The map id, or null.</returns>
    public static int? Neighbor(TravelsDungeonLink row, TravelsEdge edge)
    {
        ArgumentNullException.ThrowIfNull(row);
        var value = LinkValue(row, edge);
        return value is > 0 and <= TravelsGeometryTable.RowCount ? value : null;
    }

    /// <summary>The edge across from another: north and south, east and west.</summary>
    /// <param name="edge">The edge.</param>
    /// <returns>The opposite edge.</returns>
    public static TravelsEdge Opposite(TravelsEdge edge)
    {
        return edge switch
        {
            TravelsEdge.North => TravelsEdge.South,
            TravelsEdge.South => TravelsEdge.North,
            TravelsEdge.East => TravelsEdge.West,
            TravelsEdge.West => TravelsEdge.East,
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };
    }

    /// <summary>The lower-case compass name of an edge.</summary>
    /// <param name="edge">The edge.</param>
    /// <returns><c>north</c>, <c>east</c>, <c>south</c> or <c>west</c>.</returns>
    public static string Name(TravelsEdge edge)
    {
        return edge switch
        {
            TravelsEdge.North => "north",
            TravelsEdge.East => "east",
            TravelsEdge.South => "south",
            TravelsEdge.West => "west",
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };
    }

    /// <summary>
    ///     The cells a doorway's passage covers in a map of the given size: one cell wide at the edge's middle cell
    ///     (<c>size / 2</c>), reaching <paramref name="depth" /> cells in from the edge.
    /// </summary>
    /// <param name="size">The map's size in cells.</param>
    /// <param name="edge">The edge.</param>
    /// <param name="depth">The passage depth in cells.</param>
    /// <returns>The rectangle.</returns>
    public static TravelsCellRectangle PassageCells(int size, TravelsEdge edge, int depth)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(depth);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(depth, size);
        var middle = size / 2;
        return edge switch
        {
            TravelsEdge.North => new TravelsCellRectangle(middle, 0, 1, depth),
            TravelsEdge.South => new TravelsCellRectangle(middle, size - depth, 1, depth),
            TravelsEdge.West => new TravelsCellRectangle(0, middle, depth, 1),
            TravelsEdge.East => new TravelsCellRectangle(size - depth, middle, depth, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };
    }

    /// <summary>The placed map with an id, or null.</summary>
    /// <param name="id">The map id.</param>
    /// <returns>The map, or null when it is not placed.</returns>
    public TravelsPlacedMap? Map(int id)
    {
        return _byId.GetValueOrDefault(id);
    }

    /// <summary>
    ///     The passages a walker crosses from the hub to a map, through passage links only; null when no chain of
    ///     passages reaches it.
    /// </summary>
    /// <param name="id">The map id.</param>
    /// <returns>The count, 0 for the hub.</returns>
    public int? StepsFromHub(int id)
    {
        return _steps.TryGetValue(id, out var steps) ? steps : null;
    }

    /// <summary>The slots of every map a chain of links reaches from the hub, recording each contradiction.</summary>
    private static Dictionary<int, (int X, int Y)> Place(IReadOnlyList<TravelsDungeonLink> rows, List<string> problems)
    {
        var slots = new Dictionary<int, (int X, int Y)> { [HubId] = (0, 0) };
        var occupants = new Dictionary<(int X, int Y), int> { [(0, 0)] = HubId };
        var queue = new Queue<int>();
        queue.Enqueue(HubId);
        while (queue.TryDequeue(out var id))
        {
            var row = rows[id - 1];
            var (x, y) = slots[id];
            foreach (var edge in Edges)
            {
                if (Neighbor(row, edge) is not { } next)
                {
                    continue;
                }

                var (dx, dy) = Step(edge);
                var wanted = (X: x + dx, Y: y + dy);
                if (slots.TryGetValue(next, out var placed))
                {
                    if (placed != wanted)
                    {
                        problems.Add(string.Create(CultureInfo.InvariantCulture,
                            $"map {next}, beyond map {id}'s {Name(edge)} edge, would lie in slot ({wanted.X}, " +
                            $"{wanted.Y}) but another link already put it in ({placed.X}, {placed.Y})"));
                    }

                    continue;
                }

                if (occupants.TryGetValue(wanted, out var occupant))
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture,
                        $"map {next}, beyond map {id}'s {Name(edge)} edge, would share slot ({wanted.X}, " +
                        $"{wanted.Y}) with map {occupant}"));
                    continue;
                }

                slots[next] = wanted;
                occupants[wanted] = next;
                queue.Enqueue(next);
            }
        }

        return slots;
    }

    /// <summary>A map's doorways (see <see cref="Doorways" />).</summary>
    private static IEnumerable<TravelsDoorway> DoorwaysOf(TravelsDungeonLink row)
    {
        if (row.Id == HubId)
        {
            // Rule 5: the hub's middle row and column run from edge to edge; its passage is counted to its center.
            foreach (var edge in Edges)
            {
                yield return new TravelsDoorway(row.Id, TravelsDoorwayKind.HubOpening, edge, 0, Neighbor(row, edge),
                    PassageCells(HubSize, edge, HubSize / 2));
            }

            yield break;
        }

        if (Opened(row, TravelsDoorwayKind.Onward, row.ExitDirection) is { } onward)
        {
            yield return onward;
        }

        if (Opened(row, TravelsDoorwayKind.Return, row.ReturnDirection) is { } back)
        {
            yield return back;
        }
    }

    /// <summary>
    ///     The doorway a dungeon's code opens (rule 4), or null for a code outside 1 to 4, which carves nothing.
    /// </summary>
    private static TravelsDoorway? Opened(TravelsDungeonLink row, TravelsDoorwayKind kind, sbyte code)
    {
        if (code is < (sbyte)TravelsEdge.North or > (sbyte)TravelsEdge.West)
        {
            return null;
        }

        var edge = (TravelsEdge)code;
        return new TravelsDoorway(row.Id, kind, edge, code, Neighbor(row, edge),
            PassageCells(DungeonSize, edge, DoorwayDepth));
    }

    /// <summary>Every link once (see <see cref="Links" />), with how its shared edge is crossed.</summary>
    private static List<TravelsMapLink> LinksOf(IReadOnlyList<TravelsDungeonLink> rows, List<TravelsDoorway> doorways)
    {
        var opened = doorways.Select(static doorway => (doorway.MapId, doorway.Edge)).ToHashSet();
        var links = new List<TravelsMapLink>();
        foreach (var row in rows)
        {
            foreach (var edge in Edges)
            {
                if (Neighbor(row, edge) is not { } next)
                {
                    continue;
                }

                var reciprocal = Neighbor(rows[next - 1], Opposite(edge)) == row.Id;
                if (reciprocal && next < row.Id)
                {
                    // Listed once, from the lower id.
                    continue;
                }

                var kind = Crossing(opened.Contains((row.Id, edge)), opened.Contains((next, Opposite(edge))));
                links.Add(new TravelsMapLink(row.Id, edge, next, reciprocal, kind));
            }
        }

        return links;
    }

    /// <summary>How a shared edge is crossed, from whether each side opens a doorway on it.</summary>
    private static TravelsLinkKind Crossing(bool here, bool there)
    {
        if (here && there)
        {
            return TravelsLinkKind.Passage;
        }

        return here || there ? TravelsLinkKind.OneSided : TravelsLinkKind.NoDoorway;
    }

    /// <summary>Breadth-first passage counts from the hub over passage links.</summary>
    private static Dictionary<int, int> StepsFromHub(List<TravelsMapLink> links)
    {
        var adjacent = new Dictionary<int, List<int>>();
        foreach (var link in links.Where(static link => link.Kind == TravelsLinkKind.Passage))
        {
            Add(adjacent, link.FromId, link.ToId);
            Add(adjacent, link.ToId, link.FromId);
        }

        var steps = new Dictionary<int, int> { [HubId] = 0 };
        var queue = new Queue<int>();
        queue.Enqueue(HubId);
        while (queue.TryDequeue(out var id))
        {
            foreach (var next in adjacent.GetValueOrDefault(id) ?? [])
            {
                if (steps.TryAdd(next, steps[id] + 1))
                {
                    queue.Enqueue(next);
                }
            }
        }

        return steps;

        static void Add(Dictionary<int, List<int>> into, int from, int to)
        {
            if (!into.TryGetValue(from, out var list))
            {
                list = [];
                into[from] = list;
            }

            list.Add(to);
        }
    }

    /// <summary>The raw link value a row stores for an edge.</summary>
    private static int LinkValue(TravelsDungeonLink row, TravelsEdge edge)
    {
        return edge switch
        {
            TravelsEdge.North => row.North,
            TravelsEdge.East => row.East,
            TravelsEdge.South => row.South,
            TravelsEdge.West => row.West,
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };
    }

    /// <summary>The slot step across an edge: north is row - 1, east column + 1.</summary>
    private static (int Dx, int Dy) Step(TravelsEdge edge)
    {
        return edge switch
        {
            TravelsEdge.North => (0, -1),
            TravelsEdge.East => (1, 0),
            TravelsEdge.South => (0, 1),
            TravelsEdge.West => (-1, 0),
            _ => throw new ArgumentOutOfRangeException(nameof(edge))
        };
    }
}
