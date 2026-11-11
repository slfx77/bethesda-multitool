using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using System.Text;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.ObjectLod;

/// <summary>
///     The Fallout 76 object LOD readers (package OBJLOD-A, rules R1 to R5) on synthetic bytes, each with the near miss
///     the evidence scored on the retail files.
/// </summary>
public sealed class ObjectLodReadersTests
{
    private static readonly ObjectLodSettings Appalachia = new(-190, -221, 512, 4, 32);

    /// <summary>Claim A1: the shipped bytes read as int16, int16, int32, int32, int32 little-endian.</summary>
    [Fact]
    public void Settings_ReadsTheAppalachiaBytes()
    {
        Assert.True(ObjectLodSettings.TryParse(ObjectLodTestFixtures.AppalachiaLod, out var settings, out var refusal),
            refusal);
        Assert.Equal(Appalachia, settings);
        Assert.Equal(32, settings.RootLevel);
        Assert.Equal(16, settings.RootsPerSide);
        Assert.Equal("lodsettings\\Appalachia.lod", ObjectLodSettings.EntryPath("Appalachia"));

        // Near miss: four int32 read the first eight bytes as one value, -14,418,110; the parser keeps SwY -221.
        Assert.Equal(-14_418_110, BitConverter.ToInt32(ObjectLodTestFixtures.AppalachiaLod, 0));
        Assert.Equal(-221, settings.SwY);
    }

    /// <summary>
    ///     Refusals, each named: the length, a level that is not a node level (a power of two from 4 to 512: 2 is a power
    ///     of two below BGSTerrainNode::SetLevel's set, the near miss of a "power of two of at least 1" rule), the level
    ///     order, the grid size and the int16 node coordinates.
    /// </summary>
    [Theory]
    [InlineData(15, 0, 0, 512, 4, 32, "exactly 16 bytes")]
    [InlineData(17, 0, 0, 512, 4, 32, "exactly 16 bytes")]
    [InlineData(16, 0, 0, 512, 3, 32, "power of two")]
    [InlineData(16, 0, 0, 512, 2, 32, "power of two")]
    [InlineData(16, 0, 0, 512, 8, 4, "above the maximum")]
    [InlineData(16, 0, 0, 500, 4, 32, "multiple of the maximum")]
    [InlineData(16, 0, 0, 0, 4, 32, "positive")]
    [InlineData(16, 32700, 0, 512, 4, 32, "int16")]
    public void Settings_RefusesMalformedFiles(int length, int swX, int swY, int grid, int min, int max,
        string reason)
    {
        var bytes = ObjectLodTestFixtures.Lod((short)swX, (short)swY, grid, min, max);
        Array.Resize(ref bytes, length);
        Assert.False(ObjectLodSettings.TryParse(bytes, out _, out var refusal));
        Assert.Contains(reason, refusal, StringComparison.Ordinal);
    }

    /// <summary>Claim A2: block names are the SW cell aligned to the .lod origin; a 0-aligned rule refuses them.</summary>
    [Fact]
    public void BlockName_ParsesAndAlignsToTheLodOrigin()
    {
        Assert.True(ObjectLodBlockKey.TryParseEntryName("appalachia",
            "meshes/terrain/appalachia/objects/appalachia.8.-102.19.bto", out var key));
        Assert.Equal(new ObjectLodBlockKey(8, -102, 19), key);
        Assert.True(ObjectLodBlockKey.TryParseEntryName("Appalachia",
            @"MESHES\Terrain\APPALACHIA\objects\Appalachia.8.-102.19.BTO", out var upper));
        Assert.Equal(key, upper);
        Assert.False(ObjectLodBlockKey.TryParseEntryName("nukaworld",
            @"meshes\terrain\appalachia\objects\appalachia.8.-102.19.bto", out _));
        Assert.True(key.IsAligned(Appalachia, out var reason), reason);
        Assert.Equal(new Vector2(-401408f, 94208f), key.Center(4096f));

        // Near miss: aligned to cell 0, the key is refused (-102 % 8 is not 0); the origin rule keeps all 3,056.
        Assert.NotEqual(0, -102 % 8);
        Assert.False(key.IsAligned(new ObjectLodSettings(0, 0, 512, 4, 32), out var zeroReason));
        Assert.Contains("not aligned", zeroReason, StringComparison.Ordinal);
        Assert.False(new ObjectLodBlockKey(8, -101, 19).IsAligned(Appalachia, out var misaligned));
        Assert.Contains("not aligned", misaligned, StringComparison.Ordinal);
    }

