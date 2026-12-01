using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The lines of a Fallout message file as <c>classic text</c> and the Assets table show them (F12-TEXT): every entry
///     in file order, a repeated number's later copies labeled by their ordinal, the speech field apart from the text, a
///     text's stored line ends kept; the filter by label, speech field or text, ignoring case; and the row's accessible
///     name. Every expected value is read off the fixture text by hand.
/// </summary>
public sealed class FalloutMessageLineTests
{
    /// <summary>
    ///     FalloutRecordFixtures.TwinMessages (100 twice, a speech field on 101, a text that begins with a bracket), then
    ///     an entry whose text spans two stored lines.
    /// </summary>
    private const string Messages = FalloutRecordFixtures.TwinMessages + "\r\n{103}{}{First line\r\n   second line}";

    [Fact]
    public void EveryEntryStandsInFileOrderWithItsCopyLabel()
    {
        // Near misses: the file's lookup (FalloutMessageFile.Parse) keeps 100 once, as "One again", and drops the first
        // copy; a line-oriented reader loses 103's second line; the speech field read into the text ("[ tw_101 ]Two").
        var lines = Lines();

        Assert.Equal(
        [
            new FalloutMessageLine("100", "", "One"),
            new FalloutMessageLine("101", "tw_101", "Two"),
            new FalloutMessageLine("100 (2nd)", "", "One again"),
            new FalloutMessageLine("102", "", "[laughs] Hi"),
            new FalloutMessageLine("103", "", "First line\r\n   second line")
        ], lines);
    }

    [Fact]
    public void AThirdCopyIsLabeledByItsOrdinal()
    {
        var lines = FalloutMessageLine.Of(FalloutMessageFile.ReadEntries(
            Encoding.Latin1.GetBytes("{7}{}{a}{7}{}{b}{7}{}{c}{11}{}{d}")));

        Assert.Equal(["7", "7 (2nd)", "7 (3rd)", "11"], lines.Select(static line => line.Number));
    }

    [Theory]
    [InlineData("tw_", new[] { "101" })]
    [InlineData("2nd", new[] { "100 (2nd)" })]
    [InlineData("one", new[] { "100", "100 (2nd)" })]
    [InlineData("SECOND", new[] { "103" })]
    [InlineData("[laughs]", new[] { "102" })]
    [InlineData("10", new[] { "100", "101", "100 (2nd)", "102", "103" })]
    [InlineData("zzz", new string[0])]
    public void TheFilterKeepsTheLinesWhoseLabelSpeechOrTextHoldsIt(string filter, string[] expected)
    {
        // Near misses: a case-sensitive match ("one" would keep nothing, "SECOND" nothing); a text-only match ("tw_"
        // and "2nd" would keep nothing); a filter that drops the label (the "10" row would keep only 101, through its speech field).
        var kept = FalloutMessageLine.Filter(Lines(), filter);

        Assert.Equal(expected, kept.Select(static line => line.Number));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoFilterKeepsTheListItself(string? filter)
    {
        var lines = Lines();

        Assert.Same(lines, FalloutMessageLine.Filter(lines, filter));
    }

    [Fact]
    public void AFilterIsTrimmedBeforeItIsMatched()
    {
        // " Hi " holds spaces no entry has on both sides; trimmed, it keeps 102. Near miss: the untrimmed filter keeps
        // nothing.
        Assert.Equal(["102"], FalloutMessageLine.Filter(Lines(), " Hi ").Select(static line => line.Number));
    }

    [Fact]
    public void TheRowIsNamedByWhatItShows()
    {
        // Near miss: the record's own ToString, which names the type and every property.
        var lines = Lines();

        Assert.Equal("100, One", lines[0].ToString());
        Assert.Equal("101, tw_101, Two", lines[1].ToString());
        Assert.Equal("100 (2nd), One again", lines[2].ToString());
    }

    private static IReadOnlyList<FalloutMessageLine> Lines()
    {
        return FalloutMessageLine.Of(FalloutMessageFile.ReadEntries(Encoding.Latin1.GetBytes(Messages)));
    }
}
