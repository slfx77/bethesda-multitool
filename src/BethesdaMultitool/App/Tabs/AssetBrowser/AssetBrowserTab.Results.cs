using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Connects the bar over the results (<see cref="AssetResultsToolbar" />): the search, Include subfolders, the sort
///     menu, and the two checks of the row under it. Select visible checks the files the results show; Select all checks
///     every file in the folder shown, with what the search and the type filter hide.
/// </summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>Connects the retained bar once.</summary>
    /// <param name="localization">The window's localization owner.</param>
    private void InitializeResultsToolbar(LocalizationController localization)
    {
        _results.Initialize(localization);
        _results.SettingsFailed += GallerySettingsFailed;
        _results.SelectVisibleRequested += (_, _) => ToggleVisibleFiles();
        _results.View.Search.TextChanged += GallerySearchChanged;
        _results.View.Recursive.Click += GalleryRecursive_Click;
        _results.View.SelectFolder.Click += (_, _) => SelectGalleryFolderContents();
        // The menu lists the columns the open source fills, so it is made each time it opens.
        var sorts = new MenuFlyout();
        sorts.Opening += (_, _) => _galleryTable?.PopulateSortMenu(sorts);
        _results.View.Sort.Flyout = sorts;
    }

    /// <summary>
    ///     Checks the files the results show, or, when all of them are checked, unchecks them; checks on files the search
    ///     or the type filter hides stay, and so does the preview.
    /// </summary>
    private void ToggleVisibleFiles()
    {
        if (CurrentAssetSelection is not { } selection || _galleryProjection is not { } projection)
        {
            RefreshVisibleCheck();
            return;
        }

        var files = (ShownAssetFiles(selection) ?? projection.VisibleItems)
            .Where(node => node.IsExtractable && selection.Checks.ContainsNode(node))
            .ToArray();
        var check = files.Any(node => node.IsChecked != true);
        selection.Checks.Apply(selection.Snapshot, files.Select(node => new AssetCheckChange<AssetNode>(node, check)));
        // A command that changed nothing raises no change, yet the box already moved.
        RefreshVisibleCheck();
    }

    /// <summary>Shows on Select visible whether all, some or none of the shown files are checked.</summary>
    private void RefreshVisibleCheck()
    {
        var hasFiles = false;
        var hasChecked = false;
        var hasUnchecked = false;
        if (CurrentAssetSelection is not null && _galleryProjection is { } projection)
        {
            var noneChecked = _extraction.CheckedCount == 0;
            foreach (var node in projection.VisibleItems)
            {
                if (!node.IsExtractable)
                {
                    continue;
                }

                hasFiles = true;
                hasChecked |= node.IsChecked != false;
                hasUnchecked |= node.IsChecked != true;
                // One file is enough to enable the box, and one of each to show it mixed.
                if (noneChecked || (hasChecked && hasUnchecked))
                {
                    break;
                }
            }
        }

        _results.ShowVisibleCheck(hasFiles, hasChecked && hasUnchecked ? null : hasChecked);
    }
}