    /// <summary>Only the exact folder, a canonical integer triple and the .bto extension parse.</summary>
    [Theory]
    [InlineData(@"meshes\terrain\appalachia\objects\appalachia.+8.-102.19.bto")]
    [InlineData(@"meshes\terrain\appalachia\objects\appalachia.08.-102.19.bto")]
    [InlineData(@"meshes\terrain\appalachia\objects\appalachia.8.-0.19.bto")]
    [InlineData(@"meshes\terrain\appalachia\objects\appalachia.8.-102.bto")]
    [InlineData(@"meshes\terrain\appalachia\objects\appalachia.8.-102.19.20.bto")]
    [InlineData(@"meshes\terrain\appalachia\objects\appalachia.8.-102.19.btr")]
    [InlineData(@"meshes\terrain\appalachia\objects\nukaworld.8.-102.19.bto")]
    [InlineData(@"meshes\terrain\appalachia\objects\deeper\appalachia.8.-102.19.bto")]
    [InlineData(@"meshes\terrain\appalachia\appalachia.8.-102.19.bto")]
    public void BlockName_RefusesEveryOtherName(string path)
    {
        Assert.False(ObjectLodBlockKey.TryParseEntryName("appalachia", path, out _));
    }

    /// <summary>
    ///     Design review F3: the L8 parent of the orphan L4 (-98, -89) is (8, -102, -93), floor-aligned to the origin
    ///     (-190, -221); a 0-aligned floor gives (8, -104, -96).
    /// </summary>
    [Fact]
    public void ParentKey_FloorAlignsToTheOrigin()
    {
        var orphan = new ObjectLodBlockKey(4, -98, -89);
        Assert.Equal(new ObjectLodBlockKey(8, -102, -93), orphan.ParentKey(Appalachia));
        Assert.Equal(new ObjectLodBlockKey(8, -104, -96), orphan.ParentKey(new ObjectLodSettings(0, 0, 512, 4, 32)));
        Assert.Null(new ObjectLodBlockKey(32, -190, -221).ParentKey(Appalachia));
        ObjectLodBlockKey[] children =
        [
            new(4, -102, -93), new(4, -98, -93), new(4, -102, -89), new(4, -98, -89)
        ];
        Assert.Equal(children, new ObjectLodBlockKey(8, -102, -93).ChildKeys());
    }

    /// <summary>Claim B4 and X7: CRC-32 initial 0, no final complement; the zlib form matches neither vector.</summary>
    [Fact]
    public void Hash_IsCrc32WithZeroInitAndNoFinalXor()
    {
        Assert.Equal(787_631_339u, Ba2PathHash.Compute(@"meshes\lod\landscape\trees\chargen"));
        Assert.Equal(494_906_954u, Ba2PathHash.Compute("treemaplepw01or_lod_1"));
        Assert.Equal(1_420_557_209u, Ba2PathHash.Compute(@"meshes\lod\landscape\trees"));
        Assert.Equal(2_761_680_148u, Ba2PathHash.Compute("mtntoppinetree_lg01_lod_3"));
        Assert.Equal(787_631_339u, Ba2PathHash.Compute("MESHES/LOD/Landscape/Trees/CharGen"));
        Assert.True(Ba2PathHash.TrySplit(@"meshes\lod\landscape\trees\chargen\treemaplepw01or_lod_1.nif",
            out var directory, out var file, out var extension));
        Assert.Equal((787_631_339u, 494_906_954u, "nif"), (directory, file, extension));
        Assert.False(Ba2PathHash.TrySplit("noextension", out _, out _, out _));

        // Near miss: the zlib CRC-32 (initial 0xFFFFFFFF, final complement) of the same bytes.
        Assert.Equal(1_870_864_577u, BosClumpFile.Crc32(Encoding.ASCII.GetBytes(@"meshes\lod\landscape\trees\chargen")));
        Assert.Equal(1_551_592_385u, BosClumpFile.Crc32(Encoding.ASCII.GetBytes("treemaplepw01or_lod_1")));
    }

