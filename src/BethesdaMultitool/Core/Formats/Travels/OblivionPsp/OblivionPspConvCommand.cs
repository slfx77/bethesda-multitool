namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A <c>CONV</c> message of an Oblivion PSP conversation Action, split as rule 11 of the program reading splits it
///     (Read by both, for 2007-4-27): the tag that selects the Choices filed under it (exact, case-sensitive), and the word
///     after it. The word exactly <c>ON</c> offers them (a taken Choice stays taken); any other word withdraws them.
/// </summary>
/// <param name="Tag">The parameter's text before its first space.</param>
/// <param name="Word">The parameter's text after that space; null when there is none.</param>
internal readonly record struct OblivionPspConvCommand(string Tag, string? Word)
{
    /// <summary>The word that offers the Choices.</summary>
    public const string OnWord = "ON";

    /// <summary>Whether the word is exactly <c>ON</c> (ordinal).</summary>
    public bool IsOn => string.Equals(Word, OnWord, StringComparison.Ordinal);
}
