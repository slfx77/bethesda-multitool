using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The layer sets a Stormhold or Dawnstar scene opens with turned off, carried by the world source itself
///     (<see cref="ClassicWorldSource.HiddenLayerSets" />), so Explore &gt; Maps and
///     <c>render classic-world --game-lens</c> follow one rule. Under the game's depth scale the floor and ceiling stay
///     on (design d20 3.7): they are lens doors, shut at the game's spots, where the game's own background shows, and
///     opening as the view eases away from them. Shared's lowering draws a set outside an exclusive group unless the
///     viewer turns it off, so a floor or ceiling set in this list would never show.
/// </summary>
public sealed class TravelsGameLensLayerSetsTests
{
    /// <summary>
    ///     A Stormhold or Dawnstar source (over an empty folder: opening only checks that the path exists, and nothing is
    ///     read before the catalog loads) hides its plain copy alone, with and without the depth scale. Controls that must
    ///     fail: the floor and ceiling hidden under the scale, as before design d20 3.7; the plain copy left shown.
    /// </summary>
    /// <param name="game">The game.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    internal async Task TheSourceKeepsTheFloorAndCeilingUnderTheScale(BethesdaGame game)
    {
        var folder = Directory.CreateTempSubdirectory("bmt-travels-lens-sets-");
        try
        {
            await using (var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(game), folder.FullName, 1))
            {
                Assert.NotNull(source);
                Assert.Equal(["travels.fog.plain"], source.HiddenLayerSets);
                Assert.True(source.TrySetTravelsGameLens(0));
                Assert.Equal(["travels.fog.plain"], source.HiddenLayerSets);
                Assert.True(source.TrySetTravelsGameLens(1.0));
                Assert.Equal(["travels.fog.plain"], source.HiddenLayerSets);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
