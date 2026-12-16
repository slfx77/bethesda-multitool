// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Static native presentation remains separate from selectable clips and original export geometry.</summary>
public sealed class BethesdaViewerInitialHavokPoseTests
{
    /// <summary>Both skinning and rigid attachments use the prepared worlds before synchronous camera framing.</summary>
    [Fact]
    public void MaterializesInitialGeometryWithoutChangingRestGraphOrClipCatalog()
    {
        var (scene, _) = Fixture();
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(scene.AnimationClips);
        Assert.Empty(decoded.AnimationClips);
        Assert.Same(scene.InitialHavokPose, decoded.InitialHavokPose);
        Assert.Equal(new Vector3(10, 0, 0), posed.Mesh.Submeshes[0].Vertices[0].Position);
        Assert.Equal(new Vector3(19, 0, 0), posed.Mesh.Submeshes[1].Vertices[0].Position);
        Assert.Equal(new Vector3(10, 0, 0), posed.Bounds!.Value.Minimum);
        Assert.Equal(new Vector3(20, 1, 0), posed.Bounds.Value.Maximum);
        Assert.Equal(new Vector3(19, 0, 0), posed.InitialNodeWorlds![3].Translation);
        Assert.Equal(new Vector3(2, 0, 0), decoded.Nodes[1].WorldTransform.Translation);
        Assert.Equal(Vector3.Zero, decoded.Mesh.Submeshes[0].Vertices[0].Position);
        var refusal = Assert.Throws<NotSupportedException>(() => BethesdaViewerSceneGlbAdapter.ToGlbScene(scene));
        Assert.Contains("Bind Pose", refusal.Message, StringComparison.Ordinal);
        scene.InitialHavokPose = null; // An explicitly chosen original/bind-pose export remains available.
        Assert.Equal(new Vector3(2, 0, 0), BethesdaViewerSceneGlbAdapter.ToGlbScene(scene).Nodes[1].WorldTransform.Translation);
    }

    /// <summary>Authored visibility hides descendants and their bounds, while retaining viewer geometry for replacement.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(1f)]
    public void StaticVisibilityAndWorldDrawsUseTheSameFixedPose(float visibility)
    {
        var (scene, _) = Fixture(visibility);
        Assert.Throws<NotSupportedException>(() => BethesdaViewerSceneGlbAdapter.ToGlbScene(scene));
        var evaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            scene.Nodes.Select(node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(node => node.ParentIndex).ToArray(), null, scene.InitialHavokPose)!;
        Assert.Null(evaluator.Clip);
        var first = new Matrix4x4[scene.Nodes.Count];
        var later = new Matrix4x4[scene.Nodes.Count];
        var visible = new bool[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0, first);
        evaluator.EvaluateNodeWorlds(100, later);
        evaluator.EvaluateNodeVisibility(100, visible);
        Assert.Equal(first, later);
        Assert.Equal(visibility != 0, visible[2]);
        Assert.Equal(visibility != 0, visible[3]);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        Assert.Equal(visibility != 0, posed.IsPartVisible(1));
        Assert.Equal(3, posed.Mesh.Submeshes[1].Indices.Length);
        Assert.Equal(visibility == 0 ? 11f : 20f, posed.Bounds!.Value.Maximum.X);
        var actor = new WorldActorDefinition("ACHR", 1, "test-actor", new("test.esm", "test.esm", 1,
            1, "NPC_", null, 0, 0));
        var world = WorldActorMeshDecoder12.Decode(new(actor, scene, []));
        Assert.Equal(visibility == 0 ? 0 : 3, world.Submeshes[1].Indices.Length);
        Assert.Equal(new Vector3(10, 0, 0), world.Submeshes[0].Vertices[0].Position);
    }

