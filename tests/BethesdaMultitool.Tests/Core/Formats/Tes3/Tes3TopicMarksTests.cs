using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3DialogueFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The topic names Morrowind.exe marks in a text (<see cref="Tes3TopicMarks" />, Morrowind rule 21), on synthetic
///     topics in a stated load order. Each near miss is the rule BMT used before, or another plausible rule, that the
///     test tells apart.
/// </summary>
public sealed class Tes3TopicMarksTests
{
    private const char RightQuote = (char)0x2019;
    private const char LeftQuote = (char)0x2018;
    private const char Acute = (char)0x00B4;
    private const char CapitalEAcute = (char)0x00C9;
    private const char SmallEAcute = (char)0x00E9;
    private const char Euro = (char)0x20AC;
    private const char Byte81 = (char)0x0081;
    private static readonly int[] QuoteStarts = [6, 15];

    /// <summary>No word end is tested. Near miss: the whole-word rule marks nothing.</summary>
    [Fact]
    public void WorkIsMarkedInsideWorking()
    {
        var mark = Assert.Single(Tes3TopicMarks.Mark("They are working.", [Node(1, "work")]));

        Assert.Equal((9, 4, "work"), (mark.Start, mark.Length, mark.Topic.TopicName));
    }

    /// <summary>
    ///     Load order decides: a shorter name loaded first takes the place, and the longer one starting there is not
    ///     marked; loaded the other way round, the longer one is. Near miss: longest first gives the long name both
    ///     times.
    /// </summary>
    [Fact]
    public void AShorterNameLoadedFirstBlocksALongerOne()
    {
        const string Text = "Open the Dwemer puzzle box.";
        var dwemer = Node(1, "Dwemer");
        var box = Node(2, "Dwemer puzzle box");

        var shortFirst = Assert.Single(Tes3TopicMarks.Mark(Text, [dwemer, box]));
        var longFirst = Assert.Single(Tes3TopicMarks.Mark(Text, [box, dwemer]));

        Assert.Equal((9, 6), (shortFirst.Start, shortFirst.Length));
        Assert.Same(dwemer, shortFirst.Topic);
        Assert.Equal((9, 17), (longFirst.Start, longFirst.Length));
        Assert.Same(box, longFirst.Topic);
    }

    /// <summary>
    ///     A name that would run into an earlier mark is not marked (the program compares its '@'). Near miss: a test
    ///     of the start place only marks "Dwemer puzzle" too.
    /// </summary>
    [Fact]
    public void ANameRunningIntoAnEarlierMarkIsNotMarked()
    {
        var mark = Assert.Single(
            Tes3TopicMarks.Mark("Dwemer puzzle box", [Node(1, "puzzle box"), Node(2, "Dwemer puzzle")]));

        Assert.Equal((7, "puzzle box"), (mark.Start, mark.Topic.TopicName));
    }

    /// <summary>
    ///     A name after '-' or '[' is not marked; after a space or a double quote it is (the control). Near miss: a
    ///     letter-or-digit boundary marks all four.
    /// </summary>
    [Fact]
    public void ANameAfterAHyphenOrABracketIsNotMarked()
    {
        IReadOnlyList<TopicDialogueNode> topics = [Node(1, "trader"), Node(2, "Yagrum Bagarn")];

        Assert.Empty(Tes3TopicMarks.Mark("A slave-trader. [Yagrum Bagarn takes it.]", topics));
        Assert.Equal(2, Tes3TopicMarks.Mark("A trader. \"Yagrum Bagarn takes it.\"", topics).Count);
    }

    /// <summary>
    ///     A name may start at a byte 0x81 or above, not at 0x80 (the euro sign in Windows-1252). Near miss: any byte
    ///     of 0x80 or above.
    /// </summary>
    [Fact]
    public void AByteOf0x80NeverStartsAMarkWhile0x81Does()
    {
        Assert.Empty(Tes3TopicMarks.Mark(Euro + "uro coins", [Node(1, Euro + "uro")]));
        Assert.Single(Tes3TopicMarks.Mark(Byte81 + "uro coins", [Node(1, Byte81 + "uro")]));
    }

    /// <summary>A newline before a name lets it start. Near miss: only a space, quote or apostrophe.</summary>
    [Fact]
    public void ANameAfterANewlineIsMarked()
    {
        Assert.Equal(6, Assert.Single(Tes3TopicMarks.Mark("Hello\nTemple", [Node(1, "Temple")])).Start);
    }

    /// <summary>
    ///     A QSTN subrecord holding the byte 0 still makes a quest-name INFO (its presence sets the program's flag,
    ///     rule 21 and READ.md of reader B section 6): such an INFO is not marked. Near miss: the byte read as a flag.
    /// </summary>
    [Fact]
    public void AQuestNameInfoIsKnownByItsQstnNotItsByte()
    {
        var zero = Tes3InfoDetailReader.Read([Sub("QSTN", [0])]);
        var none = Tes3InfoDetailReader.Read([Sub("NAME", Z("Text."))]);

        Assert.False(Tes3TopicMarks.IsMarked(zero));
        Assert.True(Tes3TopicMarks.IsMarked(none));
    }

    /// <summary>A digit never starts a mark. Near miss: a letter-or-digit start marks the pledge.</summary>
    [Fact]
    public void ADigitNeverStartsAMark()
    {
        Assert.Empty(Tes3TopicMarks.Mark("He will redeem his 1000-drake pledge.", [Node(1, "1000-drake pledge")]));
    }

    /// <summary>
    ///     A name after byte 0x92 (U+2019, the right single quote) or 0xB4 (the acute accent) is marked; after 0x91
    ///     (U+2018) it is not. The text is compared as Windows-1252 bytes. Near misses: any quote-like character, or
    ///     only the ASCII apostrophe.
    /// </summary>
    [Fact]
    public void ANameAfterTheRightSingleQuoteOrTheAcuteAccentIsMarked()
    {
        var text = "Vivec" + RightQuote + "Temple, " + Acute + "Temple, " + LeftQuote + "Temple";

        var marks = Tes3TopicMarks.Mark(text, [Node(1, "Temple")]);

        Assert.Equal(QuoteStarts, marks.Select(mark => mark.Start));
    }

    /// <summary>
    ///     Case is folded for A to Z only: "Ald" matches "ALD", and a name starting with byte 0xE9 (small e acute)
    ///     does not match a text starting with 0xC9 (capital E acute).
    ///     Near miss: a culture-aware comparison marks both.
    /// </summary>
    [Fact]
    public void CaseIsFoldedForAsciiLettersOnly()
    {
        Assert.Single(Tes3TopicMarks.Mark("ALD ruins", [Node(1, "Ald")]));
        Assert.Empty(Tes3TopicMarks.Mark(CapitalEAcute + "lan", [Node(1, SmallEAcute + "lan")]));
    }

    /// <summary>A Voice topic's name is never marked. Near miss: every DIAL marked.</summary>
    [Fact]
    public void AVoiceTopicIsNotMarked()
    {
        var voice = new TopicDialogueNode
        {
            Topic = Topic(1, "Hello", Tes3DialogType.Voice),
            TopicFormId = 1,
            TopicName = "Hello"
        };

        Assert.Empty(Tes3TopicMarks.Mark("Hello there.", [voice]));
    }

    private static TopicDialogueNode Node(uint formId, string name)
    {
        return new TopicDialogueNode { Topic = Topic(formId, name), TopicFormId = formId, TopicName = name };
    }
}
