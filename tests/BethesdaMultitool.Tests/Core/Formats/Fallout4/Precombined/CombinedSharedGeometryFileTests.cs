using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The Fallout 4 combined shared geometry readers (FO4-PRECOMBINE rules R1 to R4): the stem hash, the <c>.csg</c>
///     file (pages, index, refusals, page cache), the per-directory set and the <c>.cdx</c> index. Every fixture is
///     built from bytes in the test; retail values are quoted with their source.
/// </summary>
public sealed class CombinedSharedGeometryFileTests
{
    // Two retail vertex descs (design 4.1 test 2): stride (desc & 0xF) x 4 = 20 and 24 bytes.
    private const ulong DescStride20 = 0x1B00000430205UL;
    private const ulong DescStride24 = 0x3B00005430206UL;

    /// <summary>
    ///     Test 1. R1: the stem hash is <see cref="Ba2PathHash.Compute" /> (D12: Fallout4 0xDDF19A67, DLCCoast
    ///     0x2088054D). Near miss: the zlib CRC-32 of the lowercased stem gives 0x07F95308 (F4).
    /// </summary>
    [Fact]
    public void StemHash_IsBa2PathHash()
    {
        Assert.Equal(0xDDF19A67u, Ba2PathHash.Compute("Fallout4 - Geometry"));
        Assert.Equal(0x2088054Du, Ba2PathHash.Compute("DLCCoast - Geometry"));
        Assert.Equal(0xDDF19A67u, CombinedSharedGeometrySet.StemHash("Fallout4 - Geometry.csg"));
        Assert.Equal(0x2088054Du, CombinedSharedGeometrySet.StemHash(Path.Combine("Data", "DLCCoast - Geometry.csg")));

        var zlibCrc = BosClumpFile.Crc32(Encoding.ASCII.GetBytes("fallout4 - geometry"));
        Assert.Equal(0x07F95308u, zlibCrc);
        Assert.NotEqual(CombinedSharedGeometrySet.StemHash("Fallout4 - Geometry.csg"), zlibCrc);
    }

    /// <summary>
    ///     Test 2. R2: a record that spans the page boundary is assembled from both pages; the logical length is
    ///     65,536 + the last page's 100. Near misses: the bytes at the raw file offset differ, and an offset that is no
    ///     record start returns false.
    /// </summary>
    [Fact]
    public void Csg_ReadsARecordAcrossAPageBoundary()
    {
        using var temp = new TempFolder();
        var logical = Pattern(65_636, 0);
        var path = temp.Write("Test - Geometry.csg", BuildCsg(SplitPages(logical), ThreeRecords()));
        using var file = CombinedSharedGeometryFile.Open(path);

        Assert.Equal(65_636, file.LogicalLength);
        Assert.Equal(2, file.PageCount);
        Assert.Equal(3, file.RecordCount);

        // One buffer for all of them, as the shape builder reads: the longest record first, then shorter ones.
        using var buffer = new CombinedRecordBuffer();
        Assert.True(file.TryReadRecord(0, buffer, out var first));
        Assert.Equal(DescStride20, first.VertexDesc);
        Assert.Equal(10, first.VertexCount);
        Assert.Equal(6, first.IndexCount);
        Assert.Equal(logical.AsSpan(0, 212).ToArray(), first.Bytes.ToArray());

        Assert.True(file.TryReadRecord(65_500, buffer, out var spanning));
        Assert.Equal(DescStride24, spanning.VertexDesc);
        Assert.Equal(3, spanning.VertexCount);
        Assert.Equal(3, spanning.IndexCount);
        var spanningBytes = spanning.Bytes.ToArray();
        Assert.Equal(logical.AsSpan(65_500, 78).ToArray(), spanningBytes);

        Assert.True(file.TryReadRecord(65_600, buffer, out var last));
        Assert.Equal(logical.AsSpan(65_600, 26).ToArray(), last.Bytes.ToArray());
        Assert.Same(first.Bytes.Array, last.Bytes.Array);

        var raw = File.ReadAllBytes(path);
        Assert.NotEqual(raw.Skip(65_500).Take(78).ToArray(), spanningBytes);
        Assert.False(file.TryReadRecord(65_501, buffer, out _));
        Assert.False(file.TryReadRecord(65_636, buffer, out _));
    }

