using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Same-count, numeric, clock and refusal controls for the Ghost animation oracle.</summary>
internal static class Cut2NifK1GhostAnimationControls
{
    public static void AssertAll(ModelDocument document, JsonObject expected)
    {
        var clip = Assert.Single(document.Animations);
        Cut2NifK1LegacyMorphExpectations.AssertControls(clip, expected, Cut2NifK1GhostSource.Derive(expected).Placements);
        Reject(Change(clip, transforms: clip.TransformTracks.Skip(1)), expected);
        var tracks = clip.TransformTracks.ToArray();
        (tracks[1], tracks[4]) = (tracks[4], tracks[1]);
        Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray();
        var first = tracks[0]; var values = first.StaticValue!.ToArray(); values[0] = float.BitIncrement(values[0]);
        tracks[0] = new SceneTransformTrack(first.NodeIndex, first.Property, [], [], first.Interpolation, first.Clock, first.State, values);
        Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray();
        var undriven = Array.FindIndex(tracks, static t => t.State == SceneAnimationChannelState.NotDriven);
        Assert.True(undriven >= 0); var absent = tracks[undriven];
        tracks[undriven] = new SceneTransformTrack(absent.NodeIndex, absent.Property, [], [], clock: absent.Clock,
            state: SceneAnimationChannelState.Constant, staticValue: [1f, 1f, 1f]);
        Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray(); var clock = first.Clock!;
        tracks[0] = new SceneTransformTrack(first.NodeIndex, first.Property, [], [], first.Interpolation,
            new SceneAnimationClock(clock.Frequency, 1, clock.StartSeconds, clock.StopSeconds, clock.Cycle), first.State, first.StaticValue);
        Reject(Change(clip, transforms: tracks), expected);
        Reject(Change(clip, properties: clip.PropertyTracks.Skip(1)), expected);
        var properties = clip.PropertyTracks.ToArray();
        (properties[0], properties[1]) = (properties[1], properties[0]);
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray(); var property = properties[0]; var curve = property.Curve;
        values = curve.Values.ToArray(); values[0] = values[0] == 0 ? 1 : 0;
        properties[0] = Property(property, new SceneCurve(1, curve.Times, values, SceneInterpolation.Step, staticValue: curve.StaticValue));
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray();
        Assert.True(curve.Times[0] < 0);
        properties[0] = Property(property, new SceneCurve(1, curve.Times.Select(t => t - curve.Times[0]), curve.Values,
            SceneInterpolation.Step, staticValue: curve.StaticValue));
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray();
        properties[0] = Property(property, new SceneCurve(1, curve.Times, curve.Values, SceneInterpolation.Linear, staticValue: curve.StaticValue));
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray(); clock = property.Clock!;
        properties[0] = new ScenePropertyTrack(property.Target, curve,
            new SceneAnimationClock(clock.Frequency, clock.PhaseSeconds + 1, clock.StartSeconds, clock.StopSeconds, clock.Cycle));
        Reject(Change(clip, properties: properties), expected);
        Reject(Change(clip, extras: "{}"), expected);
        var extras = JsonNode.Parse(clip.ExtrasJson!)!;
        extras["bmt.nif.animation.clip"]!["propertyTracks"]![0]!["controller"] = 63;
        Reject(Change(clip, extras: extras.ToJsonString()), expected);
        var euler = Assert.Single(clip.EulerRotationTracks);
        Reject(Change(clip, eulers: []), expected);
        Reject(Change(clip, eulers: [new SceneEulerRotationTrack(euler.NodeIndex + 1, euler.Order, euler.X, euler.Y, euler.Z, euler.Clock)]), expected);
        Reject(Change(clip, eulers: [new SceneEulerRotationTrack(euler.NodeIndex, euler.Order, euler.Y, euler.X, euler.Z, euler.Clock)]), expected);
        var axis = euler.X; values = axis.Values.ToArray(); values[1] = float.BitIncrement(values[1]);
        Reject(Change(clip, eulers: [new SceneEulerRotationTrack(euler.NodeIndex, euler.Order,
            new SceneCurve(1, axis.Times, values, axis.Interpolation, axis.State, axis.StaticValue), euler.Y, euler.Z, euler.Clock)]), expected);
        var alphaIndex = Array.FindIndex(clip.PropertyTracks.ToArray(), static p => p.Target.Kind == ScenePropertyKind.MaterialAlpha);
        Assert.True(alphaIndex >= 0); var alpha = clip.PropertyTracks[alphaIndex];
        properties = clip.PropertyTracks.ToArray(); values = alpha.Curve.Values.ToArray(); values[1] = float.BitIncrement(values[1]);
        properties[alphaIndex] = Property(alpha, new SceneCurve(1, alpha.Curve.Times, values, alpha.Curve.Interpolation,
            alpha.Curve.State, alpha.Curve.StaticValue));
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray();
        properties[alphaIndex] = new ScenePropertyTrack(new ScenePropertyTarget(ScenePropertyKind.MaterialAlpha, 2), alpha.Curve, alpha.Clock);
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray();
        properties[alphaIndex] = Property(alpha, new SceneCurve(1, alpha.Curve.Times, alpha.Curve.Values,
            alpha.Curve.Interpolation, alpha.Curve.State, [1f]));
        Reject(Change(clip, properties: properties), expected);
        properties = clip.PropertyTracks.ToArray();
        properties[alphaIndex] = Property(alpha, new SceneCurve(1, [], [], state: SceneAnimationChannelState.Constant,
            staticValue: alpha.Curve.StaticValue));
        Reject(Change(clip, properties: properties), expected);
        var invented = new SceneMorphTargetTrack(Cut2NifK1GhostSource.Derive(expected).Shapes[9].Node, 0,
            new SceneCurve(1, [], [], state: SceneAnimationChannelState.Constant, staticValue: [0f]));
        Reject(Change(clip, morphs: [invented]), expected);
    }

    private static ScenePropertyTrack Property(ScenePropertyTrack source, SceneCurve curve) =>
        new(source.Target, curve, source.Clock, source.SourcePolicy);
    private static SceneAnimation Change(SceneAnimation source, IEnumerable<SceneTransformTrack>? transforms = null,
        IEnumerable<ScenePropertyTrack>? properties = null, string? extras = null, IEnumerable<SceneMorphTargetTrack>? morphs = null, IEnumerable<SceneEulerRotationTrack>? eulers = null) =>
        new(source.Name, source.MorphTracks, extras ?? source.ExtrasJson, transforms ?? source.TransformTracks,
            source.MatrixTracks, source.DurationSeconds, source.TransformBases, source.Clock, source.Timing, source.Events,
            source.SourcePolicy, eulers ?? source.EulerRotationTracks, properties ?? source.PropertyTracks, morphs ?? source.MorphTargetTracks);
    private static void Reject(SceneAnimation changed, JsonObject expected) =>
        Assert.NotEmpty(Cut2NifK1GhostAnimation.Compare([changed], expected));
}
