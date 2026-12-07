using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Modeling.Runtime;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Runtime;

/// <summary>
///     Synthetic checks of <see cref="RuntimeMeshModelDocument" />, the document of a captured runtime mesh built from
///     the captured arrays: its shape and names, the turn from the engine's +Z up frame to +Y up, the orientation of
///     each triangle by its normals, a mesh without normals, normals with no direction, and the refusals. Expected
///     values are written out, never read back from the code.
/// </summary>
public sealed class RuntimeMeshModelDocumentTests
{
    private const float Tolerance = 1e-6f;

    /// <summary>
    ///     The document has one scene with one root node, which places the one mesh of one primitive, all named after
    ///     the mesh, and one untextured double-sided material. The four captured vertices and the two captured
    ///     triangles are all there. Neither units nor a source basis is declared, and the document passes the
    ///     validation the writers require.
    /// </summary>
    [Fact]
    public void Build_OneNodeMeshAndPrimitiveNamedAfterTheMesh()
    {
        var document = RuntimeMeshModelDocument.Build(Quad(), "0001F2A0_mesh_0003_Door", "capture item 0001F2A0");
        SceneValidation.Validate(document);

        Assert.Equal("bmt.runtime.mesh", document.SourceFormat);
        Assert.Equal("0001F2A0_mesh_0003_Door", document.Name);
        Assert.Equal("capture item 0001F2A0", document.SourceIdentity);
        Assert.Equal(0, document.DefaultSceneIndex);
        Assert.Equal([0], Assert.Single(document.Scenes).RootNodeIndices);

        var node = Assert.Single(document.Nodes);
        Assert.Equal("0001F2A0_mesh_0003_Door", node.Name);
        Assert.Equal(0, node.MeshIndex);
        Assert.Equal(Matrix4x4.Identity, node.LocalTransform);
        Assert.Empty(node.Children);

        var mesh = Assert.Single(document.Meshes);
        Assert.Equal("0001F2A0_mesh_0003_Door", mesh.Name);
        var primitive = Assert.Single(mesh.Primitives);
        Assert.Equal("0001F2A0_mesh_0003_Door", primitive.Name);
        Assert.Equal(0, primitive.MaterialIndex);
        Assert.Equal(4, primitive.Vertices.Count);
        Assert.Equal(6, primitive.Indices.Count);
        Assert.Equal(SceneNormalMode.Vertex, primitive.NormalMode);
        Assert.Null(primitive.Tangents);

        var material = Assert.Single(document.Materials);
        Assert.Equal("untextured", material.Name);
        Assert.True(material.DoubleSided);
        Assert.False(material.Unlit);
        Assert.Null(material.Texture);

        Assert.Null(document.Units);
        Assert.Null(document.SourceBasis);
        Assert.Empty(document.Diagnostics);
    }

    /// <summary>
    ///     The engine's up, +Z, is the document's +Y, and the engine's +Y is the document's -Z: the corner (2, 3, 5) is
    ///     at (2, 5, -3). The normal stored with length 2 is a unit normal in the document. The triangle captured facing
    ///     down, 0, 3, 2, has its second and third corners exchanged, so both document triangles face +Y, the side their
    ///     normals name: each geometric normal is (0, 6, 0). A mirrored mapping such as (x, z, y) puts that corner at
    ///     (2, 5, 3) and turns both geometric normals to (0, -6, 0); a turn the other way puts it at (2, -5, 3); without
    ///     the exchange the second triangle stays 0, 3, 2.
    /// </summary>
    [Fact]
    public void Build_TurnsTheEngineFrameToYUpAndOrientsEachTriangleByItsNormals()
    {
        var primitive = RuntimeMeshModelDocument.Build(Quad(), "quad").Meshes[0].Primitives[0];

        Vector3[] positions = [new(0, 5, 0), new(2, 5, 0), new(2, 5, -3), new(0, 5, -3)];
        Vector2[] coordinates = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        for (var vertex = 0; vertex < 4; vertex++)
        {
            AssertNear(positions[vertex], primitive.Vertices[vertex].Position);
            AssertNear(new Vector3(0, 1, 0), primitive.Vertices[vertex].Normal);
            Assert.Equal(coordinates[vertex], primitive.Vertices[vertex].TexCoord);
            Assert.Equal(Vector4.One, primitive.Vertices[vertex].Color);
        }

        Assert.Equal([0, 1, 2, 0, 2, 3], primitive.Indices);
        for (var corner = 0; corner < 6; corner += 3)
        {
            var origin = primitive.Vertices[primitive.Indices[corner]].Position;
            var geometric = Vector3.Cross(primitive.Vertices[primitive.Indices[corner + 1]].Position - origin,
                primitive.Vertices[primitive.Indices[corner + 2]].Position - origin);
            AssertNear(new Vector3(0, 6, 0), geometric);
        }
    }

