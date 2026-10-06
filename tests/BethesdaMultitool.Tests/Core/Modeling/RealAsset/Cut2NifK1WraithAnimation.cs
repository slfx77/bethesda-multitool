using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifK1WraithSource;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Compares stored constants and binary visibility keys; no production curve/clock mapping is an oracle.</summary>
internal static class Cut2NifK1WraithAnimation
{
    public static List<string> Compare(IReadOnlyList<SceneAnimation> clips, JsonObject expectation)
    {
        var source = Derive(expectation);
        var problems = new List<string>();
        if (clips.Count != 1) { problems.Add("source controllers clip membership"); return problems; }
        var clip = clips[0];
        if (clip.Name != "(controllers)" || clip.Clock is not null || clip.SourcePolicy is not null || clip.DurationSeconds is not null ||
            clip.Events.Count != 0 || clip.EulerRotationTracks.Count != 0 || clip.MatrixTracks.Count != 0 || clip.TransformBases.Count != 0 ||
            clip.Timing is not { FramesPerSecond: null, RawRate: null, RawRateUnit: null, Provenance: SceneValueProvenance.Authored })
            problems.Add("source clip declarations");
        problems.AddRange(Cut2NifK1LegacyMorphExpectations.Compare(clip, Cut2NifK1LegacyMorphExpectations.Derive(expectation, source.Placements)));
        if (clip.TransformTracks.Count != 180) problems.Add("source transform membership");
        for (var index = 0; index < Math.Min(180, clip.TransformTracks.Count); index++)
        {
            var controller = source.TransformControllers[index / 3];
            var header = source.Fields[Key(controller)]!["fields"]!;
            var pose = source.Fields[Key(Int(header["interpolator"]))]!["fields"]!["transform"]!;
            var property = (index % 3) switch
            { 0 => SceneTransformProperty.Translation, 1 => SceneTransformProperty.Rotation, _ => SceneTransformProperty.Scale };
            uint[] bits;
            if (property == SceneTransformProperty.Translation) bits = Words(pose["translationBits"]);
            else if (property == SceneTransformProperty.Rotation)
            { var rotation = Words(pose["rotationBits"]); bits = [rotation[1], rotation[2], rotation[3], rotation[0]]; }
            else { var scale = U(pose["scaleBits"]); bits = [scale, scale, scale]; }
            var absent = bits.All(static b => b == 0xff7fffff);
            if (!absent && bits.Any(static b => b == 0xff7fffff || !float.IsFinite(BitConverter.UInt32BitsToSingle(b))))
                throw new InvalidDataException("Unqualified mixed-sentinel/nonfinite Wraith pose.");
            var actual = clip.TransformTracks[index];
            if (actual.NodeIndex != source.Placements.IndexOf(Int(header["target"])) || actual.Property != property)
                problems.Add($"transform {index}: source target/component identity");
            if (actual.State != (absent ? SceneAnimationChannelState.NotDriven : SceneAnimationChannelState.Constant) ||
                !Equal(actual.StaticValue, absent ? null : bits)) problems.Add($"transform {index}: source pose/state bits");
            if (actual.Times.Count != 0 || actual.Values.Count != 0 || actual.Interpolation != SceneInterpolation.Linear ||
                actual.Spline is not null || actual.TbcParameters is not null || actual.TbcEndpoints is not null ||
                actual.SourcePolicy is not null || actual.GamebryoSquadPolicy is not null || actual.GrannyCurve is not null)
                problems.Add($"transform {index}: invented keys or policy");
            if (!Clock(actual.Clock, header)) problems.Add($"transform {index}: source clock bits");
        }
        if (clip.PropertyTracks.Count != 4) problems.Add("source visibility membership; particle materials/flip remain native");
        for (var index = 0; index < Math.Min(4, clip.PropertyTracks.Count); index++)
        {
            var header = source.Fields[Key(source.VisibilityControllers[index])]!["fields"]!;
            var pose = source.Fields[Key(Int(header["interpolator"]))]!["fields"]!;
            var keys = source.Fields[Key(Int(pose["data"]))]!["fields"]!["payload"]!["keys"]!.AsArray();
            var actual = clip.PropertyTracks[index]; var curve = actual.Curve;
            if (actual.Target != new ScenePropertyTarget(ScenePropertyKind.NodeVisibility, source.Placements.IndexOf(Int(header["target"]))))
                problems.Add($"visibility {index}: source target identity");
            if (curve.ComponentCount != 1 || curve.State != SceneAnimationChannelState.Keyed || curve.Interpolation != SceneInterpolation.Step ||
                !Equal(curve.Times, keys.Select(static k => U(k!["timeBits"])).ToArray()) ||
                !Equal(curve.Values, keys.Select(static k => Int(k!["value"]) == 0 ? 0U : 0x3f800000U).ToArray()) ||
                !Equal(curve.StaticValue, [0x3f800000U]) || curve.Spline is not null || curve.TbcParameters is not null || curve.TbcEndpoints is not null ||
                actual.SourcePolicy is not null) problems.Add($"visibility {index}: exact source keys/time/interpolation/fallback");
            if (!Clock(actual.Clock, header)) problems.Add($"visibility {index}: exact source signed clock");
        }
        Provenance(clip, source, problems);
        return problems;
    }

