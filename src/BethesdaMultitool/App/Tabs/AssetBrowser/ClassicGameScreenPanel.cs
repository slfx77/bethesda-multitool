using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool;

/// <summary>
///     The "Game screen" panel Explore &gt; Maps shows in the side panel's Settings for a Stormhold or Dawnstar map in
///     3D (<see cref="ClassicWorldMapPane" />): the view area of the game's screen as classic screen export rebuilds it
///     from the game's rules, at the game position nearest the 3D eye where the game lets a player stand with the
///     objects in place, facing the nearest of the four facings
///     (<see cref="TravelsScreenFollower" />), enlarged by a whole factor and point-sampled, with one line naming the
///     map, the cell and the facing, or the export's own refusal.
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicHeightColorsPanel" /> is. It holds no interactive control: the
///     3D eye is its input, read about four times a second while the panel is loaded, and a new picture is drawn off
///     the UI thread only when the snapped place changes (<see cref="TravelsScreenFollower" />: the eye passes the
///     midpoint between two cells' canonical eyes, or turns past a diagonal). The heading has its level, the
///     picture its accessible name (the line, or the heading before any place) and help text, set in code because
///     there is no markup for the XAML accessibility scan to read; the line is a polite live region raised when it
///     changes. The texts are read again when the display language changes. The picture's pixels are sized to map one
///     to one onto device pixels. Use on the UI thread.
/// </remarks>
internal sealed partial class ClassicGameScreenPanel : UserControl, IDisposable
{
    /// <summary>How often the 3D eye is read while the panel is loaded.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private readonly Func<CameraNavigationState?> _camera;
    private readonly TextBlock _header;
    private readonly TextBlock _line;
    private readonly Image _picture;
    private readonly TextBlock _refusal;
    private readonly DispatcherTimer _timer;

    /// <summary>Whether an update runs on the thread pool.</summary>
    private bool _busy;

    /// <summary>Canceled when the follower is replaced or cleared.</summary>
    private CancellationTokenSource? _cancellation;

    private bool _disposed;

    /// <summary>The scale the shown picture was enlarged by, 0 when none is shown.</summary>
    private int _factor;

    private TravelsScreenFollower? _follower;

    /// <summary>Whether the panel listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>True from a new follower until its first update arrives.</summary>
    private bool _reading;

    private int _sceneMapId;

    /// <summary>The update shown, or null before the first.</summary>
    private TravelsScreenUpdate? _shown;

    /// <summary>
    ///     The map, cell and facing of the picture shown, which the Export panel saves (<see cref="ClassicTravelsExportPanel" />);
    ///     null while no picture is shown (no cell, a refusal, or before the first).
    /// </summary>
    internal TravelsScreenPlace? ShownPlace =>
        _shown is { Kind: TravelsScreenUpdateKind.Picture, Place: { } place } ? place : null;

    /// <summary>Builds the heading, the picture and the two lines; nothing is read until an entry is shown.</summary>
    /// <param name="camera">Reads the 3D view's camera, or null while no scene is bound.</param>
    internal ClassicGameScreenPanel(Func<CameraNavigationState?> camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        _camera = camera;
        _header = new TextBlock { FontWeight = FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(_header, AutomationHeadingLevel.Level3);
        AutomationProperties.SetAutomationId(_header, "Explore.Maps.GameScreen.Heading");
        _picture = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetAutomationId(_picture, "Explore.Maps.GameScreen.Picture");
        _line = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(_line, "Explore.Maps.GameScreen.Place");
        AutomationProperties.SetLiveSetting(_line, AutomationLiveSetting.Polite);
        _refusal = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetAutomationId(_refusal, "Explore.Maps.GameScreen.Refusal");
        var body = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(0, 12, 0, 0)
        };
        body.Children.Add(_header);
        body.Children.Add(_picture);
        body.Children.Add(_line);
        body.Children.Add(_refusal);
        Content = body;
        _timer = new DispatcherTimer { Interval = PollInterval };
        _timer.Tick += TimerTick;
        Loaded += PanelLoaded;
        Unloaded += PanelUnloaded;
        SizeChanged += PanelSizeChanged;
        RefreshTexts();
    }

    /// <summary>
    ///     Hides the panel's own heading and top margin when a group with the same heading holds it (Shared's
    ///     <see cref="Slfx77.Multitool.WinUI.Workspaces.PanelSection" />, <see cref="ClassicTravelsViewChoice" />); the
    ///     heading's text still names the picture before any place.
    /// </summary>
    internal void UseGroupHeading()
    {
        _header.Visibility = Visibility.Collapsed;
        if (Content is FrameworkElement body)
        {
            body.Margin = new Thickness(0);
        }
    }

