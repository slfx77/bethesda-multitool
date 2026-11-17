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

    /// <summary>
    ///     A heading that folds its list (PropertySectionLayout's HeadingList) is the same keyboard expander, named
    ///     "title, count items" (or "title, 1 item") from the catalog and spanning the row; every section heading is a
    ///     level 3 heading, its background and title taking no pointer so the expander behind them receives the
    ///     click. The section and
    ///     banding rules themselves are tested for real in PropertySectionLayoutTests and PropertyRowBandingTests.
    /// </summary>
    [Fact]
    public void List_headings_are_keyboard_expanders()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");

        var listSection = SourceContract.Extract(panel, "private static void AddListSection(",
            "private static void AddExpandableRow(");
        SourceContract.AssertContainsIgnoringWhitespace("new PropertyRowExpander(expansion,", listSection);
        SourceContract.AssertContainsIgnoringWhitespace(
            "Strings.GetFormat(PropertySectionLayout.HeadingNameKey(itemCount), title, count)", listSection);
        SourceContract.AssertContainsIgnoringWhitespace("Grid.SetColumnSpan(expander, 5);", listSection);
        SourceContract.AssertContainsIgnoringWhitespace("bands.Apply();", listSection);

        var heading = SourceContract.Extract(panel, "private static TextBlock AddCategoryHeader(",
            "private static Border AddRowBand(");
        SourceContract.AssertContainsIgnoringWhitespace("AutomationHeadingLevel.Level3", heading);
        Assert.Equal(2, SourceContract.CountOccurrences(heading, "IsHitTestVisible = false"));
    }
}
