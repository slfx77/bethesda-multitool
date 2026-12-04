using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue tab's Details is the platform Expander, built once per opened row (QUEST-DIALOGUE-UI P3-MINIMAL and
///     the main session's R2), the row builders construct no Flyout (no More), a row's phases draw once per fill, a
///     response's stored rows draw a linked row's label as its link, the response list holds no selectable text and is
///     not inside a ScrollViewer, and the record panel draws a linked list item's value beside its link. A source
///     contract because App/** is compiled by no test and WinUI elements cannot run headless; the rows are tested for
///     real in ResponseRowPlanTests and ConditionShortFormTests, the value rule in LinkedSubItemValueRuleTests.
/// </summary>
public sealed class DialogueDetailsAndLinkedValueSourceContractTests
{
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     Details is an Expander named by its header ("Details", Dialogue.Details) and built when it first opens; no
    ///     row builder constructs a Flyout or a MenuFlyout, and the tab constructs one MenuFlyout (the row menu) and no
    ///     Flyout (the owner's "cluttered": every More went into the one Details). A stored row without a value draws
    ///     its label as the link (LinkedSubItemValueRule.LabelIsLink). The record panel's linked sub-item branch asks
    ///     LinkedSubItemValueRule.ShowsValue and draws the value as an unlinked item's. Near miss: a More flyout per
    ///     row again, or the expander's content built for every row.
    /// </summary>
    [Fact]
    public void Details_no_more_and_linked_items_keep_their_contracts()
    {
        var dialogue = SourceContract.ReadAppSource("DialogueTreeRenderer.cs");
        var builder = SourceContract.ReadAppSource("DialogueConversationBuilder.cs");
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        Assert.DoesNotContain("PointerPressed", dialogue, StringComparison.Ordinal);
        foreach (var source in new[] { dialogue, builder })
        {
            Assert.Equal(0, SourceContract.CountOccurrences(source, "new Flyout("));
            Assert.Equal(0, SourceContract.CountOccurrences(source, "new MenuFlyout("));
        }

        Assert.Equal(0, SourceContract.CountOccurrences(tab, "new Flyout("));
        Assert.Equal(1, SourceContract.CountOccurrences(tab, "new MenuFlyout("));
        SourceContract.AssertContainsIgnoringWhitespace("var menu = new MenuFlyout();",
            SourceContract.Extract(tab, "private MenuFlyout DialogueRowMenu()",
                "private List<DialogueRecordDetailBuilder.DetailRow> BuildResponseMoreRows("));

        var details = SourceContract.Extract(dialogue, "public static Expander BuildDetails(",
            "public static StackPanel BuildDetailSection(");
        SourceContract.AssertContainsIgnoringWhitespace("new Expander", details);
        SourceContract.AssertContainsIgnoringWhitespace("AutomationProperties.SetName(expander, header);", details);
        SourceContract.AssertContainsIgnoringWhitespace(
            "AutomationProperties.SetAutomationId(expander, \"Dialogue.Details\");", details);
        SourceContract.AssertOrderIgnoringWhitespace(details, "expander.Expanding +=",
            "if (expander.Content is not null)", "expander.Content = buildContent();");

        var grid = SourceContract.Extract(dialogue, "public static Grid BuildDetailGrid(",
            "public static TextBlock CreateSecondaryLabel(");
        SourceContract.AssertOrderIgnoringWhitespace(grid,
            "LinkedSubItemValueRule.LabelIsLink(entry.Value, entry.LinkFormId)",
            "createLink(entry.Label,",
            "Grid.SetColumn(labelLink, 0);",
            "var nameBlock = Caption(entry.Label);");

        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        var subItems = SourceContract.Extract(panel, "private static Grid BuildSubItemsGrid(",
            "private static void AddMultiColumnSubItem(");
        SourceContract.AssertOrderIgnoringWhitespace(subItems,
            "callbacks.IsFormIdNavigable(sub.LinkedFormId.Value))",
            "LinkedSubItemValueRule.ShowsValue(sub.Name, sub.Value, sub.LinkedFormId.Value)",
            "AddSubItemValue(subItemsGrid, sub.Value, subRow);");
        SourceContract.AssertContainsIgnoringWhitespace("AddSubItemValue(grid, sub.Value, row);",
            SourceContract.Extract(panel, "private static void AddNameValueSubItem(",
                "private static void AddSubItemValue("));
    }

