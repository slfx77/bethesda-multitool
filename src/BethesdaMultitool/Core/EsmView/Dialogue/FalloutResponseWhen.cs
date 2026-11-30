using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     When a Fallout or Fallout 2 row is said (F12-DIALOGUE-GUI section 3): its guards, the <c>if</c> sides that hold
///     it on its step's path, outermost first, one <see cref="ConditionLine" /> each, with no truth (nothing is
///     evaluated) and no mark. A line's parts are the guard's whole term ("Gender is not male", the else side's words
///     included); its short form is the term's own ("Gender is male +1" for the first term of an and / or). A computed
///     condition ("a computed condition", "a value the script computed earlier") is in script terms: never named in a
///     row's short line, and drawn last in the full When block.
/// </summary>
internal static class FalloutResponseWhen
{
    /// <summary>The lines of a row, in the catalog its words were built in.</summary>
    /// <param name="line">The row.</param>
    /// <returns>The lines, no mark.</returns>
    internal static ResponseWhen Describe(FalloutLineDetail line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new ResponseWhen(Lines(line.Row.Guards, line.Script.Strings), null, null, null, null, null);
    }

    /// <summary>
    ///     A guard chain as condition lines. <paramref name="strings" /> must be the catalog the terms were built in: a
    ///     computed term is known by its short form, which the reader takes from it.
    /// </summary>
    /// <param name="guards">The chain, outermost first.</param>
    /// <param name="strings">The catalog the terms were built in.</param>
    /// <returns>One line per guard.</returns>
    internal static IReadOnlyList<ConditionLine> Lines(IReadOnlyList<FalloutGuardTerm> guards, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(guards);
        ArgumentNullException.ThrowIfNull(strings);
        var computed = strings.GetString("Dialogue_Fallout_Computed");
        var earlier = strings.GetString("Dialogue_Fallout_ComputedEarlier");
        var lines = new List<ConditionLine>(guards.Count);
        foreach (var guard in guards)
        {
            var term = guard.Condition;
            var script = string.Equals(term.Short, computed, StringComparison.Ordinal)
                         || string.Equals(term.Short, earlier, StringComparison.Ordinal);
            var shortWords = term.ExtraTerms > 0
                ? strings.Format("Dialogue_Fallout_ShortMore", term.Short, term.ExtraTerms.ToString(strings.Culture))
                : term.Short;
            IReadOnlyList<PhrasePart>? shortParts = null;
            if (!script && !string.Equals(shortWords, term.Text, StringComparison.Ordinal))
            {
                shortParts = [new PhrasePart(shortWords)];
            }

            lines.Add(new ConditionLine([new PhrasePart(term.Text, null, script)], null)
            {
                ShortParts = shortParts
            });
        }

        return lines;
    }
}
