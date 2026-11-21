using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     A script is marked as code where it is made (QUEST-DIALOGUE-UI R2-1, the root cause of the owner's first
///     point): a stage's result script item, the record panel's sub-item made from it, a SCPT record's text and its
///     compiled bytes, the Dialogue tab's "Condition N" and result script rows, and a Morrowind INFO's result text in
///     the Dialogue tab. Hard Luck Blues' stage 10 holds the one-line "SetObjectiveDisplayed VES34Vault 10 1", which
///     today's line-break rule drew as plain text at the label's indent.
/// </summary>
public sealed class CodeMarkTests
{
    private const string StageScript = "SetObjectiveDisplayed VES34Vault 10 1";

    /// <summary>
    ///     Stage 10's one-line script item is code; near miss: its log entry, also a one-line value, is not; the
    ///     summary row "Result Script" is not either.
    /// </summary>
    [Fact]
    public void A_stages_one_line_result_script_is_code_and_its_log_entry_is_not()
    {
        var items = StageTenItems();

        Assert.True(Assert.Single(items, item => item.Value == StageScript).IsCode);
        Assert.False(Assert.Single(items, item => item.Label == "Log Entry").IsCode);
        Assert.False(Assert.Single(items, item => item.Label == "Result Script").IsCode);
    }

    /// <summary>
    ///     The record panel's sub-item made from the stage's script item stays code (the adapter used to drop the
    ///     mark); the log entry's sub-item does not take it. The panel draws it by the line-break rule no longer.
    /// </summary>
    [Fact]
    public void The_panel_adapter_copies_the_code_mark_to_the_sub_item()
    {
        var model = new RecordDetailModel
        {
            RecordSignature = "QUST",
            FormId = 0x00159FA0,
            Sections = [QuestStageEntrySection.Build([StageTen()], false)]
        };

        var stage = Assert.Single(RecordDetailPropertyAdapter.Convert(model), row => row.Name == "[10]");
        var subItems = stage.SubItems!;

        var script = Assert.Single(subItems, item => item.Value == StageScript);
        Assert.True(script.IsCode);
        Assert.Equal(CodeBlockKind.Inline, script.CodeKind);
        Assert.False(Assert.Single(subItems, item => item.Name == "Log Entry").IsCode);
        Assert.False(CodeBlockPlan.IsCodeValue(false, StageScript));
    }

    /// <summary>
    ///     The Dialogue tab's rows: "Condition 1" is a phrase in script terms (the code face), the result script a
    ///     block; near miss: "FormID", a one-line value beside them, is not code.
    /// </summary>
    [Fact]
    public void Condition_rows_are_script_terms_and_the_result_script_a_block()
    {
        var info = new DialogueRecord
        {
            FormId = 0x00002E56,
            Conditions = [new DialogueCondition(), new DialogueCondition()],
            ResultScripts = [new DialogueResultScript { SourceText = StageScript }]
        };

        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(info, null, id => $"Form{id:X8}",
            _ => "Speaker");

        Assert.Equal(CodeRole.Phrase, Single(rows, "Condition 1").Code);
        Assert.Equal(CodeRole.Phrase, Single(rows, "Condition 2").Code);
        Assert.Equal(CodeRole.Block, Single(rows, "Result Script").Code);
        Assert.Equal(CodeRole.None, Single(rows, "FormID").Code);
    }

    /// <summary>
    ///     A result script stored compiled only says so in words: not code. Near miss: the same row with source text.
    /// </summary>
    [Fact]
    public void A_compiled_only_result_script_row_is_words_not_code()
    {
        var info = new DialogueRecord
        {
            FormId = 0x00002E56,
            ResultScripts = [new DialogueResultScript { CompiledData = [0x7B, 0x10, 0x00, 0x00] }]
        };

        var row = Single(DialogueRecordDetailBuilder.BuildRecordDetailRows(info, null, id => $"Form{id:X8}",
            _ => "Speaker"), "Result Script");

        Assert.Equal(CodeRole.None, row.Code);
        Assert.StartsWith("Compiled only", row.Value!, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Morrowind INFO's result text, a code block entry of its view, stays a block in the Dialogue tab's rows;
    ///     near miss: a scalar entry beside it is not code.
    /// </summary>
    [Fact]
    public void A_morrowind_code_block_entry_stays_a_block_when_flattened()
    {
        var model = new RecordDetailModel
        {
            RecordSignature = "INFO",
            FormId = 1,
            Sections =
            [
                new RecordDetailSection
                {
                    Title = "Result",
                    Entries =
                    [
                        new RecordDetailEntry
                        {
                            Kind = RecordDetailEntryKind.Scalar, Label = "Speaker", Value = "Fargoth"
                        },
                        new RecordDetailEntry
                        {
                            Kind = RecordDetailEntryKind.CodeBlock, Label = "Result", Value = "Journal \"A1_1\" 10"
                        }
                    ]
                }
            ]
        };

        var rows = Tes3DialogueRecordViews.Flatten(model);

        Assert.Equal(CodeRole.Block, Single(rows, "Result").Code);
        Assert.Equal(CodeRole.None, Single(rows, "Speaker").Code);
    }

    private static DialogueRecordDetailBuilder.DetailRow Single(
        IEnumerable<DialogueRecordDetailBuilder.DetailRow> rows, string label) =>
        Assert.Single(rows, row => row.Label == label);

    private static QuestStageEntry StageTen() => new()
    {
        StageIndex = 10,
        EntryOrdinal = 1,
        LogText = "Player has quest to check out the East Pump Station.",
        ResultScripts = [new DialogueResultScript { SourceText = StageScript }]
    };

    private static IReadOnlyList<RecordDetailListItem> StageTenItems() =>
        Assert.Single(QuestStageEntrySection.Build([StageTen()], false).Entries).Items!;
}
