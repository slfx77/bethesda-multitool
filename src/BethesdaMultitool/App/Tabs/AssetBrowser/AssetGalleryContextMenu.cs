using System.Runtime.InteropServices;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Browsing;
using Windows.ApplicationModel.DataTransfer;

namespace BethesdaMultitool;

/// <summary>
///     Supplies the gallery's per-asset menu commands (open the file's map in the Map Viewer, copy the file name, copy the
///     source-relative path) in both the Details (List) and Thumbnail views, for a right-click, press and hold, Shift+F10
///     or the Menu key.
///     <para>
///         The commands are added to the Shared gallery's <see cref="ThumbnailGallery.ItemContextRequested" />, which
///         validates the gesture's tile, shows the one menu and never selects, previews or checks the tile. In the
///         Details view the Shared table mounted by <see cref="AssetGalleryTable" /> appends its own Copy for the cell
///         under the pointer after a separator. What the menu offers is decided in Core by
///         <see cref="AssetCopyCommands" /> and <see cref="AssetMapTarget" />; this class only adds the items, writes the
///         clipboard and hands Open in Map Viewer to the pane's command.
///     </para>
/// </summary>
internal sealed class AssetGalleryContextMenu : IDisposable
{
    /// <summary>The resource key of the Open in Map Viewer item.</summary>
    private const string OpenInMapsKey = "AssetGallery_OpenInMaps";

    private readonly Func<IStringCatalog?> _catalog;
    private readonly ThumbnailGallery _gallery;
    private readonly Func<AssetGalleryItem, bool> _isCurrent;
    private readonly Func<AssetNode, AssetMapTarget?> _mapTarget;
    private readonly Action<AssetNode> _openInMaps;
    private readonly Func<AssetNode, long?> _sourceOffset;
    private readonly Action<long> _viewOffset;
    private bool _disposed;

    /// <summary>Starts supplying commands for the gallery's item menu.</summary>
    /// <param name="gallery">The Shared gallery whose tiles the menu describes.</param>
    /// <param name="isCurrent">The browser's current-source gate for a tile.</param>
    /// <param name="catalog">Reads the window's current display catalog when a menu opens, so captions follow the language.</param>
    /// <param name="mapTarget">A tile's Open in Map Viewer target, or null when its file has no map.</param>
    /// <param name="openInMaps">Opens a tile's map in the Map Viewer without selecting or previewing the tile.</param>
    /// <param name="sourceOffset">Gets the physical dump offset of a recovered asset.</param>
    /// <param name="viewOffset">Opens that byte in File Carver.</param>
    internal AssetGalleryContextMenu(ThumbnailGallery gallery, Func<AssetGalleryItem, bool> isCurrent,
        Func<IStringCatalog?> catalog, Func<AssetNode, AssetMapTarget?> mapTarget, Action<AssetNode> openInMaps,
        Func<AssetNode, long?> sourceOffset, Action<long> viewOffset)
    {
        ArgumentNullException.ThrowIfNull(gallery);
        ArgumentNullException.ThrowIfNull(isCurrent);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(mapTarget);
        ArgumentNullException.ThrowIfNull(openInMaps);
        _gallery = gallery;
        _isCurrent = isCurrent;
        _catalog = catalog;
        _mapTarget = mapTarget;
        _openInMaps = openInMaps;
        _sourceOffset = sourceOffset;
        _viewOffset = viewOffset;
        _gallery.ItemContextRequested += Gallery_ItemContextRequested;
    }

    /// <summary>Stops supplying commands; a menu already open stays usable until it closes.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _gallery.ItemContextRequested -= Gallery_ItemContextRequested;
    }

    /// <summary>
    ///     Adds the gesture's tile's commands when it belongs to the current source: Open in Map Viewer first, for a file
    ///     with a map (disabled for an entry that offers no view), then the copy commands.
    /// </summary>
    /// <param name="sender">The gallery.</param>
    /// <param name="args">The validated gesture; its items are shown once this handler returns.</param>
    private void Gallery_ItemContextRequested(object? sender, ThumbnailContextRequestedEventArgs args)
    {
        if (_disposed || args.Tile is not AssetGalleryItem item || !_isCurrent(item) || _catalog() is not { } catalog)
        {
            return;
        }

        if (_mapTarget(item.Node) is { } target)
        {
            var node = item.Node;
            var open = new MenuFlyoutItem
            {
                Text = catalog.GetString(OpenInMapsKey),
                Icon = new SymbolIcon(Symbol.Map),
                IsEnabled = target.OffersView
            };
            open.Click += (_, _) => _openInMaps(node);
            args.Items.Add(open);
            args.Items.Add(new MenuFlyoutSeparator());
        }

        if (_sourceOffset(item.Node) is { } offset)
        {
            var view = new MenuFlyoutItem();
            BethesdaMultitool.Localization.RuntimeLocalization.SetUid(view, "AssetGallery_ViewOffset");
            view.Click += (_, _) =>
            {
                if (!_disposed && _isCurrent(item)) _viewOffset(offset);
            };
            args.Items.Add(view);
        }
        foreach (var command in AssetCopyCommands.For(item.Node))
        {
            var text = command.Text;
            var menuItem = new MenuFlyoutItem
            {
                Text = catalog.GetString(command.LabelKey),
                Icon = new SymbolIcon(Symbol.Copy)
            };
            menuItem.Click += (_, _) => CopyText(text);
            args.Items.Add(menuItem);
        }
    }

    /// <summary>Places text on the clipboard, logging rather than throwing when another process holds it open.</summary>
    /// <param name="text">The exact text to copy.</param>
    private static void CopyText(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch (Exception failure) when (failure is COMException or UnauthorizedAccessException)
        {
            Logger.Instance.Warn("[AssetBrowser] Copy to the clipboard failed: {0}", failure.Message);
        }
    }
}
