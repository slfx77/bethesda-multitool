using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine;

/// <summary>
///     Pins the classic-mesh → viewer-scene adaptation, above all its BASIS CHANGE.
///     <para>
///         ⚠ This is the assertion that matters. Classic geometry is Y-down; the GLB file exporter
///         reaches glTF's Y-up by the half turn about X, but the viewer uses the Z-up NIF basis
///         (its camera passes <c>Vector3.UnitZ</c> as up). Applying the exporter's map here, or
///         this rotation before an export, lays every mesh on its side — and a mesh on its side
///         still renders, so nothing but an explicit test catches it.
///     </para>
///     <para>
///         ⚑ The pane and the GLB must show the SAME model, not mirror images: FALL.EXE, GAME.EXE and RG.EXE display
///         the native frame right-handed (RE-26, RE-27, RG-C1, 2026-10-06), and both paths are rotations of it.
///         <see cref="ToViewerScene_ShowsTheSameModelAsTheGlbExport_NotItsMirrorImage" /> checks that on a chiral
///         fixture through both writers.
///     </para>
///     <para>
///         ⚑ Arena's voxel levels state their own frame (<see cref="XnGineGlbFrame.ArenaYFlip" />) in both writers too:
///         <see cref="ToViewerScene_ArenaFrame_ShowsTheArenaGlbAndConjugatesByItsOwnMap" /> pins the map, and
///         <c>ArenaDisplayFrameTests</c> pins the whole pane route on a synthetic level.
///     </para>
/// </summary>
public sealed class XnGineViewerSceneAdapterTests
{
    private static XnGineTriangleMesh Mesh(params XnGineVertex[] vertices)
    {
        var indices = Enumerable.Range(0, Math.Max(3, vertices.Length)).Select(i => i % vertices.Length).ToList();
        return new XnGineTriangleMesh(42, 1f, Vector3.One, [new XnGineSubMesh(7, 3, vertices, indices)]);
    }

    private static XnGineVertex At(float x, float y, float z)
    {
        return new XnGineVertex(new Vector3(x, y, z), Vector3.UnitY, Vector2.Zero);
    }

    [Fact]
    public void ToViewerSpace_MapsClassicYDownOntoViewerZUp()
    {
        // 10 units UP in classic space is -Y (the axis points down); it must land as +Z in the
        // viewer, which is what the camera treats as up.
        Assert.Equal(new Vector3(0, 0, 10), XnGineViewerSceneAdapter.ToViewerSpace(new Vector3(0, -10, 0)));

        // Classic +Z (forward) becomes viewer +Y (forward); X is untouched.
        Assert.Equal(new Vector3(0, 5, 0), XnGineViewerSceneAdapter.ToViewerSpace(new Vector3(0, 0, 5)));
        Assert.Equal(new Vector3(3, 0, 0), XnGineViewerSceneAdapter.ToViewerSpace(new Vector3(3, 0, 0)));
    }

    [Fact]
    public void ToViewerSpace_IsAProperRotationSoWindingIsPreserved()
    {
        // A rotation preserves handedness; a mirror does not. Both this path and the GLB exporter's
        // half turn are rotations, so neither reverses its triangles, which is only safe while the
        // determinant stays +1.
        var x = XnGineViewerSceneAdapter.ToViewerSpace(Vector3.UnitX);
        var y = XnGineViewerSceneAdapter.ToViewerSpace(Vector3.UnitY);
        var z = XnGineViewerSceneAdapter.ToViewerSpace(Vector3.UnitZ);

        Assert.Equal(1f, Vector3.Dot(Vector3.Cross(x, y), z), 5);
    }

