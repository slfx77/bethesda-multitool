using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.DiscImage;

/// <summary>
///     ISO 9660 extents against the image they were listed from, and the extraction they size, over the three sector
///     sources a synthetic image can reach: a plain <c>.iso</c>, the same volume as raw 2,352-byte Mode 1 sectors in a
///     <c>.bin</c>, and as an uncompressed DVD-shaped <c>.chd</c> (whose image is its 26 logical sectors, not the 28
///     sectors of the container file). The CD-shaped CHD source is covered by <c>ChdFileTests</c> over the chdman-made
///     <c>cd64_*.chd</c> fixtures.
/// </summary>
/// <remarks>
///     The volume is 26 sectors: descriptors at 16 and 17, the root at 18 and <c>DATA</c> at 19, then INSIDE.BIN (3,000
///     bytes at 20), DATA/NESTED.BIN (100 bytes at 22), EDGE.BIN (4,096 bytes at 24, ending on the last sector),
///     LONG.BIN (2,049 bytes at 25, one byte into the sector past the end), HUGE.BIN (uint.MaxValue bytes at 20, a
///     malformed size) and EMPTY.BIN (no bytes, at sector 4,000). Each file's bytes are a function of its offset and
///     sector, so a wrong sector or offset shows. Two tests use larger images: one file of 4 MiB and 1,000 bytes
///     written by <see cref="BosLevelSceneDiscFixture" />, whose extraction's allocation is measured, and this volume
///     with its root moved to sector 26, inside an image extended with zeros past 16 MiB, for the bound on one
///     directory.
/// </remarks>
public sealed class DiscImageExtentTests : IDisposable
{
    private const int Sector = 2048;
    private const int RawSector = 2352;
    private const int ImageSectors = 26;
    private const uint RootSector = 18;
    private const uint DataSector = 19;
    private const uint InsideSector = 20;
    private const uint NestedSector = 22;
    private const uint EdgeSector = 24;
    private const uint LongSector = 25;
    private const uint EmptySector = 4000;
    private const int InsideLength = 3000;
    private const int NestedLength = 100;
    private const int EdgeLength = 4096;
    private const int LongLength = 2049;

    /// <summary>The file whose extraction's allocation is measured: 2,049 sectors, the last one partial.</summary>
    private const int BigLength = 4 * 1024 * 1024 + 1000;

    /// <summary>The bound on one directory's size, 16 MiB (<c>Iso9660FileSystem.MaxDirectoryBytes</c>).</summary>
    private const int DirectoryBound = 16 * 1024 * 1024;

    /// <summary>Every file the volume lists, in ordinal order.</summary>
    private static readonly string[] ListedFiles =
        ["DATA/NESTED.BIN", "EDGE.BIN", "EMPTY.BIN", "HUGE.BIN", "INSIDE.BIN", "LONG.BIN"];

