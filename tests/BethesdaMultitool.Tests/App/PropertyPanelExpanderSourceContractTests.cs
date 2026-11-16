using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The record panel's expandable rows open by keyboard and UI Automation, not only by a mouse press. A source
///     contract because App/** is compiled by no test and a WinUI automation peer and live elements cannot run
///     headless; the state logic itself is tested for real in PropertyRowExpansionTests.
/// </summary>
public sealed class PropertyPanelExpanderSourceContractTests
{
    /// <summary>
    ///     Every expandable row is built with a named PropertyRowExpander spanning the row, behind texts that take no
    ///     pointer; no pointer-press toggle is left; the expander creates its own peer, which exposes the
    ///     ExpandCollapse pattern, and its Click toggles the row.
    /// </summary>
    [Fact]
    public void Expandable_rows_are_keyboard_expanders()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        Assert.DoesNotContain("PointerPressed", panel, StringComparison.Ordinal);

        var row = SourceContract.Extract(panel, "private static void AddExpandableRow(",
            "private static void AddSimpleRow(");
        SourceContract.AssertContainsIgnoringWhitespace("new PropertyRowExpander(expansion,", row);
        SourceContract.AssertContainsIgnoringWhitespace(
            "PropertyRowExpansion.AccessibleName(prop.Name, prop.Value)", row);
        SourceContract.AssertContainsIgnoringWhitespace("Grid.SetColumnSpan(expander, 5);", row);
        Assert.Equal(3, SourceContract.CountOccurrences(row, "IsHitTestVisible = false"));

        var expander = SourceContract.ReadAppSource("PropertyRowExpander.cs");
        SourceContract.AssertContainsIgnoringWhitespace("IExpandCollapseProvider", expander);
        SourceContract.AssertContainsIgnoringWhitespace(
            "patternInterface == PatternInterface.ExpandCollapse ? this : base.GetPatternCore(patternInterface)",
            expander);
        SourceContract.AssertContainsIgnoringWhitespace("AutomationProperties.SetName(this, accessibleName);",
            expander);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty", expander);
        // Without this override the control falls back to a plain Button peer: Invoke only, no ExpandCollapse.
        SourceContract.AssertContainsIgnoringWhitespace(
            "protected override AutomationPeer OnCreateAutomationPeer() => " +
            "new PropertyRowExpanderAutomationPeer(this);",
            expander);
        // The one handler that toggles: a mouse click, Enter, Space and the button peer's Invoke all raise Click.
        SourceContract.AssertContainsIgnoringWhitespace("Click += (_, _) => SetExpanded(!_state.IsExpanded);",
            expander);
    }
}
