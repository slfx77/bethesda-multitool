using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     A measurement and not a gate (DESIGN-F12 R6 and S11, owed to P3a's first build): the time and the memory of
///     reading every conversation of the 1998 CD (the reader, the reach and every step) and of building its carrier
///     index (every prototype and every map). The design's Python model took 5.0 s and 1.5 s plus 0.24 s; the review
///     estimates 0.4 to 0.8 s for the reader in C#. Then the Dialogue tab's view of the same CD (F12-DIALOGUE-GUI
///     section 10: estimated 0.4 to 1.6 s and 40 to 90 MB kept; its stop rule, above 3 s or 150 MB, is reported, not
///     asserted), opened three times in one process: per run its time, JIT time, allocations on every thread, kept
///     bytes and collections, then the first open and the steady figure (the faster of runs 2 and 3). Nothing about
///     time is asserted.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Benchmark)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutDialogueBenchmarkTests(ITestOutputHelper output)
{
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";

    [Fact]
    public void Fallout2ConversationsAndCarrierIndexCost()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(Fallout2Cd);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage("fallout2-cd"));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        using var process = Process.GetCurrentProcess();

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        var statistics = new FalloutDialogueStatistics();
        using (var install = FalloutScriptInstall.Open(game, root))
        {
            var context = new FalloutConversationContext
            {
                List = install.List,
                Messages = install.MessagesFor,
                Names = FalloutScriptNames.Read(install.Read),
                Strings = strings
            };
            foreach (var source in install.ListScripts(TestContext.Current.CancellationToken))
            {
                if (install.TryReadScript(source, out var file, out _))
                {
                    statistics.Add(FalloutConversationReader.Read(file, source.Stem, context));
                }
            }
        }

        var reader = stopwatch.Elapsed;
        var readerBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        allocated = GC.GetAllocatedBytesForCurrentThread();
        stopwatch.Restart();
        var index = FalloutCarrierIndex.Build(game, root, TestContext.Current.CancellationToken);
        var carriers = stopwatch.Elapsed;
        var indexBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        process.Refresh();

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"reader, reach and steps: {statistics.Scripts} scripts in {reader.TotalSeconds:F2} s, " +
            $"{readerBytes / (1024.0 * 1024):F0} MiB allocated"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"carrier index: {index.MapCount} maps, {index.Records.Count} script records in " +
            $"{carriers.TotalSeconds:F2} s, {indexBytes / (1024.0 * 1024):F0} MiB allocated; peak working set " +
            $"{process.PeakWorkingSet64 / (1024.0 * 1024):F0} MiB"));
        Assert.True(statistics.Scripts > 0);
    }

    [Fact]
    public void Fallout2DialogueViewCost()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(Fallout2Cd);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage("fallout2-cd"));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        // Three opens in one process: run 1 is the tab's first open in a session (every method on the path compiled
        // inside it), runs 2 and 3 run warm; the faster of those two is the steady figure, the difference the
        // one-time cost. Allocations are counted on every thread.
        var seconds = new double[3];
        for (var run = 0; run < seconds.Length; run++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            seconds[run] = OpenView(run + 1, game, root, strings);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"first open {seconds[0]:F2} s; steady (min of runs 2 and 3) {Math.Min(seconds[1], seconds[2]):F2} s"));
    }

    private double OpenView(int run, BethesdaGame game, string root, IStringCatalog strings)
    {
        var baseline = GC.GetTotalMemory(forceFullCollection: true);
        var before = Collections();
        var compiling = JitInfo.GetCompilationTime(currentThread: false);
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var stopwatch = Stopwatch.StartNew();
        var view = FalloutDialogueView.Read(game, root, strings, TestContext.Current.CancellationToken);
        var elapsed = stopwatch.Elapsed;
        var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        var jit = JitInfo.GetCompilationTime(currentThread: false) - compiling;
        var after = Collections();
        var kept = GC.GetTotalMemory(forceFullCollection: true) - baseline;

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"run {run}, dialogue view (carrier index, reader, projection): {view.Counts.Scripts} scripts, " +
            $"{view.Counts.Rows} rows, {view.Counts.OptionTopics} option topics, {view.Skipped} skipped; " +
            $"{elapsed.TotalSeconds:F2} s, JIT {jit.TotalSeconds:F2} s, {bytes / (1024.0 * 1024):F0} MiB " +
            $"allocated, {kept / (1024.0 * 1024):F0} MiB kept, collections gen0 {after.Gen0 - before.Gen0}, " +
            $"gen1 {after.Gen1 - before.Gen1}, gen2 {after.Gen2 - before.Gen2}"));
        GC.KeepAlive(view);
        Assert.True(view.Counts.Scripts > 0);
        return elapsed.TotalSeconds;
    }

    private static (int Gen0, int Gen1, int Gen2) Collections()
    {
        return (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
    }
}