    /// <summary>Both an explicit HKX clip and an ordinary node clip suppress the separate hidden static pose.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectedClipTakesPrecedence(bool useHavok)
    {
        var (scene, original) = Fixture(0);
        var clip = useHavok
            ? new BethesdaViewerAnimationClip("Selected HKX", 0, original.Duration, false, [], [], [], HavokAnimation: original)
            : new BethesdaViewerAnimationClip("Selected node", 0, 1, false,
                [new(1, 1, 0, BethesdaViewerKeyInterpolation.Linear, [], BethesdaViewerKeyInterpolation.Linear,
                    [new(0, new Vector3(7, 0, 0))], BethesdaViewerKeyInterpolation.Linear, [])], [], []);
        scene.AnimationClips.Add(clip);
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        Assert.Single(decoded.AnimationClips);
        var evaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            decoded.Nodes.Select(node => node.LocalTransform).ToArray(),
            decoded.Nodes.Select(node => node.ParentIndex).ToArray(), clip, decoded.InitialHavokPose)!;
        Assert.Same(clip, evaluator.Clip);
        var worlds = new Matrix4x4[decoded.Nodes.Count];
        var visible = new bool[decoded.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0, worlds);
        evaluator.EvaluateNodeVisibility(0, visible);
        Assert.Equal(useHavok ? 2f : 7f, worlds[1].Translation.X);
        Assert.All(visible, value => Assert.True(value));
        var materialized = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Null(materialized.InitialNodeWorlds);
        Assert.Null(materialized.InitialNodeVisibility);
        Assert.Equal(new Vector3(2, 0, 0), materialized.Mesh.Submeshes[0].Vertices[0].Position);
    }

    /// <summary>A live binding or changed graph cannot masquerade as a source-qualified static pose.</summary>
    [Theory]
    [InlineData("live")]
    [InlineData("extent")]
    public void RejectsUnqualifiedInitialBinding(string mutation)
    {
        var (scene, original) = Fixture();
        if (mutation == "live") scene.InitialHavokPose = original;
        else scene.Nodes.RemoveAt(3);
        Assert.Throws<InvalidDataException>(() => BethesdaViewerSceneDecoder12.Decode(scene));
    }

    /// <summary>
    ///     A joint that the animation skeleton does not have keeps its own place below a bone that it has, as the tail bones
    ///     of Skyrim's Argonians and Khajiit do; a joint above every posed bone is still refused (the next test).
    /// </summary>
    [Fact]
    public void AJointOutsideTheAnimationSkeletonFollowsItsParent()
    {
        var (scene, original) = Fixture();
        Assert.DoesNotContain(3, original.BoundNodeIndices);
        scene.MeshParts[0].Skin!.JointNodeIndices[0] = 3;
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        var bind = scene.MeshParts[0].Skin!.InverseBindMatrices[0];
        var expected = Vector3.Transform(Vector3.Transform(Vector3.Zero, bind), posed.InitialNodeWorlds![3]);
        Assert.Equal(expected, posed.Mesh.Submeshes[0].Vertices[0].Position);
        Assert.Equal(new Vector3(19, 0, 0), posed.InitialNodeWorlds[3].Translation);
    }

    /// <summary>Partial geometry must fail instead of displaying an apparently valid bind-pose actor.</summary>
    [Theory]
    [InlineData("joint")]
    [InlineData("rigid")]
    [InlineData("indices")]
    public void RejectsIncompleteInitialActor(string mutation)
    {
        var (scene, _) = Fixture();
        if (mutation == "joint") scene.MeshParts[0].Skin!.JointNodeIndices[0] = 0;
        else if (mutation == "indices") scene.MeshParts[0].Submesh.Triangles[0] = 99;
        else scene.MeshParts[1] = new BethesdaViewerMeshPart
        {
            Name = "Unbound attachment", NodeIndex = 0, Submesh = Triangle()
        };
        Assert.Throws<InvalidDataException>(() =>
            BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene)));
    }

    /// <summary>One explicit update supplies both geometry and visibility, independent of read clocks and other evaluators.</summary>
    [Fact]
    public void NeutralPlaybackOwnsClocksAndSharesOneCompleteSample()
    {
        var counter = new SampleCounter();
        var definition = new OriginalSkyrimPoseDefinition([new MovingNode(counter)], [new(2, 0, 0, .9f)],
            0, .9f, ["synthetic selected graph"], ["No AI or gameplay transitions"]);
        var (scene, _) = Fixture(0, definition);
        var staticPose = scene.InitialHavokPose!;
        var source = staticPose.SelectNeutralPosePlayback();
        Assert.Throws<NotSupportedException>(() => source.SampleSource(.5f));
        Assert.Equal(2, staticPose.SampleSource(.5f).Transforms.Length);
        var clip = new BethesdaViewerAnimationClip("Explicit neutral", 0, .9f, false, [], [], [], HavokAnimation: source);
        var evaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            scene.Nodes.Select(node => node.LocalTransform).ToArray(), scene.Nodes.Select(node => node.ParentIndex).ToArray(),
            clip, staticPose)!;
        var worlds = new Matrix4x4[scene.Nodes.Count];
        var visible = new bool[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(500, worlds);
        evaluator.EvaluateNodeVisibility(17, visible);
        Assert.Equal(1, counter.Calls);
        Assert.Equal(10f, worlds[1].Translation.X);
        Assert.False(visible[2]);
        evaluator.AdvanceSource(.5f);
        evaluator.EvaluateNodeVisibility(900, visible);
        evaluator.EvaluateNodeWorlds(0, worlds);
        Assert.Equal(2, counter.Calls);
        Assert.Equal(12f, worlds[1].Translation.X);
        Assert.Equal(21f, worlds[3].Translation.X);
        Assert.True(visible[2]);
        Assert.True(visible[3]);
        Assert.Throws<NotSupportedException>(() => evaluator.AdvanceSource(.4f));
        evaluator.EvaluateNodeWorlds(100, worlds);
        Assert.Equal(12f, worlds[1].Translation.X);
        Assert.Equal(2, counter.Calls);
        var independent = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            scene.Nodes.Select(node => node.LocalTransform).ToArray(), scene.Nodes.Select(node => node.ParentIndex).ToArray(),
            clip, staticPose)!;
        independent.EvaluateNodeWorlds(100, worlds);
        Assert.Equal(10f, worlds[1].Translation.X);
        Assert.Equal(0d, independent.NeutralPosePlaybackElapsedSeconds);
        Assert.True(staticPose.IsInitialPose);
        Assert.Empty(scene.AnimationClips);
    }

    /// <summary>Presentation wrap and read-only pause frames do not rewind an explicit evaluator; restarting creates a fresh one.</summary>
    [Fact]
    public void NeutralPlaybackContinuesBeyondPresentationHorizonAndRestartsOnlyExplicitly()
    {
        var counter = new SampleCounter();
        var definition = new OriginalSkyrimPoseDefinition([new MovingNode(counter)], [new(2, 0, 0)],
            0, float.PositiveInfinity, ["synthetic selected graph"], ["Frozen actor inputs"]);
        var (scene, _) = Fixture(0, definition);
        var initial = scene.InitialHavokPose!;
        Assert.Equal(float.PositiveInfinity, initial.NeutralPosePlaybackEndExclusive);
        Assert.Equal(2f, initial.NeutralPosePlaybackDuration);
        var source = initial.SelectNeutralPosePlayback();
        Assert.Equal(2f, source.Duration);
        var clip = new BethesdaViewerAnimationClip("Explicit neutral", 0, source.Duration, true, [], [], [], HavokAnimation: source);
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        var locals = scene.Nodes.Select(node => node.LocalTransform).ToArray();
        var parents = scene.Nodes.Select(node => node.ParentIndex).ToArray();
        var evaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(locals, parents, clip, initial)!;
        for (var step = 0; step < 5; step++) evaluator.AdvanceSource(.5f);
        var worlds = new Matrix4x4[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0, worlds);
        Assert.Equal(2.5, evaluator.NeutralPosePlaybackElapsedSeconds);
        Assert.Equal(12f, worlds[1].Translation.X); // Only this leaf wrapped: local .5, not a new whole-pose activation.
        Assert.Equal(.5f, BethesdaViewerAnimationClockPolicy.GetDisplayTime(clip, window, 2.5f));
        var pausedCalls = counter.Calls;
        evaluator.EvaluateNodeWorlds(999, worlds);
        Assert.Equal(pausedCalls, counter.Calls);
        Assert.Equal(2.5, evaluator.NeutralPosePlaybackElapsedSeconds);
        evaluator.AdvanceSource(.25f); // Resume retains the existing clock.
        evaluator.EvaluateNodeWorlds(0, worlds);
        Assert.Equal(13f, worlds[1].Translation.X);
        Assert.Equal(2.75, evaluator.NeutralPosePlaybackElapsedSeconds);
        Assert.Equal(4f, BethesdaViewerAnimationClockPolicy.GetPlaybackStopClock(clip, window, 2.75f));
        var restarted = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(locals, parents, clip, initial)!;
        restarted.EvaluateNodeWorlds(0, worlds);
        Assert.Equal(0d, restarted.NeutralPosePlaybackElapsedSeconds);
        Assert.Equal(10f, worlds[1].Translation.X);
        Assert.Equal(2.75, evaluator.NeutralPosePlaybackElapsedSeconds);
    }

    /// <summary>A private skin uses its own fixed joints through the actor mount without changing source rest geometry.</summary>
    [Fact]
    public void FixedPrivateRigMaterializesItsSkinThroughTheActorMount()
    {
        var (scene, _) = PrivateFixture();
        var actor = scene.InitialHavokPose!;
        var attachment = PrivateBinding(scene);
        var rest = scene.Nodes.Select(node => node.LocalTransform).ToArray();
        scene.InitialHavokPose = actor.WithFixedAttachment(attachment, scene.Nodes, 2);

        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        Assert.Equal(new Vector3(27, 0, 0), posed.Mesh.Submeshes[2].Vertices[0].Position);
        Assert.Equal(new Vector3(28, 1, 0), posed.Bounds!.Value.Maximum);
        Assert.Equal(new Vector3(24, 0, 0), posed.InitialNodeWorlds![5].Translation);
        Assert.Equal(new Vector3(27, 0, 0), posed.InitialNodeWorlds[6].Translation);
        Assert.Equal(rest, scene.Nodes.Select(node => node.LocalTransform));
        Assert.Equal(new[] { 1, 2 }, actor.BoundNodeIndices);
        Assert.Equal(new[] { 1, 2, 5, 6 }, scene.InitialHavokPose.BoundNodeIndices);
        Assert.True(scene.InitialHavokPose.WritesNode(5));
        Assert.True(scene.InitialHavokPose.WritesNode(6));
        Assert.False(scene.InitialHavokPose.WritesNode(4)); // The authored model root retains its native local transform.
        Assert.Equal(-1, scene.InitialHavokPose.BoneForNode(5)); // It never becomes an actor-rig bone.
        Assert.Empty(scene.AnimationClips);
        Assert.Throws<NotSupportedException>(() => BethesdaViewerSceneGlbAdapter.ToGlbScene(scene));
        scene.FixedHavokAttachments = [attachment];
        scene.InitialHavokPose = null; // Explicit actor clips also retain private startup pose ownership.
        Assert.Throws<NotSupportedException>(() => BethesdaViewerSceneGlbAdapter.ToGlbScene(scene));
    }

    /// <summary>Neutral updates and explicit actor clips keep the private pose while preserving actor visibility.</summary>
    /// <param name="neutralPlayback">Whether to use the prepared actor's explicit source-update clock.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FixedPrivateRigFollowsTheSelectedActorWithoutResettingVisibility(bool neutralPlayback)
    {
        var counter = new SampleCounter();
        var definition = new OriginalSkyrimPoseDefinition([new MovingNode(counter)], [new(2, 0, 0, .9f)],
            0, .9f, ["synthetic selected graph"], ["No AI or gameplay transitions"]);
        var (scene, explicitActor) = PrivateFixture(0, definition);
        var attachment = PrivateBinding(scene);
        var composed = scene.InitialHavokPose!.WithFixedAttachment(attachment, scene.Nodes, 2);
        var source = neutralPlayback ? composed.SelectNeutralPosePlayback()
            : explicitActor.WithFixedAttachment(attachment, scene.Nodes, 2);
        var clip = new BethesdaViewerAnimationClip("Selected actor with private rig", 0, source.Duration,
            false, [], [], [], HavokAnimation: source);
        var evaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            scene.Nodes.Select(node => node.LocalTransform).ToArray(), scene.Nodes.Select(node => node.ParentIndex).ToArray(),
            clip, composed)!;
        var worlds = new Matrix4x4[scene.Nodes.Count];
        var visible = new bool[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0, worlds);
        evaluator.EvaluateNodeVisibility(0, visible);
        Assert.Equal(neutralPlayback ? 27f : 17f, worlds[6].Translation.X);
        Assert.Equal(!neutralPlayback, visible[2]);
        Assert.Equal(!neutralPlayback, visible[6]);
        if (neutralPlayback) evaluator.AdvanceSource(.5f);
        evaluator.EvaluateNodeWorlds(.5f, worlds);
        evaluator.EvaluateNodeVisibility(.5f, visible);
        Assert.Equal(neutralPlayback ? 29f : 17f, worlds[6].Translation.X);
        Assert.Equal(2f, worlds[5].Translation.X - worlds[4].Translation.X);
        Assert.Equal(3f, worlds[6].Translation.X - worlds[5].Translation.X);
        Assert.True(visible[2]);
        Assert.True(visible[6]);
        Assert.Equal(neutralPlayback ? 2 : 0, counter.Calls);
        Assert.Equal(new[] { 1, 2, 5, 6 }, source.BoundNodeIndices);
        Assert.Contains(attachment.SourceDigest, source.SourceDigest, StringComparison.Ordinal);
    }

    /// <summary>Only a complete, independently fixed private rig under the actor's actual mount can be composed.</summary>
    /// <param name="mutation">The independently invalid ownership or runtime requirement.</param>
    [Theory]
    [InlineData("overlap")]
    [InlineData("incomplete")]
    [InlineData("outside-parent")]
    [InlineData("live")]
    [InlineData("visibility")]
    [InlineData("private-clock")]
    public void RejectsUnqualifiedPrivateRigComposition(string mutation)
    {
        var (scene, _) = PrivateFixture();
        var actor = scene.InitialHavokPose!;
        if (mutation == "incomplete") scene.Nodes[6] = Node("unmapped-private-child", 5, 200, 312);
        if (mutation == "outside-parent") scene.Nodes[4] = Node("bow-model", 0, 7, 7);
        var attachment = mutation == "overlap" ? actor : PrivateBinding(scene, mutation);

        if (mutation is "live" or "visibility" or "private-clock")
            Assert.Throws<NotSupportedException>(() => actor.WithFixedAttachment(attachment, scene.Nodes, 2));
        else
            Assert.Throws<InvalidDataException>(() => actor.WithFixedAttachment(attachment, scene.Nodes, 2));
    }

    /// <summary>The qualified character route preserves different source binding names without weakening explicit clip selection.</summary>
    [Fact]
    public void ProjectQualifiedPrivatePosePreservesTheRawBindingName()
    {
        var (scene, _) = PrivateFixture();
        var pose = PrivatePose(bindingName: "exp_private-root");
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<InvalidDataException>(() => BethesdaViewerHavokAnimation.Create(
            pose.BaseAnimation, pose.Skeleton, scene.Nodes, token));
        Assert.Throws<InvalidDataException>(() => BethesdaViewerHavokAnimation.CreateInitialPose(
            pose.BaseAnimation, pose.Skeleton, scene.Nodes, pose.Transforms, pose.Floats, pose.SourceDigest, token));

        var prepared = BethesdaViewerHavokAnimation.CreateProjectInitialPose(pose, scene.Nodes, token);
        var locals = new Matrix4x4[scene.Nodes.Count];
        prepared.Evaluate(100, locals, new bool[scene.Nodes.Count]);
        Assert.Equal(new Vector3(2, 0, 0), locals[5].Translation);
        Assert.Equal(new Vector3(3, 0, 0), locals[6].Translation);
        Assert.Same(pose.Skeleton.Skeletons[0], prepared.Skeleton);
        Assert.Equal("private-root", prepared.Skeleton.Name);
        Assert.Equal("exp_private-root", pose.BaseAnimation.AnimationBindings[0].OriginalSkeletonName);
        Assert.Empty(pose.BaseAnimation.AnimationBindings[0].TransformTrackToBoneIndices);
        Assert.Throws<NotSupportedException>(() => prepared.SelectNeutralPosePlayback());
    }

    private sealed class SampleCounter { internal int Calls; }

    private sealed record MovingNode(SampleCounter Counter) : OriginalSkyrimPoseDefinition.Node
    {
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken)
        {
            Counter.Calls++;
            return new([new(new(10 + localTimes[0] * 4, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0)),
                new(new(5, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0))], [localTimes[0] < .5f ? 0 : 1]);
        }
    }

    /// <summary>Two static source tracks and a visibility lane independently distinguish initial from source poses.</summary>
    private static (BethesdaViewerScene Scene, BethesdaViewerHavokAnimation Original) Fixture(float visibility = 1,
        OriginalSkyrimPoseDefinition? definition = null, IEnumerable<BethesdaViewerNode>? extraNodes = null)
    {
        var scene = new BethesdaViewerScene("Prepared actor", BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.Skyrim);
        scene.Nodes.Add(Node("root", 0, 2, 2));
        scene.Nodes.Add(Node("child", 1, 3, 5));
        scene.Nodes.Add(Node("attachment", 2, 4, 9));
        if (extraNodes is not null) scene.Nodes.AddRange(extraNodes);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Body", NodeIndex = 1, Submesh = Triangle(), Skin = new()
            {
                JointNodeIndices = [1], InverseBindMatrices = [Matrix4x4.Identity],
                PerVertexInfluences = [[(0, 1)], [(0, 1)], [(0, 1)]]
            }
        });
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "Attachment", NodeIndex = 3, Submesh = Triangle() });
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0x45, 7, 0, 7, 0x45, 7, 0, 7, 3, 0, 0, 0 });
        foreach (var value in new float[] { 2, 0, 0, 1, 1, 1, 3, 0, 0, 1, 1, 1 }) writer.Write(value);
        var floatOffset = checked((uint)stream.Position);
        writer.Write(1f);
        var animation = new Havok2010SplineAnimation(new(0, 10), 5, 1, 2, 1, null, [], 2, 1, 2,
            12, 1, 1, 1, [0], [floatOffset], [], [], stream.ToArray().ToImmutableArray(), 0);
        var binding = new Havok2010AnimationBinding(new(0, 20), "root", animation.Address, [], [], 0);
        var skeleton = new Havok2010Skeleton(new(0, 30), "root", [-1, 0],
            [new("root", false), new("child", false)],
            [new(new(2, 0, 0), 0, Quaternion.Identity, Vector3.One, 0),
             new(new(3, 0, 0), 0, Quaternion.Identity, Vector3.One, 0)], [1], ["hkVis:child"], []);
        var source = new Havok2010Packfile([1], [], [], [], default, [], [], [animation], [binding], []);
        var rig = new Havok2010Packfile([2], [], [], [], default, [], [], [], [], [skeleton]);
        var token = TestContext.Current.CancellationToken;
        var original = BethesdaViewerHavokAnimation.Create(source, rig, scene.Nodes, token);
        scene.InitialHavokPose = BethesdaViewerHavokAnimation.CreateInitialPose(source, rig, scene.Nodes,
            [new(new(10, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0)),
             new(new(5, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0))], [visibility], "prepared-test", token, definition);
        return (scene, original);
    }

    /// <summary>Retains an unbound model root between the actor mount and the separate two-joint private skin.</summary>
    private static (BethesdaViewerScene Scene, BethesdaViewerHavokAnimation Original) PrivateFixture(
        float visibility = 1, OriginalSkyrimPoseDefinition? definition = null)
    {
        var fixture = Fixture(visibility, definition,
            [Node("bow-model", 2, 7, 12), Node("private-root", 4, 100, 112), Node("private-child", 5, 200, 312)]);
        fixture.Scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Private skin", Submesh = Triangle(), Skin = new()
            {
                JointNodeIndices = [5, 6], InverseBindMatrices = [Matrix4x4.Identity, Matrix4x4.Identity],
                PerVertexInfluences = [[(1, 1)], [(1, 1)], [(1, 1)]]
            }
        });
        return fixture;
    }

    /// <summary>Builds the same source pair with one independently varied private runtime obligation.</summary>
    private static BethesdaViewerHavokAnimation PrivateBinding(BethesdaViewerScene scene, string mutation = "")
    {
        var pose = PrivatePose(visibility: mutation == "visibility");
        var token = TestContext.Current.CancellationToken;
        if (mutation == "live")
            return BethesdaViewerHavokAnimation.Create(pose.BaseAnimation, pose.Skeleton, scene.Nodes, token);
        var playback = mutation == "private-clock"
            ? new OriginalSkyrimPoseDefinition([new PrivateNode()], [new(2, 0, 0)], 0,
                float.PositiveInfinity, ["private update source"], []) : null;
        return BethesdaViewerHavokAnimation.CreateInitialPose(pose.BaseAnimation, pose.Skeleton, scene.Nodes,
            pose.Transforms, pose.Floats, pose.SourceDigest, token, playback);
    }

    private sealed record PrivateNode : OriginalSkyrimPoseDefinition.Node
    {
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken) => new(
            [new(new(2, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0)),
             new(new(3, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0))], []);
    }

    /// <summary>Encodes two fixed source tracks; the prepared result deliberately differs from native rest locals.</summary>
    private static OriginalSkyrimInitialPose PrivatePose(string bindingName = "private-root", bool visibility = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0x45, 7, 0, 7, 0x45, 7, 0, 7 });
        if (visibility) writer.Write(new byte[] { 3, 0, 0, 0 });
        foreach (var value in new float[] { 2, 0, 0, 1, 1, 1, 3, 0, 0, 1, 1, 1 }) writer.Write(value);
        var floatOffset = checked((uint)stream.Position);
        if (visibility) writer.Write(1f);
        var animation = new Havok2010SplineAnimation(new(0, 10), 5, 1, 2, visibility ? 1 : 0,
            null, [], 2, 1, 2, visibility ? 12 : 8, 1, 1, 1, [0], visibility ? [floatOffset] : [],
            [], [], stream.ToArray().ToImmutableArray(), 0);
        var binding = new Havok2010AnimationBinding(new(0, 20), bindingName, animation.Address, [], [], 0);
        var skeleton = new Havok2010Skeleton(new(0, 30), "private-root", [-1, 0],
            [new("private-root", false), new("private-child", false)],
            [new(new(2, 0, 0), 0, Quaternion.Identity, Vector3.One, 0),
             new(new(3, 0, 0), 0, Quaternion.Identity, Vector3.One, 0)],
            visibility ? [1] : [], visibility ? ["hkVis:private-child"] : [], []);
        return new(new Havok2010Packfile([3], [], [], [], default, [], [], [animation], [binding], []),
            new Havok2010Packfile([4], [], [], [], default, [], [], [], [], [skeleton]),
            [new(new(2, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0)),
             new(new(3, 0, 0, 0), Quaternion.Identity, new(1, 1, 1, 0))],
            visibility ? [1] : [], "fixed-private-test", [], []);
    }

    private static BethesdaViewerNode Node(string name, int parent, float localX, float worldX) => new()
    {
        Name = name, LookupName = name, ParentIndex = parent, Role = BethesdaViewerNodeRole.Skeleton,
        LocalTransform = Matrix4x4.CreateTranslation(localX, 0, 0),
        WorldTransform = Matrix4x4.CreateTranslation(worldX, 0, 0)
    };

    private static RenderableSubmesh Triangle() => new()
    {
        Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0], Triangles = [0, 1, 2],
        DiffuseTexturePath = @"textures\test\white.dds"
    };
}
