using System.Globalization;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     A tiny TES3 plugin, written from the documented layout (<see cref="Tes3PluginBytes" />), with the record types
///     whose category the record tree and <c>stats</c> decide for Morrowind: one topic (DIAL), two responses (INFO)
///     after it, three start scripts (SSCR), four path grids (PGRD), five books (BOOK), six scripts (SCPT) and one
///     interior cell (CELL) placing the first book. Every generic type has a different count, so a row that names the
///     wrong type shows as a wrong count. Each test writes it to a file and loads it through the route a real plugin
///     takes, where the file analyzer sets IsTes3 and, since MW-GAME-IDENTITY, the game Morrowind (before, it read
///     the game from a TES4 header only and left it Unknown).
/// </summary>
internal static class Tes3CategoryPlugin
{
    internal const int Topics = 1;
    internal const int Responses = 2;
    internal const int StartScripts = 3;
    internal const int PathGrids = 4;
    internal const int Books = 5;
    internal const int Scripts = 6;

    /// <summary>The plugin's records after its TES3 header, in file order (a response follows its topic).</summary>
    internal static byte[][] Records()
    {
        var records = new List<byte[]>();
        for (var i = 0; i < Topics; i++)
        {
            records.Add(Record("DIAL", ("NAME", Z("latest rumors " + N(i))), ("DATA", new byte[1])));
        }

        for (var i = 0; i < Responses; i++)
        {
            records.Add(Record("INFO",
                ("INAM", Z("10" + N(i))),
                ("PNAM", Z("")),
                ("NNAM", Z("")),
                ("DATA", new byte[12]),
                ("NAME", Z("A response."))));
        }

        for (var i = 0; i < StartScripts; i++)
        {
            records.Add(Record("SSCR", ("DATA", Z("2000" + N(i))), ("NAME", Z("StartScript" + N(i)))));
        }

        for (var i = 0; i < PathGrids; i++)
        {
            records.Add(Record("PGRD",
                ("DATA", Join(S32(i), S32(0), U16(1024), U16(0))),
                ("NAME", Z("Grid " + N(i)))));
        }

        for (var i = 0; i < Books; i++)
        {
            records.Add(Record("BOOK", ("NAME", Z("bk_category_" + N(i))), ("FNAM", Z("A Book"))));
        }

        for (var i = 0; i < Scripts; i++)
        {
            records.Add(Tes3PluginBytes.Script("CategoryScript" + N(i)));
        }

        records.Add(CellPlacing("bk_category_0"));
        return [.. records];
    }

    /// <summary>Writes the plugin (the TES3 header, then <see cref="Records" />) into the directory.</summary>
    /// <param name="directory">The test's temporary directory.</param>
    /// <param name="cancellationToken">The test's cancellation token.</param>
    /// <returns>The written file's path.</returns>
    internal static async Task<string> WriteAsync(string directory, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, "Categories.esm");
        await File.WriteAllBytesAsync(path, Plugin(Records()), cancellationToken);
        return path;
    }

    private static string N(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
