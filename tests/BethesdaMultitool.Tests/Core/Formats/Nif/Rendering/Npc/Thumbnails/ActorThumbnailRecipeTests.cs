using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the A3 tile recipe to the Actors tab's PNG export with "Full Body" cleared and every other control at its
///     default, so a tile equals that export's sprite at the cell size (the A5 parity gate's comparison).
/// </summary>
public sealed class ActorThumbnailRecipeTests
{
    /// <summary>Head only, armor and weapon on, the front view at elevation 0 (90 and 0 degrees), the CPU producer.</summary>
    [Fact]
    public void ActorsTabHeadIsThePngExportWithFullBodyCleared()
    {
        var recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.25);
        var front = new CameraConfig { ElevationDeg = 0f, ElevationOverridden = true }.ResolveViews(90f)[0];

        Assert.Equal(ActorThumbnailRecipe.CpuSpriteRenderer, recipe.Renderer);
        Assert.Equal(ActorThumbnailRecipe.CpuSpriteRevision, recipe.Revision);
        Assert.True(recipe.HeadOnly);
        Assert.False(recipe.NoEquip);
        Assert.False(recipe.NoWeapon);
        Assert.Equal(90f, recipe.Azimuth);
        Assert.Equal(0f, recipe.Elevation);
        Assert.Equal(front.Azimuth, recipe.Azimuth);
        Assert.Equal(front.Elevation, recipe.Elevation);
        Assert.Equal(96, recipe.CellPixels);
        Assert.Equal(1.25, recipe.DeviceScale);
        Assert.Null(recipe.PreviewPlayerLevel);
        Assert.Equal(recipe, ActorThumbnailRecipe.ActorsTabHead(96, 1.25));
    }

    /// <summary>A cell that is not positive cannot size a sprite.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-96)]
    public void ANonPositiveCellIsRejected(int cellPixels)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorThumbnailRecipe.ActorsTabHead(cellPixels, 1.0));
    }

    /// <summary>A display scale that is not positive and finite cannot place a tile.</summary>
    [Theory]
    [InlineData(0d)]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnInvalidDisplayScaleIsRejected(double deviceScale)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorThumbnailRecipe.ActorsTabHead(96, deviceScale));
    }

    /// <summary>A blank producer identity would let two producers' tiles alias.</summary>
    [Fact]
    public void ABlankRendererIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new ActorThumbnailRecipe(" ", 1, true, false, false, 90f, 0f, 96, 1.0, null));
    }
}
