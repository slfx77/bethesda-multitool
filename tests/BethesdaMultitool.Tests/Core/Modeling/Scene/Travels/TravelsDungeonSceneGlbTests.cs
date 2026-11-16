using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The exact GLB of a map model (travels-export): fixture G as Dawnstar map 2
///     (<see cref="TravelsSceneFixtureReader" />) written by <c>scene convert</c>'s GLB writer and read back, its
///     triangles compared with the hand-derived quads.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected</b> (fixture G of <see cref="TravelsSceneGeometryTests" /> with the Dawnstar art: wall height H
///         131, the gate from Y 3 to 131): walls W1 to W8, the closing face K1 and the gate T1 as the D3 design's table
///         gives them, the floors and ceilings of the open cells (0, 1), (1, 0), (1, 1) and (1, 2). A quad (a, b, c, d) is
///         the triangles (a, b, c) and (a, c, d). A triangle is compared as its corners in winding order, rotated to start
///         at the smallest corner (X, then Y, then Z), so the comparison sees geometry and winding and not whether the
///         writer welds vertices.
///     </para>
///     <para>
///         <b>What this checks.</b> The GLB of the map document as Shared's writer writes it, by hand-derived values; the
///         document comes from the map builder, not from the map source (whose reads are pinned by
///         <see cref="TravelsDungeonSceneModelReaderTests" />).
///     </para>
/// </remarks>
public sealed class TravelsDungeonSceneGlbTests : IDisposable
{
    private const float H = 131;

    private const string WallMaterial = "wall tile (wallsi.png x 0-35, y 10-140)";

    private const string ClosingMaterial = "closing face (floorIce.png x 0-35, y 10-140)";

    private const string GateMaterial = "gate (gate.png x 0-35, y 2-129)";

    private static readonly Vector3[][] Walls =
    [
        [P(0, 0, 144), P(144, 0, 144), P(144, H, 144), P(0, H, 144)],
        [P(144, 0, 288), P(0, 0, 288), P(0, H, 288), P(144, H, 288)],
        [P(288, 0, 0), P(288, 0, 144), P(288, H, 144), P(288, H, 0)],
        [P(144, 0, 144), P(144, 0, 0), P(144, H, 0), P(144, H, 144)],
        [P(288, 0, 144), P(288, 0, 288), P(288, H, 288), P(288, H, 144)],
        [P(288, 0, 288), P(288, 0, 432), P(288, H, 432), P(288, H, 288)],
        [P(288, 0, 432), P(144, 0, 432), P(144, H, 432), P(288, H, 432)],
        [P(144, 0, 432), P(144, 0, 288), P(144, H, 288), P(144, H, 432)]
    ];

    private static readonly Vector3[][] Closings = [[P(0, 0, 288), P(0, 0, 144), P(0, H, 144), P(0, H, 288)]];

    private static readonly Vector3[][] Gates = [[P(144, 3, 0), P(288, 3, 0), P(288, H, 0), P(144, H, 0)]];

    private static readonly (int X, int Y)[] OpenCells = [(0, 1), (1, 0), (1, 1), (1, 2)];

    private static readonly string[] WallsAndCeiling = ["Dungeon 2 walls", "Dungeon 2 ceiling (derived color)"];

    private static readonly string[] WallsFloorAndCeiling =
        ["Dungeon 2 walls", "Dungeon 2 floor (derived color)", "Dungeon 2 ceiling (derived color)"];

    private static readonly string[] WallsAlone = ["Dungeon 2 walls"];

    private static readonly string[] Terrain = ["terrain"];

    // The ten sides of an open cell of G that face rock or the outside, which must each hold a vertical triangle.
    private static readonly string[] RequiredSides =
    [
        "(0, 1) North", "(0, 1) South", "(0, 1) West", "(1, 0) North", "(1, 0) East", "(1, 0) West", "(1, 1) East",
        "(1, 2) East", "(1, 2) South", "(1, 2) West"
    ];

    private static readonly string[] MissingWest = ["(0, 1) West"];

