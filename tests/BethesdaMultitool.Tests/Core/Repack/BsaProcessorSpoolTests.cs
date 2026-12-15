// SPDX-License-Identifier: 0BSD

using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Repack;
using BethesdaMultitool.Core.Repack.Processors;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Media.Images;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Repack;

/// <summary>Serializes process-wide retained-memory and temporary-file observations.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BsaProcessorSpoolCollection
{
    public const string Name = "BsaProcessorSpool";
}

/// <summary>Exercises the actual repacker with bounded synthetic archives and real converters.</summary>
[Collection(BsaProcessorSpoolCollection.Name)]
public sealed class BsaProcessorSpoolTests
{
    /// <summary>File regions preserve converted meshes, original fallbacks, empty files and writer bytes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Roundtrip_preserves_conversion_fallbacks_and_original_registration_order(bool compressed)
    {
        using var files = new Fixture();
        var bigEndian = BigEndianNifBuilder.Build();
        var conversion = NifConverter.Convert(bigEndian);
        Assert.True(conversion.Success, conversion.ErrorMessage);
        var littleEndian = Assert.IsType<byte[]>(conversion.OutputData);
        Assert.NotEqual(bigEndian, littleEndian);
        (string Path, byte[] Data)[] entries =
        [
            (@"meshes\converted.nif", bigEndian),
            (@"meshes\already.nif", littleEndian),
            (@"meshes\broken.nif", [1, 2, 3]),
            (@"meshes\broken.kf", [4, 5]),
            (@"meshes\broken.psa", [6]),
            (@"textures\broken.ddx", [7, 8, 9]),
            (@"menus\empty.xml", []),
            (@"misc\literal.bin", [10, 11, 12, 13])
        ];
        files.Write(entries, compressed);
        var spools = new SpoolObservation();
        var reports = new Reports(_ => spools.Capture());

        Assert.Equal(1, await new BsaProcessor().ProcessAsync(files.Options, reports,
            TestContext.Current.CancellationToken));

        // The source's folder/file order, rather than an independently sorted staging list,
        // remains the registration order for both the old and the file-backed writers.
        using var source = new BsaExtractor(files.Input);
        var expectedEntries = source.Archive.AllFiles.Select(file =>
            (file.FullPath, file.FullPath == @"meshes\converted.nif" ? littleEndian : source.ExtractFile(file))).ToArray();
        using var expectedWriter = BsaWriter.CreateWithAutoFlags(expectedEntries.Select(entry => entry.FullPath));
        foreach (var (path, data) in expectedEntries) expectedWriter.AddFile(path, data);
        using var expected = new MemoryStream();
        expectedWriter.Write(expected, TestContext.Current.CancellationToken);
        Assert.Equal(expected.ToArray(), await File.ReadAllBytesAsync(files.Output,
            TestContext.Current.CancellationToken));
        using var archive = ArchiveReader.Open(files.Output);
        Assert.Equal(entries.Length, archive.TotalFiles);
        foreach (var (path, data) in entries)
            Assert.Equal(path == @"meshes\converted.nif" ? littleEndian : data, archive.ReadFile(path));
        string[] unconverted =
        [
            @"synthetic.bsa\meshes\broken.kf", @"synthetic.bsa\meshes\broken.nif", @"synthetic.bsa\meshes\broken.psa",
            @"synthetic.bsa\textures\broken.ddx"
        ];
        Assert.Equal(unconverted, reports.Items.SelectMany(static report => report.UnconvertedFiles).ToArray());
        Assert.True(Assert.Single(reports.Items, static report => report.IsComplete).Success);
        spools.AssertDisposed();
    }

