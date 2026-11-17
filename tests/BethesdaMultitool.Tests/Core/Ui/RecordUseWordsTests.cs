using System.Globalization;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The words of a browser tree row through the application's own English resources (design P3 sections 3.1 and
///     3.3): the detail "VES34Vault &#183; Used 32", the count column's digits, the count's words for a screen reader
///     and a type row's tooltip. The separator is U+00B7, written as an escape here.
/// </summary>
public sealed class RecordUseWordsTests
{
    // U+00B7 between spaces, built from its code so no literal non-ASCII character is written.
    private static readonly string Dot = " " + (char)0x00B7 + " ";

    private static readonly CultureInfo UnitedStates = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Germany = CultureInfo.GetCultureInfo("de-DE");

    private static readonly string[] ThreeTools =
    [
        "REPA",
        "PROB",
        "LOCK",
        "PROB"
    ];

    private static readonly string[] OneTopicType =
    [
        "DIAL"
    ];

    private static readonly string[] NoSignature =
    [
        "",
        " "
    ];

    /// <summary>
    ///     The design's two examples, and each part alone. Near misses: today's "(VES34Vault) [Use 32]", "Count"
    ///     where "Placed" is meant, a separator left over when the identity is missing.
    /// </summary>
    [Fact]
    public void Detail_JoinsIdentityPlacedAndUsed()
    {
        var english = ApplicationStrings.Create(UnitedStates);

        Assert.Equal("VES34Vault" + Dot + "Used 32", RecordUseWords.Detail("VES34Vault", 0, 32, english));
        Assert.Equal("mudcrab_unique" + Dot + "Placed 1", RecordUseWords.Detail("mudcrab_unique", 1, 0, english));
        Assert.Equal("a" + Dot + "Placed 2" + Dot + "Used 3", RecordUseWords.Detail("a", 2, 3, english));
        Assert.Equal("Used 1,200", RecordUseWords.Detail(null, 0, 1200, english));
        Assert.Equal("0x00012345", RecordUseWords.Detail(" 0x00012345 ", 0, 0, english));
        Assert.Null(RecordUseWords.Detail("  ", 0, 0, english));
    }

    /// <summary>
    ///     The count column holds the digits alone, grouped by the display culture. Near miss: "(23,693)".
    /// </summary>
    [Fact]
    public void CountText_IsTheNumberAlone()
    {
        Assert.Equal("23,693", RecordUseWords.CountText(23693, ApplicationStrings.Create(UnitedStates)));
        Assert.Equal("23.693", RecordUseWords.CountText(23693, ApplicationStrings.Create(Germany)));
        Assert.Equal("0", RecordUseWords.CountText(0, ApplicationStrings.Create(UnitedStates)));
    }

    /// <summary>
    ///     The count in words names what it counts, singular for one (the review's note: never "3 items"). Near
    ///     misses: "1 records", the noun of another tree, the digits alone.
    /// </summary>
    [Theory]
    [InlineData(3, TreeCountNoun.Responses, "3 responses")]
    [InlineData(1, TreeCountNoun.Responses, "1 response")]
    [InlineData(17, TreeCountNoun.Topics, "17 topics")]
    [InlineData(1, TreeCountNoun.Topics, "1 topic")]
    [InlineData(1, TreeCountNoun.Records, "1 record")]
    [InlineData(23693, TreeCountNoun.Records, "23,693 records")]
    [InlineData(0, TreeCountNoun.Records, "0 records")]
    [InlineData(35, TreeCountNoun.Entries, "35 entries")]
    [InlineData(1, TreeCountNoun.Entries, "1 entry")]
    internal void CountWords_NameWhatTheyCount(int count, TreeCountNoun noun, string expected)
    {
        Assert.Equal(expected, RecordUseWords.CountWords(count, noun, ApplicationStrings.Create(UnitedStates)));
    }

    /// <summary>
    ///     A type row's tooltip names its signatures once each, in the order given; none known gives no tooltip.
    ///     Near miss: a tooltip "Record type: " with nothing after it.
    /// </summary>
    [Fact]
    public void TypeTooltip_NamesTheSignatures()
    {
        var english = ApplicationStrings.Create(UnitedStates);

        Assert.Equal("Record type: DIAL", RecordUseWords.TypeTooltip(OneTopicType, english));
        Assert.Equal("Record type: REPA, PROB, LOCK", RecordUseWords.TypeTooltip(ThreeTools, english));
        Assert.Null(RecordUseWords.TypeTooltip(NoSignature, english));
        Assert.Null(RecordUseWords.TypeTooltip(Array.Empty<string>(), english));
    }
}
