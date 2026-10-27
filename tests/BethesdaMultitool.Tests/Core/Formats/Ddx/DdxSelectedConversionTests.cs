using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>Exercises checked conversion through the real DDX decoder with small synthetic files.</summary>
public sealed class DdxSelectedConversionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_selected_files_are_written_with_the_requested_layout(bool preserveStructure)
    {
        using var fixture = new Fixture();
        var selected = fixture.Add("nested/selected.ddx");
        var uncheckedFile = fixture.Add("nested/unchecked.ddx");
        var original = File.ReadAllBytes(selected);
        var reports = new List<(string Path, string Status)>();

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            [selected], preserveStructure, false, (path, status, _) => reports.Add((path, status)),
            TestContext.Current.CancellationToken);

        Assert.Equal(1, result.TotalFiles);
        Assert.Equal(1, result.Converted);
        Assert.Equal(0, result.Failed);
        Assert.Equal((selected, "OK"), Assert.Single(reports));
        var expected = preserveStructure
            ? Path.Combine(fixture.Output, "nested", "selected.dds")
            : Path.Combine(fixture.Output, "selected.dds");
        Assert.Equal(expected, Assert.Single(Directory.GetFiles(fixture.Output, "*", SearchOption.AllDirectories)));
        AssertDds(expected);
        Assert.Equal(original, File.ReadAllBytes(selected));
        Assert.True(File.Exists(uncheckedFile));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Existing_output_is_preserved_unless_overwrite_is_requested(bool overwrite)
    {
        using var fixture = new Fixture();
        var selected = fixture.Add("selected.ddx");
        Directory.CreateDirectory(fixture.Output);
        var output = Path.Combine(fixture.Output, "selected.dds");
        byte[] existing = [12, 34, 56];
        File.WriteAllBytes(output, existing);
        string? reported = null;

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            [selected], true, overwrite, (_, status, _) => reported = status, TestContext.Current.CancellationToken);

        Assert.Equal(overwrite ? 1 : 0, result.Converted);
        Assert.Equal(overwrite ? "OK" : "SKIP", reported);
        if (overwrite) { AssertDds(output); }
        else { Assert.Equal(existing, File.ReadAllBytes(output)); }
        Assert.Single(Directory.GetFiles(fixture.Output));
    }

    [Fact]
    public async Task Failures_and_unsupported_files_do_not_discard_or_prevent_successful_outputs()
    {
        using var fixture = new Fixture();
        var first = fixture.Add("first.ddx");
        var broken = fixture.Add("broken.ddx", [1, 2, 3, 4]);
        var unsupported = fixture.Add("unsupported.ddx", Fixture.Payload(version: 2));
        var last = fixture.Add("last.ddx");
        var reports = new List<string>();

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            [first, broken, unsupported, last], true, true, (_, status, _) => reports.Add(status),
            TestContext.Current.CancellationToken);

        Assert.Equal(4, result.TotalFiles);
        Assert.Equal(2, result.Converted);
        Assert.Equal(1, result.Failed);
        Assert.Equal(1, result.Unsupported);
        Assert.Equal(new[] { "OK", "FAIL", "UNSUPPORTED", "OK" }, reports);
        Assert.Single(result.Errors);
        AssertDds(Path.Combine(fixture.Output, "first.dds"));
        AssertDds(Path.Combine(fixture.Output, "last.dds"));
        Assert.Equal(2, Directory.GetFiles(fixture.Output).Length);
    }

    [Fact]
    public async Task Failed_replacement_leaves_the_previous_output_unchanged_and_cleans_its_temporary_file()
    {
        using var fixture = new Fixture();
        var selected = fixture.Add("broken.ddx", [1, 2, 3, 4]);
        Directory.CreateDirectory(fixture.Output);
        var output = Path.Combine(fixture.Output, "broken.dds");
        byte[] existing = [7, 8, 9];
        File.WriteAllBytes(output, existing);

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            [selected], true, true, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Failed);
        Assert.Equal(existing, File.ReadAllBytes(output));
        Assert.Equal(output, Assert.Single(Directory.GetFiles(fixture.Output)));
    }

    [Fact]
    public async Task Cancellation_after_one_file_preserves_it_and_does_not_start_the_next_file()
    {
        using var fixture = new Fixture();
        var first = fixture.Add("first.ddx");
        var second = fixture.Add("second.ddx");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reports = new List<string>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
                [first, second], true, true, (path, _, _) =>
                {
                    reports.Add(path);
                    cancellation.Cancel();
                }, cancellation.Token));

        Assert.Equal(first, Assert.Single(reports));
        var output = Path.Combine(fixture.Output, "first.dds");
        Assert.Equal(output, Assert.Single(Directory.GetFiles(fixture.Output)));
        AssertDds(output);
    }

    [Fact]
    public async Task Precancelled_selection_creates_no_output_directory()
    {
        using var fixture = new Fixture();
        var selected = fixture.Add("selected.ddx");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
                [selected], true, true, cancellationToken: cancellation.Token));

        Assert.False(Directory.Exists(fixture.Output));
    }

    [Fact]
    public async Task Changing_the_callers_selection_during_conversion_does_not_change_the_captured_inputs()
    {
        using var fixture = new Fixture();
        var first = fixture.Add("first.ddx");
        var second = fixture.Add("second.ddx");
        var replacement = fixture.Add("replacement.ddx");
        var selected = new[] { first, second };

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            selected, true, true, (_, _, _) => selected[1] = replacement, TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Converted);
        AssertDds(Path.Combine(fixture.Output, "first.dds"));
        AssertDds(Path.Combine(fixture.Output, "second.dds"));
        Assert.False(File.Exists(Path.Combine(fixture.Output, "replacement.dds")));
    }

    [Fact]
    public async Task Flattened_name_collisions_keep_the_first_output_when_overwrite_is_off()
    {
        using var fixture = new Fixture();
        var first = fixture.Add("first/shared.ddx");
        // If this unconvertible second file is opened, its outcome will be FAIL instead of SKIP.
        var second = fixture.Add("second/shared.ddx", [1, 2, 3, 4]);
        var reports = new List<string>();

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            [first, second], false, false, (_, status, _) => reports.Add(status), TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Converted);
        Assert.Equal(0, result.Failed);
        Assert.Equal(new[] { "OK", "SKIP" }, reports);
        AssertDds(Assert.Single(Directory.GetFiles(fixture.Output)));
    }

    [Fact]
    public async Task Outside_input_is_rejected_without_writing_outside_the_output_directory()
    {
        using var fixture = new Fixture();
        var outside = Path.Combine(fixture.Root, "outside.ddx");
        File.WriteAllBytes(outside, Fixture.Payload());

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
            [outside], true, true, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Failed);
        Assert.False(Directory.Exists(fixture.Output));
        Assert.False(File.Exists(Path.Combine(fixture.Root, "outside.dds")));
    }

    [Fact]
    public async Task Atlas_request_is_rejected_before_creating_any_selected_output()
    {
        using var fixture = new Fixture();
        var selected = fixture.Add("selected.ddx");

        var error = await Assert.ThrowsAsync<NotSupportedException>(() =>
            new DdxConverter(saveAtlas: true).ConvertSelectedFilesAsync(fixture.Input, fixture.Output,
                [selected], true, true, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("atlas", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(fixture.Output));
        Assert.Equal(selected, Assert.Single(Directory.GetFiles(fixture.Input, "*", SearchOption.AllDirectories)));
    }

    [Fact]
    public async Task A_source_with_a_dds_extension_is_not_replaced_by_its_own_conversion()
    {
        using var fixture = new Fixture();
        var original = Fixture.Payload();
        var selected = fixture.Add("source.dds", original);

        var result = await new DdxConverter().ConvertSelectedFilesAsync(fixture.Input, fixture.Input,
            [selected], true, true, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.Failed);
        Assert.Equal(0, result.Converted);
        Assert.Equal(original, File.ReadAllBytes(selected));
        Assert.Equal(selected, Assert.Single(Directory.GetFiles(fixture.Input, "*", SearchOption.AllDirectories)));
    }

    private static void AssertDds(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("DDS "u8.ToArray(), bytes[..4]);
        Assert.Equal(64, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12, 4)));
        Assert.Equal(64, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16, 4)));
        Assert.True(bytes.Length >= 128 + 2048);
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "bmt-ddx-selection-" + Guid.NewGuid().ToString("N"));
        public string Input => Path.Combine(Root, "input");
        public string Output => Path.Combine(Root, "output");

        public Fixture()
        {
            Directory.CreateDirectory(Input);
        }

        public string Add(string relative, byte[]? bytes = null)
        {
            var path = Path.GetFullPath(Path.Combine(Input, relative));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes ?? Payload());
            return path;
        }

        public static byte[] Payload(ushort version = 3) => SyntheticDdxFiles.Build("3XDR", 64, 64,
            SyntheticDdxFiles.Dxt1, SyntheticDdxFiles.IndexStampedBlocks(256, 8), version: version);

        public void Dispose()
        {
            if (Directory.Exists(Root)) { Directory.Delete(Root, recursive: true); }
        }
    }
}
