using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Explicit A3 G1/G2 measurements: a cold open then five warm runs per entry, with rendering caches cleared.
///     Directory qualification retains all five required entries. The CD's available MIF gate is reported separately;
///     the current generator has no CITYDATA.65 route, so that result cannot close its generated-entry qualification.
///     Run this class alone: allocations are process-wide, peak heap is sampled, and retained bytes use blocking GC.
///     Baseline excludes the retired averages and times the same plane-derived map minus the new stroke build;
///     this conservatively overstates added work. Native presentation and its first-draw timing remain separate gates.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Benchmark)]
public sealed class ArenaWorldMapOpenBenchmarkTests
{
    /// <summary>The warm runs measured after each entry's cold open.</summary>
    private const int WarmRuns = 5;

    /// <summary>G1: the most a 2D open may add, in milliseconds.</summary>
    private const double MaximumAdded2DMilliseconds = 1000;

    /// <summary>G1: the most a 2D open may allocate on top of the base.</summary>
    private const long MaximumAddedAllocatedBytes = 512L * 1024 * 1024;

    /// <summary>G1: the most a 2D open may grow the managed heap's peak on top of the base.</summary>
    private const long MaximumAddedPeakBytes = 256L * 1024 * 1024;

    /// <summary>G1: the most a 2D open may leave retained on top of the base.</summary>
    private const long MaximumAddedRetainedBytes = 128L * 1024 * 1024;

    /// <summary>G2: the most a 3D-first open may add, in milliseconds.</summary>
    private const double MaximumAdded3DFirstMilliseconds = 150;

