using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifK1WilloSource;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Independent keyed transforms, XYZ axes, constants and signed visibility curves; legacy morph weights follow the independently retained source closure.</summary>
internal static class Cut2NifK1WilloAnimation
{
    public static List<string> Compare(IReadOnlyList<SceneAnimation> clips, JsonObject expectation)
    {
        var source = Derive(expectation); var problems = new List<string>();
        if (clips.Count != 1) { problems.Add("clip membership"); return problems; }
        var clip = clips[0];
        if (clip.Name != "(controllers)" || clip.Clock is not null || clip.SourcePolicy is not null || clip.DurationSeconds is not null ||
            clip.Events.Count != 0 || clip.MatrixTracks.Count != 0 || clip.TransformBases.Count != 0 ||
            clip.Timing is not { FramesPerSecond: null, RawRate: null, RawRateUnit: null, Provenance: SceneValueProvenance.Authored })
            problems.Add("source clip declarations");
        problems.AddRange(Cut2NifK1LegacyMorphExpectations.Compare(clip, Cut2NifK1LegacyMorphExpectations.Derive(expectation, source.Placements)));
        var facts = source.Fields.ToDictionary(static p => int.Parse(p.Key, CultureInfo.InvariantCulture), static p => p.Value!["fields"]!.AsObject());
        var payloads = facts.Where(static p => p.Value["payload"] is not null).ToDictionary(static p => p.Key, static p => p.Value["payload"]!.AsObject());
        var bindings = new List<(int Controller, SceneTransformProperty Property)>();
        foreach (var controller in source.Transforms)
            foreach (var property in new[] { SceneTransformProperty.Translation, SceneTransformProperty.Rotation, SceneTransformProperty.Scale })
                if (!EulerControllers.Contains(controller) || property != SceneTransformProperty.Rotation) bindings.Add((controller, property));
        if (clip.TransformTracks.Count != 23 || clip.EulerRotationTracks.Count != 4 || clip.PropertyTracks.Count != 5)
            problems.Add("source animation membership");
        for (var i = 0; i < Math.Min(bindings.Count, clip.TransformTracks.Count); i++)
        {
            var (controller, property) = bindings[i]; var header = facts[controller]; var interpolator = Int(header["interpolator"]);
            var expected = NifAnimationExpectations.TransformChannel(interpolator, property, facts, payloads,
                SceneGamebryoSquadPolicy.PcFloat32, NifAnimationDocumentOracleOptions.Faithful);
            var actual = clip.TransformTracks[i];
            if (actual.NodeIndex != source.Placements.IndexOf(Int(header["target"])) || actual.Property != property)
                problems.Add("transform target/component identity");
            Curve(problems, expected, actual.State, actual.Interpolation, actual.Times, actual.Values, actual.StaticValue);
            if (actual.Spline is not null || actual.TbcParameters is not null || actual.TbcEndpoints is not null ||
                actual.SourcePolicy is not null || actual.GamebryoSquadPolicy is not null || actual.GrannyCurve is not null)
                problems.Add("invented transform curve policy");
            if (!Clock(actual.Clock, header)) problems.Add("exact transform clock");
        }
        for (var euler = 0; euler < Math.Min(4, clip.EulerRotationTracks.Count); euler++)
        {
            var controller = EulerControllers[euler]; var header = facts[controller]; var interpolator = Int(header["interpolator"]);
            var eulerData = payloads[Int(facts[interpolator]["data"])];
            if (Int(eulerData["rotation"]!["storedNumRotationKeys"]) != 1 || Int(eulerData["rotation"]!["keyType"]) != 4 ||
                eulerData["xyzRotations"] is not JsonArray { Count: 3 } axes || axes.Any(axis =>
                    Int(axis!["keyType"]) != (controller == 137 ? 2 : 1) || axis["keys"] is not JsonArray { Count: 2 }))
                throw new InvalidDataException("Unqualified two-key XYZ source domain.");
            var actual = clip.EulerRotationTracks[euler];
            if (actual.NodeIndex != source.Placements.IndexOf(Int(header["target"])) || actual.Order != SceneEulerOrder.Xyz || actual.SourcePolicy is not null)
                problems.Add("Euler target/order/policy");
            var curves = new[] { actual.X, actual.Y, actual.Z };
            var expected = NifAnimationExpectations.EulerAxes(interpolator, facts, payloads, NifAnimationDocumentOracleOptions.Faithful);
            for (var axis = 0; axis < 3; axis++)
            { Curve(problems, expected[axis], curves[axis].State, curves[axis].Interpolation, curves[axis].Times, curves[axis].Values, curves[axis].StaticValue); ExtraCurve(curves[axis], problems); }
            if (!Clock(actual.Clock, header)) problems.Add("exact Euler clock");
        }
        for (var i = 0; i < Math.Min(5, clip.PropertyTracks.Count); i++)
        {
            var controller = source.Properties[i]; var header = facts[controller]; var interpolator = Int(header["interpolator"]);
            var pose = facts[interpolator]; var data = payloads[Int(pose["data"])]; var keys = data["keys"]!.AsArray();
            var actual = clip.PropertyTracks[i]; var curve = actual.Curve;
            var target = new ScenePropertyTarget(ScenePropertyKind.NodeVisibility, source.Placements.IndexOf(Int(header["target"])));
            if (actual.Target != target || actual.SourcePolicy is not null) problems.Add("property target identity");
            {
                if (keys.Any(static k => Int(k!["value"]) is not (0 or 1))) throw new InvalidDataException("Unqualified binary visibility domain.");
                var times = keys.Select(static k => U(k!["timeBits"])).ToArray();
                for (var key = 0; key < times.Length; key++)
                    if (!float.IsFinite(F(times[key])) || key > 0 && F(times[key]) <= F(times[key - 1]))
                        throw new InvalidDataException("Unqualified visibility time ordering.");
                if (curve.State != SceneAnimationChannelState.Keyed || curve.Interpolation != SceneInterpolation.Step ||
                    !Equal(curve.Times, times) || !Equal(curve.Values, keys.Select(static k => Int(k!["value"]) == 0 ? 0U : 0x3f800000U).ToArray()) ||
                    !Equal(curve.StaticValue, [Int(pose["value"]) == 0 ? 0U : 0x3f800000U])) problems.Add("source visibility values/time/fallback");
            }
            ExtraCurve(curve, problems); if (!Clock(actual.Clock, header)) problems.Add("exact property clock");
        }
        Provenance(clip, source, bindings, problems); return problems;
    }
    private static void Provenance(SceneAnimation clip, Source source, List<(int Controller, SceneTransformProperty Property)> bindings, List<string> problems)
    {
        var p = clip.ExtrasJson is null ? null : JsonNode.Parse(clip.ExtrasJson)?["bmt.nif.animation.clip"];
        if (p is null || Int(p["version"]) != 1 || Text(p["source"]) != "(controllers)" ||
            p["tracks"] is not JsonArray { Count: 23 } tracks || p["eulerTracks"] is not JsonArray { Count: 4 } eulers ||
            p["propertyTracks"] is not JsonArray { Count: 5 } properties || p["controllers"] is not JsonArray allControllers || allControllers.Count != 14 + 1 ||
            p["morphTracks"] is not JsonArray) { problems.Add("animation provenance membership"); return; }
        var controllers = allControllers.Where(static row => Text(row!["kind"]) != "morpher").ToArray();
        if (controllers.Length != 14) { problems.Add("source non-morph controller membership"); return; }
        for (var i = 0; i < bindings.Count; i++)
        {
            var (controller, property) = bindings[i]; var header = source.Fields[Key(controller)]!["fields"]!;
            if (!TrackIdentity(tracks[i]!, controller, property, header, source)) problems.Add("transform provenance identity");
        }
        for (var i = 0; i < eulers.Count; i++)
        {
            var block = EulerControllers[i]; var keyType = block == 137 ? 2 : 1;
            if (!TrackIdentity(eulers[i]!, block, SceneTransformProperty.Rotation, source.Fields[Key(block)]!["fields"]!, source) ||
                !eulers[i]!["axisKeyTypes"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { keyType, keyType, keyType }))
                problems.Add("Euler provenance identity");
        }
        for (var i = 0; i < properties.Count; i++)
        {
            var controller = source.Properties[i]; var header = source.Fields[Key(controller)]!["fields"]!; var row = properties[i]!;
            var target = Int(header["target"]);
            var index = source.Placements.IndexOf(target);
            if (Int(row["controller"]) != controller || Int(row["controllerBlock"]) != controller ||
                Int(row["interpolator"]) != Int(header["interpolator"]) || Int(row["index"]) != index || Int(row["layerIndex"]) != -1 ||
                Text(row["kind"]) != "NodeVisibility" || Int(row["keyType"]) != 5 ||
                (Int(row["node"]) != index || row["propertyBlock"] is not null))
                problems.Add("property provenance identity");
        }
        var expected = source.Transforms.Concat(source.Properties).Order().ToArray();
        for (var i = 0; i < controllers.Length; i++)
        {
            var controller = expected[i]; var header = source.Fields[Key(controller)]!["fields"]!; var row = controllers[i]!;
            if (Int(row["block"]) != controller || Text(row["kind"]) != (source.Transforms.Contains(controller) ? "transform" : "property") ||
                Int(row["interpolatorRef"]) != Int(header["interpolator"]) || Int(row["targetRef"]) != Int(header["target"]) ||
                Int(row["flags"]) != Int(header["flags"]) || U(row["frequencyBits"]) != U(header["frequencyBits"]) ||
                U(row["phaseBits"]) != U(header["phaseBits"]) || U(row["startTimeBits"]) != U(header["startTimeBits"]) ||
                U(row["stopTimeBits"]) != U(header["stopTimeBits"])) problems.Add("controller provenance values");
        }
    }
    private static bool TrackIdentity(JsonNode row, int controller, SceneTransformProperty property, JsonNode header, Source source) =>
        Int(row["controller"]) == controller && Int(row["interpolator"]) == Int(header["interpolator"]) &&
        Int(row["node"]) == source.Placements.IndexOf(Int(header["target"])) && Text(row["property"]) == property.ToString().ToLowerInvariant() &&
        row["squadPolicy"] is null && row["squadKeyType"] is null && row["squadPolicySource"] is null;
    private static void Curve(List<string> problems, NifAnimationExpectedCurve expected, SceneAnimationChannelState state,
        SceneInterpolation interpolation, IReadOnlyList<float> times, IReadOnlyList<float> values, IReadOnlyList<float>? staticValue)
    {
        if (expected.IsRefused || expected.Spline is not null || expected.TbcParameters is not null || expected.StartOutgoing is not null || expected.EndIncoming is not null)
            throw new InvalidDataException("Source curve outside qualified profile.");
        if (state != expected.State || interpolation != expected.Interpolation || !Equal(times, expected.Times) ||
            !Equal(values, expected.Values) || !Equal(staticValue, expected.StaticValue)) problems.Add("exact source curve state/interpolation/numeric words");
    }
    private static void ExtraCurve(SceneCurve curve, List<string> problems)
    { if (curve.ComponentCount != 1 || curve.Spline is not null || curve.TbcParameters is not null || curve.TbcEndpoints is not null) problems.Add("invented scalar curve domain"); }
    private static bool Clock(SceneAnimationClock? actual, JsonNode source) => actual is not null && actual.Cycle == (Int(source["flags"]) == 8 ? SceneAnimationCycle.Loop : SceneAnimationCycle.Clamp) &&
        BitConverter.SingleToUInt32Bits(actual.Frequency) == U(source["frequencyBits"]) && BitConverter.SingleToUInt32Bits(actual.PhaseSeconds) == U(source["phaseBits"]) &&
        BitConverter.SingleToUInt32Bits(actual.StartSeconds) == U(source["startTimeBits"]) && BitConverter.SingleToUInt32Bits(actual.StopSeconds) == U(source["stopTimeBits"]);
    private static float F(uint value) => BitConverter.UInt32BitsToSingle(value);
    private static bool Equal(IReadOnlyList<float>? actual, uint[]? expected) => expected is null ? actual is null : actual is not null && actual.Select(BitConverter.SingleToUInt32Bits).SequenceEqual(expected);
}
