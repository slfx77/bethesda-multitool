using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using PlacedFixtures = BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The top level of an <c>rwID_RWS</c> payload as the game's RWS loader walks it (placed-objects verifier VERDICT.txt
///     claim 14 and section 5.1): chunks tiling the payload, the group markers 0x29 and 0x2A skipped, the PI dictionary 0x23
///     counted and never bound, and the model the FIRST 0x10 CLUMP.
/// </summary>
public sealed class OblivionPspRwsStreamTests
{
    private static readonly uint[] FxTypes = [0x29, 0x23, 0x10, 0x2A];

    private static readonly string[] FxGroup = ["FX_Test"];

    private static readonly string[] TwoGroups = ["first", "second"];

    /// <summary>The effect stream: four chunks in order, its group's name, one PI dictionary, the clump third.</summary>
    [Fact]
    public void FxStream_ReadsTheTopLevel()
    {
        var payload = OblivionPspPlacedObjectsTestData.FxRws();

        var stream = OblivionPspRwsStream.TryRead(payload, out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Equal(FxTypes, stream.Chunks.Select(static chunk => chunk.Type));
        Assert.Equal(payload.Length, stream.Chunks[^1].HeaderOffset + stream.Chunks[^1].Length);
        Assert.Equal(FxGroup, stream.Groups);
        Assert.Equal((1, 1), (stream.PiTextureDictionaries, stream.PiTextures));
        var clump = Assert.NotNull(stream.FirstClump);
        Assert.Equal(stream.Chunks[2], clump);
        var read = RwClumpReader.TryRead(OblivionPspRwsStream.Bytes(payload, clump), out var clumpError);
        Assert.Null(clumpError);
        Assert.NotNull(read);
        Assert.Equal(2, read.Atomics.Count);
    }

    /// <summary>The FIRST CLUMP is the model: a later one (the rival "last") is ignored.</summary>
    [Fact]
    public void TwoClumps_TheFirstIsTheModel()
    {
        var first = OblivionPspPlacedObjectsTestData.CrateClump();
        var payload = Concat(OblivionPspPlacedObjectsTestData.GroupStart("first"), first,
            OblivionPspPlacedObjectsTestData.GroupEnd(), OblivionPspPlacedObjectsTestData.GroupStart("second"),
            OblivionPspPlacedObjectsTestData.FxClump(), OblivionPspPlacedObjectsTestData.GroupEnd());

        var stream = OblivionPspRwsStream.TryRead(payload, out _);

        Assert.NotNull(stream);
        var clump = Assert.NotNull(stream.FirstClump);
        Assert.Equal(first.Length, clump.Length);
        Assert.Equal(first, OblivionPspRwsStream.Bytes(payload, clump).ToArray());
        Assert.Equal(TwoGroups, stream.Groups);
        Assert.Equal(0, stream.PiTextureDictionaries);
    }

    /// <summary>A stream without a CLUMP has no model; a group start whose name does not read keeps an empty name.</summary>
    [Fact]
    public void NoClump_HasNoModel()
    {
        var payload = Concat(Chunk(0x29, U32(1)), OblivionPspPlacedObjectsTestData.PiDictionary("glow"),
            OblivionPspPlacedObjectsTestData.GroupEnd());

        var stream = OblivionPspRwsStream.TryRead(payload, out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Null(stream.FirstClump);
        Assert.Equal(string.Empty, Assert.Single(stream.Groups));
    }

    /// <summary>A top level that does not tile the payload (a truncated last chunk) is refused, with the offset.</summary>
    [Fact]
    public void TruncatedPayload_IsRefused()
    {
        var payload = OblivionPspPlacedObjectsTestData.FxRws();

        var stream = OblivionPspRwsStream.TryRead(payload.AsSpan(0, payload.Length - 1), out var error);

        Assert.Null(stream);
        Assert.NotNull(error);
        Assert.Contains("does not fit", error, StringComparison.Ordinal);
    }

    /// <summary>An empty payload holds no chunk and no model.</summary>
    [Fact]
    public void EmptyPayload_HoldsNothing()
    {
        var stream = OblivionPspRwsStream.TryRead([], out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Empty(stream.Chunks);
        Assert.Null(stream.FirstClump);
    }

    [Fact]
    public void UvDictionaries_KeepSameNamedCurvesAndInterleavedTracksSeparate()
    {
        var first = UvDictionary(UvAnimation(
            UvKey(0, 3, 0, uint.MaxValue), UvKey(0, 0, 0, uint.MaxValue),
            UvKey(2, -3, 2, 0), UvKey(2, 0, 4, 1)));
        var second = UvDictionary(UvAnimation(UvKey(0, 0, 0, uint.MaxValue), UvKey(2, 0, 6, 0)));
        var stream = OblivionPspRwsStream.TryRead(Concat(first, second), out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Collection(stream.UvDictionaries,
            dictionary =>
            {
                Assert.Equal(0, dictionary.HeaderOffset);
                var animation = Assert.Single(dictionary.Animations);
                Assert.Equal("JDMaterialNode1", animation.Name);
                Assert.Equal(2, animation.Duration);
                Assert.Equal(2, animation.Tracks.Count);
                Assert.Equal(MathF.PI, animation.Sample(0, 1).Angle, 6);
                Assert.Equal(1, animation.Sample(0, 1).Offset.Y);
                Assert.Equal(2, animation.Sample(1, 1).Offset.Y);
                Assert.Equal(-3, animation.Sample(0, 2).Angle);
            },
            dictionary =>
            {
                Assert.Equal(first.Length, dictionary.HeaderOffset);
                var animation = Assert.Single(dictionary.Animations);
                Assert.Equal("JDMaterialNode1", animation.Name);
                Assert.Equal(3, animation.Sample(0, 1).Offset.Y);
            });
    }

    [Fact]
    public void UvDictionaries_BrokenKeyLinkDoesNotHideFollowingClumpOrValidSibling()
    {
        var invalid = UvAnimation(UvKey(0, 0, 0, uint.MaxValue), UvKey(2, 0, 2, 1));
        var valid = UvAnimation(UvKey(0, 0, 0, uint.MaxValue), UvKey(2, 0, 4, 0));
        var dictionary = UvDictionary(invalid, valid);
        var clump = OblivionPspPlacedObjectsTestData.CrateClump();

        var stream = OblivionPspRwsStream.TryRead(Concat(dictionary, clump), out var error);

        Assert.Null(error);
        Assert.NotNull(stream);
        Assert.Equal(dictionary.Length, Assert.NotNull(stream.FirstClump).HeaderOffset);
        Assert.Equal(2, Assert.Single(Assert.Single(stream.UvDictionaries).Animations).Sample(0, 1).Offset.Y);
    }

    [Fact]
    public async Task UvDictionaries_EmitOneInspectionRowPerResourceCurve()
    {
        var dictionary = UvDictionary(UvAnimation(UvKey(0, 0, 0, uint.MaxValue), UvKey(2, 0, 4, 0)));
        using var install = OblivionPspPlacedObjectsTestData.CreateInstall(
            Concat(dictionary, OblivionPspPlacedObjectsTestData.FxRws()));
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/props", token);

        Assert.NotNull(model);
        var state = Assert.Single(model.NativeStates, static state =>
            state.Kind == OblivionPspPlacedObjectNativeState.UvAnimationsKind);
        var row = Assert.Single(JsonNode.Parse(state.PayloadJson)!["rows"]!.AsArray());
        Assert.Equal("JDMaterialNode1", (string?)row![3]);
        Assert.Equal(2, (int)row[5]![0]!);
        Assert.Equal(2, (float)row[6]![0]![5]!);
    }

    [Fact]
    public void UvBindings_UseStoredChannelsAndKeepNeighboringResourceCurvesSeparate()
    {
        var dual = UvAnimationWithChannels(Concat(U32(1), U32(0), new byte[24]),
            UvKey(0, 0, 0, uint.MaxValue), UvKey(0, 0, 0, uint.MaxValue),
            UvKey(2, 0, 4, 0), UvKey(2, 0, 2, 1));
        var other = UvAnimation(UvKey(0, 0, 0, uint.MaxValue), UvKey(2, 0, 6, 0));
        var material = new OblivionPspMaterialPlugins(
            new OblivionPspMatFx(6, [5, 4], new OblivionPspMatFxDualPass(5, 2, "other")), null,
            ["JDMaterialNode1"]) { UvAnimationMask = 1 };
        var first = OblivionPspRwsStream.TryRead(UvDictionary(dual), out _);
        var second = OblivionPspRwsStream.TryRead(UvDictionary(other), out _);
        var conflict = OblivionPspRwsStream.TryRead(UvDictionary(dual, other), out _);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(conflict);

        var motion = OblivionPspMatFxMotion.Resolve(first, material);
        Assert.NotNull(motion);
        Assert.Equal(1, motion.PrimaryTrack);
        Assert.Equal(0, motion.SecondaryTrack);
        Assert.Equal(1, motion.Animation.Sample(motion.PrimaryTrack, 1).Offset.Y);
        Assert.Equal(2, motion.Animation.Sample(motion.SecondaryTrack!.Value, 1).Offset.Y);
        var secondMotion = OblivionPspMatFxMotion.Resolve(second, material);
        Assert.NotNull(secondMotion);
        Assert.Equal(3, secondMotion.Animation.Sample(secondMotion.PrimaryTrack, 1).Offset.Y);
        Assert.Null(secondMotion.SecondaryTrack);
        Assert.Null(OblivionPspMatFxMotion.Resolve(conflict, material));
        Assert.Null(OblivionPspMatFxMotion.Resolve(first, material with { UvAnimationMask = 2 }));
    }

    [Fact]
    public void UvTransform_RotatesTheAuthoredBasisAndOffsetAboutTheNativePivot()
    {
        var parameters = new OblivionPspUvParameters(MathF.PI / 2, new Vector2(2, 3), .25f, new Vector2(.75f, .25f));

        var transform = OblivionPspMatFxUvTransform.FromParameters(parameters);
        var point = transform.Apply(new Vector2(.25f, .125f));

        Assert.Equal(.3125f, point.X, 6);
        Assert.Equal(1.25f, point.Y, 6);
    }

    [Fact]
    public async Task UvPlayback_SamplesIndependentMatFxPassesInTheLoadedWorld()
    {
        var dual = UvAnimationWithChannels(Concat(U32(0), U32(1), new byte[24]),
            UvKey(0, 0, .25f, uint.MaxValue), UvKey(0, 0, 0, uint.MaxValue),
            UvKey(2, 0, 2.25f, 0), UvKey(2, 0, 4, 1));
        var name = new byte[32];
        Encoding.ASCII.GetBytes("JDMaterialNode1", name);
        var matFx = Chunk(0x120, Concat(U32(6), U32(5), U32(4), U32(5), U32(2), U32(1),
            PlacedFixtures.Texture("moss")));
        var uvAnimation = Chunk(0x135, Chunk(RwChunk.Struct, Concat(U32(1), name)));
        var geometry = PlacedFixtures.QuadGeometry(PlacedFixtures.ClumpMaterial(uint.MaxValue, "rock", matFx, uvAnimation));
        var clump = PlacedFixtures.Clump([new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)], [geometry],
            [new(1, 0, [PlacedFixtures.Plugin(0x120, 1), PlacedFixtures.Plugin(0xA06, 1, 2)])]);
        using var install = PlacedFixtures.CreateInstall(Concat(UvDictionary(dual), clump));
        await using var source = OblivionPspWorldDocumentSource.Open(install.Root, 0);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/props", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var document = scene.Document;
        var plan = WorldSceneCompositionPlan.Create(document, 0, WorldSceneCompositionPlan.DefaultMaximumPlacements, token);
        var parts = new List<ModelDocument>();
        var hiddenLayers = new HashSet<string>(OblivionPspWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal);
        foreach (var key in plan.ModelKeys)
        {
            var part = await document.Content!.LoadModelAsync(key, token);
            Assert.NotNull(part);
            var lowered = WorldSceneLayerLowering.Lower(part, key, hiddenLayers, token);
            parts.Add(WorldSceneSourceLowering.Lower(lowered.Document, key, token).Document);
        }

        var placements = plan.InstanceIndices.Select((index, ordinal) => new ModelScenePlacement(
            ordinal.ToString(CultureInfo.InvariantCulture), parts[plan.ModelIndices[ordinal]],
            document.Instances[index].Transform));
        var model = ModelSceneComposer.Compose(entry.Label, placements, document.Units, cancellationToken: token).Document;
        var timeline = OblivionPspUvPlayback.Timeline(model);
        Assert.NotNull(timeline);
        Assert.Equal(2, timeline.Clips.Select(clip => model.Animations[clip.ClipIndex].PropertyTracks[0].Target.Index)
            .Select(index => model.Materials[index].Name).Distinct().Count());
        var evaluator = new ScenePoseEvaluator(model, token);
        var pose = evaluator.CreateWorkspace(model.DefaultSceneIndex, token);
        var layers = new SceneAnimationLayer[timeline.Clips.Count];
        timeline.Sample(3, layers, token);
        evaluator.EvaluateLayers(pose, layers, 3, token);

        foreach (var clip in model.Animations)
        {
            var target = Assert.Single(clip.PropertyTracks).Target;
            var surface = model.Materials[target.Index];
            var secondary = surface.Name == "moss (MatFX second pass)";
            Assert.True(secondary || surface.Name == "rock");
            Assert.Equal(SceneAlphaMode.Additive, surface.AlphaMode);
            Assert.True(surface.DoubleSided);
            Assert.Equal(SceneCullMode.None, surface.RenderState?.Cull);
            Assert.NotNull(surface.Source);
            var summary = SceneMaterialSummary.Derive(surface.Name, surface.Source, surface.RenderState);
            Assert.Empty(summary.Issues);
            Assert.Equal(surface.Texture, summary.Material.Texture);
            Assert.Equal(secondary ? 2 : 1, pose.GetTextureLayerTransform(target.Index, target.LayerIndex).Offset.Y);
        }

        var export = await document.Content!.LoadModelAsync(entry.Id, token);
        Assert.NotNull(export);
        Assert.Empty(export.Animations);
        Assert.DoesNotContain(export.Materials, material => material.Name == "moss (MatFX second pass)");
        var exportedRocks = export.Meshes.SelectMany(mesh => mesh.Primitives)
            .Where(primitive => primitive.MaterialIndex is { } index && export.Materials[index].Name == "rock")
            .ToArray();
        var animatedRocks = model.Animations.SelectMany(clip => clip.PropertyTracks).Select(track => track.Target.Index)
            .Where(index => model.Materials[index].Name == "rock").ToHashSet();
        var liveRocks = model.Meshes.SelectMany(mesh => mesh.Primitives)
            .Where(primitive => primitive.MaterialIndex is { } index && animatedRocks.Contains(index)).ToArray();
        Assert.NotEmpty(liveRocks);
        foreach (var liveRock in liveRocks)
        {
            var firstFrame = liveRock.Vertices.Select(vertex => vertex.TexCoord);
            Assert.Contains(exportedRocks, primitive =>
                primitive.Vertices.Select(vertex => vertex.TexCoord).SequenceEqual(firstFrame));
        }
    }

    private static byte[] UvDictionary(params byte[][] clips) =>
        Chunk(0x2B, Concat(Chunk(RwChunk.Struct, U32((uint)clips.Length)), Concat(clips)));

    private static byte[] UvAnimation(params byte[][] keys) => UvAnimationWithChannels(new byte[32], keys);

    private static byte[] UvAnimationWithChannels(byte[] channels, params byte[][] keys)
    {
        var name = new byte[32];
        Encoding.ASCII.GetBytes("JDMaterialNode1", name);
        return Chunk(0x1B, Concat(U32(0x100), U32(0x1C1), U32((uint)keys.Length), U32(0), F32(2), U32(0),
            name, channels, Concat(keys)));
    }

    private static byte[] UvKey(float time, float angle, float translationV, uint previous) =>
        Concat(F32(time), F32(angle), F32(1), F32(1), F32(0), F32(0), F32(translationV), U32(previous));
}
