using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.WinUI.Workspaces;

namespace BethesdaMultitool;

/// <summary>
///     The Settings Explore &gt; Maps shows in the side panel for a Stormhold or Dawnstar map in 3D
///     (<see cref="ClassicWorldMapPane" />), laid out as Shared's design BML1 lays it out: a "Camera and display" group
///     with the "Game's frame" check (the 3D picture framed in the game's 176 x 156 view shape with black bars, or
///     filling the view), the "Game lens" check (the 3D view drawn through the game's own depth scale, which reopens
///     the install: the scale is fixed when a scene loads) and the "Fog" check (the fade to black with distance, or the
///     pictures unshaded); a "Game screen" group holding the pane's game screen panel; and, while Original Art covers
///     the 3D view (<see cref="SetCovered" />), an "Original Art" group naming the walk's keys in their place.
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicGameScreenPanel" /> is: three check boxes whose accessible
///     names and help texts are set in code, read again when the display language changes (Shared's
///     <see cref="PanelSection" /> takes its heading once, so the groups are composed again then). Checking calls the
///     pane; <see cref="SetFramed" />, <see cref="SetFogged" /> and <see cref="SetLens" /> show a state without calling
///     it. The game screen group leaves the tree while Original Art shows, so the panel stops reading the 3D eye. Use on
///     the UI thread.
/// </remarks>
internal sealed partial class ClassicTravelsViewChoice : UserControl, IDisposable
{
    private readonly CheckBox _frame;
    private readonly Action<bool> _framedChosen;
    private readonly CheckBox _fog;

    /// <summary>What the Fog switch reports to; null until the pane sets it (<see cref="SetFogChosen" />).</summary>
    private Action<bool>? _fogChosen;

    private readonly CheckBox _lens;

    /// <summary>The groups in their order; one at a time while Original Art shows.</summary>
    private readonly StackPanel _groups = new();

    /// <summary>The "Camera and display" group; composed again when the display language changes.</summary>
    private PanelSection? _camera;

    /// <summary>The "Game screen" group, or null before the pane hands its panel (<see cref="SetGameScreen" />).</summary>
    private PanelSection? _screen;

    /// <summary>The pane's game screen panel, or null.</summary>
    private UIElement? _gameScreen;

    /// <summary>The "Original Art" group naming the walk's keys.</summary>
    private PanelSection? _keys;

    /// <summary>Whether Original Art covers the 3D view.</summary>
    private bool _covered;

    /// <summary>The "Camera and display" heading the groups were composed with, so a load composes only after a change.</summary>
    private string? _composedIn;

    /// <summary>What the Game lens switch reports to; null until the pane sets it (<see cref="SetLensChosen" />).</summary>
    private Action<bool>? _lensChosen;
    private bool _disposed;

    /// <summary>Whether the choice listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>True while the choice is set in code, so that no choice is reported.</summary>
    private bool _updating;

    /// <summary>Builds the Game's frame check, the Game lens check (off) and the Fog check (on), in that order.</summary>
    /// <param name="framed">Whether the Game's frame check is on at first.</param>
    /// <param name="framedChosen">Called on the UI thread with the check's new state when the user changes it.</param>
    internal ClassicTravelsViewChoice(bool framed, Action<bool> framedChosen)
    {
        ArgumentNullException.ThrowIfNull(framedChosen);
        _framedChosen = framedChosen;
        _frame = PanelRow.Check(Strings.Get("ClassicMapFrame_Toggle"), framed);
        AutomationProperties.SetAutomationId(_frame, "Explore.Maps.View.Frame");
        _fog = PanelRow.Check(Strings.Get("ClassicMapFog_Toggle"), true);
        AutomationProperties.SetAutomationId(_fog, "Explore.Maps.View.Fog");
        _lens = PanelRow.Check(Strings.Get("ClassicMapLens_Toggle"), false);
        AutomationProperties.SetAutomationId(_lens, "Explore.Maps.View.Lens");
        _frame.Checked += FrameToggled;
        _frame.Unchecked += FrameToggled;
        _fog.Checked += FogToggled;
        _fog.Unchecked += FogToggled;
        _lens.Checked += LensToggled;
        _lens.Unchecked += LensToggled;
        Content = _groups;
        Loaded += ChoiceLoaded;
        Unloaded += ChoiceUnloaded;
        RefreshTexts();
        Compose();
    }

