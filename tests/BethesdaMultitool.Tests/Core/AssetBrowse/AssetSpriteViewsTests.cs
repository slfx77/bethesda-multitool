using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Assets preview's sprite choices give the CLI camera Model Tools gave for its perspective presets
///     (NifConverterViewModel.BuildCameraConfig: "front", "side", "iso", "trimetric"), and the size is clamped as
///     Model Tools clamped it (ClampSpriteSize).
/// </summary>
public sealed class AssetSpriteViewsTests
{
    /// <summary>
    ///     Front takes the chosen elevation as one view at the default azimuth. Near miss: the elevation left at the CLI's
    ///     30-degree default, which the slider would not move.
    /// </summary>
    [Fact]
    public void FrontIsOneViewAtTheChosenElevation()
    {
        var camera = AssetSpriteViews.ToCamera(AssetSpriteViewSet.Front, 12);

        Assert.False(camera.Isometric);
        Assert.False(camera.SideProfile);
        Assert.False(camera.Trimetric);
        Assert.True(camera.ElevationOverridden);
        Assert.Equal(12f, camera.ElevationDeg);
        var view = Assert.Single(camera.ResolveViews(defaultAzimuth: 90f));
        Assert.Equal((string.Empty, 90f, 12f), view);
    }

    /// <summary>
    ///     Front, back, left and right are level with the model whatever the slider says, as Model Tools' "side" preset
    ///     was. Near miss: the side views tilted by the chosen elevation.
    /// </summary>
    [Fact]
    public void TheSideViewsAreLevelWithTheModel()
    {
        var camera = AssetSpriteViews.ToCamera(AssetSpriteViewSet.FrontBackLeftRight, 45);

        Assert.True(camera.SideProfile);
        Assert.False(camera.Isometric);
        Assert.False(camera.Trimetric);
        Assert.False(camera.ElevationOverridden);
        Assert.Equal(
            new[] { ("_front", 90f, 0f), ("_back", 270f, 0f), ("_left", 0f, 0f), ("_right", 180f, 0f) },
            camera.ResolveViews(defaultAzimuth: 90f));
    }

    /// <summary>
    ///     Four isometric views take the chosen elevation, turned from the default azimuth. Near miss: the isometric preset
    ///     without its elevation override, drawn at 30 degrees whatever was chosen.
    /// </summary>
    [Fact]
    public void FourIsometricViewsTakeTheChosenElevation()
    {
        var camera = AssetSpriteViews.ToCamera(AssetSpriteViewSet.Isometric, -20);

        Assert.True(camera.Isometric);
        Assert.False(camera.SideProfile);
        Assert.False(camera.Trimetric);
        Assert.True(camera.ElevationOverridden);
        Assert.Equal(-20f, camera.ElevationDeg);
        Assert.Equal(
            new[] { ("_ne", 135f, -20f), ("_nw", 225f, -20f), ("_sw", 315f, -20f), ("_se", 405f, -20f) },
            camera.ResolveViews(defaultAzimuth: 90f));
    }

    /// <summary>
    ///     Four trimetric views keep the trimetric elevation, as Model Tools' preset did. Near miss: the slider's value
    ///     replacing it.
    /// </summary>
    [Fact]
    public void FourTrimetricViewsKeepTheTrimetricElevation()
    {
        var camera = AssetSpriteViews.ToCamera(AssetSpriteViewSet.Trimetric, 70);

        Assert.True(camera.Trimetric);
        Assert.False(camera.Isometric);
        Assert.False(camera.SideProfile);
        Assert.False(camera.ElevationOverridden);
        Assert.Equal(
            new[]
            {
                ("_tri_ne", 120f, 25.65891f), ("_tri_nw", 210f, 25.65891f), ("_tri_sw", 300f, 25.65891f),
                ("_tri_se", 390f, 25.65891f)
            },
            camera.ResolveViews(defaultAzimuth: 90f));
    }

    /// <summary>An unknown choice is refused rather than drawn as the front view.</summary>
    [Fact]
    public void AnUnknownChoiceIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetSpriteViews.ToCamera((AssetSpriteViewSet)99, 0));

    /// <summary>
    ///     The size stays within 64 to 4096 pixels, a fraction is dropped as Model Tools dropped it, and an empty size box
    ///     gives the default.
    /// </summary>
    [Theory]
    [InlineData(10d, 64)]
    [InlineData(-1d, 64)]
    [InlineData(64d, 64)]
    [InlineData(512.7d, 512)]
    [InlineData(4096d, 4096)]
    [InlineData(5000d, 4096)]
    [InlineData(double.NaN, 512)]
    public void TheSizeIsClamped(double value, int expected) =>
        Assert.Equal(expected, AssetSpriteViews.ClampSize(value));
}
