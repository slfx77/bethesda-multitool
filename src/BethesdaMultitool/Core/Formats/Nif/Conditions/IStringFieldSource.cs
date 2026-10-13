namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     A field map that can also say whether a string field holds text, for the strict grammar's <c>$</c> operand (cut-2
///     package K7, <see cref="StringPresenceNode" />). The NIF block decoder's scope view implements it; the fail-open
///     evaluators never need it.
/// </summary>
internal interface IStringFieldSource
{
    /// <summary>
    ///     True when the named field decoded as a string that holds at least one byte: a header string-table reference
    ///     that resolves to a non-empty entry, or a non-empty inline sized string. False for index -1, an empty entry, an
    ///     empty sized string and a field declared but absent.
    /// </summary>
    /// <param name="name">The field name, without the <c>$</c>.</param>
    /// <returns>Whether the string holds text.</returns>
    bool IsStringPresent(string name);
}
