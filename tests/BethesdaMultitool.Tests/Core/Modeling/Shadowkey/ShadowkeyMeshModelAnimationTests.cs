using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The skin alternatives and the animation of the mesh document (cut-2 plan sections 3.4 and 3.5, decisions D4 and
///     D5; slices 5 and 6) on the golden animated record, against the Python oracle's digests of the same bytes, each
///     with its control; and both writers on a multi-skin animated record with a track on every skin node (cut-2 review
///     finding 1, option (c), Shared SA-K3).
/// </summary>
public class ShadowkeyMeshModelAnimationTests : IDisposable
{
    /// <summary>The oracle's targets digest: frame 1 of every owner with its x negated, as 6r51.app draws it (2026-10-27).</summary>
    private const string GoldenTargets = "798d89e6e3fc7717098b95607c61f1bfd7920933df0905cd2a7c82b276bef564";

    /// <summary>
    ///     The oracle's digests of the golden animated record's DISPLAYED skins (each stored texel block one word later,
    ///     as 6R51.APP's mesh drawer samples it; <c>golden.animated.digests.skins</c>).
    /// </summary>
    private const string GoldenSkin0Original = "4c1f92029a1a1c034b343b3a36e330f0bf6f5b5f8ecb9eb3d16c37596bc3d1d2";

    private const string GoldenSkin0Rgba = "b6e96ae255b1d6a0c7e34c9d06169be6471ee3bac103284b045858be81dd30f6";
    private const string GoldenSkin1Rgba = "5d143d812028ff7dcf96daf6531a0d8f40f068de5622147c5f42525f9a463c41";

    /// <summary>The pre-2026-10-12 stored-block digests of the same skins: the controls the displayed reading must miss.</summary>
    private const string StoredReadingSkin0Original = "3a62011382ad86dcb00597b7c9782c544a31e012df40fcff5f0be0ed791cf971";

    private const string StoredReadingSkin0Rgba = "5a4ca5826622c05dc168abaedcb98a15d05a79bb3331c05f781b7b2f6bb50c90";
    private const string StoredReadingSkin1Rgba = "09fa9502036d7ece2c86a1c63db412f72910a466238e3e7d668f579093b7c91c";

    /// <summary>
    ///     The oracle's clip digests (<c>shadowkey_cover.py selfcheck</c>, <c>golden.animated.digests.clips</c>): key i at
    ///     fl32(256 i) / fl32(S), S the speed 6r51.app starts the sequence at (2026-12-18).
    /// </summary>
    private const string Seq00Times = "6ddec184a5fd6ce77e92a0dc160efba82840a030a64c505fbcb4cc4cdaba8dd7";

    private const string Seq00Weights = "af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc";
    private const string Seq01Times = "0b8b3980427692191cac262159e52b6ae9733b8848719a5dc10d2c3d6c82b016";
    private const string Seq01Weights = "80b8fd6d60fa85fd14a38b5295cb92abd80dfec5ca406c9f969609a79d36809d";

    /// <summary>The pre-2026-12-18 digests (the rate read as frames per second): the controls the speed reading must miss.</summary>
    private const string RateAsFpsSeq00Times = "5a1dfa10657e0a21707cf91228b779a860426ba61f928eebffa3038bda0dbd68";

    private const string RateAsFpsSeq01Times = "b0e5290705ba071c3bab4c841b5c7bbf6b4ea26def76d7063d094d3cc7e6caa7";

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-cut2-shadowkey-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    private static ModelDocument Golden()
    {
        return ReadMesh(ShadowkeyTestBuilder.GoldenAnimated()).Document;
    }

    [Fact]
    public void Skins_AreOneExclusiveGroup_OfSceneRoots_WithSkinZeroOn()
    {
        var document = Golden();

        SceneValidation.ValidateStructure(document);
        Assert.Equal(2, document.Nodes.Count);
        Assert.Equal(new[] { 0, 1 }, Assert.Single(document.Scenes).RootNodeIndices);
        Assert.All(document.Nodes, static n => Assert.Empty(n.Children));
        Assert.Equal(("175_arrow.skin00", 0), (document.Nodes[0].Name, document.Nodes[0].MeshIndex!.Value));
        Assert.Equal(("175_arrow.skin01", 1), (document.Nodes[1].Name, document.Nodes[1].MeshIndex!.Value));
        Assert.Equal(new[] { "skin00", "skin01" }, document.LayerSets.Select(static l => l.Id));
        Assert.Equal(new[] { true, false }, document.LayerSets.Select(static l => l.DefaultOn));
        Assert.All(document.LayerSets, static l => Assert.Equal(ShadowkeyMeshModelLayers.ExclusiveGroup, l.ExclusiveGroup));
        Assert.Equal(new[] { 0 }, document.LayerSets[0].Members);
        Assert.Equal(new[] { 1 }, document.LayerSets[1].Members);
        Assert.Equal(0, document.Meshes[0].Primitives[0].MaterialIndex);
        Assert.Equal(1, document.Meshes[1].Primitives[0].MaterialIndex);
        var skin0Original = document.Images[0].Source!.Original!.Sha256;
        var skin0Rgba = Digest(StandardPng(document.Images[0]).Rgba());
        var skin1Rgba = Digest(StandardPng(document.Images[1]).Rgba());
        Assert.Equal(GoldenSkin0Original, skin0Original);
        Assert.Equal(GoldenSkin0Rgba, skin0Rgba);
        Assert.Equal(GoldenSkin1Rgba, skin1Rgba);
        Assert.NotEqual(StoredReadingSkin0Original, skin0Original);
        Assert.NotEqual(StoredReadingSkin0Rgba, skin0Rgba);
        Assert.NotEqual(StoredReadingSkin1Rgba, skin1Rgba);
        Assert.Contains(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.SkinSelection);
    }

    [Fact]
    public void TwoDefaultOnSkins_FailValidation_ThatIsTheControl()
    {
        var document = Golden();
        var broken = new ModelDocument(document.SourceFormat, document.Name, document.Scenes, document.Nodes,
            document.Meshes, document.Materials, document.Images, document.Samplers, document.Animations,
            units: document.Units, sourceBasis: document.SourceBasis,
            layerSets: document.LayerSets.Select(static l =>
                new SceneLayerSet(l.Id, l.Label, l.Members, true, l.SourceKind, l.ExclusiveGroup)));

        Assert.Throws<InvalidDataException>(() => SceneValidation.ValidateStructure(broken));
    }

    [Fact]
    public void FramesAfterTheFirst_AreAbsoluteTargets_SharedByTheSkins()
    {
        var document = Golden();
        var first = document.Meshes[0].Primitives[0];
        var second = document.Meshes[1].Primitives[0];

        var target = Assert.Single(first.MorphTargets);
        Assert.Equal("frame 001", target.Name);
        Assert.Empty(target.PositionDeltas);
        Assert.Same(target, Assert.Single(second.MorphTargets));
        Assert.Equal(GoldenTargets, Float32Digest(Targets(first)));
        // UV 4 belongs to vertex 0, so its target position is vertex 0's frame-1 position (3, -7, 11).
        // Frame 1 of vertex 0 is (0, 0, 0) + (3, -7, 11), shown with its x negated.
        Assert.Equal(new Vector3(-3, -7, 11), target.AbsolutePositions![4]);
        // Control: the relative form (frame 1 minus frame 0) is a different array.
        var relative = target.AbsolutePositions.Select((p, i) => p - first.Vertices[i].Position)
            .SelectMany(static p => new[] { p.X, p.Y, p.Z });
        Assert.NotEqual(GoldenTargets, Float32Digest(relative));
    }

    [Fact]
    public void EverySequence_IsAStepClip_WithADerivedFinalKey_AndTheOraclesDigests()
    {
        var document = Golden();

        Assert.Equal(new[] { "seq00", "seq01" }, document.Animations.Select(static a => a.Name));
        var seq00 = document.Animations[0];
        var seq01 = document.Animations[1];
        // One track per skin node per clip (review finding 1, option (c), Shared SA-K3): nodes 0 and 1 carry the same
        // key and weight arrays, so the alternative skin animates wherever it is drawn.
        Assert.All(document.Animations,
            static a => Assert.Equal(new[] { 0, 1 }, a.MorphTracks.Select(static t => t.NodeIndex)));
        Assert.All(document.Animations.SelectMany(static a => a.MorphTracks), static t =>
        {
            Assert.Equal(SceneInterpolation.Step, t.Interpolation);
            Assert.Equal(1, t.TargetCount);
        });
        Assert.All(document.Animations, static a =>
        {
            Assert.Equal(a.MorphTracks[0].Times, a.MorphTracks[1].Times);
            Assert.Equal(a.MorphTracks[0].Weights, a.MorphTracks[1].Weights);
        });
        Assert.Equal(Seq00Times, Float32Digest(seq00.MorphTracks[0].Times));
        Assert.Equal(Seq00Weights, Float32Digest(seq00.MorphTracks[0].Weights));
        Assert.Equal(Seq01Times, Float32Digest(seq01.MorphTracks[0].Times));
        Assert.Equal(Seq01Weights, Float32Digest(seq01.MorphTracks[0].Weights));
        Assert.NotEqual(RateAsFpsSeq00Times, Float32Digest(seq00.MorphTracks[0].Times));
        Assert.NotEqual(RateAsFpsSeq01Times, Float32Digest(seq01.MorphTracks[0].Times));
        // Control: the option-(a) layout drives node 0 alone.
        Assert.All(WithTracksOnTheDefaultSkinOnly(document).Animations,
            static a => Assert.Equal(new[] { 0 }, a.MorphTracks.Select(static t => t.NodeIndex)));
        // (1, 2, 3): rate 3 starts at speed 15 x trunc(3 x 25.6) = 1140 (0x474), so frame 1 at 0 s and, the derived
        // final key, at 256 / 1140 s; no authored duration.
        Assert.Equal(new[] { 0f, 256f / 1140f }, seq01.MorphTracks[0].Times);
        Assert.Equal(new[] { 1f, 1f }, seq01.MorphTracks[0].Weights);
        Assert.Null(seq01.DurationSeconds);
        // Control: without the derived key the clip would end at its first key, 0 s.
        Assert.NotEqual(0f, seq01.MorphTracks[0].Times[^1]);
        Assert.Equal(new[] { 0f, 0f }, seq00.MorphTracks[0].Weights);
    }

    [Fact]
    public void TheTiming_IsTheGamesSpeedOver256_ReverseEngineered_WithTheRawRate()
    {
        var clip = Golden().Animations[0];
        var slow = Golden().Animations[1];

        // Rate 10 starts at 0xF00 = 3,840 / 256 = 15 frames per second; rate 3 at 1,140 / 256 = 4.453125.
        Assert.Equal((double?)15, clip.Timing!.FramesPerSecond);
        Assert.Equal((double?)10, clip.Timing.RawRate);
        Assert.Equal((double?)4.453125, slow.Timing!.FramesPerSecond);
        Assert.Equal((double?)3, slow.Timing.RawRate);
        Assert.Equal(ShadowkeyMeshModelAnimation.RawRateUnit, clip.Timing.RawRateUnit);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, clip.Timing.Provenance);
        // Control: the old reading stated the rate itself.
        Assert.NotEqual(clip.Timing.RawRate, clip.Timing.FramesPerSecond);
        var extras = JsonNode.Parse(clip.ExtrasJson!)!;
        Assert.Equal((0, 1, 10),
            (extras["start"]!.GetValue<int>(), extras["end"]!.GetValue<int>(), extras["rate"]!.GetValue<int>()));
    }

    [Fact]
    public void ALongerSequence_KeysEveryFrameOneHot_AndHoldsTheLast()
    {
        var clip = ShadowkeyMeshModelAnimation.Create(0, new ShadowkeySequence(1, 4, 2), 5, [0]);

        var track = Assert.Single(clip.MorphTracks);
        Assert.Equal(4, track.TargetCount);
        // Rate 2 starts at speed 15 x trunc(2 x 25.6) = 15 x 51 = 765: key i at 256 i / 765 s.
        Assert.Equal(new[] { 0f, 256f / 765f, 512f / 765f, 768f / 765f }, track.Times);
        // Control: the rate read as frames per second keyed 0, 0.5, 1 and 1.5 s.
        Assert.NotEqual(new[] { 0f, 0.5f, 1f, 1.5f }, track.Times);
        Assert.Equal(new float[]
        {
            1, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            0, 0, 1, 0
        }, track.Weights);
        // Control: Linear would blend between the whole keyframes the file stores.
        Assert.NotEqual(SceneInterpolation.Linear, track.Interpolation);
    }

    /// <summary>
    ///     The speed 6r51.app starts a sequence at (0x100656FC..0x1006573C): every retail rate (1 to 29, the census of
    ///     2026-12-18), rate 10's own branch, the zero rate, a rate whose 16 bits wrap to zero and a rate read as a negative
    ///     word. The expected values are the disassembly's arithmetic worked by hand.
    /// </summary>
    [Theory]
    [InlineData(1, 375)]
    [InlineData(3, 1140)]
    [InlineData(4, 1530)]
    [InlineData(5, 1920)]
    [InlineData(6, 2295)]
    [InlineData(7, 2685)]
    [InlineData(10, 0xF00)]
    [InlineData(11, 4215)]
    [InlineData(14, 5370)]
    [InlineData(17, 6525)]
    [InlineData(29, 11130)]
    [InlineData(0, 0)]
    [InlineData(2560, 0)]
    [InlineData(0xFFFF, 65161)]
    public void TheSpeed_IsTheGamesSixteenBitStartSpeed(int rate, int expected)
    {
        Assert.Equal(expected, ShadowkeyMeshModelAnimation.Speed(rate));
    }

    [Fact]
    public void AOneFrameRecord_HasNoClip_AndTheHumanoidTableAndRateOneAreFlagged()
    {
        var still = ReadMesh(ShadowkeyTestBuilder.GoldenStatic()).Document;
        Assert.Empty(still.Animations);

        var positions = Enumerable.Range(0, 144).SelectMany(static f =>
            ShadowkeyTestBuilder.GoldenFrame0.Select(v => (short)(v + f))).ToArray();
        var humanoid = new ShadowkeyTestBuilder.Record
        {
            Frames = 144, Positions = positions, Uvs = ShadowkeyTestBuilder.GoldenUvs,
            Faces = ShadowkeyTestBuilder.GoldenFaces, Texels = ShadowkeyTestBuilder.GoldenSkin1,
            Sequences = [.. ShadowkeyMeshModelAnimation.HumanoidTable.Select(static s => ((int)s.Start, (int)s.EndExclusive, (int)s.Rate))]
        }.Build();
        var slow = new ShadowkeyTestBuilder.Record
        {
            Frames = 144, Positions = positions, Uvs = ShadowkeyTestBuilder.GoldenUvs,
            Faces = ShadowkeyTestBuilder.GoldenFaces, Texels = ShadowkeyTestBuilder.GoldenSkin1,
            Sequences = [(0, 100, 10), (100, 144, 1)]
        }.Build();

        var humanoidDocument = ReadMesh(humanoid).Document;
        var slowDocument = ReadMesh(slow).Document;

        Assert.Equal(11, humanoidDocument.Animations.Count);
        Assert.Contains(humanoidDocument.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.ActorAssembly);
        Assert.DoesNotContain(humanoidDocument.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.RateSuspect);
        Assert.Contains(slowDocument.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.RateSuspect);
        Assert.DoesNotContain(slowDocument.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.ActorAssembly);
        Assert.Contains(slowDocument.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.StepInterpolation);
    }

    /// <summary>
    ///     Hop B's shape on the golden multi-skin animated record with a track on every skin node (cut-2 review finding
    ///     1, option (c), Shared SA-K3). GLB: the Default selection converts, animates skin 0 and reports skin 1's track per
    ///     clip as Dropped <c>draw.exclusive-layer-morph-omitted</c> (in the plan, the write result and the GLB's own
    ///     carrier) with no <c>draw.morph-target-suppressed</c> row; All animates both skins and omits nothing; an
    ///     Explicit <c>skin01</c> animates skin 1 alone, omits skin 0's track and keeps every clip's output index.
    ///     Blender: both clips are carried natively and the package animates both skin nodes. Controls: the option-(a)
    ///     layout (<see cref="WithTracksOnTheDefaultSkinOnly" />) gives the GLB nothing to omit, holds skin 1 at frame 0
    ///     under an Explicit <c>skin01</c> selection (every clip fully omitted, <c>outputAnimation</c> null) and animates
    ///     skin 0 alone in Blender; and without an exclusive group the hidden skin's track is still unsupported.
    /// </summary>
    [Fact]
    public async Task AMultiSkinAnimatedRecord_AnimatesEverySkinNode_AndTheGlbReportsTheUnselectedTracks()
    {
        var document = Golden();
        Assert.All(document.Animations, static a => Assert.Equal(2, a.MorphTracks.Count));

        var (rows, written, refusal) = await WriteGlbAsync(document, _directory, "default");
        Assert.Null(refusal);
        Assert.Equal(ModelItemOutcome.Converted, written!.Outcome);
        AssertExclusiveMorphOmissions(document, rows, 1);
        AssertExclusiveMorphOmissions(document, written.Fidelity.Rows, 1);
        var graph = AssertGlbMorphPlayback(document, Path.Combine(_directory, "default.glb"), 0);
        Assert.Null(graph.LogicalNodes[1].Mesh);
        var carried = graph.Extras!["multitoolFidelity"]!["rows"]!.AsArray()
            .Where(static row => row!["reasonCode"]!.GetValue<string>() == "draw.exclusive-layer-morph-omitted").ToList();
        Assert.Equal(document.Animations.Count, carried.Count);
        Assert.All(carried, static row => Assert.Equal("Dropped", row!["outcome"]!.GetValue<string>()));

        var (allRows, allWritten, allRefusal) = await WriteGlbAsync(document, _directory, "all",
            new ModelLayerSelection(ModelLayerSelectionMode.All));
        Assert.Null(allRefusal);
        Assert.Equal(ModelItemOutcome.Converted, allWritten!.Outcome);
        AssertExclusiveMorphOmissions(document, allRows);
        AssertGlbMorphPlayback(document, Path.Combine(_directory, "all.glb"), 0, 1);

        var (explicitRows, explicitWritten, explicitRefusal) = await WriteGlbAsync(document, _directory, "explicit",
            new ModelLayerSelection(ModelLayerSelectionMode.Explicit, ["skin01"]));
        Assert.Null(explicitRefusal);
        Assert.Equal(ModelItemOutcome.Converted, explicitWritten!.Outcome);
        AssertExclusiveMorphOmissions(document, explicitRows, 0);
        var explicitGraph = AssertGlbMorphPlayback(document, Path.Combine(_directory, "explicit.glb"), 1);
        Assert.Null(explicitGraph.LogicalNodes[0].Mesh);
        Assert.NotNull(explicitGraph.LogicalNodes[1].Mesh);
        var metadata = explicitGraph.Extras!["multitoolAnimationMetadata"]!["clips"]!.AsArray();
        Assert.Equal(document.Animations.Count, metadata.Count);
        for (var index = 0; index < document.Animations.Count; index++)
        {
            Assert.Equal(index, metadata[index]!["sourceAnimation"]!.GetValue<int>());
            Assert.Equal(index, metadata[index]!["outputAnimation"]!.GetValue<int>());
            Assert.Equal(document.Animations[index].Name, metadata[index]!["name"]!.GetValue<string>());
        }

        var clips = BlenderRows(document)
            .Where(static r => r.Target.Kind == SceneElementKind.Animation && r.FeatureId == "clip").ToList();
        Assert.Equal(2, clips.Count);
        Assert.All(clips, static r => Assert.Equal(ModelFidelityOutcome.Converted, r.Outcome));
        Assert.All(clips, static r => Assert.Equal("animation-native-curves", r.ReasonCode));
        var channels = await PackageMorphChannelsAsync(document, _directory, "package");
        Assert.Equal(2, channels.Count);
        Assert.All(channels, static nodes => Assert.Equal(new[] { 0, 1 }, nodes));

        // Control 1: option (a), the track on skin 0 alone. The GLB has nothing to omit, an Explicit skin01 selection
        // leaves every clip fully omitted (skin 1 holds frame 0), and Blender animates node 0 alone.
        var defaultOnly = WithTracksOnTheDefaultSkinOnly(document);
        Assert.All(defaultOnly.Animations, static a => Assert.Equal(0, Assert.Single(a.MorphTracks).NodeIndex));
        var (onlyRows, onlyWritten, onlyRefusal) = await WriteGlbAsync(defaultOnly, _directory, "default-skin-only");
        Assert.Null(onlyRefusal);
        Assert.Equal(ModelItemOutcome.Converted, onlyWritten!.Outcome);
        Assert.DoesNotContain(onlyRows, static r => r.ReasonCode == "draw.exclusive-layer-morph-omitted");
        AssertGlbMorphPlayback(defaultOnly, Path.Combine(_directory, "default-skin-only.glb"), 0);
        var (onlyExplicitRows, onlyExplicitWritten, onlyExplicitRefusal) = await WriteGlbAsync(defaultOnly, _directory,
            "default-skin-only-explicit", new ModelLayerSelection(ModelLayerSelectionMode.Explicit, ["skin01"]));
        Assert.Null(onlyExplicitRefusal);
        Assert.Equal(ModelItemOutcome.Converted, onlyExplicitWritten!.Outcome);
        AssertExclusiveMorphOmissions(defaultOnly, onlyExplicitRows, 0);
        var onlyExplicitGraph = AssertGlbMorphPlayback(defaultOnly,
            Path.Combine(_directory, "default-skin-only-explicit.glb"), 1);
        Assert.Empty(onlyExplicitGraph.LogicalAnimations);
        var onlyMetadata = onlyExplicitGraph.Extras!["multitoolAnimationMetadata"]!["clips"]!.AsArray();
        Assert.Equal(defaultOnly.Animations.Count, onlyMetadata.Count);
        Assert.All(onlyMetadata, static clip => Assert.Null(clip!["outputAnimation"]));
        var onlyChannels = await PackageMorphChannelsAsync(defaultOnly, _directory, "package-default-skin-only");
        Assert.Equal(2, onlyChannels.Count);
        Assert.All(onlyChannels, static nodes => Assert.Equal(new[] { 0 }, nodes));

        // Control 2: without an exclusive group, dropping the hidden skin's track is still unsupported.
        var nonexclusive = new ModelDocument(document.SourceFormat, document.Name, document.Scenes, document.Nodes,
            document.Meshes, document.Materials, document.Images, document.Samplers, document.Animations,
            units: document.Units, sourceBasis: document.SourceBasis, layerSets: document.LayerSets.Select(layer =>
                new SceneLayerSet(layer.Id, layer.Label, layer.Members, layer.DefaultOn, layer.SourceKind)));
        var (rejectedRows, rejectedWritten, rejectedRefusal) = await WriteGlbAsync(nonexclusive, _directory, "nonexclusive");
        Assert.Null(rejectedWritten);
        Assert.NotNull(rejectedRefusal);
        Assert.Contains(rejectedRows, static row => row.ReasonCode == "draw.morph-target-suppressed");
    }
}
