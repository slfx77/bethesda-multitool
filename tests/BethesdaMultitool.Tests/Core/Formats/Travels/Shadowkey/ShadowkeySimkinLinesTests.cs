using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The record line rule and the one-line form (<see cref="ShadowkeySimkinLines" />) on hand-written texts: a CR LF,
///     a lone CR and a lone LF each end one line, while the reader's own token line counts LF only. Every expected value
///     is the fixture's own literal, counted by hand.
/// </summary>
public sealed class ShadowkeySimkinLinesTests
{
    /// <summary>The line starts of <c>a CR b CR LF c LF d</c>.</summary>
    private static readonly int[] MixedStarts = [0, 2, 5, 7];

    /// <summary>The line starts of the empty text.</summary>
    private static readonly int[] EmptyStarts = [0];

    /// <summary>
    ///     <c>"a\rb\r\nc\nd"</c>: starts 0, 2, 5, 7; offsets 0, 2, 5, 7 are lines 1 to 4; offsets 3 and 4 (the CR LF pair)
    ///     are line 2. Catches: LF only (a lone CR ends no line: three starts); a CR LF counted as two line ends (five).
    /// </summary>
    [Fact]
    public void EveryKindOfLineEndEndsALine()
    {
        var starts = ShadowkeySimkinLines.Starts("a\rb\r\nc\nd");

        Assert.Equal(MixedStarts, starts);
        Assert.Equal(1, ShadowkeySimkinLines.LineOf(starts, 0));
        Assert.Equal(2, ShadowkeySimkinLines.LineOf(starts, 2));
        Assert.Equal(3, ShadowkeySimkinLines.LineOf(starts, 5));
        Assert.Equal(4, ShadowkeySimkinLines.LineOf(starts, 7));
        Assert.Equal(2, ShadowkeySimkinLines.LineOf(starts, 3));
        Assert.Equal(2, ShadowkeySimkinLines.LineOf(starts, 4));
    }

    /// <summary>
    ///     <c>"{\r a[ 1 ]\r\n b[ 2 ]\n}"</c>: the reader puts field b on its line 2 (one LF before it); the record rule puts
    ///     it on line 3. Catches: a record that prints the reader's line.
    /// </summary>
    [Fact]
    public void TheReaderCountsLfOnlyAndTheRecordCountsAll()
    {
        const string text = "{\r a[ 1 ]\r\n b[ 2 ]\n}";
        var script = ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(text), "lines.s");

        var b = Assert.Single(script.Members, static member => member.Name == "b");

        Assert.Equal(ShadowkeySimkinMemberKind.Field, b.Kind);
        Assert.Equal(2, b.Line);
        Assert.Equal(3, ShadowkeySimkinLines.LineOf(ShadowkeySimkinLines.Starts(text), b.SourceStart));
    }

    /// <summary>The empty text is one line starting at 0. Catches: an empty array (every LineOf would be 0).</summary>
    [Fact]
    public void AnEmptyTextIsOneLine()
    {
        Assert.Equal(EmptyStarts, ShadowkeySimkinLines.Starts(""));
        Assert.Equal(1, ShadowkeySimkinLines.LineOf(EmptyStarts, 0));
    }

    /// <summary>
    ///     The one-line form over whole strings: empty and blank-only give the empty string; a CR LF and two spaces between
    ///     a and b give one space; a comment is kept; U+0001 and U+0085 become <c>\x01</c> and <c>\x85</c>; U+00A0 is kept.
    ///     Catches: trimming only (the inner run kept); <c>char.IsWhiteSpace</c> (folds U+0085 and U+00A0); comments
    ///     dropped; a control character printed raw.
    /// </summary>
    [Fact]
    public void OneLineFoldsBlanksKeepsCommentsEscapesControls()
    {
        var controls = "x" + (char)0x01 + "y" + (char)0x85 + "z";
        var noBreak = "p" + (char)0xA0 + "q";

        Assert.Equal("", Whole(""));
        Assert.Equal("", Whole(" \t\r\n "));
        Assert.Equal("a b", Whole("a\r\n  b"));
        Assert.Equal("a // c b", Whole("a // c\nb"));
        Assert.Equal(@"x\x01y\x85z", Whole(controls));
        Assert.Equal(noBreak, Whole(noBreak));
        Assert.Equal("p q", Whole("p q"));
        Assert.Equal("b c", ShadowkeySimkinLines.OneLine("a b\n c d", 2, 5));
    }

    /// <summary>
    ///     Escape writes control characters as <c>\x</c> and two hex digits and folds nothing: a LF stays one escape, two
    ///     spaces stay two. Catches: a raw LF inside a printed line; blanks folded in a string's value.
    /// </summary>
    [Fact]
    public void EscapeWritesControlsAndFoldsNothing()
    {
        Assert.Equal(@"a\x0Ab  c", ShadowkeySimkinLines.Escape("a\nb  c"));
        Assert.Equal("plain", ShadowkeySimkinLines.Escape("plain"));
        Assert.Equal(@"\x7F\x9F", ShadowkeySimkinLines.Escape("" + (char)0x7F + (char)0x9F));
    }

    private static string Whole(string text)
    {
        return ShadowkeySimkinLines.OneLine(text, 0, text.Length);
    }
}
