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
///     bytes, the peak heap (sampled every 5 ms) and collections, then the first open and the steady figure (the
///     faster of runs 2 and 3). The split run (COST.md section 6) times the view's stages one by one on one thread:
///     the carrier index; the install's open, its context and its listing; the loop, with the reads and the
///     conversation reader on two accumulated stopwatches; the projection; then the view's parallel reading, warm.
///     Run alone in a fresh test host, it says where the first open goes; after the three opens, where the steady one
///     goes. Nothing about time is asserted.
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
        var compilingHere = JitInfo.GetCompilationTime(currentThread: true);
        var methods = JitInfo.GetCompiledMethodCount(currentThread: false);
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var peak = new HeapPeak();
        var stopwatch = Stopwatch.StartNew();
        FalloutDialogueView view;
        using (new Timer(_ => peak.Sample(), null, 0, 5))
        {
            view = FalloutDialogueView.Read(game, root, strings, TestContext.Current.CancellationToken);
        }

        var elapsed = stopwatch.Elapsed;
        peak.Sample();
        var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        var jit = JitInfo.GetCompilationTime(currentThread: false) - compiling;
        var jitHere = JitInfo.GetCompilationTime(currentThread: true) - compilingHere;
        var compiled = JitInfo.GetCompiledMethodCount(currentThread: false) - methods;
        var after = Collections();
        var kept = GC.GetTotalMemory(forceFullCollection: true) - baseline;

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"run {run}, dialogue view (carrier index, reader, projection): {view.Counts.Scripts} scripts, " +
            $"{view.Counts.Rows} rows, {view.Counts.OptionTopics} option topics, {view.Skipped} skipped; " +
            $"{elapsed.TotalSeconds:F2} s, JIT {jit.TotalSeconds:F2} s ({compiled} methods; " +
            $"{jitHere.TotalSeconds:F2} s on this thread), {bytes / (1024.0 * 1024):F0} MiB " +
            $"allocated, {kept / (1024.0 * 1024):F0} MiB kept, peak heap {peak.Heap / (1024.0 * 1024):F0} MiB " +
            $"(after a collection; {peak.InUse / (1024.0 * 1024):F0} MiB in use with garbage), " +
            $"collections gen0 {after.Gen0 - before.Gen0}, " +
            $"gen1 {after.Gen1 - before.Gen1}, gen2 {after.Gen2 - before.Gen2}"));
        GC.KeepAlive(view);
        Assert.True(view.Counts.Scripts > 0);
        return elapsed.TotalSeconds;
    }

    [Fact]
    public void Fallout2DialogueViewCostSplit()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(Fallout2Cd);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage("fallout2-cd"));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var token = TestContext.Current.CancellationToken;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var total = new Mark();
        var mark = new Mark();
        var index = FalloutCarrierIndex.Build(game, root, token);
        output.WriteLine(mark.Text($"carrier index ({index.MapCount} maps)"));

        mark = new Mark();
        using var install = FalloutScriptInstall.Open(game, root);
        var context = FalloutConversationContext.Of(install, index, strings);
        var sources = install.ListScripts(token);
        output.WriteLine(mark.Text($"open, context and listing ({sources.Count} scripts)"));

        mark = new Mark();
        var clock = new Stopwatch();
        var reading = TimeSpan.Zero;
        var conversing = TimeSpan.Zero;
        var slots = new FalloutDialogueView.Slots(sources);
        int unread = 0, skipped = 0;
        for (var i = 0; i < sources.Count; i++)
        {
            clock.Restart();
            var read = install.TryReadScript(sources[i], out var file, out _, walkStacks: false);
            reading += clock.Elapsed;
            if (!read)
            {
                slots.Outcomes[i] = FalloutDialogueView.ScriptOutcome.Unread;
                unread++;
                continue;
            }

            if (!FalloutDialogueView.MayConverse(file))
            {
                slots.Outcomes[i] = FalloutDialogueView.ScriptOutcome.Skipped;
                skipped++;
                continue;
            }

            clock.Restart();
            slots.Conversations[i] = FalloutConversationReader.Read(file, sources[i].Stem, context);
            conversing += clock.Elapsed;
        }

        output.WriteLine(mark.Text($"loop on one thread ({skipped} skipped, {unread} unread)") +
                         string.Create(CultureInfo.InvariantCulture,
                             $"; TryReadScript {reading.TotalSeconds:F2} s, " +
                             $"FalloutConversationReader.Read {conversing.TotalSeconds:F2} s"));

        mark = new Mark();
        var view = FalloutDialogueView.Project(slots, strings, install.List, index.CarriersOf);
        output.WriteLine(mark.Text($"projection ({view.Counts.Scripts} scripts, {view.Counts.Rows} rows)"));
        output.WriteLine(total.Text("split total"));

        var parallelism = FalloutDialogueView.DefaultParallelism;
        mark = new Mark();
        var parallel = FalloutDialogueView.ReadScripts(install, () => context, () => context,
            FalloutDialogueView.MaximumHeld, parallelism, token);
        output.WriteLine(mark.Text($"read, decode and conversations on {parallelism} threads, warm"));

        Assert.True(view.Counts.Scripts > 0);
        Assert.Equal(slots.Conversations.Count(conversation => conversation is { HasConversation: true }),
            parallel.Conversations.Count(conversation => conversation is { HasConversation: true }));
    }

    private static (int Gen0, int Gen1, int Gen2) Collections()
    {
        return (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
    }

    /// <summary>
    ///     The largest managed heap seen while sampled: its size after the last collection (live data and
    ///     fragmentation), and the bytes in use with garbage not yet collected.
    /// </summary>
    private sealed class HeapPeak
    {
        private long _heap;
        private long _inUse;

        public long Heap => Interlocked.Read(ref _heap);

        public long InUse => Interlocked.Read(ref _inUse);

        public void Sample()
        {
            Raise(ref _heap, GC.GetGCMemoryInfo().HeapSizeBytes);
            Raise(ref _inUse, GC.GetTotalMemory(forceFullCollection: false));
        }

        private static void Raise(ref long target, long value)
        {
            var seen = Interlocked.Read(ref target);
            while (value > seen)
            {
                var previous = Interlocked.CompareExchange(ref target, value, seen);
                if (previous == seen)
                {
                    return;
                }

                seen = previous;
            }
        }
    }

    /// <summary>A stage's start: its clock, the JIT on every thread and on this one, and the allocations.</summary>
    private sealed class Mark
    {
        private readonly TimeSpan _jit = JitInfo.GetCompilationTime(currentThread: false);
        private readonly TimeSpan _jitHere = JitInfo.GetCompilationTime(currentThread: true);
        private readonly long _methods = JitInfo.GetCompiledMethodCount(currentThread: false);
        private readonly long _allocated = GC.GetTotalAllocatedBytes(precise: true);
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public string Text(string stage)
        {
            var elapsed = _clock.Elapsed;
            var jit = JitInfo.GetCompilationTime(currentThread: false) - _jit;
            var jitHere = JitInfo.GetCompilationTime(currentThread: true) - _jitHere;
            var methods = JitInfo.GetCompiledMethodCount(currentThread: false) - _methods;
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - _allocated;
            return string.Create(CultureInfo.InvariantCulture,
                $"{stage}: {elapsed.TotalSeconds:F2} s, JIT {jit.TotalSeconds:F2} s ({methods} methods; " +
                $"{jitHere.TotalSeconds:F2} s on this thread), {bytes / (1024.0 * 1024):F0} MiB allocated");
        }
    }
}
