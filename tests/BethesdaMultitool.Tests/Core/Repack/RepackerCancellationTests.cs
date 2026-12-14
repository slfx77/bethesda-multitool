using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Repack;
using BethesdaMultitool.Core.Repack.Processors;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Repack;

public sealed class RepackerCancellationTests
{
    [Theory]
    [InlineData(RepackPhase.Bsa)]
    [InlineData(RepackPhase.Esm)]
    [InlineData(RepackPhase.Esp)]
    [InlineData(RepackPhase.Ini)]
    public async Task Cancellation_is_propagated_without_failure_or_completion_reports(RepackPhase phase)
    {
        using var files = new Fixture();
        files.AddSource(phase);
        var destination = files.Destination(phase);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        byte[] original = [91, 92, 93];
        await File.WriteAllBytesAsync(destination, original, TestContext.Current.CancellationToken);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reports = new Reports(report =>
        {
            if (AtCancellationPoint(report, phase)) cancellation.Cancel();
        });

        // BSA cancels on the final AddFile report: only Write's token check can prevent
        // the existing destination from being truncated after that point.
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Processor(phase).ProcessAsync(files.Options(phase), reports, cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Contains(reports.Items, report => AtCancellationPoint(report, phase));
        Assert.DoesNotContain(reports.Items, static report => report.IsComplete);
        Assert.DoesNotContain(reports.Items, static report =>
            report.Message?.Contains("Failed", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Equal(original, await File.ReadAllBytesAsync(destination, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(RepackPhase.Bsa)]
    [InlineData(RepackPhase.Esm)]
    [InlineData(RepackPhase.Esp)]
    [InlineData(RepackPhase.Ini)]
    public async Task Cancellation_after_the_last_output_preserves_it_without_reporting_phase_success(RepackPhase phase)
    {
        using var files = new Fixture();
        files.AddSource(phase);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reports = new Reports(report =>
        {
            if (report.Phase == phase && !report.IsComplete &&
                (report.ItemsProcessed == 1 || report.Message == "cancel.bsa: Done (1 files in archive)"))
            {
                cancellation.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Processor(phase).ProcessAsync(files.Options(phase), reports, cancellation.Token));

        Assert.True(File.Exists(files.Destination(phase)));
        Assert.DoesNotContain(reports.Items, static report => report.IsComplete);
        if (phase == RepackPhase.Bsa)
        {
            using var archive = ArchiveReader.Open(files.Destination(phase));
            Assert.Equal(Fixture.MenuBytes, archive.ReadFile(Fixture.ArchiveEntry));
        }
        else if (phase == RepackPhase.Ini)
        {
            Assert.Contains("test.dds", await File.ReadAllTextAsync(files.Destination(phase),
                TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(await File.ReadAllBytesAsync(files.SourcePath(phase), TestContext.Current.CancellationToken),
                await File.ReadAllBytesAsync(files.Destination(phase), TestContext.Current.CancellationToken));
        }
    }

    [Theory]
    [InlineData(RepackPhase.Bsa)]
    [InlineData(RepackPhase.Esm)]
    [InlineData(RepackPhase.Esp)]
    [InlineData(RepackPhase.Ini)]
    public async Task Ordinary_write_failures_still_report_an_unsuccessful_phase(RepackPhase phase)
    {
        using var files = new Fixture();
        files.AddSource(phase);
        // A directory at the destination file path fails deterministically on every host.
        Directory.CreateDirectory(files.Destination(phase));
        var reports = new Reports();

        var count = await Processor(phase).ProcessAsync(files.Options(phase), reports,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, count);
        var terminal = Assert.Single(reports.Items, static report => report.IsComplete);
        Assert.Equal(phase, terminal.Phase);
        Assert.False(terminal.Success);
        Assert.Contains(reports.Items, static report =>
            report.Message?.Contains("Failed", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Theory]
    [InlineData(RepackPhase.Bsa)]
    [InlineData(RepackPhase.Esm)]
    [InlineData(RepackPhase.Esp)]
    [InlineData(RepackPhase.Ini)]
    public async Task Precancelled_processor_cannot_report_an_empty_source_as_success(RepackPhase phase)
    {
        using var files = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        var reports = new Reports();
        var options = new RepackerOptions
        {
            SourceFolder = Path.Combine(files.Source, "absent"),
            OutputFolder = files.Output
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Processor(phase).ProcessAsync(options, reports, cancellation.Token));

        Assert.Empty(reports.Items);
        Assert.False(Directory.Exists(files.Output));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancellation_before_output_creation_stops_even_when_all_phases_are_disabled(bool precancelled)
    {
        using var files = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        if (precancelled) await cancellation.CancelAsync();
        var reports = new Reports(report =>
        {
            if (report.Phase == RepackPhase.Validating) cancellation.Cancel();
        });

        var result = await RepackerService.RepackAsync(files.Options(), reports, cancellation.Token);

        AssertCancelled(result, reports);
        Assert.Equal(0, result.TotalFilesProcessed);
        Assert.False(Directory.Exists(files.Output));
        Assert.DoesNotContain(reports.Items, static report =>
            report.Phase is not (RepackPhase.Validating or RepackPhase.Complete));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_after_an_empty_phase_stops_before_later_phases_or_final_success(bool processIni)
    {
        using var files = new Fixture();
        files.AddSource(RepackPhase.Ini);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reports = new Reports(report =>
        {
            if (report is { Phase: RepackPhase.Video, IsComplete: true }) cancellation.Cancel();
        });

        var result = await RepackerService.RepackAsync(
            processIni ? files.Options(RepackPhase.Video, RepackPhase.Ini) : files.Options(RepackPhase.Video),
            reports, cancellation.Token);

        AssertCancelled(result, reports);
        Assert.Equal(0, result.TotalFilesProcessed);
        Assert.DoesNotContain(reports.Items, static report => report.Phase == RepackPhase.Ini);
        Assert.False(File.Exists(files.Destination(RepackPhase.Ini)));
    }

    [Fact]
    public async Task Cancellation_in_bsa_retains_completed_video_and_prevents_later_phases()
    {
        using var files = new Fixture();
        files.AddSource(RepackPhase.Video);
        files.AddSource(RepackPhase.Bsa);
        files.AddSource(RepackPhase.Ini);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reports = new Reports(report =>
        {
            if (AtCancellationPoint(report, RepackPhase.Bsa)) cancellation.Cancel();
        });

        var result = await RepackerService.RepackAsync(
            files.Options(RepackPhase.Video, RepackPhase.Bsa, RepackPhase.Esm, RepackPhase.Ini),
            reports, cancellation.Token);

        AssertCancelled(result, reports);
        Assert.Equal(1, result.VideoFilesProcessed);
        // An interrupted phase has not returned a count; only completed phases are counted.
        Assert.Equal(0, result.BsaFilesProcessed);
        Assert.Equal(1, result.TotalFilesProcessed);
        Assert.Equal(Fixture.VideoBytes, await File.ReadAllBytesAsync(files.Destination(RepackPhase.Video),
            TestContext.Current.CancellationToken));
        Assert.Contains(reports.Items, static report =>
            report is { Phase: RepackPhase.Video, IsComplete: true, Success: true });
        Assert.DoesNotContain(reports.Items, static report => report.Phase is RepackPhase.Esm or RepackPhase.Ini);
        Assert.False(File.Exists(files.Destination(RepackPhase.Bsa)));
        Assert.False(File.Exists(files.Destination(RepackPhase.Esm)));
        Assert.False(File.Exists(files.Destination(RepackPhase.Ini)));
    }

    [Fact]
    public async Task Uncancelled_synthetic_run_preserves_outputs_and_completed_counts()
    {
        using var files = new Fixture();
        RepackPhase[] phases = [RepackPhase.Video, RepackPhase.Bsa, RepackPhase.Esm, RepackPhase.Esp, RepackPhase.Ini];
        foreach (var phase in phases) files.AddSource(phase);
        var reports = new Reports();

        var result = await RepackerService.RepackAsync(files.Options(phases), reports,
            TestContext.Current.CancellationToken);

        Assert.True(result.Success, result.Error);
        Assert.False(result.Canceled);
        Assert.Null(result.Error);
        Assert.Equal(5, result.TotalFilesProcessed);
        Assert.Equal(1, result.VideoFilesProcessed);
        Assert.Equal(1, result.BsaFilesProcessed);
        Assert.Equal(1, result.EsmFilesProcessed);
        Assert.Equal(1, result.EspFilesProcessed);
        Assert.Equal(1, result.IniFilesProcessed);
        foreach (var phase in new[] { RepackPhase.Video, RepackPhase.Esm, RepackPhase.Esp })
        {
            Assert.Equal(await File.ReadAllBytesAsync(files.SourcePath(phase), TestContext.Current.CancellationToken),
                await File.ReadAllBytesAsync(files.Destination(phase), TestContext.Current.CancellationToken));
        }
        using var archive = ArchiveReader.Open(files.Destination(RepackPhase.Bsa));
        Assert.Equal(Fixture.MenuBytes, archive.ReadFile(Fixture.ArchiveEntry));
        Assert.Contains("test.dds", await File.ReadAllTextAsync(files.Destination(RepackPhase.Ini),
            TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var terminal = Assert.Single(reports.Items, static report => report.Phase == RepackPhase.Complete);
        Assert.True(terminal.IsComplete);
        Assert.True(terminal.Success);
    }

    private static bool AtCancellationPoint(RepackerProgress report, RepackPhase phase) =>
        report.Phase == phase && (phase == RepackPhase.Bsa
            ? report.CurrentItem == "1/1"
            : report.CurrentItem is not null && report.ItemsProcessed == 0);

    private static IRepackProcessor Processor(RepackPhase phase) => phase switch
    {
        RepackPhase.Bsa => new BsaProcessor(),
        RepackPhase.Esm => new EsmProcessor(),
        RepackPhase.Esp => new EsmProcessor(true),
        RepackPhase.Ini => new IniProcessor(),
        _ => throw new ArgumentOutOfRangeException(nameof(phase))
    };

    private static void AssertCancelled(RepackResult result, Reports reports)
    {
        Assert.False(result.Success);
        Assert.True(result.Canceled);
        Assert.Equal("Operation canceled", result.Error);
        var terminal = Assert.Single(reports.Items, static report => report.Phase == RepackPhase.Complete);
        Assert.True(terminal.IsComplete);
        Assert.False(terminal.Success);
        Assert.Equal("Canceled", terminal.Error);
        Assert.DoesNotContain(reports.Items, static report =>
            report.IsComplete && !report.Success && report.Phase != RepackPhase.Complete);
    }

    // Synchronous callbacks make each cancellation point happen before the processor resumes.
    // A Progress<T> callback could be posted after the write or after the result is returned.
    private sealed class Reports(Action<RepackerProgress>? onReport = null) : IProgress<RepackerProgress>
    {
        internal ConcurrentQueue<RepackerProgress> Items { get; } = new();

        public void Report(RepackerProgress value)
        {
            Items.Enqueue(value);
            onReport?.Invoke(value);
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal const string ArchiveEntry = @"menus\cancel.xml";
        internal static readonly byte[] MenuBytes = "<menu>synthetic</menu>"u8.ToArray();
        internal static readonly byte[] VideoBytes = "synthetic BIK copy payload"u8.ToArray();
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-repack-cancel-");

        internal Fixture()
        {
            Directory.CreateDirectory(Path.Combine(Source, "Data"));
            File.WriteAllBytes(Path.Combine(Source, "default.xex"), "XEX2"u8.ToArray());
            AddSource(RepackPhase.Esm);
        }

        internal string Source => Path.Combine(_root.FullName, "source");
        internal string Output => Path.Combine(_root.FullName, "output");

        internal void AddSource(RepackPhase phase)
        {
            var path = SourcePath(phase);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            switch (phase)
            {
                case RepackPhase.Bsa:
                    using (var writer = BsaWriter.CreateWithAutoFlags([ArchiveEntry]))
                    {
                        writer.AddFile(ArchiveEntry, MenuBytes);
                        writer.Write(path, TestContext.Current.CancellationToken);
                    }
                    break;
                case RepackPhase.Esm:
                case RepackPhase.Esp:
                    File.WriteAllBytes(path, new EsmTestFileBuilder().Build());
                    break;
                case RepackPhase.Ini:
                    File.WriteAllText(path, "[General]\nsTexture=test.ddx\n");
                    break;
                case RepackPhase.Video:
                    File.WriteAllBytes(path, VideoBytes);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(phase));
            }
        }

        internal string SourcePath(RepackPhase phase) => Path.Combine(Source, RelativePath(phase));

        internal string Destination(RepackPhase phase) => Path.Combine(Output,
            phase == RepackPhase.Ini ? "Fallout_default.ini" : RelativePath(phase));

        internal RepackerOptions Options(params RepackPhase[] phases) => new()
        {
            SourceFolder = Source,
            OutputFolder = Output,
            ProcessVideo = phases.Contains(RepackPhase.Video),
            ProcessMusic = false,
            ProcessBsa = phases.Contains(RepackPhase.Bsa),
            ProcessMenus = false,
            ProcessEsm = phases.Contains(RepackPhase.Esm),
            ProcessEsp = phases.Contains(RepackPhase.Esp),
            ProcessIni = phases.Contains(RepackPhase.Ini)
        };

        private static string RelativePath(RepackPhase phase) => phase switch
        {
            RepackPhase.Bsa => Path.Combine("Data", "cancel.bsa"),
            RepackPhase.Esm => Path.Combine("Data", "FalloutNV.esm"),
            RepackPhase.Esp => Path.Combine("Data", "update.esp"),
            RepackPhase.Ini => "Fallout.ini",
            RepackPhase.Video => Path.Combine("Data", "Video", "intro.bik"),
            _ => throw new ArgumentOutOfRangeException(nameof(phase))
        };

        public void Dispose()
        {
            var temporaryRoot = new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(_root.Parent?.FullName.TrimEnd(Path.DirectorySeparatorChar), temporaryRoot,
                    StringComparison.OrdinalIgnoreCase) || !_root.Name.StartsWith("bmt-repack-cancel-", StringComparison.Ordinal))
            {
#pragma warning disable S3877 // Refuse recursive cleanup if the fixture is outside its exact temporary parent.
                throw new InvalidOperationException("Refusing cleanup outside this test's temporary parent.");
#pragma warning restore S3877
            }
            _root.Delete(recursive: true);
        }
    }
}