    [Fact]
    public void ToViewerScene_ShowsTheSameModelAsTheGlbExport_NotItsMirrorImage()
    {
        // A chiral point set in native world units: origin, +X, two units UP (native -Y) and three along native +Z.
        // By hand, the viewer writes (x, z, -y): (0, 0, 0), (1, 0, 0), (0, 0, 2), (0, 3, 0). Carried into glTF's
        // Y-up frame by the NIF export's own -90 degree turn about X ((x, y, z) -> (x, z, -y)) that is
        // (0, 0, 0), (1, 0, 0), (0, 2, 0), (0, 0, -3): the GLB exporter's half turn (x, -y, -z), point for point.
        // The former exporter (Y negated alone) wrote (0, 0, 3) for the last point, the mirror image of the pane.
        Vector3[] native = [new(0, 0, 0), new(1, 0, 0), new(0, -2, 0), new(0, 0, 3)];
        Vector3[] expectedGlb = [new(0, 0, 0), new(1, 0, 0), new(0, 2, 0), new(0, 0, -3)];
        var mesh = new XnGineTriangleMesh(1, 1f, Vector3.One, [
            new XnGineSubMesh(7, 3, [.. native.Select(p => new XnGineVertex(p, Vector3.UnitZ, Vector2.Zero))],
                [0, 1, 2, 0, 2, 3])
        ]);

        var viewer = Assert.Single(XnGineViewerSceneAdapter.ToViewerScene(mesh, "CHIRAL").MeshParts).Submesh.Positions;
        var model = ModelRoot.ParseGLB(XnGineMeshGlbExporter.WriteToBytes(mesh));
        var glb = Assert.Single(Assert.Single(model.LogicalMeshes).Primitives).GetVertexAccessor("POSITION")
            .AsVector3Array();

        for (var i = 0; i < native.Length; i++)
        {
            var shown = GltfCoordinateAdapter.ConvertPosition(
                new Vector3(viewer[i * 3], viewer[i * 3 + 1], viewer[i * 3 + 2]));
            Assert.Equal(expectedGlb[i].X, shown.X, 5);
            Assert.Equal(expectedGlb[i].Y, shown.Y, 5);
            Assert.Equal(expectedGlb[i].Z, shown.Z, 5);
            Assert.Contains(glb, p => p == expectedGlb[i]);
        }

        Assert.DoesNotContain(glb, p => p == new Vector3(0, 0, 3));
    }

    [Fact]
    public void ToViewerScene_ArenaFrame_ShowsTheArenaGlbAndConjugatesByItsOwnMap()
    {
        // An Arena-stored point (x, y, z) is the compass point (x, -y, z) (+X east, +Y up, +Z south) that the Arena GLB
        // writes. The pane writes (x, -z, -y), which the NIF export's own turn ((x, y, z) -> (x, z, -y)) carries to
        // (x, -y, z): the GLB, point for point. By hand for the stored point (1, -2, 3), one east, two up and three
        // south: viewer (1, -3, 2), glTF (1, 2, 3). The XnGine rotation, which Arena used until 2026-10-07, writes
        // viewer (1, 3, 2) and glTF (1, 2, -3), the mirror image. The placement (0, -2, 5), two up and five south, is
        // conjugated by the same map, which is exact and its own inverse: a viewer translation of (0, -5, 2).
        var mesh = Mesh(At(1, -2, 3), At(0, 0, 0), At(1, 0, 0));
        var placement = Matrix4x4.CreateTranslation(0, -2, 5);

        var scene = XnGineViewerSceneAdapter.ToViewerScene("ARENA", [new XnGineMeshInstance(mesh, placement, "level")],
            textureFor: null, frame: XnGineGlbFrame.ArenaYFlip);

        var part = Assert.Single(scene.MeshParts);
        var positions = part.Submesh.Positions;
        Assert.Equal(new Vector3(1, -3, 2), new Vector3(positions[0], positions[1], positions[2]));
        var shown = GltfCoordinateAdapter.ConvertPosition(new Vector3(positions[0], positions[1], positions[2]));
        Assert.Equal(1f, shown.X, 5);
        Assert.Equal(2f, shown.Y, 5);
        Assert.Equal(3f, shown.Z, 5);
        Assert.Equal(new Vector3(1, -3, 2), XnGineViewerSceneAdapter.ToViewerSpace(new Vector3(1, -2, 3),
            XnGineGlbFrame.ArenaYFlip));

        // The stored order is kept: the map undoes the reflection the Arena assembly stored its faces through.
        Assert.Equal<ushort[]>([0, 1, 2], part.Submesh.Triangles);
        Assert.Equal(new Vector3(0, -5, 2), scene.Nodes[1].LocalTransform.Translation);
    }

    [Fact]
    public void ToViewerScene_EmitsOneRootAndOneMeshPartPerSubMesh()
    {
        var scene = XnGineViewerSceneAdapter.ToViewerScene(
            Mesh(At(1, 0, 0), At(0, 1, 0), At(0, 0, 1)), "ARMOR");

        // GlbScene always ships a "SceneRoot" at index 0; the mesh node hangs under it, so there
        // are two nodes and exactly one parentless root.
        Assert.Equal(2, scene.Nodes.Count);
        Assert.Equal("SceneRoot", scene.Nodes[GlbScene.RootNodeIndex].Name);
        Assert.Single(scene.Nodes, n => n.ParentIndex is null);

        var meshNode = scene.Nodes[1];
        Assert.Equal("ARMOR", meshNode.Name);
        Assert.Equal(GlbScene.RootNodeIndex, meshNode.ParentIndex);

        var part = Assert.Single(scene.MeshParts);
        Assert.Equal(1, part.NodeIndex);
        Assert.Equal(9, part.Submesh.Positions.Length);
        Assert.Equal(3, part.Submesh.Triangles.Length);
    }

