using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B, cut-2 slice K1's purpose: a pinned Oblivion 20.0.0.4 <c>.kf</c> binds to its pinned 20.0.0.4 skeleton
///     (<see cref="Cut2NifK1CoverManifest" /> rows of role <c>kf</c>: creatures/deer/recoil.kf at user 11 over
///     creatures/deer/skeleton.nif, characters/_male/idleanims/onfire.kf at user 10 over characters/_male/skeleton.nif).
///     Read with the skeleton as the explicit skeleton, the document's nodes are the skeleton's in the probe's pre-order
///     (read for its nodes, <see cref="NifModelLegacySceneGraphReader" />), and the one clip is the probe's sequence: its
///     name, clock, weight, text keys as events, accumulation root bound to the skeleton node of that name, every
///     controlled block (target, controller type, interpolator, priority) as the probe resolves it through the string
///     palette, transform tracks on skeleton nodes only, and the skeleton provenance naming the pinned SHA-256 with every
///     distinct target matched and none unmatched.
/// </summary>
/// <remarks>
///     Controls, on every row: the same stream with a skeleton whose only node is 'Unrelated Root' keeps every track
///     native and is refused for want of an expressible clip; and with the 10.1.0.106 Oblivion first-person skeleton
///     (a manifest decline control, read as a scene graph since cut-2 package K9) with its BS version patched from 5 to
///     10, outside the ten Gamebryo 10.x keys, it is refused because that skeleton is not a scene graph the reader reads
///     (the <c>other version</c> category), which is how every 20.0.0.4 skeleton was refused before K1.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifK1KfBindingTests
{
    private const string SkeletonPrefix = "pinned/";
    private const string FirstPersonSkeleton = "meshes/characters/_1stperson/skeleton.nif";

    [Theory]
    [MemberData(nameof(Cut2NifK1CoverManifest.KfRows), MemberType = typeof(Cut2NifK1CoverManifest))]
    public void PinnedKf_BindsToItsPinned20004Skeleton(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK1CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut2NifK1Expectations.Require(file);
        Assert.Null(expectation["declined"]);
        var sequence = Assert.Single(expectation["sequences"]!.AsObject()).Value!.AsObject();
        var pin = Cut2NifK1CoverManifest.RequireSkeleton(file);
        var skeletonFile = Cut2NifK1CoverManifest.Require(pin.Sha256);
        Assert.Equal(pin.Entry, skeletonFile.Entry);
        var skeletonExpectation = Cut2NifK1Expectations.Require(skeletonFile);
        var bytes = Cut1aFixtureResolver.Require(file);
        var skeletonBytes = Cut1aFixtureResolver.Require(skeletonFile);
        var skeletonName = SkeletonPrefix + pin.Entry;
        var options = Options(skeletonName);

        var result = NifModelTestSupport.ReadWith(bytes, NifModelKfFixtures.OneFile(skeletonName, skeletonBytes),
            path: file.DataRelativePath, options: options);

        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        AssertSkeletonNodes(file, document, skeletonExpectation);
        var clip = Assert.Single(document.Animations);
        AssertClip(file, document, clip, sequence);
        AssertControlledBlocks(file, clip, sequence);
        AssertProvenance(file, document, sequence, pin);
        var coverage = result.Coverage;
        Assert.Equal(Int(expectation["header"]!["blockCount"]), coverage.TotalCount);
        Assert.Equal(0, coverage.DroppedCount);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("block:0").Kind);
        Assert.All(coverage.Classifications, c => Assert.True(
            c.Kind == ModelSourceCoverageKind.Typed || !string.IsNullOrWhiteSpace(c.Reason),
            $"{file}: {c.ElementIdentity} is {c.Kind} without a reason."));

        // Control 1: a skeleton with no target node keeps every track native and the stream yields no clip.
        var unrelated = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(unrelated, unrelated.AddString("Unrelated Root"), []);
        var noClip = Assert.Throws<NotSupportedException>(() => NifModelTestSupport.ReadWith(bytes,
            NifModelKfFixtures.OneFile(skeletonName, unrelated.Build()), path: file.DataRelativePath, options: options));
        Assert.StartsWith(NifModelAnimationStreamReader.NoClipExpressibleReason, noClip.Message, StringComparison.Ordinal);

        // Control 2: the 10.1.0.106 first-person skeleton outside the ten 10.x keys (its BS version, after the version,
        // user version and Num Blocks, patched to 10) is not a scene graph the reader reads.
        var firstPerson = Assert.Single(Cut2NifK1CoverManifest.Files,
            static f => f.IsDeclinedControl && f.Entry == FirstPersonSkeleton);
        var firstPersonBytes = (byte[])Cut1aFixtureResolver.Require(firstPerson).Clone();
        var bsVersion = Array.IndexOf(firstPersonBytes, (byte)0x0A) + 1 + 12;
        Assert.Equal(5u, BitConverter.ToUInt32(firstPersonBytes, bsVersion));
        BitConverter.TryWriteBytes(firstPersonBytes.AsSpan(bsVersion, 4), 10u);
        var refusal = Assert.Throws<NotSupportedException>(() => NifModelTestSupport.ReadWith(bytes,
            NifModelKfFixtures.OneFile(skeletonName, firstPersonBytes), path: file.DataRelativePath, options: options));
        Assert.Contains("is not a scene graph the reader reads: other version", refusal.Message, StringComparison.Ordinal);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{file}: '{clip.Name}' bound to {pin.Entry} ({document.Nodes.Count} nodes, " +
            $"{clip.TransformTracks.Count} transform tracks)."));
    }

    /// <summary>The document's nodes are the skeleton's, by name, in the pre-order of the probe's skeleton graph.</summary>
    private static void AssertSkeletonNodes(Cut1aCoverFile file, ModelDocument document, JsonObject skeletonExpectation)
    {
        var problems = new List<string>();
        var placed = Cut2NifK1Comparisons.ExpectedPlacements(skeletonExpectation, problems);
        Assert.True(problems.Count == 0, $"{file}: the probe's skeleton graph: {string.Join("; ", problems)}");
        var graph = skeletonExpectation["nodeGraph"]!.AsObject();
        var expected = placed.Select(block => Text(graph[block.ToString(CultureInfo.InvariantCulture)]!["name"]) ?? "")
            .ToList();
        Assert.Equal(expected, document.Nodes.Select(static node => node.Name));
    }

    /// <summary>
    ///     The clip is the probe's sequence: name, clock, cycle, text keys as events in order, weight, the accumulation
    ///     root bound to the first skeleton node of that name, and transform tracks only on nodes a controlled block names.
    /// </summary>
    private static void AssertClip(Cut1aCoverFile file, ModelDocument document, SceneAnimation clip, JsonObject sequence)
    {
        Assert.Equal(Text(sequence["name"]), clip.Name);
        var clock = Assert.IsType<SceneAnimationClock>(clip.Clock);
        Assert.Equal(Float(sequence["frequency"]), clock.Frequency);
        Assert.Equal(Float(sequence["startTime"]), clock.StartSeconds);
        Assert.Equal(Float(sequence["stopTime"]), clock.StopSeconds);
        Assert.Equal(Cycle(Text(sequence["cycleType"])), clock.Cycle);
        var keys = sequence["textKeys"]!.AsArray();
        Assert.Equal(keys.Count, clip.Events.Count);
        for (var i = 0; i < keys.Count; i++)
        {
            Assert.Equal(Text(keys[i]!["value"]), clip.Events[i].Text);
            Assert.Equal(Float(keys[i]!["time"]), clip.Events[i].TimeSeconds);
        }

        var policy = Assert.IsType<SceneAnimationSourcePolicy>(clip.SourcePolicy);
        Assert.Equal(Float(sequence["weight"]), policy.Weight);
        var accumulation = Text(sequence["accumRootName"]);
        Assert.NotNull(policy.AccumulationRoot);
        Assert.Equal(accumulation, policy.AccumulationRoot.SourceName);
        var accumulationNode = FirstNodeNamed(document, accumulation);
        Assert.True(accumulationNode is not null, $"{file}: the skeleton has no node '{accumulation}'.");
        Assert.Equal(accumulationNode, policy.AccumulationRoot.NodeIndex);

        Assert.NotEmpty(clip.TransformTracks);
        var targets = sequence["controlledBlocks"]!.AsArray().Select(static b => Text(b!["nodeName"]) ?? "")
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(clip.TransformTracks, track => Assert.Contains(document.Nodes[track.NodeIndex].Name, targets));
    }

    /// <summary>
    ///     Every controlled block of the clip's source record is the probe's, in stored order: the palette-resolved target
    ///     and controller type, the interpolator reference and the priority.
    /// </summary>
    private static void AssertControlledBlocks(Cut1aCoverFile file, SceneAnimation clip, JsonObject sequence)
    {
        var extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject()[NifModelAnimationExtras.Key]!.AsObject();
        var stored = extras["controlledBlocks"]!.AsArray();
        var probe = sequence["controlledBlocks"]!.AsArray();
        Assert.Equal(probe.Count, stored.Count);
        for (var i = 0; i < probe.Count; i++)
        {
            var expected = probe[i]!.AsObject();
            var actual = stored[i]!.AsObject();
            var where = string.Create(CultureInfo.InvariantCulture, $"{file}: controlled block {i}");
            Assert.True(Text(expected["nodeName"]) == Text(actual["nodeName"]),
                $"{where}: target '{Text(actual["nodeName"])}', the probe's '{Text(expected["nodeName"])}'.");
            Assert.True(Text(expected["controllerType"]) == Text(actual["controllerType"]),
                $"{where}: controller type '{Text(actual["controllerType"])}', " +
                $"the probe's '{Text(expected["controllerType"])}'.");
            Assert.True(Int(expected["interpolator"]) == Int(actual["interpolatorRef"]),
                $"{where}: interpolator {actual["interpolatorRef"]?.ToJsonString()}, " +
                $"the probe's {expected["interpolator"]?.ToJsonString()}.");
            Assert.True(expected["priority"]?.GetValue<int>() == actual["priority"]?.GetValue<int>(),
                $"{where}: priority {actual["priority"]?.ToJsonString()}, the probe's {expected["priority"]?.ToJsonString()}.");
        }
    }

    /// <summary>
    ///     The skeleton provenance names the pinned SHA-256 and matches every distinct target once, none unmatched.
    /// </summary>
    private static void AssertProvenance(Cut1aCoverFile file, ModelDocument document, JsonObject sequence,
        Cut2NifK1SkeletonPin pin)
    {
        var row = Assert.Single(NifModelTestSupport.Rows(document, NifModelSkeletonProvenance.Kind));
        var provenance = JsonNode.Parse(row.PayloadJson)!.AsObject();
        Assert.Equal(pin.Sha256, Text(provenance["sha256"]));
        var targets = sequence["controlledBlocks"]!.AsArray().Select(static b => Text(b!["nodeName"]) ?? "")
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var matched = provenance["matched"]!.AsArray().Select(static n => Text(n!["text"]) ?? "")
            .Order(StringComparer.Ordinal).ToList();
        Assert.True(targets.SequenceEqual(matched, StringComparer.Ordinal),
            $"{file}: matched [{string.Join(", ", matched)}]; the probe's targets are [{string.Join(", ", targets)}].");
        Assert.Empty(provenance["unmatched"]!.AsArray());
    }

    private static Dictionary<string, string> Options(string skeletonName)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.SkeletonOption] = skeletonName
        };
    }

    /// <summary>The document cycle of the probe's cycle name (nif.xml CycleType: LOOP 0, REVERSE 1, CLAMP 2).</summary>
    private static SceneAnimationCycle Cycle(string? name)
    {
        return name switch
        {
            "LOOP" => SceneAnimationCycle.Loop,
            "REVERSE" => SceneAnimationCycle.Reverse,
            "CLAMP" => SceneAnimationCycle.Clamp,
            _ => throw new InvalidDataException($"The probe's cycle type '{name}' is not LOOP, REVERSE or CLAMP.")
        };
    }

    /// <summary>The index of the first node with the given name, or null.</summary>
    private static int? FirstNodeNamed(ModelDocument document, string? name)
    {
        for (var i = 0; i < document.Nodes.Count; i++)
        {
            if (string.Equals(document.Nodes[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return null;
    }
}
