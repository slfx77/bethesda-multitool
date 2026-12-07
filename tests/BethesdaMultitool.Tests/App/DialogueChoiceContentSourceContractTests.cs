using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     A reply button's text wraps inside the button (look 147's A3): DialogueTreeRenderer.BuildChoiceContent gives
///     each part of a choice its own column of a Grid, the text's star-sized and every word's Auto, so a long reply
///     wraps and the words after it ("opens N8", "When: RC2_N2") stay drawn. A source contract because App/** is
///     compiled by no test and a layout cannot run headless; the words themselves are tested for real
///     (VanBurenDialogueViewTests, FalloutDialoguePane's tests). Near miss: build 87's horizontal StackPanel, which
///     measured the text with unbounded width, so it never wrapped and the button cut the text and its words at the
///     pane's edge.
/// </summary>
public sealed class DialogueChoiceContentSourceContractTests
{
    /// <summary>
    ///     No StackPanel and no NoWrap on the text: the text (Body, which wraps) goes in a star column after the words
    ///     that come before it and ahead of "(ends conversation)" and the choice's own words, each of the six words in
    ///     an Auto column; every part gets a new last column.
    /// </summary>
    [Fact]
    public void A_choice_text_wraps_in_a_star_column_and_its_words_keep_theirs()
    {
        var renderer = SourceContract.ReadAppSource("DialogueTreeRenderer.cs");
        var choice = SourceContract.Extract(renderer, "BuildChoiceContent(", "\n    }\n");

        Assert.DoesNotContain("StackPanel", choice, StringComparison.Ordinal);
        Assert.DoesNotContain("textBlock.TextWrapping", choice, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(choice,
            "Dialogue_Choice_NoInfo",
            "var textBlock = Body(displayText);",
            "AddChoiceCell(content, textBlock, new GridLength(1, GridUnitType.Star));",
            "Dialogue_Choice_EndsConversation",
            "AddChoiceCell(content, Word(words), GridLength.Auto);",
            "return content;");
        Assert.Equal(6, SourceContract.CountOccurrences(choice, "GridLength.Auto"));

        var cell = SourceContract.Extract(renderer, "private static void AddChoiceCell(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(cell,
            "content.ColumnDefinitions.Add(new ColumnDefinition { Width = width });",
            "Grid.SetColumn(cell, content.ColumnDefinitions.Count - 1);",
            "content.Children.Add(cell);");
    }
}
