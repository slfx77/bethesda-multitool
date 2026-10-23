using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Core.Workflows;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>Exercises the music adapter's real publication races and source-last failure ownership with tiny synthetic inputs.</summary>
public sealed class HmiMusicPublicationTests
{
    private static readonly GeneralMidiBank Bank = SoundFontTestBank.Bank();

    private static HmiMusicSource Source() => HmiMusicSource.FromBytes(HmiMidiConverterTests.Vector(),
        "OVERSNOW.HMI", "synthetic", null, null);

    /// <summary>A destination created during rendering survives overwrite=false; already committed WAV output remains.</summary>
    /// <param name="receiptRace">Whether the independent winner occupies the receipt instead of the waveform.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverwriteFalseHonorsADestinationCreatedAfterPreflight(bool receiptRace)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var wave = Path.Combine(directory.Path, "OVERSNOW.gm.wav");
        var receipt = Path.Combine(directory.Path, "OVERSNOW.render.json");
        var destination = receiptRace ? receipt : wave;
        byte[] winner = [19, 23, 31];
        var renderer = new CallbackRenderer(() => File.WriteAllBytes(destination, winner));

        Assert.Throws<IOException>(() => HmiMusicExport.WriteGeneralMidi(Source(), HmiRenderRequest.Preview,
            renderer, directory.Path, false, TestContext.Current.CancellationToken));

        Assert.Equal(winner, File.ReadAllBytes(destination));
        Assert.Equal(receiptRace, File.Exists(receiptRace ? wave : receipt));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    /// <summary>Failure removes only its unique stage, preserving an unrelated old fixed-name partial and the primary exception.</summary>
    /// <param name="cancel">Whether the original producer failure is cooperative cancellation.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedRenderPreservesStalePartialAndOriginalFailure(bool cancel)
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var stale = Path.Combine(directory.Path, "OVERSNOW.gm.wav.partial");
        byte[] originalBytes = [43, 47, 53];
        File.WriteAllBytes(stale, originalBytes);
        Exception primary = cancel ? new OperationCanceledException(cancellation.Token) : new IOException("producer failed");
        var renderer = new CallbackRenderer(() =>
        {
            if (cancel) { cancellation.Cancel(); }
            throw primary;
        });

        var failure = Record.Exception(() => HmiMusicExport.WriteGeneralMidi(Source(), HmiRenderRequest.Preview,
            renderer, directory.Path, false, cancellation.Token));

