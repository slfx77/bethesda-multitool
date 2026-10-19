using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Repack;
using BethesdaMultitool.Core.Repack.Processors;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Repack;

public sealed class MusicProcessorTests
{
    [Fact]
    public async Task Precancelled_request_never_queries_encoder_availability()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        var processor = new MusicProcessor(
            () => throw new InvalidOperationException("Availability must not be queried."),
            (_, _) => throw new InvalidOperationException("Converter must not run."));
        var options = new RepackerOptions { SourceFolder = "unused", OutputFolder = "unused" };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            processor.ProcessAsync(options, new Reports(), cancellation.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Invalid_worker_limit_refuses_before_conversion(int workers)
    {
        var processor = new MusicProcessor(
            () => throw new InvalidOperationException("Availability must not be queried."),
            (_, _) => throw new InvalidOperationException("Converter must not run."));
        var options = new RepackerOptions
        {
            SourceFolder = "unused", OutputFolder = "unused", MaxConcurrentAudioConversions = workers
        };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            processor.ProcessAsync(options, new Reports(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Cancellation_reaches_started_converters_and_waits_for_their_settlement()
    {
        using var files = new MusicFiles(6);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var enteredBoth = Signal();
        var release = Signal();
        var entered = 0;
        var settled = 0;
        var tokens = new ConcurrentQueue<CancellationToken>();
        var reports = new Reports();
        var processor = new MusicProcessor(static () => true, async (_, token) =>
        {
            tokens.Enqueue(token);
            if (Interlocked.Increment(ref entered) == 2) enteredBoth.TrySetResult();
            try
            {
                await release.Task;
                token.ThrowIfCancellationRequested();
                return Success();
            }
            finally
            {
                Interlocked.Increment(ref settled);
            }
        });
        var run = processor.ProcessAsync(files.Options(2), reports, cancellation.Token);
        try
        {
            await enteredBoth.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            await cancellation.CancelAsync();
            Assert.Equal(2, Volatile.Read(ref entered));
            Assert.All(tokens, static token => Assert.True(token.IsCancellationRequested));
            Assert.False(run.IsCompleted);
            release.TrySetResult();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            Assert.Equal(2, Volatile.Read(ref settled));
            Assert.Empty(Directory.EnumerateFiles(files.Output, "*.mp3", SearchOption.AllDirectories));
            Assert.DoesNotContain(reports.Items, static item => item.IsComplete);
        }
        finally
        {
            release.TrySetResult();
            await cancellation.CancelAsync();
            await SettleAsync(run);
        }
    }

    [Fact]
    public async Task Failed_converter_cancels_and_drains_its_started_sibling()
    {
        using var files = new MusicFiles(6);
        var enteredBoth = Signal();
        var siblingCancelled = Signal();
        var release = Signal();
        var entered = 0;
        var settled = 0;
        var processor = new MusicProcessor(static () => true, async (_, token) =>
        {
            var ordinal = Interlocked.Increment(ref entered);
            if (ordinal == 2) enteredBoth.TrySetResult();
            try
            {
                await enteredBoth.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
                if (ordinal == 1) throw new InvalidDataException("Synthetic converter failure.");
                using var registration = token.Register(() => siblingCancelled.TrySetResult());
                await release.Task;
                token.ThrowIfCancellationRequested();
                return Success();
            }
            finally
            {
                Interlocked.Increment(ref settled);
            }
        });
        var run = processor.ProcessAsync(files.Options(2), new Reports(), TestContext.Current.CancellationToken);
        try
        {
            await siblingCancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(run.IsCompleted);
            release.TrySetResult();
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                run.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            Assert.Equal(2, Volatile.Read(ref entered));
            Assert.Equal(2, Volatile.Read(ref settled));
        }
        finally
        {
            release.TrySetResult();
            enteredBoth.TrySetResult();
            await SettleAsync(run);
        }
    }

    [Fact]
    public async Task Converter_ignoring_cancellation_cannot_publish_after_cancel()
    {
        using var files = new MusicFiles(1);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reports = new Reports();
        var calls = 0;
        var processor = new MusicProcessor(static () => true, async (_, _) =>
        {
            Interlocked.Increment(ref calls);
            await cancellation.CancelAsync();
            return Success();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            processor.ProcessAsync(files.Options(1), reports, cancellation.Token));
        Assert.Equal(1, calls);
        Assert.Empty(Directory.EnumerateFiles(files.Output, "*.mp3", SearchOption.AllDirectories));
        Assert.DoesNotContain(reports.Items, static item => item.IsComplete);
    }

    [Fact]
    public async Task Successful_bodies_keep_relative_paths_and_failed_conversion_count()
    {
        using var files = new MusicFiles(3);
        var reports = new Reports();
        var processor = new MusicProcessor(static () => true, static (bytes, token) =>
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(bytes[0] == 1
                ? new ConversionResult { Success = false, Notes = "Synthetic refusal." }
                : new ConversionResult { Success = true, OutputData = [73, 68, 51, bytes[0]] });
        });
        var count = await processor.ProcessAsync(files.Options(2), reports, TestContext.Current.CancellationToken);
        Assert.Equal(2, count);
        var terminal = Assert.Single(reports.Items, static item => item.IsComplete);
        Assert.Equal(RepackPhase.Music, terminal.Phase);
        Assert.Equal(2, terminal.ItemsProcessed);
        Assert.Equal(3, terminal.TotalItems);
        Assert.False(terminal.Success);
        Assert.Contains("1 failed", terminal.Message, StringComparison.Ordinal);
        Assert.Equal(new byte[] { 73, 68, 51, 0 }, await File.ReadAllBytesAsync(
            Path.Combine(files.Output, "Data", "Music", "nested", "0.mp3"), TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 73, 68, 51, 2 }, await File.ReadAllBytesAsync(
            Path.Combine(files.Output, "Data", "Music", "nested", "2.mp3"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(files.Output, "Data", "Music", "nested", "1.mp3")));
    }

    private static ConversionResult Success() => new() { Success = true, OutputData = [73, 68, 51, 0] };

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task SettleAsync(Task task)
    {
        try
        {
            await task.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
        }
        catch (OperationCanceledException) { /* Assertions observe cancellation; this helper drains shutdown. */ }
        catch (InvalidDataException) { /* Assertions observe the injected failure; this helper drains shutdown. */ }
    }

    private sealed class Reports : IProgress<RepackerProgress>
    {
        internal ConcurrentQueue<RepackerProgress> Items { get; } = new();
        public void Report(RepackerProgress value) => Items.Enqueue(value);
    }

    private sealed class MusicFiles : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-music-drain-");

        internal MusicFiles(int count)
        {
            var music = Directory.CreateDirectory(Path.Combine(_root.FullName, "input", "Data", "Music", "nested"));
            Directory.CreateDirectory(Output);
            for (var index = 0; index < count; index++)
                File.WriteAllBytes(Path.Combine(music.FullName, index + ".xma"), [(byte)index]);
        }

        internal string Output => Path.Combine(_root.FullName, "output");

        internal RepackerOptions Options(int workers) => new()
        {
            SourceFolder = Path.Combine(_root.FullName, "input"),
            OutputFolder = Output,
            MaxConcurrentAudioConversions = workers
        };

        public void Dispose()
        {
            var temporaryRoot = new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(_root.Parent?.FullName.TrimEnd(Path.DirectorySeparatorChar), temporaryRoot,
                    StringComparison.OrdinalIgnoreCase) || !_root.Name.StartsWith("bmt-music-drain-", StringComparison.Ordinal))
#pragma warning disable S3877 // A misbound fixture must refuse recursive cleanup outside its exact temporary parent.
                throw new InvalidOperationException("Refusing cleanup outside this test's temporary parent.");
#pragma warning restore S3877
            _root.Delete(recursive: true);
        }
    }
}
