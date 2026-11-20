using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     Names a Fallout map's own script for <c>classic map info</c>. The header's word at +36 is a 1-BASED
///     <c>SCRIPTS.LST</c> number with 0 for none (<see cref="FalloutMapFile.ScriptLine" />), so the name is line
///     word - 1 of the install's list, read through the mount of the install the input belongs to (a DAT archive
///     with <c>-e</c>, or a loose map inside the install). A map read outside an install keeps its line number.
/// </summary>
internal static class FalloutMapScriptName
{
    /// <summary>
    ///     The script part of the info line: "BroDead (list 659)", "none", or the line with why it is unnamed.
    /// </summary>
    /// <param name="map">The map.</param>
    /// <param name="input">The command's input path (the archive or the loose map).</param>
    /// <returns>The text.</returns>
    public static string Describe(FalloutMapFile map, string input)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (map.ScriptLine is not { } line)
        {
            return CliText.Get("Cli_ClassicMap_FalloutScriptNone");
        }

        var listNumber = line + 1;
        if (!FalloutScriptInstall.TryLocate(input, out var game, out var root))
        {
            return CliText.Format("Cli_ClassicMap_FalloutScriptUnnamed", line, listNumber,
                CliText.Get("Cli_ClassicMap_FalloutScriptNoInstall"));
        }

        try
        {
            using var install = FalloutScriptInstall.Open(game, root);
            return install.List?.EntryForList(listNumber) is { } entry
                ? CliText.Format("Cli_ClassicMap_FalloutScriptNamed", entry.Stem, listNumber)
                : CliText.Format("Cli_ClassicMap_FalloutScriptUnnamed", line, listNumber,
                    CliText.Get("Cli_ClassicMap_FalloutScriptNoLine"));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
                                              or UnauthorizedAccessException)
        {
            return CliText.Format("Cli_ClassicMap_FalloutScriptUnnamed", line, listNumber, exception.Message);
        }
    }
}
