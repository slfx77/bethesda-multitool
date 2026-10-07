using System.Runtime.InteropServices;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Localization;
using Windows.ApplicationModel.DataTransfer;

namespace BethesdaMultitool;

/// <summary>
///     Opens the gallery's per-asset menu (copy the file name, copy the source-relative path) in both the List and
///     Thumbnail views, for a right-click, press and hold, Shift+F10 or the Menu key.
///     <para>
///         The menu hangs off the Shared gallery's public native item view through the routed
///         <see cref="UIElement.ContextRequested" /> event, so it needs no change to the Shared templates. What it
///         offers is decided in Core by <see cref="AssetCopyCommands" />; this class only finds the asset under the
///         gesture, builds the flyout and writes the clipboard. Opening the menu does not select or preview the
///         asset and never changes an export check.
///     </para>
///     <para>
///         When the List view becomes a sortable table through the Shared <c>FileTableBehavior</c>, that behavior
///         opens its own cell Copy menu from <c>RightTapped</c>; the two must then be merged in Shared (see the
///         asset browser UX plan) rather than both opening.
///     </para>
/// </summary>
internal sealed class AssetGalleryContextMenu : IDisposable
{
    private readonly Func<IStringCatalog?> _catalog;
    private readonly Func<AssetGalleryItem, bool> _isCurrent;
    private readonly ListViewBase _view;
    private bool _disposed;

    /// <summary>Starts listening for context gestures on the gallery's item view.</summary>
    /// <param name="view">The Shared gallery's retained native item view.</param>
    /// <param name="isCurrent">The browser's current-source gate for a realized tile.</param>
    /// <param name="catalog">Reads the window's current display catalog when a menu opens, so captions follow the language.</param>
    internal AssetGalleryContextMenu(ListViewBase view, Func<AssetGalleryItem, bool> isCurrent,
        Func<IStringCatalog?> catalog)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(isCurrent);
        ArgumentNullException.ThrowIfNull(catalog);
        _view = view;
        _isCurrent = isCurrent;
        _catalog = catalog;
        _view.ContextRequested += View_ContextRequested;
    }

    /// <summary>Stops listening; a menu already open stays usable until it closes.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _view.ContextRequested -= View_ContextRequested;
    }

    /// <summary>Shows the copy menu for the tile under the pointer, or for the focused tile from the keyboard.</summary>
    /// <param name="sender">The gallery's item view.</param>
    /// <param name="args">The context gesture; it carries a position only for pointer and touch input.</param>
    private void View_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (_disposed || args.Handled || _catalog() is not { } catalog) return;
        var container = FindContainer(args.OriginalSource as DependencyObject);
        // From the keyboard with focus on the view itself there is no container: use the selected tile.
        var item = (container is null ? _view.SelectedItem : _view.ItemFromContainer(container)) as AssetGalleryItem;
        if (item is null || !_isCurrent(item)) return;
        container ??= _view.ContainerFromItem(item) as SelectorItem;
        if (container is null) return;

        var flyout = new MenuFlyout();
        foreach (var command in AssetCopyCommands.For(item.Node))
        {
            var text = command.Text;
            var menuItem = new MenuFlyoutItem
            {
                Text = catalog.GetString(command.LabelKey),
                Icon = new SymbolIcon(Symbol.Copy)
            };
            menuItem.Click += (_, _) => CopyText(text);
            flyout.Items.Add(menuItem);
        }

        var options = new FlyoutShowOptions();
        if (args.TryGetPosition(container, out var position)) options.Position = position;
        flyout.ShowAt(container, options);
        args.Handled = true;
    }

    /// <summary>Walks up from the gesture's source to the gallery item container that holds it.</summary>
    /// <param name="source">The element the gesture started on.</param>
    /// <returns>The container, or null when the gesture did not start inside one of this view's items.</returns>
    private SelectorItem? FindContainer(DependencyObject? source)
    {
        for (var current = source; current is not null && !ReferenceEquals(current, _view);
             current = VisualTreeHelper.GetParent(current))
        {
            if (current is SelectorItem container) return container;
        }

        return null;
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
