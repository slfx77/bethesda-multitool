using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     Which plugins the Actors tab builds from the semantic records (ActorsTabSourcePolicy, MW-GAME-IDENTITY P1):
///     Skyrim, Morrowind and an unclassified plugin wait; every other plugin game is built from the structural index,
///     as before. Limit: this tests the Core predicate only. Its two App call sites (SingleFileTab.NpcBrowser's
///     PopulateNpcBrowserAsync and the analysis step in SingleFileTab.xaml.cs) are not compiled for the tests;
///     NpcStartupActorSelectionSourceContractTests pins that both ask it, and the Actors-tab look checks the wiring.
/// </summary>
public sealed class ActorsTabSourcePolicyTests
{
    /// <summary>
    ///     Skyrim, Morrowind and Unknown wait. Near miss: Morrowind dropped (a Morrowind plugin, now labeled at load,
    ///     would reach the TES4-family appearance scan before its TES3 records exist).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void TheseGamesWaitForTheSemanticRecords(BethesdaGame game)
    {
        Assert.True(ActorsTabSourcePolicy.WaitsForSemanticRecords(game));
    }

    /// <summary>
    ///     Oblivion, Fallout 3, New Vegas, Fallout 4, Fallout 76 and Starfield are built from the structural index, as
    ///     the two App conditions decided before P1. Near miss: a family rule (every TES4 game waiting, or every game
    ///     with typed actors).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void TheseGamesAreBuiltFromTheStructuralIndex(BethesdaGame game)
    {
        Assert.False(ActorsTabSourcePolicy.WaitsForSemanticRecords(game));
    }

    /// <summary>
    ///     Over every member of <see cref="BethesdaGame" />, exactly Skyrim, Morrowind and Unknown wait (the classic
    ///     games never reach these sites: their Actors tab is the classic list). Near miss: a game added to the set by
    ///     a family or range test.
    /// </summary>
    [Fact]
    public void OnlySkyrimMorrowindAndUnknownWait()
    {
        BethesdaGame[] expected = [BethesdaGame.Unknown, BethesdaGame.Morrowind, BethesdaGame.Skyrim];

        var waiting = Enum.GetValues<BethesdaGame>().Where(ActorsTabSourcePolicy.WaitsForSemanticRecords).Order();

        Assert.Equal(expected, waiting);
    }
}
