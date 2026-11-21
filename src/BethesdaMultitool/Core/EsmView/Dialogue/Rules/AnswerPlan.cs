namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     What the conversation pane shows of the chooser for one step (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.2 to 2.6, W1
///     NV-ANSWER): the joined kind; the ONE sentence above the rows (<see cref="Text" />, plain text: row numbers
///     are no links); the rows it names (indexes into the list, empty for the counted form); how many responses may be
///     said; the row brought into view when the step is entered (the first named row, never selected; null for the
///     counted form); each row's verdict line, aligned with the list's rows (null: the row is not walked); the walk's
///     numbered lines and the state's lines, the same for every row's "How the game picks".
/// </summary>
internal sealed record AnswerPlan(
    ChoiceKind Kind,
    string Text,
    IReadOnlyList<int> NamedRows,
    int MayBeSaid,
    int? BringIntoView,
    IReadOnlyList<string?> RowVerdicts,
    IReadOnlyList<AnswerWalkLine> Lines,
    IReadOnlyList<string> StateLines)
{
    /// <summary>The sentence the count's Info note gains: which rules the line above the list applies.</summary>
    internal string? Note { get; init; }

    /// <summary>
    ///     Whether the game picks at random: a certain pool, or a split whose every leaf is a random pool (the
    ///     sentence then ends "picked at random", fix list M5).
    /// </summary>
    internal bool PickedAtRandom { get; init; }
}
