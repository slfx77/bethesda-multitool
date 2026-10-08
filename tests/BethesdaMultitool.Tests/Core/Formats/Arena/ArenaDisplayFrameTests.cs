using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The two places BMT displays a legacy Arena level, on one asymmetric synthetic level: a 3 x 2 map whose only wall is
///     the voxel at column 0, row 0. A.EXE puts column 0 on the EAST edge and row 0 on the NORTH edge and draws its 3D view
///     proper, east on the right when facing north (<c>docs/formats/arena-orientation-20261007.md</c>), so the wall stands
///     at the north-east corner, and every face must front the open side: floors up, ceilings down, the wall's faces away
///     from the solid.
///     <para>
///         <see cref="GlbExport_PutsColumn0EastAndFrontsEveryFaceTowardTheOpenSide" /> follows <c>classic level export</c>
///         (<c>ArenaLevelCommandSupport.Export</c>: <see cref="ArenaSceneAssembler" />, then
///         <see cref="XnGineMeshGlbExporter" /> with <see cref="XnGineGlbFrame.ArenaYFlip" />). The two preview tests follow
///         the Explore Assets 3D pane: <see cref="ClassicLevelPreviewSource.TryLoad" /> on real .MIF bytes, which returns the
///         scene the viewer is handed. All three fail on the code before 2026-10-07, which fronted every GLB triangle away
///         from its own normal and showed the level in the pane as its mirror image with every face turned to the solid.
///     </para>
/// </summary>
public sealed class ArenaDisplayFrameTests
{
    private const int Width = 3;
    private const int Depth = 2;

    /// <summary>A wall voxel (high byte equal to low byte): what the "AAB" vector's first two bytes decode to.</summary>
    private const ushort WallVoxel = 0x4141;

    private const float Tolerance = 1e-4f;

    /// <summary>
    ///     The GLB: in glTF's +X east, +Y up, +Z south frame the wall spans X 2..3 (column 0 on the east edge, the level's
    ///     greatest X) and Z 0..1 (row 0 on the north edge). Those positions did not change. Each of the 28 triangles (an
    ///     interior level: five floors, five ceilings and the wall's four sides) must face its own normal and front the open
    ///     side. Before the fix none did, because the export exchanged the second and third corner of faces the assembly had
    ///     already stored in reflected order: this fails at <c>Assert.Equal(28, agreeing)</c> with 0.
    /// </summary>
    [Fact]
    public void GlbExport_PutsColumn0EastAndFrontsEveryFaceTowardTheOpenSide()
    {
        var textures = BareTextures();
        var height = textures.Ceiling.Scale;
        var map1 = new ushort[Width * Depth];
        map1[0] = WallVoxel;
        var assembly = ArenaSceneAssembler.Assemble(
            new ArenaLevelPlanes(Width, Depth, [], map1, []), textures, ArenaMapKind.Interior, "TESTMAP");

        var triangles = GlbTriangles(
            XnGineMeshGlbExporter.WriteSceneToBytes("TESTMAP", assembly.Instances, null, XnGineGlbFrame.ArenaYFlip));

        Assert.Equal(28, triangles.Count);
        var wall = triangles.Where(t => !IsFlat(t, Vector3.UnitY)).SelectMany(Corners).ToList();
        Assert.Equal(8 * 3, wall.Count);
        Assert.Equal(2f, wall.Min(p => p.X), 4);
        Assert.Equal(3f, wall.Max(p => p.X), 4);
        Assert.Equal(0f, wall.Min(p => p.Z), 4);
        Assert.Equal(1f, wall.Max(p => p.Z), 4);
        var all = triangles.SelectMany(Corners).ToList();
        Assert.Equal(0f, all.Min(p => p.X), 4);
        Assert.Equal(3f, all.Max(p => p.X), 4);
        Assert.Equal(2f, all.Max(p => p.Z), 4);

        var wallCenter = new Vector3(2.5f, height / 2f, 0.5f);
        var agreeing = triangles.Count(t => Vector3.Dot(Facing(t), t.Normal) > 0);
        var fronting = triangles.Count(t => Vector3.Dot(Facing(t), OpenSide(t, Vector3.UnitY, height, wallCenter)) > 0);
        Assert.Equal(28, agreeing);
        Assert.Equal(28, fronting);
    }

