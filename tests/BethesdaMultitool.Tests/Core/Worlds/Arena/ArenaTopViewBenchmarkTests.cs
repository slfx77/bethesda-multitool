using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena top view's open costs on the retail install (textured 2D maps design, sections 8 and 15.4; A2's gates G1
///     and G2): for IMPERIAL.MIF, the largest generated city (the five largest by voxel count are listed), cities 0:3 and
///     0:24 and window (31, 31) of 0:3, through <see cref="ArenaWorldSource" />, the Preview read, the surface build (both
///     lowerings), the interim raster in parallel strips, the bytes allocated, the managed heap's peak growth (a 10 ms
///     sampler) and the bytes retained once the open completes, against the same entry's map built without its top view
///     (the strokes and markers alone; the texture averages it was measured against before slice A2 are deleted); the
///     3D-first share (surface build and raster with the model already read); per-tile render times
///     at every level of IMPERIAL.MIF; the surface set's and its images' bytes. A measurement, never a gate: it asserts only
///     that each open produced its raster.
/// </summary>
/// <remarks>
///     Runs (DR7): each entry's first open in the process is recorded as its cold open; <see cref="WarmRuns" /> warm runs
///     follow, with the JIT and the source's plane cache warm and the model read again each time: the source's one-entry
///     model cache (slice A2) is dropped before every read, so a run never measures the cache. The open through the world
///     adapter itself, with gates G1 and G2, is <see cref="ArenaWorldMapOpenBenchmarkTests" />'s.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Benchmark)]
public sealed class ArenaTopViewBenchmarkTests
{
    /// <summary>The warm runs measured after each entry's cold open.</summary>
    private const int WarmRuns = 3;

    /// <summary>The managed-heap sampler's period.</summary>
    private static readonly TimeSpan SamplerPeriod = TimeSpan.FromMilliseconds(10);

    private readonly ITestOutputHelper _output;

