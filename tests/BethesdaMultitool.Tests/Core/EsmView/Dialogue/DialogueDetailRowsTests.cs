using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name.
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     Look 27's L4 and L5 on Oblivion's Heirloom (INFO 0x00002E56, at 0x104E5ACA in Oblivion.esm): an opened row's
///     Details says each stored fact once, and an offset the load does not carry is not shown.
/// </summary>
public sealed class DialogueDetailRowsTests
{
    private static readonly DetailRow FormId = new("FormID", "0x00002E56");
    private static readonly DetailRow Speaker = new("Speaker", "Newheim the Portly (0x00035740)", 0x35740);
    private static readonly DetailRow Topic = new("Topic", "Heirloom", 0x35680);

    /// <summary>
    ///     An offset of 0 (the load did not carry it) gives no Offset row; a real one is shown. Near miss:
    ///     "Offset 0x00000000".
    /// </summary>
    [Fact]
    public void An_offset_the_load_does_not_carry_is_not_shown()
    {
        var unknown = Rows(new DialogueRecord { FormId = 0x2E56 });
        var known = Rows(new DialogueRecord { FormId = 0x2E56, Offset = 0x104E5ACA });

        Assert.DoesNotContain(unknown, row => row.Label == "Offset");
        Assert.Equal("0x104E5ACA", Assert.Single(known, row => row.Label == "Offset").Value);
    }

    /// <summary>
    ///     The step's rows the response's rows already hold (the same INFO's FormID, topic and speaker) go; a row
    ///     that differs stays; the lead "Speaker" row goes when a stored "Speaker" row says it. Near miss: the speaker
    ///     named three times, or the step's whole list repeated.
    /// </summary>
    [Fact]
    public void Each_stored_fact_is_shown_once()
    {
        DetailRow[] response = [FormId, Topic, Speaker];
        DetailRow[] step = [FormId, Topic, Speaker, new("Quest", "Newheim's Flagon", 0x2E60)];
        DetailRow[] lead =
        [
            new("Speaker", "Newheim the Portly", 0x35740),
            new("Lines stored in", "0x0006AE39", 0x6AE39)
        ];

        Assert.Equal("Quest", Assert.Single(DialogueRecordDetailBuilder.NotShown(step, response)).Label);
        Assert.Empty(DialogueRecordDetailBuilder.NotShown(response, response));
        Assert.Equal("Lines stored in", Assert.Single(DialogueRecordDetailBuilder.LeadNotStored(lead, response)).Label);
        Assert.Equal(2, DialogueRecordDetailBuilder.LeadNotStored(lead, [FormId]).Count);
    }

    private static List<DetailRow> Rows(DialogueRecord info) =>
        DialogueRecordDetailBuilder.BuildRecordDetailRows(info, null, _ => "?", _ => "?");
}
