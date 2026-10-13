using System.Globalization;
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
///     Cut-2 package K5 retail acceptance on the Skyrim SE archives (Steam install, resolved as
///     <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file): pinned files read through the full reader
///     and compared field by field with the independent oracle (<see cref="Cut2NifK5Expectations" />), and every archive
///     read with the typed-block totals the oracle predicts. The oracle reads the stored bytes with hand-transcribed BS
///     100 walkers, never BMT's decoder (TestOutput/cut2-k5-skyrim-se-reader-20261012/scratch/k5_oracle.py); its
///     materials are K4b's TESV.exe derivation, which K5 applies to Skyrim SE as Assumed.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK5RetailTests
{
    /// <summary>The Steam folder of Skyrim Special Edition.</summary>
    private const string GameFolder = "Skyrim Special Edition";

    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads with exactly the oracle's placed drawable shapes, each with the oracle's
    ///     counts, first vertex, vertex-data source, skin and material, or is refused as corrupt exactly where the oracle
    ///     predicts: a non-finite placed transform (greybeardstatic.nif, irkngthandpipeexplosion.nif). A skin palette that
    ///     repeats a bone merges a slot into an earlier joint of the same bone when their Skin Transforms are bit-identical
    ///     (treeaspen05.nif, treelatanpalmtree01.nif) and otherwise gives the slot a proxy joint (treeaspen01.nif,
    ///     treepineforestash04.nif): the merged and proxy slots are the oracle's, and the skinned rest positions of sampled
    ///     vertices equal the engine's formula (sum of w x bone world x the slot's Skin Transform x v at the scene graph's
    ///     stored pose) within Float32 tolerance, while their static positions are more than one unit away (the control).
    ///     The rows cover static BSTriShape with the common attribute sets,
    ///     skinned BSTriShape read from its NiSkinPartition (dismember faces typed, and one partition whose triangles do
    ///     not give each face one body part), the FaceGen and hair BSDynamicTriShape (eye data included), a .btr
    ///     BSSubIndexTriShape and type-18 BSTriShape, a .bto BSSubIndexTriShape, the SE NiTriShape and BSLODTriShape, the
    ///     lighting shader types 0 to 6, 11, 14, 16 and 18, the effect shader, the water and sky shaders (native), skin data
    ///     without weights (influences from the partitions), shapes that store no vertex data (no primitive), and the
    ///     Creation Club and _ResourcePack archives.
    /// </summary>
    [Theory]
    [InlineData("meshes/actors/character/character assets/eyesmale.nif")]
    [InlineData("meshes/actors/character/character assets/femalebody_0.nif")]
    [InlineData("meshes/actors/character/character assets/hair/hairshorthumanfold.nif")]
    [InlineData("meshes/actors/character/character assets/hair/male/hair01.nif")]
    [InlineData("meshes/actors/character/character assets/malehead.nif")]
    [InlineData("meshes/actors/character/facegendata/facegeom/dragonborn.esm/0001773a.nif")]
    [InlineData("meshes/actors/male/greybeardstatic.nif")]
    [InlineData("meshes/architecture/farmhouse/farmhouse01.nif")]
    [InlineData("meshes/architecture/farmhouse/lumbermill01waterwheel01.nif")]
    [InlineData("meshes/architecture/markarth/markarthhousedoorway02.nif")]
    [InlineData("meshes/architecture/whiterun/wrterrain/wrwaterpool01.nif")]
    [InlineData("meshes/armor/hide/m/bootslight_0.nif")]
    [InlineData("meshes/clothes/prisoner/prisonerrags_0.nif")]
    [InlineData("meshes/clutter/elderscroll/elderscrollfurled.nif")]
    [InlineData("meshes/dlc01/clutter/vampireclutter/dlc01vampirethrallfeedta01.nif")]
    [InlineData("meshes/dlc02/landscape/trees/treepineforestash04.nif")]
    [InlineData("meshes/dlc02/landscape/trees/treepineforestdeadashl01.nif")]
    [InlineData("meshes/dungeons/caves/ice/clutter/caveiiciclemed01.nif")]
    [InlineData("meshes/dungeons/caves/ice/pillars/caveilfpillar01.nif")]
    [InlineData("meshes/dungeons/caves/ice/pillars/caveilpillar01.nif")]
    [InlineData("meshes/dungeons/nordic/levers/pullchainanim/norpullchainanim01.nif")]
    [InlineData("meshes/effects/irkngthandpipeexplosion.nif")]
    [InlineData("meshes/landscape/plants/kelptallstatic01.nif")]
    [InlineData("meshes/landscape/trees/treeaspen01.nif")]
    [InlineData("meshes/landscape/trees/treeaspen05.nif")]
    [InlineData("meshes/magic/lightningbolt01.nif")]
    [InlineData("meshes/plants/deathbell01.nif")]
    [InlineData("meshes/plants/floradeathbell01.nif")]
    [InlineData("meshes/sky/stars.nif")]
    [InlineData("meshes/terrain/dlc2apocryphaworld/dlc2apocryphaworld.32.-18.14.btr")]
    [InlineData("meshes/terrain/dlc2apocryphaworld/dlc2apocryphaworld.4.-22.-10.btr")]
    [InlineData("meshes/terrain/tamriel/objects/tamriel.16.80.64.bto")]
    [InlineData("meshes/terrain/tamriel/tamriel.32.-64.0.btr")]
    [InlineData("meshes/weapons/boundweapons/boundsword01.nif")]
    [InlineData("meshes/weapons/iron/irondagger.nif")]
    [InlineData("meshes/_resourcepack/landscape/plants/aloevera01.nif")]
    [InlineData("meshes/_resourcepack/landscape/trees/treelatanpalmtree01.nif")]
    [InlineData("meshes/_resourcepack/landscape/trees/treesnowgum01.nif")]
    [InlineData("meshes/actors/character/facegendata/facegeom/ccbgssse001-fish.esm/000008f6.nif")]
    [InlineData("meshes/creationclub/bgssse025/armor/darkseducer/darkseducercuirassm_0.nif")]
    public void PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK5Expectations.Require(path);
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
        Assert.Equal(
            record["geometry"]!.AsArray().Select(node => node!["geometry"]!.GetValue<int>()).Order().ToArray(),
            rows.Select(pair => pair.Payload["geometryBlock"]!.GetValue<int>()).Distinct().Order().ToArray());
        foreach (var node in record["geometry"]!.AsArray())
        {
            var geometry = node!.AsObject();
            var block = geometry["geometry"]!.GetValue<int>();
            var matches = rows.Where(pair => pair.Payload["geometryBlock"]!.GetValue<int>() == block).ToList();
            Assert.NotEmpty(matches);
            foreach (var (row, payload) in matches)
            {
                var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
                Assert.Equal(geometry["vertices"]!.GetValue<int>(), primitive.Vertices.Count);
                Assert.Equal(geometry["keptTriangles"]!.GetValue<int>() * 3, primitive.Indices.Count);
                if (geometry["firstVertex"] is JsonObject first)
                {
                    CompareFirstVertex(first, primitive.Vertices[0]);
                    var source = payload["vertexData"]!["source"]!.GetValue<string>();
                    Assert.Equal(geometry["partitionBlock"] is JsonValue, source.StartsWith("NiSkinPartition",
                        StringComparison.Ordinal));
                }

                Cut2NifK4RetailTests.CompareSkin(geometry, payload, primitive);
                CompareRepeatedJoints(document, geometry, payload);
                if (geometry["restSamples"] is JsonArray samples)
                {
                    CompareRestPositions(document, row.Target.Index.Value, primitive, samples);
                }
            }

            var lead = Assert.Single(document.Meshes[matches[0].Row.Target.Index!.Value].Primitives);
            if (geometry["material"] is JsonObject material)
            {
                Cut2NifK4RetailTests.CompareMaterial(document, geometry, material, lead);
                AssertCarriedOver(document, lead);
            }
            else if (geometry["shaderType"] is null && geometry["alphaBlock"]!.GetValue<int>() < 0)
            {
                Assert.Null(lead.MaterialIndex);
            }
        }
    }

    /// <summary>
    ///     Every Skyrim SE NIF-family entry of an archive reads, except the files the oracle predicts the existing
    ///     corrupt-input rule refuses (a non-finite placed transform), and the reader types exactly the shapes, partitions,
    ///     shaders, alpha properties and texture sets the oracle predicts, with the skins and dismember face streams it
    ///     predicts and, for palettes that repeat a bone (K5 amendment), the shapes whose palette only merged, the shapes
    ///     with proxy joints and the proxy joints in all. Any other refusal fails the row. Control: the oracle's count of
    ///     every Skyrim shader block in those files differs from the typed shaders wherever a placed-drawable rule
    ///     matters, so a reader that typed shaders without it fails the row.
    /// </summary>
    /// <remarks>
    ///     The numbers are TestOutput/cut2-k5-skyrim-se-reader-20261012/receipts/k5-sweep.json (the oracle's sweep). A whole
    ///     archive reads every file through the full reader, so the Skyrim - Meshes0.bsa row is the longest Bucket-B case;
    ///     run it on its own when needed.
    /// </remarks>
    [Theory]
    [InlineData("Skyrim - Meshes0.bsa", 18861, 2, 52265, 21053, 0, 68, 23, 26703,
        67088, 4602, 30694, 57395, 26730, 15726, 8, 17, 76, 72861)]
    [InlineData("Skyrim - Meshes1.bsa", 13847, 3, 19047, 0, 6760, 168, 20, 205,
        17997, 1761, 3190, 16263, 205, 2, 15, 32, 136, 20299)]
    [InlineData("_ResourcePack.bsa", 149, 0, 378, 0, 0, 4, 0, 49, 347, 35, 130, 288, 49, 0, 7, 0, 0, 394)]
    [InlineData("ccBGSSSE001-Fish.bsa", 231, 0, 444, 217, 0, 0, 0, 377, 559, 87, 354, 509, 377, 184, 0, 0, 0, 650)]
    [InlineData("ccBGSSSE025-AdvDSGS.bsa", 266, 0, 465, 310, 0, 0, 0, 455, 701, 74, 447, 647, 455, 286, 0, 0, 0, 778)]
    [InlineData("ccBGSSSE037-Curios.bsa", 65, 0, 120, 0, 0, 0, 0, 0, 109, 11, 70, 69, 0, 0, 0, 0, 0, 120)]
    [InlineData("ccQDRSSE001-SurvivalMode.bsa", 4, 0, 19, 0, 0, 0, 0, 0, 2, 14, 14, 2, 0, 0, 0, 0, 0, 22)]
    [InlineData("Skyrim - Animations.bsa", 44, 0, 105, 8, 0, 0, 0, 11, 109, 3, 23, 98, 11, 5, 0, 0, 0, 112)]
    public void ArchiveTypesExactlyThePredictedBlocks(string archive, int files, int nonFinite, int triShapes,
        int dynamicShapes, int subIndexShapes, int niTriShapes, int lodShapes, int partitions, int lighting, int effect,
        int alpha, int textureSets, int skins, int dismemberFaces, int mergedRepeatedSkins, int proxiedSkins,
        int proxyJoints,
        int everyShaderBlock)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        var typed = new Dictionary<string, int>(StringComparer.Ordinal);
        var count = 0;
        var nonFiniteRefusals = 0;
        var skinned = 0;
        var faces = 0;
        var merged = 0;
        var proxied = 0;
        var proxyNodes = 0;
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
            if (!IsSkyrimSeKey(bytes))
            {
                continue;
            }

            count++;
            ModelReadResult result;
            try
            {
                result = NifModelTestSupport.Read(bytes, path: path);
            }
            catch (InvalidDataException failure) when (failure.Message.EndsWith("is not finite.", StringComparison.Ordinal))
            {
                nonFiniteRefusals++;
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

            var (fileSkins, fileFaces, fileMerged, fileProxied, fileProxies) = SkinCounts(result.Document);
            skinned += fileSkins;
            faces += fileFaces;
            merged += fileMerged;
            proxied += fileProxied;
            proxyNodes += fileProxies;
        }

        Assert.Equal(files, count);
        Assert.Equal(nonFinite, nonFiniteRefusals);
        Assert.Equal(triShapes, typed.GetValueOrDefault("BSTriShape"));
        Assert.Equal(dynamicShapes, typed.GetValueOrDefault("BSDynamicTriShape"));
        Assert.Equal(subIndexShapes, typed.GetValueOrDefault("BSSubIndexTriShape"));
        Assert.Equal(niTriShapes, typed.GetValueOrDefault("NiTriShape"));
        Assert.Equal(lodShapes, typed.GetValueOrDefault("BSLODTriShape"));
        Assert.Equal(partitions, typed.GetValueOrDefault("NiSkinPartition"));
        Assert.Equal(lighting, typed.GetValueOrDefault("BSLightingShaderProperty"));
        Assert.Equal(effect, typed.GetValueOrDefault("BSEffectShaderProperty"));
        Assert.Equal(alpha, typed.GetValueOrDefault("NiAlphaProperty"));
        Assert.Equal(textureSets, typed.GetValueOrDefault("BSShaderTextureSet"));
        Assert.Equal(skins, skinned);
        Assert.Equal(dismemberFaces, faces);
        Assert.Equal(mergedRepeatedSkins, merged);
        Assert.Equal(proxiedSkins, proxied);
        Assert.Equal(proxyJoints, proxyNodes);
        if (everyShaderBlock != lighting + effect)
        {
            Assert.NotEqual(everyShaderBlock, typed.GetValueOrDefault("BSLightingShaderProperty") +
                                              typed.GetValueOrDefault("BSEffectShaderProperty"));
        }
    }

    /// <summary>
    ///     The repeated-joint outcome the oracle predicts for a skinned shape (K5 amendment): the merged slots and the
    ///     proxy slots, the merge and proxy diagnostics, and every proxy joint a Helper node of the document.
    /// </summary>
    private static void CompareRepeatedJoints(ModelDocument document, JsonObject geometry, JsonObject payload)
    {
        var facts = payload["skin"]?["repeatedJoints"];
        if (geometry["repeatedJoints"] is not JsonObject expected)
        {
            Assert.Null(facts);
            return;
        }

        Assert.NotNull(facts);
        Assert.Equal(Integers(expected["mergedSlots"]!), Integers(facts["mergedSlots"]!));
        Assert.Equal(Integers(expected["proxySlots"]!), Integers(facts["proxySlots"]!));
        if (Integers(expected["mergedSlots"]!).Length > 0)
        {
            Assert.Contains(document.Diagnostics, row => row.Code == NifModelSkinReader.MergedRepeatedJointsDiagnostic);
        }

        var proxies = facts["proxyJoints"]!.AsArray();
        Assert.Equal(Integers(expected["proxySlots"]!).Length, proxies.Count);
        foreach (var proxy in proxies)
        {
            var node = document.Nodes[proxy!["node"]!.GetValue<int>()];
            Assert.Equal(SceneNodeRole.Helper, node.Role);
            Assert.Equal(Matrix4x4.Identity, node.LocalTransform);
            Assert.Contains(proxy["node"]!.GetValue<int>(), document.Nodes[proxy["parentNode"]!.GetValue<int>()].Children);
        }

        if (proxies.Count > 0)
        {
            Assert.Contains(document.Diagnostics, row => row.Code == NifModelSkinReader.ProxyJointsDiagnostic);
        }
    }

    /// <summary>
    ///     The skinned rest position of each sampled vertex (Shared's contract: the sum of w x v x inverse bind x joint
    ///     world, joint worlds from the document hierarchy) against the oracle's engine formula, within Float32 tolerance;
    ///     control: the static position (v x the shape node's world) misses the engine by more than one unit on at least
    ///     one sample, so skinning is what places the vertices.
    /// </summary>
    private static void CompareRestPositions(ModelDocument document, int mesh, ScenePrimitive primitive,
        JsonArray samples)
    {
        var shapeNode = Array.FindIndex(document.Nodes.ToArray(),
            node => node.MeshIndex == mesh && node.SkinIndex is not null);
        Assert.True(shapeNode >= 0);
        var skin = document.Skins[document.Nodes[shapeNode].SkinIndex!.Value];
        var influences = Assert.IsType<SceneSkinInfluences>(primitive.SkinInfluences);
        var world = WorldMatrices(document);
        var staticMiss = 0f;
        foreach (var sample in samples)
        {
            var vertex = sample!["vertex"]!.GetValue<int>();
            var engine = Vector3Of(sample["engine"]!);
            var position = primitive.Vertices[vertex].Position;
            var skinned = Vector3.Zero;
            for (var lane = 0; lane < influences.InfluencesPerVertex; lane++)
            {
                var joint = influences.JointIndices[vertex * influences.InfluencesPerVertex + lane];
                var weight = influences.Weights[vertex * influences.InfluencesPerVertex + lane];
                if (weight != 0f)
                {
                    skinned += weight * Vector3.Transform(position,
                        skin.InverseBindMatrices[joint] * world[skin.JointNodeIndices[joint]]);
                }
            }

            Assert.True(Vector3.Distance(skinned, engine) <= 1e-2f + 1e-5f * engine.Length(),
                string.Create(CultureInfo.InvariantCulture, $"vertex {vertex}: skinned {skinned}, engine {engine}"));
            staticMiss = Math.Max(staticMiss, Vector3.Distance(Vector3.Transform(position, world[shapeNode]), engine));
        }

        Assert.True(staticMiss > 1f, string.Create(CultureInfo.InvariantCulture, $"static miss {staticMiss}"));
    }

    /// <summary>Each node's world matrix (row vectors: local times the parent's world), from the document hierarchy.</summary>
    private static Matrix4x4[] WorldMatrices(ModelDocument document)
    {
        var parent = new int[document.Nodes.Count];
        Array.Fill(parent, -1);
        for (var node = 0; node < document.Nodes.Count; node++)
        {
            foreach (var child in document.Nodes[node].Children)
            {
                parent[child] = node;
            }
        }

        var world = new Matrix4x4[document.Nodes.Count];
        var done = new bool[world.Length];
        for (var node = 0; node < world.Length; node++)
        {
            World(node);
        }

        return world;

        Matrix4x4 World(int node)
        {
            if (!done[node])
            {
                world[node] = parent[node] < 0
                    ? document.Nodes[node].LocalTransform
                    : document.Nodes[node].LocalTransform * World(parent[node]);
                done[node] = true;
            }

            return world[node];
        }
    }

    private static int[] Integers(JsonNode node)
    {
        return node.AsArray().Select(value => value!.GetValue<int>()).ToArray();
    }

    /// <summary>
    ///     A Skyrim SE material carries the K4b rules as assumptions with the carried-over prefix, and the read raises the
    ///     carried-over diagnostic for its shader block.
    /// </summary>
    private static void AssertCarriedOver(ModelDocument document, ScenePrimitive primitive)
    {
        var index = Assert.IsType<int>(primitive.MaterialIndex);
        var payload = JsonNode.Parse(Assert.Single(NifModelTestSupport.Rows(document,
            NifModelMaterialReader.MaterialKind), row => row.Target.Index == index).PayloadJson)!.AsObject();
        Assert.False(payload.ContainsKey("reverseEngineered"));
        Assert.Contains(payload["assumptions"]!.AsArray(), row => row!.GetValue<string>()
            .StartsWith(NifModelMaterialBuild.CarriedOverPrefix, StringComparison.Ordinal));
        Assert.Contains(document.Diagnostics, row => row.Code == NifSkyrimShaderMaterial.CarriedOverDiagnostic);
    }

    /// <summary>The first vertex's position (exact), normal (b / 127.5 - 1), UV (exact halves) and color (bytes / 255).</summary>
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

    /// <summary>
    ///     The geometry blocks whose primitives carry a typed skin, those that carry dismember face streams, and those whose
    ///     palette repeats a bone with merged slots only or with proxy joints, and the proxy slots of those blocks.
    /// </summary>
    private static (int Skins, int Faces, int Merged, int Proxied, int Proxies) SkinCounts(ModelDocument document)
    {
        var skinned = new HashSet<int>();
        var faces = new HashSet<int>();
        var merged = new HashSet<int>();
        var proxied = new Dictionary<int, int>();
        foreach (var row in NifModelTestSupport.Rows(document, NifModelGeometryReader.PrimitiveKind))
        {
            var payload = JsonNode.Parse(row.PayloadJson)!.AsObject();
            var block = payload["geometryBlock"]!.GetValue<int>();
            var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
            if (primitive.SkinInfluences is not null)
            {
                skinned.Add(block);
            }

            if (primitive.Attributes.Any(stream => stream.Name == NifModelDismemberFaces.BodyPartAttribute))
            {
                faces.Add(block);
            }

            if (payload["skin"]?["repeatedJoints"]?["proxySlots"] is JsonArray proxySlots)
            {
                if (proxySlots.Count == 0)
                {
                    merged.Add(block);
                }
                else
                {
                    proxied[block] = proxySlots.Count;
                }
            }
        }

        return (skinned.Count, faces.Count, merged.Count, proxied.Count, proxied.Values.Sum());
    }

    /// <summary>True for the header of a 20.2.0.7, user 12, BS 100, little-endian file.</summary>
    private static bool IsSkyrimSeKey(byte[] bytes)
    {
        var newline = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 64));
        if (newline < 0 || bytes.Length < newline + 18)
        {
            return false;
        }

        var position = newline + 1;
        return BitConverter.ToUInt32(bytes, position) == 0x14020007 && bytes[position + 4] == 1 &&
               BitConverter.ToUInt32(bytes, position + 5) == 12 && BitConverter.ToUInt32(bytes, position + 13) == 100;
    }

    private static byte[] ReadEntry(string archive, string path)
    {
        var archivePath = RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        return Assert.IsType<byte[]>(reader.ReadFile(path));
    }

    /// <summary>The block an oracle refusal names, from its trailing "(block N)".</summary>
    private static int RefusedBlock(string refusal)
    {
        var start = refusal.LastIndexOf("(block ", StringComparison.Ordinal);
        Assert.True(start >= 0, refusal);
        start += "(block ".Length;
        return int.Parse(refusal[start..refusal.IndexOf(')', start)], CultureInfo.InvariantCulture);
    }

    private static Vector3 Vector3Of(JsonNode node)
    {
        var values = node.AsArray().Select(value => value!.GetValue<float>()).ToArray();
        return new Vector3(values[0], values[1], values[2]);
    }
}
