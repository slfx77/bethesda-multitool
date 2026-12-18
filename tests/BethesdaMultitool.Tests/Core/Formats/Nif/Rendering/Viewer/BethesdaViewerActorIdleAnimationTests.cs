using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The authored-idle binding of an Oblivion, Fallout 3 or New Vegas actor on a hand-built scene: the root held,
///     held bones dropped, rigid parts re-hung so time zero is the static picture, and every refusal untouched.
/// </summary>
public sealed class BethesdaViewerActorIdleAnimationTests
{
    private const string IdlePath = @"meshes\characters\_male\locomotion\mtidle.kf";
    private const int EyeNode = 6;

    private static readonly string[] PlayingKeysWithCounts =
    [
        "Viewer_ActorIdleReason_SkeletonFolder",
        "Viewer_ActorIdleOurRules",
        "Viewer_ActorIdleStillParts",
        "Viewer_ActorIdleHeldBones"
    ];

    private static readonly string[] PlayingKeysWithoutCounts =
    [
        "Viewer_ActorIdleReason_SkeletonFolder",
        "Viewer_ActorIdleOurRules"
    ];

    /// <summary>
    ///     Accum root suppressed (1), the held arm dropped (1), the spine played and the NonAccum child played from its
    ///     static value (2; see BethesdaViewerNonAccumRebase).
    /// </summary>
    [Fact]
    public void AttachedIdleHoldsRootAndHeldBonesAndPlaysTheRest()
    {
        var scene = CreateScene();

        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [IdleSequence()],
            TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Assert.Equal("Idle", report.ClipName);
        Assert.Equal(1f, report.DurationSeconds);
        Assert.Equal(2, report.BoundTrackCount);
        Assert.Equal(1, report.HeldTrackCount);
        Assert.Equal(1, report.SuppressedRootTrackCount);
        Assert.Equal(1, report.FollowingRigidPartCount);
        Assert.Equal(0, report.StillRigidPartCount);
        Assert.Equal(IdlePath, report.SourcePath);
        var clip = Assert.Single(scene.AnimationClips);
        Assert.Equal([2, 3], clip.NodeTracks.Select(static track => track.NodeIndex).Order().ToArray());
    }

    /// <summary>The eye is re-hung under the head (local T(-10), world identity) and turns with the spine.</summary>
    [Fact]
    public void RigidPartFollowsItsBone()
    {
        var scene = CreateScene();
        BethesdaViewerActorIdleAnimation.AttachSequences(scene, [IdleSequence()],
            TestContext.Current.CancellationToken);

        var eye = scene.Nodes[EyeNode];
        Assert.Equal(4, eye.ParentIndex);
        Assert.Equal(Matrix4x4.CreateTranslation(-10f, 0f, 0f), eye.LocalTransform);
        Assert.Equal(Matrix4x4.Identity, eye.WorldTransform);
        Assert.Equal(BethesdaViewerNodeRole.Attachment, eye.Role);

        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(static node => node.ParentIndex).ToArray(),
            scene.AnimationClips[0]);
        var worlds = new Matrix4x4[scene.Nodes.Count];
        var vertex = new Vector3(11f, 0f, 0f);

        evaluator.EvaluateNodeWorlds(1f, worlds);
        AssertNear(new Vector3(0f, 11f, 0f), Vector3.Transform(vertex, worlds[EyeNode]), 1e-4f);
        Assert.Equal(Matrix4x4.Identity, worlds[1]);

        evaluator.EvaluateNodeWorlds(0.5f, worlds);
        AssertNear(new Vector3(7.7782f, 7.7782f, 0f), Vector3.Transform(vertex, worlds[EyeNode]), 1e-3f);
        Assert.Equal(Matrix4x4.Identity, worlds[1]);

