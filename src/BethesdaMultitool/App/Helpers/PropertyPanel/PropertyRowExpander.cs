using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     The expand control of one record-panel row: a chrome-less Button spanning the row behind its texts. Tab
///     reaches it, Enter and Space click it, and UI Automation sees an expandable button named by the row's text.
/// </summary>
internal sealed class PropertyRowExpander : Button
{
    // The Button template's hover and pressed fills, cleared on this control only (lightweight styling, as
    // MainWindow does for HelpShortcutsButton), so the row looks as it did at rest, on hover and when pressed.
    private static readonly string[] ClearedChromeKeys =
    [
        "ButtonBackgroundPointerOver",
        "ButtonBackgroundPressed",
        "ButtonBorderBrushPointerOver",
        "ButtonBorderBrushPressed"
    ];

    private readonly PropertyRowExpansion _state;
    private readonly Action<bool, bool> _apply;

    /// <summary>Creates the expander of one row, named by the row's visible text.</summary>
    /// <param name="state">The row's expansion state, shared with the code that draws the row.</param>
    /// <param name="accessibleName">The row's visible text (PropertyRowExpansion.AccessibleName).</param>
    /// <param name="apply">Called with (expanded, buildContent) after every change of state.</param>
    internal PropertyRowExpander(PropertyRowExpansion state, string accessibleName, Action<bool, bool> apply)
    {
        _state = state;
        _apply = apply;
        var clear = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        Background = clear;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        MinWidth = 0;
        MinHeight = 0;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        foreach (var key in ClearedChromeKeys)
        {
            Resources[key] = clear;
        }

        AutomationProperties.SetName(this, accessibleName);
        Click += (_, _) => SetExpanded(!_state.IsExpanded);
    }

    /// <summary>Whether the row's content is shown.</summary>
    internal bool IsExpanded => _state.IsExpanded;

    /// <summary>Expands or collapses the row; a request for the current state changes nothing.</summary>
    internal void SetExpanded(bool expanded)
    {
        if (!_state.TrySet(expanded, out var buildContent))
        {
            return;
        }

        _apply(expanded, buildContent);
        if (FrameworkElementAutomationPeer.FromElement(this) is PropertyRowExpanderAutomationPeer peer)
        {
            peer.RaiseExpandCollapseStateChanged(!expanded, expanded);
        }
    }

    /// <summary>A button peer that adds the ExpandCollapse pattern.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PropertyRowExpanderAutomationPeer(this);
}

/// <summary>The row expander's peer: a button with the ExpandCollapse pattern.</summary>
internal sealed class PropertyRowExpanderAutomationPeer(PropertyRowExpander owner)
    : ButtonAutomationPeer(owner), IExpandCollapseProvider
{
    /// <summary>Expanded or Collapsed, from the row's state.</summary>
    public ExpandCollapseState ExpandCollapseState =>
        owner.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    /// <summary>Expands the row, as a click on a collapsed row does.</summary>
    public void Expand() => owner.SetExpanded(true);

    /// <summary>Collapses the row, as a click on an expanded row does.</summary>
    public void Collapse() => owner.SetExpanded(false);

    /// <summary>The invariant class name UI Automation reads.</summary>
    protected override string GetClassNameCore() => nameof(PropertyRowExpander);

    /// <summary>The ExpandCollapse pattern here; every other pattern (Invoke) from the button peer.</summary>
    protected override object? GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface);

    /// <summary>Tells UI Automation clients that the row's state changed.</summary>
    internal void RaiseExpandCollapseStateChanged(bool wasExpanded, bool isExpanded) =>
        RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
            wasExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed,
            isExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
}
