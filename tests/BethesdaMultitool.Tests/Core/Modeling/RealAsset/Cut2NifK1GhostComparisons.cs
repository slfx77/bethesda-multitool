using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifK1GhostSource;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>All Ghost drawables, hidden declarations and source resources, including equal-content companion identities.</summary>
internal static class Cut2NifK1GhostComparisons
{
    public static List<string> Content(ModelDocument document, JsonObject expectation)
    {
        var source = Derive(expectation); var problems = new List<string>();
        if (document.Nodes.Count != 129 || document.Meshes.Count != 11 || document.Materials.Count != 3 ||
            document.Images.Count != 4 || document.Samplers.Count != 1)
        { problems.Add("source membership"); return problems; }
        if (document.Skins.Count != 0 || document.Cameras.Count != 0 || document.Palettes.Count != 0)
            problems.Add("invented skin/camera/palette");
        if (document.DefaultSceneIndex != 0) problems.Add("original default scene");
        for (var node = 0; node < document.Nodes.Count; node++)
        {
            var actual = document.Nodes[node]; var shape = source.Shapes.FirstOrDefault(s => s.Node == node);
            var mesh = shape is null ? (int?)null : source.Shapes.ToList().IndexOf(shape);
            var role = Text(source.Fields[Key(source.Placements[node])]!["fields"]!["type"]) == "NiParticleSystem"
                ? SceneNodeRole.Helper : SceneNodeRole.Transform;
            if (actual.MeshIndex != mesh || actual.Role != role || !actual.Visible || actual.SkinIndex is not null ||
                actual.CameraIndex is not null || actual.MorphWeights is not null || actual.RigidSkinBinding is not null ||
                actual.Billboard is not null || actual.Presentation is not null || actual.WorldComposition != SceneWorldComposition.Standard ||
                actual.RestPoseProvenance is not null) problems.Add($"node {node}: source mesh/role binding");
        }
        if (document.LayerSets.Count != 2) problems.Add("hidden membership");
        for (var i = 0; i < Math.Min(2, document.LayerSets.Count); i++)
        {
            var a = document.LayerSets[i]; var block = HiddenBlocks[i];
            if (a.Id != "hidden:" + block || a.Label != Text(source.Fields[Key(block)]!["fields"]!["name"]) ||
                !a.Members.SequenceEqual(new[] { source.Placements.IndexOf(block) }) || a.DefaultOn ||
                a.SourceKind != "bmt.nif.hidden" || a.ExclusiveGroup is not null)
                problems.Add("hidden source identity/member/default/exclusivity");
        }
        var primitiveRows = document.NativeStates.Where(static r => r.Kind == "bmt.nif.primitive").ToArray();
        if (primitiveRows.Length != 11) problems.Add("primitive provenance membership");
        for (var meshIndex = 0; meshIndex < source.Shapes.Count; meshIndex++)
        {
            var e = source.Shapes[meshIndex]; var mesh = document.Meshes[meshIndex];
            if (mesh.Name != Text(source.Fields[Key(e.Block)]!["fields"]!["name"]) || mesh.MorphWeights is not null || mesh.Primitives.Count != 1)
            { problems.Add("source primitive identity"); continue; }
            var p = mesh.Primitives[0]; var data = source.Fields[Key(e.Data)]!["fields"]!; var count = Int(data["numVertices"]);
            if (p.Name != "block:" + e.Data || p.MaterialIndex != e.Material) problems.Add("source material/data binding");
            if (p.Vertices.Count != count || !p.Indices.SequenceEqual(e.Indices)) problems.Add("source vertices/triangles");
            var positions = Words(data["payload"]!["positionsBits"]); var normals = Words(data["payload"]!["normalsBits"]); var uv = Words(data["payload"]!["uvBits"]);
            for (var vertex = 0; vertex < Math.Min(count, p.Vertices.Count); vertex++)
            {
                var v = p.Vertices[vertex];
                if (!Bits(v.Position).SequenceEqual(positions.Skip(vertex * 3).Take(3))) problems.Add("position bits");
                if (!Bits(v.Normal).SequenceEqual(normals.Skip(vertex * 3).Take(3))) problems.Add("normal bits");
                if (!Bits(v.TexCoord).SequenceEqual(uv.Skip(vertex * 2).Take(2))) problems.Add("UV bits without V flip");
                if (v.Color != Vector4.One) problems.Add("invented vertex color");
            }
            if (p.ColorEncoding != SceneColorEncoding.FloatingPoint || p.Attributes.Count != 0 || p.PrimaryColorAttributeIndex is not null ||
                p.Tangents is not null || p.AdditionalTextureCoordinates.Count != 0 || p.SkinInfluences is not null ||
                p.Faces is not null || p.PointIndices is not null || p.Purpose != ScenePrimitivePurpose.Render ||
                p.NormalMode != SceneNormalMode.Vertex || p.NormalProvenance?.Kind != SceneNormalProvenanceKind.Authored)
                problems.Add("geometry declarations");
            var frames = e.Morph < 0 ? null : source.Fields[Key(e.Morph)]!["fields"]!["payload"]!["morphs"]!.AsArray();
            var targets = frames is null ? 0 : frames.Count - 1;
            if (p.MorphTargets.Count != targets) problems.Add("morph target membership");
            for (var target = 0; target < Math.Min(targets, p.MorphTargets.Count); target++)
            {
                var a = p.MorphTargets[target]; var f = frames![target + 1]!;
                if (a.Name != Text(f["name"]) || a.PositionDeltas.Count != count || a.NormalDeltas is not null ||
                    a.TangentDeltas is not null || a.AbsolutePositions is not null ||
                    !a.PositionDeltas.SelectMany(static v => Bits(v)).SequenceEqual(Words(f["vectorsBits"])))
                    problems.Add("exact relative morph identity/value/domain");
            }
            var rows = primitiveRows.Where(r => r.Target == new SceneElementRef(SceneElementKind.Primitive, meshIndex, 0)).ToArray();
            if (rows.Length != 1) { problems.Add("primitive provenance identity"); continue; }
            var row = rows[0]; var json = JsonNode.Parse(row.PayloadJson)!; var tris = json["triangles"]!;
            var layout = expectation["blockLayout"]![e.Data]!;
            if (row.Version != 1 || row.SourceLocation is not { SourceIdentity: "memory" } loc || loc.ElementIdentity != "block:" + e.Data ||
                loc.AssetReference != Cut2NifK1NativeIdentity.Reference(expectation) || loc.ByteOffset != layout[0]!.GetValue<long>() ||
                loc.ByteLength != layout[1]!.GetValue<long>() || Int(json["geometryBlock"]) != e.Block || Int(json["dataBlock"]) != e.Data ||
                Int(json["material"]) != e.Material || !json["nodes"]!.AsArray().Select(static n => Int(n)).SequenceEqual(new[] { e.Node }) ||
                json["uvVFlip"]!.GetValue<bool>() || Int(json["uvSets"]) != 1 || Text(tris["form"]) != "list" ||
                Int(tris["numTriangles"]) != Int(data["numTriangles"]) || Int(tris["stored"]) != Int(data["numTriangles"]) ||
                Int(tris["kept"]) != e.Indices.Length / 3 || Int(tris["droppedRepeatedIndex"]) != e.Dropped.Length ||
                !tris["droppedOrdinals"]!.AsArray().Select(static n => Int(n)).SequenceEqual(e.Dropped))
                problems.Add("primitive provenance identity/count/UV");
        }
        for (var material = 0; material < 3; material++) CompareMaterial(document.Materials[material], source.Fields[Key(MaterialBlocks[material])]!["fields"]!, material, problems);
        var sampler = document.Samplers[0];
        if (sampler.WrapU != SceneTextureWrap.Repeat || sampler.WrapV != SceneTextureWrap.Repeat ||
            sampler.MinFilter != SceneTextureFilter.LinearMipmapLinear || sampler.MagFilter != SceneTextureFilter.Linear)
            problems.Add("source sampler wrap/filter");
        for (var image = 0; image < 4; image++) CompareImage(document.Images[image], image, source, problems);
        TextureRequests(document.NativeStates, source, problems);
        return problems;
    }

