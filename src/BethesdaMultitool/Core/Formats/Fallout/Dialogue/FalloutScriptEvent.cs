using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     One statement of a procedure that the dialogue model reads (<see cref="FalloutScriptEvents" />), with the
///     <c>if</c> sides of its own procedure that hold it.
/// </summary>
/// <param name="Kind">What the statement is to the model.</param>
/// <param name="Procedure">The index of the procedure whose body holds it (one that owns its body).</param>
/// <param name="Statement">The statement, from <see cref="FalloutScriptStatementReader" />.</param>
/// <param name="Guards">The <c>if</c> sides of its own procedure that hold it, outermost first.</param>
/// <param name="Callee">
///     For <see cref="FalloutScriptEventKind.Call" />, the called procedure as the index of the procedure that owns
///     its body; null otherwise.
/// </param>
internal sealed record FalloutScriptEvent(
    FalloutScriptEventKind Kind,
    int Procedure,
    FalloutScriptStatement Statement,
    IReadOnlyList<FalloutScriptGuard> Guards,
    int? Callee)
{
    /// <summary>The offset of the instruction that completes the statement.</summary>
    public int Offset => Statement.Offset;

    /// <summary>The statement's opcode value (0x811E gsay_reply, 0x8005 call, ...).</summary>
    public int Value => Statement.Value;
}
