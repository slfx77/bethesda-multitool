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
///     level and unturned at the spot the game puts the player, carries the scene's game spot as its palette light lens
///     control, and its model keeps the floor and ceiling sets' defaults, as lens doors (design d20 3.7); the same
///     install without the lens is the control.
/// </summary>
public sealed class TravelsGameLensSceneTests
{
    private const string MapTwo = "travels/dungeon/2";

    /// <summary>
    ///     Map 2's scene with the lens: GameLens set on the result, the game's background as the screen background, the
    ///     start forward exactly north and level, the same eye as without the lens, the scene's spot as both the
    ///     background's and the document's lens control; the model's floor and ceiling sets keep the defaults the scene
    ///     has without the lens (lens doors: the floor set off by the layer convention in both, the ceiling set on).
    ///     Without the lens (the control): the black frame clear, a start turned left and tilted down, no lens control.
    ///     Controls that must fail: the lens scene left on the black clear; a lens start that keeps the free-roam turn or
    ///     tilt; a lens scene without its control, or with a second spot; the ceiling set switched off under the lens (the
    ///     rule before P3, which would never open it as the lens eases).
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

        // Design d20 3.7: the one spot is the background's and the scene's lens control; none without the lens.
        var spot = Assert.IsType<TravelsGameSpot>(lensScene.Document.PaletteLightLens);
        Assert.Same(spot, ((TravelsGameBackground)lensScene.Document.ScreenBackground!).Spot);
        Assert.Null(plainScene.Document.PaletteLightLens);

