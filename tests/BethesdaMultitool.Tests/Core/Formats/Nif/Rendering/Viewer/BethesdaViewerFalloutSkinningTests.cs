// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
/// Guards the recovered FO3/FNV Bethesda hardware-skin equation from
/// docs/formats/fnv-skinned-draw-20261008.md, sections 3 and 9.
/// These numerical witnesses do not qualify untraced shader families or other games.
/// </summary>
public sealed class BethesdaViewerFalloutSkinningTests
{
    /// <summary>Rigid bones still require the game's weighted matrix blend in static previews.</summary>
    /// <param name="game">The Fallout engine whose shader equation is qualified.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void StaticFalloutPoseBlendsRigidBoneMatrices(BethesdaGame game)
    {
        var decoded = CreateScene(game);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);

        AssertLinearPose(Assert.Single(posed.Mesh.Submeshes).Vertices[0]);
        Assert.DoesNotContain(posed.Warnings, warning =>
            warning.Contains("linear-skinning fallback", StringComparison.Ordinal));
        AssertAuthoredPose(decoded.MeshParts[0].Submesh.Vertices[0]);
    }

    /// <summary>Animation uses the same independently specified equation and refreshes bone worlds.</summary>
    /// <param name="game">The Fallout engine whose shader equation is qualified.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void DynamicFalloutPoseBlendsRigidBoneMatrices(BethesdaGame game)
    {
        var decoded = CreateScene(game);
        var source = decoded.MeshParts[0].Submesh.Vertices;
        var vertices = (GpuMeshUploader.GpuVertex[])source.Clone();
        var skin = new BethesdaViewerSkinPose12(
            decoded.MeshParts[0].Skin!, source, decoded.Nodes.Count, decoded.Game);
        var worlds = decoded.Nodes.Select(node => node.WorldTransform).ToArray();

        skin.Pose(worlds, vertices);
        AssertLinearPose(vertices[0]);

        // The next frame supplies fresh local geometry and a changed bone pose.
        // It must not reuse the old blended transform or mutate the source streams.
        worlds[2] = Matrix4x4.Identity;
        vertices = (GpuMeshUploader.GpuVertex[])source.Clone();
        skin.Pose(worlds, vertices);
        AssertAuthoredPose(vertices[0]);
        AssertAuthoredPose(source[0]);
    }

    /// <summary>Bone scale contributes before normalizing each blended direction, as in SLS2003.</summary>
    /// <param name="game">The Fallout engine whose shader equation is qualified.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void FalloutDirectionsIncludeBoneScaleBeforeNormalization(BethesdaGame game)
    {
        var decoded = CreateScene(game, secondBoneScale: 3f);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        AssertScaledLinearPose(Assert.Single(posed.Mesh.Submeshes).Vertices[0]);
        Assert.DoesNotContain(posed.Warnings, warning =>
            warning.Contains("linear-skinning fallback", StringComparison.Ordinal));

        var source = decoded.MeshParts[0].Submesh.Vertices;
        var vertices = (GpuMeshUploader.GpuVertex[])source.Clone();
        var skin = new BethesdaViewerSkinPose12(
            decoded.MeshParts[0].Skin!, source, decoded.Nodes.Count, decoded.Game);
        skin.Pose(decoded.Nodes.Select(node => node.WorldTransform).ToArray(), vertices);
        AssertScaledLinearPose(vertices[0]);
    }

    /// <summary>The Fallout correction does not replace Oblivion's existing rigid-bone DQS behavior.</summary>
    [Fact]
    public void OblivionRetainsExistingRigidBoneBlendInBothPaths()
    {
        var decoded = CreateScene(BethesdaGame.Oblivion);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        AssertExistingDqsPose(Assert.Single(posed.Mesh.Submeshes).Vertices[0]);

        var source = decoded.MeshParts[0].Submesh.Vertices;
        var vertices = (GpuMeshUploader.GpuVertex[])source.Clone();
        var skin = new BethesdaViewerSkinPose12(
            decoded.MeshParts[0].Skin!, source, decoded.Nodes.Count, decoded.Game);
        skin.Pose(decoded.Nodes.Select(node => node.WorldTransform).ToArray(), vertices);
        AssertExistingDqsPose(vertices[0]);
    }

    /// <summary>
    ///     Morrowind blends bone matrices linearly beside Fallout 3 and New Vegas (MW-ACTORS-VIEW; read,
    ///     MW-ACTORS-READS B R11-2: Morrowind.exe's software deform 0x6fa000 sums weight x (M p + T)), in the static
    ///     and the animated path: the same .75 / .25 witness as the Fallout theories. Near miss: Oblivion beside it
    ///     keeps the existing dual-quaternion blend, so the rule is per game and never a family switch.
    /// </summary>
    [Fact]
    public void MorrowindBlendsRigidBoneMatricesLinearlyAndOblivionStaysDualQuaternion()
    {
        Assert.True(BethesdaViewerSkinPose12.UsesLinearSkinning(BethesdaGame.Morrowind));
        Assert.False(BethesdaViewerSkinPose12.UsesLinearSkinning(BethesdaGame.Oblivion));
        var decoded = CreateScene(BethesdaGame.Morrowind);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        AssertLinearPose(Assert.Single(posed.Mesh.Submeshes).Vertices[0]);

        var source = decoded.MeshParts[0].Submesh.Vertices;
        var vertices = (GpuMeshUploader.GpuVertex[])source.Clone();
        var skin = new BethesdaViewerSkinPose12(
            decoded.MeshParts[0].Skin!, source, decoded.Nodes.Count, decoded.Game);
        skin.Pose(decoded.Nodes.Select(node => node.WorldTransform).ToArray(), vertices);
        AssertLinearPose(vertices[0]);
    }

    private static DecodedBethesdaViewerScene12 CreateScene(BethesdaGame game, float secondBoneScale = 1f)
    {
        var scene = new BethesdaViewerScene(
            "two-bone-fallout-equation", BethesdaViewerScenePurpose.NpcAppearance, game: game);
        var firstBone = scene.AddNode(
            "IdentityBone", BethesdaViewerScene.RootNodeIndex,
            Matrix4x4.Identity, Matrix4x4.Identity, BethesdaViewerNodeRole.Skeleton);

        // Exact rigid 120-degree rotation about (1,1,1): X->Y, Y->Z, Z->X.
        // Unlike an equal-weight quarter-turn, this distinguishes both position
        // and every normalized TBN vector from normalized quaternion blending.
        var cyclicRotation = new Matrix4x4(
            0f, 1f, 0f, 0f,
            0f, 0f, 1f, 0f,
            1f, 0f, 0f, 0f,
            0f, 0f, 0f, 1f);
        var secondWorld = Matrix4x4.CreateScale(secondBoneScale) * cyclicRotation;
        var secondBone = scene.AddNode(
            "RotatedBone", BethesdaViewerScene.RootNodeIndex,
            secondWorld, secondWorld, BethesdaViewerNodeRole.Skeleton);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "WeightedTriangle",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = new RenderableSubmesh
            {
                Positions = [1f, 2f, 3f, 1f, 3f, 3f, 1f, 2f, 4f],
                Triangles = [0, 1, 2],
                Normals = [1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f],
                Tangents = [0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f],
                Bitangents = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
                UVs = [0f, 0f, 1f, 0f, 0f, 1f],
                DiffuseTexturePath = @"textures\test\white.dds"
            },
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [firstBone, secondBone],
                InverseBindMatrices = [Matrix4x4.Identity, Matrix4x4.Identity],
                PerVertexInfluences =
                [
                    [(0, 0.75f), (1, 0.25f)],
                    [(0, 0.75f), (1, 0.25f)],
                    [(0, 0.75f), (1, 0.25f)]
                ]
            }
        });
        return BethesdaViewerSceneDecoder12.Decode(scene);
    }

    private static void AssertLinearPose(GpuMeshUploader.GpuVertex vertex)
    {
        // P = .75*(1,2,3) + .25*(3,1,2). Direction components are 3/sqrt(10),1/sqrt(10).
        AssertClose(new Vector3(1.5f, 1.75f, 2.75f), vertex.Position);
        AssertClose(new Vector3(0.948683298f, 0.316227766f, 0f), vertex.Normal);
        AssertClose(new Vector3(0f, 0.948683298f, 0.316227766f), vertex.Tangent);
        AssertClose(new Vector3(0.316227766f, 0f, 0.948683298f), vertex.Bitangent);
    }

    private static void AssertScaledLinearPose(GpuMeshUploader.GpuVertex vertex)
    {
        // The rotated bone's scale makes its weighted contribution .25*3=.75.
        // Normalizing each bone first, or using inverse-transpose matrices, gives a different direction.
        AssertClose(new Vector3(3f, 2.25f, 3.75f), vertex.Position);
        AssertClose(new Vector3(0.707106781f, 0.707106781f, 0f), vertex.Normal);
        AssertClose(new Vector3(0f, 0.707106781f, 0.707106781f), vertex.Tangent);
        AssertClose(new Vector3(0.707106781f, 0f, 0.707106781f), vertex.Bitangent);
    }

    private static void AssertExistingDqsPose(GpuMeshUploader.GpuVertex vertex)
    {
        // Normalized .75*(0,0,0,1)+.25*(.5,.5,.5,.5) has rotation rows
        // (12,4,-3)/13, (-3,12,4)/13, (4,-3,12)/13. This is a compatibility
        // control for existing Oblivion behavior, not an Oblivion engine-fidelity claim.
        AssertClose(new Vector3(1.384615385f, 1.461538462f, 3.153846154f), vertex.Position);
        AssertClose(new Vector3(0.923076923f, 0.307692308f, -0.230769231f), vertex.Normal);
        AssertClose(new Vector3(-0.230769231f, 0.923076923f, 0.307692308f), vertex.Tangent);
        AssertClose(new Vector3(0.307692308f, -0.230769231f, 0.923076923f), vertex.Bitangent);
    }

    private static void AssertAuthoredPose(GpuMeshUploader.GpuVertex vertex)
    {
        AssertClose(new Vector3(1f, 2f, 3f), vertex.Position);
        AssertClose(Vector3.UnitX, vertex.Normal);
        AssertClose(Vector3.UnitY, vertex.Tangent);
        AssertClose(Vector3.UnitZ, vertex.Bitangent);
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.InRange(Vector3.Distance(expected, actual), 0f, 1e-5f);
    }
}
