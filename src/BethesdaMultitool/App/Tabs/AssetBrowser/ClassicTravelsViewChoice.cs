using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     The view switches Explore &gt; Maps shows in the side panel's Settings for a Stormhold or Dawnstar map in 3D
///     (<see cref="ClassicWorldMapPane" />): the "Game's frame" switch: the 3D picture framed in the game's 176 x 156
///     view shape with black bars, or filling the view; the "Fog" switch: the fade to black with distance, or the
///     pictures unshaded; and the "Game lens" switch: the 3D view drawn through the game's own depth scale, which
///     reopens the install (the scale is fixed when a scene loads). All three are hidden while Original Art covers the
///     3D view (<see cref="SetCovered" />), which the host's view selector offers since design d20's P5 (2026-12-09;
///     before, a "View" radio choice here chose between Original Art and 3D).
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicGameScreenPanel" /> is: three toggle switches whose accessible
///     names and help texts are set in code, read again when the display language changes. Toggling calls the pane;
///     <see cref="SetFramed" />, <see cref="SetFogged" /> and <see cref="SetLens" /> show a state without calling it.
///     Use on the UI thread.
/// </remarks>
internal sealed partial class ClassicTravelsViewChoice : UserControl, IDisposable
{
    private readonly ToggleSwitch _frame;
    private readonly Action<bool> _framedChosen;
    private readonly ToggleSwitch _fog;

    /// <summary>What the Fog switch reports to; null until the pane sets it (<see cref="SetFogChosen" />).</summary>
    private Action<bool>? _fogChosen;

    private readonly ToggleSwitch _lens;

    /// <summary>What the Game lens switch reports to; null until the pane sets it (<see cref="SetLensChosen" />).</summary>
    private Action<bool>? _lensChosen;
    private bool _disposed;

    /// <summary>Whether the choice listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>True while the choice is set in code, so that no choice is reported.</summary>
    private bool _updating;

    /// <summary>Builds the Game's frame switch, the Fog switch (on) and the Game lens switch (off), all shown.</summary>
    /// <param name="framed">Whether the Game's frame switch is on at first.</param>
    /// <param name="framedChosen">Called on the UI thread with the switch's new state when the user toggles it.</param>
    internal ClassicTravelsViewChoice(bool framed, Action<bool> framedChosen)
    {
        ArgumentNullException.ThrowIfNull(framedChosen);
        _framedChosen = framedChosen;
        _frame = new ToggleSwitch { IsOn = framed };
        AutomationProperties.SetAutomationId(_frame, "Explore.Maps.View.Frame");
        _fog = new ToggleSwitch { IsOn = true };
        AutomationProperties.SetAutomationId(_fog, "Explore.Maps.View.Fog");
        _lens = new ToggleSwitch { IsOn = false };
        AutomationProperties.SetAutomationId(_lens, "Explore.Maps.View.Lens");
        _frame.Toggled += FrameToggled;
        _fog.Toggled += FogToggled;
        _lens.Toggled += LensToggled;
        var body = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        body.Children.Add(_frame);
        body.Children.Add(_fog);
        body.Children.Add(_lens);
        Content = body;
        Loaded += ChoiceLoaded;
        Unloaded += ChoiceUnloaded;
        RefreshTexts();
    }

    /// <summary>
    ///     Hides the three switches while Original Art covers the 3D view (the host's cover flag), whose cover lies over
    ///     the whole view area, the game's frame bars included, and shows them otherwise; it reports nothing.
    /// </summary>
    /// <param name="covered">Whether Original Art shows.</param>
    internal void SetCovered(bool covered)
    {
        var shown = covered ? Visibility.Collapsed : Visibility.Visible;
        _frame.Visibility = shown;
        _fog.Visibility = shown;
        _lens.Visibility = shown;
    }

    /// <summary>Shows the Game's frame switch's state without reporting it.</summary>
    /// <param name="framed">Whether the switch is on.</param>
    internal void SetFramed(bool framed)
    {
        _updating = true;
        try
        {
            _frame.IsOn = framed;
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
            _fog.IsOn = fogged;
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
    ///     Shows the Game lens switch's state without reporting it; while it is on, the Fog and Game's frame switches
    ///     cannot be changed (the pane has turned both on: the game's depth scale draws through the fog in the game's
    ///     view shape).
    /// </summary>
    /// <param name="lens">Whether the switch is on.</param>
    internal void SetLens(bool lens)
    {
        _updating = true;
        try
        {
            _lens.IsOn = lens;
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

    /// <summary>Returns keyboard focus to the switch unless the user acted elsewhere during the reopen.</summary>
    internal sealed class LensFocusRequest : IDisposable
    {
        private readonly ToggleSwitch _target;
        private readonly UIElement _root;
        private readonly KeyEventHandler _keyDown;
        private readonly PointerEventHandler _pointerPressed;
        private readonly FocusReturnRule _rule;
        private bool _interrupted;
        private bool _disposed;

        internal LensFocusRequest(ToggleSwitch target, UIElement root, FocusReturnRule rule)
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
        _frame.Toggled -= FrameToggled;
        _fog.Toggled -= FogToggled;
        _lens.Toggled -= LensToggled;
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

    /// <summary>Reports the user's toggle of the Game's frame switch to the pane.</summary>
    /// <param name="sender">The switch.</param>
    /// <param name="args">Unused.</param>
    private void FrameToggled(object sender, RoutedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        _framedChosen(_frame.IsOn);
    }

    /// <summary>Reports the user's toggle of the Fog switch to the pane.</summary>
    /// <param name="sender">The switch.</param>
    /// <param name="args">Unused.</param>
    private void FogToggled(object sender, RoutedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        _fogChosen?.Invoke(_fog.IsOn);
    }

    /// <summary>Reports the user's toggle of the Game lens switch to the pane.</summary>
    /// <param name="sender">The switch.</param>
    /// <param name="args">Unused.</param>
    private void LensToggled(object sender, RoutedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        _lensChosen?.Invoke(_lens.IsOn);
    }

    /// <summary>Fills the switches' headers and accessible texts in the display language.</summary>
    private void RefreshTexts()
    {
        if (_disposed)
        {
            return;
        }

        var frame = Strings.Get("ClassicMapFrame_Toggle");
        _frame.Header = frame;
        AutomationProperties.SetName(_frame, frame);
        AutomationProperties.SetHelpText(_frame, Strings.Get("ClassicMapFrame_Help"));
        var fog = Strings.Get("ClassicMapFog_Toggle");
        _fog.Header = fog;
        AutomationProperties.SetName(_fog, fog);
        var fogHelp = Strings.Get("ClassicMapFog_Help");
        AutomationProperties.SetHelpText(_fog, fogHelp);
        ToolTipService.SetToolTip(_fog, fogHelp);
        var lens = Strings.Get("ClassicMapLens_Toggle");
        _lens.Header = lens;
        AutomationProperties.SetName(_lens, lens);
        var lensHelp = Strings.Get("ClassicMapLens_Help");
        AutomationProperties.SetHelpText(_lens, lensHelp);
        ToolTipService.SetToolTip(_lens, lensHelp);
    }

    /// <summary>Reads the texts again in the new display language (raised on the UI thread).</summary>
    /// <param name="sender">The display language service.</param>
    /// <param name="args">Unused.</param>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        RefreshTexts();
    }
}
