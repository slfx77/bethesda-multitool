using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The folded Details rows of a Fallout row, step and choice (F12-DIALOGUE-GUI section 8, FalloutDialogueDetails),
///     over the fixture install: what the reading knows of each, in words, and what it cannot know, said so; the
///     procedures with a line that nothing reaches counted and named, never steps.
/// </summary>
public sealed class FalloutDialogueDetailsTests
{
    [Fact]
    public void ARowSaysItsScriptProcedureCallMessageAndFloat()
    {
        // The Start step's float over the player. Near miss: an ESM INFO's rows (FormID, Info Index) for a view row
        // that has no stored fields.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var line = start.InfoChain[0].Info;
        var floating = start.InfoChain[1].Info;

        var rows = FalloutDialogueDetails.Row(floating.Fallout!);

        Assert.Equal("Test, list 1: a tester", Value(rows, "Script"));
        Assert.Equal("talk_p_proc", Value(rows, "Procedure"));
        Assert.StartsWith("float_msg at offset 0x", Value(rows, "Call"), StringComparison.Ordinal);
        Assert.Equal("list 1, message 105", Value(rows, "Message"));
        Assert.Equal(@"TEXT\ENGLISH\DIALOG\Test.MSG", Value(rows, "Message file"));
        Assert.Equal("floats over the player", Value(rows, "Floats over"));
        Assert.DoesNotContain(rows, row => row.Label == "FormID");
        Assert.Equal(rows, DialogueRecordDetailBuilder.BuildRecordDetailRows(floating, null, _ => "", _ => ""));
        Assert.Contains(DialogueRecordDetailBuilder.BuildRecordDetailRows(line with { Fallout = null }, null, _ => "",
            _ => ""), row => row.Label == "FormID");
    }

    [Fact]
    public void AnUnlistedScriptsRowNamesNoMessageFile()
    {
        // STRAY's list 1 names TEST's file by the list rule, but STRAY is not in SCRIPTS.LST. Near miss: the file of
        // another character offered as the row's.
        var view = F.View();
        var row = Assert.Single(Assert.Single(F.PickerSteps(view, "STRAY")).InfoChain).Info;

        var rows = FalloutDialogueDetails.Row(row.Fallout!);

        Assert.Equal("STRAY, not in SCRIPTS.LST: list and message numbers only, never a text", Value(rows, "Script"));
        Assert.Equal("list 1, message 102", Value(rows, "Message"));
        Assert.Equal("list 1, message 102", Value(rows, "Text as read"));
        Assert.DoesNotContain(rows, detail => detail.Label == "Message file");
    }

    [Fact]
    public void AStepSaysItsKindAndCountsWhatNothingReaches()
    {
        // TEST's Orphan has a line and nothing reaches it: counted and named in the Start step's Details, never a
        // step; a step with no line says what is not known. Near miss: the unreached procedure shown as a step, or a
        // "No reply follows." read as the conversation's end.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var alpha = F.Step(view, "TEST", "Alpha");

        var rows = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(start.Topic!, _ => "");
        var empty = FalloutDialogueDetails.Row(alpha.InfoChain[0].Info.Fallout!);

        Assert.Equal("talk_p_proc", Value(rows, "Start"));
        Assert.Equal("1: Orphan. Each has a line, but nothing reaches it: counted here, not shown as steps.",
            Value(rows, "Not reached"));
        Assert.DoesNotContain(F.PickerSteps(view, "TEST").Concat(view.ExtraTopics),
            topic => topic.Topic!.EditorId == "Orphan");
        Assert.Contains("not known", Value(empty, "Not known"), StringComparison.Ordinal);
    }

    [Fact]
    public void AnOptionSaysItsTargetGateAndOwnConditions()
    {
        // "Goodbye." as the Start row offers it: to Zulu, Intelligence 4+, under local 4 is 0. "This step" of the
        // option is its rows and then its target's. Near miss: the target's rows alone.
        var view = F.View();
        var row = F.Step(view, "TEST", "talk_p_proc").InfoChain[0];
        var goodbye = F.Option(view, "TEST", "Goodbye.");

        var choice = DialogueRecordDetailBuilder.BuildTopicDetailRows(goodbye, row, _ => "");
        var step = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(goodbye.Topic!, _ => "");

        Assert.Equal("\"Goodbye.\"", Value(choice, "Option"));
        Assert.Equal("Zulu", Value(choice, "Opens"));
        Assert.Equal("Intelligence 4+", Value(choice, "Intelligence"));
        Assert.Equal("local 4 is 0", Value(choice, "Its own conditions"));
        Assert.Equal("50", Value(choice, "Reaction"));
        Assert.StartsWith("talk_p_proc: giq_option at offset 0x", Value(choice, "Call"), StringComparison.Ordinal);
        Assert.Equal("Zulu", Value(step, "Node"));
        Assert.Equal("Zulu", Value(step, "Opens"));
    }

    private static string? Value(IEnumerable<DialogueRecordDetailBuilder.DetailRow> rows, string label)
    {
        return Assert.Single(rows, row => row.Label == label).Value;
    }
}
