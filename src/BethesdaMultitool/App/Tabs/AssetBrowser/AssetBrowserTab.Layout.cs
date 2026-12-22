using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Connects the pane to Shared's <see cref="Slfx77.Multitool.WinUI.Layout.AssetBrowserLayout" />, which owns the
///     three columns: their widths and collapsed state (kept in the workflow store under the same keys as before), the
///     narrow window, the tree's toolbar button, Ctrl+Shift+T and Ctrl+Shift+P, and the preview pane's Preview and
///     Extraction settings pages.
/// </summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>Connects the columns and restores the stored widths and collapsed panes.</summary>
    /// <param name="localization">The window's localization owner.</param>
    private void InitializePaneLayout(LocalizationController localization)
    {
        AssetColumns.RailPageChanged += AssetColumns_RailPageChanged;
        AssetColumns.SettingsFailed += AssetColumns_SettingsFailed;
        var preferences = SettingsLocation.ForApplication("BethesdaMultitool");
        AssetColumns.Initialize(localization,
            new WorkflowSettingsStore(Path.Combine(Path.GetDirectoryName(preferences)!, "workflows.json")), "Assets");
    }

    /// <summary>
    ///     Follows the open page and the preview pane's collapsed state, whatever changed them: the 3D views pause while
    ///     they are out of sight, and going back to Preview shows the browsed file again.
    /// </summary>
    /// <param name="sender">The columns.</param>
    /// <param name="args">Unused.</param>
    private void AssetColumns_RailPageChanged(object? sender, EventArgs args)
    {
        if (!_disposed)
        {
            _extraction.PageChanged();
        }
    }

    /// <summary>Logs a pane layout that could not be read or written; the layout on screen is kept.</summary>
    /// <param name="sender">The columns.</param>
    /// <param name="failure">The failure.</param>
    private void AssetColumns_SettingsFailed(object? sender, Exception failure) =>
        Logger.Instance.Warn("[AssetBrowser] Pane layout setting failed: {0}", failure.Message);

    /// <summary>Writes the last pane change, then retires the columns.</summary>
    /// <returns>Completion of the retirement.</returns>
    private async Task DisposePaneLayoutAsync()
    {
        AssetColumns.RailPageChanged -= AssetColumns_RailPageChanged;
        try
        {
            await AssetColumns.DisposeAsync();
        }
        finally
        {
            AssetColumns.SettingsFailed -= AssetColumns_SettingsFailed;
        }
    }
}