    /// <summary>The managed-heap sampler's period.</summary>
    private static readonly TimeSpan SamplerPeriod = TimeSpan.FromMilliseconds(10);

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the benchmark.</summary>
    /// <param name="output">Where the figures are written.</param>
    public ArenaWorldMapOpenBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    ///     Measures every entry's open and judges gates G1 and G2 (see the type remarks). Explicit: run it by name.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task MapOpen_MeetsGatesG1AndG2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        await RunGatesAsync(root, requireFive: true);
    }

    /// <summary>Available CD MIF measurement only; does not qualify the missing generated-map matrix.</summary>
    [Fact(Explicit = true)]
    public async Task CdMifOpen_MeetsAvailableG1AndG2_GeneratedEntriesRemainOpen()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.DiscMedia("The Elder Scrolls - Arena (1994-10-18, PC - Final)",
            "Elder Scrolls, The - Chapter One - Arena (USA).chd");
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena v1.07 CD image"));
        await RunGatesAsync(root, requireFive: false);
    }

    private async Task RunGatesAsync(string root, bool requireFive)
    {
        var token = TestContext.Current.CancellationToken;
        await using var adapter = ArenaWorldDocumentSource.Open(root, 0);
        var source = adapter.Source;
        await adapter.LoadCatalogAsync(token);
        var catalog = source.CatalogResult;
        Assert.NotNull(catalog);
        var entries = new List<(string Label, string DocumentId)>
        {
            ("IMPERIAL.MIF", ArenaWorldIds.MifLevel("IMPERIAL.MIF", 0))
        };
        if (requireFive)
        {
            Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
                "The five-entry matrix is unavailable: " + source.GeneratorUnavailableReason);
        }
        _output.WriteLine(requireFive ? "Required five-entry directory matrix" :
            "Partial CD MIF matrix; generated-entry qualification remains OPEN.");
        if (source.GeneratorUnavailableReason is null)
        {
            entries.Add(("city 0:3", ArenaWorldIds.City(0, 3)));
            entries.Add(("city 0:24", ArenaWorldIds.City(0, 24)));
            entries.Add(("window (31, 31) of 0:3",
                ArenaWorldIds.Wilderness(0, 3, ArenaWorldSource.WildernessCorner, ArenaWorldSource.WildernessCorner)));
        }
        else
        {
            _output.WriteLine("generated entries skipped: " + source.GeneratorUnavailableReason);
        }

        _output.WriteLine("entry | run | base ms | thin walls ms | A3 map + first tiles ms | added 2D ms | added allocated MB | " +
                          "added peak MB | added retained MB | 3D-first pre ms | 3D-first A3 ms | added 3D-first ms | " +
                          "reads | raster");
        var failures = new List<string>();
        foreach (var (label, documentId) in entries)
        {
            await MeasureAndJudgeAsync(adapter, catalog, label, documentId, failures, token);
        }

        // The scan for the largest city generates every city, so it runs after the named entries' cold opens.
        if (source.GeneratorUnavailableReason is null)
        {
            var largest = await LargestCityAsync(source, catalog, token);
            // Discovery generated cities on the original source. A new source preserves a cold entry open.
            await using var fresh = ArenaWorldDocumentSource.Open(root, 0);
            await fresh.LoadCatalogAsync(token);
            var freshCatalog = fresh.Source.CatalogResult;
            Assert.NotNull(freshCatalog);
            await MeasureAndJudgeAsync(fresh, freshCatalog, "largest city " + largest.Label, largest.Id, failures, token);
            await MeasureTwoSetRetentionAsync(adapter, catalog, ArenaWorldIds.MifLevel("IMPERIAL.MIF", 0),
                largest.Id, failures, token);
        }

        if (failures.Count > 0)
        {
            Assert.Fail("Gate(s) failed: " + string.Join("; ", failures));
        }
    }

    /// <summary>One entry measured (<see cref="MeasureEntryAsync" />), its medians written, and its gates judged.</summary>
    private async Task MeasureAndJudgeAsync(ArenaWorldDocumentSource adapter, ArenaWorldCatalogResult catalog,
        string label, string documentId, List<string> failures, CancellationToken cancellationToken)
    {
        var entry = EntryOf(catalog, documentId);
        var medians = await MeasureEntryAsync(adapter, entry, documentId, label, cancellationToken);
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{label} | median | added 2D {medians.Added2DMilliseconds:F0} ms, " +
            $"allocated {Mb(medians.AddedAllocated):F1} MB, " +
            $"peak {Mb(medians.AddedPeak):F1} MB, retained {Mb(medians.AddedRetained):F1} MB; added 3D-first " +
            $"{medians.Added3DFirstMilliseconds:F0} ms"));
        Judge(failures, label, medians);
    }

    /// <summary>
    ///     One entry: the cold open, then the warm runs (see the type remarks); the medians of the added figures.
    /// </summary>
    private async Task<Medians> MeasureEntryAsync(ArenaWorldDocumentSource adapter, WorldEntry entry,
        string documentId, string label, CancellationToken cancellationToken)
    {
        var source = adapter.Source;
        await source.DropTopViewCachesAsync(cancellationToken);
        var (cold, coldMap) = await MeasureAsync(async () => await FirstTilesAsync(adapter, entry, cancellationToken));
        Assert.NotNull(coldMap);
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{label} | cold | | | {cold.Time.TotalMilliseconds:F0} (level load included) | | " +
            $"{Mb(cold.Allocated):F1} (A3 map plus first tiles) | {Mb(cold.Peak):F1} | {Mb(cold.Retained):F1} | | | | | " +
            $"{RasterOf(coldMap.Document)}"));
        var level = await source.LoadLevelAsync(documentId, cancellationToken);
        Assert.NotNull(level);
        var fogInterior = level.Textures?.Ceiling.FogInterior ?? false;

        var added2D = new List<double>();
        var addedAllocated = new List<double>();
        var addedPeak = new List<double>();
        var addedRetained = new List<double>();
        var added3DFirst = new List<double>();
        for (var run = 1; run <= WarmRuns; run++)
        {
            var thinWalls = Stopwatch.StartNew();
            var walls = ArenaThinWalls.Build(level.Planes, level.Kind, fogInterior);
            var thinWallsTime = thinWalls.Elapsed;
            GC.KeepAlive(walls);

            var (baseline, _) = await MeasureAsync(async () =>
            {
                var loaded = await source.LoadLevelAsync(documentId, cancellationToken);
                Assert.NotNull(loaded);
                return ArenaWorldInspection.MapPresentation(entry,
                    ArenaWorldMapBuilder.Build(loaded, source, source.CurrentGeneration).Document);
            });
            await source.DropTopViewCachesAsync(cancellationToken);
            var reads = source.ModelReadCount;
            var builds = source.SurfaceBuildCount;
            var (open, map) = await MeasureAsync(async () => await FirstTilesAsync(adapter, entry, cancellationToken));
            Assert.NotNull(map);
            Assert.Equal(reads + 1, source.ModelReadCount);
            Assert.Equal(builds + 1, source.SurfaceBuildCount);

            await source.DropTopViewCachesAsync(cancellationToken);
            var pre = await ThreeDFirstAsync(adapter, entry, documentId, false, cancellationToken);
            await source.DropTopViewCachesAsync(cancellationToken);
            reads = source.ModelReadCount;
            builds = source.SurfaceBuildCount;
            var withTopView = await ThreeDFirstAsync(adapter, entry, documentId, true, cancellationToken);
            var readsIn3DFirst = source.ModelReadCount - reads;
            Assert.Equal(1, readsIn3DFirst);
            Assert.Equal(builds, source.SurfaceBuildCount);

            var baseTime = baseline.Time - thinWallsTime;
            var added = (open.Time - baseTime).TotalMilliseconds;
            var addedThree = (withTopView - pre).TotalMilliseconds;
            added2D.Add(added);
            addedAllocated.Add(open.Allocated - baseline.Allocated);
            addedPeak.Add(open.Peak - baseline.Peak);
            addedRetained.Add(open.Retained - baseline.Retained);
            added3DFirst.Add(addedThree);
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{label} | warm {run} | {baseline.Time.TotalMilliseconds:F0} | {thinWallsTime.TotalMilliseconds:F1} | " +
                $"{open.Time.TotalMilliseconds:F0} | {added:F0} | {Mb(open.Allocated - baseline.Allocated):F1} | " +
                $"{Mb(open.Peak - baseline.Peak):F1} | {Mb(open.Retained - baseline.Retained):F1} | " +
                $"{pre.TotalMilliseconds:F0} | {withTopView.TotalMilliseconds:F0} | {addedThree:F0} | " +
                $"{readsIn3DFirst} | {RasterOf(map.Document)}"));
        }

        return new Medians(Median(added2D), (long)Median(addedAllocated), (long)Median(addedPeak),
            (long)Median(addedRetained), Median(added3DFirst));
    }

    /// <summary>
    ///     A 3D-first open as the host performs it, timed: the map (with its top view, or the base without one, as before
    ///     A2), then the scene, then the model through the scene's content provider, as the 3D view's composer asks for it.
    /// </summary>
    private static async Task<TimeSpan> ThreeDFirstAsync(ArenaWorldDocumentSource adapter, WorldEntry entry,
        string documentId, bool withTopView, CancellationToken cancellationToken)
    {
        var source = adapter.Source;
        var clock = Stopwatch.StartNew();
        if (withTopView)
        {
            Assert.NotNull(await adapter.LoadMapAsync(entry, cancellationToken));
        }
        else
        {
            var level = await source.LoadLevelAsync(documentId, cancellationToken);
            Assert.NotNull(level);
            GC.KeepAlive(ArenaWorldInspection.MapPresentation(entry,
                ArenaWorldMapBuilder.Build(level, source, source.CurrentGeneration).Document));
        }

        var scene = await adapter.LoadSceneAsync(entry, cancellationToken);
        Assert.NotNull(scene);
        var key = Assert.Single(scene.Document.Instances).ModelKey;
        Assert.NotNull(scene.Document.Content);
        var model = await scene.Document.Content.LoadModelAsync(key, cancellationToken);
        Assert.NotNull(model);
        return clock.Elapsed;
    }

    /// <summary>One open, measured (see the type remarks): time, allocated bytes, peak growth and retained bytes.</summary>
    private static async Task<(Sample Sample, T Result)> MeasureAsync<T>(Func<Task<T>> open)
    {
        var before = Settled();
        var allocated = GC.GetTotalAllocatedBytes(true);
        T result;
        TimeSpan time;
        long peak;
        await using (var sampler = new HeapPeakSampler(SamplerPeriod))
        {
            var clock = Stopwatch.StartNew();
            result = await open();
            time = clock.Elapsed;
            peak = await sampler.StopAsync() - before;
        }

        allocated = GC.GetTotalAllocatedBytes(true) - allocated;
        var retained = Settled() - before;
        GC.KeepAlive(result);
        return (new Sample(time, allocated, Math.Max(0, peak), retained), result);
    }

    /// <summary>The gates the medians must meet (section 15.6); each failure is named with its figure.</summary>
    private static void Judge(List<string> failures, string label, Medians medians)
    {
        var culture = CultureInfo.InvariantCulture;
        if (medians.Added2DMilliseconds > MaximumAdded2DMilliseconds)
        {
            failures.Add(string.Create(culture, $"G1 {label}: 2D open adds {medians.Added2DMilliseconds:F0} ms"));
        }

        if (medians.AddedAllocated > MaximumAddedAllocatedBytes)
        {
            failures.Add(string.Create(culture, $"G1 {label}: 2D open allocates {Mb(medians.AddedAllocated):F1} MB more"));
        }

        if (medians.AddedPeak > MaximumAddedPeakBytes)
        {
            failures.Add(string.Create(culture, $"G1 {label}: 2D open grows the peak {Mb(medians.AddedPeak):F1} MB more"));
        }

        if (medians.AddedRetained > MaximumAddedRetainedBytes)
        {
            failures.Add(string.Create(culture, $"G1 {label}: 2D open retains {Mb(medians.AddedRetained):F1} MB more"));
        }

        if (medians.Added3DFirstMilliseconds > MaximumAdded3DFirstMilliseconds)
        {
            failures.Add(string.Create(culture,
                $"G2 {label}: 3D-first open adds {medians.Added3DFirstMilliseconds:F0} ms"));
        }
    }

    /// <summary>The catalog entry that opens a document and offers a map.</summary>
    private static WorldEntry EntryOf(ArenaWorldCatalogResult catalog, string documentId)
    {
        var entry = catalog.Catalog.Entries.FirstOrDefault(candidate =>
            catalog.Targets.TryGetValue(candidate.Id, out var target) && target.Document?.Id == documentId &&
            candidate.HasMap2D);
        Assert.NotNull(entry);
        return entry;
    }

    /// <summary>The generated city with the most voxels (the five largest are written to the output).</summary>
    private async Task<(string Label, string Id)> LargestCityAsync(ArenaWorldSource source,
        ArenaWorldCatalogResult catalog, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var cities = new List<(string Label, string Id, int Voxels)>();
        foreach (var document in catalog.Documents.Values.Where(static document =>
                     document.Kind == ArenaWorldDocumentKind.City))
        {
            var level = await source.LoadLevelAsync(document.Id, cancellationToken);
            if (level is not null)
            {
                cities.Add((document.Label, document.Id, level.Planes.Width * level.Planes.Depth));
            }
        }

        Assert.NotEmpty(cities);
        var largest = cities.OrderByDescending(static city => city.Voxels)
            .ThenBy(static city => city.Id, StringComparer.Ordinal).Take(5).ToList();
        foreach (var (label, id, voxels) in largest)
        {
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"large city: {label} ({id}), {voxels:N0} voxels"));
        }

        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{cities.Count} cities generated to find the largest in {clock.Elapsed.TotalSeconds:F1} s"));
        return (largest[0].Label, largest[0].Id);
    }

    private async Task MeasureTwoSetRetentionAsync(ArenaWorldDocumentSource adapter, ArenaWorldCatalogResult catalog,
        string firstId, string secondId, List<string> failures, CancellationToken token)
    {
        Assert.NotEqual(firstId, secondId);
        var source = adapter.Source;
        var first = EntryOf(catalog, firstId);
        var second = EntryOf(catalog, secondId);
        var retained = new List<double>();
        for (var run = 1; run <= WarmRuns; run++)
        {
            await source.DropTopViewCachesAsync(token);
            var (baseline, _) = await MeasureAsync(async () =>
            {
                var a = await source.LoadLevelAsync(firstId, token);
                Assert.NotNull(a);
                var b = await source.LoadLevelAsync(secondId, token);
                Assert.NotNull(b);
                return new[] { ArenaWorldMapBuilder.Build(a, source, source.CurrentGeneration),
                    ArenaWorldMapBuilder.Build(b, source, source.CurrentGeneration) };
            });
            var builds = source.SurfaceBuildCount;
            var (loaded, _) = await MeasureAsync(async () =>
            {
                await FirstTilesAsync(adapter, first, token);
                return await FirstTilesAsync(adapter, second, token);
            });
            Assert.Equal(builds + 2, source.SurfaceBuildCount);
            retained.Add(loaded.Retained - baseline.Retained);
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"two-set retained run {run} | added {Mb(loaded.Retained - baseline.Retained):F1} MiB"));
        }
        var added = (long)Median(retained);
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"IMPERIAL + largest city | two-set retained added {Mb(added):F1} MiB (model plus both surface sets)"));
        if (added > MaximumAddedRetainedBytes)
        {
            failures.Add("A3 two-set retained bytes exceed 128 MiB above the plane-map baseline.");
        }
    }

    /// <summary>Requests the complete 900-device-pixel fit level and its pin through the real tile source.</summary>
    private static async Task<WorldMapPresentation> FirstTilesAsync(ArenaWorldDocumentSource adapter,
        WorldEntry entry, CancellationToken token)
    {
        var map = await adapter.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var tiles = map.Document.Layers.Single(static layer =>
            layer.Id == ArenaTopView.TopLayerId).TileSource;
        Assert.NotNull(tiles);
        var density = 900 / Math.Max(map.Document.Bounds.Width, map.Document.Bounds.Height);
        var selected = tiles.SelectLevel(density);
        var requests = new List<Task<MapRaster?>>();
        var level = tiles.Levels[selected];
        for (var row = 0; row < level.RowCount; row++)
        {
            for (var column = 0; column < level.ColumnCount; column++)
            {
                var key = new MapTileKey(selected, column, row);
                requests.Add(Task.Run(async () => await tiles.LoadTileAsync(key, token), token));
            }
        }

        var pin = tiles.Levels.ToList().FindIndex(static candidate =>
            candidate.ColumnCount == 1 && candidate.RowCount == 1 &&
            (long)candidate.PixelWidth * candidate.PixelHeight * 4 <= 1024 * 1024);
        Assert.True(pin >= 0);
        requests.Add(Task.Run(async () => await tiles.LoadTileAsync(new MapTileKey(pin, 0, 0), token), token));
        var rasters = await Task.WhenAll(requests);
        Assert.Contains(rasters, static raster => raster is not null);
        Assert.Equal(MapTileSourceState.Ready, Assert.IsAssignableFrom<IMapTileSourceStatus>(tiles).State);
        GC.KeepAlive(rasters);
        return map;
    }

    private static string RasterOf(MapDocument document)
    {
        var tiles = document.Layers.FirstOrDefault(static layer => layer.Id == ArenaTopView.TopLayerId)?.TileSource;
        return tiles is null ? "no tile source" : string.Create(CultureInfo.InvariantCulture,
            $"{tiles.Levels.Count} levels, status {((IMapTileSourceStatus)tiles).State}");
    }

    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <summary>The managed bytes reachable after a full blocking, compacting collection.</summary>
    private static long Settled()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        return GC.GetTotalMemory(true);
    }

    private static double Mb(long bytes)
    {
        return bytes / (1024.0 * 1024.0);
    }

    /// <summary>One open's figures.</summary>
    private sealed record Sample(TimeSpan Time, long Allocated, long Peak, long Retained);

    /// <summary>An entry's medians of the added figures over its warm runs.</summary>
    private sealed record Medians(
        double Added2DMilliseconds,
        long AddedAllocated,
        long AddedPeak,
        long AddedRetained,
        double Added3DFirstMilliseconds);

    /// <summary>Samples the managed heap's size every period until stopped, keeping the largest.</summary>
    private sealed class HeapPeakSampler : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _task;
        private long _peak;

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
                    // Stopped.
                }
            }, CancellationToken.None);
        }

        /// <summary>Stops the sampler and returns the largest heap size it saw.</summary>
        public async Task<long> StopAsync()
        {
            if (!_stop.IsCancellationRequested)
            {
                await _stop.CancelAsync().ConfigureAwait(false);
                await _task.ConfigureAwait(false);
            }

            return Math.Max(Interlocked.Read(ref _peak), GC.GetTotalMemory(false));
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync().ConfigureAwait(false);
            _stop.Dispose();
        }
    }
}
