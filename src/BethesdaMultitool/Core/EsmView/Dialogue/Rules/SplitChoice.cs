namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     The result of a case split (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.4; <see cref="CaseSplit" />): the JOINED kind
///     (Determined, a pool, Refused or Nothing only when every leaf agrees; else Undetermined), every entry a leaf may
///     say (<see cref="MayBeSaid" />, in walk order), whether a leaf may say nothing, the walk at the state itself
///     (<see cref="Base" />), the test it split on (null: no split), the two branches (each itself split, to the
///     bound), and whether a leaf is still open (<see cref="LeavesOpen" />: then the entries named are the chooser's
///     own over-approximation). <see cref="Leaves" /> are the walks the result joins, left to right.
/// </summary>
internal sealed record SplitChoice(
    ChoiceKind Kind,
    IReadOnlyList<WalkEntry> MayBeSaid,
    bool MayBeNothing,
    ResponseChoice Base,
    WalkTest? Test,
    SplitChoice? IfHolds,
    SplitChoice? IfNot,
    bool LeavesOpen)
{
    /// <summary>The leaf walks the result joins (the base alone when no split ran).</summary>
    internal IReadOnlyList<ResponseChoice> Leaves { get; init; } = [];
}
