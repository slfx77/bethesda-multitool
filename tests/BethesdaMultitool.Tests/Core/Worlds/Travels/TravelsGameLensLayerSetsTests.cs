using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The layer sets a Stormhold or Dawnstar scene opens with turned off under the game's depth scale: the floor and
///     ceiling meshes, which the game's own background replaces (<see cref="TravelsGameBackground.ReplacedLayerSets" />),
///     carried by the world source itself (<see cref="ClassicWorldSource.HiddenLayerSets" />), so Explore &gt; Maps and
///     <c>render classic-world --game-lens</c> follow one rule. Shared's lowering draws a set outside an exclusive group
///     unless the viewer turns it off, whatever the set's DefaultOn says, so a set left out of this list is drawn.
/// </summary>
public sealed class TravelsGameLensLayerSetsTests
{
    /// <summary>
    ///     The replaced sets are the floor and the ceiling, in that order, after the given sets, each once. Controls that
    ///     must fail: a set given twice kept twice; the replaced sets put first; the ceiling forgotten.
    /// </summary>
    [Fact]
    public void WithReplacedSets_AppendsTheFloorAndCeilingOnce()
    {
        Assert.Equal(["scene.terrain", "scene.ceilings"], TravelsGameBackground.ReplacedLayerSets);
        Assert.Equal(["travels.fog.plain", "scene.terrain", "scene.ceilings"],
            TravelsGameBackground.WithReplacedSets(["travels.fog.plain"]));
        Assert.Equal(["scene.ceilings", "travels.fog.plain", "scene.terrain"],
            TravelsGameBackground.WithReplacedSets(["scene.ceilings", "travels.fog.plain"]));
        Assert.Equal(["scene.terrain", "scene.ceilings"], TravelsGameBackground.WithReplacedSets([]));
    }

    /// <summary>
    ///     A Stormhold or Dawnstar source (over an empty folder: opening only checks that the path exists, and nothing is
    ///     read before the catalog loads) hides its plain copy alone, and the floor and ceiling as well once the depth
    ///     scale is set; strength 0 is no scale. Controls that must fail: the sets read before the scale is set left as
    ///     they were after it; a scale of 0 hiding the floor.
    /// </summary>
    /// <param name="game">The game.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    internal async Task TheSourceHidesTheFloorAndCeilingUnderTheScale(BethesdaGame game)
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
                Assert.Equal(["travels.fog.plain", "scene.terrain", "scene.ceilings"], source.HiddenLayerSets);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
