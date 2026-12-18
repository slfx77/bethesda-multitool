using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Source pins for what cannot run headless in R2-1 (App/** is not compiled for net10.0; the plan itself is tested
///     in CodeBlockPlanTests): every code site reads the one code face (App.xaml AppCodeFontFamily) and no literal
///     "Consolas" is left in them; the Records and Dialogue tabs draw scripts through CodeBlockView from its plan;
///     CreateFormIdLink honors its monospace parameter and the Details grid asks for the body face; the block's
///     scroller takes its tab stop from the plan; and the Dialogue tab's block is built as inside a list row.
/// </summary>
public sealed class CodeBlockSourceContractTests
{
    /// <summary>
    ///     No "Consolas" in the code (comments not counted) of the Dialogue tab's renderer or the Quest view; the
    ///     record panel keeps it, as at HEAD, only where nothing is code: the Advanced values, an unmarked value of
    ///     several lines (FaceGen "Raw Hex", N1); the record breakdown cards left with the Overview's move onto Shared's
    ///     OverviewView (LAYOUT-OVERVIEW); and the
    ///     panel never puts the code face on a value itself (CodeBlockView draws every block). Near miss: HEAD's
    ///     literal at the panel's declared code row.
    /// </summary>
    [Fact]
    public void Code_sites_read_the_one_code_face()
    {
        Assert.Equal(0, SourceContract.CountOccurrences(CodeOnly(SourceContract.ReadAppSource(
            "DialogueTreeRenderer.cs")), "Consolas"));
        Assert.Equal(0, SourceContract.CountOccurrences(CodeOnly(SourceContract.ReadAppSource(
            "QuestSummaryView.xaml.cs")), "Consolas"));
        var panel = CodeOnly(SourceContract.ReadAppSource("PropertyPanelBuilder.cs"));
        Assert.Equal(2, SourceContract.CountOccurrences(panel, "FontFamily(\"Consolas\")"));
        Assert.Equal(1, SourceContract.CountOccurrences(SourceContract.Extract(panel,
            "private static void AddSourceSection(", "private static void AddListSection("),
            "FontFamily(\"Consolas\")"));
        Assert.Equal(1, SourceContract.CountOccurrences(SourceContract.Extract(panel,
            "private static void AddValueOnlySubItem(", "private static void AddCodeSubItem("),
            "FontFamily(\"Consolas\")"));
        Assert.Equal(0, SourceContract.CountOccurrences(panel, "CodeBlockView.CodeFontFamily"));

        var view = SourceContract.ReadAppSource("CodeBlockView.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "(FontFamily)Application.Current.Resources[\"AppCodeFontFamily\"]", view);
        SourceContract.AssertContainsIgnoringWhitespace(
            "Style = (Style)Application.Current.Resources[\"AppCodeBlockStyle\"],", view);
        SourceContract.AssertContainsIgnoringWhitespace("IsTabStop = plan.IsTabStop(insideListRow)", view);
        SourceContract.AssertContainsIgnoringWhitespace("IsTextSelectionEnabled = !insideListRow", view);
        SourceContract.AssertContainsIgnoringWhitespace("ClipboardHelper.CopyText(text)", view);
        SourceContract.AssertContainsIgnoringWhitespace("MinHeight = 24,", view);
        SourceContract.AssertContainsIgnoringWhitespace("content.PointerWheelChanged += PassVerticalWheel;", view);
        Assert.Equal(0, SourceContract.CountOccurrences(CodeOnly(view), "Clipboard.SetContent"));
        SourceContract.AssertContainsIgnoringWhitespace("TextWrapping = TextWrapping.NoWrap,", view);
        SourceContract.AssertContainsIgnoringWhitespace("Margin = new Thickness(CodeBlockPlan.Indent, 4, 0, 8),",
            view);
    }

    /// <summary>
    ///     The record panel draws a code row and a code sub-item through CodeBlockView (no band behind the block); the
    ///     Details grid draws a script row as a block inside the list row and asks the link factory for the body
    ///     face. Near miss: HEAD's createLink(..., 12, true).
    /// </summary>
    [Fact]
    public void Scripts_are_drawn_by_the_code_block_view()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        var simple = SourceContract.Extract(panel, "private static void AddSimpleRow(",
            "private static void AddOpenInDialogueLink(");
        SourceContract.AssertOrderIgnoringWhitespace(simple, "else if (prop.IsCode && prop.Value.Length > 0)",
            "CodeBlockView.BuildCopyButton(plan, prop.Name, RecordCodeBlockId);",
            "CodeBlockView.Build(plan, prop.Name, RecordCodeBlockId, insideListRow: false);");
        var subItems = SourceContract.Extract(panel, "private static Grid BuildSubItemsGrid(",
            "private static void AddMultiColumnSubItem(");
        SourceContract.AssertOrderIgnoringWhitespace(subItems, "if (IsValueOnlyCode(sub))",
            "AddCodeSubItem(subItemsGrid, items, subIndex, subRow, prop);", "continue;", "var rowBand = new Border();");

        var grid = SourceContract.Extract(SourceContract.ReadAppSource("DialogueTreeRenderer.cs"),
            "public static Grid BuildDetailGrid(", "public static TextBlock CreateSecondaryLabel(");
        Assert.Equal(0, SourceContract.CountOccurrences(grid, ", 12, true)"));
        Assert.Equal(2, SourceContract.CountOccurrences(grid, ", 12, false)"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "CodeBlockView.Build(plan, entry.Label, DialogueCodeBlockId, insideListRow);", grid);
        SourceContract.AssertContainsIgnoringWhitespace("if (entry.Code == CodeRole.Phrase)", grid);
    }

    /// <summary>Source text without its comments (a line's text from "//" on): a pin counts code only.</summary>
    private static string CodeOnly(string source) => string.Join('\n', source.Split('\n')
        .Select(line => line.Contains("//", StringComparison.Ordinal) ? line[..line.IndexOf("//",
            StringComparison.Ordinal)] : line));

    /// <summary>
    ///     CreateFormIdLink sets the code face only when asked (the World map's form IDs); the body face otherwise.
    ///     Near miss: HEAD's unconditional FontFamily("Consolas") in its initializer.
    /// </summary>
    [Fact]
    public void The_link_factory_honors_its_monospace_parameter()
    {
        var factory = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.Display.cs"),
            "private HyperlinkButton CreateFormIdLink(", "private static Style BuildInlineLinkStyle()");

        Assert.Equal(0, SourceContract.CountOccurrences(CodeOnly(factory), "Consolas"));
        SourceContract.AssertOrderIgnoringWhitespace(factory, "if (monospace)",
            "textBlock.FontFamily = CodeBlockView.CodeFontFamily;");
    }
}