    /// <summary>A same-basename texture in another folder cannot supply the normal's mask.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Ddx_companions_use_full_paths_and_preserve_missing_or_invalid_fallback(int companion)
    {
        using var files = new Fixture();
        var entries = new List<(string Path, byte[] Data)>
        {
            (@"textures\target\wall_n.ddx", Normal()),
            (@"textures\other\wall_s.ddx", Specular(30))
        };
        if (companion != 1)
            entries.Add((@"textures\target\WALL_S.ddx", companion switch
            {
                2 => [1, 2, 3],
                3 => Specular(200, 32),
                _ => Specular(200)
            }));
        files.Write(entries);
        var spools = new SpoolObservation();
        var reports = new Reports(_ => spools.Capture());

        Assert.Equal(1, await new BsaProcessor().ProcessAsync(files.Options, reports,
            TestContext.Current.CancellationToken));

        using var archive = ArchiveReader.Open(files.Output);
        var normal = archive.ReadFile(@"textures\target\wall_n.dds");
        Assert.Equal(companion == 0 ? "DXT5"u8.ToArray() : "DXT1"u8.ToArray(), normal[84..88]);
        using var encoded = new MemoryStream(normal, writable: false);
        var decoded = DdsImageDecoder.Decode(encoded, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(64, decoded.Width);
        Assert.Equal(64, decoded.Height);
        var pixels = decoded.Pixels.ToArray();
        for (var offset = 3; offset < pixels.Length; offset += 4)
            if (companion == 0) Assert.InRange((int)pixels[offset], 192, 208);
            else Assert.Equal(255, pixels[offset]);
        if (companion == 2)
            Assert.Equal(new byte[] { 1, 2, 3 }, archive.ReadFile(@"textures\target\wall_s.ddx"));
        Assert.True(Assert.Single(reports.Items, static report => report.IsComplete).Success);
        spools.AssertDisposed();
    }

    /// <summary>Cancellation drains workers and releases both sealed and unfinished phase spools.</summary>
    [Theory]
    [InlineData("Extracting 2/2")]
    [InlineData("Converting 1 texture files...")]
    [InlineData("Textures 1/1")]
    [InlineData("Meshes 1/1")]
    public async Task Cancellation_releases_phase_spools_without_publishing_success(string checkpoint)
    {
        using var files = new Fixture();
        files.Write([(@"textures\wall_n.ddx", Normal()), (@"meshes\head.nif", BigEndianNifBuilder.Build())]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var spools = new SpoolObservation();
        var reports = new Reports(report =>
        {
            spools.Capture();
            if (report.Message == "synthetic.bsa: " + checkpoint) cancellation.Cancel();
        });

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new BsaProcessor().ProcessAsync(files.Options, reports, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.DoesNotContain(reports.Items, static report => report.IsComplete);
        Assert.DoesNotContain(reports.Items, static report => report.Message?.StartsWith("Failed:", StringComparison.Ordinal) == true);
        Assert.False(File.Exists(files.Output));
        spools.AssertDisposed();
    }

    /// <summary>A failed private staging read is an archive failure, not a codec fallback.</summary>
    [Fact]
    public async Task Staging_read_failure_does_not_publish_original_bytes_as_a_successful_conversion()
    {
        using var files = new Fixture();
        files.Write([(@"textures\broken.ddx", [1, 2, 3])]);
        var spools = new SpoolObservation();
        string? removed = null;
        var reports = new Reports(report =>
        {
            spools.Capture();
            if (report.Message != "synthetic.bsa: Converting 1 texture files...") return;
            // Only this operation's unique delete-on-close files are eligible. The sealed
            // original is the sole nonempty spool; deleting it forces the next region open to fail.
            removed = Assert.Single(spools.Paths, static path => new FileInfo(path).Length > 0);
            File.Delete(removed);
        });

        Assert.Equal(0, await new BsaProcessor().ProcessAsync(files.Options, reports,
            TestContext.Current.CancellationToken));

        Assert.NotNull(removed);
        Assert.False(Assert.Single(reports.Items, static report => report.IsComplete).Success);
        Assert.Contains(reports.Items, static report => report.Message?.StartsWith("Failed:", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(reports.Items, static report => report.Message?.Contains(": Writing ", StringComparison.Ordinal) == true);
        Assert.False(File.Exists(files.Output));
        spools.AssertDisposed();
    }

    /// <summary>Deferred-writer failure still releases every conversion spool.</summary>
    [Fact]
    public async Task Output_failure_releases_original_and_converted_regions()
    {
        using var files = new Fixture();
        files.Write([(@"textures\wall_n.ddx", Normal()), (@"meshes\head.nif", BigEndianNifBuilder.Build())]);
        Directory.CreateDirectory(files.Output);
        var spools = new SpoolObservation();
        var reports = new Reports(_ => spools.Capture());

        Assert.Equal(0, await new BsaProcessor().ProcessAsync(files.Options, reports,
            TestContext.Current.CancellationToken));

        Assert.Contains(reports.Items, static report => report.Message == "synthetic.bsa: Writing 2/2");
        Assert.False(Assert.Single(reports.Items, static report => report.IsComplete).Success);
        spools.AssertDisposed();
    }

    /// <summary>The final extraction boundary cannot retain the archive's aggregate payload arrays.</summary>
    [Fact]
    public async Task Extraction_retained_managed_memory_is_not_the_sum_of_all_archive_entries()
    {
        using var files = new Fixture();
        const int entries = 32;
        const int entryBytes = 1024 * 1024;
        files.WriteRepeated(entries, entryBytes);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var spools = new SpoolObservation();
        long? retainedGrowth = null;
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var reports = new Reports(report =>
        {
            if (report.Message != "synthetic.bsa: Extracting 32/32") return;
            spools.Capture();
            retainedGrowth = GC.GetTotalMemory(forceFullCollection: true) - baseline;
            cancellation.Cancel();
        });

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new BsaProcessor().ProcessAsync(files.Options, reports, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.NotNull(retainedGrowth);
        // The former allFiles list retains at least 32 MiB here. Twelve MiB permits the
        // active extraction buffer, staging buffers, metadata and runtime bookkeeping.
        Assert.True(retainedGrowth.GetValueOrDefault(long.MaxValue) < 12L * 1024 * 1024,
            $"Retained managed growth was {retainedGrowth:N0} bytes.");
        Assert.DoesNotContain(reports.Items, static report => report.IsComplete);
        Assert.False(File.Exists(files.Output));
        spools.AssertDisposed();
    }

    private static byte[] Normal() => SyntheticDdxFiles.Build("3XDR", 64, 64, SyntheticDdxFiles.Ati2,
        ConstantBlocks(64, 16, 128));

    private static byte[] Specular(byte value, int size = 64) => SyntheticDdxFiles.Build("3XDR", size, size,
        SyntheticDdxFiles.Ati1, ConstantBlocks(size, 8, value));

    // Equal BC4 endpoints and zero selectors encode a literal constant channel. Equal
    // endpoint bytes survive the 360 16-bit swap; identical blocks also survive untile.
    private static byte[] ConstantBlocks(int size, int blockBytes, byte value)
    {
        var bytes = new byte[size / 4 * (size / 4) * blockBytes];
        for (var offset = 0; offset < bytes.Length; offset += 8)
            bytes[offset] = bytes[offset + 1] = value;
        return bytes;
    }

    private sealed class Reports(Action<RepackerProgress> callback) : IProgress<RepackerProgress>
    {
        internal ConcurrentQueue<RepackerProgress> Items { get; } = new();
        public void Report(RepackerProgress value)
        {
            Items.Enqueue(value);
            callback(value);
        }
    }

    private sealed class SpoolObservation
    {
        private readonly HashSet<string> _before = Directory.GetFiles(Path.GetTempPath(), "bmt-assets-*.tmp")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> Paths { get; } = new(StringComparer.OrdinalIgnoreCase);

        internal void Capture()
        {
            foreach (var path in Directory.GetFiles(Path.GetTempPath(), "bmt-assets-*.tmp"))
                if (!_before.Contains(path)) Paths.Add(path);
        }

        internal void AssertDisposed()
        {
            Assert.NotEmpty(Paths);
            Assert.All(Paths, static path => Assert.False(File.Exists(path), $"Staging owner leaked: {path}"));
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("bmt-repack-spool-").FullName;
        internal string Input => Path.Combine(_root, "source", "Data", "synthetic.bsa");
        internal string Output => Path.Combine(_root, "output", "Data", "synthetic.bsa");
        internal RepackerOptions Options => new()
        {
            SourceFolder = Path.Combine(_root, "source"), OutputFolder = Path.Combine(_root, "output")
        };

        internal Fixture() => Directory.CreateDirectory(Path.GetDirectoryName(Input)!);

        internal void Write(IEnumerable<(string Path, byte[] Data)> entries, bool compressed = false)
        {
            using var writer = new BsaWriter(compressed);
            foreach (var (path, data) in entries) writer.AddFile(path, data);
            writer.Write(Input, TestContext.Current.CancellationToken);
        }

        internal void WriteRepeated(int count, int bytes)
        {
            var source = Path.Combine(_root, "one-entry.bin");
            using (var data = File.Create(source)) data.SetLength(bytes);
            using var writer = new BsaWriter(compressFiles: false);
            for (var index = 0; index < count; index++)
                writer.AddFileFromDisk($@"misc\entry{index:D3}.bin", source);
            writer.Write(Input, TestContext.Current.CancellationToken);
        }

        public void Dispose()
        {
            var resolved = Path.GetFullPath(_root);
            Assert.Equal(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetDirectoryName(resolved), StringComparer.OrdinalIgnoreCase);
            Assert.StartsWith("bmt-repack-spool-", Path.GetFileName(resolved), StringComparison.Ordinal);
            Directory.Delete(resolved, recursive: true);
        }
    }
}
