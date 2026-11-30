namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>One line of <c>SCRIPTS\SCRIPTS.LST</c>: <c>name.int ; comment # tags</c>.</summary>
/// <param name="Line">The line's 0-based index: the number a map header (minus one) and a prototype name.</param>
/// <param name="Name">
///     The file name as the line spells it (<c>Killian.int</c>; three Fallout lines say <c>.ssl</c>).
/// </param>
/// <param name="Stem">The name without its extension, the key a script file is matched by.</param>
/// <param name="Comment">The text after the first <c>;</c> up to the first <c>#</c>, trimmed.</param>
/// <param name="LocalVariables">The <c>local_vars=</c> tag's count, or null when the line has none.</param>
/// <param name="MapInit">
///     True when the line carries the <c>map_init</c> tag (132 Fallout lines, no Fallout 2 line).
/// </param>
internal sealed record FalloutScriptListEntry(
    int Line,
    string Name,
    string Stem,
    string Comment,
    int? LocalVariables,
    bool MapInit)
{
    /// <summary>The message list number of this line: line n is list n + 1.</summary>
    public int ListNumber => Line + 1;

    /// <summary>
    ///     The line as stored, its CR removed (<c>Killian.int ; Killian, law enforcement in Junktown #
    ///     local_vars=8</c>): what a script's record keeps, so the list can be read again from the records
    ///     (<see cref="FalloutScriptList.FromLines" />).
    /// </summary>
    public string Text { get; init; } = string.Empty;
}