    /// <summary>The two whose extents run past the image, in ordinal order.</summary>
    private static readonly string[] RefusedFiles = ["HUGE.BIN", "LONG.BIN"];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"disc-extent-{Guid.NewGuid():N}");

    public DiscImageExtentTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     ⚑ A file whose extent runs past the image stays listed at its declared size and is flagged, and both ways of
    ///     reading it refuse it by name before anything is read: <c>Extract</c> before it sizes its stream (HUGE.BIN
    ///     declares 4 GiB less one byte) and <c>OpenRead</c> instead of handing back a window that fails at the first
    ///     sector that is not there. Until 2026-10-22 an extraction failed only at that sector, through the sector
    ///     source, with a message naming an LBA and no file, and the window opened and read the part inside the image.
    /// </summary>
    /// <param name="container">The image form: <c>iso</c>, <c>bin</c> or <c>chd</c>.</param>
    /// <param name="formatName">The backend's name for it.</param>
    [Theory]
    [InlineData("iso", "CD image (ISO)")]
    [InlineData("bin", "CD image (raw BIN)")]
    [InlineData("chd", "DVD image (CHD)")]
    public void AFileRunningPastTheImageIsListedAtItsDeclaredSizeAndRefusedBeforeAnyRead(string container,
        string formatName)
    {
        using var reader = ArchiveReader.Open(WriteImage(container, BuildImage(Sector, DataSector)));

        Assert.Equal(formatName, reader.FormatName);
        var files = reader.ListFiles().ToDictionary(e => e.FullPath, StringComparer.Ordinal);
        Assert.Equal(ListedFiles, files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(uint.MaxValue, files["HUGE.BIN"].Size);
        Assert.Equal(LongLength, files["LONG.BIN"].Size);
        Assert.Equal(RefusedFiles,
            files.Values.Where(IsFlagged).Select(e => e.FullPath).Order(StringComparer.Ordinal));

        foreach (var name in RefusedFiles)
        {
            var entry = files[name];
            var extract = Assert.Throws<InvalidDataException>(() => reader.Extract(entry));
            Assert.Contains(name, extract.Message, StringComparison.Ordinal);
            Assert.Contains($"{ImageSectors} sectors", extract.Message, StringComparison.Ordinal);
            var open = Assert.Throws<InvalidDataException>(() => reader.Backend.OpenRead(entry));
            Assert.Contains(name, open.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Everything inside the image reads as before, as one array of the entry's size: an array returned longer than
    ///     the file (the stream's buffer handed back with slack) fails the length check. A length check cannot see how
    ///     the array was made; that the extraction starts at the file's size and hands its buffer back uncopied is
    ///     pinned by <see cref="AnExtractionAllocatesTheFileOnce" />. An extent that ends exactly on the last sector is
    ///     inside (the six Oblivion PSP UMDs end their last file there); an empty file reads no sector, so its sector
    ///     past the image does not flag it.
    /// </summary>
    /// <param name="container">The image form: <c>iso</c>, <c>bin</c> or <c>chd</c>.</param>
    [Theory]
    [InlineData("iso")]
    [InlineData("bin")]
    [InlineData("chd")]
    public void AnExtentEndingOnTheLastSectorAndAnEmptyFileReadAsBefore(string container)
    {
        using var reader = ArchiveReader.Open(WriteImage(container, BuildImage(Sector, DataSector)));

        (string Path, byte[] Expected)[] inside =
        [
            ("INSIDE.BIN", Pattern(InsideLength, 1)), ("DATA/NESTED.BIN", Pattern(NestedLength, 2)),
            ("EDGE.BIN", Pattern(EdgeLength, 3))
        ];
        foreach (var (path, expected) in inside)
        {
            var entry = reader.FindEntry(path);
            Assert.NotNull(entry);
            Assert.False(IsFlagged(entry), path);

            var bytes = reader.Extract(entry);
            Assert.Equal(entry.Size, bytes.Length);
            Assert.Equal(expected, bytes);
            Assert.Equal(expected, CopyOf(reader, entry));
        }

        var empty = reader.FindEntry("EMPTY.BIN");
        Assert.NotNull(empty);
        Assert.False(IsFlagged(empty));
        Assert.Empty(reader.Extract(empty));
        using var nothing = reader.Backend.OpenRead(empty);
        Assert.Equal(0, nothing.Length);
    }

    /// <summary>
    ///     ⚑ An extraction allocates its file once: the stream starts at the entry's size and, filled exactly, hands
    ///     that buffer back uncopied. Measured on the test's own thread around <c>Extract</c> of a file of 4 MiB and
    ///     1,000 bytes, the bound is one size plus an eighth. The unsized stream this replaced allocated about five
    ///     times the size (doubling from 2,048 bytes to 8 MiB, then the <c>ToArray</c> copy), a sized stream copied
    ///     out with <c>ToArray</c> twice, and so does a stream sized to the file's 2,049 whole sectors, which then has
    ///     to be copied (handed back instead, it fails the length check). A DVD-shaped <c>.chd</c> is left out: its
    ///     <c>ChdStream</c> decodes every hunk into a buffer of its own, so its reads allocate the file's size again.
    /// </summary>
    /// <param name="container">The image form: <c>iso</c> or <c>bin</c>.</param>
    [Theory]
    [InlineData("iso")]
    [InlineData("bin")]
    public void AnExtractionAllocatesTheFileOnce(string container)
    {
        var expected = Pattern(BigLength, 4);
        var logical = BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]> { ["BIG.BIN"] = expected });
        using var reader = ArchiveReader.Open(WriteImage(container, logical));
        var entry = reader.FindEntry("BIG.BIN");
        Assert.NotNull(entry);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var bytes = reader.Extract(entry);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(entry.Size, bytes.Length);
        Assert.InRange(allocated, entry.Size, entry.Size + entry.Size / 8);
        Assert.True(expected.AsSpan().SequenceEqual(bytes));
    }

    /// <summary>
    ///     A refused file is refused before its target is created, so extracting it to disk leaves nothing behind (it
    ///     used to leave the part inside the image, 12,288 bytes here); the file beside it still extracts.
    /// </summary>
    [Fact]
    public async Task ARefusedFileLeavesNothingOnDisk()
    {
        using var reader = ArchiveReader.Open(WriteImage("iso", BuildImage(Sector, DataSector)));
        var huge = reader.FindEntry("HUGE.BIN");
        var inside = reader.FindEntry("INSIDE.BIN");
        Assert.NotNull(huge);
        Assert.NotNull(inside);
        var output = Path.Combine(_dir, "out");

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ExtractToDiskAsync(huge, output));

        Assert.Contains("HUGE.BIN", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(output, "HUGE.BIN")));
        Assert.True(await reader.ExtractToDiskAsync(inside, output));
        Assert.Equal(Pattern(InsideLength, 1),
            await File.ReadAllBytesAsync(Path.Combine(output, "INSIDE.BIN"), TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A directory is read whole into one buffer, so a directory whose extent runs past the image refuses the open,
    ///     naming it, before that buffer is allocated. The root here declares 4 GiB less 2,048 bytes, which used to
    ///     become the allocation and fail at its creation, as an OverflowException (it is past int.MaxValue); DATA
    ///     points four sectors past the end, which used to fail on that sector with a message naming only the LBA.
    /// </summary>
    /// <param name="rootSize">The root directory's declared size.</param>
    /// <param name="dataSector">The sector the root's DATA record points at.</param>
    /// <param name="named">The directory the refusal names.</param>
    [Theory]
    [InlineData(0xFFFFF800u, 19u, "(root)")]
    [InlineData(2048u, 30u, "DATA")]
    public void ADirectoryRunningPastTheImageRefusesTheOpen(uint rootSize, uint dataSector, string named)
    {
        var path = WriteImage("iso", BuildImage(rootSize, dataSector));

        var error = Assert.Throws<InvalidDataException>(() => ArchiveReader.Open(path));

        Assert.Contains($"'{named}'", error.Message, StringComparison.Ordinal);
        Assert.Contains($"{ImageSectors} sectors", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A directory is also bounded by its size, because it is read whole into one buffer: inside an image of
    ///     several GiB the image alone would admit a malformed size of up to 2 GiB as that buffer. Here the root, moved
    ///     to sector 26 past the volume, lies inside an image extended with zeros to 8,219 sectors. Declared at exactly
    ///     the bound, 16 MiB, it is read (its sectors after the first are empty space the walk skips) and lists the six
    ///     files; one sector more fits the image just the same and is refused before its buffer is allocated, naming
    ///     the root and the bound.
    /// </summary>
    [Fact]
    public void ADirectoryOverTheBoundRefusesTheOpenAndOneAtItIsRead()
    {
        using var atBound = ArchiveReader.Open(WriteLargeRootImage(DirectoryBound));
        Assert.Equal(ListedFiles, atBound.ListFiles().Select(e => e.FullPath).Order(StringComparer.Ordinal));

        var error = Assert.Throws<InvalidDataException>(
            () => ArchiveReader.Open(WriteLargeRootImage(DirectoryBound + Sector)));

        Assert.Contains("'(root)'", error.Message, StringComparison.Ordinal);
        Assert.Contains($"{DirectoryBound}-byte bound", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The one extraction that outgrows the size it starts at: a raw-sector file holding a Form 2 sector is reread
    ///     as 2,336-byte sector tails (subheader and payload kept), so INSIDE.BIN's two sectors come back as 4,672
    ///     bytes, not its 3,000, and the stream's buffer is copied out rather than handed back.
    /// </summary>
    [Fact]
    public void AFileHoldingAForm2SectorStillExtractsAsItsSectorTails()
    {
        var raw = ToRawMode1(BuildImage(Sector, DataSector));
        var second = (int)(InsideSector + 1) * RawSector;
        raw[second + 15] = 2;
        raw[second + 18] = 0x20;
        var path = Path.Combine(_dir, "form2.bin");
        File.WriteAllBytes(path, raw);
        using var reader = ArchiveReader.Open(path);
        var entry = reader.FindEntry("INSIDE.BIN");
        Assert.NotNull(entry);

        var bytes = reader.Extract(entry);

        var first = (int)InsideSector * RawSector;
        byte[] tails = [.. raw.AsSpan(first + 16, RawSector - 16), .. raw.AsSpan(second + 16, RawSector - 16)];
        Assert.Equal(2 * (RawSector - 16), bytes.Length);
        Assert.Equal(tails, bytes);
        Assert.Equal(bytes, CopyOf(reader, entry));
    }

    private static bool IsFlagged(ArchiveEntry entry)
    {
        return Assert.IsType<DiscFileEntry>(entry.Record).ExtentPastImage;
    }

    /// <summary>A byte of a file: a function of its offset, its sector and a seed per file.</summary>
    private static byte[] Pattern(int length, int seed)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 31) ^ (i / Sector * 0x55) ^ seed);
        }

        return bytes;
    }

    /// <summary>A directory record: length, extent and size (both-endian), flags, name.</summary>
    private static byte[] Record(string name, uint sector, uint size, bool directory)
    {
        var nameBytes = Encoding.ASCII.GetBytes(name);
        var length = 33 + nameBytes.Length;
        if (length % 2 == 1)
        {
            length++;
        }

        var record = new byte[length];
        record[0] = (byte)length;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(2), sector);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(6), sector);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(10), size);
        BinaryPrimitives.WriteUInt32BigEndian(record.AsSpan(14), size);
        record[25] = (byte)(directory ? 0x02 : 0x00);
        record[32] = (byte)nameBytes.Length;
        nameBytes.CopyTo(record, 33);
        return record;
    }

    /// <summary>
    ///     The 26-sector logical volume of the type remarks, its root declaring <paramref name="rootSize" /> and its
    ///     DATA record pointing at <paramref name="dataSector" />.
    /// </summary>
    private static byte[] BuildImage(uint rootSize, uint dataSector)
    {
        var image = new byte[ImageSectors * Sector];
        var pvd = image.AsSpan(16 * Sector, Sector);
        pvd[0] = 1;
        "CD001"u8.CopyTo(pvd[1..]);
        pvd[6] = 1;
        Encoding.ASCII.GetBytes("EXTENTS".PadRight(32)).CopyTo(pvd[40..]);
        Record("\0", RootSector, rootSize, true).CopyTo(pvd[156..]);
        var terminator = image.AsSpan(17 * Sector, Sector);
        terminator[0] = 255;
        "CD001"u8.CopyTo(terminator[1..]);

        byte[][] root =
        [
            Record("\0", RootSector, Sector, true), Record("\u0001", RootSector, Sector, true),
            Record("DATA", dataSector, Sector, true), Record("INSIDE.BIN;1", InsideSector, InsideLength, false),
            Record("EDGE.BIN;1", EdgeSector, EdgeLength, false), Record("LONG.BIN;1", LongSector, LongLength, false),
            Record("HUGE.BIN;1", InsideSector, uint.MaxValue, false), Record("EMPTY.BIN;1", EmptySector, 0, false)
        ];
        root.SelectMany(record => record).ToArray().CopyTo(image, (int)RootSector * Sector);

        byte[][] data =
        [
            Record("\0", DataSector, Sector, true), Record("\u0001", RootSector, Sector, true),
            Record("NESTED.BIN;1", NestedSector, NestedLength, false)
        ];
        data.SelectMany(record => record).ToArray().CopyTo(image, (int)DataSector * Sector);

        Pattern(InsideLength, 1).CopyTo(image, (int)InsideSector * Sector);
        Pattern(NestedLength, 2).CopyTo(image, (int)NestedSector * Sector);
        Pattern(EdgeLength, 3).CopyTo(image, (int)EdgeSector * Sector);
        return image;
    }

    /// <summary>The logical image as raw 2,352-byte Mode 1 sectors: sync, mode byte at +15, data at +16.</summary>
    private static byte[] ToRawMode1(byte[] logical)
    {
        var sectors = logical.Length / Sector;
        var raw = new byte[sectors * RawSector];
        byte[] sync = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];
        for (var i = 0; i < sectors; i++)
        {
            var at = i * RawSector;
            sync.CopyTo(raw, at);
            raw[at + 15] = 1;
            logical.AsSpan(i * Sector, Sector).CopyTo(raw.AsSpan(at + 16));
        }

        return raw;
    }

    /// <summary>
    ///     The logical image as an uncompressed CHD v5 of 4,096-byte hunks and 2,048-byte units: the 124-byte header
    ///     (no codec, no metadata, so DVD-shaped), the map at 124 holding one big-endian hunk number per hunk, and hunk
    ///     <c>n</c>'s bytes at <c>(n + 1) * 4,096</c>. The file is 28 sectors long; the image it holds is 26.
    /// </summary>
    private static byte[] ToUncompressedChd(byte[] logical)
    {
        const int hunk = 4096;
        var hunks = (logical.Length + hunk - 1) / hunk;
        var file = new byte[(hunks + 1) * hunk];
        "MComprHD"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), 124);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12), 5);
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan(32), (ulong)logical.Length);
        BinaryPrimitives.WriteUInt64BigEndian(file.AsSpan(40), 124);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(56), hunk);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(60), Sector);
        for (var i = 0; i < hunks; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(124 + 4 * i), (uint)(i + 1));
            logical.AsSpan(i * hunk, Math.Min(hunk, logical.Length - i * hunk)).CopyTo(file.AsSpan((i + 1) * hunk));
        }

        return file;
    }

    private string WriteImage(string container, byte[] logical)
    {
        var path = Path.Combine(_dir, $"disc-{Guid.NewGuid():N}.{container}");
        File.WriteAllBytes(path, container switch
        {
            "bin" => ToRawMode1(logical),
            "chd" => ToUncompressedChd(logical),
            _ => logical
        });
        return path;
    }

    /// <summary>
    ///     The volume of the type remarks with a copy of its root records at sector 26, just past it, as the root the
    ///     primary descriptor names, declaring <paramref name="rootSize" /> bytes; written as a plain <c>.iso</c> and
    ///     extended with zeros to 8,219 sectors, room for the bound and one sector more from sector 26.
    /// </summary>
    private string WriteLargeRootImage(uint rootSize)
    {
        var image = new byte[(ImageSectors + 1) * Sector];
        BuildImage(Sector, DataSector).CopyTo(image, 0);
        image.AsSpan((int)RootSector * Sector, Sector).CopyTo(image.AsSpan(ImageSectors * Sector));
        Record("\0", ImageSectors, rootSize, true).CopyTo(image, 16 * Sector + 156);
        var path = WriteImage("iso", image);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.SetLength(ImageSectors * Sector + DirectoryBound + Sector);
        return path;
    }

    private static byte[] CopyOf(ArchiveHandle reader, ArchiveEntry entry)
    {
        using var stream = reader.Backend.OpenRead(entry);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
