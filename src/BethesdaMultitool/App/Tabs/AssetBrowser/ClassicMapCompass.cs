using BethesdaMultitool.Core.Worlds;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Slfx77.Multitool.WinUI.Direct3D12.Worlds;
using Slfx77.Multitool.WinUI.Worlds;

namespace BethesdaMultitool;

/// <summary>
///     The 3D camera's compass on the 2D map of Explore &gt; Maps while the map and the 3D view are shown side by side
///     (<see cref="ClassicWorldMapPane" />): an arrow at the point under the camera's eye, pointing the way the camera
///     looks, moved with every camera step and with every pan, zoom or resize of the map.
/// </summary>
/// <remarks>
///     <para>
///         <b>Where.</b> The arrow is drawn in the map's viewport cover (Shared
///         <c>MapPreviewControl.SetViewportCover</c>): over the map, under its legend, clipped to the drawing surface,
///         in the viewport's coordinates. It takes no pointer input, so picking, hover and the legend work as before.
///         Its place and bearing come from <see cref="WorldMapCompass.TryPlace" /> (the frames, the projection and the
///         rule for an eye out of view are stated there); its size stays the same at every zoom.
///     </para>
///     <para>
///         <b>When.</b> Shown only in the 2D + 3D layout, with a ready scene of the entry whose map is shown
///         (identity and source generation), a bound camera and one frame for map and scene; hidden otherwise (a
///         2D-only game, one view alone, a scene loading or failed, a new place until its scene is ready). An eye out
///         of view is drawn at half opacity at the edge nearest to it.
///     </para>
///     <para>
///         <b>Following the camera.</b> The camera is the presenter's current input's immutable state, replaced on the
///         UI thread by every move; the input raises <c>StateChanged</c> once per dispatcher turn after a move. The
///         compass listens to the input the presenter currently binds (looked up again on the presenter's
///         <c>StateChanged</c>, since the presenter makes a new input for another world up), to the map's view and
///         document changes and to the host's entry and mode changes. Each update reads the state, computes a value and
///         sets the retained transform's numbers: nothing is allocated per camera move.
///     </para>
///     Use on the UI thread. Dispose before the host: disposal gives the map's viewport cover back.
/// </remarks>
internal sealed class ClassicMapCompass : IDisposable
{
    /// <summary>The arrow's reach from the eye in DIPs: how far inside the map's edge an eye out of view is drawn.</summary>
    internal const double Radius = 12;

    /// <summary>The arrow's opacity while the eye is out of view and the arrow waits at the map's edge.</summary>
    private const double PinnedOpacity = 0.5;

    private readonly Microsoft.UI.Xaml.Shapes.Polygon _arrow;
    private readonly Canvas _cover = new() { IsHitTestVisible = false };
    private readonly WorldViewerHost _host;
    private readonly CompositeTransform _placement = new();
    private bool _disposed;
    private NativeSceneCameraInput? _input;
    private NativeWorldScenePresenter? _presenter;

    /// <summary>Puts the hidden arrow in the host map's viewport cover and listens to the map and the host.</summary>
    /// <param name="host">The world viewer host, which outlives this compass.</param>
    /// <exception cref="ArgumentNullException">The host is null.</exception>
    internal ClassicMapCompass(WorldViewerHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        // An arrowhead pointing up (bearing 0) with its notch toward the eye, which is the origin it turns about.
        _arrow = new Microsoft.UI.Xaml.Shapes.Polygon
        {
            Points = new PointCollection
            {
                new Windows.Foundation.Point(0, -Radius), new Windows.Foundation.Point(8, 9),
                new Windows.Foundation.Point(0, 4), new Windows.Foundation.Point(-8, 9)
            },
            Fill = new SolidColorBrush(Microsoft.UI.Colors.Gold),
            Stroke = new SolidColorBrush(Microsoft.UI.Colors.Black),
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = _placement,
            Visibility = Visibility.Collapsed
        };
        _cover.Children.Add(_arrow);
        // Decoration with no text: found by automation through its identity, not read out.
        AutomationProperties.SetAutomationId(_cover, "Explore.Maps.Compass");
        AutomationProperties.SetAccessibilityView(_cover, AccessibilityView.Raw);
        host.Map.SetViewportCover(_cover);
        host.Map.ViewChanged += Changed;
        host.Map.DocumentChanged += Changed;
        host.EntryChanged += Changed;
        host.ModeChanged += Changed;
    }