    /// <summary>
    ///     Rule R3: the node decodes strictly and keeps its raw values: the resource ID, the Unknown Data rows (the pin row
    ///     of treeelmfreepw01yw_lod_1: u64 6,409,379,408,057,991,168 with low 32 bits 0, u32 4,980,737 = layer 76, slot 1),
    ///     the transforms bit for bit in FILE order (16 distinct values each, so a reading by nif.xml's column-major
    ///     element names would transpose them: review F13) and the texture arrays.
    /// </summary>
    [Fact]
    public void InstancedNode_DecodesStrictlyAndKeepsRawValues()
    {
        var first = Distinct(1f);
        var second = Distinct(100f);
        var third = Distinct(1000f);
        var bto = ObjectLodTestFixtures.InstancedBto(8, -102, 19, (-401408f, 94208f, 0f),
        [
            new FixtureInstance(494_906_954u, ObjectLodTestFixtures.NifExtension, 787_631_339u,
                [(6_409_379_408_057_991_168UL, 4_980_737u)], [first, second]),
            new FixtureInstance(7u, ObjectLodTestFixtures.NifExtension, 9u, [], [third])
        ], [[2], [1], [0]]);

        Assert.True(ObjectLodInstancedBlock.TryRead(bto, new ObjectLodBlockKey(8, -102, 19), Appalachia, 4096f,
            out var block, out var refusal), refusal);
        Assert.False(block.IsMergedOnly);

        // The distinct values make m3, m7 and m11 nonzero in all three transforms: one warning each (R5 keeps them as
        // stored), and no other warning (the node translation is the block center, the root as expected).
        Assert.Equal(3, block.Warnings.Count);
        Assert.All(block.Warnings, warning => Assert.Contains("m3, m7, m11", warning, StringComparison.Ordinal));
        Assert.StartsWith("instance 0 transform 0:", block.Warnings[0], StringComparison.Ordinal);
        Assert.StartsWith("instance 0 transform 1:", block.Warnings[1], StringComparison.Ordinal);
        Assert.StartsWith("instance 1 transform 0:", block.Warnings[2], StringComparison.Ordinal);
        Assert.Equal(new Vector3(-401408f, 94208f, 0f), block.NodeTranslation);
        Assert.Equal(2, block.Instances.Count);
        Assert.Equal(3, block.TransformCount);
        var instance = block.Instances[0];
        Assert.Equal(new ObjectLodResourceId(494_906_954u, 0x0066696Eu, 787_631_339u), instance.ResourceId);
        Assert.Equal("nif", instance.ResourceId.ExtensionText);
        var row = Assert.Single(instance.UnknownData);
        Assert.Equal(6_409_379_408_057_991_168UL, row.Unknown1);
        Assert.Equal(0u, (uint)row.Unknown1);
        Assert.Equal(4_980_737u, row.Unknown2);
        Assert.Equal((76u, 1u), (row.Unknown2 >> 16, row.Unknown2 & 0xFFFF));
        Assert.Equal(first.Select(BitConverter.SingleToUInt32Bits), instance.Transform(0).ToArray().Select(BitConverter.SingleToUInt32Bits));
        Assert.Equal(second, instance.Transform(1).ToArray());
        Assert.Empty(block.Instances[1].UnknownData);
        Assert.Equal(third, block.Instances[1].Transform(0).ToArray());
        Assert.Equal(3, block.TextureArrays.Count);
        Assert.Equal(1, block.TextureArrays[0].UnknownByte);
        Assert.Equal(2, Assert.Single(block.TextureArrays[0].SubArrays).Count);
        Assert.Equal(@"textures\lod\generated\array0\layer0_1_d.dds", block.TextureArrays[0].SubArrays[0][1]);
        Assert.Empty(Assert.Single(block.TextureArrays[2].SubArrays));
    }

