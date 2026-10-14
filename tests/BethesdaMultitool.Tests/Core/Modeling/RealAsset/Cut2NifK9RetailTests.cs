using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Cut-2 package K9 retail acceptance on Oblivion - Meshes.bsa (the staged Steam build under Sample/Builds, else the
///     Steam install, resolved as <see cref="RealAssetPaths.SteamGameFile" /> resolves every retail file; the 2006 retail
///     disc, the Game of the Year discs, the Shivering Isles disc and the Knights of the Nine installers hold the same
///     archive, TestOutput/cut2-k9-oblivion-10x-reader-20261013/receipts/k9-disc-compare.json): pinned files of the ten
///     Gamebryo 10.x keys read through the full reader with their base textures supplied from the archive that holds them,
///     compared field by field with the independent oracle (<see cref="Cut2NifK9Expectations" />), and the whole archive's
///     10.x files read with the totals the oracle predicts. The oracle reads the stored bytes with K9's own Oblivion BSA
///     reader and nif.xml 10.x interpreter, never BMT's decoder (scratch/k9_oracle.py). The units are Assumed (Oblivion
///     inferred from the key) and the 4-byte word before each block below 10.2.0.0 is recorded, not interpreted
///     (Oblivion.exe has not been read); the oracle states the rules the reader follows.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Cut2NifK9RetailTests
{
    /// <summary>The Steam folder of Oblivion.</summary>
    private const string GameFolder = "Oblivion";

    /// <summary>The archive every 10.x NIF ships in.</summary>
    private const string MeshesArchive = "Oblivion - Meshes.bsa";

    /// <summary>The staged Steam build's data folder, relative to the repository root.</summary>
    private const string StagedData = @"Sample\Builds\The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)\Data\";

    /// <summary>The column of each census figure in a key's row (<see cref="Columns" />).</summary>
    private const int Files = 0;
    private const int Reads = 1;
    private const int KfDeclines = 2;
    private const int BoundDeclines = 3;
    private const int Refusals = 4;
    private const int TypedShapes = 5;
    private const int TypedStrips = 6;
    private const int UntypedShapes = 7;
    private const int Skinned = 8;
    private const int Morphed = 9;
    private const int Billboards = 10;
    private const int Animation = 11;

    /// <summary>
    ///     The oracle's totals per key over every NIF-family entry of the archive (receipts/k9-oracle-sweep.json), in key
    ///     order: files; read, declined as a .kf, declined by the key's bound, refused; typed NiTriShape and NiTriStrips
    ///     blocks; placed shapes not typed; skinned and morphed shapes; placed billboard occurrences; blocks the K9 animation
    ///     rule keeps native.
    /// </summary>
    private static readonly string[] ExpectedTotals =
    [
        "10.0.1.0/uv0/bs0/LE files 41 read 37 kf 0 bound 4 refused 0 NiTriShape 11 NiTriStrips 78 untyped 0 skinned 0 " +
        "morphed 0 billboards 0 animation 0",
        "10.0.1.2/uv0/bs1/LE files 14 read 14 kf 0 bound 0 refused 0 NiTriShape 35 NiTriStrips 17 untyped 0 skinned 0 " +
        "morphed 0 billboards 0 animation 0",
        "10.0.1.2/uv0/bs3/LE files 9 read 7 kf 0 bound 2 refused 0 NiTriShape 4 NiTriStrips 12 untyped 0 skinned 2 " +
        "morphed 0 billboards 0 animation 61",
        "10.1.0.101/uv10/bs4/LE files 8 read 8 kf 0 bound 0 refused 0 NiTriShape 0 NiTriStrips 26 untyped 0 skinned 0 " +
        "morphed 0 billboards 0 animation 0",
        "10.1.0.106/uv10/bs5/LE files 83 read 82 kf 1 bound 0 refused 0 NiTriShape 9 NiTriStrips 138 untyped 0 skinned 2 " +
        "morphed 10 billboards 1 animation 171",
        "10.2.0.0/uv10/bs6/LE files 173 read 172 kf 1 bound 0 refused 0 NiTriShape 8 NiTriStrips 610 untyped 0 skinned 1 " +
        "morphed 0 billboards 3 animation 44",
        "10.2.0.0/uv10/bs7/LE files 16 read 16 kf 0 bound 0 refused 0 NiTriShape 2 NiTriStrips 27 untyped 0 skinned 1 " +
        "morphed 0 billboards 4 animation 36",
        "10.2.0.0/uv10/bs8/LE files 45 read 45 kf 0 bound 0 refused 0 NiTriShape 6 NiTriStrips 168 untyped 0 skinned 0 " +
        "morphed 0 billboards 0 animation 17",
        "10.2.0.0/uv10/bs9/LE files 233 read 228 kf 5 bound 0 refused 0 NiTriShape 96 NiTriStrips 797 untyped 0 skinned 0 " +
        "morphed 2 billboards 67 animation 249",
        "10.2.0.0/uv10/bs11/LE files 31 read 29 kf 2 bound 0 refused 0 NiTriShape 0 NiTriStrips 69 untyped 0 skinned 0 " +
        "morphed 3 billboards 0 animation 11"
    ];

    /// <summary>The census columns, in <see cref="ExpectedTotals" /> order.</summary>
    private static readonly string[] Columns =
    [
        "files", "read", "kf", "bound", "refused", "NiTriShape", "NiTriStrips", "untyped", "skinned", "morphed",
        "billboards", "animation"
    ];

    /// <summary>
    ///     Each pinned file (SHA-256 checked) reads, with its base textures read from their archive into an in-memory
    ///     companion source, with exactly the oracle's typed shapes, each with the oracle's vertex and kept-triangle counts,
    ///     UV set count, first vertex (stored floats, exact), skin (typed or not, stride, the first vertex's joints and
    ///     weights; the linked NiSkinPartition native, and named in the skin facts when NiSkinData links it), morph targets
    ///     and base texture (authored name, the archive path it resolves to or a missing image, its sampler); the placed
    ///     billboards carry the modes their Billboard Mode field holds, every block the K9 animation rule names stays
    ///     native with its reason, and the units are Oblivion's, inferred from the key. A pinned .kf stream, or a scene
    ///     graph with a type outside its key's bound, is declined by the probe and the read with its reason. The rows were
    ///     chosen from the oracle's sweep (scratch/k9_pin_finder.py, scratch/k9_pins.json) to cover the ten keys and every
    ///     K9 rule: both shape types at every key that has them, vertex colors, no UV set, textures resolved and missing,
    ///     the skins with the partition on either side, morph targets, billboard modes 0, 1 and 4, the animated files, the
    ///     two skeletons the K1 cover declined by version, and both declines.
    /// </summary>
    [Theory]
    [InlineData("meshes/targetsafezone.nif")]
    [InlineData("meshes/clutter/candlepuddle01.nif")]
    [InlineData("meshes/clutter/floorplane01.nif")]
    [InlineData("meshes/plants/groundcoverwildplant03.nif")]
    [InlineData("meshes/editorlandplane.nif")]
    [InlineData("meshes/creatures/minotaur/minotaurold.nif")]
    [InlineData("meshes/clutter/castleinterior/chorrolgreathallrugcenter.nif")]
    [InlineData("meshes/clutter/stonepedastellarge01.nif")]
    [InlineData("meshes/landscape/vine01.nif")]
    [InlineData("meshes/furnituremarker01.nif")]
    [InlineData("meshes/characters/imperial/headhuman_50.nif")]
    [InlineData("meshes/creatures/minotaur/eyelids.nif")]
    [InlineData("meshes/dungeons/ayleidruins/interior/arwelkydclusterfx01.nif")]
    [InlineData("meshes/characters/_1stperson/skeleton.nif")]
    [InlineData("meshes/creatures/sheep/idleanims/sleep.kf")]
    [InlineData("meshes/creatures/boxtest/box.nif")]
    [InlineData("meshes/dungeons/misc/fx/fxmist01.nif")]
    [InlineData("meshes/creatures/boxtest/skeleton.nif")]
    [InlineData("meshes/creatures/boxtest/idle.kf")]
    [InlineData("meshes/creatures/rat/mange.nif")]
    [InlineData("meshes/dungeons/ayleidruins/interior/traps/artrapevilstone01.nif")]
    [InlineData("meshes/dungeons/misc/root06.nif")]
    [InlineData("meshes/dungeons/misc/fx/fxwaterdrip01.nif")]
    [InlineData("meshes/plants/groundcovergcpineappleweed01.nif")]
    [InlineData("meshes/creatures/dog/doghead.nif")]
    [InlineData("meshes/dungeons/misc/fx/fxcloudsmall01.nif")]
    [InlineData("meshes/oblivion/fire column/oblivioncitadelfirefog01.nif")]
    [InlineData("meshes/creatures/deer/idleanims/graze.kf")]
    [InlineData("meshes/creatures/minotaur/eyelidslord.nif")]
    [InlineData("meshes/architecture/arena/arenafactionbannerblue01static.nif")]
    [InlineData("meshes/creatures/endgame/battle.kf")]
    public async Task PinnedFileMatchesTheIndependentOracle(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var record = Cut2NifK9Expectations.Require(path);
        var bytes = ReadEntry(record["archive"]!.GetValue<string>(), path);
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.Equal(record["key"]!.GetValue<string>(), KeyText(bytes));
        if (record["decline"]?.GetValue<string>() is { } decline)
        {
            var probe = NifModelTestSupport.Probe(bytes);
            Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
            var refusal = Assert.Throws<NotSupportedException>(() => NifModelTestSupport.Read(bytes, path: path));
            Assert.Equal(probe.Reason, refusal.Message);
            if (decline == "kf")
            {
                Assert.Equal(NifModelProbe.OblivionTenKfReason, refusal.Message);
            }
            else
            {
                var outside = decline["bound:".Length..];
                Assert.StartsWith(NifModelProbe.LaterCutTwoCategory, refusal.Message, StringComparison.Ordinal);
                Assert.Contains($"{outside} is not among them", refusal.Message, StringComparison.Ordinal);
            }

            return;
        }

        Assert.Null(record["refusal"]);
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
        Assert.StartsWith("Oblivion inferred from the NIF key", document.Units!.Evidence, StringComparison.Ordinal);
        Assert.Equal(record["blocks"]!.GetValue<int>(), result.Coverage.TotalCount);
        var rows = NifModelTestSupport.Rows(document, NifModelGeometryReader.PrimitiveKind)
            .Select(row => (Row: row, Payload: JsonNode.Parse(row.PayloadJson)!.AsObject())).ToList();
        Assert.Equal(
            record["geometry"]!.AsArray().Select(node => node!["geometry"]!.GetValue<int>()).Order().ToArray(),
            rows.Select(pair => pair.Payload["geometryBlock"]!.GetValue<int>()).Distinct().Order().ToArray());
        foreach (var node in record["geometry"]!.AsArray())
        {
            var geometry = node!.AsObject();
            var block = geometry["geometry"]!.GetValue<int>();
            Assert.Equal(geometry["type"]!.GetValue<string>(), Kind(result, block));
            Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification($"block:{block}").Kind);
            var matches = rows.Where(pair => pair.Payload["geometryBlock"]!.GetValue<int>() == block).ToList();
            Assert.NotEmpty(matches);
            foreach (var (row, payload) in matches)
            {
                var primitive = Assert.Single(document.Meshes[row.Target.Index!.Value].Primitives);
                ComparePrimitive(geometry, primitive);
                CompareSkinPartitions(result, geometry, payload);
            }

            var lead = Assert.Single(document.Meshes[matches[0].Row.Target.Index!.Value].Primitives);
            CompareBaseTexture(document, geometry["baseTexture"] as JsonObject, lead);
        }

        Assert.Equal(record["billboardModes"]!.AsArray().Select(mode => (ulong)mode!.GetValue<int>()).ToArray(),
            document.Nodes.Where(node => node.Billboard is not null).Select(node => node.Billboard!.RawMode!.Value)
                .Order().ToArray());
        AssertReasons(result, record["nativeAnimation"]!, NifModelAnimationReasons.GamebryoTenAnimation);
        AssertReasons(result, record["emptyShapes"]!, NifModelCoverage.EmptyGeometryReason);
        Assert.Empty(record["untypedShapes"]!.AsArray());
        Assert.Empty(record["separators"]!.AsArray());
    }

    /// <summary>
    ///     Every NIF-family entry of the archive at one of the ten keys reads or is declined exactly as the oracle predicts
    ///     (no refusal): per key the files, the reads, the .kf and bound declines, the typed NiTriShape and NiTriStrips
    ///     blocks (and no placed shape left untyped), the skinned and morphed shapes, the placed billboards, and the blocks
    ///     the K9 animation rule keeps native. Control: the archive's entries at every other key are not counted, so a key
    ///     admitted by mistake changes the key list.
    /// </summary>
    /// <remarks>
    ///     The numbers are TestOutput/cut2-k9-oblivion-10x-reader-20261013/receipts/k9-oracle-sweep.json (the oracle's
    ///     sweep; 653 entries, 638 read, 9 .kf and 6 bound declines) and k9-census.json (the key census).
    /// </remarks>
    [Fact]
    public void ArchiveReadsEveryTenKeyFileAsTheOraclePredicts()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = ArchivePath(MeshesArchive);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(MeshesArchive));
        using var reader = ArchiveReader.Open(archivePath);
        var totals = new SortedDictionary<(uint Version, uint User, uint Bs), int[]>();
        foreach (var entry in reader.EnumerateFilePaths().ToList())
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var path = entry.Replace('\\', '/').ToLowerInvariant();
            if (!path.EndsWith(".nif", StringComparison.Ordinal) && !path.EndsWith(".kf", StringComparison.Ordinal))
            {
                continue;
            }

            var bytes = Assert.IsType<byte[]>(reader.ReadFile(entry));
            if (NifParser.ProbeVersionInfo(bytes) is not { } id ||
                !NifModelProbe.IsOblivionTenKey(id.BinaryVersion, id.UserVersion, id.BsVersion, id.IsBigEndian))
            {
                continue;
            }

            var key = (id.BinaryVersion, id.UserVersion, id.BsVersion);
            if (!totals.TryGetValue(key, out var row))
            {
                row = new int[Columns.Length];
                totals.Add(key, row);
            }

            row[Files]++;
            ModelReadResult result;
            try
            {
                result = NifModelTestSupport.Read(bytes, path: path);
            }
            catch (NotSupportedException declined) when (declined.Message == NifModelProbe.OblivionTenKfReason)
            {
                row[KfDeclines]++;
                continue;
            }
            catch (NotSupportedException declined) when (declined.Message.Contains(" is not among them",
                                                             StringComparison.Ordinal))
            {
                row[BoundDeclines]++;
                continue;
            }
            catch (InvalidDataException)
            {
                row[Refusals]++;
                continue;
            }

            row[Reads]++;
            AddTotals(result, row);
        }

        var actual = totals.Select(pair => Line(pair.Key.Version, pair.Key.User, pair.Key.Bs, pair.Value)).ToArray();
        Assert.Equal(ExpectedTotals, actual);
    }

    /// <summary>One key's census line, as <see cref="ExpectedTotals" /> states it.</summary>
    private static string Line(uint version, uint user, uint bs, int[] row)
    {
        var figures = Columns.Select((name, column) =>
            string.Create(CultureInfo.InvariantCulture, $"{name} {row[column]}"));
        return string.Create(CultureInfo.InvariantCulture,
            $"{NifModelProbe.FormatVersion(version)}/uv{user}/bs{bs}/LE {string.Join(' ', figures)}");
    }

    /// <summary>
    ///     Adds one read file's typed shapes, skins, morphs, billboards and K9 animation blocks to its key's row.
    /// </summary>
    private static void AddTotals(ModelReadResult result, int[] row)
    {
        var kinds = result.Coverage.Elements.ToDictionary(element => element.Identity, element => element.Kind,
            StringComparer.Ordinal);
        foreach (var classification in result.Coverage.Classifications)
        {
            var kind = kinds[classification.ElementIdentity];
            var typed = classification.Kind == ModelSourceCoverageKind.Typed;
            if (kind is "NiTriShape" or "NiTriStrips")
            {
                var column = kind == "NiTriShape" ? TypedShapes : TypedStrips;
                row[typed ? column : UntypedShapes]++;
            }

            if (!typed && classification.Reason == NifModelAnimationReasons.GamebryoTenAnimation)
            {
                row[Animation]++;
            }
        }

        var placed = NifModelTestSupport.Rows(result.Document, NifModelGeometryReader.PrimitiveKind)
            .Select(primitiveRow => (
                Block: JsonNode.Parse(primitiveRow.PayloadJson)!["geometryBlock"]!.GetValue<int>(),
                Primitive: Assert.Single(result.Document.Meshes[primitiveRow.Target.Index!.Value].Primitives)))
            .ToList();
        row[Skinned] += placed.Where(pair => pair.Primitive.SkinInfluences is not null).Select(pair => pair.Block)
            .Distinct().Count();
        row[Morphed] += placed.Where(pair => pair.Primitive.MorphTargets.Count > 0).Select(pair => pair.Block)
            .Distinct().Count();
        row[Billboards] += result.Document.Nodes.Count(node => node.Billboard is not null);
    }

    /// <summary>One primitive against its shape record: counts, first vertex, skin and morph targets.</summary>
    private static void ComparePrimitive(JsonObject geometry, ScenePrimitive primitive)
    {
        Assert.Equal(geometry["vertices"]!.GetValue<int>(), primitive.Vertices.Count);
        Assert.Equal(geometry["keptTriangles"]!.GetValue<int>() * 3, primitive.Indices.Count);
        Assert.Equal(Math.Max(0, geometry["uvSets"]!.GetValue<int>() - 1),
            primitive.AdditionalTextureCoordinates.Count);
        CompareFirstVertex(geometry["firstVertex"]!.AsObject(), primitive.Vertices[0]);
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
    ///     A typed skin's NiSkinPartition, linked from NiSkinInstance (from 10.1.0.101) or from NiSkinData (through
    ///     10.1.0.0), is kept native with the partition reason (the weights are NiSkinData's); the skin facts name a
    ///     NiSkinData-linked one as dataSkinPartition and record the instance's link.
    /// </summary>
    private static void CompareSkinPartitions(ModelReadResult result, JsonObject geometry, JsonObject payload)
    {
        if (geometry["skin"] is not JsonObject { } skin || !skin["typed"]!.GetValue<bool>())
        {
            return;
        }

        var facts = payload["skin"]!.AsObject();
        var instancePartition = skin["instancePartition"]?.GetValue<int>();
        var dataPartition = skin["dataPartition"]?.GetValue<int>();
        Assert.Equal(instancePartition ?? -1, facts["skinPartition"]!.GetValue<int>());
        if (dataPartition is >= 0)
        {
            Assert.Equal(dataPartition.Value, facts["dataSkinPartition"]!.GetValue<int>());
        }
        else
        {
            Assert.False(facts.ContainsKey("dataSkinPartition"));
        }

        foreach (var partition in new[] { instancePartition, dataPartition }.Where(link => link is >= 0))
        {
            var classification = result.Coverage.GetClassification($"block:{partition}");
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, classification.Kind);
            Assert.Equal(NifModelCoverage.PartitionNativeReason, classification.Reason);
        }
    }

    /// <summary>
    ///     The BaseColor layer the oracle predicts: none without a named base map on a UV set the data stores; otherwise
    ///     the authored name, the archive path it resolved to or a missing image with a reason, and the sampler of its clamp
    ///     and filter modes.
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
            Assert.False(string.IsNullOrEmpty(image.Source!.MissingReason));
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

    /// <summary>The coverage element kind (the block type) of one block.</summary>
    private static string Kind(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Elements, element => element.Identity == $"block:{block}").Kind;
    }

    /// <summary>The oracle's key text of a file, for example <c>10.1.0.106/uv10/bs5/LE</c>.</summary>
    private static string KeyText(byte[] bytes)
    {
        var probe = NifParser.ProbeVersionInfo(bytes);
        Assert.True(probe.HasValue, "The bytes carry no NIF version identity.");
        var id = probe.Value;
        return string.Create(CultureInfo.InvariantCulture,
            $"{NifModelProbe.FormatVersion(id.BinaryVersion)}/uv{id.UserVersion}/bs{id.BsVersion}/" +
            $"{(id.IsBigEndian ? "BE" : "LE")}");
    }

    private static string? ArchivePath(string archive)
    {
        return RealAssetPaths.SteamGameFile(GameFolder, @"Data\" + archive, StagedData + archive);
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
