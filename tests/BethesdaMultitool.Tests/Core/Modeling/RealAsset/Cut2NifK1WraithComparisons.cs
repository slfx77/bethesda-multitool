using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifK1WraithSource;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Source-derived cloak geometry and resources, with explicit native-only particle and morph animation limits.</summary>
internal static class Cut2NifK1WraithComparisons
{
    public static List<string> Content(ModelDocument document, JsonObject expectation)
    {
        var source = Derive(expectation);
        var problems = new List<string>();
        if (document.Nodes.Count != 94 || document.Meshes.Count != 1 || document.Materials.Count != 1 ||
            document.Images.Count != 2 || document.Samplers.Count != 1)
        { problems.Add("source node/mesh/material/image/sampler membership"); return problems; }
        if (document.Skins.Count != 0 || document.Cameras.Count != 0 || document.LayerSets.Count != 0 || document.Palettes.Count != 0)
            problems.Add("invented skin/camera/layer/palette");
        for (var node = 0; node < document.Nodes.Count; node++)
        {
            var value = document.Nodes[node];
            var role = Text(source.Fields[Key(source.Placements[node])]!["fields"]!["type"]) == "NiParticleSystem"
                ? SceneNodeRole.Helper : SceneNodeRole.Transform;
            if (value.MeshIndex != (node == source.MeshNode ? 0 : (int?)null) || value.Role != role || !value.Visible ||
                value.SkinIndex is not null || value.CameraIndex is not null || value.MorphWeights is not null ||
                value.RigidSkinBinding is not null || value.Billboard is not null || value.Presentation is not null ||
                value.WorldComposition != SceneWorldComposition.Standard || value.RestPoseProvenance is not null)
                problems.Add($"node {node}: source mesh/skin/role binding");
        }
        var mesh = document.Meshes[0];
        if (mesh.Name != Text(source.Fields["393"]!["fields"]!["name"]) || mesh.MorphWeights is not null || mesh.Primitives.Count != 1)
        { problems.Add("source primitive identity"); return problems; }
        var primitive = mesh.Primitives[0];
        if (primitive.Name != "block:409" || primitive.MaterialIndex != 0) problems.Add("source material/data binding");
        if (primitive.Vertices.Count != 278 || !primitive.Indices.SequenceEqual(source.Triangles))
            problems.Add("source vertices/triangles with strip-start parity");
        var payload = source.Fields["409"]!["fields"]!["payload"]!;
        var positions = Words(payload["positionsBits"]); var normals = Words(payload["normalsBits"]); var uvs = Words(payload["uvBits"]);
        for (var vertex = 0; vertex < Math.Min(278, primitive.Vertices.Count); vertex++)
        {
            var v = primitive.Vertices[vertex];
            if (!Bits(v.Position).SequenceEqual(positions.AsSpan(vertex * 3, 3).ToArray())) problems.Add("position bits");
            if (!Bits(v.Normal).SequenceEqual(normals.AsSpan(vertex * 3, 3).ToArray())) problems.Add("normal bits");
            if (!Bits(v.TexCoord).SequenceEqual(uvs.AsSpan(vertex * 2, 2).ToArray())) problems.Add("UV bits without V flip");
            if (v.Color != Vector4.One) problems.Add("invented vertex color");
        }
        if (primitive.ColorEncoding != SceneColorEncoding.FloatingPoint || primitive.Attributes.Count != 0 ||
            primitive.PrimaryColorAttributeIndex is not null || primitive.Tangents is not null ||
            primitive.AdditionalTextureCoordinates.Count != 0 || primitive.SkinInfluences is not null ||
            primitive.Faces is not null || primitive.PointIndices is not null || primitive.Purpose != ScenePrimitivePurpose.Render ||
            primitive.NormalMode != SceneNormalMode.Vertex || primitive.NormalProvenance?.Kind != SceneNormalProvenanceKind.Authored)
            problems.Add("invented or missing geometry declarations");
        if (primitive.MorphTargets.Count != 5) problems.Add("source morph target membership");
        for (var target = 0; target < Math.Min(5, primitive.MorphTargets.Count); target++)
        {
            var actual = primitive.MorphTargets[target];
            var expected = source.Fields["396"]!["fields"]!["payload"]!["morphs"]![target + 1]!;
            if (actual.Name != Text(expected["name"]) || actual.PositionDeltas.Count != 278 ||
                actual.NormalDeltas is not null || actual.TangentDeltas is not null || actual.AbsolutePositions is not null ||
                !actual.PositionDeltas.SelectMany(static v => Bits(v)).SequenceEqual(Words(expected["vectorsBits"])))
                problems.Add($"target {target}: exact relative morph identity/value/domain");
        }
        var rows = document.NativeStates.Where(static r => r.Kind == "bmt.nif.primitive").ToArray();
        if (rows.Length != 1) problems.Add("source primitive provenance membership");
        else
        {
            var row = rows[0]; var p = JsonNode.Parse(row.PayloadJson)!; var triangles = p["triangles"]!;
            var layout = expectation["blockLayout"]![409]!;
            var points = payload["strips"]![0]!.AsArray().Select(static n => Int(n)).ToArray();
            var dropped = Enumerable.Range(0, 753).Where(i => points[i] == points[i + 1] || points[i] == points[i + 2] || points[i + 1] == points[i + 2]).ToArray();
            if (row.Target != new SceneElementRef(SceneElementKind.Primitive, 0, 0) || row.Version != 1 ||
                row.SourceLocation is not { SourceIdentity: "memory" } location || location.ElementIdentity != "block:409" ||
                location.AssetReference != Cut2NifK1NativeIdentity.Reference(expectation) ||
                location.ByteOffset != layout[0]!.GetValue<long>() || location.ByteLength != layout[1]!.GetValue<long>() ||
                Int(p["geometryBlock"]) != 393 || Int(p["dataBlock"]) != 409 || Int(p["material"]) != 0 ||
                !p["nodes"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { source.MeshNode }) ||
                p["uvVFlip"]!.GetValue<bool>() || Int(p["uvSets"]) != 1 || Text(triangles["form"]) != "strips" ||
                Int(triangles["numTriangles"]) != 753 || Int(triangles["stored"]) != 753 || Int(triangles["kept"]) != 459 ||
                Int(triangles["droppedRepeatedIndex"]) != 294 || !DroppedOrdinals(triangles["droppedOrdinals"], dropped))
                problems.Add("source primitive provenance identity/count/UV mismatch");
        }
        CompareMaterial(document.Materials[0], source.Fields["405"]!["fields"]!, problems);
        var sampler = document.Samplers[0];
        if (sampler.WrapU != SceneTextureWrap.Repeat || sampler.WrapV != SceneTextureWrap.Repeat ||
            sampler.MinFilter != SceneTextureFilter.LinearMipmapLinear || sampler.MagFilter != SceneTextureFilter.Linear)
            problems.Add("source sampler wrap/filter");
        for (var image = 0; image < 2; image++) CompareImage(document.Images[image], image, problems);
        return problems;
    }
    private static void CompareMaterial(SceneMaterial material, JsonNode expected, List<string> problems)
    {
        var source = material.Source;
        if (source is null) { problems.Add("source material missing"); return; }
        if (material.Name != Text(expected["name"]) ||
            !Bits(source.BaseColor).SequenceEqual(Words(expected["diffuseBits"]).Append(U(expected["alphaBits"]))) ||
            !Equal(source.AmbientColor, expected["ambientBits"]) || !Equal(source.SpecularColor, expected["specularBits"]) ||
            !Equal(source.EmissiveColor, expected["emissiveBits"]) || source.Glossiness is not { } gloss ||
            BitConverter.SingleToUInt32Bits(gloss) != U(expected["glossinessBits"]))
            problems.Add("source material factor bits");
        if (source.Unlit || source.LightingModel != SceneLightingModel.BlinnPhong || source.EmissiveMultiplier is not null ||
            source.RequiredPreparation is not null || source.IndexOfRefraction is not null || source.MetallicFactor is not null ||
            source.RoughnessFactor is not null || source.SpecularFactor is not null || source.NormalScale is not null ||
            source.OcclusionStrength is not null || source.TransmissionFactor is not null ||
            source.NormalGreen is not { Green: SceneNormalGreen.Down, Provenance: SceneValueProvenance.Assumed } normalGreen ||
            string.IsNullOrWhiteSpace(normalGreen.Evidence))
            problems.Add("source material declarations or convention provenance");
        if (source.Layers.Count != 2) problems.Add("source layer membership: base and optional measured normal only");
        for (var layer = 0; layer < Math.Min(source.Layers.Count, 2); layer++)
        {
            var value = source.Layers[layer];
            if (value.Role != (layer == 0 ? SceneTextureLayerRole.BaseColor : SceneTextureLayerRole.Normal) ||
                value.Binding.ImageIndex != layer || value.Binding.SamplerIndex != 0 || value.Binding.TextureCoordinateSet != 0 ||
                value.Binding.Transform is not null || value.Swizzle != SceneTextureSwizzle.Identity ||
                value.Constant != Vector4.One || value.ResultScale != Vector4.One || value.ClampResult ||
                !Product(value.ColorOp) || !Product(value.AlphaOp))
                problems.Add($"layer {layer}: source binding, channel or modulation equation");
        }
        var state = material.RenderState;
        if (state is null) { problems.Add("source render state missing"); return; }
        if (state.Blend is not { Enabled: true } blend || !AlphaBlend(blend.ColorEquation) || !AlphaBlend(blend.AlphaEquation) ||
            state.AlphaTest is not { Enabled: true, Compare: SceneCompareFunction.Greater, RawReference: 0 } alpha ||
            !alpha.Reference.Equals(0d) || state.DrawOrder is not { Priority: 0, Sort: SceneDrawSort.BackToFront })
            problems.Add("source alpha blend/test/order");
        if (state.Stencil is not null) problems.Add("invented source stencil");
        if (state.Cull is not null || state.FrontFace is not null || state.Depth is not null ||
            state.VertexColorUse is not null || state.ViewAngleOpacity is not null)
            problems.Add("invented source render state");
    }

