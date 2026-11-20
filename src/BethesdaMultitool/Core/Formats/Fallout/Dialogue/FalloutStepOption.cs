namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     One choice offered under a row: gsay_option (list, msg, target, reaction) or giq_option (iq, list, msg, target,
///     reaction; the five values of VERIFY.md V8a, never four). Its target is the procedure choosing it opens.
/// </summary>
/// <param name="Procedure">The procedure whose body holds the call.</param>
/// <param name="Offset">The call's offset.</param>
/// <param name="Message">The option's text.</param>
/// <param name="Target">The target procedure (its body owner), or null when it is no constant.</param>
/// <param name="TargetName">The target's name ("Node999"), or "?".</param>
/// <param name="IsIntelligenceOption">True for giq_option, which carries an Intelligence gate.</param>
/// <param name="Intelligence">
///     giq_option's iq when it is a constant: n &gt; 0 needs Intelligence n or more, n &lt; 0 Intelligence -n or
///     less, 0 nothing.
/// </param>
/// <param name="Guards">The option's guards beyond the row's, outermost first.</param>
/// <param name="Reaction">The reaction value in words.</param>
internal sealed record FalloutStepOption(
    int Procedure,
    int Offset,
    FalloutMessageRef Message,
    int? Target,
    string TargetName,
    bool IsIntelligenceOption,
    int? Intelligence,
    IReadOnlyList<FalloutGuardTerm> Guards,
    string Reaction);
