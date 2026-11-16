using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.InstallShield;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.InstallShield;

/// <summary>
///     The InstallShield 6 and 9 set reader on hand-laid sets (<see cref="InstallShieldSetFixture" />). F1 ("basic"):
///     one volume holding a stored file, a compressed file, an empty file, an invalid placeholder and a loose setup
///     file, in three groups with three kinds of target. F2 ("span"): one compressed file of three stored-deflate
///     chunks (65,657 stored bytes, 65,636 expanded) cut across two volumes at a chosen boundary. FV3: the same file
///     over three volumes, the middle one holding only its middle (the Oblivion data4.cab shape).
/// </summary>
public sealed class InstallShieldSetTests : IDisposable
{
    private const int SpanExpanded = 65_636;
    private const int SpanStoredLength = 65_657;

    /// <summary>The MD5 of the pattern, computed outside the reader (Python hashlib, 2026-11-16).</summary>
    private const string PatternMd5 = "e4cfc0a6c017070dfa51eb1c2ee6ddd6";

    private static readonly byte[] Hello = "HELLO"u8.ToArray();
    private static readonly byte[] ThousandA = Enumerable.Repeat((byte)'A', 1000).ToArray();
    private static readonly byte[] World = "WORLD!"u8.ToArray();
    private static readonly byte[] UserBytes = "USER"u8.ToArray();

    /// <summary>A folder listing: two volumes of stem "data" (1 and 3) among names that are not its volumes.</summary>
    private static readonly string[] ListingNames =
    [
        "data1.cab",
        "data3.cab",
        "data01.cab",
        "data.cab",
        "engine32.cab",
        "other2.cab",
        "data1.hdr",
        "data2.cab.bak"
    ];

    private static readonly int[] ListedVolumes =
    [
        1,
        3
    ];

    /// <summary>The span file's content: byte i is i % 251, 65,636 bytes.</summary>
    private static readonly byte[] Pattern = Enumerable.Range(0, SpanExpanded).Select(static i => (byte)(i % 251))
        .ToArray();

    /// <summary>Bytes 32,760 .. 32,775 of the pattern: 32,760 % 251 = 130 = 0x82, across the chunk 0/1 edge.</summary>
    private static readonly byte[] BytesAt32760 = Convert.FromHexString("82838485868788898A8B8C8D8E8F9091");

    /// <summary>Bytes 65,530 .. 65,545 of the pattern: 65,530 % 251 = 19 = 0x13, across the chunk 1/2 edge.</summary>
    private static readonly byte[] BytesAt65530 = Convert.FromHexString("131415161718191A1B1C1D1E1F202122");

    private static readonly string[] BasicPaths =
    [
        "Data Files/A.TXT",
        "Sub/B.BIN",
        "_InstallShield/SUPPORTDIR/{0000}/C.DLL"
    ];