    [Fact]
    public void ToViewerScene_CarriesVerticesThroughTheBasisChange()
    {
        // One vertex 4 units above the origin in classic terms (-Y).
        var scene = XnGineViewerSceneAdapter.ToViewerScene(Mesh(At(0, -4, 0), At(1, 0, 0), At(0, 0, 1)), "M");

        var positions = Assert.Single(scene.MeshParts).Submesh.Positions;
        Assert.Equal(0f, positions[0]);
        Assert.Equal(0f, positions[1]);
        Assert.Equal(4f, positions[2]);
    }

    [Fact]
    public void ToViewerScene_DoesNotReverseTriangleOrder()
    {
        var scene = XnGineViewerSceneAdapter.ToViewerScene(Mesh(At(1, 0, 0), At(0, 1, 0), At(0, 0, 1)), "M");

        Assert.Equal<ushort[]>([0, 1, 2], Assert.Single(scene.MeshParts).Submesh.Triangles);
    }

    [Fact]
    public void ToViewerScene_ResolvesTexturePathsThroughTheCallback()
    {
        var scene = XnGineViewerSceneAdapter.ToViewerScene(
            Mesh(At(1, 0, 0), At(0, 1, 0), At(0, 0, 1)), "M",
            (archive, record) => $"TEXTURE.{archive:D3}:{record}");

        Assert.Equal("TEXTURE.007:3", Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
    }

    [Fact]
    public void ToViewerScene_WithNoResolver_LeavesTheMeshUntextured()
    {
        var scene = XnGineViewerSceneAdapter.ToViewerScene(Mesh(At(1, 0, 0), At(0, 1, 0), At(0, 0, 1)), "M");

        Assert.Null(Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
    }

    [Fact]
    public void ToViewerScene_SkipsEmptySubMeshesRatherThanFailing()
    {
        // Placeholder records are normal in these archives — 1,203 of Redguard's 5,870 ROB segments.
        var mesh = new XnGineTriangleMesh(1, 1f, Vector3.One, [new XnGineSubMesh(0, 0, [], [])]);

        Assert.Empty(XnGineViewerSceneAdapter.ToViewerScene(mesh, "EMPTY").MeshParts);
    }

    [Fact]
    public void ToViewerScene_LevelAssembly_ConjugatesThePlacementIntoViewerSpace()
    {
        // A placement that translates 10 units UP in the game's Y-down space (-Y) must move the
        // instance 10 units up in the viewer's Z-up space (+Z). Applying the raw matrix to
        // already-rotated vertices would instead move it along -Y, i.e. backwards in the viewer.
        var mesh = Mesh(At(0, 0, 0), At(1, 0, 0), At(0, 0, 1));
        var placement = Matrix4x4.CreateTranslation(0, -10, 0);

        var scene = XnGineViewerSceneAdapter.ToViewerScene("LEVEL", [new XnGineMeshInstance(mesh, placement, "obj")]);

        var node = scene.Nodes[1];
        Assert.Equal(0f, node.LocalTransform.Translation.X, 4);
        Assert.Equal(0f, node.LocalTransform.Translation.Y, 4);
        Assert.Equal(10f, node.LocalTransform.Translation.Z, 4);
    }

    [Fact]
    public void ToViewerScene_LevelAssembly_PlacesOneNodePerInstanceUnderTheRoot()
    {
        var mesh = Mesh(At(1, 0, 0), At(0, 1, 0), At(0, 0, 1));
        var scene = XnGineViewerSceneAdapter.ToViewerScene("LEVEL", [
            new XnGineMeshInstance(mesh, Matrix4x4.Identity, "a"),
            new XnGineMeshInstance(mesh, Matrix4x4.CreateTranslation(5, 0, 0), "b")
        ]);

        // SceneRoot plus one node per instance; a shared mesh still gets its own placement.
        Assert.Equal(3, scene.Nodes.Count);
        Assert.Equal(2, scene.MeshParts.Count);
        Assert.All(scene.Nodes.Skip(1), n => Assert.Equal(GlbScene.RootNodeIndex, n.ParentIndex));
    }

    [Fact]
    public void ToViewerScene_LevelAssembly_WithNothingPlaced_Throws()
    {
        Assert.Throws<InvalidDataException>(() => XnGineViewerSceneAdapter.ToViewerScene("EMPTY", []));
    }

    [Fact]
    public void ToViewerScene_SubMeshBeyondSixteenBitIndices_Throws()
    {
        var vertices = Enumerable.Range(0, XnGineViewerSceneAdapter.MaximumVerticesPerSubMesh + 1)
            .Select(_ => At(0, 0, 0)).ToArray();
        var mesh = new XnGineTriangleMesh(1, 1f, Vector3.One, [new XnGineSubMesh(0, 0, vertices, [0, 1, 2])]);

        Assert.Throws<InvalidDataException>(() => XnGineViewerSceneAdapter.ToViewerScene(mesh, "BIG"));
    }
}