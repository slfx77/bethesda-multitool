using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     A map shown beyond a passage of the map a scene shows, where the game's step across that edge enters it.
/// </summary>
/// <param name="Edge">The shown map's edge it lies beyond.</param>
/// <param name="MapId">Its 1-based id.</param>
/// <param name="Size">Its cells along each side: 19 for the hub, 35 for a dungeon.</param>
/// <param name="OriginX">The layout column of its cell (0, 0), by the step rule.</param>
/// <param name="OriginY">The layout row of its cell (0, 0), by the step rule.</param>
/// <param name="LayoutOriginX">
///     The layout column the layout map gives it (<see cref="TravelsPlacedMap.OriginX" />).
/// </param>
/// <param name="LayoutOriginY">
///     The layout row the layout map gives it (<see cref="TravelsPlacedMap.OriginY" />).
/// </param>
/// <param name="Shift">The step's shift of the cross coordinate: +8 into a dungeon, -8 into the hub, else 0.</param>
/// <param name="Reciprocal">Whether its edge facing the shown map names the shown map.</param>
internal sealed record TravelsSceneNeighbor(
    TravelsEdge Edge,
    int MapId,
    int Size,
    int OriginX,
    int OriginY,
    int LayoutOriginX,
    int LayoutOriginY,
    int Shift,
    bool Reciprocal)
{
    /// <summary>
    ///     Its model's openings: its facing edge's closing faces and gates, for every neighbor (design d20 D17: one
    ///     whose facing edge does not lead back is drawn open there too, and reads the shown map's cells past it).
    /// </summary>
    public TravelsSceneOpenings Openings
    {
        get
        {
            var facing = TravelsSceneOpenings.Of(TravelsDungeonLayout.Opposite(Edge));
            return new TravelsSceneOpenings(facing, facing);
        }
    }

    /// <summary>
    ///     The model key its instance loads in a shown map's scene: the key with its openings
    ///     (<see cref="TravelsWorldIds.OpenMap" />) when its facing edge leads back, else that key with the shown map's
    ///     id (<see cref="TravelsWorldIds.OpenMapFrom" />), whose model reads the shown map's cells past its facing edge
    ///     (design d20 D17). A method, not a property: the record does not hold the shown map, and every member it holds
    ///     takes part in its equality.
    /// </summary>
    /// <param name="shownMapId">The 1-based id of the map whose scene shows it.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The shown map's id is below 1.</exception>
    /// <exception cref="ArgumentException">
    ///     The facing edge does not lead back and the shown map is this map itself (a map is never its own neighbor).
    /// </exception>
    public string ModelKey(int shownMapId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(shownMapId, 1);
        return Reciprocal
            ? TravelsWorldIds.OpenMap(MapId, Openings)
            : TravelsWorldIds.OpenMapFrom(MapId, Openings, shownMapId);
    }
}

/// <summary>A shown neighbor with what the scene needs to place and walk it.</summary>
/// <param name="Neighbor">Where it stands.</param>
/// <param name="Grid">Its cells (the walls' grid).</param>
/// <param name="WallHeight">Its own art's wall height in units.</param>
/// <param name="EyeHeight">Its own art's eye height in units.</param>
/// <param name="FloorPicture">Its own art's background picture (the art's floor picture).</param>
internal sealed record TravelsScenePart(
    TravelsSceneNeighbor Neighbor,
    TravelsInteriorGrid Grid,
    float WallHeight,
    float EyeHeight,
    string FloorPicture);

