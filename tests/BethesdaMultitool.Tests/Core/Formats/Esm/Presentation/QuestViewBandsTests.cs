using BethesdaMultitool.Core.Formats.Esm.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     The Quest view's banding (QuestViewBands, R2-3): a stage is one line however many log entries it has, each
///     objective one, the speakers and dialogue rows one each, every section's first line after its header unshaded.
/// </summary>
public sealed class QuestViewBandsTests
{
    private static readonly bool[] HardLuckBluesShades =
        [false, false, true, false, false, false, false, true, false, true];

    /// <summary>
    ///     Stages 10, 20 and 25 (25 with two log entries), then Objectives 10 and 20, the speakers and the dialogue
    ///     row: F, T, F for the stages, F for 25's second entry (its stage's line), then F, T, F, T after the header.
    ///     Near miss: 25's second entry as a line of its own would be shaded and move every row below.
    /// </summary>
    [Fact]
    public void A_stage_is_one_line_and_each_section_starts_unshaded()
    {
        QuestViewRow[] rows =
        [
            new(QuestViewRowKind.SectionHeader, "Stages"),
            Stage("Stage 10", true),
            Stage("Stage 20", true),
            Stage("Stage 25, entry 1", true),
            Stage("Stage 25, entry 2", false),
            new(QuestViewRowKind.SectionHeader, "Objectives"),
            new(QuestViewRowKind.Objective, "Objective 10"),
            new(QuestViewRowKind.Objective, "Objective 20"),
            new(QuestViewRowKind.Speakers, "Speakers"),
            new(QuestViewRowKind.Dialogue, "Dialogue")
        ];

        var shades = QuestViewBands.For(rows);

        Assert.Equal(HardLuckBluesShades, shades);
        Assert.NotEqual(HardLuckBluesShades, QuestViewBands.For(
            [.. rows.Select(row => row.Kind == QuestViewRowKind.StageEntry ? row with { StartsStage = true } : row)]));
    }

    /// <summary>A quest without rows has no band.</summary>
    [Fact]
    public void An_empty_view_has_no_band()
    {
        Assert.Empty(QuestViewBands.For([]));
    }

    private static QuestViewRow Stage(string lead, bool starts) =>
        new(QuestViewRowKind.StageEntry, lead) { StartsStage = starts };
}
