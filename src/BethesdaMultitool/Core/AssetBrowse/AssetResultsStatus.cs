using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The one status line of Explore > Assets, at the left end of the command row under the results (design-claude's
///     shape of December 21, 2026, after the AB3 board's footer): the list's count, then what is checked, then the console
///     census in short. The page shows it on one line trimmed to the room the commands leave, and its tooltip says it
///     whole, one part a line, the census as its full sentences. Work in progress (reading headers, extracting) is never
///     part of it: that goes to the window's status line.
/// </summary>
internal static class AssetResultsStatus
{
    /// <summary>What separates the line's parts.</summary>
    internal const string PartSeparator = " · ";

    /// <summary>What separates the census's counts inside its part.</summary>
    internal const string CountSeparator = ", ";

    /// <summary>
    ///     The list's count: every row while nothing hides one ("181,963 items", "1 item"), else the rows shown of all of
    ///     them ("1,204 of 181,963 items") while a search or the type filter hides some. The rows the type filter hides
    ///     are not counted apart.
    /// </summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="shown">The rows the list shows.</param>
    /// <param name="total">The rows of the folder or actor list before the search and the type filter.</param>
    /// <returns>The count's part.</returns>
    /// <exception cref="ArgumentNullException">The catalog is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
    internal static string Count(IStringCatalog catalog, int shown, int total)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentOutOfRangeException.ThrowIfNegative(shown);
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        if (shown != total)
        {
            return catalog.Format("AssetStatus_ShownOfItems", shown, total);
        }

        return total == 1 ? catalog.GetString("AssetStatus_OneItem") : catalog.Format("AssetStatus_Items", total);
    }

    /// <summary>What is checked for extraction and the bytes it holds ("12 checked, 4.1 MB"); null while nothing is.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="count">The checked files.</param>
    /// <param name="bytes">Their sizes added up, as the source reports them.</param>
    /// <returns>The checked part, or null.</returns>
    /// <exception cref="ArgumentNullException">The catalog is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
    internal static string? Checked(IStringCatalog catalog, int count, long bytes)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        return count == 0 ? null : catalog.Format("AssetStatus_Checked", count, AssetGalleryCells.Size(bytes, catalog));
    }

    /// <summary>
    ///     The console census in short: the console models, the DDX textures and the files not read, each only when there
    ///     are some ("412 console models, 96 DDX textures"); null when the rows hold none of them. The tooltip carries the
    ///     census whole (the models of every form and the DDX textures by kind).
    /// </summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="summary">The census's counts over the rows.</param>
    /// <returns>The census part, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string? Census(IStringCatalog catalog, AssetConsoleCensusSummary summary)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(summary);
        var counts = new List<string>(3);
        if (summary.ConsoleModels > 0)
        {
            counts.Add(catalog.Format("AssetStatus_ConsoleModels", summary.ConsoleModels));
        }

        if (summary.DdxTextures > 0)
        {
            counts.Add(catalog.Format("AssetStatus_DdxTextures", summary.DdxTextures));
        }

        if (summary.NotRead > 0)
        {
            counts.Add(catalog.Format("AssetStatus_NotRead", summary.NotRead));
        }

        return counts.Count == 0 ? null : string.Join(CountSeparator, counts);
    }

    /// <summary>The line: the parts in order on one line, an empty or missing part left out.</summary>
    /// <param name="parts">The count, the checked part, the census part and any further notes, in that order.</param>
    /// <returns>The line; empty when every part is.</returns>
    /// <exception cref="ArgumentNullException">The parts are null.</exception>
    internal static string Line(IEnumerable<string?> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return string.Join(PartSeparator, Present(parts));
    }

    /// <summary>The tooltip: the parts in order, one a line, an empty or missing part left out.</summary>
    /// <param name="parts">The line's parts, the census as its full sentences.</param>
    /// <returns>The tooltip; empty when every part is.</returns>
    /// <exception cref="ArgumentNullException">The parts are null.</exception>
    internal static string ToolTip(IEnumerable<string?> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return string.Join("\n", Present(parts));
    }

    /// <summary>The parts that hold text.</summary>
    private static IEnumerable<string> Present(IEnumerable<string?> parts) =>
        parts.Where(part => !string.IsNullOrEmpty(part)).Select(part => part!);
}
