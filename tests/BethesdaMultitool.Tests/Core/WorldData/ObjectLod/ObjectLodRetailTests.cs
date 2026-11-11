using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.ObjectLod;

/// <summary>
///     Fallout 76 object LOD on the installed archives (Steam build 26054086), the design's and verifier's figures
///     (FO76-OBJLOD claims A1, A2, B1 to B4, C1, C3 to C5, D1, D2 and E4). Archives only: no plugin is loaded, so the test
///     stays far below the 9 GB master; blocks are decoded one at a time. The data folder is FALLOUT76_DATA_DIR, else the
///     Steam install.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ObjectLodRetailTests
{
    private const string World = "Appalachia";
    private const float CellSize = 4096f;

    /// <summary>Claims A1 and A2: the grid, the 3,056 names by archive and level, none refused, the two orphans.</summary>
    [Fact]
    public void Appalachia_GridAndCensus()
    {
        using var index = OpenIndex(out _);
        Assert.Equal(new ObjectLodSettings(-190, -221, 512, 4, 32), index.Settings);
        Assert.Equal(3056, index.Blocks.Count);
        Assert.Empty(index.Refused);
        var census = index.Blocks.Values
            .GroupBy(entry => (Archive: Path.GetFileName(entry.ArchivePath), entry.Key.Level))
            .ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(789, census.GetValueOrDefault(("SeventySix - GeneratedMeshes01.ba2", 4)));
        Assert.Equal(164, census.GetValueOrDefault(("SeventySix - GeneratedMeshes01.ba2", 16)));
        Assert.Equal(48, census.GetValueOrDefault(("SeventySix - GeneratedMeshes01.ba2", 32)));
        Assert.Equal(1465, census.GetValueOrDefault(("SeventySix - GeneratedMeshes02.ba2", 4)));
        Assert.Equal(590, census.GetValueOrDefault(("SeventySix - GeneratedMeshes02.ba2", 8)));
        Assert.Equal(5, census.Count);
        ObjectLodBlockKey[] orphans = [new(4, -98, -89), new(16, 18, 131)];
        Assert.Equal(orphans, index.Orphans);
    }

    /// <summary>
    ///     Three pin blocks (design/pins.json, from the verifier's one-to-one assignment, correction K7): node translation,
    ///     instances, transforms, resolved meshes; every transform's world matrix equals ComposeWorldMatrix of its pinned
    ///     REFR within 1e-5 per rotation element and 1e-3 per translation element; the SHA-256 of the 16 little-endian
    ///     float32 of each world matrix in row order, stored instance and transform order. L8 (-102, 19) and L16 (-110, 19)
    ///     hold the same three REFRs, so their digests are equal (E1's nesting). Near miss: the transposed digest differs.
    /// </summary>
    [Theory]
    [InlineData(8, -102, 19, "SeventySix - GeneratedMeshes02.ba2", -401408f, 94208f,
        "treemaplepw01or_lod_1|treeelmfreepw01yw_lod_1|treemaplepw03gr_lod_2", "1|1|1", 0,
        "b71e33cd848a3140b548cc710db5a3f7dcc74902c48808c25b66327e825329b6")]
    [InlineData(16, -110, 19, "SeventySix - GeneratedMeshes01.ba2", -417792f, 110592f,
        "treemaplepw01or_lod_2|treeelmfreepw01yw_lod_2|treemaplepw03gr_lod_3", "1|1|1", 0,
        "b71e33cd848a3140b548cc710db5a3f7dcc74902c48808c25b66327e825329b6")]
    [InlineData(32, 98, 67, "SeventySix - GeneratedMeshes01.ba2", 466944f, 339968f,
        "mtntoppinetree_med01_lod_3|mtntoppinetree_lg01_lod_3", "2|1", 1,
        "028ddccd86c66c727a82127c28ec122e51d9483f3215d404d86408e109fe3bea")]
    public void PinBlocks_DecodeResolveAndPlace(int level, int x, int y, string archive, float tx, float ty,
        string meshes, string transformsPerInstance, int refrSet, string digest)
    {
        using var index = OpenIndex(out var archives);
        var resources = ObjectLodResourceIndex.Build(archives, TestContext.Current.CancellationToken);
        var key = new ObjectLodBlockKey(level, x, y);
        Assert.Equal(archive, Path.GetFileName(index.Blocks[key].ArchivePath));
        Assert.True(index.TryReadBlock(key, CellSize, out var block, out var refusal), refusal);
        Assert.Empty(block.Warnings);
        Assert.Equal(new Vector3(tx, ty, 0f), block.NodeTranslation);
        var names = meshes.Split('|');
        var counts = transformsPerInstance.Split('|').Select(text => int.Parse(text, CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(names.Length, block.Instances.Count);
        for (var i = 0; i < names.Length; i++)
        {
            Assert.True(resources.TryResolve(block.Instances[i].ResourceId, out var resource));
            Assert.Equal(names[i], Path.GetFileNameWithoutExtension(resource.Path), ignoreCase: true);
            Assert.Equal(counts[i], block.Instances[i].TransformCount);
        }

        var refrs = PinnedRefrs[refrSet];
        var worlds = Worlds(block).ToArray();
        Assert.Equal(refrs.Length, worlds.Length);
        for (var t = 0; t < worlds.Length; t++)
        {
            var r = refrs[t];
            var expected = PlacedReferenceTransform.ComposeWorldMatrix(r.X, r.Y, r.Z, r.RotX, r.RotY, r.RotZ, r.Scale);
            Assert.True(MaxRotationDifference(expected, worlds[t]) <= 1e-5f && Vector3.Distance(expected.Translation,
                    worlds[t].Translation) <= 1e-3f,
                string.Create(CultureInfo.InvariantCulture,
                    $"transform {t}: rotation off by {MaxRotationDifference(expected, worlds[t])}, translation by {Vector3.Distance(expected.Translation, worlds[t].Translation)}"));
        }

        Assert.Equal(digest, Digest(worlds));
        Assert.NotEqual(digest, Digest(worlds.Select(Transposed)));
    }

    /// <summary>The largest block of each level (design/extra.json): instances, transforms, distinct meshes, digest.</summary>
    [Theory]
    [InlineData(8, -6, 51, "SeventySix - GeneratedMeshes02.ba2", 17, 2081, 17,
        "15651b0a2fb4e1d0131d3718b5bee1b19236d776d7f82d76b36cd0167cd81977")]
    [InlineData(16, -30, 51, "SeventySix - GeneratedMeshes01.ba2", 31, 4566, 30,
        "cef6f5ed3627501149ada4ac59b38ea9acde319d9bde8d0caec29754d1c28353")]
    [InlineData(32, 34, 3, "SeventySix - GeneratedMeshes01.ba2", 24, 9830, 18,
        "6abfbcc37172a21e4f568e7434b0936ea50f2bbdf8503a9abbd8fccb15cd5a6f")]
    public void LargestBlocks_CountsAndDigests(int level, int x, int y, string archive, int instances, int transforms,
        int meshes, string digest)
    {
        using var index = OpenIndex(out var archives);
        var resources = ObjectLodResourceIndex.Build(archives, TestContext.Current.CancellationToken);
        var key = new ObjectLodBlockKey(level, x, y);
        Assert.Equal(archive, Path.GetFileName(index.Blocks[key].ArchivePath));
        Assert.True(index.TryReadBlock(key, CellSize, out var block, out var refusal), refusal);
        Assert.Equal(instances, block.Instances.Count);
        Assert.Equal(transforms, block.TransformCount);
        var distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var instance in block.Instances)
        {
            Assert.True(resources.TryResolve(instance.ResourceId, out var resource));
            distinct.Add(resource.Path);
        }

        Assert.Equal(meshes, distinct.Count);
        Assert.Equal(digest, Digest(Worlds(block)));
        var expansion = ObjectLodInstanceExpansion.Expand(block, resources, CellSize);
        Assert.Equal(transforms, expansion.References.Count);
        Assert.Empty(expansion.Unresolved);
    }

    /// <summary>
    ///     Every instanced block, one at a time (claims B1 to B4, C3, D1, D2): 802 blocks with one node each meeting B2
    ///     (no warning), 15,655 instances, 954,495 transforms (L8 458,282, L16 357,312, L32 138,901), 203 distinct meshes
    ///     and 263 (mesh, binding) variants, every resource ID resolved and re-hashing to its triple, L32 local |x| or |y|
    ///     exactly 65,503 on 248 transforms and above it on none, the three texture arrays identical (15 sub-arrays, widths
    ///     222 / 87 / 69 in sub-arrays 0, 1, 9 and 10), and every Unknown Data row's slot in {0, 1, 2}, its layer below that
    ///     slot's width and its uint64's low 32 bits 0 (21,887 rows).
    /// </summary>
    [Fact]
    public void AllInstancedBlocks_ResolveAndCount()
    {
        var token = TestContext.Current.CancellationToken;
        using var index = OpenIndex(out var archives);
        var resources = ObjectLodResourceIndex.Build(archives, token);
        int[] widths = [222, 87, 69];
        var blocks = 0;
        long instances = 0, rows = 0, clamped = 0, beyond = 0, warnings = 0, rehash = 0, unresolved = 0;
        var byLevel = new Dictionary<int, long>();
        var meshes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in index.Blocks.Keys.Where(key => key.Level > index.Settings.MinLevel))
        {
            token.ThrowIfCancellationRequested();
            Assert.True(index.TryReadBlock(key, CellSize, out var block, out var refusal), key + ": " + refusal);
            Assert.False(block.IsMergedOnly);
            blocks++;
            warnings += block.Warnings.Count;
            byLevel[key.Level] = byLevel.GetValueOrDefault(key.Level) + block.TransformCount;
            Assert.Equal(3, block.TextureArrays.Count);
            for (var a = 0; a < 3; a++)
            {
                var array = block.TextureArrays[a];
                Assert.Equal(1, array.UnknownByte);
                Assert.Equal(15, array.SubArrays.Count);
                for (var s = 0; s < 15; s++)
                {
                    Assert.Equal(s is 0 or 1 or 9 or 10 ? widths[a] : 0, array.SubArrays[s].Count);
                }
            }

            foreach (var instance in block.Instances)
            {
                instances++;
                foreach (var row in instance.UnknownData)
                {
                    rows++;
                    var slot = row.Unknown2 & 0xFFFF;
                    Assert.InRange(slot, 0u, 2u);
                    Assert.True((row.Unknown2 >> 16) < widths[slot]);
                    Assert.Equal(0u, (uint)row.Unknown1);
                }

                for (var t = 0; t < instance.TransformCount; t++)
                {
                    var raw = instance.Transform(t);
                    var local = MathF.Max(MathF.Abs(raw[12]), MathF.Abs(raw[13]));
                    clamped += key.Level == 32 && local == 65503f ? 1 : 0;
                    beyond += local > 65503f ? 1 : 0;
                }

                if (!resources.TryResolve(instance.ResourceId, out var resource))
                {
                    unresolved++;
                    continue;
                }

                meshes.Add(resource.Path);
                variants.Add(resource.Path + "|" + string.Join(",",
                    instance.UnknownData.Select(row => row.Unknown2.ToString(CultureInfo.InvariantCulture))));
                if (!Ba2PathHash.TrySplit(resource.Path, out var directory, out var file, out var extension) ||
                    directory != instance.ResourceId.DirectoryHash || file != instance.ResourceId.FileHash ||
                    !ObjectLodResourceId.TryPackExtension(extension.ToLowerInvariant(), out var packed) ||
                    packed != instance.ResourceId.Extension)
                {
                    rehash++;
                }
            }
        }

        Assert.Equal(802, blocks);
        Assert.Equal(0, warnings);
        Assert.Equal(15_655, instances);
        Assert.Equal(458_282, byLevel[8]);
        Assert.Equal(357_312, byLevel[16]);
        Assert.Equal(138_901, byLevel[32]);
        Assert.Equal(954_495, byLevel.Values.Sum());
        Assert.Equal(0, unresolved);
        Assert.Equal(0, rehash);
        Assert.Equal(203, meshes.Count);
        Assert.Equal(263, variants.Count);
        Assert.Equal(21_887, rows);
        Assert.Equal(248, clamped);
        Assert.Equal(0, beyond);
    }

    /// <summary>
    ///     Claim E4: the selection with m = 1 and the camera at the cell CENTER reproduces the emulated per-level blocks and
    ///     transforms at four cameras, given in cells: (0.5, 0.5), (-39.5, 20.5), (30.5, -29.5), (-99.5, 100.5) (the float32
    ///     rule and the double model agree on all four: staging check stage/selection_f32.py). Near miss: the camera at
    ///     cell (0, 0)'s SW corner, (0, 0), selects 79,777.
    /// </summary>
    [Theory]
    [InlineData(0.5f, 0.5f, 16, 12, 9810, 12, 29501, 8, 39781, 79092)]
    [InlineData(-39.5f, 20.5f, 16, 12, 6290, 18, 40753, 3, 19662, 66705)]
    [InlineData(30.5f, -29.5f, 8, 14, 8361, 12, 28083, 8, 25419, 61863)]
    [InlineData(-99.5f, 100.5f, 0, 2, 620, 3, 6635, 3, 10780, 18035)]
    [InlineData(0f, 0f, 12, 13, 10495, 12, 29501, 8, 39781, 79777)]
    public void Selection_ReproducesTheEmulatedCounts(float cameraCellX, float cameraCellY, int l4Blocks, int l8Blocks,
        int l8Transforms, int l16Blocks, int l16Transforms, int l32Blocks, int l32Transforms, int total)
    {
        using var index = OpenIndex(out _);
        var camera = new Vector2(cameraCellX * CellSize, cameraCellY * CellSize);
        var result = ObjectLodSelection.Select(index.Settings, index.PresentKeys, camera,
            ObjectLodDistanceSettings.Default);
        Assert.Equal(l4Blocks, result.CountAt(4));
        Assert.Equal(l8Blocks, result.CountAt(8));
        Assert.Equal(l16Blocks, result.CountAt(16));
        Assert.Equal(l32Blocks, result.CountAt(32));
        var transforms = new Dictionary<int, int>();
        foreach (var key in result.Selected.Where(key => key.Level > 4))
        {
            Assert.True(index.TryReadBlock(key, CellSize, out var block, out var refusal), refusal);
            transforms[key.Level] = transforms.GetValueOrDefault(key.Level) + block.TransformCount;
        }

        Assert.Equal(l8Transforms, transforms.GetValueOrDefault(8));
        Assert.Equal(l16Transforms, transforms.GetValueOrDefault(16));
        Assert.Equal(l32Transforms, transforms.GetValueOrDefault(32));
        Assert.Equal(total, transforms.Values.Sum());
    }

    private static readonly PinnedRefr[][] PinnedRefrs =
    [
        [
            new(-385530.9375f, 85568.421875f, 17777.90234375f, -0.172984f, 0.023580356f, 1.0593288f, 0.71999997f),
            new(-385362.34375f, 86020.125f, 17700.44140625f, -0.0008742843f, 0.0025314183f, 1.6860644f, 1.0799999f),
            new(-385471.875f, 86623.09375f, 17718.24609375f, 0.004863598f, -0.0040573673f, 2.43947f, 1.13f)
        ],
        [
            new(404408f, 310200f, 21703.140625f, 0.056847513f, 0.020124467f, 4.525738f, 1.09f),
            new(405110.1875f, 310278.15625f, 22122.119140625f, -0.046692137f, -0.02770104f, 3.9655294f, 0.84f),
            new(402018.4375f, 311211.03125f, 20053.814453125f, 0.062041104f, 0.033425707f, 2.3233514f, 0.81f)
        ]
    ];

    private static ObjectLodArchiveIndex OpenIndex(out IReadOnlyList<string> archives)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
                   RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(data is not null && Directory.Exists(data), RealAssetPaths.SkipMessage("Fallout 76 Data folder"));
        archives = BsaDiscovery.DiscoverInDirectory(data).MeshesBsaPaths;
        var index = ObjectLodArchiveIndex.Open(archives, World, out var absence, TestContext.Current.CancellationToken);
        Assert.True(index is not null, absence);
        Assert.NotNull(index);
        return index;
    }

    private static IEnumerable<Matrix4x4> Worlds(ObjectLodInstancedBlock block)
    {
        foreach (var instance in block.Instances)
        {
            for (var t = 0; t < instance.TransformCount; t++)
            {
                yield return ObjectLodInstanceExpansion.ComposeWorldMatrix(instance.Transform(t), block.NodeTranslation);
            }
        }
    }

    private static string Digest(IEnumerable<Matrix4x4> worlds)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> bytes = stackalloc byte[64];
        foreach (var w in worlds)
        {
            float[] values =
            [
                w.M11, w.M12, w.M13, w.M14, w.M21, w.M22, w.M23, w.M24,
                w.M31, w.M32, w.M33, w.M34, w.M41, w.M42, w.M43, w.M44
            ];
            for (var i = 0; i < 16; i++)
            {
                BitConverter.TryWriteBytes(bytes[(i * 4)..], values[i]);
                if (!BitConverter.IsLittleEndian)
                {
                    bytes.Slice(i * 4, 4).Reverse();
                }
            }

            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static Matrix4x4 Transposed(Matrix4x4 w)
    {
        return new Matrix4x4(w.M11, w.M21, w.M31, w.M14, w.M12, w.M22, w.M32, w.M24, w.M13, w.M23, w.M33, w.M34,
            w.M41, w.M42, w.M43, w.M44);
    }

    private static float MaxRotationDifference(Matrix4x4 a, Matrix4x4 b)
    {
        float[] left = [a.M11, a.M12, a.M13, a.M21, a.M22, a.M23, a.M31, a.M32, a.M33];
        float[] right = [b.M11, b.M12, b.M13, b.M21, b.M22, b.M23, b.M31, b.M32, b.M33];
        return left.Zip(right, (x, y) => MathF.Abs(x - y)).Max();
    }

    private sealed record PinnedRefr(float X, float Y, float Z, float RotX, float RotY, float RotZ, float Scale);
}
