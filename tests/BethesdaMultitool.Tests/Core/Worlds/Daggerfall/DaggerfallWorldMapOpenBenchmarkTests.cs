using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Explicit G1 measurements of the retail adapter, visible map layer and its real lazy tile sources: one
///     source-cold open and five warm opens per required entry. Run this class alone; allocation is process-wide,
///     managed peak is sampled every 10 ms, and retention uses blocking collections with the map still alive.
/// </summary>
/// <remarks>
///     Catalog discovery precedes measurement. Source-cold means no entry has loaded in this source; it does not
///     mean a flushed OS file cache or a fresh process/JIT. Each open creates fresh tile sources, which are retired
///     before the next run; warm level/content caches remain. The request set matches the existing Arena benchmark:
///     the complete 900-pixel fit level plus its one-tile overview pin. Requests follow the GUI's overview-first order
///     with one active worker, matching its worker limit under the qualified two-CPU process cap. Each request uses
///     the production pooled-lease path; the observed lease is released before dispatching the next request. This
///     corrects the earlier concurrent borrowed-array stress measurement, not the production implementation or G1 bounds.
///     First nonempty tile and complete-fit times are reported separately. Every raw first-tile time must be at most
///     one second. Added warm medians retain G1's original bounds against the same marker/automap presentation built
///     without the new top-view layers. Scourg additionally visits every offered layer before measuring source retention.
///     The shared memory pool may retain returned buffers; Shared's GUI tile cache, GPU resources and actual presentation
///     remain separate gates. Prior concurrent stress results are not reclassified by this measurement correction.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Benchmark)]
public sealed class DaggerfallWorldMapOpenBenchmarkTests
{
    /// <summary>The number of warm opens following each source-cold open.</summary>
    private const int WarmRuns = 5;

    /// <summary>The unchanged first-tile and added 2D time bound, in milliseconds.</summary>
    private const double MaximumMilliseconds = 1000;

    /// <summary>The unchanged added allocation bound, in bytes.</summary>
    private const long MaximumAllocated = 512L * 1024 * 1024;

    /// <summary>The unchanged added managed-peak growth bound, in bytes.</summary>
    private const long MaximumPeak = 256L * 1024 * 1024;

    /// <summary>The unchanged added retained-source bound, in bytes.</summary>
    private const long MaximumRetained = 128L * 1024 * 1024;

    /// <summary>The same managed-heap sampling period as the Arena open benchmark.</summary>
    private static readonly TimeSpan SamplerPeriod = TimeSpan.FromMilliseconds(10);

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the benchmark.</summary>
    /// <param name="output">Receives raw runs, added figures and retained-source measurements.</param>
    public DaggerfallWorldMapOpenBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Measures one required entry's cold open, five warm opens and, for Scourg, its full layer sweep.</summary>
    /// <param name="region">The original MAPS.BSA region index.</param>
    /// <param name="name">The exact location name in that region.</param>
    /// <param name="dungeon">Whether to open the dungeon rather than the exterior.</param>
    /// <returns>Completion after measurements and tile-source retirement.</returns>
    [Theory(Explicit = true)]
    [InlineData(17, "Daggerfall", false)]
    [InlineData(23, "Wayrest", false)]
    [InlineData(17, "Arkbridge", false)]
    [InlineData(1, "Scourg Barrow", true)]
    public async Task MapOpen_MeetsGateG1(int region, string name, bool dungeon)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        var token = TestContext.Current.CancellationToken;
        await using var adapter = DaggerfallWorldDocumentSource.Open(root, 0);
        var catalog = await adapter.LoadCatalogAsync(token);
        var result = await adapter.Source.LoadCatalogResultAsync(token);
        var location = Assert.Single(result.Maps.Regions[region].Locations, item => item.Name == name);
        var id = dungeon ? DaggerfallWorldIds.Dungeon(region, location.Index) :
            DaggerfallWorldIds.Exterior(region, location.Index);
        Assert.True(catalog.TryGetEntry(id, out var entry), id);
        var failures = new List<string>();
        _output.WriteLine($"{name} | {id} | source-cold; OS cache is not flushed; managed peaks sampled at 10 ms");
        _output.WriteLine("run | first nonempty tile ms | complete fit ms | allocated MiB | peak growth MiB | " +
                          "retained source MiB | after retirement MiB | tile requests | visited layers");

