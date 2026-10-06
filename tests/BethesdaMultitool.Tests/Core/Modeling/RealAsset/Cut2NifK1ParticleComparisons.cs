using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Source-derived constant tracks and exact coverage for the measured particle-bearing graph; no reader mapping calls.</summary>
internal static class Cut2NifK1ParticleComparisons
{
    internal sealed record Track(int Controller, int Interpolator, int Node, SceneTransformProperty Property,
        SceneAnimationChannelState State, uint[]? StaticBits, uint StopBits);

    internal sealed record Source(IReadOnlyDictionary<string, string?> Reasons, IReadOnlyList<Track> Tracks);

    /// <summary>Derives all expected tracks before looking at output, refusing any source outside this measured domain.</summary>
    public static Source Derive(JsonObject expectation)
    {
        if (Text(expectation["sha256"]) != Cut2NifK1SimpleExpectations.ParticleSha256 ||
            !Cut2NifK1SimpleExpectations.Pins.TryGetValue(Text(expectation["sha256"]), out var pin))
        {
            throw new InvalidDataException("Unreviewed constant source identity.");
        }

        var fields = expectation["sourceFields"]!.AsObject();
        var problems = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems);
        if (fields.Count != pin.Blocks || order.Count != pin.Nodes || order.Distinct().Count() != pin.Nodes ||
            problems.Count != 0 || Int(expectation["header"]!["blockCount"]) != pin.Blocks)
        {
            throw new InvalidDataException("The measured constant graph census or unique placement changed.");
        }

