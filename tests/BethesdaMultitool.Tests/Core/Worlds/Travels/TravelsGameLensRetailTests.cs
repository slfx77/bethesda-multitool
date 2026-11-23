using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>Opt-in (<c>RUN_BUCKET_B=1</c>): the game lens's vertical rule measured on Stormhold's own art.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class TravelsGameLensRetailTests
{
    /// <summary>
    ///     Measured when the scene loads, on a corridor the game's compositor draws from the JAR's art, the rule equals
    ///     the one read off the game's own screen of map 2, cell 17,33 facing north (TRAVELS-3D d11
    ///     lens-fit-stormhold-17-33.txt: heights 148, 107, 67 and 29 rows at boundaries 2 to 5, so 226.7 - 39.70 k rows,
    ///     1.6193 - 0.2836 k a unit for a wall 140 tall; eye rows 35.6, 35.4, 36.4, 36.8, mean 36.05). Rules out the
    ///     corridor drawn transposed or mirrored (no wall in a boundary column), and a wrong column (another height).
    /// </summary>
    [Fact]
    public void Stormhold_MeasuresTheRuleTheGamesScreenShows()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        var pictures = TravelsPictureStore.Read(TravelsViewGame.Stormhold, jar);
        var art = TravelsSceneArt.Cut(pictures, 2);

        var rows = TravelsGameLens.Measure(pictures, 2, art.WallHeight, art.EyeHeight);
        TestContext.Current.TestOutputHelper?.WriteLine(rows.ToString());

        Assert.Equal(1.6193, rows.Alpha, 0.001);
        Assert.Equal(0.2836 / 144, rows.Beta, 0.000005);
        Assert.Equal(36.05, rows.EyeRow, 0.05);
    }

    /// <summary>
    ///     Stormhold's compositor reads the right side wall left to right from its sheet, the near strip (column 9,
    ///     screen columns 162 to 175, the last 14 of 18) from sheet columns 126 to 139 (pieces below 8 unmirrored, piece
    ///     7 at 18 x 7): sheet column = screen column - 36 for every right-hand side strip. The left strips read the same
    ///     sheet right to left, column 0 (screen 0 to 17) from 143 down to 126: sheet = 144 - x, the right mapping of
    ///     180 - x, so the mirror column is 90, not the view's middle 88. Rules out the mirrored read (b = -1), a strip
    ///     whose start disagrees (null), the columns taken as centered (-32) and the mirror about 88.
    /// </summary>
    [Fact]
    public void Stormhold_SideWallSheet_IsTheScreenLess36_MirroredAbout90()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Stormhold"));
        var pictures = TravelsPictureStore.Read(TravelsViewGame.Stormhold, jar);

        Assert.Equal((-36f, 1f, 90f), TravelsGameLens.SideWallSheet(pictures, 2));
    }

    /// <summary>
    ///     Dawnstar's dungeon sheet as its compositor reads the side walls: the right wall at sheet column = screen
    ///     column - 18 (this code's output, 2026-11-20, pinned so that a change shows), and no left mapping that mirrors
    ///     it (Dawnstar draws its own left wall), so the mirror column is the view's middle, 88, and the art map
    ///     approximates that wall.
    /// </summary>
    [Fact]
    public void Dawnstar_SideWallSheet_IsTheScreenLess18_LeftApproximated()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Dawnstar"));
        var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, jar);

        var sheet = TravelsGameLens.SideWallSheet(pictures, 2);
        TestContext.Current.TestOutputHelper?.WriteLine(sheet?.ToString() ?? "null");

        Assert.Equal((-18f, 1f, 88f), sheet);
    }
}
