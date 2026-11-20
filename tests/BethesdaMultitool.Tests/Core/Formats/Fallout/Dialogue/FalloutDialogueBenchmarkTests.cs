using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     A measurement and not a gate (DESIGN-F12 R6 and S11, owed to P3a's first build): the time and the memory of
///     reading every conversation of the 1998 CD (the reader, the reach and every step) and of building its carrier
///     index (every prototype and every map). The design's Python model took 5.0 s and 1.5 s plus 0.24 s; the review
///     estimates 0.4 to 0.8 s for the reader in C#. Nothing about time is asserted.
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
}