    /// <summary>
    ///     B3's exact consumption and R3's single node: one trailing byte inside the Block Size is refused, and so is a
    ///     file with two instanced nodes; a block that names a center other than its own decodes with a warning.
    /// </summary>
    [Fact]
    public void InstancedNode_TrailingByteOrSecondNodeIsRefused()
    {
        FixtureInstance[] instances = [new(1u, ObjectLodTestFixtures.NifExtension, 2u, [], [Distinct(1f)])];
        var key = new ObjectLodBlockKey(8, -102, 19);
        Assert.False(ObjectLodInstancedBlock.TryRead(
            ObjectLodTestFixtures.InstancedBto(8, -102, 19, (-401408f, 94208f, 0f), instances, [[], [], []], 1), key,
            Appalachia, 4096f, out _, out var trailing));
        Assert.False(string.IsNullOrEmpty(trailing));
        Assert.False(ObjectLodInstancedBlock.TryRead(
            ObjectLodTestFixtures.InstancedBto(8, -102, 19, (-401408f, 94208f, 0f), instances, [[], [], []],
                secondInstancedNode: true), key, Appalachia, 4096f, out _, out var two));
        Assert.Contains("2 BSDistantObjectInstancedNode", two, StringComparison.Ordinal);

        // Near miss of claim B2: the SW corner as the node translation is not the block center.
        Assert.True(ObjectLodInstancedBlock.TryRead(
            ObjectLodTestFixtures.InstancedBto(8, -102, 19, (-417792f, 77824f, 0f), instances, [[], [], []]), key,
            Appalachia, 4096f, out var corner, out var refusal), refusal);
        Assert.Contains(corner.Warnings, warning => warning.Contains("not the block center", StringComparison.Ordinal));
    }

    /// <summary>Claim B1: a minimum-level block holds merged geometry only; a coarser block without a node is refused.</summary>
    [Fact]
    public void InstancedNode_AbsentAtMinimumLevel_IsMergedOnly()
    {
        var merged = ObjectLodTestFixtures.MergedBto();
        Assert.True(ObjectLodInstancedBlock.TryRead(merged, new ObjectLodBlockKey(4, -98, -89), Appalachia, 4096f,
            out var block, out var refusal), refusal);
        Assert.True(block.IsMergedOnly);
        Assert.Empty(block.Instances);
        Assert.False(ObjectLodInstancedBlock.TryRead(merged, new ObjectLodBlockKey(8, -102, 19), Appalachia, 4096f,
            out _, out var above));
        Assert.Contains("holds no BSDistantObjectInstancedNode", above, StringComparison.Ordinal);
    }

