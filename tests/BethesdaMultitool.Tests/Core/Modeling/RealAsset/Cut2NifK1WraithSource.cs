using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Independent obligations of one pinned legacy graph; particles stay native and original morph bytes remain retained.</summary>
internal static class Cut2NifK1WraithSource
{
    internal sealed record Source(JsonObject Fields, List<int> Placements, int MeshNode, int[] Triangles,
        IReadOnlyList<int> TransformControllers, IReadOnlyList<int> VisibilityControllers,
        IReadOnlyDictionary<string, string?> Reasons, IReadOnlyDictionary<string, SceneElementRef> NativeTargets);

    public static Source Derive(JsonObject expectation)
    {
        var fields = expectation["sourceFields"]!.AsObject();
        var errors = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, errors);
        if (Text(expectation["sha256"]) != Cut2NifK1WraithExpectations.Sha256 ||
            Int(expectation["header"]!["blockCount"]) != 421 || fields.Count != 421 ||
            order.Count != 94 || order.Distinct().Count() != 94 || errors.Count != 0)
            throw new InvalidDataException("Unqualified Wraith source identity, census or unique placement graph.");
        var reached = new HashSet<int>();
        var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static n => Int(n)));
        while (pending.TryPop(out var block))
        {
            if (block == -1 || !reached.Add(block)) continue;
            var row = fields[Key(block)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("Wraith owning link leaves the source census.");
            var type = Text(row["type"]);
            string[] links = type switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiTriStrips" => ["extraData", "controller", "properties", "collision", "data", "skinInstance"],
                "NiParticleSystem" => ["extraData", "controller", "properties", "collision", "data", "skinInstance", "modifiers"],
                "bhkCollisionObject" => ["body"],
                "bhkRigidBody" => ["shape", "constraints"],
                "NiPSysAgeDeathModifier" => ["spawnModifier"],
                "NiPSysColorModifier" => ["data"],
                "NiPSysData" => ["additionalData"],
                "NiMaterialProperty" or "NiAlphaProperty" or "NiZBufferProperty" or "NiVertexColorProperty" or
                    "NiTexturingProperty" or "NiSourceTexture" => ["extraData", "controller"],
                "NiFloatInterpolator" or "NiPoint3Interpolator" or "NiBoolInterpolator" or "NiTransformInterpolator" => ["data"],
                _ => []
            };
            foreach (var link in links) Push(row[link], pending);
            if (row.ContainsKey("nextController")) Push(row["nextController"], pending);
            if (row.ContainsKey("interpolator")) Push(row["interpolator"], pending);
            if (row.ContainsKey("visibilityInterpolator")) Push(row["visibilityInterpolator"], pending);
            if (type == "NiTexturingProperty")
                foreach (var (_, slot) in row["maps"]!.AsObject()) Push(slot!["source"], pending);
            if (type == "NiFlipController") Push(row["sources"], pending);
            if (type == "NiGeomMorpherController")
            {
                Push(row["data"], pending);
                foreach (var item in row["interpolators"]!.AsArray()) Push(item!["interpolator"], pending);
            }
            // Controller/modifier Target, emitterObject and bone-LOD node groups are pointers, not owning links.
        }
        if (reached.Count != 421) throw new InvalidDataException("Incomplete Wraith source owning closure.");
        var owners = new Dictionary<int, int>();
        foreach (var (key, value) in fields)
        {
            var row = value!["fields"]!.AsObject();
            if (row["controller"] is not { } first) continue;
            var controller = Int(first);
            while (controller != -1)
            {
                if (!owners.TryAdd(controller, int.Parse(key, CultureInfo.InvariantCulture)))
                    throw new InvalidDataException("Repeated/cyclic controller owning chain.");
                var member = fields[Key(controller)]?["fields"] ?? throw new InvalidDataException("Missing owned controller.");
                if (Int(member["target"]) != int.Parse(key, CultureInfo.InvariantCulture))
                    throw new InvalidDataException("Controller target does not match its independently owning object.");
                controller = Int(member["nextController"]);
            }
        }
        foreach (var block in order)
            if ((Int(fields[Key(block)]!["fields"]!["flags"]) & 1) != 0)
                throw new InvalidDataException("An unqualified hidden layer cannot be omitted from this profile.");

        var shape = fields["393"]!["fields"]!;
        var data = fields["409"]!["fields"]!;
        var morph = fields["396"]!["fields"]!;
        if (Text(shape["type"]) != "NiTriStrips" || Int(shape["data"]) != 409 || Int(shape["skinInstance"]) != -1 ||
            !shape["properties"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { 407, 406, 405 }) ||
            Text(data["type"]) != "NiTriStripsData" || Int(data["numVertices"]) != 278 ||
            Int(data["hasVertices"]) != 1 || Int(data["hasNormals"]) != 1 || Int(data["hasVertexColors"]) != 0 ||
            Int(data["uvSets"]) != 1 || data["hasTangents"]!.GetValue<bool>() || Int(data["additionalData"]) != -1 ||
            Int(data["numStrips"]) != 1 || Int(data["numTriangles"]) != 753 || order.IndexOf(393) < 0)
            throw new InvalidDataException("Unqualified Wraith drawable/attribute/material domain.");
        foreach (var (name, width) in new[] { ("positionsBits", 3), ("normalsBits", 3), ("uvBits", 2) })
            RequireFinite(Words(data["payload"]![name]), 278 * width);
        var strips = data["payload"]!["strips"]!.AsArray();
        if (strips.Count != 1 || Int(data["payload"]!["stripLengths"]![0]) != 755 || strips[0]!.AsArray().Count != 755)
            throw new InvalidDataException("Unqualified source strip extent.");
        var points = strips[0]!.AsArray().Select(static n => Int(n)).ToArray();
        if (points.Any(static p => p is < 0 or >= 278)) throw new InvalidDataException("Source strip index outside vertex domain.");
        var triangles = new List<int>();
        for (var i = 2; i < points.Length; i++)
        {
            var a = points[i - 2]; var b = points[i - 1]; var c = points[i];
            if (a == b || a == c || b == c) continue;
            if ((i & 1) != 0) (b, c) = (c, b);
            triangles.AddRange([a, b, c]);
        }
        if (triangles.Count != 459 * 3 || Int(morph["relativeTargets"]) != 1 || Int(morph["numMorphs"]) != 6 ||
            Int(morph["numVertices"]) != 278 || morph["payload"]!["morphs"]!.AsArray().Count != 6)
            throw new InvalidDataException("Unqualified Wraith strip or relative-morph domain.");
        var names = new[] { "Base", "Cloak07", "Cloak08", "Cloak09", "Cloak10", "Cloak01" };
        for (var frame = 0; frame < 6; frame++)
        {
            var value = morph["payload"]!["morphs"]![frame]!;
            if (Text(value["name"]) != names[frame]) throw new InvalidDataException("Source morph name/order changed.");
            RequireFinite(Words(value["vectorsBits"]), 278 * 3);
        }
        if (!Words(morph["payload"]!["morphs"]![0]!["vectorsBits"]).SequenceEqual(Words(data["payload"]!["positionsBits"])))
            throw new InvalidDataException("Morph 0 differs from geometry; this candidate cannot assert an equivalent base.");
        var morpher = fields["395"]!["fields"]!;
        if (Int(fields["394"]!["fields"]!["nextController"]) != 395 || Int(morpher["target"]) != 393 ||
            Int(morpher["data"]) != 396 || Int(morpher["flags"]) != 12 || Int(morpher["numUnknownInts"]) != 6 ||
            !morpher["interpolators"]!.AsArray().Select(static n => Int(n!["interpolator"]))
                .SequenceEqual(new[] { 397, 399, 400, 401, 402, 403 }))
            throw new InvalidDataException("Legacy morpher relationship or representation changed.");
        var map = fields["407"]!["fields"]!["maps"]!["base"]!;
        if (Int(map["source"]) != 408 || Int(map["clampModeValue"]) != 3 || Int(map["filterModeValue"]) != 2 ||
            Int(map["textureIndex"]) != 0 || Int(map["hasTransform"]) != 0 ||
            Int(fields["407"]!["fields"]!["applyModeValue"]) != 2 || fields["407"]!["fields"]!["maps"]!.AsObject().Count != 1 ||
            fields["407"]!["fields"]!["shaderMaps"]!.AsArray().Count != 0 || Int(fields["406"]!["fields"]!["flags"]) != 4845 ||
            Int(fields["406"]!["fields"]!["threshold"]) != 0 ||
            Text(fields["408"]!["fields"]!["fileName"]) != @"textures\creatures\wraith\Wraith.dds")
            throw new InvalidDataException("Unqualified source material, alpha state or texture binding.");

        var typed = new HashSet<int>(order.Where(block => Text(fields[Key(block)]!["fields"]!["type"]) == "NiNode"))
            { 393, 409, 396, 405, 406, 407, 408 };
        var transforms = new List<int>();
        var visibility = new List<int>();
        var particleOnly = new HashSet<int>();
        var unfedProperty = new HashSet<int>();
        foreach (var (key, value) in fields.OrderBy(static p => int.Parse(p.Key, CultureInfo.InvariantCulture)))
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var row = value!["fields"]!;
            var type = Text(row["type"]);
            if (type.StartsWith("NiPSys", StringComparison.Ordinal) && row.AsObject().ContainsKey("nextController"))
                foreach (var link in new[] { "interpolator", "visibilityInterpolator" })
                    if (row[link] is { } item) AddInterpolator(fields, Int(item), particleOnly);
            if (type == "NiMaterialColorController")
            {
                if (block is not (86 or 119) || Int(row["target"]) is not (85 or 118))
                    throw new InvalidDataException("Unreviewed property target.");
                unfedProperty.Add(block); AddInterpolator(fields, Int(row["interpolator"]), unfedProperty);
            }
            if (type == "NiTransformController")
            {
                var interpolator = Int(row["interpolator"]);
                if (Int(row["flags"]) != 12 || U(row["frequencyBits"]) != 0x3f800000 || U(row["phaseBits"]) != 0 ||
                    order.IndexOf(Int(row["target"])) < 0)
                    throw new InvalidDataException("Unqualified source transform controller/target.");
                if (interpolator == -1)
                {
                    if (U(row["startTimeBits"]) != 0x7f7fffff || U(row["stopTimeBits"]) != 0xff7fffff)
                        throw new InvalidDataException("Null transform controller has an unreviewed clock.");
                    continue;
                }
                var pose = fields[Key(interpolator)]!["fields"]!;
                if (Text(pose["type"]) != "NiTransformInterpolator" || Int(pose["data"]) != -1 ||
                    U(row["startTimeBits"]) != 0 || U(row["stopTimeBits"]) != 1082829483U)
                    throw new InvalidDataException("Unqualified constant transform or finite source clock.");
                transforms.Add(block); typed.Add(block); typed.Add(interpolator);
            }
            if (type == "NiVisController")
            {
                if (block is not (53 or 63 or 384 or 413) || Int(row["flags"]) != 12 ||
                    U(row["frequencyBits"]) != 0x3f800000 || U(row["phaseBits"]) != 0 || order.IndexOf(Int(row["target"])) < 0)
                    throw new InvalidDataException("Unqualified visibility controller/clock/target.");
                var interpolator = Int(row["interpolator"]);
                var pose = fields[Key(interpolator)]!["fields"]!;
                var keys = fields[Key(Int(pose["data"]))]!["fields"]!["payload"]!;
                if (Text(pose["type"]) != "NiBoolInterpolator" || Int(pose["value"]) != 1 || Int(keys["keyType"]) != 5 ||
                    keys["keys"]!.AsArray().Any(static k => Int(k!["value"]) is not (0 or 1)))
                    throw new InvalidDataException("Unqualified binary CONST visibility source.");
                visibility.Add(block); typed.Add(block); AddInterpolator(fields, interpolator, typed);
            }
        }
        if (transforms.Count != 60 || visibility.Count != 4 || typed.Count != 230)
            throw new InvalidDataException("Wraith typed source membership changed.");
        // No family-wide grant: only independently reached supported target slots join the existing typed set.
        var morphs = Cut2NifK1LegacyMorphExpectations.Derive(expectation, order);
        if (typed.Overlaps(morphs.BaseBlocks) || typed.Overlaps(morphs.Typed)) throw new InvalidDataException("Morph closure overlaps previously typed domains.");
        typed.UnionWith(morphs.Typed);
        var reasons = new Dictionary<string, string?>(StringComparer.Ordinal);
        var targets = new Dictionary<string, SceneElementRef>(StringComparer.Ordinal);
        foreach (var (key, value) in fields)
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var type = Text(value!["fields"]!["type"]);
            var reason = typed.Contains(block) ? null : morphs.BaseBlocks.Contains(block) ? Cut2NifK1LegacyMorphExpectations.BaseReason : particleOnly.Contains(block) ? "particles" :
                unfedProperty.Contains(block) ? "property block feeds no document material" : type switch
                {
                    "NiParticleSystem" => "particles: no typed vocabulary",
                    "NiTransformController" => "no interpolator: no curve",
                    "NiGeomMorpherController" => "morpher controller did not read exactly",
                    "NiBSBoneLODController" => "runtime bone LOD",
                    "NiFloatInterpolator" or "NiFloatData" or "NiColorData" or "NiFlipController" =>
                        "material/texture property track not reached by any clip",
                    "NiSourceTexture" => "unreferenced by reachable geometry: no typed material binds this texture",
                    "NiMaterialProperty" or "NiTexturingProperty" or "NiAlphaProperty" or "NiVertexColorProperty" or
                        "NiZBufferProperty" => "unreferenced by reachable geometry: no drawable placed geometry inherits this property",
                    "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                    _ when type.StartsWith("bhk", StringComparison.Ordinal) => "Havok (later-cut 2)",
                    _ when type.StartsWith("NiPSys", StringComparison.Ordinal) => "particles",
                    _ => throw new InvalidDataException("Unqualified Wraith source family: " + key + " " + type)
                };
            reasons.Add("block:" + key, reason);
            targets.Add(key, new SceneElementRef(SceneElementKind.Document));
        }
        for (var node = 0; node < order.Count; node++) targets[Key(order[node])] = new SceneElementRef(SceneElementKind.Node, node);
        targets["409"] = targets["396"] = new SceneElementRef(SceneElementKind.Mesh, 0);
        foreach (var block in new[] { 405, 406, 407 }) targets[Key(block)] = new SceneElementRef(SceneElementKind.Material, 0);
        targets["408"] = new SceneElementRef(SceneElementKind.Image, 0);
        return new Source(fields, order, order.IndexOf(393), triangles.ToArray(), transforms, visibility, reasons, targets);
    }

    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var expected = Derive(expectation).Reasons;
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (key, reason) in expected)
            if (!actual.Remove(key, out var row) || row.Reason != reason ||
                row.Kind != (reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly))
                problems.Add(key + ": classification or exact reason");
        problems.AddRange(actual.Keys.Select(static key => key + ": extra classification"));
        return problems;
    }

    private static void Push(JsonNode? value, Stack<int> pending)
    {
        if (value is JsonArray array) foreach (var child in array) pending.Push(Int(child));
        else pending.Push(Int(value));
    }
    private static void AddInterpolator(JsonObject fields, int block, HashSet<int> result)
    {
        if (block == -1) return;
        result.Add(block);
        var data = Int(fields[Key(block)]!["fields"]!["data"]);
        if (data != -1) result.Add(data);
    }
    private static void RequireFinite(uint[] values, int count)
    {
        if (values.Length != count || values.Any(static v => !float.IsFinite(BitConverter.UInt32BitsToSingle(v))))
            throw new InvalidDataException("Source numeric domain is incomplete or nonfinite.");
    }
    internal static uint[] Words(JsonNode? value) => value!.AsArray().Select(static n => U(n)).ToArray();
    internal static uint U(JsonNode? value) => value!.GetValue<uint>();
    internal static int Int(JsonNode? value) => value!.GetValue<int>();
    internal static string Text(JsonNode? value) => value!.GetValue<string>();
    internal static string Key(int value) => value.ToString(CultureInfo.InvariantCulture);
}
