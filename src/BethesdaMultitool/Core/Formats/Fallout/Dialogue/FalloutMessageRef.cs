namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The text of a line, an option or a float as the script gives it (DESIGN-F12 section 3), resolved by the list
///     rule (list n is <c>SCRIPTS.LST</c> line n - 1) for a LISTED script only: a script SCRIPTS.LST does not name
///     keeps its list and number and never gets a text, because its list numbers name other characters' files (R7).
/// </summary>
/// <param name="Kind">How the text is given.</param>
/// <param name="List">The message list, when it is a constant.</param>
/// <param name="Numbers">The message numbers it can be, in order (one for a constant pair).</param>
/// <param name="Texts">The text of each number, null where the file has none or the script is not listed.</param>
/// <param name="Missing">The numbers of a range the file lacks.</param>
/// <param name="Words">The whole reference in words, as a row or an option shows it.</param>
internal sealed record FalloutMessageRef(
    FalloutMessageRefKind Kind,
    int? List,
    IReadOnlyList<int> Numbers,
    IReadOnlyList<string?> Texts,
    IReadOnlyList<int> Missing,
    string Words)
{
    /// <summary>A reference with no list and no numbers, only its words.</summary>
    /// <param name="kind">How the text is given.</param>
    /// <param name="words">The words.</param>
    /// <returns>The reference.</returns>
    public static FalloutMessageRef Bare(FalloutMessageRefKind kind, string words)
    {
        return new FalloutMessageRef(kind, null, [], [], [], words);
    }
}
