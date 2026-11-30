using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The links between a script's record and its conversation in the Dialogue tab (F12-SCRIPT-RECORDS): each script
///     of the view names the FormID its record has (assigned over the install's scripts as the record source assigns
///     it), the view registers the script's dialogue link for its first step, and a row's Details link back to the
///     record. Over the Dialogue view's fixture install: TEST (list 1), QUIET (list 2, no conversation), TWIN (list
///     3), STRAY (unlisted).
/// </summary>
public sealed class FalloutDialogueViewRecordLinkTests
{
    [Fact]
    public void EachScriptOfTheViewNamesItsRecord()
    {
        // The view's ids are view ids; its scripts' record ids are the records' own. Near miss: the quest node's view
        // id (0xFF...) taken as the record.
        var view = F.View();
        var records = Records();

        foreach (var script in view.Scripts)
        {
            var record = Assert.Single(records.GenericRecords, candidate =>
                candidate.RecordType == FalloutScriptRecordSource.RecordType &&
                string.Equals(FalloutScriptRecordSource.StemOf(candidate), script.Conversation.Stem,
                    StringComparison.OrdinalIgnoreCase));
            Assert.Equal(record.FormId, script.RecordFormId);
        }

        Assert.Equal(0x56000001u, F.Script(view, "TEST").RecordFormId);
        Assert.Equal(0x56000003u, F.Script(view, "TWIN").RecordFormId);
        Assert.Equal(0x56F1B83Fu, F.Script(view, "STRAY").RecordFormId);
    }

    [Fact]
    public void TheIndexOpensEachScriptsFirstStepAtItsLink()
    {
        // TEST's link opens its Start; QUIET has no conversation and no link; the record's own FormID is not in the
        // index. Near miss: registering the record's FormID would send every link to the record (a prototype's Script,
        // a message file's script) to the Dialogue tab.
        var view = F.View();
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);
        view.AddTo(index);

        Assert.Same(F.PickerSteps(view, "TEST")[0], index[FalloutScriptRecordIds.DialogueLinkOf(0x56000001u)]);
        Assert.Same(F.PickerSteps(view, "STRAY")[0], index[FalloutScriptRecordIds.DialogueLinkOf(0x56F1B83Fu)]);
        Assert.False(index.ContainsKey(FalloutScriptRecordIds.DialogueLinkOf(0x56000002u)));
        Assert.False(index.ContainsKey(0x56000001u));
    }

    [Fact]
    public void ARowsScriptDetailLinksToTheRecord()
    {
        // Near miss: the Script row without a link (the row's words only), or linked to the view's quest id.
        var view = F.View();
        var test = F.Step(view, "TEST", "talk_p_proc").InfoChain[0].Info;
        var stray = Assert.Single(Assert.Single(F.PickerSteps(view, "STRAY")).InfoChain).Info;

        Assert.Equal(0x56000001u, Assert.Single(FalloutDialogueDetails.Row(test.Fallout!),
            row => row.Label == "Script").LinkFormId);
        Assert.Equal(0x56F1B83Fu, Assert.Single(FalloutDialogueDetails.Row(stray.Fallout!),
            row => row.Label == "Script").LinkFormId);
    }

    private static RecordCollection Records()
    {
        var records = new RecordCollection { Game = BethesdaGame.Fallout2 };
        using var files = F.Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        FalloutInstallRecords.Populate(install, records, TestContext.Current.CancellationToken);
        return records;
    }
}
