using System.Numerics;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Source-bound head profile admission and audio-position replay, without a renderer or native clock.</summary>
public sealed class ActorSpeechPlaybackHeadTests
{
    private const long Generation = 37;
    private const uint NpcId = 0x1234;
    private static readonly TimeSpan Peak = TimeSpan.FromMilliseconds(50);

    /// <summary>The selected immutable settings travel through exact source admission and survive replay without observing file changes.</summary>
    [Fact]
    public void SelectedSettingsRemainBoundToThePreparedSourceAndPlayback()
    {
        var settingsBytes = System.Text.Encoding.ASCII.GetBytes(FnvSpeechHeadSettingsTests.Ini("3", "5", "7"));
        var settings = FnvSpeechHeadSettings.Parse(settingsBytes, "selected.ini");
        var selected = Selection(); var source = SpeechRigFixture.Head(); var scene = Scene();
        var prepared = PrepareScene(scene, Rig(source), source, HeadTarget(selected, scene));
        var playback = ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), prepared, 30,
            TestContext.Current.CancellationToken, settings);
        Array.Clear(settingsBytes);
        Assert.Same(settings, playback.FnvHeadSettings);
        Assert.Equal(settings.ProfileId, playback.HeadTrackProfileId);
        var frame = playback.Sample(Generation, Peak);
        Assert.Equal(new[] { 0.75f, -2.5f, 5.25f }, frame.HeadTransformWeights.ToArray());
        Assert.Equal(1f, frame.Weights.Span[0]);
        playback.Sample(Generation, TimeSpan.FromSeconds(2));
        Assert.Equal(frame.Weights.ToArray(), playback.Sample(Generation, Peak).Weights.ToArray());
        playback.Reset(Generation);
        Assert.Equal(frame.Weights.ToArray(), playback.Sample(Generation, Peak).Weights.ToArray());
        Assert.Throws<InvalidOperationException>(() => playback.Sample(Generation + 1, Peak));
        Assert.Throws<OperationCanceledException>(() => playback.Sample(Generation, Peak, new CancellationToken(canceled: true)));
        Assert.Throws<InvalidOperationException>(() => ActorSpeechPlayback.Prepare(Generation, Selection(bodyOffset: 200),
            Timeline(), prepared, 30, TestContext.Current.CancellationToken, settings));
        Assert.Throws<InvalidOperationException>(() => ActorSpeechPlayback.Prepare(Generation, Selection(npcOffset: 180),
            Timeline(), prepared, 30, TestContext.Current.CancellationToken, settings));
        Assert.Throws<NotSupportedException>(() => ActorSpeechPlayback.Prepare(Generation, Selection(BethesdaGame.Fallout3),
            Timeline(), prepared, 30, TestContext.Current.CancellationToken, settings));
        var unbound = PrepareScene(scene, Rig(source), source);
        Assert.Throws<NotSupportedException>(() => ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), unbound,
            30, TestContext.Current.CancellationToken, settings));
    }

    [Fact]
    public void ExplicitProfileOwnsScaledTargetsAndReplaysWithoutAccumulation()
    {
        var samples = Samples();
        var original = samples.ToArray();
        var rig = Rig(SpeechRigFixture.Head());
        var delay = Selection().ResolveSpeechDelay(TestContext.Current.CancellationToken);
        var playback = ActorSpeechPlayback.CreateWitnessedFnvPcHeadDefaults(Generation,
            LipSpeechFixture.Wrap(0, samples), delay, rig, 30, TestContext.Current.CancellationToken);
        Assert.Equal(original, samples);
        Array.Clear(samples);

        var peak = playback.Sample(Generation, Peak, TestContext.Current.CancellationToken);
        Assert.Equal("fnv-pc-1.4-witnessed-head-defaults-2.0", playback.HeadTrackProfileId);
        Assert.Same(delay, playback.SpeechDelay);
        Assert.Equal(new[] { 0.5f, -1f, 1.5f }, peak.HeadTransformWeights.ToArray());
        Assert.Equal(1f, peak.Weights.Span[0]);
        Assert.Equal(new Vector3(0, 0, -0.5f), peak.GetPose(ActorSpeechPartKind.Head).Span[0]);
        Assert.Equal(peak.Weights.ToArray(), playback.Sample(Generation, Peak,
            TestContext.Current.CancellationToken).Weights.ToArray());

        var tail = playback.Sample(Generation, TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        AssertNeutral(tail);
        var seekBack = playback.Sample(Generation, Peak, TestContext.Current.CancellationToken);
        Assert.Equal(peak.Weights.ToArray(), seekBack.Weights.ToArray());
        Assert.Equal(peak.GetPose(ActorSpeechPartKind.Head).ToArray(), seekBack.GetPose(ActorSpeechPartKind.Head).ToArray());
        AssertNeutral(playback.Reset(Generation, TestContext.Current.CancellationToken));
        Assert.Equal(0, playback.CompletedSteps);
        Assert.Equal(peak.Weights.ToArray(), playback.Sample(Generation, Peak,
            TestContext.Current.CancellationToken).Weights.ToArray());
        // Later samples and resets must not rewrite an already returned frame.
        Assert.Equal(new[] { 0.5f, -1f, 1.5f }, peak.HeadTransformWeights.ToArray());
        Assert.Equal(new Vector3(0, 0, -0.5f), peak.GetPose(ActorSpeechPartKind.Head).Span[0]);
    }

    [Fact]
    public void HeadPlaybackRejectsSourceReplacementAndCancellationBeforeCursorMutation()
    {
        var selected = Selection();
        var playback = ActorSpeechPlayback.CreateWitnessedFnvPcHeadDefaults(Generation, Timeline(),
            selected.ResolveSpeechDelay(TestContext.Current.CancellationToken), Rig(SpeechRigFixture.Head()), 60,
            TestContext.Current.CancellationToken);
        var peak = playback.Sample(Generation, Peak, TestContext.Current.CancellationToken);
        var steps = playback.CompletedSteps;
        Assert.Throws<InvalidOperationException>(() => playback.Sample(Generation + 1, TimeSpan.FromSeconds(2)));
        Assert.Throws<InvalidOperationException>(() => playback.Reset(Generation + 1));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => playback.Sample(Generation,
            TimeSpan.FromSeconds(2), canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => playback.Reset(Generation, canceled.Token));
        Assert.Equal(steps, playback.CompletedSteps);
        Assert.Equal(peak.Weights.ToArray(), playback.Sample(Generation, Peak,
            TestContext.Current.CancellationToken).Weights.ToArray());
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void GameIdentityAndAuthoredBodyPartsDoNotImplicitlyActivateHeadDefaults(BethesdaGame game)
    {
        var selected = Selection(game);
        var source = SpeechRigFixture.Head();
        var rig = Rig(source);
        var scene = Scene(game);
        var prepared = PrepareScene(scene, rig, source);
        var ordinary = ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), rig, 30,
            TestContext.Current.CancellationToken);
        var unbound = ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), prepared, 30,
            TestContext.Current.CancellationToken);

        Assert.Null(prepared.HeadTarget);
        Assert.Null(ordinary.HeadTrackProfileId);
        Assert.Null(unbound.HeadTrackProfileId);
        Assert.Equal(new[] { 0.25f, -0.5f, 0.75f }, ordinary.Sample(Generation, Peak,
            TestContext.Current.CancellationToken).HeadTransformWeights.ToArray());
        Assert.Equal(new[] { 0.25f, -0.5f, 0.75f }, unbound.Sample(Generation, Peak,
            TestContext.Current.CancellationToken).HeadTransformWeights.ToArray());
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, "fnv-pc-1.4-witnessed-head-defaults-2.0")]
    [InlineData(BethesdaGame.Fallout3, "fo3-pc-1.7.0.4-witnessed-head-defaults-2.0")]
    public void ExactPreparedHeadTargetSelectsProfileAndRetainsTheSelectedTiming(BethesdaGame game, string profile)
    {
        var selected = Selection(game);
        var source = SpeechRigFixture.Head();
        var rig = Rig(source);
        var scene = Scene(game);
        var target = HeadTarget(selected, scene);
        var prepared = PrepareScene(scene, rig, source, target);
        var playback = ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), prepared, 30,
            TestContext.Current.CancellationToken);

        Assert.Same(target, prepared.HeadTarget);
        Assert.Same(rig, playback.Rig);
        Assert.Equal(profile, playback.HeadTrackProfileId);
        Assert.Same(FnvSpeechHeadSettings.Defaults, playback.FnvHeadSettings);
        Assert.Equal(0f, playback.SpeechDelay.Value);
        Assert.Equal(selected.Order.Entries[0].Path, playback.SpeechDelay.Winner!.SourceName);
        var peak = playback.Sample(Generation, Peak, TestContext.Current.CancellationToken);
        Assert.Equal(Generation, peak.SourceGeneration);
        Assert.Equal(new[] { 0.5f, -1f, 1.5f }, peak.HeadTransformWeights.ToArray());
        var binding = Assert.Single(prepared.Bindings).Value;
        binding.ValidatePlayback(playback);
        Assert.Equal(new Vector3(0, 0, -0.5f), binding.GetPose(peak, TestContext.Current.CancellationToken)[0]);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, "generation")]
    [InlineData(BethesdaGame.FalloutNewVegas, "game")]
    [InlineData(BethesdaGame.FalloutNewVegas, "physical-winner")]
    [InlineData(BethesdaGame.FalloutNewVegas, "npc-winner")]
    [InlineData(BethesdaGame.Fallout3, "generation")]
    [InlineData(BethesdaGame.Fallout3, "game")]
    [InlineData(BethesdaGame.Fallout3, "physical-winner")]
    [InlineData(BethesdaGame.Fallout3, "npc-winner")]
    public void PreparedHeadCannotBeBorrowedByAnotherSourceSelection(BethesdaGame game, string mismatch)
    {
        var selected = Selection(game);
        var source = SpeechRigFixture.Head();
        var scene = Scene(game);
        var prepared = PrepareScene(scene, Rig(source), source, HeadTarget(selected, scene));
        var replacement = mismatch switch
        {
            "game" => Selection(game == BethesdaGame.Fallout3 ? BethesdaGame.FalloutNewVegas : BethesdaGame.Fallout3),
            "physical-winner" => Selection(game, bodyOffset: 200),
            "npc-winner" => Selection(game, npcOffset: 180),
            _ => selected
        };
        var generation = mismatch == "generation" ? Generation + 1 : Generation;

        Assert.Throws<InvalidOperationException>(() => ActorSpeechPlayback.Prepare(generation, replacement,
            Timeline(), prepared, 30, TestContext.Current.CancellationToken));
        // A refusal must leave the original preparation usable with its actual source.
        var valid = ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), prepared, 30,
            TestContext.Current.CancellationToken);
        Assert.Equal(new[] { 0.5f, -1f, 1.5f }, valid.Sample(Generation, Peak,
            TestContext.Current.CancellationToken).HeadTransformWeights.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScenePreparationRejectsForeignHeadBindingBeforePublication(bool differentScene)
    {
        var selected = Selection();
        var source = SpeechRigFixture.Head();
        var rig = Rig(source);
        var original = Scene();
        var target = HeadTarget(selected, original);
        var destination = differentScene ? Scene() : original;
        var generation = differentScene ? Generation : Generation + 1;

        Assert.Throws<InvalidOperationException>(() => ActorSpeechScenePreparation.Create(destination, rig,
            generation, [new("meshes/head.nif", source)], new ActorSpeechSceneCapture(), [],
            TestContext.Current.CancellationToken, target));
        Assert.Empty(destination.SourceNotes);
        Assert.Empty(original.SourceNotes);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void BoundHeadDoesNotInventMissingSpeechTimingAndCancellationPreventsPreparation(BethesdaGame game)
    {
        var selected = Selection(game, includeDelay: false);
        var source = SpeechRigFixture.Head();
        var scene = Scene(game);
        var prepared = PrepareScene(scene, Rig(source), source, HeadTarget(selected, scene));
        Assert.True(selected.HasCompleteGameSettingSources);
        Assert.Throws<InvalidOperationException>(() => ActorSpeechPlayback.Prepare(Generation, selected,
            Timeline(), prepared, 30, TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => ActorSpeechPlayback.Prepare(Generation,
            selected, Timeline(), prepared, 30, canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
    }

    /// <summary>A genuine FO3 target still cannot borrow FNV's explicit INI route, and refusal leaves default preparation usable.</summary>
    [Fact]
    public void Fallout3TargetRefusesExplicitIniWithoutChangingItsDefaultProfile()
    {
        var selected = Selection(BethesdaGame.Fallout3);
        var source = SpeechRigFixture.Head();
        var scene = Scene(BethesdaGame.Fallout3);
        var prepared = PrepareScene(scene, Rig(source), source, HeadTarget(selected, scene));
        var settings = FnvSpeechHeadSettings.Parse(System.Text.Encoding.ASCII.GetBytes(
            FnvSpeechHeadSettingsTests.Ini("3", "5", "7")), "selected.ini");
        Assert.Throws<NotSupportedException>(() => ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), prepared,
            30, TestContext.Current.CancellationToken, settings));
        var playback = ActorSpeechPlayback.Prepare(Generation, selected, Timeline(), prepared, 30,
            TestContext.Current.CancellationToken);
        Assert.Equal("fo3-pc-1.7.0.4-witnessed-head-defaults-2.0", playback.HeadTrackProfileId);
        Assert.Equal(new[] { 0.5f, -1f, 1.5f }, playback.Sample(Generation, Peak).HeadTransformWeights.ToArray());
    }

    private static ActorSpeechRig Rig(ActorSpeechPartSource source) => ActorSpeechRig.Create([source],
        FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);

    private static LipTimeline Timeline() => LipSpeechFixture.Wrap(0, Samples());

    private static float[] Samples()
    {
        var values = new float[66];
        for (var row = 0; row < 2; row++)
        {
            values[row * 33] = 1f;
            values[row * 33 + 30] = 0.25f;
            values[row * 33 + 31] = -0.5f;
            values[row * 33 + 32] = 0.75f;
        }
        return values;
    }

    private static void AssertNeutral(ActorSpeechFrame frame)
    {
        Assert.Equal(new float[33], frame.Weights.ToArray());
        Assert.Equal(SpeechRigFixture.HeadRest, frame.GetPose(ActorSpeechPartKind.Head).ToArray());
    }

    private static ActorSpeechHeadTarget HeadTarget(LoadOrderSelectionView selected, BethesdaViewerScene scene) =>
        selected.Records.Game == BethesdaGame.Fallout3
            ? ActorSpeechHeadTarget.ResolveFallout3Pc1704(selected.Records, ActorSourceIdentity.FromSelectedView(selected),
                NpcId, Generation, scene, ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken)
            : ActorSpeechHeadTarget.ResolveNewVegasPc14(selected.Records, ActorSourceIdentity.FromSelectedView(selected),
                NpcId, Generation, scene, ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken);

    private static ActorSpeechScenePreparation PrepareScene(BethesdaViewerScene scene, ActorSpeechRig rig,
        ActorSpeechPartSource source, ActorSpeechHeadTarget? target = null) => ActorSpeechScenePreparation.Create(
        scene, rig, Generation, [new("meshes/head.nif", source)], new ActorSpeechSceneCapture(), [],
        TestContext.Current.CancellationToken, target);

    /// <summary>A literal destination in the existing head fixture's vertex domain; no rendering or asset lookup.</summary>
    private static BethesdaViewerScene Scene(BethesdaGame game = BethesdaGame.FalloutNewVegas)
    {
        var scene = new BethesdaViewerScene("portable head playback", BethesdaViewerScenePurpose.NpcAppearance,
            new BethesdaViewerBounds(Vector3.Zero, Vector3.One), game);
        var head = scene.AddNode("Visible head name", 0, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Skeleton, "AuthoredIkTarget", 7);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Bound face", NodeIndex = head,
            Submesh = new RenderableSubmesh
            {
                SourceNifPath = "meshes/head.nif", SourceBlockIndex = 3,
                Positions = [0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1], Triangles = [0, 1, 2, 0, 2, 3]
            },
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [head], InverseBindMatrices = [Matrix4x4.Identity],
                PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)], [(0, 1f)]]
            }
        });
        return scene;
    }

    /// <summary>Complete original-setting headers and typed records, passed through the existing selection adapter.</summary>
    private static LoadOrderSelectionView Selection(BethesdaGame game = BethesdaGame.FalloutNewVegas,
        long bodyOffset = 100, long npcOffset = 80, bool includeDelay = true)
    {
        var path = Path.GetFullPath("head-playback-master.esm");
        var order = PluginLoadOrder.Create([path], false, _ => []);
        var records = new RecordCollection
        {
            Game = game,
            Npcs = [new NpcRecord { FormId = NpcId, Offset = npcOffset }],
            BodyPartData = [new BodyPartDataRecord
            {
                FormId = 0x1D, Offset = bodyOffset, HasCompleteOrderedParts = true,
                OrderedParts = [new("Head", "DamageNode", "AuthoredIkTarget", 0x22, 1)]
            }]
        };
        var scan = new EsmRecordScanResult
        {
            Game = game,
            MainRecords = [new("NPC_", 20, 0, NpcId, npcOffset, false), new("BPTD", 20, 0, 0x1D, bodyOffset, false)]
        };
        if (includeDelay)
        {
            records.GameSettings.Add(new GameSettingRecord
            {
                FormId = 0x800, Offset = 24, EditorId = SpeechDelayResolver.EditorId,
                ValueType = GameSettingType.Float, FloatValue = 0f
            });
            scan.MainRecords.Add(new("GMST", 20, 0, 0x800, 24, false));
        }
        return LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);
    }
}