    private static void TextureRequests(IReadOnlyList<SceneNativeState> native, Source source, List<string> problems)
    {
        var rows = native.Where(static r => r.Kind == "bmt.nif.texture").ToArray();
        if (rows.Length != 4) problems.Add("texture request membership");
        for (var image = 0; image < 4; image++)
        {
            var matches = rows.Where(r => r.Target == new SceneElementRef(SceneElementKind.Image, image)).ToArray();
            if (matches.Length != 1) { problems.Add("texture request identity"); continue; }
            var p = JsonNode.Parse(matches[0].PayloadJson)!;
            var textureIndex = image == 0 ? 0 : image == 1 ? 1 : (image - 1) * 2;
            if (matches[0].Version != 1 || matches[0].SourceLocation is not { SourceIdentity: "memory" } location ||
                location.AssetReference != new AssetReference("memory", Cut2NifK1GhostExpectations.Textures[textureIndex].Path) ||
                location.ElementIdentity is not null || location.ByteOffset is not null || location.ByteLength is not null)
                problems.Add("texture native source identity/version");
            var materials = image == 1 ? new[] { 0, 1, 2 } : new[] { image == 0 ? 0 : image - 1 };
            var requests = p["requests"]!.AsArray();
            if (Int(p["index"]) != image || requests.Count != materials.Length || Int(p["requestCount"]) != materials.Length)
            { problems.Add("texture request membership"); continue; }
            for (var i = 0; i < materials.Length; i++)
            {
                var material = materials[i]; var block = TextureBlocks[material];
                var authored = Text(source.Fields[Key(block)]!["fields"]!["fileName"]);
                var expected = Cut2NifK1GhostExpectations.Textures[material * 2 + (image == 1 ? 1 : 0)];
                var request = requests[i]!;
                if ((image == 1 ? Text(request["authored"]) != expected.Path :
                        request["authored"] is not JsonObject { Count: 1 } stored || Text(stored["text"]) != authored) ||
                    Text(request["lookupKey"]) != expected.Path.Replace('/', '\\') ||
                    Text(request["role"]) != (image == 1 ? "Normal" : "BaseColor") ||
                    Int(request["sourceBlock"]) != block || Text(request["sourceType"]) != "NiSourceTexture" ||
                    (image == 1 ? Int(request["companionOf"]) != (material == 0 ? 0 : material + 1) : request["companionOf"] is not null))
                    problems.Add("texture distinct source request identity");
            }
            if (image == 1) continue;
            var mi = materials[0]; var sourceName = Text(source.Fields[Key(TextureBlocks[mi])]!["fields"]!["fileName"]);
            if (p["oblivionNormalCompanions"] is not JsonArray { Count: 1 } companions ||
                Text(companions[0]!["basePath"]) != sourceName || Text(companions[0]!["path"]) != Cut2NifK1GhostExpectations.Textures[mi * 2 + 1].Path ||
                Int(companions[0]!["image"]) != 1 || Text(companions[0]!["provenance"]) != "Assumed" ||
                Text(companions[0]!["outcome"]) != "resolved") problems.Add("companion path/source binding");
        }
    }
    private static void CompareMaterial(SceneMaterial material, JsonNode expected, int materialIndex, List<string> problems)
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
                value.Binding.ImageIndex != (layer == 1 ? 1 : materialIndex == 0 ? 0 : materialIndex + 1) || value.Binding.SamplerIndex != 0 || value.Binding.TextureCoordinateSet != 0 ||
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

