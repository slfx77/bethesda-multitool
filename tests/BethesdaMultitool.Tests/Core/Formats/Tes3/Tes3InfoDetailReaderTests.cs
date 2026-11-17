using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     A Morrowind INFO's stored fields (<see cref="Tes3InfoDetailReader" />): the two DATA layouts, SCVR conditions
///     with the INTV or FLTV after each and their text (<see cref="Tes3RecordLabels.FormatCondition" />), and the
///     commands of the result text by the package's grammar (ours, except the Choice argument: Morrowind rule 27,
///     <see cref="Tes3ChoiceArgumentTests" />).
/// </summary>
public sealed class Tes3InfoDetailReaderTests
{
    private static readonly string[] OneAddedTopic = ["latest rumors"];

    [Fact]
    public void TwelveByteDataIsThePcLayout()
    {
        var detail = Tes3InfoDetailReader.Read([Sub("DATA", Convert.FromHexString("0000000005000000FF01FF00"))]);

        Assert.Equal(12, detail.DataLength);
        Assert.Equal(Tes3DialogType.RegularTopic, detail.DialogType);
        Assert.Equal(5, detail.DispositionOrIndex);
        Assert.Equal(-1, detail.SpeakerRank);
        Assert.Equal(1, detail.Sex);
        Assert.Equal(-1, detail.PlayerRank);
        Assert.Null(detail.UnknownByte1);
    }

    /// <summary>
    ///     The GOTY Xbox master's 8-byte DATA (measured). Near miss: the 12-byte layout on it would read the index
    ///     from bytes 4 to 7 (FF FF FF 00, not 20).
    /// </summary>
    [Fact]
    public void EightByteDataIsTheGotyXboxLayout()
    {
        var detail = Tes3InfoDetailReader.Read([Sub("DATA", Convert.FromHexString("04001400FFFFFF00"))]);

        Assert.Equal(8, detail.DataLength);
        Assert.Equal(Tes3DialogType.Journal, detail.DialogType);
        Assert.Equal(20, detail.DispositionOrIndex);
        Assert.Equal(0, detail.UnknownByte1);
        Assert.Equal(-1, detail.SpeakerRank);
        Assert.Equal(-1, detail.Sex);
        Assert.Equal(-1, detail.PlayerRank);
    }

    /// <summary>
    ///     Near miss: xEdit's operator labels would print '2' as "&lt;", and a value taken from the wrong INTV (or
    ///     none) would print "?".
    /// </summary>
    [Fact]
    public void ConditionsTakeTheValueAfterThem()
    {
        var detail = Tes3InfoDetailReader.Read(
        [
            Sub("SCVR", Z("05IX2bk_seydaneentaxrecord")),
            Sub("INTV", S32(0)),
            Sub("SCVR", Z("01500")),
            Sub("INTV", S32(1)),
            Sub("SCVR", Z("12fX1CharGenState")),
            Sub("FLTV", F32(-1f))
        ]);

        Assert.Equal(3, detail.Conditions.Count);
        var item = detail.Conditions[0];
        Assert.Equal(0, item.Slot);
        Assert.Equal("5", item.TypeCode);
        Assert.Equal("IX", item.FunctionCode);
        Assert.Equal("2", item.OperatorCode);
        Assert.Equal("bk_seydaneentaxrecord", item.Variable);
        Assert.Equal(0, item.IntValue);
        Assert.Equal("Item bk_seydaneentaxrecord > 0", Tes3RecordLabels.FormatCondition(item));

        var choice = detail.Conditions[1];
        Assert.Equal("Function Choice = 1", Tes3RecordLabels.FormatCondition(choice));
        Assert.True(choice.IsChoice(1));
        Assert.False(choice.IsChoice(2));

        var global = detail.Conditions[2];
        Assert.Equal(1, global.Slot);
        Assert.Equal(-1f, global.FloatValue);
        Assert.Equal("Global float CharGenState != -1", Tes3RecordLabels.FormatCondition(global));
    }

    /// <summary>
    ///     The result text is kept verbatim and its commands read. A Choice text holds a comma, and a Journal id is
    ///     quoted. Near miss: a split on spaces breaks the quoted text into words.
    /// </summary>
    [Fact]
    public void ResultTextIsVerbatimAndItsCommandsAreRead()
    {
        const string Result = "Journal \"MV_DeadTaxman\" 20\r\nChoice \"Yes, I found 200 septims on his body.\" 1 " +
                              "\"No, he didn't have anything on him.\" 2";

        var detail = Tes3InfoDetailReader.Read([Sub("BNAM", Z(Result))]);

        Assert.Equal(Result, detail.ResultText);
        var journal = Assert.Single(detail.JournalUpdates);
        Assert.Equal("MV_DeadTaxman", journal.JournalId);
        Assert.Equal(20, journal.Index);
        Assert.Equal(2, detail.Choices.Count);
        Assert.Equal(1, detail.Choices[0].Number);
        Assert.Equal("Yes, I found 200 septims on his body.", detail.Choices[0].Text);
        Assert.Equal(2, detail.Choices[1].Number);
        Assert.Equal("No, he didn't have anything on him.", detail.Choices[1].Text);
        Assert.False(detail.HasGoodbye);
    }

