using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Same-count, numeric, clock and refusal controls for the Wraith animation oracle.</summary>
internal static class Cut2NifK1WraithAnimationControls
{
    public static void AssertAll(ModelDocument document, JsonObject expected)
    {
        var clip = Assert.Single(document.Animations);
        Cut2NifK1LegacyMorphExpectations.AssertControls(clip, expected, Cut2NifK1WraithSource.Derive(expected).Placements);
        Reject(Change(clip, transforms: clip.TransformTracks.Skip(1)), expected, "transform membership");
        var tracks = clip.TransformTracks.ToArray();
        (tracks[1], tracks[4]) = (tracks[4], tracks[1]);
        Reject(Change(clip, transforms: tracks), expected, "target/component identity");
        tracks = clip.TransformTracks.ToArray();
        var first = tracks[0]; var values = first.StaticValue!.ToArray(); values[0] = float.BitIncrement(values[0]);
        tracks[0] = new SceneTransformTrack(first.NodeIndex, first.Property, [], [], first.Interpolation, first.Clock, first.State, values);
        Reject(Change(clip, transforms: tracks), expected, "pose/state bits");
        tracks = clip.TransformTracks.ToArray();
        var undriven = Array.FindIndex(tracks, static t => t.State == SceneAnimationChannelState.NotDriven);
        Assert.True(undriven >= 0); var absent = tracks[undriven];
        tracks[undriven] = new SceneTransformTrack(absent.NodeIndex, absent.Property, [], [], clock: absent.Clock,
            state: SceneAnimationChannelState.Constant, staticValue: [1f, 1f, 1f]);
        Reject(Change(clip, transforms: tracks), expected, "pose/state bits");
        tracks = clip.TransformTracks.ToArray(); var clock = first.Clock!;
        tracks[0] = new SceneTransformTrack(first.NodeIndex, first.Property, [], [], first.Interpolation,
            new SceneAnimationClock(clock.Frequency, 1, clock.StartSeconds, clock.StopSeconds, clock.Cycle), first.State, first.StaticValue);
        Reject(Change(clip, transforms: tracks), expected, "clock bits");
        Reject(Change(clip, properties: clip.PropertyTracks.Skip(1)), expected, "visibility membership");
        var properties = clip.PropertyTracks.ToArray();
        (properties[0], properties[1]) = (properties[1], properties[0]);
        Reject(Change(clip, properties: properties), expected, "source target identity");
        properties = clip.PropertyTracks.ToArray(); var property = properties[0]; var curve = property.Curve;
        values = curve.Values.ToArray(); values[0] = values[0] == 0 ? 1 : 0;
        properties[0] = Property(property, new SceneCurve(1, curve.Times, values, SceneInterpolation.Step, staticValue: curve.StaticValue));
        Reject(Change(clip, properties: properties), expected, "exact source keys/time");
        properties = clip.PropertyTracks.ToArray();
        Assert.True(curve.Times[0] < 0);
        properties[0] = Property(property, new SceneCurve(1, curve.Times.Select(t => t - curve.Times[0]), curve.Values,
            SceneInterpolation.Step, staticValue: curve.StaticValue));
        Reject(Change(clip, properties: properties), expected, "exact source keys/time");
        properties = clip.PropertyTracks.ToArray();
        properties[0] = Property(property, new SceneCurve(1, curve.Times, curve.Values, SceneInterpolation.Linear, staticValue: curve.StaticValue));
        Reject(Change(clip, properties: properties), expected, "interpolation/fallback");
        properties = clip.PropertyTracks.ToArray(); clock = property.Clock!;
        properties[0] = new ScenePropertyTrack(property.Target, curve,
            new SceneAnimationClock(clock.Frequency, clock.PhaseSeconds, 0, clock.StopSeconds, clock.Cycle));
        Reject(Change(clip, properties: properties), expected, "source signed clock");
        Reject(Change(clip, extras: "{}"), expected, "provenance membership");
        var extras = JsonNode.Parse(clip.ExtrasJson!)!;
        extras["bmt.nif.animation.clip"]!["propertyTracks"]![0]!["controller"] = 63;
        Reject(Change(clip, extras: extras.ToJsonString()), expected, "source provenance identity");
        var invented = new SceneMorphTargetTrack(Cut2NifK1WraithSource.Derive(expected).MeshNode, 0,
            new SceneCurve(1, [], [], state: SceneAnimationChannelState.Constant, staticValue: [0f]));
        Reject(Change(clip, morphs: [invented]), expected, "morph membership/representation");
    }

    private static ScenePropertyTrack Property(ScenePropertyTrack source, SceneCurve curve) =>
        new(source.Target, curve, source.Clock, source.SourcePolicy);
    private static SceneAnimation Change(SceneAnimation source, IEnumerable<SceneTransformTrack>? transforms = null,
        IEnumerable<ScenePropertyTrack>? properties = null, string? extras = null, IEnumerable<SceneMorphTargetTrack>? morphs = null) =>
        new(source.Name, source.MorphTracks, extras ?? source.ExtrasJson, transforms ?? source.TransformTracks,
            source.MatrixTracks, source.DurationSeconds, source.TransformBases, source.Clock, source.Timing, source.Events,
            source.SourcePolicy, source.EulerRotationTracks, properties ?? source.PropertyTracks, morphs ?? source.MorphTargetTracks);
    private static void Reject(SceneAnimation changed, JsonObject expected, string category) =>
        Assert.Contains(Cut2NifK1WraithAnimation.Compare([changed], expected),
            difference => difference.Contains(category, StringComparison.Ordinal));
}
