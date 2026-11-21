using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Source pins for what cannot run headless in R2-3 (App/** is not compiled for net10.0; the plans are tested in
///     RowBandPlanTests and QuestViewBandsTests): lines that run one under another are banded, a navigation tree
///     never. The conversation bands a row by its number and its inner lines from that shade, one square shape; the
///     footer's topics, the follow-ups, Details' grids and When lines, the Quest view and its facts by visible line;
///     every band is painted in its own element's theme, never the application's.
/// </summary>
public sealed class RowBandSourceContractTests
{
    private static readonly string[] BandFiles =
        ["DialogueConversationBuilder.cs", "DialogueTreeRenderer.cs", "QuestSummaryView.xaml.cs"];

    /// <summary>
    ///     A row's band comes from RowBandPlan.ByNumber of its own number, inserted at index 0 after phase 0 cleared
    ///     the root (a recycled container keeps no band of its row before), in both branches; the inner lines in
    ///     phase 1 over square bands; an opened row with nothing below its line keeps its band to the bottom. Near
    ///     miss: a band read from the container's index, or set on the root's Background, or a reply button
    ///     carrying the band as its own Background.
    /// </summary>
    [Fact]
    public void Conversation_rows_are_banded_by_their_number_in_one_shape()
    {
        var builder = SourceContract.ReadAppSource("DialogueConversationBuilder.cs");
        var phase0 = SourceContract.Extract(builder, "private static void FillPhase0(",
            "private static void AddRowBand(");
        SourceContract.AssertOrderIgnoringWhitespace(phase0, "root.Children.Clear();",
            "AddRowBand(root, row, opened, fill);");
        Assert.Equal(2, SourceContract.CountOccurrences(phase0, "AddRowBand(root, row, opened, fill);"));
        Assert.DoesNotContain("root.Background", builder, StringComparison.Ordinal);
        Assert.DoesNotContain("control.Background", builder, StringComparison.Ordinal);

        var band = SourceContract.Extract(builder, "private static void AddRowBand(",
            "private static void FillPhase1(");
        SourceContract.AssertOrderIgnoringWhitespace(band, "RowBandPlan.ByNumber(row.Number, 0).Row",
            "BandBrushes.Paint(band);", "root.Children.Insert(0, band);");
        SourceContract.AssertContainsIgnoringWhitespace("BandInnerLines(panel, row.Number, callbacks.Columns.Number);",
            SourceContract.Extract(builder, "private static void FillPhase1(", "private static void BandInnerLines("));
        SourceContract.AssertContainsIgnoringWhitespace("RowBandPlan.ByNumber(rowNumber, lines.Count).Inner",
            SourceContract.Extract(builder, "private static void BandInnerLines(", "internal static void BandLines("));
        SourceContract.AssertContainsIgnoringWhitespace("fill.CloseBand(root);",
            SourceContract.Extract(builder, "public static void FillRow(", "public static void RefillRow("));
    }

    /// <summary>
    ///     The footer's unlocked topics and loop-back list and the follow-ups are banded by visible line (BandLines);
    ///     Details' grids and its full When by visible line; the Quest view on the band of its item template, taken off
    ///     on every fill, filling the whole item (an item style of no padding, the row's root taking it), and its facts
    ///     grid. Near misses: the band on the item container's Background, which the default item template does not
    ///     draw (build 40R's window: no stage band, fix pass C8); the band on the Quest row's root (shorter than its
    ///     item).
    /// </summary>
    [Fact]
    public void Lists_of_lines_are_banded_by_visible_line()
    {
        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        Assert.Equal(2, SourceContract.CountOccurrences(viewer, "DialogueConversationBuilder.BandLines("));
        SourceContract.AssertContainsIgnoringWhitespace("BandLines(panel);",
            SourceContract.Extract(SourceContract.ReadAppSource("DialogueConversationBuilder.cs"),
                "public static StackPanel? BuildFollowUps(", "public static List<InfoDialogueNode> FollowUpNodes("));

        var renderer = SourceContract.ReadAppSource("DialogueTreeRenderer.cs");
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.Extract(renderer,
                "public static Grid BuildDetailGrid(", "public static TextBlock CreateSecondaryLabel("),
            "lines.Add((row, BandLineKind.Line));", "lines.Add((row, BandLineKind.Surface));",
            "AddBands(detailGrid, lines);", "RowBandPlan.ByVisibleLine(", "BandBrushes.Paint(band);");
        Assert.Equal(2, SourceContract.CountOccurrences(renderer, "banded: true);"));

        var quest = SourceContract.ReadAppSource("QuestSummaryView.xaml.cs");
        SourceContract.AssertOrderIgnoringWhitespace(quest, "_bands = QuestViewBands.For(summary.Rows);",
            "item.Children[0] is not Border band || item.Children[1] is not Grid root",
            "root.Children.Clear();", "band.ClearValue(Border.BackgroundProperty);", "_bands[args.ItemIndex]",
            "band.Background = BandBrushes.For(band);", "root.Children.Add(row.Kind switch");
        Assert.DoesNotContain("ItemContainer.Background", quest, StringComparison.Ordinal);
        Assert.DoesNotContain("root.Background", quest, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("RowBandPlan.IsShadedOrdinal(i)", quest);
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.ReadAppSource("QuestSummaryView.xaml"),
            "<ListView.ItemContainerStyle>",
            "<Style TargetType=\"ListViewItem\" BasedOn=\"{StaticResource DefaultListViewItemStyle}\">",
            "<Setter Property=\"Padding\" Value=\"0\" />",
            "<Setter Property=\"HorizontalContentAlignment\" Value=\"Stretch\" />",
            "<Setter Property=\"VerticalContentAlignment\" Value=\"Stretch\" />", "<DataTemplate>", "<Grid>",
            "<Border x:Name=\"RowBand\" IsHitTestVisible=\"False\" />",
            "<Grid x:Name=\"RowRoot\" Padding=\"16,0,12,0\" VerticalAlignment=\"Center\" />");
    }

    /// <summary>
    ///     The band follows its element's own theme (the app's theme setting is the content root's RequestedTheme):
    ///     picked by ActualTheme from AppColorContrast.TextFillColorPrimary, repainted on Loaded and on
    ///     ActualThemeChanged; the application's resources are read only under High Contrast. Near miss: the band
    ///     read from Application.Current.Resources in any theme (invisible on a light pane on a dark system).
    /// </summary>
    [Fact]
    public void A_band_follows_its_own_elements_theme()
    {
        var brushes = SourceContract.ReadAppSource("BandBrushes.cs");
        SourceContract.AssertOrderIgnoringWhitespace(brushes, "band.Background = For(band);",
            "band.Loaded += (_, _) => band.Background = For(band);",
            "band.ActualThemeChanged += (_, _) => band.Background = For(band);");
        SourceContract.AssertOrderIgnoringWhitespace(brushes, "if (Accessibility.HighContrast &&",
            "Application.Current.Resources[\"TextFillColorPrimaryBrush\"]",
            "AppColorContrast.TextFillColorPrimary(", "element.ActualTheme == ElementTheme.Light");
        foreach (var file in BandFiles)
        {
            Assert.DoesNotContain("BandBrush()", SourceContract.ReadAppSource(file), StringComparison.Ordinal);
        }
    }
}
