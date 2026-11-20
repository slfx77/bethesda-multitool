namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One <c>if</c> (0x802F) or <c>while</c> (0x8030) of a procedure body: its kind, its condition, and where it
///     jumps when the condition is 0 (the else side of an <c>if</c>, the exit of a <c>while</c>).
/// </summary>
/// <param name="Offset">The 802F or 8030's offset.</param>
/// <param name="Kind">
///     <see cref="FalloutScriptControlKind.If" /> or <see cref="FalloutScriptControlKind.While" />.
/// </param>
/// <param name="Condition">The condition as an expression, or null when it is not a straight run.</param>
/// <param name="ElseTarget">The offset jumped to when the condition is 0, or null when it is not a constant.</param>
internal sealed record FalloutScriptBranch(
    int Offset,
    FalloutScriptControlKind Kind,
    FalloutScriptExpression? Condition,
    int? ElseTarget)
{
    /// <summary>True for a <c>while</c>, a kind of its own: its body is a loop, not a side of a choice.</summary>
    public bool IsWhile => Kind == FalloutScriptControlKind.While;
}
