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
    private static (BethesdaViewerScene Scene, BethesdaViewerHavokAnimation Original) Fixture(float visibility = 1, OriginalSkyrimPoseDefinition? definition = null)
    {
        var scene = new BethesdaViewerScene("Prepared actor", BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.Skyrim);
        scene.Nodes.Add(Node("root", 0, 2, 2));
        scene.Nodes.Add(Node("child", 1, 3, 5));
        scene.Nodes.Add(Node("attachment", 2, 4, 9));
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
