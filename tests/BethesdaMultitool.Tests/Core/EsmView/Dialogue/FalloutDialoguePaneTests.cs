using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The words the Dialogue tab draws for a Fallout conversation (F12-DIALOGUE-GUI section 7, FalloutDialoguePane):
///     the browse word, a row's speaker and note, a constant text only, the count line, the end line of a row without a
///     choice, a choice's words and its button's name. Each names the near miss it fails on.
/// </summary>
public sealed class FalloutDialoguePaneTests
{
    private static readonly FalloutDialogueTerm Then = FalloutDialogueTerm.Plain("local 1 is 1");

    private static readonly FalloutDialogueTerm Otherwise = FalloutDialogueTerm.Plain("local 1 is not 1");

    [Theory]
    [InlineData(BethesdaGame.Fallout1, "Script")]
    [InlineData(BethesdaGame.Fallout2, "Script")]
    [InlineData(BethesdaGame.FalloutNewVegas, "Quest")]
    [InlineData(BethesdaGame.Morrowind, "Quest")]
    [InlineData(BethesdaGame.Unknown, "Quest")]
    public void TheBrowseWordIsScriptForTheTwoGamesOnly(BethesdaGame game, string word)
    {
        // Near miss: "Script" for every Fallout game would rename New Vegas's quests.
        Assert.Equal(word, FalloutDialoguePane.BrowseWord(game, F.Strings));
    }

    [Fact]
    public void AFloatIsSaidByTheObjectItNamesAndALineByTheScriptsSpeaker()
    {
        // Near miss: every row the speaker's, the float over the player included.
        static string Name(uint? id) => id == 7 ? "Killian Darkwater" : "?";
        var line = Row(FalloutStepRowKind.Line, 1, "1", message: Hello());
        var overPlayer = Row(FalloutStepRowKind.Float, 2, "2", message: Hello(), speaker: FalloutFloatSpeaker.Player);
        var overOther = Row(FalloutStepRowKind.Float, 3, "3", message: Hello(),
            speaker: FalloutFloatSpeaker.OtherObject, speakerObject: "local 3");

        Assert.Equal("Killian Darkwater", FalloutDialoguePane.Speaker(line, 7, Name, F.Strings));
        Assert.Equal("The player", FalloutDialoguePane.Speaker(overPlayer, 7, Name, F.Strings));
        Assert.Equal("Another object", FalloutDialoguePane.Speaker(overOther, 7, Name, F.Strings));
        Assert.Equal("Speaker not named", FalloutDialoguePane.Speaker(line, null, Name, F.Strings));
        Assert.Equal("floats over another object (local 3)", FalloutDialoguePane.Note(overOther, F.Strings));
        Assert.Null(FalloutDialoguePane.Note(line, F.Strings));
    }

    [Fact]
    public void ATextThatIsNoConstantIsTheReadersWordsNeverAGuess()
    {
        // A random(a, b) and an unlisted script's pair have no text; their words are the row's note. Near miss: the
        // first number's text taken for the line.
        var range = new FalloutMessageRef(FalloutMessageRefKind.Range, 1, [102, 103], ["Hello.", "Goodbye."], [],
            "One of messages 102 to 103: \"Hello.\" / \"Goodbye.\"");
        var unlisted = new FalloutMessageRef(FalloutMessageRefKind.Unlisted, 397, [117], [null], [],
            "list 397, message 117");
        var literal = FalloutMessageRef.Bare(FalloutMessageRefKind.Text, "\"Go away.\"");

        Assert.Null(FalloutDialoguePane.Text(range));
        Assert.Null(FalloutDialoguePane.Text(unlisted));
        Assert.Equal("Hello.", FalloutDialoguePane.Text(Hello()));
        Assert.Equal("Go away.", FalloutDialoguePane.Text(literal));
        Assert.Equal("list 397, message 117",
            FalloutDialoguePane.Note(Row(FalloutStepRowKind.Line, 1, "1", message: unlisted), F.Strings));
        Assert.Equal("No reply follows.", FalloutDialoguePane.Note(Row(FalloutStepRowKind.NoReply, 1, "1"), F.Strings));
        Assert.Equal("Goes to a procedure chosen at run time: lookup_string_proc(script variable 34). No procedure is"
                     + " stored into it by name: no candidates.",
            FalloutDialoguePane.Note(Row(FalloutStepRowKind.RunTimeCall, 1, "1",
                target: "lookup_string_proc(script variable 34)"), F.Strings));
    }

