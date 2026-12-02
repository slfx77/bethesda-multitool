using System.Text;
using BethesdaMultitool.Core.Formats.Tactics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     The speech file grammar as BOS.exe reads it (TacticsSpeechDictionary; TAC-SPEECH read section 3, verified):
///     every expected value worked by hand from the read's rules, each with the near miss a looser reader would give.
/// </summary>
public sealed class TacticsSpeechDictionaryTests
{
    private static readonly string[] MapOrder = ["G", "K"];

    /// <summary>
    ///     The four entry forms (KEY = {..}, KEY {..}, KEY "..", KEY bare) and the escapes: \n and \t are a line break
    ///     and a tab, \q gives q. Near misses: the literal backslashes, the quotes kept.
    /// </summary>
    [Fact]
    public void EveryEntryFormReadsItsValue()
    {
        var dictionary = Load("A = {one}\r\nB {two}\r\nC \"three\\nfour\"\r\nD bare\r\nE = {a\\tb\\qc}\r\n");

        Assert.Equal("one", dictionary.LineOf("A"));
        Assert.Equal("two", dictionary.LineOf("B"));
        Assert.Equal("three\nfour", dictionary.LineOf("C"));
        Assert.Equal("bare", dictionary.LineOf("D"));
        Assert.Equal("a\tbqc", dictionary.LineOf("E"));
        Assert.Equal(5, dictionary.Count);
    }

    /// <summary>
    ///     A raw line break inside a value is DROPPED, not made a space ("Twowords", as two shipped values join two
    ///     words); a // comment inside a value runs to its line's end; nested braces are kept; a '/' before '*' is
    ///     dropped and the '*' kept. Near misses: "Two words", "one // gone two", "outer inner end", "a /* b".
    /// </summary>
    [Fact]
    public void RawBreaksAndCommentsLeaveTheValue()
    {
        var dictionary = Load(
            "// a file comment\r\nA = {Two\r\nwords}\r\nB = {one // gone\r\ntwo}\r\nC = {outer {inner} end}\r\n" +
            "D = {a /* b}\r\n");

        Assert.Equal("Twowords", dictionary.LineOf("A"));
        Assert.Equal("one two", dictionary.LineOf("B"));
        Assert.Equal("outer {inner} end", dictionary.LineOf("C"));
        Assert.Equal("a * b", dictionary.LineOf("D"));
    }

    /// <summary>
    ///     The FIRST definition of a key wins and a later one is refused (counted); keys are case-sensitive; a
    ///     dictionary built over another keeps the other's lines first, as generic_mission.txt's are. Near misses: the
    ///     later definition, "k" found as "K".
    /// </summary>
    [Fact]
    public void TheFirstDefinitionWins()
    {
        var generic = Load("G = {generic}\r\n");
        var mission = new TacticsSpeechDictionary(generic);
        mission.Load(Encoding.ASCII.GetBytes("K = {first}\r\nK = {second}\r\nG = {mission}\r\n"), "mission.txt");

        Assert.Equal("first", mission.LineOf("K"));
        Assert.Equal("generic", mission.LineOf("G"));
        Assert.Equal("generic.txt", mission.SourceOf("G"));
        Assert.Equal("mission.txt", mission.SourceOf("K"));
        Assert.Equal(2, mission.Refused);
        Assert.Null(mission.LineOf("k"));
        Assert.Equal(MapOrder, mission.KeysInMapOrder);
    }

    /// <summary>
    ///     A lone '}' is an empty token, one character skipped; a key that is '=' stops the parse, so nothing after it
    ///     is read. Near misses: B read after the stop, the '}' taken as a key.
    /// </summary>
    [Fact]
    public void AStrayBraceIsSkippedAndAnEqualsKeyStops()
    {
        var dictionary = Load("} A = {after}\r\n= {x}\r\nB = {never}\r\n");

        Assert.Equal("after", dictionary.LineOf("A"));
        Assert.Null(dictionary.LineOf("B"));
        Assert.Equal(1, dictionary.Count);
    }

    /// <summary>
    ///     A file opening FF FE is UTF-16LE (the game's rule); any other is narrow text, which BMT decodes as
    ///     Windows-1252 (its choice: the game's code page is not read), so 0x92 is a right single quote. Near misses:
    ///     the mark read as text, 0x92 as '?'.
    /// </summary>
    [Fact]
    public void TheTextIsUtf16AfterItsMarkElseWindows1252()
    {
        var wide = new TacticsSpeechDictionary();
        wide.Load([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("W = {wide}")], "wide.txt");
        var narrow = new TacticsSpeechDictionary();
        narrow.Load([.. "N = {it"u8, 0x92, .. "s}"u8], "narrow.txt");

        Assert.Equal("wide", wide.LineOf("W"));
        Assert.Equal("it’s", narrow.LineOf("N"));
    }

    private static TacticsSpeechDictionary Load(string text)
    {
        var dictionary = new TacticsSpeechDictionary();
        dictionary.Load(Encoding.ASCII.GetBytes(text), "generic.txt");
        return dictionary;
    }
}
