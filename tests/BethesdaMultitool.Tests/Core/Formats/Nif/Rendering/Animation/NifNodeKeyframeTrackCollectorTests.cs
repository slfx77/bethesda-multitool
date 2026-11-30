using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

public sealed class NifNodeKeyframeTrackCollectorTests
{
    // Block indices of WheelScene (see its summary).
    private const int RootBlock = 0;
    private const int DecoyBlock = 1;
    private const int WheelBlock = 2;
    private const int DecoyShapeBlock = 3;
    private const int WheelShapeBlock = 4;

    private static readonly float[] WheelKeyTimes = [0f, 0.25f, 0.5f];

    [Fact]
    public void CompatibleActiveMovingReverseControllersRetainTheirExactClock()
    {
        var tracks = new Dictionary<int, NifNodeTrack>
        {
            [10] = MovingTrack("Rock_1"),
            [20] = MovingTrack("Rock_2"),
            // A static controller cannot affect the presentation period and is deliberately ignored.
            [30] = StaticTrack("Static")
        };
        var headers = new Dictionary<int, NifTimeControllerHeader>
        {
            [10] = ReverseHeader(),
            [20] = ReverseHeader(),
            [30] = ReverseHeader() with { Frequency = 7f, StopTime = 2f }
        };

        var cycle = NifNodeKeyframeTrackCollector.ResolveCompatibleReverseCycle(
            tracks,
            headers,
            BonesFor(tracks));

        Assert.NotNull(cycle);
        Assert.Equal(1f, cycle.Value.Frequency);
        Assert.Equal(0f, cycle.Value.Phase);
        Assert.Equal(0f, cycle.Value.StartTime);
        Assert.Equal(49.06667f, cycle.Value.StopTime);
        Assert.Equal(NifCycleType.Reverse, cycle.Value.Cycle);
        Assert.Equal([0, 1], Assert.IsType<int[]>(cycle.Value.TrackIndices));
    }

    [Theory]
    [InlineData("frequency")]
    [InlineData("phase")]
    [InlineData("start")]
    [InlineData("stop")]
    [InlineData("inactive")]
    [InlineData("non-finite")]
    public void IncompatibleMovingControllerGraphWithholdsTheFullCycle(string mismatch)
    {
        var first = ReverseHeader();
        var second = mismatch switch
        {
            "frequency" => first with { Frequency = 2f },
            "phase" => first with { Phase = 1f },
            "start" => first with { StartTime = 1f },
            "stop" => first with { StopTime = 48f },
            "inactive" => first with { Flags = 0x0002 },
            "non-finite" => first with { StopTime = float.PositiveInfinity },
            _ => throw new ArgumentOutOfRangeException(nameof(mismatch))
        };
        var tracks = new Dictionary<int, NifNodeTrack>
        {
            [10] = MovingTrack("Rock_1"),
            [20] = MovingTrack("Rock_2")
        };
        var headers = new Dictionary<int, NifTimeControllerHeader>
        {
            [10] = first,
            [20] = second
        };

        Assert.Null(NifNodeKeyframeTrackCollector.ResolveCompatibleReverseCycle(
            tracks,
            headers,
            BonesFor(tracks)));
    }

    [Fact]
    public void MixedClampAndReverseMovingTracksSelectOnlyTheReverseLane()
    {
        var tracks = new Dictionary<int, NifNodeTrack>
        {
            [10] = MovingTrack("Body"),
            [20] = MovingTrack("Rock_1"),
            [30] = MovingTrack("Rock_2")
        };
        var headers = new Dictionary<int, NifTimeControllerHeader>
        {
            [10] = ReverseHeader() with { Flags = 0x000C },
            [20] = ReverseHeader(),
            [30] = ReverseHeader()
        };

        var cycle = NifNodeKeyframeTrackCollector.ResolveCompatibleReverseCycle(
            tracks,
            headers,
            BonesFor(tracks));

        Assert.NotNull(cycle);
        Assert.Equal([1, 2], Assert.IsType<int[]>(cycle.Value.TrackIndices));
    }

