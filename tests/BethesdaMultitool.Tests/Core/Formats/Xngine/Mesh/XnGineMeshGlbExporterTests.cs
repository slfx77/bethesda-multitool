using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;

/// <summary>
///     GLB export round-trips: primitives per texture, materials, embedded images and the frame map.
///     <para>
///         ⚑ The frame is the half turn about X: FALL.EXE, GAME.EXE and RG.EXE display their native frame (+X right,
///         +Y down, +Z into the screen) right-handed (RE-26, RE-27, RG-C1, 2026-10-06), so a native point (x, y, z)
///         must reach glTF at (x, -y, -z) / 256 with the stored corner order kept. Every expected value below is that
///         arithmetic done by hand on the fixture. ⚠ The chirality controls use a CHIRAL fixture (four points not in
///         any mirror-symmetric arrangement); a fixture symmetric under z to -z, like a flat quad, cannot tell a
///         mirror image from the truth, and a winding-against-normal check cannot either, because a mirror that
///         also reverses every triangle passes it.
///     </para>
/// </summary>
public class XnGineMeshGlbExporterTests
{
    /// <summary>
    ///     A chiral record: origin O, A one world unit along +X, B two units UP (native -Y) and C three units along
    ///     native +Z, as two three-corner planes (O, A, B) and (O, B, C). Each plane's stored order runs
    ///     counter-clockwise about its stored normal (the retail relation, 265,535 of 265,548 Battlespire planes):
    ///     (A - O) x (B - O) = (0, 0, -131,072) and the normal is (0, 0, -256); (B - O) x (C - O) = (-393,216, 0, 0)
    ///     and the normal is (-256, 0, 0).
    /// </summary>
    private static XnGineTriangleMesh Chiral()
    {
        var bytes = XnGineMeshFixture.Build("v2.7",
            [(0, 0, 0), (256, 0, 0), (0, -512, 0), (0, 0, 768)],
            [
                new XnGineMeshFixture.Plane(XnGineMeshFixture.Texture(24, 0), [(0, 0, 0), (1, 0, 0), (2, 0, 0)],
                    (0, 0, -256)),
                new XnGineMeshFixture.Plane(XnGineMeshFixture.Texture(24, 0), [(0, 0, 0), (2, 0, 0), (3, 0, 0)],
                    (-256, 0, 0))
            ]);
        return XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 44005));
    }

    private static (Vector3 A, Vector3 B, Vector3 C)[] Triangles(MeshPrimitive primitive)
    {
        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        return primitive.GetTriangleIndices().Select(t => (positions[t.A], positions[t.B], positions[t.C])).ToArray();
    }

    private static float Determinant(Vector3 a, Vector3 b, Vector3 c)
    {
        return Vector3.Dot(Vector3.Cross(a, b), c);
    }

    [Fact]
    public void Write_ProducesOnePrimitivePerTexture_WithNamedMaterials()
    {
        var bytes = XnGineMeshFixture.Build("v2.7",
            [(0, 0, 0), (256, 0, 0), (256, 0, 256), (0, 0, 256)],
            [
                new XnGineMeshFixture.Plane(XnGineMeshFixture.Texture(24, 0), [(0, 0, 0), (1, 0, 0), (2, 0, 0)],
                    (0, -256, 0)),
                new XnGineMeshFixture.Plane(XnGineMeshFixture.Texture(321, 4), [(0, 0, 0), (2, 0, 0), (3, 0, 0)],
                    (0, -256, 0))
            ]);
        var mesh = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(bytes, 44005));

        var glb = XnGineMeshGlbExporter.WriteToBytes(mesh);
        var model = ModelRoot.ParseGLB(glb);

        var logicalMesh = Assert.Single(model.LogicalMeshes);
        Assert.Equal("mesh_44005", logicalMesh.Name);
        Assert.Equal(2, logicalMesh.Primitives.Count);
        Assert.Equal(["TEXTURE.024#0", "TEXTURE.321#4"], logicalMesh.Primitives.Select(p => p.Material.Name));
        Assert.All(logicalMesh.Primitives, p => Assert.Single(p.GetTriangleIndices()));
        Assert.All(logicalMesh.Primitives, p => Assert.True(p.Material.DoubleSided));
        Assert.Empty(model.LogicalImages);
    }

    [Fact]
    public void Write_TurnsHalfAboutX_AndNormalisesUvsByTheTextureSize()
    {
        var mesh = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(XnGineMeshFixture.Quad(), 5000));
        var png = PngWriter.EncodeRgba(new byte[32 * 32 * 4], 32, 32);

        var glb = XnGineMeshGlbExporter.WriteToBytes(mesh, (_, _) => new XnGineTexturePng(png, 32, 32));
        var model = ModelRoot.ParseGLB(glb);

        var primitive = Assert.Single(Assert.Single(model.LogicalMeshes).Primitives);
        Assert.Single(model.LogicalImages);
        Assert.NotNull(primitive.Material.FindChannel("BaseColor")?.Texture);

        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        var uvs = primitive.GetVertexAccessor("TEXCOORD_0").AsVector2Array();
        Assert.Equal(4, positions.Count);

        // The native quad lies at Y = 0 with its normal pointing "up" in Y-down space (0, -1, 0). The half turn
        // sends the corner (256, 0, 256) native to (1, 0, -1) and the normal to +Y. The former Y flip wrote (1, 0, 1).
        Assert.Contains(positions, p => p == new Vector3(1, 0, -1));
        Assert.DoesNotContain(positions, p => p == new Vector3(1, 0, 1));
        var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
        Assert.All(normals, n => Assert.Equal(new Vector3(0, 1, 0), n));

        // 64 texels over a 32-pixel texture is UV 2.0.
        Assert.Contains(uvs, uv => uv == new Vector2(2, 2));
        Assert.Contains(uvs, uv => uv == new Vector2(0, 0));
    }

    [Fact]
    public void Write_KeepsTheGamesHandedness_NotItsMirrorImage()
    {
        // ⚑ THE chirality control. By hand: O (0, 0, 0) -> (0, 0, 0); A (256, 0, 0) -> (1, 0, 0); B (0, -512, 0)
        // -> (0, 2, 0); C (0, 0, 768) -> (0, 0, -3). The native triad (A - O, B - O, C - O) / 256 has determinant
        // 1 x (-2) x 3 = -6 and the exported one 1 x 2 x (-3) = -6: the same sign, so the map is proper. The former
        // Y flip wrote C at (0, 0, 3), determinant +6, the mirror image; it fails both assertions.
        var model = ModelRoot.ParseGLB(XnGineMeshGlbExporter.WriteToBytes(Chiral()));
        var positions = Assert.Single(Assert.Single(model.LogicalMeshes).Primitives)
            .GetVertexAccessor("POSITION").AsVector3Array();

        // Each exported point is found by the one axis it moves along, so the determinant below is computed from
        // the exported data, not from the expectations.
        var distinct = positions.Distinct().ToList();
        Assert.Equal(4, distinct.Count);
        var origin = Assert.Single(distinct, p => p == Vector3.Zero);
        var a = Assert.Single(distinct, p => MathF.Abs(p.X) > 0.5f);
        var b = Assert.Single(distinct, p => MathF.Abs(p.Y) > 0.5f);
        var c = Assert.Single(distinct, p => MathF.Abs(p.Z) > 0.5f);
        Assert.Equal(new Vector3(1, 0, 0), a);
        Assert.Equal(new Vector3(0, 2, 0), b);
        Assert.Equal(new Vector3(0, 0, -3), c);

        const float native = 1 * -2 * 3;
        Assert.Equal(MathF.Sign(native), MathF.Sign(Determinant(a - origin, b - origin, c - origin)));
    }

    [Fact]
    public void Write_KeepsTheStoredCornerOrder_SoEachTriangleFacesItsNormal()
    {
        // The half turn is a rotation, so the stored order is written as it is: plane (O, A, B) goes out as
        // ((0, 0, 0), (1, 0, 0), (0, 2, 0)), and the former exchange of the second and third corner, ((0, 0, 0),
        // (0, 2, 0), (1, 0, 0)), is rejected. ⚠ The facing check below is a CONSISTENCY check only: it holds here
        // ((1, 0, 0) x (0, 2, 0) = (0, 0, 2) against the normal (0, 0, 1)), and it held for the former mirror too,
        // which reversed every triangle along with the geometry.
        var primitive = Assert.Single(Assert.Single(ModelRoot.ParseGLB(XnGineMeshGlbExporter.WriteToBytes(Chiral()))
            .LogicalMeshes).Primitives);
        var triangles = Triangles(primitive);

        Assert.Equal(2, triangles.Length);
        Assert.Equal((new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 2, 0)), triangles[0]);
        Assert.Equal((new Vector3(0, 0, 0), new Vector3(0, 2, 0), new Vector3(0, 0, -3)), triangles[1]);

        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
        foreach (var (a, b, c) in primitive.GetTriangleIndices())
        {
            var facing = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            Assert.True(Vector3.Dot(facing, normals[a]) > 0, $"triangle ({a}, {b}, {c}) faces away from its normal");
        }
    }

    [Fact]
    public void WriteScene_ConjugatesThePlacementByTheHalfTurn()
    {
        // A native placement: Ry(-90 degrees), which FALL.EXE and GAME.EXE build for a stored yaw of 512 and which
        // turns native +X onto native +Z, then a translation of (3, -5, 7) (5 units up). The mesh point A (1, 0, 0)
        // lands natively at (0, 0, 1) + (3, -5, 7) = (3, -5, 8), and the half turn writes it at (3, 5, -8). The
        // former F*M*F conjugation wrote (3, 5, 8).
        var placement = Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(3, -5, 7);
        var glb = XnGineMeshGlbExporter.WriteSceneToBytes("SCENE", [new XnGineMeshInstance(Chiral(), placement, "a")]);
        var model = ModelRoot.ParseGLB(glb);

        var node = Assert.Single(model.LogicalNodes, n => n.Mesh is not null);
        var world = node.WorldMatrix;
        var positions = Assert.Single(node.Mesh!.Primitives).GetVertexAccessor("POSITION").AsVector3Array();
        var exportedA = positions.Single(p => p == new Vector3(1, 0, 0));

        var placedA = Vector3.Transform(exportedA, world);
        Assert.Equal(3f, placedA.X, 4);
        Assert.Equal(5f, placedA.Y, 4);
        Assert.Equal(-8f, placedA.Z, 4);

        // A proper placement stays proper: the conjugation keeps the determinant.
        Assert.Equal(1f, world.GetDeterminant(), 4);
    }

    [Fact]
    public void WriteScene_ArenaFrameKeepsTheYFlipItWasBuiltFor()
    {
        // Arena's voxel levels are not XnGine meshes: ArenaSceneAssembler builds each face in its compass frame (+X
        // east, +Z south, +Y up) and stores it with Y negated and its corner order kept, so the export negates Y again
        // and keeps the order. By hand: the quad corner (256, 0, 256) native goes out at (1, 0, 1) and the translation
        // (3, -5, 7) at (3, 5, 7). The decomposer's corner test starts the quad at its second point, so its first
        // triangle is (256, 0, 0), (256, 0, 256), (0, 0, 256), and it goes out Y-flipped in that order.
        // UPDATED 2026-10-07: this test pinned the second and third corner exchanged ((1, 0, 0), (0, 0, 1), (1, 0, 1)),
        // which on a real Arena assembly fronted every exported triangle away from its own normal
        // (ArenaDisplayFrameTests.GlbExport_PutsColumn0EastAndFrontsEveryFaceTowardTheOpenSide). Positions and the
        // translation are unchanged.
        var mesh = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(XnGineMeshFixture.Quad(), 5000));
        var glb = XnGineMeshGlbExporter.WriteSceneToBytes(
            "ARENA", [new XnGineMeshInstance(mesh, Matrix4x4.CreateTranslation(3, -5, 7), "level")], null,
            XnGineGlbFrame.ArenaYFlip);
        var model = ModelRoot.ParseGLB(glb);

        var node = Assert.Single(model.LogicalNodes, n => n.Mesh is not null);
        var primitive = Assert.Single(node.Mesh!.Primitives);
        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        Assert.Contains(positions, p => p == new Vector3(1, 0, 1));
        Assert.DoesNotContain(positions, p => p == new Vector3(1, 0, -1));
        Assert.Equal(new Vector3(3, 5, 7), node.WorldMatrix.Translation);
        Assert.Equal((new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1)), Triangles(primitive)[0]);
    }

    [Fact]
    public void Write_CreatesTheOutputDirectory()
    {
        var mesh = XnGineMeshDecomposer.Decompose(XnGineMesh.Parse(XnGineMeshFixture.Quad(), 7));
        var directory = Path.Combine(Path.GetTempPath(), "bmt-glb-" + Guid.NewGuid().ToString("N"), "nested");
        var path = Path.Combine(directory, "7.glb");
        try
        {
            XnGineMeshGlbExporter.Write(mesh, path);
            Assert.True(File.Exists(path));
            Assert.Equal("mesh_7", Assert.Single(ModelRoot.Load(path).LogicalMeshes).Name);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, true);
        }
    }
}