using System.Runtime.ExceptionServices;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Playback;
using Windows.Globalization.NumberFormatting;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     Presents classic maps and raw assets from Explore's retained source snapshot.
///     <para>
///         Explore owns the only browser session. This pane borrows a lease, so replaced sources remain
///         readable until outstanding preparation completes. All source replacement returns to Explore.
///     </para>
/// </summary>
public sealed partial class AssetBrowserTab : UserControl, IDisposable, IAsyncDisposable
{
    private readonly NativeMediaSession _audioSession;
    private Task _previewPlaybackPreparation = Task.CompletedTask;

    private readonly LazyTileCollection<AssetGalleryItem> _gallery;
    private readonly LatestOnlyJob _levelLoad = new();
    private Task _levelPreviewWork = Task.CompletedTask;
    private readonly LatestOnlyJob _meshLoad = new();
    private readonly LatestOnlyJob _skyLoad = new();
    private readonly ThumbnailCacheObservation _thumbnailObservation = new(ResourceRegistry.Instance);
    private readonly AssetFlicPreview _flic;
    private readonly ClassicWorldMapPane _worldMaps;
    private long _audioSelectionVersion;
    private long _audioFailureVersion = -1;
    private AssetMusicSong? _musicSong;
    private AssetMusicStatus? _musicStatus;
    private Task? _disposeTask;
    private bool _disposed;
    private AssetThumbnailLoader? _loader;
    private BethesdaSceneViewerControl? _meshViewer;
    private string? _meshNifSource;
    internal event EventHandler<(string Path, long Offset)>? DumpOffsetRequested;
    private AssetBrowseSession? _session;
    private int _sourceGeneration;
    private Task _sourceCloseWork = Task.CompletedTask;
    private bool _mapCleanupBlockedClose;
    private long _videoSelectionVersion;
    private bool _nativeVideoShown;
    private bool _flicDisposed;

    public AssetBrowserTab()
    {
        // The gallery's items source makes a tile when the item view first reads its row (AssetBrowserTab.Gallery.cs).
        _gallery = new LazyTileCollection<AssetGalleryItem>(GalleryTile, MadeGalleryTile, static tile => tile.Node);
        InitializeComponent();
        // The extraction page's owner takes the named controls, before the pane layout's collapse handler asks it.
        _extraction = CreateExtractionSettingsPane();
        // The Destination folder row and the results table with its progress bar, owned beside the page; the row's
        // kept folder is restored with the gallery's settings (InitializeGallery).
        _extractionDestination = CreateExtractionDestinationRow();
        _extractionRun = CreateExtractionRunView();
        // The Papyrus surface, the Model details expander and the Save pictures expander, owned beside the preview
        // (AssetBrowserTab.Preview.cs).
        _papyrus = CreatePapyrusPreview();
        _modelDetails = CreateModelDetailsPanel();
        _viewCapture = CreateViewCapture();
        _assetExports = AssetExportWorkflow.Create(() => _exportCancellation?.Cancel(), ReportAssetExportFailure);
        _worldMaps = new ClassicWorldMapPane(WorldViewerSlot);
        _mapCommand = new AssetMapCommand(_worldMaps, () => CurrentAssetSelection, () => _sourceSnapshot, ShowLevel2D,
            RaiseMapViewRequested);
        _worldMaps.CatalogChanged += WorldMaps_CatalogChanged;
        var localization = MainWindow.Instance!.Localization;
        InitializeGallery(localization);
        InitializeTypeFilter(localization);
        InitializePaneLayout(localization);
        // The image surface sits inside a Shared content slot; bind its captions explicitly rather
        // than waiting for the inherited context so they localize before the first load.
        ImagePreview.SetLocalization(localization);
        AssetTreeView.SelectionChanged += AssetTreeView_SelectionChanged;
        AssetTreeView.ItemInvoked += AssetTreeView_ItemInvoked;
        // ItemsView can consume the native double-tap before it reaches its containing gallery.
        _galleryArchiveDoubleTap = AssetTreeView_DoubleTapped;
        AssetGalleryView.ItemsView.AddHandler(UIElement.DoubleTappedEvent, _galleryArchiveDoubleTap, true);
        AssetTreeView.Expanding += AssetTreeView_Expanding;

        _audioSession = new NativeMediaSession(NativeAudioPreview);
        _audioSession.Failed += AudioSession_Failed;
        NativeAudioPreview.VolumeChanged += NativeAudioPreview_VolumeChanged;
        MusicLoopPasses.NumberFormatter = WholeNumberFormatter();
        _flic = new AssetFlicPreview(NativeVideoPreview);
        _flic.Failed += FlicPreview_Failed;
        _extraction.UpdateExtractionSelection();
    }

