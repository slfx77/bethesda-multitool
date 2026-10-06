using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Independent owning closure, drawable/resource order and per-block decisions for one pinned storm graph.</summary>
internal static class Cut2NifK1StormSource
{
    internal sealed record Drawable(int Block, int DataBlock, int Node, JsonObject Shape, JsonObject Data);
    internal sealed record Source(JsonObject Fields, IReadOnlyList<int> Placements, IReadOnlyList<Drawable> Drawables,
        IReadOnlyDictionary<string, string?> Reasons, IReadOnlyDictionary<string, SceneElementRef> NativeTargets);

    // Each shape's property links are compared in their exact measured order, not as a set. The first shape (block 55)
    // stores [61, 60, 59, 57]; the other 52 store the same four blocks as [57, 59, 60, 61]. Either order binds one
    // block per property type: texturing 57, alpha 59, material 60 and stencil 61.
    private const int FirstShapeBlock = 55;
    private static readonly int[] _firstShapeProperties = [61, 60, 59, 57];
    private static readonly int[] _sharedShapeProperties = [57, 59, 60, 61];

    /// <summary>Derives the exact source obligations without consulting reader output, coverage, native reports or helpers.</summary>
    public static Source Derive(JsonObject expectation)
    {
        if (Text(expectation["sha256"]) != Cut2NifK1StormExpectations.Sha256 || Int(expectation["header"]!["blockCount"]) != 757)
            throw new InvalidDataException("Unreviewed storm source identity.");
        var fields = expectation["sourceFields"]!.AsObject();
        var problems = new List<string>();
        var order = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems);
        if (fields.Count != 757 || order.Count != 152 || order.Distinct().Count() != 152 || problems.Count != 0)
            throw new InvalidDataException("Incomplete storm source census or unique placement graph.");
        var reached = new HashSet<int>();
        var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static n => Int(n)));
        while (pending.TryPop(out var block))
        {
            if (block == -1 || !reached.Add(block)) continue;
            var row = fields[Key(block)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("Storm owning reference outside its source census.");
            string[] links = Text(row["type"]) switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiTriShape" => ["extraData", "controller", "properties", "collision", "data", "skinInstance"],
                "NiTransformController" => ["nextController", "interpolator"],
                "NiBSBoneLODController" or "bhkBlendController" => ["nextController"],
                "bhkBlendCollisionObject" => ["body"],
                "bhkRigidBody" => ["shape", "constraints"],
                "NiMaterialProperty" or "NiAlphaProperty" or "NiStencilProperty" or "NiTexturingProperty" or
                    "NiSourceTexture" => ["extraData", "controller"],
                _ => []
            };
            foreach (var link in links)
                if (row[link] is JsonArray array) foreach (var child in array) pending.Push(Int(child));
                else pending.Push(Int(row[link]));
            if (Text(row["type"]) == "NiTexturingProperty")
                foreach (var (_, map) in row["maps"]!.AsObject()) pending.Push(Int(map!["source"]));
        }
        if (reached.Count != 757) throw new InvalidDataException("Source family is insufficient without complete owning closure.");
        var shapes = fields.Where(static pair => Text(pair.Value!["fields"]!["type"]) == "NiTriShape")
            .OrderBy(static pair => int.Parse(pair.Key, CultureInfo.InvariantCulture)).ToArray();
        var drawables = new List<Drawable>();
        foreach (var (key, value) in shapes)
        {
            var shape = value!["fields"]!.AsObject();
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var dataBlock = Int(shape["data"]);
            var data = fields[Key(dataBlock)]?["fields"]?.AsObject();
            if (data is null || Text(data["type"]) != "NiTriShapeData" || !order.Contains(block) ||
                Int(shape["flags"]) != 16 || Int(shape["skinInstance"]) != -1 || Int(shape["collision"]) != -1 ||
                !shape["properties"]!.AsArray().Select(static n => Int(n))
                    .SequenceEqual(block == FirstShapeBlock ? _firstShapeProperties : _sharedShapeProperties) ||
                Int(data["hasVertices"]) != 1 || Int(data["hasNormals"]) != 1 || Int(data["hasVertexColors"]) != 0 ||
                Int(data["uvSets"]) != 1 || data["hasTangents"]!.GetValue<bool>() || Int(data["additionalData"]) != -1 ||
                Int(data["hasTriangles"]) != 1)
                throw new InvalidDataException("Unqualified storm drawable geometry, property or attribute domain.");
            var count = Int(data["numVertices"]);
            var payload = data["payload"]!;
            var indices = payload["triangles"]!.AsArray().Select(static n => Int(n)).ToArray();
            if (count <= 0 || payload["positionsBits"]!.AsArray().Count != count * 3 ||
                payload["normalsBits"]!.AsArray().Count != count * 3 || payload["uvBits"]!.AsArray().Count != count * 2 ||
                Text(payload["uvOrder"]) != "set-major, vertex-major, u then v" ||
                indices.Length != Int(data["numTriangles"]) * 3 || Int(data["numTrianglePoints"]) != indices.Length ||
                indices.Any(index => index < 0 || index >= count))
                throw new InvalidDataException("Incomplete storm numeric source streams or index domain.");
            foreach (var stream in new[] { "positionsBits", "normalsBits", "uvBits" })
                if (payload[stream]!.AsArray().Any(static n => !float.IsFinite(BitConverter.UInt32BitsToSingle(U(n)))))
                    throw new InvalidDataException("Unqualified nonfinite storm source coordinate.");
            for (var i = 0; i < indices.Length; i += 3)
                if (indices[i] == indices[i + 1] || indices[i] == indices[i + 2] || indices[i + 1] == indices[i + 2])
                    throw new InvalidDataException("Unqualified repeated-index source face.");
            drawables.Add(new Drawable(block, dataBlock, order.IndexOf(block), shape, data));
        }
        if (drawables.Count != 53 || drawables.Select(static d => d.DataBlock).Distinct().Count() != 53 ||
            drawables.Sum(static d => Int(d.Data["numVertices"])) != 3050 ||
            drawables.Sum(static d => Int(d.Data["numTriangles"])) != 4402)
            throw new InvalidDataException("Storm source geometry membership differs from the measured profile.");
        RequireMaterial(fields);
        var controllerOwners = new Dictionary<int, int>();
        foreach (var placed in order)
        {
            var current = Int(fields[Key(placed)]!["fields"]!["controller"]);
            var chain = new HashSet<int>();
            while (current != -1)
            {
                if (!chain.Add(current) || !controllerOwners.TryAdd(current, placed))
                    throw new InvalidDataException("Repeated or cyclic storm controller ownership.");
                var controller = fields[Key(current)]?["fields"]
                    ?? throw new InvalidDataException("Missing storm controller chain member.");
                if (Text(controller["type"]) is not ("NiTransformController" or "NiBSBoneLODController" or "bhkBlendController"))
                    throw new InvalidDataException("Unqualified storm controller-chain family.");
                current = Int(controller["nextController"]);
            }
        }
        var reasons = new Dictionary<string, string?>(StringComparer.Ordinal);
        var targets = new Dictionary<string, SceneElementRef>(StringComparer.Ordinal);
        var controllerCount = 0;
        foreach (var (key, value) in fields)
        {
            var row = value!["fields"]!;
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var type = Text(row["type"]);
            string? reason = type switch
            {
                "NiNode" when order.Contains(block) && Int(row["flags"]) % 2 == 0 && row["properties"]!.AsArray().Count == 0 => null,
                "NiTriShape" when drawables.Any(d => d.Block == block) => null,
                "NiTriShapeData" when drawables.Any(d => d.DataBlock == block) => null,
                "NiTexturingProperty" when block == 57 => null,
                "NiSourceTexture" when block == 58 => null,
                "NiAlphaProperty" when block == 59 => null,
                "NiMaterialProperty" when block == 60 => null,
                "NiStencilProperty" when block == 61 => null,
                "NiTransformController" => "no interpolator: no curve",
                "NiBSBoneLODController" => "runtime bone LOD",
                "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                "bhkBlendController" or "bhkBlendCollisionObject" or "bhkRigidBody" or "bhkCapsuleShape" or
                    "bhkConvexVerticesShape" or "bhkSphereShape" or "bhkLimitedHingeConstraint" or "bhkRagdollConstraint" =>
                    "Havok (later-cut 2)",
                _ => throw new InvalidDataException("Unreviewed storm source family or reachable resource: " + key)
            };
            if (type == "NiTransformController")
            {
                controllerCount++;
                if (Int(row["interpolator"]) != -1 || Int(row["flags"]) != 12 || !row["active"]!.GetValue<bool>() ||
                    row["managerControlled"]!.GetValue<bool>() || row["playBackwards"]!.GetValue<bool>() ||
                    Int(row["animType"]) != 0 || Text(row["cycleType"]) != "CLAMP" ||
                    U(row["frequencyBits"]) != 1065353216U || U(row["phaseBits"]) != 0 ||
                    U(row["startTimeBits"]) != 2139095039U || U(row["stopTimeBits"]) != 4286578687U ||
                    !controllerOwners.TryGetValue(block, out var owner) || owner != Int(row["target"]))
                    throw new InvalidDataException("Unqualified storm controller clock, source target or nonnull interpolator.");
            }
            reasons.Add("block:" + key, reason);
            targets.Add(key, new SceneElementRef(SceneElementKind.Document));
        }
        if (controllerCount != 151) throw new InvalidDataException("Storm null-controller source membership changed.");
        for (var node = 0; node < order.Count; node++) targets[Key(order[node])] = new SceneElementRef(SceneElementKind.Node, node);
        for (var mesh = 0; mesh < drawables.Count; mesh++)
            targets[Key(drawables[mesh].DataBlock)] = new SceneElementRef(SceneElementKind.Mesh, mesh);
        foreach (var property in new[] { 57, 59, 60, 61 }) targets[Key(property)] = new SceneElementRef(SceneElementKind.Material, 0);
        targets["58"] = new SceneElementRef(SceneElementKind.Image, 0);
        return new Source(fields, order, drawables, reasons, targets);
    }

    /// <summary>Every source element must keep its exact independently justified classification and reason.</summary>
    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var expected = Derive(expectation).Reasons;
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (identity, reason) in expected)
            if (!actual.Remove(identity, out var value) || value.Reason != reason ||
                value.Kind != (reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly))
                problems.Add(identity + ": classification or exact reason");
        problems.AddRange(actual.Keys.Select(static key => key + ": extra classification"));
        return problems;
    }

    private static void RequireMaterial(JsonObject fields)
    {
        var texture = fields["58"]!["fields"]!;
        var texturing = fields["57"]!["fields"]!;
        var maps = texturing["maps"]!.AsObject();
        var map = maps["base"];
        var alpha = fields["59"]!["fields"]!;
        var stencil = fields["61"]!["fields"]!;
        if (Int(texture["useExternal"]) != 1 || Int(texture["pixelData"]) != -1 ||
            Text(texture["fileName"]).Replace('\\', '/') != Cut2NifK1StormExpectations.BasePath ||
            Int(texturing["applyModeValue"]) != 2 || maps.Count != 1 || map is null || Int(map["source"]) != 58 ||
            Int(map["clampModeValue"]) != 3 || Int(map["filterModeValue"]) != 2 || Int(map["textureIndex"]) != 0 ||
            Int(map["hasTransform"]) != 0 || texturing["shaderMaps"]!.AsArray().Count != 0 ||
            Int(alpha["flags"]) != 237 || Int(alpha["threshold"]) != 0 ||
            Int(stencil["stencilEnabled"]) != 0 || Int(stencil["stencilFunction"]) != 4 ||
            U(stencil["stencilRef"]) != 0 || U(stencil["stencilMask"]) != uint.MaxValue ||
            Text(stencil["failAction"]) != "KEEP" || Text(stencil["zFailAction"]) != "KEEP" ||
            Text(stencil["passAction"]) != "INCREMENT" || Text(stencil["drawMode"]) != "BOTH")
            throw new InvalidDataException("Storm source material or source/companion texture contract changed.");
        foreach (var block in new[] { 57, 58, 59, 60, 61 })
            if (Int(fields[Key(block)]!["fields"]!["controller"]) != -1 ||
                fields[Key(block)]!["fields"]!["extraData"]!.AsArray().Count != 0)
                throw new InvalidDataException("Storm properties contain unreviewed authored controller or extra data.");
    }

    internal static uint[] Words(JsonNode? value) => value!.AsArray().Select(static n => U(n)).ToArray();
    internal static uint U(JsonNode? value) => value!.GetValue<uint>();
    internal static int Int(JsonNode? value) => value!.GetValue<int>();
    internal static string Text(JsonNode? value) => value!.GetValue<string>();
    internal static string Key(int value) => value.ToString(CultureInfo.InvariantCulture);
}
