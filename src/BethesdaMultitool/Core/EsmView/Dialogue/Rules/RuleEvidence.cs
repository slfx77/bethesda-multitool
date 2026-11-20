namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     How a rule the app applies is known, ordered strongest to weakest (a larger value is weaker): read in the game's
///     program by one reader and confirmed by a second, read by one reader only, inferred (from names or a fit with the
///     data), or our own decision. A rule with parts of different evidence is as strong as its weakest part
///     (<see cref="DialogueRuleRef" />).
/// </summary>
internal enum RuleEvidence
{
    ReadByBoth,
    ReadByOne,
    Inferred,
    Ours
}