    /// <summary>
    ///     A collapsed row cuts what is said at three lines with an ellipsis, and its short line's count never cuts
    ///     (the main session's ruling 2; P3-MINIMAL B.2.7). Near miss: whole paragraphs on every collapsed row, or
    ///     " and 2 more" cut by the ellipsis.
    /// </summary>
    [Fact]
    public void Collapsed_rows_cut_at_three_lines_and_the_count_is_never_cut()
    {
        var builder = SourceContract.ReadAppSource("DialogueConversationBuilder.cs");
        SourceContract.AssertContainsIgnoringWhitespace("private const int CollapsedTextLines = 3;", builder);
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.Extract(builder,
                "private static void AddLines(", "private static TextBlock Speaker("),
            "if (!opened)", "text.MaxLines = CollapsedTextLines;",
            "text.TextTrimming = TextTrimming.CharacterEllipsis;");

        var shortLine = SourceContract.Extract(SourceContract.ReadAppSource("DialogueTreeRenderer.cs"),
            "public static Grid BuildShortWhen(", "public static StackPanel? BuildFullWhen(");
        SourceContract.AssertOrderIgnoringWhitespace(shortLine, "head.MaxLines = 1;",
            "head.TextTrimming = TextTrimming.CharacterEllipsis;", "var tail = Caption(shortWhen.Tail);",
            "tail.TextWrapping = TextWrapping.NoWrap;");
        Assert.DoesNotContain("tail.TextTrimming", shortLine, StringComparison.Ordinal);
    }

    [Fact]
    public void NumberAndFirstWordsShareARowAndRecycledTextKeepsOneWrappingColumn()
    {
        var builder = SourceContract.ReadAppSource("DialogueConversationBuilder.cs");
        var first = SourceContract.Extract(builder, "private static void FillPhase0(", "private static void AddRowBand(");
        SourceContract.AssertOrderIgnoringWhitespace(first, "if (!string.IsNullOrWhiteSpace(row.Speaker))",
            "Add(root, Speaker(row), 1);", "var firstText = root.RowDefinitions.Count;",
            "Place(root, DialogueNumberGutter.Label(row.NumberText), firstText, 0);",
            "Place(root, play, 0, 2);", "AddLines(root, row, opened, textColumn: 1);");
        var lines = SourceContract.Extract(builder, "private static void AddLines(", "public static StackPanel? DetailsWords(");
        SourceContract.AssertOrderIgnoringWhitespace(lines, "Add(root, note, textColumn);",
            "var text = DialogueTreeRenderer.Body(", "text.Inlines.Add(new LineBreak());",
            "new Run { Text = row.Parts[i].DisplayText }", "if (!opened)", "Add(root, text, textColumn);");
        var gutter = SourceContract.ReadAppSource("DialogueNumberGutter.cs");
        SourceContract.AssertContainsIgnoringWhitespace("label.Margin = new Thickness(0, 0, 8, 0);", gutter);
        SourceContract.AssertContainsIgnoringWhitespace("label.HorizontalAlignment = HorizontalAlignment.Right;", gutter);
        SourceContract.AssertContainsIgnoringWhitespace("label.VerticalAlignment = VerticalAlignment.Top;", gutter);
    }

    /// <summary>
    ///     R2 and M1: the opened row draws its text whole and nothing of Details outside it (no emotion words, no When
    ///     list, no legend in the row's own phases); a later phase draws only into the same fill that has not drawn it
    ///     (one container, one row, each phase at most once per fill). Near miss: an opened row drawn twice when a
    ///     pending phase callback runs after a refill, or the emotion line back in the row.
    /// </summary>
    [Fact]
    public void The_opened_row_is_light_and_each_phase_is_drawn_once_per_fill()
    {
        var builder = SourceContract.ReadAppSource("DialogueConversationBuilder.cs");
        var rowPhases = SourceContract.Extract(builder, "private static void FillPhase0(",
            "public static StackPanel? DetailsWords(");
        Assert.DoesNotContain("EmotionWords", rowPhases, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildFullWhen", rowPhases, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildLegend", rowPhases, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.Extract(builder,
                "public static void FillRow(", "public static void RefillRow("),
            "root.Tag = new RowFill(row, opened);",
            "if (root.Tag is not RowFill fill || !ReferenceEquals(fill.Row, row) || !fill.TryDraw(phase))");

        // The count's Info is a focusable, named button (S3), not a raw icon.
        var markup = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var info = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(XamlNs + "Name") == "DialogueOrderInfo");
        Assert.Equal("Button", info.Name.LocalName);
    }

    /// <summary>
    ///     Look 27's L1 where it cannot run headless: the list's selection handler is attached once (in XAML, never
    ///     with +=), refills only DialogueSelectionPlan's rows (the closed row's refill clears its root, releasing its
    ///     opened content), and the footer is redrawn only when its state changes, its loop-back list built once per
    ///     step. Near miss: the footer and its loop-back buttons rebuilt on every selection.
    /// </summary>
    [Fact]
    public void A_selection_change_refills_two_rows_and_keeps_the_footer()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        Assert.DoesNotContain("SelectionChanged +=", tab, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("DialogueSelectionPlan.RowsToRefill(",
            SourceContract.Extract(tab, "private void DialogueConversationList_SelectionChanged(",
                "private void DialogueConversationList_CopyInvoked("));
        var footer = SourceContract.Extract(tab, "private void RebuildDialogueFooter()",
            "private bool ChainHasReplies(");
        SourceContract.AssertOrderIgnoringWhitespace(footer, "if (_dialogueFooterState == state)", "return;",
            "_dialogueLoopbackPanel ??= BuildLoopbackPanel(topic);");

        var markup = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var list = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(XamlNs + "Name") == "DialogueConversationList");
        Assert.Equal("DialogueConversationList_SelectionChanged", (string?)list.Attribute("SelectionChanged"));
    }

    /// <summary>
    ///     The response rows hold no selectable text (M2: a click anywhere selects the row; Copy is the row menu and
    ///     Ctrl+C), and the list scrolls itself: no ScrollViewer around it, or its virtualization is lost (M1). Near
    ///     miss: HEAD's selectable response and condition text, and its ScrollViewer around a StackPanel of cards.
    /// </summary>
    [Fact]
    public void Response_rows_are_not_selectable_and_the_list_is_not_in_a_scroll_viewer()
    {
        Assert.DoesNotContain("IsTextSelectionEnabled = true", SourceContract.ReadAppSource("DialogueTreeRenderer.cs"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("IsTextSelectionEnabled = true",
            SourceContract.ReadAppSource("DialogueConversationBuilder.cs"), StringComparison.Ordinal);

        // The row menu is the item container's (the review's M5): Shift+F10 and a click on blank row space reach it.
        SourceContract.AssertContainsIgnoringWhitespace("args.ItemContainer.ContextFlyout = DialogueRowMenu();",
            SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs"));

        var markup = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var list = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(XamlNs + "Name") == "DialogueConversationList");
        Assert.Equal("ListView", list.Name.LocalName);
        Assert.DoesNotContain(list.Ancestors(), ancestor => ancestor.Name.LocalName == "ScrollViewer");
    }
}