    private static readonly string[] CarriedTexts =
    [
        "terrain: the floor, a derived color",
        "ceilings: a derived color",
        "image.produced-payload",
        "Recipe: bmt.travels.picture-cut/1",
        "Recipe: bmt.travels.background-beside-reference-face/1"
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-travels-glb-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     The default export: one scene; its root, the coordinate parent, scales by 2 / 144 on each axis without a
    ///     mirror; its child "Dungeon 2" holds exactly the walls and the ceiling. The walls mesh draws three primitives by
    ///     material, the wall tile (W1 to W8, 16 triangles), the closing face (K1) and the gate (T1), each exactly the
    ///     table's triangles with their bounds; the ceiling is the 8 triangles over the open cells at Y 131, each facing
    ///     down. A changed corner order, height, side or mirror fails the equalities.
    /// </summary>
    [Fact]
    public async Task Default_HasWallsAndCeiling_WithExactTriangles()
    {
        var map = await ConvertFixtureAsync("default", null);

        Assert.Equal(WallsAndCeiling, map.VisualChildren.Select(static node => node.Name));
        var walls = map.VisualChildren.First();
        Assert.Equal(Keys(Walls), Keys(Primitive(walls, WallMaterial)));
        Assert.Equal(Keys(Closings), Keys(Primitive(walls, ClosingMaterial)));
        Assert.Equal(Keys(Gates), Keys(Primitive(walls, GateMaterial)));
        Assert.Equal(3, walls.Mesh!.Primitives.Count);
        AssertBounds(Primitive(walls, WallMaterial), P(0, 0, 0), P(288, H, 432));
        AssertBounds(Primitive(walls, ClosingMaterial), P(0, 0, 144), P(0, H, 288));
        AssertBounds(Primitive(walls, GateMaterial), P(144, 3, 0), P(288, H, 0));

        var ceiling = Triangles(map.VisualChildren.Last());
        Assert.Equal(Keys(OpenCells.Select(static cell => Ceiling(cell.X, cell.Y)).ToArray()), Keys(ceiling));
        Assert.All(ceiling, static triangle => Assert.True(Normal(triangle).Y < 0, "a ceiling triangle faces up"));
        AssertBounds(ceiling, P(0, H, 0), P(288, H, 432));
    }

    /// <summary>
    ///     <c>--include terrain</c> adds the floor between the walls and the ceiling: the 8 triangles over the open cells
    ///     at Y 0, each facing up; <c>--layers scene.markers</c> (an empty set) writes the walls alone.
    /// </summary>
    [Fact]
    public async Task IncludeTerrain_AddsTheFloor()
    {
        var map = await ConvertFixtureAsync("terrain", SceneLayerOptions.Create(null, Terrain));

        Assert.Equal(WallsFloorAndCeiling, map.VisualChildren.Select(static node => node.Name));
        var floor = Triangles(map.VisualChildren.ElementAt(1));
        Assert.Equal(Keys(OpenCells.Select(static cell => Floor(cell.X, cell.Y)).ToArray()), Keys(floor));
        Assert.All(floor, static triangle => Assert.True(Normal(triangle).Y > 0, "a floor triangle faces down"));
        AssertBounds(floor, P(0, 0, 0), P(288, 0, 432));

        var markers = await ConvertFixtureAsync("markers", SceneLayerOptions.Create("scene.markers", null));
        Assert.Equal(WallsAlone, markers.VisualChildren.Select(static node => node.Name));
    }

    /// <summary>
    ///     Every one of the 20 vertical triangles fronts an open cell of G (its centroid moved 72 units along its winding
    ///     normal lies in one); each of the ten sides of an open cell that face rock or the outside holds a triangle in
    ///     its plane and extent, and no triangle stands between two open cells. Controls that must fail: the triangles
    ///     mirrored in X (X to 432 - X, corner order kept) front fewer than 20 (mirrored W1 faces -Z from X 336, Z 72:
    ///     cell (2, 0), rock); without the closing face's triangles the side (0, 1) West is open.
    /// </summary>
    [Fact]
    public async Task EveryWallTriangle_FrontsAnOpenCell_AndTheCellsAreClosed()
    {
        var map = await ConvertFixtureAsync("closure", null);
        var walls = map.VisualChildren.First();
        var vertical = walls.Mesh!.Primitives.SelectMany(PrimitiveTriangles).ToList();

        Assert.Equal(20, vertical.Count);
        Assert.Equal(20, vertical.Count(Fronts));
        Assert.Empty(MissingSides(vertical));
        Assert.Empty(Between(vertical));

        var mirrored = vertical
            .Select(static triangle => (Mirror(triangle.A), Mirror(triangle.B), Mirror(triangle.C))).ToList();
        Assert.True(mirrored.Count(Fronts) < 20, "the mirrored triangles all front an open cell");
        var withoutClosing = walls.Mesh.Primitives
            .Where(static primitive => primitive.Material?.Name != ClosingMaterial)
            .SelectMany(PrimitiveTriangles).ToList();
        Assert.Equal(MissingWest, MissingSides(withoutClosing));
    }

    /// <summary>
    ///     The GLB's typed carriers retain the source path and grid digest, the two layer labels, and the derived
    ///     images' Degraded fidelity rows with both recipes. Format and opaque identity are source-document assertions
    ///     in <see cref="TravelsSceneDocumentsTests" />, not guaranteed model-writer GLB carriers. The GLB carries
    ///     neither the native row (its <c>notGenerated</c> key) nor the diagnostics (the geometry text's first words):
    ///     no carrier writes them; if Shared starts to, this test fails and the reference note changes with it.
    /// </summary>
    [Fact]
    public async Task Extras_CarryTheHonestyTheWriterCarries()
    {
        var path = await ConvertFixtureFileAsync("extras", null);
        var bytes = await File.ReadAllBytesAsync(path, Token);
        var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12));
        var json = Encoding.UTF8.GetString(bytes, 20, length);

