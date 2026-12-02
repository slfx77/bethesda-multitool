using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The classic seam (BS-TALK-VIEW-2: ClassicDialogueLine, ClassicDialogueTopic, IClassicDialogueView) on the
///     Fallout fixture install, at the calls the App makes, which no pane test reached before the seam: a row's end
///     line, a choice button's words, the browse word, the tab's view, the record's own Fallout name, and the short
///     form's rule in the Info note (BS-TALK-NOTES; Battlespire's lists leave it: BattlespireDialogueViewTests). Each
///     expected value is the one the App's Fallout call gave before the seam, read off FalloutDialoguePane by hand
///     (FalloutDialoguePaneTests pins the same words on the Fallout routines themselves). The panes' shared calls keep
///     their pins in FalloutDialogueArmsTests, FalloutDialogueDetailsTests, FalloutResponseWhenTests,
///     FalloutDialogueViewTests and FalloutDialoguePanesCharacterizationTests, unchanged.
/// </summary>
public sealed class ClassicDialogueSeamTests
{
    /// <summary>
    ///     The Start step's "Who are you?" (moment 1) is followed by the float of moment 2: "Line 2 follows."; the float
    ///     ends the walk: "No choice is offered after this line."; Alpha's "No reply follows." says it itself (no end
    ///     line). Near misses: the float's end line for the first row, an end line for the "No reply follows." row.
    /// </summary>
    [Fact]
    public void AFalloutRowsEndLineIsItsStepsWalk()
    {
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var alpha = F.Step(view, "TEST", "Alpha");

        Assert.Equal("Line 2 follows.", start.InfoChain[0].Info.Classic!.EndLine(F.Strings));
        Assert.Equal("No choice is offered after this line.", start.InfoChain[1].Info.Classic!.EndLine(F.Strings));
        Assert.Null(alpha.InfoChain[0].Info.Classic!.EndLine(F.Strings));
    }

    /// <summary>
    ///     A reply button's words through the seam: "Goodbye." under the Start row reads its gate and its own condition,
    ///     "Again." its gate alone (it stands after the if); a topic of another game has none. Near misses: the Start
    ///     row's condition given to "Again.", words for a plugin topic.
    /// </summary>
    [Fact]
    public void AChoicesWordsAreTheViewsOwn()
    {
        var view = F.View();
        var row = F.Step(view, "TEST", "talk_p_proc").InfoChain[0];
        var plugin = new TopicDialogueNode
        {
            TopicFormId = 0x10,
            Topic = new DialogTopicRecord { FormId = 0x10 }
        };

        Assert.Equal("Intelligence 4+, When: local 4 is 0",
            ClassicDialogueTopic.ChoiceWordsOf(F.Option(view, "TEST", "Goodbye."), row, F.Strings));
        Assert.Equal("Intelligence 4+", ClassicDialogueTopic.ChoiceWordsOf(F.Option(view, "TEST", "Again."), row,
            F.Strings));
        Assert.Null(ClassicDialogueTopic.ChoiceWordsOf(plugin, row, F.Strings));
    }

    /// <summary>
    ///     The browse mode's first word: "Script" for Fallout and Fallout 2, "Talker" for Battlespire, "Mission" for
    ///     Fallout Tactics, "Quest" for every other game (none shown included). Near misses: "Quest" for Battlespire
    ///     and for Fallout Tactics.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout1, "Script")]
    [InlineData(BethesdaGame.Fallout2, "Script")]
    [InlineData(BethesdaGame.Battlespire, "Talker")]
    [InlineData(BethesdaGame.FalloutTactics, "Mission")]
    [InlineData(BethesdaGame.Oblivion, "Quest")]
    [InlineData(BethesdaGame.Unknown, "Quest")]
    internal void TheBrowseWordIsTheGames(BethesdaGame game, string word)
    {
        Assert.Equal(word, ClassicDialogueTopic.BrowseWord(game, F.Strings));
    }

