using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Source-only membership and value oracle for the two measured keyed skeletons, without reader calls.</summary>
internal static class Cut2NifK1KeyedComparisons
{
    internal sealed record Binding(int Controller, int Interpolator, int Data, int Node, uint Start, uint Stop);
    internal sealed record Track(Binding Binding, SceneTransformProperty Property, NifAnimationExpectedCurve Curve);
    internal sealed record Euler(Binding Binding, NifAnimationExpectedCurve[] Axes, uint[] KeyTypes);
    internal sealed record Source(IReadOnlyDictionary<string, string?> Reasons, IReadOnlyList<Binding> Bindings,
        IReadOnlyList<Track> Tracks, IReadOnlyList<Euler> Eulers);

    /// <summary>Establishes source identities, closure, clocks and curves before consulting any reader output.</summary>
    public static Source Derive(JsonObject expectation)
    {
        if (!Cut2NifK1KeyedExpectations.Pins.TryGetValue(Text(expectation["sha256"]), out var pin) ||
            Text(expectation["platform"]) != "pc" || Text(expectation["key"]) != "20.0.0.4/uv11/bs11/LE")
        {
            throw new InvalidDataException("Unreviewed keyed source identity or platform.");
        }

        var fields = expectation["sourceFields"]!.AsObject();
        var problems = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems);
        if (fields.Count != pin.Blocks || order.Count != pin.Nodes || order.Distinct().Count() != pin.Nodes ||
            problems.Count != 0 || Int(expectation["header"]!["blockCount"]) != pin.Blocks)
        {
            throw new InvalidDataException("Measured keyed census or unique placement changed.");
        }

        RequireOwningClosure(expectation, fields, pin.Blocks);
        // These dictionaries come from independently decoded source declarations, never reader extras or tracks.
        var facts = fields.ToDictionary(static p => int.Parse(p.Key, CultureInfo.InvariantCulture),
            static p => p.Value!["fields"]!.AsObject());
        var payloads = facts.Where(static p => Text(p.Value["type"]) == "NiTransformData")
            .ToDictionary(static p => p.Key, static p => p.Value["payload"]!.AsObject());
        var bindings = new List<Binding>();
        var tracks = new List<Track>();
        var eulers = new List<Euler>();
        var targets = new HashSet<int>();
        var interpolators = new HashSet<int>();
        var dataBlocks = new HashSet<int>();
        foreach (var (block, controller) in facts.OrderBy(static p => p.Key))
        {
            if (Text(controller["type"]) != "NiTransformController") continue;
            if (Int(controller["flags"]) != 12 || !controller["active"]!.GetValue<bool>() ||
                controller["managerControlled"]!.GetValue<bool>() || controller["playBackwards"]!.GetValue<bool>() ||
                Text(controller["cycleType"]) != "CLAMP" || Int(controller["animType"]) != 0 ||
                Bits(controller["frequencyBits"]) != 0x3F800000 || Bits(controller["phaseBits"]) != 0)
            {
                throw new InvalidDataException("Source controller is outside the active free-running clamp domain.");
            }

            var interpolator = Int(controller["interpolator"]);
            var start = Bits(controller["startTimeBits"]);
            var stop = Bits(controller["stopTimeBits"]);
            if (interpolator == -1)
            {
                if (start != 0x7F7FFFFF || stop != 0xFF7FFFFF)
                    throw new InvalidDataException("Measured null-interpolator clock changed.");
                continue;
            }

            if (start is 0x7F7FFFFF or 0xFF7FFFFF || stop is 0x7F7FFFFF or 0xFF7FFFFF ||
                !float.IsFinite(F(start)) || !float.IsFinite(F(stop)) || F(stop) < F(start))
                throw new InvalidDataException("A linked controller requires its finite ordered source clock.");
            var target = Int(controller["target"]);
            var node = order.IndexOf(target);
            if (node < 0 || !targets.Add(target) || !interpolators.Add(interpolator) ||
                !facts.TryGetValue(interpolator, out var value) || Text(value["type"]) != "NiTransformInterpolator")
                throw new InvalidDataException("Missing/repeated source target or interpolator identity.");
            ValidateStatic(value["transform"]!.AsObject());
            var data = Int(value["data"]);
            JsonObject? payload = null;
            if (data != -1 && (!payloads.TryGetValue(data, out payload) || !dataBlocks.Add(data)))
                throw new InvalidDataException("Missing/repeated source key data.");
            if (payload is not null) ValidatePayload(payload);
            var binding = new Binding(block, interpolator, data, node, start, stop);
            bindings.Add(binding);
            foreach (var property in new[] { SceneTransformProperty.Translation, SceneTransformProperty.Rotation,
                         SceneTransformProperty.Scale })
            {
                if (property == SceneTransformProperty.Rotation && payload?["rotation"]?["keyType"]?.GetValue<uint>() == 4)
                {
                    var axes = NifAnimationExpectations.EulerAxes(interpolator, facts, payloads,
                        NifAnimationDocumentOracleOptions.Faithful);
                    foreach (var axis in axes)
                    {
                        RequireCurve(axis);
                        if (axis.Times.Length > 1 && F(start) < F(axis.Times[0]))
                            throw new InvalidDataException("Unqualified Euler pre-first interval.");
                    }
                    eulers.Add(new Euler(binding, axes, payload["xyzRotations"]!.AsArray()
                        .Select(static axis => Bits(axis!["keyType"])).ToArray()));
                }
                else
                {
                    var curve = NifAnimationExpectations.TransformChannel(interpolator, property, facts, payloads,
                        SceneGamebryoSquadPolicy.PcFloat32, NifAnimationDocumentOracleOptions.Faithful);
                    RequireCurve(curve);
                    tracks.Add(new Track(binding, property, curve));
                }
            }
        }

