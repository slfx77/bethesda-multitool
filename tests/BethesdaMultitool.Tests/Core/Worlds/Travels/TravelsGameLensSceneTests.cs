using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Game lens's scene path in the Stormhold and Dawnstar world source (<see cref="TravelsWorldSource.GameLens" />),
///     over a synthetic Stormhold install whose wall sheet carries the synthetic side wall
///     (<see cref="TravelsSceneTestPictures.SideWall" />), so the source can measure the game's depth rule on its own art:
///     the scene draws the game's own background (<see cref="TravelsGameBackground" />) instead of the black clear, starts
///     level and unturned at the spot the game puts the player, and its model starts with the floor and ceiling sets
///     switched off; the same install without the lens is the control.
/// </summary>
public sealed class TravelsGameLensSceneTests
{
    private const string MapTwo = "travels/dungeon/2";

    /// <summary>
    ///     Map 2's scene with the lens: GameLens set on the result, the game's background as the screen background, the
    ///     start forward exactly north and level, the same eye as without the lens; the model's floor and ceiling sets
    ///     start off. Without the lens (the control): the black frame clear, a start turned left and tilted down, and the
    ///     ceiling set on. Controls that must fail: the lens scene left on the black clear; a lens start that keeps the
    ///     free-roam turn or tilt; a lens model that starts with its ceiling drawn over the game's background.
    /// </summary>
    [Fact]
    public async Task UnderTheLens_TheSceneDrawsTheGamesBackgroundFromALevelGameSpot()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsWorldTestData.WriteDirectory(StormholdFilesWithSideWall());
        await using var plain = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        await using var lens = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        lens.GameLens = 1;

        var plainCatalog = await plain.LoadCatalogResultAsync(token);
        var lensCatalog = await lens.LoadCatalogResultAsync(token);
        var plainScene = await plain.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(plainCatalog.Catalog, MapTwo),
            token);
        var lensScene = await lens.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(lensCatalog.Catalog, MapTwo),
            token);

        Assert.NotNull(plainScene);
        Assert.NotNull(lensScene);
        Assert.False(plainScene.GameLens);
        Assert.True(lensScene.GameLens);
        Assert.Same(TravelsWorldSceneBuilder.FrameClear, plainScene.Document.ScreenBackground);
        Assert.IsType<TravelsGameBackground>(lensScene.Document.ScreenBackground);

        var plainPose = plainScene.Document.StartPose;
        var lensPose = lensScene.Document.StartPose;
        Assert.NotNull(plainPose);
        Assert.NotNull(lensPose);
        Assert.Equal(plainPose.Position, lensPose.Position);
        Assert.Equal(new Vector3(0, 0, -1), Vector3.Normalize(lensPose.Forward));
        Assert.True(plainPose.Forward.Y < 0, "The free-roam start looks down.");
        Assert.True(plainPose.Forward.X < 0, "The free-roam start turns left.");

        var plainModel = await plain.LoadModelAsync(MapTwo, token);
        var lensModel = await lens.LoadModelAsync(MapTwo, token);
        Assert.NotNull(plainModel);
        Assert.NotNull(lensModel);
        Assert.True(plainModel.LayerSets.Single(static set => set.Id == "scene.ceilings").DefaultOn);
        Assert.False(lensModel.LayerSets.Single(static set => set.Id == "scene.terrain").DefaultOn);
        Assert.False(lensModel.LayerSets.Single(static set => set.Id == "scene.ceilings").DefaultOn);
    }

    /// <summary>Every file of a Stormhold install whose pictures carry the synthetic side wall.</summary>
    private static Dictionary<string, byte[]> StormholdFilesWithSideWall()
    {
        var files = TravelsWorldTestData.StormholdFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()));
        var pictures = TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
        foreach (var spec in TravelsViewGame.Stormhold.Pictures)
        {
            files[spec.Name] = TravelsSceneTestPictures.Png(pictures[spec.Name]);
        }

        return files;
    }
}
