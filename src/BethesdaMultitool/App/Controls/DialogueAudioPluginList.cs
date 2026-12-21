using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace BethesdaMultitool;

/// <summary>
///     The Plugins drop-down of the Dialogue audio box's Source details (owner, 2026-12-08: "The plugins should be a
///     dropdown or flyout with a list of checkboxes as we already have that list from the load order."): a check box
///     for each plugin of the load order, all checked at first, limiting the plugins whose voice folders Find audio
///     searches. It replaced the typed Original plugin box. Its state is Core's
///     <see cref="DialogueAudioPluginChecks" />; this class only draws it. A collaborator of
///     <see cref="DialogueAudioControl" />, not a part of it.
/// </summary>
internal sealed class DialogueAudioPluginList
{
    private readonly StackPanel _items = new() { Spacing = 4 };
    private readonly TextBlock _summary = new();
    private DialogueAudioPluginChecks _checks = DialogueAudioPluginChecks.None;

    /// <summary>Creates the button and its flyout, with no plugin offered yet.</summary>
    internal DialogueAudioPluginList()
    {
        View = new DropDownButton
        {
            Content = _summary,
            HorizontalAlignment = HorizontalAlignment.Left,
            Flyout = new Flyout
            {
                Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft,
                Content = new ScrollViewer
                {
                    Content = _items,
                    MaxHeight = 360,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                }
            }
        };
        AutomationProperties.SetAutomationId(View, "DialogueAudio.Plugins");
        ShowSummary();
    }

    /// <summary>The drop-down button that Source details holds.</summary>
    internal DropDownButton View { get; }

    /// <summary>The number of plugins offered.</summary>
    internal int Count => _checks.Plugins.Count;

    /// <summary>The checked plugins, in the list's order.</summary>
    internal IReadOnlyList<string> Checked => _checks.Checked;

    /// <summary>Raised only when the user changes a plugin checkbox.</summary>
    internal event Action? ChecksChanged;

    /// <summary>Offers these plugins. The same list keeps the user's checks; another list starts all checked.</summary>
    internal void Set(IReadOnlyList<string> plugins)
    {
        var checks = _checks.For(plugins);
        if (ReferenceEquals(checks, _checks))
        {
            return;
        }

        _checks = checks;
        foreach (var old in _items.Children.OfType<CheckBox>())
        {
            old.Checked -= Plugin_Changed;
            old.Unchecked -= Plugin_Changed;
        }

        _items.Children.Clear();
        for (var index = 0; index < checks.Plugins.Count; index++)
        {
            var plugin = checks.Plugins[index];
            var box = new CheckBox { Content = plugin, Tag = plugin, IsChecked = checks.IsChecked(plugin) };
            AutomationProperties.SetAutomationId(box, $"DialogueAudio.Plugin.{index}");
            box.Checked += Plugin_Changed;
            box.Unchecked += Plugin_Changed;
            _items.Children.Add(box);
        }

        ShowSummary();
    }

    /// <summary>Records one checkbox and refreshes the current response against the new selection.</summary>
    private void Plugin_Changed(object sender, RoutedEventArgs args)
    {
        if (sender is not CheckBox { Tag: string plugin } box)
        {
            return;
        }

        _checks = _checks.With(plugin, box.IsChecked == true);
        ShowSummary();
        ChecksChanged?.Invoke();
    }

    /// <summary>
    ///     The button's text: how many of the plugins are checked. Its accessible name is the same text, so Narrator
    ///     reads the count and a voice command can say what the button shows.
    /// </summary>
    private void ShowSummary()
    {
        var checkedCount = _checks.Checked.Count;
        var total = _checks.Plugins.Count;
        RuntimeLocalization.Set(_summary, TextBlock.TextProperty, "DialogueAudio_PluginsSummary", checkedCount, total);
        RuntimeLocalization.Set(View, AutomationProperties.NameProperty, "DialogueAudio_PluginsSummary", checkedCount,
            total);
    }
}
