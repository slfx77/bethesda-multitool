using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>The stroke styles of an Arena top view's vector layers (design section 2.6).</summary>
internal enum ArenaThinWallStyle
{
    /// <summary>A door's outer faces (MAP1 0xB): amber.</summary>
    Door,

    /// <summary>A see-through wall's outer faces (MAP1 0x9): light blue.</summary>
    SeeThrough,

    /// <summary>An edge plate (MAP1 0xA) or a diagonal (MAP1 0xD): white.</summary>
    EdgeOrDiagonal,

    /// <summary>A face of a non-fog interior wall that stands over a chasm passage: gray, in its own layer.</summary>
    PassageOutline
}

/// <summary>One stroked segment of a thin wall, in map units, its ends in canonical order (the smaller x, then y, first).</summary>
/// <param name="Style">The style.</param>
/// <param name="Start">The first end.</param>
/// <param name="End">The second end.</param>
internal readonly record struct ArenaThinWallSegment(ArenaThinWallStyle Style, MapPoint Start, MapPoint End);

/// <summary>A level's thin walls: the distinct segments, the thin-wall shapes and the passage outline shapes.</summary>
/// <param name="Segments">Every distinct segment, by style.</param>
/// <param name="ThinWalls">The "Thin walls" layer's shapes: doors, then see-through walls, then edges and diagonals.</param>
/// <param name="Outlines">The "Walls over passages" layer's shapes.</param>
internal sealed record ArenaThinWallSet(
    IReadOnlyList<ArenaThinWallSegment> Segments,
    IReadOnlyList<MapShape> ThinWalls,
    IReadOnlyList<MapShape> Outlines)
{
    /// <summary>The segments of the thin walls (outlines excluded).</summary>
    public int ThinWallSegments => Segments.Count(static segment => segment.Style != ArenaThinWallStyle.PassageOutline);

    /// <summary>The segments of the passage outlines.</summary>
    public int OutlineSegments => Segments.Count(static segment => segment.Style == ArenaThinWallStyle.PassageOutline);
}

/// <summary>
///     The vector layers an Arena top view draws where a true top view shows nothing (design section 2.6, owner decision
///     M2D-2): doors, see-through walls, edge plates and diagonals are vertical faces, edge-on from above, so they are
///     stroked; and the walls that stand over a chasm passage (M2D-1) are outlined. Every segment comes from the rules the
///     voxel mesher builds the faces with (<see cref="ArenaSceneAssembler.WallFaceShown" />,
///     <see cref="ArenaSceneAssembler.EdgeFace" />, <see cref="ArenaSceneAssembler.DiagonalCorners" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Segments</b> (map units: voxel (c, r) spans x from xw = 128 (W - 1 - c) to xe = xw + 128 and y from
///         yn = 128 r to ys = yn + 128). A door or a see-through wall: each of its four outer faces whose neighbor is not a
///         solid wall (a neighbor off the level reads as air). An edge plate: the face its bits 6 to 7 select, 0 north,
///         4 west, 8 south, C east. A diagonal: bit 0x100 clear from (xe, yn) to (xw, ys), set from (xw, yn) to (xe, ys). A
///         wall over a passage: each face of a non-fog interior solid wall whose FLOR is a chasm, toward every neighbor
///         that is not a solid wall.
///     </para>
///     <para>
///         <b>Chaining (P9).</b> Per style, identical segments are merged, then chained into the fewest trails: per
///         connected component max(1, odd-degree ends / 2), by Hierholzer's algorithm after pairing the odd ends in sorted
///         order with virtual edges, the circuit split at those edges; deterministic. An open trail is a
///         <see cref="MapShapeKind.Polyline" />, a closed one an unfilled <see cref="MapShapeKind.Polygon" />, so its first
///         corner joins too. Shapes are grouped by style, so a run of one style is contiguous.
///     </para>
///     <para>
///         <b>Styles</b> (presentation constants): doors amber (1, 0.75, 0.3), see-through walls light blue (0.45, 0.8, 1),
///         edges and diagonals white at alpha 0.9, passage outlines gray (0.75) at alpha 0.9, all <see cref="StrokeWidth" />
///         DIPs wide.
///     </para>
/// </remarks>
internal static class ArenaThinWalls
{
    /// <summary>The stroke width of every shape, in device-independent pixels.</summary>
    public const float StrokeWidth = 2f;

