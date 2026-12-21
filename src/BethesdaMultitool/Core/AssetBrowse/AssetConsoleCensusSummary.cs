namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The counts behind the census line under the Assets commands, over the rows the gallery shows, so the line follows
///     the search and type filter.
/// </summary>
/// <param name="Models">The NIF models among the rows, read or not.</param>
/// <param name="ConsoleModels">The models read as big-endian (console or PlayStation 3).</param>
/// <param name="DdxTextures">The DDX textures among the rows, read or not.</param>
/// <param name="Ddx3Xdo">The textures read as 3XDO.</param>
/// <param name="Ddx3Xdr">The textures read as 3XDR.</param>
/// <param name="Ddx3Pzo">The textures read as 3PZO.</param>
/// <param name="NotRead">The models and textures among the rows whose first bytes could not be read.</param>
internal sealed record AssetConsoleCensusSummary(
    int Models,
    int ConsoleModels,
    int DdxTextures,
    int Ddx3Xdo,
    int Ddx3Xdr,
    int Ddx3Pzo,
    int NotRead)
{
    /// <summary>
    ///     Whether the rows hold nothing in console form: no big-endian model, no DDX texture and no file left unread
    ///     (a PC source). The census line and the console command are then not shown.
    /// </summary>
    internal bool NothingInConsoleForm => ConsoleModels == 0 && DdxTextures == 0 && NotRead == 0;

    /// <summary>Counts the given rows against a census; rows that are no NIF or DDX are skipped.</summary>
    /// <param name="census">The source's snapshot.</param>
    /// <param name="shown">The rows to count, each once.</param>
    /// <returns>The counts.</returns>
    internal static AssetConsoleCensusSummary Of(AssetConsoleFormatCensus census, IEnumerable<AssetNode> shown)
    {
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(shown);
        int models = 0, consoleModels = 0, ddx = 0, xdo = 0, xdr = 0, pzo = 0, notRead = 0;
        foreach (var node in shown)
        {
            if (!AssetConsoleFormats.IsCandidate(node))
            {
                continue;
            }

            if (node.Kind == AssetNodeKind.Model)
            {
                models++;
            }
            else
            {
                ddx++;
            }

            if (!census.Formats.TryGetValue(node, out var format))
            {
                notRead++;
                continue;
            }

            switch (format)
            {
                case AssetConsoleFormat.ConsoleBigEndian or AssetConsoleFormat.PlayStation3:
                    consoleModels++;
                    break;
                case AssetConsoleFormat.Ddx3Xdo:
                    xdo++;
                    break;
                case AssetConsoleFormat.Ddx3Xdr:
                    xdr++;
                    break;
                case AssetConsoleFormat.Ddx3Pzo:
                    pzo++;
                    break;
            }
        }

        return new AssetConsoleCensusSummary(models, consoleModels, ddx, xdo, xdr, pzo, notRead);
    }
}
