using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Lost, same-count and numeric controls of the independent Ghost source contract.</summary>
internal static class Cut2NifK1GhostControls
{
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var document = result.Document;
        Reject(Copy(document, meshes: document.Meshes.Skip(1)), expected);
        Reject(Copy(document, images: document.Images.Skip(1)), expected);
        var meshes = document.Meshes.ToArray(); (meshes[0], meshes[1]) = (meshes[1], meshes[0]);
        Reject(Copy(document, meshes: meshes), expected);
        var nodes = document.Nodes.ToArray(); var left = Array.FindIndex(nodes, static n => n.MeshIndex == 9);
        var right = Array.FindIndex(nodes, static n => n.MeshIndex == 10);
        Assert.True(left >= 0 && right >= 0); nodes[left] = Node(nodes[left], 10); nodes[right] = Node(nodes[right], 9);
        Reject(Copy(document, nodes: nodes), expected);
        var provenance = document.NativeStates.First(static r => r.Kind == "bmt.nif.primitive");
        Reject(Copy(document, native: document.NativeStates.Where(r => r != provenance)), expected);
        var provenancePayload = JsonNode.Parse(provenance.PayloadJson)!; provenancePayload["dataBlock"] = 739;
        var replaced = new SceneNativeState(provenance.Target, provenance.Kind, provenance.Version, provenancePayload.ToJsonString(),
            provenance.SourceLocation, provenance.CopyRawContent());
        Reject(Copy(document, native: document.NativeStates.Select(r => r == provenance ? replaced : r)), expected);
        for (var mesh = 0; mesh < 11; mesh++)
        {
            var p = document.Meshes[mesh].Primitives[0]; var vertices = p.Vertices.ToArray(); var original = vertices[0];
            vertices[0] = original with { Position = original.Position with { X = float.BitIncrement(original.Position.X) } };
            Reject(WithPrimitive(document, mesh, Primitive(p, vertices: vertices)), expected);
            vertices[0] = original with { Normal = original.Normal with { X = float.BitIncrement(original.Normal.X) } };
            Reject(WithPrimitive(document, mesh, Primitive(p, vertices: vertices)), expected);
            vertices[0] = original with { TexCoord = original.TexCoord with { X = float.BitIncrement(original.TexCoord.X) } };
            Reject(WithPrimitive(document, mesh, Primitive(p, vertices: vertices)), expected);
            var indices = p.Indices.ToArray(); Assert.NotEqual(indices[1], indices[2]); (indices[1], indices[2]) = (indices[2], indices[1]);
            Reject(WithPrimitive(document, mesh, Primitive(p, indices: indices)), expected);
            Reject(WithPrimitive(document, mesh, Primitive(p, material: (p.MaterialIndex!.Value + 1) % 3)), expected);
            Reject(WithPrimitive(document, mesh, Primitive(p, purpose: ScenePrimitivePurpose.Collision)), expected);
        }
        foreach (var mesh in new[] { 9, 10 })
        {
            var p = document.Meshes[mesh].Primitives[0];
            Reject(WithPrimitive(document, mesh, Primitive(p, morphs: p.MorphTargets.Skip(1))), expected);
            var morphs = p.MorphTargets.ToArray(); var original = morphs[0]; var values = original.PositionDeltas.ToArray();
            values[0] = values[0] with { X = float.BitIncrement(values[0].X) };
            morphs[0] = new SceneMorphTarget(original.Name, values);
            Reject(WithPrimitive(document, mesh, Primitive(p, morphs: morphs)), expected);
            morphs[0] = new SceneMorphTarget(original.Name, [], absolutePositions: original.PositionDeltas);
            Reject(WithPrimitive(document, mesh, Primitive(p, morphs: morphs)), expected);
        }
        var targets = document.Meshes[9].Primitives[0].MorphTargets.ToArray(); (targets[0], targets[1]) = (targets[1], targets[0]);
        Reject(WithPrimitive(document, 9, Primitive(document.Meshes[9].Primitives[0], morphs: targets)), expected);
        Reject(Copy(document, layers: document.LayerSets.Skip(1)), expected);
        var layers = document.LayerSets.ToArray(); var layer = layers[0];
        layers[0] = new SceneLayerSet(layer.Id, layer.Label, layers[1].Members, layer.DefaultOn, layer.SourceKind);
        Reject(Copy(document, layers: layers), expected);
        layers = document.LayerSets.ToArray(); layers[0] = new SceneLayerSet(layer.Id, layer.Label, layer.Members, true, layer.SourceKind);
        Reject(Copy(document, layers: layers), expected);
        layers = document.LayerSets.ToArray(); layers[0] = new SceneLayerSet(layer.Id, layer.Label, layer.Members, false, layer.SourceKind, "invented");
        Reject(Copy(document, layers: layers), expected);
        for (var material = 0; material < 3; material++)
        {
            var m = document.Materials[material]; var s = m.Source!; var texture = s.Layers[1];
            var changed = new SceneTextureLayer(texture.Role, texture.Binding with { ImageIndex = material == 0 ? 2 : 0 },
                texture.Swizzle, texture.ColorOp, texture.AlphaOp, texture.ResultScale, texture.Constant, texture.ClampResult);
            Reject(WithMaterial(document, material, new SceneMaterialSource(s.BaseColor, s.Unlit, s.LightingModel, [s.Layers[0], changed],
                s.AmbientColor, s.SpecularColor, s.Glossiness, s.EmissiveColor, s.EmissiveMultiplier, s.IndexOfRefraction,
                s.MetallicFactor, s.RoughnessFactor, s.SpecularFactor, s.NormalScale, s.OcclusionStrength, s.NormalGreen,
                s.RequiredPreparation, s.TransmissionFactor)), expected);
            Reject(WithMaterial(document, material, new SceneMaterialSource(s.BaseColor with { W = float.BitIncrement(s.BaseColor.W) },
                s.Unlit, s.LightingModel, s.Layers, s.AmbientColor, s.SpecularColor, s.Glossiness, s.EmissiveColor,
                s.EmissiveMultiplier, s.IndexOfRefraction, s.MetallicFactor, s.RoughnessFactor, s.SpecularFactor,
                s.NormalScale, s.OcclusionStrength, s.NormalGreen, s.RequiredPreparation, s.TransmissionFactor)), expected);
        }
        var images = document.Images.ToArray(); (images[2], images[3]) = (images[3], images[2]);
        Reject(Copy(document, images: images), expected);
        var image = document.Images[1]; var imageSource = image.Source!; var encoded = imageSource.Original!.CopyContent(); encoded[^1] ^= 1;
        images = document.Images.ToArray(); images[1] = new SceneImage(image.Name,
            new SceneImageSource(imageSource.Container, imageSource.Descriptor, new SceneImagePayload("dds", encoded),
                imageSource.Location, origin: imageSource.Origin));
        Reject(Copy(document, images: images), expected);
        Reject(Copy(document, samplers: [document.Samplers[0] with { WrapV = SceneTextureWrap.ClampToEdge }]), expected);
        Reject(Copy(document, samplers: [document.Samplers[0] with { MinFilter = SceneTextureFilter.Linear }]), expected);
        var requestRow = document.NativeStates.Single(static r => r.Kind == "bmt.nif.texture" && r.Target.Index == 1);
        foreach (var mode in new[] { "lost", "swapped", "block", "base" })
        {
            var p = JsonNode.Parse(requestRow.PayloadJson)!; var requests = p["requests"]!.AsArray();
            if (mode == "lost") { requests.RemoveAt(2); p["requestCount"] = 2; }
            else if (mode == "swapped") { var first = requests[1]!.DeepClone(); requests[1] = requests[2]!.DeepClone(); requests[2] = first; }
            else if (mode == "block") requests[2]!["sourceBlock"] = 700;
            else requests[2]!["companionOf"] = 2;
            var changed = new SceneNativeState(requestRow.Target, requestRow.Kind, requestRow.Version, p.ToJsonString(), requestRow.SourceLocation, requestRow.CopyRawContent());
            Reject(Copy(document, native: document.NativeStates.Select(r => r == requestRow ? changed : r)), expected);
        }
        var coverage = result.Coverage;
        foreach (var block in new[] { 92, 692, 691, 728, 58 })
        {
            var row = coverage.Classifications.Single(r => r.ElementIdentity == "block:" + block);
            var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
                coverage.Classifications.Select(r => r == row ? new ModelSourceClassification(r.ElementIdentity,
                    r.Kind == ModelSourceCoverageKind.Typed ? ModelSourceCoverageKind.NativeOnly : ModelSourceCoverageKind.Typed,
                    r.Kind == ModelSourceCoverageKind.Typed ? "control" : null) : r));
            Assert.Single(Cut2NifK1GhostSource.Classifications(changed, expected));
        }
        var typedRow = coverage.Classifications.Single(static r => r.ElementIdentity == "block:692");
        var nativeRow = coverage.Classifications.Single(static r => r.ElementIdentity == "block:693");
        Assert.Equal(Cut2NifK1LegacyMorphExpectations.BaseReason, nativeRow.Reason);
        var swapped = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(r => r == typedRow
                ? new ModelSourceClassification(r.ElementIdentity, ModelSourceCoverageKind.NativeOnly, nativeRow.Reason)
                : r == nativeRow ? new ModelSourceClassification(r.ElementIdentity, ModelSourceCoverageKind.Typed) : r));
        Assert.Equal(coverage.TypedCount, swapped.TypedCount);
        Assert.Equal(2, Cut2NifK1GhostSource.Classifications(swapped, expected).Count);
        var wrongReason = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(r => r == nativeRow ? new ModelSourceClassification(r.ElementIdentity,
                ModelSourceCoverageKind.NativeOnly, "morpher controller did not read exactly") : r));
        Assert.Single(Cut2NifK1GhostSource.Classifications(wrongReason, expected));
        foreach (var block in Cut2NifK1GhostSource.NativeMorphBlocks)
        {
            var row = document.NativeStates.Single(r => r.Kind == "bmt.nif.block" && r.SourceLocation?.ElementIdentity == "block:" + block);
            Assert.NotEmpty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates.Where(r => r != row), expected));
            var raw = row.CopyRawContent(); raw[^1] ^= 1;
            var changed = new SceneNativeState(row.Target, row.Kind, row.Version, row.PayloadJson, row.SourceLocation, raw);
            Assert.NotEmpty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates.Select(r => r == row ? changed : r), expected));
        }
        SourceControls(expected);
        Cut2NifK1GhostAnimationControls.AssertAll(document, expected);
        Cut2NifK1RetainedControls.AssertNativeAndComponents(document, expected);
    }
    private static void SourceControls(JsonObject expected)
    {
        Action<JsonObject>[] changes =
        [
            e => e["sourceFields"]!["0"]!["fields"]!["extraData"] = new JsonArray(),
            e => e["sourceFields"]!["88"]!["fields"]!["skinInstance"] = 0,
            e => e["sourceFields"]!["95"]!["fields"]!["payload"]!["triangles"]![0] = 9999,
            e => e["sourceFields"]!["95"]!["fields"]!["payload"]!["uvBits"]!.AsArray().RemoveAt(0),
            e => e["sourceFields"]!["726"]!["fields"]!["flags"] = 30,
            e => e["sourceFields"]!["718"]!["fields"]!["flags"] = 20,
            e => e["sourceFields"]!["692"]!["fields"]!["relativeTargets"] = 0,
            e => e["sourceFields"]!["729"]!["fields"]!["payload"]!["morphs"]![0]!["vectorsBits"]![0] = 0U,
            e => e["sourceFields"]!["91"]!["fields"]!["maps"]!["base"]!["source"] = 700,
            e => e["sourceFields"]!["36"]!["fields"]!["target"] = 0,
            e => e["sourceFields"]!["702"]!["fields"]!["target"] = 735,
            e => e["sourceFields"]!["37"]!["fields"]!["data"] = -1
        ];
        foreach (var change in changes)
        { var copy = expected.DeepClone().AsObject(); change(copy); Assert.Throws<InvalidDataException>(() => Cut2NifK1GhostSource.Derive(copy)); }
    }
    private static void Reject(ModelDocument changed, JsonObject expected) => Assert.NotEmpty(Cut2NifK1GhostComparisons.Content(changed, expected));
    private static ModelDocument WithMaterial(ModelDocument d, int index, SceneMaterialSource source) =>
        Copy(d, materials: d.Materials.Select((m, i) => i == index ? SceneMaterial.FromSource(m.Name, source, m.RenderState) : m));
    private static ModelDocument WithPrimitive(ModelDocument d, int index, ScenePrimitive p) =>
        Copy(d, meshes: d.Meshes.Select((m, i) => i == index ? new SceneMesh(m.Name, [p], m.ExtrasJson, m.MorphWeights) : m));
    private static ScenePrimitive Primitive(ScenePrimitive s, IEnumerable<SceneVertex>? vertices = null, IEnumerable<int>? indices = null,
        int? material = null, ScenePrimitivePurpose? purpose = null, IEnumerable<SceneMorphTarget>? morphs = null) =>
        new(s.Name, vertices ?? s.Vertices, indices ?? s.Indices, material ?? s.MaterialIndex, s.ColorEncoding, morphs ?? s.MorphTargets,
            s.ExtrasJson, s.SkinInfluences, s.Tangents, s.AdditionalTextureCoordinates, s.NormalMode)
        { Faces = s.Faces, PointIndices = s.PointIndices, Attributes = s.Attributes, PrimaryColorAttributeIndex = s.PrimaryColorAttributeIndex,
            Purpose = purpose ?? s.Purpose, NormalProvenance = s.NormalProvenance };
    private static ModelDocument Copy(ModelDocument s, IEnumerable<SceneMesh>? meshes = null, IEnumerable<SceneMaterial>? materials = null,
        IEnumerable<SceneImage>? images = null, IEnumerable<SceneLayerSet>? layers = null, IEnumerable<SceneNativeState>? native = null,
        IEnumerable<SceneSampler>? samplers = null, IEnumerable<SceneNode>? nodes = null) =>
        new(s.SourceFormat, s.Name, s.Scenes, nodes ?? s.Nodes, meshes ?? s.Meshes, materials ?? s.Materials, images ?? s.Images, samplers ?? s.Samplers, s.Animations,
            s.DefaultSceneIndex, s.SourceIdentity, s.ExtrasJson, s.Skins, s.Diagnostics, s.Units, s.SourceBasis,
            native ?? s.NativeStates, layers ?? s.LayerSets, s.Palettes, s.Cameras);
    private static SceneNode Node(SceneNode s, int mesh) =>
        new(s.Name, s.LocalTrs!.Value, s.Children, mesh, s.ExtrasJson, s.SkinIndex, s.Presentation, s.MorphWeights, s.CameraIndex)
        { Role = s.Role, Visible = s.Visible, WorldComposition = s.WorldComposition, RestPoseProvenance = s.RestPoseProvenance,
            RigidSkinBinding = s.RigidSkinBinding, Billboard = s.Billboard };
}
