using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Cut-2 package K7 retail acceptance on the Fallout 76 archives (Steam install, resolved as
///     <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file): pinned files read through the full
///     reader with their material files supplied from the archive that holds them, compared field by field with the
///     independent oracle (<see cref="Cut2NifK7Expectations" />), and whole archives read with the typed-block totals
///     the oracle predicts. The oracle reads the stored bytes with K7's own BA2 reader, nif.xml interpreter (with
///     nif.xml's '$Name' read as "the Name holds a non-empty string"), hand-transcribed BSVertexData unpacking and
///     BGSM/BGEM walker, never BMT's decoder or BgsmMaterial (TestOutput/cut2-k7-fallout76-reader-20261012/scratch/
///     k7_oracle.py). Every Fallout 76 material rule is Assumed (Fallout76.exe has not been read); the oracle states the
///     rules the reader follows.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK7RetailTests
{
    /// <summary>The Steam folder of Fallout 76.</summary>
    private const string GameFolder = "Fallout76";

    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads, with its material files read from their archive into an in-memory
    ///     companion source, with exactly the oracle's typed shapes, each with the oracle's vertex and kept-triangle
    ///     counts, first vertex (half-float positions widened exactly), skin (typed or not, and the first vertex's lane
    ///     weights), material file outcome, base texture, opacity, normal layer and culling. A pinned file the oracle
    ///     predicts refused must refuse as corrupt input. The rows were chosen by the oracle's candidate scan
    ///     (receipts/k7-sweep-*.json, scratch/k7_pins.json) to cover every archive and feature: half and full-precision
    ///     positions, BSSubIndexTriShape with and without shared segment data, BSSkin skins (armor, a skeleton, the
    ///     eyebot, a FaceGen head with its tint shaders), named lighting and effect shaders whose material files resolve
    ///     and one whose file is missing, shader data with a texture set, with MODELSPACENORMALS, and with the LOD
    ///     objects' texture arrays, a BSLeafAnimNode tree, the Unknown Int 2 header, a Data Size 0 shape, the .bto LOD
    ///     objects (one under a BSDistantObjectInstancedNode), a precombined physics file with no shape, and the three
    ///     refusal kinds (a non-finite placed transform, non-finite half positions, a BSTriShape that does not tile).
    /// </summary>
    [Theory]
    [InlineData("meshes/actors/character/facegendata/facegeom/seventysix.esm/00003101.nif")]
    [InlineData("meshes/actors/eyebot/characterassets/eyebot.nif")]
    [InlineData("meshes/actors/moleminer/characterassets/body_mesh_cultist.nif")]
    [InlineData("meshes/actors/radroach/characterassets/radroachreplacelegsback.nif")]
    [InlineData("meshes/architecture/shacks/shackwallflat05.nif")]
    [InlineData("meshes/armor/raider02/raider02basearmorf.nif")]
    [InlineData("meshes/dlc03/setdressing/signage/edenmeadowscinemasign01.nif")]
    [InlineData("meshes/dlc04/loadscreenart/dlc04nukaworld_general05 .nif")]
    [InlineData("meshes/effects/laserriflebeamred.nif")]
    [InlineData("meshes/hardscape/roads/road_2lanes_curvea_01dam01.nif")]
    [InlineData("meshes/interface/objects/hudglassflat.nif")]
    [InlineData("meshes/landscape/trees/mtntoppinetree_med01.nif")]
    [InlineData("meshes/marker_error.nif")]
    [InlineData("meshes/precombined/00262c0c/00262c0c_physics.nif")]
    [InlineData("meshes/scol/seventysix.esm/cm00000b98.nif")]
    [InlineData("meshes/scol/seventysix.esm/cm0000402b.nif")]
    [InlineData("meshes/scol/seventysix.esm/cm0010f28d.nif")]
    [InlineData("meshes/scol/seventysix.esm/cm003f16ba.nif")]
    [InlineData("meshes/setdressing/grill/high_tech_bbq_grill02.nif")]
    [InlineData("meshes/setdressing/shelters/shelters_flatlands/shelters_flatlands_fakedistanceterrain05.nif")]
    [InlineData("meshes/setdressing/skeletons/skeletondismembered04.nif")]
    [InlineData("meshes/terrain/appalachia/objects/appalachia.16.-110.-29.bto")]
    [InlineData("meshes/terrain/appalachia/objects/appalachia.4.-66.87.bto")]
    [InlineData("meshes/terrain/appalachia/objects/appalachia.8.-14.-13.bto")]
    [InlineData("meshes/vehicles/automotive/pickuptruck03_postwar.nif")]
    public async Task PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK7Expectations.Require(path);
        var bytes = ReadEntry(record["archive"]!.GetValue<string>(), path);
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        if (record["refusal"]?.GetValue<string>() is not null)
        {
            Assert.Throws<InvalidDataException>(() => NifModelTestSupport.Read(bytes, path: path));
            return;
        }

        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in record["geometry"]!.AsArray())
        {
            if (node!["material"]?["file"]?.GetValue<string>() is { } file && !files.ContainsKey(file))
            {
                files[file] = ReadEntry(node["material"]!["archive"]!.GetValue<string>(), file.Replace('\\', '/'));
            }
        }

        await using var companions =
            NifModelTestSupport.Companions(files.Select(pair => (pair.Key, pair.Value)).ToArray());
        var document = NifModelTestSupport.ReadWith(bytes, companions.ResolveAsync, path: path).Document;
        SceneValidation.ValidateStructure(document);
        var rows = NifModelTestSupport.Rows(document, NifModelGeometryReader.PrimitiveKind)
            .Select(row => (Row: row, Payload: JsonNode.Parse(row.PayloadJson)!.AsObject())).ToList();
        Assert.Equal(
            record["geometry"]!.AsArray().Select(node => node!["geometry"]!.GetValue<int>()).Order().ToArray(),
            rows.Select(pair => pair.Payload["geometryBlock"]!.GetValue<int>()).Distinct().Order().ToArray());
        foreach (var node in record["geometry"]!.AsArray())
        {
            var geometry = node!.AsObject();
            var block = geometry["geometry"]!.GetValue<int>();
            var matches = rows.Where(pair => pair.Payload["geometryBlock"]!.GetValue<int>() == block).ToList();
            Assert.NotEmpty(matches);
            foreach (var (row, _) in matches)
            {
                var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
                Assert.Equal(geometry["vertices"]!.GetValue<int>(), primitive.Vertices.Count);
                Assert.Equal(geometry["keptTriangles"]!.GetValue<int>() * 3, primitive.Indices.Count);
                CompareFirstVertex(geometry["firstVertex"]!.AsObject(), primitive.Vertices[0]);
                Assert.Equal(geometry["skinTyped"]!.GetValue<bool>(), primitive.SkinInfluences is not null);
                if (geometry["firstLanes"] is JsonObject lanes)
                {
                    var influences = Assert.IsType<SceneSkinInfluences>(primitive.SkinInfluences);
                    Assert.Equal(lanes["weights"]!.AsArray().Select(value => value!.GetValue<float>()).ToArray(),
                        influences.Weights.Take(influences.InfluencesPerVertex).ToArray());
                }
            }

            var lead = Assert.Single(document.Meshes[matches[0].Row.Target.Index!.Value].Primitives);
            if (geometry["material"] is JsonObject material)
            {
                CompareMaterial(document, material, lead);
            }
        }
    }

    /// <summary>
    ///     Every Fallout 76 NIF-family entry of an archive reads or refuses exactly as the oracle predicts, and the reader
    ///     types exactly the shapes, shaders, alpha properties and texture sets the oracle predicts, with the skins it
    ///     predicts, and leaves exactly the predicted shapes NativeOnly with the empty-geometry reason (Data Size 0).
    ///     Control: the oracle's count of every Fallout 76 shader block in those files differs from the typed shaders
    ///     wherever the placed-drawable rule matters (Startup: 75 blocks, 50 typed).
    /// </summary>
    /// <remarks>
    ///     The numbers are TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-sweep-startup.json and
    ///     k7-sweep-gen02.json (the oracle's sweep). Meshes, StaticMeshes and GeneratedMeshes01 (63,305, 17,338 and 20,270
    ///     files) are not rows: a whole-archive read of them is far longer than the Bucket-B budget; the oracle's sweep of
    ///     them is receipts/k7-sweep-{meshes,static,gen01}.json and the pinned rows cover their features.
    ///     GeneratedMeshes02 (2,055 .bto files, 2.4 GB) is the longest row; run it on its own when needed.
    /// </remarks>
    [Theory]
    [InlineData("SeventySix - Startup.ba2", 12, 0, 52, 0, 0, 50, 49, 0, 0, 0, 75)]
    [InlineData("SeventySix - GeneratedMeshes02.ba2", 2055, 0, 0, 68941, 68064, 877, 39729, 2563, 0, 0, 68941)]
    public void ArchiveTypesExactlyThePredictedBlocks(string archive, int files, int refused, int triShapes,
        int subIndexShapes, int lighting, int effect, int alpha, int textureSets, int skins, int emptyGeometry,
        int everyShaderBlock)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        var typed = new Dictionary<string, int>(StringComparer.Ordinal);
        var count = 0;
        var refusals = 0;
        var skinned = 0;
        var empty = 0;
        foreach (var entry in reader.EnumerateFilePaths().ToList())
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var path = entry.Replace('\\', '/').ToLowerInvariant();
            if (!path.EndsWith(".nif", StringComparison.Ordinal) && !path.EndsWith(".btr", StringComparison.Ordinal) &&
                !path.EndsWith(".bto", StringComparison.Ordinal))
            {
                continue;
            }

            var bytes = Assert.IsType<byte[]>(reader.ReadFile(entry));
            if (!IsFallout76Key(bytes))
            {
                continue;
            }

            count++;
            ModelReadResult result;
            try
            {
                result = NifModelTestSupport.Read(bytes, path: path);
            }
            catch (InvalidDataException)
            {
                refusals++;
                continue;
            }

            var kinds = result.Coverage.Elements.ToDictionary(element => element.Identity, element => element.Kind,
                StringComparer.Ordinal);
            foreach (var classification in result.Coverage.Classifications)
            {
                var kind = kinds[classification.ElementIdentity];
                if (classification.Kind == ModelSourceCoverageKind.Typed)
                {
                    typed[kind] = typed.GetValueOrDefault(kind) + 1;
                }
                else if (classification.Kind == ModelSourceCoverageKind.NativeOnly &&
                         classification.Reason == NifModelCoverage.EmptyGeometryReason)
                {
                    empty++;
                }
            }

            skinned += NifModelTestSupport.Rows(result.Document, NifModelGeometryReader.PrimitiveKind)
                .Select(row => (Row: row, Block: JsonNode.Parse(row.PayloadJson)!["geometryBlock"]!.GetValue<int>()))
                .Where(pair => Assert.Single(result.Document.Meshes[pair.Row.Target.Index!.Value].Primitives)
                    .SkinInfluences is not null)
                .Select(pair => pair.Block).Distinct().Count();
        }

        Assert.Equal(files, count);
        Assert.Equal(refused, refusals);
        Assert.Equal(triShapes, typed.GetValueOrDefault("BSTriShape"));
        Assert.Equal(subIndexShapes, typed.GetValueOrDefault("BSSubIndexTriShape"));
        Assert.Equal(0, typed.GetValueOrDefault("BSMeshLODTriShape"));
        Assert.Equal(lighting, typed.GetValueOrDefault("BSLightingShaderProperty"));
        Assert.Equal(effect, typed.GetValueOrDefault("BSEffectShaderProperty"));
        Assert.Equal(alpha, typed.GetValueOrDefault("NiAlphaProperty"));
        Assert.Equal(textureSets, typed.GetValueOrDefault("BSShaderTextureSet"));
        Assert.Equal(skins, skinned);
        Assert.Equal(emptyGeometry, empty);
        if (everyShaderBlock != lighting + effect)
        {
            Assert.NotEqual(everyShaderBlock, typed.GetValueOrDefault("BSLightingShaderProperty") +
                                              typed.GetValueOrDefault("BSEffectShaderProperty"));
        }
    }

    /// <summary>
    ///     The material the oracle predicts with the material file supplied: the file's outcome, the BaseColor layer's
    ///     image (the material file's diffuse or base texture, else the texture set's slot 0 or the effect's Source
    ///     Texture; none without UVs or when a named file is missing), the opacity, the Normal layer (lighting), and
    ///     culling off exactly when the shader's TWO_SIDED flag or the material file's two-sided byte is set.
    /// </summary>
    private static void CompareMaterial(ModelDocument document, JsonObject expected, ScenePrimitive primitive)
    {
        var index = Assert.IsType<int>(primitive.MaterialIndex);
        var material = document.Materials[index];
        var payload = JsonNode.Parse(Assert.Single(NifModelTestSupport.Rows(document,
            NifModelMaterialReader.MaterialKind), row => row.Target.Index == index).PayloadJson)!.AsObject();
        var outcome = payload["shade"]!["materialFile"]!["outcome"]!.GetValue<string>();
        if (expected["file"] is JsonValue)
        {
            Assert.Equal(NifFallout4MaterialFile.Resolved, outcome);
        }
        else
        {
            Assert.NotEqual(NifFallout4MaterialFile.Resolved, outcome);
        }

        var baseLayers = material.Layers.Where(layer => layer.Role == SceneTextureLayerRole.BaseColor).ToList();
        if (expected["baseTexture"]?.GetValue<string>() is { } texture)
        {
            var layer = Assert.Single(baseLayers);
            // One image per lookup key, named by its first request: a second spelling of the same file (a BGSM's
            // 'DLC01/...' and a texture set's 'textures\DLC01\...') binds the image the first one named.
            Assert.Equal(NifTexturePathUtility.Normalize(texture),
                NifTexturePathUtility.Normalize(document.Images[layer.Binding.ImageIndex].Name));
        }
        else
        {
            Assert.Empty(baseLayers);
        }

        var alpha = expected["baseColorAlpha"]!.GetValue<float>();
        if (float.IsFinite(alpha))
        {
            Assert.Equal(alpha, material.Source!.BaseColor.W);
        }

        if (expected["normalLayer"] is JsonValue normal)
        {
            Assert.Equal(normal.GetValue<bool>(), material.Layers.Any(layer => layer.Role == SceneTextureLayerRole.Normal));
        }

        Assert.Equal(expected["twoSided"]!.GetValue<bool>(), material.RenderState?.Cull == SceneCullMode.None);
        Assert.Contains(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.AssumedDiagnostic);
    }

    /// <summary>The first vertex's position (exact), normal (b / 127.5 - 1), UV (exact halves) and color (bytes /
    /// 255).</summary>
    private static void CompareFirstVertex(JsonObject expected, SceneVertex vertex)
    {
        Assert.Equal(Vector3Of(expected["position"]!), vertex.Position);
        if (expected["normal"] is { } normal)
        {
            Assert.Equal(Vector3Of(normal), vertex.Normal);
        }

        if (expected["uv"] is { } uv)
        {
            var values = uv.AsArray().Select(value => value!.GetValue<float>()).ToArray();
            Assert.Equal(new Vector2(values[0], values[1]), vertex.TexCoord);
        }

        if (expected["color"] is { } color)
        {
            var bytes = color.AsArray().Select(value => value!.GetValue<int>()).ToArray();
            Assert.Equal(new Vector4(bytes[0] / 255f, bytes[1] / 255f, bytes[2] / 255f, bytes[3] / 255f), vertex.Color);
        }
    }

    /// <summary>True for the header of a 20.2.0.7, user 12, BS 155, little-endian file.</summary>
    private static bool IsFallout76Key(byte[] bytes)
    {
        var newline = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 64));
        if (newline < 0 || bytes.Length < newline + 18)
        {
            return false;
        }

        var position = newline + 1;
        return BitConverter.ToUInt32(bytes, position) == 0x14020007 && bytes[position + 4] == 1 &&
               BitConverter.ToUInt32(bytes, position + 5) == 12 && BitConverter.ToUInt32(bytes, position + 13) == 155;
    }

    private static byte[] ReadEntry(string archive, string path)
    {
        var archivePath = RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        return Assert.IsType<byte[]>(reader.ReadFile(path));
    }

    private static Vector3 Vector3Of(JsonNode node)
    {
        var values = node.AsArray().Select(value => value!.GetValue<float>()).ToArray();
        return new Vector3(values[0], values[1], values[2]);
    }
}
