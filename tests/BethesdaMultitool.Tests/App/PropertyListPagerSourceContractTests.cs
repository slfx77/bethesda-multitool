using System.Globalization;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The record panel's long lists in the App, which no test can load: the panel draws a list through
///     PropertyListPaging (whose pages and filter PropertyListPagingTests drives without a window), and the pager's
///     controls ask that class and nothing else. Source pins, kept to the wiring.
/// </summary>
public sealed class PropertyListPagerSourceContractTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static readonly string[] ControlIds =
        ["Records.List.Filter", "Records.List.Previous", "Records.List.Next", "Records.List.Range"];

    /// <summary>
    ///     A list is drawn from the paging's rows: whole when it is one page, else under the pager, whose redraw
    ///     forgets the rows that left before it draws the page and plans the bands again. The cap of 1,000 rows and
    ///     its "showing first" line are gone.
    /// </summary>
    [Fact]
    public void A_list_draws_the_rows_of_the_page_shown()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");

        Assert.DoesNotContain("MaxRenderedSubItems", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("showing first", panel, StringComparison.Ordinal);
        var list = SourceContract.Extract(panel, "private static Grid BuildSubItemsGrid(",
            "private static int AddListRow(");
        SourceContract.AssertOrderIgnoringWhitespace(list,
            "var paging = PropertyListPaging.For(prop.SubItems!);",
            "if (!paging.IsPaged)",
            "AddPage(0);",
            "return subItemsGrid;",
            "new PropertyListPager(paging, prop.Name,",
            "bands.Forget(innerBands);",
            "innerBands.Clear();",
            "AddPage(1);",
            "bands.Apply();",
            "subItemsGrid.Children.Add(pager.View);",
            "foreach (var row in paging.PageRows)");
        var row = SourceContract.Extract(panel, "private static int AddListRow(",
            "private static void AddMultiColumnSubItem(");
        SourceContract.AssertOrderIgnoringWhitespace(row,
            "var renderCount = row.FirstItem + row.ItemCount;",
            "for (var subIndex = row.FirstItem; subIndex < renderCount; subIndex++)",
            "return subRow;");
    }

    /// <summary>
    ///     The box, Previous and Next hand their change to the paging and draw again only when it reports one; the
    ///     line and the buttons' state are read from it. Each control has its AutomationId.
    /// </summary>
    [Fact]
    public void The_controls_ask_the_paging()
    {
        var pager = SourceContract.ReadAppSource("PropertyListPager.cs");

        Assert.Contains("_filter.TextChanged += (_, _) => Show(_paging.SetFilter(_filter.Text));", pager,
            StringComparison.Ordinal);
        Assert.Contains("_previous.Click += (_, _) => Show(_paging.GoPrevious());", pager, StringComparison.Ordinal);
        Assert.Contains("_next.Click += (_, _) => Show(_paging.GoNext());", pager, StringComparison.Ordinal);
        var show = SourceContract.Extract(pager, "private void Show(bool changed)", "private void ShowState()");
        SourceContract.AssertOrderIgnoringWhitespace(show, "if (!changed)", "return;", "_showPage();", "ShowState();");
        Assert.Contains("_range.Text = _paging.RangeText(Strings.Display);", pager, StringComparison.Ordinal);
        Assert.Contains("_previous.IsEnabled = _paging.CanGoPrevious;", pager, StringComparison.Ordinal);
        Assert.Contains("_next.IsEnabled = _paging.CanGoNext;", pager, StringComparison.Ordinal);
        foreach (var id in ControlIds)
        {
            Assert.Equal(1, SourceContract.CountOccurrences(pager, $"\"{id}\""));
        }
    }

    /// <summary>
    ///     Every word of the controls is a resource the pager names and the English catalog holds (a key it lacks comes
    ///     back as the key itself), and each control's name ends with its list's name.
    /// </summary>
    [Theory]
    [InlineData("PropertyPanel_ListFilter", "Filter")]
    [InlineData("PropertyPanel_ListFilterName", "Filter Locations")]
    [InlineData("PropertyPanel_ListPrevious", "Previous")]
    [InlineData("PropertyPanel_ListPreviousName", "Previous page of Locations")]
    [InlineData("PropertyPanel_ListNext", "Next")]
    [InlineData("PropertyPanel_ListNextName", "Next page of Locations")]
    public void The_controls_words_are_resources(string key, string expected)
    {
        var pager = SourceContract.ReadAppSource("PropertyListPager.cs");

        Assert.Contains($"\"{key}\"", pager, StringComparison.Ordinal);
        Assert.Equal(expected, English.Format(key, "Locations"));
    }
}
