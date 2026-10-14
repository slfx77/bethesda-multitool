using System.Globalization;
using System.Numerics;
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
///     five covers have K1 skeletons and the sixth uses the independently refreshed K3 Baliwog skeleton.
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

    /// <summary>All six KF covers bind to the exact pinned skeleton, including the independently measured Baliwog.</summary>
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
        Assert.Equal(ModelProbeKind.Supported, NifModelTestSupport.Probe(skeleton).Kind);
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
        var skeletonExpected = skeletonFile.Key.StartsWith("20.0.0.5/", StringComparison.Ordinal)
            ? Cut2NifK3MigrationExpectations.Require(skeletonFile)
            : Cut2NifK2Expectations.Require(skeletonFile);
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(result.Document, skeletonExpected));
        AssertSkeletonControls(result.Document, skeletonExpected);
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

    /// <summary>Same-count mutations reject a wrong rest frame, name, child order or root selection.</summary>
    private static void AssertSkeletonControls(ModelDocument document, JsonObject expected)
    {
        static ModelDocument Changed(IReadOnlyList<SceneNode> nodes, IEnumerable<SceneDefinition> scenes)
        {
            return new ModelDocument("nif", "skeleton oracle control", scenes, nodes, []);
        }

        var nodes = document.Nodes.ToArray();
        var first = nodes[0];
        nodes[0] = new SceneNode(first.Name + "#", first.LocalTransform, first.Children);
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, document.Scenes), expected),
            static difference => difference.EndsWith(": name", StringComparison.Ordinal));

        var matrix = first.LocalTransform;
        matrix.M41 += 1f;
        nodes[0] = new SceneNode(first.Name, matrix, first.Children);
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, document.Scenes), expected),
            static difference => difference.Contains(": translation[", StringComparison.Ordinal));

        matrix = first.LocalTransform;
        matrix.M12 += 0.5f;
        nodes[0] = new SceneNode(first.Name, matrix, first.Children);
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, document.Scenes), expected),
            static difference => difference.Contains(": linear[", StringComparison.Ordinal));

        nodes[0] = first;
        Assert.True(nodes.Length > 1, "The wrong-root control requires another node.");
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, [new SceneDefinition("wrong root", [1])]),
                expected), static difference => difference.StartsWith("roots:", StringComparison.Ordinal));

        var branch = Array.FindIndex(nodes, static node => node.Children.Count >= 2);
        Assert.True(branch >= 0, "The child-order control requires two stored children.");
        var original = nodes[branch];
        var children = original.Children.ToArray();
        (children[0], children[1]) = (children[1], children[0]);
        nodes[branch] = new SceneNode(original.Name, original.LocalTransform, children);
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, document.Scenes), expected),
            static difference => difference.EndsWith(": children", StringComparison.Ordinal));

        nodes = document.Nodes.ToArray();
        var componentIndex = Array.FindIndex(nodes, static node => node.LocalTrs is { } value &&
            value.Scale.X != 0 && value.Scale.Y != 0);
        Assert.True(componentIndex >= 0, "The component controls require a nonzero source TRS node.");
        original = nodes[componentIndex];
        var components = original.LocalTrs!.Value;

        // Removing components preserves the exact rest matrix, but loses the base for component animation.
        nodes[componentIndex] = new SceneNode(original.Name, original.LocalTransform, original.Children);
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, document.Scenes), expected),
            static difference => difference.Contains(": TRS representation", StringComparison.Ordinal));

        // Two negative scale axes and a compensating half-turn keep the same rest matrix. A subsequent rotation
        // override exposes the different scale components, so matrix equality alone cannot qualify the skeleton.
        var wrongComponents = components with
        {
            Scale = new Vector3(-components.Scale.X, -components.Scale.Y, components.Scale.Z),
            Rotation = Quaternion.Concatenate(new Quaternion(0, 0, 1, 0), components.Rotation)
        };
        nodes[componentIndex] = new SceneNode(original.Name, wrongComponents, original.Children);
        var differences = Cut2NifK3SkeletonComparisons.Compare(Changed(nodes, document.Scenes), expected);
        Assert.DoesNotContain(differences, static difference => difference.Contains(": linear[", StringComparison.Ordinal));
        Assert.DoesNotContain(differences, static difference => difference.Contains(": translation[", StringComparison.Ordinal));
        Assert.Contains(differences, static difference => difference.Contains(": TRS scale[", StringComparison.Ordinal));
        var originalOverride = (components with { Rotation = Quaternion.Identity }).ToMatrix();
        var changedOverride = (wrongComponents with { Rotation = Quaternion.Identity }).ToMatrix();
        Assert.NotEqual(originalOverride.M11, changedOverride.M11);
    }

    /// <summary>
    ///     The 10.2.0.0 cover control (a .kf) remains outside admission although its types include newly admitted ones:
    ///     since cut-2 package K9 its key is a Gamebryo 10.x scene-graph key, and a .kf stream at that key is declined with
    ///     the K9 reason by the probe and the read.
    /// </summary>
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
        var probe = NifModelTestSupport.Probe(bytes);
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Equal(NifModelProbe.OblivionTenKfReason, probe.Reason);
        var refusal = Assert.Throws<NotSupportedException>(() =>
            NifModelTestSupport.ReadWith(bytes, null, path: file.DataRelativePath));
        Assert.Equal(NifModelProbe.OblivionTenKfReason, refusal.Message);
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
