using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Repack;
using BethesdaMultitool.Core.Repack.Processors;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Repack;

/// <summary>
///     What a repack is asked to process: the menus container counted as a source file, and a BSA selection
///     that filters even when it is empty (the Repacker tab sends an empty set when every archive is cleared).
/// </summary>
[Collection(BsaProcessorSpoolCollection.Name)]
public sealed class RepackerSelectionTests
{
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Source_info_counts_the_menus_container(bool hasContainer, int expected)
    {
        using var files = new Fixture();
        files.AddArchive("Alpha.bsa");
        if (hasContainer)
        {
            File.WriteAllBytes(Path.Combine(files.Data, MenuProcessor.ContainerFileName), [1, 2, 3]);
        }

        var info = RepackerService.GetSourceInfo(files.Source);

        Assert.Equal(expected, info.MenuFiles);
        Assert.Equal(1, info.BsaFiles);
        Assert.Equal(1 + expected, info.TotalFiles);
    }

    [Fact]
    public async Task An_empty_selection_processes_no_archive()
    {
        using var files = new Fixture();
        files.AddArchive("Alpha.bsa");
        files.AddArchive("Beta.bsa");
        var reports = new Reports();

        var processed = await new BsaProcessor().ProcessAsync(files.Options([]), reports,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, processed);
        Assert.False(Directory.Exists(Path.Combine(files.Output, "Data")));
        var terminal = Assert.Single(reports.Items, static report => report.IsComplete);
        Assert.True(terminal.Success);
        Assert.Equal("No selected BSA files found", terminal.Message);
    }

    [Fact]
    public async Task A_selection_processes_only_the_archives_it_names_and_counts_only_them()
    {
        using var files = new Fixture();
        files.AddArchive("Alpha.bsa");
        files.AddArchive("Beta.bsa");
        var reports = new Reports();

        var processed = await new BsaProcessor().ProcessAsync(files.Options(["beta.BSA"]), reports,
            TestContext.Current.CancellationToken);

        Assert.Equal(1, processed);
        var written = Assert.Single(Directory.GetFiles(Path.Combine(files.Output, "Data"), "*.bsa"));
        Assert.Equal("Beta.bsa", Path.GetFileName(written));
        // The phase's own reports count the selected archives, not every archive in Data.
        var phaseReports = reports.Items.Where(static report =>
            report.IsComplete || report.Message?.StartsWith("Processing ", StringComparison.Ordinal) == true).ToList();
        Assert.Equal(2, phaseReports.Count);
        Assert.All(phaseReports, static report => Assert.Equal(1, report.TotalItems));
        var terminal = Assert.Single(reports.Items, static report => report.IsComplete);
        Assert.True(terminal.Success);
        Assert.Equal("Processed 1 BSA files", terminal.Message);
    }

    [Fact]
    public async Task A_run_that_fails_is_not_marked_canceled()
    {
        using var files = new Fixture();
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(files.Source, "default.xex"), "XEX2"u8.ToArray(), token);
        await File.WriteAllTextAsync(Path.Combine(files.Source, "Fallout.ini"), "[General]\nsTexture=test.ddx\n",
            token);
        await File.WriteAllBytesAsync(Path.Combine(files.Data, "FalloutNV.esm"), [], token);
        Directory.CreateDirectory(Path.Combine(files.Output, "Fallout_default.ini"));
        var options = new RepackerOptions
        {
            SourceFolder = files.Source,
            OutputFolder = files.Output,
            ProcessVideo = false,
            ProcessMusic = false,
            ProcessBsa = false,
            ProcessMenus = false,
            ProcessEsm = false,
            ProcessEsp = false
        };

        var result = await RepackerService.RepackAsync(options, new Reports(), token);

        Assert.False(result.Success);
        Assert.False(result.Canceled);
        Assert.NotEqual("Operation canceled", result.Error);
    }

    [Fact]
    public async Task A_file_that_cannot_be_converted_is_named_in_a_successful_result()
    {
        using var files = new Fixture();
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(files.Source, "default.xex"), "XEX2"u8.ToArray(), token);
        await File.WriteAllBytesAsync(Path.Combine(files.Data, "FalloutNV.esm"), [], token);
        files.AddArchive("Alpha.bsa");
        files.AddArchive("Beta.bsa", @"textures\broken.ddx");
        var options = new RepackerOptions
        {
            SourceFolder = files.Source,
            OutputFolder = files.Output,
            ProcessVideo = false,
            ProcessMusic = false,
            ProcessMenus = false,
            ProcessEsm = false,
            ProcessEsp = false,
            ProcessIni = false
        };

        var result = await RepackerService.RepackAsync(options, new Reports(), token);

        Assert.True(result.Success, result.Error);
        Assert.Equal(2, result.BsaFilesProcessed);
        Assert.Equal(@"Beta.bsa\textures\broken.ddx", Assert.Single(result.UnconvertedFiles));
    }

    private sealed class Reports : IProgress<RepackerProgress>
    {
        internal ConcurrentQueue<RepackerProgress> Items { get; } = new();

        public void Report(RepackerProgress value) => Items.Enqueue(value);
    }

    private sealed class Fixture : IDisposable
    {
        private const string Prefix = "bmt-repack-selection-";
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory(Prefix);

        internal Fixture() => Directory.CreateDirectory(Data);

        internal string Source => Path.Combine(_root.FullName, "source");
        internal string Data => Path.Combine(Source, "Data");
        internal string Output => Path.Combine(_root.FullName, "output");

        internal void AddArchive(string name, string entry = @"menus\selection.xml")
        {
            using var writer = BsaWriter.CreateWithAutoFlags([entry]);
            writer.AddFile(entry, "<menu>selection</menu>"u8.ToArray());
            writer.Write(Path.Combine(Data, name), TestContext.Current.CancellationToken);
        }

        internal RepackerOptions Options(string[] selection) => new()
        {
            SourceFolder = Source,
            OutputFolder = Output,
            SelectedBsaFiles = new HashSet<string>(selection, StringComparer.OrdinalIgnoreCase)
        };

        public void Dispose()
        {
            var temporaryRoot = new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(_root.Parent?.FullName.TrimEnd(Path.DirectorySeparatorChar), temporaryRoot,
                    StringComparison.OrdinalIgnoreCase) || !_root.Name.StartsWith(Prefix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Refusing cleanup outside this test's temporary parent.");
            }

            _root.Delete(recursive: true);
        }
    }
}
