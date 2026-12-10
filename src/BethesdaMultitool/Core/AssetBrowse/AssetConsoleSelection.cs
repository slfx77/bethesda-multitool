namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What Select console files checks among the rows it is given: each row whose census format needs converting
///     (<see cref="AssetConsoleFormats.NeedsConversion" />: a big-endian or PlayStation 3 NIF, or a DDX of any of the
///     three kinds), in row order, and which conversions those rows need. A PC-form NIF, one not recognized and one the
///     census could not read are left out.
/// </summary>
/// <param name="Picks">The console models and DDX textures among the rows, in row order.</param>
/// <param name="AnyNif">Whether a console model (big-endian or PlayStation 3 NIF) is among the picks.</param>
/// <param name="AnyDdx">Whether a DDX texture is among the picks.</param>
internal sealed record AssetConsoleSelection(IReadOnlyList<AssetNode> Picks, bool AnyNif, bool AnyDdx)
{
    /// <summary>Picks the console files among the rows by the census's value for each.</summary>
    /// <param name="rows">The rows the command acts on, in the order they are shown.</param>
    /// <param name="census">The source's header census.</param>
    /// <returns>The picks in row order, and whether any NIF and any DDX is among them.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static AssetConsoleSelection Pick(IEnumerable<AssetNode> rows, AssetConsoleFormatCensus census)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(census);
        var picks = new List<AssetNode>();
        var anyNif = false;
        var anyDdx = false;
        foreach (var row in rows)
        {
            var format = census.FormatOf(row);
            if (!AssetConsoleFormats.NeedsConversion(format))
            {
                continue;
            }

            picks.Add(row);
            if (format is AssetConsoleFormat.ConsoleBigEndian or AssetConsoleFormat.PlayStation3)
            {
                anyNif = true;
            }
            else
            {
                anyDdx = true;
            }
        }

        return new AssetConsoleSelection(picks.AsReadOnly(), anyNif, anyDdx);
    }
}
