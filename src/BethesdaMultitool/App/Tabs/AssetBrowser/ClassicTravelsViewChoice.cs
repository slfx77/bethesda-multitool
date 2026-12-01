using BethesdaMultitool.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The "View" choice Explore &gt; Maps shows in the side panel's Settings for a Stormhold or Dawnstar map in 3D
///     (<see cref="ClassicWorldMapPane" />): Faithful (shown as Original Art since 2026-11-30), the game's screen as
///     its written rules draw it, walked by the
///     games' own steps (<see cref="ClassicFaithfulWalkView" />), or 3D, this app's derived 3D view; and under it,
///     while 3D is selected, the "Game's frame" switch: the 3D picture framed in the game's 176 x 156 view shape with
///     black bars, or filling the view; the "Fog" switch: the fade to black with distance, or the pictures
///     unshaded; and the "Game lens" switch: the 3D view drawn through the game's own depth scale, which reopens the
///     install (the scale is fixed when a scene loads).
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicGameScreenPanel" /> is: a heading with its level, two radio
///     buttons and two toggle switches whose accessible names and help texts are set in code, read again when the
///     display language changes. Choosing or toggling calls the pane; <see cref="SetFaithful" />,
///     <see cref="SetFramed" /> and <see cref="SetFogged" /> show a state without calling it. Use on the UI thread.
/// </remarks>
internal sealed partial class ClassicTravelsViewChoice : UserControl, IDisposable
{
    /// <summary>The index of Faithful among the options.</summary>
    private const int FaithfulIndex = 0;

    /// <summary>The index of 3D among the options.</summary>
    private const int ThreeDIndex = 1;

    private readonly RadioButtons _choice;
    private readonly Action<bool> _chosen;
    private readonly RadioButton _faithful;
    private readonly ToggleSwitch _frame;
    private readonly Action<bool> _framedChosen;
    private readonly ToggleSwitch _fog;

    /// <summary>What the Fog switch reports to; null until the pane sets it (<see cref="SetFogChosen" />).</summary>
    private Action<bool>? _fogChosen;

    private readonly ToggleSwitch _lens;

    /// <summary>What the Game lens switch reports to; null until the pane sets it (<see cref="SetLensChosen" />).</summary>
    private Action<bool>? _lensChosen;
    private readonly TextBlock _header;
    private readonly RadioButton _threeD;
    private bool _disposed;

    /// <summary>Whether the choice listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>True while the choice is set in code, so that no choice is reported.</summary>
    private bool _updating;

    /// <summary>Builds the heading, the two options, the Game's frame switch and the Fog switch (on).</summary>
    /// <param name="faithful">Whether Faithful is selected at first.</param>
    /// <param name="chosen">Called on the UI thread with true for Faithful, false for 3D, when the user chooses.</param>
    /// <param name="framed">Whether the Game's frame switch is on at first.</param>
    /// <param name="framedChosen">Called on the UI thread with the switch's new state when the user toggles it.</param>
    internal ClassicTravelsViewChoice(bool faithful, Action<bool> chosen, bool framed, Action<bool> framedChosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(framedChosen);
        _chosen = chosen;
        _framedChosen = framedChosen;
        _header = new TextBlock { FontWeight = FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(_header, AutomationHeadingLevel.Level3);
        AutomationProperties.SetAutomationId(_header, "Explore.Maps.View.Heading");
        _faithful = new RadioButton();
        AutomationProperties.SetAutomationId(_faithful, "Explore.Maps.View.Faithful");
        _threeD = new RadioButton();
        AutomationProperties.SetAutomationId(_threeD, "Explore.Maps.View.ThreeD");
        _choice = new RadioButtons { Header = _header };
        _choice.Items.Add(_faithful);
        _choice.Items.Add(_threeD);
        AutomationProperties.SetAutomationId(_choice, "Explore.Maps.View");
        _frame = new ToggleSwitch { IsOn = framed };
        AutomationProperties.SetAutomationId(_frame, "Explore.Maps.View.Frame");
        // Created before SetFaithful, which shows or hides it with the Game's frame switch.
        _fog = new ToggleSwitch { IsOn = true };
        AutomationProperties.SetAutomationId(_fog, "Explore.Maps.View.Fog");
        _lens = new ToggleSwitch { IsOn = false };
        AutomationProperties.SetAutomationId(_lens, "Explore.Maps.View.Lens");
        SetFaithful(faithful);
        _choice.SelectionChanged += ChoiceChanged;
        _frame.Toggled += FrameToggled;
        _fog.Toggled += FogToggled;
        _lens.Toggled += LensToggled;
        var body = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        body.Children.Add(_choice);
        body.Children.Add(_frame);
        body.Children.Add(_fog);
        body.Children.Add(_lens);
        Content = body;
        Loaded += ChoiceLoaded;
        Unloaded += ChoiceUnloaded;
        RefreshTexts();
    }

    /// <summary>Shows a choice without reporting it.</summary>
    /// <param name="faithful">Whether Faithful is selected.</param>
    internal void SetFaithful(bool faithful)
    {
        _updating = true;
        try
        {
            _choice.SelectedIndex = faithful ? FaithfulIndex : ThreeDIndex;
            ShowFrame(faithful);
        }
        finally
        {
            _updating = false;
        }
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

    /// <summary>Stops reporting choices and listening for language changes; once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _choice.SelectionChanged -= ChoiceChanged;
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

    /// <summary>Reports the user's choice to the pane.</summary>
    /// <param name="sender">The radio buttons.</param>
    /// <param name="args">Unused.</param>
    private void ChoiceChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updating || _disposed || _choice.SelectedIndex < 0)
        {
            return;
        }

        var faithful = _choice.SelectedIndex == FaithfulIndex;
        ShowFrame(faithful);
        _chosen(faithful);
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

    /// <summary>
    ///     Shows the Game's frame switch while 3D is selected and hides it with Faithful, whose cover lies over the whole
    ///     view area.
    /// </summary>
    /// <param name="faithful">Whether Faithful is selected.</param>
    private void ShowFrame(bool faithful)
    {
        _frame.Visibility = faithful ? Visibility.Collapsed : Visibility.Visible;
        _fog.Visibility = faithful ? Visibility.Collapsed : Visibility.Visible;
        _lens.Visibility = faithful ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Fills the heading, the options and the accessible texts in the display language.</summary>
    private void RefreshTexts()
    {
        if (_disposed)
        {
            return;
        }

        var header = Strings.Get("ClassicMapFaithful_Choice");
        _header.Text = header;
        AutomationProperties.SetName(_choice, header);
        AutomationProperties.SetHelpText(_choice, Strings.Get("ClassicMapFaithful_ChoiceHelp"));
        var faithful = Strings.Get("ClassicMapFaithful_Faithful");
        _faithful.Content = faithful;
        AutomationProperties.SetName(_faithful, faithful);
        var threeD = Strings.Get("ClassicMapFaithful_ThreeD");
        _threeD.Content = threeD;
        AutomationProperties.SetName(_threeD, threeD);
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