    [Fact]
    public void CommasSeparateTokensOutsideQuotes()
    {
        var (choices, _, _, _) = Tes3InfoDetailReader.ReadResult("Choice, \"A\", 1, \"B\", 2");

        Assert.Equal(2, choices.Count);
        Assert.Equal("A", choices[0].Text);
        Assert.Equal(2, choices[1].Number);
    }

    [Fact]
    public void ACommentAndANonNumberEndTheCommand()
    {
        Assert.Empty(Tes3InfoDetailReader.ReadResult(";Choice \"x\" 1").Choices);
        Assert.Empty(Tes3InfoDetailReader.ReadResult("Choice \"x\" one").Choices);
    }

    /// <summary>
    ///     One command is read per line, and the Choice argument is the rest of the line (Morrowind rule 27): a second
    ///     "Choice" there is text outside quotes, which the next opening quote discards, so both answers are read.
    ///     Changed by MW-CHOICE-LINKS; near miss: the old pairs rule stopped at "Choice" and read only ("A", 1).
    /// </summary>
    [Fact]
    public void ASecondChoiceOnALineIsTextInTheFirstArgument()
    {
        var choices = Tes3InfoDetailReader.ReadResult("Choice \"A\" 1 Choice \"B\" 2").Choices;

        Assert.Equal(2, choices.Count);
        Assert.Equal(("A", 1), (choices[0].Text, choices[0].Number));
        Assert.Equal(("B", 2), (choices[1].Text, choices[1].Number));
    }

    /// <summary>
    ///     A quote inside a quoted text closes it (no escape exists), "no" is then text outside quotes, and the next
    ///     quote OPENS a new answer and throws "He said no" away, so the number gets " yes" (Morrowind rule 27).
    ///     Changed by MW-CHOICE-LINKS; near miss: the old rule read no answer. (Ending the line with the quote, with
    ///     nothing appended after it, is the stated difference of Tes3ChoiceArgument: not pinned.)
    /// </summary>
    [Fact]
    public void AnInnerQuoteOpensANewAnswerThatDropsTheTextBefore()
    {
        var choice = Assert.Single(Tes3InfoDetailReader.ReadResult("Choice \"He said \"no\" yes\" 1").Choices);

        Assert.Equal((" yes", 1), (choice.Text, choice.Number));
    }

    /// <summary>
    ///     The trailing colon is stripped from Choice alone (the evidence is 161 <c>Choice:</c> lines): a
    ///     <c>Journal:</c> line is no Journal command. Near miss: stripping it from every command reads (X, 10).
    /// </summary>
    [Fact]
    public void AColonEndsOnlyAChoiceCommandWord()
    {
        Assert.Empty(Tes3InfoDetailReader.ReadResult("Journal: X 10").Journal);
        Assert.Single(Tes3InfoDetailReader.ReadResult("Journal X 10").Journal);
        Assert.Single(Tes3InfoDetailReader.ReadResult("CHOICE: \"A\" 1").Choices);
    }

    [Fact]
    public void OtherCommandsAreRead()
    {
        var journal = Assert.Single(Tes3InfoDetailReader.ReadResult("Journal HT_SilverDawn 100").Journal);
        Assert.Equal("HT_SilverDawn", journal.JournalId);
        Assert.Equal(100, journal.Index);

        var additem = Tes3InfoDetailReader.ReadResult("Player->AddItem \"Gold_001\" 500");
        Assert.Empty(additem.Choices);
        Assert.Empty(additem.Journal);
        Assert.Empty(additem.AddedTopics);
        Assert.False(additem.HasGoodbye);

        Assert.Equal(OneAddedTopic, Tes3InfoDetailReader.ReadResult("AddTopic \"latest rumors\"").AddedTopics);
        Assert.True(Tes3InfoDetailReader.ReadResult("Goodbye").HasGoodbye);
        Assert.True(Tes3InfoDetailReader.ReadResult("if ( GetJournalIndex A1 > 10 )\r\n    Goodbye\r\nendif")
            .HasGoodbye);
    }
}
