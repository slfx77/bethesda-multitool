using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The "Height colors" dropdown Explore &gt; Maps shows in the side panel's Settings for a Brotherhood of Steel level in
///     2D (<see cref="ClassicWorldMapPane" />): the looks of <see cref="TopDownHeightLook.All" />, Gray first, the World tab's
///     heightmap presets (owner note of 2026-10-28).
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="Level2dMapControl" /> is, so it needs no public parameterless constructor.
///     Its accessible name is the visible header text itself (label in name), set in code because there is no markup for
///     the XAML accessibility scan to read; the header, name, help text and item texts are read again when the display
///     language changes. Only the user's choice reaches the pane: building or refilling the items raises nothing. Use on
///     the UI thread.
/// </remarks>
internal sealed partial class ClassicHeightColorsPanel : UserControl
{
    private readonly Action<TopDownHeightLook> _chosen;
    private readonly ComboBox _combo;

    /// <summary>True while the items are rebuilt: the selection that rebuild makes is not a choice.</summary>
    private bool _refilling;

    /// <summary>Whether the panel listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>Builds the dropdown with a look selected; nothing is reported until the user chooses another.</summary>
    /// <param name="initial">The look shown selected.</param>
    /// <param name="chosen">Called on the UI thread with each look the user chooses.</param>
    internal ClassicHeightColorsPanel(TopDownHeightLook initial, Action<TopDownHeightLook> chosen)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(chosen);
        _chosen = chosen;
        _combo = new ComboBox { MinWidth = 160, Margin = new Thickness(0, 8, 0, 0) };
        Content = _combo;
        Refresh(initial);
        _combo.SelectionChanged += ComboSelectionChanged;
        Loaded += PanelLoaded;
        Unloaded += PanelUnloaded;
    }

    /// <summary>The look the dropdown shows selected; Gray when none is.</summary>
    private TopDownHeightLook Selected =>
        (_combo.SelectedItem as ComboBoxItem)?.Tag as TopDownHeightLook ?? TopDownHeightLook.Gray;

    /// <summary>Fills the header, accessible name, help text and items in the display language, selecting a look.</summary>
    /// <param name="selected">The look to select.</param>
    private void Refresh(TopDownHeightLook selected)
    {
        _refilling = true;
        try
        {
            var header = Strings.Get("ClassicMapHeightColors_Header");
            _combo.Header = header;
            AutomationProperties.SetName(_combo, header);
            AutomationProperties.SetHelpText(_combo, Strings.Get("ClassicMapHeightColors_HelpText"));
            _combo.Items.Clear();
            ComboBoxItem? selection = null;
            foreach (var look in TopDownHeightLook.All)
            {
                var item = new ComboBoxItem { Content = Strings.Get(look.ResourceKey), Tag = look };
                _combo.Items.Add(item);
                if (ReferenceEquals(look, selected))
                {
                    selection = item;
                }
            }

            _combo.SelectedItem = selection;
        }
        finally
        {
            _refilling = false;
        }
    }

    private void ComboSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_refilling || (_combo.SelectedItem as ComboBoxItem)?.Tag is not TopDownHeightLook look)
        {
            return;
        }

        _chosen(look);
    }

    private void PanelLoaded(object sender, RoutedEventArgs args)
    {
        if (_listening)
        {
            return;
        }

        _listening = true;
        Strings.Display.Changed += DisplayLanguageChanged;
        // The language may have changed while the panel was not shown.
        Refresh(Selected);
    }

    private void PanelUnloaded(object sender, RoutedEventArgs args)
    {
        if (!_listening)
        {
            return;
        }

        _listening = false;
        Strings.Display.Changed -= DisplayLanguageChanged;
    }

    /// <summary>Reads the texts again in the new display language, keeping the selected look (raised on the UI thread).</summary>
    /// <param name="sender">The display language service.</param>
    /// <param name="args">Unused.</param>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        Refresh(Selected);
    }
}
