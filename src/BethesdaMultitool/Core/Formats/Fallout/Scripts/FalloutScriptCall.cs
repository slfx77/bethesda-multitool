namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>One call (0x8005) of a procedure body.</summary>
/// <param name="Offset">The 8005's offset.</param>
/// <param name="Procedure">The called procedure's index when it is a literal; null for a dynamic call.</param>
/// <param name="ArgumentCount">The argument count when it is a literal; null otherwise.</param>
/// <param name="Expression">The whole call as an expression, or null when it is not a straight run.</param>
/// <param name="Caller">The index of the procedure whose body holds the call; null in the init code.</param>
/// <param name="Guards">The <c>if</c> sides that hold the call, outermost first.</param>
internal sealed record FalloutScriptCall(
    int Offset,
    int? Procedure,
    int? ArgumentCount,
    FalloutScriptExpression? Expression,
    int? Caller,
    IReadOnlyList<FalloutScriptGuard> Guards)
{
    /// <summary>
    ///     True when the procedure is chosen at run time (a name looked up: 908 Fallout 2 sites, 1 Fallout; its
    ///     candidates are the names the script stores, <see cref="FalloutScriptFlow.StoredNamesOf" />).
    /// </summary>
    public bool IsDynamic => Procedure is null;
}
