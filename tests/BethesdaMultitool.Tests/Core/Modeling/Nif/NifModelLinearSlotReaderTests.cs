using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.RealAsset;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelAnimationReaderTestSupport;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Exact-rest B1 through the real reader contract: a NiNode whose stored rotation is not orthonormal is read as its
///     stored linear-slot components (<see cref="SceneNode.LocalLinearTrs" />), so the channels that drive it find
///     explicit bases (RE-29: a driven rotation replaces the whole stored matrix, a translation or scale leaves it). The
///     free-running clip's rotation start is reported (<see cref="NifModelLinearSlotDiagnostics" />). Synthetic files
///     written field by field (nif.xml, never the reader's own decoder); every test fails on the reader before B1, which
///     wrote the node matrix-only, and each carries a control.
/// </summary>
public sealed class NifModelLinearSlotReaderTests
{
    /// <summary>The engine's absent-channel sentinel, -FLT_MAX (bits 0xFF7FFFFF).</summary>
    private const float Sentinel = -float.MaxValue;

    private const string KfPath = "meshes/creatures/foo/idleanims/special.kf";
    private const string SkeletonPath = "skel/custom.nif";

    /// <summary>
    ///     A stored rotation that is not orthonormal, rows (1.5, 0, 0), (0, 1, 0), (0, 0, 1): E = 1.25. The rotation of
    ///     the identity quaternion departs from it by 0.5.
    /// </summary>
    private static readonly float[] Stretched = [1.5f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    /// <summary>
    ///     Rotation keys on the stretched node: the free-running clip validates, the node keeps its stored components
    ///     bit for bit, rest is the stored matrix, the first frame replaces the slot with the first rotation (identity),
    ///     and the reader reports the departure (0.5) and E (1.25). Controls: the same node rebuilt matrix-only with an
    ///     equal LocalTransform is refused with Shared's unchanged message, and the same file over an identity rotation
    ///     gives TRS components and no diagnostic. Fails before B1 at validation: the node was matrix-only.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RotationKeys_OnAStretchedNode_KeepTheStoredComponents_AndReportTheClipStart(bool bigEndian)
    {
        var document = Read(Embedded(bigEndian, Stretched, RotationInterpolator, RotationKeys)).Document;

        SceneValidation.ValidateStructure(document);
        var bone = document.Nodes[1];
        Assert.Null(bone.LocalTrs);
        var linear = Assert.NotNull(bone.LocalLinearTrs);
        Assert.Equal(new Matrix4x4(1.5f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f),
            linear.RotationSlot);
        Assert.Equal(new Vector3(1f, 2f, 3f), linear.Translation);
        Assert.Equal(Vector3.One, linear.Scale);
        Assert.Equal(linear.ToMatrix(), bone.LocalTransform);
        var clip = Assert.Single(document.Animations);
        Assert.Equal(NifModelAnimationReader.ControllersClipName, clip.Name);
        Assert.Single(clip.TransformTracks, static track =>
            track.NodeIndex == 1 && track.Property == SceneTransformProperty.Rotation &&
            track.State == SceneAnimationChannelState.Keyed);

        var diagnostic = Assert.Single(document.Diagnostics,
            static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
        var text = DiagnosticText(diagnostic);
        Assert.Contains("Block 1 (NiNode) 'Bone', node 1", text, StringComparison.Ordinal);
        Assert.Contains("(E = 1.25)", text, StringComparison.Ordinal);
        Assert.Contains("departs from the stored slot by up to 0.5 per element", text, StringComparison.Ordinal);

        var (rest, first) = RestAndFirstFrame(document, 1, 0f);
        Assert.Equal(bone.LocalTransform, rest);
        Assert.Equal(Matrix4x4.CreateTranslation(1f, 2f, 3f), first);

        var demoted = new ModelDocument("nif", "demoted", document.Scenes,
            [document.Nodes[0], new SceneNode(bone.Name, bone.LocalTransform, bone.Children)], [],
            animations: document.Animations);
        var refusal = Assert.Throws<InvalidDataException>(() => SceneValidation.ValidateStructure(demoted));
        Assert.Equal(
            "Transform channels require explicit authored base components; matrix decomposition is not implicit.",
            refusal.Message);

        var orthonormal = Read(Embedded(bigEndian, NifTestBlockLayouts.Identity, RotationInterpolator, RotationKeys))
            .Document;
        Assert.NotNull(orthonormal.Nodes[1].LocalTrs);
        Assert.Null(orthonormal.Nodes[1].LocalLinearTrs);
        Assert.DoesNotContain(orthonormal.Diagnostics, static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
    }

    /// <summary>
    ///     A <c>.kf</c> driving the same stretched pelvis is read over the skeleton with the skeleton read's components
    ///     bit for bit, validates, and is not reported (a binding normalizes as Shared does, RE-29 Q3c). Control: the
    ///     skeleton read itself carries the same components, and over an identity pelvis the stream reads TRS. Fails
    ///     before B1: the pelvis had no linear-slot components and validation refused the stream's document.
    /// </summary>
    [Fact]
    public void KfOverTheSameSkeleton_CarriesIdenticalComponents_AndNoDiagnostic()
    {
        var skeleton = Skeleton(Stretched);
        var expected = Assert.NotNull(Read(skeleton).Document.Nodes[1].LocalLinearTrs);

        var document = ReadKf(skeleton).Document;

        SceneValidation.ValidateStructure(document);
        var pelvis = Assert.Single(document.Nodes, static node => node.Name == NifModelKfFixtures.PelvisName);
        var linear = Assert.NotNull(pelvis.LocalLinearTrs);
        Assert.Equal(Elements(expected.RotationSlot).Select(BitConverter.SingleToUInt32Bits),
            Elements(linear.RotationSlot).Select(BitConverter.SingleToUInt32Bits));
        Assert.Equal(expected.Translation, linear.Translation);
        Assert.Equal(expected.Scale, linear.Scale);
        Assert.Contains(Assert.Single(document.Animations).TransformTracks, static track =>
            track.NodeIndex == 1 && track.Property == SceneTransformProperty.Rotation &&
            track.State == SceneAnimationChannelState.Keyed);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);

        var control = ReadKf(Skeleton(NifTestBlockLayouts.Identity)).Document;
        var controlPelvis = Assert.Single(control.Nodes, static node => node.Name == NifModelKfFixtures.PelvisName);
        Assert.NotNull(controlPelvis.LocalTrs);
        Assert.Null(controlPelvis.LocalLinearTrs);
    }

    /// <summary>
    ///     A free-running clip that drives only translation (the rotation static is the sentinel) keeps the stored slot on
    ///     every frame, exactly as the engine leaves the stored matrix (RE-29 Q4), so nothing is reported; a constant
    ///     rotation (a valid static, no keys) replaces the slot and is reported. Controls: the translation-only frame's
    ///     linear part is the stored slot bit for bit while its translation is the sample; the constant clip's frame is the
    ///     rotation's. Fails before B1 at validation: the node was matrix-only.
    /// </summary>
    [Fact]
    public void TranslationOnlyClip_KeepsTheStoredSlot_ConstantRotationReplacesIt()
    {
        var translationOnly = Read(Embedded(false, Stretched, SentinelInterpolator, TranslationKeys)).Document;

        SceneValidation.ValidateStructure(translationOnly);
        Assert.NotNull(translationOnly.Nodes[1].LocalLinearTrs);
        Assert.DoesNotContain(translationOnly.Diagnostics,
            static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
        Assert.DoesNotContain(Assert.Single(translationOnly.Animations).TransformTracks, static track =>
            track.Property == SceneTransformProperty.Rotation && track.State != SceneAnimationChannelState.NotDriven);
        var (_, end) = RestAndFirstFrame(translationOnly, 1, 1f);
        Assert.Equal(new Matrix4x4(1.5f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 4f, 5f, 6f, 1f), end);

        var constant = Read(Embedded(false, Stretched, RotationInterpolator, NoKeys)).Document;

        SceneValidation.ValidateStructure(constant);
        Assert.Single(Assert.Single(constant.Animations).TransformTracks, static track =>
            track.NodeIndex == 1 && track.Property == SceneTransformProperty.Rotation &&
            track.State == SceneAnimationChannelState.Constant);
        var diagnostic = Assert.Single(constant.Diagnostics,
            static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
        Assert.Contains("departs from the stored slot by up to 0.5 per element", DiagnosticText(diagnostic),
            StringComparison.Ordinal);
        var (_, constantFrame) = RestAndFirstFrame(constant, 1, 0f);
        Assert.Equal(Matrix4x4.CreateTranslation(1f, 2f, 3f), constantFrame);
    }

    /// <summary>
    ///     A rotation-accumulation interpolator stays untyped with its RE reason, so no channel reaches the linear slot
    ///     through an engine path that decomposes the node's matrix (RE-29 Q6d); the node still keeps its stored
    ///     components and is not reported. Fails before B1: the node was matrix-only.
    /// </summary>
    [Fact]
    public void RotationAccumulationInterpolator_StaysUntyped_OverTheStoredComponents()
    {
        var result = Read(Embedded(false, Stretched, RotationInterpolator, RotationKeys,
            "BSRotAccumTransfInterpolator"));

        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.NotNull(document.Nodes[1].LocalLinearTrs);
        Assert.All(document.Animations, static clip =>
        {
            Assert.DoesNotContain(clip.TransformTracks, static track => track.NodeIndex == 1);
            Assert.DoesNotContain(clip.EulerRotationTracks, static track => track.NodeIndex == 1);
        });
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
        Assert.Contains(result.Coverage.Classifications, static row =>
            row.Reason?.Contains(NifModelAnimationReasons.RotationAccumulation, StringComparison.Ordinal) == true);
    }

    /// <summary>
    ///     0 NiNode Root [1]; 1 NiNode Bone at translation (1, 2, 3) with the given stored rotation and controller 2;
    ///     2 an active, free-running CLAMP NiTransformController on Bone through interpolator 3 over NiTransformData 4.
    /// </summary>
    private static byte[] Embedded(bool bigEndian, float[] rotation, Func<int, Action<NifTestBlockWriter>> interpolator,
        Action<NifTestBlockWriter> data, string interpolatorType = "NiTransformInterpolator")
    {
        var builder = new NifTestFileBuilder(bigEndian, Bs);
        var root = builder.AddString("Root");
        var bone = builder.AddString("Bone");
        Add(builder, 0, "NiNode", Node(root, [1]));
        Add(builder, 1, "NiNode", w => NifTestBlockLayouts.NodeWithTail(w, Bs, bone, [], static _ => { },
            translation: (1f, 2f, 3f), rotation: rotation, controller: 2));
        Add(builder, 2, "NiTransformController", TransformControllerBlock(1, 3, Active | ClampCycle));
        Add(builder, 3, interpolatorType, interpolator(4));
        Add(builder, 4, "NiTransformData", data);
        return builder.Build();
    }

    /// <summary>A skeleton: 0 NiNode 'Bip01' over 1 NiNode 'Bip01 Pelvis' at (1, 2, 3), stored rotation as given.</summary>
    private static byte[] Skeleton(float[] rotation)
    {
        var builder = new NifTestFileBuilder(false, Bs);
        var root = builder.AddString(NifModelKfFixtures.RootName);
        var pelvis = builder.AddString(NifModelKfFixtures.PelvisName);
        Add(builder, 0, "NiNode", Node(root, [1]));
        Add(builder, 1, "NiNode", w => NifTestBlockLayouts.NodeWithTail(w, Bs, pelvis, [], static _ => { },
            translation: (1f, 2f, 3f), rotation: rotation));
        return builder.Build();
    }

    /// <summary>A <c>.kf</c>: 0 NiControllerSequence 'Idle' driving 'Bip01 Pelvis' through 1 over rotation keys 2.</summary>
    private static ModelReadResult ReadKf(byte[] skeleton)
    {
        var builder = new NifTestFileBuilder(false, Bs);
        var idle = builder.AddString("Idle");
        var type = builder.AddString(TransformController);
        var pelvis = builder.AddString(NifModelKfFixtures.PelvisName);
        Add(builder, 0, "NiControllerSequence", Sequence(idle, [Controlled(1, pelvis, type)]));
        Add(builder, 1, "NiTransformInterpolator", RotationInterpolator(2));
        Add(builder, 2, "NiTransformData", RotationKeys);
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.SkeletonOption] = SkeletonPath
        };
        return ReadWith(builder.Build(), NifModelKfFixtures.OneFile(SkeletonPath, skeleton), path: KfPath,
            options: options);
    }

    /// <summary>
    ///     An NiTransformInterpolator whose translation and scale statics are the sentinel and whose rotation static is
    ///     the valid identity (w, x, y, z = 1, 0, 0, 0): with no rotation keys it is a constant rotation.
    /// </summary>
    private static Action<NifTestBlockWriter> RotationInterpolator(int data)
    {
        return w => w.F32s(Sentinel, Sentinel, Sentinel).F32s(1f, 0f, 0f, 0f).F32(Sentinel).Ref(data);
    }

    /// <summary>An NiTransformInterpolator whose every static is the sentinel: only keyed channels drive.</summary>
    private static Action<NifTestBlockWriter> SentinelInterpolator(int data)
    {
        return w => w.F32s(Sentinel, Sentinel, Sentinel).F32s(Sentinel, Sentinel, Sentinel, Sentinel).F32(Sentinel)
            .Ref(data);
    }

    /// <summary>LINEAR rotation keys: identity at 0, a quarter turn about Z at 1; no translation or scale keys.</summary>
    private static void RotationKeys(NifTestBlockWriter w)
    {
        TransformData(LinearRotation((0f, 1f, 0f, 0f, 0f), (1f, MathF.Sqrt(0.5f), 0f, 0f, MathF.Sqrt(0.5f))))(w);
    }

    /// <summary>LINEAR translation keys (1, 2, 3) at 0 and (4, 5, 6) at 1; no rotation or scale keys.</summary>
    private static void TranslationKeys(NifTestBlockWriter w)
    {
        TransformData(NoRotation, (0f, 1f, 2f, 3f), (1f, 4f, 5f, 6f))(w);
    }

    /// <summary>No keys in any group.</summary>
    private static void NoKeys(NifTestBlockWriter w)
    {
        TransformData(NoRotation)(w);
    }

    /// <summary>
    ///     Node <paramref name="node" />'s local matrix at rest and at <paramref name="seconds" /> of clip 0, evaluated
    ///     over the reader's nodes carried as the cut-1b hops carry them (<see cref="Cut1bAnimationStage.Carry" />, which
    ///     keeps the linear-slot components).
    /// </summary>
    private static (Matrix4x4 RestPose, Matrix4x4 Frame) RestAndFirstFrame(ModelDocument document, int node, float seconds)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var carried = new ModelDocument("nif", "carried", document.Scenes,
            document.Nodes.Select(Cut1bAnimationStage.Carry).ToArray(), [], animations: document.Animations);
        var evaluator = new ScenePoseEvaluator(carried, cancellationToken);
        var pose = evaluator.CreateWorkspace(0, cancellationToken);
        evaluator.EvaluateRest(pose, cancellationToken);
        var rest = pose.LocalMatrices.Span[node];
        evaluator.EvaluateClip(pose, 0, seconds, cancellationToken);
        return (rest, pose.LocalMatrices.Span[node]);
    }

    private static float[] Elements(Matrix4x4 m)
    {
        return
        [
            m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24,
            m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44
        ];
    }
}