    [Fact]
    public void TheCountLineSaysAlternativesASequenceOrMoments()
    {
        // One moment of four rows, two moments of one row each, five rows in three moments, one line, and a lone "No
        // reply follows." (none). Near miss: "4 responses" for every step.
        var alternatives = Rows(("1a", 1), ("1b", 1), ("1c", 1), ("1d", 1));
        var sequence = Rows(("1", 1), ("2", 2));
        var mixed = Rows(("1a", 1), ("1b", 1), ("2", 2), ("3a", 3), ("3b", 3));

        Assert.Equal("4 alternatives of one line", FalloutDialoguePane.CountLine(alternatives, F.Strings));
        Assert.Equal("2 lines, one after the other", FalloutDialoguePane.CountLine(sequence, F.Strings));
        Assert.Equal("5 lines in 3 moments", FalloutDialoguePane.CountLine(mixed, F.Strings));
        Assert.Equal("1 line", FalloutDialoguePane.CountLine(Rows(("1", 1)), F.Strings));
        Assert.Equal("", FalloutDialoguePane.CountLine([Row(FalloutStepRowKind.NoReply, 1, "1")], F.Strings));
        Assert.Equal("4 responses", ResponseRowPlan.CountText(4, F.Strings));
    }

    [Fact]
    public void AnEndLineNamesOnlyALineThatFollowsOnTheRowsPath()
    {
        // BOSLORI.boslori18's shape: if (c) { 1a; 2 } else { 1b }. After 1a line 2 follows; after 1b nothing does, and
        // a "No reply follows." row says it itself. Near miss: "any row of a later moment" says line 2 follows 1b too.
        var first = Row(FalloutStepRowKind.Line, 1, "1a", [Guard(FalloutScriptGuardSide.Then, Then)]);
        var second = Row(FalloutStepRowKind.Line, 2, "2", [Guard(FalloutScriptGuardSide.Then, Then)]);
        var other = Row(FalloutStepRowKind.Line, 1, "1b", [Guard(FalloutScriptGuardSide.Else, Otherwise)]);
        var step = new FalloutStep(FalloutStepKind.Node, 1, "boslori18", [first, second, other], [], false);
        var noReply = Row(FalloutStepRowKind.NoReply, 1, "1");

        Assert.Equal("Line 2 follows.", FalloutDialoguePane.EndLine(step, first, F.Strings));
        Assert.Equal("No choice is offered after this line.", FalloutDialoguePane.EndLine(step, other, F.Strings));
        Assert.Equal("No choice is offered after this line.", FalloutDialoguePane.EndLine(step, second, F.Strings));
        Assert.Null(FalloutDialoguePane.EndLine(new FalloutStep(FalloutStepKind.Choice, 2, "Node999", [noReply], [],
            false), noReply, F.Strings));
        Assert.Contains(step.Rows, row => row.Moment > other.Moment);
    }

    [Fact]
    public void AChoiceShowsItsGateAndItsOwnConditionAndItsButtonIsNamedByBoth()
    {
        // "Goodbye." (giq_option 4 under local 4 is 0) and "Sixth." (giq_option -3, no condition) as the Start row
        // offers them; a choice of another game has no words. Near miss: the words of the option's first row read for
        // every row would hide a row's own conditions; the name without the words says less than the button.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var row = start.InfoChain[0];
        var goodbye = F.Option(view, "TEST", "Goodbye.");
        var sixth = F.Option(view, "TEST", "Sixth.");

        var words = FalloutDialoguePane.ChoiceWords(goodbye, row, F.Strings);

        Assert.Equal("Intelligence 4+, When: local 4 is 0", words);
        Assert.Equal("Intelligence 3 or less", FalloutDialoguePane.ChoiceWords(sixth, row, F.Strings));
        Assert.Equal("Goodbye., Intelligence 4+, When: local 4 is 0",
            FalloutDialoguePane.ChoiceName("Goodbye.", words, F.Strings));
        Assert.Equal("Goodbye.", FalloutDialoguePane.ChoiceName("Goodbye.", null, F.Strings));
        Assert.Null(FalloutDialoguePane.ChoiceWords(start with { Topic = start.Topic! with { Fallout = null } }, row,
            F.Strings));
        Assert.Equal("Start", FalloutDialoguePane.PickerDetail(start.Topic!.Fallout!));
        Assert.Equal("Zulu", FalloutDialoguePane.PickerDetail(F.Step(view, "TEST", "Zulu").Topic!.Fallout!));
    }

    private static FalloutMessageRef Hello()
    {
        return new FalloutMessageRef(FalloutMessageRefKind.Text, 1, [102], ["Hello."], [], "\"Hello.\"");
    }

    private static FalloutGuardTerm Guard(FalloutScriptGuardSide side, FalloutDialogueTerm term)
    {
        return new FalloutGuardTerm([], 32, side, 1, term);
    }

    private static List<FalloutStepRow> Rows(params (string Label, int Moment)[] rows)
    {
        return [.. rows.Select(row => Row(FalloutStepRowKind.Line, row.Moment, row.Label, message: Hello()))];
    }

    private static FalloutStepRow Row(FalloutStepRowKind kind, int moment, string label,
        IReadOnlyList<FalloutGuardTerm>? guards = null, FalloutMessageRef? message = null,
        FalloutFloatSpeaker? speaker = null, string? speakerObject = null, string? target = null)
    {
        return new FalloutStepRow(kind, moment, label, 1, "Node001", 16, "gsay_reply", message, speaker, speakerObject,
            guards ?? [], [], [], [], target, null);
    }
}
