using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Xunit;
// This test namespace ends in `.Dialogue`, which shadows the models namespace of the same leaf name (as in
// DialogueRecordDetailBuilderTests).
using DialogueRecord = BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest.DialogueRecord;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The Dialogue tab's detail rows for a Morrowind INFO: with the Morrowind context, the rows are the INFO's
///     Morrowind view flattened (conditions, the stored result, the Choice steps as links), not the Fallout rows.
///     Without the context, or for another game's INFO, the builder is unchanged.
/// </summary>
public sealed class DialogueRecordDetailBuilderTes3Tests
{
    /// <summary>Near miss: the Fallout rows (Info Index, Endianness) for a TES3 INFO.</summary>
    [Fact]
    public void ATes3InfoShowsItsMorrowindView()
    {
        var records = Tes3DialogueFixtures.ChoiceFixture();
        var context = Tes3DialogueContext.For(records);
        var offer = records.Dialogues.Single(info => info.FormId == 0x00000011);
        var answer = records.Dialogues.Single(info => info.FormId == 0x00000012);

        var offerRows = Rows(offer, context);
        var answerRows = Rows(answer, context);

        Assert.Contains(offerRows, row => row.Label == "Result (stored source)" &&
                                          row.Value == "Choice \"Yes\" 1 \"No\" 2");
        Assert.Contains(offerRows, row => row.Label == "Choice 1" && row.Value == "Yes" &&
                                          row.LinkFormId == 0xFF800000u);
        Assert.Contains(answerRows, row => row.Label == "Condition 1" &&
                                           row.Value == "Function Choice = 1  [01500]");
        Assert.DoesNotContain(offerRows, row => row.Label is "Info Index" or "Endianness");
    }

    [Fact]
    public void WithoutTheContextTheRowsAreUnchanged()
    {
        var records = Tes3DialogueFixtures.ChoiceFixture();
        var offer = records.Dialogues.Single(info => info.FormId == 0x00000011);

        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(offer, null, _ => "?", _ => "?");

        Assert.Equal("FormID", rows[0].Label);
        Assert.Contains(rows, row => row.Label == "Info Index");
    }

    /// <summary>
    ///     The panel under a Choice button names the step as ours. Near miss: the Fallout topic rows ("Topic FormID"
    ///     0xFF800000, "Topic Type").
    /// </summary>
    [Fact]
    public void AChoiceStepPanelIsLabeledAsAStep()
    {
        var view = Tes3DialogueTreeBuilder.For(Tes3DialogueFixtures.ChoiceFixture());
        var offer = view.FindInfo(0x00000011);
        Assert.NotNull(offer);

        var rows = DialogueRecordDetailBuilder.BuildTopicDetailRows(offer.ChoiceTopics[0], offer, _ => "?");

        Assert.Equal("Choice Step", rows[0].Label);
        Assert.Contains(rows, row => row.Label == "Choice" && row.Value == "Yes");
        Assert.DoesNotContain(rows, row => row.Label is "Topic FormID" or "Topic Type");
    }

    private static List<DialogueRecordDetailBuilder.DetailRow> Rows(DialogueRecord info, Tes3DialogueContext context)
    {
        return DialogueRecordDetailBuilder.BuildRecordDetailRows(info, null, _ => "?", _ => "?", tes3: context);
    }
}
