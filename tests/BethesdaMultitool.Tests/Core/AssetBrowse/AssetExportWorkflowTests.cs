using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Core.Workflows;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises real tiny exports and the application's output-before-source ownership bridge.</summary>
public sealed class AssetExportWorkflowTests
{
    /// <summary>The command observes its original result only after successful output and source retirement.</summary>
    [Fact]
    public async Task SuccessfulExportRetiresOriginalSourceAfterPublication()
    {
        using var fixture = new Fixture();
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(fixture.Input, "one.bin"), [7, 11, 19], token);
        using var filesystem = new LooseFileSystem(fixture.Input);
        List<string> events = [];
        var source = new RecordingOwner("source", events);
        var result = await AssetExportWorkflow.RunAsync(() => source, async captureFailure =>
        {
            var outputs = await AssetExportService.ExportRetainedAsync(filesystem, ["one.bin"], fixture.Output,
                AssetExportMode.Original, false, null, null, captureFailure, token);
            Assert.True(Assert.Single(outputs).Success);
            Assert.Equal(0, source.Calls);
            events.Add("published");
            return 17;
        }, token);
        Assert.Equal(17, result);
        Assert.Equal(["published", "source:1"], events);
        Assert.Equal([7, 11, 19], await File.ReadAllBytesAsync(Path.Combine(fixture.Output, "one.bin"), token));
        Assert.Empty(Directory.GetFiles(fixture.Output, "*.tmp", SearchOption.AllDirectories));
    }

    /// <summary>A completed marked failure retains exact output cleanup ahead of the source, including wrapped graphs.</summary>
    /// <param name="wrapped">Whether the same original marked failure appears twice in an aggregate.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedOutputRetainsSourceAndOriginalErrorUntilExplicitRetry(bool wrapped)
    {
        using var fixture = new Fixture();
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(fixture.Input, "later.bin"), "later survives", token);
        using var filesystem = new LooseFileSystem(fixture.Input);
        List<string> events = [];
        var output = new RecordingOwner("output", events) { FailuresRemaining = 1 };
        var source = new RecordingOwner("source", events);
        var original = new IOException("independent output failure");
        original.Data[StagedStreamExport.OutputRetirementDataKey] = output;
        Exception delivered = wrapped ? new AggregateException("wrapped", original, original) : original;
        using var failingFilesystem = new FailedItemFileSystem(filesystem, delivered);
        IReadOnlyList<AssetExportResult>? results = null;

        var failure = await Assert.ThrowsAsync<AggregateException>(() => AssetExportWorkflow.RunAsync(() => source,
            async captureFailure =>
            {
                results = await AssetExportService.ExportRetainedAsync(failingFilesystem, ["bad.bin", "later.bin"],
                    fixture.Output, AssetExportMode.Original, false, null, null, captureFailure, token);
                Assert.Equal(0, source.Calls);
                Assert.Equal(0, output.Calls); // Capturing a failed owner never retries it inside the action.
                return 1;
            }, token));

        Assert.Contains(failure.Flatten().InnerExceptions, error => ReferenceEquals(error, original));
        Assert.Equal(0, source.Calls);
        Assert.Equal(1, output.Calls);
        Assert.NotNull(results);
        Assert.False(results[0].Success);
        Assert.True(results[1].Success);
        Assert.Equal("later survives", await File.ReadAllTextAsync(Path.Combine(fixture.Output, "later.bin"), token));
        Assert.False(AssetExportWorkflow.IsOrdinaryFailure(failure));
        var retained = Assert.IsType<RetainedWorkflowOperation>(failure.Data[AssetExportWorkflow.RetirementDataKey]);
        await retained.DisposeAsync();
        Assert.Equal(["output:1", "output:2", "source:1"], events);
        Assert.Equal(1, source.Calls);
    }

    /// <summary>Window retirement cancels and drains an already admitted picker or song before releasing its source.</summary>
    [Fact]
    public async Task RetirementDrainsTheWholeAdmittedAction()
    {
        var token = TestContext.Current.CancellationToken;
        List<string> events = [];
        var source = new RecordingOwner("source", events);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationRequested = false;
        var workflow = AssetExportWorkflow.Create(() => cancellationRequested = true, error => Assert.Fail(error.ToString()));
        var action = workflow.RunAsync(() => MediaInputLease.Own(source), async () =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(token);
            events.Add("action drained");
        });
        await entered.Task.WaitAsync(token);
        var retirement = workflow.DisposeAsync().AsTask();
        Assert.True(cancellationRequested);
        Assert.False(retirement.IsCompleted);
        Assert.Equal(0, source.Calls);
        release.SetResult();
        await action;
        await retirement;
        Assert.Equal(["action drained", "source:1"], events);
    }

    /// <summary>Requested cancellation retains its original token after ordinary source retirement.</summary>
    [Fact]
    public async Task CancellationRemainsCancellationAfterSourceRetirement()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        List<string> events = [];
        var source = new RecordingOwner("source", events);
        var failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AssetExportWorkflow.RunAsync(() => source, _ =>
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
                return Task.FromResult(0);
            }, cancellation.Token));
        Assert.Equal(cancellation.Token, failure.CancellationToken);
        Assert.Equal(["source:1"], events);
    }

    /// <summary>A failing source release is retained alongside the unchanged action error and can be retried.</summary>
    [Fact]
    public async Task ActionAndSourceCleanupKeepBothOriginalErrors()
    {
        List<string> events = [];
        var source = new RecordingOwner("source", events) { FailuresRemaining = 2 };
        var original = new IOException("original action failure");
        var failure = await Assert.ThrowsAsync<AggregateException>(() => AssetExportWorkflow.RunAsync(() => source,
            _ => Task.FromException<int>(original), TestContext.Current.CancellationToken));
        Assert.Contains(failure.Flatten().InnerExceptions, error => ReferenceEquals(error, original));
        Assert.Equal(2, source.Calls); // Initial release, then the explicit terminal retirement attempt.
        Assert.False(AssetExportWorkflow.IsOrdinaryFailure(failure));
        var retained = Assert.IsType<RetainedWorkflowOperation>(failure.Data[AssetExportWorkflow.RetirementDataKey]);
        await retained.DisposeAsync();
        Assert.Equal(3, source.Calls);
    }

    /// <summary>Provides only private empty input/output directories; no game corpus is opened.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "bmt-export-workflow-" + Guid.NewGuid().ToString("N"));
        internal string Input => Path.Combine(_root, "input");
        internal string Output => Path.Combine(_root, "output");
        internal Fixture()
        {
            Directory.CreateDirectory(Input);
            Directory.CreateDirectory(Output);
        }
        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    /// <summary>Records independent retirement attempts without creating native or filesystem resources.</summary>
    private sealed class RecordingOwner(string name, List<string> events) : IAsyncDisposable
    {
        internal int Calls { get; private set; }
        internal int FailuresRemaining { get; set; }
        public ValueTask DisposeAsync()
        {
            events.Add(name + ":" + ++Calls);
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                return ValueTask.FromException(new IOException(name + " cleanup failed"));
            }
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>Injects an original marked item failure while the next item uses a real loose filesystem.</summary>
    private sealed class FailedItemFileSystem(IGameFileSystem inner, Exception failure) : IGameFileSystem
    {
        public string Label => inner.Label;
        public bool Exists(string path) => inner.Exists(path);
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);
        public byte[]? TryReadAllBytes(string path) => inner.TryReadAllBytes(path);
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            path == "bad.bin" ? throw failure : inner.TryReadAllBytesBounded(path, maximumBytes);
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);
        public void Dispose() { } // The test separately owns the underlying original filesystem.
    }
}
