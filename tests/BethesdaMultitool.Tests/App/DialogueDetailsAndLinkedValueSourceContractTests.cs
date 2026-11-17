using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue tab's "Record Details" toggle opens by keyboard and UI Automation, and the record panel draws a
///     linked list item's value beside its link. A source contract because App/** is compiled by no test and WinUI
///     elements cannot run headless; the expansion state is tested for real in PropertyRowExpansionTests and the
///     value rule in LinkedSubItemValueRuleTests.
/// </summary>
public sealed class DialogueDetailsAndLinkedValueSourceContractTests
{
    /// <summary>
    ///     The toggle is a PropertyRowExpander named by the visible label, added behind the glyph and the label, which
    ///     take no pointer; no pointer-press toggle is left in the file; a linked detail row without a value draws its
    ///     label as the link (LinkedSubItemValueRule.LabelIsLink). The record panel's linked sub-item branch asks
    ///     LinkedSubItemValueRule.ShowsValue with the linked FormID and draws the value through the same code as an
    ///     unlinked item's.
    /// </summary>
    [Fact]
    public void Record_details_toggle_is_an_expander_and_linked_items_keep_their_value()
    {
        var dialogue = SourceContract.ReadAppSource("DialogueTreeRenderer.cs");
        Assert.DoesNotContain("PointerPressed", dialogue, StringComparison.Ordinal);

        var toggle = SourceContract.Extract(dialogue, "public static Border WrapInTogglePanel(",
            "public static Border BuildDetailPanel(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "new PropertyRowExpander(expansion, RecordDetailsLabel,", toggle);
        SourceContract.AssertContainsIgnoringWhitespace("Text = RecordDetailsLabel,", toggle);
        Assert.Equal(2, SourceContract.CountOccurrences(toggle, "IsHitTestVisible = false"));
        SourceContract.AssertOrderIgnoringWhitespace(toggle,
            "toggleHost.Children.Add(expander);",
            "toggleHost.Children.Add(togglePanel);");

        // A linked detail row without a value draws its label as the link, in the label's column, before the label
        // TextBlock is built.
        var details = SourceContract.Extract(dialogue, "public static Border BuildDetailPanel(",
            "public static StackPanel BuildSpeakerHeader(");
        SourceContract.AssertOrderIgnoringWhitespace(details,
            "LinkedSubItemValueRule.LabelIsLink(entry.Value, entry.LinkFormId)",
            "createLink(entry.Label,",
            "Grid.SetColumn(labelLink, 0);",
            "var nameBlock = new TextBlock");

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
}
