using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using ImageMagick;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Explicitly requested Scene7 media and cache observations; never a performance-threshold assertion.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class Scene7PosterObservationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly string[] ObservationLimitations =
    {
        "Cache-cold only; the streamed source hash precedes timing and may warm filesystem caches.",
        "Process-wide allocation includes sampler activity; private-byte peaks are sampled every 25 ms.",
        "Managed retention follows forced collection while the selected image/metadata remain intentionally retained.",
        "Native-size 640px poster; these are not measurements of the normal 128px gallery cell.",
        "The player comparison shares the production strict decoder and routing; it is not an independent codec oracle.",
        "No performance threshold or owner visual acceptance is asserted."
    };

    /// <summary>Exports the actual selected poster and compares six fresh producers and an independently opened player.</summary>
    [Fact]
    public async Task Scene7SelectedPosterAndSixFreshProducerObservations()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var requestedOutput = Environment.GetEnvironmentVariable("BMT_SCENE7_OUTPUT");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(requestedOutput), "Set BMT_SCENE7_OUTPUT through the reviewed observation runner.");
        var token = TestContext.Current.CancellationToken;
        Assert.NotNull(requestedOutput);
        var output = PrepareOutput(requestedOutput);
        await SaveJsonAsync(Path.Combine(output, "started.json"), new
        {
            StartedUtc = DateTime.UtcNow,
            Test = nameof(Scene7SelectedPosterAndSixFreshProducerObservations),
            TimingScope = "Fresh producer construction and TryRender, including source read, hash, routing, decode/cache and cache storage.",
            CacheScope = "One initially empty private disk cache, then five new producers; source reads and operating-system caches are not cold.",
            MemoryScope = "Process-wide allocations and forced-GC managed retention; 25 ms sampled process private bytes, not a hard peak.",
            CellPixels = 640,
            PerformanceAccepted = false
        }, token);

        var root = RealAssetPaths.Classics.RedguardDiscTwoMovies();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard Disc 2 movies"));
        var fileSystem = new CountingFileSystem(new LooseFileSystem(root));
        using var session = new AssetBrowseSession(fileSystem, "Disc 2", root, AssetTreeBuilder.Build(fileSystem, "Disc 2"));
        var node = Assert.Single(session.Root.Children, item => item.Kind == AssetNodeKind.Video &&
            item.Name.Equals("Scene7.smk", StringComparison.OrdinalIgnoreCase));
        Assert.InRange(node.Size, 64L * 1024 * 1024 + 1, VideoPosterProducer.MaximumSourceBytes);
        var sourcePath = Path.GetFullPath(Path.Combine(root, node.Name));
        var sourceBefore = new FileInfo(sourcePath);
        var sourceLength = sourceBefore.Length;
        var sourceWriteUtc = sourceBefore.LastWriteTimeUtc;
        Assert.Equal(node.Size, sourceLength);
        var sourceHash = await HashFileAsync(sourcePath, token);
        var playback = SmackerPlaybackRouting.Select(session.Profile, session.SourcePath, node.VirtualPath, session.FileSystem);
        Assert.Equal(SmackerPlayer.Redguard, playback.Player);
        Assert.NotNull(playback.SystemIniPath);
        Assert.Null(playback.SystemIniReadFailure);
        Assert.NotEqual((ushort)0, playback.SmkInterlaceWord);
        var iniPath = playback.SystemIniPath;
        Assert.NotNull(iniPath);
        Assert.True(Path.IsPathFullyQualified(iniPath) && File.Exists(iniPath));
        var iniHash = await HashFileAsync(iniPath, token);

        var cacheRoot = Path.Combine(output, "cache");
        Assert.False(Directory.Exists(cacheRoot));
        var opens = 0;
        AssetVideoPosterSource? openedSource = null;
        AssetVideoPosterSource? Open(byte[] bytes, string name, FlicPlayback flic, SmackerPlayback smacker,
            CancellationToken cancellationToken, out string? reason)
        {
            opens++;
            Assert.Equal(playback.Identity, smacker.Identity);
            openedSource = AssetVideoPosterSource.TryOpen(bytes, name, flic, smacker, cancellationToken, out reason);
            return openedSource;
        }
        AssetThumbnailResult Render() => new VideoPosterProducer(
            new ApplicationThumbnailCache("BmtScene7Observation", Path.Combine(cacheRoot, "pixels")),
            new VideoPosterDescriptionStore(Path.Combine(cacheRoot, "descriptions")),
            VideoPosterProducer.MaximumSourceBytes, Open).TryRender(session, node, 640, 1, token);

        var observations = new List<Measurement>();
        var (cold, coldMeasurement) = await MeasureAsync("cold", Render, token);
        Assert.False(cold.CacheHit);
        Assert.False(cold.Declined);
        Assert.Null(cold.Diagnostic);
        var picture = Assert.NotNull(cold.Thumbnail);
        var source = openedSource;
        Assert.NotNull(source);
        // The real producer has already disposed this source's decoder. These scalar properties remain available.
        var selected = Assert.NotNull(source.SelectedFrameTimestamp);
        var initial = source.PosterPosition;
        Assert.Equal((640, 480), (source.Width, source.Height));
        Assert.Equal((source.Width, source.Height), (picture.Width, picture.Height));
        Assert.Equal(checked(picture.Width * picture.Height * 4), picture.Rgba.Length);
        Assert.True(selected > initial, "Scene7 kept its black default poster.");
        Assert.InRange(selected, initial, initial + TimeSpan.FromSeconds(2));
        Assert.Equal(1, opens);
        Assert.Equal(1, fileSystem.Reads);
        var rgbaHash = Hash(picture.Rgba);
        observations.Add(coldMeasurement);
        await SaveJsonAsync(Path.Combine(output, "cold.json"), new
        {
            Measurement = coldMeasurement, cold.CacheHit, Opens = opens, Reads = fileSystem.Reads,
            SelectedTimestampTicks = selected.Ticks, InitialPositionTicks = initial.Ticks, RgbaSha256 = rgbaHash
        }, token);

        for (var index = 1; index <= 5; index++)
        {
            token.ThrowIfCancellationRequested();
            var label = string.Create(CultureInfo.InvariantCulture, $"warm-{index:D2}");
            var (warm, measurement) = await MeasureAsync(label, Render, token);
            Assert.True(warm.CacheHit);
            Assert.False(warm.Declined);
            Assert.Null(warm.Diagnostic);
            Assert.Equal(1, opens);
            Assert.Equal(index + 1, fileSystem.Reads);
            var warmPicture = Assert.NotNull(warm.Thumbnail);
            Assert.Equal((picture.Width, picture.Height), (warmPicture.Width, warmPicture.Height));
            Assert.Equal(picture.Rgba, warmPicture.Rgba);
            Assert.Equal(cold.ImageInfo, warm.ImageInfo);
            Assert.Equal(cold.Media, warm.Media);
            observations.Add(measurement);
            await SaveJsonAsync(Path.Combine(output, label + ".json"), new
            {
                Measurement = measurement, warm.CacheHit, Opens = opens, Reads = fileSystem.Reads,
                RgbaSha256 = Hash(warmPicture.Rgba), MetadataEqual = true,
                SelectedTimestampSource = "Cold decode provenance; the warm description stores no selected timestamp."
            }, token);
        }

        // Independent reopening and PNG encoding are deliberately outside the six producer measurements.
        var bytes = new byte[checked((int)sourceLength)];
        await using (var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
                         64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            Assert.Equal(sourceLength, input.Length);
            await input.ReadExactlyAsync(bytes, token);
            Assert.Equal(-1, input.ReadByte());
        }
        Assert.Equal(sourceLength, bytes.LongLength);
        Assert.Equal(sourceHash, Hash(bytes));
        var presentation = SmackerPresentation.Resolve(playback, SmackerFile.ReadFlags(bytes));
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced, presentation.Mode);
        var frameIndex = await ComparePlayerAsync(bytes, node.Name, playback, selected, picture, token);
        var png = PngWriter.EncodeRgba(picture.Rgba, picture.Width, picture.Height);
        using (var image = new MagickImage(png))
        using (var pixels = image.GetPixels())
        {
            Assert.Equal((uint)picture.Width, image.Width);
            Assert.Equal((uint)picture.Height, image.Height);
            Assert.Equal(picture.Rgba, pixels.ToByteArray(PixelMapping.RGBA));
        }
        await using (var stream = new FileStream(Path.Combine(output, "scene7-selected.png"), FileMode.CreateNew,
                         FileAccess.Write, FileShare.None, 4096, useAsync: true))
        {
            await stream.WriteAsync(png, token);
        }

        var sourceAfter = new FileInfo(sourcePath);
        Assert.Equal(sourceLength, sourceAfter.Length);
        Assert.Equal(sourceWriteUtc, sourceAfter.LastWriteTimeUtc);
        Assert.Equal(sourceHash, await HashFileAsync(sourcePath, token));
        var finalPlayback = SmackerPlaybackRouting.Select(session.Profile, session.SourcePath, node.VirtualPath, session.FileSystem);
        Assert.Equal(playback.Identity, finalPlayback.Identity);
        Assert.Equal(iniHash, await HashFileAsync(iniPath, token));
        await SaveJsonAsync(Path.Combine(output, "observation.json"), new
        {
            CompletedUtc = DateTime.UtcNow,
            Observed = true,
            Source = new { Path = sourcePath, Bytes = sourceLength, LastWriteUtc = sourceWriteUtc, Sha256 = sourceHash },
            Presentation = new
            {
                presentation.ModeName, presentation.Identity, playback.PlayerName, playback.Origin,
                playback.SystemIniPath, playback.SystemIniReadFailure, playback.SmkInterlace, playback.SmkInterlaceWord,
                SystemIniSha256 = iniHash
            },
            Frame = new
            {
                Index = frameIndex, InitialPositionTicks = initial.Ticks, SelectedTimestampTicks = selected.Ticks,
                picture.Width, picture.Height, RgbaSha256 = rgbaHash, Png = "scene7-selected.png", PngSha256 = Hash(png),
                NativeSizeProducerPixels = true, IndependentlyReopenedPlayerPixelsEqual = true, PngRoundTripEqual = true
            },
            ColdMisses = 1, WarmHits = 5, DecoderOpens = opens, SourceReads = fileSystem.Reads,
            CellPixels = 640, Observations = observations, CacheDirectory = cacheRoot,
            Recipe = VideoPosterProducer.RecipeFor(FlicPlayback.Format, presentation),
            source.FrameCount, DurationTicks = source.Duration?.Ticks,
            PerformanceAccepted = false, VisualAccepted = false,
            Limitations = ObservationLimitations
        }, token);
    }

    private static string PrepareOutput(string requested)
    {
        Assert.True(Path.IsPathFullyQualified(requested));
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        var workspace = directory.FullName;
        var output = Path.GetFullPath(requested);
        var relative = Path.GetRelativePath(Path.Combine(workspace, "TestOutput"), output);
        Assert.False(Path.IsPathFullyQualified(relative));
        Assert.False(relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        Assert.NotEqual(".", relative);
        Assert.False(Directory.Exists(output) || File.Exists(output));
        for (var parent = new DirectoryInfo(output).Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.Exists)
            {
                Assert.False(parent.Attributes.HasFlag(FileAttributes.ReparsePoint));
            }
        }
        Directory.CreateDirectory(output);
        using var claim = new FileStream(Path.Combine(output, "observation.claim"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        return output;
    }

    private static async Task<int> ComparePlayerAsync(byte[] bytes, string name, SmackerPlayback playback,
        TimeSpan selected, RgbaThumbnail picture, CancellationToken token)
    {
        await using var player = ClassicDecodedMediaDecoders.Open(bytes, name, "scene7-observation-reference",
            FlicPlayback.Format, playback, null, token);
        var previous = TimeSpan.MinValue;
        for (var index = 0; index < Math.Min(player.FrameCount, 128); index++)
        {
            var frame = Assert.IsType<VideoFrame>(await player.ReadVideoAsync(token));
            Assert.True(frame.Timestamp > previous);
            previous = frame.Timestamp;
            Assert.True(frame.Timestamp <= selected, "Reference player passed the selected timestamp.");
            if (frame.Timestamp != selected)
            {
                continue;
            }
            Assert.True(frame.Duration > TimeSpan.Zero);
            Assert.Equal((picture.Width, picture.Height), (frame.Image.Width, frame.Image.Height));
            Assert.True(frame.Image.Pixels.Span.SequenceEqual(picture.Rgba));
            return index;
        }
        Assert.Fail("Selected timestamp was not found within the bounded 128-frame reference walk.");
        return -1;
    }

    private static async Task<(AssetThumbnailResult Result, Measurement Measurement)> MeasureAsync(
        string label, Func<AssetThumbnailResult> render, CancellationToken token)
    {
        var retainedBefore = GC.GetTotalMemory(forceFullCollection: true);
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var privateBefore = process.PrivateMemorySize64;
        var peak = privateBefore;
        var samples = 0;
        using var sampling = CancellationTokenSource.CreateLinkedTokenSource(token);
        var sampleTask = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    sampling.Token.ThrowIfCancellationRequested();
                    process.Refresh();
                    peak = Math.Max(peak, process.PrivateMemorySize64);
                    samples++;
                    await Task.Delay(25, sampling.Token);
                }
            }
            catch (OperationCanceledException) when (sampling.IsCancellationRequested)
            {
                // The sampler stops after this one measured producer or caller cancellation.
            }
        }, CancellationToken.None);
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var clock = Stopwatch.StartNew();
        AssetThumbnailResult result;
        long allocatedAfter;
        try
        {
            result = render();
            clock.Stop();
            allocatedAfter = GC.GetTotalAllocatedBytes(precise: true);
        }
        finally
        {
            await sampling.CancelAsync();
            await sampleTask;
        }
        token.ThrowIfCancellationRequested();
        process.Refresh();
        peak = Math.Max(peak, process.PrivateMemorySize64);
        var retainedAfter = GC.GetTotalMemory(forceFullCollection: true);
        return (result, new Measurement(label, clock.Elapsed.TotalMilliseconds, allocatedAfter - allocatedBefore,
            retainedBefore, retainedAfter, retainedAfter - retainedBefore, privateBefore, peak, peak - privateBefore, samples));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static async Task<string> HashFileAsync(string path, CancellationToken token)
    {
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(input, token));
    }

    private static async Task SaveJsonAsync<T>(string path, T value, CancellationToken token)
    {
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
        await JsonSerializer.SerializeAsync(output, value, JsonOptions, token);
    }

    private sealed record Measurement(string Label, double ElapsedMilliseconds, long AllocatedProcessBytes,
        long ManagedBeforeBytes, long ManagedAfterBytes, long ManagedRetainedDeltaBytes,
        long PrivateBeforeBytes, long SampledPeakPrivateBytes, long SampledPeakGrowthBytes, int Samples);

    private sealed class CountingFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        internal int Reads { get; private set; }
        public string Label => inner.Label;
        public bool Exists(string path) => inner.Exists(path);
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);
        public byte[]? TryReadAllBytes(string path) => inner.TryReadAllBytes(path);
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            if (path.EndsWith("Scene7.smk", StringComparison.OrdinalIgnoreCase))
            {
                Reads++;
            }
            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);
        public void Dispose() => inner.Dispose();
    }
}