/// <summary>
///     The maps a Stormhold or Dawnstar map's 3D scene shows beyond its passages, each where the game's step across
///     that edge enters it, and the words the Inspection panel says of them.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which.</b> For each edge in the engine's order (north, east, south, west) the map beyond is
///         shown when the map's row names one (1 to 37, not itself, placed in the layout) and the edge holds a
///         passage: an open border cell whose cell one past the edge, read through the engine's cell sampler, has
///         no rock bit. That is the cell the game's step enters (S5 2.1, 2.2: at distance 1 the step and the
///         sampler read the same cell), and exactly where the model stands a closing face or a gate. Only the
///         first ring: the game's view reads at most 4 cells past an edge and its in-game map 8 (S5 1.2), and the
///         first ring is 19 or 35 cells deep.
///     </para>
///     <para>
///         <b>Where.</b> Flush against the map's edge, as the step crosses: the crossed coordinate becomes 0 or
///         the last, the cross coordinate moves by (size of the map beyond - size of the map) / 2 when the hub is
///         one of the two, +8 into a dungeon and -8 into the hub (S5 1.2, 2.1). The layout map keeps the hub 8
///         cells in from its slot's corner, so a map across a hub edge stands 8 cells nearer than on the layout
///         map (<see cref="Offset" />), and in the hub's own scene two maps beyond neighboring edges cover the
///         same 8 x 8 cells at their corner. The game never draws two maps in one place: this placement is this
///         app's presentation of the step. Written from the clean-room specification of the games' edges and
///         steps (TRAVELS-3D S5), itself read from the games' classes with <c>javap</c> as a behavior oracle;
///         nothing is transliterated.
///     </para>
///     <para>
///         <b>One way.</b> A neighbor is shown whatever its own row names beyond its edge facing the map shown, since
///         the game's step from the map shown enters it there. Where that edge does not lead back, its own read past
///         it gives the map its row names there, or rock: its model would stand walls where the game passes. So such a
///         neighbor is drawn open on that edge too and reads past it the shown map's cells, as the scene shows them
///         (<see cref="OneWayOutside" />), under a key that names the shown map
///         (<see cref="TravelsWorldIds.OpenMapFrom" />, rebuilt by <see cref="OneWay" />; design d20 D17).
///     </para>
/// </remarks>
internal static class TravelsSceneNeighbors
{
    /// <summary>The Inspection text of a map with no map beyond its passages.</summary>
    public const string NoneText = "none: no passage of this map leads into another map";

    // The sentence every scene with a neighbor says of its walk (design d20 D17, D25).
    private const string WalkGoesOn =
        " The walk crosses into each map beyond; near a passage of that map that leads where this view does " +
        "not walk, the viewer opens that map, and the walk goes on.";

    // The hub's shared corners, around their measured phrases (design d20 D17).
    private const string CornersOpening = " Where the game's step puts them, ";

    private const string CornersClosing =
        " (the game's own view from this map reads the east or west map there): the walk does not enter those " +
        "cells; nearing them opens the map walked in.";

    // The edges in the engine's code order.
    private static readonly TravelsEdge[] Edges =
        [TravelsEdge.North, TravelsEdge.East, TravelsEdge.South, TravelsEdge.West];

    // The corners of the hub, each between two neighboring edges, going round from the north.
    private static readonly (TravelsEdge First, TravelsEdge Second, string Name)[] Corners =
    [
        (TravelsEdge.North, TravelsEdge.East, "north-east"),
        (TravelsEdge.East, TravelsEdge.South, "south-east"),
        (TravelsEdge.South, TravelsEdge.West, "south-west"),
        (TravelsEdge.West, TravelsEdge.North, "north-west")
    ];