        evaluator.EvaluateNodeWorlds(0f, worlds);
        AssertNear(vertex, Vector3.Transform(vertex, worlds[EyeNode]), 1e-5f);
        Assert.Equal(Matrix4x4.Identity, worlds[1]);
    }

    /// <summary>A static draw reads stored worlds and part order: both are exactly as before the binding.</summary>
    [Fact]
    public void StaticDrawIsUnchanged()
    {
        var scene = CreateScene();
        var worldsBefore = scene.Nodes.Select(static node => node.WorldTransform).ToArray();
        var partsBefore = scene.MeshParts.ToArray();

        BethesdaViewerActorIdleAnimation.AttachSequences(scene, [IdleSequence()],
            TestContext.Current.CancellationToken);

        Assert.Equal(worldsBefore, scene.Nodes.Select(static node => node.WorldTransform).ToArray());
        Assert.Equal(partsBefore.Length, scene.MeshParts.Count);
        for (var index = 0; index < partsBefore.Length; index++)
        {
            Assert.Same(partsBefore[index], scene.MeshParts[index]);
        }
    }

    /// <summary>The clip named like an idle wins over an earlier one, as the static pose reader picks it.</summary>
    [Fact]
    public void IdleClipIsPreferredByName()
    {
        var scene = CreateScene();
        var walk = IdleSequence() with { Name = "Walk" };

        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [walk, IdleSequence()],
            TestContext.Current.CancellationToken);

        Assert.Equal("Idle", report.ClipName);
        Assert.Equal("Idle", Assert.Single(scene.AnimationClips).Name);
    }

    /// <summary>Every refusal adds no clip and re-hangs nothing.</summary>
    /// <param name="change">The one thing that makes the binding refuse.</param>
    /// <param name="expected">The stated outcome.</param>
    [Theory]
    [InlineData("no-pose", "NoIdleSource")]
    [InlineData("controllers", "ControllerPose")]
    [InlineData("movement", "NotAnIdle")]
    [InlineData("all-held", "NoPlayableTrack")]
    public void RefusalsLeaveTheSceneUntouched(string change, string expected)
    {
        var scene = CreateScene();
        scene.ActorIdlePose = change switch
        {
            "no-pose" => null,
            "controllers" => new BethesdaViewerActorIdlePose(@"meshes\creatures\x\skeleton.nif",
                BethesdaViewerActorIdleReason.SkeletonControllers, []),
            "movement" => new BethesdaViewerActorIdlePose(@"meshes\creatures\x\locomotion\mtforward.kf",
                BethesdaViewerActorIdleReason.MovementClip, []),
            // NonAccum plays from its static value since 2026-12-17, so "all held" holds it too.
            _ => new BethesdaViewerActorIdlePose(IdlePath, BethesdaViewerActorIdleReason.SkeletonFolderIdle,
                ["Bip01 NonAccum", "Bip01 Spine", "Bip01 R UpperArm"])
        };

        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [IdleSequence()],
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, report.Outcome.ToString());
        Assert.Empty(scene.AnimationClips);
        Assert.Equal(0, scene.Nodes[EyeNode].ParentIndex);
        Assert.Equal(Matrix4x4.Identity, scene.Nodes[EyeNode].LocalTransform);
        Assert.Single(BethesdaViewerActorIdleAnimation.DescribeForViewer(report));
    }

    /// <summary>Other games, other purposes and a scene that already has a clip are never touched.</summary>
    /// <param name="change">Which gate the scene fails.</param>
    [Theory]
    [InlineData("skyrim")]
    [InlineData("fallout4")]
    [InlineData("morrowind")]
    [InlineData("raw-nif")]
    [InlineData("has-clip")]
    public void NotApplicableScenes(string change)
    {
        var scene = change switch
        {
            "skyrim" => CreateScene(BethesdaGame.Skyrim),
            "fallout4" => CreateScene(BethesdaGame.Fallout4),
            "morrowind" => CreateScene(BethesdaGame.Morrowind),
            "raw-nif" => CreateScene(purpose: BethesdaViewerScenePurpose.RawNif),
            _ => CreateScene()
        };
        if (change == "has-clip")
        {
            scene.AnimationClips.Add(new BethesdaViewerAnimationClip("Existing", 0f, 1f, false, [], [], []));
        }

        var clipsBefore = scene.AnimationClips.Count;
        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [IdleSequence()],
            TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaViewerActorIdleOutcome.NotApplicable, report.Outcome);
        Assert.Empty(BethesdaViewerActorIdleAnimation.DescribeForViewer(report));
        Assert.Equal(clipsBefore, scene.AnimationClips.Count);
        Assert.Equal(0, scene.Nodes[EyeNode].ParentIndex);
    }

    /// <summary>A missing source reads as Unreadable with its path, never as an exception.</summary>
    [Fact]
    public void UnreadableSourceIsStated()
    {
        var scene = CreateScene();

        var report = BethesdaViewerActorIdleAnimation.Attach(scene, static _ => null,
            TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Unreadable, report.Outcome);
        Assert.Equal(IdlePath, report.SourcePath);
        Assert.Empty(scene.AnimationClips);
        var line = Assert.Single(BethesdaViewerActorIdleAnimation.DescribeForViewer(report));
        Assert.Equal("Viewer_ActorIdleUnreadable", line.ResourceKey);
        Assert.Equal(IdlePath, Assert.Single(line.Arguments));
    }

    /// <summary>A part follows only one exact skeleton bone; skinned and empty parts are not rigid parts.</summary>
    /// <param name="change">The part or scene variation.</param>
    /// <param name="expectedStill">Rigid parts counted as staying still.</param>
    [Theory]
    [InlineData("missing-bone", 1)]
    [InlineData("no-bone", 1)]
    [InlineData("duplicate-bone", 1)]
    [InlineData("skinned", 0)]
    [InlineData("empty", 0)]
    public void FollowNeedsOneExactBone(string change, int expectedStill)
    {
        var scene = CreateScene(part: change);
        if (change == "duplicate-bone")
        {
            scene.AddNode("Bip01 Head copy", 3, Matrix4x4.Identity, Matrix4x4.Identity,
                BethesdaViewerNodeRole.Skeleton, "Bip01 Head");
        }

        var (following, still) = BethesdaViewerActorIdleAnimation.ApplyRigidFollow(scene);

        Assert.Equal(0, following);
        Assert.Equal(expectedStill, still);
        Assert.Equal(0, scene.Nodes[EyeNode].ParentIndex);
        Assert.Equal(Matrix4x4.Identity, scene.Nodes[EyeNode].LocalTransform);
    }

    /// <summary>
    ///     The reported duration is the playback window the session seeks in, which `--idle-time` is checked against:
    ///     a sequence of frequency 2 plays its authored second in 0.5 s; a Reverse cycle plays forward then back, 2 s.
    /// </summary>
    /// <param name="change">The sequence clock variation.</param>
    /// <param name="expected">The playback duration in seconds.</param>
    /// <param name="clipSpan">The bound clip's own local span, which must not be reported for a Reverse cycle.</param>
    [Theory]
    [InlineData("frequency-2", 0.5f, 0.5f)]
    [InlineData("reverse", 2f, 1f)]
    [InlineData("plain", 1f, 1f)]
    public void ReportedDurationIsThePlaybackDuration(string change, float expected, float clipSpan)
    {
        var scene = CreateScene();
        var sequence = change switch
        {
            "frequency-2" => IdleSequence() with { Frequency = 2f },
            "reverse" => IdleSequence() with { Cycle = NifCycleType.Reverse },
            _ => IdleSequence()
        };

        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [sequence],
            TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Assert.Equal(clipSpan, Assert.Single(scene.AnimationClips).Duration, 1e-6f);
        Assert.Equal(expected, report.DurationSeconds, 1e-6f);
    }

    /// <summary>
    ///     The first frame equals the static pose when a stored rotation key is not of unit length. New Vegas
    ///     mtidle.kf's first Bip01 Spine key (w, x, y, z) = (-0.493619, 0.497989, 0.497678, 0.509897) has a squared
    ///     length of 0.999331: the static pose (NifSceneGraphWalker.ComposePoseOverrideLocal) and the clip evaluator
    ///     must both turn it into the same rotation, the normalized one, which is the game's. The held accumulated
    ///     root, keyed away from its skeleton value in the KF, stays at the skeleton's value in both, and its NonAccum
    ///     child, keyed away as well, starts from the skeleton's value (it is played relative to its first key).
    /// </summary>
    [Fact]
    public void FirstFrameEqualsTheStaticPoseForAKeyThatIsNotUnitLength()
    {
        var spineKey = new Quaternion(0.497989f, 0.497678f, 0.509897f, -0.493619f);
        var spineBind = Matrix4x4.CreateTranslation(1.4992f, 0.0006f, 6.2161f);
        var spineStatic = NifSceneGraphWalker.ComposePoseOverrideLocal(spineBind,
            new NifAnimationParser.AnimPoseOverride(spineKey, false, 0f, 0f, 0f, false, 1f));
        var neckLocal = Matrix4x4.CreateTranslation(16.5735f, 0f, 0f);
        var nonAccumLocal = Matrix4x4.CreateTranslation(0f, 0f, 70f);
        var scene = new BethesdaViewerScene("synthetic actor", BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.FalloutNewVegas);
        var identity = Matrix4x4.Identity;
        scene.AddNode("Bip01", 0, identity, identity, BethesdaViewerNodeRole.Skeleton, "Bip01");
        scene.AddNode("Bip01 NonAccum", 1, nonAccumLocal, nonAccumLocal, BethesdaViewerNodeRole.Skeleton,
            "Bip01 NonAccum");
        var spineWorld = spineStatic * nonAccumLocal;
        scene.AddNode("Bip01 Spine", 2, spineStatic, spineWorld, BethesdaViewerNodeRole.Skeleton, "Bip01 Spine");
        scene.AddNode("Bip01 Neck", 3, neckLocal, neckLocal * spineWorld, BethesdaViewerNodeRole.Skeleton,
            "Bip01 Neck");
        scene.ActorIdlePose = new BethesdaViewerActorIdlePose(IdlePath,
            BethesdaViewerActorIdleReason.SkeletonFolderIdle, []);
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.01f);
        var away = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.2f);
        var sequence = new NifNameTargetedAnimationClip(
            "Idle", 1f, 0f, 1f, NifCycleType.Loop, "Bip01",
            [KeyedRotation("Bip01", away, turned), KeyedRotation("Bip01 NonAccum", away, turned),
                KeyedRotation("Bip01 Spine", spineKey, turned)],
            [], 0);
        var stored = scene.Nodes.Select(static node => node.WorldTransform).ToArray();

        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [sequence],
            TestContext.Current.CancellationToken);
        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(static node => node.ParentIndex).ToArray(),
            Assert.Single(scene.AnimationClips));
        var worlds = new Matrix4x4[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0f, worlds);

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Assert.Equal(1, report.SuppressedRootTrackCount);
        for (var index = 0; index < worlds.Length; index++)
        {
            Assert.True(LargestElement(worlds[index] - stored[index]) <= 1e-5f,
                $"Node {index} differs at t = 0 by {LargestElement(worlds[index] - stored[index])}.");
        }

        // The control discriminates: the raw key's matrix (the old static composition) is off by about 6.7e-4.
        var rawRotation = Matrix4x4.CreateFromQuaternion(spineKey);
        rawRotation.Translation = spineBind.Translation;
        Assert.True(LargestElement(rawRotation - spineStatic) > 1e-4f);
    }

    /// <summary>
    ///     The feet stay planted while the NonAccum node carries the weight shift (owner, 2026-12-17: "the feet sway, as
    ///     if the character was strafing in midair"). As in New Vegas mtidle.kf, the KF moves Bip01 NonAccum sideways and
    ///     keys the foot against it so the foot's world position is constant in the game. Holding NonAccum as well as
    ///     the root (the earlier rule) moved the foot by the full 1.6; played from its static value it stays put and
    ///     the NonAccum node sways instead.
    /// </summary>
    [Fact]
    public void FeetStayPlantedWhileNonAccumCarriesTheWeightShift()
    {
        var first = new Vector3(0f, -0.296f, 66.33f);
        var shifted = new Vector3(-1.6f, -0.15f, 66.33f);
        var plantedInGame = new Vector3(5f, 0f, 6f);
        var rootLocal = Matrix4x4.CreateRotationZ(MathF.PI / 2f) * Matrix4x4.CreateTranslation(0f, 0.657f, 67.77f);
        var footStatic = Matrix4x4.CreateTranslation(plantedInGame - first);
        var scene = new BethesdaViewerScene("synthetic actor", BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.FalloutNewVegas);
        var identity = Matrix4x4.Identity;
        scene.AddNode("Bip01", 0, rootLocal, rootLocal, BethesdaViewerNodeRole.Skeleton, "Bip01");
        scene.AddNode("Bip01 NonAccum", 1, identity, rootLocal, BethesdaViewerNodeRole.Skeleton, "Bip01 NonAccum");
        scene.AddNode("Bip01 L Foot", 2, footStatic, footStatic * rootLocal, BethesdaViewerNodeRole.Skeleton,
            "Bip01 L Foot");
        scene.ActorIdlePose = new BethesdaViewerActorIdlePose(IdlePath,
            BethesdaViewerActorIdleReason.SkeletonFolderIdle, []);
        NifNodeTrack Moving(string name, Vector3 a, Vector3 b) => new(
            name, 1f, 0f,
            NifKeyInterpolation.Linear, [],
            NifKeyInterpolation.Linear, [new NifVec3Key(0f, a), new NifVec3Key(0.5f, b), new NifVec3Key(1f, a)],
            NifKeyInterpolation.Linear, []);
        var sequence = new NifNameTargetedAnimationClip(
            "Idle", 1f, 0f, 1f, NifCycleType.Loop, "Bip01",
            [Moving("Bip01", Vector3.Zero, new Vector3(0f, 3f, 0f)), Moving("Bip01 NonAccum", first, shifted),
                Moving("Bip01 L Foot", plantedInGame - first, plantedInGame - shifted)],
            [], 0);
        var stored = scene.Nodes.Select(static node => node.WorldTransform).ToArray();

        var report = BethesdaViewerActorIdleAnimation.AttachSequences(scene, [sequence],
            TestContext.Current.CancellationToken);
        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(static node => node.ParentIndex).ToArray(),
            Assert.Single(scene.AnimationClips));
        var worlds = new Matrix4x4[scene.Nodes.Count];

        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, report.Outcome);
        Assert.Equal(1, report.SuppressedRootTrackCount);
        evaluator.EvaluateNodeWorlds(0f, worlds);
        for (var index = 0; index < worlds.Length; index++)
        {
            Assert.True(LargestElement(worlds[index] - stored[index]) <= 1e-4f, $"Node {index} differs at t = 0.");
        }

        for (var step = 1; step <= 10; step++)
        {
            evaluator.EvaluateNodeWorlds(step / 10f, worlds);
            AssertNear(stored[3].Translation, worlds[3].Translation, 1e-4f);
            AssertNear(stored[1].Translation, worlds[1].Translation, 1e-5f);
        }

        evaluator.EvaluateNodeWorlds(0.5f, worlds);
        Assert.InRange(Vector3.Distance(stored[2].Translation, worlds[2].Translation), 1.5f, 1.7f);
    }

    private static NifNodeTrack KeyedRotation(string nodeName, Quaternion first, Quaternion second) => new(
        nodeName, 1f, 0f,
        NifKeyInterpolation.Linear,
        [new NifQuatKey(0f, first), new NifQuatKey(1f, second)],
        NifKeyInterpolation.Linear, [],
        NifKeyInterpolation.Linear, []);

    private static float LargestElement(Matrix4x4 value) => new[]
    {
        value.M11, value.M12, value.M13, value.M14, value.M21, value.M22, value.M23, value.M24,
        value.M31, value.M32, value.M33, value.M34, value.M41, value.M42, value.M43, value.M44
    }.Max(MathF.Abs);

    /// <summary>A playing report names the file and the rules; the counts appear only when nonzero.</summary>
    [Fact]
    public void StatusLinesNameFileAndRules()
    {
        var withCounts = BethesdaViewerActorIdleAnimation.DescribeForViewer(PlayingReport(still: 2, held: 1));
        Assert.Equal(PlayingKeysWithCounts, withCounts.Select(static line => line.ResourceKey).ToArray());
        Assert.Equal(IdlePath, withCounts[0].Arguments[0]);
        Assert.Equal(2, withCounts[2].Arguments[0]);
        Assert.Equal(1, withCounts[3].Arguments[0]);

        var withoutCounts = BethesdaViewerActorIdleAnimation.DescribeForViewer(PlayingReport(still: 0, held: 0));
        Assert.Equal(PlayingKeysWithoutCounts, withoutCounts.Select(static line => line.ResourceKey).ToArray());
    }

    private static BethesdaViewerActorIdleReport PlayingReport(int still, int held) => new(
        BethesdaViewerActorIdleOutcome.Playing, IdlePath, BethesdaViewerActorIdleReason.SkeletonFolderIdle, "Idle", 4f,
        60, held, 2, 3, still, "Loaded 1/1 sequence(s) from mtidle.kf.");

    /// <summary>
    ///     Root 0; 1 Bip01, 2 Bip01 NonAccum, 3 Bip01 Spine (identity), 4 Bip01 Head (T(10,0,0)), 5 Bip01 R UpperArm
    ///     (T(0,5,0)); 6 the eye's own identity attachment node under the root, as AddRigidSubmesh makes it.
    /// </summary>
    private static BethesdaViewerScene CreateScene(BethesdaGame game = BethesdaGame.Fallout3,
        BethesdaViewerScenePurpose purpose = BethesdaViewerScenePurpose.NpcAppearance, string part = "eye")
    {
        var scene = new BethesdaViewerScene("synthetic actor", purpose, game: game);
        var identity = Matrix4x4.Identity;
        var head = Matrix4x4.CreateTranslation(10f, 0f, 0f);
        var arm = Matrix4x4.CreateTranslation(0f, 5f, 0f);
        scene.AddNode("Bip01", 0, identity, identity, BethesdaViewerNodeRole.Skeleton, "Bip01");
        scene.AddNode("Bip01 NonAccum", 1, identity, identity, BethesdaViewerNodeRole.Skeleton, "Bip01 NonAccum");
        scene.AddNode("Bip01 Spine", 2, identity, identity, BethesdaViewerNodeRole.Skeleton, "Bip01 Spine");
        scene.AddNode("Bip01 Head", 3, head, head, BethesdaViewerNodeRole.Skeleton, "Bip01 Head");
        scene.AddNode("Bip01 R UpperArm", 3, arm, arm, BethesdaViewerNodeRole.Skeleton, "Bip01 R UpperArm");
        scene.AddNode("eyelefthuman_0", 0, identity, identity, BethesdaViewerNodeRole.Attachment);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "eyelefthuman",
            NodeIndex = EyeNode,
            Submesh = new RenderableSubmesh
            {
                Positions = part == "empty" ? [] : [11f, 0f, 0f, 11f, 1f, 0f, 11f, 0f, 1f],
                Triangles = part == "empty" ? [] : [0, 1, 2]
            },
            Skin = part == "skinned"
                ? new BethesdaViewerSkinBinding
                {
                    JointNodeIndices = [4],
                    InverseBindMatrices = [Matrix4x4.Identity],
                    PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]]
                }
                : null,
            FollowBoneName = part switch
            {
                "missing-bone" => "Bip01 Missing",
                "no-bone" => null,
                _ => "Bip01 Head"
            }
        });
        scene.ActorIdlePose = new BethesdaViewerActorIdlePose(IdlePath,
            BethesdaViewerActorIdleReason.SkeletonFolderIdle, ["Bip01 R UpperArm"]);
        return scene;
    }

    /// <summary>One sequence, accum root Bip01: a quarter turn about Z over one second on each named node.</summary>
    private static NifNameTargetedAnimationClip IdleSequence() => new(
        "Idle", 1f, 0f, 1f, NifCycleType.Clamp, "Bip01",
        [Rotation("Bip01"), Still("Bip01 NonAccum"), Rotation("Bip01 Spine"), Rotation("Bip01 R UpperArm")],
        [], 0);

    /// <summary>A NonAccum track that keeps its first key: bound, and the shared fixtures' poses do not move.</summary>
    private static NifNodeTrack Still(string nodeName) => new(
        nodeName, 1f, 0f,
        NifKeyInterpolation.Linear,
        [new NifQuatKey(0f, Quaternion.Identity), new NifQuatKey(1f, Quaternion.Identity)],
        NifKeyInterpolation.Linear, [],
        NifKeyInterpolation.Linear, []);

    private static NifNodeTrack Rotation(string nodeName) => new(
        nodeName, 1f, 0f,
        NifKeyInterpolation.Linear,
        [new NifQuatKey(0f, Quaternion.Identity), new NifQuatKey(1f, Quaternion.CreateFromAxisAngle(Vector3.UnitZ,
            MathF.PI / 2f))],
        NifKeyInterpolation.Linear, [],
        NifKeyInterpolation.Linear, []);

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance)
    {
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"Expected {expected}, got {actual}.");
    }
}