        foreach (var text in CarriedTexts)
        {
            Assert.Contains(text, json, StringComparison.Ordinal);
        }

        using var metadata = JsonDocument.Parse(json);
        var extras = metadata.RootElement.GetProperty("extras");
        var provenance = extras.GetProperty("multitoolSource");
        Assert.Equal("generated/travels-dawnstar-map-02", provenance.GetProperty("relativePath").GetString());
        Assert.Equal(TravelsSceneGeometryTests.FixtureGrid().Sha256, provenance.GetProperty("sha256").GetString());
        var fidelity = extras.GetProperty("multitoolFidelity");
        Assert.Equal("ReaderSupplied", fidelity.GetProperty("sourceProvenance").GetString());
        var producedImages = fidelity.GetProperty("rows").EnumerateArray()
            .Where(static row => row.GetProperty("reasonCode").GetString() == "image.produced-payload").ToArray();
        Assert.NotEmpty(producedImages);
        Assert.All(producedImages, static row => Assert.Equal("Degraded", row.GetProperty("outcome").GetString()));
        Assert.DoesNotContain("notGenerated", json, StringComparison.Ordinal);
        Assert.DoesNotContain("This mesh is not evidence", json, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A gate the art cannot draw: the same map with Stormhold's art, which has no gate picture, fails its one item
    ///     with the geometry's refusal (north of cell (1, 0), where outside O shows a gate two cells past the edge), and
    ///     no file is written.
    /// </summary>
    [Fact]
    public async Task ArtWithoutAGate_RefusesAGatedMap()
    {
        var output = Path.Combine(_directory, "map.glb");
        var result = await BethesdaSceneWorkflow.ConvertAsync(TravelsSceneFixtureReader.WriteFixture(_directory), null,
            false, output, new ModelConvertOptions("glb"), null,
            memory: TravelsDungeonSceneModelReaderTests.AmpleMemory(), cancellationToken: Token,
            readers: new ModelSourceRegistry([new TravelsSceneFixtureReader(stormholdArt: true)]));

        var item = Assert.Single(result.Items);
        Assert.Equal(ModelItemOutcome.Failed, item.Outcome);
        Assert.Equal("Two cells past the north side of cell (1, 0) the game shows a gate, but this game has no gate " +
                     "picture.", item.Reason);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Reads a converted map GLB: one scene whose one root is the coordinate parent with one child, the map node.
    ///     The parent scales by the document's 2 / 144 m a unit on each axis and does not mirror.
    /// </summary>
    /// <param name="path">The GLB.</param>
    /// <returns>The map node.</returns>
    internal static async Task<SharpGLTF.Schema2.Node> MapNodeAsync(string path)
    {
        var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(path, Token));
        var scene = Assert.Single(model.LogicalScenes);
        var root = Assert.Single(scene.VisualChildren);
        Assert.Equal("multitool coordinates/0", root.Name);
        var matrix = root.LocalMatrix;
        Assert.Equal((float)(2.0 / 144), matrix.M11, 1e-7f);
        Assert.Equal((float)(2.0 / 144), matrix.M22, 1e-7f);
        Assert.Equal((float)(2.0 / 144), matrix.M33, 1e-7f);
        Assert.True(matrix.GetDeterminant() > 0, "the coordinate parent mirrors");
        return Assert.Single(root.VisualChildren);
    }

    /// <summary>A node's mesh positions as stored (source units, before the coordinate parent).</summary>
    /// <param name="node">The node.</param>
    /// <returns>The positions.</returns>
    internal static List<Vector3> Positions(SharpGLTF.Schema2.Node node)
    {
        Assert.NotNull(node.Mesh);
        return node.Mesh.Primitives.SelectMany(static primitive =>
            primitive.GetVertexAccessor("POSITION").AsVector3Array()).ToList();
    }

    /// <summary>A node's triangle count over its mesh's primitives.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The count.</returns>
    internal static int TriangleCount(SharpGLTF.Schema2.Node node)
    {
        Assert.NotNull(node.Mesh);
        return node.Mesh.Primitives.Sum(static primitive => primitive.GetTriangleIndices().Count());
    }

    private async Task<SharpGLTF.Schema2.Node> ConvertFixtureAsync(string folder, ModelLayerSelection? layers)
    {
        return await MapNodeAsync(await ConvertFixtureFileAsync(folder, layers));
    }

    private async Task<string> ConvertFixtureFileAsync(string folder, ModelLayerSelection? layers)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_directory, folder)).FullName;
        var output = Path.Combine(directory, "map.glb");
        var result = await BethesdaSceneWorkflow.ConvertAsync(TravelsSceneFixtureReader.WriteFixture(directory), null,
            false, output, new ModelConvertOptions("glb", layers: layers), null,
            memory: TravelsDungeonSceneModelReaderTests.AmpleMemory(), cancellationToken: Token,
            readers: new ModelSourceRegistry([new TravelsSceneFixtureReader()]));
        var item = Assert.Single(result.Items);
        Assert.True(item.Outcome == ModelItemOutcome.Converted, $"{item.Outcome}: {item.Reason}");
        Assert.True(File.Exists(output), output);
        return output;
    }

    private static Vector3 P(float x, float y, float z)
    {
        return new Vector3(x, y, z);
    }

    private static Vector3[] Floor(int x, int y)
    {
        float x0 = 144 * x;
        float x1 = 144 * (x + 1);
        float z0 = 144 * y;
        float z1 = 144 * (y + 1);
        return [P(x0, 0, z1), P(x1, 0, z1), P(x1, 0, z0), P(x0, 0, z0)];
    }

    private static Vector3[] Ceiling(int x, int y)
    {
        float x0 = 144 * x;
        float x1 = 144 * (x + 1);
        float z0 = 144 * y;
        float z1 = 144 * (y + 1);
        return [P(x0, H, z0), P(x1, H, z0), P(x1, H, z1), P(x0, H, z1)];
    }

    private static Vector3 Mirror(Vector3 point)
    {
        return point with { X = 432 - point.X };
    }

    /// <summary>The primitive of a node's mesh whose material has a name.</summary>
    private static MeshPrimitive Primitive(SharpGLTF.Schema2.Node node, string material)
    {
        Assert.NotNull(node.Mesh);
        return Assert.Single(node.Mesh.Primitives, primitive => primitive.Material?.Name == material);
    }

    private static List<(Vector3 A, Vector3 B, Vector3 C)> Triangles(SharpGLTF.Schema2.Node node)
    {
        Assert.NotNull(node.Mesh);
        return node.Mesh.Primitives.SelectMany(PrimitiveTriangles).ToList();
    }

    private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> PrimitiveTriangles(MeshPrimitive primitive)
    {
        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        return primitive.GetTriangleIndices()
            .Select(triangle => (positions[triangle.A], positions[triangle.B], positions[triangle.C])).ToList();
    }

    /// <summary>The sorted keys of quads, each the two triangles (a, b, c) and (a, c, d).</summary>
    private static List<string> Keys(Vector3[][] quads)
    {
        return quads.SelectMany(static quad => new[] { (quad[0], quad[1], quad[2]), (quad[0], quad[2], quad[3]) })
            .Select(Key).Order(StringComparer.Ordinal).ToList();
    }

    private static List<string> Keys(MeshPrimitive primitive)
    {
        return Keys(PrimitiveTriangles(primitive));
    }

    private static List<string> Keys(IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> triangles)
    {
        return triangles.Select(Key).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>A triangle's corners in winding order, rotated to start at the smallest corner.</summary>
    private static string Key((Vector3 A, Vector3 B, Vector3 C) triangle)
    {
        var corners = new[] { triangle.A, triangle.B, triangle.C };
        var start = 0;
        for (var index = 1; index < 3; index++)
        {
            if (Less(corners[index], corners[start]))
            {
                start = index;
            }
        }

        return string.Join(" | ", Enumerable.Range(0, 3).Select(offset =>
        {
            var corner = corners[(start + offset) % 3];
            return string.Create(CultureInfo.InvariantCulture, $"{corner.X},{corner.Y},{corner.Z}");
        }));
    }

    private static bool Less(Vector3 left, Vector3 right)
    {
        if (left.X != right.X)
        {
            return left.X < right.X;
        }

        return left.Y != right.Y ? left.Y < right.Y : left.Z < right.Z;
    }

    private static Vector3 Normal((Vector3 A, Vector3 B, Vector3 C) triangle)
    {
        return Vector3.Normalize(Vector3.Cross(triangle.B - triangle.A, triangle.C - triangle.A));
    }

    private static void AssertBounds(MeshPrimitive primitive, Vector3 min, Vector3 max)
    {
        AssertBounds(PrimitiveTriangles(primitive).ToList(), min, max);
    }

    private static void AssertBounds(List<(Vector3 A, Vector3 B, Vector3 C)> triangles, Vector3 min, Vector3 max)
    {
        var corners = triangles.SelectMany(static triangle => new[] { triangle.A, triangle.B, triangle.C }).ToList();
        Assert.Equal(min, corners.Aggregate(Vector3.Min));
        Assert.Equal(max, corners.Aggregate(Vector3.Max));
    }

    /// <summary>Whether a triangle's centroid moved 72 units along its winding normal lies in an open cell.</summary>
    private static bool Fronts((Vector3 A, Vector3 B, Vector3 C) triangle)
    {
        var point = (triangle.A + triangle.B + triangle.C) / 3f + 72f * Normal(triangle);
        return IsOpen((int)MathF.Floor(point.X / 144f), (int)MathF.Floor(point.Z / 144f));
    }

    private static bool IsOpen(int x, int y)
    {
        return x is >= 0 and < 3 && y is >= 0 and < 3 && !TravelsSceneGeometryTests.FixtureGrid().IsRock(x, y);
    }

    /// <summary>The required sides no triangle lies in, within the side's extent.</summary>
    private static List<string> MissingSides(List<(Vector3 A, Vector3 B, Vector3 C)> triangles)
    {
        var missing = new List<string>();
        foreach (var side in RequiredSides)
        {
            var x = side[1] - '0';
            var y = side[4] - '0';
            var name = side[7..];
            if (!triangles.Any(triangle => InSide(triangle, x, y, name)))
            {
                missing.Add(side);
            }
        }

        return missing;
    }

    /// <summary>Whether every corner of a triangle lies in one side's plane and within its extent.</summary>
    private static bool InSide((Vector3 A, Vector3 B, Vector3 C) triangle, int x, int y, string side)
    {
        float x0 = 144 * x;
        float x1 = 144 * (x + 1);
        float z0 = 144 * y;
        float z1 = 144 * (y + 1);
        return new[] { triangle.A, triangle.B, triangle.C }.All(corner => side switch
        {
            "North" => corner.Z == z0 && corner.X >= x0 && corner.X <= x1,
            "South" => corner.Z == z1 && corner.X >= x0 && corner.X <= x1,
            "East" => corner.X == x1 && corner.Z >= z0 && corner.Z <= z1,
            _ => corner.X == x0 && corner.Z >= z0 && corner.Z <= z1
        });
    }

    /// <summary>The triangles that stand on a cell line between two open cells of G.</summary>
    private static List<string> Between(List<(Vector3 A, Vector3 B, Vector3 C)> triangles)
    {
        var problems = new List<string>();
        foreach (var triangle in triangles)
        {
            var centroid = (triangle.A + triangle.B + triangle.C) / 3f;
            if (triangle.A.Z == triangle.B.Z && triangle.B.Z == triangle.C.Z)
            {
                var row = (int)(triangle.A.Z / 144f);
                var column = (int)MathF.Floor(centroid.X / 144f);
                if (IsOpen(column, row - 1) && IsOpen(column, row))
                {
                    problems.Add(Key(triangle));
                }
            }
            else if (triangle.A.X == triangle.B.X && triangle.B.X == triangle.C.X)
            {
                var column = (int)(triangle.A.X / 144f);
                var row = (int)MathF.Floor(centroid.Z / 144f);
                if (IsOpen(column - 1, row) && IsOpen(column, row))
                {
                    problems.Add(Key(triangle));
                }
            }
        }

        return problems;
    }
}
