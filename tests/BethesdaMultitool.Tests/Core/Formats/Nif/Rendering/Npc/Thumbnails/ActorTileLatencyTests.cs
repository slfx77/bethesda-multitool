using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The deterministic half of plan slice A3's latency gate: the selected actor's composition against 32 queued tiles,
///     through the real <see cref="NpcBrowserOperationGate" /> (Monitor.Enter) both share. Each tile is a RenderSprite
///     stand-in: it enters the gate, checks its token, then runs three phases the test releases one at a time, checking
///     after each. Counting phases instead of timing them makes the bound exact. With the scheduler the viewer enters
///     the gate after the one phase in flight and no queued tile starts first; the must-differ control, tiles that do not
///     go through the scheduler, keeps the viewer waiting for the whole composition in flight. Wall-clock latency on real
///     actors is the GUI measurement in the package notes.
/// </summary>
public sealed class ActorTileLatencyTests
{
    private const int Phases = 3;
    private const int QueuedTiles = 32;
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>With the scheduler: one phase, the tile in flight only, and the queue waits for the viewer's hold.</summary>
    [Fact]
    public async Task TheSelectedActorEntersTheGateAfterOnePhaseWhateverTheQueueHolds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var gate = new NpcBrowserOperationGate();
        var scheduler = new ActorTileScheduler<string>();
        using var composition = new PhasedComposition(gate);
        using var viewerEntered = new ManualResetEventSlim();
        using var viewerLeave = new ManualResetEventSlim();
        var worker = StartTileWorker(
            tile => scheduler.Run(tile, token => composition.Compose(tile, token), cancellationToken),
            cancellationToken);
        Assert.True(composition.FirstPhaseEntered.Wait(Generous, cancellationToken));

        // The 3D load takes the hold on the UI thread before its composition reaches the gate.
        var hold = scheduler.HoldForForeground();
        var viewer = StartViewer(gate, composition, viewerEntered, viewerLeave, cancellationToken);
        Assert.False(viewerEntered.Wait(Brief, cancellationToken));

        composition.Release(1);
        Assert.True(viewerEntered.Wait(Generous, cancellationToken));
        viewerLeave.Set();
        var phasesBeforeViewer = await viewer.WaitAsync(Generous, cancellationToken);
        Assert.Equal(1, phasesBeforeViewer);
        Assert.Equal(1, composition.Starts);

        // The queue still waits: the hold lasts until the viewer's composition is done.
        await Task.Delay(Brief, cancellationToken);
        Assert.Equal(1, composition.Starts);
        hold.Dispose();

        composition.Release((QueuedTiles + 1) * Phases);
        var drawn = await worker.WaitAsync(Generous, cancellationToken);
        Assert.Equal(QueuedTiles, drawn.Count);
        Assert.Equal(QueuedTiles, drawn.Distinct().Count());
        Assert.Equal(1, scheduler.Preemptions);
        Assert.Equal(QueuedTiles + 1, composition.Starts);
    }

    /// <summary>Must-differ control: tiles that bypass the scheduler keep the viewer waiting for every phase in flight.</summary>
    [Fact]
    public async Task WithoutTheSchedulerTheSelectedActorWaitsForTheWholeTileInFlight()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var gate = new NpcBrowserOperationGate();
        using var composition = new PhasedComposition(gate);
        using var viewerEntered = new ManualResetEventSlim();
        using var viewerLeave = new ManualResetEventSlim();
        var worker = StartTileWorker(tile => composition.Compose(tile, CancellationToken.None), cancellationToken);
        Assert.True(composition.FirstPhaseEntered.Wait(Generous, cancellationToken));

        var viewer = StartViewer(gate, composition, viewerEntered, viewerLeave, cancellationToken);
        composition.Release(1);
        Assert.False(viewerEntered.Wait(Brief, cancellationToken));

        // Release one phase at a time until the viewer has the gate. Monitor is not fair, so queued tiles may win the
        // gate first; the loop ends at the latest when the worker has drawn every tile.
        while (!viewerEntered.IsSet && !worker.IsCompleted)
        {
            composition.Release(1);
            viewerEntered.Wait(TimeSpan.FromMilliseconds(20), cancellationToken);
        }

        Assert.True(viewerEntered.Wait(Generous, cancellationToken));
        viewerLeave.Set();
        var phasesBeforeViewer = await viewer.WaitAsync(Generous, cancellationToken);
        Assert.True(phasesBeforeViewer >= Phases,
            $"The viewer entered after {phasesBeforeViewer} phase(s); without the scheduler it waits for the whole tile.");
        composition.Release((QueuedTiles + 1) * Phases);
        Assert.Equal(QueuedTiles, (await worker.WaitAsync(Generous, cancellationToken)).Count);
    }

    /// <summary>One worker thread draining the queue, as Shared's NewestFirstWorker does for a thumbnail session.</summary>
    private static Task<List<string>> StartTileWorker(Func<string, string> drawTile,
        CancellationToken cancellationToken)
    {
        return Task.Factory.StartNew(() =>
        {
            var drawn = new List<string>(QueuedTiles);
            for (var index = 0; index < QueuedTiles; index++)
            {
                drawn.Add(drawTile("tile-" + index));
            }

            return drawn;
        }, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>BuildViewerScene's gate entry; reports how many tile phases had completed when it got the gate.</summary>
    private static Task<int> StartViewer(NpcBrowserOperationGate gate, PhasedComposition composition,
        ManualResetEventSlim entered, ManualResetEventSlim leave, CancellationToken cancellationToken)
    {
        return Task.Factory.StartNew(() =>
        {
            using var operation = gate.Enter();
            var phasesBeforeViewer = composition.PhasesCompleted;
            entered.Set();
            leave.Wait(Generous, cancellationToken);
            return phasesBeforeViewer;
        }, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>A RenderSprite stand-in: the gate, a token check, then test-released phases with a check after each.</summary>
    /// <param name="gate">The operation gate the viewer also enters.</param>
    private sealed class PhasedComposition(NpcBrowserOperationGate gate) : IDisposable
    {
        private readonly SemaphoreSlim _steps = new(0);
        private int _phasesCompleted;
        private int _starts;

        /// <summary>Set once a composition holds the gate and waits for its first phase.</summary>
        internal ManualResetEventSlim FirstPhaseEntered { get; } = new();

        /// <summary>Phases completed by every composition so far.</summary>
        internal int PhasesCompleted => Volatile.Read(ref _phasesCompleted);

        /// <summary>Compositions that entered the gate, retries included.</summary>
        internal int Starts => Volatile.Read(ref _starts);

        public void Dispose()
        {
            _steps.Dispose();
            FirstPhaseEntered.Dispose();
        }

        /// <summary>Composes one tile, observing the token after the gate and after each phase as RenderSprite does.</summary>
        internal string Compose(string tile, CancellationToken token)
        {
            using var operation = gate.Enter();
            Interlocked.Increment(ref _starts);
            token.ThrowIfCancellationRequested();
            for (var phase = 0; phase < Phases; phase++)
            {
                FirstPhaseEntered.Set();
                // A real phase cannot be canceled from inside (RenderSprite checks its token between phases), so the
                // fake's phase ignores the token too.
                if (!_steps.Wait(Generous, CancellationToken.None))
                {
                    throw new TimeoutException("A composition phase was never released.");
                }

                Interlocked.Increment(ref _phasesCompleted);
                token.ThrowIfCancellationRequested();
            }

            return tile;
        }

        /// <summary>Lets the given number of phases complete.</summary>
        internal void Release(int phases)
        {
            _steps.Release(phases);
        }
    }
}