    /// <summary>
    ///     The Fallout view is the tab's classic view: its tree, its names (TEST under its named critter's prototype
    ///     name, "Villager") and its speaker's second text (TEST's script name, which tells apart the speakers that
    ///     share a name); its AddTo registers the option topics. Near miss: no speaker text through the view.
    /// </summary>
    [Fact]
    [SuppressMessage("Performance", "CA1859", Justification = "The test calls the classic seam through its interface.")]
    public void TheFalloutViewIsTheTabsClassicView()
    {
        var view = F.View(_ => [new FalloutCarrier(FalloutCarrierKind.Prototype, "Villager", 0x01000001, null, 1)]);
        var test = F.Script(view, "TEST");
        IClassicDialogueView classic = view;
        var index = new Dictionary<uint, TopicDialogueNode>();

        classic.AddTo(index);

        Assert.Same(view.Tree, classic.Tree);
        Assert.Equal("Test", classic.SpeakerDetail(test.SpeakerFormId!.Value));
        Assert.Equal("Villager", classic.Names.GetDisplayName(test.QuestFormId));
        var goodbye = F.Option(view, "TEST", "Goodbye.");
        Assert.Same(goodbye, index[goodbye.TopicFormId]);
    }

    /// <summary>
    ///     A record's and a topic's Fallout detail is their classic detail, set and cleared through either name; the
    ///     public surface the reflective walkers read (the FormID rebaser, the asset collector, the model union) holds
    ///     Classic only. Near miss: a second public property holding the same row, which the rebaser would copy twice.
    /// </summary>
    [Fact]
    public void TheFalloutNameIsTheClassicDetail()
    {
        var view = F.View();
        var step = F.Step(view, "TEST", "talk_p_proc");
        var row = step.InfoChain[0].Info;

        Assert.IsType<FalloutLineDetail>(row.Classic);
        Assert.Same(row.Classic, row.Fallout);
        Assert.Same(step.Topic!.Classic, step.Topic.Fallout);
        Assert.Null((row with { Fallout = null }).Classic);
        Assert.Null(typeof(DialogueRecord).GetProperty("Fallout", BindingFlags.Public | BindingFlags.Instance));
        Assert.Null(typeof(DialogTopicRecord).GetProperty("Fallout", BindingFlags.Public | BindingFlags.Instance));
        Assert.NotNull(typeof(DialogueRecord).GetProperty("Classic", BindingFlags.Public | BindingFlags.Instance));
    }

    /// <summary>
    ///     The ScriptWalk order note is the first view row's: Fallout's static reading for a Fallout row, none without a
    ///     view row. Near miss: Fallout's note for a list that holds no Fallout row.
    /// </summary>
    [Fact]
    public void TheScriptWalkOrderNoteIsTheViewRowsOwn()
    {
        var view = F.View();
        var row = F.Step(view, "TEST", "talk_p_proc").InfoChain[0].Info;

        Assert.StartsWith("Read from the compiled script without running it.",
            ResponseRowPlan.OrderNote(1, ResponseOrderSource.ScriptWalk, F.Strings, row.Classic),
            StringComparison.Ordinal);
        Assert.Null(ResponseRowPlan.OrderNote(1, ResponseOrderSource.ScriptWalk, F.Strings));
    }

    /// <summary>
    ///     The short form's rule stays in a Fallout list's Info note (ClassicDialogueLine.ShortFormRuleApplies, false
    ///     only for Battlespire): the Start step's two rows, the first with a condition line, give the static
    ///     reading's note, then Dialogue_Short_Note, as before the Battlespire rows left the rule (look 106's control).
    ///     Near miss: the rule dropped for every classic view, the order note alone.
    /// </summary>
    [Fact]
    public void AFalloutListWithAConditionKeepsTheShortFormsRule()
    {
        var view = F.View();
        var rows = F.Step(view, "TEST", "talk_p_proc").InfoChain.Select(static node => node.Info).ToList();
        var first = rows[0];
        var intelligence = new ResponseWhen([new ConditionLine([new PhrasePart("Intelligence 4+")], null)], null, null,
            null, null, null);

        var plan = ResponseRowPlan.Build(rows, ResponseOrderSource.ScriptWalk, _ => "Villager",
            info => ReferenceEquals(info, first) ? intelligence : ResponseWhen.None, null, F.Strings,
            game: BethesdaGame.Fallout2);

        Assert.Equal(2, rows.Count);
        Assert.Equal(FalloutDialoguePane.OrderNote(F.Strings) + " " + F.Strings.GetString("Dialogue_Short_Note"),
            plan.InfoNote);
    }
}
