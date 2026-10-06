using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Source declarations and owning closure for one pinned Ghost; output reports are never authority.</summary>
internal static class Cut2NifK1GhostSource
{
    internal sealed record Shape(int Block, int Data, int Material, int Morph, int Node, int[] Indices, int[] Dropped);
    internal sealed record Source(JsonObject Fields, List<int> Placements, IReadOnlyList<Shape> Shapes,
        IReadOnlyList<int> Transforms, IReadOnlyList<int> Properties,
        IReadOnlyDictionary<string, string?> Reasons, IReadOnlyDictionary<string, SceneElementRef> NativeTargets);
    internal static readonly int[] MaterialBlocks = [94, 701, 735];
    internal static readonly int[] TextureProperties = [91, 699, 733];
    internal static readonly int[] TextureBlocks = [92, 700, 734];
    internal static readonly int[] HiddenBlocks = [718, 726];
    internal static readonly int[] NativeMorphBlocks = [691, 693, 694, 695, 696, 697, 698, 728, 730, 731, 732];

    public static Source Derive(JsonObject expectation)
    {
        var fields = expectation["sourceFields"]!.AsObject();
        var errors = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, errors);
        if (Text(expectation["sha256"]) != Cut2NifK1GhostExpectations.Sha256 ||
            Text(expectation["key"]) != "20.0.0.4/uv11/bs11/LE" ||
            Int(expectation["header"]!["blockCount"]) != 752 || fields.Count != 752 ||
            order.Count != 129 || order.Distinct().Count() != 129 || errors.Count != 0)
            throw new InvalidDataException("Unqualified Ghost identity/census/unique placement.");
        RequireOwnership(expectation, fields);
        var hidden = order.Where(b => (Int(fields[Key(b)]!["fields"]!["flags"]) & 1) != 0).Order().ToArray();
        if (!hidden.SequenceEqual(HiddenBlocks)) throw new InvalidDataException("Unqualified hidden membership.");
        var shapes = new List<Shape>();
        var typed = new HashSet<int>(order.Where(b => Text(fields[Key(b)]!["fields"]!["type"]) == "NiNode"));
        var shapeBlocks = new[] { 88, 208, 246, 296, 418, 456, 503, 565, 614, 688, 726 };
        if (!order.Where(b => Text(fields[Key(b)]!["fields"]!["type"]) == "NiTriShape").SequenceEqual(shapeBlocks))
            throw new InvalidDataException("Unqualified drawable membership/order.");
        foreach (var block in shapeBlocks)
        {
            var shape = fields[Key(block)]!["fields"]!;
            var dataBlock = Int(shape["data"]); var data = fields[Key(dataBlock)]!["fields"]!;
            var material = block == 688 ? 1 : block == 726 ? 2 : 0;
            var expectedProperties = new[] { MaterialBlocks[material], TextureProperties[material], 93 }.Order();
            if (Int(shape["skinInstance"]) != -1 ||
                !shape["properties"]!.AsArray().Select(static n => Int(n)).Order().SequenceEqual(expectedProperties) ||
                Text(data["type"]) != "NiTriShapeData" || Int(data["hasVertices"]) != 1 ||
                Int(data["hasNormals"]) != 1 || Int(data["hasVertexColors"]) != 0 || Int(data["uvSets"]) != 1 ||
                data["hasTangents"]!.GetValue<bool>() || Int(data["additionalData"]) != -1 || Int(data["hasTriangles"]) != 1)
                throw new InvalidDataException("Unqualified drawable/material/attribute domain.");
            var vertices = Int(data["numVertices"]); var payload = data["payload"]!;
            foreach (var (name, width) in new[] { ("positionsBits", 3), ("normalsBits", 3), ("uvBits", 2) })
                Finite(Words(payload[name]), vertices * width);
            var triangles = payload["triangles"]!.AsArray();
            if (triangles.Count != Int(data["numTriangles"]) * 3 || Int(data["numTrianglePoints"]) != triangles.Count)
                throw new InvalidDataException("Unqualified original triangle extent.");
            var indices = new List<int>(); var dropped = new List<int>();
            for (var triangle = 0; triangle < triangles.Count / 3; triangle++)
            {
                var values = triangles.Skip(triangle * 3).Take(3).Select(static n => Int(n)).ToArray();
                if (values.Length != 3 || values.Any(v => v < 0 || v >= vertices))
                    throw new InvalidDataException("Source triangle outside its vertex domain.");
                if (values.Distinct().Count() != 3) dropped.Add(triangle); else indices.AddRange(values);
            }
            var morph = block == 688 ? 692 : block == 726 ? 729 : -1;
            if (morph >= 0)
            {
                var md = fields[Key(morph)]!["fields"]!;
                var frames = md["payload"]!["morphs"]!.AsArray();
                var names = morph == 692 ? new[] { "Base", "Bip01 ectoplasm01", "Bip01 ectoplasm04", "Bip01 ectoplasm03" }
                    : new[] { "Base", "Shrunk" };
                if (Int(md["relativeTargets"]) != 1 || Int(md["numVertices"]) != vertices ||
                    Int(md["numMorphs"]) != names.Length || frames.Count != names.Length ||
                    !frames.Select(static f => Text(f!["name"])).SequenceEqual(names) ||
                    !Words(frames[0]!["vectorsBits"]).SequenceEqual(Words(payload["positionsBits"])))
                    throw new InvalidDataException("Unqualified relative morph/base domain.");
                foreach (var frame in frames) Finite(Words(frame!["vectorsBits"]), vertices * 3);
                var morpher = fields[Key(morph - 1)]!["fields"]!;
                if (Int(morpher["target"]) != block || Int(morpher["data"]) != morph ||
                    Int(morpher["numUnknownInts"]) != frames.Count ||
                    !morpher["interpolators"]!.AsArray().Select(static slot => Int(slot!["interpolator"]))
                        .SequenceEqual(morph == 692 ? new[] { 693, 695, 696, 697 } : new[] { 730, 732 }))
                    throw new InvalidDataException("Unqualified legacy morpher slots.");
                typed.Add(morph);
            }
            typed.Add(block); typed.Add(dataBlock);
            shapes.Add(new Shape(block, dataBlock, material, morph, order.IndexOf(block), indices.ToArray(), dropped.ToArray()));
        }
        foreach (var block in MaterialBlocks.Concat(TextureProperties).Concat(TextureBlocks).Append(93)) typed.Add(block);
        for (var i = 0; i < 3; i++)
        {
            var prop = fields[Key(TextureProperties[i])]!["fields"]!; var map = prop["maps"]!["base"]!;
            if (Int(prop["applyModeValue"]) != 2 || prop["maps"]!.AsObject().Count != 1 || prop["shaderMaps"]!.AsArray().Count != 0 ||
                Int(map["source"]) != TextureBlocks[i] || Int(map["clampModeValue"]) != 3 || Int(map["filterModeValue"]) != 2 ||
                Int(map["textureIndex"]) != 0 || Int(map["hasTransform"]) != 0)
                throw new InvalidDataException("Unqualified source texture equation or binding.");
        }
        if (Int(fields["93"]!["fields"]!["flags"]) != 4845 || Int(fields["93"]!["fields"]!["threshold"]) != 0)
            throw new InvalidDataException("Unqualified authored alpha state.");
        var transforms = new List<int>(); var properties = new List<int>(); var particles = new HashSet<int>();
        foreach (var (key, value) in fields.OrderBy(static p => int.Parse(p.Key, CultureInfo.InvariantCulture)))
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture); var row = value!["fields"]!; var type = Text(row["type"]);
            if (type.StartsWith("NiPSys", StringComparison.Ordinal) && row.AsObject().ContainsKey("nextController"))
                foreach (var link in new[] { "interpolator", "visibilityInterpolator" })
                    if (row[link] is { } reference) AddInterpolator(fields, Int(reference), particles);
            if (type is not ("NiTransformController" or "NiVisController" or "NiAlphaController")) continue;
            if (Int(row["flags"]) != 12 || U(row["frequencyBits"]) != 0x3f800000 || U(row["phaseBits"]) != 0)
                throw new InvalidDataException("Unqualified active free-running Clamp controller.");
            var interpolator = Int(row["interpolator"]);
            if (interpolator == -1)
            {
                if (type != "NiTransformController" || U(row["startTimeBits"]) != 0x7f7fffff || U(row["stopTimeBits"]) != 0xff7fffff)
                    throw new InvalidDataException("Unqualified null controller clock.");
                continue;
            }
            var start = BitConverter.UInt32BitsToSingle(U(row["startTimeBits"]));
            var stop = BitConverter.UInt32BitsToSingle(U(row["stopTimeBits"]));
            if (!float.IsFinite(start) || !float.IsFinite(stop) || stop < start)
                throw new InvalidDataException("Unqualified finite source clock.");
            var pose = fields[Key(interpolator)]!["fields"]!; var data = Int(pose["data"]);
            if (type == "NiTransformController")
            {
                if (order.IndexOf(Int(row["target"])) < 0 || Text(pose["type"]) != "NiTransformInterpolator" ||
                    (block == 36 ? data != 38 : data != -1)) throw new InvalidDataException("Unqualified transform binding/data.");
                transforms.Add(block);
            }
            else
            {
                if (type == "NiVisController")
                {
                    if (order.IndexOf(Int(row["target"])) < 0 || Text(pose["type"]) != "NiBoolInterpolator" || Int(pose["value"]) is not (0 or 1) ||
                        Int(fields[Key(data)]!["fields"]!["payload"]!["keyType"]) != 5)
                        throw new InvalidDataException("Unqualified visibility binding/curve.");
                }
                else if (block is not (702 or 736) || Int(row["target"]) != (block == 702 ? 701 : 735) ||
                         Text(pose["type"]) != "NiFloatInterpolator" || data != (block == 702 ? 704 : 738))
                    throw new InvalidDataException("Unqualified alpha property binding/curve.");
                properties.Add(block);
            }
            typed.Add(block); AddInterpolator(fields, interpolator, typed);
        }
        if (transforms.Count != 60 || properties.Count != 13 || typed.Count != 302)
            throw new InvalidDataException("Ghost typed membership changed.");
        var morphs = Cut2NifK1LegacyMorphExpectations.Derive(expectation, order);
        if (typed.Overlaps(morphs.BaseBlocks) || typed.Overlaps(morphs.Typed)) throw new InvalidDataException("Morph closure overlaps previously typed domains.");
        typed.UnionWith(morphs.Typed);
        var reasons = new Dictionary<string, string?>(StringComparer.Ordinal);
        var targets = new Dictionary<string, SceneElementRef>(StringComparer.Ordinal);
        foreach (var (key, value) in fields)
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture); var type = Text(value!["fields"]!["type"]);
            var reason = typed.Contains(block) ? null : morphs.BaseBlocks.Contains(block) ? Cut2NifK1LegacyMorphExpectations.BaseReason : particles.Contains(block) ? "particles" : type switch
            {
                "NiParticleSystem" => "particles: no typed vocabulary",
                "NiTransformController" => "no interpolator: no curve",
                "NiGeomMorpherController" => "morpher controller did not read exactly",
                "NiBSBoneLODController" => "runtime bone LOD",
                "NiFloatInterpolator" or "NiFloatData" or "NiColorData" => "material/texture property track not reached by any clip",
                "NiSourceTexture" => "unreferenced by reachable geometry: no typed material binds this texture",
                "NiMaterialProperty" or "NiTexturingProperty" or "NiAlphaProperty" or "NiVertexColorProperty" or "NiZBufferProperty" =>
                    "unreferenced by reachable geometry: no drawable placed geometry inherits this property",
                "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                "BSParentVelocityModifier" => "particles",
                _ when type.StartsWith("NiPSys", StringComparison.Ordinal) => "particles",
                _ when type.StartsWith("bhk", StringComparison.Ordinal) => "Havok (later-cut 2)",
                _ => throw new InvalidDataException("Unqualified Ghost source family " + key + " " + type)
            };
            reasons.Add("block:" + key, reason); targets.Add(key, new SceneElementRef(SceneElementKind.Document));
        }
        for (var i = 0; i < order.Count; i++) targets[Key(order[i])] = new SceneElementRef(SceneElementKind.Node, i);
        for (var i = 0; i < shapes.Count; i++)
        {
            targets[Key(shapes[i].Data)] = new SceneElementRef(SceneElementKind.Mesh, i);
            if (shapes[i].Morph >= 0) targets[Key(shapes[i].Morph)] = new SceneElementRef(SceneElementKind.Mesh, i);
        }
        for (var i = 0; i < 3; i++)
        {
            targets[Key(MaterialBlocks[i])] = targets[Key(TextureProperties[i])] = new SceneElementRef(SceneElementKind.Material, i);
            targets[Key(TextureBlocks[i])] = new SceneElementRef(SceneElementKind.Image, i == 0 ? 0 : i + 1);
        }
        targets["93"] = new SceneElementRef(SceneElementKind.Material, 0);
        return new Source(fields, order, shapes, transforms, properties, reasons, targets);
    }

    private static void RequireOwnership(JsonObject expectation, JsonObject fields)
    {
        var reached = new HashSet<int>(); var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static n => Int(n)));
        while (pending.TryPop(out var block))
        {
            if (block == -1 || !reached.Add(block)) continue;
            var row = fields[Key(block)]?["fields"]?.AsObject() ?? throw new InvalidDataException("Owning link leaves source census.");
            var type = Text(row["type"]);
            string[] links = type switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiTriShape" => ["extraData", "controller", "properties", "collision", "data", "skinInstance"],
                "NiParticleSystem" => ["extraData", "controller", "properties", "collision", "data", "skinInstance", "modifiers"],
                "bhkCollisionObject" => ["body"], "bhkRigidBodyT" => ["shape", "constraints"],
                "NiPSysAgeDeathModifier" => ["spawnModifier"], "NiPSysColorModifier" => ["data"], "NiPSysData" => ["additionalData"],
                "NiMaterialProperty" or "NiAlphaProperty" or "NiZBufferProperty" or "NiVertexColorProperty" or
                    "NiTexturingProperty" or "NiSourceTexture" => ["extraData", "controller"],
                "NiFloatInterpolator" or "NiBoolInterpolator" or "NiBoolTimelineInterpolator" or "NiTransformInterpolator" => ["data"],
                _ => []
            };
            foreach (var link in links) Push(row[link], pending);
            foreach (var link in new[] { "nextController", "interpolator", "visibilityInterpolator" })
                if (row.ContainsKey(link)) Push(row[link], pending);
            if (type == "NiTexturingProperty") foreach (var (_, map) in row["maps"]!.AsObject()) Push(map!["source"], pending);
            if (type == "NiGeomMorpherController")
            { Push(row["data"], pending); foreach (var slot in row["interpolators"]!.AsArray()) Push(slot!["interpolator"], pending); }
            // Target, emitterMeshes and bone-LOD node references are Ptr, not owning Ref.
        }
        if (reached.Count != 752) throw new InvalidDataException("Incomplete source owning closure.");
        var owned = new HashSet<int>();
        foreach (var (key, value) in fields)
        {
            if (value!["fields"]!["controller"] is not { } first) continue;
            var controller = Int(first);
            while (controller != -1)
            {
                var row = fields[Key(controller)]!["fields"]!;
                if (!owned.Add(controller) || Int(row["target"]) != int.Parse(key, CultureInfo.InvariantCulture))
                    throw new InvalidDataException("Repeated controller or target differs from source owner.");
                controller = Int(row["nextController"]);
            }
        }
    }

    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (key, reason) in Derive(expectation).Reasons)
            if (!actual.Remove(key, out var row) || row.Reason != reason ||
                row.Kind != (reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly))
                problems.Add(key + ": classification or exact reason");
        problems.AddRange(actual.Keys.Select(static key => key + ": extra classification")); return problems;
    }
    private static void AddInterpolator(JsonObject fields, int block, HashSet<int> result)
    { if (block == -1) return; result.Add(block); var data = Int(fields[Key(block)]!["fields"]!["data"]); if (data != -1) result.Add(data); }
    private static void Push(JsonNode? value, Stack<int> pending)
    { if (value is JsonArray array) foreach (var child in array) pending.Push(Int(child)); else pending.Push(Int(value)); }
    internal static void Finite(uint[] values, int count)
    { if (values.Length != count || values.Any(static v => !float.IsFinite(BitConverter.UInt32BitsToSingle(v)))) throw new InvalidDataException("Incomplete/nonfinite source numeric domain."); }
    internal static uint[] Words(JsonNode? value) => value!.AsArray().Select(static n => U(n)).ToArray();
    internal static uint U(JsonNode? value) => value!.GetValue<uint>();
    internal static int Int(JsonNode? value) => value!.GetValue<int>();
    internal static string Text(JsonNode? value) => value!.GetValue<string>();
    internal static string Key(int value) => value.ToString(CultureInfo.InvariantCulture);
}