    /// <summary>Creates the benchmark.</summary>
    /// <param name="output">Where the figures are written.</param>
    public ArenaTopViewBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Measures every entry's open, then IMPERIAL.MIF's tiles (see the type remarks). Explicit: run it by name.</summary>
    [Fact(Explicit = true)]
    public async Task TopView_OpenCosts()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        var token = TestContext.Current.CancellationToken;
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogResultAsync(token);
        var entries = new List<(string Label, string DocumentId)>
        {
            ("IMPERIAL.MIF", ArenaWorldIds.MifLevel("IMPERIAL.MIF", 0))
        };
        if (source.GeneratorUnavailableReason is null)
        {
            var largest = await LargestCitiesAsync(source, catalog, token);
            foreach (var (label, id, voxels) in largest)
            {
                _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"large city: {label} ({id}), {voxels:N0} voxels"));
            }

            entries.Add(("largest city " + largest[0].Label, largest[0].Id));
            entries.Add(("city 0:3", ArenaWorldIds.City(0, 3)));
            entries.Add(("city 0:24", ArenaWorldIds.City(0, 24)));
            entries.Add(("window (31, 31) of 0:3",
                ArenaWorldIds.Wilderness(0, 3, ArenaWorldSource.WildernessCorner, ArenaWorldSource.WildernessCorner)));
        }
        else
        {
            _output.WriteLine("generated entries skipped: " + source.GeneratorUnavailableReason);
        }

        _output.WriteLine("entry | run | read ms | build ms | raster ms | 3D-first ms | allocated MB | peak growth MB | " +
                          "retained MB | no-top-view map retained MB | set MB | images MB | raster");
        foreach (var (label, documentId) in entries)
        {
            var baseline = await BaseRetainedAsync(source, documentId, token);
            for (var run = 0; run <= WarmRuns; run++)
            {
                var measured = await MeasureAsync(source, documentId, token);
                Assert.True(measured.RasterBytes > 0, label);
                _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{label} | {(run == 0 ? "cold" : "warm " + run)} | {measured.Read.TotalMilliseconds:F0} | " +
                    $"{measured.Build.TotalMilliseconds:F0} | {measured.Raster.TotalMilliseconds:F0} | " +
                    $"{measured.ThreeDFirst.TotalMilliseconds:F0} | {Mb(measured.Allocated):F1} | " +
                    $"{Mb(measured.PeakGrowth):F1} | {Mb(measured.Retained):F1} | " +
                    $"{(baseline is { } today ? Mb(today).ToString("F1", CultureInfo.InvariantCulture) : "n/a")} | " +
                    $"{Mb(measured.SetBytes):F1} | {Mb(measured.ImageBytes):F1} | {measured.RasterSize}"));
            }
        }

        await TileTimesAsync(source, ArenaWorldIds.MifLevel("IMPERIAL.MIF", 0), token);
    }

    /// <summary>One open: read, build, interim raster, then the 3D-first share over the model already read.</summary>
    private static async Task<Measurement> MeasureAsync(ArenaWorldSource source, string documentId,
        CancellationToken cancellationToken)
    {
        var level = await source.LoadLevelAsync(documentId, cancellationToken);
        Assert.NotNull(level);
        var planes = level.Planes;
        await source.DropTopViewCachesAsync(cancellationToken);
        var before = Settled();
        var allocated = GC.GetTotalAllocatedBytes(true);
        TopDownSurfaceSet set;
        byte[] raster;
        TimeSpan read;
        TimeSpan build;
        TimeSpan rasterTime;
        long peak;
        string rasterSize;
        ModelDocument? model;
        await using (var sampler = new HeapSampler(SamplerPeriod))
        {
            var clock = Stopwatch.StartNew();
            model = await source.LoadModelAsync(documentId, cancellationToken);
            Assert.NotNull(model);
            read = clock.Elapsed;
            set = await ArenaTopView.BuildAsync(model, documentId, planes.Width, planes.Depth, cancellationToken);
            build = clock.Elapsed - read;
            var interim = ArenaTopView.LevelOf(HistoricalReferenceScale(planes.Width, planes.Depth));
            raster = TopDownRasterizer.RenderLevel(set, interim, 256, cancellationToken);
            rasterTime = clock.Elapsed - read - build;
            rasterSize = string.Create(CultureInfo.InvariantCulture,
                $"{set.Ladder.PixelWidth(interim)} x {set.Ladder.PixelHeight(interim)}, " +
                $"{(set.HasDirectPath ? "direct" : "by reduction")}");
            peak = await sampler.StopAsync() - before;
        }

        allocated = GC.GetTotalAllocatedBytes(true) - allocated;
        var retained = Settled() - before;
        GC.KeepAlive(raster);
        var setBytes = set.EstimatedBytes;
        var imageBytes = set.ImageBytes;
        GC.KeepAlive(set);

        var clock3D = Stopwatch.StartNew();
        var again = await ArenaTopView.BuildAsync(model, documentId, planes.Width, planes.Depth, cancellationToken);
        var interimAgain = ArenaTopView.LevelOf(HistoricalReferenceScale(planes.Width, planes.Depth));
        var rasterAgain = TopDownRasterizer.RenderLevel(again, interimAgain, 256, cancellationToken);
        var threeDFirst = clock3D.Elapsed;
        GC.KeepAlive(rasterAgain);
        return new Measurement(read, build, rasterTime, threeDFirst, allocated, Math.Max(0, peak), retained, setBytes,
            imageBytes, raster.LongLength, rasterSize);
    }

    /// <summary>
    ///     The same entry's map without its top view (its strokes and markers, built from the cached level): the bytes it
    ///     retains, or null when the level does not load. The pre-A2 open also painted a one-pixel-a-voxel averages raster,
    ///     which A2 deletes; it held at most 64 KiB a plane.
    /// </summary>
    private static async Task<long?> BaseRetainedAsync(ArenaWorldSource source, string documentId,
        CancellationToken cancellationToken)
    {
        var level = await source.LoadLevelAsync(documentId, cancellationToken);
        if (level is null)
        {
            return null;
        }

        var before = Settled();
        var map = ArenaWorldMapBuilder.Build(level, source, source.CurrentGeneration);
        var retained = Settled() - before;
        GC.KeepAlive(map);
        return retained;
    }

    /// <summary>The five generated cities with the most voxels: label, document identity and voxel count.</summary>
    private static async Task<List<(string Label, string Id, int Voxels)>> LargestCitiesAsync(ArenaWorldSource source,
        ArenaWorldCatalogResult catalog, CancellationToken cancellationToken)
    {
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
        return [.. cities.OrderByDescending(static city => city.Voxels).ThenBy(static city => city.Id, StringComparer.Ordinal)
            .Take(5)];
    }

    /// <summary>Times the first and the center tile of every level of one entry's top view.</summary>
    private async Task TileTimesAsync(ArenaWorldSource source, string documentId, CancellationToken cancellationToken)
    {
        var level = await source.LoadLevelAsync(documentId, cancellationToken);
        var model = await source.LoadModelAsync(documentId, cancellationToken);
        Assert.NotNull(level);
        Assert.NotNull(model);
        var set = await ArenaTopView.BuildAsync(model, documentId, level.Planes.Width, level.Planes.Depth,
            cancellationToken);
        var ladder = set.Ladder;
        _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"tiles of {documentId}: {set.TriangleCount:N0} triangles, {(set.HasDirectPath ? "direct path" : "by reduction")}, " +
            $"set {Mb(set.EstimatedBytes):F1} MB, images {Mb(set.ImageBytes):F1} MB"));
        for (var index = 0; index < ladder.LevelCount; index++)
        {
            var tile = ladder.TilePixels(index);
            var columns = ladder.TileColumns(index);
            var rows = ladder.TileRows(index);
            var clock = Stopwatch.StartNew();
            var first = TopDownRasterizer.Render(set, index, 0, 0, Math.Min(tile, ladder.PixelWidth(index)),
                Math.Min(tile, ladder.PixelHeight(index)), cancellationToken);
            var firstTime = clock.Elapsed;
            var x = columns / 2 * tile;
            var y = rows / 2 * tile;
            clock.Restart();
            var center = TopDownRasterizer.Render(set, index, x, y, Math.Min(tile, ladder.PixelWidth(index) - x),
                Math.Min(tile, ladder.PixelHeight(index) - y), cancellationToken);
            var centerTime = clock.Elapsed;
            Assert.NotEmpty(first);
            Assert.NotEmpty(center);
            _output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"level {index} ({ladder.PixelsPerUnit(index) * ArenaWorldFrame.UnitsPerVoxel:G} px a voxel): " +
                $"{columns} x {rows} tiles of {tile}; first {firstTime.TotalMilliseconds:F1} ms, center " +
                $"{centerTime.TotalMilliseconds:F1} ms"));
        }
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
    private sealed record Measurement(
        TimeSpan Read,
        TimeSpan Build,
        TimeSpan Raster,
        TimeSpan ThreeDFirst,
        long Allocated,
        long PeakGrowth,
        long Retained,
        long SetBytes,
        long ImageBytes,
        long RasterBytes,
        string RasterSize);

    /// <summary>Samples the managed heap's size every period until stopped, keeping the largest.</summary>
    private sealed class HeapSampler : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _task;
        private long _peak;

        public HeapSampler(TimeSpan period)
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
    /// <summary>The saved A1/A2 comparison image format, not a production map rendering policy.</summary>
    private static int HistoricalReferenceScale(int width, int depth)
    {
        var scale = 64;
        while (Math.Max(width, depth) * scale > 2048 && scale > 1)
        {
            scale /= 2;
        }

        return scale;
    }

}
