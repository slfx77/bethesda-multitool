using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Lost, same-count and numeric controls of the independent Willo source contract.</summary>
internal static class Cut2NifK1WilloControls
{
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var document = result.Document;
        Reject(Copy(document, meshes: document.Meshes.Skip(1)), expected);
        Reject(Copy(document, images: document.Images.Skip(1)), expected);
        var meshes = document.Meshes.ToArray(); (meshes[0], meshes[1]) = (meshes[1], meshes[0]);
        Reject(Copy(document, meshes: meshes), expected);
        var nodes = document.Nodes.ToArray(); var left = Array.FindIndex(nodes, static n => n.MeshIndex == 0);
        var right = Array.FindIndex(nodes, static n => n.MeshIndex == 1);
        Assert.True(left >= 0 && right >= 0); nodes[left] = Node(nodes[left], 1); nodes[right] = Node(nodes[right], 0);
        Reject(Copy(document, nodes: nodes), expected);
        var provenance = document.NativeStates.First(static r => r.Kind == "bmt.nif.primitive");
        Reject(Copy(document, native: document.NativeStates.Where(r => r != provenance)), expected);
        var provenancePayload = JsonNode.Parse(provenance.PayloadJson)!; provenancePayload["dataBlock"] = 276;
        var replaced = new SceneNativeState(provenance.Target, provenance.Kind, provenance.Version, provenancePayload.ToJsonString(),
            provenance.SourceLocation, provenance.CopyRawContent());
        Reject(Copy(document, native: document.NativeStates.Select(r => r == provenance ? replaced : r)), expected);
        var summarized = document.NativeStates.Single(static row => row.Kind == "bmt.nif.primitive" && row.Target.Index == 18);
        foreach (var field in new[] { "sha256", "hashOf", "count" })
        {
            var payload = JsonNode.Parse(summarized.PayloadJson)!; var summary = payload["triangles"]!["droppedOrdinals"]!;
            if (field == "count") summary[field] = 268;
            else summary[field] = field == "sha256" ? new string('0', 64) : "uint16-le";
            var changed = new SceneNativeState(summarized.Target, summarized.Kind, summarized.Version, payload.ToJsonString(),
                summarized.SourceLocation, summarized.CopyRawContent());
            Reject(Copy(document, native: document.NativeStates.Select(r => r == summarized ? changed : r)), expected);
        }
        for (var mesh = 0; mesh < 19; mesh++)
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
        foreach (var mesh in new[] { 0 })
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
        Reject(Copy(document, layers: [new SceneLayerSet("invented", "Invented", [0], false, "control")]), expected);
        for (var material = 0; material < 3; material++)
        {
            var m = document.Materials[material]; var s = m.Source!; var texture = s.Layers[0];
            var changed = new SceneTextureLayer(texture.Role, texture.Binding with { ImageIndex = (material + 1) % 3 },
                texture.Swizzle, texture.ColorOp, texture.AlphaOp, texture.ResultScale, texture.Constant, texture.ClampResult);
            Reject(WithMaterial(document, material, new SceneMaterialSource(s.BaseColor, s.Unlit, s.LightingModel, s.Layers.Select((layer, i) => i == 0 ? changed : layer),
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
        for (var index = 0; index < 4; index++)
        {
            var image = document.Images[index]; var s = image.Source!; var encoded = s.Original!.CopyContent(); encoded[^1] ^= 1;
            images = document.Images.ToArray(); images[index] = new SceneImage(image.Name,
                new SceneImageSource(s.Container, s.Descriptor, new SceneImagePayload("dds", encoded), s.Location, origin: s.Origin));
            Reject(Copy(document, images: images), expected);
            foreach (var domain in new[] { "alpha", "channels", "mips" })
            {
                var d = s.Descriptor;
                var changed = new SceneTextureDescriptor(d.Width, d.Height, d.Depth, d.ArrayLayers, d.IsCube,
                    domain == "mips" ? [] : d.MipLevels, d.PixelFormatNamespace, d.PixelFormatCode, d.BitsPerPixel,
                    domain == "channels" ? SceneTextureChannels.Unknown : d.Channels, d.Compression,
                    d.ColorSpace, d.ColorSpaceProvenance, d.ColorSpaceEvidence,
                    domain == "alpha" ? SceneAlphaMeaning.Straight : d.AlphaMeaning, d.Layout);
                images = document.Images.ToArray(); images[index] = new SceneImage(image.Name,
                    new SceneImageSource(s.Container, changed, s.Original, s.Location, origin: s.Origin));
                Reject(Copy(document, images: images), expected);
            }
        }
        for (var material = 0; material < 2; material++)
        {
            var s = document.Materials[material].Source!; var normal = document.Materials[2].Source!.Layers[1];
            Reject(WithMaterial(document, material, new SceneMaterialSource(s.BaseColor, s.Unlit, s.LightingModel, s.Layers.Append(normal),
                s.AmbientColor, s.SpecularColor, s.Glossiness, s.EmissiveColor)), expected);
        }
        for (var material = 0; material < 3; material++)
        {
            var m = document.Materials[material]; var s = m.RenderState!;
            var altered = new SceneRenderState(document.Materials[(material + 1) % 3].RenderState!.Blend, s.AlphaTest, s.Depth,
                s.Stencil, s.Cull, s.FrontFace, s.DrawOrder, s.VertexColorUse, s.ViewAngleOpacity);
            Reject(Copy(document, materials: document.Materials.Select((row, i) => i == material ? SceneMaterial.FromSource(m.Name, m.Source!, altered) : row)), expected);
        }
        var originalState = document.Materials[0].RenderState!;
        foreach (var depth in new SceneDepthState?[] { null, new(true, false, SceneCompareFunction.LessEqual), new(false, true, SceneCompareFunction.LessEqual) })
        {
            var s = originalState; var changed = new SceneRenderState(s.Blend, s.AlphaTest, depth, s.Stencil, s.Cull, s.FrontFace,
                s.DrawOrder, s.VertexColorUse, s.ViewAngleOpacity);
            Reject(Copy(document, materials: document.Materials.Select((m, i) => i == 0 ? SceneMaterial.FromSource(m.Name, m.Source!, changed) : m)), expected);
        }
        Reject(Copy(document, samplers: [document.Samplers[0] with { WrapV = SceneTextureWrap.ClampToEdge }]), expected);
        Reject(Copy(document, samplers: [document.Samplers[0] with { MinFilter = SceneTextureFilter.Linear }]), expected);
        for (var image = 0; image < 4; image++)
        {
            var row = document.NativeStates.Single(r => r.Kind == "bmt.nif.texture" && r.Target.Index == image);
            foreach (var mode in new[] { "lost", "block", "binding" })
            {
                var p = JsonNode.Parse(row.PayloadJson)!;
                if (mode == "lost") { p["requests"] = new JsonArray(); p["requestCount"] = 0; }
                else if (mode == "block") p["requests"]![0]!["sourceBlock"] = 508;
                else if (image < 3)
                {
                    p["oblivionNormalCompanions"]![0]!["image"] = image == 2 ? 0 : 3;
                    p["oblivionNormalCompanions"]![0]!["outcome"] = "resolved";
                }
                else p["requests"]![0]!["companionOf"] = 1;
                var changed = new SceneNativeState(row.Target, row.Kind, row.Version, p.ToJsonString(), row.SourceLocation, row.CopyRawContent());
                Reject(Copy(document, native: document.NativeStates.Select(r => r == row ? changed : r)), expected);
            }
        }
        var coverage = result.Coverage;
        foreach (var block in new[] { 153, 145, 144, 140, 28 })
        {
            var row = coverage.Classifications.Single(r => r.ElementIdentity == "block:" + block);
            var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
                coverage.Classifications.Select(r => r == row ? new ModelSourceClassification(r.ElementIdentity,
                    r.Kind == ModelSourceCoverageKind.Typed ? ModelSourceCoverageKind.NativeOnly : ModelSourceCoverageKind.Typed,
                    r.Kind == ModelSourceCoverageKind.Typed ? "control" : null) : r));
            Assert.Single(Cut2NifK1WilloSource.Classifications(changed, expected));
        }
        var typedRow = coverage.Classifications.Single(static r => r.ElementIdentity == "block:145");
        var nativeRow = coverage.Classifications.Single(static r => r.ElementIdentity == "block:146");
        Assert.Equal(Cut2NifK1LegacyMorphExpectations.BaseReason, nativeRow.Reason);
        var swapped = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(r => r == typedRow
                ? new ModelSourceClassification(r.ElementIdentity, ModelSourceCoverageKind.NativeOnly, nativeRow.Reason)
                : r == nativeRow ? new ModelSourceClassification(r.ElementIdentity, ModelSourceCoverageKind.Typed) : r));
        Assert.Equal(coverage.TypedCount, swapped.TypedCount);
        Assert.Equal(2, Cut2NifK1WilloSource.Classifications(swapped, expected).Count);
        var wrongReason = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(r => r == nativeRow ? new ModelSourceClassification(r.ElementIdentity,
                ModelSourceCoverageKind.NativeOnly, "morpher controller did not read exactly") : r));
        Assert.Single(Cut2NifK1WilloSource.Classifications(wrongReason, expected));
        foreach (var block in Cut2NifK1WilloSource.NativeMorphBlocks)
        {
            var row = document.NativeStates.Single(r => r.Kind == "bmt.nif.block" && r.SourceLocation?.ElementIdentity == "block:" + block);
            Assert.NotEmpty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates.Where(r => r != row), expected));
            var raw = row.CopyRawContent(); raw[^1] ^= 1;
            var changed = new SceneNativeState(row.Target, row.Kind, row.Version, row.PayloadJson, row.SourceLocation, raw);
            Assert.NotEmpty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates.Select(r => r == row ? changed : r), expected));
        }
        SourceControls(expected);
        Cut2NifK1WilloAnimationControls.AssertAll(document, expected);
        Cut2NifK1RetainedControls.AssertNativeAndComponents(document, expected);
    }
    private static void SourceControls(JsonObject expected)
    {
        Action<JsonObject>[] changes =
        [
            e => e["sourceFields"]!["0"]!["fields"]!["extraData"] = new JsonArray(),
            e => e["sourceFields"]!["141"]!["fields"]!["skinInstance"] = 0,
            e => e["sourceFields"]!["154"]!["fields"]!["payload"]!["strips"]![0]![0] = 9999,
            e => e["sourceFields"]!["154"]!["fields"]!["payload"]!["uvBits"]!.AsArray().RemoveAt(0),
            e => e["sourceFields"]!["141"]!["fields"]!["flags"] = 15,
            e => e["sourceFields"]!["135"]!["fields"]!["properties"] = new JsonArray(),
            e => e["sourceFields"]!["145"]!["fields"]!["relativeTargets"] = 0,
            e => e["sourceFields"]!["145"]!["fields"]!["payload"]!["morphs"]![0]!["vectorsBits"]![0] = 0U,
            e => e["sourceFields"]!["152"]!["fields"]!["maps"]!["base"]!["source"] = 46,
            e => e["sourceFields"]!["60"]!["fields"]!["target"] = 0,
            e => e["sourceFields"]!["60"]!["fields"]!["flags"] = 12,
            e => e["sourceFields"]!["61"]!["fields"]!["data"] = -1
        ];
        foreach (var change in changes)
        { var copy = expected.DeepClone().AsObject(); change(copy); Assert.Throws<InvalidDataException>(() => Cut2NifK1WilloSource.Derive(copy)); }
    }
    private static void Reject(ModelDocument changed, JsonObject expected) => Assert.NotEmpty(Cut2NifK1WilloComparisons.Content(changed, expected));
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
