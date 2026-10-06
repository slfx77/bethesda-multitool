using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Identity, key words, signed clocks, cycle and native-refusal controls.</summary>
internal static class Cut2NifK1WilloAnimationControls
{
    public static void AssertAll(ModelDocument document, JsonObject expected)
    {
        var clip = Assert.Single(document.Animations);
        Cut2NifK1LegacyMorphExpectations.AssertControls(clip, expected, Cut2NifK1WilloSource.Derive(expected).Placements);
        var tracks = clip.TransformTracks.ToArray(); var first = tracks[0];
        Reject(Change(clip, transforms: tracks.Skip(1)), expected);
        (tracks[0], tracks[3]) = (tracks[3], tracks[0]); Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray(); tracks[0] = Track(first, node: first.NodeIndex + 1);
        Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray();
        var constant = Array.FindIndex(tracks, static t => t.State == SceneAnimationChannelState.Constant);
        Assert.True(constant >= 0); var values = tracks[constant].StaticValue!.ToArray(); values[0] = float.BitIncrement(values[0]);
        tracks[constant] = Track(tracks[constant], staticValue: values); Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray(); var absent = Array.FindIndex(tracks, static t => t.State == SceneAnimationChannelState.NotDriven);
        Assert.True(absent >= 0);
        tracks[absent] = Track(tracks[absent], state: SceneAnimationChannelState.Constant,
            staticValue: tracks[absent].Property == SceneTransformProperty.Rotation ? [0f, 0f, 0f, 1f] : [1f, 1f, 1f]);
        Reject(Change(clip, transforms: tracks), expected);
        tracks = clip.TransformTracks.ToArray(); tracks[0] = Track(first, clock: Phase(first.Clock!));
        Reject(Change(clip, transforms: tracks), expected);
        Reject(Change(clip, extras: "{}"), expected);
        var keyed = 0;
        for (var index = 0; index < clip.TransformTracks.Count; index++)
        {
            var track = clip.TransformTracks[index]; if (track.State != SceneAnimationChannelState.Keyed) continue;
            keyed++; Assert.Equal(SceneInterpolation.Linear, track.Interpolation);
            tracks = clip.TransformTracks.ToArray(); values = track.Values.ToArray(); values[^1] = float.BitIncrement(values[^1]);
            tracks[index] = Track(track, values: values); Reject(Change(clip, transforms: tracks), expected);
            tracks = clip.TransformTracks.ToArray(); var times = track.Times.ToArray(); times[^1] = float.BitIncrement(times[^1]);
            tracks[index] = Track(track, times: times); Reject(Change(clip, transforms: tracks), expected);
            tracks = clip.TransformTracks.ToArray(); tracks[index] = Track(track, interpolation: SceneInterpolation.Step);
            Reject(Change(clip, transforms: tracks), expected);
        }
        Assert.Equal(5, keyed);
        EulerControls(clip, expected); PropertyControls(clip, expected);
        foreach (var field in new[] { "tracks", "eulerTracks", "propertyTracks", "controllers" })
        {
            var extras = JsonNode.Parse(clip.ExtrasJson!)!; var row = extras["bmt.nif.animation.clip"]![field]![0]!;
            if (field == "controllers") row["stopTimeBits"] = row["stopTimeBits"]!.GetValue<uint>() ^ 1U;
            else row["controller"] = 0;
            Reject(Change(clip, extras: extras.ToJsonString()), expected);
        }
        var invented = new SceneMorphTargetTrack(Cut2NifK1WilloSource.Derive(expected).Shapes[0].Node, 0,
            new SceneCurve(1, [], [], state: SceneAnimationChannelState.Constant, staticValue: [0f]));
        Reject(Change(clip, morphs: [invented]), expected);
    }
    private static void EulerControls(SceneAnimation clip, JsonObject expected)
    {
        Reject(Change(clip, eulers: clip.EulerRotationTracks.Skip(1)), expected);
        var changed = clip.EulerRotationTracks.ToArray(); (changed[0], changed[1]) = (changed[1], changed[0]);
        Reject(Change(clip, eulers: changed), expected);
        for (var index = 0; index < 4; index++)
        {
            var e = clip.EulerRotationTracks[index]; var axis = e.X;
            changed = clip.EulerRotationTracks.ToArray(); changed[index] = Euler(e, x: e.Y, y: e.X);
            Reject(Change(clip, eulers: changed), expected);
            changed = clip.EulerRotationTracks.ToArray(); var values = axis.Values.ToArray(); values[^1] = float.BitIncrement(values[^1]);
            changed[index] = Euler(e, x: Curve(axis, values: values)); Reject(Change(clip, eulers: changed), expected);
            changed = clip.EulerRotationTracks.ToArray(); var times = axis.Times.ToArray(); times[^1] = float.BitIncrement(times[^1]);
            changed[index] = Euler(e, x: Curve(axis, times: times)); Reject(Change(clip, eulers: changed), expected);
            changed = clip.EulerRotationTracks.ToArray(); var c = e.Clock!;
            changed[index] = Euler(e, clock: new SceneAnimationClock(c.Frequency, c.PhaseSeconds, c.StartSeconds, c.StopSeconds,
                c.Cycle == SceneAnimationCycle.Loop ? SceneAnimationCycle.Clamp : SceneAnimationCycle.Loop));
            Reject(Change(clip, eulers: changed), expected);
            changed = clip.EulerRotationTracks.ToArray(); changed[index] = Euler(e, order: (SceneEulerOrder)1);
            Reject(Change(clip, eulers: changed), expected);
        }
    }
    private static void PropertyControls(SceneAnimation clip, JsonObject expected)
    {
        Reject(Change(clip, properties: clip.PropertyTracks.Skip(1)), expected);
        var changed = clip.PropertyTracks.ToArray(); (changed[0], changed[1]) = (changed[1], changed[0]);
        Reject(Change(clip, properties: changed), expected);
        for (var index = 0; index < 5; index++)
        {
            var p = clip.PropertyTracks[index]; var curve = p.Curve;
            changed = clip.PropertyTracks.ToArray(); var values = curve.Values.ToArray(); values[^1] = values[^1] == 0 ? 1 : 0;
            changed[index] = Property(p, Curve(curve, values: values)); Reject(Change(clip, properties: changed), expected);
            changed = clip.PropertyTracks.ToArray(); var times = curve.Times.ToArray(); times[^1] = float.BitIncrement(times[^1]);
            changed[index] = Property(p, Curve(curve, times: times)); Reject(Change(clip, properties: changed), expected);
            changed = clip.PropertyTracks.ToArray(); changed[index] = Property(p, Curve(curve, staticValue: [0f]));
            Reject(Change(clip, properties: changed), expected);
            changed = clip.PropertyTracks.ToArray(); changed[index] = Property(p, Curve(curve, interpolation: SceneInterpolation.Linear));
            Reject(Change(clip, properties: changed), expected);
            changed = clip.PropertyTracks.ToArray(); changed[index] = new ScenePropertyTrack(p.Target, curve, Phase(p.Clock!));
            Reject(Change(clip, properties: changed), expected);
        }
    }
    private static SceneAnimationClock Phase(SceneAnimationClock c) => new(c.Frequency, c.PhaseSeconds + 1, c.StartSeconds, c.StopSeconds, c.Cycle);
    private static SceneTransformTrack Track(SceneTransformTrack t, int? node = null, IEnumerable<float>? values = null,
        IEnumerable<float>? times = null, IEnumerable<float>? staticValue = null, SceneAnimationClock? clock = null,
        SceneAnimationChannelState? state = null, SceneInterpolation? interpolation = null) =>
        new(node ?? t.NodeIndex, t.Property, times ?? t.Times, values ?? t.Values, interpolation ?? t.Interpolation,
            clock ?? t.Clock, state ?? t.State, staticValue ?? t.StaticValue);
    private static SceneCurve Curve(SceneCurve c, IEnumerable<float>? values = null, IEnumerable<float>? times = null,
        IEnumerable<float>? staticValue = null, SceneInterpolation? interpolation = null) =>
        new(1, times ?? c.Times, values ?? c.Values, interpolation ?? c.Interpolation, c.State, staticValue ?? c.StaticValue);
    private static SceneEulerRotationTrack Euler(SceneEulerRotationTrack e, SceneCurve? x = null, SceneCurve? y = null,
        SceneAnimationClock? clock = null, SceneEulerOrder? order = null) => new(e.NodeIndex, order ?? e.Order, x ?? e.X, y ?? e.Y, e.Z, clock ?? e.Clock);
    private static ScenePropertyTrack Property(ScenePropertyTrack p, SceneCurve curve) => new(p.Target, curve, p.Clock, p.SourcePolicy);
    private static SceneAnimation Change(SceneAnimation source, IEnumerable<SceneTransformTrack>? transforms = null,
        IEnumerable<ScenePropertyTrack>? properties = null, string? extras = null, IEnumerable<SceneMorphTargetTrack>? morphs = null,
        IEnumerable<SceneEulerRotationTrack>? eulers = null) =>
        new(source.Name, source.MorphTracks, extras ?? source.ExtrasJson, transforms ?? source.TransformTracks,
            source.MatrixTracks, source.DurationSeconds, source.TransformBases, source.Clock, source.Timing, source.Events,
            source.SourcePolicy, eulers ?? source.EulerRotationTracks, properties ?? source.PropertyTracks, morphs ?? source.MorphTargetTracks);
    private static void Reject(SceneAnimation changed, JsonObject expected) => Assert.NotEmpty(Cut2NifK1WilloAnimation.Compare([changed], expected));
}
