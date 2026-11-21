using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     DIALOGUE-STEP-PICKER where it cannot run headless (App/** is compiled by no test): the tab's "This step" rows
///     come from Core's rule over the step's SHOWN responses, and the DIAL rows take the step's quest filter. The rule
///     and the rows are tested for real in DialogueStepPickerSourceTests.
/// </summary>
public sealed class DialogueStepRecordSourceContractTests
{
    /// <summary>
    ///     StepDetailRows asks DialogueStepRules.StepRecord with the stored chain's nodes before it draws a source
    ///     INFO, and passes the quest filter to the DIAL rows. Near miss: the resolved source drawn as it is (look 42's
    ///     "This step" with another quest's INFO), or the DIAL rows built without the step's quest.
    /// </summary>
    [Fact]
    public void Step_rows_take_cores_rule_over_the_shown_responses()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        var rows = SourceContract.Extract(tab, "List<DialogueRecordDetailBuilder.DetailRow> StepDetailRows()",
            "private DialogueDetailSection? StepSection()");

        SourceContract.AssertOrderIgnoringWhitespace(rows, "DialogueStepRules.StepRecord(",
            "_dialogueStoredChain.Nodes)", "BuildRecordDetailRows(source)", "BuildDialTopicDetailRows(dial,",
            "_dialogueQuestFilter)");
        Assert.DoesNotContain("_currentDialogueSource is { } source", rows, StringComparison.Ordinal);
    }
}