        Assert.Same(primary, failure);
        Assert.Equal(originalBytes, File.ReadAllBytes(stale));
        Assert.Equal(stale, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    /// <summary>Either ordinary skip-class failure must retain its declared pending output before the exact source.</summary>
    /// <param name="unsupported">Whether the original producer refuses support instead of reporting malformed data.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedRenderRetainsDeclaredOutputBeforeOriginalSource(bool unsupported)
    {
        using var directory = new CliExeRunner.TempDirectory();
        List<string> events = [];
        var output = new RecordingOwner("output", events) { FailuresRemaining = 1 };
        var source = new RecordingOwner("source", events);
        Exception primary = unsupported
            ? new NotSupportedException("render producer refused support with a pending prerequisite")
            : new InvalidDataException("render producer failed with a pending prerequisite");
        primary.Data[StagedStreamExport.OutputRetirementDataKey] = output;
        var renderer = new CallbackRenderer(() => throw primary);
        var failure = await Assert.ThrowsAsync<AggregateException>(() => AssetExportWorkflow.RunAsync(() => source,
            captureFailure =>
            {
                try
                {
                    HmiMusicExport.WriteGeneralMidi(Source(), HmiRenderRequest.Preview, renderer,
                        directory.Path, false, TestContext.Current.CancellationToken);
                    return Task.FromResult(0);
                }
                catch (Exception observed)
                {
                    captureFailure(observed);
                    Assert.Equal(0, output.Calls);
                    throw;
                }
            }, TestContext.Current.CancellationToken));

        Assert.Contains(failure.Flatten().InnerExceptions, error => ReferenceEquals(error, primary));
        Assert.Equal(0, source.Calls);
        Assert.Equal(1, output.Calls);
        Assert.Equal(1, renderer.Attempts);
        Assert.Empty(Directory.GetFiles(directory.Path));
        var retained = Assert.IsType<RetainedWorkflowOperation>(failure.Data[AssetExportWorkflow.RetirementDataKey]);
        await retained.DisposeAsync();
        Assert.Equal(["output:1", "output:2", "source:1"], events);
        Assert.Equal(1, renderer.Attempts);
    }

    /// <summary>MIDI admission honors the forwarded cancellation token before conversion or any output mutation.</summary>
    [Fact]
    public void CanceledMidiPublishesNothing()
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var failure = Assert.Throws<OperationCanceledException>(() => HmiMusicExport.WriteMidi(Source().Song,
            HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume, HmiLoopExport.Once, directory.Path, false,
            cancellation.Token));
        Assert.Equal(cancellation.Token, failure.CancellationToken);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    /// <summary>Real publication escapes a caller scheduler/context before its synchronous facade blocks retirement.</summary>
    /// <param name="withContext">Whether the caller uses a recording synchronization context instead of a custom scheduler.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublicationDoesNotRecaptureSynchronousCallerScheduling(bool withContext)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var scheduler = new RecordingScheduler();
        var context = new RecordingContext();
        var song = Source().Song;
        var operation = Task.Factory.StartNew(() =>
        {
            var previous = SynchronizationContext.Current;
            try
            {
                SynchronizationContext.SetSynchronizationContext(withContext ? context : null);
                HmiMusicExport.WriteMidi(song, HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume,
                    HmiLoopExport.Once, directory.Path, false, TestContext.Current.CancellationToken);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }, CancellationToken.None, TaskCreationOptions.DenyChildAttach,
            withContext ? TaskScheduler.Default : scheduler);
        await operation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(withContext ? 0 : 1, scheduler.QueuedTasks);
        Assert.Equal(0, context.Posts);
        Assert.Equal(song.ToStandardMidi(), await File.ReadAllBytesAsync(Path.Combine(directory.Path, "OVERSNOW.mid"),
            TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(directory.Path));
    }

    /// <summary>Records scheduler capture while forwarding work so a regressed synchronous facade cannot strand its owner.</summary>
    private sealed class RecordingScheduler : TaskScheduler
    {
        private int _queuedTasks;
        internal int QueuedTasks => Volatile.Read(ref _queuedTasks);
        protected override IEnumerable<Task> GetScheduledTasks() => [];
        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => false;
        protected override void QueueTask(Task task)
        {
            Interlocked.Increment(ref _queuedTasks);
            ThreadPool.QueueUserWorkItem(_ => TryExecuteTask(task));
        }
    }

    /// <summary>Records context capture while forwarding continuations, avoiding a test-owned blocked dispatcher.</summary>
    private sealed class RecordingContext : SynchronizationContext
    {
        private int _posts;
        internal int Posts => Volatile.Read(ref _posts);
        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _posts);
            ThreadPool.QueueUserWorkItem(_ => d(state));
        }
    }

    /// <summary>Invokes one deterministic race or failure inside the real generated-stage callback.</summary>
    private sealed class CallbackRenderer(Action beforeDevice) : GmRenderer(new MeltySynthGmRenderer(Bank).Description)
    {
        internal int Attempts { get; private set; }
        protected override IGmDevice CreateDevice()
        {
            Attempts++;
            beforeDevice();
            return new SilentDevice();
        }
    }

    /// <summary>Produces zeroes with bounded native block spans; it loads no installed sound bank.</summary>
    private sealed class SilentDevice : IGmDevice
    {
        public int ActiveVoices => 0;
        public bool Send(ReadOnlySpan<byte> message) => true;
        public void Render(Span<float> left, Span<float> right) { left.Clear(); right.Clear(); }
    }

    /// <summary>Records explicit retries without replaying rendering or synthesizing any file cleanup.</summary>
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
}
