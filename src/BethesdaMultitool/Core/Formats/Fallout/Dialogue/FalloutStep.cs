namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     What happens when a procedure runs (DESIGN-F12 section 4, "The step"): its statements in code order with every
///     static call entered (depth 6; a procedure already on the path is not entered again), as rows numbered by
///     moment, each with the options it is followed by.
/// </summary>
/// <param name="Kind">Start, node or choice.</param>
/// <param name="Procedure">The procedure (its body owner).</param>
/// <param name="Name">The procedure's name.</param>
/// <param name="Rows">The rows, in walk order; never empty.</param>
/// <param name="NotEntered">The calls the walk did not enter (recursion, or the depth bound), by callee name.</param>
/// <param name="Cut">True when the walk stopped at its bound of 600 events.</param>
internal sealed record FalloutStep(
    FalloutStepKind Kind,
    int Procedure,
    string Name,
    IReadOnlyList<FalloutStepRow> Rows,
    IReadOnlyList<string> NotEntered,
    bool Cut)
{
    /// <summary>The rows that are lines said in the dialogue window.</summary>
    public IEnumerable<FalloutStepRow> Lines => Rows.Where(static row => row.Kind == FalloutStepRowKind.Line);
}
