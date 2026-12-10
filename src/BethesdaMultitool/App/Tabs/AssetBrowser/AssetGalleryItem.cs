using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Vfs;
using Microsoft.UI.Xaml.Media.Imaging;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     Adapts an original Bethesda leaf node of any kind to the shared tile without owning checks,
///     artwork or source lifetime. Picture kinds request a decoded thumbnail, playable movies a
///     poster frame, classic meshes (Daggerfall, Battlespire, Redguard) a native capture, and a movie this
///     build lists but cannot decode (Bink 2) its stated decline; every
///     other kind shows its kind glyph and never asks the worker for artwork.
///     <para>
///         The Details view's row template binds one cell per <see cref="AssetGalleryColumn" /> to the <c>*Text</c>
///         properties and sorts by <see cref="RowValues" />; both read only the node, what the loader already
///         published for this tile and, for the format cell, what the source's header census published.
///     </para>
///     <para>
///         A plugin's actor (plan slice A9) is captioned and described as the Actors tab's tile is
///         (<see cref="ActorGalleryText" />), shows that tab's person glyph until its artwork arrives, has no export check
///         and no size, and asks for artwork only when the Actors tab's tile route can draw it; the Assets pane hands
///         that request to the actor tile loader, never to the file decoders.
///     </para>
/// </summary>
internal sealed class AssetGalleryItem : ThumbnailItem<AssetNode>, IDisposable
{
    /// <summary>The Details cells whose text depends on the display catalog or its culture.</summary>
    private static readonly string[] CatalogColumns =
    [
        nameof(ModifiedText), nameof(TypeText), nameof(FormatText), nameof(SizeText), nameof(DimensionsText),
        nameof(FramesText), nameof(DurationText)
    ];

    /// <summary>The Details cells whose text follows what the loader has published for this tile.</summary>
    private static readonly string[] LoaderColumns = [nameof(DimensionsText), nameof(FramesText), nameof(DurationText)];

    private readonly (NpcListItem Row, Func<uint, string?> RaceName)? _actor;
    private readonly bool _drawsActor;
    private IStringCatalog _catalog;
    private Action<AssetNode, bool>? _setChecked;
    private AssetImageInfo? _imageInfo;
    private AssetConsoleFormat _format;

    /// <summary>Borrows one exact node and a current-source command gate, observing its existing check mirror.</summary>
    /// <param name="node">The immutable source occurrence; its label is never an identity.</param>
    /// <param name="catalog">The window's current display catalog.</param>
    /// <param name="setChecked">The UI owner's generation-checked command entry point; null for a tile with no check.</param>
    /// <param name="actors">The branch that lists <paramref name="node" /> when it is a plugin's actor, else null.</param>
    /// <param name="drawsActor">Whether the Actors tab's tile route can draw the actor's artwork.</param>
    [SetsRequiredMembers]
    internal AssetGalleryItem(AssetNode node, IStringCatalog catalog, Action<AssetNode, bool>? setChecked,
        AssetActorBranch? actors = null, bool drawsActor = false)
    {
        Reference = node;
        DisplayName = node.Name;
        _catalog = catalog;
        _setChecked = setChecked;
        if (actors is not null && actors.TryGetActor(node, out var row))
        {
            _actor = (row, actors.RaceName);
            _drawsActor = drawsActor;
        }

        node.PropertyChanged += NodePropertyChanged;
        PropertyChanged += TilePropertyChanged;
        RefreshMetadata(catalog);
    }

