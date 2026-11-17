namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>How the response list's footer ends: nothing, the link back or the loop-back list.</summary>
internal enum DialogueFooterEnd
{
    None,
    ReturnLink,
    Loopback
}

/// <summary>
///     What the response list's footer shows: the "select a response" part (two or more rows, none selected) and how
///     it ends. The footer is rebuilt only when this changes (look 27's L1: it was rebuilt, loop-back list and all, on
///     every selection).
/// </summary>
internal readonly record struct DialogueFooterState(bool PickRow, DialogueFooterEnd End);

/// <summary>
///     What a selection change in the Dialogue tab's response list does (look 27's L1, the owner's "holding an arrow
///     key on a long topic keeps up"): it refills at most two rows, the one that closes and the one that opens,
///     whatever the list's length and however many selections came before; and it rebuilds the footer only when the
///     footer's state changes. Nothing here walks the list.
/// </summary>
internal static class DialogueSelectionPlan
{
    /// <summary>
    ///     The rows to refill: the closed row and the opened row, each only when it is a row of the list, the opened
    ///     one once when both are the same; never more than two.
    /// </summary>
    internal static IReadOnlyList<int> RowsToRefill(int? closed, int? opened, int rowCount)
    {
        var rows = new List<int>(2);
        if (closed is { } close && close >= 0 && close < rowCount)
        {
            rows.Add(close);
        }

        if (opened is { } open && open >= 0 && open < rowCount && open != closed)
        {
            rows.Add(open);
        }

        return rows;
    }

    /// <summary>
    ///     The footer of a list of <paramref name="rowCount" /> rows (one or more): the "select a response" part when
    ///     two or more rows and none is selected; then nothing when the active rows (the selected one, else all) have
    ///     replies, the link back when they end the conversation here (Goodbye, a result script, the parent topic's
    ///     replies), else the loop-back list.
    /// </summary>
    internal static DialogueFooterState Footer(int rowCount, bool selected, bool activeHasReplies, bool activeEndsHere)
    {
        var end = (activeHasReplies, activeEndsHere) switch
        {
            (true, _) => DialogueFooterEnd.None,
            (false, true) => DialogueFooterEnd.ReturnLink,
            _ => DialogueFooterEnd.Loopback
        };
        return new DialogueFooterState(rowCount >= 2 && !selected, end);
    }
}