    /// <summary>
    ///     Shows an entry: a map entry keeps the follower of the same install and source generation (its last place
    ///     and picture too) or starts a new one; any other entry clears the panel.
    /// </summary>
    /// <param name="game">The source's game.</param>
    /// <param name="root">The source's install root.</param>
    /// <param name="generation">The source's generation.</param>
    /// <param name="entryId">The entry's identity.</param>
    internal void Show(BethesdaGame game, string root, long generation, string entryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(entryId);
        if (_disposed)
        {
            return;
        }

        if (!TravelsWorldIds.TryParseMap(entryId, out var mapId))
        {
            Clear();
            return;
        }

        _sceneMapId = mapId;
        if (_follower is null || _follower.Game != game ||
            !string.Equals(_follower.Root, root, StringComparison.Ordinal) || _follower.Generation != generation)
        {
            Clear();
            _follower = new TravelsScreenFollower(game, root, generation);
            _cancellation = new CancellationTokenSource();
            _reading = true;
        }

        RefreshTexts();
    }

    /// <summary>Cancels a running update, forgets the follower and hides the picture and the refusal.</summary>
    internal void Clear()
    {
        _cancellation?.Cancel();
        if (!_busy)
        {
            // A running update disposes its own source when it ends.
            _cancellation?.Dispose();
        }

        _cancellation = null;
        _follower = null;
        _shown = null;
        _reading = false;
        _factor = 0;
        _picture.Source = null;
        _picture.Visibility = Visibility.Collapsed;
        _refusal.Text = string.Empty;
        _refusal.Visibility = Visibility.Collapsed;
        RefreshTexts();
    }

    /// <summary>Stops reading the eye and clears the panel; once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= TimerTick;
        if (_listening)
        {
            _listening = false;
            Strings.Display.Changed -= DisplayLanguageChanged;
        }

