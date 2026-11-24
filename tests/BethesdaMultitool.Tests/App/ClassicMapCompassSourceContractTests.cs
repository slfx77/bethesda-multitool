using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins Explore &gt; Maps' side-by-side 2D map and 3D view (owner's card of November 23: "shrink the 3D view's
///     height to match the 2D view's, then add a compass marker to the 2D map that's kept in sync with the position in
///     3D view"): the pane's wiring of <c>ClassicMapCompass</c>, the compass's use of Shared's viewport cover and the
///     camera input, and Shared's split pane, which keeps the 3D view level with the map's frame.
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: the host, the map and the presenter are WinUI controls
///     with a Direct3D 12 view. The marker's geometry is tested for real (<c>WorldMapCompassTests</c>).
/// </remarks>
public sealed class ClassicMapCompassSourceContractTests
{
    /// <summary>
    ///     One compass, made with the host; every presenter the pane creates is handed to it before the factory
    ///     returns it; it is disposed while the host still takes calls, before the host goes. Controls that must fail:
    ///     a second compass per source, a presenter created without it (its camera would never move the arrow), a
    ///     compass disposed after the host (its cover could not be given back).
    /// </summary>
    [Fact]
    public void ThePane_MakesOneCompassAndFollowsEveryPresenter()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");

        Assert.Equal(1, SourceContract.CountOccurrences(pane, "new ClassicMapCompass("));
        SourceContract.AssertOrder(SourceContract.Extract(pane, "private WorldViewerHost EnsureHost()", "\n    }\n"),
            "var host = new WorldViewerHost();", "_compass = new ClassicMapCompass(host);", "_slot.Content = host;");
        SourceContract.AssertOrder(
            SourceContract.Extract(pane, "private NativeWorldScenePresenter WithFog(", "\n    }\n"),
            "_ = ApplyFogAsync(presenter, false);", "_compass?.Follow(presenter);", "return presenter;");
        SourceContract.AssertOrder(SourceContract.Extract(pane, "private async Task DisposeCoreAsync()", "\n    }\n"),
            "host.ModeChanged -= HostModeChanged;", "_compass?.Dispose();", "await host.ClearSourceAsync();",
            "await host.DisposeAsync();");
    }

    /// <summary>
    ///     The compass draws in the map's viewport cover, takes no input, follows the presenter's camera input, shows
    ///     only side by side, places through the tested geometry and allocates nothing per camera move. Controls: a
    ///     cover that takes the map's clicks, an arrow left on screen in one view alone, a <c>new</c> in the per-move
    ///     path.
    /// </summary>
    [Fact]
    public void TheCompass_FollowsTheCameraInTheMapsViewportCover()
    {
        var compass = SourceContract.ReadAppSource("ClassicMapCompass.cs");

        Assert.Contains("new() { IsHitTestVisible = false }", compass, StringComparison.Ordinal);
        Assert.Contains("host.Map.SetViewportCover(_cover);", compass, StringComparison.Ordinal);
        Assert.Contains("_host.Map.SetViewportCover(null);", compass, StringComparison.Ordinal);
        Assert.Contains("host.Map.ViewChanged += Changed;", compass, StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.Extract(compass, "private void Rebind()", "\n    }\n"),
            "_presenter?.CameraInput", "previous.StateChanged -= CameraChanged;",
            "input.StateChanged += CameraChanged;");
        var place = SourceContract.Extract(compass, "private void Place()", "\n    }\n");
        SourceContract.AssertOrder(place, "!_host.IsSplitView", "_presenter is not { IsReady: true } presenter",
            "WorldMapCompass.TryPlace(map.Document.Coordinates,",
            "scene.Document.Coordinates, camera.Pose, view, Radius,", "_arrow.Visibility = Visibility.Collapsed;",
            "_placement.Rotation = compass.Bearing;");
        Assert.DoesNotContain("new ", place, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Shared's split pane gives the scene the map frame's top and bottom only while both views are shown, from the
    ///     laid-out frame, again whenever the frame is resized; the map draws an application's cover over its surface,
    ///     under its legend, clipped to the surface. Controls: a fixed margin (wrong at another text scale), a margin
    ///     kept in one view alone, a cover over the legend.
    /// </summary>
    [Fact]
    public void SharedViewer_KeepsTheSceneLevelWithTheMapsFrame()
    {
        var split = SourceContract.ReadSource("shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI", "Worlds",
            "WorldViewerSplitPane.cs");
        Assert.Contains("_mapFrame.SizeChanged += OnMapFrameSizeChanged;", split, StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.Extract(split, "internal void Update(bool split", "\n    }\n"),
            "_split = split;", "AlignScene();");
        SourceContract.AssertOrder(SourceContract.Extract(split, "private void AlignScene()", "\n    }\n"),
            "var margin = new Thickness(0);", "if (_split && _mapFrame.ActualHeight > 0",
            "_mapFrame.TransformToVisual(_map)", "_scene.Margin = margin;");

        var map = SourceContract.ReadSource("shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI", "Maps",
            "MapPreviewControl.cs");
        SourceContract.AssertOrder(map, "_surface.Children.Add(_coverHost);", "_surface.Children.Add(_placeholder);",
            "_surface.Children.Add(_legendHost);");
        SourceContract.AssertOrder(SourceContract.Extract(map, "private void SurfaceSizeChanged(", "\n    }\n"),
            "_coverClip.Rect = ", "UpdateSize();");
    }
}
