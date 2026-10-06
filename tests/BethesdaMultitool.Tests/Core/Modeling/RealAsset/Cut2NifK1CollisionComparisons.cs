using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Independent geometry, material, ownership and retention expectations for the pinned collision-box marker.</summary>
internal static class Cut2NifK1CollisionComparisons
{
    internal sealed record Source(JsonObject Shape, JsonObject Data, JsonObject Material, int Node,
        int[] Triangles, int[] OmittedOrdinals, IReadOnlyDictionary<string, string?> Reasons);

    public static Source Derive(JsonObject expectation)
    {
        if (Text(expectation["sha256"]) != Cut2NifK1SimpleExpectations.CollisionSha256 ||
            Int(expectation["header"]!["blockCount"]) != 13)
            throw new InvalidDataException("Unreviewed collision source identity.");
        var fields = expectation["sourceFields"]!.AsObject();
        var shape = fields["5"]!["fields"]!.AsObject();
        var data = fields["7"]!["fields"]!.AsObject();
        var material = fields["6"]!["fields"]!.AsObject();
        var problems = new List<string>();
        var placements = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems);
        if (fields.Count != 13 || problems.Count != 0 || !placements.SequenceEqual(new[] { 0, 3, 5, 8 }) ||
            Text(shape["type"]) != "NiTriStrips" || Int(shape["data"]) != 7 || Int(shape["skinInstance"]) != -1 ||
            !shape["properties"]!.AsArray().Select(static v => Int(v)).SequenceEqual(new[] { 6 }) ||
            Text(data["type"]) != "NiTriStripsData" || Text(material["type"]) != "NiMaterialProperty" ||
            Int(data["numVertices"]) != 48 || Int(data["hasVertices"]) != 1 || Int(data["hasNormals"]) != 1 ||
            Int(data["uvSets"]) != 0 || Int(data["hasVertexColors"]) != 0 || data["hasTangents"]!.GetValue<bool>() ||
            Int(data["additionalData"]) != -1 || Int(data["numStrips"]) != 1 || Int(data["numTriangles"]) != 80)
            throw new InvalidDataException("The collision marker source domain changed.");

