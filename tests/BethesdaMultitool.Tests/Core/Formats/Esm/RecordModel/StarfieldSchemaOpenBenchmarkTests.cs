using System.Diagnostics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     SF-SCHEMA Fact 4, a measurement and not a gate: the time and the process's peak working set of a full Starfield.esm
///     open on the schema-primary path (every record outside the placement types becomes a GenericEsmRecord while the
///     typed viewer parse still runs; D8: 469,638 records kept). Run once at integration, alone in its class: the peak
///     is process-wide, so the figures are only comparable with the same figures taken at HEAD the same way.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Benchmark)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldSchemaOpenBenchmarkTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Starfield_FullOpen_Cost()
    {
        var starfield = RealAssetPaths.Masters.Starfield();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(starfield is not null,
            "Starfield.esm not found (set BETHESDA_TEST_DATA_ROOT or install Starfield).");

        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var peakBefore = process.PeakWorkingSet64;
        var stopwatch = Stopwatch.StartNew();

        var result = await RealAssetEsmCache.LoadAloneAsync(starfield!, TestContext.Current.CancellationToken);

        stopwatch.Stop();
        process.Refresh();
        output.WriteLine($"Starfield.esm open: {stopwatch.Elapsed.TotalSeconds:F1} s; peak working set " +
                         $"{process.PeakWorkingSet64 / (1024.0 * 1024 * 1024):F2} GiB " +
                         $"(before {peakBefore / (1024.0 * 1024 * 1024):F2} GiB)");
        output.WriteLine($"generic records: {result.Records.GenericRecords.Count}; game settings (typed): " +
                         $"{result.Records.GameSettings.Count}; dialogue lines (typed): {result.Records.Dialogues.Count}");
        Assert.Equal(BethesdaGame.Starfield, result.Records.Game);
    }
}
