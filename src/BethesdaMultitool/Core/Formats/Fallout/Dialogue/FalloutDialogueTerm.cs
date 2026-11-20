namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     A value or a condition of a script in words, with its names resolved from the game's own files
///     (<see cref="FalloutConditionWords" />): it no longer needs its file.
/// </summary>
/// <param name="Text">
///     The whole term (a guard's term with its side: "Gender is not male", "not (Intelligence &lt; 4)").
/// </param>
/// <param name="Short">
///     The short form shown up front (DESIGN-F12 section 3): a named value compared with a constant in the game's
///     words, the first term of an and / or, "a value the script computed earlier", or "a computed condition".
/// </param>
/// <param name="ExtraTerms">How many terms of an and / or the short form leaves out.</param>
internal sealed record FalloutDialogueTerm(string Text, string Short, int ExtraTerms)
{
    /// <summary>A term whose short form is its whole text.</summary>
    /// <param name="text">The words.</param>
    /// <returns>The term.</returns>
    public static FalloutDialogueTerm Plain(string text)
    {
        return new FalloutDialogueTerm(text, text, 0);
    }
}