        var seen = new HashSet<int>();
        var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static r => Int(r)));
        while (pending.TryPop(out var block))
        {
            if (block == -1 || !seen.Add(block)) continue;
            var row = fields[Key(block)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("Missing owning source reference.");
            string[] links = Text(row["type"]) switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiTriStrips" => ["extraData", "controller", "properties", "collision", "data", "skinInstance"],
                "NiMaterialProperty" => ["extraData", "controller"],
                "bhkCollisionObject" => ["body"],
                "bhkRigidBodyT" => ["shape", "constraints"],
                _ => []
            };
            foreach (var link in links)
            {
                if (row[link] is JsonArray array)
                    foreach (var child in array) pending.Push(Int(child));
                else pending.Push(Int(row[link]));
            }
        }
        if (seen.Count != 13) throw new InvalidDataException("Incomplete collision source owning closure.");
        var reasons = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, row) in fields)
        {
            string? reason = Text(row!["fields"]!["type"]) switch
            {
                "NiNode" or "NiTriStrips" or "NiTriStripsData" or "NiMaterialProperty" => null,
                "BSXFlags" or "NiStringExtraData" => "other extra data",
                "bhkBoxShape" or "bhkRigidBodyT" or "bhkCollisionObject" => "Havok (later-cut 2)",
                _ => throw new InvalidDataException("Unqualified collision source family.")
            };
            reasons.Add("block:" + key, reason);
        }

        var payload = data["payload"]!.AsObject();
        if (payload["positionsBits"]!.AsArray().Count != 144 || payload["normalsBits"]!.AsArray().Count != 144 ||
            payload["uvBits"]!.AsArray().Count != 0 || payload["strips"] is not JsonArray { Count: 1 } strips ||
            strips[0]!.AsArray().Count != 82 || !payload["stripLengths"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { 82 }))
            throw new InvalidDataException("Incomplete collision source payload.");
        var points = strips[0]!.AsArray().Select(static p => Int(p)).ToArray();
        var indices = new List<int>();
        var omitted = new List<int>();
        // Source strip rule, independently transcribed from the design: parity counts original windows, including stitches.
        for (var i = 0; i + 2 < points.Length; i++)
        {
            var triangle = new[] { points[i], points[i + 1], points[i + 2] };
            if (triangle.Any(static p => p < 0 || p >= 48)) throw new InvalidDataException("Source strip index outside vertices.");
            if (triangle.Distinct().Count() != 3) omitted.Add(i);
            else
            {
                if ((i & 1) != 0) (triangle[1], triangle[2]) = (triangle[2], triangle[1]);
                indices.AddRange(triangle);
            }
        }
        return new Source(shape, data, material, placements.IndexOf(5), indices.ToArray(), omitted.ToArray(), reasons);
    }

    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var expected = Derive(expectation).Reasons;
        var actual = coverage.Classifications.ToDictionary(static c => c.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (identity, reason) in expected)
            if (!actual.Remove(identity, out var value) || value.Reason != reason ||
                value.Kind != (reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly))
                problems.Add(identity + ": classification or exact reason");
        problems.AddRange(actual.Keys.Select(static key => key + ": extra classification"));
        return problems;
    }

    public static List<string> Content(ModelDocument document, JsonObject expectation)
    {
        var source = Derive(expectation);
        var problems = new List<string>();
        if (document.Meshes.Count != 1 || document.Meshes[0].Primitives.Count != 1 || document.Materials.Count != 1)
        {
            problems.Add("exact source mesh/primitive/material membership");
            return problems;
        }
        var primitive = document.Meshes[0].Primitives[0];
        for (var i = 0; i < document.Nodes.Count; i++)
            if (document.Nodes[i].MeshIndex != (i == source.Node ? 0 : (int?)null) || document.Nodes[i].SkinIndex is not null ||
                document.Nodes[i].Role != SceneNodeRole.Transform || document.Nodes[i].CameraIndex is not null ||
                document.Nodes[i].RigidSkinBinding is not null || document.Nodes[i].MorphWeights is not null)
                problems.Add("source node mesh/skin binding");
        if (document.Meshes[0].Name != Text(source.Shape["name"]) || primitive.Name != "block:7" || primitive.MaterialIndex != 0 ||
            document.Meshes[0].MorphWeights is not null)
            problems.Add("source geometry/material identity");
        if (primitive.Vertices.Count != 48 || !primitive.Indices.SequenceEqual(source.Triangles))
            problems.Add("source vertices/triangles including strip parity");
        var payload = source.Data["payload"]!.AsObject();
        for (var i = 0; i < Math.Min(48, primitive.Vertices.Count); i++)
        {
            var v = primitive.Vertices[i];
            if (!Bits(v.Position).SequenceEqual(Words(payload["positionsBits"]).Skip(3 * i).Take(3)))
                problems.Add($"vertex {i}: source position bits");
            if (!Bits(v.Normal).SequenceEqual(Words(payload["normalsBits"]).Skip(3 * i).Take(3)))
                problems.Add($"vertex {i}: source normal bits");
            if (v.Color != Vector4.One || v.TexCoord != Vector2.Zero)
                problems.Add($"vertex {i}: absent source color/UV");
        }
        if (primitive.Attributes.Count != 0 || primitive.PrimaryColorAttributeIndex is not null || primitive.Tangents is not null ||
            primitive.AdditionalTextureCoordinates.Count != 0 || primitive.SkinInfluences is not null || primitive.MorphTargets.Count != 0 ||
            primitive.Faces is not null || primitive.PointIndices is not null || primitive.Purpose != ScenePrimitivePurpose.Render ||
            primitive.NormalMode != SceneNormalMode.Vertex || primitive.NormalProvenance?.Kind != SceneNormalProvenanceKind.Authored)
            problems.Add("invented source geometry or missing authored normal provenance");
        var material = document.Materials[0];
        var value = material.Source;
        if (value is null) problems.Add("source material missing");
        else
        {
            if (material.Name != Text(source.Material["name"]) ||
                !Bits(value.BaseColor).SequenceEqual(Words(source.Material["diffuseBits"]).Append(U(source.Material["alphaBits"]))) ||
                !Equal(value.AmbientColor, source.Material["ambientBits"]) || !Equal(value.SpecularColor, source.Material["specularBits"]) ||
                !Equal(value.EmissiveColor, source.Material["emissiveBits"]) || value.Glossiness is not { } gloss ||
                BitConverter.SingleToUInt32Bits(gloss) != U(source.Material["glossinessBits"]))
                problems.Add("source material factor bits");
            if (value.Unlit || value.LightingModel != SceneLightingModel.BlinnPhong || value.Layers.Count != 0 ||
                value.EmissiveMultiplier is not null || value.NormalGreen is not null || value.RequiredPreparation is not null ||
                value.IndexOfRefraction is not null || value.MetallicFactor is not null || value.RoughnessFactor is not null ||
                value.SpecularFactor is not null || value.NormalScale is not null || value.OcclusionStrength is not null ||
                value.TransmissionFactor is not null || material.RenderState is not null || material.Texture is not null)
                problems.Add("source material declarations or invented bindings");
        }
        if (document.Images.Count != 0 || document.Samplers.Count != 0 || document.Skins.Count != 0 || document.Animations.Count != 0 ||
            document.Cameras.Count != 0 || document.LayerSets.Count != 0)
            problems.Add("invented source resources or animation");
        var rows = document.NativeStates.Where(static row => row.Kind == "bmt.nif.primitive").ToArray();
        if (rows.Length != 1) problems.Add("source primitive provenance membership");
        else
        {
            var row = JsonNode.Parse(rows[0].PayloadJson)!;
            var triangles = row["triangles"]!;
            if (Int(row["geometryBlock"]) != 5 || Int(row["dataBlock"]) != 7 || Int(row["material"]) != 0 ||
                !row["nodes"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { source.Node }) ||
                Text(triangles["form"]) != "strips" || Int(triangles["numStrips"]) != 1 ||
                !triangles["stripLengths"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { 82 }) ||
                Int(triangles["numTriangles"]) != 80 || Int(triangles["stored"]) != 80 ||
                Int(triangles["kept"]) != source.Triangles.Length / 3 ||
                Int(triangles["droppedRepeatedIndex"]) != source.OmittedOrdinals.Length ||
                !triangles["droppedPerStrip"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { source.OmittedOrdinals.Length }) ||
                !triangles["droppedOrdinals"]!.AsArray().Select(static n => Int(n)).SequenceEqual(source.OmittedOrdinals))
                problems.Add("source primitive provenance identities or omitted strip ordinals");
        }
        return problems;
    }

    private static uint[] Bits(Vector3 v) => [BitConverter.SingleToUInt32Bits(v.X), BitConverter.SingleToUInt32Bits(v.Y), BitConverter.SingleToUInt32Bits(v.Z)];
    private static uint[] Bits(Vector4 v) => [BitConverter.SingleToUInt32Bits(v.X), BitConverter.SingleToUInt32Bits(v.Y), BitConverter.SingleToUInt32Bits(v.Z), BitConverter.SingleToUInt32Bits(v.W)];
    private static bool Equal(Vector3? actual, JsonNode? expected) => actual is { } v && Bits(v).SequenceEqual(Words(expected));
    private static uint[] Words(JsonNode? n) => n!.AsArray().Select(static v => U(v)).ToArray();
    private static uint U(JsonNode? n) => n!.GetValue<uint>();
    private static int Int(JsonNode? n) => n!.GetValue<int>();
    private static string Text(JsonNode? n) => n!.GetValue<string>();
    private static string Key(int value) => value.ToString(CultureInfo.InvariantCulture);
}
