using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     One <c>if</c> side that holds a row of a step, on the path the step took to it: the offsets of the calls that
///     led into the procedure (<paramref name="Path" />), the <c>if</c>'s offset and side, and its condition in words.
///     Two rows are ALTERNATIVES exactly when one <c>if</c> on one path holds them on opposite sides
///     (<see cref="AreAlternatives" />).
/// </summary>
/// <param name="Path">
///     The offsets of the calls the step entered to reach the <c>if</c>'s procedure, outermost first.
/// </param>
/// <param name="IfOffset">The <c>if</c>'s offset (its 802F word).</param>
/// <param name="Side">The side that holds the row.</param>
/// <param name="Procedure">The procedure whose body holds the <c>if</c>.</param>
/// <param name="Condition">The condition with its side, in words.</param>
internal sealed record FalloutGuardTerm(
    IReadOnlyList<int> Path,
    int IfOffset,
    FalloutScriptGuardSide Side,
    int Procedure,
    FalloutDialogueTerm Condition)
{
    /// <summary>Whether this guard is the same <c>if</c> on the same path as <paramref name="other" />.</summary>
    /// <param name="other">Another guard.</param>
    /// <returns>True for the same <c>if</c>, whatever the side.</returns>
    public bool SameIf(FalloutGuardTerm other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return IfOffset == other.IfOffset && Path.SequenceEqual(other.Path);
    }

    /// <summary>
    ///     Whether two guard chains hold their rows on opposite sides of one <c>if</c> on one path: then at most one of
    ///     the two runs.
    /// </summary>
    /// <param name="first">One row's guards.</param>
    /// <param name="second">The other's.</param>
    /// <returns>True for alternatives.</returns>
    public static bool AreAlternatives(IReadOnlyList<FalloutGuardTerm> first, IReadOnlyList<FalloutGuardTerm> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        foreach (var guard in second)
        {
            foreach (var other in first)
            {
                if (other.SameIf(guard) && other.Side != guard.Side)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