    private static void Provenance(SceneAnimation clip, Source source, List<string> problems)
    {
        var extras = clip.ExtrasJson is null ? null : JsonNode.Parse(clip.ExtrasJson)?["bmt.nif.animation.clip"];
        if (extras is null || Int(extras["version"]) != 1 || Text(extras["source"]) != "(controllers)" ||
            extras["tracks"] is not JsonArray { Count: 180 } tracks ||
            extras["propertyTracks"] is not JsonArray { Count: 4 } properties ||
            extras["controllers"] is not JsonArray allControllers || allControllers.Count != 64 + 1 ||
            extras["morphTracks"] is not JsonArray || extras["eulerTracks"] is not JsonArray { Count: 0 })
        { problems.Add("source animation provenance membership"); return; }
        var controllers = allControllers.Where(static row => Text(row!["kind"]) != "morpher").ToArray();
        if (controllers.Length != 64) { problems.Add("source non-morph controller membership"); return; }
        for (var i = 0; i < 180; i++)
        {
            var controller = source.TransformControllers[i / 3]; var header = source.Fields[Key(controller)]!["fields"]!;
            var row = tracks[i]!;
            if (Int(row["controller"]) != controller || Int(row["interpolator"]) != Int(header["interpolator"]) ||
                Int(row["node"]) != source.Placements.IndexOf(Int(header["target"])) ||
                Text(row["property"]) != ((i % 3) switch { 0 => "translation", 1 => "rotation", _ => "scale" }))
                problems.Add($"transform {i}: source provenance identity");
        }
        for (var i = 0; i < 4; i++)
        {
            var controller = source.VisibilityControllers[i]; var header = source.Fields[Key(controller)]!["fields"]!;
            var row = properties[i]!; var node = source.Placements.IndexOf(Int(header["target"]));
            if (Int(row["controller"]) != controller || Int(row["interpolator"]) != Int(header["interpolator"]) ||
                Int(row["node"]) != node || Int(row["index"]) != node || Text(row["kind"]) != "NodeVisibility" ||
                Int(row["layerIndex"]) != -1 || row["propertyBlock"] is not null || Int(row["controllerBlock"]) != controller ||
                Int(row["keyType"]) != 5) problems.Add($"visibility {i}: source provenance identity");
        }
        var expectedControllers = source.TransformControllers.Concat(source.VisibilityControllers).Order().ToArray();
        for (var i = 0; i < 64; i++)
        {
            var controller = expectedControllers[i]; var header = source.Fields[Key(controller)]!["fields"]!; var row = controllers[i]!;
            if (Int(row["block"]) != controller || Text(row["kind"]) != (source.VisibilityControllers.Contains(controller) ? "property" : "transform") ||
                Int(row["interpolatorRef"]) != Int(header["interpolator"]) || Int(row["targetRef"]) != Int(header["target"]) ||
                Int(row["flags"]) != Int(header["flags"]) || U(row["frequencyBits"]) != U(header["frequencyBits"]) ||
                U(row["phaseBits"]) != U(header["phaseBits"]) || U(row["startTimeBits"]) != U(header["startTimeBits"]) ||
                U(row["stopTimeBits"]) != U(header["stopTimeBits"])) problems.Add($"controller {controller}: source provenance values");
        }
    }

    private static bool Clock(SceneAnimationClock? actual, JsonNode source) => actual is { Cycle: SceneAnimationCycle.Clamp } &&
        BitConverter.SingleToUInt32Bits(actual.Frequency) == U(source["frequencyBits"]) &&
        BitConverter.SingleToUInt32Bits(actual.PhaseSeconds) == U(source["phaseBits"]) &&
        BitConverter.SingleToUInt32Bits(actual.StartSeconds) == U(source["startTimeBits"]) &&
        BitConverter.SingleToUInt32Bits(actual.StopSeconds) == U(source["stopTimeBits"]);
    private static bool Equal(IReadOnlyList<float>? actual, uint[]? expected) => expected is null
        ? actual is null : actual is not null && actual.Select(BitConverter.SingleToUInt32Bits).SequenceEqual(expected);
}