        Clear();
    }

    private void PanelLoaded(object sender, RoutedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        _timer.Start();
        if (!_listening)
        {
            _listening = true;
            Strings.Display.Changed += DisplayLanguageChanged;
        }

        // The language may have changed while the panel was not shown.
        RefreshTexts();

        // A picture that arrived while the panel was not shown was sized without its width or display scale.
        if (_shown is { Kind: TravelsScreenUpdateKind.Picture, Rgba: { } rgba })
        {
            ShowPicture(rgba, true);
        }
    }

    private void PanelUnloaded(object sender, RoutedEventArgs args)
    {
        _timer.Stop();
        if (!_listening)
        {
            return;
        }

        _listening = false;
        Strings.Display.Changed -= DisplayLanguageChanged;
    }

    /// <summary>Redraws the shown picture when the panel's width gives another whole scale.</summary>
    /// <param name="sender">The panel.</param>
    /// <param name="args">Unused.</param>
    private void PanelSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_shown is { Kind: TravelsScreenUpdateKind.Picture, Rgba: { } rgba })
        {
            ShowPicture(rgba, false);
        }
    }

    /// <summary>Reads the 3D eye and starts an update unless one runs (see the type remarks).</summary>
    /// <param name="sender">The timer.</param>
    /// <param name="args">Unused.</param>
    private void TimerTick(object? sender, object args)
    {
        if (_busy || _disposed || _follower is not { } follower || _cancellation is not { } cancellation)
        {
            return;
        }

        if (_camera() is not { } camera)
        {
            return;
        }

        _ = FollowAsync(follower, cancellation, _sceneMapId, camera.Pose.Position, camera.Pose.Forward);
    }

    /// <summary>
    ///     Runs one update on the thread pool and presents it if its follower is still the panel's; a failure that is
    ///     no refusal is logged.
    /// </summary>
    /// <param name="follower">The follower.</param>
    /// <param name="cancellation">The follower's cancellation source.</param>
    /// <param name="mapId">The map whose scene the eye is in.</param>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The eye's forward direction.</param>
    /// <returns>The update; it faults only when memory runs out.</returns>
    private async Task FollowAsync(TravelsScreenFollower follower, CancellationTokenSource cancellation, int mapId,
        Vector3 eye, Vector3 forward)
    {
        _busy = true;
        var token = cancellation.Token;
        try
        {
            var update = await Task.Run(() => follower.Next(mapId, eye, forward, token), token);
            if (!_disposed && ReferenceEquals(follower, _follower))
            {
                Present(update);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The follower was replaced or cleared: nothing is presented for it.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The game screen could not be drawn: {0}", failure.Message);
        }
        finally
        {
            _busy = false;
            if (!ReferenceEquals(cancellation, _cancellation))
            {
                cancellation.Dispose();
            }
        }
    }

    /// <summary>Shows an update: a picture, no cell or a refusal; an unchanged one changes nothing.</summary>
    /// <param name="update">The update.</param>
    private void Present(TravelsScreenUpdate update)
    {
        if (update.Kind == TravelsScreenUpdateKind.Unchanged)
        {
            return;
        }

        _shown = update;
        _reading = false;
        if (update is { Kind: TravelsScreenUpdateKind.Picture, Rgba: { } rgba })
        {
            _refusal.Text = string.Empty;
            _refusal.Visibility = Visibility.Collapsed;
            ShowPicture(rgba, true);
        }
        else
        {
            _factor = 0;
            _picture.Source = null;
            _picture.Visibility = Visibility.Collapsed;
            _refusal.Text = update.Refusal ?? string.Empty;
            _refusal.Visibility = Visibility.Collapsed;
            if (update.Kind == TravelsScreenUpdateKind.Refused)
            {
                _refusal.Visibility = Visibility.Visible;
            }
        }

        RefreshTexts();
    }

    /// <summary>
    ///     Shows a picture at the largest whole scale that fits the panel's width in device pixels, sized so that its
    ///     pixels map one to one onto the screen's; with <paramref name="force" /> false, only when that scale changed.
    /// </summary>
    /// <param name="rgba">The 176 x 156 RGBA pixels.</param>
    /// <param name="force">Whether to draw even at the same scale (a new picture).</param>
    private void ShowPicture(byte[] rgba, bool force)
    {
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var factor = TravelsScreenPlaces.Factor(ActualWidth, scale);
        if (!force && factor == _factor)
        {
            return;
        }

        _factor = factor;
        var width = TravelsViewTable.Width * factor;
        var height = TravelsViewTable.Height * factor;
        var scaled = TravelsScreenPlaces.Scale(rgba, TravelsViewTable.Width, TravelsViewTable.Height, factor);
        _picture.Source = AssetBitmapFactory.FromPremultipliedBgra(width, height, PremultipliedBgra.FromRgba(scaled));
        _picture.Width = width / scale;
        _picture.Height = height / scale;
        _picture.Visibility = Visibility.Visible;
    }

    /// <summary>
    ///     Fills the heading, the help text, the line and the picture's name in the display language, and raises the
    ///     line's live region when its text changed.
    /// </summary>
    private void RefreshTexts()
    {
        if (_disposed)
        {
            return;
        }

        var header = Strings.Get("ClassicMapGameScreen_Header");
        _header.Text = header;
        AutomationProperties.SetHelpText(_picture, Strings.Get("ClassicMapGameScreen_HelpText"));
        var line = string.Empty;
        if (_shown?.Place is { } place)
        {
            line = LineText(place);
        }
        else if (_shown is { Kind: TravelsScreenUpdateKind.NoCell })
        {
            line = Strings.Get("ClassicMapGameScreen_NoCell");
        }
        else if (_reading && _shown is null)
        {
            line = Strings.Get("ClassicMapGameScreen_Reading");
        }

        AutomationProperties.SetName(_picture, line.Length > 0 ? line : header);
        if (string.Equals(_line.Text, line, StringComparison.Ordinal))
        {
            return;
        }

        _line.Text = line;
        // A TextBlock's text change raises no live region event by itself.
        var peer = FrameworkElementAutomationPeer.FromElement(_line) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(_line);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Reads the texts again in the new display language (raised on the UI thread).</summary>
    /// <param name="sender">The display language service.</param>
    /// <param name="args">Unused.</param>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        RefreshTexts();
    }

    /// <summary>The line of a place: "Map 2, cell (17, 34), facing north".</summary>
    /// <param name="place">The place.</param>
    /// <returns>The text.</returns>
    private static string LineText(TravelsScreenPlace place)
    {
        return Strings.GetFormat("ClassicMapGameScreen_Line", place.MapId, place.X, place.Y,
            Strings.Get(FacingKey(place.Facing)));
    }

    /// <summary>The resource key of a facing's name.</summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <returns>The key.</returns>
    private static string FacingKey(int facing)
    {
        return facing switch
        {
            1 => "ClassicMapGameScreen_North",
            2 => "ClassicMapGameScreen_East",
            3 => "ClassicMapGameScreen_South",
            _ => "ClassicMapGameScreen_West"
        };
    }
}
