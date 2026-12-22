using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.WinUI.Browsing;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Connects Shared's tree pane to the opened source (<see cref="AssetTreeSource" />): a picked row lists its folder
///     in the gallery and is previewed, a container opens through Explore, and Up one level leaves the folder shown.
/// </summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>Connects the retained tree once; Alt+Up acts anywhere in the page's columns.</summary>
    /// <param name="localization">The window's localization owner.</param>
    private void InitializeTree(LocalizationController localization)
    {
        AssetTree.Initialize(localization, "Assets");
        AssetTree.AcceleratorScope = AssetColumns;
        AssetTree.SelectionChanged += AssetTree_SelectionChanged;
        AssetTree.ItemInvoked += AssetTree_ItemInvoked;
        AssetTree.OpenRequested += AssetTree_OpenRequested;
        AssetTree.ItemActivated += AssetTree_ItemActivated;
        AssetTree.UpRequested += (_, args) => args.Handled = GoUpOneLevel();
    }

    /// <summary>Shows the prepared source's tree in place of the previous one.</summary>
    /// <param name="selection">The source's prepared selection.</param>
    private void ShowTree(AssetTreeSelection selection)
    {
        AssetTree.Bind(new AssetTreeSource(selection,
            OblivionPspModelFileSystem.ArchiveOf(selection.Session.FileSystem) is not null, () => _treeVisibility,
            () => _galleryProjection?.Folder, IsCurrentAssetNode, node => ArchiveOpenRequest(node) is not null));
        UpdateUpOneLevel();
    }

    /// <summary>
    ///     A row the person picked: its folder is listed and the row previewed. A selection the page mirrors into the
    ///     tree raises no event.
    /// </summary>
    /// <param name="sender">The tree pane.</param>
    /// <param name="args">The picked node.</param>
    private void AssetTree_SelectionChanged(object? sender, AssetTreeEventArgs args)
    {
        if (args.Node is not AssetNode node || !IsCurrentAssetNode(node))
        {
            return;
        }

        // A row picked in the tree ends a reveal still waiting for its gallery order (RevealGalleryTile).
        _galleryReveal = null;
        // A file's own folder is the useful scope when a leaf is picked, so the gallery keeps
        // showing its siblings rather than emptying; a plugin whose actors are listed, and each
        // of those actors, shows the actors (AssetGalleryProjection.TryShowScope).
        ShowGallery(node);
        if (ReferenceEquals(node, _previewNode))
        {
            return;
        }

        ShowLevel2D(node);
        ShowPreview(node);
    }

    /// <summary>
    ///     Invoking the item that is already the previewed node (a click, Enter or Space) raises no selection change:
    ///     it shows that node's quest page again, so a page that ended on Busy is prepared again; every other preview
    ///     is left as it is (<see cref="ShowQuestAgain" />).
    /// </summary>
    /// <param name="sender">The tree pane.</param>
    /// <param name="args">The invoked node.</param>
    private void AssetTree_ItemInvoked(object? sender, AssetTreeEventArgs args)
    {
        if (args.Node is AssetNode node && IsCurrentAssetNode(node))
        {
            ShowQuestAgain(node);
        }
    }

    /// <summary>Open archive, or a double-click on a container: Explore replaces the source.</summary>
    /// <param name="sender">The tree pane.</param>
    /// <param name="args">The container, marked handled when it opens.</param>
    private void AssetTree_OpenRequested(object? sender, AssetTreeEventArgs args)
    {
        args.Handled = args.Node is AssetNode node && TryOpenArchive(node);
    }

    /// <summary>A double-click on a sound or a movie plays it in the preview.</summary>
    /// <param name="sender">The tree pane.</param>
    /// <param name="args">The activated node, marked handled when it plays.</param>
    private void AssetTree_ItemActivated(object? sender, AssetTreeEventArgs args)
    {
        args.Handled = args.Node is AssetNode node && TryPlayActivated(node);
    }
}