    /// <summary>The exact original node retained by both native layouts.</summary>
    internal AssetNode Node => Reference;
    /// <summary>
    ///     The tile's one line under the name: what the asset is and its abbreviated size on disk
    ///     (<see cref="AssetGalleryCells.TileCaption" />), which fits the tile. An actor's is the Actors tab's caption:
    ///     its FormID, Editor ID and race or creature type.
    /// </summary>
    public override string Caption => _actor is { } actor
        ? ActorGalleryText.Caption(actor.Row, actor.RaceName, _catalog)
        : Node.Kind == AssetNodeKind.Folder ? KindLabel : AssetGalleryCells.TileCaption(KindLabel, Node.Size, _catalog);
    /// <summary>
    ///     The caption where width is no limit (the compact row and the tooltip): a file's is <see cref="FileCaption" />,
    ///     anything else's is the tile's.
    /// </summary>
    private string FullCaption => _actor is not null || Node.Kind == AssetNodeKind.Folder ? Caption : FileCaption;
    /// <summary>
    ///     The full caption of a file: its kind, with its decoded size and frame count once a picture or poster is
    ///     decoded, a movie's duration (rounded up to a tenth of a second) when its metadata states one, then its exact
    ///     size on disk.
    /// </summary>
    private string FileCaption => (_imageInfo, MediaMetadata?.Duration) switch
    {
        (null, _) => _catalog.Format("AssetGallery_KindAndBytes", KindLabel, Node.Size),
        ({ FrameCount: > 1 } info, { } duration) => _catalog.Format("AssetGallery_KindFramesDurationAndBytes",
            KindLabel, info.Width, info.Height, info.FrameCount, AssetVideoPosterSource.CaptionDuration(duration),
            Node.Size),
        ({ } info, { } duration) => _catalog.Format("AssetGallery_KindSizeDurationAndBytes", KindLabel, info.Width,
            info.Height, AssetVideoPosterSource.CaptionDuration(duration), Node.Size),
        ({ FrameCount: > 1 } info, _) => _catalog.Format("AssetGallery_KindFramesAndBytes", KindLabel, info.Width,
            info.Height, info.FrameCount, Node.Size),
        ({ } info, _) => _catalog.Format("AssetGallery_KindSizeAndBytes", KindLabel, info.Width, info.Height, Node.Size)
    };
    /// <summary>The current-language name of the node's kind, for every kind the tree lists.</summary>
    private string KindLabel => _catalog.GetString(AssetKindLabels.CaptionKey(Node.Kind));
    /// <summary>
    ///     Pictures, movies, named NIF models and classic meshes (Daggerfall, Battlespire, Redguard) ask the worker
    ///     for artwork, along with actors when the Actors tab's tile route can draw them; every other kind keeps its
    ///     glyph without a decode attempt.
    /// </summary>
    public override bool CanRequestThumbnail => _actor is not null ? _drawsActor :
        AssetThumbnailSource.CanRender(Node) || AssetModelThumbnailProducer.IsCandidate(Node);
    /// <summary>
    ///     A Segoe Fluent Icons glyph naming the kind (<see cref="AssetKindGlyphs" />), shown until (or instead of)
    ///     decoded artwork; a picture kind keeps the Shared tile's default.
    /// </summary>
    public override string NoArtworkGlyph => AssetKindGlyphs.For(Node.Kind) ?? base.NoArtworkGlyph;
    /// <summary>
    ///     A declined picture (a texture this build has no exact reader for) shows its own glyph, so it looks neither like
    ///     a tile still waiting for artwork nor like a failed one; a declined movie keeps its film (the Shared default,
    ///     its no-artwork glyph).
    /// </summary>
    public override string DeclinedGlyph => AssetKindGlyphs.DeclinedFor(Node.Kind) ?? base.DeclinedGlyph;
    /// <summary>The source-relative path and size shown in the native compact row; an actor's caption already names its FormID.</summary>
    public override string ListCaption => _actor is not null ? Caption : Node.VirtualPath + " - " + FullCaption;
    /// <summary>No provenance badge is fabricated from a display label or path.</summary>
    public override string Badge => string.Empty;
    /// <summary>Export checks are supplied by the existing source selection.</summary>
    public override bool CanCheck => _setChecked is not null;
    public override bool? ExportCheckState => Node.IsChecked;
    /// <summary>The source node's check mirror; commands pass through the browser's current-source gate.</summary>
    public override bool IsChecked
    {
        get => Node.IsChecked == true;
        set
        {
            if (value == ExportCheckState) return;
            _setChecked?.Invoke(Node, value);
            NotifyCheckStateChanged();
        }
    }
    /// <summary>
    ///     Full untruncated row metadata exposed by Shared tooltips and accessibility help in both modes; an actor's is the
    ///     Actors tab's: name, FormID, Editor ID and race or creature type, one per line.
    /// </summary>
    public override string Metadata => _actor is { } actor
        ? ActorGalleryText.Metadata(actor.Row, DisplayName, actor.RaceName, _catalog)
        : _catalog.Format("AssetGallery_Metadata", DisplayName, Node.VirtualPath, KindLabel, FullCaption);
    /// <summary>The Details date cell: the source-stated last write time in local time, or empty for an archive entry.</summary>
    public string ModifiedText => AssetGalleryCells.Modified(Node.LastWriteTimeUtc, _catalog.Culture, TimeZoneInfo.Local);
    /// <summary>The Details type cell: the same kind caption the tile shows.</summary>
    public string TypeText => KindLabel;
    /// <summary>
    ///     The Details format cell: what the source's header census found for this file (<see cref="SetFormat" />), or
    ///     empty while the census has not read it or could not read it from its first bytes.
    /// </summary>
    public string FormatText => AssetConsoleFormats.Text(_format, _catalog);
    /// <summary>The Details size cell, in binary units; empty for an actor, which is a record, not a file.</summary>
    public string SizeText => Node.Kind is AssetNodeKind.Actor or AssetNodeKind.Folder ? string.Empty : AssetGalleryCells.Size(Node.Size, _catalog);
    /// <summary>The Details dimensions cell: the decoded first frame's stored size, or empty until the loader publishes it.</summary>
    public string DimensionsText => AssetGalleryCells.Dimensions(ColumnImageInfo, _catalog);
    /// <summary>The Details frame-count cell, or empty until the loader publishes it.</summary>
    public string FramesText => AssetGalleryCells.Frames(ColumnImageInfo, _catalog.Culture);
    /// <summary>The Details duration cell: a movie's running time from its inspected metadata, or empty.</summary>
    public string DurationText => AssetGalleryCells.Duration(MediaMetadata?.Duration, _catalog.Culture);
    /// <summary>The Details source cell: the name of the archive or loose folder that supplies the file.</summary>
    public string SourceText => AssetGalleryCells.Source(Node.Source);
    /// <summary>
    ///     The layer behind <see cref="SourceText" />, for its tooltip: its path inside the opened source
    ///     (<see cref="SourceRoot" />), never its drive path (<see cref="SourcePathDisplay" />; look 111's D6), for example
    ///     <c>Data Files\Morrowind.bsa</c> or an installer set's <c>data1.hdr!Data Files\Morrowind.bsa</c>.
    /// </summary>
    public string SourcePath => SourcePathDisplay.Shorten(Node.Source, SourceRoot);
    /// <summary>The opened source's full path the Source tooltip is named inside; null names each layer by its last name.</summary>
    internal string? SourceRoot { get; init; }
    /// <summary>The Details folder cell: the source-relative path of the file's folder; empty at the root.</summary>
    public string FolderText => AssetGalleryCells.Folder(Node);
    /// <summary>
    ///     The values the Details sort orders this row by: the node's own facts and whatever this tile has received from
    ///     the loader so far, unknown until then.
    /// </summary>
    internal AssetGalleryRowValues RowValues => new(Node.Name, TypeText, Node.Size, Node.LastWriteTimeUtc,
        ColumnImageInfo, MediaMetadata?.Duration, SourceText, FolderText, FormatText);
    /// <summary>
    ///     What the dimensions and frame cells describe: the size the caption uses once artwork arrived, or, for a movie
    ///     whose metadata arrived without a poster, what the worker published beside that metadata.
    /// </summary>
    private AssetImageInfo? ColumnImageInfo => _imageInfo ?? (MediaMetadata is null ? null : Node.ImageInfo);