    /// <summary>The maps beyond a map's passages (see the type remarks), in edge order.</summary>
    /// <param name="map">The placed map shown.</param>
    /// <param name="grid">Its cells.</param>
    /// <param name="layout">The placed layout.</param>
    /// <param name="outside">The engine's cell read past the map's edge, in the map's own coordinates.</param>
    /// <returns>The neighbors, at most four.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The grid is not the map's size.</exception>
    public static IReadOnlyList<TravelsSceneNeighbor> Find(TravelsPlacedMap map, TravelsInteriorGrid grid,
        TravelsDungeonLayout layout, Func<int, int, TravelsCellBits> outside)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(outside);
        if (grid.Size != map.Size)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Map {map.Id} is {map.Size} x {map.Size} cells; the grid given is {grid.Size} x {grid.Size}."),
                nameof(grid));
        }

        var found = new List<TravelsSceneNeighbor>(Edges.Length);
        foreach (var edge in Edges)
        {
            if (TravelsDungeonLayout.Neighbor(map.Row, edge) is not { } id || id == map.Id ||
                layout.Map(id) is not { } beyond || !HasPassage(grid, edge, outside))
            {
                continue;
            }

            var shift = ShiftOf(map, beyond);
            var (x, y) = Place(map, edge, beyond.Size, shift);
            var back = TravelsDungeonLayout.Neighbor(beyond.Row, TravelsDungeonLayout.Opposite(edge));
            found.Add(new TravelsSceneNeighbor(edge, id, beyond.Size, x, y, beyond.OriginX, beyond.OriginY, shift,
                back == map.Id));
        }

        return found.AsReadOnly();
    }

    /// <summary>
    ///     The neighbor a one-way model key names (<see cref="TravelsWorldIds.OpenMapFrom" />): the record
    ///     <see cref="Find" /> gives in the shown map's scene for the map beyond the edge across from the one the
    ///     openings name, rebuilt from the layout alone (Find also asks for a passage; this does not). Null, never a
    ///     throw, for openings that are not one edge's closing faces and gates together, for a map that is the shown
    ///     map, for a map either id does not place, when the shown map's row does not name the map beyond that
    ///     edge, and when the map's facing edge leads back to the shown map (such a neighbor's key is the plain open
    ///     key; a key naming the shown map for it is one the scene never writes, and would build a second model of
    ///     it).
    /// </summary>
    /// <param name="layout">The placed layout.</param>
    /// <param name="mapId">The id of the neighbor the key builds.</param>
    /// <param name="openings">The key's openings.</param>
    /// <param name="shownMapId">The id of the map whose scene shows the neighbor.</param>
    /// <returns>The neighbor, not reciprocal, or null.</returns>
    /// <exception cref="ArgumentNullException">The layout or the openings are null.</exception>
    public static TravelsSceneNeighbor? OneWay(TravelsDungeonLayout layout, int mapId, TravelsSceneOpenings openings,
        int shownMapId)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(openings);
        TravelsEdge? facing = openings.Closings switch
        {
            TravelsSceneEdges.North => TravelsEdge.North,
            TravelsSceneEdges.East => TravelsEdge.East,
            TravelsSceneEdges.South => TravelsEdge.South,
            TravelsSceneEdges.West => TravelsEdge.West,
            _ => null
        };
        if (facing is not { } towardShown || openings.Gates != openings.Closings || shownMapId == mapId ||
            layout.Map(mapId) is not { } beyond || layout.Map(shownMapId) is not { } shown)
        {
            return null;
        }

        // The shown map's edge the neighbor lies beyond is the one across from the neighbor's facing edge.
        var edge = TravelsDungeonLayout.Opposite(towardShown);
        if (TravelsDungeonLayout.Neighbor(shown.Row, edge) != mapId ||
            TravelsDungeonLayout.Neighbor(beyond.Row, towardShown) == shownMapId)
        {
            return null;
        }

        var shift = ShiftOf(shown, beyond);
        var (x, y) = Place(shown, edge, beyond.Size, shift);
        return new TravelsSceneNeighbor(edge, mapId, beyond.Size, x, y, beyond.OriginX, beyond.OriginY, shift, false);
    }

    /// <summary>
    ///     The cell read of a neighbor's model whose facing edge does not lead back (see the type remarks): a point
    ///     past its facing edge (north: y below 0; south: y at its size or more; west: x below 0; east: x at its size or
    ///     more) reads the shown map's stored cell where the scene places that point, (x + the neighbor's origin - the
    ///     shown map's origin) per axis, and rock where the shown map's grid does not reach; every other point reads
    ///     the neighbor's own read. A gate is never stored, so no gate is read from the shown map.
    /// </summary>
    /// <param name="neighbor">The neighbor, as the shown map's scene places it.</param>
    /// <param name="shown">The placed map shown.</param>
    /// <param name="shownGrid">The shown map's cells.</param>
    /// <param name="own">The neighbor's own read past its edges, in its own coordinates.</param>
    /// <returns>The read, in the neighbor's own coordinates.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The shown map's grid is not its size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The neighbor's edge is not one of the four.</exception>
    public static Func<int, int, TravelsCellBits> OneWayOutside(TravelsSceneNeighbor neighbor, TravelsPlacedMap shown,
        TravelsInteriorGrid shownGrid, Func<int, int, TravelsCellBits> own)
    {
        ArgumentNullException.ThrowIfNull(neighbor);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(shownGrid);
        ArgumentNullException.ThrowIfNull(own);
        if (shownGrid.Size != shown.Size)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Map {shown.Id} is {shown.Size} x {shown.Size} cells; the grid given is {shownGrid.Size} x " +
                $"{shownGrid.Size}."), nameof(shownGrid));
        }

        var facing = TravelsDungeonLayout.Opposite(neighbor.Edge);
        var size = neighbor.Size;
        var dx = (long)neighbor.OriginX - shown.OriginX;
        var dy = (long)neighbor.OriginY - shown.OriginY;
        var span = shownGrid.Size;
        return (x, y) =>
        {
            var past = facing switch
            {
                TravelsEdge.North => y < 0,
                TravelsEdge.East => x >= size,
                TravelsEdge.South => y >= size,
                _ => x < 0
            };
            if (!past)
            {
                return own(x, y);
            }

            var shownX = x + dx;
            var shownY = y + dy;
            if (shownX < 0 || shownX >= span || shownY < 0 || shownY >= span)
            {
                return TravelsCellBits.Rock;
            }

            return shownGrid[(int)shownX, (int)shownY];
        };
    }

    /// <summary>
    ///     Whether an edge holds a passage: some border cell without the rock bit whose cell one past the edge has no
    ///     rock bit. The outside is read only for open border cells, in the order of the border (k from 0).
    /// </summary>
    /// <param name="grid">The map's cells.</param>
    /// <param name="edge">The edge.</param>
    /// <param name="outside">The cell read past the edge, in the map's own coordinates.</param>
    /// <returns>True at the first such border cell.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The edge is not one of the four.</exception>
    public static bool HasPassage(TravelsInteriorGrid grid, TravelsEdge edge, Func<int, int, TravelsCellBits> outside)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(outside);
        var size = grid.Size;
        for (var k = 0; k < size; k++)
        {
            var (x, y, beyondX, beyondY) = edge switch
            {
                TravelsEdge.North => (k, 0, k, -1),
                TravelsEdge.East => (size - 1, k, size, k),
                TravelsEdge.South => (k, size - 1, k, size),
                TravelsEdge.West => (0, k, -1, k),
                _ => throw new ArgumentOutOfRangeException(nameof(edge), edge, "A side is North, East, South or West.")
            };
            if (grid.IsRock(x, y))
            {
                continue;
            }

            if ((outside(beyondX, beyondY) & TravelsCellBits.Rock) == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The step's shift of the cross coordinate from a map into its neighbor: (neighbor size - map size) / 2 when
    ///     either is the hub (S5 1.2), else 0.
    /// </summary>
    /// <param name="map">The map shown.</param>
    /// <param name="neighbor">The map beyond.</param>
    /// <returns>+8 into a dungeon from the hub, -8 into the hub, else 0.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static int ShiftOf(TravelsPlacedMap map, TravelsPlacedMap neighbor)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(neighbor);
        if (map.IsHub || neighbor.IsHub)
        {
            return (neighbor.Size - map.Size) / 2;
        }

        return 0;
    }

    /// <summary>
    ///     The layout cell of the neighbor's cell (0, 0) by the step rule: north (OriginX - s, OriginY - size), east
    ///     (OriginX + map size, OriginY - s), south (OriginX - s, OriginY + map size), west (OriginX - size,
    ///     OriginY - s), so the map's cell one past the edge is the neighbor's cell the step enters.
    /// </summary>
    /// <param name="map">The map shown.</param>
    /// <param name="edge">The edge the neighbor lies beyond.</param>
    /// <param name="size">The neighbor's size.</param>
    /// <param name="shift">The step's shift (<see cref="ShiftOf" />).</param>
    /// <returns>The layout column and row.</returns>
    /// <exception cref="ArgumentNullException">The map is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The edge is not one of the four.</exception>
    public static (int X, int Y) Place(TravelsPlacedMap map, TravelsEdge edge, int size, int shift)
    {
        ArgumentNullException.ThrowIfNull(map);
        return edge switch
        {
            TravelsEdge.North => (map.OriginX - shift, map.OriginY - size),
            TravelsEdge.East => (map.OriginX + map.Size, map.OriginY - shift),
            TravelsEdge.South => (map.OriginX - shift, map.OriginY + map.Size),
            TravelsEdge.West => (map.OriginX - size, map.OriginY - shift),
            _ => throw new ArgumentOutOfRangeException(nameof(edge), edge, "A side is North, East, South or West.")
        };
    }

    /// <summary>
    ///     The shown map's openings: the closing faces of every edge with a shown neighbor; its gates stay (a gate
    ///     stands where the game's rule draws one).
    /// </summary>
    /// <param name="neighbors">The shown neighbors.</param>
    /// <returns>The openings, none for no neighbor.</returns>
    /// <exception cref="ArgumentNullException">The list or a neighbor is null.</exception>
    public static TravelsSceneOpenings ShownOpenings(IEnumerable<TravelsSceneNeighbor> neighbors)
    {
        ArgumentNullException.ThrowIfNull(neighbors);
        var closings = TravelsSceneEdges.None;
        foreach (var neighbor in neighbors)
        {
            ArgumentNullException.ThrowIfNull(neighbor);
            closings |= TravelsSceneOpenings.Of(neighbor.Edge);
        }

        return new TravelsSceneOpenings(closings, TravelsSceneEdges.None);
    }

    /// <summary>
    ///     How far the neighbor stands from where the layout map puts it, such as "8 cells north of its place on the
    ///     layout map"; empty when it stands there.
    /// </summary>
    /// <param name="neighbor">The neighbor.</param>
    /// <returns>The text: the row part, then the column part, joined by " and ".</returns>
    /// <exception cref="ArgumentNullException">The neighbor is null.</exception>
    public static string Offset(TravelsSceneNeighbor neighbor)
    {
        ArgumentNullException.ThrowIfNull(neighbor);
        var dx = (long)neighbor.OriginX - neighbor.LayoutOriginX;
        var dy = (long)neighbor.OriginY - neighbor.LayoutOriginY;
        if (dx == 0 && dy == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>(2);
        if (dy != 0)
        {
            parts.Add(Cells(Math.Abs(dy), dy < 0 ? "north" : "south"));
        }

        if (dx != 0)
        {
            parts.Add(Cells(Math.Abs(dx), dx < 0 ? "west" : "east"));
        }

        return string.Join(" and ", parts) + " of its place on the layout map";
    }

    /// <summary>
    ///     The Inspection row "Beyond its passages" of the map shown: each neighbor with its edge and, when it stands
    ///     off its layout place, how far; then that the walk crosses into each of them and that the viewer opens a map
    ///     near its passage the view does not walk (design d20 D17, D25). In the hub's scene, when two neighbors on
    ///     neighboring edges are shown, the text says that they cover the same cells at that corner and that the walk
    ///     does not enter them; then, for each neighbor whose facing edge does not lead back, that the walk enters it
    ///     and its own edge leads where the game's step from it does once the viewer opens it. At most four neighbors,
    ///     four corners and four one-way sentences, so the text is bounded (under 1,750 characters).
    /// </summary>
    /// <param name="neighbors">The shown neighbors, in edge order.</param>
    /// <param name="hub">Whether the map shown is the hub.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException">The list or a neighbor is null.</exception>
    public static string Describe(IReadOnlyList<TravelsSceneNeighbor> neighbors, bool hub)
    {
        ArgumentNullException.ThrowIfNull(neighbors);
        if (neighbors.Count == 0)
        {
            return NoneText;
        }

        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(neighbors.Count);
        foreach (var neighbor in neighbors)
        {
            ArgumentNullException.ThrowIfNull(neighbor);
            var part = string.Create(culture,
                $"map {neighbor.MapId} beyond the {TravelsDungeonLayout.Name(neighbor.Edge)} edge");
            var offset = Offset(neighbor);
            if (offset.Length > 0)
            {
                part += ", " + offset + ", where the game's step enters it";
            }

            parts.Add(part);
        }

        var sentences = new List<string>(neighbors.Count + 3) { string.Join("; ", parts) + ".", WalkGoesOn };
        if (hub)
        {
            var corners = SharedCorners(neighbors);
            if (corners.Count > 0)
            {
                sentences.Add(CornersOpening + TravelsSceneOpenings.JoinWithAnd(corners) + CornersClosing);
            }
        }

        foreach (var neighbor in neighbors)
        {
            if (!neighbor.Reciprocal)
            {
                sentences.Add(string.Create(culture,
                    $" Map {neighbor.MapId} does not lead back here: the walk enters it, and its own edge leads " +
                    $"where the game's step from it does once the viewer opens map {neighbor.MapId}."));
            }
        }

        return string.Concat(sentences);
    }

    /// <summary>
    ///     For each corner of the hub between two shown neighbors, the cells both cover: "maps 2 and 20 cover the
    ///     same 8 x 8 cells at its north-east corner" (the size from the two placements; a pair that covers none is
    ///     left out).
    /// </summary>
    /// <param name="neighbors">The shown neighbors.</param>
    /// <returns>The phrases, corner by corner from the north-east.</returns>
    private static List<string> SharedCorners(IReadOnlyList<TravelsSceneNeighbor> neighbors)
    {
        var phrases = new List<string>(Corners.Length);
        foreach (var (firstEdge, secondEdge, name) in Corners)
        {
            var first = neighbors.FirstOrDefault(candidate => candidate.Edge == firstEdge);
            var second = neighbors.FirstOrDefault(candidate => candidate.Edge == secondEdge);
            if (first is null || second is null)
            {
                continue;
            }

            var width = Math.Min((long)first.OriginX + first.Size, (long)second.OriginX + second.Size) -
                        Math.Max(first.OriginX, second.OriginX);
            var height = Math.Min((long)first.OriginY + first.Size, (long)second.OriginY + second.Size) -
                         Math.Max(first.OriginY, second.OriginY);
            if (width <= 0 || height <= 0)
            {
                continue;
            }

            phrases.Add(string.Create(CultureInfo.InvariantCulture,
                $"maps {first.MapId} and {second.MapId} cover the same {width} x {height} cells at its " +
                $"{name} corner"));
        }

        return phrases;
    }

    /// <summary>A distance in cells and its direction: "8 cells north".</summary>
    /// <param name="count">The distance.</param>
    /// <param name="direction">The direction.</param>
    /// <returns>The text.</returns>
    private static string Cells(long count, string direction)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} cells {direction}");
    }
}
