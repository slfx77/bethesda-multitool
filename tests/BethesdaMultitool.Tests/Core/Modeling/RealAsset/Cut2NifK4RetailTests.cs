using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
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
///     Cut-2 package K4 retail acceptance on the Skyrim LE mesh archives (Steam install, resolved as
///     <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file): pinned files read through the full reader
///     and compared field by field with the independent oracle (<see cref="Cut2NifK4Expectations" />), two whole
///     archives read with the typed-block totals the oracle predicts, and (cut-2 package K4b) every archive read with the
///     counts of the five populations the TESV.exe reports discriminate. The oracle reads the stored bytes with
///     hand-transcribed BS 83 walkers, never BMT's decoder; since K4b its materials follow the TESV.exe rules
///     (TestOutput/cut2-k4b-skyrim-shader-semantics-20261012/scripts/k4b_oracle.py).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK4RetailTests
{
    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads with the oracle's geometry, skin and material for every placed drawable
    ///     geometry block, or is refused as corrupt exactly where the oracle finds a non-finite position or normal. The rows
    ///     cover every lighting shader type the retail census meets (0, 1, 2, 3, 4, 5, 6, 7, 11, 14, 16 and 18), the
    ///     effect shader with and without lighting, palette and scale, model-space normals, dismember skins, UV
    ///     transforms, double-sided, decal, rim, back and soft lighting, refraction, tree animation, the .btr segmented and
    ///     model-space LOD shapes and a .bto object shape. The comparisons carry their own controls (see
    ///     <see cref="CompareMaterial" />).
    /// </summary>
    [Theory]
    [InlineData("meshes/actors/character/character assets/eyesmale.nif")]
    [InlineData("meshes/actors/character/character assets/hair/argonianfemalehorns01.nif")]
    [InlineData("meshes/actors/character/character assets/hair/hairshorthumanfold.nif")]
    [InlineData("meshes/actors/character/character assets/malehead.nif")]
    [InlineData("meshes/actors/manekin/manekin_feet.nif")]
    [InlineData("meshes/animobjects/animobjectbookpage.nif")]
    [InlineData("meshes/armor/hide/m/bootslight_0.nif")]
    [InlineData("meshes/clutter/dwemer/dwerunnerend01.nif")]
    [InlineData("meshes/clutter/quest/tgwallrubbingblank.nif")]
    [InlineData("meshes/dungeons/caves/ice/clutter/caveiicicle01.nif")]
    [InlineData("meshes/effects/fxambblowingfogmenu.nif")]
    [InlineData("meshes/effects/fxsawdustonthe floor02.nif")]
    [InlineData("meshes/effects/fxwaterwalllpuddle01.nif")]
    [InlineData("meshes/effects/workingexamples/fxexternalemittanceexample.nif")]
    [InlineData("meshes/landscape/ice/frozenmarshicefloefrosts01.nif")]
    [InlineData("meshes/landscape/plants/kelptallstatic01.nif")]
    [InlineData("meshes/magic/aurawhisperprojectile.nif")]
    [InlineData("meshes/plants/deathbell01.nif")]
    [InlineData("meshes/shadertests/shaderspheres02.nif")]
    [InlineData("meshes/shadertests/testcaveepiccorner01.nif")]
    [InlineData("meshes/terrain/markarthworld/markarthworld.4.-44.-44.btr")]
    [InlineData("meshes/terrain/tamriel/objects/tamriel.16.80.64.bto")]
    [InlineData("meshes/terrain/tamriel/tamriel.32.-64.0.btr")]
    [InlineData("meshes/weapons/boundweapons/boundsword01.nif")]
    [InlineData("meshes/weapons/iron/irondagger.nif")]
    public void PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK4Expectations.Require(path);
        var bytes = ReadEntry(record["archive"]!.GetValue<string>(), path);
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        if (record["refusal"] is { } refusal)
        {
            var error = Assert.Throws<InvalidDataException>(() => NifModelTestSupport.Read(bytes, path: path));
            Assert.StartsWith($"NIF block {RefusedBlock(refusal.GetValue<string>())} (", error.Message,
                StringComparison.Ordinal);
            Assert.EndsWith("is not finite.", error.Message, StringComparison.Ordinal);
            return;
        }

        var result = NifModelTestSupport.Read(bytes, path: path);
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var rows = NifModelTestSupport.Rows(document, NifModelGeometryReader.PrimitiveKind)
            .Select(row => (Row: row, Payload: JsonNode.Parse(row.PayloadJson)!.AsObject())).ToList();
        foreach (var node in record["geometry"]!.AsArray())
        {
            var geometry = node!.AsObject();
            var block = geometry["geometry"]!.GetValue<int>();
            var (row, payload) = Assert.Single(rows, pair => pair.Payload["geometryBlock"]!.GetValue<int>() == block);
            var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
            Assert.Equal(geometry["vertices"]!.GetValue<int>(), primitive.Vertices.Count);
            Assert.Equal(geometry["keptTriangles"]!.GetValue<int>() * 3, primitive.Indices.Count);
            CompareSkin(geometry, payload, primitive);
            if (geometry["material"] is JsonObject material)
            {
                CompareMaterial(document, geometry, material, primitive);
            }
            else if (geometry["shaderType"] is null && geometry["alphaBlock"]!.GetValue<int>() < 0)
            {
                Assert.Null(primitive.MaterialIndex);
            }
        }
    }

    /// <summary>
    ///     Every Skyrim LE NIF-family entry of a whole archive reads, except the files the oracle predicts the existing
    ///     corrupt-input rule refuses (a non-finite stored position or normal on drawable geometry), and the reader types
    ///     exactly the geometry, data, shader, alpha and texture-set blocks the oracle predicts. Since cut-2 package K4b a
    ///     BSLODTriShape is typed too (HearthFires holds five; receipts/k4b-sweep.json of the K4b package). Control: the
    ///     oracle's count of every lighting and effect shader block in those files differs from the typed count, so a
    ///     reader that typed shaders without the placement and drawability rules fails the row.
    /// </summary>
    [Theory]
    [InlineData("Update.bsa", 86, 101, 0, 0, 0, 101, 95, 3, 3, 89, 99, "")]
    [InlineData("HearthFires.bsa", 428, 1536, 8, 0, 5, 1549, 1531, 11, 436, 1377, 1544,
        "meshes/_byoh/architecture/byohhouse/interface/byohinterfaceimpchandelier01.nif")]
    public void ArchiveSweepTypesExactlyThePredictedBlocks(string archive, int files, int triShapes, int segmented,
        int strips, int lodShapes, int triShapeData, int lighting, int effect, int alpha, int textureSets,
        int everyShaderBlock, string refused)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Skyrim", @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        var typed = new Dictionary<string, int>(StringComparer.Ordinal);
        var refusals = new List<string>();
        var count = 0;
        foreach (var entry in reader.EnumerateFilePaths().ToList())
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var path = entry.Replace('\\', '/').ToLowerInvariant();
            if (!path.EndsWith(".nif", StringComparison.Ordinal) && !path.EndsWith(".btr", StringComparison.Ordinal) &&
                !path.EndsWith(".bto", StringComparison.Ordinal))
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
            catch (InvalidDataException failure) when (failure.Message.EndsWith("is not finite.", StringComparison.Ordinal))
            {
                refusals.Add(path);
                continue;
            }

            var kinds = result.Coverage.Elements.ToDictionary(element => element.Identity, element => element.Kind,
                StringComparer.Ordinal);
            foreach (var classification in result.Coverage.Classifications)
            {
                if (classification.Kind == ModelSourceCoverageKind.Typed)
                {
                    var kind = kinds[classification.ElementIdentity];
                    typed[kind] = typed.GetValueOrDefault(kind) + 1;
                }
            }
        }

        string[] expectedRefusals = refused.Length == 0 ? [] : [refused];
        Assert.Equal(files, count);
        Assert.Equal(expectedRefusals, refusals);
        Assert.Equal(triShapes, typed.GetValueOrDefault("NiTriShape"));
        Assert.Equal(segmented, typed.GetValueOrDefault("BSSegmentedTriShape"));
        Assert.Equal(strips, typed.GetValueOrDefault("NiTriStrips"));
        Assert.Equal(lodShapes, typed.GetValueOrDefault("BSLODTriShape"));
        Assert.Equal(triShapeData, typed.GetValueOrDefault("NiTriShapeData"));
        Assert.Equal(lighting, typed.GetValueOrDefault("BSLightingShaderProperty"));
        Assert.Equal(effect, typed.GetValueOrDefault("BSEffectShaderProperty"));
        Assert.Equal(alpha, typed.GetValueOrDefault("NiAlphaProperty"));
        Assert.Equal(textureSets, typed.GetValueOrDefault("BSShaderTextureSet"));
        Assert.NotEqual(everyShaderBlock, lighting + effect);
    }

    /// <summary>
    ///     Cut-2 package K4b: every Skyrim LE NIF-family entry of an archive through the full reader, counting the five
    ///     populations the TESV.exe reports discriminate, each of which the K4 reading gets wrong (it counts 0 for each):
    ///     lighting drawables whose vertex alpha is not opacity although SLSF1 3 is set, over stored colors with an alpha
    ///     below 1 and an alpha property that blends or tests (the loaded Tree, LODObj, LODObjHD or MTLand technique);
    ///     type-1 drawables whose environment mask is the normal map's alpha (slot 5 empty); slot 2 sampled as the
    ///     soft-lighting map on a type other than 2, 4 and 5 without Rim_Lighting; effect drawables with the Blood
    ///     technique; and lighting drawables storing a Glossiness at or below 0, none of which declares one.
    /// </summary>
    /// <remarks>
    ///     The numbers are the reader's population, measured by TestOutput/cut2-k4b-skyrim-shader-semantics-20261012/
    ///     scripts/k4b_pins.py (receipts/k4b-pins.json), whose report population reproduces the reports' figures exactly:
    ///     189, 3,974, 3,688, 239 and 421 over 82,563 lighting and 6,304 effect drawables. The reader's totals (280, 3,990,
    ///     3,799, 239, 437) differ by known drawables: the reports count 54 Tree and 54 soft drawables with no triangle,
    ///     which the reader does not draw; the reader adds the BSLODTriShape it types since K4b (145 Tree, 17 environment,
    ///     166 soft, 16 glossiness); one soft drawable sits in a refused file (greybeardstatic.nif), and one environment
    ///     drawable has an empty slot 4, so no environment layer binds (farskin_alduin.nif block 69). A whole archive
    ///     reads every file through the full reader, so the Skyrim - Meshes.bsa row is the longest Bucket-B case; run it
    ///     on its own when needed.
    /// </remarks>
    [Theory]
    [InlineData("Skyrim - Meshes.bsa", 22460, 10, 62796, 4520, 176, 1316, 2850, 190, 416)]
    [InlineData("Dawnguard.bsa", 2966, 0, 8519, 785, 39, 1224, 474, 23, 18)]
    [InlineData("Dragonborn.bsa", 6346, 5, 11886, 929, 41, 1437, 422, 26, 1)]
    [InlineData("HearthFires.bsa", 428, 1, 1531, 11, 24, 13, 53, 0, 2)]
    [InlineData("Update.bsa", 86, 0, 95, 3, 0, 0, 0, 0, 0)]
    public void EngineSemanticsMatchTheVerifiedCensus(string archive, int files, int refused, int lighting, int effect,
        int tree, int environment, int soft, int blood, int glossiness)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Skyrim", @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        var census = new EngineCensus();
        var count = 0;
        var refusals = 0;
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
            if (!IsSkyrimLeKey(bytes))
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

            census.Add(result.Document);
        }

        Assert.Equal(files, count);
        Assert.Equal(refused, refusals);
        Assert.Equal(lighting, census.Lighting);
        Assert.Equal(effect, census.Effect);
        Assert.Equal(tree, census.Tree);
        Assert.Equal(environment, census.NormalAlphaMasks);
        Assert.Equal(soft, census.Soft);
        Assert.Equal(blood, census.Blood);
        Assert.Equal(glossiness, census.Glossiness);
        Assert.Equal(0, census.DeclaredGlossiness);
    }

    /// <summary>True for the header of a 20.2.0.7, user 12, BS 83, little-endian file (k4_census.parse_header's test).</summary>
    private static bool IsSkyrimLeKey(byte[] bytes)
    {
        var newline = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 64));
        if (newline < 0 || bytes.Length < newline + 18)
        {
            return false;
        }

        var position = newline + 1;
        return BitConverter.ToUInt32(bytes, position) == 0x14020007 && bytes[position + 4] == 1 &&
               BitConverter.ToUInt32(bytes, position + 5) == 12 && BitConverter.ToUInt32(bytes, position + 13) == 83;
    }

    private static byte[] ReadEntry(string archive, string path)
    {
        var archivePath = RealAssetPaths.SteamGameFile("Skyrim", @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        return Assert.IsType<byte[]>(reader.ReadFile(path));
    }

    /// <summary>
    ///     The skin instance type the geometry names, whether a skin is typed (the oracle's prediction from the stored bones
    ///     and weights) and, for a dismember instance, whether the body-part face stream is typed.
    /// </summary>
    internal static void CompareSkin(JsonObject geometry, JsonObject payload, ScenePrimitive primitive)
    {
        if (geometry["skin"] is not { } skin)
        {
            Assert.Null(primitive.SkinInfluences);
            return;
        }

        Assert.Equal(skin.GetValue<string>(), payload["skinInstanceType"]!.GetValue<string>());
        Assert.Equal(geometry["skinTyped"]!.GetValue<bool>(), primitive.SkinInfluences is not null);
        Assert.Equal(geometry["dismemberFaces"]!.GetValue<bool>(),
            primitive.Attributes.Any(stream => stream.Name == NifModelDismemberFaces.BodyPartAttribute));
    }

    /// <summary>
    ///     The material against the oracle: layers (role, authored path, environment constant and swizzle, in order), the
    ///     omitted layers by their origin, base color, unlit, specular, glossiness and emission, depth, culling,
    ///     vertex-color routing, the texture transform, the sampler's wrapping, the alpha state and the effect falloff; since
    ///     cut-2 package K4b also the loaded technique, the 'uncarried' and 'approximated' rows by field and slot 2's
    ///     soft or rim role. Controls: a filled slot the technique does not sample is an omitted origin and binds no layer
    ///     (a slot-number mapping fails); a model-space slot 1 binds no normal layer; an effect Base Color Scale other than
    ///     1 changes the stored color (an unscaled reading fails). Cut-2 package K5 reuses it for Skyrim SE
    ///     (<see cref="Cut2NifK5RetailTests" />): the BS 100 shader fields and the derivation are the BS 83 ones.
    /// </summary>
    internal static void CompareMaterial(ModelDocument document, JsonObject geometry, JsonObject expected,
        ScenePrimitive primitive)
    {
        var index = Assert.IsType<int>(primitive.MaterialIndex);
        var material = document.Materials[index];
        var source = material.Source!;
        var state = material.RenderState!;
        var payload = JsonNode.Parse(Assert.Single(NifModelTestSupport.Rows(document,
            NifModelMaterialReader.MaterialKind), row => row.Target.Index == index).PayloadJson)!.AsObject();
        Assert.Equal(expected["unlit"]!.GetValue<bool>(), source.Unlit);
        Assert.Equal(Vector4Of(expected["baseColor"]!), source.BaseColor);
        var layers = expected["layers"]!.AsArray().Select(layer => layer!.AsObject()).ToList();
        Assert.Equal(layers.Select(layer => Enum.Parse<SceneTextureLayerRole>(layer["role"]!.GetValue<string>())),
            material.Layers.Select(layer => layer.Role));
        Assert.Equal(layers.Select(layer => layer["path"]!.GetValue<string>()),
            material.Layers.Select(layer => document.Images[layer.Binding.ImageIndex].Name));
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i]["constant"] is { } constant)
            {
                Assert.Equal(new Vector4(constant.GetValue<float>()), material.Layers[i].Constant);
            }

            Assert.Equal(Swizzle(layers[i]["swizzle"]?.GetValue<string>()), material.Layers[i].Swizzle);
        }

        Assert.Equal(ExpectedNames(expected["uncarried"]!), RowNames(payload["uncarried"]!));
        Assert.Equal(ExpectedNames(expected["approximated"]!), RowNames(payload["approximated"]!));

        var omitted = payload["omittedLayers"]!.AsArray().Select(row => row!["source"]!.GetValue<string>()).ToList();
        var expectedOmitted = expected["omittedSources"]!.AsArray().Select(row => row!.GetValue<string>());
        Assert.Equal(expectedOmitted.Order(StringComparer.Ordinal), omitted.Order(StringComparer.Ordinal));
        var bound = payload["layers"]!.AsArray().Select(row => row!["source"]!.GetValue<string>()).ToHashSet();
        Assert.All(omitted, origin => Assert.DoesNotContain(origin, bound));
        if (expected["kind"]!.GetValue<string>() == "effect")
        {
            CompareEffect(geometry, expected, source, state);
        }
        else
        {
            if ((geometry["shader"]!["sf1"]!.GetValue<uint>() & (1u << 12)) != 0)
            {
                Assert.DoesNotContain(material.Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
            }

            CompareLighting(expected, source);
            CompareTechnique(expected, payload);
        }

        Assert.Equal(expected["depthTest"]!.GetValue<bool>(), state.Depth!.Test);
        Assert.Equal(expected["depthWrite"]!.GetValue<bool>(), state.Depth.Write);
        Assert.Equal(expected["cullNone"]!.GetValue<bool>() ? (SceneCullMode?)SceneCullMode.None : null, state.Cull);
        Assert.Equal(expected["vertexColors"]!.GetValue<bool>()
            ? SceneVertexColorSource.AmbientDiffuse
            : SceneVertexColorSource.Ignore, state.VertexColorUse!.Source);
        Assert.Equal(expected["vertexAlpha"]!.GetValue<bool>(), state.VertexColorUse.UseAlphaForOpacity);
        SceneTextureTransform? transform = expected["transform"] is JsonObject uv
            ? new SceneTextureTransform(Vector2Of(uv["offset"]!), Vector2Of(uv["scale"]!))
            : null;
        Assert.All(material.Layers, layer => Assert.Equal(transform, layer.Binding.Transform));
        var wrap = expected["clamp"]!.GetValue<uint>() switch
        {
            0 => (SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge),
            1 => (SceneTextureWrap.ClampToEdge, SceneTextureWrap.Repeat),
            2 => (SceneTextureWrap.Repeat, SceneTextureWrap.ClampToEdge),
            _ => (SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)
        };
        Assert.All(material.Layers, layer =>
        {
            var sampler = document.Samplers[layer.Binding.SamplerIndex];
            Assert.Equal(wrap, (sampler.WrapU, sampler.WrapV));
        });
        if (expected["alpha"] is JsonObject alpha)
        {
            var flags = alpha["flags"]!.GetValue<int>();
            Assert.Equal((flags & 1) != 0, state.Blend!.Enabled);
            Assert.Equal((flags & 0x200) != 0, state.AlphaTest!.Enabled);
            Assert.Equal(alpha["threshold"]!.GetValue<ulong>(), state.AlphaTest.RawReference);
        }
        else
        {
            Assert.Null(state.AlphaTest);
        }
    }

    private static void CompareEffect(JsonObject geometry, JsonObject expected, SceneMaterialSource source,
        SceneRenderState state)
    {
        var stored = Vector4Of(geometry["shader"]!["baseColor"]!);
        var scale = geometry["shader"]!["baseColorScale"]!.GetValue<float>();
        if (Math.Abs(scale - 1f) > 0f && stored.X + stored.Y + stored.Z > 0f)
        {
            Assert.NotEqual(stored, source.BaseColor);
        }

        var falloff = expected["falloff"]!.AsArray().Select(value => (double)value!.GetValue<float>()).ToArray();
        var ramp = state.ViewAngleOpacity!;
        Assert.Equal(expected["falloffEnabled"]!.GetValue<bool>(), ramp.Enabled);
        Assert.Equal(falloff, new[] { ramp.StartCosine, ramp.StopCosine, ramp.StartOpacity, ramp.StopOpacity });
    }

    private static void CompareLighting(JsonObject expected, SceneMaterialSource source)
    {
        Assert.Equal(Vector3OrNull(expected["specularColor"]), source.SpecularColor);
        Assert.Equal(FloatOrNull(expected["specularFactor"]), source.SpecularFactor);
        Assert.Equal(FloatOrNull(expected["glossiness"]), source.Glossiness);
        Assert.Equal(Vector3OrNull(expected["emissiveColor"]), source.EmissiveColor);
        Assert.Equal(FloatOrNull(expected["emissiveMultiplier"]), source.EmissiveMultiplier);
    }

    /// <summary>
    ///     The loaded technique (the oracle's own FindLoadedTechniqueID over the shipped pixel shaders) and slot 2's role:
    ///     sampled as the soft-lighting or rim-light map, the omitted row for slot 2 says which.
    /// </summary>
    private static void CompareTechnique(JsonObject expected, JsonObject payload)
    {
        var technique = expected["technique"]!.AsObject();
        var actual = payload["shade"]!["technique"]!.AsObject();
        Assert.Equal(technique["unique"]!.GetValue<string>(), actual["uniqueFeature"]!.GetValue<string>());
        var loaded = technique["loaded"] is { } value
            ? "0x" + value.GetValue<long>().ToString("x", System.Globalization.CultureInfo.InvariantCulture)
            : null;
        Assert.Equal(loaded, actual["loaded"]?.GetValue<string>());
        if (expected["slot2Sampled"]?.GetValue<string>() is not { } role)
        {
            return;
        }

        var token = role == "soft" ? NifSkyrimShaderMaterial.SoftLightingMap : NifSkyrimShaderMaterial.RimLightMap;
        Assert.Contains(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>().StartsWith("texture set slot 2", StringComparison.Ordinal) &&
                   row["reason"]!.GetValue<string>().Contains(token, StringComparison.Ordinal));
    }

    /// <summary>The oracle's swizzle names: none (identity), red, alpha, or the specular map's alpha from red.</summary>
    private static SceneTextureSwizzle Swizzle(string? name)
    {
        return name switch
        {
            null => SceneTextureSwizzle.Identity,
            "red" => new SceneTextureSwizzle(SceneTextureChannel.Red, SceneTextureChannel.Red, SceneTextureChannel.Red,
                SceneTextureChannel.Red),
            "alpha" => new SceneTextureSwizzle(SceneTextureChannel.Alpha, SceneTextureChannel.Alpha,
                SceneTextureChannel.Alpha, SceneTextureChannel.Alpha),
            "specularRed" => new SceneTextureSwizzle(SceneTextureChannel.Red, SceneTextureChannel.Green,
                SceneTextureChannel.Blue, SceneTextureChannel.Red),
            _ => throw new InvalidDataException("Unknown oracle swizzle " + name)
        };
    }

    private static List<string> ExpectedNames(JsonNode names)
    {
        return names.AsArray().Select(name => name!.GetValue<string>()).Order(StringComparer.Ordinal).ToList();
    }

    private static List<string> RowNames(JsonNode rows)
    {
        return rows.AsArray().Select(row => row!["field"]!.GetValue<string>()).Order(StringComparer.Ordinal).ToList();
    }

    private static Vector4 Vector4Of(JsonNode node)
    {
        var values = node.AsArray().Select(value => value!.GetValue<float>()).ToArray();
        return new Vector4(values[0], values[1], values[2], values[3]);
    }

    private static Vector2 Vector2Of(JsonNode node)
    {
        var values = node.AsArray().Select(value => value!.GetValue<float>()).ToArray();
        return new Vector2(values[0], values[1]);
    }

    private static Vector3? Vector3OrNull(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var values = node.AsArray().Select(value => value!.GetValue<float>()).ToArray();
        return new Vector3(values[0], values[1], values[2]);
    }

    private static float? FloatOrNull(JsonNode? node)
    {
        return node?.GetValue<float>();
    }

    /// <summary>The data block an oracle refusal names, from its trailing "(block N)".</summary>
    private static int RefusedBlock(string refusal)
    {
        var start = refusal.LastIndexOf("(block ", StringComparison.Ordinal);
        Assert.True(start >= 0, refusal);
        start += "(block ".Length;
        return int.Parse(refusal[start..refusal.IndexOf(')', start)], System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The five K4b populations over the drawables (primitives) of read documents.</summary>
    private sealed class EngineCensus
    {
        private static readonly SceneTextureSwizzle AlphaEverywhere = new(SceneTextureChannel.Alpha,
            SceneTextureChannel.Alpha, SceneTextureChannel.Alpha, SceneTextureChannel.Alpha);

        public int Lighting { get; private set; }

        public int Effect { get; private set; }

        public int Tree { get; private set; }

        public int NormalAlphaMasks { get; private set; }

        public int Soft { get; private set; }

        public int Blood { get; private set; }

        public int Glossiness { get; private set; }

        public int DeclaredGlossiness { get; private set; }

        public void Add(ModelDocument document)
        {
            var materials = NifModelTestSupport.Rows(document, NifModelMaterialReader.MaterialKind)
                .ToDictionary(row => row.Target.Index!.Value, row => JsonNode.Parse(row.PayloadJson)!.AsObject());
            foreach (var row in NifModelTestSupport.Rows(document, NifModelGeometryReader.PrimitiveKind))
            {
                var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
                if (primitive.MaterialIndex is not { } index || materials[index]["shade"] is not JsonObject shade)
                {
                    continue;
                }

                var type = shade["type"]?.GetValue<string>();
                if (type == "BSLightingShaderProperty")
                {
                    AddLighting(document.Materials[index], materials[index], shade, primitive);
                }
                else if (type == "BSEffectShaderProperty")
                {
                    Effect++;
                    Blood += materials[index]["uncarried"]!.AsArray()
                        .Any(fact => fact!["field"]!.GetValue<string>() == "SLSF2 Weapon_Blood")
                        ? 1
                        : 0;
                }
            }
        }

        private void AddLighting(SceneMaterial material, JsonObject payload, JsonObject shade, ScenePrimitive primitive)
        {
            Lighting++;
            var flags1 = shade["shaderFlags1"]!.GetValue<uint>();
            var flags2 = shade["shaderFlags2"]!.GetValue<uint>();
            var shaderType = shade["shaderType"]!.GetValue<uint>();
            var alpha = payload["alpha"] as JsonObject;
            var blendOrTest = alpha is not null &&
                              (alpha["alphaBlend"]!.GetValue<bool>() || alpha["alphaTest"]!.GetValue<bool>());
            if (!material.RenderState!.VertexColorUse!.UseAlphaForOpacity && (flags1 & (1u << 3)) != 0 &&
                primitive.PrimaryColorAttributeIndex is not null && primitive.Vertices.Any(v => v.Color.W < 1f) &&
                blendOrTest)
            {
                Tree++;
            }

            if (shaderType == 1 && material.Layers.Any(layer =>
                    layer.Role == SceneTextureLayerRole.EnvironmentMask && layer.Swizzle == AlphaEverywhere))
            {
                NormalAlphaMasks++;
            }

            if (shaderType is not (2 or 4 or 5) && (flags2 & (1u << 26)) == 0 && payload["omittedLayers"]!.AsArray()
                    .Any(fact => fact!["source"]!.GetValue<string>() == "texture set slot 2" &&
                                 fact["reason"]!.GetValue<string>().Contains(NifSkyrimShaderMaterial.SoftLightingMap,
                                     StringComparison.Ordinal)))
            {
                Soft++;
            }

            if (shade["glossiness"] is { } stored && stored.GetValueKind() == JsonValueKind.Number &&
                stored.GetValue<float>() <= 0f)
            {
                Glossiness++;
                DeclaredGlossiness += material.Source!.Glossiness is <= 0f ? 1 : 0;
            }
        }
    }
}
