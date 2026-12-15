using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout4.Precombined;

/// <summary>
///     Bucket-B pins of the Fallout 4 precombined readers on the Steam 1.11.240 install (FO4-PRECOMBINE design 4.2, B1
///     to B4b). Every expected value is copied from a measurement file of the design folder
///     (TestOutput/re-wave-20261029-newgen/FO4-PRECOMBINE/design/m_*.json, verify/cdx_cell_check.json, verify/VERDICT.md
///     and review/design-r3/dlc_sweep.json), measured by standard-library Python models that share no code with BMT. They
///     are the first run of BMT's own readers on these files: a difference is a finding to return, not a value to patch.
///     <para>
///         The Data folder is the directory of <see cref="RealAssetPaths.Masters.Fallout4" />; no plugin is loaded. NIF
///         entries are read from the archive the row names (never through archive discovery, so a DLC archive's copy of
///         a root-folder <c>_OC.NIF</c>, SA-13, cannot move a pin). The largest resident state is one <c>.csg</c> page
///         cache (16 MiB) and one BA2 name table.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class PrecombinedRetailTests
{
    private const string MeshesExtra = "Fallout4 - MeshesExtra.ba2";
    private const string PrecombinedFolder = @"meshes\precombined\";
    private const string NifSuffix = "_oc.nif";

    /// <summary>
    ///     The B3 pins per cell. Since FO4-PRECOMBINE2 (package 1) every instance and every segment is drawn, so the
    ///     triangles, submeshes and vertices out equal the stored totals. Sources per row: NIFs, shapes, instances and the
    ///     stored totals as before (FO4-PRECOMBINE design m_objcopy.json, m_rule.json "a", m_pins.json, m_cells.json);
    ///     the far-only triangles from FO4-PRECOMBINE2 re/lodcells_out.txt "faronly_tris" (0000E095, 0000E059, 0003B6ED)
    ///     and the old m_objcopy.json row (00084A59); levels 1 and 2 from FO4-PRECOMBINE2 verify/lodcount_out.txt
    ///     (0000E095, 0000E059, 0003B6ED; the verifier's own count) and m_pins.json "lod0_tris" and "lod1_tris"
    ///     (00084A59); the stored LOD split from m_pins.json (0000E095, 00084A59) and re/lodcells_out.txt "seg_tris" plus
    ///     "plain_tris" (0000E059, 0003B6ED: 112,740 + 214,162 = 326,902 and 258,648 + 1,875,797 = 2,134,445; no plain
    ///     shape stores LOD1 or LOD2 triangles, m_sweep.json "plain_shape_with_lod12" 0). The old far rule plus copy rule
    ///     output (a near miss) is the previous pin, m_objcopy.json.
    /// </summary>
    private static readonly Dictionary<string, CellPins> CellPinsByCell = new(StringComparer.Ordinal)
    {
        ["0000E095"] = new CellPins(138, 1_029, 3_235, 651_397, 579_105, 93_024, 321_798, 383_876,
            (321_798, 62_078, 195_229), 2_034, 498_884),
        ["00084A59"] = new CellPins(112, 1_356, 7_226, 1_645_380, 1_551_491, 397_820, 680_900, 695_035,
            (680_900, 14_135, 856_456), 3_100, 1_291_752),
        ["0000E059"] = new CellPins(135, 1_080, 3_426, 712_368, 666_203, 153_691, 326_902, 411_025,
            (326_902, 84_123, 255_178), null, 535_666),
        ["0003B6ED"] = new CellPins(440, 3_004, 8_476, 4_324_367, 3_920_059, 1_414_560, 2_134_445, 2_182_475,
            (2_134_445, 48_030, 1_737_584), null, 2_724_721)
    };

    /// <summary>The first NIF of two cells (m_cells.json "first", D9).</summary>
    private static readonly Dictionary<string, FirstNifPins> FirstNifByCell = new(StringComparer.Ordinal)
    {
        ["0000E095"] = new FirstNifPins(@"meshes\precombined\0000e095_00000000_oc.nif", 2, 3, 16, 4_408, 3_023,
            0xDDF19A67, 216_365_972, 210, (104, 0, 0), 15_214,
            "8d74096c7724a0392ac83fbbae643a8036e16bf3254de41fd2ff3653e945bf97",
            new Vector3(31022.572f, -13414.010f, 5752.0f)),
        ["00084A59"] = new FirstNifPins(@"meshes\precombined\00084a59_000f8e5b_oc.nif", 3, 4, 8, 3_843, 2_571,
            0xDDF19A67, 224_164_480, 26, (18, 0, 0), 16_366,
            "205458980eaf6dcdf8006e98cb5289c21ddbbf94d2c348fc3d5d6470c41841b1",
            new Vector3(3720.128f, -543.9998f, -542.0f))
    };

    /// <summary>
    ///     B1 (D2, F4, D12; m_desc.json and m_crc.json): each of the six <c>* - Geometry.csg</c> opens with its record
    ///     count, page count and logical length; the last page inflates to the rest; its stem hashes to the stored file
    ///     hash; and its last record, found through the file's own raw index, reads and ends exactly at the logical length.
    ///     Near miss: the zlib CRC-32 (complemented) of each lowercased stem matches no stored hash.
    /// </summary>
    [Theory]
    [InlineData("Fallout4 - Geometry.csg", 32_370, 6_841, 448_313_134L, 46_894, 0xDDF19A67u)]
    [InlineData("DLCCoast - Geometry.csg", 14_247, 2_733, 179_094_396L, 50_044, 0x2088054Du)]
    [InlineData("DLCNukaWorld - Geometry.csg", 14_988, 2_821, 184_849_794L, 38_274, 0xE81B308Eu)]
    [InlineData("DLCRobot - Geometry.csg", 5_290, 866, 56_689_086L, 446, 0x3A1B90B8u)]
    [InlineData("DLCworkshop01 - Geometry.csg", 18, 1, 22_872L, 22_872, 0x8E566007u)]
    [InlineData("DLCworkshop03 - Geometry.csg", 2_956, 589, 38_558_674L, 23_506, 0x626DFE98u)]
    public void GeometryFiles_Census(string fileName, int records, int pages, long logicalBytes, int lastPage,
        uint stemHash)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RequireFile(RequireDataDirectory(), fileName);

        Assert.Equal(stemHash, CombinedSharedGeometrySet.StemHash(fileName));
        uint[] storedHashes = [0xDDF19A67, 0x2088054D, 0xE81B308E, 0x3A1B90B8, 0x8E566007, 0x626DFE98];
        var zlibCrc = BosClumpFile.Crc32(Encoding.ASCII.GetBytes(
            Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant()));
        Assert.DoesNotContain(zlibCrc, storedHashes);

        var index = ReadCsgIndex(path);
        Assert.Equal(records, index.Records);
        Assert.Equal(pages, index.Pages);

        using var file = CombinedSharedGeometryFile.Open(path);
        Assert.Equal(records, file.RecordCount);
        Assert.Equal(pages, file.PageCount);
        Assert.Equal(logicalBytes, file.LogicalLength);
        Assert.Equal((long)lastPage, file.LogicalLength - (long)CombinedSharedGeometryFile.PageSize * (pages - 1));

        var last = index.Entries[^1];
        using var buffer = new CombinedRecordBuffer();
        Assert.True(file.TryReadRecord(last.Offset, buffer, out var record));
        Assert.Equal(last.VertexDesc, record.VertexDesc);
        Assert.Equal((int)last.VertexCount, record.VertexCount);
        Assert.Equal((int)last.IndexCount, record.IndexCount);
        Assert.Equal(logicalBytes, last.Offset + (long)record.Bytes.Count);
        // An offset one byte into the last record names no record (Demand's exact-offset search).
        Assert.False(file.TryReadRecord(last.Offset + 1, buffer, out _));
    }

    /// <summary>
    ///     B2 (F5; verify/VERDICT.md, verify/cdx_cell_check.json, m_cdxswap.json): Fallout4.cdx holds 1,460,027 entries
    ///     with F5's per-type counts (read from the raw file, independently of the reader); 0000E095 Financial22Ext under
    ///     ExteriorKey(0x3C, 7, -4) and 00084A59 under InteriorKey hold the verifier's entries, and every type-6 entry's
    ///     directory is the cell itself. Near miss (PF-11, D30): the swapped key ExteriorKey(0x3C, -4, 7) holds 283 entries
    ///     whose type-6 directory is another cell, 0000DF1E. InteriorKey(0x0000E095) holds none (an exterior cell has no
    ///     interior key; alone it could not fail on a wrong exterior formula).
    /// </summary>
    [Fact]
    public void Cdx_CellConsistency()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RequireFile(RequireDataDirectory(), "Fallout4.cdx");

        // F5's per-type counts (VERDICT.md: 633,536 / 177,502 / 1,758 / 329,067 / 193,193 / 120,387 type 6 /
        // 4,519 type 7 / 65 type 8), over the raw (High, Low) pairs: the type is the low seven bits of High; bit 7 marks an interior.
        var raw = File.ReadAllBytes(path);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(4));
        Assert.Equal(1_460_027u, count);
        Assert.Equal(8L + 16L * count, raw.LongLength);
        var perType = new long[256];
        for (var i = 0; i < count; i++)
        {
            perType[raw[8 + 16 * i] & 0x7F]++;
        }

        Assert.Equal([633_536L, 177_502, 1_758, 329_067, 193_193, 0, 120_387, 4_519, 65], perType[..9]);
        Assert.Equal(0L, perType[9..].Sum());

        var index = CombinedCellGeometryIndex.Open(path);
        Assert.Equal(1_460_027, index.Count);

        var exterior = CombinedCellGeometryIndex.ExteriorKey(0x3C, 7, -4);
        Assert.Equal(0x0000003C007FFC00ul, exterior);
        AssertCellEntries(index, exterior, [1_061, 218, 4, 367, 227, 0, 138, 1, 0], 0x0000E095);

        var interior = CombinedCellGeometryIndex.InteriorKey(0x00084A59);
        Assert.Equal(0x00084A5900000080ul, interior);
        AssertCellEntries(index, interior, [795, 111, 1, 205, 130, 0, 112, 1, 0], 0x00084A59);

        // Near miss: x and y swapped.
        var swapped = CombinedCellGeometryIndex.ExteriorKey(0x3C, -4, 7);
        Assert.Equal(0x0000003CFFC00700ul, swapped);
        AssertCellEntries(index, swapped, [123, 32, 0, 61, 33, 0, 33, 1, 0], 0x0000DF1E);

        Assert.Equal(0, CountEntries(index, CombinedCellGeometryIndex.InteriorKey(0x0000E095)));
    }

    /// <summary>
    ///     B3 (D8, D9, D27; m_objcopy.json, m_rule.json, m_pins.json, m_cells.json). Each cell's <c>_OC.NIF</c> entries of
    ///     Fallout4 - MeshesExtra.ba2 go through <see cref="NifGeometryExtractor.Extract" /> with a
    ///     <see cref="PrecombinedModelGeometry" /> at origin zero and no texture resolver (D19: no shape of these cells
    ///     carries a refraction flag, the one material-dependent skip). The stored figures come from the typed view of
    ///     the packed extras; the output figures from the extractor's submeshes and the model's counters; the levels from
    ///     each shape block's own Num Triangles and LOD sizes by Fallout4.exe's rule (FO4-PRECOMBINE2, Read in 1.10.155:
    ///     level L of a BSMeshLODTriShape draws its first sizes[0] + ... + sizes[L - 1] triangles, a BSTriShape all of
    ///     them), as the verifier's lodcount.py counts them.
    ///     <para>
    ///         Every instance and every segment is drawn (level 3, the nearest): triangles out = the stored totals,
    ///         one submesh per shape, vertices out = the stored vertices. Near misses, each a literal: the old far rule
    ///         (R9b) plus the exact-copy rule drew 498,884 / 1,291,752 / 535,666 / 2,724,721 triangles; "level 1 is the
    ///         finest" draws the level 1 pin; "each level draws only its own range" draws LOD2 alone at level 3,
    ///         195,229 / 856,456 / 255,178 / 1,737,584.
    ///     </para>
    /// </summary>
    [Theory]
    [InlineData("0000E095")]
    [InlineData("00084A59")]
    [InlineData("0000E059")]
    [InlineData("0003B6ED")]
    public void Cells_PrecombinedDecode(string cell)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RequireDataDirectory();
        var extraPath = RequireFile(data, MeshesExtra);
        var geometryPath = RequireFile(data, "Fallout4 - Geometry.csg");
        var pins = CellPinsByCell[cell];
        var cellId = uint.Parse(cell, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var prefix = PrecombinedFolder + cellId.ToString("x8", CultureInfo.InvariantCulture) + "_";
        var token = TestContext.Current.CancellationToken;

        using var geometry = CombinedSharedGeometrySet.ForDirectories([data]);
        Assert.NotNull(geometry);
        using var archive = ArchiveReader.Open(extraPath);
        var names = archive.EnumerateFilePaths()
            .Select(NormalizeEntry)
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal) &&
                           name.EndsWith(NifSuffix, StringComparison.Ordinal) &&
                           name.IndexOf('\\', PrecombinedFolder.Length) < 0)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(pins.Nifs, names.Count);

        var tally = new CellTally();
        foreach (var name in names)
        {
            token.ThrowIfCancellationRequested();
            var bytes = Assert.IsType<byte[]>(archive.ReadFile(name));
            var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
            var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), nif, bytes);
            var extras = DecodeExtras(decoder, nif);
            tally.AddStored(extras.Values);
            tally.AddLevels(bytes, nif);

            var model = new PrecombinedModelGeometry(geometry, bytes, nif, Vector3.Zero);
            var rendered = NifGeometryExtractor.Extract(bytes, nif, precombinedGeometry: model);
            tally.AddRendered(model, rendered);

            if (FirstNifByCell.TryGetValue(cell, out var first) &&
                string.Equals(first.Name, name, StringComparison.Ordinal))
            {
                AssertFirstNif(first, decoder, extras, rendered, geometry, ReadCsgIndex(geometryPath));
                tally.FirstNifChecked = true;
            }
        }

        Assert.Equal(FirstNifByCell.ContainsKey(cell), tally.FirstNifChecked);
        Assert.Equal(0, tally.RefusedShapes);
        Assert.Equal(0, tally.MissingRecords);
        Assert.Equal(pins.Shapes, tally.Shapes);
        Assert.Equal(pins.Shapes, tally.TypedShapes);
        Assert.Equal(pins.Instances, tally.Instances);
        Assert.Equal(pins.StoredVertices, tally.StoredVertices);
        Assert.Equal(pins.StoredTriangles, tally.StoredTriangles);
        Assert.Equal(pins.FarOnlyTriangles, tally.FarOnlyTriangles);
        Assert.Equal(pins.StoredLodSplit, (tally.StoredLod[0], tally.StoredLod[1], tally.StoredLod[2]));

        // Every instance and every segment is drawn: the stored totals come out, one submesh a shape.
        Assert.Equal(pins.Shapes, tally.Submeshes);
        Assert.Equal(0, tally.Shapes - tally.RefusedShapes - tally.Submeshes);
        Assert.Equal(pins.StoredVertices, tally.VerticesOut);
        Assert.Equal(pins.StoredTriangles, tally.TrianglesOut);

        // The game's levels from the shape blocks: level 3 is everything, the sizes sum to Num Triangles.
        Assert.Equal(0, tally.LodSumMismatches);
        Assert.Equal(pins.Level1Triangles, tally.Levels[0]);
        Assert.Equal(pins.Level2Triangles, tally.Levels[1]);
        Assert.Equal(pins.StoredTriangles, tally.Levels[2]);
        Assert.Equal(pins.Level1Triangles, pins.StoredLodSplit.Lod0);
        Assert.Equal(pins.Level2Triangles, pins.StoredLodSplit.Lod0 + pins.StoredLodSplit.Lod1);

        // Near misses: the old far and copy rules; "level 1 is the finest"; "each level draws only its own range".
        Assert.NotEqual(pins.OldRulesTrianglesOut, tally.TrianglesOut);
        Assert.NotEqual(pins.Level1Triangles, tally.TrianglesOut);
        Assert.NotEqual(pins.StoredLodSplit.Lod2, tally.TrianglesOut);

        if (pins.Objects is { } objects)
        {
            Assert.Equal(objects, tally.Objects);
        }
    }

    /// <summary>
    ///     B4 (D1, D3, D10, D22; m_sweep.json, m_sweep2.json, m_twin_all.json): every <c>_OC.NIF</c> of
    ///     Fallout4 - MeshesExtra.ba2, one entry at a time, through BMT's strict nif.xml decoder. Every shape is a
    ///     BSTriShape or BSMeshLODTriShape with Data Size 0 that lists exactly one packed extra consumed exactly; its own
    ///     rotation is the identity and its scale 1; Num Vertices and Num Triangles equal the extra's totals; every
    ///     BSMeshLODTriShape tail equals the instance-weighted sums. Near miss: the sums without the instance count match 0
    ///     of the 99,335 tails whose shape has an object with more than one instance. The far-only objects and their
    ///     instances stay as data facts (the finest step, drawn at level 3, FO4-PRECOMBINE2); with every instance drawn
    ///     no shape is left without a triangle.
    ///     <para>
    ///         Run time (N-6): the Python sweep took 6 to 9 s with a hand parser; the strict schema walker decodes 721,444
    ///         shape blocks and as many extras field by field, so minutes are expected (Inferred, not measured). The test
    ///         prints its elapsed time and the count reached; no gate depends on it.
    ///     </para>
    /// </summary>
    [Fact]
    public void MeshesExtra_Layout()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RequireFile(RequireDataDirectory(), MeshesExtra);
        var census = RunLayoutCensus(path);

        Assert.Null(census.FirstFailure);
        Assert.Equal(120_387, census.Nifs);
        Assert.Equal(120_387, census.Bs130);
        Assert.Equal(721_444, census.Shapes);
        Assert.Equal(366_160, census.PlainShapes);
        Assert.Equal(355_284, census.LodShapes);
        Assert.Equal(721_444, census.ExtraBlocks);
        Assert.Equal(721_444, census.ExtrasConsumedExactly);
        Assert.Equal(721_444, census.DataSizeZero);
        Assert.Equal(721_444, census.OneListedExtra);
        Assert.Equal(721_444, census.RotationIdentity);
        Assert.Equal(721_444, census.ScaleOne);
        Assert.Equal(721_444, census.VerticesEqualTotal);
        Assert.Equal(721_444, census.TrianglesEqualTotal);
        Assert.Equal(1_214_926L, census.Objects);
        Assert.Equal(2_000_800L, census.Instances);
        Assert.Equal(727_464_786L, census.TotalVertices);
        Assert.Equal(694_076_565L, census.TotalTriangles);
        Assert.Equal(65_533, census.LargestShapeVertices);
        Assert.Equal(355_284, census.TailsEqualWithInstances);
        Assert.Equal(255_949, census.TailsEqualWithoutInstances);
        Assert.Equal(99_335, census.TailsWithMultiInstanceObject);
        Assert.Equal(0, census.TailsEqualWithoutInstancesWhereMultiInstance);
        Assert.Equal(0, census.PlainFarOnlyObjects);
        Assert.Equal(169_989, census.FarOnlyObjects);
        Assert.Equal(289_278L, census.FarOnlyInstances);

        // Every instance is drawn, so no shape is left without a triangle (m_sweep.json "obj_empty" 0). Near miss: R9b
        // left 60,470 shapes without a triangle.
        Assert.Equal(0, census.ShapesWithoutTriangle);
    }

    /// <summary>
    ///     B4b (RM1, PF-07; review/design-r3/dlc_sweep.json, the facts reviewer's sweep with the designer's parser): the
    ///     same checks over the <c>_OC.NIF</c> of each DLC <c>* - Main.ba2</c>, so a DLC or a patch cannot turn into refused
    ///     shapes unseen. Near miss: the sums without M match no tail whose shape has an object with M &gt; 1.
    /// </summary>
    [Theory]
    [InlineData("DLCCoast - Main.ba2", 28_983, 171_244, 79_585, 91_659, 24_441, 270_398L, 431_597L, 165_656_602L,
        165_582_637L)]
    [InlineData("DLCNukaWorld - Main.ba2", 23_043, 147_112, 79_111, 68_001, 18_277, 222_613L, 347_044L,
        124_042_085L, 123_996_833L)]
    [InlineData("DLCRobot - Main.ba2", 2_554, 21_697, 14_730, 6_967, 2_144, 35_967L, 72_459L, 19_459_213L,
        18_149_678L)]
    [InlineData("DLCworkshop01 - Main.ba2", 27, 98, 98, 0, 0, 132L, 220L, 9_110L, 7_096L)]
    [InlineData("DLCworkshop03 - Main.ba2", 1_575, 7_116, 5_257, 1_859, 451, 11_127L, 15_338L, 5_559_708L,
        5_358_332L)]
    public void DlcArchives_Layout(string archiveName, int nifs, int shapes, int plainShapes, int lodShapes,
        int multiInstanceTails, long objects, long instances, long totalVertices, long totalTriangles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RequireFile(RequireDataDirectory(), archiveName);
        var census = RunLayoutCensus(path);

        Assert.Null(census.FirstFailure);
        Assert.Equal(nifs, census.Nifs);
        Assert.Equal(nifs, census.Bs130);
        Assert.Equal(shapes, census.Shapes);
        Assert.Equal(plainShapes, census.PlainShapes);
        Assert.Equal(lodShapes, census.LodShapes);
        Assert.Equal(shapes, census.ExtraBlocks);
        Assert.Equal(shapes, census.ExtrasConsumedExactly);
        Assert.Equal(shapes, census.DataSizeZero);
        Assert.Equal(shapes, census.OneListedExtra);
        Assert.Equal(shapes, census.RotationIdentity);
        Assert.Equal(shapes, census.ScaleOne);
        Assert.Equal(shapes, census.VerticesEqualTotal);
        Assert.Equal(shapes, census.TrianglesEqualTotal);
        Assert.Equal(objects, census.Objects);
        Assert.Equal(instances, census.Instances);
        Assert.Equal(totalVertices, census.TotalVertices);
        Assert.Equal(totalTriangles, census.TotalTriangles);
        Assert.InRange(census.LargestShapeVertices, 1, 65_535);
        Assert.Equal(lodShapes, census.TailsEqualWithInstances);
        Assert.Equal(multiInstanceTails, census.TailsWithMultiInstanceObject);
        Assert.Equal(lodShapes - multiInstanceTails, census.TailsEqualWithoutInstances);
        Assert.Equal(0, census.TailsEqualWithoutInstancesWhereMultiInstance);
        Assert.Equal(0, census.PlainFarOnlyObjects);
    }

    private static void AssertFirstNif(FirstNifPins pins, NifBlockDecoder decoder,
        IReadOnlyDictionary<int, PackedCombinedGeometryExtra> extras, NifRenderableModel? rendered,
        CombinedSharedGeometrySet geometry, CsgIndex fallout4Index)
    {
        var shape = decoder.Decode(pins.ShapeBlock, NifDecodeMode.Strict);
        Assert.True(shape.IsComplete);
        Assert.Equal([pins.ExtraBlock], ListedExtras(shape.Root, extras));
        var extra = extras[pins.ExtraBlock];
        Assert.Equal(pins.Objects, extra.Objects.Count);
        Assert.Equal(pins.TotalVertices, extra.TotalVertices);
        Assert.Equal(pins.TotalTriangles, extra.TotalPrimitives);

        var item = extra.Objects[0];
        Assert.Equal(pins.FileHash, item.FileHash);
        Assert.Equal(pins.Offset, item.Offset);
        Assert.Equal(pins.Vertices, item.Vertices);
        Assert.Equal(pins.Primitives, (item.Primitives[0], item.Primitives[1], item.Primitives[2]));

        // The record's index in Fallout4 - Geometry.csg, from the file's raw index (an exact-offset search).
        var recordIndex = Array.FindIndex(fallout4Index.Entries, entry => entry.Offset == item.Offset);
        Assert.Equal(pins.RecordIndex, recordIndex);
        using var buffer = new CombinedRecordBuffer();
        Assert.True(geometry.TryGetRecord(item.FileHash, item.Offset, buffer, out var record));
        Assert.Equal(pins.RecordSha256, Convert.ToHexStringLower(SHA256.HashData(record.Bytes)));

        // Vertex 0 of instance 0 of object 0 is the first vertex of the shape's submesh (origin zero, parents identity).
        Assert.NotNull(rendered);
        var submesh = Assert.Single(rendered.Submeshes, sub => sub.SourceBlockIndex == pins.ShapeBlock);
        var vertex = new Vector3(submesh.Positions[0], submesh.Positions[1], submesh.Positions[2]);
        Assert.InRange(Vector3.Distance(pins.FirstVertex, vertex), 0f, 1e-3f);

        // Near miss (F3): adding the stored shape translation moves the vertex by (30533.42, -14268.10, 5880.0) in
        // 0000E095; the stored translation never places a vertex.
        var translation = ReadVector3(shape.Root, "Translation");
        Assert.True(translation.Length() > 1f);
        Assert.True(Vector3.Distance(pins.FirstVertex, vertex + translation) > 1e-3f);
    }

    private static void AssertCellEntries(CombinedCellGeometryIndex index, ulong key, int[] perType, uint cell)
    {
        for (var type = 0; type < perType.Length; type++)
        {
            Assert.Equal(perType[type], index.GetEntries(key, (CombinedCellGeometryEntryType)type).Count);
        }

        var meshKeys = index.GetEntries(key, CombinedCellGeometryEntryType.MeshKey);
        Assert.NotEmpty(meshKeys);
        Assert.All(meshKeys, entry => Assert.Equal(cell, entry.Directory));
    }

    private static int CountEntries(CombinedCellGeometryIndex index, ulong key)
    {
        var total = 0;
        for (var type = 0; type <= (int)CombinedCellGeometryEntryType.Other; type++)
        {
            total += index.GetEntries(key, (CombinedCellGeometryEntryType)type).Count;
        }

        return total;
    }

    private static LayoutCensus RunLayoutCensus(string archivePath)
    {
        var clock = Stopwatch.StartNew();
        var census = new LayoutCensus();
        using var archive = ArchiveReader.Open(archivePath);
        var names = archive.EnumerateFilePaths()
            .Where(path => NormalizeEntry(path).StartsWith(PrecombinedFolder, StringComparison.Ordinal) &&
                           NormalizeEntry(path).EndsWith(NifSuffix, StringComparison.Ordinal))
            .ToList();
        var token = TestContext.Current.CancellationToken;
        foreach (var name in names)
        {
            token.ThrowIfCancellationRequested();
            census.Add(name, Assert.IsType<byte[]>(archive.ReadFile(name)));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{Path.GetFileName(archivePath)}: {census.Nifs} NIFs, {census.Shapes} shapes in {clock.Elapsed.TotalSeconds:F1} s"));
        return census;
    }

    private static Dictionary<int, PackedCombinedGeometryExtra> DecodeExtras(NifBlockDecoder decoder, NifInfo nif)
    {
        var extras = new Dictionary<int, PackedCombinedGeometryExtra>();
        for (var i = 0; i < nif.Blocks.Count; i++)
        {
            if (!string.Equals(nif.Blocks[i].TypeName, PackedCombinedGeometryExtra.BlockType, StringComparison.Ordinal))
            {
                continue;
            }

            var block = decoder.Decode(i, NifDecodeMode.Strict);
            Assert.True(PackedCombinedGeometryExtra.TryRead(block, out var extra, out var refusal), refusal);
            extras.Add(i, extra);
        }

        return extras;
    }

    private static List<int> ListedExtras(NifStructValue shape,
        IReadOnlyDictionary<int, PackedCombinedGeometryExtra> extras)
    {
        var listed = new List<int>(1);
        if (shape.TryGet("Extra Data List", out var list) && list is NifArrayValue references)
        {
            foreach (var item in references.Items)
            {
                if (item is NifRefValue { IsNone: false } reference && extras.ContainsKey(reference.Index))
                {
                    listed.Add(reference.Index);
                }
            }
        }

        return listed;
    }

    private static Vector3 ReadVector3(NifStructValue owner, string field)
    {
        var vector = owner.Get<NifStructValue>(field);
        return new Vector3(vector.Get<NifFloatValue>("x").Value, vector.Get<NifFloatValue>("y").Value,
            vector.Get<NifFloatValue>("z").Value);
    }

    private static uint ReadUInt32(NifStructValue owner, string field)
    {
        return (uint)owner.Get<NifIntegerValue>(field).RawBits;
    }

    private static CsgIndex ReadCsgIndex(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[12];
        stream.ReadExactly(header);
        var records = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var pages = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        stream.Position = 12L + 8L * pages;
        var raw = new byte[20 * records];
        stream.ReadExactly(raw);
        var entries = new CsgIndexEntry[records];
        for (var i = 0; i < records; i++)
        {
            var at = raw.AsSpan(20 * i, 20);
            entries[i] = new CsgIndexEntry(BinaryPrimitives.ReadUInt32LittleEndian(at),
                BinaryPrimitives.ReadUInt64LittleEndian(at[4..]), BinaryPrimitives.ReadUInt32LittleEndian(at[12..]),
                BinaryPrimitives.ReadUInt32LittleEndian(at[16..]));
        }

        return new CsgIndex(records, pages, entries);
    }

    private static string NormalizeEntry(string path)
    {
        return path.Replace('/', '\\').ToLowerInvariant();
    }

    private static string RequireDataDirectory()
    {
        var master = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(master is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var directory = Path.GetDirectoryName(master);
        Assert.SkipUnless(directory is not null && Directory.Exists(directory),
            RealAssetPaths.SkipMessage("The Fallout 4 Data folder"));
        return directory;
    }

    private static string RequireFile(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(fileName));
        return path;
    }

    private sealed record CellPins(
        int Nifs,
        int Shapes,
        long Instances,
        long StoredVertices,
        long StoredTriangles,
        long FarOnlyTriangles,
        long Level1Triangles,
        long Level2Triangles,
        (long Lod0, long Lod1, long Lod2) StoredLodSplit,
        int? Objects,
        long OldRulesTrianglesOut);

    private sealed record FirstNifPins(
        string Name,
        int ShapeBlock,
        int ExtraBlock,
        int Objects,
        uint TotalVertices,
        uint TotalTriangles,
        uint FileHash,
        uint Offset,
        int Vertices,
        (int, int, int) Primitives,
        int RecordIndex,
        string RecordSha256,
        Vector3 FirstVertex);

    private sealed record CsgIndex(int Records, int Pages, CsgIndexEntry[] Entries);

    private readonly record struct CsgIndexEntry(uint Offset, ulong VertexDesc, uint VertexCount, uint IndexCount);

    /// <summary>B3's running totals over one cell's NIFs.</summary>
    private sealed class CellTally
    {
        public bool FirstNifChecked { get; set; }
        public int TypedShapes { get; private set; }
        public int Objects { get; private set; }
        public long Instances { get; private set; }
        public long StoredVertices { get; private set; }
        public long StoredTriangles { get; private set; }
        public long[] StoredLod { get; } = new long[3];
        public long[] Levels { get; } = new long[3];
        public int LodSumMismatches { get; private set; }
        public long FarOnlyTriangles { get; private set; }
        public int Shapes { get; private set; }
        public int RefusedShapes { get; private set; }
        public int MissingRecords { get; private set; }
        public int Submeshes { get; private set; }
        public long VerticesOut { get; private set; }
        public long TrianglesOut { get; private set; }

        /// <summary>The stored figures of one NIF, from the typed view of its packed extras.</summary>
        public void AddStored(IEnumerable<PackedCombinedGeometryExtra> extras)
        {
            foreach (var extra in extras)
            {
                TypedShapes++;
                StoredVertices += extra.TotalVertices;
                StoredTriangles += extra.TotalPrimitives;
                foreach (var item in extra.Objects)
                {
                    Objects++;
                    long count = item.Instances.Length;
                    Instances += count;
                    for (var k = 0; k < 3; k++)
                    {
                        StoredLod[k] += item.Primitives[k] * count;
                    }

                    // A far-only object (LOD2 triangles only) is the finest step, drawn at level 3.
                    if (item.Primitives[0] == 0 && item.Primitives[1] == 0 && item.Primitives[2] > 0)
                    {
                        FarOnlyTriangles += item.Primitives[2] * count;
                    }
                }
            }
        }

        /// <summary>
        ///     The game's level 1, 2 and 3 triangle counts of one NIF, from each shape block's own Num Triangles and, for a
        ///     BSMeshLODTriShape, the three sizes in its last 12 bytes: level L draws sizes[0] + ... + sizes[L - 1]; a
        ///     BSTriShape draws all its triangles at every level.
        /// </summary>
        public void AddLevels(byte[] bytes, NifInfo nif)
        {
            foreach (var block in nif.Blocks)
            {
                var isLod = string.Equals(block.TypeName, "BSMeshLODTriShape", StringComparison.Ordinal);
                if (!isLod && !string.Equals(block.TypeName, "BSTriShape", StringComparison.Ordinal))
                {
                    continue;
                }

                var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(bytes, block, nif.BsVersion,
                    nif.BinaryVersion, false);
                Assert.NotNull(header);
                long triangles = header.Value.NumTriangles;
                if (!isLod)
                {
                    Levels[0] += triangles;
                    Levels[1] += triangles;
                    Levels[2] += triangles;
                    continue;
                }

                var sizes = bytes.AsSpan(block.DataOffset + block.Size - 12, 12);
                long lod0 = BinaryPrimitives.ReadUInt32LittleEndian(sizes);
                long lod1 = BinaryPrimitives.ReadUInt32LittleEndian(sizes[4..]);
                long lod2 = BinaryPrimitives.ReadUInt32LittleEndian(sizes[8..]);
                if (lod0 + lod1 + lod2 != triangles)
                {
                    LodSumMismatches++;
                }

                Levels[0] += lod0;
                Levels[1] += lod0 + lod1;
                Levels[2] += lod0 + lod1 + lod2;
            }
        }

        public void AddRendered(PrecombinedModelGeometry model, NifRenderableModel? rendered)
        {
            Shapes += model.Shapes;
            RefusedShapes += model.RefusedShapes;
            MissingRecords += model.MissingRecords;
            if (rendered is null)
            {
                return;
            }

            foreach (var submesh in rendered.Submeshes)
            {
                Submeshes++;
                VerticesOut += submesh.Positions.Length / 3;
                TrianglesOut += submesh.Triangles.Length / 3;
            }
        }
    }

    /// <summary>B4's and B4b's census of one archive's <c>_OC.NIF</c> entries, through the strict decoder.</summary>
    private sealed class LayoutCensus
    {
        public string? FirstFailure { get; private set; }
        public int Nifs { get; private set; }
        public int Bs130 { get; private set; }
        public int Shapes { get; private set; }
        public int PlainShapes { get; private set; }
        public int LodShapes { get; private set; }
        public int ExtraBlocks { get; private set; }
        public int ExtrasConsumedExactly { get; private set; }
        public int DataSizeZero { get; private set; }
        public int OneListedExtra { get; private set; }
        public int RotationIdentity { get; private set; }
        public int ScaleOne { get; private set; }
        public int VerticesEqualTotal { get; private set; }
        public int TrianglesEqualTotal { get; private set; }
        public long Objects { get; private set; }
        public long Instances { get; private set; }
        public long TotalVertices { get; private set; }
        public long TotalTriangles { get; private set; }
        public int LargestShapeVertices { get; private set; }
        public int TailsEqualWithInstances { get; private set; }
        public int TailsEqualWithoutInstances { get; private set; }
        public int TailsWithMultiInstanceObject { get; private set; }
        public int TailsEqualWithoutInstancesWhereMultiInstance { get; private set; }
        public int PlainFarOnlyObjects { get; private set; }
        public int FarOnlyObjects { get; private set; }
        public long FarOnlyInstances { get; private set; }
        public int ShapesWithoutTriangle { get; private set; }

        public void Add(string name, byte[] data)
        {
            Nifs++;
            try
            {
                var nif = NifParser.Parse(data) ?? throw new InvalidDataException("the NIF header does not parse");
                if (nif.BsVersion == 130)
                {
                    Bs130++;
                }

                var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), nif, data);
                var extras = new Dictionary<int, PackedCombinedGeometryExtra>();
                for (var i = 0; i < nif.Blocks.Count; i++)
                {
                    if (!string.Equals(nif.Blocks[i].TypeName, PackedCombinedGeometryExtra.BlockType,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }

                    ExtraBlocks++;
                    var block = decoder.Decode(i, NifDecodeMode.Strict);
                    if (!PackedCombinedGeometryExtra.TryRead(block, out var extra, out var refusal))
                    {
                        throw new InvalidDataException(refusal);
                    }

                    ExtrasConsumedExactly++;
                    extras.Add(i, extra);
                }

                for (var i = 0; i < nif.Blocks.Count; i++)
                {
                    var type = nif.Blocks[i].TypeName;
                    var isLod = string.Equals(type, "BSMeshLODTriShape", StringComparison.Ordinal);
                    if (!isLod && !string.Equals(type, "BSTriShape", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    AddShape(decoder.Decode(i, NifDecodeMode.Strict), isLod, extras);
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or KeyNotFoundException or
                                                  InvalidCastException or NotSupportedException)
            {
                FirstFailure ??= name + ": " + exception.Message;
            }
        }

        private void AddShape(NifDecodedBlock block, bool isLod,
            IReadOnlyDictionary<int, PackedCombinedGeometryExtra> extras)
        {
            Shapes++;
            if (isLod)
            {
                LodShapes++;
            }
            else
            {
                PlainShapes++;
            }

            if (!block.IsComplete)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"shape block {block.Index} consumed {block.ConsumedBytes} of {block.Size} bytes"));
            }

            var shape = block.Root;
            if (ReadUInt32(shape, "Data Size") == 0)
            {
                DataSizeZero++;
            }

            var rotation = shape.Get<NifStructValue>("Rotation").Fields;
            if (rotation.Count == 9 &&
                Enumerable.Range(0, 9).All(i => ((NifFloatValue)rotation[i].Value).Value == (i % 4 == 0 ? 1f : 0f)))
            {
                RotationIdentity++;
            }

            if (shape.Get<NifFloatValue>("Scale").Value == 1f)
            {
                ScaleOne++;
            }

            var listed = ListedExtras(shape, extras);
            if (listed.Count != 1)
            {
                return;
            }

            OneListedExtra++;
            var extra = extras[listed[0]];
            var vertices = ReadUInt32(shape, "Num Vertices");
            LargestShapeVertices = Math.Max(LargestShapeVertices, (int)vertices);
            if (vertices == extra.TotalVertices)
            {
                VerticesEqualTotal++;
            }

            if (ReadUInt32(shape, "Num Triangles") == extra.TotalPrimitives)
            {
                TrianglesEqualTotal++;
            }

            TotalVertices += extra.TotalVertices;
            TotalTriangles += extra.TotalPrimitives;
            var weighted = new long[3];
            var unweighted = new long[3];
            var multiInstance = false;
            long drawnTriangles = 0;
            foreach (var item in extra.Objects)
            {
                Objects++;
                long count = item.Instances.Length;
                Instances += count;
                multiInstance |= count > 1;
                for (var k = 0; k < 3; k++)
                {
                    weighted[k] += item.Primitives[k] * count;
                    unweighted[k] += item.Primitives[k];
                }

                // Every instance of every object is drawn (FO4-PRECOMBINE2).
                drawnTriangles += item.TotalPrimitives * count;
                if (item.Primitives[0] != 0 || item.Primitives[1] != 0 || item.Primitives[2] == 0)
                {
                    continue;
                }

                // A far-only object: LOD2 triangles only (the finest step).
                if (!isLod)
                {
                    PlainFarOnlyObjects++;
                }

                FarOnlyObjects++;
                FarOnlyInstances += count;
            }

            if (drawnTriangles == 0)
            {
                ShapesWithoutTriangle++;
            }

            if (!isLod)
            {
                return;
            }

            long[] tail =
            [
                ReadUInt32(shape, "LOD0 Size"), ReadUInt32(shape, "LOD1 Size"), ReadUInt32(shape, "LOD2 Size")
            ];
            if (tail.SequenceEqual(weighted))
            {
                TailsEqualWithInstances++;
            }

            var withoutInstances = tail.SequenceEqual(unweighted);
            if (withoutInstances)
            {
                TailsEqualWithoutInstances++;
            }

            if (multiInstance)
            {
                TailsWithMultiInstanceObject++;
                if (withoutInstances)
                {
                    TailsEqualWithoutInstancesWhereMultiInstance++;
                }
            }
        }
    }
}
