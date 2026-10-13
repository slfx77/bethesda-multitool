using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Slice 7, the skin palette: NiSkinInstance becomes a <see cref="SceneSkin" /> whose joints are the bone occurrences
///     in bone order, whose skeleton root is the resolved occurrence, whose inverse binds are each bone's NiSkinData Skin
///     Transform composed S R^T T exactly as stored, and whose overall Skin Transform stays native with a diagnostic.
///     An ambiguous instanced bone throws; a bone outside the scene leaves the skin untyped, as BMT's renderer tolerates
///     it; a bone repeated in the palette merges into one joint when its Skin Transforms are bit-identical and otherwise
///     gets a proxy joint, an identity Helper child of the bone with that slot's inverse bind (cut-2 package K5). Every
///     produced document passes Shared's structure validation.
/// </summary>
public class NifModelSkinBindTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Skin_BecomesAPalette_WithJointsInBoneOrder_TheSkeletonRoot_AndJointRoles(bool bigEndian)
    {
        var result = Read(new NifSkinFixture { BigEndian = bigEndian }.Build());
        var document = result.Document;

        Assert.Equal(["Scene Root", "Bip01", "Bone A", "Bone B", "Body"], document.Nodes.Select(n => n.Name));
        var skin = Assert.Single(document.Skins);
        Assert.Equal([1, 2, 3], skin.JointNodeIndices);
        Assert.Equal(0, skin.SkeletonRootNodeIndex);
        Assert.Equal(SceneSkinBindMode.InverseBind, skin.BindMode);
        Assert.Equal("Body", skin.Name);
        Assert.Equal(3, skin.InverseBindMatrices.Count);

        var body = document.Nodes[4];
        Assert.Equal(0, body.SkinIndex);
        Assert.Equal(0, body.MeshIndex);
        Assert.Equal(SceneNodeRole.Joint, document.Nodes[1].Role);
        Assert.Equal(SceneNodeRole.Joint, document.Nodes[2].Role);
        Assert.Equal(SceneNodeRole.Joint, document.Nodes[3].Role);

        // Control: nodes that are not bones keep their roles.
        Assert.Equal(SceneNodeRole.Transform, document.Nodes[0].Role);
        Assert.Equal(SceneNodeRole.Transform, body.Role);
        Assert.Equal(nameof(SceneNodeRole.Joint), (string)BlockPayload(document, 2)["node"]!["role"]!);
        Assert.Equal([2], BlockPayload(document, 2)["node"]!["jointOccurrences"]!.AsArray().Select(v => (int)v!));
        Assert.Null(BlockPayload(document, 4)["node"]!["jointOccurrences"]);

        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:6").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:7").Kind);
        var row = Assert.Single(Rows(document, NifModelSkinReader.SkinKind));
        Assert.Equal(new SceneElementRef(SceneElementKind.Skin, 0), row.Target);
        var payload = JsonNode.Parse(row.PayloadJson)!;
        Assert.Equal([1, 2, 3], payload["jointBlocks"]!.AsArray().Select(v => (int)v!));
        Assert.Equal(0, (int)payload["skeletonRoot"]!["occurrence"]!);
        Assert.Equal(nameof(SceneSkinBindMode.InverseBind), (string)payload["bindMode"]!);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     The inverse binds are S R^T T of each bone's Skin Transform, element for element, with no orthonormalization.
    ///     Controls: the untransposed composition S R T differs in the sign of the quarter turn's off-diagonal elements,
    ///     and the TRS rule applied to diag(1, 1, 1 + ulp) (orthonormal within 1e-5, so it becomes a quaternion) gives
    ///     M33 = 1, not the stored 1 + ulp.
    /// </summary>
    [Fact]
    public void InverseBinds_AreSRtT_OfEachBone_ExactlyAsStored()
    {
        var skin = Read(new NifSkinFixture().Build()).Document.Skins[0];

        Assert.Equal(new Matrix4x4(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, -1f, 1f),
            skin.InverseBindMatrices[0]);
        var turned = skin.InverseBindMatrices[1];
        Assert.Equal(new Matrix4x4(0f, 2f, 0f, 0f, -2f, 0f, 0f, 0f, 0f, 0f, 2f, 0f, 1f, 2f, 3f, 1f), turned);
        var r = NifSkinFixture.QuarterTurnAboutZ;
        var untransposed = new Matrix4x4(2f * r[0], 2f * r[1], 2f * r[2], 0f, 2f * r[3], 2f * r[4], 2f * r[5], 0f,
            2f * r[6], 2f * r[7], 2f * r[8], 0f, 1f, 2f, 3f, 1f);
        Assert.NotEqual(untransposed, turned);

        var nearly = skin.InverseBindMatrices[2];
        Assert.Equal(MathF.BitIncrement(1f), nearly.M33);
        Assert.Equal(new Vector3(0.5f, 0f, 0f), nearly.Translation);
        var orthonormalized = NifModelTransform.Resolve(new Vector3(0.5f, 0f, 0f), NifSkinFixture.NearlyIdentity, 1f);
        Assert.Equal(NifModelTransformKind.Trs, orthonormalized.Kind);
        Assert.Equal(1f, orthonormalized.Matrix.M33);
        Assert.NotEqual(orthonormalized.Matrix, nearly);
    }

    /// <summary>
    ///     A non-identity overall Skin Transform (the armor case, a translation of (0, -0.80, -0.31)) is kept in native
    ///     state and reported, and the inverse binds are the per-bone transforms alone. Control: folding it in would change
    ///     the binds, which stay bit-identical to the identity-overall fixture's; that fixture reports nothing.
    /// </summary>
    [Fact]
    public void OverallTransform_IsNative_Reported_AndNotFolded()
    {
        var translated = Read(new NifSkinFixture { OverallTranslation = (0f, -0.8f, -0.31f) }.Build()).Document;
        var identity = Read(new NifSkinFixture().Build()).Document;

        Assert.Contains(translated.Diagnostics, d => d.Code == NifModelSkinReader.OverallTransformDiagnostic);
        Assert.DoesNotContain(identity.Diagnostics, d => d.Code == NifModelSkinReader.OverallTransformDiagnostic);
        Assert.Equal(identity.Skins[0].InverseBindMatrices, translated.Skins[0].InverseBindMatrices);

        var overall = JsonNode.Parse(Assert.Single(Rows(translated, NifModelSkinReader.SkinKind)).PayloadJson)!
            ["overallTransform"]!;
        Assert.False((bool)overall["identity"]!);
        Assert.False((bool)overall["foldedIntoInverseBinds"]!);
        Assert.Equal([0f, -0.8f, -0.31f], overall["translation"]!.AsArray().Select(v => (float)v!));
        SceneValidation.ValidateStructure(translated);
    }

    /// <summary>
    ///     Cut-2 package K5: a 12-slot palette that names four bones three times each ([Bip01, Bone A, Bone B, Bone C] x 3,
    ///     the shape of the retail Skyrim SE tree palettes) with bit-identical Skin Transforms per bone merges into four
    ///     joints, each at its bone's first slot with that slot's inverse bind, and a vertex's weights over two slots of one
    ///     bone are summed: vertex 0 has 0.25 (slot 0) + 0.5 (slot 4) on joint 0, vertex 3 has 0.375 (slot 7) + 0.625
    ///     (slot 11) on joint 3. The file reads, the skin is typed, the merge diagnostic and the slot map are recorded.
    ///     Control: the 4-slot palette of the same bones, transforms and summed weights gives the same joints and inverse
    ///     binds.
    /// </summary>
    [Fact]
    public void RepeatedBonesWithIdenticalTransforms_MergeIntoOneJointEach()
    {
        var result = Read(RepeatedPalette(null, null).Build());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        var skin = Assert.Single(document.Skins);
        Assert.Equal([1, 2, 3, 5], skin.JointNodeIndices);
        var control = Assert.Single(Read(new NifSkinFixture
        {
            Bones = [1, 2, 3, 8],
            RootChildren = [1, NifSkinFixture.ShapeBlock, 8],
            BoneData =
            [
                Bone(RepeatedTransforms[0], [(0, 0.75f)]), Bone(RepeatedTransforms[1], [(0, 0.25f), (1, 1f)]),
                Bone(RepeatedTransforms[2], [(2, 1f)]), Bone(RepeatedTransforms[3], [(3, 1f)])
            ],
            ExtraBlocks = builder => AddNode(builder, builder.AddString("Bone C"), [])
        }.Build()).Document.Skins);
        Assert.Equal(control.JointNodeIndices, skin.JointNodeIndices);
        Assert.Equal(control.InverseBindMatrices, skin.InverseBindMatrices);

        var influences = Assert.IsType<SceneSkinInfluences>(Assert.Single(document.Meshes[0].Primitives).SkinInfluences);
        Assert.Equal(3, influences.InfluencesPerVertex);
        Assert.Equal([0, 1, 0, 1, 0, 0, 2, 0, 0, 3, 0, 0], influences.JointIndices);
        Assert.Equal([0.75f, 0.25f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f], influences.Weights);

        Assert.Single(document.Diagnostics, d => d.Code == NifModelSkinReader.MergedRepeatedJointsDiagnostic);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:6").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:7").Kind);
        var payload = JsonNode.Parse(Assert.Single(Rows(document, NifModelSkinReader.SkinKind)).PayloadJson)!;
        Assert.Equal([0, 1, 2, 3], payload["jointSlots"]!.AsArray().Select(v => (int)v!));
        Assert.Equal(12, payload["jointBlocks"]!.AsArray().Count);
    }

    /// <summary>
    ///     Cut-2 package K5: slot 8 names Bip01 again with a Skin Transform two units of translation from slot 0's (the
    ///     retail case: one bind per partition, translation only), so it becomes a proxy joint: node 6, "Bip01#slot8", a
    ///     Helper child of Bip01 appended after the walked nodes with the identity local transform and slot 8's inverse
    ///     bind. Its world is Bip01's bit for bit, so skinning through it is Bip01's world times slot 8's Skin Transform.
    ///     Vertex 0 is weighted across a merged slot pair (0 and 4, summed on joint 0) and the proxy slot (joint 4); its
    ///     skinned rest position equals the engine's sum over the stored slots, w x (s R v + t), the bones' worlds being
    ///     the identity. The slots bit-identical to their bone's first slot still merge.
    /// </summary>
    [Fact]
    public void RepeatedBoneWithADifferentTranslation_BecomesAProxyJoint()
    {
        var result = Read(RepeatedPalette((2f, 0f, -1f), [(0, 0.5f)]).Build());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        var skin = Assert.Single(document.Skins);
        Assert.Equal([1, 2, 3, 5, 6], skin.JointNodeIndices);
        var proxy = document.Nodes[6];
        Assert.Equal("Bip01" + NifModelSkinReader.ProxyNameSlotSeparator + "8", proxy.Name);
        Assert.Equal(SceneNodeRole.Helper, proxy.Role);
        Assert.Equal(Matrix4x4.Identity, proxy.LocalTransform);
        Assert.Null(proxy.MeshIndex);
        Assert.Equal([2, 3, 6], document.Nodes[1].Children);
        Assert.Equal(SceneNodeRole.Joint, document.Nodes[1].Role);

        var world = WorldMatrices(document);
        Assert.Equal(world[1], world[6]);
        var influences = Assert.IsType<SceneSkinInfluences>(Assert.Single(document.Meshes[0].Primitives).SkinInfluences);
        Assert.Equal(4, influences.InfluencesPerVertex);
        Assert.Equal([0, 4, 1, 0, 1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0], influences.JointIndices);
        Assert.Equal([0.75f, 0.5f, 0.25f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f], influences.Weights);
        Assert.Equal(new Vector3(1.25f, 0.5f, -0.5f), Skinned(document, skin, influences, world, 0));
        Assert.Equal(new Vector3(1f, 2f, 0f), Skinned(document, skin, influences, world, 3));

        Assert.Contains(document.Diagnostics, d => d.Code == NifModelSkinReader.ProxyJointsDiagnostic);
        Assert.Contains(document.Diagnostics, d => d.Code == NifModelSkinReader.MergedRepeatedJointsDiagnostic);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:6").Kind);
        var payload = JsonNode.Parse(Assert.Single(Rows(document, NifModelSkinReader.SkinKind)).PayloadJson)!;
        Assert.Equal([0, 1, 2, 3, 8], payload["jointSlots"]!.AsArray().Select(v => (int)v!));
        var recorded = Assert.Single(payload["proxyJoints"]!.AsArray())!;
        Assert.Equal(6, (int)recorded["node"]!);
        Assert.Equal(8, (int)recorded["slot"]!);
        Assert.Equal(0, (int)recorded["boneFirstSlot"]!);
        Assert.True((bool)recorded["translationOnlyDifference"]!);
    }

    /// <summary>
    ///     Cut-2 package K5: the merge criterion is bit identity. Slot 8's translation z one ulp from slot 0's is not
    ///     merged: it is a proxy joint (node 6). Control: the bit-identical slots 4 to 7 and 9 to 11 still merge.
    /// </summary>
    [Fact]
    public void RepeatedBoneOneUlpApart_IsAProxyNotAMerge()
    {
        var document = Read(RepeatedPalette((0f, 0f, MathF.BitIncrement(-1f)), null).Build()).Document;
        SceneValidation.ValidateStructure(document);

        Assert.Equal([1, 2, 3, 5, 6], Assert.Single(document.Skins).JointNodeIndices);
        Assert.Equal(SceneNodeRole.Helper, document.Nodes[6].Role);
        var diagnostic = Assert.Single(document.Diagnostics, d => d.Code == NifModelSkinReader.ProxyJointsDiagnostic);
        Assert.Contains("slots 8 ", DiagnosticText(diagnostic), StringComparison.Ordinal);
        Assert.Contains(document.Diagnostics, d => d.Code == NifModelSkinReader.MergedRepeatedJointsDiagnostic);
    }

    /// <summary>
    ///     The merge itself: lanes from two different slots of one joint sum into the first lane (later lanes removed and
    ///     the row padded), lanes of a single stored slot are left as stored (an authored duplicate is not merged), and a
    ///     padding lane stays padding. The grouping: bit-identical slots of one bone share a joint, a differing slot is a
    ///     proxy joint. Control: a palette without repeats is not grouped.
    /// </summary>
    [Fact]
    public void MergeRepeatedJoints_SumsOnlyAcrossSlots()
    {
        int[] slotToJoint = [0, 1, 0, 1];
        var influences = new SceneSkinInfluences(3, [2, 0, 1, 1, 1, 0, 3, 1, 0], [0.5f, 0.25f, 0.25f, 0.5f, 0.5f, 0f,
            0.75f, 0.25f, 0f]);
        var (merged, facts) = NifModelSkinReader.MergeRepeatedJoints(influences, slotToJoint);

        Assert.Equal([0, 1, 0, 1, 1, 0, 1, 0, 0], merged.JointIndices);
        Assert.Equal([0.75f, 0.25f, 0f, 0.5f, 0.5f, 0f, 1f, 0f, 0f], merged.Weights);
        Assert.Equal(2, (int)facts["verticesSummed"]!);

        var same = NifModelSkinReader.GroupPalette([7, 9, 7, 9], static (_, _) => true)!;
        Assert.Equal([0, 1, 0, 1], same.SlotToJoint);
        Assert.Equal([false, false], same.IsProxy);
        Assert.Equal([2, 3], same.MergedSlots);
        var differing = NifModelSkinReader.GroupPalette([7, 9, 7, 9], static (_, _) => false)!;
        Assert.Equal([0, 1, 2, 3], differing.SlotToJoint);
        Assert.Equal([false, false, true, true], differing.IsProxy);
        Assert.Equal([2, 3], differing.ProxySlots);
        Assert.Null(NifModelSkinReader.GroupPalette([7, 9, 8], static (_, _) => true));
    }

    /// <summary>The four Skin Transforms (rotation, translation, scale) of the repeated-palette fixtures.</summary>
    private static readonly (float[] Rotation, (float X, float Y, float Z) Translation, float Scale)[] RepeatedTransforms =
    [
        (NifTestBlockLayouts.Identity, (0f, 0f, -1f), 1f),
        (NifSkinFixture.QuarterTurnAboutZ, (1f, 2f, 3f), 2f),
        (NifSkinFixture.NearlyIdentity, (0.5f, 0f, 0f), 1f),
        (NifTestBlockLayouts.Identity, (0f, 1f, 0f), 1f)
    ];

    /// <summary>
    ///     The palette [Bip01, Bone A, Bone B, Bone C] x 3 (blocks 1, 2, 3 and the extra block 8 under the root), slot k
    ///     carrying transform k mod 4; with <paramref name="slot8Translation" /> set, slot 8 (Bip01's third slot) takes
    ///     that translation instead of slot 0's (0, 0, -1), and <paramref name="slot8Weights" /> its weights.
    /// </summary>
    private static NifSkinFixture RepeatedPalette((float X, float Y, float Z)? slot8Translation,
        (ushort Vertex, float Weight)[]? slot8Weights)
    {
        (ushort, float)[][] weights =
        [
            [(0, 0.25f)], [], [(2, 1f)], [], [(0, 0.5f)], [], [], [(3, 0.375f)], [], [(0, 0.25f), (1, 1f)], [],
            [(3, 0.625f)]
        ];
        var bones = new NifTestSkinBone[12];
        for (var slot = 0; slot < bones.Length; slot++)
        {
            var transform = RepeatedTransforms[slot % 4];
            if (slot == 8 && slot8Translation is { } translation)
            {
                transform.Translation = translation;
            }

            bones[slot] = Bone(transform, slot == 8 && slot8Weights is { } extra ? extra : weights[slot]);
        }

        return new NifSkinFixture
        {
            Bones = [1, 2, 3, 8, 1, 2, 3, 8, 1, 2, 3, 8],
            RootChildren = [1, NifSkinFixture.ShapeBlock, 8],
            BoneData = bones,
            ExtraBlocks = builder => AddNode(builder, builder.AddString("Bone C"), [])
        };
    }

    /// <summary>Each node's world matrix (row vectors: local times the parent's world), from the document hierarchy.</summary>
    private static Matrix4x4[] WorldMatrices(ModelDocument document)
    {
        var parent = new int[document.Nodes.Count];
        Array.Fill(parent, -1);
        for (var node = 0; node < document.Nodes.Count; node++)
        {
            foreach (var child in document.Nodes[node].Children)
            {
                parent[child] = node;
            }
        }

        var world = new Matrix4x4[document.Nodes.Count];
        for (var node = 0; node < world.Length; node++)
        {
            world[node] = parent[node] < 0
                ? document.Nodes[node].LocalTransform
                : document.Nodes[node].LocalTransform * world[parent[node]];
        }

        return world;
    }

    /// <summary>A vertex's skinned position: the sum of w x (v times inverse bind times joint world), Shared's contract.</summary>
    private static Vector3 Skinned(ModelDocument document, SceneSkin skin, SceneSkinInfluences influences,
        Matrix4x4[] world, int vertex)
    {
        var position = Assert.Single(document.Meshes[0].Primitives).Vertices[vertex].Position;
        var result = Vector3.Zero;
        for (var lane = 0; lane < influences.InfluencesPerVertex; lane++)
        {
            var joint = influences.JointIndices[vertex * influences.InfluencesPerVertex + lane];
            var weight = influences.Weights[vertex * influences.InfluencesPerVertex + lane];
            if (weight != 0f)
            {
                result += weight * Vector3.Transform(position,
                    skin.InverseBindMatrices[joint] * world[skin.JointNodeIndices[joint]]);
            }
        }

        return result;
    }

    private static NifTestSkinBone Bone((float[] Rotation, (float X, float Y, float Z) Translation, float Scale) transform,
        (ushort Vertex, float Weight)[] weights)
    {
        return new NifTestSkinBone
        {
            Rotation = transform.Rotation,
            Translation = transform.Translation,
            Scale = transform.Scale,
            Weights = weights
        };
    }

    /// <summary>
    ///     A bone that is not placed in the scene graph cannot become a joint, so the skin is not typed: no palette, the
    ///     skin blocks NativeOnly with the unplaced-bone reason, the geometry placed unskinned (BMT's renderer tolerates
    ///     such a bone instead of failing). Control: the same bone placed under the root types the skin and resolves to
    ///     its occurrence.
    /// </summary>
    [Fact]
    public void BoneOutsideTheScene_LeavesTheSkinUntyped()
    {
        static NifSkinFixture Fixture(int[] rootChildren)
        {
            return new NifSkinFixture
            {
                Bones = [1, 2, 8],
                RootChildren = rootChildren,
                ExtraBlocks = builder => AddNode(builder, builder.AddString("Loose"), [])
            };
        }

        var unplaced = Read(Fixture([1, 4]).Build());
        Assert.Empty(unplaced.Document.Skins);
        Assert.All(unplaced.Document.Nodes, node => Assert.Null(node.SkinIndex));
        foreach (var identity in new[] { "block:6", "block:7" })
        {
            var row = unplaced.Coverage.GetClassification(identity);
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
            Assert.Equal(NifModelCoverage.SkinUnplacedBoneReason, row.Reason);
        }

        SceneValidation.ValidateStructure(unplaced.Document);

        var placed = Read(Fixture([1, 4, 8]).Build()).Document;
        Assert.Equal("Loose", placed.Nodes[5].Name);
        Assert.Equal([1, 2, 5], placed.Skins[0].JointNodeIndices);
        SceneValidation.ValidateStructure(placed);
    }

    /// <summary>
    ///     Bone B is instanced under Bip01 and under Other. With Bip01 as the skeleton root it resolves to the occurrence
    ///     under Bip01. Control: with the scene root as skeleton root both occurrences qualify, which is ambiguous and
    ///     throws.
    /// </summary>
    [Fact]
    public void InstancedBone_ResolvesToTheOccurrenceUnderTheSkeletonRoot()
    {
        static NifSkinFixture Fixture(int skeletonRoot)
        {
            return new NifSkinFixture
            {
                SkeletonRoot = skeletonRoot,
                RootChildren = [1, 4, 8],
                ExtraBlocks = builder => AddNode(builder, builder.AddString("Other"), [3])
            };
        }

        var document = Read(Fixture(1).Build()).Document;

        Assert.Equal(["Scene Root", "Bip01", "Bone A", "Bone B", "Body", "Other", "Bone B"],
            document.Nodes.Select(n => n.Name));
        var skin = Assert.Single(document.Skins);
        Assert.Equal([1, 2, 3], skin.JointNodeIndices);
        Assert.Equal(1, skin.SkeletonRootNodeIndex);
        Assert.Equal(SceneNodeRole.Transform, document.Nodes[6].Role);
        SceneValidation.ValidateStructure(document);

        var error = Assert.Throws<InvalidDataException>(() => Read(Fixture(0).Build()));
        Assert.Contains("ambiguous", error.Message);
    }

    /// <summary>
    ///     Big-endian PC-layout skin data decodes to the same palette, binds and influences bit for bit. Control: a
    ///     NiSkinData body laid out in the other byte order no longer decodes exactly, and a typed skin refuses it.
    /// </summary>
    [Fact]
    public void BigEndian_PcLayoutSkin_DecodesIdentically()
    {
        var little = Read(new NifSkinFixture().Build()).Document;
        var big = Read(new NifSkinFixture { BigEndian = true }.Build()).Document;

        Assert.Equal(little.Skins[0].JointNodeIndices, big.Skins[0].JointNodeIndices);
        Assert.Equal(little.Skins[0].InverseBindMatrices, big.Skins[0].InverseBindMatrices);
        var littleInfluences = PrimitiveOf(little, "Body").SkinInfluences!;
        var bigInfluences = PrimitiveOf(big, "Body").SkinInfluences!;
        Assert.Equal(littleInfluences.InfluencesPerVertex, bigInfluences.InfluencesPerVertex);
        Assert.Equal(littleInfluences.JointIndices, bigInfluences.JointIndices);
        Assert.Equal(littleInfluences.Weights.Select(BitConverter.SingleToUInt32Bits),
            bigInfluences.Weights.Select(BitConverter.SingleToUInt32Bits));

        Assert.Throws<InvalidDataException>(() =>
            Read(new NifSkinFixture { BigEndian = true, SkinDataInTheWrongByteOrder = true }.Build()));
        Assert.Throws<InvalidDataException>(() =>
            Read(new NifSkinFixture { SkinDataInTheWrongByteOrder = true }.Build()));
    }

    /// <summary>
    ///     A skinned shape whose packed block declares no channel is packed geometry of an unknown layout: its skin
    ///     blocks take the packed geometry's reason, no skin is typed and the bones keep their Transform role. Control:
    ///     the inline form types both skin blocks (the known packed layouts are typed in NifModelPackedGeometryTests).
    /// </summary>
    [Fact]
    public void PackedGeometrySkin_OfUnknownLayout_StaysNativeOnly_WithThePackedReason()
    {
        var packed = Read(new NifSkinFixture
        {
            AdditionalData = NifSkinFixture.PartitionBlock,
            ExtraBlocks = builder => builder.AddBlock("BSPackedAdditionalGeometryData",
                w => NifTestBlockLayouts.EmptyAdditionalGeometryData(w, 4))
        }.Build());

        Assert.Empty(packed.Document.Skins);
        Assert.Null(packed.Document.Nodes[4].SkinIndex);
        Assert.Equal(SceneNodeRole.Transform, packed.Document.Nodes[1].Role);
        foreach (var identity in new[] { "block:4", "block:5", "block:6", "block:7" })
        {
            var row = packed.Coverage.GetClassification(identity);
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
            Assert.Equal(NifModelCoverage.PackedLayoutUnknownReason, row.Reason);
        }

        SceneValidation.ValidateStructure(packed.Document);

        var inline = Read(new NifSkinFixture().Build());
        Assert.Equal(ModelSourceCoverageKind.Typed, inline.Coverage.GetClassification("block:6").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, inline.Coverage.GetClassification("block:7").Kind);
    }
}
