using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Arena's thin walls (<see cref="ArenaThinWalls" />, design section 2.6): the floor shows under doors, see-through
///     walls, edges, flats and diagonals; each segment lies on the edge the mesher builds its face on, and the segments are
///     exactly the footprints of the vertical faces the real scene reader emits; doors omit faces toward solid walls; and the
///     chaining makes the fewest trails. Near misses: the swapped diagonal, and one shape per segment.
/// </summary>
public sealed class ArenaThinWallsTests
{
    /// <summary>
    ///     A door, a see-through wall, an edge, a flat and a diagonal on a 5 x 1 interior each show the floor under them (none
    ///     of them has a horizontal face), as the census counts.
    /// </summary>
    [Fact]
    public async Task ThinWalls_ShowTheirFloor()
    {
        var map = new ArenaSceneTestData.Map(5, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0).SetMap1Voxel(0, 0, 0xB002).SetMap1Voxel(1, 0, 0x9002)
            .SetMap1Voxel(2, 0, 0xA002).SetMap1Voxel(3, 0, 0x8001).SetMap1Voxel(4, 0, 0xD002);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), ArenaSceneTestData.Companions());

        for (var column = 0; column < 5; column++)
        {
            var top = Assert.NotNull(level.TopAt(column, 0));
            Assert.Equal("FLOOR.IMG", top.Material);
            Assert.Equal(0, top.Height, 1e-6);
        }

        Assert.Equal(5, level.Census.Floors);
        Assert.Equal(0, level.Census.Background);
    }

    /// <summary>
    ///     Each kind's segments on a W = 3, D = 3 level, the voxel at (1, 1) spanning x 128 to 256 and y 128 to 256: an edge
    ///     at orientation 0, 4, 8 or C lies on the north, west, south or east edge; a diagonal with bit 0x100 clear runs from
    ///     the north-east corner to the south-west one, set from north-west to south-east. Near miss: the swapped diagonal.
    /// </summary>
    /// <param name="map1">The MAP1 word at (1, 1).</param>
    /// <param name="x0">The expected segment's first x.</param>
    /// <param name="y0">Its first y.</param>
    /// <param name="x1">Its second x.</param>
    /// <param name="y1">Its second y.</param>
    [Theory]
    [InlineData((ushort)0xA002, 128.0, 128.0, 256.0, 128.0)]
    [InlineData((ushort)0xA042, 128.0, 128.0, 128.0, 256.0)]
    [InlineData((ushort)0xA082, 128.0, 256.0, 256.0, 256.0)]
    [InlineData((ushort)0xA0C2, 256.0, 128.0, 256.0, 256.0)]
    [InlineData((ushort)0xD002, 128.0, 256.0, 256.0, 128.0)]
    [InlineData((ushort)0xD102, 128.0, 128.0, 256.0, 256.0)]
    public void Segments_LieOnTheEdgeTheMesherBuilds(ushort map1, double x0, double y0, double x1, double y1)
    {
        var planes = ArenaWorldTestData.Planes(3, 3);
        ArenaWorldTestData.Set(planes.Map1, 3, 1, 1, map1);

        var segment = Assert.Single(ArenaThinWalls.Segments(planes, ArenaMapKind.Interior, false));

        Assert.Equal(ArenaThinWallStyle.EdgeOrDiagonal, segment.Style);
        Assert.Equal((new MapPoint(x0, y0), new MapPoint(x1, y1)), (segment.Start, segment.End));
        if ((map1 >> 12) == 0xD)
        {
            // The swapped rule draws the voxel's other diagonal, from (x0, y1) to (x1, y0).
            Assert.NotEqual((new MapPoint(x0, y1), new MapPoint(x1, y0)), (segment.Start, segment.End));
        }
    }

    /// <summary>
    ///     A door between a solid wall to its east and air to its west strokes its north, south and west faces (the north and
    ///     south neighbors lie off the level, which reads as air) and omits the east one.
    /// </summary>
    [Fact]
    public void Door_OmitsFacesTowardSolidWalls()
    {
        var planes = ArenaWorldTestData.Planes(3, 1);
        ArenaWorldTestData.Set(planes.Map1, 3, 0, 0, 0x0202);
        ArenaWorldTestData.Set(planes.Map1, 3, 1, 0, 0xB002);

        var segments = ArenaThinWalls.Segments(planes, ArenaMapKind.Interior, false);

        Assert.All(segments, static segment => Assert.Equal(ArenaThinWallStyle.Door, segment.Style));
        Assert.Equal(
        [
            (new MapPoint(128, 0), new MapPoint(128, 128)),
            (new MapPoint(128, 0), new MapPoint(256, 0)),
            (new MapPoint(128, 128), new MapPoint(256, 128))
        ], segments.Select(static segment => (segment.Start, segment.End)));
        Assert.DoesNotContain(segments, static segment => segment.Start.X > 255 && segment.End.X > 255);
    }

    /// <summary>
    ///     The segments of a level holding every thin-wall kind, and no solid wall, chasm or platform, are exactly the
    ///     footprints of the vertical faces the real scene reader emits for it: a door's and a see-through wall's outer
    ///     faces, an edge plate and a diagonal (each built from both sides, one footprint).
    /// </summary>
    [Fact]
    public void Segments_AreTheFootprintsOfTheAssemblersVerticalFaces()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        var built = map.AddLevel().SetFloorVoxel(0, 0, 0);
        built.SetMap1Voxel(0, 0, 0xB002).SetMap1Voxel(1, 0, 0x9002).SetMap1Voxel(2, 1, 0xA042).SetMap1Voxel(3, 2, 0xD102)
            .SetMap1Voxel(1, 2, 0x9002).SetMap1Voxel(0, 2, 0xA0C2);
        var bytes = map.Build();
        var document = ArenaSceneTestData.Read(bytes, companions: ArenaSceneTestData.Companions()).Document;
        var planes = ArenaLevelPlanes.FromMifLevel(ArenaMifFile.Parse(bytes, ArenaSceneTestData.MapName).Levels[0]);

        var footprints = new HashSet<(MapPoint, MapPoint)>();
        foreach (var primitive in document.Meshes.SelectMany(static mesh => mesh.Primitives))
        {
            for (var t = 0; t + 2 < primitive.Indices.Count; t += 3)
            {
                Vector3[] corners =
                [
                    primitive.Vertices[primitive.Indices[t]].Position,
                    primitive.Vertices[primitive.Indices[t + 1]].Position,
                    primitive.Vertices[primitive.Indices[t + 2]].Position
                ];
                if (Footprint(corners) is { } footprint)
                {
                    footprints.Add(footprint);
                }
            }
        }

        var segments = ArenaThinWalls.Segments(planes, ArenaMapKind.Interior, false)
            .Select(static segment => (segment.Start, segment.End)).ToHashSet();

        Assert.NotEmpty(segments);
        Assert.True(segments.SetEquals(footprints), string.Join("; ", footprints.Except(segments)
            .Concat(segments.Except(footprints)).Select(static pair => pair.ToString())));
    }

    /// <summary>
    ///     Chaining (P9): a ring of four see-through walls meeting at their corners around an air voxel (16 faces, every
    ///     corner of even degree) is one unfilled polygon; a T junction of three edge plates (four odd ends) is two
    ///     polylines, of three points and two. Near miss: one shape per segment would give 16 and 3.
    /// </summary>
    [Fact]
    public void Chaining_MakesTheFewestTrails()
    {
        var ring = ArenaWorldTestData.Planes(3, 3);
        (int Column, int Row)[] ringVoxels = [(1, 0), (0, 1), (2, 1), (1, 2)];
        foreach (var (column, row) in ringVoxels)
        {
            ArenaWorldTestData.Set(ring.Map1, 3, column, row, 0x9002);
        }

        var tee = ArenaWorldTestData.Planes(2, 2);
        ArenaWorldTestData.Set(tee.Map1, 2, 1, 1, 0xA002);
        ArenaWorldTestData.Set(tee.Map1, 2, 0, 1, 0xA002);
        ArenaWorldTestData.Set(tee.Map1, 2, 0, 0, 0xA042);

        var ringSet = ArenaThinWalls.Build(ring, ArenaMapKind.Interior, false);
        var teeSet = ArenaThinWalls.Build(tee, ArenaMapKind.Interior, false);

        Assert.Equal(16, ringSet.ThinWallSegments);
        var polygon = Assert.Single(ringSet.ThinWalls);
        Assert.Equal(MapShapeKind.Polygon, polygon.Kind);
        Assert.Equal(16, polygon.Points.Count);
        Assert.Null(polygon.Fill);
        Assert.Equal(ArenaThinWalls.Color(ArenaThinWallStyle.SeeThrough), polygon.Stroke);
        Assert.Equal(3, teeSet.ThinWallSegments);
        Assert.Equal(2, teeSet.ThinWalls.Count);
        Assert.All(teeSet.ThinWalls, static shape => Assert.Equal(MapShapeKind.Polyline, shape.Kind));
        Assert.Equal(5, teeSet.ThinWalls.Sum(static shape => shape.Points.Count));
        Assert.Empty(ringSet.Outlines);
    }

    /// <summary>
    ///     Shapes are grouped by style (doors, then see-through walls, then edges and diagonals), the outlines in their own
    ///     list, and the shape list writes one line per shape after the bounds line.
    /// </summary>
    [Fact]
    public void Shapes_AreGroupedByStyle_AndWrittenOneALine()
    {
        var planes = ArenaWorldTestData.Planes(5, 1);
        ArenaWorldTestData.Set(planes.Map1, 5, 0, 0, 0xA002);
        ArenaWorldTestData.Set(planes.Map1, 5, 2, 0, 0x9002);
        ArenaWorldTestData.Set(planes.Map1, 5, 4, 0, 0xB002);

        var set = ArenaThinWalls.Build(planes, ArenaMapKind.City, false);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        ArenaThinWalls.WriteShapeList(writer, ArenaWorldFrame.Bounds(5, 1), set.ThinWalls);
        var lines = writer.ToString().Split(writer.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(
            [
                ArenaThinWalls.Color(ArenaThinWallStyle.Door), ArenaThinWalls.Color(ArenaThinWallStyle.SeeThrough),
                ArenaThinWalls.Color(ArenaThinWallStyle.EdgeOrDiagonal)
            ],
            set.ThinWalls.Select(static shape => shape.Stroke));
        Assert.Equal(4, lines.Length);
        Assert.Equal("bounds 0 0 640 128", lines[0]);
        Assert.StartsWith("polygon 1 0.75 0.3 1 2 ", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("polyline 1 1 1 0.9 2 ", lines[3], StringComparison.Ordinal);
    }

    /// <summary>
    ///     The map footprint of a vertical triangle (its corners projected to map (X, Z), two distinct points, canonical
    ///     order: the smaller x, then y, first); null for a triangle that is not vertical.
    /// </summary>
    private static (MapPoint, MapPoint)? Footprint(Vector3[] corners)
    {
        var normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
        if (!(normal.LengthSquared() > 0) || Math.Abs(normal.Y) > 1e-3f * normal.Length())
        {
            return null;
        }

        var points = corners.Select(static corner => new MapPoint(Math.Round(corner.X, 3), Math.Round(corner.Z, 3)))
            .Distinct().OrderBy(static point => point.X).ThenBy(static point => point.Y).ToList();
        return points.Count == 2 ? (points[0], points[1]) : null;
    }
}
