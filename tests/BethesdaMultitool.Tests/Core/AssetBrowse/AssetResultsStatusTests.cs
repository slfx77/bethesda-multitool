using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins Explore > Assets' one status line through the application's own English resources: the short count, the
///     checked part, the console census in short, and the line and tooltip that join them (design-claude's shape of
///     December 21, 2026).
/// </summary>
public sealed class AssetResultsStatusTests
{
    private static readonly EnglishResourceCatalog English = new(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     The count says the rows, and the rows shown of them only while something hides some. Near miss: the text the
    ///     line held before ("1,204 of 181,963 items shown · 0 files excluded by the type filter"), which said both counts
    ///     and the excluded files every time.
    /// </summary>
    [Theory]
    [InlineData(181963, 181963, "181,963 items")]
    [InlineData(1204, 181963, "1,204 of 181,963 items")]
    [InlineData(1, 1, "1 item")]
    [InlineData(0, 0, "0 items")]
    [InlineData(0, 12, "0 of 12 items")]
    public void Count_SaysTheRowsShownOnlyWhileSomeAreHidden(int shown, int total, string expected)
    {
        Assert.Equal(expected, AssetResultsStatus.Count(English, shown, total));
    }

    /// <summary>The checked part is the count and the size added up, and there is none while nothing is checked.</summary>
    [Fact]
    public void Checked_SaysTheCountAndTheSize()
    {
        Assert.Null(AssetResultsStatus.Checked(English, 0, 0));
        Assert.Equal("12 checked, 4.1 MB", AssetResultsStatus.Checked(English, 12, 4_299_162));
        Assert.Equal("1 checked, 512 B", AssetResultsStatus.Checked(English, 1, 512));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetResultsStatus.Checked(English, -1, 0));
    }

    /// <summary>
    ///     The census in short names only the counts that are there; a PC source (nothing in console form) has none.
    ///     Near miss: the census's whole sentence, which named the models of every form and each DDX kind.
    /// </summary>
    [Fact]
    public void Census_NamesOnlyTheCountsThatAreThere()
    {
        Assert.Equal("412 console models, 96 DDX textures",
            AssetResultsStatus.Census(English, new AssetConsoleCensusSummary(20542, 412, 96, 50, 40, 6, 0)));
        Assert.Equal("96 DDX textures, 3 not read",
            AssetResultsStatus.Census(English, new AssetConsoleCensusSummary(20542, 0, 96, 96, 0, 0, 3)));
        Assert.Null(AssetResultsStatus.Census(English, new AssetConsoleCensusSummary(20542, 0, 0, 0, 0, 0, 0)));
    }

    /// <summary>The line joins the parts in order on one line and leaves an empty part out; the tooltip puts each on its own.</summary>
    [Fact]
    public void LineAndToolTip_JoinThePartsThatHoldText()
    {
        string?[] parts = ["1,204 of 181,963 items", null, "12 checked, 4.1 MB", string.Empty, "96 DDX textures"];

        Assert.Equal("1,204 of 181,963 items · 12 checked, 4.1 MB · 96 DDX textures", AssetResultsStatus.Line(parts));
        Assert.Equal("1,204 of 181,963 items\n12 checked, 4.1 MB\n96 DDX textures", AssetResultsStatus.ToolTip(parts));
        Assert.Equal(string.Empty, AssetResultsStatus.Line([null, string.Empty]));
    }
}
