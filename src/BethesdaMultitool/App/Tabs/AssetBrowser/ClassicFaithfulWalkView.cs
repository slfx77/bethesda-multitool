using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Localization;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;

namespace BethesdaMultitool;

/// <summary>
///     The Faithful view of Explore &gt; Maps for a Stormhold or Dawnstar map, shown as Original Art since 2026-11-30
///     (<see cref="ClassicWorldMapPane" />): the
///     view area of the game's screen as its written rules draw it, for the walk's map, cell and facing
///     (<see cref="TravelsFaithfulWalk" />), enlarged by the largest whole factor that fits and point-sampled, centered on
///     black, with the place line, the objects line, the last move's note, the about text and six move buttons. W and
///     S (or the up and down arrows) step forward and back, A and D (or the side arrows) turn a quarter, and with Shift
///     A and D (or the side arrows) sidestep (<see cref="TravelsWalkKeys" />), while the view or one of its buttons has
///     keyboard focus.
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicGameScreenPanel" /> is. Every value a work item needs from the
///     UI (the objects state, the scene's map) is read on the UI thread when the item is queued and captured; the items
///     run on the thread pool one at a time. Begin, Rescene and ShowObjects wait in an ordered queue that only a
///     Begin clears (it also cancels the update running, whose result is never shown); a move waits in one slot that
///     a later move replaces (the games keep the last press of a pass, TRAVELS-3D S7 1.3), and runs after every queued update. A held key does not repeat, as in the games (S7 1.3: Read that no
///     repeat handler is overridden; that the platform's own does nothing is Inferred): a KeyDown whose key was
///     already down moves nothing. Keys with Ctrl or Alt held pass on to the app's chords. The Object cards switch of
///     the 3D view is read four times a second while the view is shown. The picture's pixels are sized to map one to
///     one onto device pixels; the texts are read again when the display language changes. Use on the UI thread.
/// </remarks>
internal sealed partial class ClassicFaithfulWalkView : UserControl, IDisposable
{
    /// <summary>How often the Object cards switch is read while the view is loaded.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>The six buttons: row 0 the sidesteps around Forward, row 1 the turns around Back.</summary>
    private static readonly (TravelsWalkAction Action, int Row, int Column)[] ButtonPlaces =
    [
        (TravelsWalkAction.SidestepLeft, 0, 0),
        (TravelsWalkAction.Forward, 0, 1),
        (TravelsWalkAction.SidestepRight, 0, 2),
        (TravelsWalkAction.TurnLeft, 1, 0),
        (TravelsWalkAction.Back, 1, 1),
        (TravelsWalkAction.TurnRight, 1, 2)
    ];

    private readonly TextBlock _about;
    private readonly Border _area;
    private readonly List<Button> _buttons = [];
    private readonly TextBlock _line;
    private readonly Grid _moves;
    private readonly TextBlock _note;
    private readonly TextBlock _objects;
    private readonly Func<bool> _objectsShown;

    /// <summary>The updates waiting to run, in order (Begin, Rescene, ShowObjects): never dropped.</summary>
    private readonly Queue<WalkWork> _pendingUpdates = new();

    private readonly Image _picture;
    private readonly DispatcherTimer _timer;

    /// <summary>Whether a work item runs on the thread pool.</summary>
    private bool _busy;

    /// <summary>Canceled when the walk is replaced or cleared.</summary>
    private CancellationTokenSource? _cancellation;

    private bool _disposed;

    /// <summary>The scale the shown picture was enlarged by, 0 when none is shown.</summary>
    private int _factor;

    /// <summary>The objects state the last presented update was drawn with.</summary>
    private bool _lastObjectsValue;

    /// <summary>Whether the view listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>Whether a ShowObjects update is queued or running.</summary>
    private bool _objectsUpdatePending;

    /// <summary>The move waiting to run: a later move replaces it.</summary>
    private WalkWork? _pendingMove;

    /// <summary>True from a new walk until its first update arrives.</summary>
    private bool _reading;

    /// <summary>The update shown, or null before the first.</summary>
    private TravelsFaithfulUpdate? _shown;

    private TravelsFaithfulWalk? _walk;

