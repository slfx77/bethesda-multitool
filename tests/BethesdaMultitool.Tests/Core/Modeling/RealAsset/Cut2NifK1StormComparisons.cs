using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifK1StormSource;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Exact source geometry, binding and resource checks; output metadata can only agree, never authorize omission.</summary>
internal static class Cut2NifK1StormComparisons
{
    /// <summary>Compares all declared drawable values and their source-derived placement/resource identities.</summary>
    public static List<string> Content(ModelDocument document, JsonObject expectation)
    {
        var source = Derive(expectation);
        var problems = new List<string>();
        if (document.Nodes.Count != 152 || document.Meshes.Count != 53 || document.Materials.Count != 1 ||
            document.Images.Count != 2 || document.Samplers.Count != 1)
        {
            problems.Add("source node/mesh/material/image/sampler membership");
            return problems;
        }
        if (document.Animations.Count != 0 || document.Skins.Count != 0 || document.Cameras.Count != 0 ||
            document.LayerSets.Count != 0 || document.Palettes.Count != 0)
            problems.Add("invented animation/skin/camera/layer/palette");
        var meshByNode = source.Drawables.Select(static (shape, mesh) => (shape.Node, mesh))
            .ToDictionary(static pair => pair.Node, static pair => pair.mesh);
        for (var node = 0; node < document.Nodes.Count; node++)
        {
            var value = document.Nodes[node];
            if (value.MeshIndex != (meshByNode.TryGetValue(node, out var mesh) ? mesh : (int?)null) ||
                value.SkinIndex is not null || value.CameraIndex is not null || value.MorphWeights is not null ||
                value.RigidSkinBinding is not null || value.Role != SceneNodeRole.Transform || !value.Visible ||
                value.Billboard is not null || value.Presentation is not null ||
                value.WorldComposition != SceneWorldComposition.Standard || value.RestPoseProvenance is not null)
                problems.Add($"node {node}: source mesh/skin/role binding");
        }
        var provenance = document.NativeStates.Where(static row => row.Kind == "bmt.nif.primitive").ToArray();
        if (provenance.Length != 53) problems.Add("source primitive provenance membership");
        for (var mesh = 0; mesh < source.Drawables.Count; mesh++)
        {
            var expected = source.Drawables[mesh];
            var actualMesh = document.Meshes[mesh];
            if (actualMesh.Name != Text(expected.Shape["name"]) || actualMesh.MorphWeights is not null || actualMesh.Primitives.Count != 1)
            {
                problems.Add($"mesh {mesh}: source primitive identity");
                continue;
            }
            var primitive = actualMesh.Primitives[0];
            var payload = expected.Data["payload"]!;
            var positions = Words(payload["positionsBits"]);
            var normals = Words(payload["normalsBits"]);
            var uvs = Words(payload["uvBits"]);
            if (primitive.Name != "block:" + Key(expected.DataBlock) || primitive.MaterialIndex != 0)
                problems.Add($"mesh {mesh}: source material/data binding");
            if (primitive.Vertices.Count != Int(expected.Data["numVertices"]) ||
                !primitive.Indices.SequenceEqual(payload["triangles"]!.AsArray().Select(static n => Int(n))))
                problems.Add($"mesh {mesh}: source vertices/triangles");
            for (var vertex = 0; vertex < Math.Min(primitive.Vertices.Count, positions.Length / 3); vertex++)
            {
                var value = primitive.Vertices[vertex];
                if (!Bits(value.Position).SequenceEqual(positions.AsSpan(vertex * 3, 3).ToArray()))
                    problems.Add($"mesh {mesh} vertex {vertex}: position bits");
                if (!Bits(value.Normal).SequenceEqual(normals.AsSpan(vertex * 3, 3).ToArray()))
                    problems.Add($"mesh {mesh} vertex {vertex}: normal bits");
                if (!Bits(value.TexCoord).SequenceEqual(uvs.AsSpan(vertex * 2, 2).ToArray()))
                    problems.Add($"mesh {mesh} vertex {vertex}: UV bits without V flip");
                if (value.Color != Vector4.One) problems.Add($"mesh {mesh} vertex {vertex}: invented vertex color");
            }
            if (primitive.ColorEncoding != SceneColorEncoding.FloatingPoint || primitive.Attributes.Count != 0 ||
                primitive.PrimaryColorAttributeIndex is not null || primitive.Tangents is not null ||
                primitive.AdditionalTextureCoordinates.Count != 0 || primitive.SkinInfluences is not null ||
                primitive.MorphTargets.Count != 0 || primitive.Faces is not null || primitive.PointIndices is not null ||
                primitive.Purpose != ScenePrimitivePurpose.Render || primitive.NormalMode != SceneNormalMode.Vertex ||
                primitive.NormalProvenance?.Kind != SceneNormalProvenanceKind.Authored)
                problems.Add($"mesh {mesh}: invented or missing geometry declarations");
            var rows = provenance.Where(row => row.Target == new SceneElementRef(SceneElementKind.Primitive, mesh, 0)).ToArray();
            if (rows.Length != 1) problems.Add($"mesh {mesh}: source primitive provenance target");
            else CompareProvenance(rows[0], expected, expectation, problems);
        }
        CompareMaterial(document.Materials[0], source.Fields["60"]!["fields"]!, problems);
        var sampler = document.Samplers[0];
        if (sampler.WrapU != SceneTextureWrap.Repeat || sampler.WrapV != SceneTextureWrap.Repeat ||
            sampler.MinFilter != SceneTextureFilter.LinearMipmapLinear || sampler.MagFilter != SceneTextureFilter.Linear)
            problems.Add("source sampler wrap/filter");
        for (var image = 0; image < 2; image++) CompareImage(document.Images[image], image, problems);
        return problems;
    }