    private static void CompareImage(SceneImage image, int index, List<string> problems)
    {
        var expected = Cut2NifK1WraithExpectations.Textures[index];
        var source = image.Source;
        if (source is null || source.Original is not { } original) { problems.Add($"image {index}: original resource missing"); return; }
        if (image.Name != (index == 0 ? @"textures\creatures\wraith\Wraith.dds" : expected.Path) || source.Container != "dds" || original.Container != "dds" ||
            original.ByteLength != expected.Size || original.Sha256 != expected.Sha256 ||
            Convert.ToHexStringLower(SHA256.HashData(original.Content)) != expected.Sha256 ||
            source.Location is not { SourceIdentity: "memory" } location ||
            location.AssetReference != new AssetReference("memory", expected.Path) ||
            source.Origin != (index == 0 ? SceneImageOrigin.SourceReference : SceneImageOrigin.PlatformCompanion))
            problems.Add($"image {index}: exact source bytes/path/origin");
        var descriptor = source.Descriptor;
        if (descriptor.Width != 1024 || descriptor.Height != 1024 || descriptor.Depth is not null ||
            descriptor.ArrayLayers is not null || descriptor.IsCube != false || descriptor.Layout != "linear" ||
            descriptor.PixelFormatNamespace != "FourCC" || descriptor.PixelFormatCode != "DXT5" ||
            descriptor.Compression != "BC3" ||
            !descriptor.BitsPerPixel.Equals((double?)8d) ||
            descriptor.Channels != SceneTextureChannels.Rgba ||
            descriptor.ColorSpace != SceneColorSpace.Unknown || descriptor.ColorSpaceProvenance != SceneValueProvenance.Unknown ||
            descriptor.ColorSpaceEvidence is not null || descriptor.AlphaMeaning != SceneAlphaMeaning.Unknown || descriptor.MipLevels.Count != 11)
            problems.Add($"image {index}: source descriptor numeric/alpha/mip domain");
        for (var mip = 0; mip < descriptor.MipLevels.Count; mip++)
        {
            var level = descriptor.MipLevels[mip];
            if (level.Level != mip || level.Width != Math.Max(1, 1024 >> mip) || level.Height != Math.Max(1, 1024 >> mip) ||
                level.Depth is not null || level.Presence != SceneTextureMipPresence.Authored)
                problems.Add($"image {index} mip {mip}: complete original source extent");
        }
        if (image.MipLevels.Count != 0 || source.StandardPayload is not null || source.Derivation is not null ||
            source.DisplayTransforms.Count != 0 || source.MissingReason is not null || source.PaletteIndex is not null)
            problems.Add($"image {index}: invented decoded/replacement resource");
    }