    /// <summary>
    ///     The Explore Assets 3D pane. Its camera is right-handed and Z-up (<c>BethesdaSceneViewerCamera.GetFrame</c>:
    ///     <c>Matrix4x4.CreateLookAt(position, target, Vector3.UnitZ)</c>, <c>CreatePerspectiveFieldOfView</c>, then
    ///     <see cref="CameraState.ReverseZ" />), so screen right is forward x up; its single-sided materials cull back faces
    ///     with a counter-clockwise front (<c>ReferencePipelineRecipe12</c>), the side the right-hand corner normal points
    ///     to. East and north are read off the level, not assumed: the wall rises along +Z, the map runs three voxels
    ///     east-west and two north-south, and the wall marks the north-east corner. Facing north, the wall must be drawn
    ///     right of the level's center, and all 20 triangles (a city level: five floors, the wall's four sides and its top)
    ///     must face their normals and front the open side. Before the fix the pane was mirrored: this fails at the screen-x
    ///     assertion (the wall drawn left of center), and 0 of 20 triangles fronted the open side.
    /// </summary>
    [Fact]
    public void Preview_DrawsEastOnTheRightFacingNorth_AndFrontsEveryFaceTowardTheOpenSide()
    {
        var triangles = ViewerTriangles(Preview());

        Assert.Equal(20, triangles.Count);
        var all = triangles.SelectMany(Corners).ToList();
        var min = all.Aggregate((p, q) => Vector3.Min(p, q));
        var max = all.Aggregate((p, q) => Vector3.Max(p, q));
        var size = max - min;

        // Up is the camera's +Z: the floor lies at the bottom and the wall's top is the highest geometry.
        Assert.Equal(0f, min.Z, 4);
        var height = max.Z;
        Assert.True(height > 0f, "the wall does not rise along +Z");
        var top = all.Where(p => MathF.Abs(p.Z - height) < Tolerance).Distinct().ToList();
        Assert.Equal(4, top.Count);
        var marker = top.Aggregate(Vector3.Zero, (sum, p) => sum + p) / top.Count;

        // The two horizontal extents are the map's Width (east-west) and Depth (north-south); the wall gives each a sign.
        var eastWest = MathF.Abs(size.X - Width) < Tolerance ? Vector3.UnitX : Vector3.UnitY;
        var northSouth = eastWest == Vector3.UnitX ? Vector3.UnitY : Vector3.UnitX;
        Assert.Equal(3f, Vector3.Dot(size, eastWest), 4);
        Assert.Equal(2f, Vector3.Dot(size, northSouth), 4);
        var center = (min + max) / 2f;
        var east = MathF.Sign(Vector3.Dot(marker - center, eastWest)) * eastWest;
        var north = MathF.Sign(Vector3.Dot(marker - center, northSouth)) * northSouth;
        Assert.NotEqual(Vector3.Zero, east);
        Assert.NotEqual(Vector3.Zero, north);

        // Facing north from south of the level, level with its middle, through the pane camera's own calls.
        var target = new Vector3(center.X, center.Y, height / 2f);
        var view = Matrix4x4.CreateLookAt(target - north * 20f, target, Vector3.UnitZ);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3f, 1f, 0.1f, 100f) * CameraState.ReverseZ;
        var wallX = ScreenX(new Vector3(marker.X, marker.Y, height / 2f), view * projection);
        var centerX = ScreenX(target, view * projection);
        Assert.True(wallX > centerX, string.Create(CultureInfo.InvariantCulture,
            $"facing north the north-east wall is drawn at x {wallX:0.000}, left of the level's center at {centerX:0.000}"));

