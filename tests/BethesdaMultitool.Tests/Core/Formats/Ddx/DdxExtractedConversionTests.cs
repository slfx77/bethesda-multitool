using System.Buffers.Binary;
using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>Exercises archive-selected conversion and source retirement through the real DDX decoder.</summary>
public sealed class DdxExtractedConversionTests
{
    [Fact]
    public async Task Exact_selected_paths_are_normalized_and_only_successful_ddx_sources_are_retired()
    {
        using var fixture = new Fixture();
        var selected = fixture.Add("nested/selected.ddx");
        var alias = Path.Combine(fixture.Root, "nested", ".", "selected.ddx");
        var unselected = fixture.Add("nested/unselected.ddx");
        byte[] malformed = [1, 2, 3, 4];
        var broken = fixture.Add("broken.ddx", malformed);
        var unsupportedBytes = Fixture.Payload(version: 2);
        var unsupported = fixture.Add("unsupported.ddx", unsupportedBytes);
        byte[] existingDds = [12, 34, 56];
        var dds = fixture.Add("existing.dds", existingDds);
        var unselectedBytes = File.ReadAllBytes(unselected);

        var result = await DdxBatchHelper.ConvertExtractedAsync(
            [selected, alias, broken, unsupported], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, result.TotalFiles);
        Assert.Equal(1, result.Converted);
        Assert.Equal(1, result.Failed);
        Assert.Equal(1, result.Unsupported);
        Assert.False(File.Exists(selected));
        AssertDds(Path.ChangeExtension(selected, ".dds"), "DXT1");
        Assert.Equal(unselectedBytes, File.ReadAllBytes(unselected));
        Assert.Equal(malformed, File.ReadAllBytes(broken));
        Assert.Equal(unsupportedBytes, File.ReadAllBytes(unsupported));
        Assert.Equal(existingDds, File.ReadAllBytes(dds));
        Assert.False(File.Exists(Path.ChangeExtension(unselected, ".dds")));
        Assert.False(File.Exists(Path.ChangeExtension(broken, ".dds")));
        Assert.False(File.Exists(Path.ChangeExtension(unsupported, ".dds")));
        Assert.Equal(5, Directory.GetFiles(fixture.Root, "*", SearchOption.AllDirectories).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Existing_output_controls_whether_the_original_is_retired(bool overwrite)
    {
        using var fixture = new Fixture();
        var original = Fixture.Payload();
        var input = fixture.Add("selected.ddx", original);
        byte[] previous = [7, 8, 9];
        var output = fixture.Add("selected.dds", previous);

        var result = await DdxBatchHelper.ConvertExtractedAsync([input], overwrite,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.TotalFiles);
        Assert.Equal(overwrite ? 1 : 0, result.Converted);
        Assert.Equal(0, result.Failed);
        if (overwrite)
        {
            Assert.False(File.Exists(input));
            AssertDds(output, "DXT1");
        }
        else
        {
            Assert.Equal(original, File.ReadAllBytes(input));
            Assert.Equal(previous, File.ReadAllBytes(output));
        }
        Assert.Equal(overwrite ? 1 : 2, Directory.GetFiles(fixture.Root).Length);
    }

    [Fact]
    public async Task Publication_failure_keeps_the_original_and_does_not_leave_staged_files()
    {
        using var fixture = new Fixture();
        var original = Fixture.Payload();
        var input = fixture.Add("blocked.ddx", original);
        var blockedOutput = Path.ChangeExtension(input, ".dds");
        Directory.CreateDirectory(blockedOutput);
        var sentinel = fixture.Add("blocked.dds/sentinel.txt", [5, 6]);

        var result = await DdxBatchHelper.ConvertExtractedAsync([input], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, result.Converted);
        Assert.Equal(1, result.Failed);
        Assert.Equal(original, File.ReadAllBytes(input));
        Assert.Equal(new byte[] { 5, 6 }, File.ReadAllBytes(sentinel));
        Assert.Equal(2, Directory.GetFiles(fixture.Root, "*", SearchOption.AllDirectories).Length);
    }

    [Theory]
    [InlineData(64, "DXT5", false)]
    [InlineData(128, "DXT1", true)]
    public async Task Only_dimension_compatible_selected_specular_maps_are_consumed(
        int specularWidth, string normalFormat, bool retainsSpecularDds)
    {
        using var fixture = new Fixture();
        var normal = fixture.Add("nested/rock_N.DDX", Fixture.Payload(SyntheticDdxFiles.Ati2));
        var specular = fixture.Add("nested/rock_S.DDX", Fixture.Payload(SyntheticDdxFiles.Ati1, specularWidth));

        // The source selection need not put the normal before its companion.
        var result = await DdxBatchHelper.ConvertExtractedAsync([specular, normal], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Converted);
        Assert.Equal(0, result.Failed);
        Assert.False(File.Exists(normal));
        Assert.False(File.Exists(specular));
        AssertDds(Path.ChangeExtension(normal, ".dds"), normalFormat);
        var specularOutput = Path.ChangeExtension(specular, ".dds");
        Assert.Equal(retainsSpecularDds, File.Exists(specularOutput));
        if (retainsSpecularDds)
        {
            AssertDds(specularOutput, "ATI1", specularWidth);
        }
        Assert.Equal(retainsSpecularDds ? 2 : 1,
            Directory.GetFiles(fixture.Root, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task Unpaired_specular_map_is_published_without_discarding_its_data()
    {
        using var fixture = new Fixture();
        var specular = fixture.Add("orphan_s.ddx", Fixture.Payload(SyntheticDdxFiles.Ati1));

        var result = await DdxBatchHelper.ConvertExtractedAsync([specular], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Converted);
        Assert.Equal(0, result.Failed);
        Assert.False(File.Exists(specular));
        AssertDds(Assert.Single(Directory.GetFiles(fixture.Root)), "ATI1");
    }

    [Fact]
    public async Task Failed_normal_publication_preserves_both_selected_originals()
    {
        using var fixture = new Fixture();
        var normalBytes = Fixture.Payload(SyntheticDdxFiles.Ati2);
        var specularBytes = Fixture.Payload(SyntheticDdxFiles.Ati1);
        var normal = fixture.Add("rock_n.ddx", normalBytes);
        var specular = fixture.Add("rock_s.ddx", specularBytes);
        Directory.CreateDirectory(Path.ChangeExtension(normal, ".dds"));

        var result = await DdxBatchHelper.ConvertExtractedAsync([specular, normal], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Failed > 0);
        Assert.Equal(normalBytes, File.ReadAllBytes(normal));
        Assert.Equal(specularBytes, File.ReadAllBytes(specular));
        Assert.Equal(2, Directory.GetFiles(fixture.Root, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task Unselected_companion_dds_is_preserved_when_a_normal_is_converted()
    {
        using var fixture = new Fixture();
        var normal = fixture.Add("rock_n.ddx", Fixture.Payload(SyntheticDdxFiles.Ati2));
        byte[] existing = [1, 4, 9, 16];
        var companion = fixture.Add("rock_s.dds", existing);

        var result = await DdxBatchHelper.ConvertExtractedAsync([normal], true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Converted);
        Assert.Equal(0, result.Failed);
        AssertDds(Path.ChangeExtension(normal, ".dds"), "DXT1");
        Assert.Equal(existing, File.ReadAllBytes(companion));
        Assert.False(File.Exists(normal));
    }

    [Fact]
    public async Task Cancellation_after_publication_keeps_each_source_or_its_completed_dds()
    {
        using var fixture = new Fixture();
        var original = Fixture.Payload();
        var sources = Enumerable.Range(0, 8).Select(index => fixture.Add($"texture{index}.ddx", original)).ToArray();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var completed = new ConcurrentQueue<string>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DdxBatchHelper.ConvertExtractedAsync(sources, true, (path, status, _) =>
            {
                if (status == "OK")
                {
                    completed.Enqueue(path);
                    cancellation.Cancel();
                }
            }, cancellation.Token));

        Assert.NotEmpty(completed);
        Assert.Contains(sources, File.Exists);
        foreach (var source in sources)
        {
            if (File.Exists(source))
            {
                Assert.Equal(original, File.ReadAllBytes(source));
                Assert.False(File.Exists(Path.ChangeExtension(source, ".dds")));
            }
            else
            {
                Assert.Contains(source, completed);
                AssertDds(Path.ChangeExtension(source, ".dds"), "DXT1");
            }
        }
        Assert.Equal(sources.Length, Directory.GetFiles(fixture.Root).Length);
    }

    [Fact]
    public async Task Precancelled_conversion_keeps_the_original_and_writes_nothing()
    {
        using var fixture = new Fixture();
        var original = Fixture.Payload();
        var input = fixture.Add("selected.ddx", original);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DdxBatchHelper.ConvertExtractedAsync([input], true, cancellationToken: cancellation.Token));

        Assert.Equal(input, Assert.Single(Directory.GetFiles(fixture.Root)));
        Assert.Equal(original, File.ReadAllBytes(input));
    }

    private static void AssertDds(string path, string fourCc, int width = 64)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("DDS "u8.ToArray(), bytes[..4]);
        Assert.Equal(64, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12, 4)));
        Assert.Equal(width, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(fourCc, System.Text.Encoding.ASCII.GetString(bytes, 84, 4));
        Assert.True(bytes.Length > 128);
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "bmt-ddx-extracted-" + Guid.NewGuid().ToString("N"));

        public Fixture()
        {
            Directory.CreateDirectory(Root);
        }

        public string Add(string relative, byte[]? bytes = null)
        {
            var path = Path.GetFullPath(Path.Combine(Root, relative));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes ?? Payload());
            return path;
        }

        public static byte[] Payload(byte format = SyntheticDdxFiles.Dxt1, int width = 64, ushort version = 3)
        {
            var blockSize = format == SyntheticDdxFiles.Ati2 ? 16 : 8;
            return SyntheticDdxFiles.Build("3XDR", width, 64, format,
                SyntheticDdxFiles.IndexStampedBlocks(width * 64 / 16, blockSize), version: version);
        }

        public void Dispose()
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }
}