    /// <summary>
    ///     Shows the "Original Art" group alone while Original Art covers the 3D view (the host's cover flag), whose
    ///     cover lies over the whole view area, the game's frame bars included, and the "Camera and display" and "Game
    ///     screen" groups otherwise; it reports nothing.
    /// </summary>
    /// <param name="covered">Whether Original Art shows.</param>
    internal void SetCovered(bool covered)
    {
        // The pane reports every settled cover, often unchanged: regrouping then would unload the game screen panel
        // (its timer and language hook stop, its picture is drawn again) and could move focus. Compose already
        // grouped for the current state.
        if (_covered == covered)
        {
            return;
        }

        _covered = covered;
        ShowGroups();
    }

    /// <summary>
    ///     Places the pane's game screen panel in the "Game screen" group under the checks; the group leaves the tree
    ///     while Original Art shows.
    /// </summary>
    /// <param name="panel">The panel; one for every entry.</param>
    internal void SetGameScreen(UIElement panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (ReferenceEquals(_gameScreen, panel))
        {
            return;
        }

        Detach(_gameScreen);
        _gameScreen = panel;
        Compose();
    }

    /// <summary>Shows the Game's frame switch's state without reporting it.</summary>
    /// <param name="framed">Whether the switch is on.</param>
    internal void SetFramed(bool framed)
    {
        _updating = true;
        try
        {
            _frame.IsChecked = framed;
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>Sets what the Fog switch reports to (the pane); without it a toggle reports nothing.</summary>
    /// <param name="fogChosen">Called on the UI thread with the switch's new state when the user toggles it.</param>
    internal void SetFogChosen(Action<bool> fogChosen)
    {
        ArgumentNullException.ThrowIfNull(fogChosen);
        _fogChosen = fogChosen;
    }

    /// <summary>Shows the Fog switch's state without reporting it.</summary>
    /// <param name="fogged">Whether the switch is on.</param>
    internal void SetFogged(bool fogged)
    {
        _updating = true;
        try
        {
            _fog.IsChecked = fogged;
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>Sets what the Game lens switch reports to (the pane); without it a toggle reports nothing.</summary>
    /// <param name="lensChosen">Called on the UI thread with the switch's new state when the user toggles it.</param>
    internal void SetLensChosen(Action<bool> lensChosen)
    {
        ArgumentNullException.ThrowIfNull(lensChosen);
        _lensChosen = lensChosen;
    }

    /// <summary>
    ///     Shows the Game lens check's state without reporting it; while it is on, the Fog and Game's frame checks
    ///     cannot be changed (the pane has turned both on: the game's depth scale draws through the fog in the game's
    ///     view shape).
    /// </summary>
    /// <param name="lens">Whether the check is on.</param>
    internal void SetLens(bool lens)
    {
        _updating = true;
        try
        {
            _lens.IsChecked = lens;
            _fog.IsEnabled = !lens;
            _frame.IsEnabled = !lens;
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>Captures focus within either Settings slot before the source clear detaches its content.</summary>
    /// <param name="consumerSettings">The pane's Travels settings.</param>
    /// <param name="sceneSettings">The presenter's settings, including its camera mode box.</param>
    /// <returns>The request, when focus belongs to the content being detached.</returns>
    internal LensFocusRequest? ObserveLensFocus(FrameworkElement? consumerSettings, FrameworkElement? sceneSettings)
    {
        if (_disposed || !_lens.IsLoaded || _lens.XamlRoot?.Content is not UIElement root)
        {
            return null;
        }

        var focused = FocusManager.GetFocusedElement(root.XamlRoot) as UIElement;
        var rule = FocusReturnRule.TryBegin<UIElement>(focused, _lens, consumerSettings, sceneSettings,
            static element => VisualTreeHelper.GetParent(element) as UIElement);
        if (Logger.Instance.Level >= LogLevel.Debug)
        {
            Logger.Instance.Debug("[Maps] Lens focus before close: type={0}, name={1}, automationId={2}, returnRequested={3}.",
                focused?.GetType().Name ?? "<none>", (focused as FrameworkElement)?.Name ?? "",
                focused is null ? "" : AutomationProperties.GetAutomationId(focused), rule is not null);
        }

        return rule is null ? null : new LensFocusRequest(_lens, root, rule);
    }

    /// <summary>Returns keyboard focus to the check unless the user acted elsewhere during the reopen.</summary>
    internal sealed class LensFocusRequest : IDisposable
    {
        private readonly Control _target;
        private readonly UIElement _root;
        private readonly KeyEventHandler _keyDown;
        private readonly PointerEventHandler _pointerPressed;
        private readonly FocusReturnRule _rule;
        private bool _interrupted;
        private bool _disposed;

        internal LensFocusRequest(Control target, UIElement root, FocusReturnRule rule)
        {
            _target = target;
            _root = root;
            _rule = rule;
            _keyDown = (_, _) => _interrupted = true;
            _pointerPressed = (_, _) => _interrupted = true;
            _root.AddHandler(UIElement.PreviewKeyDownEvent, _keyDown, true);
            _root.AddHandler(UIElement.PointerPressedEvent, _pointerPressed, true);
        }

        // The requested selection can outlive its catalog load; the reopen observes both before releasing the handlers.
        internal Task? Opening { get; set; }
        internal Task? Selection { get; set; }

        internal void CaptureFallback()
        {
            _rule.CaptureFallback(FocusManager.GetFocusedElement(_root.XamlRoot),
                () => FocusManager.FindFirstFocusableElement(_root));
        }

        internal async Task RestoreAsync(Func<bool> isCurrent)
        {
            if (!MayRestore(isCurrent) || TryFocus())
            {
                return;
            }

            // Entry selection can finish before the reattached Settings switch receives its first layout.
            var layout = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (_root.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => layout.SetResult()))
            {
                await layout.Task;
                if (MayRestore(isCurrent))
                {
                    _ = TryFocus();
                }
            }
        }

        private bool MayRestore(Func<bool> isCurrent)
        {
            return _root.XamlRoot is { } xamlRoot &&
                   _rule.MayRestore(FocusManager.GetFocusedElement(xamlRoot), _disposed, _interrupted, isCurrent());
        }

        private bool TryFocus()
        {
            return _target.IsLoaded && _target.IsEnabled && IsVisibleInRoot() && _target.Focus(FocusState.Programmatic);
        }

        private bool IsVisibleInRoot()
        {
            for (DependencyObject? node = _target; node is UIElement { Visibility: Visibility.Visible } element;
                 node = VisualTreeHelper.GetParent(element))
            {
                if (ReferenceEquals(element, _root))
                {
                    return true;
                }
            }

            return false;
        }

        public void Dispose()
        {
            _disposed = true;
            _root.RemoveHandler(UIElement.PreviewKeyDownEvent, _keyDown);
            _root.RemoveHandler(UIElement.PointerPressedEvent, _pointerPressed);
        }
    }

    /// <summary>Stops reporting choices and listening for language changes; once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _frame.Checked -= FrameToggled;
        _frame.Unchecked -= FrameToggled;
        _fog.Checked -= FogToggled;
        _fog.Unchecked -= FogToggled;
        _lens.Checked -= LensToggled;
        _lens.Unchecked -= LensToggled;
        if (_listening)
        {
            _listening = false;
            Strings.Display.Changed -= DisplayLanguageChanged;
        }
    }

    private void ChoiceLoaded(object sender, RoutedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        if (!_listening)
        {
            _listening = true;
            Strings.Display.Changed += DisplayLanguageChanged;
        }

        // The language may have changed while the choice was not shown.
        RefreshTexts();
        if (!string.Equals(_composedIn, Strings.Get("ClassicMapView_CameraGroup"), StringComparison.Ordinal))
        {
            Compose();
        }
    }

    private void ChoiceUnloaded(object sender, RoutedEventArgs args)
    {
        if (!_listening)
        {
            return;
        }

        _listening = false;
        Strings.Display.Changed -= DisplayLanguageChanged;
    }

    /// <summary>Reports the user's change of the Game's frame check to the pane.</summary>
    /// <param name="sender">The check.</param>
    /// <param name="args">Unused.</param>
    private void FrameToggled(object sender, RoutedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        _framedChosen(_frame.IsChecked == true);
    }

    /// <summary>Reports the user's change of the Fog check to the pane.</summary>
    /// <param name="sender">The check.</param>
    /// <param name="args">Unused.</param>
    private void FogToggled(object sender, RoutedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        _fogChosen?.Invoke(_fog.IsChecked == true);
    }

    /// <summary>Reports the user's change of the Game lens check to the pane.</summary>
    /// <param name="sender">The check.</param>
    /// <param name="args">Unused.</param>
    private void LensToggled(object sender, RoutedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        _lensChosen?.Invoke(_lens.IsChecked == true);
    }

    /// <summary>Fills the checks' names and accessible texts in the display language.</summary>
    private void RefreshTexts()
    {
        if (_disposed)
        {
            return;
        }

        var frame = Strings.Get("ClassicMapFrame_Toggle");
        SetCheckText(_frame, frame);
        AutomationProperties.SetName(_frame, frame);
        AutomationProperties.SetHelpText(_frame, Strings.Get("ClassicMapFrame_Help"));
        var fog = Strings.Get("ClassicMapFog_Toggle");
        SetCheckText(_fog, fog);
        AutomationProperties.SetName(_fog, fog);
        var fogHelp = Strings.Get("ClassicMapFog_Help");
        AutomationProperties.SetHelpText(_fog, fogHelp);
        ToolTipService.SetToolTip(_fog, fogHelp);
        var lens = Strings.Get("ClassicMapLens_Toggle");
        SetCheckText(_lens, lens);
        AutomationProperties.SetName(_lens, lens);
        var lensHelp = Strings.Get("ClassicMapLens_Help");
        AutomationProperties.SetHelpText(_lens, lensHelp);
        ToolTipService.SetToolTip(_lens, lensHelp);
    }

    /// <summary>Sets the visible name of a check made by <see cref="PanelRow.Check" /> (a wrapping text block).</summary>
    private static void SetCheckText(CheckBox check, string text)
    {
        if (check.Content is TextBlock name)
        {
            name.Text = text;
        }
        else
        {
            check.Content = text;
        }
    }

    /// <summary>
    ///     Builds the three groups again in the display language, moving the checks and the game screen panel into
    ///     the new ones (a <see cref="PanelSection" />'s heading is fixed when it is made), then shows the right ones.
    /// </summary>
    private void Compose()
    {
        Detach(_frame);
        Detach(_lens);
        Detach(_fog);
        Detach(_gameScreen);
        _groups.Children.Clear();
        _composedIn = Strings.Get("ClassicMapView_CameraGroup");
        _camera = new PanelSection(_composedIn, _frame, _lens, _fog);
        _screen = _gameScreen is { } screen
            ? new PanelSection(Strings.Get("ClassicMapGameScreen_Header"), screen)
            : null;
        _keys = new PanelSection(Strings.Get("ClassicMapFaithful_Faithful"), PanelRow.Facts(
            (Strings.Get("ClassicMapFaithful_KeyStep"), Strings.Get("ClassicMapFaithful_KeyStepKeys")),
            (Strings.Get("ClassicMapFaithful_KeyTurn"), Strings.Get("ClassicMapFaithful_KeyTurnKeys")),
            (Strings.Get("ClassicMapFaithful_KeySidestep"), Strings.Get("ClassicMapFaithful_KeySidestepKeys"))));
        ShowGroups();
    }

    /// <summary>
    ///     Puts the "Original Art" group alone in the tree while Original Art shows, else the "Camera and display" group
    ///     and the "Game screen" group under it; a group out of the tree is unloaded, so the game screen panel stops
    ///     reading the 3D eye under the cover.
    /// </summary>
    private void ShowGroups()
    {
        if (_camera is null || _keys is null)
        {
            return;
        }

        _groups.Children.Clear();
        if (_covered)
        {
            _groups.Children.Add(_keys);
            return;
        }

        _groups.Children.Add(_camera);
        if (_screen is { } screen)
        {
            _groups.Children.Add(screen);
        }
    }

    /// <summary>Takes a control out of the group it was placed in, so that a new group can hold it.</summary>
    private static void Detach(UIElement? element)
    {
        if (element is FrameworkElement { Parent: Panel parent })
        {
            parent.Children.Remove(element);
        }
    }

    /// <summary>Reads the texts again in the new display language (raised on the UI thread).</summary>
    /// <param name="sender">The display language service.</param>
    /// <param name="args">Unused.</param>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        RefreshTexts();
        Compose();
    }
}