    /// <summary>Follows a presenter's camera: the one the pane just created for the host.</summary>
    /// <param name="presenter">The presenter.</param>
    /// <exception cref="ArgumentNullException">The presenter is null.</exception>
    internal void Follow(NativeWorldScenePresenter presenter)
    {
        ArgumentNullException.ThrowIfNull(presenter);
        if (_disposed || ReferenceEquals(presenter, _presenter))
        {
            return;
        }

        if (_presenter is { } previous)
        {
            previous.StateChanged -= SceneChanged;
        }

        _presenter = presenter;
        presenter.StateChanged += SceneChanged;
        Rebind();
        Place();
    }

    /// <summary>Stops listening and gives the map's viewport cover back; the arrow is not shown again.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _host.Map.ViewChanged -= Changed;
        _host.Map.DocumentChanged -= Changed;
        _host.EntryChanged -= Changed;
        _host.ModeChanged -= Changed;
        if (_presenter is { } presenter)
        {
            presenter.StateChanged -= SceneChanged;
            _presenter = null;
        }

        if (_input is { } input)
        {
            input.StateChanged -= CameraChanged;
            _input = null;
        }

        _arrow.Visibility = Visibility.Collapsed;
        _host.Map.SetViewportCover(null);
    }

    /// <summary>Listens to the camera input the presenter binds now, leaving one it no longer binds.</summary>
    private void Rebind()
    {
        var input = _disposed ? null : _presenter?.CameraInput;
        if (ReferenceEquals(input, _input))
        {
            return;
        }

        if (_input is { } previous)
        {
            previous.StateChanged -= CameraChanged;
        }

        _input = input;
        if (input is not null)
        {
            input.StateChanged += CameraChanged;
        }
    }

    /// <summary>
    ///     Shows the arrow at the camera's place and bearing, or hides it when there is no 2D + 3D layout, no ready
    ///     scene of the map's entry, no camera, or no common frame.
    /// </summary>
    private void Place()
    {
        if (_disposed)
        {
            return;
        }

        if (!_host.IsSplitView || _presenter is not { IsReady: true } presenter ||
            presenter.Presentation is not { } scene || _host.MapPresentation is not { } map ||
            !string.Equals(scene.Entry.Id, map.Entry.Id, StringComparison.Ordinal) ||
            scene.Entry.SourceGeneration != map.Entry.SourceGeneration || _host.Map.ViewState is not { } view ||
            presenter.CaptureCamera() is not { } camera ||
            !WorldMapCompass.TryPlace(map.Document.Coordinates, scene.Document.Coordinates, camera.Pose, view, Radius,
                out var compass))
        {
            _arrow.Visibility = Visibility.Collapsed;
            return;
        }

        _placement.TranslateX = compass.X;
        _placement.TranslateY = compass.Y;
        _placement.Rotation = compass.Bearing;
        _arrow.Opacity = compass.InView ? 1 : PinnedOpacity;
        _arrow.Visibility = Visibility.Visible;
    }

    /// <summary>Places the arrow again after a map, entry or layout change.</summary>
    /// <param name="sender">The map or the host.</param>
    /// <param name="args">Unused.</param>
    private void Changed(object? sender, EventArgs args)
    {
        Place();
    }

    /// <summary>
    ///     Follows the presenter's current camera input and places the arrow again (a scene ready or reset, a new
    ///     input).
    /// </summary>
    /// <param name="sender">The presenter.</param>
    /// <param name="args">Unused.</param>
    private void SceneChanged(object? sender, EventArgs args)
    {
        Rebind();
        Place();
    }

    /// <summary>Places the arrow again after the camera moved.</summary>
    /// <param name="sender">The camera input.</param>
    /// <param name="args">Unused.</param>
    private void CameraChanged(object? sender, EventArgs args)
    {
        Place();
    }
}