        var cold = await MeasureAsync((clock, lifetime) => OpenTilesAsync(adapter, entry, false, clock, lifetime), token);
        Write("source-cold", cold);
        JudgeFirstTile("source-cold", cold, failures);

        // Use the real game's palette for the old automap baseline; the cold adapter open has already loaded it.
        var palette = dungeon ? null : DaggerfallPalRaw.Parse(await File.ReadAllBytesAsync(
            Path.Combine(root, DaggerfallPalRaw.FileName), token));
        var added = new List<Sample>(WarmRuns);
        for (var run = 1; run <= WarmRuns; run++)
        {
            var baseline = await MeasureAsync((clock, lifetime) =>
                BaselineAsync(adapter.Source, entry, dungeon, palette, clock, lifetime), token);
            var current = await MeasureAsync((clock, lifetime) => OpenTilesAsync(adapter, entry, false, clock, lifetime), token);
            Write($"warm {run} base", baseline);
            Write($"warm {run}", current);
            JudgeFirstTile($"warm {run}", current, failures);
            var difference = Subtract(current, baseline);
            added.Add(difference);
            Write($"warm {run} added", difference);
        }

        var median = new Sample(Median(added.Select(static value => value.FirstMilliseconds)),
            Median(added.Select(static value => value.CompleteMilliseconds)),
            (long)Median(added.Select(static value => (double)value.Allocated)),
            (long)Median(added.Select(static value => (double)value.Peak)),
            (long)Median(added.Select(static value => (double)value.Retained)),
            (long)Median(added.Select(static value => (double)value.AfterRetirement)), 0, 0);
        Write("warm added median", median);
        JudgeAdded(median, failures);

