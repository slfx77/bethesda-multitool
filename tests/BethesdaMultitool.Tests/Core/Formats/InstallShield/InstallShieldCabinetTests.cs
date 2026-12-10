using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Formats.Zip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.InstallShield;

/// <summary>
///     The InstallShield 5 cabinet reader. The format's tables are far too interlinked to forge a
///     realistic cabinet in a test, so correctness is established the strong way instead, against
///     Redguard's Disc 1 with the Steam install as the ORACLE (the same game data, shipped loose).
///     The synthetic cases here cover the probe, whose job is to refuse everything that is not a
///     cabinet, plus one minimal hand-built cabinet (one directory, two file descriptors, no groups
///     or components) for the invalid-placeholder and split-header rules.
/// </summary>
public sealed class InstallShieldCabinetTests : IDisposable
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

    private string WriteTemp(byte[] bytes, string extension = ".cab")
    {
        var path = Path.Combine(Path.GetTempPath(), $"installshield-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(path, bytes);
        _tempFiles.Add(path);
        return path;
    }

    [Fact]
    public void Probe_RejectsAnythingWithoutTheSignature()
    {
        Assert.False(InstallShieldCabinet.TryProbe(WriteTemp(new byte[4096])));
        Assert.False(InstallShieldCabinet.TryProbe(WriteTemp(Encoding.ASCII.GetBytes(new string('x', 4096)))));
        Assert.False(InstallShieldCabinet.TryProbe(WriteTemp("OARC"u8.ToArray())));

        // Truncated: the signature alone is not a cabinet.
        var signatureOnly = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(signatureOnly, InstallShieldCabinet.Signature);
        Assert.False(InstallShieldCabinet.TryProbe(WriteTemp(signatureOnly)));
    }

    [Fact]
    public void Probe_SignatureIsTheFourCharacterTag()
    {
        // "ISc(" little-endian — the magic every InstallShield cabinet opens with.
        Assert.Equal("ISc("u8.ToArray(), BitConverter.GetBytes(InstallShieldCabinet.Signature));
    }

    [Fact]
    public void Parse_NonCabinet_ThrowsWithTheFileNamed()
    {
        var path = WriteTemp(new byte[4096]);

        var error = Assert.Throws<InvalidDataException>(() => InstallShieldCabinet.Parse(path));

        Assert.Contains(Path.GetFileName(path), error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Redguard's <c>_USER1.CAB</c> (retail) and the 1998 demo's <c>_user1.cab</c> each carry two placeholder
    ///     descriptors flagged 0x0008 with no sizes, no data and a name offset far outside the header (0xFE220706,
    ///     0xFE2206D8). unshield never reads such a name; reading it refused both whole cabinets. This forges the
    ///     same placeholder beside one stored file.
    /// </summary>
    [Fact]
    public void Parse_SkipsTheNameOfAnInvalidPlaceholder_AndListsTheLiveFiles()
    {
        var path = WriteTemp(MinimalCabinet(placeholderFlags: InstallShieldCabinet.FlagInvalid));

        var cabinet = InstallShieldCabinet.Parse(path);

        Assert.Equal(2, cabinet.Files.Count);
        Assert.False(cabinet.Files[1].IsValid);
        Assert.Equal(string.Empty, cabinet.Files[1].Name);

        using var reader = ArchiveReader.Open(path);
        var entry = Assert.Single(reader.ListFiles());
        Assert.Equal("A.TXT", entry.FullPath);
        Assert.Equal("HELLO", Encoding.ASCII.GetString(reader.Extract(entry)));
    }

    /// <summary>The control: the same out-of-header name on a LIVE descriptor still refuses the cabinet.</summary>
    [Fact]
    public void Parse_StillRefusesALiveDescriptorWhoseNameLiesOutsideTheHeader()
    {
        var path = WriteTemp(MinimalCabinet(placeholderFlags: 0));

        var error = Assert.Throws<InvalidDataException>(() => InstallShieldCabinet.Parse(path));

        Assert.Contains("lies outside the header region", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("data1.hdr")]
    [InlineData("data1.cab")]
    public void Parse_SplitHeaderReadsTheMatchingVolumeFromEitherPath(string openedFile)
    {
        using var folder = CliExeRunner.CreateTempDirectory();
        WriteSplitCabinet(folder.Path, lastFileIndex: 1);
        using var reader = ArchiveReader.Open(Path.Combine(folder.Path, openedFile));

        var entry = Assert.Single(reader.ListFiles());
        Assert.Equal("A.TXT", entry.FullPath);
        Assert.Equal("HELLO", Encoding.ASCII.GetString(reader.Extract(entry)));
    }

    [Fact]
    public void Parse_SplitHeaderRefusesAVolumeMissingAnIndex()
    {
        using var folder = CliExeRunner.CreateTempDirectory();
        WriteSplitCabinet(folder.Path, lastFileIndex: 0);

        var error = Assert.Throws<InvalidDataException>(
            () => InstallShieldCabinet.Parse(Path.Combine(folder.Path, "data1.hdr")));

        Assert.Contains("does not contain all 2 descriptors", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SplitCabinet_OpensIndependentStreamsForNestedZipReads()
    {
        using var folder = CliExeRunner.CreateTempDirectory();
        var mission = new byte[24 * 1024];
        new Random(7).NextBytes(mission);
        var locale = Encoding.UTF8.GetBytes("Brotherhood of Steel");
        using var zip = new MemoryStream();
        using (var writer = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var entry = writer.CreateEntry("campaigns/mission.mis", CompressionLevel.NoCompression).Open())
            {
                entry.Write(mission);
            }

            using var text = writer.CreateEntry("locale/mission.txt", CompressionLevel.Optimal).Open();
            text.Write(locale);
        }
        var expected = zip.ToArray();
        WriteSplitCabinet(folder.Path, lastFileIndex: 1, compressedPayload: expected);

        using var reader = ArchiveReader.Open(Path.Combine(folder.Path, "data1.hdr"));
        var backend = Assert.IsType<InstallShieldBackend>(reader.Backend);
        var member = backend.OpenTacticsMember(Assert.Single(reader.ListFiles()));
        using (var stream = member.OpenRead())
        {
            stream.Position = 10_237;
            var crossBoundary = new byte[11];
            stream.ReadExactly(crossBoundary);
            Assert.Equal(expected.AsSpan(10_237, 11).ToArray(), crossBoundary);
        }

        var archive = PkZipParser.Parse("installer.bos", member.OpenRead);
        Assert.Equal(2, archive.Entries.Count);
        var missionRead = Task.Run(() => PkZipParser.Extract(archive, archive.Entries[0]));
        var localeRead = Task.Run(() => PkZipParser.Extract(archive, archive.Entries[1]));
        await Task.WhenAll(missionRead, localeRead);
        Assert.Equal(mission, await missionRead);
        Assert.Equal(locale, await localeRead);
    }

    private static void WriteSplitCabinet(string folder, uint lastFileIndex, byte[]? compressedPayload = null)
    {
        const int dataOffset = 0x600;
        var bytes = MinimalCabinet(InstallShieldCabinet.FlagInvalid | InstallShieldCabinet.FlagCompressed);
        if (compressedPayload is not null)
        {
            const int descriptor = 0x510;
            using var stored = new MemoryStream();
            using var writer = new BinaryWriter(stored);
            foreach (var chunk in compressedPayload.Chunk(10 * 1024))
            {
                using var compressed = new MemoryStream();
                using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
                {
                    deflate.Write(chunk);
                }
                writer.Write(checked((ushort)compressed.Length));
                writer.Write(compressed.ToArray());
            }

            Array.Resize(ref bytes, dataOffset + (int)stored.Length);
            stored.ToArray().CopyTo(bytes, dataOffset);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(descriptor + 8), InstallShieldCabinet.FlagCompressed);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 0x0a), (uint)compressedPayload.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 0x0e), (uint)stored.Length);
        }
        File.WriteAllBytes(Path.Combine(folder, "data1.hdr"), bytes[..dataOffset]);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(InstallShieldCabinet.CommonHeaderSize), dataOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(InstallShieldCabinet.CommonHeaderSize + 12), lastFileIndex);
        File.WriteAllBytes(Path.Combine(folder, "data1.cab"), bytes);
    }

    /// <summary>
    ///     An IS5 cabinet with one unnamed directory and two file descriptors: <c>A.TXT</c>, five stored bytes, and a
    ///     second whose name offset is the demo's 0xFE2206D8 and whose flags are <paramref name="placeholderFlags" />.
    ///     Layout: common header, an empty volume header, the descriptor at 0x200 (fixed fields only, every offset
    ///     list empty), the file table 0x300 past it, the data at 0x600.
    /// </summary>
    private static byte[] MinimalCabinet(ushort placeholderFlags)
    {
        const int descriptor = 0x200;
        const int tableOffset = 0x300;
        const int table = descriptor + tableOffset;
        const int data = 0x600;
        var bytes = new byte[data + 5];

        BinaryPrimitives.WriteUInt32LittleEndian(bytes, InstallShieldCabinet.Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0x01000004);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), descriptor);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), InstallShieldCabinet.CabDescriptorFixedSize);

        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 0x0c), tableOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 0x14), 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 0x1c), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(descriptor + 0x28), 2);

        // File table: the directory's name, then the two descriptors, every offset relative to the table.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table), 0x90);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 4), 0x10);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 8), 0x50);
        Encoding.ASCII.GetBytes("A.TXT").CopyTo(bytes, table + 0x91);

        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 0x10), 0x91);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 0x10 + 0x0a), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 0x10 + 0x0e), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 0x10 + 0x26), data);

        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(table + 0x50), 0xFE2206D8);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(table + 0x50 + 8), placeholderFlags);

        Encoding.ASCII.GetBytes("HELLO").CopyTo(bytes, data);
        return bytes;
    }
}

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of Redguard Disc 1's <c>DATA1.CAB</c>, staged by
///     extracting the CUE/BIN's ISO tree. The Steam install is the oracle: it ships the same game
///     data loose, so an extracted file that differs by a byte is a decoder bug, not a variant.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class RedguardCabinetRetailTests
{
    /// <summary>Files present both inside the cabinet and in the Steam install, spread across the tree.</summary>
    private static readonly string[] OracleFiles =
    [
        "WORLD.INI", "ENGLISH.RTX", "COMBAT.INI", "ITEM.INI",
        "maps/ISLAND.RGM", "maps/ISLAND.WLD", "3dart/BELLTOWR.ROB", "3dart/TEXTURE.352", "sound/MAIN.SFX"
    ];

    private static string RequireCabinet()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Path.Combine(RepositoryRoot(), "Sample", "Builds",
            "The Elder Scrolls Adventures - Redguard (1998-7-24, PC - Final)", "Disc 1 (Install)", "iso", "DATA1.CAB");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("Redguard Disc 1 DATA1.CAB"));
        return path;
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "BethesdaMultitool.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ??
               throw new InvalidOperationException("BethesdaMultitool.slnx not found above the test binary.");
    }

    [Fact]
    public void CabinetListsTheWholeInstallIncludingTheThreeDfxArt()
    {
        using var cabinet = ArchiveReader.Open(RequireCabinet());

        Assert.Equal("InstallShield CAB", cabinet.FormatName);
        var entries = cabinet.ListFiles();
        Assert.Equal(1666, entries.Count);

        // The 3dfx art the Steam release omits — the reason this cabinet had to be read at all.
        var texbsi = entries.Where(e => e.FullPath.Contains("fxart", StringComparison.OrdinalIgnoreCase) &&
                                        e.Name.StartsWith("TEXBSI.", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.Equal(415, texbsi.Count);

        // And the software tree beside it.
        Assert.Contains(entries, e => e.FullPath.Equals("3dart/TEXTURE.352", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(entries, e => e.Name.Equals("WORLD.INI", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ExtractedFilesAreByteIdenticalToTheSteamInstall()
    {
        var cabinetPath = RequireCabinet();
        var steam = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(steam is null, RealAssetPaths.SkipMessage("Redguard"));

        using var cabinet = ArchiveReader.Open(cabinetPath);

        // ⚑ The cabinet lists two paths twice (rg3dfx.pif among them), which is why 1,666 entries
        // extract to 1,664 files — the installer would have written each twice. Group rather than
        // key, so the duplication is a recorded fact instead of an exception.
        var entries = cabinet.ListFiles()
            .GroupBy(e => e.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(2, cabinet.ListFiles().Count - entries.Count);

        var compared = 0;
        foreach (var relative in OracleFiles)
        {
            var loose = Path.Combine(steam, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(loose) || !entries.TryGetValue(relative, out var entry))
            {
                continue;
            }

            var fromCabinet = cabinet.ReadFile(entry.FullPath);
            Assert.NotNull(fromCabinet);
            var fromDisk = File.ReadAllBytes(loose);

            Assert.Equal(fromDisk.Length, fromCabinet.Length);
            var difference = fromDisk.AsSpan().CommonPrefixLength(fromCabinet);
            Assert.True(difference == fromDisk.Length, $"{relative} first differs at byte {difference}");
            compared++;
        }

        // ENGLISH.RTX alone is 184 MB, so this is a real end-to-end decompression check.
        Assert.True(compared >= 5, $"only {compared} of the {OracleFiles.Length} oracle files were comparable");
    }
}
