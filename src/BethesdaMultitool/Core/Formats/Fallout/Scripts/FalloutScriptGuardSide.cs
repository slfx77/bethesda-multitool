namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>Which side of an <c>if</c> holds an instruction.</summary>
internal enum FalloutScriptGuardSide
{
    /// <summary>Between the <c>if</c> and its else target: the instruction runs when the condition is not 0.</summary>
    Then,

    /// <summary>
    ///     Between the else target and the target of the jump that closes the then side: the instruction runs when the
    ///     condition is 0.
    /// </summary>
    Else
}
