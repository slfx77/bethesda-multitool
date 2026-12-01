using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     What the Dialogue panes draw for the Fallout fixture install's steps that FalloutDialogueArmsTests,
///     FalloutDialogueDetailsTests and FalloutDialogueViewTests leave unpinned (BS-TALK-VIEW-2's characterization of the
///     Fallout route before and after the classic seam): the Zulu node, the Alpha Choice step, TWIN's listed step and
///     STRAY's unlisted one, each through the panes' shared entry points only (ResponseRowPlan.Build,
///     DialogueResponseWhen.Describe, PickerTopicKind.For, DialogueStepRules.PlayerSpeaks,
///     DialogueRecordDetailBuilder.BuildDialTopicDetailRows). The file names no member of the seam, so it compiles at
///     the package's base (33682e8a3) and after the seam, and its expected values hold for both. Every value was read
///     off FalloutDialoguePane, FalloutDialogueDetails and the fixture's scripts by hand.
/// </summary>
public sealed class FalloutDialoguePanesCharacterizationTests
{
    private const string OrderNote =
        "Read from the compiled script without running it. Rows with one number are alternatives: one of them is " +
        "said. A higher number is said after a lower one. The conditions are the script's if statements on the row's " +
        "path.";

    private static readonly string[] AlphaLabels = ["Script", "Choice", "Not reached"];

    /// <summary>
    ///     Zulu says "Hello." (list 1, message 102, a constant of a listed script) with no condition: one row numbered 1
    ///     by the script's speaker, "1 line", the static reading's note even for one row, no short line, no speaker
    ///     link; the option "Floating." (Zulu's own) is the player's line and holds Zulu's rows, its picker word the step
    ///     it opens. Near misses: the plugin count "1 response", the note dropped for one row, the speaker linked.
    /// </summary>
    [Fact]
    public void TheZuluNodeIsOneLineByTheScriptsSpeaker()
    {
        var view = F.View();
        var test = F.Script(view, "TEST");
        var zulu = F.Step(view, "TEST", "Zulu");
        var floating = F.Option(view, "TEST", "Floating.");

        var plan = Plan(zulu, id => id == test.SpeakerFormId ? "Villager" : "?");

        var row = Assert.Single(plan.Rows);
        Assert.Equal(("1", "Villager", "Hello."), (row.NumberText, row.Speaker, row.LineText));
        Assert.Null(row.TextNote);
        Assert.Null(row.ShortText);
        Assert.Null(row.SpeakerFormId);
        Assert.Equal("1 line", plan.CountText);
        Assert.Equal(OrderNote, plan.InfoNote);
        Assert.Same(zulu.InfoChain, floating.InfoChain);
        Assert.True(DialogueStepRules.PlayerSpeaks(floating, BethesdaGame.Fallout2));
        Assert.False(DialogueStepRules.PlayerSpeaks(zulu, BethesdaGame.Fallout2));
        Assert.Equal(new PickerTopicKind("Zulu", null), PickerTopicKind.For(floating.Topic, false));
        Assert.Equal(new PickerTopicKind("Zulu", null), PickerTopicKind.For(zulu.Topic, true));
    }

    /// <summary>
    ///     Alpha holds nothing: its one row is "No reply follows." (the note in place of a text, numbered 1, by the
    ///     script's speaker, nothing to copy) and counts no line; its step rows are its script, its kind word "Choice"
    ///     with its procedure, and the procedure nothing reaches. Near misses: "1 line" for a row that says nothing, a
    ///     Node word for a Choice step, a carriers row with no carriers given.
    /// </summary>
    [Fact]
    public void TheAlphaChoiceStepSaysNoReplyFollowsAndCountsNoLine()
    {
        var view = F.View();
        var test = F.Script(view, "TEST");
        var alpha = F.Step(view, "TEST", "Alpha");

        var plan = Plan(alpha, id => id == test.SpeakerFormId ? "Villager" : "?");
        var details = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(alpha.Topic!, _ => "");

        var row = Assert.Single(plan.Rows);
        Assert.Equal(("1", "Villager", "No reply follows."), (row.NumberText, row.Speaker, row.LineText));
        Assert.Equal("No reply follows.", row.TextNote);
        Assert.False(row.HasText);
        Assert.Equal("", plan.CountText);
        Assert.Equal(new PickerTopicKind("Alpha", null), PickerTopicKind.For(alpha.Topic, false));
        Assert.Equal(AlphaLabels, details.Select(detail => detail.Label));
        Assert.Equal("Test, list 1: a tester", details[0].Value);
        Assert.Equal("Alpha", details[1].Value);
    }

    /// <summary>
    ///     TWIN (listed) says "Hello." by its own speaker; STRAY (not in SCRIPTS.LST) has no speaker and no text, so its
    ///     row is the reader's words, still counted as a line. Near misses: TWIN's row named by TEST's speaker, STRAY's
    ///     row given the text its pair resolves to in a listed script, or counted as no line.
    /// </summary>
    [Fact]
    public void AListedAndAnUnlistedScriptsRowsAreSaidAsTheirScriptsAllow()
    {
        var view = F.View();
        var twin = F.Script(view, "TWIN");
        var twinStep = Assert.Single(F.PickerSteps(view, "TWIN"));
        var strayStep = Assert.Single(F.PickerSteps(view, "STRAY"));

        var twinPlan = Plan(twinStep, id => id == twin.SpeakerFormId ? "Twin" : "?");
        var strayPlan = Plan(strayStep, _ => "?");

        var twinRow = Assert.Single(twinPlan.Rows);
        Assert.Equal(("1", "Twin", "Hello."), (twinRow.NumberText, twinRow.Speaker, twinRow.LineText));
        var strayRow = Assert.Single(strayPlan.Rows);
        Assert.Equal(("1", "Speaker not named", "list 1, message 102"),
            (strayRow.NumberText, strayRow.Speaker, strayRow.LineText));
        Assert.Equal("list 1, message 102", strayRow.TextNote);
        Assert.Equal("1 line", strayPlan.CountText);
        Assert.Equal("1 line", twinPlan.CountText);
    }

    private static ResponseListPlan Plan(TopicDialogueNode step, Func<uint?, string> name)
    {
        var context = DialogueResponseWhen.CreateContext(new RecordCollection { Game = BethesdaGame.Fallout2 },
            FormIdResolver.Empty, F.Strings);
        List<DialogueRecord> rows = [.. step.InfoChain.Select(static node => node.Info)];
        return ResponseRowPlan.Build(rows, ResponseOrderSource.ScriptWalk, name,
            info => DialogueResponseWhen.Describe(info, context), null, F.Strings, game: BethesdaGame.Fallout2);
    }
}