    [Fact]
    public void MissingControllerForAMovingTrackWithholdsTheFullCycle()
    {
        var tracks = new Dictionary<int, NifNodeTrack>
        {
            [10] = MovingTrack("Rock_1"),
            [20] = MovingTrack("Rock_2")
        };
        var headers = new Dictionary<int, NifTimeControllerHeader>
        {
            [10] = ReverseHeader()
        };

        Assert.Null(NifNodeKeyframeTrackCollector.ResolveCompatibleReverseCycle(
            tracks,
            headers,
            BonesFor(tracks)));
    }

    /// <summary>
    ///     MW-XBOX-NAMELESS-ANIM: a keyframe controller on a NAMELESS node (every name of the Xbox Morrowind dynamo is
    ///     empty) is collected like a named node's: one rig bone for the wheel's block with its three keys and the
    ///     Idle window, the bone and the track both named <c>#2</c>. Near miss: the collector at abb08b27b skipped a
    ///     node whose name is empty before it read the controller, so the nameless file returned no animation (the
    ///     first assertion fails there); the named twin (wheel) gives the same block, keys and window, so only the
    ///     label differs. The still nameless decoy (block 1, before the wheel) never joins the rig.
    /// </summary>
    /// <param name="named">Whether the scene stores its names (the Steam copy) or none (the Xbox discs).</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnimatedNodeTrackIsKeyedByItsBlockWhateverItsName(bool named)
    {
        var data = WheelScene(named);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));

        var animation = Assert.IsType<NifMeshAnimation>(NifNodeKeyframeTrackCollector.Collect(data, nif, true));

        var slot = Assert.Single(Enumerable.Range(0, animation.Tracks.Length),
            index => animation.Tracks[index] is not null);
        var track = Assert.IsType<NifNodeTrack>(animation.Tracks[slot]);
        var bone = animation.Bones[slot];
        Assert.Equal(WheelBlock, bone.SourceBlockIndex);
        Assert.Equal(named ? "wheel" : "#2", bone.Name);
        Assert.Equal(bone.Name, track.NodeName);
        Assert.Equal(RootBlock, animation.Bones[bone.ParentIndex].SourceBlockIndex);
        Assert.Equal(new Vector3(0, 0, 5), bone.RestTranslation);
        Assert.True(track.HasMotion);
        Assert.Equal(NifKeyInterpolation.Linear, track.RotationInterpolation);
        Assert.Equal(WheelKeyTimes, track.RotationKeys.Select(static key => key.Time));
        Assert.Empty(track.TranslationKeys);
        Assert.Empty(track.ScaleKeys);
        Assert.Equal(0f, animation.ClipStart);
        Assert.Equal(0.5f, animation.ClipStop);
        Assert.True(animation.ClipLoops);
        Assert.DoesNotContain(animation.Bones, static candidate => candidate.SourceBlockIndex == DecoyBlock);
    }

    /// <summary>
    ///     The Assets preview route (NifBrowserService: the export scene, the viewer scene, then
    ///     BethesdaViewerNifAnimationAdapter) binds the nameless wheel's track to the wheel's scene node by its source
    ///     block, so "Embedded Idle" exists and moves the right node. Near miss: the nameless decoy is the first
    ///     nameless node in block and scene order, so a rule that bound a nameless track by its (empty) name, or to the
    ///     first nameless node, would reach the decoy; the named twin binds the same node.
    /// </summary>
    /// <param name="named">Whether the scene stores its names (the Steam copy) or none (the Xbox discs).</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmbeddedClipBindsTheAnimatedNodeByItsBlockWhateverItsName(bool named)
    {
        var data = WheelScene(named);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var exported = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(data, nif, "wheel.nif"));
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(
            exported, "wheel.nif", BethesdaViewerScenePurpose.RawNif);
        var animation = Assert.IsType<NifMeshAnimation>(NifNodeKeyframeTrackCollector.Collect(data, nif, true));

        var clip = BethesdaViewerNifAnimationAdapter.TryCreateClip(scene, animation);

        Assert.NotNull(clip);
        Assert.Equal("Embedded Idle", clip.Name);
        var bound = Assert.Single(clip.NodeTracks);
        var wheelNode = Assert.Single(Enumerable.Range(0, scene.Nodes.Count),
            index => scene.Nodes[index].SourceBlockIndex == WheelBlock);
        var decoyNode = Assert.Single(Enumerable.Range(0, scene.Nodes.Count),
            index => scene.Nodes[index].SourceBlockIndex == DecoyBlock);
        Assert.True(decoyNode < wheelNode);
        Assert.Equal(wheelNode, bound.NodeIndex);
        Assert.Equal(named ? "wheel" : null, scene.Nodes[wheelNode].LookupName);
        Assert.Equal(WheelKeyTimes, bound.RotationKeys.Select(static key => key.Time));
        Assert.Equal(0f, clip.StartTime);
        Assert.Equal(0.5f, clip.EndTime);
    }

    /// <summary>
    ///     The placed-world route (ReferenceMeshDecoder12's rigid branch: no skin, so the collected rig is baked per
    ///     shape) moves the shape under the nameless wheel and nothing under the still decoy. The probe (1, 0, 0) sits
    ///     still at the first key and is carried about 1.4 units at a quarter turn. Near miss: with the name gate the
    ///     collector returned null here and the decoder baked nothing, so the wheel stood still in the world view.
    /// </summary>
    [Fact]
    public void PlacedRigidBakeMovesOnlyTheShapeUnderTheNamelessWheel()
    {
        var data = WheelScene(false);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var signature = NifAnimationDetector.Detect(data, nif);
        Assert.False(signature.HasInternalSkin);
        Assert.True(signature.HasNodeKeyframeTracks);
        var rig = Assert.IsType<NifMeshAnimation>(NifNodeKeyframeTrackCollector.Collect(data, nif));

        var baked = NifRigidNodeAnimationBaker.Bake(data, nif, rig);

        Assert.NotNull(baked);
        Assert.Contains(WheelShapeBlock, baked.Keys);
        Assert.DoesNotContain(DecoyShapeBlock, baked.Keys);
        Assert.DoesNotContain(DecoyBlock, baked.Keys);
        var wheel = baked[WheelShapeBlock];
        var probe = Vector3.UnitX;
        Assert.True(Vector3.Distance(probe, Vector3.Transform(probe, wheel.Evaluate(0.0))) < 1e-3f);
        Assert.True(Vector3.Distance(probe, Vector3.Transform(probe, wheel.Evaluate(0.25))) > 1f);
    }

    private static NifTimeControllerHeader ReverseHeader()
    {
        return new NifTimeControllerHeader(
            -1,
            0x000A,
            1f,
            0f,
            0f,
            49.06667f,
            0);
    }

    private static NifNodeTrack MovingTrack(string name)
    {
        return new NifNodeTrack(
            name,
            1f,
            0f,
            NifKeyInterpolation.Linear,
            [],
            NifKeyInterpolation.Linear,
            [new NifVec3Key(0f, Vector3.Zero), new NifVec3Key(49.06667f, Vector3.One)],
            NifKeyInterpolation.Linear,
            []);
    }

    private static NifNodeTrack StaticTrack(string name)
    {
        return new NifNodeTrack(
            name,
            1f,
            0f,
            NifKeyInterpolation.Linear,
            [],
            NifKeyInterpolation.Linear,
            [new NifVec3Key(0f, Vector3.Zero)],
            NifKeyInterpolation.Linear,
            []);
    }

    private static NifAnimBone[] BonesFor(IReadOnlyDictionary<int, NifNodeTrack> tracks)
    {
        return tracks
            .Select(static pair => new NifAnimBone(
                pair.Value.NodeName,
                -1,
                Vector3.Zero,
                Quaternion.Identity,
                1f,
                pair.Key))
            .ToArray();
    }

    /// <summary>
    ///     A NetImmerse 4.0.0.2 scene shaped like the Xbox dynamo, laid by the K8 writer (NifK8Stream): the root
    ///     NiNode (block 0) over a still NiNode "Decoy" (1, with its NiTriShape 3) and an NiBSAnimationNode "wheel"
    ///     (2, 5 units up, with its NiTriShape 4), each shape on its own NiTriShapeData (5, 6). The wheel's
    ///     NiKeyframeController (7) turns it about Z by three linear rotation keys (NiKeyframeData 8: 0, 90 and 180
    ///     degrees at 0, 0.25 and 0.5 s), and the root's NiTextKeyExtraData (9) holds "Idle: Start" at 0 and
    ///     "Idle: Stop" at 0.5.
    ///     <paramref name="named" /> false stores every name empty, as the Xbox discs do.
    /// </summary>
    private static byte[] WheelScene(bool named)
    {
        var s = new NifK8Stream();
        var root = s.Reserve();
        var decoy = s.Reserve();
        var wheel = s.Reserve();
        var decoyShape = s.Reserve();
        var wheelShape = s.Reserve();
        var decoyData = s.Reserve();
        var wheelData = s.Reserve();
        var controller = s.Reserve();
        var keys = s.Reserve();
        var textKeys = s.Reserve();
        s.Set(root, "NiNode", w => NifK8MorrowindFixtures.Node(w, Stored("Root"), [decoy, wheel], [],
            extraData: textKeys));
        s.Set(decoy, "NiNode", w => NifK8MorrowindFixtures.Node(w, Stored("Decoy"), [decoyShape], []));
        s.Set(wheel, "NiBSAnimationNode", w => NifK8MorrowindFixtures.Node(w, Stored("wheel"), [wheelShape], [],
            translation: new Vector3(0, 0, 5), controller: controller));
        s.Set(decoyShape, "NiTriShape", w => NifK8MorrowindFixtures.TriShape(w, Stored("DecoyShape"), decoyData, []));
        s.Set(wheelShape, "NiTriShape", w => NifK8MorrowindFixtures.TriShape(w, Stored("WheelShape"), wheelData, []));
        s.Set(decoyData, "NiTriShapeData", WriteTriangle);
        s.Set(wheelData, "NiTriShapeData", WriteTriangle);
        s.Set(controller, "NiKeyframeController", w =>
        {
            NifK8MorrowindFixtures.TimeController(w, wheel);
            w.Write(keys);
        });
        s.Set(keys, "NiKeyframeData", w =>
        {
            w.Write((uint)WheelKeyTimes.Length); // Num Rotation Keys
            w.Write(1u); // Rotation Type: linear
            for (var index = 0; index < WheelKeyTimes.Length; index++)
            {
                // A quarter turn per key about Z, stored w, x, y, z.
                var half = index * MathF.PI / 4f;
                w.Write(WheelKeyTimes[index]);
                w.Write(MathF.Cos(half));
                w.Write(0f);
                w.Write(0f);
                w.Write(MathF.Sin(half));
            }

            w.Write(0u); // Translations: Num Keys
            w.Write(0u); // Scales: Num Keys
        });
        s.Set(textKeys, "NiTextKeyExtraData",
            w => NifK8MorrowindFixtures.TextKeyExtraData(w, [(0f, "Idle: Start"), (0.5f, "Idle: Stop")]));
        return s.Build(root);

        string Stored(string name) => named ? name : "";
    }

    private static void WriteTriangle(BinaryWriter w)
    {
        NifK8MorrowindFixtures.TriShapeData(w, NifK8MorrowindFixtures.Positions, null, null,
            [NifK8MorrowindFixtures.Uv0], NifK8MorrowindFixtures.Triangle);
    }
}
