using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Faithful walk (<see cref="TravelsWalker" />) on the retail JARs,
///     which <c>RealAssetPaths.Travels</c> resolves under <c>Sample/Builds</c>, against the walks of the running games
///     (TestOutput/mobile-20261111/TRAVELS-3D/emulator/FINDINGS.md lines 60-72 and COMPARE-VIEW.md lines 17-19), with
///     the objects shown as a new game places them.
/// </summary>
/// <remarks>
///     <para>
///         <b>What each pins.</b> Dawnstar: launch 010 walked the town from (9, 9) north to (9, 0) and on into map 2 at
///         (17, 34) (Seen, FINDINGS.md lines 65-72), and the compared frames go on to (17, 29) (Measured, COMPARE-VIEW.md
///         line 17). Stormhold: the compared frames stand at the camp's (9, 10) to (9, 0) and map 2's (17, 34) to
///         (17, 28) (Measured, COMPARE-VIEW.md lines 18-19; that the game walked between them is Inferred). The game
///         refused Dawnstar's next step north from (17, 29) (Seen, FINDINGS.md lines 60-61: frames 017 to 020 equal);
///         whether the new-game grid holds what stopped it is not known (a monster may have moved in play), so that
///         step is its own test.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsWalkerRetailTests
{
    private const bool Shown = true;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Dawnstar from the scene's start, the town's (9, 9) north: nine steps forward to (9, 0), each accepted; one more
    ///     into map 2 at (17, 34); five more to (17, 29), each accepted. Control: the hub shift left out ends the tenth
    ///     step in map 2's (9, 34).
    /// </summary>
    [Fact]
    public void Dawnstar_TheCapturedWalkNorth()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        var (walker, start) = Open(BethesdaGame.Dawnstar, jar);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Dawnstar, 1, 9, 9, 1), start);

        var state = Walk(walker, start, 9);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Dawnstar, 1, 9, 0, 1), state);
        state = Walk(walker, state, 1);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Dawnstar, 2, 17, 34, 1), state);
        state = Walk(walker, state, 5);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Dawnstar, 2, 17, 29, 1), state);
    }

    /// <summary>
    ///     The step the running Dawnstar refused, north from map 2's (17, 29): refused here too, the state kept. If the
    ///     new-game grid lets it through, the game's stop was something that moved in play (see the type remarks).
    /// </summary>
    [Fact]
    public void Dawnstar_TheStepTheGameRefused()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        var (walker, _) = Open(BethesdaGame.Dawnstar, jar);
        var at = new TravelsWalkState(BethesdaGame.Dawnstar, 2, 17, 29, 1);

        var step = walker.Step(at, TravelsWalkAction.Forward, Shown);

        Assert.NotEqual(TravelsWalkRefusal.None, step.Refusal);
        Assert.Equal(at, step.State);
    }

    /// <summary>
    ///     Stormhold from the scene's start, the camp's (9, 10) north: ten steps forward to (9, 0); one more into map 2
    ///     at (17, 34); six more to (17, 28), each accepted. Control: the hub shift left out ends the eleventh step in map
    ///     2's (9, 34).
    /// </summary>
    [Fact]
    public void Stormhold_TheComparedWalkNorth()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        var (walker, start) = Open(BethesdaGame.Stormhold, jar);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Stormhold, 1, 9, 10, 1), start);

        var state = Walk(walker, start, 10);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Stormhold, 1, 9, 0, 1), state);
        state = Walk(walker, state, 1);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Stormhold, 2, 17, 34, 1), state);
        state = Walk(walker, state, 6);
        Assert.Equal(new TravelsWalkState(BethesdaGame.Stormhold, 2, 17, 28, 1), state);
    }

    /// <summary>Opens a retail world: its walker and the camp's or town's scene start.</summary>
    private static (TravelsWalker Walker, TravelsWalkState Start) Open(BethesdaGame game, string jar)
    {
        var world = TravelsScreenWorld.Open(game, jar, Token);
        var walker = world.Walker;
        Assert.NotNull(walker);
        var start = world.Start(1);
        return (walker, new TravelsWalkState(game, 1, start.X, start.Y, start.Facing));
    }

    /// <summary>Steps forward a number of times with the objects shown, each step accepted.</summary>
    private static TravelsWalkState Walk(TravelsWalker walker, TravelsWalkState state, int steps)
    {
        for (var index = 0; index < steps; index++)
        {
            var step = walker.Step(state, TravelsWalkAction.Forward, Shown);
            Assert.True(step.Refusal == TravelsWalkRefusal.None,
                $"step {index + 1} of {steps} from {state} was refused: {step.Refusal}");
            state = step.State;
        }

        return state;
    }
}
