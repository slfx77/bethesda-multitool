using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Actual-output and source-boundary mutations for each of the particle-bearing constant-interpolator graph.</summary>
internal static class Cut2NifK1ParticleControls
{
    /// <summary>Twenty-eight animation/classification/helper controls plus inherited native-identity and TRS controls.</summary>
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var clip = Assert.Single(result.Document.Animations);
        var tracks = clip.TransformTracks.ToArray();
        var rotation = Array.FindIndex(tracks, static track => track.Property == SceneTransformProperty.Rotation);
        var translation = Array.FindIndex(tracks, static track => track.Property == SceneTransformProperty.Translation &&
            track.State == SceneAnimationChannelState.Constant);
        var notDriven = Array.FindIndex(tracks, static track => track.State == SceneAnimationChannelState.NotDriven);
        Assert.True(rotation >= 0 && translation >= 0 && notDriven >= 0);

        Reject(Changed(clip, tracks.Skip(1)), expected, "track membership");
        var swapped = tracks.ToArray();
        (swapped[rotation], swapped[rotation + 3]) = (swapped[rotation + 3], swapped[rotation]);
        Reject(Changed(clip, swapped), expected, "source target/component identity");
        var changed = tracks.ToArray();
        var original = tracks[rotation];
        changed[rotation] = Copy(original, node: (original.NodeIndex + 1) % result.Document.Nodes.Count);
        Reject(Changed(clip, changed), expected, "source target/component identity");
        changed = tracks.ToArray();
        var values = original.StaticValue!.ToArray();
        changed[rotation] = Copy(original, value: [values[3], values[0], values[1], values[2]]);
        Reject(Changed(clip, changed), expected, "source static bits");
        changed = tracks.ToArray();
        values = tracks[translation].StaticValue!.ToArray();
        values[0] = float.BitIncrement(values[0]);
        changed[translation] = Copy(tracks[translation], value: values);
        Reject(Changed(clip, changed), expected, "source static bits");
        changed = tracks.ToArray();
        changed[notDriven] = Copy(tracks[notDriven], state: SceneAnimationChannelState.Constant,
            value: tracks[notDriven].Property == SceneTransformProperty.Rotation ? [0f, 0f, 0f, 1f] : [1f, 1f, 1f]);
        Reject(Changed(clip, changed), expected, "constant/NotDriven");
        changed = tracks.ToArray();
        var clock = original.Clock!;
        changed[rotation] = Copy(original, clock: new SceneAnimationClock(clock.Frequency, 1, clock.StartSeconds,
            clock.StopSeconds, clock.Cycle));
        Reject(Changed(clip, changed), expected, "exact source clock");
        Reject(Changed(clip, tracks, clipClock: clock), expected, "clip source kind");
        Reject(Changed(clip, tracks, extras: "{}"), expected, "source provenance membership");
        var extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject();
        var map = extras["bmt.nif.animation.clip"]!["tracks"]!.AsArray();
        var firstIdentity = map[0]!["controller"]!.GetValue<int>();
        map[0]!["controller"] = map[3]!["controller"]!.GetValue<int>();
        map[3]!["controller"] = firstIdentity;
        Reject(Changed(clip, tracks, extras: extras.ToJsonString()), expected, "source provenance identity");

