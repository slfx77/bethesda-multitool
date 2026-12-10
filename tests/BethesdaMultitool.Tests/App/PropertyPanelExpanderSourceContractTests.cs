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
        // A row with a value of its own is named by it; a list without one by its count, as a folding heading is.
        SourceContract.AssertContainsIgnoringWhitespace(
            "PropertyRowExpansion.AccessibleName(prop.Name, prop.Value)", row);
        SourceContract.AssertContainsIgnoringWhitespace(
            "Strings.GetFormat(PropertySectionLayout.HeadingNameKey(listCount), prop.Name, countLabel)", row);
        SourceContract.AssertContainsIgnoringWhitespace("var listCount = PropertySectionLayout.ListCount(prop);", row);
        SourceContract.AssertContainsIgnoringWhitespace("Grid.SetColumnSpan(expander, 5);", row);
        Assert.Equal(3, SourceContract.CountOccurrences(row, "IsHitTestVisible = false"));

        var subItems = SourceContract.Extract(panel, "private static Grid BuildSubItemsGrid(",
            "private static void AddMultiColumnSubItem(");
        SourceContract.AssertOrderIgnoringWhitespace(subItems,
            "if (sub.LinkedFormId is > 0 && sub.IsExpandable && sub.SubItems is { Count: > 0 })",
            "AddExpandableRow(subItemsGrid, sub, ref subRow, bands, callbacks, innerBands);", "continue;",
            "if (IsValueOnlyCode(sub))");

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
        // The heading counts the list's stated total before its items (Morrowind: 266, not the 200 listed).
        SourceContract.AssertContainsIgnoringWhitespace("var itemCount = PropertySectionLayout.ListCount(list);",
            listSection);
        SourceContract.AssertContainsIgnoringWhitespace("Grid.SetColumnSpan(expander, 5);", listSection);
        SourceContract.AssertContainsIgnoringWhitespace("bands.Apply();", listSection);

        var heading = SourceContract.Extract(panel, "private static TextBlock AddCategoryHeader(",
            "private static Border AddRowBand(");
        SourceContract.AssertContainsIgnoringWhitespace("AutomationHeadingLevel.Level3", heading);
        SourceContract.AssertContainsIgnoringWhitespace("Style = TextStyle(\"BodyStrongTextBlockStyle\"),", heading);
        Assert.Equal(2, SourceContract.CountOccurrences(heading, "IsHitTestVisible = false"));
    }

    /// <summary>
    ///     The metadata and Go to Offset sit under a Source heading in the record panel. The
    ///     panel builds the Go to Offset button there (its resource bound live, the callback the header button's
    ///     handler became) and the header's XAML button is gone, so nothing else names GoToOffsetButton. The record
    ///     panel's builders are fixed-width only in the Advanced values, an unmarked value of several lines and code
    ///     blocks (two Consolas uses between BuildGrid and the Callbacks class: Advanced and the unmarked value; code
    ///     blocks read the app's code face in CodeBlockView, R2-1; the record breakdown cards below keep theirs). The
    ///     open-in-Dialogue link
    ///     goes through the record navigation, NavigateToFormId (P3-0's ruling S1). A source contract because App/**
    ///     is compiled by no test; the section rule itself is tested for real in PropertySectionLayoutTests and the
    ///     row rules in PanelRowRulesTests. Near miss: a Go to Offset left in the header (two buttons), Consolas left
    ///     on the values, the link calling TryNavigateToDialogueRecord (no origin recorded).
    /// </summary>
    [Fact]
    public void Go_to_offset_and_metadata_are_visible_under_source()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        var source = SourceContract.Extract(panel, "private static void AddSourceSection(",
            "private static void AddListSection(");
        SourceContract.AssertOrderIgnoringWhitespace(source,
            "AddCategoryHeader(mainGrid, Strings.Get(\"Records_Source\"),",
            "var goToOffset = new Button",
            "RuntimeLocalization.SetUid(goToOffset, \"Button_GoToOffset\");",
            "goToOffset.Click += (_, _) => callbacks.GoToRecordOffset();",
            "content.Children.Add(goToOffset);",
            "AutomationProperties.SetAutomationId(content, \"Records.Source\");",
            "mainGrid.Children.Add(content);");
        Assert.DoesNotContain("new Expander", source, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.Extract(panel,
                "internal static Grid BuildGrid(", "private static void AddSourceSection("),
            "if (section.IsAdvanced)", "AddSourceSection(mainGrid,");

        var recordPanel = SourceContract.Extract(panel, "internal static Grid BuildGrid(",
            "internal sealed class Callbacks");
        // The Advanced values and an unmarked multi-line value: code reads the app's code face (CodeBlockView, R2-1).
        Assert.Equal(2, SourceContract.CountOccurrences(recordPanel, "FontFamily(\"Consolas\")"));

        // M1: a link the panel does not draw keeps its stored text; S1: a count only where the record stated one;
        // the links' editor ID and form ID are also their HelpText, and they take the theme's hyperlink color.
        var simple = SourceContract.Extract(panel, "private static void AddSimpleRow(",
            "private static void AddOpenInDialogueLink(");
        SourceContract.AssertContainsIgnoringWhitespace("Text = PanelRowRules.UnlinkedText(prop),", simple);
        SourceContract.AssertContainsIgnoringWhitespace("if (prop.IsCode && prop.Value.Length > 0)", simple);
        SourceContract.AssertContainsIgnoringWhitespace("var showsCount = PropertySectionLayout.ShowsCount(prop);",
            SourceContract.Extract(panel, "private static void AddExpandableRow(",
                "private static void AddSimpleRow("));
        var bodyLink = SourceContract.Extract(panel, "private static void UseBodyText(",
            "private static Style TextStyle(");
        SourceContract.AssertContainsIgnoringWhitespace("AutomationProperties.SetHelpText(link, tooltip);", bodyLink);
        SourceContract.AssertContainsIgnoringWhitespace("text.ClearValue(TextBlock.ForegroundProperty);", bodyLink);
        Assert.DoesNotContain("CornflowerBlue", recordPanel, StringComparison.Ordinal);

        var markup = SourceContract.ReadAppSource("SingleFileTab.xaml");
        Assert.DoesNotContain("GoToOffsetButton", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("GoToRecordOffset_Click", markup, StringComparison.Ordinal);

        var display = SourceContract.ReadAppSource("SingleFileTab.Display.cs");
        SourceContract.AssertContainsIgnoringWhitespace("OpenInDialogue = NavigateToFormId,", display);
        SourceContract.AssertContainsIgnoringWhitespace("GoToRecordOffset = GoToSelectedRecordOffset", display);
        // The kind line takes a TES3 load's names (IsTes3; its Game is Morrowind since MW-GAME-IDENTITY, Unknown
        // before), never the collection's Game alone.
        SourceContract.AssertContainsIgnoringWhitespace(
            "var kind = RecordNamesGame.KindOf(signature, _session.EffectiveRecords);", display);
        Assert.DoesNotContain("RecordKindNames.For(", display, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "PanelRowRules.MoveHeaderFacts(browserNode.Properties, browserNode.DisplayName, browserNode.EditorId),",
            display);
    }
}