        var wallCenter = new Vector3(marker.X, marker.Y, height / 2f);
        var agreeing = triangles.Count(t => Vector3.Dot(Facing(t), t.Normal) > 0);
        var fronting = triangles.Count(t => Vector3.Dot(Facing(t), OpenSide(t, Vector3.UnitZ, height, wallCenter)) > 0);
        Assert.Equal(20, agreeing);
        Assert.Equal(20, fronting);
    }

    /// <summary>
    ///     The pane and <c>classic level export</c> show the same model: every pane triangle, carried into glTF by the NIF
    ///     export's own turn (<see cref="GltfCoordinateAdapter.ConvertPosition" />), is a triangle of the level's GLB with
    ///     its corners in the same cyclic order. Before the fix the pane was the GLB's mirror image and this fails at
    ///     <c>Assert.Equal(glb, pane)</c>.
    /// </summary>
    [Fact]
    public void Preview_ShowsTheSameModelAsTheGlbExport()
    {
        var map = ArenaMifFile.Parse(Mif(), "TESTMAP.MIF");
        var level = Assert.Single(map.Levels);
        Assert.Equal<ushort[]>([WallVoxel, 0, 0, 0, 0, 0], level.Map1);
        var assembly = ArenaSceneAssembler.Assemble(
            ArenaLevelPlanes.FromMifLevel(level), BareTextures(), ArenaLevelLibrary.KindOf(level), "TESTMAP");

        var glb = GlbTriangles(
                XnGineMeshGlbExporter.WriteSceneToBytes("TESTMAP", assembly.Instances, null, XnGineGlbFrame.ArenaYFlip))
            .Select(Key).Order(StringComparer.Ordinal).ToList();
        var pane = ViewerTriangles(Preview())
            .Select(t => Key(new Triangle(GltfCoordinateAdapter.ConvertPosition(t.A),
                GltfCoordinateAdapter.ConvertPosition(t.B), GltfCoordinateAdapter.ConvertPosition(t.C), t.Normal)))
            .Order(StringComparer.Ordinal).ToList();

        Assert.Equal(20, glb.Count);
        Assert.Equal(glb, pane);
    }

    /// <summary>
    ///     The test map as real .MIF bytes, chunked as <c>AssetLevel2DSourceArenaTests</c> builds its maps: an MHDR (one
    ///     level, entered on level 0, width at +21, depth at +23) and one LEVL holding a MAP1 chunk whose LZHUF stream is the
    ///     hand-derived "AAB" vector (<c>LzhufCodecTests</c>) declared two bytes long, so it decodes to the single word
    ///     0x4141 at column 0, row 0 and the parser leaves every other voxel 0 (air). There is no INFO chunk, so the level
    ///     is a city level: no ceiling, and the wall gets its top.
    /// </summary>
    private static byte[] Mif()
    {
        var header = new byte[ArenaMifFile.HeaderPayloadSize];
        header[19] = 1;
        header[21] = Width;
        header[23] = Depth;

        byte[] plane = [2, 0, 0xE6, 0xE2, 0xF3, 0x80];
        var bytes = Chunk("MHDR", header);
        bytes.AddRange(Chunk("LEVL", Chunk("MAP1", plane)));
        return [.. bytes];
    }

    private static List<byte> Chunk(string tag, IEnumerable<byte> payload)
    {
        var body = payload.ToList();
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(tag))
        {
            (byte)(body.Count & 0xFF),
            (byte)((body.Count >> 8) & 0xFF)
        };
        bytes.AddRange(body);
        return bytes;
    }

    /// <summary>The empty index the pane assembles with when it finds no install (<c>ArenaLevelPreview.Assemble</c>).</summary>
    private static ArenaInfVoxelTextures BareTextures()
    {
        return ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(string.Empty, "NONE.INF"));
    }

    /// <summary>
    ///     Opens the map the way Explore does and returns the scene the 3D pane is handed. The opened source is an empty
    ///     directory, so the pane finds no install and assembles the level untextured, as <see cref="BareTextures" /> does.
    /// </summary>
    private static BethesdaViewerScene Preview()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-arena-frame-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Assert.Null(ArenaLevelLibrary.FindDataRootNear(directory));
            var fileSystem = new MemoryGameFileSystem("fixture", ("TESTMAP.MIF", Mif()));
            using var session = new AssetBrowseSession(
                fileSystem, "fixture", directory, AssetTreeBuilder.Build(fileSystem, "fixture"));
            var node = Assert.Single(session.Root.Children, n => n.Name == "TESTMAP.MIF");
            Assert.True(ClassicLevelPreviewSource.CanPreview(session, node));

            var scene = ClassicLevelPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);
            Assert.NotNull(scene);
            return scene;
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static List<Triangle> GlbTriangles(byte[] glb)
    {
        var triangles = new List<Triangle>();
        foreach (var node in ModelRoot.ParseGLB(glb).LogicalNodes.Where(n => n.Mesh is not null))
        {
            var world = node.WorldMatrix;
            foreach (var primitive in node.Mesh!.Primitives)
            {
                var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
                foreach (var (a, b, c) in primitive.GetTriangleIndices())
                {
                    triangles.Add(new Triangle(Vector3.Transform(positions[a], world),
                        Vector3.Transform(positions[b], world), Vector3.Transform(positions[c], world),
                        Vector3.TransformNormal(normals[a], world)));
                }
            }
        }

        return triangles;
    }

    private static List<Triangle> ViewerTriangles(BethesdaViewerScene scene)
    {
        var triangles = new List<Triangle>();
        foreach (var part in scene.MeshParts)
        {
            var world = part.NodeIndex is { } index ? scene.Nodes[index].WorldTransform : Matrix4x4.Identity;
            var submesh = part.Submesh;
            var normals = submesh.Normals;
            Assert.NotNull(normals);
            for (var i = 0; i + 2 < submesh.Triangles.Length; i += 3)
            {
                var a = submesh.Triangles[i];
                var b = submesh.Triangles[i + 1];
                var c = submesh.Triangles[i + 2];
                triangles.Add(new Triangle(Vector3.Transform(Point(submesh.Positions, a), world),
                    Vector3.Transform(Point(submesh.Positions, b), world),
                    Vector3.Transform(Point(submesh.Positions, c), world),
                    Vector3.TransformNormal(Point(normals, a), world)));
            }
        }

        return triangles;
    }

    private static Vector3 Point(float[] values, int vertex)
    {
        return new Vector3(values[vertex * 3], values[vertex * 3 + 1], values[vertex * 3 + 2]);
    }

    private static IEnumerable<Vector3> Corners(Triangle triangle)
    {
        return [triangle.A, triangle.B, triangle.C];
    }

    /// <summary>The right-hand normal of the corner order: the drawn front in glTF and in the pane.</summary>
    private static Vector3 Facing(Triangle triangle)
    {
        return Vector3.Cross(triangle.B - triangle.A, triangle.C - triangle.A);
    }

    private static bool IsFlat(Triangle triangle, Vector3 up)
    {
        return MathF.Abs(Vector3.Dot(triangle.A - triangle.B, up)) < Tolerance
               && MathF.Abs(Vector3.Dot(triangle.A - triangle.C, up)) < Tolerance;
    }

    /// <summary>
    ///     Where a triangle must front: a floor (flat at height 0) up, a ceiling (flat at the wall's height, outside the
    ///     wall's cell) down, and a face of the wall (a side or its top) away from the wall's center.
    /// </summary>
    private static Vector3 OpenSide(Triangle triangle, Vector3 up, float height, Vector3 wallCenter)
    {
        var level = Vector3.Dot(triangle.A, up);
        if (IsFlat(triangle, up) && MathF.Abs(level) < Tolerance)
        {
            return up;
        }

        var offset = (triangle.A + triangle.B + triangle.C) / 3f - wallCenter;
        var across = offset - Vector3.Dot(offset, up) * up;
        var insideWallCell = MathF.Abs(across.X) < 0.5f && MathF.Abs(across.Y) < 0.5f && MathF.Abs(across.Z) < 0.5f;
        if (IsFlat(triangle, up) && MathF.Abs(level - height) < Tolerance && !insideWallCell)
        {
            return -up;
        }

        return offset;
    }

    private static float ScreenX(Vector3 point, Matrix4x4 viewProjection)
    {
        var clip = Vector4.Transform(new Vector4(point, 1f), viewProjection);
        return clip.X / clip.W;
    }

    /// <summary>
    ///     A triangle as text, its corners rounded and rotated so the smallest leads: the cyclic order (the winding) is kept
    ///     and the starting corner does not matter.
    /// </summary>
    private static string Key(Triangle triangle)
    {
        string[] corners = [Rounded(triangle.A), Rounded(triangle.B), Rounded(triangle.C)];
        var start = 0;
        for (var i = 1; i < corners.Length; i++)
        {
            if (string.CompareOrdinal(corners[i], corners[start]) < 0)
            {
                start = i;
            }
        }

        return string.Join(" ", corners[start], corners[(start + 1) % 3], corners[(start + 2) % 3]);
    }

    private static string Rounded(Vector3 point)
    {
        // Adding +0 turns a rounded -0 into +0, so a corner reads the same from either side of zero.
        var x = MathF.Round(point.X, 3) + 0f;
        var y = MathF.Round(point.Y, 3) + 0f;
        var z = MathF.Round(point.Z, 3) + 0f;
        return string.Create(CultureInfo.InvariantCulture, $"({x:0.000}, {y:0.000}, {z:0.000})");
    }

    /// <summary>One triangle: its corners in drawn order and the normal written at its first corner.</summary>
    private readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal);
}