        var plainModel = await plain.LoadModelAsync(MapTwo, token);
        var lensModel = await lens.LoadModelAsync(MapTwo, token);
        Assert.NotNull(plainModel);
        Assert.NotNull(lensModel);
        Assert.Equal(plainModel.LayerSets.Single(static set => set.Id == "scene.terrain").DefaultOn,
            lensModel.LayerSets.Single(static set => set.Id == "scene.terrain").DefaultOn);
        Assert.True(plainModel.LayerSets.Single(static set => set.Id == "scene.ceilings").DefaultOn);
        Assert.True(lensModel.LayerSets.Single(static set => set.Id == "scene.ceilings").DefaultOn);
    }

    /// <summary>
    ///     Design d20 3.7: under the lens the faded floor and ceiling are lens doors (Shared's
    ///     <c>ScenePaletteLightProgram.LensDoor</c>), shut at the game's spots so its own background shows, and nothing
    ///     else is; without the lens no material is a door. Controls that must fail: the doors left off (the floor drawn
    ///     over the game's background at a spot); the walls or the closing face made doors; a lens-off scene with doors.
    /// </summary>
    [Fact]
    public async Task UnderTheLens_OnlyTheFloorAndCeilingAreLensDoors()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsWorldTestData.WriteDirectory(StormholdFilesWithSideWall());
        await using var plain = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        await using var lens = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        lens.GameLens = 1;
        plain.AttachPaletteLights(static _ => { });
        lens.AttachPaletteLights(static _ => { });
        Assert.NotNull(await plain.LoadSceneResultAsync(
            TravelsWorldFadeSourceTests.Entry((await plain.LoadCatalogResultAsync(token)).Catalog, MapTwo), token));
        Assert.NotNull(await lens.LoadSceneResultAsync(
            TravelsWorldFadeSourceTests.Entry((await lens.LoadCatalogResultAsync(token)).Catalog, MapTwo), token));

        var plainModel = await plain.LoadModelAsync(MapTwo, token);
        var lensModel = await lens.LoadModelAsync(MapTwo, token);
        Assert.NotNull(plainModel);
        Assert.NotNull(lensModel);
        Assert.Contains(plainModel.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.DoesNotContain(plainModel.Materials,
            static material => material.Source?.PaletteLight is { LensDoor: true });
        var doors = lensModel.Materials.Where(static material => material.Source?.PaletteLight is { LensDoor: true })
            .Select(static material => material.Name).Order(StringComparer.Ordinal).ToArray();
        string[] expected =
        [
            lensModel.Images[BethesdaMultitool.Core.Modeling.Scene.Travels.TravelsSceneDocuments.FloorImage].Name +
            " (fog)",
            lensModel.Images[BethesdaMultitool.Core.Modeling.Scene.Travels.TravelsSceneDocuments.CeilingImage].Name +
            " (fog)"
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), doors);
    }

    /// <summary>
    ///     At full strength the wall image of the lens's model is the atlas of the lens picture and the side art
    ///     (<see cref="BethesdaMultitool.Core.Modeling.Scene.Travels.TravelsSceneLensArt" />): its details name the art's
    ///     recipe and it is more than twice as wide as the picture alone; at half strength the image is the picture
    ///     alone and names no side art (the scale then blends coordinates, which an atlas cannot follow). Catches the
    ///     side art attached below full strength, and a full-strength lens left without it.
    /// </summary>
    [Fact]
    public async Task AtFullStrength_TheWallImageHoldsTheSideArt_BelowItDoesNot()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsWorldTestData.WriteDirectory(StormholdFilesWithSideWall());
        await using var full = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        await using var half = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        full.GameLens = 1;
        half.GameLens = 0.5;
        var fullCatalog = await full.LoadCatalogResultAsync(token);
        var halfCatalog = await half.LoadCatalogResultAsync(token);
        Assert.NotNull(await full.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(fullCatalog.Catalog, MapTwo),
            token));
        Assert.NotNull(await half.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(halfCatalog.Catalog, MapTwo),
            token));

        var fullModel = await full.LoadModelAsync(MapTwo, token);
        var halfModel = await half.LoadModelAsync(MapTwo, token);

        Assert.NotNull(fullModel);
        Assert.NotNull(halfModel);
        var fullSource = fullModel.Images[0].Source;
        var halfSource = halfModel.Images[0].Source;
        Assert.NotNull(fullSource);
        Assert.NotNull(halfSource);
        var fullDetails = fullSource.Derivation?.DetailsJson;
        var halfDetails = halfSource.Derivation?.DetailsJson;
        Assert.NotNull(fullDetails);
        Assert.NotNull(halfDetails);
        Assert.Contains("\"lensArt\"", fullDetails, StringComparison.Ordinal);
        Assert.Contains(BethesdaMultitool.Core.Modeling.Scene.Travels.TravelsSceneLensArt.Recipe, fullDetails,
            StringComparison.Ordinal);
        Assert.DoesNotContain("lensArt", halfDetails, StringComparison.Ordinal);
        Assert.True(fullSource.Descriptor.Width > 2 * halfSource.Descriptor.Width,
            $"The full-strength wall image is {fullSource.Descriptor.Width} wide, the picture alone " +
            $"{halfSource.Descriptor.Width}.");
    }

    /// <summary>
    ///     The Inspection panel's Game lens row names the side art only where the scene's fade reads it: with a palette
    ///     light environment at full strength the scene reads the side art and the row names its recipe; without one
    ///     (nothing to read it through) the row says the art is made but not read. Catches the row keyed on the face's
    ///     art alone (the review of November 30, 2026).
    /// </summary>
    [Fact]
    public async Task TheLensRow_NamesTheSideArtOnlyWhereTheFadeReadsIt()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsWorldTestData.WriteDirectory(StormholdFilesWithSideWall());
        await using var attached = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        await using var unattached = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        attached.GameLens = 1;
        unattached.GameLens = 1;
        attached.AttachPaletteLights(static _ => { });
        var attachedEntry = TravelsWorldFadeSourceTests.Entry((await attached.LoadCatalogResultAsync(token)).Catalog,
            MapTwo);
        var unattachedEntry =
            TravelsWorldFadeSourceTests.Entry((await unattached.LoadCatalogResultAsync(token)).Catalog, MapTwo);
        var attachedScene = await attached.LoadSceneResultAsync(attachedEntry, token);
        var unattachedScene = await unattached.LoadSceneResultAsync(unattachedEntry, token);
        Assert.NotNull(attachedScene);
        Assert.NotNull(unattachedScene);

        Assert.Null(attachedScene.FadeRefusal);
        Assert.True(attachedScene.ReadsSideArt);
        Assert.False(unattachedScene.ReadsSideArt);
        var attachedDetails =
            TravelsWorldInspection.DescribeSceneElement(attachedEntry, attachedScene, TravelsWorldLegend.MapElement(2));
        var unattachedDetails = TravelsWorldInspection.DescribeSceneElement(unattachedEntry, unattachedScene,
            TravelsWorldLegend.MapElement(2));
        Assert.NotNull(attachedDetails);
        Assert.NotNull(unattachedDetails);
        var attachedRow = Assert.Single(attachedDetails.Properties, static row => row.Key == "Game lens").Value;
        var unattachedRow = Assert.Single(unattachedDetails.Properties, static row => row.Key == "Game lens").Value;
        // Design d20 3.7: the whole clause, the dissolve sentence included (D4's art thresholds written out).
        Assert.Contains("; at the game's spots the side walls within four cells read the game's own screen pictures, " +
            "unfaded (" + BethesdaMultitool.Core.Modeling.Scene.Travels.TravelsSceneLensArt.Recipe + "); moving away " +
            "they dissolve through a 4 x 4 dot pattern, gone by 24 units along the facing, 8 to the side or up or " +
            "down, or where the walls have eased to a true perspective", attachedRow, StringComparison.Ordinal);
        Assert.Contains("but not read", unattachedRow, StringComparison.Ordinal);
        Assert.DoesNotContain("read the game's own screen pictures, unfaded", unattachedRow, StringComparison.Ordinal);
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