    private static void CompareImage(SceneImage image, int index, Source sourceFacts, List<string> problems)
    {
        var texture = index == 0 ? 0 : index == 1 ? 1 : (index - 1) * 2;
        var expected = Cut2NifK1GhostExpectations.Textures[texture];
        var width = index == 1 ? 4 : index == 0 ? 128 : 512;
        var mipCount = index == 1 ? 3 : index == 0 ? 8 : 10;
        var source = image.Source;
        if (source is null || source.Original is not { } original) { problems.Add($"image {index}: original resource missing"); return; }
        if (image.Name != (index == 1 ? expected.Path : Text(sourceFacts.Fields[Key(TextureBlocks[texture / 2])]!["fields"]!["fileName"])) || source.Container != "dds" || original.Container != "dds" ||
            original.ByteLength != expected.Size || original.Sha256 != expected.Sha256 ||
            Convert.ToHexStringLower(SHA256.HashData(original.Content)) != expected.Sha256 ||
            source.Location is not { SourceIdentity: "memory" } location ||
            location.AssetReference != new AssetReference("memory", expected.Path) ||
            location.ElementIdentity is not null || location.ByteOffset is not null || location.ByteLength is not null ||
            source.Origin != (index == 1 ? SceneImageOrigin.PlatformCompanion : SceneImageOrigin.SourceReference))
            problems.Add($"image {index}: exact source bytes/path/origin");
        var descriptor = source.Descriptor;
        if (descriptor.Width != width || descriptor.Height != width || descriptor.Depth is not null ||
            descriptor.ArrayLayers is not null || descriptor.IsCube != false || descriptor.Layout != "linear" ||
            descriptor.PixelFormatNamespace != "FourCC" || descriptor.PixelFormatCode != (index == 1 ? "DXT1" : "DXT5") ||
            descriptor.Compression != (index == 1 ? "BC1" : "BC3") ||
            !descriptor.BitsPerPixel.Equals((double?)(index == 1 ? 4d : 8d)) ||
            descriptor.Channels != (index == 1 ? SceneTextureChannels.Rgb : SceneTextureChannels.Rgba) ||
            descriptor.ColorSpace != SceneColorSpace.Unknown || descriptor.ColorSpaceProvenance != SceneValueProvenance.Unknown ||
            descriptor.ColorSpaceEvidence is not null || descriptor.AlphaMeaning != SceneAlphaMeaning.Unknown || descriptor.MipLevels.Count != mipCount)
            problems.Add($"image {index}: source descriptor numeric/alpha/mip domain");
        for (var mip = 0; mip < descriptor.MipLevels.Count; mip++)
        {
            var level = descriptor.MipLevels[mip];
            if (level.Level != mip || level.Width != Math.Max(1, width >> mip) || level.Height != Math.Max(1, width >> mip) ||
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
