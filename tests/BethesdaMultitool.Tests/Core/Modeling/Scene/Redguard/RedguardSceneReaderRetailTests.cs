using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     Compares real C# scene documents of all 27 retail maps against the independent source collection: the October 5
///     collection (<c>TestOutput/adopted-plan-20261005/redguard-s2-source-collection-2/data</c>, receipt status passed,
///     collector scripts pinned in its receipt) with every scene's oracle section re-run by the raw-byte oracle
///     <c>scene_source_oracle.py</c> version 2 (frame Q = diag(1, -1, -1), MPOB at 256 (pos &gt;&gt; 8); collection 3,
///     <c>TestOutput/xngine-chirality-s2s3-20261006/work/redguard-s2-source-collection-3/data</c>, receipt schema
///     <c>redguard-scene-collection-receipt/2</c>, every frame-independent field checked equal to collection 2): every
///     placement matrix, every flat translation, the source and terrain hashes, the request order, every selected
///     segment's identity and payload hash, the placeholder's loose file and the palette. Set
///     <c>BMT_REDGUARD_SCENE_COLLECTION</c> to that data directory; nothing here is compared with the reader's own output.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSceneReaderRetailTests
{
    /// <summary>The environment variable that names the reviewed collection's data directory.</summary>
    public const string CollectionVariable = "BMT_REDGUARD_SCENE_COLLECTION";

    /// <summary>The largest Float32 error of a 4.28 static word, measured by the collection (2^-25).</summary>
    private const double StaticRotationAllowance = 2.98023223876953125e-8;

    /// <summary>The Float32 sine-cosine composition allowance of an object rotation (the retail stage's bound).</summary>
    private const double ObjectRotationAllowance = 2e-6;

    /// <summary>
    ///     All 27 maps: 4,161 statics, 1,552 objects and 956 flats placed exactly where the oracle puts them, 6 terrains
    ///     with no scatter flat reported (every retail scatter layer is zero), the one placeholder through its pinned loose
    ///     .3DC, and an inspection that never reached the pixel codec. The same-count control (object 59's Y and Z angle
    ///     words swapped) moves that placement away from the oracle, so the object comparison can fail. The static transpose
    ///     control is executed on every static: each placed matrix is also compared with the TRANSPOSED oracle rotation,
    ///     and exactly the 2,142 asymmetric statics miss it by more than the allowance (receipt
    ///     <c>static_transpose_measure.json</c>: the 2,019 others are exactly symmetric and the smallest nonzero rotation
    ///     asymmetry is 0.0036, so no static sits near the allowance), which a transposed reader would turn into 2,142
    ///     failures of the comparison above. Two chirality controls run on every placement too: the per-placement mirror (the
    ///     oracle matrix with its third column negated, the Q M F a reader keeping (X, -Y, Z) would need) and the staged
    ///     version-1 frame diag(1, -1, 1) (lanes 2, 6, 8, 9 and the z translation negated) each miss all 4,161 statics and
    ///     1,552 objects, and the version-1 frame all 956 flats (receipt <c>redguard_controls.json</c>), so a mirror-image
    ///     scene would fail the comparison above on every placement.
    ///     <para>
    ///         RG-3DC (design 4.2 item 8): the 626 MPOB actor rows (a row naming no mesh whose object owns RAAN entries
    ///         and has a RAGR rest frame; the collection predates them) are placed too, and only they: every other row the
    ///         oracle calls ineligible stays unplaced. ISLAND composes 2,950 placements (2,778 before) and START 27 (20);
    ///         ISLAND's AVIK row object:486 draws avika001 frame 1. The mesh rows the collection requests keep their order;
    ///         the actor stills (and an inline actor segment's whole-mesh row) come on top.
    ///     </para>
    /// </summary>
    [Fact]
    public async Task EveryMap_MatchesTheIndependentSourceCollection()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var collection = Environment.GetEnvironmentVariable(CollectionVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(collection) || !File.Exists(Path.Combine(collection, "receipt.json")),
            "Set " + CollectionVariable + " to the reviewed redguard-s2-source-collection-3/data directory (oracle version 2).");
        var token = TestContext.Current.CancellationToken;
        using var receipt = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(collection!, "receipt.json"), token));
        Assert.Equal("redguard-scene-collection-receipt/2", receipt.RootElement.GetProperty("schema").GetString());
        Assert.Equal("redguard-scene-source/2", receipt.RootElement.GetProperty("oracleVersion").GetString());
        Assert.Equal("passed", receipt.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, receipt.RootElement.GetProperty("issues").GetArrayLength());
        var scenes = Directory.GetFiles(Path.Combine(collection!, "scenes"), "*.json").Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(27, scenes.Length);
        await using var companions = ClassicModelCompanions.OpenDataRoots([root!], RedguardSceneMemory.CompanionEntryBytes);
        var spy = new XnGineTextureTestSupport.SpyCodec();
        int statics = 0, objects = 0, flats = 0, terrains = 0, placeholders = 0, asymmetric = 0, transposeMisses = 0;
        int mirrorMisses = 0, frameMisses = 0, flatFrameMisses = 0, actors = 0;
        foreach (var scenePath in scenes)
        {
            using var scene = JsonDocument.Parse(await File.ReadAllBytesAsync(scenePath, token));
            var expected = scene.RootElement;
            var oracle = expected.GetProperty("oracle");
            Assert.Equal("redguard-scene-source/2", oracle.GetProperty("oracleVersion").GetString());
            var sourcePath = expected.GetProperty("source").GetProperty("path").GetString()!;
            var bytes = await PinnedAsync(root!, expected.GetProperty("source"), token);
            var document = Read(bytes, sourcePath, companions, spy, token);
            var stem = expected.GetProperty("stem").GetString();
            Assert.Equal(oracle.GetProperty("sourceSha256").GetString(), document.SourceProvenance!.Sha256);
            var placed = document.Nodes.Where(static node => IsPlacement(node.Name))
                .ToDictionary(static node => node.Name, StringComparer.Ordinal);
            var objectRows = Rows(document, RedguardSceneNativeState.ObjectsKind)
                .SelectMany(static part => part.GetProperty("rows").EnumerateArray()).ToList();
            var actorRows = objectRows.Where(static row => row.TryGetProperty("restFrame", out _)).ToList();
            var actorIdentities = actorRows
                .Where(static row => row.GetProperty("identity").ValueKind == JsonValueKind.String)
                .Select(static row => row.GetProperty("identity").GetString()!).ToHashSet(StringComparer.Ordinal);
            var actorStems = actorRows.Select(static row => row.GetProperty("restFrame").GetProperty("stem").GetString()!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (stem == "ISLAND")
            {
                Assert.Equal(2_950, placed.Count);
                var avik = Assert.Single(objectRows, static row =>
                    row.GetProperty("identity").ValueKind == JsonValueKind.String &&
                    row.GetProperty("identity").GetString() == "object:486");
                Assert.Equal(("avika001", 1), (avik.GetProperty("restFrame").GetProperty("stem").GetString(),
                    avik.GetProperty("restFrame").GetProperty("frame").GetInt32()));
            }
            else if (stem == "START")
            {
                Assert.Equal(27, placed.Count);
            }
            foreach (var row in oracle.GetProperty("statics").EnumerateArray())
            {
                var identity = RedguardSceneComposition.StaticIdentity(row.GetProperty("index").GetInt32());
                Assert.True(placed.TryGetValue(identity, out var node), stem + " " + identity);
                var transform = node!.LocalTransform;
                Matrix(row.GetProperty("documentMatrixColumn"), transform, StaticRotationAllowance);
                asymmetric += IsSymmetric(row.GetProperty("documentMatrixColumn")) ? 0 : 1;
                if (TransposedRotationDeviation(row.GetProperty("documentMatrixColumn"), transform) >
                    StaticRotationAllowance)
                {
                    transposeMisses++;
                }

                mirrorMisses += Misses(Mirrored(row.GetProperty("documentMatrixColumn")), transform,
                    StaticRotationAllowance);
                frameMisses += Misses(FrameV1(row.GetProperty("documentMatrixColumn")), transform,
                    StaticRotationAllowance);
                statics++;
            }

            foreach (var row in oracle.GetProperty("objects").EnumerateArray())
            {
                var identity = RedguardSceneComposition.ObjectIdentity(row.GetProperty("index").GetInt32());
                var eligible = row.GetProperty("hasMesh").GetBoolean() && row.GetProperty("meshStem").GetString()!.Length > 0;
                var actor = actorIdentities.Contains(identity);
                Assert.False(eligible && actor, stem + " " + identity + " is both a mesh row and an actor");
                Assert.Equal(eligible || actor, placed.ContainsKey(identity));
                actors += actor ? 1 : 0;
                if (eligible)
                {
                    Matrix(row.GetProperty("documentMatrixColumn"), placed[identity].LocalTransform,
                        ObjectRotationAllowance);
                    mirrorMisses += Misses(Mirrored(row.GetProperty("documentMatrixColumn")),
                        placed[identity].LocalTransform, ObjectRotationAllowance);
                    frameMisses += Misses(FrameV1(row.GetProperty("documentMatrixColumn")),
                        placed[identity].LocalTransform, ObjectRotationAllowance);
                    objects++;
                }
            }

            foreach (var row in oracle.GetProperty("flats").EnumerateArray())
            {
                var identity = RedguardSceneComposition.FlatIdentity(row.GetProperty("index").GetInt32());
                Assert.True(placed.TryGetValue(identity, out var node), stem + " " + identity);
                var translation = row.GetProperty("documentTranslation").EnumerateArray()
                    .Select(static value => (float)value.GetDouble()).ToArray();
                Assert.Equal(Matrix4x4.CreateTranslation(translation[0], translation[1], translation[2]),
                    node!.LocalTransform);
                flatFrameMisses += node!.LocalTransform.M43 != -translation[2] ? 1 : 0;
                flats++;
            }

            var terrain = expected.GetProperty("terrain");
            Assert.Equal(terrain.ValueKind != JsonValueKind.Null, placed.ContainsKey(RedguardSceneComposition.TerrainIdentity));
            if (terrain.ValueKind != JsonValueKind.Null)
            {
                var row = Assert.Single(Rows(document, RedguardSceneTerrain.TerrainKind));
                Assert.Equal(terrain.GetProperty("source").GetProperty("observedSha256").GetString(),
                    row.GetProperty("sha256").GetString());
                Assert.Equal(0, row.GetProperty("scatterCells").GetInt32());
                terrains++;
            }

            Assert.DoesNotContain(document.Diagnostics,
                static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainScatterUnplaced);

            var meshes = Rows(document, RedguardSceneNativeState.MeshesKind)
                .SelectMany(static part => part.GetProperty("rows").EnumerateArray()).ToList();
            var requests = oracle.GetProperty("meshRequests").EnumerateArray().Select(static value => value.GetString()!)
                .ToList();
            var requested = requests.ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Equal(requests, meshes
                .Where(static row => row.GetProperty("frame").ValueKind == JsonValueKind.Null)
                .Select(static row => row.GetProperty("name").GetString()!)
                .Where(name => requested.Contains(name) || !actorStems.Contains(name)));
            Assert.All(meshes.Where(static row => row.GetProperty("frame").ValueKind != JsonValueKind.Null),
                row => Assert.True(row.GetProperty("resolved").GetBoolean(), stem + " " + row.GetProperty("name")));
            if (stem == "ISLAND")
            {
                var still = Assert.Single(meshes, static row =>
                    string.Equals(row.GetProperty("name").GetString(), "avika001@001", StringComparison.OrdinalIgnoreCase));
                Assert.Equal(1, still.GetProperty("frame").GetInt32());
            }
            var byName = meshes.ToDictionary(static row => row.GetProperty("name").GetString()!,
                StringComparer.OrdinalIgnoreCase);
            foreach (var selected in expected.GetProperty("selectedMeshes").EnumerateArray())
            {
                var row = byName[selected.GetProperty("name").GetString()!];
                Assert.True(row.GetProperty("resolved").GetBoolean(), stem + " " + selected.GetProperty("name").GetString());
                var segment = row.GetProperty("segment");
                Assert.Equal(selected.GetProperty("index").GetInt32(), segment.GetProperty("index").GetInt32());
                Assert.Equal(selected.GetProperty("headerOffset").GetInt64(), segment.GetProperty("headerOffset").GetInt64());
                Assert.Equal(selected.GetProperty("length").GetInt32(), segment.GetProperty("payloadLength").GetInt32());
                Assert.Equal(selected.GetProperty("sha256").GetString(), segment.GetProperty("payloadSha256").GetString());
                Assert.Equal(selected.GetProperty("headerHex").GetString(), segment.GetProperty("headerHex").GetString());
                if (selected.GetProperty("placeholder").GetBoolean())
                {
                    Assert.Equal("Placeholder", row.GetProperty("origin").GetString());
                    Assert.Equal(selected.GetProperty("looseSource").GetProperty("observedSha256").GetString(),
                        row.GetProperty("loose").GetProperty("sha256").GetString());
                    placeholders++;
                }
                else
                {
                    Assert.Equal("Inline", row.GetProperty("origin").GetString());
                }
            }

            var palette = expected.GetProperty("palette").GetProperty("source").GetProperty("observedSha256").GetString();
            Assert.NotEmpty(document.Palettes);
            Assert.All(document.Palettes, value => Assert.Equal(palette, value.OriginalSha256));
        }

        Assert.Equal((4161, 1552, 956, 6, 1), (statics, objects, flats, terrains, placeholders));
        Assert.Equal(626, actors);
        Assert.Equal((2142, 2142), (asymmetric, transposeMisses));
        Assert.Equal((5713, 5713, 956), (mirrorMisses, frameMisses, flatFrameMisses));
        Assert.Equal(0, spy.Calls);
        await SwappedAnglesMoveObject59Async(root!, collection!, companions, token);
    }

    /// <summary>
    ///     The comparison above can fail: ISLAND with object 59's Y and Z angle words swapped (a same-count mutation) places
    ///     object 59 more than 0.1 away from the oracle in some lane, while object 0 still matches.
    /// </summary>
    private static async Task SwappedAnglesMoveObject59Async(string root, string collection,
        ClassicModelCompanions companions, CancellationToken token)
    {
        using var scene = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(collection, "scenes", "ISLAND.json"),
            token));
        var expected = scene.RootElement;
        var bytes = await PinnedAsync(root, expected.GetProperty("source"), token);
        var object59 = expected.GetProperty("oracle").GetProperty("objects")[59];
        var start = object59.GetProperty("recordOffset").GetInt32();
        var y = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + 42));
        var z = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + 46));
        Assert.NotEqual(y, z);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(start + 42), z);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(start + 46), y);
        var document = Read(bytes, expected.GetProperty("source").GetProperty("path").GetString()!, companions,
            new XnGineTextureTestSupport.SpyCodec(), token);
        var moved = document.Nodes.Single(static node => node.Name == "object:59").LocalTransform;
        var oracle = Numbers(object59.GetProperty("documentMatrixColumn"));
        Assert.True(Columns(moved).Zip(oracle, static (actual, wanted) => Math.Abs(actual - wanted)).Max() > 0.1);
    }

    private static bool IsPlacement(string name)
    {
        return name.StartsWith(RedguardSceneComposition.StaticPrefix, StringComparison.Ordinal) ||
               name.StartsWith(RedguardSceneComposition.ObjectPrefix, StringComparison.Ordinal) ||
               name.StartsWith(RedguardSceneComposition.FlatPrefix, StringComparison.Ordinal) ||
               name == RedguardSceneComposition.TerrainIdentity;
    }

    /// <summary>Reads one retail file under its pinned length and SHA-256.</summary>
    private static async Task<byte[]> PinnedAsync(string root, JsonElement source, CancellationToken token)
    {
        var relative = source.GetProperty("path").GetString()!;
        Assert.False(Path.IsPathRooted(relative));
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(relative));
        var bytes = await File.ReadAllBytesAsync(path, token);
        Assert.Equal(source.GetProperty("after").GetProperty("length").GetInt64(), bytes.LongLength);
        Assert.Equal(source.GetProperty("observedSha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        return bytes;
    }

    private static ModelDocument Read(byte[] bytes, string path, ClassicModelCompanions companions,
        XnGineTextureTestSupport.SpyCodec spy, CancellationToken token)
    {
        var source = new InMemoryAssetSource("redguard-retail");
        var item = new ModelSourceItem(source, source.Add(path, bytes));
        using var input = new MemoryStream(bytes, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, ModelReadPurpose.Inspection);
            var document = new RedguardSceneModelReader(spy).Read(item, context, token).Document;
            SceneValidation.ValidateStructure(document, token);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Compares exact translation and homogeneous lanes and bounded rotation lanes, in the oracle's column-vector rows.</summary>
    private static void Matrix(JsonElement expected, Matrix4x4 actual, double rotationAllowance)
    {
        var wanted = Numbers(expected);
        var observed = Columns(actual);
        Assert.Equal(16, wanted.Length);
        for (var lane = 0; lane < 16; lane++)
        {
            var allowance = lane % 4 == 3 || lane >= 12 ? 0 : rotationAllowance;
            Assert.InRange(Math.Abs(wanted[lane] - observed[lane]), 0, allowance);
        }
    }

    /// <summary>Whether the oracle's 3x3 rotation equals its own transpose (a transposed reading cannot fail it).</summary>
    private static bool IsSymmetric(JsonElement matrix)
    {
        var values = Numbers(matrix);
        return Math.Abs(values[1] - values[4]) < 1e-9 && Math.Abs(values[2] - values[8]) < 1e-9 &&
               Math.Abs(values[6] - values[9]) < 1e-9;
    }

    /// <summary>
    ///     The largest rotation-lane distance between a placed matrix and the oracle's rotation TRANSPOSED (lanes 1/4, 2/8
    ///     and 6/9 of the oracle's column-vector rows swapped): the distance by which a reader that transposed the 4.28
    ///     matrix would miss the oracle in the comparison above.
    /// </summary>
    private static double TransposedRotationDeviation(JsonElement expected, Matrix4x4 actual)
    {
        var wanted = Numbers(expected);
        (wanted[1], wanted[4]) = (wanted[4], wanted[1]);
        (wanted[2], wanted[8]) = (wanted[8], wanted[2]);
        (wanted[6], wanted[9]) = (wanted[9], wanted[6]);
        var observed = Columns(actual);
        var deviation = 0d;
        for (var lane = 0; lane < 12; lane++)
        {
            if (lane % 4 != 3)
            {
                deviation = Math.Max(deviation, Math.Abs(wanted[lane] - observed[lane]));
            }
        }

        return deviation;
    }

    /// <summary>
    ///     The per-placement mirror reading of an oracle matrix: its third column negated (lanes 2, 6 and 10 of the
    ///     column-vector rows), Q M F instead of Q M Q.
    /// </summary>
    private static double[] Mirrored(JsonElement expected)
    {
        var values = Numbers(expected);
        values[2] = -values[2];
        values[6] = -values[6];
        values[10] = -values[10];
        return values;
    }

    /// <summary>
    ///     The staged version-1 frame reading of an oracle matrix: Mz M Mz with Mz = diag(1, 1, -1), lanes 2, 6, 8, 9 and the
    ///     z translation (lane 11) negated, the engine's mirror image.
    /// </summary>
    private static double[] FrameV1(JsonElement expected)
    {
        var values = Numbers(expected);
        foreach (var lane in new[] { 2, 6, 8, 9, 11 })
        {
            values[lane] = -values[lane];
        }

        return values;
    }

    /// <summary>1 when a placed matrix misses a reading by more than the comparison's allowance in some lane, else 0.</summary>
    private static int Misses(double[] reading, Matrix4x4 actual, double rotationAllowance)
    {
        var observed = Columns(actual);
        for (var lane = 0; lane < 12; lane++)
        {
            var allowance = lane % 4 == 3 ? 0 : rotationAllowance;
            if (Math.Abs(reading[lane] - observed[lane]) > allowance)
            {
                return 1;
            }
        }

        return 0;
    }

    /// <summary>The oracle's nested rows, flattened row-major.</summary>
    private static double[] Numbers(JsonElement matrix)
    {
        return matrix.EnumerateArray().SelectMany(static row => row.EnumerateArray().Select(static value => value.GetDouble()))
            .ToArray();
    }

    /// <summary>The row-vector matrix as the oracle's column-vector rows (a transpose; no transform rule applied).</summary>
    private static double[] Columns(Matrix4x4 value)
    {
        return [value.M11, value.M21, value.M31, value.M41, value.M12, value.M22, value.M32, value.M42,
            value.M13, value.M23, value.M33, value.M43, value.M14, value.M24, value.M34, value.M44];
    }

    private static List<JsonElement> Rows(ModelDocument document, string kind)
    {
        return document.NativeStates.Where(row => row.Kind == kind)
            .Select(static row => JsonDocument.Parse(row.PayloadJson).RootElement.Clone()).ToList();
    }
}