    /// <summary>Rule R4: a triple resolves to its record; the swapped hashes do not, and the instance is skipped and counted.</summary>
    [Fact]
    public void Resolve_MatchesTheTripleAndCountsMisses()
    {
        const string path = @"meshes\lod\landscape\trees\chargen\treemaplepw01or_lod_1.nif";
        var resources = ObjectLodResourceIndex.FromArchives([Archive(("x.ba2", path, 494_906_954u, "nif", 787_631_339u))]);
        var id = new ObjectLodResourceId(494_906_954u, 0x0066696Eu, 787_631_339u);
        Assert.True(resources.TryResolve(id, out var resource));
        Assert.Equal(path, resource.Path);
        Assert.Equal("x.ba2", resource.ArchivePath);
        var swapped = new ObjectLodResourceId(787_631_339u, 0x0066696Eu, 494_906_954u);
        Assert.False(resources.TryResolve(swapped, out _));

        var bto = ObjectLodTestFixtures.InstancedBto(8, -102, 19, (-401408f, 94208f, 0f),
        [
            new FixtureInstance(494_906_954u, ObjectLodTestFixtures.NifExtension, 787_631_339u, [], [Identity(2f)]),
            new FixtureInstance(787_631_339u, ObjectLodTestFixtures.NifExtension, 494_906_954u, [], [Identity(3f)])
        ], [[], [], []]);
        Assert.True(ObjectLodInstancedBlock.TryRead(bto, new ObjectLodBlockKey(8, -102, 19), Appalachia, 4096f,
            out var block, out var refusal), refusal);
        var expansion = ObjectLodInstanceExpansion.Expand(block, resources, 4096f);
        Assert.Single(expansion.References);
        Assert.Equal(swapped, Assert.Single(expansion.Unresolved));
        Assert.Equal(new ObjectLodExpansionSource(0, 0), Assert.Single(expansion.Sources));
    }

    /// <summary>
    ///     Rule R5 on design/pins.json's first L8 row (REFR 000D216C, treemaplepw01or_lod_1): the instance world matrix
    ///     equals ComposeWorldMatrix of the REFR within 1e-5 per rotation element and 1e-3 per translation element
    ///     (pins.py measured 1.83e-08). Near misses: the 3x3 transposed, the SW corner as T, and m15 as a homogeneous w.
    /// </summary>
    [Fact]
    public void WorldMatrix_EqualsComposeWorldMatrixOfTheRefr()
    {
        float[] raw =
        [
            0.4893214f, -0.860999f, -0.13872729f, 0f, 0.87178475f, 0.47861364f, 0.10450064f, 0f,
            -0.02357817f, -0.17207474f, 0.9848017f, 0f, 15877.0625f, -8639.578125f, 17777.902f, 0.71999997f
        ];
        var center = new Vector3(-401408f, 94208f, 0f);
        var world = ObjectLodInstanceExpansion.ComposeWorldMatrix(raw, center);
        var refr = PlacedReferenceTransform.ComposeWorldMatrix(-385530.9375f, 85568.421875f, 17777.90234375f,
            -0.172984f, 0.023580356f, 1.0593288f, 0.71999997f);
        AssertClose(refr, world, 1e-5f, 1e-3f);
        Assert.Equal(-385530.9375f, world.M41);

        // Near misses.
        var transposed = Matrix4x4.Transpose(world);
        transposed.M41 = world.M41;
        transposed.M42 = world.M42;
        transposed.M43 = world.M43;
        transposed.M14 = transposed.M24 = transposed.M34 = 0f;
        Assert.True(MaxRotationDifference(refr, transposed) > 1f);
        var corner = ObjectLodInstanceExpansion.ComposeWorldMatrix(raw, new Vector3(-417792f, 77824f, 0f));
        Assert.True(MathF.Abs(corner.M41 - refr.M41 + 16384f) < 1f && MathF.Abs(corner.M42 - refr.M42 + 16384f) < 1f);
        var homogeneous = world.Translation / raw[15];
        Assert.True(Vector3.Distance(homogeneous, refr.Translation) > 100_000f);
    }

