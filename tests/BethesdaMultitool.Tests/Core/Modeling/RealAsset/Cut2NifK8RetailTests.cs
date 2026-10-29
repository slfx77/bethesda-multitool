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
///     Cut-2 package K8 retail acceptance on the Morrowind archives (the staged Steam build under Sample/Builds, else the
///     Steam install, resolved as <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file; the two hold
///     byte-identical Morrowind.bsa, Tribunal.bsa and Bloodmoon.bsa): pinned files read through the full reader with
///     their base textures supplied from the archive that holds them, compared field by field with the independent
///     oracle (<see cref="Cut2NifK8Expectations" />), and whole archives read with the totals the oracle predicts. The
///     oracle reads the stored bytes with K8's own TES3 BSA reader and nif.xml 4.0.0.2 interpreter, never BMT's decoder
///     (TestOutput/cut2-k8-morrowind-reader-20261013/scratch/k8_oracle.py). The units are Assumed; the depth function,
///     the specular rule, the .dds spelling and the collision purpose follow MW-K8's read of Morrowind.exe
///     (docs/formats/morrowind-fixed-function-20261028.md), and the oracle states the rules the reader follows. The
///     MW-K8 census pins are <see cref="Cut2NifK8FixedFunctionRetailTests" />.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK8RetailTests
{
    /// <summary>The Steam folder of Morrowind.</summary>
    private const string GameFolder = "Morrowind";

    /// <summary>The staged Steam build's data folder, relative to the repository root.</summary>
    private const string StagedDataFiles =
        @"Sample\Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\";

    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads, with its base textures read from their archive into an in-memory
    ///     companion source, with exactly the oracle's typed shapes, each with the oracle's vertex and kept-triangle counts,
    ///     first vertex (stored floats, exact), purpose, skin (typed or not, stride, the first vertex's joints and weights),
    ///     morph targets and base texture (authored name, the archive path it resolves to, its sampler); the placed
    ///     billboards carry the modes their Flags hold, the placed cameras and texture effects stay native with their
    ///     reasons, a placed shape with no drawable triangle stays native, and the units are Morrowind's, inferred from the
    ///     key. A pinned .kf stream or texture stored as a NIF is declined by the probe and the read with its reason. The
    ///     rows were chosen from the oracle's sweep (receipts/k8-oracle-sweep.json, scratch/k8_pins.json) to cover the
    ///     three archives and every K8 rule: collision hulls, vertex colors, a NiTriShape root, an NiBSAnimationNode and
    ///     AvoidNode file, skins of stride 1 to 4, head and effect morphs, two UV sets, both billboard modes retail uses,
    ///     the camera roots with a texture effect, the non-finite texture coordinates, textures named as stored, through
    ///     their .dds spelling and missing, the degenerate shape, and both declines.
    /// </summary>
    [Theory]
    [InlineData("meshes/i/in_dae_room_l_floor_01.nif")]
    [InlineData("meshes/x/ex_v_2_floor_01.nif")]
    [InlineData("meshes/cursor.nif")]
    [InlineData("meshes/f/xex_ashl_a_banner_r.nif")]
    [InlineData("meshes/a/a_ebony_cuirass.nif")]
    [InlineData("meshes/a/a_fur_cuirass.nif")]
    [InlineData("meshes/b/b_n_high elf_f_head_02.nif")]
    [InlineData("meshes/e/magic_area.nif")]
    [InlineData("meshes/i/xact_torch_lever.kf")]
    [InlineData("meshes/i/tx_crystal_03.nif")]
    [InlineData("meshes/i/in_om_dbfloor.nif")]
    [InlineData("meshes/f/furn_rug_03.nif")]
    [InlineData("meshes/menu_contents.nif")]
    [InlineData("meshes/d/ex_bm_tomb_door_01.nif")]
    [InlineData("meshes/bm_snow_01.nif")]
    [InlineData("meshes/a/a_bonemold_cuirass_gnd.nif")]
    [InlineData("meshes/i/in_lava_1024_01.nif")]
    [InlineData("meshes/base_anim_female.1st.nif")]
    [InlineData("meshes/r/xgreatbonewalker.nif")]
    [InlineData("meshes/x/editormarker_box_02.nif")]
    [InlineData("meshes/a/a_art_dragon_cuirass_c.nif")]
    public async Task PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK8Expectations.Require(path);
        var bytes = ReadEntry(record["archive"]!.GetValue<string>(), path);
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        if (record["decline"]?.GetValue<string>() is { } decline)
        {
            var reason = decline == "kf" ? NifModelProbe.MorrowindKfReason : NifModelProbe.MorrowindPixelDataReason;
            Assert.Equal(reason, NifModelTestSupport.Probe(bytes).Reason);
            Assert.Equal(reason,
                Assert.Throws<NotSupportedException>(() => NifModelTestSupport.Read(bytes, path: path)).Message);
            return;
        }

        if (record["refusal"]?.GetValue<string>() is not null)
        {
            Assert.Throws<InvalidDataException>(() => NifModelTestSupport.Read(bytes, path: path));
            return;
        }

        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in record["geometry"]!.AsArray())
        {
            if (node!["baseTexture"]?["resolved"]?.GetValue<string>() is { } texture &&
                !files.ContainsKey(texture.Replace('/', '\\')))
            {
                files[texture.Replace('/', '\\')] =
                    ReadEntry(node["baseTexture"]!["archive"]!.GetValue<string>(), texture);
            }
        }

        await using var companions =
            NifModelTestSupport.Companions(files.Select(pair => (pair.Key, pair.Value)).ToArray());
        var result = NifModelTestSupport.ReadWith(bytes, companions.ResolveAsync, path: path);
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.StartsWith("Morrowind inferred from the NIF key", document.Units!.Evidence, StringComparison.Ordinal);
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
                ComparePrimitive(geometry, primitive);
            }

            var lead = Assert.Single(document.Meshes[matches[0].Row.Target.Index!.Value].Primitives);
            CompareBaseTexture(document, geometry["baseTexture"] as JsonObject, lead);
        }

        Assert.Equal(record["billboardModes"]!.AsArray().Select(mode => (ulong)mode!.GetValue<int>()).ToArray(),
            document.Nodes.Where(node => node.Billboard is not null).Select(node => node.Billboard!.RawMode!.Value)
                .Order().ToArray());
        Assert.Empty(document.Cameras);
        AssertReasons(result, record["cameras"]!, NifModelCoverage.CameraLegacyLayoutReason);
        AssertReasons(result, record["textureEffects"]!, NifModelCoverage.TextureEffectReason);
        AssertReasons(result, record["emptyShapes"]!, NifModelCoverage.EmptyGeometryReason);
    }

    /// <summary>
    ///     Every NIF-family entry of an archive reads or is declined exactly as the oracle predicts (no refusal), and the
    ///     reader types exactly the shapes, RootCollisionNodes and billboards the oracle predicts, with the Collision,
    ///     skinned and morphed shapes it predicts, and keeps the cameras and texture effects native with their reasons.
    ///     Control: the archive's NiTriShape blocks outnumber the typed shapes wherever a placed shape has no drawable
    ///     triangle (Morrowind.bsa: 29,886 blocks, 29,885 typed; the one is a_art_dragon_cuirass_c.nif block 32).
    /// </summary>
    /// <remarks>
    ///     The numbers are TestOutput/cut2-k8-morrowind-reader-20261013/receipts/k8-oracle-sweep.json (the oracle's sweep)
    ///     and k8-census.json (the block totals). Morrowind.bsa (5,895 entries) is the longest row.
    /// </remarks>
    [Theory]
    [InlineData("Morrowind.bsa", 5895, 97, 2, 29885, 5552, 2327, 252, 2682, 183, 3, 98, 29886)]
    [InlineData("Tribunal.bsa", 652, 31, 0, 3965, 616, 305, 16, 370, 0, 0, 0, 3965)]
    [InlineData("Bloodmoon.bsa", 935, 34, 0, 8008, 1185, 436, 55, 347, 1, 2, 8, 8008)]
    public void ArchiveTypesExactlyThePredictedBlocks(string archive, int files, int kf, int pixelData, int shapes,
        int collisionShapes, int skinnedShapes, int morphedShapes, int collisionNodes, int billboards, int cameras,
        int textureEffects, int everyShapeBlock)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = ArchivePath(archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        var typed = new Dictionary<string, int>(StringComparer.Ordinal);
        var native = new Dictionary<(string Kind, string? Reason), int>();
        var shapeBlocks = 0;
        var count = 0;
        var kfDeclines = 0;
        var pixelDeclines = 0;
        var refusals = 0;
        var collision = 0;
        var skinned = 0;
        var morphed = 0;
        foreach (var entry in reader.EnumerateFilePaths().ToList())
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var path = entry.Replace('\\', '/').ToLowerInvariant();
            if (!path.EndsWith(".nif", StringComparison.Ordinal) && !path.EndsWith(".kf", StringComparison.Ordinal))
            {
                continue;
            }

            count++;
            var bytes = Assert.IsType<byte[]>(reader.ReadFile(entry));
            ModelReadResult result;
            try
            {
                result = NifModelTestSupport.Read(bytes, path: path);
            }
            catch (NotSupportedException declined) when (declined.Message == NifModelProbe.MorrowindKfReason)
            {
                kfDeclines++;
                continue;
            }
            catch (NotSupportedException declined) when (declined.Message == NifModelProbe.MorrowindPixelDataReason)
            {
                pixelDeclines++;
                continue;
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
                if (kind == "NiTriShape")
                {
                    shapeBlocks++;
                }

                if (classification.Kind == ModelSourceCoverageKind.Typed)
                {
                    typed[kind] = typed.GetValueOrDefault(kind) + 1;
                }
                else
                {
                    native[(kind, classification.Reason)] = native.GetValueOrDefault((kind, classification.Reason)) + 1;
                }
            }

            foreach (var material in result.Document.Materials)
            {
                // MW-K8 R1 and R3: no Morrowind material draws specular, and every retail NiZBufferProperty sets Flags
                // bit 0 (1 and 3 only), so a declared depth state tests with LessEqual.
                if (material.Source?.SpecularColor is not null)
                {
                    Assert.Equal(0f, material.Source.SpecularFactor);
                }

                if (material.RenderState?.Depth is { } depth)
                {
                    Assert.True(depth.Test);
                    Assert.Equal(SceneCompareFunction.LessEqual, depth.Compare);
                }
            }

            var placed = NifModelTestSupport.Rows(result.Document, NifModelGeometryReader.PrimitiveKind)
                .Select(row => (Block: JsonNode.Parse(row.PayloadJson)!["geometryBlock"]!.GetValue<int>(),
                    Primitive: Assert.Single(result.Document.Meshes[row.Target.Index!.Value].Primitives)))
                .ToList();
            collision += placed.Where(pair => pair.Primitive.Purpose == ScenePrimitivePurpose.Collision)
                .Select(pair => pair.Block).Distinct().Count();
            skinned += placed.Where(pair => pair.Primitive.SkinInfluences is not null)
                .Select(pair => pair.Block).Distinct().Count();
            morphed += placed.Where(pair => pair.Primitive.MorphTargets.Count > 0)
                .Select(pair => pair.Block).Distinct().Count();
        }

        Assert.Equal(files, count);
        Assert.Equal(kf, kfDeclines);
        Assert.Equal(pixelData, pixelDeclines);
        Assert.Equal(0, refusals);
        Assert.Equal(shapes, typed.GetValueOrDefault("NiTriShape"));
        Assert.Equal(collisionShapes, collision);
        Assert.Equal(skinnedShapes, skinned);
        Assert.Equal(morphedShapes, morphed);
        Assert.Equal(collisionNodes, typed.GetValueOrDefault(NifModelNodeReader.RootCollisionNodeType));
        Assert.Equal(billboards, typed.GetValueOrDefault("NiBillboardNode"));
        Assert.Equal(cameras, native.GetValueOrDefault(("NiCamera", NifModelCoverage.CameraLegacyLayoutReason)));
        Assert.Equal(textureEffects,
            native.GetValueOrDefault(("NiTextureEffect", NifModelCoverage.TextureEffectReason)));
        Assert.Equal(everyShapeBlock, shapeBlocks);
        Assert.Equal(everyShapeBlock - shapes,
            native.GetValueOrDefault(("NiTriShape", NifModelCoverage.EmptyGeometryReason)));
    }

    /// <summary>One primitive against its shape record: counts, first vertex, purpose, skin and morph targets.</summary>
    private static void ComparePrimitive(JsonObject geometry, ScenePrimitive primitive)
    {
        Assert.Equal(geometry["vertices"]!.GetValue<int>(), primitive.Vertices.Count);
        Assert.Equal(geometry["keptTriangles"]!.GetValue<int>() * 3, primitive.Indices.Count);
        Assert.Equal(Math.Max(0, geometry["uvSets"]!.GetValue<int>() - 1),
            primitive.AdditionalTextureCoordinates.Count);
        CompareFirstVertex(geometry["firstVertex"]!.AsObject(), primitive.Vertices[0]);
        Assert.Equal(Enum.Parse<ScenePrimitivePurpose>(geometry["purpose"]!.GetValue<string>()), primitive.Purpose);
        if (geometry["skin"] is JsonObject skin)
        {
            Assert.Equal(skin["typed"]!.GetValue<bool>(), primitive.SkinInfluences is not null);
            if (skin["typed"]!.GetValue<bool>())
            {
                var influences = Assert.IsType<SceneSkinInfluences>(primitive.SkinInfluences);
                var stride = skin["stride"]!.GetValue<int>();
                Assert.Equal(stride, influences.InfluencesPerVertex);
                Assert.Equal(skin["firstJoints"]!.AsArray().Select(value => value!.GetValue<int>()).ToArray(),
                    influences.JointIndices.Take(stride).ToArray());
                Assert.Equal(skin["firstWeights"]!.AsArray().Select(value => value!.GetValue<float>()).ToArray(),
                    influences.Weights.Take(stride).ToArray());
            }
        }
        else
        {
            Assert.Null(primitive.SkinInfluences);
        }

        var targets = geometry["morphTargets"]!.GetValue<int>();
        Assert.Equal(targets, primitive.MorphTargets.Count);
        if (targets > 0)
        {
            Assert.Equal(Vector3Of(geometry["firstTargetFirstVector"]!), primitive.MorphTargets[0].PositionDeltas[0]);
        }
    }

    /// <summary>
    ///     The BaseColor layer the oracle predicts: none without a named base map on a UV set the data stores; otherwise
    ///     the authored name, the archive path it resolved to (as stored, else through its .dds spelling) or a missing
    ///     image whose reason names the .dds spelling tried, and the sampler of its clamp and filter modes.
    /// </summary>
    private static void CompareBaseTexture(ModelDocument document, JsonObject? expected, ScenePrimitive primitive)
    {
        var baseLayers = new List<SceneTextureLayer>();
        if (primitive.MaterialIndex is { } index)
        {
            baseLayers.AddRange(
                document.Materials[index].Layers.Where(layer => layer.Role == SceneTextureLayerRole.BaseColor));
        }

        if (expected is null)
        {
            Assert.Empty(baseLayers);
            return;
        }

        var layer = Assert.Single(baseLayers);
        var image = document.Images[layer.Binding.ImageIndex];
        Assert.Equal(expected["name"]!.GetValue<string>(), image.Name);
        if (expected["resolved"]?.GetValue<string>() is { } resolved)
        {
            Assert.True(image.Source!.MissingReason is null, image.Source.MissingReason);
            Assert.Equal(resolved, image.Source.Location!.AssetReference!.Path);
        }
        else
        {
            Assert.Contains(".dds spelling", image.Source!.MissingReason, StringComparison.Ordinal);
        }

        Assert.Equal(Sampler(expected["clamp"]!.GetValue<int>(), expected["filter"]!.GetValue<int>()),
            document.Samplers[layer.Binding.SamplerIndex]);
    }

    /// <summary>nif.xml's TexClampMode (S then T) and TexFilterMode (NEAREST, BILERP, TRILERP) as a sampler.</summary>
    private static SceneSampler Sampler(int clamp, int filter)
    {
        var (u, v) = clamp switch
        {
            0 => (SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge),
            1 => (SceneTextureWrap.ClampToEdge, SceneTextureWrap.Repeat),
            2 => (SceneTextureWrap.Repeat, SceneTextureWrap.ClampToEdge),
            _ => (SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)
        };
        var (min, mag) = filter switch
        {
            0 => (SceneTextureFilter.Nearest, SceneTextureFilter.Nearest),
            1 => (SceneTextureFilter.Linear, SceneTextureFilter.Linear),
            _ => (SceneTextureFilter.LinearMipmapLinear, SceneTextureFilter.Linear)
        };
        return new SceneSampler(u, v, min, mag);
    }

    /// <summary>The first vertex's stored position, normal, UV set 0 and color (each exact, when the record has it).</summary>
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
            var values = color.AsArray().Select(value => value!.GetValue<float>()).ToArray();
            Assert.Equal(new Vector4(values[0], values[1], values[2], values[3]), vertex.Color);
        }
    }

    /// <summary>Each listed block is NativeOnly with the reason.</summary>
    private static void AssertReasons(ModelReadResult result, JsonNode blocks, string reason)
    {
        foreach (var block in blocks.AsArray().Select(value => value!.GetValue<int>()))
        {
            var classification = result.Coverage.GetClassification($"block:{block}");
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, classification.Kind);
            Assert.Equal(reason, classification.Reason);
        }
    }

    private static string? ArchivePath(string archive)
    {
        return RealAssetPaths.SteamGameFile(GameFolder, @"Data Files\" + archive, StagedDataFiles + archive);
    }

    private static byte[] ReadEntry(string archive, string path)
    {
        var archivePath = ArchivePath(archive);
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