        if (bindings.Count != pin.LinkedControllers || dataBlocks.Count != pin.DataBlocks ||
            payloads.Count != pin.DataBlocks || eulers.Count != pin.EulerTracks)
            throw new InvalidDataException("Measured keyed dependency membership changed.");
        var linked = bindings.Select(static b => b.Controller).ToHashSet();
        var reasons = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (block, source) in facts)
        {
            var type = Text(source["type"]);
            string? reason = type switch
            {
                "NiNode" when order.Contains(block) => null,
                "NiTransformController" when linked.Contains(block) => null,
                "NiTransformController" => "no interpolator: no curve",
                "NiTransformInterpolator" when interpolators.Contains(block) => null,
                "NiTransformData" when dataBlocks.Contains(block) => null,
                "NiBSBoneLODController" => "runtime bone LOD",
                "NiTextKeyExtraData" => "text keys outside a clip",
                "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                "bhkBlendController" or "bhkSphereShape" or "bhkRigidBody" or "bhkBlendCollisionObject" or
                    "bhkCapsuleShape" or "bhkLimitedHingeConstraint" or "bhkRagdollConstraint" => "Havok (later-cut 2)",
                _ => throw new InvalidDataException($"Unqualified source block {block}: {type}.")
            };
            reasons.Add("block:" + Key(block), reason);
        }
        return new Source(reasons, bindings, tracks, eulers);
    }

    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var expected = Derive(expectation).Reasons;
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (identity, reason) in expected)
        {
            var kind = reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly;
            if (!actual.Remove(identity, out var row) || row.Kind != kind || row.Reason != reason)
                problems.Add(identity + ": classification or exact reason");
        }
        problems.AddRange(actual.Keys.Select(static key => key + ": extra classification"));
        return problems;
    }

    public static List<string> Animation(IReadOnlyList<SceneAnimation> clips, JsonObject expectation)
    {
        var expected = Derive(expectation);
        var problems = new List<string>();
        if (clips.Count != 1)
        {
            problems.Add("exactly one source controllers clip is required");
            return problems;
        }
        var clip = clips[0];
        if (clip.Name != "(controllers)" || clip.Clock is not null || clip.SourcePolicy is not null ||
            clip.DurationSeconds is not null || clip.Events.Count != 0 || clip.MorphTracks.Count != 0 ||
            clip.MorphTargetTracks.Count != 0 || clip.PropertyTracks.Count != 0 || clip.MatrixTracks.Count != 0 ||
            clip.TransformBases.Count != 0 ||
            clip.Timing is not { FramesPerSecond: null, RawRate: null, RawRateUnit: null, Provenance: SceneValueProvenance.Authored })
            problems.Add("clip source kind, clock, timing or unrelated content");
        if (clip.TransformTracks.Count != expected.Tracks.Count || clip.EulerRotationTracks.Count != expected.Eulers.Count)
            problems.Add("track membership count");
        for (var i = 0; i < Math.Min(expected.Tracks.Count, clip.TransformTracks.Count); i++)
        {
            var e = expected.Tracks[i];
            var a = clip.TransformTracks[i];
            var label = $"transform {i}";
            if (a.NodeIndex != e.Binding.Node || a.Property != e.Property)
                problems.Add(label + ": source target/component identity");
            Curve(problems, label, e.Curve, a.State, a.Interpolation, a.Times, a.Values, a.StaticValue);
            if (a.Spline is not null || a.TbcParameters is not null || a.TbcEndpoints is not null ||
                a.SourcePolicy is not null || a.GrannyCurve is not null || a.GamebryoSquadPolicy != e.Curve.SquadPolicy)
                problems.Add(label + ": source policy or invented curve");
            Clock(problems, label, a.Clock, e.Binding);
        }
        for (var i = 0; i < Math.Min(expected.Eulers.Count, clip.EulerRotationTracks.Count); i++)
        {
            var e = expected.Eulers[i];
            var a = clip.EulerRotationTracks[i];
            var label = $"Euler {i}";
            if (a.NodeIndex != e.Binding.Node || a.Order != SceneEulerOrder.Xyz || a.SourcePolicy is not null)
                problems.Add(label + ": source Euler target/order/policy");
            var axes = new[] { a.X, a.Y, a.Z };
            for (var axis = 0; axis < 3; axis++)
            {
                var curve = axes[axis];
                Curve(problems, label + " axis " + axis, e.Axes[axis], curve.State, curve.Interpolation,
                    curve.Times, curve.Values, curve.StaticValue);
                if (curve.ComponentCount != 1 || curve.Spline is not null || curve.TbcParameters is not null ||
                    curve.TbcEndpoints is not null)
                    problems.Add(label + ": source Euler width or invented curve");
            }
            Clock(problems, label, a.Clock, e.Binding);
        }
        Provenance(problems, clip, expected, expectation);
        return problems;
    }

    private static void Curve(List<string> problems, string label, NifAnimationExpectedCurve expected,
        SceneAnimationChannelState state, SceneInterpolation interpolation, IReadOnlyList<float> times,
        IReadOnlyList<float> values, IReadOnlyList<float>? staticValue)
    {
        if (state != expected.State || interpolation != expected.Interpolation)
            problems.Add(label + ": source state/interpolation");
        if (!EqualBits(times, expected.Times)) problems.Add(label + ": source key times");
        if (!EqualBits(values, expected.Values)) problems.Add(label + ": source key values/tangents");
        if (!EqualBits(staticValue, expected.StaticValue)) problems.Add(label + ": source static bits");
    }

    private static void Clock(List<string> problems, string label, SceneAnimationClock? clock, Binding source)
    {
        if (clock is null || BitConverter.SingleToUInt32Bits(clock.Frequency) != 0x3F800000 ||
            BitConverter.SingleToUInt32Bits(clock.PhaseSeconds) != 0 ||
            BitConverter.SingleToUInt32Bits(clock.StartSeconds) != source.Start ||
            BitConverter.SingleToUInt32Bits(clock.StopSeconds) != source.Stop || clock.Cycle != SceneAnimationCycle.Clamp)
            problems.Add(label + ": exact source clock");
    }

    private static void Provenance(List<string> problems, SceneAnimation clip, Source expected, JsonObject expectation)
    {
        var extras = clip.ExtrasJson is null ? null : JsonNode.Parse(clip.ExtrasJson)?["bmt.nif.animation.clip"] as JsonObject;
        if (extras is null || Int(extras["version"]) != 1 || Text(extras["source"]) != "(controllers)" ||
            extras["tracks"] is not JsonArray tracks || tracks.Count != expected.Tracks.Count ||
            extras["controllers"] is not JsonArray controllers || controllers.Count != expected.Bindings.Count ||
            extras["eulerTracks"] is not JsonArray eulers || eulers.Count != expected.Eulers.Count ||
            extras["morphTracks"] is not JsonArray { Count: 0 } || extras["propertyTracks"] is not JsonArray { Count: 0 })
        {
            problems.Add("source provenance membership");
            return;
        }
        for (var i = 0; i < tracks.Count; i++)
        {
            var e = expected.Tracks[i];
            var row = tracks[i]!;
            if (!Identity(row, e.Binding, e.Property)) problems.Add($"track {i}: source provenance identity");
            if (e.Curve.SquadPolicy is not null)
            {
                var payload = expectation["sourceFields"]![Key(e.Binding.Data)]!["fields"]!["payload"]!;
                if (Text(row["squadPolicy"]) != "PcFloat32" || Bits(row["squadKeyType"]) != Bits(payload["rotation"]!["keyType"]) ||
                    Text(row["squadPolicySource"]) != "little-endian file: PC, GECK x87 precision 24 (RE-24)")
                    problems.Add($"track {i}: source Squad provenance");
            }
            else if (row["squadPolicy"] is not null || row["squadKeyType"] is not null || row["squadPolicySource"] is not null)
                problems.Add($"track {i}: invented Squad provenance");
        }
        for (var i = 0; i < eulers.Count; i++)
        {
            var e = expected.Eulers[i];
            var row = eulers[i]!;
            if (!Identity(row, e.Binding, SceneTransformProperty.Rotation) || row["axisKeyTypes"] is not JsonArray keys ||
                !keys.Select(static key => Bits(key)).SequenceEqual(e.KeyTypes))
                problems.Add($"Euler {i}: source provenance identity/key types");
        }
        for (var i = 0; i < controllers.Count; i++)
        {
            var e = expected.Bindings[i];
            var row = controllers[i]!;
            var source = expectation["sourceFields"]![Key(e.Controller)]!["fields"]!;
            if (Int(row["block"]) != e.Controller || Text(row["kind"]) != "transform" ||
                Int(row["interpolatorRef"]) != e.Interpolator || Int(row["targetRef"]) != Int(source["target"]) ||
                Int(row["flags"]) != 12 || Bits(row["frequencyBits"]) != 0x3F800000 || Bits(row["phaseBits"]) != 0 ||
                Bits(row["startTimeBits"]) != e.Start || Bits(row["stopTimeBits"]) != e.Stop)
                problems.Add($"controller {e.Controller}: source provenance values");
        }
    }

    private static bool Identity(JsonNode row, Binding binding, SceneTransformProperty property) =>
        Int(row["controller"]) == binding.Controller && Int(row["interpolator"]) == binding.Interpolator &&
        Int(row["node"]) == binding.Node && Text(row["property"]) == property.ToString().ToLowerInvariant();

    private static void ValidateStatic(JsonObject transform)
    {
        foreach (var (name, width) in new[] { ("translationBits", 3), ("rotationBits", 4), ("scaleBits", 1) })
        {
            var values = NifAnimationExpectations.BitsArray(transform[name]);
            var sentinel = values.Count(static b => b == 0xFF7FFFFF);
            if (values.Length != width || (sentinel != 0 && sentinel != width) ||
                values.Any(static b => !float.IsFinite(F(b))) ||
                (name == "rotationBits" && values.All(static b => (b & 0x7FFFFFFF) == 0)))
                throw new InvalidDataException("Invalid static source width, sentinel mixture or numeric domain.");
        }
    }

    private static void ValidatePayload(JsonObject payload)
    {
        var rotation = payload["rotation"]!.AsObject();
        var euler = Bits(rotation["keyType"]) == 4;
        if (euler && (Int(rotation["storedNumRotationKeys"]) != 1 || Int(rotation["numKeys"]) != 0 ||
            payload["xyzRotations"] is not JsonArray { Count: 3 }))
            throw new InvalidDataException("Unqualified XYZ record shape.");
        var groups = new List<JsonObject> { rotation, payload["translations"]!.AsObject(), payload["scales"]!.AsObject() };
        if (euler) groups.AddRange(payload["xyzRotations"]!.AsArray().Select(static axis => axis!.AsObject()));
        foreach (var group in groups)
        {
            var keys = group["keys"]!.AsArray();
            if (keys.Count != Int(group["numKeys"]) || (keys.Count != 0 && Bits(group["keyType"]) is not (1 or 2 or 3)))
                throw new InvalidDataException("Unqualified key group count or interpolation.");
        }
    }

    private static void RequireCurve(NifAnimationExpectedCurve curve)
    {
        if (curve.IsRefused || curve.Spline is not null || curve.TbcParameters is not null ||
            curve.StartOutgoing is not null || curve.EndIncoming is not null)
            throw new InvalidDataException("Unqualified source curve: " + curve.Origin + ": " + curve.Refusal);
    }

    private static void RequireOwningClosure(JsonObject expectation, JsonObject fields, int count)
    {
        var seen = new HashSet<int>();
        var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static root => Int(root)));
        while (pending.TryPop(out var block))
        {
            if (block == -1 || !seen.Add(block)) continue;
            var source = fields[Key(block)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("An owning source reference is missing.");
            // Controller target and Havok entity pointers are non-owning and cannot expand this closure.
            string[] links = Text(source["type"]) switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiTransformController" => ["nextController", "interpolator"],
                "NiTransformInterpolator" => ["data"],
                "NiBSBoneLODController" or "bhkBlendController" => ["nextController"],
                "bhkBlendCollisionObject" => ["body"],
                "bhkRigidBody" => ["shape", "constraints"],
                _ => []
            };
            foreach (var link in links)
            {
                if (source[link] is JsonArray array)
                    foreach (var child in array) pending.Push(Int(child));
                else pending.Push(Int(source[link]));
            }
        }
        if (seen.Count != count) throw new InvalidDataException("Incomplete independent owning reach.");
    }

    private static bool EqualBits(IReadOnlyList<float>? actual, uint[]? expected) => actual is null ? expected is null :
        expected is not null && actual.Select(static value => BitConverter.SingleToUInt32Bits(value)).SequenceEqual(expected);
    private static int Int(JsonNode? value) => value!.GetValue<int>();
    private static uint Bits(JsonNode? value) => value!.GetValue<uint>();
    private static string Text(JsonNode? value) => value!.GetValue<string>();
    private static float F(uint bits) => BitConverter.UInt32BitsToSingle(bits);
    private static string Key(int value) => value.ToString(CultureInfo.InvariantCulture);
}
