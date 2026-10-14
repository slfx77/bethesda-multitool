using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Cut-2 package K10 retail acceptance on the Starfield archives (Steam install, resolved as
///     <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file): pinned files read through the full
///     reader with their slot-0 <c>.mesh</c> files supplied from the archives that hold them, compared field by field
///     with the independent oracle (<see cref="Cut2NifK10Expectations" />), and whole archives read over their own
///     meshes with the typed and native totals the oracle predicts. The oracle reads the stored bytes with K10's own
///     BA2 reader, nif.xml interpreter and <c>.mesh</c> walker, never BMT's decoder or StarfieldMeshFile
///     (TestOutput/cut2-k10-starfield-nif-reader-20261013/scratch/k10_oracle.py). Every Starfield rule the reader
///     follows is Assumed (Starfield.exe has not been read); the oracle states them.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK10RetailTests
{
    /// <summary>The Steam folder of Starfield.</summary>
    private const string GameFolder = "Starfield";

    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads, with its slot-0 meshes read from their archives into an in-memory
    ///     companion source, with exactly the oracle's typed BSGeometry blocks, each with the oracle's vertex and index
    ///     counts, first vertex (position, normal and UV0 as the .mesh reader decodes them; tangent W), attribute
    ///     streams and second UV set, no skin influences, its placeholder material named by the shader's Name, its
    ///     shader NativeOnly, and its skin NativeOnly; the file's material and skin counts, alpha properties and
    ///     weak-reference facts match. The BS 174 file is refused as another version. The rows were chosen by the
    ///     oracle's candidate scan (scratch/k10_pin_finder.py, scratch/k10_pins.txt) to cover every key and feature: BS
    ///     172, 173 and 175; one to four LOD slots; FaceGen heads (BSFaceGenNiNode, the rooted mesh path, one hidden
    ///     shape); skins with all, some and no null bones and up to eight weights per vertex; a mesh with internal LOD
    ///     lists; UV1 and color streams; shader Names that are .mat paths, empty, a .bgsm path or a bare 'Materials\';
    ///     an alpha property; an NiCamera, an NiSwitchNode, an NiBillboardNode and a BSValueNode; files with no
    ///     geometry; and BSWeakReferenceNode files.
    /// </summary>
    [Theory]
    [InlineData("meshes/test/testbox1m.nif")]
    [InlineData("meshes/setdressing/signage/brands/hb17sign_01.nif")]
    [InlineData("meshes/setdressing/neon/sauvages/sauvagesignbackboardb.nif")]
    [InlineData("meshes/effects/debugfiles/editormarker_fx.nif")]
    [InlineData("meshes/architecture/city/newatlantis/lobby/chunksint_wallart_05.nif")]
    [InlineData("meshes/actors/character/facegendata/facegeom/starfield.esm/000307d1.nif")]
    [InlineData("meshes/actors/character/facegendata/facegeom/starfield.esm/000bda6c.nif")]
    [InlineData("meshes/actors/models/mesh/models_wolf_crimsonfleet/models_sword_01.nif")]
    [InlineData("meshes/actors/modela/mesh/modela_combata_01/modela_combata_topgun_left.nif")]
    [InlineData("meshes/actors/human_crowd/mesh/female/hairs/flat_top_f_crowd.nif")]
    [InlineData("meshes/actors/child/mesh/child_head.nif")]
    [InlineData("meshes/clothes/chronomark/chronowatch_band_f.nif")]
    [InlineData("meshes/effects/ambient/firemed01.nif")]
    [InlineData("meshes/clothes/dlc001/redeemed_armor/working/lp/bake/leg.nif")]
    [InlineData("meshes/setdressing/bedcovers/covers_roll01.nif")]
    [InlineData("meshes/markers/lightmarkers/lgt_marker_omni.nif")]
    [InlineData("meshes/markers/sfbgs003/furnituremarkers/sfbgs003_zerog_welder.nif")]
    [InlineData("meshes/ships/discovery/cameraleveler.nif")]
    [InlineData("meshes/animobjects/animobjectcharacterlightrig.nif")]
    [InlineData("meshes/landscape/resources/floracrystaldeposit/floracrystaldeposit02.nif")]
    [InlineData("meshes/effects/powers/createvacuum_sphere.nif")]
    [InlineData("meshes/effects/sphereaddonnodetest.nif")]
    [InlineData("meshes/landscape/caves/cor/inserts/root.nif")]
    [InlineData("meshes/terrain/overlaypoibiomegrottofungal01/objects/overlaypoibiomegrottofungal01.2.0.1.nif")]
    [InlineData("meshes/terrain/dr010world/objects/dr010world.2.-4.-3.nif")]
    [InlineData("meshes/terrain/overlaypoibiomegrottofungal01/objects/overlaypoibiomegrottofungal01.2.-1.1.nif")]
    public async Task PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK10Expectations.Require(path);
        var bytes = ReadEntry(record["archive"]!.GetValue<string>(), path);
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        if (record["refusal"]?.GetValue<string>() is not null)
        {
            var refused = Assert.Throws<NotSupportedException>(() => NifModelTestSupport.Read(bytes, path: path));
            Assert.StartsWith("other version:", refused.Message, StringComparison.Ordinal);
            return;
        }

        var geometry = record["geometry"]!.AsArray().Select(node => node!.AsObject()).ToList();
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in geometry)
        {
            var mesh = node["mesh"]!.GetValue<string>();
            if (!files.ContainsKey(mesh))
            {
                files[mesh] = ReadEntry(node["meshArchive"]!.GetValue<string>(), mesh);
            }
        }

        await using var companions =
            NifModelTestSupport.Companions(files.Select(pair => (pair.Key, pair.Value)).ToArray());
        var result = NifModelTestSupport.ReadWith(bytes, companions.ResolveAsync, path: path);
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var rows = NifModelTestSupport.Rows(document, NifModelGeometryReader.PrimitiveKind)
            .Select(row => (Row: row, Payload: JsonNode.Parse(row.PayloadJson)!.AsObject())).ToList();
        Assert.Equal(geometry.Select(node => node["geometry"]!.GetValue<int>()).Order().ToArray(),
            rows.Select(pair => pair.Payload["geometryBlock"]!.GetValue<int>()).Distinct().Order().ToArray());
        Assert.Equal(record["materials"]!.GetValue<int>(), document.Materials.Count);
        foreach (var expected in geometry)
        {
            var block = expected["geometry"]!.GetValue<int>();
            Assert.Equal(ModelSourceCoverageKind.Typed, Classification(result, block).Kind);
            var (row, _) = Assert.Single(rows, pair => pair.Payload["geometryBlock"]!.GetValue<int>() == block);
            var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
            CompareGeometry(expected, primitive);
            var material = document.Materials[Assert.IsType<int>(primitive.MaterialIndex)];
            if (expected["material"] is JsonValue name)
            {
                Assert.Equal(name.GetValue<string>(), material.Name);
            }
            else
            {
                Assert.StartsWith("material", material.Name, StringComparison.Ordinal);
            }

            AssertNative(result, expected["shader"]!.GetValue<int>(), NifStarfieldShaderMaterial.ShaderReason);
            if (expected["skin"] is JsonValue skin)
            {
                AssertNative(result, skin.GetValue<int>(), NifModelSkinReader.StarfieldSkinReason);
            }
        }

        Assert.Equal(record["skins"]!.GetValue<int>(), CountNative(result, NifModelSkinReader.StarfieldSkinReason,
            "BSSkin::Instance"));
        Assert.Equal(record["alphaBlocks"]!.GetValue<int>(), CountNative(result, NifStarfieldShaderMaterial.AlphaReason,
            "NiAlphaProperty"));
        var weak = record["weak"]!.AsObject();
        var weakDiagnostic = document.Diagnostics.Where(d => d.Code == NifStarfieldSceneFacts.WeakReferenceDiagnostic)
            .Select(NifModelTestSupport.DiagnosticText).ToList();
        if (weak["nodes"]!.GetValue<int>() == 0)
        {
            Assert.Empty(weakDiagnostic);
        }
        else
        {
            var text = Assert.Single(weakDiagnostic);
            var nodes = weak["nodes"]!.GetValue<int>();
            var references = weak["references"]!.GetValue<int>();
            var transforms = weak["transforms"]!.GetValue<int>();
            var overrides = weak["materials"]!.GetValue<int>();
            Assert.Contains($"{nodes} BSWeakReferenceNode block(s)", text, StringComparison.Ordinal);
            Assert.Contains($"their {references} reference(s) ({transforms} transform(s), {overrides} material override(s))",
                text, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Every Starfield NIF of an archive reads or is declined exactly as the oracle predicts (BS 174 declined as
    ///     another version, nothing refused as corrupt), with the archive itself as the companion source of the slot-0
    ///     meshes (every row's meshes live in its own archive: receipts/k10-row-holders.json): exactly the predicted
    ///     BSGeometry blocks are typed and none is left NativeOnly, every shader, alpha property, BSSkin::Instance and
    ///     BoneData is NativeOnly with its Starfield reason, no primitive carries skin influences, the documents hold
    ///     the predicted number of placeholder materials, and exactly the files with a placed BSWeakReferenceNode carry
    ///     the weak-reference diagnostic. Control: the first file with geometry read with no companion source types
    ///     none of its shapes, so the typed total comes from the meshes.
    /// </summary>
    /// <remarks>
    ///     The numbers are TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-archive-rows-v2.json (the
    ///     oracle's sweep over the census records). Starfield - Meshes01, Meshes02, MeshesPatch, LODMeshes and
    ///     LODMeshesPatch (31,058, 7,552, 29,849, 19,535 and 19,540 files) are not rows: a whole-archive read of them
    ///     is far longer than the Bucket-B budget, and the pinned rows cover their features. ShatteredSpace - Main01
    ///     (9,198 NIFs, 4.3 GB) is the longest row and the only one with BS 172, 173, 174 and 175 files together; run
    ///     it on its own when needed.
    /// </remarks>
    [Theory]
    [InlineData("SFBGS004 - Main.ba2", 6, 0, 156, 156, 0, 94, 67, 0)]
    [InlineData("SFBGS008 - Main.ba2", 5, 0, 552, 552, 0, 0, 18, 0)]
    [InlineData("SFBGS047 - Main.ba2", 4, 0, 90, 90, 0, 66, 21, 0)]
    [InlineData("SFBGS003 - Main.ba2", 85, 0, 616, 616, 1, 440, 552, 0)]
    [InlineData("Starfield - FaceMeshes.ba2", 1282, 0, 13713, 13713, 0, 13713, 12360, 0)]
    [InlineData("SFBGS00D - Main.ba2", 934, 0, 3161, 3161, 1, 670, 2244, 431)]
    [InlineData("ShatteredSpace - Main01.ba2", 8764, 434, 16316, 16316, 20, 1613, 12558, 2570)]
    public void ArchiveReadsExactlyThePredictedBlocks(string archive, int files, int declined, int typedGeometry,
        int shaders, int alpha, int skins, int materials, int weakFiles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(archive));
        using var reader = ArchiveReader.Open(archivePath);
        using var fileSystem = GameFileSystem.OpenArchiveSubset(Path.GetDirectoryName(archivePath)!, [archive], false);
        var companions = new BethesdaTextureCompanions(fileSystem, fileSystem.Label, ownsFileSystem: false);
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        var untyped = new List<string>();
        (byte[] Bytes, string Path)? control = null;
        try
        {
            foreach (var entry in reader.EnumerateFilePaths().ToList())
            {
                TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
                var path = entry.Replace('\\', '/').ToLowerInvariant();
                if (!path.EndsWith(".nif", StringComparison.Ordinal))
                {
                    continue;
                }

                var bytes = Assert.IsType<byte[]>(reader.ReadFile(entry));
                if (StarfieldFamilyBsVersion(bytes) is not { } bs)
                {
                    continue;
                }

                if (!NifModelProbe.StarfieldBsVersions.Contains(bs))
                {
                    Assert.Throws<NotSupportedException>(() => NifModelTestSupport.Read(bytes, path: path));
                    Add(totals, "declined");
                    continue;
                }

                Add(totals, "files");
                ModelReadResult result;
                try
                {
                    result = NifModelTestSupport.ReadWith(bytes, companions.ResolveAsync, path: path);
                }
                catch (InvalidDataException failure)
                {
                    untyped.Add($"{path}: refused: {failure.Message}");
                    continue;
                }

                Tally(result, path, totals, untyped);
                if (control is null && result.Document.Meshes.Count > 0)
                {
                    control = (bytes, path);
                }
            }
        }
        finally
        {
            companions.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        Assert.True(untyped.Count == 0, string.Join(Environment.NewLine, untyped.Take(20)));
        Assert.Equal(files, totals.GetValueOrDefault("files"));
        Assert.Equal(declined, totals.GetValueOrDefault("declined"));
        Assert.Equal(typedGeometry, totals.GetValueOrDefault("geometry"));
        Assert.Equal(shaders, totals.GetValueOrDefault("shaders"));
        Assert.Equal(alpha, totals.GetValueOrDefault("alpha"));
        Assert.Equal(skins, totals.GetValueOrDefault("skins"));
        Assert.Equal(skins, totals.GetValueOrDefault("boneData"));
        Assert.Equal(materials, totals.GetValueOrDefault("materials"));
        Assert.Equal(weakFiles, totals.GetValueOrDefault("weakFiles"));
        Assert.Equal(0, totals.GetValueOrDefault("influences"));

        Assert.True(control.HasValue, $"{archive}: no admitted file with geometry to run the control on.");
        var (controlBytes, controlPath) = control.Value;
        var unresolved = NifModelTestSupport.Read(controlBytes, path: controlPath);
        Assert.Empty(unresolved.Document.Meshes);
        Assert.Contains(unresolved.Coverage.Classifications,
            row => row.Kind == ModelSourceCoverageKind.NativeOnly &&
                   row.Reason == NifStarfieldGeometryData.MeshUnresolvedReason);
    }

    /// <summary>Adds one document's typed and native counts to the totals; any untyped BSGeometry is a
    /// failure.</summary>
    private static void Tally(ModelReadResult result, string path, Dictionary<string, int> totals, List<string> untyped)
    {
        var kinds = result.Coverage.Elements.ToDictionary(element => element.Identity, element => element.Kind,
            StringComparer.Ordinal);
        foreach (var classification in result.Coverage.Classifications)
        {
            var kind = kinds[classification.ElementIdentity];
            var native = classification.Kind == ModelSourceCoverageKind.NativeOnly;
            switch (kind)
            {
                case NifStarfieldGeometryData.GeometryType when classification.Kind == ModelSourceCoverageKind.Typed:
                    Add(totals, "geometry");
                    break;
                case NifStarfieldGeometryData.GeometryType:
                    untyped.Add($"{path} {classification.ElementIdentity}: {classification.Kind} {classification.Reason}");
                    break;
                case "BSLightingShaderProperty" or "BSEffectShaderProperty"
                    when native && classification.Reason == NifStarfieldShaderMaterial.ShaderReason:
                    Add(totals, "shaders");
                    break;
                case "NiAlphaProperty" when native && classification.Reason == NifStarfieldShaderMaterial.AlphaReason:
                    Add(totals, "alpha");
                    break;
                case "BSSkin::Instance" when native && classification.Reason == NifModelSkinReader.StarfieldSkinReason:
                    Add(totals, "skins");
                    break;
                case "BSSkin::BoneData" when native && classification.Reason == NifModelSkinReader.StarfieldSkinReason:
                    Add(totals, "boneData");
                    break;
            }
        }

        Add(totals, "materials", result.Document.Materials.Count);
        Add(totals, "influences", result.Document.Meshes.SelectMany(mesh => mesh.Primitives)
            .Count(primitive => primitive.SkinInfluences is not null));
        if (result.Document.Diagnostics.Any(row => row.Code == NifStarfieldSceneFacts.WeakReferenceDiagnostic))
        {
            Add(totals, "weakFiles");
        }
    }

    /// <summary>
    ///     The oracle's counts, first vertex (position, normal and UV0 exactly as the .mesh reader decodes them;
    ///     tangent W) and attribute streams for one shape.
    /// </summary>
    private static void CompareGeometry(JsonObject expected, ScenePrimitive primitive)
    {
        Assert.Equal(expected["vertices"]!.GetValue<int>(), primitive.Vertices.Count);
        Assert.Equal(expected["indices"]!.GetValue<int>(), primitive.Indices.Count);
        var vertex = primitive.Vertices[0];
        Assert.Equal(Vector3Of(expected["firstPosition"]!), vertex.Position);
        Assert.Equal(Vector3Of(expected["firstNormal"]!), vertex.Normal);
        var uv = expected["firstTexCoord"]!.AsArray().Select(value => value!.GetValue<float>()).ToArray();
        Assert.Equal(new Vector2(uv[0], uv[1]), vertex.TexCoord);
        Assert.Equal(expected["firstTangentW"]!.GetValue<float>(), primitive.Tangents!.Values[0].W);
        Assert.Equal(expected["attributes"]!.AsArray().Select(value => value!.GetValue<string>()).ToArray(),
            primitive.Attributes.Select(stream => stream.Name).ToArray());
        Assert.Equal(expected["uv1"]!.GetValue<bool>() ? 1 : 0, primitive.AdditionalTextureCoordinates.Count);
        Assert.Null(primitive.SkinInfluences);
    }

    private static ModelSourceClassification Classification(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Classifications, row => row.ElementIdentity == $"block:{block}");
    }

    private static void AssertNative(ModelReadResult result, int block, string reason)
    {
        var row = Classification(result, block);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(reason, row.Reason);
    }

    private static int CountNative(ModelReadResult result, string reason, string type)
    {
        var kinds = result.Coverage.Elements.ToDictionary(element => element.Identity, element => element.Kind,
            StringComparer.Ordinal);
        return result.Coverage.Classifications.Count(row => row.Kind == ModelSourceCoverageKind.NativeOnly &&
                                                            row.Reason == reason &&
                                                            kinds[row.ElementIdentity] == type);
    }

    private static void Add(Dictionary<string, int> totals, string key, int count = 1)
    {
        totals[key] = totals.GetValueOrDefault(key) + count;
    }

    /// <summary>
    ///     The BS version of a 20.2.0.7, user 12, little-endian header at a Starfield-era BS version (170 to 175), else
    ///     null.
    /// </summary>
    private static uint? StarfieldFamilyBsVersion(byte[] bytes)
    {
        var newline = Array.IndexOf(bytes, (byte)'\n', 0, Math.Min(bytes.Length, 64));
        if (newline < 0 || bytes.Length < newline + 18)
        {
            return null;
        }

        var position = newline + 1;
        var bs = BitConverter.ToUInt32(bytes, position + 13);
        return BitConverter.ToUInt32(bytes, position) == 0x14020007 && bytes[position + 4] == 1 &&
               BitConverter.ToUInt32(bytes, position + 5) == 12 && bs is >= 170 and <= 175
            ? bs
            : null;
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
