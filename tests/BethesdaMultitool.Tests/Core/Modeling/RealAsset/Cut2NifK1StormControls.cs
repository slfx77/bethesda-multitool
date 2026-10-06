using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Discriminating source, same-count binding, numeric and resource controls for the storm migration.</summary>
internal static class Cut2NifK1StormControls
{
    /// <summary>All mutations must fail an independently source-derived comparison before the stale row can be replaced.</summary>
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var document = result.Document;
        Reject(Copy(document, meshes: document.Meshes.Skip(1)), expected, "membership");
        Reject(Copy(document, images: document.Images.Skip(1)), expected, "membership");
        var meshes = document.Meshes.ToArray();
        Assert.NotEqual(meshes[0].Name, meshes[1].Name);
        (meshes[0], meshes[1]) = (meshes[1], meshes[0]);
        Reject(Copy(document, meshes: meshes), expected, "primitive identity");
        var primitive = document.Meshes[0].Primitives[0];
        Reject(WithPrimitive(document, Primitive(primitive, vertices: primitive.Vertices.Skip(1))), expected, "vertices/triangles");
        var vertices = primitive.Vertices.ToArray();
        var first = vertices[0];
        vertices[0] = first with { Position = first.Position with { X = float.BitIncrement(first.Position.X) } };
        Reject(WithPrimitive(document, Primitive(primitive, vertices: vertices)), expected, "position bits");
        vertices[0] = first with { Normal = first.Normal with { X = float.BitIncrement(first.Normal.X) } };
        Reject(WithPrimitive(document, Primitive(primitive, vertices: vertices)), expected, "normal bits");
        vertices[0] = first with { TexCoord = first.TexCoord with { X = float.BitIncrement(first.TexCoord.X) } };
        Reject(WithPrimitive(document, Primitive(primitive, vertices: vertices)), expected, "UV bits");
        Assert.NotEqual(first.TexCoord.Y, 1f - first.TexCoord.Y);
        vertices[0] = first with { TexCoord = first.TexCoord with { Y = 1f - first.TexCoord.Y } };
        Reject(WithPrimitive(document, Primitive(primitive, vertices: vertices)), expected, "UV bits");
        var indices = primitive.Indices.ToArray();
        Assert.NotEqual(indices[1], indices[2]);
        (indices[1], indices[2]) = (indices[2], indices[1]);
        Reject(WithPrimitive(document, Primitive(primitive, indices: indices)), expected, "vertices/triangles");
        Reject(WithPrimitive(document, Primitive(primitive, indices: primitive.Indices.Skip(3))), expected, "vertices/triangles");
        Reject(WithPrimitive(document, Primitive(primitive, removeMaterial: true)), expected, "material/data binding");
        Reject(WithPrimitive(document, Primitive(primitive, purpose: ScenePrimitivePurpose.Collision)), expected, "geometry declarations");
        var nodeIndices = document.Nodes.Select(static (node, index) => (node, index)).Where(static p => p.node.MeshIndex is not null).Take(2).ToArray();
        var nodes = document.Nodes.ToArray();
        nodes[nodeIndices[0].index] = Node(nodeIndices[0].node, nodeIndices[1].node.MeshIndex);
        nodes[nodeIndices[1].index] = Node(nodeIndices[1].node, nodeIndices[0].node.MeshIndex);
        Reject(Copy(document, nodes: nodes), expected, "mesh/skin/role binding");

