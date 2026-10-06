using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Independent retained-byte oracle for the four reviewed legacy controller closures, never a production mapper.</summary>
internal static class Cut2NifK1LegacyMorphExpectations
{
    internal const string BaseReason = "Base weight: no effect under relative targets (RE-23, engine: forced 1.0)";

    /// <summary>One source slot; null fallback is distinct from a stored zero and original names remain ordered.</summary>
    internal sealed record Slot(int Morph, int Interpolator, int Data, string Name, uint[] Times, uint[] Values, uint[]? Fallback);

    /// <summary>One exact owning controller and the supported non-Base slots behind its placed shape.</summary>
    internal sealed record Binding(int Controller, int Shape, int Node, JsonNode Header, bool Vector, IReadOnlyList<Slot> Slots);

    /// <summary>Membership is derived from the original owning references, separately from the reader's coverage output.</summary>
    internal sealed record Profile(IReadOnlyList<Binding> Bindings, HashSet<int> Typed, HashSet<int> BaseBlocks);

    /// <summary>Checks source layouts, bytes and literal domains before deriving the additional typed closure.</summary>
    internal static Profile Derive(JsonObject expectation, IReadOnlyList<int> placements)
    {
        var fields = expectation["sourceFields"]!.AsObject();
        var sha = Text(expectation["sha256"]);
        int[] controllers = sha == Cut2NifK1WraithExpectations.Sha256 ? [395] :
            sha == Cut2NifK1GhostExpectations.Sha256 ? [691, 728] :
            sha == Cut2NifK1WilloExpectations.Sha256 ? [144] : throw new InvalidDataException("Unpinned legacy morph source.");
        var header = expectation["header"]!;
        Require(Text(header["version"]) == "20.0.0.4" && Int(header["userVersion"]) == 11 &&
            Int(header["bsVersion"]) == 11 && !header["bigEndian"]!.GetValue<bool>(), "source layout");
        Require(fields.Where(static p => Text(p.Value!["fields"]!["type"]) == "NiGeomMorpherController")
            .Select(static p => int.Parse(p.Key, CultureInfo.InvariantCulture)).Order().SequenceEqual(controllers), "controller membership");
        var bindings = new List<Binding>(); var typed = new HashSet<int>(); var bases = new HashSet<int>();
        foreach (var controller in controllers)
        {
            var row = fields[Key(controller)]!["fields"]!; var shape = Int(row["target"]); var data = Int(row["data"]);
            var expectedShape = controller switch { 395 => 393, 691 => 688, 728 => 726, _ => 141 };
            Require(shape == expectedShape && data == controller + 1 && placements.Contains(shape), "placed shape/data identity");
            var owner = fields[Key(shape)]!["fields"]!;
            var cursor = Int(owner["controller"]); var chain = new HashSet<int>();
            while (cursor != controller)
            {
                Require(cursor >= 0 && chain.Add(cursor), "first owning morpher");
                var member = fields[Key(cursor)]!["fields"]!;
                Require(Text(member["type"]) != "NiGeomMorpherController" && Int(member["target"]) == shape, "first owning morpher");
                cursor = Int(member["nextController"]);
            }
            var frames = fields[Key(data)]!["fields"]!["payload"]!["morphs"]!.AsArray();
            var items = row["interpolators"]!.AsArray();
            int[] expectedItems = controller switch
            { 395 => new[] { 397, 399, 400, 401, 402, 403 }, 691 => [693, 695, 696, 697], 728 => [730, 732], _ => [146, 148] };
            Require(items.Count == frames.Count && items.Select(static n => Int(n!["interpolator"])).SequenceEqual(expectedItems), "source slot order");
            Require(items.All(static n => n!.AsObject().Count == 1 && n!.AsObject().ContainsKey("interpolator")), "absent stored weights");
            ControllerBytes(fields[Key(controller)]!, items.Count);
            FrameBytes(fields[Key(data)]!);
            var baseInterpolator = expectedItems[0]; var baseData = Int(fields[Key(baseInterpolator)]!["fields"]!["data"]);
            Require(baseData == baseInterpolator + 1, "Base closure");
            bases.Add(baseInterpolator); bases.Add(baseData); typed.Add(controller);
            var slots = new List<Slot>();
            for (var morph = 1; morph < items.Count; morph++)
            {
                var interpolator = Int(items[morph]!["interpolator"]); var pose = fields[Key(interpolator)]!["fields"]!;
                var raw = Convert.FromHexString(Text(fields[Key(interpolator)]!["sourceHex"]));
                var keyData = Int(pose["data"]); var value = U(pose["valueBits"]);
                Require(Text(pose["type"]) == "NiFloatInterpolator" && raw.Length == 8 &&
                    Word(raw, 0) == value && unchecked((int)Word(raw, 4)) == keyData, "interpolator source words");
                uint[] times; uint[] values; uint[]? fallback;
                if (keyData == -1)
                {
                    Require(value == 0, "authored constant zero"); times = []; values = []; fallback = [value];
                }
                else
                {
                    Require(value == 0xff7fffff && keyData == interpolator + 1, "absent keyed fallback");
                    (times, values) = Keys(fields[Key(keyData)]!, controller == 395 ? 0U : 0x3f800000U);
                    fallback = null; typed.Add(keyData);
                }
                typed.Add(interpolator);
                slots.Add(new Slot(morph, interpolator, keyData, Text(frames[morph]!["name"]), times, values, fallback));
            }
            var vector = slots.Count == 1 && slots[0].Times.Length > 0;
            Require(vector == (controller == 144), "vector versus per-target representation");
            bindings.Add(new Binding(controller, shape, placements.ToList().IndexOf(shape), row, vector, slots));
        }
        Require(!typed.Overlaps(bases), "typed/Base disjoint closure");
        return new Profile(bindings, typed, bases);
    }