    // This pinned strip has 294 repeated-index windows. Native reporting bounds lists over 64
    // as count + SHA256 of ordered int32-le words. Its report is compared, never used as authority.
    private static bool DroppedOrdinals(JsonNode? actual, int[] expected)
    {
        if (actual is not JsonObject { Count: 3 } row || row["count"] is not JsonValue count ||
            !count.TryGetValue<int>(out var length) || length != expected.Length ||
            row["hashOf"] is not JsonValue encoding || !encoding.TryGetValue<string>(out var hashOf) || hashOf != "int32-le" ||
            row["sha256"] is not JsonValue digest || !digest.TryGetValue<string>(out var sha256)) return false;
        var bytes = new byte[expected.Length * 4];
        for (var i = 0; i < expected.Length; i++) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4, 4), expected[i]);
        return sha256 == Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
    private static bool Product(SceneBlendEquation equation) => equation.Operation == SceneBlendOperation.Add && !equation.Clamp &&
        Term(equation.SourceFactor, Vector4.Zero, Vector4.One, SceneBlendInput.DestinationColor) &&
        Term(equation.DestinationFactor, Vector4.Zero, Vector4.Zero, SceneBlendInput.Zero);

    private static bool AlphaBlend(SceneBlendEquation equation) => equation.Operation == SceneBlendOperation.Add && equation.Clamp &&
        Term(equation.SourceFactor, Vector4.Zero, Vector4.One, SceneBlendInput.SourceAlpha) &&
        Term(equation.DestinationFactor, Vector4.One, -Vector4.One, SceneBlendInput.SourceAlpha);

    private static bool Term(SceneBlendTerm term, Vector4 constant, Vector4 scale, SceneBlendInput input) =>
        term.Constant == constant && term.Scale == scale && term.Input == input;
    private static bool Equal(Vector3? actual, JsonNode? expected) => actual is { } v && Bits(v).SequenceEqual(Words(expected));
    private static uint[] Bits(Vector2 v) => [BitConverter.SingleToUInt32Bits(v.X), BitConverter.SingleToUInt32Bits(v.Y)];
    private static uint[] Bits(Vector3 v) => [BitConverter.SingleToUInt32Bits(v.X), BitConverter.SingleToUInt32Bits(v.Y), BitConverter.SingleToUInt32Bits(v.Z)];
    private static uint[] Bits(Vector4 v) => [BitConverter.SingleToUInt32Bits(v.X), BitConverter.SingleToUInt32Bits(v.Y), BitConverter.SingleToUInt32Bits(v.Z), BitConverter.SingleToUInt32Bits(v.W)];
}
