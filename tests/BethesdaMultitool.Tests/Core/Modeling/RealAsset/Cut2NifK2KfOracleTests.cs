using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     K2 retail field and binding acceptance. Decoding a KF's values is separate from admitting its pinned skeleton:
///     five covers have K1 skeletons and the sixth deliberately retains the unsupported 20.0.0.5 boundary until K3.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifK2KfOracleTests
{
    /// <summary>All six KF covers strictly tile and reproduce every independent animation field and payload.</summary>
    [Theory]
    [MemberData(nameof(Cut2NifK2CoverManifest.KfRows), MemberType = typeof(Cut2NifK2CoverManifest))]
    public void KfViews_MatchAllIndependentValuesAndBlockExtents(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK2CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expected = Cut2NifK2Expectations.Require(file);
        Assert.Null(expected["declined"]);
        var bytes = Cut1aFixtureResolver.Require(file);
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        Assert.Equal(new[] { 0 }, decoder.ValidateLayout().Roots.ToArray());
        for (var i = 0; i < decoder.BlockCount; i++)
        {
            Assert.True(decoder.Decode(i, NifDecodeMode.Strict).IsComplete, $"{file}: incomplete block {i}");
        }

        Assert.Empty(Cut2NifK2Comparisons.Compare(bytes, expected));

        // Same byte count and payload count: only the sequence field oracle rejects the wrong frequency bits.
        var changed = expected.DeepClone().AsObject();
        var sequence = changed["animation"]!.AsObject().First(static row =>
            row.Value!["type"]!.GetValue<string>() == "NiControllerSequence").Value!.AsObject();
        sequence["frequencyBits"] = sequence["frequencyBits"]!.GetValue<uint>() ^ 1u;
        Assert.Contains(Cut2NifK2Comparisons.Compare(bytes, changed),
            static difference => difference.Contains("frequencyBits", StringComparison.Ordinal));

        // Scalar pose changes preserve layout; they must not escape the slice-1 oracle's former exclusions.
        var scalar = expected["animation"]!.AsObject().FirstOrDefault(static row =>
            row.Value!["type"]!.GetValue<string>() == "NiFloatInterpolator");
        if (scalar.Value is not null)
        {
            changed = expected.DeepClone().AsObject();
            var scalarFields = changed["animation"]![scalar.Key]!.AsObject();
            scalarFields["valueBits"] = scalarFields["valueBits"]!.GetValue<uint>() ^ 1u;
            Assert.Contains(Cut2NifK2Comparisons.Compare(bytes, changed),
                static difference => difference.Contains("valueBits", StringComparison.Ordinal));
        }
    }

    /// <summary>Five KF covers bind to their exact skeleton; the sixth still refuses the 20.0.0.5 skeleton.</summary>
    [Theory]
    [MemberData(nameof(Cut2NifK2CoverManifest.KfRows), MemberType = typeof(Cut2NifK2CoverManifest))]
    public void KfRead_RespectsThePinnedSkeletonBoundary(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK2CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var pin = Cut2NifK2CoverManifest.RequireSkeleton(file);
        var skeletonFile = Cut2NifK2CoverManifest.Require(pin.Sha256);
        var bytes = Cut1aFixtureResolver.Require(file);
        var skeleton = Cut1aFixtureResolver.Require(skeletonFile);
        var name = "pinned/" + pin.Entry;
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.SkeletonOption] = name
        };
        Assert.Equal(ModelProbeKind.Supported, NifModelTestSupport.Probe(bytes).Kind);
        var resolver = NifModelKfFixtures.OneFile(name, skeleton);
        if (skeletonFile.Key.StartsWith("20.0.0.5/", StringComparison.Ordinal))
        {
            var refusal = Assert.Throws<NotSupportedException>(() => NifModelTestSupport.ReadWith(bytes, resolver,
                path: file.DataRelativePath, options: options));
            Assert.Contains("is not a scene graph the reader reads: other version", refusal.Message,
                StringComparison.Ordinal);
            Assert.Equal(ModelProbeKind.Unsupported, NifModelTestSupport.Probe(skeleton).Kind);
        }
        else
        {
            var result = NifModelTestSupport.ReadWith(bytes, resolver, path: file.DataRelativePath, options: options);
            SceneValidation.ValidateStructure(result.Document);
            Assert.Equal(0, result.Coverage.DroppedCount);
            var expected = Cut2NifK2Expectations.Require(file);
            var animation = expected["animation"]!.AsObject();
            var sequence = Assert.Single(animation, static row =>
                row.Value!["type"]!.GetValue<string>() == "NiControllerSequence").Value!.AsObject();
            var clip = Assert.Single(result.Document.Animations);
            var textKeys = animation[sequence["textKeys"]!.GetValue<int>().ToString(CultureInfo.InvariantCulture)]!
                ["textKeys"]!.AsArray();
            AssertClip(clip, sequence, textKeys);
            AssertControlledBlocks(clip, sequence);
            Assert.NotEmpty(clip.TransformTracks);
            var skeletonExpected = Cut2NifK2Expectations.Require(skeletonFile);
            var differences = new List<string>();
            var order = Cut2NifK1Comparisons.ExpectedPlacements(skeletonExpected, differences);
            Assert.Empty(differences);
            var graph = skeletonExpected["nodeGraph"]!.AsObject();
            Assert.Equal(order.Select(block => graph[block.ToString(CultureInfo.InvariantCulture)]!["name"]!
                .GetValue<string>()), result.Document.Nodes.Select(static node => node.Name));
            var provenance = Assert.Single(NifModelTestSupport.Rows(result.Document, NifModelSkeletonProvenance.Kind));
            Assert.Equal(pin.Sha256, JsonNode.Parse(provenance.PayloadJson)!["sha256"]!.GetValue<string>());
            Assert.All(result.Coverage.Classifications, static row => Assert.True(
                row.Kind == ModelSourceCoverageKind.Typed || !string.IsNullOrWhiteSpace(row.Reason),
                $"{row.ElementIdentity}: native coverage needs a reason."));

            // A same-layout, unrelated skeleton cannot silently retain bindings against the wrong node names.
            var builder = new NifTestFileBuilder(false, 34);
            NifModelTestSupport.AddNode(builder, builder.AddString("Unrelated Root"), []);
            var refusal = Assert.Throws<NotSupportedException>(() => NifModelTestSupport.ReadWith(bytes,
                NifModelKfFixtures.OneFile(name, builder.Build()), path: file.DataRelativePath, options: options));
            Assert.StartsWith(NifModelAnimationStreamReader.NoClipExpressibleReason, refusal.Message,
                StringComparison.Ordinal);
        }
    }

    /// <summary>The 10.2.0.0 cover control remains outside admission although its types include newly admitted ones.</summary>
    [Theory]
    [MemberData(nameof(Cut2NifK2CoverManifest.DeclinedRows), MemberType = typeof(Cut2NifK2CoverManifest))]
    public void OtherKey_StillDeclines(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK2CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expected = Cut2NifK2Expectations.Require(file);
        Assert.NotNull(expected["declined"]);
        var bytes = Cut1aFixtureResolver.Require(file);
        Assert.Equal(ModelProbeKind.Unsupported, NifModelTestSupport.Probe(bytes).Kind);
        Assert.Throws<NotSupportedException>(() => NifModelTestSupport.ReadWith(bytes, null, path: file.DataRelativePath));
    }

    /// <summary>Clock, weight and event floats are compared by source bits, including signed zero.</summary>
    private static void AssertClip(SceneAnimation clip, JsonObject sequence, JsonArray events)
    {
        Assert.Equal(sequence["name"]!.GetValue<string>(), clip.Name);
        var clock = Assert.IsType<SceneAnimationClock>(clip.Clock);
        Assert.Equal(sequence["frequencyBits"]!.GetValue<uint>(), BitConverter.SingleToUInt32Bits(clock.Frequency));
        Assert.Equal(sequence["startTimeBits"]!.GetValue<uint>(), BitConverter.SingleToUInt32Bits(clock.StartSeconds));
        Assert.Equal(sequence["stopTimeBits"]!.GetValue<uint>(), BitConverter.SingleToUInt32Bits(clock.StopSeconds));
        var cycle = sequence["cycleType"]!.GetValue<string>() switch
        {
            "LOOP" => SceneAnimationCycle.Loop,
            "REVERSE" => SceneAnimationCycle.Reverse,
            "CLAMP" => SceneAnimationCycle.Clamp,
            _ => throw new InvalidDataException("Unknown source cycle.")
        };
        Assert.Equal(cycle, clock.Cycle);
        var policy = Assert.IsType<SceneAnimationSourcePolicy>(clip.SourcePolicy);
        var weight = Assert.IsType<float>(policy.Weight);
        Assert.Equal(sequence["weightBits"]!.GetValue<uint>(), BitConverter.SingleToUInt32Bits(weight));
        Assert.Equal(events.Count, clip.Events.Count);
        for (var i = 0; i < events.Count; i++)
        {
            Assert.Equal(events[i]!["value"]!.GetValue<string>(), clip.Events[i].Text);
            Assert.Equal(events[i]!["timeBits"]!.GetValue<uint>(), BitConverter.SingleToUInt32Bits(clip.Events[i].TimeSeconds));
        }
    }

    /// <summary>Preserves every palette-resolved target and controller binding, including unsupported source bindings.</summary>
    private static void AssertControlledBlocks(SceneAnimation clip, JsonObject sequence)
    {
        var actual = JsonNode.Parse(clip.ExtrasJson!)![NifModelAnimationExtras.Key]!["controlledBlocks"]!.AsArray();
        var expected = sequence["controlledBlocks"]!.AsArray();
        Assert.Equal(expected.Count, actual.Count);
        string[] names = ["nodeName", "propertyType", "controllerType", "controllerId", "interpolatorId", "priority"];
        for (var i = 0; i < expected.Count; i++)
        {
            foreach (var name in names)
            {
                Assert.Equal(expected[i]![name]?.ToJsonString(), actual[i]![name]?.ToJsonString());
            }

            Assert.Equal(expected[i]!["interpolator"]!.GetValue<int>(), actual[i]!["interpolatorRef"]!.GetValue<int>());
        }
    }
}
