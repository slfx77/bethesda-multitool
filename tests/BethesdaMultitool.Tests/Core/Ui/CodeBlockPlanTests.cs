using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     How a script is drawn as code (CodeBlockPlan, QUEST-DIALOGUE-UI R2-1): one cap for every inline script (20
///     lines, then it scrolls), a script record's own text whole, CRLF kept in what Copy copies, a one-line script code
///     and a one-line plain value not, the scroller a tab stop only in a panel, and the label row of a code item.
/// </summary>
public sealed class CodeBlockPlanTests
{
    private static readonly string[] StageItemNames = ["Flags", "Log Entry", "Result Script", ""];
    private static readonly string[] SourceItemNames = [""];
    private static readonly string[] UnnamedBeforeNames = ["Result Script", "", ""];

    /// <summary>Twenty lines show whole; the twenty-first makes the inline script scroll (the near miss).</summary>
    [Fact]
    public void An_inline_script_of_twenty_lines_does_not_scroll_and_one_of_twenty_one_does()
    {
        var twenty = CodeBlockPlan.For(Lines(20), CodeBlockKind.Inline);
        var twentyOne = CodeBlockPlan.For(Lines(21), CodeBlockKind.Inline);

        Assert.Equal(20, twenty.LineCount);
        Assert.False(twenty.Scrolls);
        Assert.Equal(21, twentyOne.LineCount);
        Assert.True(twentyOne.Scrolls);
        Assert.Equal(400.0, CodeBlockPlan.ViewportMaxHeight);
        Assert.Equal(416.0, CodeBlockPlan.ScrollerMaxHeight);
    }

    /// <summary>
    ///     A SCPT record's own source of 300 lines is shown whole, as today. Near miss: the same text inline scrolls.
    /// </summary>
    [Fact]
    public void A_script_records_source_of_three_hundred_lines_is_never_capped()
    {
        var source = CodeBlockPlan.For(Lines(300), CodeBlockKind.RecordSource);

        Assert.Equal(300, source.LineCount);
        Assert.False(source.Scrolls);
        Assert.False(source.IsTabStop(insideListRow: false));
        Assert.True(CodeBlockPlan.For(Lines(300), CodeBlockKind.Inline).Scrolls);
    }

    /// <summary>
    ///     Copy copies the text as stored, CRLF kept; a trailing line break is not a line (the stage summary's rule:
    ///     "set x to 1\r\nset y to 2\r\n" is 2 lines). Near miss: counting the trailing break gives 3.
    /// </summary>
    [Fact]
    public void Copy_keeps_crlf_and_a_trailing_break_is_not_a_line()
    {
        const string text = "set x to 1\r\nset y to 2\r\n";

        var plan = CodeBlockPlan.For(text, CodeBlockKind.Inline);

        Assert.Equal(text, plan.CopyText);
        Assert.Equal(2, plan.LineCount);
        Assert.Equal(0, CodeBlockPlan.CountLines(""));
        Assert.Equal(1, CodeBlockPlan.CountLines("SetObjectiveDisplayed VES34Vault 10 1"));
    }

    /// <summary>
    ///     A one-line stage script its producer marked is code; a one-line plain value nobody marked ("55") is not.
    ///     Near miss (N1): a value of several lines nobody marked (FaceGen "Raw Hex") is no code block either, where a
    ///     line break alone made one before the fix pass; a marked but empty value is none.
    /// </summary>
    [Fact]
    public void A_one_line_script_is_code_and_a_one_line_plain_value_is_not()
    {
        Assert.True(CodeBlockPlan.IsCodeValue(true, "SetObjectiveDisplayed VES34Vault 10 1"));
        Assert.False(CodeBlockPlan.IsCodeValue(false, "55"));
        Assert.False(CodeBlockPlan.IsCodeValue(false, null));
        Assert.False(CodeBlockPlan.IsCodeValue(false, "00 0F 1E\n2D 3C 4B"));
        Assert.False(CodeBlockPlan.IsCodeValue(true, ""));
    }

    /// <summary>
    ///     A scrolling block is a tab stop in the Fields panel, never inside the conversation's row (the arrow keys at
    ///     its ends would move the list's selection); a block that does not scroll takes no tab stop anywhere.
    /// </summary>
    [Fact]
    public void Only_a_scrolling_block_in_a_panel_is_a_tab_stop()
    {
        var scrolling = CodeBlockPlan.For(Lines(21), CodeBlockKind.Inline);

        Assert.True(scrolling.IsTabStop(insideListRow: false));
        Assert.False(scrolling.IsTabStop(insideListRow: true));
        Assert.False(CodeBlockPlan.For(Lines(3), CodeBlockKind.Inline).IsTabStop(insideListRow: false));
    }

    /// <summary>
    ///     A stage's script item is labeled by the "Result Script" item before it; a script record's only item by the
    ///     row that opened the list (-1). Near miss: an unnamed item before it is no label.
    /// </summary>
    [Fact]
    public void A_code_item_is_labeled_by_the_named_item_before_it_else_by_its_list()
    {
        Assert.Equal(2, CodeBlockPlan.LabelIndex(StageItemNames, 3));
        Assert.Equal(-1, CodeBlockPlan.LabelIndex(SourceItemNames, 0));
        Assert.Equal(-1, CodeBlockPlan.LabelIndex(UnnamedBeforeNames, 2));
    }

    private static string Lines(int count) =>
        string.Join("\r\n", Enumerable.Range(1, count).Select(line => $"set x to {line}"));
}