    /// <summary>
    ///     Rule R5's draw items: a path under <c>meshes\lod\</c> is never an imposter here and takes Tree from its
    ///     <c>trees</c> segment. Near miss: <see cref="RenderableReference.IsImposterModelPath" /> calls the same path an
    ///     imposter, so building the copy through TryBuild would hide it.
    /// </summary>
    [Fact]
    public void Expansion_BuildsNonImposterReferences()
    {
        const string path = @"meshes\lod\landscape\trees\chargen\treemaplepw01or_lod_1.nif";
        var resources = ObjectLodResourceIndex.FromArchives([Archive(("x.ba2", path, 494_906_954u, "nif", 787_631_339u))]);
        var bto = ObjectLodTestFixtures.InstancedBto(8, -102, 19, (-401408f, 94208f, 0f),
        [
            new FixtureInstance(494_906_954u, ObjectLodTestFixtures.NifExtension, 787_631_339u, [],
                [Identity(1.5f), Identity(2f)])
        ], [[], [], []]);
        Assert.True(ObjectLodInstancedBlock.TryRead(bto, new ObjectLodBlockKey(8, -102, 19), Appalachia, 4096f,
            out var block, out var refusal), refusal);
        var expansion = ObjectLodInstanceExpansion.Expand(block, resources, 4096f);
        Assert.Equal(2, expansion.References.Count);
        Assert.All(expansion.References, reference =>
        {
            Assert.False(reference.IsImposter);
            Assert.False(reference.IsMarker);
            Assert.False(reference.IsInitiallyDisabled);
            Assert.Equal(0u, reference.FormId);
            Assert.Equal(0u, reference.BaseFormId);
            Assert.Equal(PlacedObjectCategory.Tree, reference.Category);
            Assert.Equal(path, reference.ModelPath);
            Assert.Equal(RenderableReference.ComputeMeshId(path), reference.MeshId);
            Assert.Equal(RenderableReference.NoBoundsFallbackRadiusFor(4096f), reference.BoundsRadius);
            Assert.Equal(reference.WorldMatrix.Translation, reference.BoundsCenter);
        });
        Assert.Equal(1.5f, expansion.References[0].WorldMatrix.M11);
        Assert.Equal(new ObjectLodExpansionSource(0, 1), expansion.Sources[1]);
        Assert.True(RenderableReference.IsImposterModelPath(path));
    }

    internal static Ba2Archive Archive(params (string Archive, string Path, uint File, string Extension, uint Directory)[] records)
    {
        var files = records.Select((record, index) => new Ba2FileRecord
        {
            Kind = Ba2HeaderType.General,
            Index = index,
            NameHash = record.File,
            Extension = record.Extension,
            DirHash = record.Directory,
            Name = record.Path
        }).ToList();
        return new Ba2Archive
        {
            Header = new Ba2Header
            {
                Version = 1,
                TypeTag = "GNRL",
                Type = Ba2HeaderType.General,
                FileCount = (uint)files.Count,
                NameTableOffset = 1,
                CompressionFormat = Ba2CompressionFormat.Zip
            },
            Files = files,
            FilePath = records.Length == 0 ? "empty.ba2" : records[0].Archive
        };
    }

    private static float[] Distinct(float start)
    {
        var values = new float[16];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = start + i * 0.25f;
        }

        return values;
    }

    private static float[] Identity(float scale)
    {
        return [1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 10f, 20f, 30f, scale];
    }

    private static void AssertClose(Matrix4x4 expected, Matrix4x4 actual, float rotation, float translation)
    {
        Assert.True(MaxRotationDifference(expected, actual) <= rotation,
            $"rotation differs by {MaxRotationDifference(expected, actual)}");
        Assert.True(Vector3.Distance(expected.Translation, actual.Translation) <= translation,
            $"translation differs by {Vector3.Distance(expected.Translation, actual.Translation)}");
        Assert.Equal(expected.M44, actual.M44);
    }

    private static float MaxRotationDifference(Matrix4x4 a, Matrix4x4 b)
    {
        float[] left = [a.M11, a.M12, a.M13, a.M21, a.M22, a.M23, a.M31, a.M32, a.M33, a.M14, a.M24, a.M34];
        float[] right = [b.M11, b.M12, b.M13, b.M21, b.M22, b.M23, b.M31, b.M32, b.M33, b.M14, b.M24, b.M34];
        return left.Zip(right, (x, y) => MathF.Abs(x - y)).Max();
    }
}
