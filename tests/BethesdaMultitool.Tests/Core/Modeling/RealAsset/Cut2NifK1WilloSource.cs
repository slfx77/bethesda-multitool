using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Source declarations and owning closure for one pinned Willo; output reports are never authority.</summary>
internal static class Cut2NifK1WilloSource
{
    internal sealed record Shape(int Block, int Data, int Material, int Morph, int Node, int[] Indices, int[] Dropped);
    internal sealed record Source(JsonObject Fields, List<int> Placements, IReadOnlyList<Shape> Shapes,
        IReadOnlyList<int> Transforms, IReadOnlyList<int> Properties,
        IReadOnlyDictionary<string, string?> Reasons, IReadOnlyDictionary<string, SceneElementRef> NativeTargets);
    internal static readonly int[] MaterialBlocks = [150, 274, 321];
    internal static readonly int[] TextureProperties = [152, 45, 323];
    internal static readonly int[] TextureBlocks = [153, 46, 324];
    internal static readonly int[] AlphaBlocks = [151, 275, 322];
    internal static readonly int[] EulerControllers = [60, 137, 159, 228];
    internal static readonly int[] HiddenBlocks = [];
    internal static readonly int[] NativeMorphBlocks = [144, 146, 147, 148, 149];

    public static Source Derive(JsonObject expectation)
    {
        var fields = expectation["sourceFields"]!.AsObject();
        var errors = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, errors);
        if (Text(expectation["sha256"]) != Cut2NifK1WilloExpectations.Sha256 ||
            Text(expectation["key"]) != "20.0.0.4/uv11/bs11/LE" ||
            Int(expectation["header"]!["blockCount"]) != 541 || fields.Count != 541 ||
            order.Count != 69 || order.Distinct().Count() != 69 || errors.Count != 0)
            throw new InvalidDataException("Unqualified Willo identity/census/unique placement.");
        RequireOwnership(expectation, fields);
        var hidden = order.Where(b => (Int(fields[Key(b)]!["fields"]!["flags"]) & 1) != 0).Order().ToArray();
        if (!hidden.SequenceEqual(HiddenBlocks)) throw new InvalidDataException("Unqualified hidden membership.");
        var shapes = new List<Shape>();
        var typed = new HashSet<int>(order.Where(b => Text(fields[Key(b)]!["fields"]!["type"]) == "NiNode"));
        var shapeBlocks = new[] { 141, 272, 319, 334, 337, 340, 343, 370, 381, 384, 387, 406, 417, 420, 447, 458, 461, 464, 467 };
        if (!order.Where(b => Text(fields[Key(b)]!["fields"]!["type"]) == "NiTriStrips").SequenceEqual(shapeBlocks))
            throw new InvalidDataException("Unqualified drawable membership/order.");
        foreach (var block in shapeBlocks)
        {
            var shape = fields[Key(block)]!["fields"]!;
            var dataBlock = Int(shape["data"]); var data = fields[Key(dataBlock)]!["fields"]!;
            var material = block == 141 ? 0 : block == 272 ? 1 : 2;
            var expectedProperties = new[] { MaterialBlocks[material], TextureProperties[material], AlphaBlocks[material] }.Order();
            if (Int(shape["skinInstance"]) != -1 ||
                !shape["properties"]!.AsArray().Select(static n => Int(n)).Order().SequenceEqual(expectedProperties) ||
                Text(data["type"]) != "NiTriStripsData" || Int(data["hasVertices"]) != 1 ||
                Int(data["hasNormals"]) != 1 || Int(data["hasVertexColors"]) != 0 || Int(data["uvSets"]) != 1 ||
                data["hasTangents"]!.GetValue<bool>() || Int(data["additionalData"]) != -1 || Int(data["hasPoints"]) != 1 || Int(data["numStrips"]) != 1)
                throw new InvalidDataException("Unqualified drawable/material/attribute domain.");
            var vertices = Int(data["numVertices"]); var payload = data["payload"]!;
            foreach (var (name, width) in new[] { ("positionsBits", 3), ("normalsBits", 3), ("uvBits", 2) })
                Finite(Words(payload[name]), vertices * width);
            var strips = payload["strips"]!.AsArray(); var lengths = payload["stripLengths"]!.AsArray();
            if (strips.Count != Int(data["numStrips"]) || lengths.Count != strips.Count)
                throw new InvalidDataException("Incomplete original strip extent.");
            var indices = new List<int>(); var dropped = new List<int>(); var ordinal = 0;
            for (var strip = 0; strip < strips.Count; strip++)
            {
                var points = strips[strip]!.AsArray().Select(static n => Int(n)).ToArray();
                if (points.Length != Int(lengths[strip]) || points.Any(v => v < 0 || v >= vertices))
                    throw new InvalidDataException("Source strip outside its vertex domain.");
                for (var window = 0; window < points.Length - 2; window++, ordinal++)
                {
                    var a = points[window]; var b = points[window + 1]; var c = points[window + 2];
                    if (a == b || a == c || b == c) dropped.Add(ordinal);
                    else indices.AddRange((window & 1) == 0 ? new[] { a, b, c } : new[] { a, c, b });
                }
            }
            if (ordinal != Int(data["numTriangles"])) throw new InvalidDataException("Original strip triangle count differs.");
            var morph = block == 141 ? 145 : -1;
            if (morph >= 0)
            {
                var md = fields[Key(morph)]!["fields"]!;
                var frames = md["payload"]!["morphs"]!.AsArray();
                var names = new[] { "Base", "AttackEmitterMorph" };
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
                        .SequenceEqual(new[] { 146, 148 }))
                    throw new InvalidDataException("Unqualified legacy morpher slots.");
                typed.Add(morph);
            }
            typed.Add(block); typed.Add(dataBlock);
            shapes.Add(new Shape(block, dataBlock, material, morph, order.IndexOf(block), indices.ToArray(), dropped.ToArray()));
        }
        foreach (var block in MaterialBlocks.Concat(TextureProperties).Concat(TextureBlocks).Concat(AlphaBlocks).Append(140)) typed.Add(block);
        for (var i = 0; i < 3; i++)
        {
            var prop = fields[Key(TextureProperties[i])]!["fields"]!; var map = prop["maps"]!["base"]!;
            if (Int(prop["applyModeValue"]) != 2 || prop["maps"]!.AsObject().Count != 1 || prop["shaderMaps"]!.AsArray().Count != 0 ||
                Int(map["source"]) != TextureBlocks[i] || Int(map["clampModeValue"]) != 3 || Int(map["filterModeValue"]) != 2 ||
                Int(map["textureIndex"]) != 0 || Int(map["hasTransform"]) != 0)
                throw new InvalidDataException("Unqualified source texture equation or binding.");
        }
        for (var material = 0; material < 3; material++)
            if (Int(fields[Key(AlphaBlocks[material])]!["fields"]!["flags"]) != new[] { 12291, 4131, 237 }[material] ||
                Int(fields[Key(AlphaBlocks[material])]!["fields"]!["threshold"]) != 0)
                throw new InvalidDataException("Unqualified authored alpha state.");
        var parents = new Dictionary<int, int>();
        foreach (var (key, value) in fields)
            if (value!["fields"]!["children"] is JsonArray children)
                foreach (var child in children) if (Int(child) >= 0) parents.Add(Int(child), int.Parse(key, CultureInfo.InvariantCulture));
        foreach (var shape in shapes)
        {
            var ancestors = new List<int>(); var block = shape.Block;
            while (parents.TryGetValue(block, out block))
                ancestors.AddRange(fields[Key(block)]!["fields"]!["properties"]!.AsArray().Select(static n => Int(n)));
            if (!ancestors.SequenceEqual(shape.Block == 141 ? new[] { 140 } : Array.Empty<int>()))
                throw new InvalidDataException("Unqualified inherited material/depth properties.");
        }
        var depth = fields["140"]!["fields"]!;
        if (Int(depth["flags"]) != 0 || Int(depth["function"]) != 3)
            throw new InvalidDataException("Unqualified inherited disabled depth state.");
        var transforms = new List<int>(); var properties = new List<int>(); var particles = new HashSet<int>();
        foreach (var (key, value) in fields.OrderBy(static p => int.Parse(p.Key, CultureInfo.InvariantCulture)))
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture); var row = value!["fields"]!; var type = Text(row["type"]);
            if (type.StartsWith("NiPSys", StringComparison.Ordinal) && row.AsObject().ContainsKey("nextController"))
                foreach (var link in new[] { "interpolator", "visibilityInterpolator" })
                    if (row[link] is { } reference) AddInterpolator(fields, Int(reference), particles);
            if (type is not ("NiTransformController" or "NiVisController")) continue;
            if (Int(row["flags"]) != (block is 60 or 159 or 228 ? 8 : 12) || U(row["frequencyBits"]) != 0x3f800000 || U(row["phaseBits"]) != 0)
                throw new InvalidDataException("Unqualified active free-running controller cycle.");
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
                    data != (block switch { 21 => 23, 60 => 62, 95 => 97, 101 => 103, 137 => 139, 159 => 161, 194 => 196, 228 => 230, 265 => -1, _ => -2 })) throw new InvalidDataException("Unqualified transform binding/data.");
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
                properties.Add(block);
            }
            typed.Add(block); AddInterpolator(fields, interpolator, typed);
        }
        if (transforms.Count != 9 || properties.Count != 5 || typed.Count != 134)
            throw new InvalidDataException("Willo typed membership changed.");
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
                _ => throw new InvalidDataException("Unqualified Willo source family " + key + " " + type)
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
            targets[Key(AlphaBlocks[i])] = new SceneElementRef(SceneElementKind.Material, i);
            targets[Key(TextureBlocks[i])] = new SceneElementRef(SceneElementKind.Image, i);
        }
        targets["140"] = new SceneElementRef(SceneElementKind.Material, 0);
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
                "NiTriStrips" => ["extraData", "controller", "properties", "collision", "data", "skinInstance"],
                "NiParticleSystem" => ["extraData", "controller", "properties", "collision", "data", "skinInstance", "modifiers"],
                "bhkBlendCollisionObject" => ["body"], "bhkRigidBody" => ["shape", "constraints"],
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
        if (reached.Count != 541) throw new InvalidDataException("Incomplete source owning closure.");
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
