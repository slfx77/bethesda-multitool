using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     The Morrowind (version 0x100) archive and its nameless original-Xbox variant, whose header stores
///     <c>hashOffset == 8 x fileCount</c>: no name offsets, no names, the hash table at <c>12 + 8n</c> and the data
///     at <c>12 + 16n</c>. The fixtures put the data in a different order from the records and give the hashes high
///     dwords that sort them, so a reader that takes the data from <c>12 + hashOffset</c>, pairs record i with another
///     hash, or composes the hash low dword first reads different bytes or refuses the table.
/// </summary>
public sealed class MorrowindBsaParserTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    public void Dispose()
    {
        foreach (var path in _tempFiles)
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    private string WriteTemp(byte[] bytes)
    {
        var path = Path.Combine(Path.GetTempPath(), $"tes3bsa-{Guid.NewGuid():N}.bsa");
        File.WriteAllBytes(path, bytes);
        _tempFiles.Add(path);
        return path;
    }

    /// <summary>
    ///     A nameless archive: (size, data offset) records, then the (high, low) hash dwords, then <paramref name="data" />.
    ///     Shared with the hash-lookup and naming tests (<see cref="Tes3ArchiveNamerTests" />).
    /// </summary>
    internal static byte[] Nameless((uint Size, uint Offset)[] records, (uint High, uint Low)[] hashes, byte[] data)
    {
        var count = records.Length;
        var bytes = new byte[12 + 16 * count + data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(8 * count));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)count);
        for (var i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + 8 * i), records[i].Size);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16 + 8 * i), records[i].Offset);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + 8 * count + 8 * i), hashes[i].High);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16 + 8 * count + 8 * i), hashes[i].Low);
        }

        data.CopyTo(bytes, 12 + 16 * count);
        return bytes;
    }

    /// <summary>The data block: record 1's five bytes, record 0's nine, record 2's three.</summary>
    private const string Data = "DDS bNIF-12345end";

    /// <summary>
    ///     Record 0's payload sits second in the data, record 1's first, record 2's last; the hashes ascend only when
    ///     the first dword is the high one.
    /// </summary>
    private static byte[] ThreeEntryArchive()
    {
        (uint, uint)[] records = [(9, 5), (5, 0), (3, 14)];
        (uint, uint)[] hashes = [(0x00000001, 0xFFFFFFFF), (0x00000002, 0x00000000), (0x00000002, 0x00000001)];
        return Nameless(records, hashes, Encoding.ASCII.GetBytes(Data));
    }

    [Fact]
    public void ANamelessXboxArchiveListsEveryEntryByItsHashAndExtractsItsData()
    {
        using var reader = ArchiveReader.Open(WriteTemp(ThreeEntryArchive()));

        var archive = reader.Bsa;
        Assert.NotNull(archive);
        Assert.True(archive.Header.IsMorrowind);
        Assert.True(archive.Header.IsNameless);
        Assert.Equal(3, reader.TotalFiles);

        // Data starts at 12 + 16n = 60, not at 12 + hashOffset = 36.
        var first = reader.FindEntry("unknown_00000001FFFFFFFF");
        Assert.NotNull(first);
        Assert.Equal(60L + 5, first.Offset);
        Assert.Equal("NIF-12345", Encoding.ASCII.GetString(reader.Extract(first)));

        var second = reader.FindEntry("unknown_0000000200000000");
        Assert.NotNull(second);
        Assert.Equal("DDS b", Encoding.ASCII.GetString(reader.Extract(second)));

        // Its payload opens "DDS ", so it lists with .dds (BsaFileRecord.PayloadExtension); the extension-less form
        // above is the stored identity it listed under before, and still finds it.
        Assert.Equal("unknown_0000000200000000.dds", Assert.IsType<BsaFileRecord>(second.Record).FullPath);
        Assert.Same(second.Record, reader.FindEntry("unknown_0000000200000000.dds")?.Record);

        var third = reader.FindEntry("unknown_0000000200000001");
        Assert.NotNull(third);
        Assert.Equal(3L, third.Size);
        Assert.Equal("end", Encoding.ASCII.GetString(reader.Extract(third)));
    }

    /// <summary>
    ///     The table is the only structure the variant has, so it is checked: a hash that does not follow its
    ///     predecessor, or a record whose data leaves the file, refuses the archive.
    /// </summary>
    [Fact]
    public void ANamelessArchiveWithAnUnsortedHashTableOrAnOverlongRecordIsRefused()
    {
        (uint, uint)[] records = [(9, 5), (5, 0), (3, 14)];
        (uint, uint)[] unsorted = [(0x00000002, 0x00000000), (0x00000001, 0xFFFFFFFF), (0x00000002, 0x00000001)];
        var data = Encoding.ASCII.GetBytes(Data);
        using (var stream = new MemoryStream(Nameless(records, unsorted, data)))
        {
            var unsortedError = Assert.Throws<InvalidDataException>(() => BsaParser.Parse(stream));
            Assert.Contains("does not follow", unsortedError.Message, StringComparison.Ordinal);
        }

        (uint, uint)[] overlong = [(9, 5), (5, 0), (4, 14)];
        (uint, uint)[] sorted = [(0x00000001, 0xFFFFFFFF), (0x00000002, 0x00000000), (0x00000002, 0x00000001)];
        using var tooLong = new MemoryStream(Nameless(overlong, sorted, data));
        var overlongError = Assert.Throws<InvalidDataException>(() => BsaParser.Parse(tooLong));
        Assert.Contains("past the 77-byte file", overlongError.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A nameless entry lists with the extension its payload's magic implies: a NetImmerse file whose first block
    ///     is a NiSequenceStreamHelper is a .kf, any other NetImmerse file (one too short to show its first block
    ///     included) a .nif, "DDS " a .dds, anything else none. Near miss: typing every NetImmerse payload .nif lists
    ///     the .kf as a .nif (97 of 2002's and 161 of Game of the Year's shared .kf files).
    /// </summary>
    [Fact]
    public void EachNamelessEntryListsWithTheExtensionItsPayloadImplies()
    {
        byte[][] payloads =
        [
            NetImmerse("NiNode"),
            NetImmerse("NiSequenceStreamHelper"),
            "NetImmerse File Format, Version 4.0.0.2\n"u8.ToArray(),
            "DDS |\0\0\0"u8.ToArray(),
            "NIF?"u8.ToArray()
        ];
        var records = new (uint Size, uint Offset)[payloads.Length];
        var hashes = new (uint High, uint Low)[payloads.Length];
        var offset = 0u;
        for (var i = 0; i < payloads.Length; i++)
        {
            records[i] = ((uint)payloads[i].Length, offset);
            hashes[i] = ((uint)i + 1, 0);
            offset += (uint)payloads[i].Length;
        }

        var data = payloads.SelectMany(static payload => payload).ToArray();
        using var reader = ArchiveReader.Open(WriteTemp(Nameless(records, hashes, data)));

        var archive = reader.Bsa;
        Assert.NotNull(archive);
        Assert.Equal(
        [
            "unknown_0000000100000000.nif", "unknown_0000000200000000.kf", "unknown_0000000300000000.nif",
            "unknown_0000000400000000.dds", "unknown_0000000500000000"
        ], archive.AllFiles.Select(static file => file.FullPath));
        Assert.Equal([".nif", ".kf", ".nif", ".dds", string.Empty],
            archive.AllFiles.Select(static file => file.PayloadExtension ?? "(null)"));
    }

    /// <summary>
    ///     A reader that wants only the header skips the payload typing: <c>typePayloads: false</c>, which
    ///     <see cref="BsaParser.TryReadHeader" /> passes, leaves every nameless entry without a
    ///     <see cref="BsaFileRecord.PayloadExtension" /> (listing as <c>unknown_</c> and the hash alone), while the
    ///     default parse types them. Near miss: typing on every parse reads 96 bytes of every payload for a header.
    /// </summary>
    [Fact]
    public void AHeaderOnlyParseLeavesThePayloadsUntyped()
    {
        (uint, uint)[] records = [(5, 0)];
        (uint, uint)[] hashes = [(0x00000002, 0x00000000)];
        var path = WriteTemp(Nameless(records, hashes, "DDS b"u8.ToArray()));

        var header = BsaParser.TryReadHeader(path);
        using var stream = File.OpenRead(path);
        using var binary = new BinaryReader(stream, Encoding.ASCII, true);
        var untyped = MorrowindBsaParser.Parse(binary, path, typePayloads: false).AllFiles.Single();
        var typed = MorrowindBsaParser.Parse(path).AllFiles.Single();

        Assert.NotNull(header);
        Assert.True(header.IsNameless);
        Assert.Null(untyped.PayloadExtension);
        Assert.Equal("unknown_0000000200000000", untyped.FullPath);
        Assert.Equal(".dds", typed.PayloadExtension);
    }

    /// <summary>
    ///     A NetImmerse 4.0.0.2 file holding one block of <paramref name="type" />: the header line, the version and
    ///     block-count dwords, the type's length and characters, then <paramref name="body" /> (four zero bytes when
    ///     null).
    /// </summary>
    internal static byte[] NetImmerse(string type, byte[]? body = null)
    {
        var bytes = new List<byte>("NetImmerse File Format, Version 4.0.0.2\n"u8.ToArray());
        var number = new byte[4];
        foreach (var value in new[] { 0x04000002u, 1u, (uint)type.Length })
        {
            BinaryPrimitives.WriteUInt32LittleEndian(number, value);
            bytes.AddRange(number);
        }

        bytes.AddRange(Encoding.ASCII.GetBytes(type));
        bytes.AddRange(body ?? [0, 0, 0, 0]);
        return bytes.ToArray();
    }

    /// <summary>
    ///     The control: a PC archive (hash offset 12n plus the names) still reads its names, and is not nameless.
    /// </summary>
    [Fact]
    public void APcArchiveStillReadsItsNames()
    {
        var names = Encoding.ASCII.GetBytes("meshes\\a.nif\0textures\\b.dds\0");
        var data = Encoding.ASCII.GetBytes("NIFDDS");
        var bytes = new byte[12 + 8 * 2 + 4 * 2 + names.Length + 8 * 2 + data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(12 * 2 + names.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(32), 13);
        names.CopyTo(bytes, 36);
        data.CopyTo(bytes, bytes.Length - data.Length);

        using var reader = ArchiveReader.Open(WriteTemp(bytes));

        var archive = reader.Bsa;
        Assert.NotNull(archive);
        Assert.False(archive.Header.IsNameless);
        var texture = reader.FindEntry("textures\\b.dds");
        Assert.NotNull(texture);
        Assert.Equal("DDS", Encoding.ASCII.GetString(reader.Extract(texture)));
    }
}

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the two nameless Morrowind Xbox archives. The oracle is the PC
///     Morrowind.bsa, which stores the same path hashes beside its names: read here byte by byte, independently of
///     the parser, every hash the two archives share must name a mesh exactly where the Xbox payload opens
///     <c>NetImmerse</c> and a texture where it opens <c>DDS</c>. Measured 2026-10-14: 10,925 of the 2002 archive's
///     10,954 hashes and 10,937 of Game of the Year's 13,553 are in the PC archive, every one agreeing.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class MorrowindXboxBsaRetailTests
{
    private const string PcArchive =
        @"Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\Morrowind.bsa";

    [Theory]
    [InlineData(@"Builds\The Elder Scrolls III - Morrowind (2002-5-18, Xbox - Final)\Data Files\Morrowind.bsa",
        10_954, 206_403_826L, 10_925)]
    [InlineData(
        @"Builds\The Elder Scrolls III - Morrowind - Game of the Year Edition (2003-10-21, Xbox - Final)\" +
        @"Data Files\Morrowind.bsa",
        13_553, 289_569_765L, 10_937)]
    public void EveryHashTheXboxArchiveSharesWithThePcArchiveNamesItsPayloadType(
        string relative, int files, long payloadBytes, int shared)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var xbox = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(xbox is null, RealAssetPaths.SkipMessage(relative));
        var pc = RealAssetPaths.SampleFile(PcArchive);
        Assert.SkipWhen(pc is null, RealAssetPaths.SkipMessage(PcArchive));
        var pcNames = StoredPcHashes(pc);

        using var reader = ArchiveReader.Open(xbox);
        var archive = reader.Bsa;
        Assert.NotNull(archive);
        Assert.True(archive.Header.IsNameless);
        var records = archive.AllFiles.ToList();
        Assert.Equal(files, records.Count);
        Assert.Equal(payloadBytes, records.Sum(r => (long)r.Size));

        // PC entry 0, meshes\m\probe_journeyman_01.nif, is Xbox entry 0 too: 6,196 bytes on the Xbox (6,276 on PC).
        // The record stays nameless; its stored identity carries the extension its payload implies.
        var probe = records.Single(r => r.NameHash == 0x00020336BB500695UL);
        Assert.Equal("unknown_00020336BB500695.nif", probe.FullPath);
        Assert.Equal(6_196u, probe.Size);
        Assert.Equal(@"meshes\m\probe_journeyman_01.nif", pcNames[probe.NameHash]);

        using var stream = new FileStream(xbox, FileMode.Open, FileAccess.Read, FileShare.Read);
        var head = new byte[4];
        var matched = 0;
        foreach (var record in records)
        {
            if (!pcNames.TryGetValue(record.NameHash, out var name))
            {
                continue;
            }

            matched++;
            stream.Position = record.Offset;
            stream.ReadExactly(head);
            var expected = Path.GetExtension(name).ToLowerInvariant() switch
            {
                ".nif" or ".kf" => "NetI",
                ".dds" => "DDS ",
                _ => "(a type the Xbox archive does not carry)"
            };
            Assert.True(Encoding.ASCII.GetString(head) == expected,
                $"0x{record.NameHash:X16} is {name} on PC but opens '{Encoding.ASCII.GetString(head)}' on the Xbox.");
        }

        Assert.Equal(shared, matched);
    }

    /// <summary>
    ///     The PC archive's stored hash for each of its names, read straight from the bytes of its header region
    ///     (everything before the data: 579,412 of its 310,459,500 bytes).
    /// </summary>
    private static Dictionary<ulong, string> StoredPcHashes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var header = new byte[12];
        stream.ReadExactly(header);
        var hashOffset = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        var count = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8));
        var bytes = new byte[12 + hashOffset + 8 * count];
        header.CopyTo(bytes, 0);
        stream.ReadExactly(bytes.AsSpan(12));
        var nameOffsets = 12 + 8 * count;
        var namesStart = nameOffsets + 4 * count;
        var hashes = 12 + hashOffset;
        var map = new Dictionary<ulong, string>(count);
        for (var i = 0; i < count; i++)
        {
            var start = namesStart + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(nameOffsets + 4 * i));
            var end = Array.IndexOf(bytes, (byte)0, start);
            ulong high = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(hashes + 8 * i));
            ulong low = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(hashes + 8 * i + 4));
            map.Add((high << 32) | low, Encoding.ASCII.GetString(bytes, start, end - start));
        }

        return map;
    }
}