    private static readonly long[] BasicSizes =
    [
        5,
        1000,
        0
    ];

    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
            catch (UnauthorizedAccessException)
            {
                // Temp cleanup only.
            }
        }
    }

    [Theory]
    [InlineData(0x0100600Cu, "InstallShield 6 CAB")]
    [InlineData(0x01009500u, "InstallShield 9 CAB")]
    public void ListsTheInstallTreeByGroupTarget(uint version, string formatName)
    {
        var header = Write(Basic(version));

        using var handle = ArchiveReader.Open(header);

        var entries = handle.ListFiles();
        Assert.Equal(BasicPaths, entries.Select(static e => e.FullPath).ToArray());
        Assert.Equal(BasicSizes, entries.Select(static e => e.Size).ToArray());
        Assert.Equal(3, handle.TotalFiles);
        Assert.Equal(formatName, handle.FormatName);
        var directory = Path.GetDirectoryName(header)!;
        var expectedSize = new FileInfo(header).Length + new FileInfo(Path.Combine(directory, "data1.cab")).Length;
        Assert.Equal(expectedSize, handle.ContainerSizeBytes);
    }

    [Fact]
    public void ExtractsStoredAndCompressedFiles()
    {
        using var handle = ArchiveReader.Open(Write(Basic()));

        Assert.Equal("HELLO", Encoding.ASCII.GetString(handle.ReadFile("Data Files/A.TXT")!));
        Assert.Equal(ThousandA, handle.ReadFile("Sub/B.BIN"));
        Assert.Empty(handle.ReadFile("_InstallShield/SUPPORTDIR/{0000}/C.DLL")!);
    }

    [Fact]
    public void OpensFromAVolumeAsFromItsHeader()
    {
        var header = Write(Basic());

        using var handle = ArchiveReader.Open(Path.Combine(Path.GetDirectoryName(header)!, "data1.cab"));

        Assert.Equal(BasicPaths, handle.ListFiles().Select(static e => e.FullPath).ToArray());
    }

    [Fact]
    public void AVolumeWithoutItsHeaderIsAStatedDecline()
    {
        var header = Write(Basic());
        File.Delete(header);

        var error = Assert.Throws<InvalidDataException>(
            () => ArchiveReader.Open(Path.Combine(Path.GetDirectoryName(header)!, "data1.cab")));

        Assert.Contains("data1.hdr", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherVersionsStayWithTheInstallShield5Reader()
    {
        var header = Write(Basic(0x01007000));

        var error = Assert.Throws<InvalidDataException>(() => ArchiveReader.Open(header));

        Assert.Contains("InstallShield 7", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(40_000)]
    [InlineData(32_776)]
    public void AFileSpanningTwoVolumesExtractsWhole(int boundary)
    {
        Assert.Equal(SpanStoredLength, SpanStored().Length);
        using var handle = ArchiveReader.Open(Write(TwoVolumes(boundary)));

        var bytes = handle.ReadFile("D.BIN");

        Assert.NotNull(bytes);
        Assert.Equal(Pattern, bytes);
        Assert.Equal(PatternMd5, Convert.ToHexStringLower(InstallShieldSetFixture.Md5Of(bytes)));
    }

    [Fact]
    public void AMiddleVolumeHoldingOnlyTheFileUsesItsLastSlice()
    {
        using var handle = ArchiveReader.Open(Write(ThreeVolumes()));

        Assert.Equal(Pattern, handle.ReadFile("D.BIN"));
    }

    [Fact]
    public async Task AMissingVolumeIsAStatedDeclineThatWritesNothing()
    {
        var header = Write(TwoVolumes(40_000));
        var directory = Path.GetDirectoryName(header)!;
        File.Delete(Path.Combine(directory, "data2.cab"));
        var output = Path.Combine(directory, "out");

        using var handle = ArchiveReader.Open(header);
        var entry = Assert.Single(handle.ListFiles());
        Assert.Equal("D.BIN", entry.FullPath);

        var error = Assert.Throws<InvalidDataException>(() => handle.Extract(entry));
        Assert.Contains("data2.cab", error.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidDataException>(() => handle.ExtractToDiskAsync(entry, output));
        Assert.False(File.Exists(Path.Combine(output, "D.BIN")));
    }

    [Fact]
    public void OpenReadSeeksAcrossChunks()
    {
        using var handle = ArchiveReader.Open(Write(TwoVolumes(40_000)));
        var entry = Assert.Single(handle.ListFiles());

        using var stream = handle.Backend.OpenRead(entry);

        Assert.True(stream.CanSeek);
        Assert.Equal(SpanExpanded, stream.Length);
        var buffer = new byte[16];
        stream.Seek(32_760, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        Assert.Equal(BytesAt32760, buffer);

        stream.Seek(65_530, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        Assert.Equal(BytesAt65530, buffer);

        stream.Seek(65_632, SeekOrigin.Begin);
        Assert.Equal(4, ReadToEnd(stream, buffer));

        stream.Seek(SpanExpanded, SeekOrigin.Begin);
        Assert.Equal(0, stream.Read(buffer));
    }

    [Fact]
    public void ReadsTheDataOffsetAsSixtyFourBits()
    {
        var fixture = Basic();
        fixture.Files[0] = fixture.Files[0] with { Offset = 0x1_0000_0200 };
        var header = Write(fixture);

        var error = Assert.Throws<InvalidDataException>(() => ArchiveReader.Open(header));

        Assert.Contains("0x100000200", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AShortChunkBeforeTheLastIsRefused()
    {
        var data = Pattern[..32_868];
        var stored = InstallShieldSetFixture.Chunked(
            InstallShieldSetFixture.StoredDeflateChunk(data.AsSpan(0, 100)),
            InstallShieldSetFixture.StoredDeflateChunk(data.AsSpan(100)));
        var fixture = new InstallShieldSetFixture();
        fixture.Groups.Add(("Data", "<TARGETDIR>", 0, 0));
        fixture.Files.Add(new FixtureFile("E.BIN", 0, 4, 32_868, stored.Length, 512, 1,
            InstallShieldSetFixture.Md5Of(data)));
        fixture.Volumes.Add(new FixtureVolume(stored, 0, 0, 0, 0, 0, 0, 0, 0));

        using var handle = ArchiveReader.Open(Write(fixture));
        var entry = Assert.Single(handle.ListFiles());

        var error = Assert.Throws<InvalidDataException>(() => handle.Extract(entry));
        Assert.Contains("chunk 0 expanded to 100 bytes", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnMd5MismatchIsRefused()
    {
        var fixture = Basic();
        fixture.Files[0] = fixture.Files[0] with { Md5 = new byte[16] };

        using var handle = ArchiveReader.Open(Write(fixture));

        var error = Assert.Throws<InvalidDataException>(() => handle.ReadFile("Data Files/A.TXT"));
        Assert.Contains("MD5", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData((ushort)0x0002, "0x0002")]
    [InlineData((ushort)0x0010, "0x0010")]
    [InlineData((ushort)0x0001, "stored")]
    public void DeclinesAreStatedWithTheirValue(ushort flags, string expected)
    {
        var fixture = Basic();
        fixture.Files[0] = fixture.Files[0] with { Flags = flags };

        using var handle = ArchiveReader.Open(Write(fixture));
        var entry = handle.FindEntry("Data Files/A.TXT");
        Assert.NotNull(entry);

        var error = Assert.Throws<InvalidDataException>(() => handle.Extract(entry));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0x200L, true)]
    [InlineData(0x201L, false)]
    public void ALinkedEntryReadsItsSharedData(long offset, bool shared)
    {
        var fixture = Basic();
        fixture.Groups[2] = ("Support", @"<SUPPORTDIR>\{0000}", 2, 5);
        fixture.Files.Add(fixture.Files[0] with { Name = "A2.TXT", Offset = offset, LinkPrevious = 0, LinkFlags = 1 });

        using var handle = ArchiveReader.Open(Write(fixture));
        var entry = handle.FindEntry("_InstallShield/SUPPORTDIR/{0000}/A2.TXT");
        Assert.NotNull(entry);

        if (shared)
        {
            Assert.Equal("HELLO", Encoding.ASCII.GetString(handle.Extract(entry)));
        }
        else
        {
            var error = Assert.Throws<InvalidDataException>(() => handle.Extract(entry));
            Assert.Contains("links to entry 0", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ExtractBoundedRefusesBeforeReading()
    {
        using var handle = ArchiveReader.Open(Write(TwoVolumes(40_000)));
        var entry = Assert.Single(handle.ListFiles());

        Assert.Throws<InvalidDataException>(
            () => ((IBoundedArchiveBackend)handle.Backend).ExtractBounded(entry, SpanExpanded - 1));
    }

    [Fact]
    public void AFileInTwoGroupsRefusesTheSet()
    {
        var fixture = Basic();
        fixture.Groups.Clear();
        fixture.Groups.Add(("Data Files", @"<TARGETDIR>\Data Files", 0, 1));
        fixture.Groups.Add(("Support", @"<SUPPORTDIR>\{0000}", 1, 4));
        var header = Write(fixture);

        var error = Assert.Throws<InvalidDataException>(() => ArchiveReader.Open(header));

        Assert.Contains("'Data Files'", error.Message, StringComparison.Ordinal);
        Assert.Contains("'Support'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ASharedInstallPathExtractsTheLastEntryInEitherOrder(bool lastFirst, bool overwrite)
    {
        var header = Write(SharedPath());
        var output = Path.Combine(Path.GetDirectoryName(header)!, "out");
        using var handle = ArchiveReader.Open(header);
        var entries = handle.ListFiles();
        Assert.Equal(2, entries.Count);
        Assert.Equal(entries[0].FullPath, entries[1].FullPath);

        var order = lastFirst ? new[] { entries[1], entries[0] } : new[] { entries[0], entries[1] };
        var written = new List<bool>();
        foreach (var entry in order)
        {
            written.Add(await handle.ExtractToDiskAsync(entry, output, overwrite));
        }

        var token = TestContext.Current.CancellationToken;
        Assert.Equal(World, await File.ReadAllBytesAsync(SharedTarget(output), token));
        Assert.Equal(1, written.Count(static w => w));
    }

    [Fact]
    public async Task ASharedInstallPathExtractedConcurrentlyLeavesTheLastEntry()
    {
        var header = Write(SharedPath());
        var directory = Path.GetDirectoryName(header)!;
        using var handle = ArchiveReader.Open(header);
        var entries = handle.ListFiles();

        for (var round = 0; round < 16; round++)
        {
            var output = Path.Combine(directory, $"out{round}");
            var token = TestContext.Current.CancellationToken;
            var first = Task.Run(() => handle.ExtractToDiskAsync(entries[0], output, round % 2 == 1), token);
            var second = Task.Run(() => handle.ExtractToDiskAsync(entries[1], output, round % 2 == 1), token);

            var results = await Task.WhenAll(first, second);

            Assert.Equal(1, results.Count(static w => w));
            Assert.Equal(World, await File.ReadAllBytesAsync(SharedTarget(output), token));
        }
    }

    [Fact]
    public async Task AnExistingFileIsKeptWhenNotOverwriting()
    {
        var header = Write(Basic());
        var output = Path.Combine(Path.GetDirectoryName(header)!, "out");
        var target = Path.Combine(output, "Data Files", "A.TXT");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllBytesAsync(target, UserBytes, TestContext.Current.CancellationToken);
        using var handle = ArchiveReader.Open(header);

        var written = await handle.ExtractToDiskAsync(handle.FindEntry("Data Files/A.TXT")!, output);

        Assert.False(written);
        Assert.Equal(UserBytes, await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFailedOpenDeletesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The open fails through a Windows sharing mode.");
        var header = Write(Basic());
        var output = Path.Combine(Path.GetDirectoryName(header)!, "out");
        var target = Path.Combine(output, "Data Files", "A.TXT");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await File.WriteAllBytesAsync(target, UserBytes, TestContext.Current.CancellationToken);
        using var handle = ArchiveReader.Open(header);
        var entry = handle.FindEntry("Data Files/A.TXT")!;

        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => handle.ExtractToDiskAsync(entry, output, true));
        }

        Assert.Equal(UserBytes, await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ACorruptVolumeNumberIsADeclineNotAProbe()
    {
        var fixture = Basic();
        fixture.Files[0] = fixture.Files[0] with { Volume = 0xFFFF };
        var header = Write(fixture);

        using (var set = InstallShieldSet.Open(header))
        {
            Assert.Single(set.Volumes);
        }

        using var handle = ArchiveReader.Open(header);
        var entry = handle.FindEntry("Data Files/A.TXT");
        Assert.NotNull(entry);
        var error = Assert.Throws<InvalidDataException>(() => handle.Extract(entry));
        Assert.Contains("data65535.cab", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void VolumesComeFromOneListingOfTheFolder()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"installshield-set-{Guid.NewGuid():N}");
        _directories.Add(directory);
        Directory.CreateDirectory(directory);
        foreach (var name in ListingNames)
        {
            File.WriteAllBytes(Path.Combine(directory, name), []);
        }

        var volumes = InstallShieldSet.VolumePathsIn(directory, "data");

        Assert.Equal(ListedVolumes, volumes.Keys.ToArray());
        Assert.Equal("data3.cab", Path.GetFileName(volumes[3]));
    }

    [Fact]
    public void AStreamAfterDisposeRefusesEveryRead()
    {
        using var handle = ArchiveReader.Open(Write(TwoVolumes(40_000)));
        var stream = handle.Backend.OpenRead(Assert.Single(handle.ListFiles()));
        var buffer = new byte[16];
        Assert.Equal(16, stream.Read(buffer));

        stream.Dispose();

        Assert.False(stream.CanRead);
        Assert.False(stream.CanSeek);
        Assert.Throws<ObjectDisposedException>(() => stream.Read(buffer));
        Assert.Throws<ObjectDisposedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.Throws<ObjectDisposedException>(() => stream.Position = 0);
    }

    [Theory]
    [InlineData(@"<TARGETDIR>\Data Files", @"Cr\alit", "a.wav", @"Data Files\Cr\alit\a.wav")]
    [InlineData("<TARGETDIR>", "", "Morrowind.exe", "Morrowind.exe")]
    [InlineData("<WINSYSDIR>", "", "x.dll", @"_InstallShield\WINSYSDIR\x.dll")]
    [InlineData(null, "d", "n", @"_InstallShield\Ungrouped\d\n")]
    internal void InstallPathOfMapsTokens(string? target, string directory, string name, string expected)
    {
        Assert.Equal(expected, InstallShieldSet.InstallPathOf(target, directory, name));
    }

    /// <summary>
    ///     F1: directories "" and "Sub"; groups "Data Files" (file 0, <c>&lt;TARGETDIR&gt;\Data Files</c>), "App"
    ///     (file 1, <c>&lt;TARGETDIR&gt;</c>), "Support" (files 2-4, <c>&lt;SUPPORTDIR&gt;\{0000}</c>). data1.cab
    ///     holds "HELLO" at 0x200 and then the one-chunk compressed form of 1,000 'A' at 0x205.
    /// </summary>
    private static InstallShieldSetFixture Basic(uint version = 0x0100600C)
    {
        var compressed = InstallShieldSetFixture.Chunked(InstallShieldSetFixture.CompressedChunk(ThousandA));
        var fixture = new InstallShieldSetFixture { Version = version };
        fixture.Directories.Add("Sub");
        fixture.Groups.Add(("Data Files", @"<TARGETDIR>\Data Files", 0, 0));
        fixture.Groups.Add(("App", "<TARGETDIR>", 1, 1));
        fixture.Groups.Add(("Support", @"<SUPPORTDIR>\{0000}", 2, 4));
        fixture.Files.Add(new FixtureFile("A.TXT", 0, 0, 5, 5, 0x200, 1, InstallShieldSetFixture.Md5Of(Hello)));
        fixture.Files.Add(new FixtureFile("B.BIN", 1, 4, 1000, compressed.Length, 0x205, 1,
            InstallShieldSetFixture.Md5Of(ThousandA)));
        fixture.Files.Add(new FixtureFile("C.DLL", 0, 4, 0, 0, 0x205 + compressed.Length, 1,
            InstallShieldSetFixture.Md5Of(ReadOnlySpan<byte>.Empty)));
        fixture.Files.Add(new FixtureFile("", 0, 0x000C, 0, 0, 0x205 + compressed.Length, 1, new byte[16]));
        fixture.Files.Add(new FixtureFile("setup.inx", 0, 0, 3, 3, 0, 0, new byte[16]));
        fixture.Volumes.Add(new FixtureVolume([.. Hello, .. compressed], 0, 4, 0, 0, 0, 0, 0, 0));
        return fixture;
    }

    /// <summary>The span file's stored form, three stored-deflate chunks: 2 x (2 + 5 + 32,768) + 2 + 5 + 100.</summary>
    private static byte[] SpanStored()
    {
        return InstallShieldSetFixture.Chunked(
            InstallShieldSetFixture.StoredDeflateChunk(Pattern.AsSpan(0, 32_768)),
            InstallShieldSetFixture.StoredDeflateChunk(Pattern.AsSpan(32_768, 32_768)),
            InstallShieldSetFixture.StoredDeflateChunk(Pattern.AsSpan(65_536)));
    }

    /// <summary>
    ///     Two entries with one install path, <c>Data Files\A.TXT</c>, and different bytes: file 0 "HELLO" at 0x200,
    ///     file 1 "WORLD!" at 0x205. By our rule the LAST (file 1) provides the extracted file.
    /// </summary>
    private static InstallShieldSetFixture SharedPath()
    {
        var fixture = new InstallShieldSetFixture();
        fixture.Groups.Add(("Data Files", @"<TARGETDIR>\Data Files", 0, 1));
        fixture.Files.Add(new FixtureFile("A.TXT", 0, 0, 5, 5, 0x200, 1, InstallShieldSetFixture.Md5Of(Hello)));
        fixture.Files.Add(new FixtureFile("A.TXT", 0, 0, 6, 6, 0x205, 1, InstallShieldSetFixture.Md5Of(World)));
        fixture.Volumes.Add(new FixtureVolume([.. Hello, .. World], 0, 1, 0, 0, 0, 0, 0, 0));
        return fixture;
    }

    private static string SharedTarget(string output)
    {
        return Path.Combine(output, "Data Files", "A.TXT");
    }

    /// <summary>
    ///     F2: D.BIN (flags 5) starts in data1.cab at 512 as its "last" slice of <paramref name="boundary" /> bytes
    ///     and continues in data2.cab at 512 as its "first" slice of the rest.
    /// </summary>
    private static InstallShieldSetFixture TwoVolumes(int boundary)
    {
        var stored = SpanStored();
        var fixture = SpanFile();
        fixture.Volumes.Add(new FixtureVolume(stored[..boundary], 0, 0, 0, 0, 0, 512, SpanExpanded, boundary));
        fixture.Volumes.Add(new FixtureVolume(stored[boundary..], 0, 0, 512, SpanExpanded,
            SpanStoredLength - boundary, 0, 0, 0));
        return fixture;
    }

    /// <summary>
    ///     FV3: 20,000 stored bytes in data1.cab, 30,000 in data2.cab (its "last" slice; first offset 0), 15,657 in
    ///     data3.cab.
    /// </summary>
    private static InstallShieldSetFixture ThreeVolumes()
    {
        var stored = SpanStored();
        var fixture = SpanFile();
        fixture.Volumes.Add(new FixtureVolume(stored[..20_000], 0, 0, 0, 0, 0, 512, SpanExpanded, 20_000));
        fixture.Volumes.Add(new FixtureVolume(stored[20_000..50_000], 0, 0, 0, 0, 0, 512, SpanExpanded, 30_000));
        fixture.Volumes.Add(new FixtureVolume(stored[50_000..], 0, 0, 512, SpanExpanded, 15_657, 0, 0, 0));
        return fixture;
    }

    private static InstallShieldSetFixture SpanFile()
    {
        var fixture = new InstallShieldSetFixture();
        fixture.Groups.Add(("Data", "<TARGETDIR>", 0, 0));
        fixture.Files.Add(new FixtureFile("D.BIN", 0, 5, SpanExpanded, SpanStoredLength, 512, 1,
            InstallShieldSetFixture.Md5Of(Pattern)));
        return fixture;
    }

    private static int ReadToEnd(Stream stream, byte[] buffer)
    {
        var total = 0;
        for (var guard = 0; guard < buffer.Length; guard++)
        {
            var read = stream.Read(buffer, total, buffer.Length - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private string Write(InstallShieldSetFixture fixture)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"installshield-set-{Guid.NewGuid():N}");
        _directories.Add(directory);
        return fixture.Write(directory);
    }
}
