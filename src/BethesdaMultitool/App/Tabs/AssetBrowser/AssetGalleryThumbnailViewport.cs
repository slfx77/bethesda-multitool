using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Browsing;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>Leaves the kind glyph in place until the visible rows settle, then admits their artwork.</summary>
internal sealed class AssetGalleryThumbnailViewport : IDisposable
{
    private readonly ThumbnailGallery _gallery;
    private readonly Action<AssetGalleryItem> _request;
    private readonly DispatcherQueueTimer _timer;
    private readonly HashSet<AssetGalleryItem> _pending = [];
    private (int First, int Last) _visible = (-1, -1);

    internal AssetGalleryThumbnailViewport(ThumbnailGallery gallery, Action<AssetGalleryItem> request)
    {
        _gallery = gallery;
        _request = request;
        _timer = gallery.DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.IsRepeating = false;
        _timer.Tick += OnSettled;
        gallery.ThumbnailRequested += OnRealized;
        gallery.ItemsView.LayoutUpdated += OnLayout;
        gallery.ItemsView.Loaded += OnLoaded;
        gallery.ItemsView.Unloaded += OnUnloaded;
    }

    private void OnRealized(object? sender, ThumbnailTile tile)
    {
        if (tile is AssetGalleryItem item) Request(item);
    }

    internal void Request(AssetGalleryItem item)
    {
        if (!item.IsRealized || item.Thumbnail is not null) return;
        _pending.Add(item);
        if (!_timer.IsRunning) _timer.Start();
    }

    private (int First, int Last) VisibleRows() => _gallery.ItemsView.ItemsPanelRoot switch
    {
        ItemsWrapGrid grid => (grid.FirstVisibleIndex, grid.LastVisibleIndex),
        ItemsStackPanel stack => (stack.FirstVisibleIndex, stack.LastVisibleIndex),
        _ => (-1, -1)
    };

    private void OnLayout(object? sender, object args)
    {
        if (_pending.Count == 0) return;
        var range = VisibleRows();
        if (range == _visible) return;
        _visible = range;
        _pending.RemoveWhere(static tile => !tile.IsRealized);
        _timer.Stop();
        if (_pending.Count != 0) _timer.Start();
    }

    private void OnSettled(DispatcherQueueTimer sender, object args)
    {
        if (!_gallery.ItemsView.IsLoaded) return;
        _pending.RemoveWhere(static tile => !tile.IsRealized);
        var (first, last) = VisibleRows();
        for (var i = first; i >= 0 && i <= last; i++)
        {
            if (_gallery.ItemsView.ContainerFromIndex(i) is FrameworkElement container &&
                _gallery.ItemsView.ItemFromContainer(container) is AssetGalleryItem tile &&
                _pending.Remove(tile) && tile.IsRealized && tile.Thumbnail is null)
                _request(tile);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => _timer.Stop();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_pending.Count != 0) _timer.Start();
    }

    internal void Clear()
    {
        _timer.Stop();
        _pending.Clear();
        _visible = (-1, -1);
    }

    public void Dispose()
    {
        Clear();
        _timer.Tick -= OnSettled;
        _gallery.ThumbnailRequested -= OnRealized;
        _gallery.ItemsView.LayoutUpdated -= OnLayout;
        _gallery.ItemsView.Loaded -= OnLoaded;
        _gallery.ItemsView.Unloaded -= OnUnloaded;
    }
}