    /// <summary>Refreshes only display strings, retaining artwork, original identity, checks and focus.</summary>
    /// <param name="catalog">The replacement current-language catalog.</param>
    internal void Refresh(IStringCatalog catalog)
    {
        _catalog = catalog;
        RefreshMetadata(catalog);
        NotifyColumns(CatalogColumns);
    }

    /// <summary>Shows what the source's header census found for this file; the UI thread's census presenter calls it.</summary>
    /// <param name="format">The census value, <see cref="AssetConsoleFormat.None" /> when the census did not read it.</param>
    internal void SetFormat(AssetConsoleFormat format)
    {
        if (_format == format) return;
        _format = format;
        OnPropertyChanged(nameof(FormatText));
    }

    /// <summary>Forwards the source-wide check owner's committed mirror change to both shared native templates.</summary>
    /// <param name="sender">The original source node.</param>
    /// <param name="args">The changed mirror property.</param>
    private void NodePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AssetNode.IsChecked)) NotifyCheckStateChanged();
    }

    /// <summary>
    ///     Retains what the worker decoded (full size, frames) after recycling without retaining a native bitmap, and
    ///     refreshes the Details cells when artwork or a movie's metadata arrives.
    /// </summary>
    /// <param name="sender">This adapter's shared visual state.</param>
    /// <param name="args">The changed visual property.</param>
    private void TilePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MediaMetadata))
        {
            NotifyColumns(LoaderColumns);
            return;
        }

        if (args.PropertyName != nameof(Thumbnail) || Thumbnail is not WriteableBitmap || Node.ImageInfo is not { } info) return;
        if (_imageInfo == info) return;
        _imageInfo = info;
        OnPropertyChanged(nameof(Caption));
        OnPropertyChanged(nameof(ListCaption));
        OnPropertyChanged(nameof(Metadata));
        NotifyColumns(LoaderColumns);
    }

    /// <summary>Raises one change per named Details cell so realized rows read it again.</summary>
    /// <param name="columns">The cell properties to refresh.</param>
    private void NotifyColumns(string[] columns)
    {
        foreach (var column in columns)
        {
            OnPropertyChanged(column);
        }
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
