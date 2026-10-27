using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Assets pane's 2D map of a Shadowkey zone (Shadowkey zone textures package review SF2, 2026-10-27):
///     <see cref="AssetLevel2DSource.TryOpen" />, which the pane runs as its preview job off the UI thread, renders
///     the floor plan once, so the layer picker's <c>Render</c> on the UI thread only hands the picture over. The zone
///     is the floor-plan tests' 6 x 6 plan zone (<see cref="ShadowkeyZoneFloorPlanTests.PlanZone" />) in an in-memory
///     install.
/// </summary>
public sealed class AssetLevel2DSourceShadowkeyTests
{
    /// <summary>
    ///     With its <c>.sur</c>, <c>.ztx</c> and <c>.zlu</c> the zone opens with the floor plan at the default 4 pixels
    ///     a tile, and its floor layer is that render pixel for pixel.
    /// </summary>
    [Fact]
    public void AZoneWithItsFloorPlanFiles_OpensWithTheFloorPlanRendered()
    {
        var zone = ShadowkeyZoneFloorPlanTests.PlanZone();
        using var session = Session(zone.Build());

        var source = Open(session, "plan.zmp");

        Assert.True(source.HasFloorPlan);
        Assert.Equal(ShadowkeyZoneLevel2DSource.DefaultScale, source.Scale);
        var (map, prototypes, input) = ShadowkeyZoneFloorPlanTests.Read(zone);
        var expected = ShadowkeyZoneFloorPlan.Render(map, prototypes, input.Surfaces, input.StoredTextures,
            input.LightTable, source.Scale, TestContext.Current.CancellationToken);
        Assert.Equal(expected.Rgba, source.Render(Level2DLayer.Floor)!.Value.Rgba);
    }

    /// <summary>
    ///     A floor plan that does not render (surface 0 draws texture 5 of a two-texture <c>.ztx</c>) is refused at
    ///     open, in the preview job, and the floor layer is the height ramp; before, the source opened with the floor
    ///     plan and its first floor-layer <c>Render</c>, on the UI thread, threw. Control: the floor plan itself
    ///     refuses these files.
    /// </summary>
    [Fact]
    public void AFloorPlanThatDoesNotRender_OpensWithTheHeightRamp()
    {
        var zone = ShadowkeyZoneFloorPlanTests.PlanZone(firstSurfaceTexture: 5);
        var token = TestContext.Current.CancellationToken;
        using var session = Session(zone.Build());

        var source = Open(session, "plan.zmp");

        Assert.False(source.HasFloorPlan);
        var (map, prototypes, input) = ShadowkeyZoneFloorPlanTests.Read(zone);
        var ramp = ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, cancellationToken: token);
        Assert.Equal(ramp.Render(Level2DLayer.Floor)!.Value.Rgba, source.Render(Level2DLayer.Floor)!.Value.Rgba);
        var refusal = Assert.Throws<InvalidDataException>(() => ShadowkeyZoneFloorPlan.Render(map, prototypes,
            input.Surfaces, input.StoredTextures, input.LightTable, source.Scale, token));
        Assert.Contains("texture 5", refusal.Message, StringComparison.Ordinal);
    }

    private static AssetBrowseSession Session(Dictionary<string, byte[]> files)
    {
        var fileSystem = new MemoryGameFileSystem("fixture", [.. files.Select(static file => (file.Key, file.Value))]);
        return new AssetBrowseSession(fileSystem, "fixture", "fixture", AssetTreeBuilder.Build(fileSystem, "fixture"));
    }

    private static ShadowkeyZoneLevel2DSource Open(AssetBrowseSession session, string name)
    {
        var node = Assert.Single(session.Root.Children, n => n.Name == name);
        return Assert.IsType<ShadowkeyZoneLevel2DSource>(
            AssetLevel2DSource.TryOpen(session, node, TestContext.Current.CancellationToken));
    }
}
