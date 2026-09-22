using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml.Media.Imaging;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>Adapts an original Bethesda image node to the shared tile without owning checks, artwork or source lifetime.</summary>
internal sealed class AssetGalleryItem : ThumbnailItem<AssetNode>, IDisposable
{
    private IStringCatalog _catalog;
    private Action<AssetNode, bool>? _setChecked;
    private int _previewWidth;
    private int _previewHeight;

    /// <summary>Borrows one exact node and a current-source command gate, observing its existing check mirror.</summary>
    /// <param name="node">The immutable source occurrence; its label is never an identity.</param>
    /// <param name="catalog">The window's current display catalog.</param>
    /// <param name="setChecked">The UI owner's generation-checked command entry point.</param>
    [SetsRequiredMembers]
    internal AssetGalleryItem(AssetNode node, IStringCatalog catalog, Action<AssetNode, bool> setChecked)
    {
        Reference = node;
        DisplayName = node.Name;
        _catalog = catalog;
        _setChecked = setChecked;
        node.PropertyChanged += NodePropertyChanged;
        PropertyChanged += TilePropertyChanged;
        RefreshMetadata(catalog);
    }

    /// <summary>The exact original node retained by both native layouts.</summary>
    internal AssetNode Node => Reference;
    /// <summary>The display size, followed by decoded thumbnail dimensions when known.</summary>
    public override string Caption => _previewWidth == 0 ? _catalog.Format("AssetGallery_Bytes", Node.Size) :
        _catalog.Format("AssetGallery_SizeAndPreview", Node.Size, _previewWidth, _previewHeight);
    /// <summary>The source-relative path and size shown in the native compact row.</summary>
    public override string ListCaption => Node.VirtualPath + " - " + Caption;
    /// <summary>No provenance badge is fabricated from a display label or path.</summary>
    public override string Badge => string.Empty;
    /// <summary>Export checks are supplied by the existing source selection.</summary>
    public override bool CanCheck => _setChecked is not null;
    /// <summary>The source node's check mirror; commands pass through the browser's current-source gate.</summary>
    public override bool IsChecked
    {
        get => Node.IsChecked == true;
        set
        {
            if (value == IsChecked) return;
            _setChecked?.Invoke(Node, value);
            NotifyCheckStateChanged();
        }
    }
    /// <summary>Full untruncated row metadata exposed by Shared tooltips and accessibility help in both modes.</summary>
    public override string Metadata => _catalog.Format("AssetGallery_Metadata", DisplayName, Node.VirtualPath,
        _catalog.GetString(Node.Kind == AssetNodeKind.Texture ? "AssetGallery_Texture" : "AssetGallery_Sprite"), Caption);

    /// <summary>Refreshes only display strings, retaining artwork, original identity, checks and focus.</summary>
    /// <param name="catalog">The replacement current-language catalog.</param>
    internal void Refresh(IStringCatalog catalog)
    {
        _catalog = catalog;
        RefreshMetadata(catalog);
    }

    /// <summary>Forwards the source-wide check owner's committed mirror change to both shared native templates.</summary>
    /// <param name="sender">The original source node.</param>
    /// <param name="args">The changed mirror property.</param>
    private void NodePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AssetNode.IsChecked)) NotifyCheckStateChanged();
    }

    /// <summary>Retains known thumbnail dimensions after recycling without retaining a native bitmap.</summary>
    /// <param name="sender">This adapter's shared visual state.</param>
    /// <param name="args">The changed visual property.</param>
    private void TilePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(Thumbnail) || Thumbnail is not WriteableBitmap image) return;
        _previewWidth = image.PixelWidth;
        _previewHeight = image.PixelHeight;
        RefreshMetadata();
    }

    /// <summary>Detaches the source mirror and command owner before dropping the realized bitmap.</summary>
    public void Dispose()
    {
        Node.PropertyChanged -= NodePropertyChanged;
        PropertyChanged -= TilePropertyChanged;
        _setChecked = null;
        IsRealized = false;
        Reset();
    }
}