        MaterialControls(document, expected);
        TextureControls(document, expected);
        var provenance = document.NativeStates.First(static row => row.Kind == "bmt.nif.primitive");
        Reject(Copy(document, native: document.NativeStates.Where(row => row != provenance)), expected, "provenance membership");
        var payload = JsonNode.Parse(provenance.PayloadJson)!.AsObject();
        payload["dataBlock"] = 129;
        var changed = new SceneNativeState(provenance.Target, provenance.Kind, provenance.Version, payload.ToJsonString(),
            provenance.SourceLocation, provenance.CopyRawContent());
        Reject(Copy(document, native: document.NativeStates.Select(row => row == provenance ? changed : row)), expected, "provenance identity");
        CoverageControls(result.Coverage, expected);
        SourceControls(expected);
        Cut2NifK1RetainedControls.AssertNativeAndComponents(document, expected);
    }

    private static void MaterialControls(ModelDocument document, JsonObject expected)
    {
        var material = document.Materials[0];
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        var baseLayer = source.Layers[0];
        var normal = source.Layers[1];
        Reject(Material(document, layers: [Layer(baseLayer, binding: baseLayer.Binding with { ImageIndex = 1 }),
            Layer(normal, binding: normal.Binding with { ImageIndex = 0 })]), expected, "source binding");
        Reject(Material(document, layers: [Layer(baseLayer, binding: baseLayer.Binding with { TextureCoordinateSet = 1 }), normal]), expected, "source binding");
        Reject(Material(document, layers: [Layer(baseLayer, binding: baseLayer.Binding with
        { Transform = new SceneTextureTransform(Vector2.Zero, Vector2.One, 0) { TextureCoordinateOverride = 1 } }), normal]), expected, "source binding");
        Reject(Material(document, layers: [Layer(baseLayer, role: SceneTextureLayerRole.Normal), normal]), expected, "source binding");
        Reject(Material(document, layers: [Layer(baseLayer, constant: new Vector4(1, 1, 1, 0.5f)), normal]), expected, "modulation equation");
        Reject(Material(document, layers: [Layer(baseLayer, swizzle: new SceneTextureSwizzle(SceneTextureChannel.Blue,
            SceneTextureChannel.Green, SceneTextureChannel.Red, SceneTextureChannel.Alpha)), normal]), expected, "source binding");
        var replacement = new SceneBlendEquation(SceneBlendTerm.One, SceneBlendTerm.Zero, clamp: false);
        Reject(Material(document, layers: [Layer(baseLayer, color: replacement), normal]), expected, "modulation equation");
        Reject(Material(document, layers: [Layer(baseLayer, alpha: replacement), normal]), expected, "modulation equation");
        Reject(Material(document, layers: [baseLayer]), expected, "layer membership");
        Reject(Material(document, layers: [baseLayer, normal, Layer(normal, role: SceneTextureLayerRole.Specular)]), expected, "layer membership");
        Reject(Material(document, baseColor: source.BaseColor with { X = float.BitIncrement(source.BaseColor.X) }), expected, "factor bits");
        var state = Assert.IsType<SceneRenderState>(material.RenderState);
        var blend = Assert.IsType<SceneBlendState>(state.Blend);
        Reject(Material(document, state: new SceneRenderState(new SceneBlendState(blend.ColorEquation, blend.AlphaEquation, false),
            state.AlphaTest, state.Depth, state.Stencil, state.Cull, state.FrontFace, state.DrawOrder)), expected, "alpha blend/test/order");
        Reject(Material(document, state: new SceneRenderState(state.Blend,
            new SceneAlphaTest(SceneCompareFunction.Always, 0, 0, true), state.Depth, state.Stencil,
            state.Cull, state.FrontFace, state.DrawOrder)), expected, "alpha blend/test/order");
        Reject(Material(document, state: new SceneRenderState(state.Blend, state.AlphaTest, state.Depth,
            new SceneStencilState(SceneStencilDrawMode.Clockwise, state.Stencil!.Test), state.Cull, state.FrontFace,
            state.DrawOrder)), expected, "disabled stencil");
    }

    private static void TextureControls(ModelDocument document, JsonObject expected)
    {
        var sampler = document.Samplers[0];
        Reject(Copy(document, samplers: [sampler with { WrapV = SceneTextureWrap.ClampToEdge }]), expected, "sampler wrap/filter");
        Reject(Copy(document, samplers: [sampler with { MinFilter = SceneTextureFilter.Linear }]), expected, "sampler wrap/filter");
        Reject(Copy(document, images: [document.Images[1], document.Images[0]]), expected, "exact source bytes/path/origin");
        var image = document.Images[0];
        var source = Assert.IsType<SceneImageSource>(image.Source);
        var bytes = source.Original!.CopyContent();
        bytes[^1] ^= 1;
        var altered = new SceneImage(image.Name, new SceneImageSource(source.Container, source.Descriptor,
            new SceneImagePayload("dds", bytes), source.Location, origin: source.Origin));
        Reject(Copy(document, images: [altered, document.Images[1]]), expected, "exact source bytes/path/origin");
        var normal = document.Images[1];
        source = normal.Source!;
        altered = new SceneImage(normal.Name, new SceneImageSource(source.Container, source.Descriptor, source.Original,
            source.Location, origin: SceneImageOrigin.SourceReference));
        Reject(Copy(document, images: [image, altered]), expected, "exact source bytes/path/origin");
        var d = source.Descriptor;
        var descriptor = new SceneTextureDescriptor(d.Width, d.Height, d.Depth, d.ArrayLayers, d.IsCube, d.MipLevels,
            d.PixelFormatNamespace, d.PixelFormatCode, d.BitsPerPixel, d.Channels, d.Compression, d.ColorSpace,
            d.ColorSpaceProvenance, d.ColorSpaceEvidence, SceneAlphaMeaning.Straight, d.Layout);
        altered = new SceneImage(normal.Name, new SceneImageSource(source.Container, descriptor, source.Original,
            source.Location, origin: source.Origin));
        Reject(Copy(document, images: [image, altered]), expected, "descriptor numeric/alpha/mip domain");
    }

    private static void CoverageControls(ModelSourceCoverage coverage, JsonObject expected)
    {
        var typed = coverage.Classifications.Single(static row => row.ElementIdentity == "block:58");
        var native = coverage.Classifications.First(static row => row.Reason == "Havok (later-cut 2)");
        var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == typed
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, native.Reason)
                : row == native ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed) : row));
        Assert.Equal(coverage.TypedCount, changed.TypedCount);
        Assert.Equal(2, Cut2NifK1StormSource.Classifications(changed, expected).Count);
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == native
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data") : row));
        Assert.Single(Cut2NifK1StormSource.Classifications(changed, expected));
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == typed
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Dropped, "control") : row));
        Assert.Single(Cut2NifK1StormSource.Classifications(changed, expected));
    }

    private static void SourceControls(JsonObject expected)
    {
        Action<JsonObject>[] mutations =
        [
            source => source["sourceFields"]!["55"]!["fields"]!["data"] = 60,
            source => source["sourceFields"]!["55"]!["fields"]!["properties"] = new JsonArray(),
            // The per-shape link order is exact: the first shape's order on a shared shape, and the shared order on the
            // first shape, are both refused although each keeps the same four property blocks.
            source => source["sourceFields"]!["127"]!["fields"]!["properties"] = new JsonArray(61, 60, 59, 57),
            source => source["sourceFields"]!["55"]!["fields"]!["properties"] = new JsonArray(57, 59, 60, 61),
            source => source["sourceFields"]!["62"]!["fields"]!["payload"]!["triangles"]![0] = 421,
            source => source["sourceFields"]!["62"]!["fields"]!["payload"]!["uvBits"]!.AsArray().RemoveAt(0),
            source => source["sourceFields"]!["57"]!["fields"]!["maps"]!["base"]!["source"] = 60,
            source => source["sourceFields"]!["56"]!["fields"]!["interpolator"] = 58,
            source => source["sourceFields"]!["56"]!["fields"]!["startTimeBits"] = 0U,
            source => source["sourceFields"]!["56"]!["fields"]!["target"] = 3,
            source => source["sourceFields"]!["0"]!["fields"]!["extraData"] = new JsonArray()
        ];
        foreach (var mutation in mutations)
        {
            var changed = expected.DeepClone().AsObject();
            mutation(changed);
            Assert.Throws<InvalidDataException>(() => Cut2NifK1StormSource.Derive(changed));
        }
    }

    private static void Reject(ModelDocument changed, JsonObject expected, string category) =>
        Assert.Contains(Cut2NifK1StormComparisons.Content(changed, expected),
            difference => difference.Contains(category, StringComparison.Ordinal));

    private static ModelDocument Material(ModelDocument document, IEnumerable<SceneTextureLayer>? layers = null,
        Vector4? baseColor = null, SceneRenderState? state = null)
    {
        var material = document.Materials[0];
        var s = material.Source!;
        var source = new SceneMaterialSource(baseColor ?? s.BaseColor, s.Unlit, s.LightingModel, layers ?? s.Layers,
            s.AmbientColor, s.SpecularColor, s.Glossiness, s.EmissiveColor, s.EmissiveMultiplier, s.IndexOfRefraction,
            s.MetallicFactor, s.RoughnessFactor, s.SpecularFactor, s.NormalScale, s.OcclusionStrength, s.NormalGreen,
            s.RequiredPreparation, s.TransmissionFactor);
        return Copy(document, materials: [SceneMaterial.FromSource(material.Name, source, state ?? material.RenderState)]);
    }

    private static SceneTextureLayer Layer(SceneTextureLayer source, SceneTextureBinding? binding = null,
        SceneTextureLayerRole? role = null, Vector4? constant = null, SceneTextureSwizzle? swizzle = null,
        SceneBlendEquation? color = null, SceneBlendEquation? alpha = null) =>
        new(role ?? source.Role, binding ?? source.Binding, swizzle ?? source.Swizzle, color ?? source.ColorOp,
            alpha ?? source.AlphaOp, source.ResultScale, constant ?? source.Constant, source.ClampResult);

    private static ModelDocument WithPrimitive(ModelDocument document, ScenePrimitive primitive) =>
        Copy(document, meshes: document.Meshes.Select((mesh, index) => index == 0
            ? new SceneMesh(mesh.Name, [primitive], mesh.ExtrasJson, mesh.MorphWeights) : mesh));

    private static ModelDocument Copy(ModelDocument source, IEnumerable<SceneNode>? nodes = null,
        IEnumerable<SceneMesh>? meshes = null, IEnumerable<SceneMaterial>? materials = null,
        IEnumerable<SceneImage>? images = null, IEnumerable<SceneSampler>? samplers = null, IEnumerable<SceneNativeState>? native = null) =>
        new(source.SourceFormat, source.Name, source.Scenes, nodes ?? source.Nodes, meshes ?? source.Meshes,
            materials ?? source.Materials, images ?? source.Images, samplers ?? source.Samplers, source.Animations,
            source.DefaultSceneIndex, source.SourceIdentity, source.ExtrasJson, source.Skins, source.Diagnostics, source.Units,
            source.SourceBasis, native ?? source.NativeStates, source.LayerSets, source.Palettes, source.Cameras);

    private static ScenePrimitive Primitive(ScenePrimitive source, IEnumerable<SceneVertex>? vertices = null,
        IEnumerable<int>? indices = null, bool removeMaterial = false, ScenePrimitivePurpose? purpose = null) =>
        new(source.Name, vertices ?? source.Vertices, indices ?? source.Indices, removeMaterial ? null : source.MaterialIndex,
            source.ColorEncoding, source.MorphTargets, source.ExtrasJson, source.SkinInfluences, source.Tangents,
            source.AdditionalTextureCoordinates, source.NormalMode)
        {
            Faces = source.Faces, PointIndices = source.PointIndices, Attributes = source.Attributes,
            PrimaryColorAttributeIndex = source.PrimaryColorAttributeIndex, Purpose = purpose ?? source.Purpose,
            NormalProvenance = source.NormalProvenance
        };

    private static SceneNode Node(SceneNode source, int? mesh) =>
        new(source.Name, source.LocalTrs!.Value, source.Children, mesh, source.ExtrasJson, source.SkinIndex,
            source.Presentation, source.MorphWeights, source.CameraIndex)
        {
            Role = source.Role, Visible = source.Visible, WorldComposition = source.WorldComposition,
            RestPoseProvenance = source.RestPoseProvenance, RigidSkinBinding = source.RigidSkinBinding, Billboard = source.Billboard
        };
}
