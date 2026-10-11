using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the creature tile's cancellation contract (plan slice A7), the one RenderSprite keeps for NPCs: the token is
///     observed before the plan and between phases, so a request made during a phase stops the composition before the
///     next one starts, and a request made during the rasterize phase is seen only after it completes. Phases are counted,
///     not timed: each fake phase records that it ran, and some cancel the token from inside.
/// </summary>
public sealed class ActorSpritePhasesTests
{
    private static readonly string[] EveryPhaseOnce = ["plan", "build p", "render m"];
    private static readonly string[] RefusedBeforeRendering = ["plan", "plan", "build"];

    /// <summary>With nothing cancelled, the three phases run once each, in order, each on the last one's result.</summary>
    [Fact]
    public void TheThreePhasesRunOnceInOrder()
    {
        var phases = new List<string>();

        var result = ActorSpritePhases.Run(
            () => Record(phases, "plan", "p"),
            plan => Record(phases, "build " + plan, "m"),
            model => Record(phases, "render " + model, "sprite"),
            TestContext.Current.CancellationToken);

        Assert.Equal("sprite", result);
        Assert.Equal(EveryPhaseOnce, phases);
    }

    /// <summary>A cancellation requested during the plan or the build stops the composition before the next phase.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public void ACancellationDuringAPhaseStopsTheNextOne(int cancelledInPhase, int phasesRun)
    {
        using var cancellation = new CancellationTokenSource();
        var phases = new List<string>();

        var error = Assert.Throws<OperationCanceledException>(() => ActorSpritePhases.Run(
            () => Record(phases, "plan", "p", cancelledInPhase == 0 ? cancellation : null),
            plan => Record(phases, "build", "m", cancelledInPhase == 1 ? cancellation : null),
            model => Record(phases, "render", "sprite"),
            cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(phasesRun, phases.Count);
        Assert.DoesNotContain("render", phases);
    }

    /// <summary>The rasterize phase takes no token: a request made during it is not seen, and its result is returned.</summary>
    [Fact]
    public void ACancellationDuringTheLastPhaseIsSeenOnlyAfterItCompletes()
    {
        using var cancellation = new CancellationTokenSource();
        var phases = new List<string>();

        var result = ActorSpritePhases.Run(
            () => Record(phases, "plan", "p"),
            plan => Record(phases, "build", "m"),
            model => Record(phases, "render", "sprite", cancellation),
            cancellation.Token);

        Assert.Equal("sprite", result);
        Assert.Equal(3, phases.Count);
        Assert.True(cancellation.IsCancellationRequested);
    }

    /// <summary>A token already cancelled when the gate is entered runs no phase at all.</summary>
    [Fact]
    public void ACancelledTokenRunsNoPhase()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var phases = new List<string>();

        Assert.Throws<OperationCanceledException>(() => ActorSpritePhases.Run(
            () => Record(phases, "plan", "p"),
            plan => Record(phases, "build", "m"),
            model => Record(phases, "render", "sprite"),
            cancellation.Token));

        Assert.Empty(phases);
    }

    /// <summary>A plan or a model that is nothing ends the composition with nothing; later phases do not run.</summary>
    [Fact]
    public void APhaseThatYieldsNothingEndsTheComposition()
    {
        var phases = new List<string>();

        var noPlan = ActorSpritePhases.Run(
            () => Record<string>(phases, "plan", null),
            plan => Record(phases, "build", "m"),
            model => Record(phases, "render", "sprite"),
            TestContext.Current.CancellationToken);
        var noModel = ActorSpritePhases.Run(
            () => Record(phases, "plan", "p"),
            plan => Record<string>(phases, "build", null),
            model => Record(phases, "render", "sprite"),
            TestContext.Current.CancellationToken);

        Assert.Null(noPlan);
        Assert.Null(noModel);
        Assert.Equal(RefusedBeforeRendering, phases);
    }

    /// <summary>Records one phase, optionally cancels from inside it, and returns its result.</summary>
    private static T? Record<T>(List<string> phases, string phase, T? result,
        CancellationTokenSource? cancelInside = null)
        where T : class
    {
        phases.Add(phase);
        cancelInside?.Cancel();
        return result;
    }
}
