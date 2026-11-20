namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     An <c>if</c> that guards an instruction, with the SIDE that holds it. Two instructions are alternatives exactly
///     when one <c>if</c> holds them on opposite sides (the dialogue model's moments rest on that). A <c>while</c> is
///     never a guard (<see cref="FalloutScriptFlow.LoopsOf" />).
/// </summary>
/// <param name="Branch">The <c>if</c>.</param>
/// <param name="Side">The side that holds the instruction.</param>
internal readonly record struct FalloutScriptGuard(FalloutScriptBranch Branch, FalloutScriptGuardSide Side)
{
    /// <summary>The <c>if</c>'s offset (its 802F word).</summary>
    public int IfOffset => Branch.Offset;

    /// <summary>True on the else side: the instruction runs only when the condition is 0.</summary>
    public bool Negated => Side == FalloutScriptGuardSide.Else;
}