    /// <summary>The thin-wall styles in the order their shapes are emitted.</summary>
    private static readonly ArenaThinWallStyle[] ThinWallStyles =
        [ArenaThinWallStyle.Door, ArenaThinWallStyle.SeeThrough, ArenaThinWallStyle.EdgeOrDiagonal];

    /// <summary>A style's straight-alpha stroke color.</summary>
    /// <param name="style">The style.</param>
    /// <returns>The color.</returns>
    public static Vector4 Color(ArenaThinWallStyle style)
    {
        return style switch
        {
            ArenaThinWallStyle.Door => new Vector4(1f, 0.75f, 0.3f, 1f),
            ArenaThinWallStyle.SeeThrough => new Vector4(0.45f, 0.8f, 1f, 1f),
            ArenaThinWallStyle.EdgeOrDiagonal => new Vector4(1f, 1f, 1f, 0.9f),
            _ => new Vector4(0.75f, 0.75f, 0.75f, 0.9f)
        };
    }

    /// <summary>A level's thin walls and passage outlines, chained into shapes (see the type remarks).</summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="fogInterior">Whether the level's .INF makes it a fog interior (whose walls are capped, so no outline).</param>
    /// <returns>The set.</returns>
    public static ArenaThinWallSet Build(ArenaLevelPlanes planes, ArenaMapKind kind, bool fogInterior)
    {
        var segments = Segments(planes, kind, fogInterior);
        var thinWalls = new List<MapShape>();
        foreach (var style in ThinWallStyles)
        {
            thinWalls.AddRange(Shapes(segments, style));
        }

        return new ArenaThinWallSet(segments, thinWalls, Shapes(segments, ArenaThinWallStyle.PassageOutline));
    }

    /// <summary>Every distinct segment of a level, by style (see the type remarks), sorted.</summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="fogInterior">Whether the level is a fog interior.</param>
    /// <returns>The segments, sorted by style, then start, then end.</returns>
    public static IReadOnlyList<ArenaThinWallSegment> Segments(ArenaLevelPlanes planes, ArenaMapKind kind,
        bool fogInterior)
    {
        ArgumentNullException.ThrowIfNull(planes);
        var segments = new HashSet<ArenaThinWallSegment>();
        var outlines = kind == ArenaMapKind.Interior && !fogInterior;
        for (var row = 0; row < planes.Depth; row++)
        {
            for (var column = 0; column < planes.Width; column++)
            {
                var map1 = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                switch (ArenaSceneAssembler.Classify(map1))
                {
                    case ArenaVoxelKind.Door:
                        AddShownFaces(segments, planes, column, row, ArenaThinWallStyle.Door);
                        break;
                    case ArenaVoxelKind.TransparentWall:
                        AddShownFaces(segments, planes, column, row, ArenaThinWallStyle.SeeThrough);
                        break;
                    case ArenaVoxelKind.Edge:
                        segments.Add(Face(ArenaThinWallStyle.EdgeOrDiagonal, planes.Width, column, row,
                            ArenaSceneAssembler.EdgeFace(map1)));
                        break;
                    case ArenaVoxelKind.Diagonal:
                    {
                        var (columnA, rowA, columnB, rowB) = ArenaSceneAssembler.DiagonalCorners(map1);
                        segments.Add(Canonical(ArenaThinWallStyle.EdgeOrDiagonal,
                            Corner(planes.Width, column, row, columnA, rowA),
                            Corner(planes.Width, column, row, columnB, rowB)));
                        break;
                    }
                    case ArenaVoxelKind.Wall when outlines && ArenaSceneAssembler.IsChasm(
                        ArenaSceneAssembler.FloorTextureId(
                            ArenaLevelPlanes.At(planes.Floor, planes.Width, planes.Depth, column, row))):
                        AddShownFaces(segments, planes, column, row, ArenaThinWallStyle.PassageOutline);
                        break;
                }
            }
        }

        return [.. segments.OrderBy(static segment => segment.Style).ThenBy(static segment => segment.Start.X)
            .ThenBy(static segment => segment.Start.Y).ThenBy(static segment => segment.End.X)
            .ThenBy(static segment => segment.End.Y)];
    }