        if (dungeon)
        {
            var baseline = await MeasureAsync((clock, lifetime) =>
                BaselineAsync(adapter.Source, entry, true, null, clock, lifetime), token);
            var sweep = await MeasureAsync((clock, lifetime) => OpenTilesAsync(adapter, entry, true, clock, lifetime), token);
            Write("all offered storeys plus All, retained together", sweep);
            var difference = Subtract(sweep, baseline);
            Write("all offered layers added", difference);
            Assert.True(sweep.Layers > 1, "The Scourg sweep must visit its offered storeys and All.");
            if (difference.Retained > MaximumRetained)
            {
                failures.Add($"Scourg full layer sweep retains {MiB(difference.Retained):F2} MiB above the base (limit 128).");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>Builds the old marker/automap presentation through the existing builders, without top-view sources.</summary>
    /// <param name="source">The same warm source used by the measured open.</param>
    /// <param name="entry">The selected catalog entry.</param>
    /// <param name="dungeon">Whether the entry is a dungeon.</param>
    /// <param name="palette">The game's automap palette for an exterior, or null for a dungeon.</param>
    /// <param name="clock">The measurement clock, already started.</param>
    /// <param name="token">Cancels the load and marker construction.</param>
    /// <returns>The baseline presentation and time to its ready map.</returns>
    private static async Task<Observation> BaselineAsync(DaggerfallWorldSource source, WorldEntry entry,
        bool dungeon, Palette? palette, Stopwatch clock, CancellationToken token)
    {
        WorldMapPresentation map;
        if (dungeon)
        {
            var level = await source.LoadLevelAsync(entry.Id, token);
            Assert.NotNull(level);
            map = DaggerfallWorldInspection.MapPresentation(entry, DaggerfallDungeonMapBuilder.Build(
                level, source, source.CurrentGeneration, cancellationToken: token));
        }
        else
        {
            var level = await source.LoadExteriorAsync(entry.Id, token);
            Assert.NotNull(level);
            map = DaggerfallWorldInspection.MapPresentation(entry, DaggerfallExteriorMapBuilder.Build(
                level, source, source.CurrentGeneration, palette, cancellationToken: token));
        }

        return new Observation(map, clock.Elapsed.TotalMilliseconds, 0, 0);
    }

    /// <summary>Loads real registered map layers and renders the visible fit, or visits every offered Scourg layer.</summary>
    /// <param name="adapter">The actual portable world-view adapter.</param>
    /// <param name="entry">The selected catalog entry.</param>
    /// <param name="sweep">Whether to build every layer, retaining each source until the entry retires.</param>
    /// <param name="clock">The measurement clock, started before the map load.</param>
    /// <param name="token">Both the entry lifetime and tile-request cancellation token.</param>
    /// <returns>The live presentation, first nonempty tile time and visited request/layer counts.</param>
    private static async Task<Observation> OpenTilesAsync(DaggerfallWorldDocumentSource adapter, WorldEntry entry,
        bool sweep, Stopwatch clock, CancellationToken token)
    {
        var map = await adapter.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        try
        {
            var layers = map.Document.Layers.Where(static layer => layer.TileSource is TopDownTileSource).ToArray();
            var visible = Assert.Single(layers, static layer => layer.Visible);
            var selected = sweep ? layers.OrderBy(layer => layer == visible ? 0 : 1).ToArray() : new[] { visible };
            var first = double.PositiveInfinity;
            var requests = 0;
            foreach (var layer in selected)
            {
                var tiles = Assert.IsType<TopDownTileSource>(layer.TileSource);
                var measurement = await RequestTilesAsync(map.Document, tiles, !sweep, clock, token);
                first = Math.Min(first, measurement.FirstMilliseconds);
                requests += measurement.Requests;
            }

            Assert.True(double.IsFinite(first), "No selected layer returned a nonempty tile.");
            return new Observation(map, first, requests, selected.Length);
        }
        catch
        {
            await RetireAsync(map);
            throw;
        }
    }

    /// <summary>Requests the overview first, then fit tiles, through one active pooled-lease worker.</summary>
    /// <param name="document">The map whose bounds the host fits.</param>
    /// <param name="tiles">The production lazy tile source.</param>
    /// <param name="completeFit">Whether to request the full 900-pixel fit as well as the overview pin.</param>
    /// <param name="clock">The clock started before loading the map.</param>
    /// <param name="token">Cancels all requests.</param>
    /// <returns>First nonempty completion, or infinity for an empty storey, and request count.</returns>
    private static async Task<(double FirstMilliseconds, int Requests)> RequestTilesAsync(MapDocument document,
        TopDownTileSource tiles, bool completeFit, Stopwatch clock, CancellationToken token)
    {
        var pin = tiles.Levels.ToList().FindIndex(static level => level.ColumnCount == 1 && level.RowCount == 1 &&
            (long)level.PixelWidth * level.PixelHeight * 4 <= 1024 * 1024);
        Assert.True(pin >= 0, "The production ladder must offer its bounded overview pin.");
        var pinKey = new MapTileKey(pin, 0, 0);
        var keys = new List<MapTileKey> { pinKey };
        if (completeFit)
        {
            var levelIndex = tiles.SelectLevel(900 / Math.Max(document.Bounds.Width, document.Bounds.Height));
            var level = tiles.Levels[levelIndex];
            for (var row = 0; row < level.RowCount; row++)
            {
                for (var column = 0; column < level.ColumnCount; column++)
                {
                    var key = new MapTileKey(levelIndex, column, row);
                    if (key != pinKey)
                    {
                        keys.Add(key);
                    }
                }
            }
        }

        long firstTicks = long.MaxValue;
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            using var lease = await Task.Run(async () =>
                await tiles.LoadTileLeaseAsync(key, MemoryPool<byte>.Shared, token), token);
            token.ThrowIfCancellationRequested();
            if (lease is not null && firstTicks == long.MaxValue)
            {
                firstTicks = clock.ElapsedTicks;
            }
        }

        Assert.True(tiles.State == MapTileSourceState.Ready, tiles.Message);
        return (firstTicks == long.MaxValue ? double.PositiveInfinity :
            firstTicks * 1000.0 / Stopwatch.Frequency, keys.Count);
    }

    /// <summary>Measures one open with the Arena benchmark's GC/allocation/peak approach, then retires every source.</summary>
    /// <param name="operation">The baseline or real adapter open to measure.</param>
    /// <param name="token">The test cancellation token.</param>
    /// <returns>Raw metrics while the presentation is alive, plus heap growth after entry retirement.</returns>
    private static async Task<Sample> MeasureAsync(
        Func<Stopwatch, CancellationToken, Task<Observation>> operation, CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var before = Settled();
        var allocated = GC.GetTotalAllocatedBytes(true);
        Observation? observation = null;
        try
        {
            double complete;
            long peak;
            await using (var sampler = new HeapPeakSampler(SamplerPeriod))
            {
                var clock = Stopwatch.StartNew();
                observation = await operation(clock, lifetime.Token);
                complete = clock.Elapsed.TotalMilliseconds;
                peak = await sampler.StopAsync() - before;
            }

            allocated = GC.GetTotalAllocatedBytes(true) - allocated;
            var retained = Settled() - before;
            GC.KeepAlive(observation);
            await lifetime.CancelAsync();
            await RetireAsync(observation.Map);
            var afterRetirement = Settled() - before;
            GC.KeepAlive(observation);
            return new Sample(observation.FirstMilliseconds, complete, allocated, Math.Max(0, peak), retained,
                afterRetirement, observation.Requests, observation.Layers);
        }
        finally
        {
            await lifetime.CancelAsync();
            if (observation is not null)
            {
                await RetireAsync(observation.Map);
            }
        }
    }

    /// <summary>Awaits retirement of every production tile source registered for an entry.</summary>
    /// <param name="map">The presentation whose sources are no longer needed.</param>
    /// <returns>Completion after all source builds and requests have drained.</returns>
    private static async Task RetireAsync(WorldMapPresentation map)
    {
        foreach (var tiles in map.Document.Layers.Select(static layer => layer.TileSource).OfType<TopDownTileSource>())
        {
            await tiles.DisposeAsync();
        }
    }

    /// <summary>Writes all raw values without substituting medians for the individual runs.</summary>
    /// <param name="label">The entry/run stage.</param>
    /// <param name="sample">The measured or baseline-subtracted figures.</param>
    private void Write(string label, Sample sample)
    {
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{label} | {sample.FirstMilliseconds:F3} | {sample.CompleteMilliseconds:F3} | " +
            $"{MiB(sample.Allocated):F3} | {MiB(sample.Peak):F3} | {MiB(sample.Retained):F3} | " +
            $"{MiB(sample.AfterRetirement):F3} | {sample.Requests} | {sample.Layers}"));
    }

    /// <summary>Checks the raw first-tile bound on every cold and warm run.</summary>
    /// <param name="label">The run label.</param>
    /// <param name="sample">The raw measured open.</param>
    /// <param name="failures">Receives failures without aborting remaining measurements.</param>
    private static void JudgeFirstTile(string label, Sample sample, List<string> failures)
    {
        if (sample.FirstMilliseconds > MaximumMilliseconds)
        {
            failures.Add(string.Create(CultureInfo.InvariantCulture,
                $"{label}: first nonempty tile {sample.FirstMilliseconds:F3} ms exceeds 1000 ms."));
        }
    }

    /// <summary>Checks the unchanged added warm median G1 limits from the original handoff.</summary>
    /// <param name="sample">The medians of the five baseline-subtracted measurements.</param>
    /// <param name="failures">Receives every failed bound.</param>
    private static void JudgeAdded(Sample sample, List<string> failures)
    {
        if (sample.FirstMilliseconds > MaximumMilliseconds)
        {
            failures.Add("Added first-tile median exceeds 1000 ms.");
        }
        if (sample.Allocated > MaximumAllocated)
        {
            failures.Add("Added allocation median exceeds 512 MiB.");
        }
        if (sample.Peak > MaximumPeak)
        {
            failures.Add("Added managed-peak growth median exceeds 256 MiB.");
        }
        if (sample.Retained > MaximumRetained)
        {
            failures.Add("Added retained-source median exceeds 128 MiB.");
        }
    }

    /// <summary>Subtracts the old-map costs without clamping away negative observations.</summary>
    /// <param name="current">The real top-view open.</param>
    /// <param name="baseline">The corresponding base map.</param>
    /// <returns>Added values for reporting and median calculation.</returns>
    private static Sample Subtract(Sample current, Sample baseline) => new(
        current.FirstMilliseconds - baseline.FirstMilliseconds, current.CompleteMilliseconds - baseline.CompleteMilliseconds,
        current.Allocated - baseline.Allocated, current.Peak - baseline.Peak, current.Retained - baseline.Retained,
        current.AfterRetirement - baseline.AfterRetirement, current.Requests, current.Layers);

    /// <summary>Returns the middle value of the five observations.</summary>
    /// <param name="values">The five measured values.</param>
    /// <returns>The median without rounding.</returns>
    private static double Median(IEnumerable<double> values) => values.Order().ElementAt(WarmRuns / 2);

    /// <summary>Gets managed bytes after the same full collections as the existing Arena benchmark.</summary>
    /// <returns>Live managed heap bytes.</returns>
    private static long Settled()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        return GC.GetTotalMemory(true);
    }

    /// <summary>Converts bytes to binary mebibytes.</summary>
    /// <param name="bytes">The signed byte count.</param>
    /// <returns>The unrounded mebibyte count.</returns>
    private static double MiB(long bytes) => bytes / (1024.0 * 1024.0);

    /// <summary>A live presentation and its observed first-tile completion/counts; it holds no raster arrays.</summary>
    private sealed record Observation(WorldMapPresentation Map, double FirstMilliseconds, int Requests, int Layers);

    /// <summary>One raw open or the difference from its old-map baseline.</summary>
    private sealed record Sample(double FirstMilliseconds, double CompleteMilliseconds, long Allocated, long Peak,
        long Retained, long AfterRetirement, int Requests, int Layers);

    /// <summary>The existing Arena benchmark's periodic managed-heap peak sampler.</summary>
    private sealed class HeapPeakSampler : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _task;
        private long _peak;

        /// <summary>Begins sampling the current process's managed heap.</summary>
        /// <param name="period">The time between samples.</param>
        public HeapPeakSampler(TimeSpan period)
        {
            _peak = GC.GetTotalMemory(false);
            _task = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(period);
                try
                {
                    while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false))
                    {
                        var size = GC.GetTotalMemory(false);
                        if (size > Interlocked.Read(ref _peak))
                        {
                            Interlocked.Exchange(ref _peak, size);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // The owner ended this sample.
                }
            }, CancellationToken.None);
        }

        /// <summary>Stops sampling and returns the greatest observed managed heap size.</summary>
        /// <returns>The larger of the sampled peak and current size.</returns>
        public async Task<long> StopAsync()
        {
            if (!_stop.IsCancellationRequested)
            {
                await _stop.CancelAsync().ConfigureAwait(false);
                await _task.ConfigureAwait(false);
            }

            return Math.Max(Interlocked.Read(ref _peak), GC.GetTotalMemory(false));
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
            _stop.Dispose();
        }
    }
}
