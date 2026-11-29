namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     One script file as the records read it: its key and spelling, its Latin-1 text (the same string the record's
///     Source holds when kept; one byte one character, so an offset in it is a byte offset in the file), the reader's
///     parse with kept tokens, and the line starts of the text by the record rule (<see cref="ShadowkeySimkinLines" />).
///     The install's binary files are LITTLE-endian (the N-Gage's ARM); nothing here reads them. See
///     docs/formats/reference/shadowkey.md.
/// </summary>
/// <param name="Key">The normalized relative path.</param>
/// <param name="RelativePath">The path as the install spells it.</param>
/// <param name="Text">The file's bytes as Latin-1.</param>
/// <param name="Script">The reader's parse of the text, with kept tokens.</param>
/// <param name="LineStarts">The line starts of the text (<see cref="ShadowkeySimkinLines.Starts" />).</param>
internal sealed record ShadowkeyParsedScript(
    string Key, string RelativePath, string Text, ShadowkeySimkinScript Script, int[] LineStarts)
{
    /// <summary>
    ///     One body per entry of the parse's <see cref="ShadowkeySimkinScript.Methods" />, in that order
    ///     (<see cref="ShadowkeySimkinStatements.Read" />); empty when no body was cut.
    /// </summary>
    public IReadOnlyList<ShadowkeySimkinBody> Bodies { get; init; } = [];
}