    /// <summary>Checks the reference-only wire layout, independently counted tail and all source clock words.</summary>
    private static void ControllerBytes(JsonNode source, int count)
    {
        var row = source["fields"]!; var raw = Convert.FromHexString(Text(source["sourceHex"]));
        var tail = 37 + 4 * count;
        Require(raw.Length == tail + 4 + 4 * Int(row["numUnknownInts"]) && Int(row["numUnknownInts"]) == count, "controller extent/tail count");
        Require(unchecked((int)Word(raw, 0)) == Int(row["nextController"]) &&
            BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(4)) == Int(row["flags"]) && Int(row["flags"]) == 12 &&
            Word(raw, 6) == U(row["frequencyBits"]) && U(row["frequencyBits"]) == 0x3f800000 &&
            Word(raw, 10) == U(row["phaseBits"]) && U(row["phaseBits"]) == 0 &&
            Word(raw, 14) == U(row["startTimeBits"]) && U(row["startTimeBits"]) == 0 &&
            Word(raw, 18) == U(row["stopTimeBits"]) && U(row["stopTimeBits"]) == (Int(row["target"]) == 726 ? 925353388U : 1051372203U) &&
            Word(raw, 22) == (uint)Int(row["target"]) && BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(26)) == 0 &&
            Int(row["morpherFlags"]) == 0 && Word(raw, 28) == (uint)Int(row["data"]) && raw[32] == 0 &&
            Int(row["alwaysUpdate"]) == 0 && Word(raw, 33) == (uint)count && Word(raw, tail) == (uint)count, "controller declarations");
        for (var i = 0; i < count; i++)
        {
            Require(Word(raw, 37 + 4 * i) == (uint)Int(row["interpolators"]![i]!["interpolator"]), "reference-only slot bytes");
            Require(Word(raw, tail + 4 + 4 * i) == 0, "original legacy tail words");
        }
    }

    /// <summary>Checks inline byte names and original vector extents without using NIF decoding or a string table.</summary>
    private static void FrameBytes(JsonNode source)
    {
        var row = source["fields"]!; var raw = Convert.FromHexString(Text(source["sourceHex"]));
        var frames = row["payload"]!["morphs"]!.AsArray(); var vertices = Int(row["numVertices"]);
        Require(Text(row["type"]) == "NiMorphData" && vertices > 0 && vertices <= 65536 &&
            Word(raw, 0) == (uint)frames.Count && frames.Count == Int(row["numMorphs"]) &&
            Word(raw, 4) == (uint)vertices && raw[8] == 1 && Int(row["relativeTargets"]) == 1, "morph data header");
        var offset = 9;
        foreach (var frame in frames)
        {
            var name = Text(frame!["name"]); Require(name.All(static c => c <= 127), "literal ASCII name domain");
            var bytes = Encoding.ASCII.GetBytes(name); Require(Word(raw, offset) == (uint)bytes.Length, "inline name length"); offset += 4;
            Require(offset + bytes.Length <= raw.Length && raw.AsSpan(offset, bytes.Length).SequenceEqual(bytes), "inline name bytes"); offset += bytes.Length;
            var words = frame["vectorsBits"]!.AsArray(); Require(words.Count == vertices * 3, "frame vector count");
            foreach (var word in words) { Require(Word(raw, offset) == U(word), "frame vector word"); offset += 4; }
        }
        Require(offset == raw.Length, "complete frame consumption");
    }

    /// <summary>Original two-key quadratic rows map to incoming/value/outgoing words, including negative-zero incoming tangents.</summary>
    private static (uint[] Times, uint[] Values) Keys(JsonNode source, uint lastValue)
    {
        var payload = source["fields"]!["payload"]!; var keys = payload["keys"]!.AsArray();
        var raw = Convert.FromHexString(Text(source["sourceHex"]));
        Require(Text(source["fields"]!["type"]) == "NiFloatData" && keys.Count == 2 && Int(payload["numKeys"]) == 2 &&
            Int(payload["keyType"]) == 2 && raw.Length == 40 && Word(raw, 0) == 2 && Word(raw, 4) == 2, "literal quadratic layout");
        var times = new uint[2]; var values = new uint[6];
        for (var i = 0; i < 2; i++)
        {
            var key = keys[i]!; var offset = 8 + 16 * i;
            times[i] = U(key["timeBits"]); var value = U(key["valueBits"]); var forward = U(key["forwardBits"]); var backward = U(key["backwardBits"]);
            Require(times[i] == (i == 0 ? 0U : 1051372203U) && value == (i == 0 ? 0U : lastValue) &&
                forward == 0x80000000 && backward == 0 && Word(raw, offset) == times[i] && Word(raw, offset + 4) == value &&
                Word(raw, offset + 8) == forward && Word(raw, offset + 12) == backward, "literal key/time/tangent words");
            values[3 * i] = forward; values[3 * i + 1] = value; values[3 * i + 2] = backward;
        }
        return (times, values);
    }

    /// <summary>Checks exact output representation, target identity, scalar/vector values and independent source provenance.</summary>
    internal static List<string> Compare(SceneAnimation clip, Profile profile)
    {
        var problems = new List<string>(); var targets = profile.Bindings.Where(static b => !b.Vector).SelectMany(b => b.Slots.Select(s => (Binding: b, Slot: s))).ToArray();
        var vectors = profile.Bindings.Where(static b => b.Vector).ToArray();
        if (clip.MorphTargetTracks.Count != targets.Length || clip.MorphTracks.Count != vectors.Length) problems.Add("morph membership/representation");
        for (var i = 0; i < Math.Min(targets.Length, clip.MorphTargetTracks.Count); i++)
        {
            var (binding, slot) = targets[i]; var actual = clip.MorphTargetTracks[i]; var curve = actual.Weight;
            if (actual.NodeIndex != binding.Node || actual.TargetIndex != slot.Morph - 1) problems.Add("morph target identity");
            if (curve.ComponentCount != 1 || curve.State != (slot.Times.Length == 0 ? SceneAnimationChannelState.Constant : SceneAnimationChannelState.Keyed) ||
                curve.Interpolation != (slot.Times.Length == 0 ? SceneInterpolation.Linear : SceneInterpolation.Hermite) ||
                !Equal(curve.Times, slot.Times) || !Equal(curve.Values, slot.Values) || !Equal(curve.StaticValue, slot.Fallback)) problems.Add("morph curve words/state/fallback");
            if (curve.Spline is not null || curve.TbcParameters is not null || curve.TbcEndpoints is not null || actual.SourcePolicy is not null) problems.Add("morph invented policy");
            if (!Clock(actual.Clock, binding.Header)) problems.Add("morph clock words");
        }
        for (var i = 0; i < Math.Min(vectors.Length, clip.MorphTracks.Count); i++)
        {
            var binding = vectors[i]; var slot = binding.Slots.Single(); var actual = clip.MorphTracks[i];
            if (actual.NodeIndex != binding.Node || actual.TargetCount != 1) problems.Add("morph target identity");
            if (actual.Interpolation != SceneInterpolation.Hermite || !Equal(actual.Times, slot.Times) || !Equal(actual.Weights, slot.Values)) problems.Add("morph curve words/state/fallback");
            if (actual.TbcParameters is not null || actual.TbcEndpoints is not null || actual.SourcePolicy is not null) problems.Add("morph invented policy");
            if (!Clock(actual.Clock, binding.Header)) problems.Add("morph clock words");
        }
        Provenance(clip, profile, problems); return problems;
    }

    /// <summary>Compares the controller and track maps without accepting count-only source identity.</summary>
    private static void Provenance(SceneAnimation clip, Profile profile, List<string> problems)
    {
        var extras = clip.ExtrasJson is null ? null : JsonNode.Parse(clip.ExtrasJson)?["bmt.nif.animation.clip"];
        if (extras?["controllers"] is not JsonArray controllers || extras["morphTracks"] is not JsonArray tracks)
        { problems.Add("morph provenance membership"); return; }
        if (!controllers.Select(static r => Int(r!["block"])).SequenceEqual(controllers.Select(static r => Int(r!["block"])).Order()))
            problems.Add("morph controller provenance");
        var morpherRows = controllers.Where(static r => Text(r!["kind"]) == "morpher").ToArray();
        if (morpherRows.Length != profile.Bindings.Count || tracks.Count != profile.Bindings.Sum(static b => b.Vector ? 1 : b.Slots.Count))
        { problems.Add("morph provenance membership"); return; }
        var index = 0;
        for (var i = 0; i < profile.Bindings.Count; i++)
        {
            var b = profile.Bindings[i]; var row = morpherRows[i]!; var h = b.Header;
            if (Int(row["block"]) != b.Controller || Int(row["interpolatorRef"]) != -1 || Int(row["targetRef"]) != b.Shape ||
                Int(row["flags"]) != Int(h["flags"]) || new[] { "frequencyBits", "phaseBits", "startTimeBits", "stopTimeBits" }.Any(n => U(row[n]) != U(h[n])))
                problems.Add("morph controller provenance");
            foreach (var slot in b.Vector ? b.Slots.Take(1) : b.Slots)
            {
                var track = tracks[index++]!;
                if (Int(track["controller"]) != b.Controller || Int(track["node"]) != b.Node || Text(track["form"]) != (b.Vector ? "vector" : "target"))
                    problems.Add("morph track provenance");
                if (b.Vector)
                {
                    if (track["slots"] is not JsonArray { Count: 1 } slots || Int(slots[0]!["morph"]) != slot.Morph ||
                        Int(slots[0]!["interpolator"]) != slot.Interpolator || track["target"] is not null || track["interpolator"] is not null || track["morph"] is not null)
                        problems.Add("morph track provenance");
                }
                else if (Int(track["morph"]) != slot.Morph || Int(track["target"]) != slot.Morph - 1 ||
                    Int(track["interpolator"]) != slot.Interpolator || track["slots"] is not null) problems.Add("morph track provenance");
            }
        }
    }

    /// <summary>Requires pristine qualification before same-count numeric, identity, representation and provenance mutations.</summary>
    internal static void AssertControls(SceneAnimation clip, JsonObject expected, IReadOnlyList<int> placements)
    {
        var profile = Derive(expected, placements); Assert.Empty(Compare(clip, profile));
        Reject(Change(clip, targets: [], vectors: []), profile, "morph membership/representation");
        if (clip.MorphTargetTracks.Count > 0)
        {
            var first = clip.MorphTargetTracks[0]; var changed = clip.MorphTargetTracks.ToArray();
            changed[0] = new SceneMorphTargetTrack(first.NodeIndex, first.TargetIndex + 1, first.Weight, first.Clock);
            Reject(Change(clip, targets: changed), profile, "morph target identity");
            var keyed = Array.FindIndex(changed, static t => t.Weight.State == SceneAnimationChannelState.Keyed);
            var constant = Array.FindIndex(changed, static t => t.Weight.State == SceneAnimationChannelState.Constant);
            Assert.True(keyed >= 0 && constant >= 0);
            foreach (var mode in new[] { "value", "time", "tangent-sign", "fallback", "clock", "interpolation" })
            {
                changed = clip.MorphTargetTracks.ToArray(); var t = changed[keyed]; var c = t.Weight;
                var values = c.Values.ToArray(); var times = c.Times.ToArray();
                if (mode == "value") values[1] = float.BitIncrement(values[1]);
                if (mode == "time") times[^1] = float.BitIncrement(times[^1]);
                if (mode == "tangent-sign") values[0] = 0f;
                var curve = new SceneCurve(1, times, values, mode == "interpolation" ? SceneInterpolation.CubicSpline : c.Interpolation,
                    c.State, mode == "fallback" ? [0f] : c.StaticValue);
                changed[keyed] = new SceneMorphTargetTrack(t.NodeIndex, t.TargetIndex, curve, mode == "clock" ? Phase(t.Clock!) : t.Clock);
                Reject(Change(clip, targets: changed), profile, mode == "clock" ? "morph clock words" : "morph curve words/state/fallback");
            }
            changed = clip.MorphTargetTracks.ToArray(); var zero = changed[constant];
            changed[constant] = new SceneMorphTargetTrack(zero.NodeIndex, zero.TargetIndex,
                new SceneCurve(1, [], [], state: SceneAnimationChannelState.Constant, staticValue: [BitConverter.UInt32BitsToSingle(0x80000000)]), zero.Clock);
            Reject(Change(clip, targets: changed), profile, "morph curve words/state/fallback");
            changed = clip.MorphTargetTracks.ToArray(); (changed[0], changed[^1]) = (changed[^1], changed[0]);
            Reject(Change(clip, targets: changed), profile, "morph target identity");
        }
        else
        {
            var vector = Assert.Single(clip.MorphTracks);
            foreach (var mode in new[] { "value", "time", "tangent-sign", "clock", "target", "interpolation" })
            {
                var values = vector.Weights.ToArray(); var times = vector.Times.ToArray();
                if (mode == "value") values[1] = float.BitIncrement(values[1]);
                if (mode == "time") times[^1] = float.BitIncrement(times[^1]);
                if (mode == "tangent-sign") values[0] = 0f;
                var changed = new SceneMorphTrack(vector.NodeIndex + (mode == "target" ? 1 : 0), 1, times, values,
                    mode == "interpolation" ? SceneInterpolation.CubicSpline : vector.Interpolation,
                    mode == "clock" ? Phase(vector.Clock!) : vector.Clock);
                Reject(Change(clip, vectors: [changed]), profile, mode == "target" ? "morph target identity" : mode == "clock" ? "morph clock words" : "morph curve words/state/fallback");
            }
            var invented = new SceneMorphTargetTrack(vector.NodeIndex, 0,
                new SceneCurve(1, vector.Times, vector.Weights, SceneInterpolation.Hermite, staticValue: [0f]), vector.Clock);
            Reject(Change(clip, targets: [invented], vectors: []), profile, "morph membership/representation");
        }
        if (profile.Bindings.Count > 1)
        {
            var changed = clip.MorphTargetTracks.ToArray(); var last = changed[^1];
            Assert.NotEqual(BitConverter.SingleToUInt32Bits(last.Clock!.StopSeconds),
                BitConverter.SingleToUInt32Bits(changed[0].Clock!.StopSeconds));
            changed[^1] = new SceneMorphTargetTrack(last.NodeIndex, last.TargetIndex, last.Weight, changed[0].Clock);
            Reject(Change(clip, targets: changed), profile, "morph clock words");
        }
        foreach (var mode in new[] { "controller", "track", "slot" })
        {
            var extras = JsonNode.Parse(clip.ExtrasJson!)!; var map = extras["bmt.nif.animation.clip"]!;
            if (mode == "controller") map["controllers"]!.AsArray().First(static n => Text(n!["kind"]) == "morpher")!["stopTimeBits"] = 0U;
            else if (mode == "track") map["morphTracks"]![0]!["controller"] = 0;
            else if (profile.Bindings[0].Vector) map["morphTracks"]![0]!["slots"]![0]!["interpolator"] = 0;
            else map["morphTracks"]![0]!["interpolator"] = 0;
            Reject(Change(clip, extras: extras.ToJsonString()), profile, mode == "controller" ? "morph controller provenance" : "morph track provenance");
        }
        SourceControls(expected, placements, profile);
    }

    /// <summary>Field-versus-byte controls forbid invented stored zeros, changed names, tail words and substituted references.</summary>
    private static void SourceControls(JsonObject expected, IReadOnlyList<int> placements, Profile profile)
    {
        var binding = profile.Bindings[0];
        foreach (var mode in new[] { "weight", "name", "tail", "slot", "pose", "keys" })
        {
            var altered = (JsonObject)expected.DeepClone(); var fields = altered["sourceFields"]!;
            var controller = fields[Key(binding.Controller)]!;
            if (mode == "weight") controller["fields"]!["interpolators"]![1]!["weightBits"] = 0U;
            else if (mode == "name") fields[Key(Int(binding.Header["data"]))]!["fields"]!["payload"]!["morphs"]![1]!["name"] = binding.Slots[0].Name + "#";
            else if (mode == "tail")
            {
                var raw = Convert.FromHexString(Text(controller["sourceHex"])); raw[^1] = 1; controller["sourceHex"] = Convert.ToHexStringLower(raw);
            }
            else if (mode == "slot") controller["fields"]!["interpolators"]![1]!["interpolator"] = binding.Slots[0].Interpolator + 1;
            else if (mode == "pose") fields[Key(binding.Slots[0].Interpolator)]!["fields"]!["valueBits"] = 0x80000000U;
            else
            {
                var keyed = binding.Slots.Single(static s => s.Data >= 0);
                fields[Key(keyed.Data)]!["fields"]!["payload"]!["keys"]![0]!["forwardBits"] = 0U;
            }
            Assert.Throws<InvalidDataException>(() => Derive(altered, placements));
        }
    }

    /// <summary>Retains every unrelated animation channel while replacing one tested morph domain.</summary>
    private static SceneAnimation Change(SceneAnimation s, IEnumerable<SceneMorphTargetTrack>? targets = null,
        IEnumerable<SceneMorphTrack>? vectors = null, string? extras = null) => new(s.Name, vectors ?? s.MorphTracks,
        extras ?? s.ExtrasJson, s.TransformTracks, s.MatrixTracks, s.DurationSeconds, s.TransformBases, s.Clock, s.Timing,
        s.Events, s.SourcePolicy, s.EulerRotationTracks, s.PropertyTracks, targets ?? s.MorphTargetTracks);

    /// <summary>A negative control must reach its intended comparison category after pristine qualification.</summary>
    private static void Reject(SceneAnimation changed, Profile expected, string category) => Assert.Contains(category, Compare(changed, expected));

    /// <summary>Changes only the phase of an explicitly stored controller clock.</summary>
    private static SceneAnimationClock Phase(SceneAnimationClock c) => new(c.Frequency, c.PhaseSeconds + 1, c.StartSeconds, c.StopSeconds, c.Cycle);

    /// <summary>Compares clocks in the source float-bit domain without rebasing or normalization.</summary>
    private static bool Clock(SceneAnimationClock? c, JsonNode h) => c is { Cycle: SceneAnimationCycle.Clamp } &&
        BitConverter.SingleToUInt32Bits(c.Frequency) == U(h["frequencyBits"]) && BitConverter.SingleToUInt32Bits(c.PhaseSeconds) == U(h["phaseBits"]) &&
        BitConverter.SingleToUInt32Bits(c.StartSeconds) == U(h["startTimeBits"]) && BitConverter.SingleToUInt32Bits(c.StopSeconds) == U(h["stopTimeBits"]);

    /// <summary>Compares present buffers by exact words and preserves null as a distinct source state.</summary>
    private static bool Equal(IReadOnlyList<float>? actual, uint[]? expected) => expected is null ? actual is null :
        actual is not null && actual.Select(BitConverter.SingleToUInt32Bits).SequenceEqual(expected);

    /// <summary>Reads one independently bounded original little-endian word.</summary>
    private static uint Word(byte[] bytes, int offset)
    { Require(offset >= 0 && offset <= bytes.Length - 4, "retained byte extent"); return BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4)); }

    /// <summary>Rejects unqualified input before it can act as an expected-value oracle.</summary>
    private static void Require(bool condition, string detail)
    { if (!condition) throw new InvalidDataException("Legacy morph source: " + detail); }

    /// <summary>Reads an original numeric JSON field.</summary>
    private static int Int(JsonNode? n) => n!.GetValue<int>();
    /// <summary>Reads an original float word without conversion.</summary>
    private static uint U(JsonNode? n) => n!.GetValue<uint>();
    /// <summary>Reads a retained text field.</summary>
    private static string Text(JsonNode? n) => n!.GetValue<string>();
    /// <summary>Formats a source block identity without locale-dependent digits.</summary>
    private static string Key(int n) => n.ToString(CultureInfo.InvariantCulture);
}