        CoverageControls(result.Coverage, expected);
        ParticleControls(result.Coverage, expected);
        SourceControls(expected);
        var nodes = result.Document.Nodes.ToArray();
        var helper = Array.FindIndex(nodes, static node => node.Role == SceneNodeRole.Helper);
        Assert.True(helper >= 0);
        var node = nodes[helper];
        nodes[helper] = new SceneNode(node.Name, node.LocalTrs!.Value, node.Children,
            node.MeshIndex, node.ExtrasJson, node.SkinIndex, node.Presentation, node.MorphWeights, node.CameraIndex)
        {
            Role = SceneNodeRole.Transform, Visible = node.Visible, WorldComposition = node.WorldComposition,
            RestPoseProvenance = node.RestPoseProvenance, RigidSkinBinding = node.RigidSkinBinding
        };
        Assert.Single(Cut2NifK1ParticleComparisons.Nodes(nodes, expected));
        Cut2NifK1RetainedControls.AssertNativeAndComponents(result.Document, expected);
    }

    private static void ParticleControls(ModelSourceCoverage coverage, JsonObject expected)
    {
        // Five exact source-reach controls: particle helper, particle controller data, independent modifier data,
        // unused material and unbound texture. These cannot be promoted or assigned a common "particles" blanket.
        foreach (var (identity, kind, reason) in new[]
                 {
                     ("block:436", ModelSourceCoverageKind.Typed, (string?)null),
                     ("block:442", ModelSourceCoverageKind.NativeOnly, "material/texture property track not reached by any clip"),
                     ("block:454", ModelSourceCoverageKind.NativeOnly, "particles"),
                     ("block:447", ModelSourceCoverageKind.Typed, (string?)null),
                     ("block:444", ModelSourceCoverageKind.NativeOnly, "particles")
                 })
        {
            var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
                coverage.Classifications.Select(row => row.ElementIdentity == identity
                    ? new ModelSourceClassification(identity, kind, reason) : row));
            Assert.Single(Cut2NifK1ParticleComparisons.Classifications(changed, expected));
        }
    }

    private static void CoverageControls(ModelSourceCoverage coverage, JsonObject expected)
    {
        var derived = Cut2NifK1ParticleComparisons.Derive(expected);
        var controller = "block:" + derived.Tracks[0].Controller.ToString(CultureInfo.InvariantCulture);
        var typed = coverage.Classifications.Single(row => row.ElementIdentity == controller);
        var native = coverage.Classifications.First(static row => row.Reason == "Havok (later-cut 2)");
        ModelSourceCoverage Change(IEnumerable<ModelSourceClassification> rows) =>
            new(coverage.Source, coverage.CensusEvidence, coverage.Elements, rows);
        var swapped = Change(coverage.Classifications.Select(row => row == typed
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, native.Reason)
            : row == native ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed) : row));
        Assert.Equal(coverage.TypedCount, swapped.TypedCount);
        Assert.Equal(2, Cut2NifK1ParticleComparisons.Classifications(swapped, expected).Count);
        var wrong = Change(coverage.Classifications.Select(row => row == native
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data") : row));
        Assert.Single(Cut2NifK1ParticleComparisons.Classifications(wrong, expected));
        var dropped = Change(coverage.Classifications.Select(row => row == typed
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Dropped, "control") : row));
        Assert.Single(Cut2NifK1ParticleComparisons.Classifications(dropped, expected));
    }

    private static void SourceControls(JsonObject expected)
    {
        var first = Cut2NifK1ParticleComparisons.Derive(expected).Tracks[0];
        var controller = first.Controller.ToString(CultureInfo.InvariantCulture);
        var interpolator = first.Interpolator.ToString(CultureInfo.InvariantCulture);
        // Every changed source is rejected before it can select a permissive classification or track fallback.
        foreach (var (field, value) in new[]
                 { ("flags", 4U), ("frequencyBits", 0x7FC00000U), ("startTimeBits", 0x7F7FFFFFU), ("stopTimeBits", 0xFF7FFFFFU) })
        {
            var altered = expected.DeepClone().AsObject();
            altered["sourceFields"]![controller]!["fields"]![field] = field == "flags"
                ? JsonValue.Create((int)value) : JsonValue.Create(value);
            Assert.Throws<InvalidDataException>(() => Cut2NifK1ParticleComparisons.Derive(altered));
        }

        var changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![controller]!["fields"]!["target"] = -1;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1ParticleComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![interpolator]!["fields"]!["data"] = 999999;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1ParticleComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![interpolator]!["fields"]!["transform"]!["rotationBits"]![0] = 0xFF7FFFFFU;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1ParticleComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![interpolator]!["fields"]!["transform"]!["rotationBits"] =
            new JsonArray(0U, 0U, 0U, 0U);
        Assert.Throws<InvalidDataException>(() => Cut2NifK1ParticleComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        Assert.NotEmpty(changed["sourceFields"]!["0"]!["fields"]!["extraData"]!.AsArray());
        changed["sourceFields"]!["0"]!["fields"]!["extraData"] = new JsonArray();
        Assert.Throws<InvalidDataException>(() => Cut2NifK1ParticleComparisons.Derive(changed));
    }

    private static void Reject(SceneAnimation altered, JsonObject expected, string category)
    {
        Assert.Contains(Cut2NifK1ParticleComparisons.Animation([altered], expected),
            difference => difference.Contains(category, StringComparison.Ordinal));
    }

    private static SceneAnimation Changed(SceneAnimation original, IEnumerable<SceneTransformTrack> tracks,
        string? extras = null, SceneAnimationClock? clipClock = null)
    {
        return new SceneAnimation(original.Name, [], extras ?? original.ExtrasJson, tracks, clock: clipClock,
            timing: original.Timing);
    }

    private static SceneTransformTrack Copy(SceneTransformTrack source, int? node = null, float[]? value = null,
        SceneAnimationChannelState? state = null, SceneAnimationClock? clock = null)
    {
        return new SceneTransformTrack(node ?? source.NodeIndex, source.Property, source.Times, source.Values,
            source.Interpolation, clock ?? source.Clock, state ?? source.State, value ?? source.StaticValue);
    }
}
