using BethesdaMultitool.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The "View" choice Explore &gt; Maps shows in the side panel's Settings for a Stormhold or Dawnstar map in 3D
///     (<see cref="ClassicWorldMapPane" />): Faithful, the game's screen as its written rules draw it, walked by the
///     games' own steps (<see cref="ClassicFaithfulWalkView" />), or 3D, this app's derived 3D view.
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicGameScreenPanel" /> is: a heading with its level, two radio
///     buttons whose accessible names and the group's help text are set in code, read again when the display language
///     changes. Choosing calls the pane; <see cref="SetFaithful" /> shows a choice without calling it. Use on the UI
///     thread.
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
    private readonly TextBlock _header;
    private readonly RadioButton _threeD;
    private bool _disposed;

    /// <summary>Whether the choice listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>True while the choice is set in code, so that no choice is reported.</summary>
    private bool _updating;

    /// <summary>Builds the heading and the two options.</summary>
    /// <param name="faithful">Whether Faithful is selected at first.</param>
    /// <param name="chosen">Called on the UI thread with true for Faithful, false for 3D, when the user chooses.</param>
    internal ClassicTravelsViewChoice(bool faithful, Action<bool> chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        _chosen = chosen;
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
        SetFaithful(faithful);
        _choice.SelectionChanged += ChoiceChanged;
        var body = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 12, 0, 0)
        };
        body.Children.Add(_choice);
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

        _chosen(_choice.SelectedIndex == FaithfulIndex);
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
    }

    /// <summary>Reads the texts again in the new display language (raised on the UI thread).</summary>
    /// <param name="sender">The display language service.</param>
    /// <param name="args">Unused.</param>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        RefreshTexts();
    }
}
