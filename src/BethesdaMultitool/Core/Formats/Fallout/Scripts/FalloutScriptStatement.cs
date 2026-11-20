namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One line of a statement listing (<see cref="FalloutScriptStatementReader" />): the instruction that completes
///     it, what it is, and the expressions it consumes.
/// </summary>
/// <param name="Offset">The offset of the instruction that completes the line.</param>
/// <param name="Index">That instruction's index in <see cref="FalloutScriptFile.Instructions" />.</param>
/// <param name="Kind">What the line is.</param>
/// <param name="Value">The instruction's opcode value.</param>
/// <param name="Arguments">
///     The values consumed, in push order: an opcode's arguments, a call's arguments, a store's value then its
///     variable number, the condition of an <c>if</c> or <c>while</c>, a return's value, a dropped value.
/// </param>
/// <param name="Callee">A call's procedure-index expression; null for the other kinds.</param>
/// <param name="Target">A jump's, an <c>if</c>'s or a <c>while</c>'s constant target, or null.</param>
internal sealed record FalloutScriptStatement(
    int Offset,
    int Index,
    FalloutScriptStatementKind Kind,
    int Value,
    IReadOnlyList<FalloutScriptExpression> Arguments,
    FalloutScriptExpression? Callee,
    int? Target)
{
    /// <summary>
    ///     True for a STATEMENT (an opcode that leaves no value, a call, a store, an exit, an unsettled opcode); false
    ///     for structure (if, while, jump, return, a dropped value). The reviews count statements so.
    /// </summary>
    public bool IsStatement => Kind is FalloutScriptStatementKind.Opcode or FalloutScriptStatementKind.Call
        or FalloutScriptStatementKind.Store or FalloutScriptStatementKind.Exit or FalloutScriptStatementKind.Raw;
}