    private static void CompareProvenance(SceneNativeState row, Drawable source, JsonObject expectation, List<string> problems)
    {
        var payload = JsonNode.Parse(row.PayloadJson)!;
        var triangles = payload["triangles"];
        var layout = expectation["blockLayout"]![source.DataBlock]!;
        if (row.Version != 1 || row.SourceLocation is not { SourceIdentity: "memory" } location ||
            location.ElementIdentity != "block:" + Key(source.DataBlock) ||
            location.AssetReference != Cut2NifK1NativeIdentity.Reference(expectation) ||
            location.ByteOffset != layout[0]!.GetValue<long>() ||
            location.ByteLength != layout[1]!.GetValue<long>() ||
            Int(payload["geometryBlock"]) != source.Block || Int(payload["dataBlock"]) != source.DataBlock ||
            Int(payload["material"]) != 0 || !payload["nodes"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { source.Node }) ||
            payload["uvVFlip"]!.GetValue<bool>() || Int(payload["uvSets"]) != 1 ||
            triangles is null || Text(triangles["form"]) != "list" ||
            Int(triangles["numTriangles"]) != Int(source.Data["numTriangles"]) ||
            Int(triangles["stored"]) != Int(source.Data["numTriangles"]) ||
            Int(triangles["kept"]) != Int(source.Data["numTriangles"]) || Int(triangles["droppedRepeatedIndex"]) != 0)
            problems.Add($"source block {source.Block}: primitive provenance identity/count/UV mismatch");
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
            state.AlphaTest is not { Enabled: false, Compare: SceneCompareFunction.Always, RawReference: 0 } alpha ||
            !alpha.Reference.Equals(0d) || state.DrawOrder is not { Priority: 0, Sort: SceneDrawSort.BackToFront })
            problems.Add("source alpha blend/test/order");
        if (state.Stencil is not { DrawMode: SceneStencilDrawMode.Both, Test: { } stencil } ||
            stencil.Enabled || stencil.Compare != SceneCompareFunction.Greater || stencil.Reference != 0 ||
            stencil.ReadMask != uint.MaxValue || stencil.WriteMask != uint.MaxValue ||
            stencil.FailOperation != SceneStencilOperation.Keep || stencil.DepthFailOperation != SceneStencilOperation.Keep ||
            stencil.PassOperation != SceneStencilOperation.IncrementSaturate)
            problems.Add("source disabled stencil retains draw mode and operations");
        if (state.Cull is not null || state.FrontFace is not null || state.Depth is not null ||
            state.VertexColorUse is not null || state.ViewAngleOpacity is not null)
            problems.Add("invented source render state");
    }

    private static void CompareImage(SceneImage image, int index, List<string> problems)
    {
        var expected = Cut2NifK1StormExpectations.Textures[index];
        var source = image.Source;
        if (source is null || source.Original is not { } original) { problems.Add($"image {index}: original resource missing"); return; }
        if (image.Name.Replace('\\', '/') != expected.Path || source.Container != "dds" || original.Container != "dds" ||
            original.ByteLength != expected.Size || original.Sha256 != expected.Sha256 ||
            Convert.ToHexStringLower(SHA256.HashData(original.Content)) != expected.Sha256 ||
            source.Location is not { SourceIdentity: "memory" } location ||
            location.AssetReference != new AssetReference("memory", expected.Path) ||
            source.Origin != (index == 0 ? SceneImageOrigin.SourceReference : SceneImageOrigin.PlatformCompanion))
            problems.Add($"image {index}: exact source bytes/path/origin");
        var descriptor = source.Descriptor;
        if (descriptor.Width != 1024 || descriptor.Height != 1024 || descriptor.Depth is not null ||
            descriptor.ArrayLayers is not null || descriptor.IsCube != false || descriptor.Layout != "linear" ||
            descriptor.PixelFormatNamespace != "FourCC" || descriptor.PixelFormatCode != (index == 0 ? "DXT1" : "DXT5") ||
            descriptor.Compression != (index == 0 ? "BC1" : "BC3") ||
            !descriptor.BitsPerPixel.Equals(index == 0 ? (double?)4d : 8d) ||
            descriptor.Channels != (index == 0 ? SceneTextureChannels.Rgb : SceneTextureChannels.Rgba) ||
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
