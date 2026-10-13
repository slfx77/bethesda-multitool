using System.Numerics;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K8 scene reading at the NetImmerse 4.0.0.2 key (Morrowind), against fixtures hand-laid from nif.xml
///     (<see cref="NifK8MorrowindFixtures" />) and literal expected values: the legacy geometry streams, the collision
///     hull, the flags-held billboard mode, NiSkinData skins, morph targets, the controllers that predate interpolators
///     and the camera layout.
/// </summary>
public sealed class NifK8SceneReaderTests
{
    private static readonly int[] TriangleIndices = [0, 1, 2];

    /// <summary>Vertex 0's weights in bone order: 0.75 on the hip, 0.25 on the spine.</summary>
    private static readonly float[] HipFirstWeights = [0.75f, 0.25f];

    /// <summary>The same weights with the bones listed spine first.</summary>
    private static readonly float[] SpineFirstWeights = [0.25f, 0.75f];

    /// <summary>Vertex 0's joint slots: the first bone, then the second.</summary>
    private static readonly int[] FirstJointSlots = [0, 1];

    /// <summary>
    ///     The geometry reads from its 4.0.0.2 layout: positions, normals and colors behind 32-bit Has flags holding a
    ///     non-0/1 value, the UV sets counted by the Data Flags' low six bits, the triangle list. Control: the same scene
    ///     with two UV sets carries the second as an additional coordinate set, so the count is read from the flags.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void LegacyGeometryReadsItsStoredStreams(int uvSets)
    {
        var result = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { UvSets = uvSets }));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var primitive = PrimitiveOf(document, "Shape");
        Assert.Equal(TriangleIndices, primitive.Indices);
        Assert.Equal(new Vector3(2, 0, 0), primitive.Vertices[1].Position);
        Assert.Equal(Vector3.UnitZ, primitive.Vertices[1].Normal);
        Assert.Equal(new Vector4(0, 1, 0, 1), primitive.Vertices[1].Color);
        Assert.Equal(new Vector2(1, 0), primitive.Vertices[1].TexCoord);
        Assert.Equal(ScenePrimitivePurpose.Render, primitive.Purpose);
        Assert.Equal(uvSets - 1, primitive.AdditionalTextureCoordinates.Count);
        if (uvSets == 2)
        {
            Assert.Equal(new Vector2(0.75f, 0.5f), primitive.AdditionalTextureCoordinates[0].Values[1]);
        }

        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:1").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:2").Kind);
    }

    /// <summary>
    ///     The hull under a RootCollisionNode is typed as Collision-purpose geometry and the node carries the Collision
    ///     role (Typed); the textured shape stays Render. Control: the same hull placed directly under the root is Render
    ///     and no node has the Collision role.
    /// </summary>
    [Fact]
    public void RootCollisionNodeGeometryIsCollision()
    {
        var result = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { Collision = true }));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var collisionNode = Assert.Single(document.Nodes, static node => node.Role == SceneNodeRole.Collision);
        var hull = document.Nodes[Assert.Single(collisionNode.Children)];
        var hullPrimitive = Assert.Single(document.Meshes[Assert.IsType<int>(hull.MeshIndex)].Primitives);
        Assert.Equal(ScenePrimitivePurpose.Collision, hullPrimitive.Purpose);
        Assert.Equal(ScenePrimitivePurpose.Render, PrimitiveOf(document, "Shape").Purpose);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:8").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:6").Kind);
        Assert.Equal("Collision", PrimitivePayload(document, Assert.IsType<int>(hull.MeshIndex))["purpose"]!
            .GetValue<string>());

        var control = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            Collision = true, CollisionUnderRoot = true
        })).Document;
        Assert.DoesNotContain(control.Nodes, static node => node.Role == SceneNodeRole.Collision);
        Assert.All(control.Meshes.SelectMany(static mesh => mesh.Primitives),
            static primitive => Assert.Equal(ScenePrimitivePurpose.Render, primitive.Purpose));
    }

    /// <summary>
    ///     Before 10.1.0.0 an NiBillboardNode stores no Billboard Mode field and nif.xml puts the mode in Flags bits 5 and
    ///     6: mode 2 (RIGID_FACE_CAMERA) faces the camera plane rolling with the camera, mode 0 (ALWAYS_FACE_CAMERA) keeps
    ///     the node's up; the native fact names the rule. Control: the two modes differ only in those bits.
    /// </summary>
    [Theory]
    [InlineData(0, SceneBillboardRoll.NodeUp)]
    [InlineData(2, SceneBillboardRoll.Camera)]
    public void BillboardModeComesFromTheFlags(int mode, SceneBillboardRoll roll)
    {
        var document = Read(NifK8MorrowindFixtures.BillboardScene(mode)).Document;
        var billboard = Assert.IsType<SceneBillboard>(document.Nodes.Single(static node => node.Name == "Sprite")
            .Billboard);
        Assert.Equal((ulong)mode, billboard.RawMode);
        Assert.Equal(SceneBillboardAim.CameraPlane, billboard.Aim);
        Assert.Equal(roll, billboard.Roll);
        Assert.Equal(NifModelLayerReader.LegacyBillboardModeRule,
            BlockPayload(document, 1)["node"]!["billboard"]!["modeSource"]!.GetValue<string>());
    }

    /// <summary>
    ///     An NiSkinData of 4.0.0.2 stores no Has Vertex Weights byte and its bones' weights unconditionally: the skin is
    ///     typed with its two joints, the inverse binds are the stored Skin Transforms (S R^T T), and vertex 0's influences
    ///     are its entries in bone order, padded to the stride 2. Control: listing the bones in the opposite order swaps the
    ///     joints and the order of vertex 0's weights.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkinDataWeightsAreTheInfluences(bool swapBones)
    {
        var document = Read(NifK8MorrowindFixtures.SkinnedScene(swapBones)).Document;
        SceneValidation.ValidateStructure(document);
        var skin = Assert.Single(document.Skins);
        var hip = document.Nodes.ToList().FindIndex(static node => node.Name == "Bip01");
        var spine = document.Nodes.ToList().FindIndex(static node => node.Name == "Bip01 Spine");
        Assert.Equal(swapBones ? new[] { spine, hip } : new[] { hip, spine }, skin.JointNodeIndices);
        var spineJoint = swapBones ? 0 : 1;
        Assert.Equal(new Vector3(0, 0, -10), skin.InverseBindMatrices[spineJoint].Translation);
        Assert.Equal(Vector3.Zero, skin.InverseBindMatrices[1 - spineJoint].Translation);

        var influences = Assert.IsType<SceneSkinInfluences>(PrimitiveOf(document, "Body").SkinInfluences);
        Assert.Equal(2, influences.InfluencesPerVertex);
        Assert.Equal(swapBones ? SpineFirstWeights : HipFirstWeights, influences.Weights.Take(2));
        Assert.Equal(FirstJointSlots, influences.JointIndices.Take(2));
    }

    /// <summary>
    ///     An NiGeomMorpherController's NiMorphData gives the primitive its morph target (morph 0 is the base; 4.0.0.2
    ///     stores no Frame Name, so the target's name is empty), while the controller, which links its morph data directly
    ///     and stores no interpolators, stays native with the pre-interpolator reason. Control: morph data declaring four
    ///     vertices for the three-vertex shape types no target and keeps the vertex-count reason.
    /// </summary>
    [Fact]
    public void MorphTargetsAreTypedAndTheirWeightsStayNative()
    {
        var result = Read(NifK8MorrowindFixtures.MorphScene());
        var primitive = PrimitiveOf(result.Document, "Head");
        var target = Assert.Single(primitive.MorphTargets);
        Assert.Equal("", target.Name);
        Assert.All(target.PositionDeltas, static delta => Assert.Equal(Vector3.UnitZ, delta));
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:4").Kind);
        var controller = result.Coverage.GetClassification("block:3");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, controller.Kind);
        Assert.Equal(NifModelAnimationReasons.PreInterpolatorController, controller.Reason);

        var control = Read(NifK8MorrowindFixtures.MorphScene(4));
        Assert.Empty(PrimitiveOf(control.Document, "Head").MorphTargets);
        Assert.Equal(NifModelCoverage.MorphVertexCountReason, control.Coverage.GetClassification("block:4").Reason);
    }

    /// <summary>
    ///     Before 10.1.0.104 a controller links its key data directly: the NiKeyframeController and its NiKeyframeData, and
    ///     the NiAlphaController and its NiFloatData, stay native with the pre-interpolator reason and drive no clip.
    ///     Control: the NiUVController, whose slice-14 mapping reads its NiUVData directly, is not given that reason.
    /// </summary>
    [Fact]
    public void PreInterpolatorControllersStayNative()
    {
        var result = Read(NifK8MorrowindFixtures.ControllerScene());
        foreach (var block in new[] { 6, 7, 8, 9 })
        {
            var classification = result.Coverage.GetClassification($"block:{block}");
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, classification.Kind);
            Assert.Equal(NifModelAnimationReasons.PreInterpolatorController, classification.Reason);
        }

        Assert.All(result.Document.Animations, static clip =>
        {
            Assert.Empty(clip.TransformTracks);
            Assert.Empty(clip.EulerRotationTracks);
            Assert.Empty(clip.MorphTargetTracks);
        });
        Assert.NotEqual(NifModelAnimationReasons.PreInterpolatorController,
            result.Coverage.GetClassification("block:10").Reason);
    }

    /// <summary>
    ///     A 4.0.0.2 NiCamera stores no Camera Flags, orthographic flag or screen-texture count: it stays native with the
    ///     legacy-layout reason, its node placed. Control: the node is still there, as a helper.
    /// </summary>
    [Fact]
    public void CameraStaysNativeWithTheLegacyLayoutReason()
    {
        var result = Read(NifK8MorrowindFixtures.CameraScene());
        Assert.Empty(result.Document.Cameras);
        Assert.Equal(NifModelCoverage.CameraLegacyLayoutReason, result.Coverage.GetClassification("block:1").Reason);
        Assert.Contains(result.Document.Nodes, static node => node.Name == "Camera");
    }
}
