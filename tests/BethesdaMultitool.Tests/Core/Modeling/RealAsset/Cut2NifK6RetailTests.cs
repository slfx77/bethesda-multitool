using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Cut-2 package K6 retail acceptance on the Fallout 4 archives (Steam install, resolved as
///     <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file): pinned files read through the full
///     reader with their material files supplied from the archives that hold them, compared field by field with the
///     independent oracle (<see cref="Cut2NifK6Expectations" />), and whole archives read with the typed-block totals
///     the oracle predicts. The oracle reads the stored bytes with K6's own BA2 reader, nif.xml interpreter,
///     hand-transcribed BSVertexData unpacking and BGSM/BGEM walker, never BMT's decoder or BgsmMaterial
///     (TestOutput/cut2-k6-fallout4-reader-20261012/scratch/k6_oracle.py). Every Fallout 4 material rule is Assumed
///     (Fallout4.exe has not been read); the oracle states BMT's renderer precedence, which the reader follows.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK6RetailTests
{
    /// <summary>The Steam folder of Fallout 4.</summary>
    private const string GameFolder = "Fallout 4";

    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads, with its material files read from their archives into an in-memory
    ///     companion source, with exactly the oracle's typed shapes, each with the oracle's vertex and kept-triangle
    ///     counts, first vertex (half-float positions widened exactly, or float32 under Full_Precision), skin (typed or
    ///     not, and the first vertex's lane weights), material file outcome, base texture, opacity, normal layer and
    ///     culling. The rows were chosen by the oracle's candidate scan (receipts/k6-sweep-*.json,
    ///     k6-candidates-*.json) to cover half and full-precision positions, BSSubIndexTriShape with and without shared
    ///     segment data, BSMeshLODTriShape, BSSkin skins, lighting and effect shaders with and without a material file,
    ///     alpha properties, vertex colors, shapes that store no vertex data, and the DLC and Creation Club archives.
    /// </summary>
    [Theory]
    [InlineData("meshes/actors/character/characterassets/malehands.nif")]
    [InlineData("meshes/actors/character/facegendata/facegeom/dlcworkshop02.esm/000008ac.nif")]
    [InlineData("meshes/actors/dlc01/eyebot/characterassets/eyebot_mesh_mechanist.nif")]
    [InlineData("meshes/actors/dlc01/powerarmor/characterassets/mods/pa_t60_tesla_body.nif")]
    [InlineData("meshes/actors/turret/characterassets/turretstanding.nif")]
    [InlineData("meshes/architecture/buildings/bldgbrick4story1x1coma.nif")]
    [InlineData("meshes/creationclub/bgsfo4016/clothes/prey/morganspacesuit_m_first.nif")]
    [InlineData("meshes/creationclub/fsvfo4007/armor/pumpkinhead01.nif")]
    [InlineData("meshes/debris/flatrock1.nif")]
    [InlineData("meshes/dlc06/architecture/overseercapsule/dlc06overseercapsule01.nif")]
    [InlineData("meshes/effects/muzpistolsmall01.nif")]
    [InlineData("meshes/interface/objects/loadscreen/loadscreen01.nif")]
    [InlineData("meshes/marker_error.nif")]
    [InlineData("meshes/precombined/0000e2a3_21987e4e_oc.nif")]
    [InlineData("meshes/props/nukacolabottleempty.nif")]
    [InlineData("meshes/scol/fallout4.esm/cm00077e56.nif")]
    [InlineData("meshes/scol/fallout4.esm/cm0021d9de.nif")]
    [InlineData("meshes/terrain/commonwealth/commonwealth.16.-16.16.btr")]
    [InlineData("meshes/terrain/commonwealth/commonwealth.4.-20.16.btr")]
    [InlineData("meshes/vehicles/automotive/sedan03_postwar.nif")]
    [InlineData("meshes/weapons/handmade/grips/handmadepistolgrip.nif")]
    public async Task PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK6Expectations.Require(path);
        var bytes = ReadEntry(record["archive"]!.GetValue<string>(), path);
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.Null(record["refusal"]?.GetValue<string>());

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
    ///     Every Fallout 4 NIF-family entry of an archive reads (the oracle predicts no refusal in these archives), and
    ///     the reader types exactly the shapes, shaders, alpha properties and texture sets the oracle predicts, with
    ///     the skins it predicts, and leaves exactly the predicted shapes NativeOnly with the empty-geometry reason
    ///     (Data Size 0, the precombined case, among them). Any refusal fails the row. Control: the oracle's count of
    ///     every Fallout 4 shader block in those files differs from the typed shaders wherever the placed-drawable rule
    ///     matters.
    /// </summary>
    /// <remarks>
    ///     The numbers are TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-sweep-small.json,
    ///     k6-sweep-robot.json and k6-sweep-workshop03.json (the oracle's sweep). The base game's Meshes and
    ///     MeshesExtra archives (41,697 and 124,871 files) and the two story DLC archives are not rows: a whole-archive
    ///     read of them is far longer than the Bucket-B budget; the oracle's sweep of them is
    ///     receipts/k6-sweep-{meshes,extra,coast,nuka}.json and the pinned rows cover their features. DLCRobot -
    ///     Main.ba2 is the longest row; run it on its own when needed.
    /// </remarks>
    [Theory]
    [InlineData("Fallout4 - Startup.ba2", 28, 152, 0, 0, 2, 148, 144, 2, 0, 0, 175)]
    [InlineData("Fallout4 - Nvflex.ba2", 31, 56, 0, 11, 66, 1, 18, 51, 14, 0, 67)]
    [InlineData("DLCRobot - Main.ba2", 3647, 2171, 933, 232, 3052, 284, 909, 2457, 965, 21703, 25082)]
    [InlineData("DLCworkshop01 - Main.ba2", 242, 721, 1, 17, 605, 134, 315, 491, 37, 98, 853)]
    [InlineData("DLCworkshop02 - Main.ba2", 387, 998, 8, 113, 898, 221, 423, 721, 26, 0, 1135)]
    [InlineData("DLCworkshop03 - Main.ba2", 2316, 3642, 61, 373, 3968, 108, 1098, 3818, 96, 7123, 11228)]
    [InlineData("ccBGSFO4016-Prey - Main.ba2", 7, 2, 12, 0, 14, 0, 0, 14, 12, 0, 14)]
    [InlineData("ccBGSFO4018-GaussRiflePrototype - Main.ba2", 18, 27, 0, 0, 24, 3, 14, 20, 0, 0, 27)]
    [InlineData("ccBGSFO4019-ChineseStealthArmor - Main.ba2", 7, 6, 13, 0, 15, 4, 4, 14, 13, 0, 19)]
    [InlineData("ccBGSFO4038-HorseArmor - Main.ba2", 30, 14, 17, 0, 31, 0, 0, 29, 11, 0, 31)]
    [InlineData("ccBGSFO4044-HellfirePowerArmor - Main.ba2", 30, 35, 18, 0, 47, 6, 6, 35, 17, 0, 53)]
    [InlineData("ccBGSFO4046-TesCan - Main.ba2", 20, 69, 13, 0, 27, 55, 62, 27, 13, 39, 135)]
    [InlineData("ccBGSFO4115-X02 - Main.ba2", 38, 23, 87, 0, 88, 22, 60, 76, 98, 0, 110)]
    [InlineData("ccBGSFO4116-HeavyFlamer - Main.ba2", 21, 28, 0, 0, 24, 4, 7, 24, 0, 0, 30)]
    [InlineData("ccFRSFO4001-HandmadeShotgun - Main.ba2", 20, 57, 0, 0, 46, 11, 7, 24, 0, 0, 57)]
    [InlineData("ccFSVFO4001-ModularMilitaryBackpack - Main.ba2", 25, 1, 188, 0, 189, 0, 24, 105, 188, 0, 189)]
    [InlineData("ccFSVFO4002-MidCenturyModern - Main.ba2", 25, 73, 0, 0, 59, 14, 12, 41, 2, 0, 73)]
    [InlineData("ccFSVFO4007-Halloween - Main.ba2", 80, 138, 15, 0, 103, 50, 82, 92, 15, 0, 153)]
    [InlineData("ccOTMFO4001-Remnants - Main.ba2", 46, 63, 190, 0, 218, 35, 121, 201, 190, 0, 253)]
    [InlineData("ccSBJFO4003-Grenade - Main.ba2", 151, 406, 15, 0, 359, 62, 58, 233, 15, 0, 421)]
    public void ArchiveTypesExactlyThePredictedBlocks(string archive, int files, int triShapes, int subIndexShapes,
        int meshLodShapes, int lighting, int effect, int alpha, int textureSets, int skins, int emptyGeometry,
        int everyShaderBlock)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        var typed = new Dictionary<string, int>(StringComparer.Ordinal);
        var count = 0;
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
            if (!IsFallout4Key(bytes))
            {
                continue;
            }

            count++;
            var result = NifModelTestSupport.Read(bytes, path: path);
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
        Assert.Equal(triShapes, typed.GetValueOrDefault("BSTriShape"));
        Assert.Equal(subIndexShapes, typed.GetValueOrDefault("BSSubIndexTriShape"));
        Assert.Equal(meshLodShapes, typed.GetValueOrDefault("BSMeshLODTriShape"));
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
    ///     Texture; none without UVs), the opacity, the tangent-space Normal layer (lighting: absent for a model-space
    ///     map), and culling off exactly when the shader or the material file is two-sided.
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
            Assert.Equal(texture, document.Images[layer.Binding.ImageIndex].Name);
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
        Assert.Contains(document.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.AssumedDiagnostic);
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

    /// <summary>True for the header of a 20.2.0.7, user 12, BS 130, little-endian file.</summary>
    private static bool IsFallout4Key(byte[] bytes)
    {
        var newline = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 64));
        if (newline < 0 || bytes.Length < newline + 18)
        {
            return false;
        }

        var position = newline + 1;
        return BitConverter.ToUInt32(bytes, position) == 0x14020007 && bytes[position + 4] == 1 &&
               BitConverter.ToUInt32(bytes, position + 5) == 12 && BitConverter.ToUInt32(bytes, position + 13) == 130;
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
