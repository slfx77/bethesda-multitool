using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Discriminating source, same-count binding, numeric and resource controls for the wraith migration.</summary>
internal static class Cut2NifK1WraithControls
{
    /// <summary>All mutations must fail an independently source-derived comparison before the stale row can be replaced.</summary>
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var document = result.Document;
        Reject(Copy(document, meshes: document.Meshes.Skip(1)), expected, "membership");
        Reject(Copy(document, images: document.Images.Skip(1)), expected, "membership");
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
        var nodes = document.Nodes.ToArray();
        var meshNode = Array.FindIndex(nodes, static n => n.MeshIndex == 0);
        var helper = Array.FindIndex(nodes, static n => n.Role == SceneNodeRole.Helper);
        Assert.True(meshNode >= 0 && helper >= 0);
        nodes[meshNode] = Node(nodes[meshNode], null); nodes[helper] = Node(nodes[helper], 0);
        Reject(Copy(document, nodes: nodes), expected, "mesh/skin/role binding");
        Reject(WithPrimitive(document, Primitive(primitive, morphs: primitive.MorphTargets.Skip(1))), expected, "morph target membership");
        var morphs = primitive.MorphTargets.ToArray();
        (morphs[0], morphs[1]) = (morphs[1], morphs[0]);
        Reject(WithPrimitive(document, Primitive(primitive, morphs: morphs)), expected, "morph identity/value/domain");
        morphs = primitive.MorphTargets.ToArray();
        var delta = morphs[0].PositionDeltas.ToArray(); delta[0] = delta[0] with { X = float.BitIncrement(delta[0].X) };
        morphs[0] = new SceneMorphTarget(morphs[0].Name, delta);
        Reject(WithPrimitive(document, Primitive(primitive, morphs: morphs)), expected, "morph identity/value/domain");
        morphs = primitive.MorphTargets.ToArray();
        morphs[0] = new SceneMorphTarget(morphs[0].Name, [], absolutePositions: morphs[0].PositionDeltas);
        Reject(WithPrimitive(document, Primitive(primitive, morphs: morphs)), expected, "morph identity/value/domain");
        MaterialControls(document, expected);
        TextureControls(document, expected);
        var provenance = document.NativeStates.First(static row => row.Kind == "bmt.nif.primitive");
        Reject(Copy(document, native: document.NativeStates.Where(row => row != provenance)), expected, "provenance membership");
        var payload = JsonNode.Parse(provenance.PayloadJson)!.AsObject();
        payload["dataBlock"] = 396;
        var changed = new SceneNativeState(provenance.Target, provenance.Kind, provenance.Version, payload.ToJsonString(),
            provenance.SourceLocation, provenance.CopyRawContent());
        Reject(Copy(document, native: document.NativeStates.Select(row => row == provenance ? changed : row)), expected, "provenance identity");
        SummaryControls(document, expected);
        CoverageControls(result.Coverage, expected);
        SourceControls(expected);
        Cut2NifK1WraithAnimationControls.AssertAll(document, expected);
        foreach (var block in new[] { 395, 397, 398, 399, 400, 401, 402, 403, 404 })
        {
            var row = document.NativeStates.Single(r => r.Kind == "bmt.nif.block" && r.SourceLocation?.ElementIdentity == "block:" + block);
            Assert.NotEmpty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates.Where(r => r != row), expected));
            var raw = row.CopyRawContent(); raw[^1] ^= 1;
            var changedRow = new SceneNativeState(row.Target, row.Kind, row.Version, row.PayloadJson, row.SourceLocation, raw);
            Assert.NotEmpty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates.Select(r => r == row ? changedRow : r), expected));
        }
        Cut2NifK1RetainedControls.AssertNativeAndComponents(document, expected);
    }

    private static void SummaryControls(ModelDocument document, JsonObject expected)
    {
        var points = expected["sourceFields"]!["409"]!["fields"]!["payload"]!["strips"]![0]!.AsArray()
            .Select(static value => value!.GetValue<int>()).ToArray();
        var ordinals = Enumerable.Range(0, points.Length - 2).Where(i => points[i] == points[i + 1] ||
            points[i] == points[i + 2] || points[i + 1] == points[i + 2]).ToArray();
        Assert.Equal(294, ordinals.Length);
        var row = document.NativeStates.Single(static r => r.Kind == "bmt.nif.primitive");
        foreach (var mode in new[] { "count", "encoding", "missing", "array", "swapped", "changed" })
        {
            var payload = JsonNode.Parse(row.PayloadJson)!;
            var summary = payload["triangles"]!["droppedOrdinals"]!;
            if (mode == "count") summary["count"] = ordinals.Length - 1;
            else if (mode == "encoding") summary["hashOf"] = "uint16-le";
            else if (mode == "missing") payload["triangles"]!["droppedOrdinals"] = null;
            else if (mode == "array") payload["triangles"]!["droppedOrdinals"] = new JsonArray(ordinals.Select(static n => (JsonNode?)JsonValue.Create(n)).ToArray());
            else
            {
                var altered = ordinals.ToArray();
                if (mode == "swapped") (altered[0], altered[1]) = (altered[1], altered[0]);
                else
                {
                    // Change a valid ordinal into the following non-dropped window, preserving sorted order and count.
                    var index = Array.FindIndex(altered, value => value < points.Length - 3 && !ordinals.Contains(value + 1));
                    Assert.True(index >= 0); altered[index]++;
                }
                Assert.Equal(ordinals.Length, altered.Length);
                Assert.False(ordinals.SequenceEqual(altered));
                // BinaryWriter's documented little-endian Int32 encoding is independent of the comparer helper.
                using var bytes = new MemoryStream();
                using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
                    foreach (var ordinal in altered) writer.Write(ordinal);
                payload["triangles"]!["droppedOrdinals"] = new JsonObject
                {
                    ["count"] = altered.Length, ["hashOf"] = "int32-le",
                    ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()))
                };
                Assert.Equal(294, payload["triangles"]!["droppedRepeatedIndex"]!.GetValue<int>());
                Assert.Equal(294, payload["triangles"]!["droppedOrdinals"]!["count"]!.GetValue<int>());
            }
            var changed = new SceneNativeState(row.Target, row.Kind, row.Version, payload.ToJsonString(),
                row.SourceLocation, row.CopyRawContent());
            Reject(Copy(document, native: document.NativeStates.Select(r => r == row ? changed : r)), expected, "provenance identity");
        }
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
            new SceneAlphaTest(SceneCompareFunction.Greater, 0, 0, false), state.Depth, state.Stencil,
            state.Cull, state.FrontFace, state.DrawOrder)), expected, "alpha blend/test/order");
        Reject(Material(document, state: new SceneRenderState(state.Blend, state.AlphaTest, state.Depth,
            new SceneStencilState(SceneStencilDrawMode.Clockwise), state.Cull, state.FrontFace,
            state.DrawOrder)), expected, "invented source stencil");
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
        var typed = coverage.Classifications.Single(static row => row.ElementIdentity == "block:408");
        var native = coverage.Classifications.First(static row => row.Reason == "Havok (later-cut 2)");
        var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == typed
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, native.Reason)
                : row == native ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed) : row));
        Assert.Equal(coverage.TypedCount, changed.TypedCount);
        Assert.Equal(2, Cut2NifK1WraithSource.Classifications(changed, expected).Count);
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == native
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data") : row));
        Assert.Single(Cut2NifK1WraithSource.Classifications(changed, expected));
        var morpher = coverage.Classifications.Single(static row => row.ElementIdentity == "block:395");
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == morpher
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly,
                    "Base weight: no effect under relative targets (RE-23)") : row));
        Assert.Single(Cut2NifK1WraithSource.Classifications(changed, expected));
        var morphData = coverage.Classifications.Single(static row => row.ElementIdentity == "block:396");
        var baseInterpolator = coverage.Classifications.Single(static row => row.ElementIdentity == "block:397");
        Assert.Equal(Cut2NifK1LegacyMorphExpectations.BaseReason, baseInterpolator.Reason);
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == baseInterpolator
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed)
                : row == morphData ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly,
                    baseInterpolator.Reason) : row));
        Assert.Equal(coverage.TypedCount, changed.TypedCount);
        Assert.Equal(2, Cut2NifK1WraithSource.Classifications(changed, expected).Count);
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == typed
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Dropped, "control") : row));
        Assert.Single(Cut2NifK1WraithSource.Classifications(changed, expected));
    }

    private static void SourceControls(JsonObject expected)
    {
        Action<JsonObject>[] mutations =
        [
            source => source["sourceFields"]!["393"]!["fields"]!["data"] = 396,
            source => source["sourceFields"]!["393"]!["fields"]!["properties"] = new JsonArray(),
            source => source["sourceFields"]!["409"]!["fields"]!["payload"]!["strips"]![0]![0] = 999,
            source => source["sourceFields"]!["409"]!["fields"]!["payload"]!["uvBits"]!.AsArray().RemoveAt(0),
            source => source["sourceFields"]!["407"]!["fields"]!["maps"]!["base"]!["source"] = 405,
            source => source["sourceFields"]!["7"]!["fields"]!["data"] = 404,
            source => source["sourceFields"]!["6"]!["fields"]!["startTimeBits"] = 0x7f7fffffU,
            source => source["sourceFields"]!["6"]!["fields"]!["target"] = 416,
            source => source["sourceFields"]!["0"]!["fields"]!["extraData"] = new JsonArray(),
            source => source["sourceFields"]!["396"]!["fields"]!["relativeTargets"] = 0,
            source => source["sourceFields"]!["396"]!["fields"]!["payload"]!["morphs"]![0]!["vectorsBits"]![0] = 0U,
            source => source["sourceFields"]!["395"]!["fields"]!["interpolators"]![1]!["interpolator"] = 403,
            source => source["sourceFields"]!["393"]!["fields"]!["flags"] = 15,
            source => source["sourceFields"]!["61"]!["fields"]!["modifiers"] = new JsonArray()
        ];
        foreach (var mutation in mutations)
        {
            var changed = expected.DeepClone().AsObject();
            mutation(changed);
            Assert.Throws<InvalidDataException>(() => Cut2NifK1WraithSource.Derive(changed));
        }
    }

    private static void Reject(ModelDocument changed, JsonObject expected, string category) =>
        Assert.Contains(Cut2NifK1WraithComparisons.Content(changed, expected),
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
        IEnumerable<int>? indices = null, bool removeMaterial = false, ScenePrimitivePurpose? purpose = null,
        IEnumerable<SceneMorphTarget>? morphs = null) =>
        new(source.Name, vertices ?? source.Vertices, indices ?? source.Indices, removeMaterial ? null : source.MaterialIndex,
            source.ColorEncoding, morphs ?? source.MorphTargets, source.ExtrasJson, source.SkinInfluences, source.Tangents,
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
