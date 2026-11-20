namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>One tolerated, reported condition of a script (see <see cref="FalloutScriptConditionKind" />).</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Offset">The file offset it concerns, or null for the whole script.</param>
/// <param name="Procedure">The procedure's index, or null for the init code or the whole script.</param>
/// <param name="Words">What a listing says about it, in plain words.</param>
internal sealed record FalloutScriptCondition(
    FalloutScriptConditionKind Kind,
    int? Offset,
    int? Procedure,
    string Words);
