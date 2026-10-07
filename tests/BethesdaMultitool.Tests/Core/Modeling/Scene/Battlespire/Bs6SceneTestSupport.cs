using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>Independent source fixtures and reader plumbing for scene acceptance.</summary>
internal static class Bs6SceneTestSupport
{
    /// <summary>
    ///     The signed volume det[p1 - p0, p2 - p0, p3 - p0] of <see cref="ChiralMesh" />'s native points:
    ///     512 x -1,024 x 256. Every proper map keeps it; every mirror image negates it.
    /// </summary>
    public const double ChiralSignedVolume = 512.0 * -1024.0 * 256.0;

    /// <summary>A textured four-point model with the Battlespire ten-byte plane header.</summary>
    public static byte[] Mesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 10);
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.BattlespireKey("wall"),
            [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)], (0, -256, 0));
        return mesh.Build();
    }

    /// <summary>
    ///     A CHIRAL tetrahedron with the Battlespire ten-byte plane header: native points (0, 0, 0), (512, 0, 0),
    ///     (0, -1024, 0) and (0, 0, 256), whose six edge lengths all differ, so no isometry but the identity maps the
    ///     labeled points onto themselves and a mirror image of the placed points can never pass for the truth. Each
    ///     face lists its corners counter-clockwise about its outward authored normal (native frame), the order retail
    ///     planes keep. Its signed volume is <see cref="ChiralSignedVolume" />.
    /// </summary>
    public static byte[] ChiralMesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 10);
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(512, 0, 0);
        mesh.AddPoint(0, -1024, 0);
        mesh.AddPoint(0, 0, 256);
        var key = XnGineTestTextureBuilder.BattlespireKey("wall");
        mesh.AddPlane(key, [(0, 0, 0), (1, 1024, 0), (2, 0, 1024)], (0, 0, -256));
        mesh.AddPlane(key, [(0, 0, 0), (3, 1024, 0), (1, 0, 1024)], (0, 256, 0));
        mesh.AddPlane(key, [(0, 0, 0), (2, 1024, 0), (3, 0, 1024)], (-256, 0, 0));
        mesh.AddPlane(key, [(1, 0, 0), (3, 1024, 0), (2, 0, 1024)], (112, -56, 223));
        return mesh.Build();
    }

    /// <summary>A raw 2 by 2 BSI with an authored six-bit palette.</summary>
    public static byte[] Sprite()
    {
        return XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(2, 2,
            [[0, 1, 2, 3]], Enumerable.Range(0, 768).Select(static n => (byte)(n % 64)).ToArray(),
            new byte[256], null));
    }

    /// <summary>
    ///     Pins a flat sprite quad's texture layout, the one all three XnGine engines draw (RE-28, verified: FALL.EXE and
    ///     GAME.EXE read and emulated, RG.EXE's u read in RG-F1): the texture origin is the (-X, top) corner, u runs along
    ///     +X (the camera's right) and v down the quad, so the vertices (top-left, top-right, bottom-right, bottom-left)
    ///     carry UV (0, 0), (1, 0), (1, 1) and (0, 1), and the triangles [0, 3, 2, 0, 2, 1] are both wound
    ///     counter-clockwise seen from +Z (cross product along +Z, the readable side). No static flat is mirrored in any of
    ///     the three engines. A horizontally mirrored sprite (u along -X) and the opposite winding fail these checks, and
    ///     both controls are run here on the same quad to show that they do.
    /// </summary>
    /// <param name="primitive">The sprite quad.</param>
    public static void FlatQuadLayout(ScenePrimitive primitive)
    {
        var vertices = primitive.Vertices;
        Assert.Equal(4, vertices.Count);
        Assert.All(vertices, static vertex => Assert.Equal(0f, vertex.Position.Z));
        Assert.True(vertices[0].Position.X < vertices[1].Position.X && vertices[0].Position.Y > vertices[3].Position.Y,
            "vertex 0 must be the (-X, top) corner");
        Assert.Equal(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) },
            vertices.Select(static vertex => vertex.TexCoord));
        Assert.Equal(new[] { 0, 3, 2, 0, 2, 1 }, primitive.Indices);
        Assert.True(TextureRunsAlongTheQuad(vertices), "u must run along +X and v down the quad");
        Assert.Equal(2, FrontFacingTriangles(vertices, primitive.Indices));

        var mirrored = vertices
            .Select(static vertex => vertex with { TexCoord = new Vector2(1 - vertex.TexCoord.X, vertex.TexCoord.Y) })
            .ToArray();
        Assert.False(TextureRunsAlongTheQuad(mirrored), "the control: a horizontally mirrored sprite must fail");
        Assert.Equal(0, FrontFacingTriangles(vertices, new[] { 0, 2, 3, 0, 1, 2 }));
    }

    /// <summary>Reads one level with explicit in-memory companions and disposes its per-read cache.</summary>
    public static ModelDocument Read(byte[] bytes, IReadOnlyDictionary<string, byte[]>? companions = null,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        ModelCompanionResolver? resolver = null, CancellationToken cancellationToken = default)
    {
        var source = new InMemoryAssetSource("scene-level");
        foreach (var pair in companions ?? new Dictionary<string, byte[]>())
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add("LEVEL.BS6", bytes));
        using var stream = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: resolver, purpose: purpose);
            var result = new Bs6SceneModelReader(codec ?? XnGineTextureCodec.Instance).Read(item, context,
                cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result.Document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Checks all matrix components against an independent column-major-action oracle array.</summary>
    public static void MatrixMatches(Matrix4x4 actual, IReadOnlyList<double> columnRows, double tolerance = 0.000001)
    {
        Assert.Equal(16, columnRows.Count);
        var lanes = ColumnRows(actual);
        for (var i = 0; i < lanes.Length; i++)
        {
            Assert.True(Math.Abs(lanes[i] - columnRows[i]) <= tolerance,
                $"matrix lane {i}: actual {lanes[i]:R}, oracle {columnRows[i]:R}");
        }
    }

    /// <summary>The largest lane difference between a matrix and a column-vector oracle array (a control's distance).</summary>
    public static double MaxLaneDifference(Matrix4x4 actual, IReadOnlyList<double> columnRows)
    {
        Assert.Equal(16, columnRows.Count);
        return ColumnRows(actual).Zip(columnRows, static (a, b) => Math.Abs(a - b)).Max();
    }

    /// <summary>Transposes the row-vector matrix into the oracle's column-vector rows.</summary>
    public static double[] ColumnRows(Matrix4x4 value)
    {
        return [value.M11, value.M21, value.M31, value.M41, value.M12, value.M22, value.M32, value.M42,
            value.M13, value.M23, value.M33, value.M43, value.M14, value.M24, value.M34, value.M44];
    }

    /// <summary>
    ///     The determinant of a matrix's linear (3 by 3) part in double precision: +1 for a proper placement, -1 for one
    ///     that carries a reflection (a row-vector matrix and its column-vector transpose share it).
    /// </summary>
    public static double LinearDeterminant(Matrix4x4 value)
    {
        return (double)value.M11 * ((double)value.M22 * value.M33 - (double)value.M23 * value.M32) -
               (double)value.M12 * ((double)value.M21 * value.M33 - (double)value.M23 * value.M31) +
               (double)value.M13 * ((double)value.M21 * value.M32 - (double)value.M22 * value.M31);
    }

    /// <summary>
    ///     The signed volume det[p1 - p0, p2 - p0, p3 - p0] of four points in double precision: a proper map keeps it, a
    ///     mirror image negates it.
    /// </summary>
    public static double SignedVolume(IReadOnlyList<Vector3> points)
    {
        Assert.Equal(4, points.Count);
        double ax = points[1].X - (double)points[0].X, ay = points[1].Y - (double)points[0].Y,
            az = points[1].Z - (double)points[0].Z;
        double bx = points[2].X - (double)points[0].X, by = points[2].Y - (double)points[0].Y,
            bz = points[2].Z - (double)points[0].Z;
        double cx = points[3].X - (double)points[0].X, cy = points[3].Y - (double)points[0].Y,
            cz = points[3].Z - (double)points[0].Z;
        return ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx);
    }

    /// <summary>
    ///     Where one placement puts every source point of its mesh in the scene document: each vertex of the placed mesh
    ///     carried through its node and the placement root, filed under the source point its primitive's point indices
    ///     name; every vertex of one point must land within 0.001 of the others, and every point must be reached.
    /// </summary>
    /// <param name="document">The composed scene.</param>
    /// <param name="identity">The placement root's name (<c>object:&lt;k&gt;</c>).</param>
    /// <param name="pointCount">The mesh's source point count.</param>
    /// <returns>The scene position of each source point, by point index.</returns>
    public static Vector3[] PlacedPoints(ModelDocument document, string identity, int pointCount)
    {
        var root = Assert.Single(document.Nodes, node => node.Name == identity);
        var child = document.Nodes[Assert.Single(root.Children)];
        Assert.NotNull(child.MeshIndex);
        var transform = child.LocalTransform * root.LocalTransform;
        var placed = new Vector3?[pointCount];
        foreach (var primitive in document.Meshes[child.MeshIndex.Value].Primitives)
        {
            Assert.NotNull(primitive.PointIndices);
            var points = primitive.PointIndices.Values;
            for (var vertex = 0; vertex < primitive.Vertices.Count; vertex++)
            {
                var position = Vector3.Transform(primitive.Vertices[vertex].Position, transform);
                var point = points[vertex];
                if (placed[point] is { } earlier)
                {
                    Assert.True(Vector3.Distance(earlier, position) <= 0.001f,
                        $"{identity}: point {point} lands at both {earlier} and {position}");
                }

                placed[point] = position;
            }
        }

        Assert.All(placed, static position => Assert.NotNull(position));
        return placed.Select(static position => position.GetValueOrDefault()).ToArray();
    }

    /// <summary>
    ///     Counts one placement's triangles, carried into the scene document, whose geometric normal
    ///     (v1 - v0) x (v2 - v0) points away from a point inside the (convex) mesh. With every face stored
    ///     counter-clockwise about its outward normal, a proper chain that keeps the stored order keeps every triangle
    ///     outward, and a mirror image in stored order turns every one inward.
    /// </summary>
    /// <param name="document">The composed scene.</param>
    /// <param name="identity">The placement root's name (<c>object:&lt;k&gt;</c>).</param>
    /// <param name="inside">A scene point strictly inside the placed mesh.</param>
    /// <returns>The outward triangles and all triangles.</returns>
    public static (int Outward, int Triangles) OutwardTriangles(ModelDocument document, string identity,
        Vector3 inside)
    {
        var root = Assert.Single(document.Nodes, node => node.Name == identity);
        var child = document.Nodes[Assert.Single(root.Children)];
        Assert.NotNull(child.MeshIndex);
        var transform = child.LocalTransform * root.LocalTransform;
        var outward = 0;
        var triangles = 0;
        foreach (var primitive in document.Meshes[child.MeshIndex.Value].Primitives)
        {
            for (var i = 0; i + 2 < primitive.Indices.Count; i += 3)
            {
                var a = Vector3.Transform(primitive.Vertices[primitive.Indices[i]].Position, transform);
                var b = Vector3.Transform(primitive.Vertices[primitive.Indices[i + 1]].Position, transform);
                var c = Vector3.Transform(primitive.Vertices[primitive.Indices[i + 2]].Position, transform);
                var normal = Vector3.Cross(b - a, c - a);
                outward += Vector3.Dot(normal, (a + b + c) / 3f - inside) > 0f ? 1 : 0;
                triangles++;
            }
        }

        return (outward, triangles);
    }

    /// <summary>
    ///     Whether u grows with +X and v grows downward (with -Y) between every pair of a quad's vertices, and each does
    ///     somewhere: true for the engines' layout, false for a horizontally or vertically mirrored one.
    /// </summary>
    private static bool TextureRunsAlongTheQuad(IReadOnlyList<SceneVertex> vertices)
    {
        var alongX = false;
        var down = false;
        foreach (var from in vertices)
        {
            foreach (var to in vertices)
            {
                var du = to.TexCoord.X - from.TexCoord.X;
                var dx = to.Position.X - from.Position.X;
                var dv = to.TexCoord.Y - from.TexCoord.Y;
                var dy = to.Position.Y - from.Position.Y;
                if (du * dx < 0f || dv * dy > 0f)
                {
                    return false;
                }

                alongX |= du * dx > 0f;
                down |= dv * dy < 0f;
            }
        }

        return alongX && down;
    }

    /// <summary>The triangles whose right-hand cross product (b - a) x (c - a) points along +Z.</summary>
    private static int FrontFacingTriangles(IReadOnlyList<SceneVertex> vertices, IReadOnlyList<int> indices)
    {
        var front = 0;
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            var a = vertices[indices[i]].Position;
            var b = vertices[indices[i + 1]].Position;
            var c = vertices[indices[i + 2]].Position;
            front += Vector3.Cross(b - a, c - a).Z > 0f ? 1 : 0;
        }

        return front;
    }
}