    /// <summary>
    ///     Test 3. R2's refusals, each with its reason: a gap between pages, bytes after the last page, a page that
    ///     inflates to 65,535, a record ending past the logical length (near misses: one ending exactly at 65,636 is
    ///     accepted; one ending at 100,000 is refused although it fits in P x 65,536), an index count of 4, unsorted
    ///     offsets, a bad Adler-32 and 'bpsg'.
    /// </summary>
    [Fact]
    public void Csg_RefusesBrokenFraming()
    {
        using var temp = new TempFolder();
        var logical = Pattern(65_636, 0);
        var pages = SplitPages(logical);

        var gap = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("gap.csg",
            BuildCsg(pages, ThreeRecords(), CsgFlaw.GapBeforeSecondPage))));
        Assert.Contains("page 1", gap.Message, StringComparison.Ordinal);
        Assert.Contains("without a gap", gap.Message, StringComparison.Ordinal);

        var trailing = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("trailing.csg",
            BuildCsg(pages, ThreeRecords(), CsgFlaw.TrailingByte))));
        Assert.Contains("page table", trailing.Message, StringComparison.Ordinal);

        // The first page is inflated on first use, so a short page is refused by the read, not by Open.
        byte[][] shortPage = [logical[..65_535], logical[65_536..]];
        using var buffer = new CombinedRecordBuffer();
        using (var shortFile = CombinedSharedGeometryFile.Open(temp.Write("short.csg",
                   BuildCsg(shortPage, [new CsgRecord(0, DescStride20, 10, 6)]))))
        {
            var shortRead = Assert.Throws<InvalidDataException>(() => shortFile.TryReadRecord(0, buffer, out _));
            Assert.Contains("page 0", shortRead.Message, StringComparison.Ordinal);
            Assert.Contains("inflates to 65535 bytes", shortRead.Message, StringComparison.Ordinal);
        }

        var pastEnd = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("past.csg",
            BuildCsg(pages, [new CsgRecord(65_611, DescStride20, 1, 3)]))));
        Assert.Contains("record index entry 0", pastEnd.Message, StringComparison.Ordinal);
        Assert.Contains("65637", pastEnd.Message, StringComparison.Ordinal);

        using (var exact = CombinedSharedGeometryFile.Open(temp.Write("exact.csg",
                   BuildCsg(pages, [new CsgRecord(65_610, DescStride20, 1, 3)]))))
        {
            Assert.True(exact.TryReadRecord(65_610, buffer, out var atEnd));
            Assert.Equal(logical.AsSpan(65_610, 26).ToArray(), atEnd.Bytes.ToArray());
        }

        var farPastEnd = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("far.csg",
            BuildCsg(pages, [new CsgRecord(99_974, DescStride20, 1, 3)]))));
        Assert.Contains("100000", farPastEnd.Message, StringComparison.Ordinal);

        var fourIndices = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("four.csg",
            BuildCsg(pages, [new CsgRecord(0, DescStride20, 1, 4)]))));
        Assert.Contains("multiple of 3", fourIndices.Message, StringComparison.Ordinal);

        var unsorted = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("unsorted.csg",
            BuildCsg(pages, [new CsgRecord(100, DescStride20, 1, 3), new CsgRecord(0, DescStride20, 1, 3)]))));
        Assert.Contains("record index entry 1", unsorted.Message, StringComparison.Ordinal);
        Assert.Contains("strictly ascending", unsorted.Message, StringComparison.Ordinal);

        using (var badAdler = CombinedSharedGeometryFile.Open(temp.Write("adler.csg",
                   BuildCsg(pages, ThreeRecords(), CsgFlaw.BadAdlerFirstPage))))
        {
            var adlerRead = Assert.Throws<InvalidDataException>(() => badAdler.TryReadRecord(0, buffer, out _));
            Assert.Contains("page 0", adlerRead.Message, StringComparison.Ordinal);
        }

        var bpsg = Assert.Throws<InvalidDataException>(() => OpenAndDispose(temp.Write("bpsg.csg",
            BuildCsg(pages, ThreeRecords(), magic: "bpsg"))));
        Assert.Contains("'bpsg'", bpsg.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test 4. The page cache holds at most 256 inflated pages: 300 one-page records read in order leave 256
    ///     resident, and a second pass returns the same bytes. Near miss: a cache that never evicts holds 300.
    /// </summary>
    [Fact]
    public void Csg_PageCacheIsBounded()
    {
        const int Pages = 300;
        using var temp = new TempFolder();
        var logical = Pattern(Pages * CombinedSharedGeometryFile.PageSize, 7);
        var records = Enumerable.Range(0, Pages)
            .Select(page => new CsgRecord((uint)(page * CombinedSharedGeometryFile.PageSize), DescStride20, 1, 0))
            .ToArray();
        using var file = CombinedSharedGeometryFile.Open(temp.Write("Many - Geometry.csg",
            BuildCsg(SplitPages(logical), records)));

        using var buffer = new CombinedRecordBuffer();
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var record in records)
            {
                Assert.True(file.TryReadRecord(record.Offset, buffer, out var read));
                Assert.Equal(logical.AsSpan((int)record.Offset, 20).ToArray(), read.Bytes.ToArray());
                Assert.True(file.ResidentPages <= CombinedSharedGeometryFile.PageCacheCapacity);
            }

            Assert.Equal(256, file.ResidentPages);
        }
    }

    /// <summary>
    ///     Pages live in pooled arrays, so a page that leaves the cache while another thread copies from it must keep its
    ///     array until that copy ends. Eight readers walk 300 nearly full pages in different orders, which evicts all the
    ///     time; every record must still hold its own bytes.
    /// </summary>
    [Fact]
    public void Csg_ConcurrentReadsSurviveEviction()
    {
        const int Pages = 300;
        const int Vertices = 3_276; // 65,520 of a page's 65,536 bytes
        using var temp = new TempFolder();
        var logical = Pattern(Pages * CombinedSharedGeometryFile.PageSize, 11);
        var records = Enumerable.Range(0, Pages)
            .Select(page => new CsgRecord((uint)(page * CombinedSharedGeometryFile.PageSize), DescStride20, Vertices, 0))
            .ToArray();
        using var file = CombinedSharedGeometryFile.Open(temp.Write("Busy - Geometry.csg",
            BuildCsg(SplitPages(logical), records)));

        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, reader =>
        {
            using var buffer = new CombinedRecordBuffer();
            for (var i = 0; i < Pages; i++)
            {
                var record = records[((i * 7) + (reader * 37)) % Pages];
                Assert.True(file.TryReadRecord(record.Offset, buffer, out var read));
                Assert.True(read.Bytes.AsSpan().SequenceEqual(logical.AsSpan((int)record.Offset, Vertices * 20)));
            }
        });

        Assert.Equal(256, file.ResidentPages);
    }

    /// <summary>
    ///     Test 5. R3: the set keys files by their stem hash, so an object naming the second file's hash reads from it
    ///     although the first file holds a record at the same offset (near miss: the first file's bytes). The same stem
    ///     in a later directory is shadowed: the first directory's record is returned and <c>ShadowedFiles</c> is 1
    ///     (near miss: revision 3 refused both). Misses are counted, and no <c>.csg</c> gives no set.
    /// </summary>
    [Fact]
    public void Set_KeysFilesByStemHash()
    {
        using var temp = new TempFolder();
        var first = temp.Folder("first");
        var second = temp.Folder("second");
        var empty = temp.Folder("empty");
        temp.Write(Path.Combine("first", "Alpha - Geometry.csg"), OnePageFile(1_000));
        temp.Write(Path.Combine("first", "Beta - Geometry.csg"), OnePageFile(2_000));
        temp.Write(Path.Combine("second", "Alpha - Geometry.csg"), OnePageFile(3_000));
        temp.Write(Path.Combine("second", "Alpha.csg"), OnePageFile(4_000));

        using var set = CombinedSharedGeometrySet.ForDirectories([first, second, empty]);
        Assert.NotNull(set);
        Assert.Equal(3, set.Files.Count);
        Assert.Equal(1, set.ShadowedFiles);

        var alpha = CombinedSharedGeometrySet.StemHash("Alpha - Geometry.csg");
        var beta = CombinedSharedGeometrySet.StemHash("Beta - Geometry.csg");
        using var buffer = new CombinedRecordBuffer();
        Assert.True(set.TryGetRecord(beta, 0, buffer, out var fromBeta));
        Assert.Equal(Pattern(26, 2_000), fromBeta.Bytes.ToArray());
        Assert.NotEqual(Pattern(26, 1_000), fromBeta.Bytes.ToArray());

        Assert.True(set.TryGetRecord(alpha, 0, buffer, out var fromAlpha));
        Assert.Equal(Pattern(26, 1_000), fromAlpha.Bytes.ToArray());
        Assert.NotEqual(Pattern(26, 3_000), fromAlpha.Bytes.ToArray());

        Assert.False(set.TryGetRecord(CombinedSharedGeometrySet.StemHash("Gamma - Geometry.csg"), 0, buffer, out _));
        Assert.Equal(1, set.MissingFiles);
        Assert.False(set.TryGetRecord(alpha, 1, buffer, out _));
        Assert.Equal(1, set.MissingRecords);
        Assert.Equal(0, set.RefusedFiles);

        Assert.Null(CombinedSharedGeometrySet.ForDirectories([empty]));
        Assert.Null(CombinedSharedGeometrySet.ForDirectories([Path.Combine(temp.Root, "absent")]));
    }

    /// <summary>
    ///     Test 6. R4: the <c>.cdx</c> keys (F5) and each type's range. Near misses: x and y swapped finds nothing; a
    ///     wrong length and unsorted entries are refused.
    /// </summary>
    [Fact]
    public void Cdx_KeysAndRanges()
    {
        var exterior = CombinedCellGeometryIndex.ExteriorKey(0x3C, 7, -4);
        var interior = CombinedCellGeometryIndex.InteriorKey(0x00084A59);
        Assert.Equal(0x0000003C007FFC00UL, exterior);
        Assert.Equal(0x00084A5900000080UL, interior);

        (ulong High, ulong Low)[] entries =
        [
            (exterior, (0xDDF19A67UL << 32) | 0x10),
            (exterior, (0xDDF19A67UL << 32) | 0x20),
            (exterior | 5, (0x0000ABCDUL << 32) | 0x30),
            (interior | 6, (0x00001234UL << 32) | 0x40)
        ];
        var index = CombinedCellGeometryIndex.Parse(BuildCdx(entries), "test.cdx");
        Assert.Equal(4, index.Count);

        Assert.Equal(
            new[] { new CombinedCellGeometryEntry(0xDDF19A67, 0x10), new CombinedCellGeometryEntry(0xDDF19A67, 0x20) },
            index.GetEntries(exterior, CombinedCellGeometryEntryType.CombinedGeometry));
        Assert.Equal(new[] { new CombinedCellGeometryEntry(0x0000ABCD, 0x30) },
            index.GetEntries(exterior, CombinedCellGeometryEntryType.Model));
        Assert.Equal(new[] { new CombinedCellGeometryEntry(0x00001234, 0x40) },
            index.GetEntries(interior, CombinedCellGeometryEntryType.MeshKey));
        Assert.Empty(index.GetEntries(interior, CombinedCellGeometryEntryType.CombinedGeometry));
        Assert.Empty(index.GetEntries(CombinedCellGeometryIndex.ExteriorKey(0x3C, -4, 7),
            CombinedCellGeometryEntryType.CombinedGeometry));

        var longer = BuildCdx(entries).Concat(new byte[] { 0 }).ToArray();
        var length = Assert.Throws<InvalidDataException>(() => CombinedCellGeometryIndex.Parse(longer, "test.cdx"));
        Assert.Contains("count at offset 4", length.Message, StringComparison.Ordinal);

        (ulong High, ulong Low)[] unsortedEntries = [entries[2], entries[0]];
        var unsorted = Assert.Throws<InvalidDataException>(() =>
            CombinedCellGeometryIndex.Parse(BuildCdx(unsortedEntries), "test.cdx"));
        Assert.Contains("not sorted", unsorted.Message, StringComparison.Ordinal);

        (ulong High, ulong Low)[] lowUnsorted = [entries[1], entries[0]];
        Assert.Throws<InvalidDataException>(() => CombinedCellGeometryIndex.Parse(BuildCdx(lowUnsorted), "test.cdx"));
    }

    private static void OpenAndDispose(string path)
    {
        using var file = CombinedSharedGeometryFile.Open(path);
    }

    private static CsgRecord[] ThreeRecords() =>
    [
        new(0, DescStride20, 10, 6), // 212 bytes in page 0
        new(65_500, DescStride24, 3, 3), // 78 bytes, 65,500 to 65,578: spans the boundary
        new(65_600, DescStride20, 1, 3) // 26 bytes in page 1
    ];

    /// <summary>A one-page file of 100 logical bytes from <paramref name="seed" /> with one 26-byte record at 0.</summary>
    private static byte[] OnePageFile(int seed) =>
        BuildCsg([Pattern(100, seed)], [new CsgRecord(0, DescStride20, 1, 3)]);

    /// <summary>Deterministic bytes that differ from every shift of themselves at the start.</summary>
    private static byte[] Pattern(int length, int seed)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(unchecked((uint)(i + seed) * 2654435761u) >> 24);
        }

        return bytes;
    }

    private static byte[][] SplitPages(byte[] logical) =>
        logical.Chunk(CombinedSharedGeometryFile.PageSize).ToArray();

    private static byte[] Compress(byte[] page)
    {
        using var target = new MemoryStream();
        using (var zlib = new ZLibStream(target, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(page);
        }

        return target.ToArray();
    }

    /// <summary>
    ///     A <c>.csg</c>: magic, record count, page count, page table (zlib size, file offset), the 20-byte index, the
    ///     zlib pages. A flaw breaks one thing.
    /// </summary>
    private static byte[] BuildCsg(IReadOnlyList<byte[]> pages, IReadOnlyList<CsgRecord> records,
        CsgFlaw flaw = CsgFlaw.None, string magic = "bcsg")
    {
        var compressed = pages.Select(Compress).ToArray();
        if (flaw == CsgFlaw.BadAdlerFirstPage)
        {
            compressed[0][^1] ^= 0x5A;
        }

        var tableEnd = 12 + (8 * compressed.Length) + (20 * records.Count);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes(magic));
        writer.Write((uint)records.Count);
        writer.Write((uint)compressed.Length);
        var at = tableEnd;
        for (var i = 0; i < compressed.Length; i++)
        {
            if (i == 1 && flaw == CsgFlaw.GapBeforeSecondPage)
            {
                at++;
            }

            writer.Write((uint)compressed[i].Length);
            writer.Write((uint)at);
            at += compressed[i].Length;
        }

        foreach (var record in records)
        {
            writer.Write(record.Offset);
            writer.Write(record.Desc);
            writer.Write(record.VertexCount);
            writer.Write(record.IndexCount);
        }

        for (var i = 0; i < compressed.Length; i++)
        {
            if (i == 1 && flaw == CsgFlaw.GapBeforeSecondPage)
            {
                writer.Write((byte)0);
            }

            writer.Write(compressed[i]);
        }

        if (flaw == CsgFlaw.TrailingByte)
        {
            writer.Write((byte)0);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] BuildCdx(IReadOnlyList<(ulong High, ulong Low)> entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("bcdx"u8);
        writer.Write((uint)entries.Count);
        foreach (var (high, low) in entries)
        {
            writer.Write(high);
            writer.Write(low);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private enum CsgFlaw
    {
        None,
        GapBeforeSecondPage,
        TrailingByte,
        BadAdlerFirstPage
    }

    private readonly record struct CsgRecord(uint Offset, ulong Desc, uint VertexCount, uint IndexCount);

    /// <summary>A temporary folder deleted with everything in it.</summary>
    private sealed class TempFolder : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("bmt-precombined-").FullName;

        internal string Folder(string name)
        {
            var path = Path.Combine(Root, name);
            Directory.CreateDirectory(path);
            return path;
        }

        internal string Write(string relativePath, byte[] bytes)
        {
            var path = Path.Combine(Root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temporary folder is harmless.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