    // The extraction settings page's XAML handlers; the page's state and behavior are AssetExtractionSettingsPane's.
    // Markup can raise a change or size handler while InitializeComponent still runs, before the pane exists: those
    // forwards then do nothing, as the handlers' own null checks did. A drag or a click needs the loaded pane.
    private void ClipTimeline_SizeChanged(object sender, SizeChangedEventArgs args) => _extraction?.PositionClipHandles();
    private void ClipHandle_DragDelta(object sender, Microsoft.UI.Xaml.Controls.Primitives.DragDeltaEventArgs args) =>
        _extraction.ClipHandle_DragDelta(sender, args);
    private void ClipStart_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args) => _extraction?.ChangeClipBoundary(sender, args, true);
    private void ClipEnd_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args) => _extraction?.ChangeClipBoundary(sender, args, false);
    private void RecursiveArchives_Changed(object sender, RoutedEventArgs args) => _extraction?.RecursiveArchives_Changed(sender, args);
    private void ImageConversion_Changed(object sender, RoutedEventArgs args) => _extraction?.UpdateExportImageOptions();
    private void ExtractionRail_Click(object sender, RoutedEventArgs args) => _extraction.SetExtractionPage(true, true);
    private void PreviewRail_Click(object sender, RoutedEventArgs args) => _extraction.SetExtractionPage(false, true);
    private void ExtractSelected_Click(object sender, RoutedEventArgs args) => _extraction.SetExtractionPage(true, false);
    private async void StartExtraction_Click(object sender, RoutedEventArgs args) => await ExportSelectedAsync();
    private void MeshConversion_Changed(object sender, RoutedEventArgs args) => _extraction?.MeshConversion_Changed(sender, args);

    /// <summary>Shows the folder picker that chooses the output directory for selected-asset export.</summary>
    /// <returns>The selected folder path, or null when the picker is dismissed.</returns>
    private static async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>
    ///     Changes the tree's selection without changing gallery scope or preview focus; null empties it. It must be
    ///     emptied before selected rows leave the tree: WinUI's tree keeps a removed node in its selection, and at the
    ///     next selection change it releases that node and then reads it again (ViewModel::UpdateNodeSelection in
    ///     Microsoft.UI.Xaml.Controls 3.2.3). Once this tab no longer holds the node that read is of freed memory, and
    ///     the process ends with a heap error some seconds later. The outgoing node is held across the change for the
    ///     same reason.
    /// </summary>
    /// <param name="treeNode">The row to select, or null for no selection.</param>
    private void SelectTreeNodeSilently(TreeViewNode? treeNode)
    {
        var outgoing = AssetTreeView.SelectedNode;
        if (ReferenceEquals(outgoing, treeNode)) return;
        var mirroring = _mirroringTreeSelection;
        _mirroringTreeSelection = true;
        try { AssetTreeView.SelectedNode = treeNode; }
        finally { _mirroringTreeSelection = mirroring; }
        GC.KeepAlive(outgoing);
    }

    /// <summary>
    ///     Attaches the filtered root. Native children are created when their parent opens.
    /// </summary>
    private void ShowTree(AssetBrowseSession session)
    {
        SelectTreeNodeSilently(null);
        AssetTreeView.RootNodes.Clear();
        _treeNodes.Clear();
        var root = TreeNodeFor(session.Root);
        AssetTreeView.RootNodes.Add(root);
        if (session.FileSystem is ArchiveFileSystem)
        {
            PopulateTreeChildren(root, session.Root);
            root.IsExpanded = true;
        }
        UpdateTreeStatus();
        UpdateArchiveOpenCommand();
        // The Data pane's lent actor source outlives a source tree: its plugin node, if this tree lists it, takes it up.
        ApplyActorSource();
    }

    /// <summary>
    ///     Admits only current fixed-tree objects before changing gallery scope or preview focus. A
    ///     selection the gallery or the type filter mirrors silently changes nothing else.
    /// </summary>
    private void AssetTreeView_SelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args)
    {
        UpdateArchiveOpenCommand();
        if (_mirroringTreeSelection || sender.SelectedNode?.Content is not AssetNode node || !IsCurrentAssetNode(node))
        {
            return;
        }

        // A row picked in the tree ends a reveal still waiting for its gallery order (RevealGalleryTile).
        _galleryReveal = null;
        // A file's own folder is the useful scope when a leaf is picked, so the gallery keeps
        // showing its siblings rather than emptying; a plugin whose actors are listed, and each
        // of those actors, shows the actors (AssetGalleryProjection.TryShowScope).
        ShowGallery(node);
        // A tree re-projection re-selects the node the preview already shows; do not decode it again.
        if (ReferenceEquals(node, _previewNode)) return;
        ShowLevel2D(node);
        ShowPreview(node);
    }

    /// <summary>
    ///     Invoking the item that is already the previewed node (a click, Enter or Space) raises no selection change:
    ///     it shows that node's quest page again, so a page that ended on Busy is prepared again; every other preview
    ///     is left as it is (<see cref="ShowQuestAgain" />).
    /// </summary>
    private void AssetTreeView_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is TreeViewNode { Content: AssetNode node } && IsCurrentAssetNode(node))
        {
            ShowQuestAgain(node);
        }
    }

    /// <summary>
    ///     Shows a Daggerfall sky set as the backdrop in the preview pane, or hides it for anything else.
    ///     <para>
    ///         Frame 0 of the first half is used. Which set maps to which region or weather is NOT
    ///         established, so nothing here claims one: the set is whichever file was selected.
    ///     </para>
    /// </summary>
    private void ShowSky(AssetNode node)
    {
        var session = _session;
        if (session is null || !ClassicSkySource.IsSky(node))
        {
            _skyLoad.Cancel();
            SkyBackdropImage.Source = null;
            SkyBackdropImage.Visibility = Visibility.Collapsed;
            return;
        }

        _ = RunPreviewAsync(_skyLoad,
            token => ClassicSkySource.TryLoadFrame(session, node, 0, 0, token),
            texture =>
            {
                if (texture is null)
                {
                    SkyBackdropImage.Visibility = Visibility.Collapsed;
                    ShowNoPreview(node);
                    SetPreviewStatus($"{node.Name} - could not be read as a sky set");
                    return;
                }

                SkyBackdropImage.Source = AssetBitmapFactory.FromPremultipliedBgra(
                    texture.Width, texture.Height, PremultipliedBgra.FromRgba(texture.Pixels));
                SkyBackdropImage.Visibility = Visibility.Visible;
                SetPreviewStatus($"{node.Name} - sky backdrop {texture.Width}x{texture.Height}");
            });
    }

    /// <summary>
    ///     Ctrl+Shift+M while focus is inside the pane: opens the previewed file's map in the Map Viewer; handled only when
    ///     the file has a map to open.
    /// </summary>
    /// <param name="sender">The accelerator.</param>
    /// <param name="args">The invocation, marked handled when the command acted.</param>
    private void OpenInMaps_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_disposed || _previewNode is not { } node)
        {
            return;
        }

        args.Handled = _mapCommand.Invoke(node);
    }

    /// <summary>
    ///     The map card's button and the status row's compact button (an Arena level kept for its 3D preview): opens the
    ///     previewed file's map in the Map Viewer.
    /// </summary>
    /// <param name="sender">The button.</param>
    /// <param name="args">The click.</param>
    private void OpenInMaps_Click(object sender, RoutedEventArgs args)
    {
        if (!_disposed && _previewNode is { } node)
        {
            _mapCommand.Invoke(node);
        }
    }

    /// <summary>
    ///     The resource key of the Maps pane's idle prompt. <c>AssetBrowserTab.xaml</c> binds the same key as
    ///     the placeholder's initial value; it is restored here because a level that fails to open replaces
    ///     it with its own message, which otherwise stayed on screen for every later selection.
    /// </summary>
    private const string MapViewerPromptKey = "Assets_MapViewerPrompt.Text";

    /// <summary>
    ///     The Maps pane's line while no source is open: the idle prompt asked for a map file in an empty Assets
    ///     (build 18 look of December 7).
    /// </summary>
    private const string MapViewerNoSourceKey = "Assets_MapViewerNoSource.Text";

    /// <summary>
    ///     Renders a grid-authored classic level into the Map Viewer pane.
    ///     <para>
    ///         Decoding runs off the UI thread because these are large: Daggerfall's WOODS heightmap
    ///         is 1000x500 before scaling, and an Arena .MIF layer is LZHUF-compressed.
    ///     </para>
    ///     <para>
    ///         Outside an installed game (no world adapter) the Assets card waits on this load: every entry point that
    ///         previews a file starts it just before <see cref="ShowPreview" />, which shows such a file's card
    ///         provisionally, and the finished load records whether the Map Viewer shows the file
    ///         (<see cref="AssetMapCommand.RecordLevel2D" />) before the previewed file is resolved again. A file it shows
    ///         keeps the card; one it could not open or draw gets its own preview back (the owner's rule of 2026-10-27). An
    ///         Arena level keeps its 3D preview while the probes build one, and the load decides its status row button;
    ///         one the probes declined moves between the card and the no-preview line (the owner's decision of
    ///         2026-10-28, <see cref="AssetPreviewRouting.KeepsArenaLevelPreview" />). A superseded load records
    ///         nothing.
    ///     </para>
    /// </summary>
    private void ShowLevel2D(AssetNode node)
    {
        if (_worldMaps.IsActive)
        {
            // Maps shows this source in the world viewer (slice S5), so the classic 2D pane stays retired: a map file
            // selected here opens its catalog entry there the next time Maps shows.
            _levelLoad.Cancel();
            _worldMaps.ShowAsset(node);
            return;
        }

        var session = _session;
        if (session is null || !AssetLevel2DSource.CanOpen(node))
        {
            _levelLoad.Cancel();
            Level2dMap.SetSource(null);
            Level2dMap.Visibility = Visibility.Collapsed;
            MapViewerPlaceholder.Visibility = Visibility.Visible;
            RuntimeLocalization.SetText(MapViewerPlaceholder, session is null ? MapViewerNoSourceKey : MapViewerPromptKey);
            return;
        }

        _levelPreviewWork = Task.WhenAll(_levelPreviewWork, RunPreviewAsync(_levelLoad,
            token => AssetLevel2DSource.TryOpenForPane(session, node,
                exception => Logger.Instance.Warn("[AssetBrowser] {0} could not be opened for the Map Viewer: {1}",
                    node.Name, exception.Message), token),
            source =>
            {
                var opened = false;
                try
                {
                    opened = ShowLevel2DSource(node, source);
                }
                finally
                {
                    // The card's decision runs whatever showing the result did: a file the pane does not show keeps its
                    // own preview.
                    _mapCommand.RecordLevel2D(node, opened);
                    RefreshMapTarget();
                }
            },
            Level2dMap.DiscardSource));
    }

    /// <summary>
    ///     Shows a finished 2D load in the Map Viewer pane: the map with its first layer drawn
    ///     (<see cref="Level2dMapControl.SetSource" /> draws it in the call), or the could-not-read line when the load
    ///     opened nothing or that first draw failed.
    /// </summary>
    /// <param name="node">The loaded file.</param>
    /// <param name="source">The load's result, owned from here on; null when the file could not be opened.</param>
    /// <returns>Whether the Map Viewer shows the file: false too for a map with no layer to draw.</returns>
    private bool ShowLevel2DSource(AssetNode node, ILevel2DSource? source)
    {
        if (source is not null)
        {
            MapViewerPlaceholder.Visibility = Visibility.Collapsed;
            Level2dMap.Visibility = Visibility.Visible;
            try
            {
                Level2dMap.SetSource(source);
                // A map with no layer says "no renderable layers" in the pane: nothing the Map Viewer can show either.
                return source.Layers.Count > 0;
            }
            catch (Exception exception)
            {
                // The file opened but its first layer did not draw, so the Map Viewer cannot show it.
                Logger.Instance.Warn("[AssetBrowser] {0} could not be drawn in the Map Viewer: {1}", node.Name,
                    exception.Message);
            }
        }

        Level2dMap.SetSource(null);
        Level2dMap.Visibility = Visibility.Collapsed;
        MapViewerPlaceholder.Visibility = Visibility.Visible;
        MapViewerPlaceholder.Text = $"{node.Name} could not be read as a level.";
        return false;
    }

    /// <summary>
    ///     Opens a supported movie, or hides every video surface for anything else.
    ///     <para>
    ///         <see cref="ClassicVideoRouting" /> makes the one routing decision: every movie leaf of the
    ///         source (FLC/CEL, Daggerfall VID, Smacker, Bink and Interplay MVE) plays natively through
    ///         <see cref="AssetFlicPreview" /> and the stock transport. A movie the strict decoder declines
    ///         plays nowhere; the status states the decoder's reason. Preparation runs off the UI thread
    ///         because FLC/CEL and VID materialize their frames and an MVE decodes its audio.
    ///     </para>
    /// </summary>
    private void ShowVideo(AssetNode node)
    {
        var version = ++_videoSelectionVersion;
        var snapshot = _sourceSnapshot;
        if (_session is not null && snapshot is not null &&
            ClassicVideoRouting.Select(snapshot, node) == ClassicVideoRoute.Native)
        {
            NativeVideoPreview.Visibility = Visibility.Visible;
            SetPreviewStatus("Decoding movie...");
            _nativeVideoShown = true;
            _previewPlaybackPreparation = ShowNativeVideoAsync(snapshot, node, version);
            return;
        }

        HideNativeVideo();
    }

    /// <summary>
    ///     Prepares and presents a movie natively, or states the strict decoder's reason for declining
    ///     it; no other decoder plays a declined movie.
    ///     <para>
    ///         Shared re-wraps the same decoded session at another whole scale after a resize or the
    ///         Filtering toggle; the status shows the stored geometry, which that never changes.
    ///     </para>
    /// </summary>
    /// <param name="snapshot">The exact source opening that owns the selected leaf.</param>
    /// <param name="node">The selected movie leaf.</param>
    /// <param name="version">The selection generation allowed to publish; ShowAsync completes one dispatcher hop late.</param>
    private async Task ShowNativeVideoAsync(BrowserSnapshot snapshot, AssetNode node, long version)
    {
        try
        {
            var prepared = await _flic.ShowAsync(snapshot, node, snapshot.CancellationToken);
            if (prepared is null || !IsCurrentVideoSelection(snapshot, version))
            {
                return;
            }

            if (_flic.CurrentVideoFormat is { } format)
            {
                // A Smacker movie adds how its player shows it and what decided that (the SYSTEM.INI read, or that
                // none was found and RG.EXE's missing-key default stands in), so no assumed setting plays unstated.
                _extraction.UpdateExtractionPanels();
                SetPreviewStatus($"{format.StoredWidth}×{format.StoredHeight} · {DescribeDuration(_flic.CurrentDuration)}" +
                    prepared.PresentationStatus);
                return;
            }

            // The strict decoder declined the bytes: nothing is presented, so only its reason remains.
            AbandonNativeVideo();
            SetPreviewStatus($"{node.Name} - {prepared.StrictDeclineReason ?? "could not be read as a movie"}");
        }
        catch (OperationCanceledException)
        {
            // A retired source or a replaced selection publishes nothing.
        }
        catch (Exception exception)
        {
            if (!IsCurrentVideoSelection(snapshot, version))
            {
                return;
            }

            AbandonNativeVideo();
            SetPreviewStatus(ShownMessage(exception.Message));
        }
    }

    /// <summary>Whether a native movie result still belongs to the latest selection of the current source.</summary>
    /// <param name="snapshot">The source opening the result was prepared from.</param>
    /// <param name="version">The selection generation the result was started for.</param>
    private bool IsCurrentVideoSelection(BrowserSnapshot snapshot, long version) =>
        !_disposed && version == _videoSelectionVersion && ReferenceEquals(snapshot, _sourceSnapshot);

    /// <summary>Collapses the native surface after a preparation that adopted nothing; the status line explains why.</summary>
    private void AbandonNativeVideo()
    {
        _nativeVideoShown = false;
        NativeVideoPreview.Visibility = Visibility.Collapsed;
    }

    /// <summary>Formats a movie length for the status line.</summary>
    /// <param name="duration">The known length, or null when the decoder states none.</param>
    private static string DescribeDuration(TimeSpan? duration) =>
        duration is { } known ? $"{known.TotalSeconds:0.0##} s" : "unknown length";

    /// <summary>Collapses the native movie surface and retires its selection when one was started.</summary>
    private void HideNativeVideo()
    {
        NativeVideoPreview.Visibility = Visibility.Collapsed;
        if (!_nativeVideoShown)
        {
            return;
        }

        _nativeVideoShown = false;
        _ = ClearNativeVideoAsync();
    }

    /// <summary>Retires the native movie immediately and observes its asynchronous cleanup.</summary>
    private async Task ClearNativeVideoAsync()
    {
        try { await _flic.ClearAsync(); }
        catch (Exception exception)
        {
            Logger.Instance.Warn("[AssetBrowser] Movie cleanup failed: {0}", exception.Message);
        }
    }

    /// <summary>Displays a failure reported by the native movie's current player.</summary>
    private void FlicPreview_Failed(object? sender, string message)
    {
        if (!_disposed)
        {
            SetPreviewStatus(ShownMessage(message));
        }
    }

    /// <summary>
    ///     A reader's or player's message as the pane shows it: every local path in it named inside the opened source,
    ///     never by its drive path (<see cref="SourcePathDisplay" />; look 111's D6 showed
    ///     "...data1.hdr!Data Files\Morrowind.bsa" with the whole drive path). A message that named one goes to the log
    ///     whole first. Called on the window's thread, where <see cref="_session" /> is the source on screen.
    /// </summary>
    /// <param name="message">The message as the reader wrote it.</param>
    /// <returns>The message to show.</returns>
    private string ShownMessage(string message)
    {
        var shown = SourcePathDisplay.Shorten(message, _session?.SourcePath);
        if (!string.Equals(shown, message, StringComparison.Ordinal))
        {
            Logger.Instance.Info("[AssetBrowser] Shown without its local paths: {0}", message);
        }

        return shown;
    }

    /// <summary>
    ///     Prepares the selected single-sound asset for native playback without starting it.
    ///     Each selection retires the previous prepared input, including unsupported or failed selections.
    /// </summary>
    private void ShowAudio(AssetNode node)
    {
        var version = ++_audioSelectionVersion;
        _musicStatus = null;
        HideMusicExport();
        if (_sourceSnapshot is not { } snapshot || !AssetAudioSource.CanPlay(node))
        {
            NativeAudioPanel.Visibility = Visibility.Collapsed;
            _ = ClearAudioAsync();
            return;
        }

        NativeAudioPanel.Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(NativeAudioStatus, "Status_LoadingFile");
        _previewPlaybackPreparation = AssetMusicSource.IsSong(node)
            ? PrepareSongAsync(snapshot, node, version)
            : PrepareAudioAsync(snapshot, node, version);
    }

    /// <summary>Plays the invoked preview after its exact selection has finished opening.</summary>
    private async Task PlayAssetPreviewAsync(AssetNode node)
    {
        try
        {
            _extraction.BrowsedAsset = node;
            if (_extraction.IsOpen || PreviewPanel.IsCollapsed) _extraction.SetExtractionPage(false, false);
            if (!ReferenceEquals(node, _previewNode))
            {
                ShowLevel2D(node);
                ShowPreview(node);
            }
            var preparation = _previewPlaybackPreparation;
            await preparation;
            if (!ReferenceEquals(node, _previewNode) || !IsCurrentAssetNode(node) ||
                !ReferenceEquals(preparation, _previewPlaybackPreparation) || PreviewPanel.IsCollapsed || _extraction.IsOpen) return;

            if (_nativeVideoShown && _flic.CurrentVideoFormat is not null) _flic.Play();
            else if (AssetAudioSource.CanPlay(node) && _audioFailureVersion != _audioSelectionVersion) _audioSession.Play();
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (ReferenceEquals(_previewNode, node) && IsCurrentAssetNode(node)) SetPreviewStatus(ShownMessage(failure.Message));
        }
    }

    /// <summary>
    ///     Retains the selected source through decoding and transfers its lease with the prepared native input. Once
    ///     it is ready, the status under the player names the file, then its sample rate and depth, so a sound reached
    ///     by a link says which file plays.
    /// </summary>
    /// <param name="snapshot">The exact source opening which owns the selected asset.</param>
    /// <param name="node">The single-sound asset whose existing decoder and container policy are preserved.</param>
    /// <param name="version">The selection generation allowed to update the status after preparation.</param>
    private async Task PrepareAudioAsync(BrowserSnapshot snapshot, AssetNode node, long version)
    {
        var sampleRate = 0;
        var bitsPerSample = 0;
        var seconds = 0d;
        try
        {
            await _audioSession.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var source = (BethesdaBrowseSource)snapshot.Source;
                    var sound = await AssetAudioSource.LoadAsync(source.Session, node, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (sound is not { } playable)
                    {
                        throw new InvalidDataException(Strings.Get("AssetAudio_NotPlayable"));
                    }
                    sampleRate = playable.SampleRate;
                    bitsPerSample = playable.BitsPerSample;
                    seconds = playable.Seconds;
                    var retained = lease;
                    lease = null;
                    return await AudioPreviewInput.CreateAsync(playable.Riff, node.Name, playable.SampleRate > 0,
                        retained, cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (_disposed || version != _audioSelectionVersion || !ReferenceEquals(snapshot, _sourceSnapshot) ||
                _audioSession.Player is null || _audioFailureVersion == version)
            {
                return;
            }
            if (sampleRate > 0 && seconds is > 0 and < 1)
            {
                // The player's clock counts whole seconds, so a shorter sound states its length here.
                RuntimeLocalization.SetText(NativeAudioStatus, "AssetAudio_ShortFileFormat", node.Name, sampleRate,
                    bitsPerSample, seconds);
            }
            else if (sampleRate > 0)
            {
                RuntimeLocalization.SetText(NativeAudioStatus, "AssetAudio_FileFormat", node.Name, sampleRate,
                    bitsPerSample);
            }
            else
            {
                RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, node.Name);
            }
        }
        catch (OperationCanceledException)
        {
            // A retired source or selection cannot publish status or resume playback.
        }
        catch (Exception exception)
        {
            if (!_disposed && version == _audioSelectionVersion && ReferenceEquals(snapshot, _sourceSnapshot))
            {
                if (exception.Message == Atrac3Wave.MissingFfmpegMessage)
                {
                    RuntimeLocalization.SetText(NativeAudioStatus, "AssetAudio_FfmpegRequired");
                }
                else
                {
                    RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, ShownMessage(exception.Message));
                }
            }
        }
    }

    /// <summary>
    ///     Prepares a Daggerfall song (<see cref="AssetMusicSource" />, slice S2): retires the previous selection's
    ///     audio at once, as every other selection does, reads and classifies the song and shows its export row, then
    ///     renders a General MIDI song, or one FALL.EXE's tables do not name, on the shipped General MIDI renderer and
    ///     hands the 16-bit PCM render to the converted-PCM route, cancelled by the next selection. An FM song is
    ///     refused by name until the FM renderer exists, never played on the General MIDI synthesizer. The status line
    ///     names the device class, the synthesizer at its fixed level, the bank, the game's master volume, the span,
    ///     peak, clips, the player's volume and that nothing is normalized.
    /// </summary>
    /// <param name="snapshot">The source opening that owns the song.</param>
    /// <param name="node">The song's leaf.</param>
    /// <param name="version">The selection generation allowed to publish.</param>
    private async Task PrepareSongAsync(BrowserSnapshot snapshot, AssetNode node, long version)
    {
        try
        {
            await ClearAudioAsync();
            if (!IsCurrentAudio(snapshot, version))
            {
                return;
            }

            AssetMusicSong song;
            await using (var lease = snapshot.AcquireLease())
            {
                var source = (BethesdaBrowseSource)snapshot.Source;
                song = await Task.Run(() => AssetMusicSource.Read(source.Session.FileSystem, node.VirtualPath,
                    snapshot.CancellationToken), snapshot.CancellationToken);
            }

            if (!IsCurrentAudio(snapshot, version))
            {
                return;
            }

            ShowMusicExport(song);
            if (!song.CanPreview)
            {
                RuntimeLocalization.Bind(NativeAudioStatus, TextBlock.TextProperty,
                    strings => AssetMusicSource.FmRefusal(song, strings));
                return;
            }

            RuntimeLocalization.SetText(NativeAudioStatus, "AssetMusic_Rendering", song.Name);
            AssetMusicStatus? shown = null;
            await _audioSession.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var rendered = await Task.Run(
                        () => AssetMusicSource.RenderPlaybackPreview(song, ShippedGmRenderer.Get, cancellationToken),
                        cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    shown = rendered.Status;
                    var retained = lease;
                    lease = null;
                    return await AudioPreviewInput.CreateAsync(rendered.Audio.Riff, node.Name, true, retained,
                        cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (!IsCurrentAudio(snapshot, version) || _audioSession.Player is null || _audioFailureVersion == version ||
                shown is not { } status)
            {
                return;
            }

            BindMusicStatus(status, NativeAudioPreview.Volume);
        }
        catch (OperationCanceledException)
        {
            // A retired source or selection cannot publish status or resume playback.
        }
        catch (Exception exception)
        {
            if (IsCurrentAudio(snapshot, version))
            {
                RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, ShownMessage(exception.Message));
            }
        }
    }

    /// <summary>
    ///     Shows a song preview's status line at the player's volume, and keeps what it states so a volume change
    ///     restates it (the line holds no audio: <see cref="AssetMusicStatus" />).
    /// </summary>
    private void BindMusicStatus(AssetMusicStatus status, double volume)
    {
        _musicStatus = status;
        RuntimeLocalization.Bind(NativeAudioStatus, TextBlock.TextProperty,
            strings => AssetMusicSource.StatusLine(status, volume, strings));
    }

    /// <summary>
    ///     Restates the shown song's status line when the player's volume moves (owner decision D3: C9-A).
    /// </summary>
    private void NativeAudioPreview_VolumeChanged(object? sender, double volume)
    {
        if (!_disposed && ReferenceEquals(sender, NativeAudioPreview) && _musicStatus is { } status)
        {
            BindMusicStatus(status, volume);
        }
    }

    /// <summary>Whether an audio preparation still belongs to the selection and the source on screen.</summary>
    private bool IsCurrentAudio(BrowserSnapshot snapshot, long version)
    {
        return !_disposed && version == _audioSelectionVersion && ReferenceEquals(snapshot, _sourceSnapshot);
    }

    /// <summary>
    ///     Shows a song's export row (owner decision D2): the loop count, 1 by default, when the song has a loop point,
    ///     else the reason it has none; Export WAV waits for the FM renderer on an FM song. Each export button's help
    ///     text says why it takes no count or no render, for a reader that does not see the note.
    /// </summary>
    private void ShowMusicExport(AssetMusicSong song)
    {
        _musicSong = song;
        MusicExportPanel.Visibility = Visibility.Visible;
        MusicLoopPasses.Value = 1;
        MusicLoopPasses.Visibility = song.HasLoop ? Visibility.Visible : Visibility.Collapsed;
        MusicLoopNote.Visibility = song.HasLoop ? Visibility.Collapsed : Visibility.Visible;
        if (song.HasLoop)
        {
            RuntimeLocalization.SetRaw(ExportMusicMidiButton, AutomationProperties.HelpTextProperty, string.Empty);
        }
        else
        {
            RuntimeLocalization.Bind(MusicLoopNote, TextBlock.TextProperty,
                strings => AssetMusicSource.NoLoop(song, strings));
            RuntimeLocalization.Bind(ExportMusicMidiButton, AutomationProperties.HelpTextProperty,
                strings => AssetMusicSource.NoLoop(song, strings));
        }

        if (!song.CanPreview)
        {
            RuntimeLocalization.Set(ExportMusicWavButton, AutomationProperties.HelpTextProperty,
                "AssetMusic_WavUnavailable");
        }
        else if (song.HasLoop)
        {
            RuntimeLocalization.SetRaw(ExportMusicWavButton, AutomationProperties.HelpTextProperty, string.Empty);
        }
        else
        {
            RuntimeLocalization.Bind(ExportMusicWavButton, AutomationProperties.HelpTextProperty,
                strings => AssetMusicSource.NoLoop(song, strings));
        }

        UpdateMusicExportButtons();
    }

    /// <summary>Hides the song export row: the selection is no song, or the source closed.</summary>
    private void HideMusicExport()
    {
        _musicSong = null;
        MusicExportPanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Keeps the loop count a whole number from 1, the count the exports use: an empty field is 1, a fraction its
    ///     nearest count, to even at a tie, as <see cref="AssetMusicSource.LoopFromCount" /> reads it.
    /// </summary>
    private void MusicLoopPasses_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        var passes = AssetMusicSource.LoopFromCount(args.NewValue).Passes;
        if (double.IsNaN(args.NewValue) || Math.Abs(args.NewValue - passes) > 0)
        {
            sender.Value = passes;
        }
    }

    /// <summary>
    ///     The loop count's formatter: whole numbers, rounded to even at a tie as the exports read the count.
    /// </summary>
    private static DecimalFormatter WholeNumberFormatter()
    {
        return new DecimalFormatter
        {
            IntegerDigits = 1,
            FractionDigits = 0,
            NumberRounder = new IncrementNumberRounder
            {
                Increment = 1, RoundingAlgorithm = RoundingAlgorithm.RoundHalfToEven
            }
        };
    }

    /// <summary>The song exports run one at a time, and never beside another export; an FM song has no WAV yet.</summary>
    private void UpdateMusicExportButtons()
    {
        var idle = _exportCancellation is null;
        ExportMusicMidiButton.IsEnabled = idle && _musicSong is not null;
        ExportMusicWavButton.IsEnabled = idle && _musicSong is { CanPreview: true };
    }

    /// <summary>Retires audio immediately and observes asynchronous preparation cleanup.</summary>
    private async Task ClearAudioAsync()
    {
        try { await _audioSession.ClearAsync(); }
        catch (Exception exception)
        {
            Logger.Instance.Warn("[AssetBrowser] Audio cleanup failed: {0}", exception.Message);
        }
    }

    /// <summary>Displays an error from the shared session's current native player.</summary>
    private void AudioSession_Failed(object? sender, string message)
    {
        if (!_disposed)
        {
            _audioFailureVersion = _audioSelectionVersion;
            _musicStatus = null;
            RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, ShownMessage(message));
        }
    }

    /// <summary>
    ///     Asks the mesh and level probes (the only readers of a file head in routing) and loads an
    ///     accepted mesh or level into the 3D viewer off the UI thread; a rejected node shows the
    ///     placeholder instead.
    ///     <para>
    ///         The decode runs through <see cref="LatestOnlyJob" /> so that clicking down a list of
    ///         meshes cannot leave a slow earlier one painting over a faster later one.
    ///     </para>
    /// </summary>
    private void ShowMeshOrLevel(AssetNode node)
    {
        var session = _session;
        var isNif = AssetNifPreviewSource.IsCandidate(node);
        var isGeometry = StarfieldMeshPreviewSource.IsCandidate(node);
        var isLevel = !isNif && !isGeometry && session is not null && ClassicLevelPreviewSource.CanPreview(session, node);
        if (AssetLevel2DSource.ThreeDimensionalOnlyNote(node, isLevel) is { } mapsNote)
        {
            // ShowLevel2D has just put up the idle prompt, which asks for a map file while one is selected; a level
            // that exists only in 3D says where it is shown instead.
            MapViewerPlaceholder.Text = mapsNote;
        }

        if (session is null || (!isNif && !isGeometry && !isLevel && !ClassicMeshPreviewSource.CanPreview(session, node)))
        {
            HideMesh();
            ShowNoPreview(node);
            return;
        }

        RuntimeLocalization.SetText(AssetPreviewStatusText,
            isLevel ? "AssetPreview_AssemblingModel" : "AssetPreview_LoadingModel", node.Name);
        // The texture sources Model details applied, read here on the window's thread: the load below runs off it and
        // never reads the panel's box.
        var textureOverride = _modelDetails.AppliedOverride;
        _ = RunPreviewAsync(_meshLoad,
            token =>
            {
                try
                {
                    if (isNif)
                    {
                        var preview = AssetNifPreviewSource.LoadWithDetails(session, node, token, out _,
                            out var winningSource, textureOverride);
                        var prepared = preview.Build;
                        return (Scene: prepared.Scene, Warning: prepared.ExternalGeometry.IncompleteWarningMessage ?? prepared.ConversionWarning,
                            Source: (string?)winningSource, Placement: (ClassicMeshPlacementNote?)null,
                            Details: (AssetNifPreview?)preview);
                    }
                    if (isGeometry)
                    {
                        return (Scene: StarfieldMeshPreviewSource.Load(session, node, token),
                            Warning: (string?)null, Source: (string?)null, Placement: (ClassicMeshPlacementNote?)null,
                            Details: (AssetNifPreview?)null);
                    }

                    if (isLevel)
                    {
                        return (Scene: ClassicLevelPreviewSource.TryLoad(session, node, token), Warning: (string?)null,
                            Source: (string?)null, Placement: (ClassicMeshPlacementNote?)null,
                            Details: (AssetNifPreview?)null);
                    }

                    // A Daggerfall model's placement note reads BLOCKS.BSA once per install, here, off the window's
                    // thread; a tile never asks for it.
                    var mesh = ClassicMeshPreviewSource.TryLoad(session, node, token);
                    return (Scene: mesh, Warning: (string?)null, Source: (string?)null,
                        Placement: mesh is null ? null : ClassicMeshPlacementNote.TryDescribe(session, node),
                        Details: (AssetNifPreview?)null);
                }
                catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException or
                    ArgumentException or NotSupportedException or InvalidOperationException)
                {
                    return (Scene: (BethesdaViewerScene?)null, Warning: failure.Message, Source: (string?)null,
                        Placement: (ClassicMeshPlacementNote?)null, Details: (AssetNifPreview?)null);
                }
            },
            prepared =>
            {
                var scene = prepared.Scene;
                if (scene is null)
                {
                    // Retire the previous scene first: the viewer stays visible otherwise, so a level that
                    // resolved nothing left the last one on screen beside this node's failure message.
                    HideMesh();
                    ShowNoPreview(node);
                    var reason = prepared.Warning ?? Strings.Get("AssetPreview_NoModelGeometry");
                    if (_mapCardShown && ReferenceEquals(node, _previewNode))
                    {
                        // The card already names the file and where it opens, so the line under it says only that
                        // there is no 3D preview; the reader's reason goes to the log (owner note of 2026-11-11: the
                        // reasons shown in the pane have tended to be too long).
                        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetMapCard_NoModelPreview");
                        Logger.Instance.Info("[AssetBrowser] {0} has no 3D preview: {1}", node.Name, reason);
                    }
                    else
                    {
                        // The reader's reason names a local file inside the opened source, never by its drive path
                        // (look 111's D6); the log keeps it whole.
                        reason = ShownMessage(reason);
                        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ModelUnavailable", node.Name,
                            reason);
                    }

                    return;
                }

                // Realize the deferred control only now that there is something to show in it.
                var viewer = RealizeMeshViewer();
                if (viewer is null)
                {
                    SetPreviewStatus("3D viewer unavailable.");
                    return;
                }

                // The viewer observes no ancestor visibility; a collapsed preview pane keeps it paused.
                viewer.SetPresentationActive(!_previewCollapsed);
                AssetPreviewPlaceholder.Visibility = Visibility.Collapsed;
                viewer.Visibility = Visibility.Visible;
                _meshNifSource = prepared.Source;
                viewer.SetScene(scene);
                // Model details only for the published scene, and only a NIF's (the other routes have none); Save
                // pictures for every published scene, its sprite pictures a NIF's only.
                _modelDetails.Show(node, prepared.Details);
                _viewCapture.Show(node);

                // The scene's notes go to the log as one entry, never to the pane.
                if (NativeDocumentDiagnosticLog.FormatSceneNotes(node.Name, scene.SourceNotes) is { } notes)
                {
                    Logger.Instance.Info(notes);
                }

                if (prepared.Warning is { } warning)
                {
                    RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ModelIncomplete", node.Name, warning);
                }
                else if (isGeometry)
                {
                    RuntimeLocalization.SetText(AssetPreviewStatusText, StarfieldMeshPreviewSource.MaterialNoteKey);
                }
                else if (prepared.Placement is { } placement)
                {
                    // One short line says where the game's blocks place the model; the counts by kind, a few blocks
                    // and what was not searched sit behind the Info button beside it (its tooltip, help text and
                    // flyout), which SetPreviewStatus hides again on the next selection.
                    var (name, nodes) = (node.Name, scene.Nodes.Count);
                    RuntimeLocalization.Bind(AssetPreviewStatusText, TextBlock.TextProperty,
                        catalog => placement.Status(catalog, name, nodes));
                    RuntimeLocalization.Bind(AssetPreviewPlacementInfo, ToolTipService.ToolTipProperty,
                        placement.Detail);
                    RuntimeLocalization.Bind(AssetPreviewPlacementInfo, AutomationProperties.HelpTextProperty,
                        placement.Detail);
                    RuntimeLocalization.Bind(AssetPreviewPlacementDetail, TextBlock.TextProperty, placement.Detail);
                    AssetPreviewPlacementInfo.Visibility = Visibility.Visible;
                }
                else
                {
                    // A Starfield plant drawn with its layers stands still, and the line says so in three fixed words
                    // (owner, November 13); the scene's notes stay in the log (owner, October 14).
                    var stillPlant = global::BethesdaMultitool.Core.Formats.Nif.Materials.StarfieldBlenderParameterMap
                        .HasStillPlant(scene.MeshParts.Select(static part => part.Submesh));
                    RuntimeLocalization.SetText(AssetPreviewStatusText,
                        stillPlant ? "AssetPreview_MeshFormatNoWind" : "AssetPreview_MeshFormat", node.Name,
                        scene.Nodes.Count);
                }
            });
    }

    /// <summary>
    ///     Realizes the deferred 3D viewer once and attaches the native render session it draws through: the same
    ///     session the Mesh and NPC viewers attach in their tabs' constructors.
    ///     <para>
    ///         ⛔ The viewer was realized and handed scenes with no session attached. A viewer without one configures
    ///         no native viewport, so it held every scene behind "Waiting for the native Bethesda renderer session."
    ///         and drew nothing: no mesh or level opened in Assets (a Redguard map, an Arena .MIF, a Daggerfall block,
    ///         a Battlespire level) ever displayed, while the status line reported the scene's node count.
    ///     </para>
    /// </summary>
    /// <returns>The realized viewer, or null when the deferred element could not be realized.</returns>
    private BethesdaSceneViewerControl? RealizeMeshViewer()
    {
        if (_meshViewer is not null) return _meshViewer;
        if (FindName(nameof(MeshSceneViewer)) is not BethesdaSceneViewerControl viewer) return null;
        viewer.AttachRenderSession(new BethesdaViewerRenderSession12());
        viewer.EnableWireframeControl();
        viewer.ModelFamilyAnimationLoader = LoadModelFamilyAnimationAsync;
        viewer.ModelFamilyCatalogLoader = DiscoverModelFamilyAnimationsAsync;
        // Save view follows the viewer's render state (AssetViewCapture).
        _viewCapture.Attach(viewer);
        _meshViewer = viewer;
        return viewer;
    }

    private TreeViewNode TreeNodeFor(AssetNode node)
    {
        if (_treeNodes.TryGetValue(node, out var existing)) return existing;
        var item = new TreeViewNode { Content = node, HasUnrealizedChildren = HasTreeChildren(node) };
        _treeNodes.Add(node, item);
        return item;
    }

    private IReadOnlyList<AssetNode> TreeChildren(AssetNode node) =>
        _treeVisibility?.VisibleChildren(node) ??
        (_actorBranch is { } branch && ReferenceEquals(node, branch.Plugin) ? branch.Actors : node.Children);

    private bool HasTreeChildren(AssetNode node) =>
        (ReferenceEquals(node, _actorPlugin) && _actorBranch is null) ||
        ((node.Children.Count > 0 || ReferenceEquals(node, _actorBranch?.Plugin)) && TreeChildren(node).Count > 0);

    private void PopulateTreeChildren(TreeViewNode parent, AssetNode node)
    {
        var children = TreeChildren(node);
        if (!SameChildren(parent.Children, children))
        {
            var expanded = parent.IsExpanded;
            parent.Children.Clear();
            foreach (var child in children) parent.Children.Add(TreeNodeFor(child));
            if (expanded && children.Count > 0) parent.IsExpanded = true;
        }
        parent.HasUnrealizedChildren = children.Count == 0 && ReferenceEquals(node, _actorPlugin) && _actorBranch is null;
    }

    // A gallery selection or cross-pane link can reach a file before its containing folders have opened.
    private TreeViewNode? FindTreePath(AssetNode node)
    {
        if (_treeVisibility?.IsVisible(node) == false) return null;
        if (_treeNodes.TryGetValue(node, out var item) && (item.Parent is not null || node.Parent is null)) return item;
        if (node.Parent is not { } parent || FindTreePath(parent) is not { } parentItem) return null;
        PopulateTreeChildren(parentItem, parent);
        return _treeNodes.GetValueOrDefault(node);
    }

    /// <summary>Revokes source admission immediately and serializes complete source retirement before another attachment.</summary>
    /// <returns>The captured close attempt; failure retains native prerequisites and blocks later attachment.</returns>
    public ValueTask CloseSourceAsync()
    {
        var generation = ++_sourceGeneration;
        _audioSelectionVersion++;
        _sourceClosing = true;
        _assetsPreparationCancellation?.Cancel();
        _assetsPresentationReady = false;
        _assetsPresentationFailure = null;
        var previous = _sourceCloseWork;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _sourceCloseWork = completion.Task;
        _ = CloseSourceObservedAsync(previous, generation, completion);
        return new ValueTask(completion.Task);
    }

    /// <summary>Settles the predecessor before touching source fields, preserving each attachment's generation check.</summary>
    /// <param name="previous">The preceding source retirement; a failed native clear is not retried implicitly.</param>
    /// <param name="generation">The identity synchronously claimed by this close caller.</param>
    /// <param name="completion">The already published result observed by attachment and disposal.</param>
    /// <returns>Completion after this exact close result is published.</returns>
    private async Task CloseSourceObservedAsync(Task previous, int generation, TaskCompletionSource completion)
    {
        await Task.Yield();
        try
        {
            try { await previous; }
            catch (Exception) when (_mapCleanupBlockedClose)
            {
                // The earlier attempt remains faulted for its observers. This explicit close
                // retries the map owners still retained by the control, not native failures.
            }
            _mapCleanupBlockedClose = false;
            await CloseSourceCoreAsync(generation);
            completion.TrySetResult();
        }
        catch (Exception failure) { completion.TrySetException(failure); }
    }

    /// <summary>Clears native work before releasing the old source, with parallel closes excluded by the task chain.</summary>
    /// <param name="generation">Only this latest close may reopen source admission.</param>
    /// <returns>Complete media and source cleanup; a native clear failure leaves owned source fields retained.</returns>
    private async Task CloseSourceCoreAsync(int generation)
    {
        if (_assetsPreparationWork is { } preparation)
        {
            try { await preparation; }
            catch (Exception)
            {
                // Its requester observes preparation failure. A settled UI waiter cannot borrow the source again;
                // the session separately owns and drains any construction that outlives this canceled waiter.
            }
        }
        await _assetsActivationWork;
        _assetsPreparationWork = null;
        _assetsPreparationCancellation?.Dispose();
        _assetsPreparationCancellation = null;
        await ClearNativeDocumentSourceAsync();
        // The quest page's preparation reads this source too: it drains, and the way back goes, before the lease.
        await ClearQuestPreviewAsync();
        // Retain all source fields until Shared's worker has actually stopped reading their bytes.
        // A failed drain remains observable on this loader and must never release its prerequisite lease.
        await RetireGalleryLoaderAsync();
        await _thumbnailScaleRefresh;
        ClearGallerySource();
        // The listed actors belong to this source's tree; their tile loader drains before the source is released.
        await ReleaseActorBranchAsync();
        _levelLoad.Cancel();
        await _levelPreviewWork;
        _levelPreviewWork = Task.CompletedTask;
        try { Level2dMap.RetireSources(); }
        catch
        {
            _mapCleanupBlockedClose = true;
            throw;
        }
        // Map retirement must succeed before clearing the only retained source lease.
        var lease = _sourceLease;
        _sourceLease = null;
        _sourceSnapshot = null;
        if (_selection is not null) _selection.SelectionChanged -= _extraction.ExtractionChecksChanged;
        _extraction.ClearCheckedAssets();
        _extraction.BrowsedAsset = null;
        _extraction.UpdateExtractionSelection();
        _selection = null;
        _session = null;
        // The recorded 2D loads belong to this source's tree: outside an installed game they decided its cards.
        _mapCommand.ClearLevel2D();
        _skyLoad.Cancel();
        SkyBackdropImage.Source = null;
        SkyBackdropImage.Visibility = Visibility.Collapsed;
        Level2dMap.Visibility = Visibility.Collapsed;
        MapViewerPlaceholder.Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(MapViewerPlaceholder, MapViewerNoSourceKey);
        // The world viewer retires with the source: its loads are cancelled and its files released before another
        // source attaches; Maps falls back to the classic pane until one with a world adapter does.
        await _worldMaps.CloseSourceAsync();
        UpdateMapSurfaces();
        NativeVideoPreview.Visibility = Visibility.Collapsed;
        _nativeVideoShown = false;
        NativeAudioPanel.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, string.Empty);
        _musicStatus = null;
        HideMusicExport();
        HideMesh();
        ClearPreview();
        SelectTreeNodeSilently(null);
        ClearTypeFilterSource();
        AssetTreeView.RootNodes.Clear();
        OpenSelectedArchiveButton.IsEnabled = false;
        // The source is gone: so is its way back, until Explore names the next one (ExploreTab.ShowLevels), so Up
        // one level never shows the previous opening's state while the next one runs.
        _levelHolding = null;
        UpdateUpOneLevel();
        RuntimeLocalization.SetRaw(AssetTreeSourceText, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetText(AssetTreeStatusText, "AssetTree_NoSource.Text");
        AssetGalleryStatusText.Text = string.Empty;
        try
        {
            // The decoded movie session owns the FLC's source lease, so it retires before that lease below.
            Exception? movieFailure = null;
            try { await _flic.ClearAsync(); }
            catch (ObjectDisposedException) when (_flicDisposed) { /* Closed after the browser retired: nothing native remains to clear. */ }
            catch (Exception failure) { movieFailure = failure; }
            try { await _audioSession.ClearAsync(); }
            catch (Exception failure) when (movieFailure is not null) { throw new AggregateException(movieFailure, failure); }
            if (movieFailure is not null) { ExceptionDispatchInfo.Capture(movieFailure).Throw(); }
        }
        finally
        {
            // Explore owns the filesystem. This pane releases only its retained snapshot lease.
            if (lease is not null)
            {
                await lease.DisposeAsync();
            }
        }
        if (generation == _sourceGeneration) _sourceClosing = false;
    }

    /// <summary>Begins asynchronous teardown for callers using the existing synchronous control contract.</summary>
    public void Dispose()
    {
        _ = DisposeAndReportAsync();
    }

    /// <summary>Publishes one teardown result before callbacks can reenter native retirement.</summary>
    /// <returns>The same complete retirement result for every caller.</returns>
    public ValueTask DisposeAsync()
    {
        if (_disposeTask is not null) return new ValueTask(_disposeTask);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _disposeTask = completion.Task;
        _ = DisposeAssetBrowserObservedAsync(completion);
        return new ValueTask(completion.Task);
    }

    /// <summary>Observes the complete staged retirement and forwards its original failure to every caller.</summary>
    /// <param name="completion">The already published disposal result.</param>
    /// <returns>Completion after the retained disposal result is settled.</returns>
    private async Task DisposeAssetBrowserObservedAsync(TaskCompletionSource completion)
    {
        try { await DisposeCoreAsync(); completion.TrySetResult(); }
        catch (Exception failure) { completion.TrySetException(failure); }
    }

    /// <summary>Observes asynchronous teardown failures for synchronous disposal callers.</summary>
    private async Task DisposeAndReportAsync()
    {
        try { await DisposeAsync(); }
        catch (Exception exception)
        {
            Logger.Instance.Warn("[AssetBrowser] Teardown failed: {0}", exception.Message);
        }
    }

    /// <summary>Attempts every independent cleanup stage while retaining prerequisites of an unretired native view.</summary>
    /// <returns>Completion after caller tasks and native owners have attempted retirement.</returns>
    /// <exception cref="AggregateException">One or more stages failed; native proof determines window/source retention.</exception>
    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        List<Exception> failures = [];
        // Cancel and drain this independent application-cache action before native/localization teardown.
        try { _thumbnailCacheClearJob.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await _thumbnailCacheClearWork; }
        catch (Exception failure) { failures.Add(failure); }
        try { _levelLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await _levelPreviewWork; }
        catch (Exception failure) { failures.Add(failure); }
        try { _skyLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _meshLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _imageLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _falloutTextLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _papyrus.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { DisposeTypeFilter(); }
        catch (Exception failure) { failures.Add(failure); }
        _audioSession.Failed -= AudioSession_Failed;
        NativeAudioPreview.VolumeChanged -= NativeAudioPreview_VolumeChanged;
        _flic.Failed -= FlicPreview_Failed;
        _worldMaps.CatalogChanged -= WorldMaps_CatalogChanged;
        // Drain the admitted picker, song or selected export before its original source can close.
        try
        {
            _assetExportRetirement = _assetExports.DisposeAsync().AsTask();
            await _assetExportRetirement;
        }
        catch (Exception failure) { failures.Add(failure); }
        // This drain is independent of native retirement: a failed native clear still cancels thumbnail work.
        try { await RetireGalleryLoaderAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await _thumbnailScaleRefresh; }
        catch (Exception failure) { failures.Add(failure); }
        try { await ReleaseActorBranchAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        if (_actorSource is { } actorSource)
        {
            actorSource.TilesChanged -= OnActorTilesChanged;
        }
        // The quest page drains its preparation before the source closes below (its later ClearAsync is a no-op).
        try { if (_questPreview is { } quest) await quest.DisposeAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await _sourceCloseWork; }
        catch (Exception failure) { failures.Add(failure); }
        try { await DisposeNativeDocumentPreviewAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        // The world viewer awaits its 3D presenter's native retirement before the window's graphics may retire.
        try { await _worldMaps.DisposeAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        if (NativeResourcesRetired)
        {
            // Native retirement succeeded; a prior clear failure no longer retains a native dependency.
            _sourceCloseWork = Task.CompletedTask;
            try { await CloseSourceAsync(); }
            catch (Exception failure) { failures.Add(failure); }
        }
        try { await _audioSession.DisposeAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { NativeAudioPreview.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        _flicDisposed = true;
        try { await _flic.DisposeAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { NativeVideoPreview.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _meshViewer?.Dispose(); _meshViewer = null; }
        catch (Exception failure) { failures.Add(failure); }
        try { await DisposePaneLayoutAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await DisposeGalleryAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        if (failures.Count != 0) throw new AggregateException("Asset browser retirement failed.", failures);
    }
}
