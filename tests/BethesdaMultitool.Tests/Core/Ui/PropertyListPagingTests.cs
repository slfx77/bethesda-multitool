using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The pages and the filter of a long list of the record panel (PropertyListPaging): 100 rows a page, Previous and
///     Next inside the bounds, the range line, and a filter asked of the whole list. Synthetic lists only.
/// </summary>
public sealed class PropertyListPagingTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     A list of exactly 100 rows is one page and gets no controls.
    ///     Near miss: an IsPaged of "at least a page" gives a list of one page a Previous and a Next that do nothing.
    /// </summary>
    [Fact]
    public void Exactly_100_rows_are_one_page_without_controls()
    {
        var paging = PropertyListPaging.For(Places(100));

        Assert.False(paging.IsPaged);
        Assert.Equal(100, paging.RowCount);
        Assert.Equal(1, paging.PageCount);
        Assert.Equal(100, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(0, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(99, 1), paging.PageRows[99]);
        Assert.False(paging.CanGoPrevious);
        Assert.False(paging.CanGoNext);
        Assert.False(paging.GoNext());
        Assert.Equal(0, paging.Page);
        Assert.Equal("1 to 100 of 100", paging.RangeText(English));
    }

    /// <summary>
    ///     101 rows are two pages: 100 rows, then the one left, whose line names one row.
    ///     Near miss: a page count that rounds down has one page and never shows row 101.
    /// </summary>
    [Fact]
    public void Row_101_is_a_second_page_of_one_row()
    {
        var paging = PropertyListPaging.For(Places(101));

        Assert.True(paging.IsPaged);
        Assert.Equal(2, paging.PageCount);
        Assert.Equal(100, paging.PageRows.Count);
        Assert.Equal("1 to 100 of 101", paging.RangeText(English));
        Assert.False(paging.CanGoPrevious);
        Assert.True(paging.CanGoNext);

        Assert.True(paging.GoNext());

        Assert.Equal(new PropertyListRow(100, 1), Assert.Single(paging.PageRows));
        Assert.Equal(101, paging.First);
        Assert.Equal(101, paging.Last);
        Assert.Equal("101 of 101", paging.RangeText(English));
        Assert.True(paging.CanGoPrevious);
        Assert.False(paging.CanGoNext);
    }

    /// <summary>
    ///     Previous and Next stop at the first and the last page and say so, changing nothing.
    ///     Near miss: a Next without the bound shows an empty page 3 of 2; a Previous without it a page -1.
    /// </summary>
    [Fact]
    public void Previous_and_Next_stay_inside_the_pages()
    {
        var paging = PropertyListPaging.For(Places(101));

        Assert.False(paging.GoPrevious());
        Assert.Equal(0, paging.Page);
        Assert.True(paging.GoNext());
        Assert.False(paging.GoNext());
        Assert.Equal(1, paging.Page);
        Assert.Single(paging.PageRows);
        Assert.True(paging.GoPrevious());
        Assert.Equal(0, paging.Page);
        Assert.Equal(new PropertyListRow(0, 1), paging.PageRows[0]);
        Assert.Equal(100, paging.PageRows.Count);
    }

    /// <summary>
    ///     The second page of 1,000 rows is rows 101 to 200, and the tenth, the last, rows 901 to 1,000.
    ///     Near miss: a page that starts at Page * PageSize + 1 as an index skips row 101.
    /// </summary>
    [Fact]
    public void Pages_of_1000_rows_have_their_bounds()
    {
        var paging = PropertyListPaging.For(Places(1000));

        Assert.Equal(10, paging.PageCount);
        Assert.True(paging.GoNext());

        Assert.Equal(101, paging.First);
        Assert.Equal(200, paging.Last);
        Assert.Equal(100, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(100, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(199, 1), paging.PageRows[99]);
        Assert.Equal("101 to 200 of 1,000", paging.RangeText(English));

        for (var page = 2; page < 10; page++)
        {
            Assert.True(paging.GoNext());
        }

        Assert.Equal(9, paging.Page);
        Assert.False(paging.CanGoNext);
        Assert.Equal(100, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(900, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(999, 1), paging.PageRows[99]);
        Assert.Equal("901 to 1,000 of 1,000", paging.RangeText(English));
    }

    /// <summary>
    ///     A list that does not fill its last page (1,331 rows, the size of a region's Locations list): 14 pages, the
    ///     last of 31 rows.
    ///     Near miss: a Last of (Page + 1) * PageSize reads past the list's end on the last page.
    /// </summary>
    [Fact]
    public void A_last_page_holds_what_is_left()
    {
        var paging = PropertyListPaging.For(Places(1331));

        Assert.Equal(14, paging.PageCount);
        for (var page = 1; page < 14; page++)
        {
            Assert.True(paging.GoNext());
        }

        Assert.False(paging.GoNext());
        Assert.Equal(31, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(1300, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(1330, 1), paging.PageRows[30]);
        Assert.Equal("1,301 to 1,331 of 1,331", paging.RangeText(English));
    }

    /// <summary>
    ///     The filter is asked of the whole list and its matches are paged from the first: of 1,000 places every fourth
    ///     is a tavern, so 250 match, in three pages, whatever page was shown before.
    ///     Near miss: a filter asked of the page shown alone finds 25; one that keeps the page shows the last 50.
    /// </summary>
    [Fact]
    public void Filter_reads_the_whole_list_then_pages_its_matches()
    {
        var paging = PropertyListPaging.For(Places(1000));
        Assert.True(paging.GoNext());
        Assert.True(paging.GoNext());

        Assert.True(paging.SetFilter("tavern"));

        Assert.Equal("tavern", paging.Filter);
        Assert.Equal(0, paging.Page);
        Assert.Equal(250, paging.MatchCount);
        Assert.Equal(1000, paging.RowCount);
        Assert.Equal(3, paging.PageCount);
        Assert.Equal(100, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(3, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(399, 1), paging.PageRows[99]);
        Assert.Equal("1 to 100 of 250", paging.RangeText(English));

        Assert.True(paging.GoNext());
        Assert.True(paging.GoNext());

        Assert.False(paging.CanGoNext);
        Assert.Equal(50, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(803, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(999, 1), paging.PageRows[49]);
        Assert.Equal("201 to 250 of 250", paging.RangeText(English));
    }

    /// <summary>
    ///     Emptying the box shows the whole list again from its first page.
    ///     Near miss: spaces taken as a text to find leave "No matches" in a box that looks empty.
    /// </summary>
    [Fact]
    public void An_emptied_filter_shows_the_whole_list_again()
    {
        var paging = PropertyListPaging.For(Places(1000));
        Assert.True(paging.SetFilter("tavern"));
        Assert.True(paging.GoNext());

        Assert.True(paging.SetFilter("   "));

        Assert.Equal("", paging.Filter);
        Assert.Equal(0, paging.Page);
        Assert.Equal(1000, paging.MatchCount);
        Assert.Equal(10, paging.PageCount);
        Assert.Equal(new PropertyListRow(0, 1), paging.PageRows[0]);
        Assert.Equal("1 to 100 of 1,000", paging.RangeText(English));
    }

    /// <summary>
    ///     A filter nothing matches: no rows, one empty page, no Previous or Next, the no-match words, and the controls
    ///     stay (the whole list decides IsPaged) so the box can be changed.
    ///     Near miss: an IsPaged of the matches takes the box away with the text that emptied the list still in it; a
    ///     range line built from the counts reads "0 to 0 of 0".
    /// </summary>
    [Fact]
    public void A_filter_without_matches_shows_no_rows_and_keeps_the_box()
    {
        var paging = PropertyListPaging.For(Places(1000));
        Assert.True(paging.GoNext());

        Assert.True(paging.SetFilter("lighthouse"));

        Assert.Equal(0, paging.MatchCount);
        Assert.Empty(paging.PageRows);
        Assert.Equal(1, paging.PageCount);
        Assert.Equal(0, paging.Page);
        Assert.Equal(0, paging.First);
        Assert.Equal(0, paging.Last);
        Assert.False(paging.CanGoPrevious);
        Assert.False(paging.CanGoNext);
        Assert.False(paging.GoNext());
        Assert.False(paging.GoPrevious());
        Assert.Equal("No matches", paging.RangeText(English));
        Assert.True(paging.IsPaged);
    }

    /// <summary>
    ///     A filter that leaves a page or less keeps the controls and names its rows of its matches.
    ///     Near miss: an IsPaged of the matches removes the box as soon as the filter works.
    /// </summary>
    [Fact]
    public void A_filter_that_leaves_one_page_keeps_the_box()
    {
        var paging = PropertyListPaging.For(Places(120));

        Assert.True(paging.SetFilter("TAVERN"));

        Assert.True(paging.IsPaged);
        Assert.Equal(30, paging.MatchCount);
        Assert.Equal(1, paging.PageCount);
        Assert.Equal(30, paging.PageRows.Count);
        Assert.False(paging.CanGoNext);
        Assert.Equal("1 to 30 of 30", paging.RangeText(English));
    }

    /// <summary>
    ///     The text already set is no change: the page stays (a space typed after the text must not throw the reader
    ///     back to the first page, nor draw the rows again), and an empty box on a list without a filter is none.
    ///     Near miss: a SetFilter that always returns true and resets the page.
    /// </summary>
    [Fact]
    public void The_same_filter_again_changes_nothing()
    {
        var paging = PropertyListPaging.For(Places(1000));
        Assert.False(paging.SetFilter(null));
        Assert.False(paging.SetFilter("  "));
        Assert.True(paging.SetFilter("tavern"));
        Assert.True(paging.GoNext());

        Assert.False(paging.SetFilter(" tavern "));

        Assert.Equal(1, paging.Page);
        Assert.Equal("101 to 200 of 250", paging.RangeText(English));
    }

    /// <summary>
    ///     A row matches by any text it shows: its name, its value, each of its four columns, and for an item of
    ///     several lines each line's name and value; case and the box's outer spaces are ignored.
    ///     Near miss: a filter of the name alone finds no place by its type, no inventory row by its count.
    /// </summary>
    [Theory]
    [InlineData("name")]
    [InlineData("value")]
    [InlineData("col1")]
    [InlineData("col2")]
    [InlineData("col3")]
    [InlineData("col4")]
    [InlineData("line name")]
    [InlineData("line value")]
    public void Filter_reads_every_text_of_a_row(string field)
    {
        var items = Places(120);
        items[70] = field switch
        {
            "name" => new EsmPropertyEntry { Name = "Wayrest Castle", Value = "Palace" },
            "value" => new EsmPropertyEntry { Name = "Capital", Value = "City of Wayrest" },
            "col1" => new EsmPropertyEntry { Col1 = "WayrestKeep", Col2 = "Keep", Col3 = "0001A2B3", Col4 = "1" },
            "col2" => new EsmPropertyEntry { Col1 = "Keep01", Col2 = "Keep of Wayrest", Col3 = "0001A2B3", Col4 = "1" },
            "col3" => new EsmPropertyEntry { Col1 = "Keep01", Col2 = "Keep", Col3 = "wayrest.esp", Col4 = "1" },
            "col4" => new EsmPropertyEntry { Col1 = "Keep01", Col2 = "Keep", Col3 = "0001A2B3", Col4 = "Wayrest" },
            "line name" => new EsmPropertyEntry
            {
                Name = "Sky", IsLineGroup = true,
                SubItems = [new EsmPropertyEntry { Name = "Wayrest dawn", Value = "#102030" }]
            },
            "line value" => new EsmPropertyEntry
            {
                Name = "Sky", IsLineGroup = true,
                SubItems = [new EsmPropertyEntry { Name = "Dawn", Value = "over Wayrest" }]
            },
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, null)
        };
        var paging = PropertyListPaging.For(items);

        Assert.True(paging.SetFilter("  wAYREST "));

        Assert.Equal("wAYREST", paging.Filter);
        Assert.Equal(new PropertyListRow(70, 1), Assert.Single(paging.PageRows));
        Assert.Equal("1 of 1", paging.RangeText(English));
    }

    /// <summary>
    ///     A code block is on the row of the item that labels it (the row with its Copy): the pair is one row, so the
    ///     hundredth row takes its block with it and the next page opens with the item after the block.
    ///     Near miss: pages of items put the block at the top of page 2, away from its label.
    /// </summary>
    [Fact]
    public void A_code_block_stays_on_the_page_of_its_label()
    {
        var items = Places(99);
        items.Add(new EsmPropertyEntry { Name = "Result Script", Value = "2 lines" });
        items.Add(new EsmPropertyEntry { Value = "set stage to 20\nreturn", IsCode = true });
        items.AddRange(Places(60));
        var paging = PropertyListPaging.For(items);

        Assert.Equal(161, items.Count);
        Assert.Equal(160, paging.RowCount);
        Assert.Equal(100, paging.PageRows.Count);
        Assert.Equal(new PropertyListRow(99, 2), paging.PageRows[99]);

        Assert.True(paging.GoNext());

        Assert.Equal(new PropertyListRow(101, 1), paging.PageRows[0]);
        Assert.Equal("101 to 160 of 160", paging.RangeText(English));
    }

    /// <summary>
    ///     The filter keeps a label and its block together, whichever of the two holds the text.
    ///     Near miss: a filter of items shows a block without its label, or a label whose Copy has no block.
    /// </summary>
    [Theory]
    [InlineData("result script")]
    [InlineData("set stage")]
    public void Filter_keeps_a_code_block_with_its_label(string text)
    {
        var items = Places(120);
        items.Insert(40, new EsmPropertyEntry { Name = "Result Script", Value = "2 lines" });
        items.Insert(41, new EsmPropertyEntry { Value = "set stage to 20\nreturn", IsCode = true });
        var paging = PropertyListPaging.For(items);

        Assert.True(paging.SetFilter(text));

        Assert.Equal(new PropertyListRow(40, 2), Assert.Single(paging.PageRows));
    }

    /// <summary>
    ///     Rows, not items, decide the pages: 99 items, a label and its block are 101 items in 100 rows, one page.
    ///     Near miss: an IsPaged of the item count gives this list a second page that is empty.
    /// </summary>
    [Fact]
    public void A_label_and_its_block_count_as_one_row()
    {
        var items = Places(99);
        items.Add(new EsmPropertyEntry { Name = "Result Script", Value = "1 line" });
        items.Add(new EsmPropertyEntry { Value = "return", IsCode = true });

        var paging = PropertyListPaging.For(items);

        Assert.Equal(101, items.Count);
        Assert.Equal(100, paging.RowCount);
        Assert.False(paging.IsPaged);
        Assert.Equal(new PropertyListRow(99, 2), paging.PageRows[99]);
    }

    /// <summary>
    ///     A block that opens the list (its label is the list's own row) or follows another block is a row of its own.
    ///     Near miss: a block that joins any item before it pairs two blocks and loses the second one's row.
    /// </summary>
    [Fact]
    public void A_block_without_an_item_before_it_is_its_own_row()
    {
        var paging = PropertyListPaging.For(
        [
            new EsmPropertyEntry { Value = "scn Opening", IsCode = true },
            new EsmPropertyEntry { Name = "Result Script", Value = "1 line" },
            new EsmPropertyEntry { Value = "return", IsCode = true },
            new EsmPropertyEntry { Value = "0A 0B", IsCode = true }
        ]);

        Assert.Equal(3, paging.RowCount);
        Assert.Equal(new PropertyListRow(0, 1), paging.PageRows[0]);
        Assert.Equal(new PropertyListRow(1, 2), paging.PageRows[1]);
        Assert.Equal(new PropertyListRow(3, 1), paging.PageRows[2]);
    }

    /// <summary>
    ///     The panel's rule for a code block, which the pages share with the drawing: a value alone, marked as code and
    ///     not empty. A name, a link or a column makes it an ordinary row; so does a value nobody marked.
    /// </summary>
    [Fact]
    public void A_code_block_is_a_marked_value_alone()
    {
        Assert.True(PropertyListPaging.IsCodeBlock(new EsmPropertyEntry { Value = "return", IsCode = true }));
        Assert.False(PropertyListPaging.IsCodeBlock(new EsmPropertyEntry { Value = "return" }));
        Assert.False(PropertyListPaging.IsCodeBlock(new EsmPropertyEntry { Value = "", IsCode = true }));
        Assert.False(PropertyListPaging.IsCodeBlock(
            new EsmPropertyEntry { Name = "Result Script", Value = "return", IsCode = true }));
        Assert.False(PropertyListPaging.IsCodeBlock(
            new EsmPropertyEntry { Value = "return", IsCode = true, Col4 = "1" }));
        Assert.False(PropertyListPaging.IsCodeBlock(
            new EsmPropertyEntry { Value = "return", IsCode = true, LinkedFormId = 0x0001A2B3 }));
    }

    /// <summary>
    ///     Places 1 to <paramref name="count" />, each a named row; every fourth is a tavern town, the rest dungeons.
    /// </summary>
    private static List<EsmPropertyEntry> Places(int count) =>
    [
        .. Enumerable.Range(1, count).Select(number => new EsmPropertyEntry
        {
            Name = $"Place {number}",
            Value = number % 4 == 0 ? "Town (Tavern)" : "Dungeon"
        })
    ];
}