    /// <summary>Builds the picture area, the lines and the six buttons; collapsed and empty until a walk begins.</summary>
    /// <param name="objectsShown">Reads whether the 3D view's Object cards are shown (on the UI thread).</param>
    internal ClassicFaithfulWalkView(Func<bool> objectsShown)
    {
        ArgumentNullException.ThrowIfNull(objectsShown);
        _objectsShown = objectsShown;
        _picture = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetAutomationId(_picture, "Explore.Maps.Faithful.Picture");
        _area = new Border
        {
            Background = new SolidColorBrush(Colors.Black),
            Child = _picture
        };
        AutomationProperties.SetAutomationId(_area, "Explore.Maps.Faithful.Area");
        _line = WhiteText("Explore.Maps.Faithful.Place", 14);
        AutomationProperties.SetLiveSetting(_line, AutomationLiveSetting.Polite);
        _objects = WhiteText("Explore.Maps.Faithful.Objects", 14);
        _note = WhiteText("Explore.Maps.Faithful.Note", 14);
        _note.Visibility = Visibility.Collapsed;
        _about = WhiteText("Explore.Maps.Faithful.About", 12);
        var lines = new StackPanel
        {
            Spacing = 4,
            Padding = new Thickness(12, 8, 12, 4)
        };
        lines.Children.Add(_line);
        lines.Children.Add(_objects);
        lines.Children.Add(_note);
        lines.Children.Add(_about);
        _moves = new Grid
        {
            ColumnSpacing = 8,
            RowSpacing = 8,
            Padding = new Thickness(12, 4, 12, 12),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        AutomationProperties.SetAutomationId(_moves, "Explore.Maps.Faithful.Moves");
        for (var column = 0; column < 3; column++)
        {
            _moves.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }

        _moves.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _moves.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (action, row, column) in ButtonPlaces)
        {
            var button = new Button
            {
                Tag = action,
                MinWidth = 120,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Grid.SetRow(button, row);
            Grid.SetColumn(button, column);
            AutomationProperties.SetAutomationId(button, "Explore.Maps.Faithful." + action.ToString());
            button.Click += MoveClicked;
            _moves.Children.Add(button);
            _buttons.Add(button);
        }

        var root = new Grid { Background = new SolidColorBrush(Colors.Black) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(lines, 1);
        Grid.SetRow(_moves, 2);
        root.Children.Add(_area);
        root.Children.Add(lines);
        root.Children.Add(_moves);
        Content = root;
        IsTabStop = true;
        Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(this, "Explore.Maps.Faithful");
        _area.Tapped += AreaTapped;
        _area.SizeChanged += AreaSizeChanged;
        KeyDown += ViewKeyDown;
        Loaded += ViewLoaded;
        Unloaded += ViewUnloaded;
        _timer = new DispatcherTimer { Interval = PollInterval };
        _timer.Tick += TimerTick;
        RefreshTexts();
    }

    /// <summary>Raised on the UI thread after an update is shown: the pane follows the walk with the 3D camera.</summary>
    internal event EventHandler<TravelsFaithfulUpdate>? Presented;

    /// <summary>The map whose scene the walk is drawn for (its pose).</summary>
    internal int SceneMapId { get; private set; }

    /// <summary>
    ///     Begins the walk in a map's scene: a walk of another install, source generation or lens rule replaces the walk
    ///     (and drops what it queued); the same walk begins again from the eye, the update it runs canceled and never
    ///     shown. Either way the last picture and place line go until the first update of the new beginning.
    /// </summary>
    /// <param name="game">The source's game.</param>
    /// <param name="root">The source's install root.</param>
    /// <param name="generation">The source's generation.</param>
    /// <param name="gameLens">
    ///     Whether the source draws the game's depth scale: the walk's poses then look level and unturned
    ///     (<see cref="TravelsFaithfulWalk.GameLens" />).
    /// </param>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    /// <param name="eye">The 3D eye's position, or null for the scene's start.</param>
    /// <param name="forward">The 3D eye's forward direction.</param>
    internal void Begin(BethesdaGame game, string root, long generation, bool gameLens, int sceneMapId, Vector3? eye,
        Vector3 forward)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (_disposed)
        {
            return;
        }

        if (_walk is null || _walk.Game != game || !string.Equals(_walk.Root, root, StringComparison.Ordinal) ||
            _walk.Generation != generation || _walk.GameLens != gameLens)
        {
            Clear();
            _walk = new TravelsFaithfulWalk(game, root, generation, gameLens);
        }
        else
        {
            // The update running for the last beginning is canceled; RunAsync presents nothing for an old source.
            _cancellation?.Cancel();
            if (!_busy)
            {
                // A running update disposes its own source when it ends.
                _cancellation?.Dispose();
            }
        }

        _cancellation = new CancellationTokenSource();

        // Nothing of the last scene stays shown: the place line reads the reading text until the first update.
        _shown = null;
        _factor = 0;
        _picture.Source = null;
        _picture.Visibility = Visibility.Collapsed;
        _reading = true;

        // A new beginning replaces whatever the walk still had to do.
        _pendingUpdates.Clear();
        _pendingMove = null;
        _objectsUpdatePending = false;
        SceneMapId = sceneMapId;
        var scene = sceneMapId;
        var shown = _objectsShown();
        _lastObjectsValue = shown;
        QueueUpdate((walk, token) => walk.Begin(scene, eye, forward, shown, token), false);
        RefreshTexts();
    }

    /// <summary>The same walk for another scene: its pose there (the picture is kept).</summary>
    /// <param name="sceneMapId">The map whose scene is now shown.</param>
    internal void Rescene(int sceneMapId)
    {
        if (_disposed || _walk is null)
        {
            return;
        }

        SceneMapId = sceneMapId;
        var scene = sceneMapId;
        QueueUpdate((walk, token) => walk.Rescene(scene, token), false);
    }

    /// <summary>Cancels a running update, forgets the walk and what it queued, and hides the picture.</summary>
    internal void Clear()
    {
        _cancellation?.Cancel();
        if (!_busy)
        {
            // A running update disposes its own source when it ends.
            _cancellation?.Dispose();
        }

        _cancellation = null;
        _walk = null;
        _pendingUpdates.Clear();
        _pendingMove = null;
        _objectsUpdatePending = false;
        _shown = null;
        _reading = false;
        _factor = 0;
        _picture.Source = null;
        _picture.Visibility = Visibility.Collapsed;
        RefreshTexts();
    }

    /// <summary>Stops reading the Object cards switch and clears the view; once.</summary>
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

    /// <summary>Whether Ctrl or Alt is held, so that a key belongs to an app chord.</summary>
    /// <returns>True when either is down.</returns>
    private static bool ModifiersHeld()
    {
        var control = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control);
        var menu = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu);
        return control.HasFlag(CoreVirtualKeyStates.Down) || menu.HasFlag(CoreVirtualKeyStates.Down);
    }

    /// <summary>Whether Shift is held, so that A, D and the side arrows sidestep.</summary>
    /// <returns>True when Shift is down.</returns>
    private static bool ShiftHeld()
    {
        return InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
    }

    /// <summary>A white text line of the view.</summary>
    /// <param name="automationId">The automation identity.</param>
    /// <param name="fontSize">The font size.</param>
    /// <returns>The text block.</returns>
    private static TextBlock WhiteText(string automationId, double fontSize)
    {
        var text = new TextBlock
        {
            Foreground = new SolidColorBrush(Colors.White),
            FontSize = fontSize,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(text, automationId);
        return text;
    }

    /// <summary>The resource keys of a move's label and tooltip.</summary>
    /// <param name="action">The move.</param>
    /// <returns>The two keys.</returns>
    private static (string Label, string Tip) MoveKeys(TravelsWalkAction action)
    {
        return action switch
        {
            TravelsWalkAction.Forward => ("ClassicMapFaithful_Forward", "ClassicMapFaithful_ForwardTip"),
            TravelsWalkAction.Back => ("ClassicMapFaithful_Back", "ClassicMapFaithful_BackTip"),
            TravelsWalkAction.TurnLeft => ("ClassicMapFaithful_TurnLeft", "ClassicMapFaithful_TurnLeftTip"),
            TravelsWalkAction.TurnRight => ("ClassicMapFaithful_TurnRight", "ClassicMapFaithful_TurnRightTip"),
            TravelsWalkAction.SidestepLeft => ("ClassicMapFaithful_SidestepLeft", "ClassicMapFaithful_SidestepLeftTip"),
            _ => ("ClassicMapFaithful_SidestepRight", "ClassicMapFaithful_SidestepRightTip")
        };
    }

    /// <summary>The resource key of a refusal's reason.</summary>
    /// <param name="refusal">The refusal, not None.</param>
    /// <returns>The key.</returns>
    private static string ReasonKey(TravelsWalkRefusal refusal)
    {
        return refusal switch
        {
            TravelsWalkRefusal.Rock => "ClassicMapFaithful_Rock",
            TravelsWalkRefusal.Person => "ClassicMapFaithful_Person",
            TravelsWalkRefusal.Monster => "ClassicMapFaithful_Monster",
            TravelsWalkRefusal.NoMapBeyond => "ClassicMapFaithful_NoMap",
            _ => "ClassicMapFaithful_NoCell"
        };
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

    private void ViewLoaded(object sender, RoutedEventArgs args)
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

        // The language may have changed while the view was not loaded.
        RefreshTexts();

        // A picture that arrived while the view was not loaded was sized without its area or display scale.
        if (_shown?.Rgba is { } rgba)
        {
            ShowPicture(rgba, true);
        }
    }

    private void ViewUnloaded(object sender, RoutedEventArgs args)
    {
        if (IsLoaded)
        {
            // Back in the tree before this event arrived (the host's cover is handed over again in one pass): the
            // poll and the language listener keep running.
            return;
        }

        _timer.Stop();
        if (!_listening)
        {
            return;
        }

        _listening = false;
        Strings.Display.Changed -= DisplayLanguageChanged;
    }

    /// <summary>Redraws the shown picture when the area gives another whole scale.</summary>
    /// <param name="sender">The area.</param>
    /// <param name="args">Unused.</param>
    private void AreaSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_shown?.Rgba is { } rgba)
        {
            ShowPicture(rgba, false);
        }
    }

    /// <summary>A tap on the picture gives the view keyboard focus, so the keys move the walk.</summary>
    /// <param name="sender">The area.</param>
    /// <param name="args">Unused.</param>
    private void AreaTapped(object sender, TappedRoutedEventArgs args)
    {
        _ = Focus(FocusState.Pointer);
    }

    /// <summary>A move button: one move a click.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="args">Unused.</param>
    private void MoveClicked(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: TravelsWalkAction action })
        {
            Move(action);
        }
    }

    /// <summary>
    ///     A key of the walk (<see cref="TravelsWalkKeys" />) moves it once a press, unless a text box has focus or Ctrl
    ///     or Alt is held.
    /// </summary>
    /// <param name="sender">The view.</param>
    /// <param name="args">The key.</param>
    private void ViewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.OriginalSource is TextBox || ModifiersHeld())
        {
            return;
        }

        if (TravelsWalkKeys.ActionFor(args.Key.ToString(), ShiftHeld()) is not { } action)
        {
            return;
        }

        args.Handled = true;

        // A held key does not repeat, as in the games: a KeyDown of a key already down moves nothing.
        if (args.KeyStatus.WasKeyDown)
        {
            return;
        }

        Move(action);
    }

    /// <summary>
    ///     Reads the Object cards switch while the view is shown and queues a picture of the other objects state when it
    ///     changed (a walk begun again reads the switch itself).
    /// </summary>
    /// <param name="sender">The timer.</param>
    /// <param name="args">Unused.</param>
    private void TimerTick(object? sender, object args)
    {
        if (_disposed || _walk is null || _objectsUpdatePending || Visibility != Visibility.Visible)
        {
            return;
        }

        var shown = _objectsShown();
        if (shown == _lastObjectsValue)
        {
            return;
        }

        _objectsUpdatePending = true;
        var scene = SceneMapId;
        QueueUpdate((walk, token) => walk.ShowObjects(shown, scene, token), true);
    }

    /// <summary>Queues a move of the walk; nothing before the walk has a state.</summary>
    /// <param name="action">The move.</param>
    private void Move(TravelsWalkAction action)
    {
        if (_disposed || _walk is null || _shown?.State is null)
        {
            return;
        }

        var scene = SceneMapId;
        QueueMove((walk, token) => walk.Step(action, scene, token));
    }

    /// <summary>Queues an update that is never dropped, and runs it when nothing runs.</summary>
    /// <param name="run">The work, which reads only what it captured.</param>
    /// <param name="showsObjects">Whether it is a ShowObjects update.</param>
    private void QueueUpdate(Func<TravelsFaithfulWalk, CancellationToken, TravelsFaithfulUpdate> run,
        bool showsObjects)
    {
        _pendingUpdates.Enqueue(new WalkWork(run, showsObjects));
        RunNext();
    }

    /// <summary>Puts a move in the one move slot, replacing a waiting one, and runs it when nothing runs.</summary>
    /// <param name="run">The work, which reads only what it captured.</param>
    private void QueueMove(Func<TravelsFaithfulWalk, CancellationToken, TravelsFaithfulUpdate> run)
    {
        _pendingMove = new WalkWork(run, false);
        RunNext();
    }

    /// <summary>Starts the next work unless one runs: the first queued update, else the waiting move.</summary>
    private void RunNext()
    {
        if (_busy || _disposed || _walk is not { } walk || _cancellation is not { } cancellation)
        {
            return;
        }

        WalkWork? next;
        if (_pendingUpdates.Count > 0)
        {
            next = _pendingUpdates.Dequeue();
        }
        else
        {
            next = _pendingMove;
            _pendingMove = null;
        }

        if (next is { } work)
        {
            _ = RunAsync(walk, cancellation, work);
        }
    }

    /// <summary>
    ///     Runs one work item on the thread pool and presents its update if its walk and its cancellation source are
    ///     still the view's (a Begin since then drops it); a failure that is no refusal is logged. Then the next work
    ///     runs.
    /// </summary>
    /// <param name="walk">The walk.</param>
    /// <param name="cancellation">The walk's cancellation source.</param>
    /// <param name="work">The work.</param>
    /// <returns>The run; it faults only when memory runs out.</returns>
    private async Task RunAsync(TravelsFaithfulWalk walk, CancellationTokenSource cancellation, WalkWork work)
    {
        _busy = true;
        var token = cancellation.Token;
        try
        {
            var update = await Task.Run(() => work.Run(walk, token), token);
            if (!_disposed && ReferenceEquals(walk, _walk) && ReferenceEquals(cancellation, _cancellation))
            {
                Present(update);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The walk was replaced or cleared: nothing is presented for it.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // The walk returns its refusals as updates; what reaches here is a defect, logged, the picture kept.
            Logger.Instance.Warn("[Maps] The Original Art walk could not be drawn: {0}", failure.Message);
        }
        finally
        {
            _busy = false;
            if (work.ShowsObjects)
            {
                _objectsUpdatePending = false;
            }

            if (!ReferenceEquals(cancellation, _cancellation))
            {
                cancellation.Dispose();
            }

            RunNext();
        }
    }

    /// <summary>Shows an update: the picture or none, the lines, then raises <see cref="Presented" />.</summary>
    /// <param name="update">The update.</param>
    private void Present(TravelsFaithfulUpdate update)
    {
        var previous = _shown?.Rgba;
        _shown = update;
        _reading = false;
        _lastObjectsValue = update.ObjectsShown;
        if (update.Rgba is { } rgba)
        {
            ShowPicture(rgba, !ReferenceEquals(rgba, previous));
        }
        else
        {
            _factor = 0;
            _picture.Source = null;
            _picture.Visibility = Visibility.Collapsed;
        }

        RefreshTexts();
        Presented?.Invoke(this, update);
    }

    /// <summary>
    ///     Shows a picture at the largest whole scale that fits the area's width and height in device pixels
    ///     (<see cref="TravelsScreenPlaces.Fit" />), sized so that its pixels map one to one onto the screen's; with
    ///     <paramref name="force" /> false, only when that scale changed.
    /// </summary>
    /// <param name="rgba">The 176 x 156 RGBA pixels.</param>
    /// <param name="force">Whether to draw even at the same scale (a new picture).</param>
    private void ShowPicture(byte[] rgba, bool force)
    {
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var factor = TravelsScreenPlaces.Fit(_area.ActualWidth, _area.ActualHeight, scale);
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
    ///     Fills the names, the buttons, the lines and the about text in the display language, and raises the place
    ///     line's live region when its text changed.
    /// </summary>
    private void RefreshTexts()
    {
        if (_disposed)
        {
            return;
        }

        var viewName = Strings.Get("ClassicMapFaithful_ViewName");
        AutomationProperties.SetName(this, viewName);
        AutomationProperties.SetName(_moves, Strings.Get("ClassicMapFaithful_Moves"));
        foreach (var button in _buttons)
        {
            if (button.Tag is not TravelsWalkAction action)
            {
                continue;
            }

            var (labelKey, tipKey) = MoveKeys(action);
            var label = Strings.Get(labelKey);
            var tip = Strings.Get(tipKey);
            button.Content = label;
            AutomationProperties.SetName(button, label);
            ToolTipService.SetToolTip(button, tip);
            AutomationProperties.SetHelpText(button, tip);
        }

        _about.Text = Strings.Get("ClassicMapFaithful_About");
        AutomationProperties.SetHelpText(_picture, Strings.Get("ClassicMapFaithful_PictureHelp"));
        var objectsKey = "ClassicMapFaithful_ObjectsPass";
        if (_shown?.ObjectsShown ?? _lastObjectsValue)
        {
            objectsKey = "ClassicMapFaithful_ObjectsBlock";
        }

        _objects.Text = Strings.Get(objectsKey);
        var note = NoteText();
        _note.Text = note;
        _note.Visibility = Visibility.Collapsed;
        if (note.Length > 0)
        {
            _note.Visibility = Visibility.Visible;
        }

        var line = string.Empty;
        if (_shown?.State is { } state)
        {
            line = LineText(state.Place);
        }
        else if (_reading)
        {
            line = Strings.Get("ClassicMapGameScreen_Reading");
        }

        var pictureName = viewName;
        if (line.Length > 0)
        {
            pictureName = line;
        }

        AutomationProperties.SetName(_picture, pictureName);
        if (string.Equals(_line.Text, line, StringComparison.Ordinal))
        {
            return;
        }

        _line.Text = line;
        // A TextBlock's text change raises no live region event by itself.
        var peer = FrameworkElementAutomationPeer.FromElement(_line) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(_line);
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    ///     The note under the lines: the picture's or the walk's refusal, else the last move's refusal, else the warp,
    ///     else the start at the scene's start (no place near the 3D eye), else the start at the nearest place a player
    ///     can stand (the eye stood where a player cannot); empty otherwise.
    /// </summary>
    /// <returns>The text.</returns>
    private string NoteText()
    {
        if (_shown is not { } update)
        {
            return string.Empty;
        }

        if (update.Refusal is { Length: > 0 } refusal)
        {
            return refusal;
        }

        if (update.Step is { } step && step.Refusal != TravelsWalkRefusal.None)
        {
            return Strings.GetFormat("ClassicMapFaithful_Refused", Strings.Get(ReasonKey(step.Refusal)));
        }

        if (update.Step is { Warped: true })
        {
            return Strings.Get("ClassicMapFaithful_Warped");
        }

        if (update.StartedAtSceneStart)
        {
            return Strings.Get("ClassicMapFaithful_SceneStart");
        }

        if (update.StartedAtNearest)
        {
            return Strings.Get("ClassicMapFaithful_Nearest");
        }

        return string.Empty;
    }

    /// <summary>Reads the texts again in the new display language (raised on the UI thread).</summary>
    /// <param name="sender">The display language service.</param>
    /// <param name="args">Unused.</param>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        RefreshTexts();
    }

    /// <summary>One work item of the walk: what runs on the thread pool, and whether it is a ShowObjects update.</summary>
    /// <param name="Run">The work, which reads only what it captured on the UI thread.</param>
    /// <param name="ShowsObjects">Whether it is a ShowObjects update.</param>
    private sealed record WalkWork(
        Func<TravelsFaithfulWalk, CancellationToken, TravelsFaithfulUpdate> Run,
        bool ShowsObjects);
}