    /// <summary>One style's segments chained into the fewest trails, as shapes (see the type remarks).</summary>
    /// <param name="segments">Segments of any styles; only <paramref name="style" />'s are chained.</param>
    /// <param name="style">The style.</param>
    /// <returns>The shapes, in a deterministic order.</returns>
    public static IReadOnlyList<MapShape> Shapes(IReadOnlyList<ArenaThinWallSegment> segments, ArenaThinWallStyle style)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var color = Color(style);
        var shapes = new List<MapShape>();
        foreach (var (points, closed) in Trails(segments.Where(segment => segment.Style == style)))
        {
            shapes.Add(new MapShape(closed ? MapShapeKind.Polygon : MapShapeKind.Polyline, points, color,
                strokeWidth: StrokeWidth));
        }

        return shapes;
    }

    /// <summary>
    ///     Chains segments into the fewest trails (see the type remarks): per connected component, max(1, odd-degree ends /
    ///     2) trails; a closed trail lists its corners once (the first is not repeated).
    /// </summary>
    /// <param name="segments">The segments, any order; duplicates are merged.</param>
    /// <returns>Each trail's points and whether it is closed.</returns>
    public static IReadOnlyList<(IReadOnlyList<MapPoint> Points, bool Closed)> Trails(
        IEnumerable<ArenaThinWallSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var graph = new TrailGraph(segments);
        var trails = new List<(IReadOnlyList<MapPoint> Points, bool Closed)>();
        foreach (var component in graph.Components())
        {
            trails.AddRange(graph.Chain(component));
        }

        return trails;
    }

    /// <summary>
    ///     Writes shapes in the plain-text list the Shared probe's shape stress source reads (design section 4.5): the first
    ///     line <c>bounds x y width height</c>, then one shape a line, <c>polyline</c> or <c>polygon</c>, the stroke's red,
    ///     green, blue and alpha (0 to 1), the stroke width in DIPs and every point's x and y, space separated, invariant
    ///     round-trip numbers.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="bounds">The map bounds.</param>
    /// <param name="shapes">The shapes, in draw order.</param>
    public static void WriteShapeList(TextWriter writer, MapRectangle bounds, IEnumerable<MapShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(shapes);
        var culture = CultureInfo.InvariantCulture;
        writer.WriteLine(string.Create(culture,
            $"bounds {bounds.X:R} {bounds.Y:R} {bounds.Width:R} {bounds.Height:R}"));
        foreach (var shape in shapes)
        {
            writer.Write(shape.Kind == MapShapeKind.Polygon ? "polygon" : "polyline");
            writer.Write(string.Create(culture,
                $" {shape.Stroke.X:R} {shape.Stroke.Y:R} {shape.Stroke.Z:R} {shape.Stroke.W:R} {shape.StrokeWidth:R}"));
            foreach (var point in shape.Points)
            {
                writer.Write(string.Create(culture, $" {point.X:R} {point.Y:R}"));
            }

            writer.WriteLine();
        }
    }

    private static void AddShownFaces(HashSet<ArenaThinWallSegment> segments, ArenaLevelPlanes planes, int column,
        int row, ArenaThinWallStyle style)
    {
        foreach (var face in ArenaSceneAssembler.CompassFaces)
        {
            if (ArenaSceneAssembler.WallFaceShown(planes, column, row, face))
            {
                segments.Add(Face(style, planes.Width, column, row, face));
            }
        }
    }

    /// <summary>The segment of one side of a voxel.</summary>
    private static ArenaThinWallSegment Face(ArenaThinWallStyle style, int width, int column, int row,
        ArenaCompassFace face)
    {
        double units = ArenaWorldFrame.UnitsPerVoxel;
        var west = units * (width - 1 - column);
        var east = west + units;
        var north = units * row;
        var south = north + units;
        return face switch
        {
            ArenaCompassFace.North => Canonical(style, new MapPoint(west, north), new MapPoint(east, north)),
            ArenaCompassFace.South => Canonical(style, new MapPoint(west, south), new MapPoint(east, south)),
            ArenaCompassFace.West => Canonical(style, new MapPoint(west, north), new MapPoint(west, south)),
            _ => Canonical(style, new MapPoint(east, north), new MapPoint(east, south))
        };
    }

    /// <summary>The map point of an index-space fraction of a voxel: x = 128 (W - column - f), y = 128 (row + g).</summary>
    private static MapPoint Corner(int width, int column, int row, float columnFraction, float rowFraction)
    {
        double units = ArenaWorldFrame.UnitsPerVoxel;
        return new MapPoint(units * (width - column - (double)columnFraction), units * (row + (double)rowFraction));
    }

    private static ArenaThinWallSegment Canonical(ArenaThinWallStyle style, MapPoint first, MapPoint second)
    {
        var ordered = first.X < second.X || (first.X <= second.X && first.Y < second.Y);
        return ordered
            ? new ArenaThinWallSegment(style, first, second)
            : new ArenaThinWallSegment(style, second, first);
    }

    /// <summary>The undirected multigraph of one style's distinct segments.</summary>
    private sealed class TrailGraph
    {
        private readonly List<List<(int Vertex, int Edge)>> _adjacency = [];
        private readonly List<(int First, int Second, bool Virtual)> _edges = [];
        private readonly List<MapPoint> _points = [];

        public TrailGraph(IEnumerable<ArenaThinWallSegment> segments)
        {
            var vertices = new Dictionary<MapPoint, int>();
            var distinct = new HashSet<(MapPoint, MapPoint)>();
            foreach (var segment in segments.OrderBy(static segment => segment.Start.X)
                         .ThenBy(static segment => segment.Start.Y).ThenBy(static segment => segment.End.X)
                         .ThenBy(static segment => segment.End.Y))
            {
                if (!distinct.Add((segment.Start, segment.End)))
                {
                    continue;
                }

                AddEdge(VertexOf(vertices, segment.Start), VertexOf(vertices, segment.End), false);
            }
        }

        /// <summary>The connected components, each its vertices, in order of their first vertex.</summary>
        public IEnumerable<List<int>> Components()
        {
            var seen = new bool[_points.Count];
            for (var start = 0; start < _points.Count; start++)
            {
                if (seen[start])
                {
                    continue;
                }

                var component = new List<int>();
                var stack = new Stack<int>();
                stack.Push(start);
                seen[start] = true;
                while (stack.Count > 0)
                {
                    var vertex = stack.Pop();
                    component.Add(vertex);
                    foreach (var (neighbor, _) in _adjacency[vertex])
                    {
                        if (!seen[neighbor])
                        {
                            seen[neighbor] = true;
                            stack.Push(neighbor);
                        }
                    }
                }

                yield return component;
            }
        }

        /// <summary>One component's trails (see the type remarks).</summary>
        public List<(IReadOnlyList<MapPoint> Points, bool Closed)> Chain(List<int> component)
        {
            var odd = component.Where(vertex => _adjacency[vertex].Count % 2 == 1)
                .OrderBy(vertex => _points[vertex].X).ThenBy(vertex => _points[vertex].Y).ToList();
            for (var pair = 0; pair + 1 < odd.Count; pair += 2)
            {
                AddEdge(odd[pair], odd[pair + 1], true);
            }

            var start = component.OrderBy(vertex => _points[vertex].X).ThenBy(vertex => _points[vertex].Y).First();
            foreach (var vertex in component)
            {
                _adjacency[vertex].Sort((left, right) =>
                {
                    var order = _points[left.Vertex].X.CompareTo(_points[right.Vertex].X);
                    if (order == 0)
                    {
                        order = _points[left.Vertex].Y.CompareTo(_points[right.Vertex].Y);
                    }

                    return order != 0 ? order : left.Edge.CompareTo(right.Edge);
                });
            }

            var circuit = Circuit(start);
            return Split(circuit);
        }

        /// <summary>A point's vertex, added on first sight.</summary>
        private int VertexOf(Dictionary<MapPoint, int> vertices, MapPoint point)
        {
            if (vertices.TryGetValue(point, out var index))
            {
                return index;
            }

            vertices.Add(point, _points.Count);
            _points.Add(point);
            _adjacency.Add([]);
            return _points.Count - 1;
        }

        private void AddEdge(int first, int second, bool isVirtual)
        {
            _edges.Add((first, second, isVirtual));
            _adjacency[first].Add((second, _edges.Count - 1));
            _adjacency[second].Add((first, _edges.Count - 1));
        }

        /// <summary>Hierholzer's Eulerian circuit from a vertex: the vertices in order and the edge reaching each.</summary>
        private List<(int Vertex, int Edge)> Circuit(int start)
        {
            var used = new HashSet<int>();
            var next = new Dictionary<int, int>();
            var stack = new Stack<(int Vertex, int Edge)>();
            var circuit = new List<(int Vertex, int Edge)>();
            stack.Push((start, -1));
            while (stack.Count > 0)
            {
                var (vertex, _) = stack.Peek();
                var adjacency = _adjacency[vertex];
                var cursor = next.GetValueOrDefault(vertex);
                while (cursor < adjacency.Count && used.Contains(adjacency[cursor].Edge))
                {
                    cursor++;
                }

                if (cursor < adjacency.Count)
                {
                    var (neighbor, edge) = adjacency[cursor];
                    used.Add(edge);
                    next[vertex] = cursor + 1;
                    stack.Push((neighbor, edge));
                }
                else
                {
                    next[vertex] = cursor;
                    circuit.Add(stack.Pop());
                }
            }

            circuit.Reverse();
            return circuit;
        }

        /// <summary>A circuit split at its virtual edges into open trails, or kept whole as one closed trail.</summary>
        private List<(IReadOnlyList<MapPoint> Points, bool Closed)> Split(List<(int Vertex, int Edge)> circuit)
        {
            var steps = circuit.Count - 1;
            var firstVirtual = -1;
            for (var step = 1; step <= steps && firstVirtual < 0; step++)
            {
                if (_edges[circuit[step].Edge].Virtual)
                {
                    firstVirtual = step;
                }
            }

            if (firstVirtual < 0)
            {
                var corners = new List<MapPoint>(steps);
                for (var step = 0; step < steps; step++)
                {
                    corners.Add(_points[circuit[step].Vertex]);
                }

                return [(corners, true)];
            }

            var trails = new List<(IReadOnlyList<MapPoint> Points, bool Closed)>();
            var current = new List<MapPoint> { _points[circuit[firstVirtual].Vertex] };
            for (var offset = 1; offset <= steps; offset++)
            {
                var step = (firstVirtual - 1 + offset) % steps + 1;
                var vertex = _points[circuit[step].Vertex];
                if (_edges[circuit[step].Edge].Virtual)
                {
                    trails.Add((current, false));
                    current = [vertex];
                }
                else
                {
                    current.Add(vertex);
                }
            }

            return trails;
        }
    }
}
