using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the source the Data pane lends the Assets pane (plan slice A9): the rows are a snapshot, a scene is prepared on
///     the calling thread and composed by the lender's route, and retirement refuses new compositions and waits for the
///     ones in flight, so the actor service is released only after the Assets pane has stopped using it.
/// </summary>
public sealed class AssetActorSourceTests
{
    private const string PluginPath = @"C:\Games\Fallout New Vegas\Data\FalloutNV.esm";
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>The rows are copied: a list the lender changes later does not change what the Assets pane lists.</summary>
    [Fact]
    public void TheRowsAreASnapshot()
    {
        var rows = AssetActorBranchTests.Rows().ToList();
        var source = new AssetActorSource(PluginPath, rows, AssetActorBranchTests.Races, null, null);

        rows.Clear();

        Assert.Equal(6, source.Actors.Count);
        Assert.Equal(PluginPath, source.PluginPath);
        Assert.Null(source.Tiles);
        Assert.Equal("Hispanic", source.RaceName(0x00004FB6));
    }

    /// <summary>Without an actor service there is nothing to compose: no preview is offered.</summary>
    [Fact]
    public void WithoutAnActorServiceNoSceneIsPrepared()
    {
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null);

        Assert.False(source.CanPreview);
        Assert.Null(source.PrepareScene(source.Actors[0]));
    }

    /// <summary>
    ///     The lender prepares the actor on the calling thread (where it reads its display options) and the returned work
    ///     composes it; the work's token reaches the lender's composition.
    /// </summary>
    [Fact]
    public void AScenePreparedForAnActorIsComposedByTheLendersRoute()
    {
        NpcListItem? prepared = null;
        var composedWith = CancellationToken.None;
        var scene = new BethesdaViewerScene("fixture", BethesdaViewerScenePurpose.Unspecified);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null,
            actor =>
            {
                prepared = actor;
                return token =>
                {
                    composedWith = token;
                    return scene;
                };
            });
        using var cancellation = new CancellationTokenSource();

        var work = source.PrepareScene(source.Actors[0]);

        Assert.NotNull(work);
        Assert.Same(source.Actors[0], prepared);
        Assert.Same(scene, work(cancellation.Token));
        Assert.Equal(cancellation.Token, composedWith);
        Assert.Equal(0, source.ScenesInFlight);
    }

    /// <summary>
    ///     Retirement waits for a composition in flight; work prepared before it but started after it is refused without
    ///     composing; nothing is prepared once retired.
    /// </summary>
    [Fact]
    public async Task RetirementWaitsForTheCompositionInFlightAndRefusesNewOnes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var compositions = 0;
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null,
            _ => token =>
            {
                Interlocked.Increment(ref compositions);
                entered.Set();
                release.Wait(Generous, token);
                return null;
            });
        var inFlight = source.PrepareScene(source.Actors[0])!;
        var late = source.PrepareScene(source.Actors[1])!;

        var running = Task.Run(() => inFlight(cancellationToken), cancellationToken);
        Assert.True(entered.Wait(Generous, cancellationToken));
        var retirement = source.RetireAsync();
        await Task.Delay(Brief, cancellationToken);

        Assert.False(retirement.IsCompleted);
        Assert.Equal(1, source.ScenesInFlight);
        Assert.True(source.IsRetired);
        Assert.False(source.CanPreview);
        Assert.Throws<OperationCanceledException>(() => late(cancellationToken));
        Assert.Null(source.PrepareScene(source.Actors[2]));

        release.Set();
        Assert.Null(await running.WaitAsync(Generous, cancellationToken));
        await retirement.WaitAsync(Generous, cancellationToken);
        Assert.Equal(1, Volatile.Read(ref compositions));
        Assert.Equal(0, source.ScenesInFlight);
    }
}
