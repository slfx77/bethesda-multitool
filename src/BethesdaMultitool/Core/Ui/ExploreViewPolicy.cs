using BethesdaMultitool.Core.Analysis;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Portable pane and variant decisions consumed by the registered WinUI Explore shell.</summary>
internal static class ExploreViewPolicy
{
    /// <summary>The retained rich-record pane and its scoped status slot.</summary>
    internal const string DataPane = "Explore.Data";

    /// <summary>The retained asset/classic-map pane and its scoped status slot.</summary>
    internal const string AssetsPane = "Explore.Assets";

    /// <summary>Chooses the existing classic map surface while plugin records retain their native world surface.</summary>
    /// <param name="hasRecords">Whether the current record source has completed loading.</param>
    /// <param name="sourceType">The completed record source's kind.</param>
    /// <returns>True for classic or asset-only sources, false for a loaded plugin/save/dump source.</returns>
    internal static bool UsesClassicMaps(bool hasRecords, AnalysisFileType sourceType)
    {
        return !hasRecords || sourceType == AnalysisFileType.ClassicGameData;
    }

    /// <summary>Restricts the window's record-history buttons to the actually presented record owner.</summary>
    /// <param name="paneId">The shell's settled effective pane, or null outside Explore.</param>
    /// <returns>True only when those buttons operate the displayed Explore record document.</returns>
    internal static bool OwnsRecordNavigation(string? paneId)
    {
        return string.Equals(paneId, DataPane, StringComparison.Ordinal);
    }
}