    /// <summary>
    ///     A mesh without normals gets none invented and has nothing to orient its triangles by: the primitive is
    ///     flat-shaded with zero placeholders and keeps the captured corner order, the triangle captured facing down
    ///     included. Without texture coordinates every vertex has (0, 0). The positions take the same turn.
    /// </summary>
    [Fact]
    public void Build_WithoutNormalsIsFlatShadedInTheCapturedOrder()
    {
        var document = RuntimeMeshModelDocument.Build(Quad() with { Normals = null, UVs = null }, "quad");
        SceneValidation.Validate(document);

        var primitive = document.Meshes[0].Primitives[0];
        Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
        Assert.Equal(4, primitive.Vertices.Count);
        Assert.All(primitive.Vertices, static vertex =>
        {
            Assert.Equal(Vector3.Zero, vertex.Normal);
            Assert.Equal(Vector2.Zero, vertex.TexCoord);
        });
        Assert.Equal([0, 1, 2, 0, 3, 2], primitive.Indices);
        AssertNear(new Vector3(2, 5, -3), primitive.Vertices[2].Position);
    }

    /// <summary>
    ///     One triangle whose normals are the engine's +X, a zero vector and one with a component that is not a number.
    ///     +X is the document's +X; the two with no direction are (0, 1, 0), up in the document, so the primitive holds
    ///     unit normals only and passes validation. A normal sum that is not a number orients nothing: the captured
    ///     order stays.
    /// </summary>
    [Fact]
    public void Build_ANormalWithNoDirectionIsUp()
    {
        var mesh = new ExtractedMesh
        {
            VertexCount = 3,
            Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
            Normals = [1, 0, 0, 0, 0, 0, float.NaN, 0, 1],
            TriangleIndices = [0, 2, 1]
        };

        var document = RuntimeMeshModelDocument.Build(mesh, "triangle");
        SceneValidation.Validate(document);

        var primitive = document.Meshes[0].Primitives[0];
        Assert.Equal(SceneNormalMode.Vertex, primitive.NormalMode);
        AssertNear(new Vector3(1, 0, 0), primitive.Vertices[0].Normal);
        AssertNear(new Vector3(0, 1, 0), primitive.Vertices[1].Normal);
        AssertNear(new Vector3(0, 1, 0), primitive.Vertices[2].Normal);
        Assert.Equal([0, 2, 1], primitive.Indices);
    }

    /// <summary>
    ///     Refused: a mesh without triangles, one whose last triangle is incomplete, one naming a fifth vertex of four,
    ///     and one whose normals stop after the first vertex.
    /// </summary>
    [Fact]
    public void Build_RefusesIncompleteTrianglesAndArraysShorterThanTheVertices()
    {
        Assert.Throws<InvalidDataException>(() =>
            RuntimeMeshModelDocument.Build(Quad() with { TriangleIndices = null }, "quad"));
        Assert.Throws<InvalidDataException>(() =>
            RuntimeMeshModelDocument.Build(Quad() with { TriangleIndices = [0, 1, 2, 0] }, "quad"));
        Assert.Throws<InvalidDataException>(() =>
            RuntimeMeshModelDocument.Build(Quad() with { TriangleIndices = [0, 1, 4] }, "quad"));
        Assert.Throws<InvalidDataException>(() =>
            RuntimeMeshModelDocument.Build(Quad() with { Normals = [0, 0, 1] }, "quad"));
    }

    /// <summary>
    ///     The document gets its own indices: the captured triangle list still reads 0, 3, 2 for the triangle the
    ///     document holds as 0, 2, 3.
    /// </summary>
    [Fact]
    public void Build_LeavesTheCapturedTrianglesAsTheyWere()
    {
        ushort[] captured = [0, 1, 2, 0, 3, 2];
        ushort[] expected = [0, 1, 2, 0, 3, 2];

        var document = RuntimeMeshModelDocument.Build(Quad() with { TriangleIndices = captured }, "quad");

        Assert.Equal([0, 1, 2, 0, 2, 3], document.Meshes[0].Primitives[0].Indices);
        Assert.Equal(expected, captured);
    }

    /// <summary>
    ///     A 2 by 3 quad lying flat at height 5 in the engine's +Z up frame: corners (0, 0, 5), (2, 0, 5), (2, 3, 5) and
    ///     (0, 3, 5), normals up the engine's +Z (the third stored with length 2), texture coordinates (0, 0), (1, 0),
    ///     (1, 1) and (0, 1). Triangle 0, 1, 2 faces up; triangle 0, 3, 2 is captured facing down.
    /// </summary>
    private static ExtractedMesh Quad()
    {
        return new ExtractedMesh
        {
            VertexCount = 4,
            Vertices = [0, 0, 5, 2, 0, 5, 2, 3, 5, 0, 3, 5],
            Normals = [0, 0, 1, 0, 0, 1, 0, 0, 2, 0, 0, 1],
            UVs = [0, 0, 1, 0, 1, 1, 0, 1],
            TriangleIndices = [0, 1, 2, 0, 3, 2]
        };
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