        RequireOwningClosure(expectation, fields, pin.Blocks);
        if (expectation["geometryData"]!.AsObject().Count != 0 ||
            fields.Count(static p => Text(p.Value!["fields"]!["type"]) == "NiParticleSystem") != 1 ||
            fields.Any(static p => Text(p.Value!["fields"]!["type"]) is "NiTriShape" or "NiTriStrips"))
            throw new InvalidDataException("This measured graph has one particle helper and no drawable geometry.");
        var particleOnly = ParticleOnly(fields);
        var tracks = new List<Track>();
        var linked = new HashSet<int>();
        var interpolators = new HashSet<int>();
        var targets = new HashSet<int>();
        foreach (var (key, source) in fields.OrderBy(static pair => int.Parse(pair.Key, CultureInfo.InvariantCulture)))
        {
            var controller = source!["fields"]!.AsObject();
            if (Text(controller["type"]) != "NiTransformController")
            {
                continue;
            }

            if (Int(controller["flags"]) != 12 || !controller["active"]!.GetValue<bool>() ||
                controller["managerControlled"]!.GetValue<bool>() || controller["playBackwards"]!.GetValue<bool>() ||
                Text(controller["cycleType"]) != "CLAMP" || Int(controller["animType"]) != 0 ||
                Bits(controller["frequencyBits"]) != 0x3F800000 || Bits(controller["phaseBits"]) != 0)
            {
                throw new InvalidDataException("Controller flags or frequency/phase are outside the particle-source domain.");
            }

            var interpolator = Int(controller["interpolator"]);
            if (interpolator == -1)
            {
                if (Bits(controller["startTimeBits"]) != 0x7F7FFFFF || Bits(controller["stopTimeBits"]) != 0xFF7FFFFF)
                {
                    throw new InvalidDataException("A measured null-interpolator controller clock changed.");
                }

                continue;
            }

            if (Bits(controller["startTimeBits"]) != 0 || Bits(controller["stopTimeBits"]) != pin.StopBits)
            {
                throw new InvalidDataException("The measured finite source clock changed; no clock fallback is allowed.");
            }

            var target = Int(controller["target"]);
            var node = order.IndexOf(target);
            if (node < 0 || !targets.Add(target) || !interpolators.Add(interpolator))
            {
                throw new InvalidDataException("A constant target is unplaced/repeated or its interpolator identity is shared.");
            }

            var value = fields[Key(interpolator)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("The measured interpolator is missing.");
            if (Text(value["type"]) != "NiTransformInterpolator" || Int(value["data"]) != -1)
            {
                throw new InvalidDataException("The measured unkeyed interpolator acquired a data or other-type dependency.");
            }

            var block = int.Parse(key, CultureInfo.InvariantCulture);
            linked.Add(block);
            var transform = value["transform"]!.AsObject();
            var translation = Words(transform["translationBits"], 3);
            var rotation = Words(transform["rotationBits"], 4);
            var scale = Bits(transform["scaleBits"]);
            if (scale != 0xFF7FFFFF || rotation.Contains(0xFF7FFFFFU))
            {
                throw new InvalidDataException("These measured particle-source interpolators require authored rotation and undriven scale.");
            }
            Add(tracks, block, interpolator, node, SceneTransformProperty.Translation, translation, pin.StopBits);
            // The retained source order is WXYZ; Shared stores XYZW. Preserve source magnitude and every bit.
            Add(tracks, block, interpolator, node, SceneTransformProperty.Rotation,
                [rotation[1], rotation[2], rotation[3], rotation[0]], pin.StopBits);
            Add(tracks, block, interpolator, node, SceneTransformProperty.Scale, [scale, scale, scale], pin.StopBits);
        }

        if (linked.Count != pin.LinkedControllers)
        {
            throw new InvalidDataException("The measured linked-controller set changed.");
        }

        var reasons = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, source) in fields)
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var type = Text(source!["fields"]!["type"]);
            string? reason = type switch
            {
                "NiNode" when order.Contains(block) => null,
                "NiTransformController" when linked.Contains(block) => null,
                "NiTransformController" => "no interpolator: no curve",
                "NiTransformInterpolator" when interpolators.Contains(block) => null,
                "NiParticleSystem" => "particles: no typed vocabulary",
                "NiFloatInterpolator" or "NiBoolInterpolator" or "NiBoolData" when particleOnly.Contains(block) => "particles",
                "NiColorData" => "material/texture property track not reached by any clip",
                "NiAlphaProperty" or "NiMaterialProperty" or "NiTexturingProperty" or "NiVertexColorProperty" or
                    "NiZBufferProperty" => "unreferenced by reachable geometry: no drawable placed geometry inherits this property",
                "NiSourceTexture" => "unreferenced by reachable geometry: no typed material binds this texture",
                "NiPSysAgeDeathModifier" or "NiPSysBoundUpdateModifier" or "NiPSysBoxEmitter" or "NiPSysColorModifier" or
                    "NiPSysData" or "NiPSysEmitterCtlr" or "NiPSysGrowFadeModifier" or "NiPSysPositionModifier" or
                    "NiPSysRotationModifier" or "NiPSysSpawnModifier" or "NiPSysUpdateCtlr" => "particles",
                "NiBSBoneLODController" => "runtime bone LOD",
                "NiTextKeyExtraData" => "text keys outside a clip",
                "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                "bhkBlendController" or "bhkSphereShape" or "bhkRigidBody" or "bhkBlendCollisionObject" or
                    "bhkCapsuleShape" or "bhkLimitedHingeConstraint" or "bhkRagdollConstraint" or
                    "bhkMalleableConstraint" or "bhkConvexVerticesShape" => "Havok (later-cut 2)",
                _ => throw new InvalidDataException($"Unqualified block {key}: {type}.")
            };
            reasons.Add("block:" + key, reason);
        }

        return new Source(reasons, tracks);
    }

    /// <summary>Matches the complete measured census; no aggregate count or report row can authorize Typed.</summary>
    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var expected = Derive(expectation).Reasons;
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (identity, reason) in expected)
        {
            var kind = reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly;
            if (!actual.Remove(identity, out var row) || row.Kind != kind || row.Reason != reason)
            {
                problems.Add(identity + ": classification or exact reason");
            }
        }

        problems.AddRange(actual.Keys.Select(static key => key + ": extra classification"));
        return problems;
    }

    /// <summary>Only the source particle placement is a helper; labels never authorize a node role or binding.</summary>
    public static List<string> Nodes(IReadOnlyList<SceneNode> nodes, JsonObject expectation)
    {
        var problems = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems);
        if (nodes.Count != order.Count) problems.Add("source node membership");
        for (var i = 0; i < Math.Min(nodes.Count, order.Count); i++)
        {
            var type = Text(expectation["sourceFields"]![Key(order[i])]!["fields"]!["type"]);
            var role = type == "NiParticleSystem" ? SceneNodeRole.Helper : SceneNodeRole.Transform;
            if (nodes[i].Role != role || nodes[i].MeshIndex is not null || nodes[i].SkinIndex is not null ||
                nodes[i].CameraIndex is not null || nodes[i].RigidSkinBinding is not null || nodes[i].MorphWeights is not null)
                problems.Add($"node {i}: source role or undeclared binding");
        }
        return problems;
    }

    /// <summary>Checks source-derived membership, values, clocks, NotDriven states and provenance without output authority.</summary>
    public static List<string> Animation(IReadOnlyList<SceneAnimation> clips, JsonObject expectation)
    {
        var expected = Derive(expectation).Tracks;
        var problems = new List<string>();
        if (clips.Count != 1)
        {
            problems.Add("exactly one source controllers clip is required");
            return problems;
        }

        var clip = clips[0];
        if (clip.Name != "(controllers)" || clip.Clock is not null || clip.SourcePolicy is not null ||
            clip.DurationSeconds is not null || clip.Events.Count != 0 || clip.MorphTracks.Count != 0 ||
            clip.MorphTargetTracks.Count != 0 || clip.EulerRotationTracks.Count != 0 || clip.PropertyTracks.Count != 0 ||
            clip.MatrixTracks.Count != 0 || clip.TransformBases.Count != 0 ||
            clip.Timing is not { FramesPerSecond: null, RawRate: null, RawRateUnit: null, Provenance: SceneValueProvenance.Authored })
        {
            problems.Add("clip source kind, clock, timing or unrelated content");
        }

        if (clip.TransformTracks.Count != expected.Count)
        {
            problems.Add("track membership count");
        }

        for (var i = 0; i < Math.Min(expected.Count, clip.TransformTracks.Count); i++)
        {
            var source = expected[i];
            var actual = clip.TransformTracks[i];
            if (actual.NodeIndex != source.Node || actual.Property != source.Property)
            {
                problems.Add($"track {i}: source target/component identity");
            }

            if (actual.State != source.State || !EqualBits(actual.StaticValue, source.StaticBits))
            {
                problems.Add($"track {i}: constant/NotDriven state or source static bits");
            }

            if (actual.Times.Count != 0 || actual.Values.Count != 0 || actual.Interpolation != SceneInterpolation.Linear ||
                actual.Spline is not null || actual.TbcParameters is not null || actual.TbcEndpoints is not null ||
                actual.SourcePolicy is not null || actual.GamebryoSquadPolicy is not null || actual.GrannyCurve is not null)
            {
                problems.Add($"track {i}: invented keys, policy or curve");
            }

            if (actual.Clock is not { } clock || BitConverter.SingleToUInt32Bits(clock.Frequency) != 0x3F800000 ||
                BitConverter.SingleToUInt32Bits(clock.PhaseSeconds) != 0 ||
                BitConverter.SingleToUInt32Bits(clock.StartSeconds) != 0 ||
                BitConverter.SingleToUInt32Bits(clock.StopSeconds) != source.StopBits || clock.Cycle != SceneAnimationCycle.Clamp)
            {
                problems.Add($"track {i}: exact source clock");
            }
        }

        CompareProvenance(clip, expected, expectation, problems);
        return problems;
    }

    private static void CompareProvenance(SceneAnimation clip, IReadOnlyList<Track> expected,
        JsonObject expectation, List<string> problems)
    {
        var extras = clip.ExtrasJson is null ? null : JsonNode.Parse(clip.ExtrasJson)?["bmt.nif.animation.clip"] as JsonObject;
        if (extras is null || Int(extras["version"]) != 1 || Text(extras["source"]) != "(controllers)" ||
            extras["tracks"] is not JsonArray tracks || tracks.Count != expected.Count ||
            extras["controllers"] is not JsonArray controllers || controllers.Count * 3 != expected.Count ||
            extras["eulerTracks"] is not JsonArray { Count: 0 } ||
            extras["morphTracks"] is not JsonArray { Count: 0 } ||
            extras["propertyTracks"] is not JsonArray { Count: 0 })
        {
            problems.Add("source provenance membership");
            return;
        }

        for (var i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var row = tracks[i]!;
            if (Int(row["controller"]) != e.Controller || Int(row["interpolator"]) != e.Interpolator ||
                Int(row["node"]) != e.Node || Text(row["property"]) != e.Property.ToString().ToLowerInvariant())
            {
                problems.Add($"track {i}: source provenance identity");
            }
        }

        for (var i = 0; i < controllers.Count; i++)
        {
            var e = expected[i * 3];
            var row = controllers[i]!;
            var source = expectation["sourceFields"]![Key(e.Controller)]!["fields"]!;
            if (Int(row["block"]) != e.Controller || Text(row["kind"]) != "transform" ||
                Int(row["interpolatorRef"]) != e.Interpolator || Int(row["targetRef"]) != Int(source["target"]) ||
                Int(row["flags"]) != 12 || Bits(row["frequencyBits"]) != 0x3F800000 || Bits(row["phaseBits"]) != 0 ||
                Bits(row["startTimeBits"]) != 0 || Bits(row["stopTimeBits"]) != e.StopBits)
            {
                problems.Add($"controller {e.Controller}: source provenance values");
            }
        }
    }

    private static void Add(List<Track> tracks, int controller, int interpolator, int node,
        SceneTransformProperty property, uint[] bits, uint stop)
    {
        var sentinels = bits.Count(static value => value == 0xFF7FFFFF);
        if (sentinels != 0 && sentinels != bits.Length)
        {
            throw new InvalidDataException("Mixed sentinel/authored components are outside the source contract.");
        }

        var absent = sentinels == bits.Length;
        if (!absent && (bits.Any(static value => !float.IsFinite(BitConverter.UInt32BitsToSingle(value))) ||
            (property == SceneTransformProperty.Rotation && bits.All(static value => (value & 0x7FFFFFFF) == 0))))
        {
            throw new InvalidDataException("A nonfinite component or zero quaternion cannot become a typed constant.");
        }

        tracks.Add(new Track(controller, interpolator, node, property,
            absent ? SceneAnimationChannelState.NotDriven : SceneAnimationChannelState.Constant,
            absent ? null : bits, stop));
    }

    private static void RequireOwningClosure(JsonObject expectation, JsonObject fields, int count)
    {
        var seen = new HashSet<int>();
        var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static root => Int(root)));
        while (pending.TryPop(out var block))
        {
            if (block < 0 || !seen.Add(block))
            {
                continue;
            }

            var source = fields[Key(block)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("An owning source reference is missing.");
            string[] links = Text(source["type"]) switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiParticleSystem" => ["extraData", "controller", "properties", "collision", "data", "skinInstance", "modifiers"],
                "NiTransformController" => ["nextController", "interpolator"],
                "NiTransformInterpolator" or "NiFloatInterpolator" or "NiBoolInterpolator" => ["data"],
                "NiPSysEmitterCtlr" => ["nextController", "interpolator", "visibilityInterpolator"],
                "NiPSysUpdateCtlr" => ["nextController"],
                "NiPSysColorModifier" => ["data"],
                "NiPSysAgeDeathModifier" => ["spawnModifier"],
                "NiAlphaProperty" or "NiMaterialProperty" or "NiTexturingProperty" or "NiVertexColorProperty" or
                    "NiZBufferProperty" => ["extraData", "controller"],
                "NiSourceTexture" => ["extraData", "controller", "pixelData"],
                "NiBSBoneLODController" or "bhkBlendController" => ["nextController"],
                "bhkBlendCollisionObject" => ["body"],
                "bhkRigidBody" => ["shape", "constraints"],
                _ => []
            };
            if (Text(source["type"]) == "NiTexturingProperty")
            {
                foreach (var (_, map) in source["maps"]!.AsObject()) pending.Push(Int(map!["source"]));
                if (source["shaderMaps"]!.AsArray().Count != 0)
                    throw new InvalidDataException("Unqualified particle shader-map ownership.");
            }
            foreach (var link in links)
            {
                if (source[link] is JsonArray array)
                {
                    foreach (var child in array)
                    {
                        pending.Push(Int(child));
                    }
                }
                else
                {
                    pending.Push(Int(source[link]));
                }
            }
        }

        if (seen.Count != count)
        {
            throw new InvalidDataException("Family classifications require complete independent owning reach.");
        }
    }

    private static HashSet<int> ParticleOnly(JsonObject fields)
    {
        var particles = new HashSet<int>();
        var others = new HashSet<int>();
        foreach (var (_, row) in fields)
        {
            var source = row!["fields"]!.AsObject();
            if (!source.ContainsKey("nextController")) continue;
            var reached = Text(source["type"]).StartsWith("NiPSys", StringComparison.Ordinal) ? particles : others;
            foreach (var field in new[] { "interpolator", "visibilityInterpolator" })
            {
                if (source[field] is not { } value || Int(value) < 0) continue;
                var index = Int(value);
                reached.Add(index);
                var data = fields[Key(index)]?["fields"]?["data"];
                if (data is not null && Int(data) >= 0) reached.Add(Int(data));
            }
        }
        particles.ExceptWith(others);
        // The separate color modifier's data is not reached by a particle controller and must not take its reason.
        if (!particles.SetEquals(new[] { 440, 441, 442 }))
            throw new InvalidDataException("Measured particle-only controller reach changed.");
        return particles;
    }

    private static uint[] Words(JsonNode? value, int width)
    {
        var bits = value!.AsArray().Select(static word => Bits(word)).ToArray();
        return bits.Length == width ? bits : throw new InvalidDataException("Source component width changed.");
    }

    private static bool EqualBits(IReadOnlyList<float>? actual, uint[]? expected)
    {
        return actual is null ? expected is null : expected is not null &&
            actual.Select(static value => BitConverter.SingleToUInt32Bits(value)).SequenceEqual(expected);
    }

    private static int Int(JsonNode? value) => value!.GetValue<int>();
    private static uint Bits(JsonNode? value) => value!.GetValue<uint>();
    private static string Text(JsonNode? value) => value!.GetValue<string>();
    private static string Key(int value) => value.ToString(CultureInfo.InvariantCulture);
}
