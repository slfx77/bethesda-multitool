using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     Bucket-B pins of FO4-MESHLOD (FO4-PRECOMBINE2 design 6.2): a BSMeshLODTriShape draws Fallout4.exe's level 3, the
///     first size[0] + size[1] + size[2] stored triangles (Read, 1.10.155), with no copy rule and no far-shape drop. Every
///     literal below is the design's measurement over the installed <c>Fallout4 - Meshes.ba2</c>, read by its own
///     Python reader, never by BMT's code: d_meshlod.json (the census and the sedan, ceiling, vine and crate rows) and
///     d_rubble.json (the rubble pile and its _Foundation partner), in TestOutput/re-wave-20261029-newgen/FO4-PRECOMBINE2/
///     impl/design.
///     <para>
///         Per model, the counts are pinned twice: per shape through <see cref="NifSubmeshExtractor.ExtractBsTriShape" />
///         (the rule alone) and per submesh through <see cref="NifGeometryExtractor.Extract" /> (the model path every
///         consumer takes, where the sibling drop was). The scripts count stored shapes, so BMT's other shape rules (a
///         "_lod" name beside other shapes, the hidden flag, an unsupported refraction helper) would show as a missing
///         block in the second list; none is expected on these models.
///     </para>
///     <para>
///         Near misses, as literals: the old rules (the 2% box-copy rule and the sibling far drop) give 19,458 for the
///         sedan (block 4's (0, 0, 214) shape dropped), 24 for the ceiling panel (block 4's LOD2 copy, 8 triangles), and
///         14,887 for the rubble pile (block 24's (0, 0, 354) floor slab); level 1 as the finest gives 10,610, 24 and
///         7,461. The vine (every shape (0, 0, n), so the old rule kept it), the crate and the _Foundation model are the
///         controls the change must not move.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MeshLodRetailTests
{
    private const string Fallout4Meshes = "Fallout4 - Meshes.ba2";

    private static readonly HashSet<string> ShapeTypes = new(StringComparer.Ordinal)
    {
        "BSTriShape", "BSMeshLODTriShape", "BSSubIndexTriShape"
    };

    /// <summary>
    ///     One model's drawn triangles, per shape and per submesh, against the design's measured rows.
    /// </summary>
    /// <param name="entry">The archive entry.</param>
    /// <param name="blocksAndTriangles">Each shape with data, as (block index, triangles drawn) pairs in block order.</param>
    /// <param name="total">The model's drawn triangles (level 3, every stored step).</param>
    /// <param name="oldRules">What the old box-copy rule and sibling far drop drew.</param>
    /// <param name="regained">total - oldRules, kept exact: the triangles the change brings back.</param>
    [Theory]
    [InlineData("meshes/vehicles/automotive/sedan03_postwar.nif",
        new[] { 4, 214, 7, 5480, 10, 1570, 13, 10984, 16, 1424 }, 19_672, 19_458, 214)]
    [InlineData("meshes/architecture/buildings/metal/metalintceilinga1x1mid01.nif",
        new[] { 4, 16, 6, 2, 8, 12, 10, 2 }, 32, 24, 8)]
    [InlineData("meshes/architecture/buildings/residential/workshop_res01modernrubble02b.nif",
        new[]
        {
            4, 669, 6, 814, 8, 2853, 10, 1022, 12, 320, 14, 1464, 16, 124, 18, 6658, 20, 452, 22, 448, 24, 354, 26, 63
        }, 15_241, 14_887, 354)]
    [InlineData("meshes/architecture/buildings/residential/workshop_res01modernrubble02b_foundation.nif",
        new[] { 4, 78, 6, 36, 8, 64, 10, 60 }, 238, 238, 0)]
    [InlineData("meshes/landscape/plants/vinehanging05.nif", new[] { 1, 19 }, 19, 19, 0)]
    [InlineData("meshes/setdressing/concmuseum/woodcrate03.nif", new[] { 4, 396 }, 396, 396, 0)]
    public void Model_DrawsEveryStoredStep(string entry, int[] blocksAndTriangles, int total, int oldRules,
        int regained)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bytes = ReadEntry(RequireFallout4Archive(), entry);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var be = nif.IsBigEndian;

        var perShape = new List<int>();
        for (var i = 0; i < nif.Blocks.Count; i++)
        {
            var block = nif.Blocks[i];
            if (!ShapeTypes.Contains(block.TypeName))
            {
                continue;
            }

            var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, block, be, nif.BsVersion, nif.BinaryVersion,
                Matrix4x4.Identity);
            if (submesh is not null)
            {
                perShape.Add(i);
                perShape.Add(submesh.TriangleCount);
            }
        }

        Assert.Equal(blocksAndTriangles, perShape);

        var model = NifGeometryExtractor.Extract(bytes, nif);
        Assert.NotNull(model);
        var perSubmesh = model.Submeshes
            .OrderBy(static s => s.SourceBlockIndex)
            .SelectMany(static s => new[] { s.SourceBlockIndex, s.TriangleCount })
            .ToArray();
        Assert.Equal(blocksAndTriangles, perSubmesh);

        var drawn = model.Submeshes.Sum(static s => s.TriangleCount);
        Assert.Equal(total, drawn);
        Assert.Equal(regained, drawn - oldRules);
    }

    /// <summary>
    ///     The archive census (d_meshlod.json, "Fallout4 - Meshes.ba2"): over every .nif whose first 4,096 bytes name
    ///     BSMeshLODTriShape and whose BS version is 130 (6,189 models, the script's own filter), every BSMeshLODTriShape
    ///     with its own data (12,587 shapes) draws its whole stored list, 13,921,108 triangles in all, since every such
    ///     retail shape's sizes sum to its stored count. Near miss: the old box-copy rule dropped 41,185 of them in 69
    ///     shapes (FO4-PRECOMBINE2 survey m_copies_a.json), 13,879,923. The parse and shape-admission counts (6,189,
    ///     12,587, no refused file) are the Python reader's, assumed for BMT's parser and never measured through it;
    ///     the drawn total is therefore also checked against the sum of the admitted shapes' own Num Triangles, which
    ///     holds whatever BMT's parser admits.
    /// </summary>
    [Fact]
    public void Archive_EveryMeshLodShapeDrawsItsStoredSum()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var archive = ArchiveReader.Open(RequireFallout4Archive());

        var models = 0;
        var shapes = 0;
        long triangles = 0;
        long stored = 0;
        var unparsed = new List<string>();
        foreach (var file in archive.ListFiles())
        {
            if (!file.FullPath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var bytes = archive.Extract(file);
            if (bytes.AsSpan(0, Math.Min(4096, bytes.Length)).IndexOf("BSMeshLODTriShape"u8) < 0)
            {
                continue;
            }

            if (NifParser.Parse(bytes) is not { } nif)
            {
                unparsed.Add(file.FullPath);
                continue;
            }

            if (nif.BsVersion != 130)
            {
                continue;
            }

            models++;
            for (var i = 0; i < nif.Blocks.Count; i++)
            {
                var block = nif.Blocks[i];
                if (block.TypeName != "BSMeshLODTriShape" ||
                    NifSceneGraphBlockReader.ParseBsTriShape(bytes, block, nif.BsVersion, nif.BinaryVersion,
                        nif.IsBigEndian) is not { } info)
                {
                    continue;
                }

                shapes++;
                stored += info.NumTriangles;
                var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, block, nif.IsBigEndian, nif.BsVersion,
                    nif.BinaryVersion, Matrix4x4.Identity);
                triangles += submesh?.TriangleCount ?? 0;
            }
        }

        // The rule first, independent of how many files and shapes BMT's parser admits: every admitted shape draws its
        // whole stored list. A parser difference from the design's Python reader moves the three counts below, not
        // this identity (PACKAGE.md section 7 gives the integrator's rule for that case).
        Assert.Equal(stored, triangles);
        Assert.Empty(unparsed);
        Assert.Equal(6_189, models);
        Assert.Equal(12_587, shapes);
        Assert.Equal(13_921_108L, triangles);
        Assert.NotEqual(13_879_923L, triangles);
    }

    private static string RequireFallout4Archive()
    {
        var master = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(master is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var path = Path.Combine(Path.GetDirectoryName(master) ?? string.Empty, Fallout4Meshes);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(Fallout4Meshes));
        return path;
    }

    private static byte[] ReadEntry(string archivePath, string entry)
    {
        using var archive = ArchiveReader.Open(archivePath);
        return Assert.IsType<byte[]>(archive.ReadFile(entry));
    }
}
