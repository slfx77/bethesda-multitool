using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Choice argument read as Morrowind.exe reads it (<see cref="Tes3ChoiceArgument" />, Morrowind rule 27), alone
///     and through <see cref="Tes3InfoDetailReader.ReadResult" />. Each near miss is a rule the test tells apart.
/// </summary>
public sealed class Tes3ChoiceArgumentTests
{
    [Fact]
    public void QuotedAnswersEachTakeTheNumberAfterThem()
    {
        var answers = Tes3ChoiceArgument.Parse(" \"Yes\" 1 \"No\" 2");

        Assert.Equal(2, answers.Count);
        Assert.Equal(("Yes", 1), (answers[0].Text, answers[0].Number));
        Assert.Equal(("No", 2), (answers[1].Text, answers[1].Number));
    }

    /// <summary>
    ///     A <c>Choice:</c> line (161 in the masters) gives its answers. Near miss: the token rule before this package
    ///     compared "Choice:" with "choice" and read none.
    /// </summary>
    [Fact]
    public void AChoiceColonLineGivesItsAnswers()
    {
        var choices = Tes3InfoDetailReader.ReadResult("Choice: \"A\" 1 \"B\" 2").Choices;

        Assert.Equal(2, choices.Count);
        Assert.Equal(("A", 1), (choices[0].Text, choices[0].Number));
        Assert.Equal(("B", 2), (choices[1].Text, choices[1].Number));
    }

    /// <summary>
    ///     A number glued to a closing quote is text (no space before its digit), and the next opening quote throws
    ///     that answer away (the line of "something special"). Near miss: the old tokenizer kept both answers.
    /// </summary>
    [Fact]
    public void ANumberGluedToAQuoteIsTextAndTheNextQuoteDropsIt()
    {
        var choice = Assert.Single(
            Tes3InfoDetailReader.ReadResult("Choice \"I don't have that much. \"1 \"Leave.\" 2").Choices);

        Assert.Equal(("Leave.", 2), (choice.Text, choice.Number));
    }

    /// <summary>
    ///     <c>Choice : "Yes, here's one." 1</c> (the line of "Stalhrim"): the colon is a token of its own, text the
    ///     opening quote discards. Near miss: the old pairs rule read ":" as a text without a number and stopped.
    /// </summary>
    [Fact]
    public void AColonTokenIsTextTheOpeningQuoteDiscards()
    {
        var choice = Assert.Single(Tes3InfoDetailReader.ReadResult("Choice : \"Yes, here's one.\" 1").Choices);

        Assert.Equal(("Yes, here's one.", 1), (choice.Text, choice.Number));
    }

    /// <summary>Near miss: commas and spaces dropped inside quotes too ("ab").</summary>
    [Fact]
    public void ACommaAndASpaceInsideQuotesAreKept()
    {
        var choice = Assert.Single(Tes3ChoiceArgument.Parse(" \"a, b\" 1"));

        Assert.Equal("a, b", choice.Text);
    }

    /// <summary>
    ///     The character right after a number's digits is skipped unread: here it is an opening quote, so "B" is read
    ///     outside quotes and the next quote (opening) empties it; " 3" then sits inside quotes. Near miss: without
    ///     the skip the quote opens "B" and a second answer ("B", 3) follows.
    /// </summary>
    [Fact]
    public void TheCharacterAfterANumbersDigitsIsSkipped()
    {
        var choice = Assert.Single(Tes3ChoiceArgument.Parse(" \"A\" 12\"B\" 3"));

        Assert.Equal(("A", 12), (choice.Text, choice.Number));
    }

    /// <summary>
    ///     A ';' still ends the line in ReadResult (ours: the compiler's handling is not read), so the line of
    ///     "overdue payment" keeps two answers; the program's parser on the same text reads past it (the ';' is the
    ///     skipped character after "6"). Near miss either way: three answers from ReadResult, or two from Parse.
    /// </summary>
    [Fact]
    public void ASemicolonEndsTheLineButNotTheParse()
    {
        const string Argument = " \"A\" 1 \"B\" 6; \"C\" 10";

        Assert.Equal(2, Tes3InfoDetailReader.ReadResult("Choice" + Argument).Choices.Count);
        var parsed = Tes3ChoiceArgument.Parse(Argument);
        Assert.Equal(3, parsed.Count);
        Assert.Equal(("C", 10), (parsed[2].Text, parsed[2].Number));
    }

    /// <summary>A digit inside quotes is text. Near miss: "x 1" split into the answer "x" and the number 1.</summary>
    [Fact]
    public void ADigitInsideQuotesIsText()
    {
        var choice = Assert.Single(Tes3ChoiceArgument.Parse(" \"x 1\" 2"));

        Assert.Equal(("x 1", 2), (choice.Text, choice.Number));
    }

    /// <summary>
    ///     The answer buffer keeps 200 characters, a further one replacing the last (the package's writer's and its
    ///     reviewer's reading of the verifier's listing; not a checked rule; no master answer is longer than 197).
    ///     Near misses: 199 characters (reader B's number), or the 200th kept and later ones dropped.
    /// </summary>
    [Fact]
    public void AnAnswerKeepsTwoHundredCharactersTheLastReplaced()
    {
        var text = new string('a', 199) + "bc";

        var choice = Assert.Single(Tes3ChoiceArgument.Parse(" \"" + text + "\" 1"));

        Assert.Equal(Tes3ChoiceArgument.MaxAnswerLength, choice.Text.Length);
        Assert.Equal(new string('a', 199) + "c", choice.Text);
    }
}
