using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Core.Actors.Dialogue;
using BethesdaMultitool.Tests.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerSpeechPose12Tests
{
    [Fact]
    public void BodyOnlyResponseSamplesNativeTimeAndPreservesRestUntilTransportRequestsMotion()
    {
        var input = CreateHead(BethesdaGame.FalloutNewVegas);
        var clip = new BethesdaViewerAnimationClip("wave", 0, 1, false,
            [TranslationTrack(1, new(10, 20, 30), new(30, 20, 30))], [], []);
        var state = new ActorSpeechTransportState();
        var position = TimeSpan.FromSeconds(0.5);
        var body = new BethesdaViewerSpeechPose12(input.Decoded, clip, () => position, state);
        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            input.Decoded.Nodes.Select(node => node.LocalTransform).ToArray(),
            input.Decoded.Nodes.Select(node => node.ParentIndex).ToArray(), clip);
        var worlds = new Matrix4x4[input.Decoded.Nodes.Count];
        var visibility = new bool[worlds.Length];
        Assert.Empty(body.Bindings);
        Sample(new(10, 20, 30));
        state.ObservePlayback(true, false, state.Revision);
        Sample(new(20, 20, 30));
        state.Stop(true);
        Sample(new(10, 20, 30));
        state.Retire();
        Assert.False(body.TrySample(out _));

        void Sample(Vector3 expected)
        {
            Assert.True(body.TrySample(out var frame));
            Assert.Null(frame);
            BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, evaluator, body, body.BodyClock(0),
                worlds, visibility, frame);
            Close(expected, worlds[1].Translation);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpeechRebuildsBumpVectorsBeforeDynamicDqsOrLinearSkinning(bool nonuniformScale)
    {
        var fixture = Create();
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var source = decoded.MeshParts[0].Submesh;
        Assert.True(source.HasBump);
        Assert.NotEqual(Vector4.One, source.Vertices[0].VertexColor);
        var local = source.Vertices.ToArray();
        var speech = new BethesdaViewerSpeechPartPose12(source.Vertices, source.Indices, fixture.Binding);
        var frame = fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7,
            TestContext.Current.CancellationToken);
        speech.Apply(frame, local);
        // Raising only corner0 to y=1 gives area-weighted normal(1,2,1)/sqrt6 at corner0.
        Close(Vector3.Normalize(new Vector3(1, 2, 1)), local[0].Normal);
        Close(new Vector3(0, 1, 0), local[0].Position);
        Assert.InRange(MathF.Abs(Vector3.Dot(local[0].Normal, local[0].Tangent)), 0, 0.00001f);
        Assert.InRange(local[0].Tangent.Length(), 0.99999f, 1.00001f);
        Assert.InRange(local[0].Bitangent.Length(), 0.99999f, 1.00001f);
        Assert.True(local[0].Bitangent.Z > 0);
        Assert.Equal(source.Vertices[0].TexCoord, local[0].TexCoord);
        Assert.Equal(source.Vertices[0].VertexColor, local[0].VertexColor);

        var skin = new BethesdaViewerSkinPose12(decoded.MeshParts[0].Skin!, source.Vertices, decoded.Nodes.Count, decoded.Game);
        var scale = nonuniformScale ? Matrix4x4.CreateScale(2, 1, 1) : Matrix4x4.Identity;
        Matrix4x4[] worlds = [Matrix4x4.Identity, scale * Matrix4x4.CreateTranslation(10, 0, 0)];
        skin.Pose(worlds, local);
        Close(new Vector3(10, 1, 0), local[0].Position);
        Close(new Vector3(nonuniformScale ? 12 : 11, 0, 0), local[1].Position);

        // Same paused facial frame, but a different body-node pose: cached local speech must skin afresh.
        speech.Apply(frame, local);
        worlds[1] = scale * Matrix4x4.CreateTranslation(20, 0, 0);
        skin.Pose(worlds, local);
        Close(new Vector3(20, 1, 0), local[0].Position);
        Assert.True(float.IsFinite(local[0].Normal.X + local[0].Tangent.Y + local[0].Bitangent.Z));
        Close(Vector3.Zero, source.Vertices[0].Position);
    }

    /// <summary>The third axis of a Skyrim eye is the direction from its eyeball, which speech does not move.</summary>
    [Fact]
    public void SpeechLeavesTheDirectionFromTheEyeballAlone()
    {
        var fixture = Create();
        var source = BethesdaViewerSceneDecoder12.Decode(fixture.Scene).MeshParts[0].Submesh;
        var local = source.Vertices.ToArray();
        var frame = fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7,
            TestContext.Current.CancellationToken);

        new BethesdaViewerSpeechPartPose12(source.Vertices, source.Indices, fixture.Binding, true).Apply(frame, local);

        Close(Vector3.Normalize(new Vector3(1, 2, 1)), local[0].Normal);
        Assert.Equal(source.Vertices[0].Bitangent, local[0].Bitangent);
    }

    [Fact]
    public void NeutralResetRestoresAuthoredBumpVectorsWithoutAccumulatedPose()
    {
        var fixture = Create();
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var source = decoded.MeshParts[0].Submesh;
        var speech = new BethesdaViewerSpeechPartPose12(source.Vertices, source.Indices, fixture.Binding);
        var vertices = source.Vertices.ToArray();
        speech.Apply(fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7,
            TestContext.Current.CancellationToken), vertices);
        Assert.NotEqual(source.Vertices[0].Position, vertices[0].Position);
        speech.Apply(fixture.Rig.EvaluateForSource(new float[33], 7, TestContext.Current.CancellationToken), vertices);
        for (var vertex = 0; vertex < vertices.Length; vertex++)
        {
            Assert.Equal(source.Vertices[vertex].Position, vertices[vertex].Position);
            Assert.Equal(source.Vertices[vertex].Normal, vertices[vertex].Normal);
            Assert.Equal(source.Vertices[vertex].Tangent, vertices[vertex].Tangent);
            Assert.Equal(source.Vertices[vertex].Bitangent, vertices[vertex].Bitangent);
        }
    }

    [Fact]
    public void ExistingAudioClockPausesSeeksAndPermanentlyDetachesRetiredSource()
    {
        var fixture = Create();
        var playback = Playback(fixture.Rig);
        TimeSpan? position = TimeSpan.FromMilliseconds(50);
        var speech = new BethesdaViewerSpeechPose12(fixture.Scene, BethesdaViewerSceneDecoder12.Decode(fixture.Scene), playback,
            new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding }, () => position);
        Assert.True(speech.TrySample(out var first));
        Assert.NotNull(first);
        Assert.Equal(1f, first.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        Assert.True(speech.TrySample(out var paused));
        Assert.Same(first, paused); // A paused frame does not allocate/evaluate a fresh full actor pose.
        position = TimeSpan.FromSeconds(2);
        Assert.True(speech.TrySample(out var tail));
        Assert.Equal(0f, tail!.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        position = TimeSpan.FromMilliseconds(50);
        Assert.True(speech.TrySample(out var seek));
        Assert.Equal(first.Weights.ToArray(), seek!.Weights.ToArray());
        position = null;
        Assert.False(speech.TrySample(out _));
        Assert.False(speech.IsAttached);
        Assert.Equal(0, playback.CompletedSteps);
        position = TimeSpan.FromMilliseconds(50);
        Assert.False(speech.TrySample(out _));
    }

    [Fact]
    public void NativeAttachmentRechecksActualDestinationAndPreparedRig()
    {
        var fixture = Create();
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var bindings = new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding };
        var playback = Playback(fixture.Rig);
        decoded.MeshParts[0].Submesh.Vertices.OwnArray[0].Position = new Vector3(99);
        Assert.Throws<InvalidDataException>(() => new BethesdaViewerSpeechPose12(fixture.Scene, decoded, playback, bindings,
            () => TimeSpan.Zero));
        var untouched = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        Assert.Throws<InvalidOperationException>(() => new BethesdaViewerSpeechPose12(fixture.Scene, untouched, Playback(Create().Rig),
            bindings, () => TimeSpan.Zero));
    }

    [Fact]
    public void ExplicitStopRestDiffersFromPausedZeroSeekAndResumeAtTheSamePosition()
    {
        var fixture = Create();
        var delay = SpeechDelayResolver.Resolve([new GameSettingSource("original", [new GameSettingRecord
        {
            EditorId = "fSpeechDelay", FloatValue = 0.17f, ValueType = GameSettingType.Float
        }])], TestContext.Current.CancellationToken);
        var playback = new ActorSpeechPlayback(7, LipSpeechFixture.FirstChannel(0,
            Enumerable.Repeat(1f, 12).ToArray()), delay, fixture.Rig, 60, TestContext.Current.CancellationToken);
        var transport = new ActorSpeechTransportState();
        var speech = new BethesdaViewerSpeechPose12(fixture.Scene, BethesdaViewerSceneDecoder12.Decode(fixture.Scene),
            playback, new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding },
            () => TimeSpan.Zero, transport: transport);

        Assert.True(speech.TrySample(out var audioZero));
        Assert.Equal(1f, audioZero!.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        transport.Stop(isPaused: true);
        Assert.True(speech.TrySample(out var stopped));
        Assert.Equal(SpeechRigFixture.HeadRest, stopped!.GetPose(ActorSpeechPartKind.Head).ToArray());
        Assert.All(stopped.Weights.ToArray(), weight => Assert.Equal(0f, weight));
        Assert.Equal(0, playback.CompletedSteps);
        Assert.True(speech.TrySample(out var stillStopped));
        Assert.Same(stopped, stillStopped);

        transport.Seek(); // Genuine same-position seek; the audio clock is still exactly zero and paused.
        Assert.True(speech.TrySample(out var sought));
        Assert.Equal(1f, sought!.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        Assert.True(speech.TrySample(out var paused));
        Assert.Same(sought, paused);
        transport.Seek(); // ValueChanged and gesture completion can report the same explicit intent.
        Assert.True(speech.TrySample(out var duplicateIntent));
        Assert.Same(sought, duplicateIntent);

        transport.Stop(isPaused: true);
        Assert.True(speech.TrySample(out var stoppedAgain));
        Assert.Equal(0f, stoppedAgain!.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.True(speech.TrySample(out var resumed));
        Assert.Equal(1f, resumed!.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
    }

    [Fact]
    public void StopBeforeNativeAttachmentSurvivesReinitializationAndRetirementCannotRevive()
    {
        var fixture = Create();
        var playback = Playback(fixture.Rig);
        var transport = new ActorSpeechTransportState();
        transport.Stop(isPaused: false);
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var bindings = new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding };
        var speech = new BethesdaViewerSpeechPose12(fixture.Scene, decoded, playback, bindings,
            () => TimeSpan.FromMilliseconds(50), transport: transport);
        Assert.True(speech.TrySample(out var stopped));
        Assert.Equal(SpeechRigFixture.HeadRest, stopped!.GetPose(ActorSpeechPartKind.Head).ToArray());
        speech.Detach();
        var reinitialized = new BethesdaViewerSpeechPose12(fixture.Scene, decoded, playback, bindings,
            () => TimeSpan.FromMilliseconds(50), transport: transport);
        Assert.True(reinitialized.TrySample(out var retainedRest));
        Assert.Equal(SpeechRigFixture.HeadRest, retainedRest!.GetPose(ActorSpeechPartKind.Head).ToArray());

        transport.Retire();
        Assert.False(reinitialized.TrySample(out _));
        transport.Seek();
        transport.ObservePlayback(true, false, transport.Revision);
        Assert.False(reinitialized.TrySample(out _));
        Assert.False(reinitialized.IsAttached);
    }

    [Fact]
    public void SpeechAndBodyAreStitchedOnlyAfterTheyReachTheSameSceneSpace()
    {
        var fixture = Create();
        var bodyNode = fixture.Scene.AddNode("Neck", 0, Matrix4x4.Identity,
            Matrix4x4.CreateTranslation(20, 0, 0), BethesdaViewerNodeRole.Attachment);
        fixture.Scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Neck", NodeIndex = bodyNode,
            Submesh = new RenderableSubmesh { Positions = [0, 0, 0, 1, 0, 0, 0, 0, 1], Triangles = [0, 1, 2] }
        });
        fixture.Scene.BoundaryStitchGroups.Add(new BethesdaViewerBoundaryStitchGroup
        {
            Vertices = [new(0, 0), new(1, 0)]
        });
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var head = decoded.MeshParts[0].Submesh;
        var headVertices = head.Vertices.ToArray();
        var bodyVertices = decoded.MeshParts[1].Submesh.Vertices.ToArray();
        new BethesdaViewerSpeechPartPose12(head.Vertices, head.Indices, fixture.Binding).Apply(
            fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7, TestContext.Current.CancellationToken),
            headVertices);
        new BethesdaViewerSkinPose12(decoded.MeshParts[0].Skin!, head.Vertices, decoded.Nodes.Count, decoded.Game).Pose(
            [Matrix4x4.Identity, Matrix4x4.CreateTranslation(10, 0, 0), Matrix4x4.CreateTranslation(20, 0, 0)], headVertices);
        BethesdaViewerScenePoseMaterializer12.TransformRigid(bodyVertices, Matrix4x4.CreateTranslation(20, 0, 0));
        BethesdaViewerScenePoseMaterializer12.ApplyBoundaryStitchGroups(decoded, [headVertices, bodyVertices],
            [true, true], warnings: null);
        // Scene-space seam average is ((10,1,0)+(20,0,0))/2. Averaging locals first would leave a split seam.
        Close(new Vector3(15, 0.5f, 0), headVertices[0].Position);
        Close(headVertices[0].Position, bodyVertices[0].Position);
    }

    /// <summary>The same paused sample always starts from the body pose, and detach restores it exactly without a clip.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void HeadPoseDoesNotAccumulateAndDetachRestoresTheCompleteHierarchy(BethesdaGame game)
    {
        var input = CreateHead(game);
        var frame = HeadFrame(input.Rig);
        var worlds = new Matrix4x4[input.Decoded.Nodes.Count];
        var visibility = new bool[worlds.Length];
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, null, input.Speech, 0, worlds, visibility, frame);
        var first = worlds.ToArray();
        // P is +90deg X; S is -90deg Z. Hamilton P*S maps local X to -Z, not to -Y.
        Close(new Vector3(0, 0, -2), Vector3.TransformNormal(Vector3.UnitX, worlds[1]));
        Close(new Vector3(2, 0, 0), Vector3.TransformNormal(Vector3.UnitY, worlds[1]));
        Close(new Vector3(10, 20, 30), worlds[1].Translation);
        Close(new Vector3(10, 20, 28), worlds[2].Translation);
        Close(new Vector3(12, 20, 28), worlds[3].Translation);
        Assert.Equal(input.Decoded.Nodes[4].WorldTransform, worlds[4]);
        for (var repeat = 0; repeat < 20; repeat++)
        {
            BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, null, input.Speech, 0, worlds, visibility, frame);
            Assert.Equal(first, worlds);
        }
        input.Speech.Detach();
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, null, input.Speech, 0, worlds, visibility, frame);
        Assert.Equal(input.Decoded.Nodes.Select(node => node.WorldTransform), worlds);
        Assert.All(visibility, static value => Assert.True(value));
        Assert.Equal(input.Scene.Nodes.Select(node => node.WorldTransform), worlds);
    }

    /// <summary>Clip sampling replaces the body pose even at repeated/backward clocks before applying speech once.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void HeadPosePreservesCurrentClipTranslationAndAnimatedDescendantLocals(BethesdaGame game)
    {
        var input = CreateHead(game);
        var clip = new BethesdaViewerAnimationClip("body", 0, 1, false,
        [
            TranslationTrack(1, new(10, 20, 30), new(30, 20, 30)),
            TranslationTrack(2, Vector3.UnitX, new(3, 0, 0))
        ], [], []);
        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            input.Decoded.Nodes.Select(node => node.LocalTransform).ToArray(),
            input.Decoded.Nodes.Select(node => node.ParentIndex).ToArray(), clip);
        var worlds = new Matrix4x4[input.Decoded.Nodes.Count];
        var visibility = new bool[worlds.Length];
        var frame = HeadFrame(input.Rig);
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, evaluator, input.Speech, 1, worlds, visibility, frame);
        Close(new Vector3(30, 20, 30), worlds[1].Translation);
        Close(new Vector3(30, 20, 24), worlds[2].Translation);
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, evaluator, input.Speech, 0, worlds, visibility, frame);
        Close(new Vector3(10, 20, 28), worlds[2].Translation);
        var neutral = input.Playback.Reset(7, TestContext.Current.CancellationToken);
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, evaluator, input.Speech, 1, worlds, visibility, neutral);
        Close(new Vector3(36, 20, 30), worlds[2].Translation);
        Close(new Vector3(2, 0, 0), Vector3.TransformNormal(Vector3.UnitX, worlds[1]));
    }

    /// <summary>Only exact source/profile/rig domains authorize the optional head mutation; null retains facial-only behavior.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void HeadAttachmentRejectsForeignSourcesProfilesAndFrames(BethesdaGame game)
    {
        var input = CreateHead(game);
        var bindings = new Dictionary<int, ActorSpeechGeometryBinding> { [0] = input.Binding };
        Assert.Throws<InvalidOperationException>(() => new BethesdaViewerSpeechPose12(Create(true).Scene,
            input.Decoded, input.Playback, bindings, () => TimeSpan.Zero, input.Target));
        Assert.Throws<InvalidDataException>(() => new BethesdaViewerSpeechPose12(input.Scene,
            input.Decoded, Playback(input.Rig), bindings, () => TimeSpan.Zero, input.Target));
        var wrongNodes = input.Decoded.Nodes.ToArray();
        wrongNodes[1] = wrongNodes[1] with { SourceBlockIndex = 999 };
        Assert.Throws<InvalidDataException>(() => new BethesdaViewerSpeechPose12(input.Scene,
            input.Decoded with { Nodes = wrongNodes }, input.Playback, bindings, () => TimeSpan.Zero, input.Target));
        var worlds = new Matrix4x4[input.Decoded.Nodes.Count];
        var visibility = new bool[worlds.Length];
        Assert.Throws<InvalidOperationException>(() => BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded,
            null, input.Speech, 0, worlds, visibility, HeadFrame(Create().Rig)));
        Assert.Throws<InvalidOperationException>(() => BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded,
            null, input.Speech, 0, worlds, visibility,
            input.Rig.EvaluateForSource(new float[33], 8, TestContext.Current.CancellationToken)));
        var facialOnly = new BethesdaViewerSpeechPose12(input.Scene, input.Decoded, Playback(input.Rig), bindings,
            () => TimeSpan.Zero);
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, null, facialOnly, 0, worlds, visibility, HeadFrame(input.Rig));
        Assert.Equal(input.Decoded.Nodes.Select(node => node.WorldTransform), worlds);
    }

    /// <summary>The actual head mask includes rigid descendants and skin joints while leaving sibling attachments static.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void HeadMaskIncludesRigidAndSkinnedDescendantsOnly(BethesdaGame game)
    {
        var input = CreateHead(game);
        var affected = new bool[input.Decoded.Nodes.Count];
        input.Speech.IncludeHeadNodes(affected);
        Assert.Equal(new[] { false, true, true, true, false }, affected);
        var part = input.Decoded.MeshParts[0];
        Assert.True(input.Speech.AffectsHeadPart(part));
        Assert.True(input.Speech.AffectsHeadPart(part with { Skin = null, NodeIndex = 3 }));
        Assert.False(input.Speech.AffectsHeadPart(part with { Skin = null, NodeIndex = 4 }));
        Assert.False(input.Speech.AffectsHeadPart(part with { Skin = part.Skin! with { JointNodeIndices = [4] } }));
    }

    /// <summary>Facial local displacement precedes the modified head skin; scene-space seams are reconciled last.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void HeadOffsetSkinsTheMorphedFaceBeforeBoundaryStitching(BethesdaGame game)
    {
        var fixture = Create(newVegas: game == BethesdaGame.FalloutNewVegas);
        fixture.Scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Unchanged body", NodeIndex = 0,
            Submesh = new RenderableSubmesh { Positions = [20, 0, 0, 21, 0, 0, 20, 1, 0], Triangles = [0, 1, 2] }
        });
        fixture.Scene.BoundaryStitchGroups.Add(new BethesdaViewerBoundaryStitchGroup { Vertices = [new(0, 0), new(1, 0)] });
        var input = CreateHead(fixture);
        var frame = HeadFrame(input.Rig);
        var worlds = new Matrix4x4[input.Decoded.Nodes.Count];
        BethesdaViewerSpeechPose12.PrepareNodeWorlds(input.Decoded, null, input.Speech, 0, worlds,
            new bool[worlds.Length], frame);
        var head = input.Decoded.MeshParts[0].Submesh;
        var vertices = head.Vertices.ToArray();
        var body = input.Decoded.MeshParts[1].Submesh.Vertices.ToArray();
        new BethesdaViewerSpeechPartPose12(head.Vertices, head.Indices, input.Binding).Apply(frame, vertices);
        new BethesdaViewerSkinPose12(input.Decoded.MeshParts[0].Skin!, head.Vertices, worlds.Length, input.Decoded.Game).Pose(worlds, vertices);
        // The +Y local facial corner becomes +X after P*S, scaled by 2, then translated.
        Close(new Vector3(12, 20, 30), vertices[0].Position);
        BethesdaViewerScenePoseMaterializer12.ApplyBoundaryStitchGroups(input.Decoded, [vertices, body], [true, true], null);
        Close(new Vector3(16, 10, 15), vertices[0].Position);
        Close(vertices[0].Position, body[0].Position);
        Assert.Equal(Vector3.Zero, head.Vertices[0].Position);
    }

    private static BethesdaViewerNodeAnimationTrack TranslationTrack(int node, Vector3 first, Vector3 last) =>
        new(node, 1, 0, BethesdaViewerKeyInterpolation.Linear, [], BethesdaViewerKeyInterpolation.Linear,
            [new(0, first), new(1, last)], BethesdaViewerKeyInterpolation.Linear, []);

    private static ActorSpeechFrame HeadFrame(ActorSpeechRig rig)
    {
        var weights = SpeechRigFixture.Sample(("Aah", 1));
        weights[30] = MathF.PI / 2;
        return rig.EvaluateForSource(weights, 7, TestContext.Current.CancellationToken);
    }

    private static HeadInput CreateHead(BethesdaGame game) => CreateHead(Create(newVegas: game == BethesdaGame.FalloutNewVegas));

    private static HeadInput CreateHead((BethesdaViewerScene Scene, ActorSpeechRig Rig, ActorSpeechGeometryBinding Binding) fixture)
    {
        var transform = Matrix4x4.CreateScale(2) * Matrix4x4.CreateRotationX(MathF.PI / 2);
        transform.Translation = new Vector3(10, 20, 30);
        fixture.Scene.Nodes[1] = new BethesdaViewerNode
        {
            Name = "Head", LookupName = "Head", SourceBlockIndex = 31, ParentIndex = 0,
            LocalTransform = transform, WorldTransform = transform, Role = BethesdaViewerNodeRole.Skeleton
        };
        var child = Matrix4x4.CreateTranslation(1, 0, 0);
        var grandchild = Matrix4x4.CreateTranslation(0, 1, 0);
        fixture.Scene.AddNode("Rigid hat", 1, child, child * transform, BethesdaViewerNodeRole.Attachment);
        fixture.Scene.AddNode("Hat ornament", 2, grandchild, grandchild * child * transform, BethesdaViewerNodeRole.Attachment);
        fixture.Scene.AddNode("Body sibling", 0, Matrix4x4.CreateTranslation(99, 0, 0),
            Matrix4x4.CreateTranslation(99, 0, 0), BethesdaViewerNodeRole.Attachment);
        var path = Path.GetFullPath("speech-head-fixture.esm");
        var order = PluginLoadOrder.Create([path], false, _ => []);
        var records = new RecordCollection
        {
            Game = fixture.Scene.Game,
            Npcs = [new NpcRecord { FormId = 0x1234, Offset = 80 }],
            BodyPartData = [new BodyPartDataRecord
            {
                FormId = 0x1D, Offset = 100, HasCompleteOrderedParts = true,
                OrderedParts = [new("head", "damage", "Head", 0x22, 1)]
            }]
        };
        var index = LoadOrderRecordIndex.Create(order,
        [
            new(Path.GetFileName(path), path, 0x1234, 0x1234, "NPC_", null, 0, 80),
            new(Path.GetFileName(path), path, 0x1D, 0x1D, "BPTD", null, 0, 100)
        ]);
        var selected = LoadOrderSelectionView.FromSources(order, index, [(order.Entries[0], records)]);
        var target = fixture.Scene.Game == BethesdaGame.Fallout3
            ? ActorSpeechHeadTarget.ResolveFallout3Pc1704(selected.Records, ActorSourceIdentity.FromSelectedView(selected),
                0x1234, 7, fixture.Scene, ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken)
            : ActorSpeechHeadTarget.ResolveNewVegasPc14(selected.Records, ActorSourceIdentity.FromSelectedView(selected),
                0x1234, 7, fixture.Scene, ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken);
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var playback = Playback(fixture.Rig, witnessedHead: true, game: fixture.Scene.Game);
        var speech = new BethesdaViewerSpeechPose12(fixture.Scene, decoded, playback,
            new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding }, () => TimeSpan.Zero, target);
        return new(fixture.Scene, decoded, fixture.Rig, fixture.Binding, target, playback, speech);
    }

    private sealed record HeadInput(BethesdaViewerScene Scene, DecodedBethesdaViewerScene12 Decoded,
        ActorSpeechRig Rig, ActorSpeechGeometryBinding Binding, ActorSpeechHeadTarget Target,
        ActorSpeechPlayback Playback, BethesdaViewerSpeechPose12 Speech);

    private static ActorSpeechPlayback Playback(ActorSpeechRig rig, bool witnessedHead = false,
        BethesdaGame game = BethesdaGame.FalloutNewVegas)
    {
        var delay = SpeechDelayResolver.Resolve([new GameSettingSource("original", [new GameSettingRecord
        {
            EditorId = "fSpeechDelay", FloatValue = 0, ValueType = GameSettingType.Float
        }])], TestContext.Current.CancellationToken);
        return witnessedHead
            ? game == BethesdaGame.Fallout3
                ? ActorSpeechPlayback.CreateWitnessedFallout3PcHeadDefaults(7, LipSpeechFixture.FirstChannel(0, 1, 1), delay, rig, 30,
                    TestContext.Current.CancellationToken)
                : ActorSpeechPlayback.CreateWitnessedFnvPcHeadDefaults(7, LipSpeechFixture.FirstChannel(0, 1, 1), delay, rig, 30,
                    TestContext.Current.CancellationToken)
            : new ActorSpeechPlayback(7, LipSpeechFixture.FirstChannel(0, 1, 1), delay, rig, 30,
                TestContext.Current.CancellationToken);
    }

    private static (BethesdaViewerScene Scene, ActorSpeechRig Rig, ActorSpeechGeometryBinding Binding) Create(bool newVegas = false)
    {
        var nif = SpeechRigFixture.HeadNif();
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(nif: nif, tri: RaisedCornerTri())],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        var scene = new BethesdaViewerScene("original actor", BethesdaViewerScenePurpose.NpcAppearance,
            game: newVegas ? BethesdaGame.FalloutNewVegas : BethesdaGame.Fallout3);
        var joint = scene.AddNode("Body", 0, Matrix4x4.Identity, Matrix4x4.Identity, BethesdaViewerNodeRole.Skeleton);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Head", Submesh = new RenderableSubmesh
            {
                Positions = [0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1], Triangles = [0, 1, 2, 0, 2, 3],
                Normals = [0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0], UVs = [0, 0, 1, 0, 1, 1, 0, 1],
                Tangents = [1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0],
                Bitangents = [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1], NormalMapTexturePath = "normal.dds",
                UseVertexColors = true, IsFaceGen = true, TintColor = (0.5f, 0.75f, 0.25f),
                VertexColors = [30, 70, 90, 200, 40, 80, 100, 210, 50, 90, 110, 220, 60, 100, 120, 230]
            },
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [joint], InverseBindMatrices = [Matrix4x4.Identity],
                PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)], [(0, 1f)]]
            }
        });
        var binding = ActorSpeechGeometryBinding.Create(rig, 7, ActorSpeechPartKind.Head, nif, "synthetic::head.nif", 3,
            SpeechRigFixture.HeadRest, [0, 1, 2, 0, 2, 3], [0, 1, 2, 3], TestContext.Current.CancellationToken);
        return (scene, rig, binding);
    }

    /// <summary>Literal FRTRI003: one Aah differential raises only vertex0 by one unit, making the quad nonplanar.</summary>
    private static byte[] RaisedCornerTri()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("FRTRI003"u8);
        int[] counts = [4, 2, 0, 0, 0, 0, 0, 1, 0, 0];
        foreach (var count in counts)
        {
            writer.Write(count);
        }
        writer.Write(new byte[16]);
        foreach (var vertex in SpeechRigFixture.HeadRest)
        {
            writer.Write(vertex.X); writer.Write(vertex.Y); writer.Write(vertex.Z);
        }
        int[] triangles = [0, 1, 2, 0, 2, 3];
        foreach (var index in triangles)
        {
            writer.Write(index);
        }
        writer.Write(4); writer.Write("Aah\0"u8); writer.Write(0.25f);
        for (var vertex = 0; vertex < 4; vertex++)
        {
            writer.Write((short)0); writer.Write((short)(vertex == 0 ? 4 : 0)); writer.Write((short)0);
        }
        return stream.ToArray();
    }

    private static void Close(Vector3 expected, Vector3 actual) => Assert.InRange(Vector3.Distance(expected, actual), 0, 0.00001f);
}
