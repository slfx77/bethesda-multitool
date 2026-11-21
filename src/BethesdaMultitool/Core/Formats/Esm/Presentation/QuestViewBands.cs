using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     The Quest view's banding (R2-3): by visible line, a stage (its number, log entry, When and what it does) one
///     line, its further log entries rows of that line; each objective a line, its targets rows of that line
///     (QUEST-CONDITIONS-GUI); the quest's conditions row, the speakers row and the dialogue row a line each; every
///     section's first line after its header unshaded. The view has no open and close, so the plan of a quest never
///     changes.
/// </summary>
internal static class QuestViewBands
{
    /// <summary>The shade of each row of the view's list, in order.</summary>
    internal static bool[] For(IReadOnlyList<QuestViewRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return RowBandPlan.ByVisibleLine([.. rows.Select(Kind)]);
    }

    private static BandLineKind Kind(QuestViewRow row) => row switch
    {
        { Kind: QuestViewRowKind.SectionHeader } => BandLineKind.Header,
        { Kind: QuestViewRowKind.StageEntry, StartsStage: false } => BandLineKind.SameLine,
        { Kind: QuestViewRowKind.ObjectiveTarget } => BandLineKind.SameLine,
        _ => BandLineKind.Line
    };
}
