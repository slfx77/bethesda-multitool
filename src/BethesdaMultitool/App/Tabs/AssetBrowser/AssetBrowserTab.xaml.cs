using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Layout;
using Slfx77.Multitool.WinUI.Playback;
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
    /// <summary>Longest edge of a decoded thumbnail, in DEVICE pixels.</summary>
    private const int ThumbnailCellPixels = 96;

    private readonly NativeMediaSession _audioSession;
    private readonly PresentationActivity _mediaActivity;

    private readonly ObservableCollection<AssetGalleryItem> _gallery = [];
    private readonly LatestOnlyJob _levelLoad = new();
    private readonly LatestOnlyJob _meshLoad = new();
    private readonly LatestOnlyJob _skyLoad = new();
    private readonly ThumbnailCacheObservation _thumbnailObservation = new(ResourceRegistry.Instance);
    private readonly LatestOnlyJob _videoLoad = new();
    private readonly AssetFlicPreview _flic;
    private readonly ClassicWorldMapPane _worldMaps;
    private long _audioSelectionVersion;
    private long _audioFailureVersion = -1;
    private Task? _disposeTask;
    private bool _disposed;
    private AssetThumbnailLoader? _loader;
    private BethesdaSceneViewerControl? _meshViewer;
    private AssetBrowseSession? _session;
    private int _sourceGeneration;
    private bool _suppressSeek;
    private AssetVideoPreview? _video;
    private long _videoSelectionVersion;
    private bool _nativeVideoShown;
    private bool _flicDisposed;

    public AssetBrowserTab()
    {
        InitializeComponent();
        _worldMaps = new ClassicWorldMapPane(WorldViewerSlot);
        var localization = MainWindow.Instance!.Localization;
        InitializeGallery(localization);
        InitializeTypeFilter(localization);
        InitializePaneLayout(localization);
        // The image surface sits inside a Shared content slot; bind its captions explicitly rather
        // than waiting for the inherited context so they localize before the first load.
        ImagePreview.SetLocalization(localization);
        AssetTreeView.SelectionChanged += AssetTreeView_SelectionChanged;
        AssetTreeView.Expanding += AssetTreeView_Expanding;

        _audioSession = new NativeMediaSession(NativeAudioPreview);
        _audioSession.Failed += AudioSession_Failed;
        _flic = new AssetFlicPreview(NativeVideoPreview);
        _flic.Failed += FlicPreview_Failed;
        _mediaActivity = new PresentationActivity(AudioTransportPanel, StopHiddenPlayback);
    }

    /// <summary>Stops frame-based video when its transport is hidden, retaining the selected decoded clip.</summary>
    private void StopHiddenPlayback()
    {
        if (_disposed) return;
        _video?.Stop();
    }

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
    ///     Shows the completed source tree, registers every node for the type filter, applies a retained
    ///     active filter before the tree is attached, and shows the adapter's cached eligible-file count.
    /// </summary>
    private void ShowTree(AssetBrowseSession session)
    {
        AssetTreeView.RootNodes.Clear();
        _treeNodes.Clear();
        var root = BuildTreeNode(session.Root);
        root.IsExpanded = session.FileSystem is ArchiveFileSystem;
        RefreshKindOptions(session.Root);
        if (_kindFilter.IsActive)
        {
            ApplyTreeFilter();
        }
        else
        {
            _treeVisibility = null;
            UpdateTreeStatus();
        }

        AssetTreeView.RootNodes.Add(root);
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
    ///     The Maps pane's idle prompt. <c>AssetBrowserTab.xaml</c> authors the same text as the
    ///     placeholder's initial value; it is restored here because a level that fails to open replaces
    ///     it with its own message, which otherwise stayed on screen for every later selection.
    /// </summary>
    private const string MapViewerPrompt = "Select a map file in Assets to view it.";

    /// <summary>
    ///     Renders a grid-authored classic level into the Map Viewer pane.
    ///     <para>
    ///         Decoding runs off the UI thread because these are large: Daggerfall's WOODS heightmap
    ///         is 1000x500 before scaling, and an Arena .MIF layer is LZHUF-compressed.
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
            MapViewerPlaceholder.Text = MapViewerPrompt;
            return;
        }

        _ = RunPreviewAsync(_levelLoad,
            token => AssetLevel2DSource.TryOpen(session, node, token),
            source =>
            {
                if (source is null)
                {
                    Level2dMap.SetSource(null);
                    Level2dMap.Visibility = Visibility.Collapsed;
                    MapViewerPlaceholder.Visibility = Visibility.Visible;
                    MapViewerPlaceholder.Text = $"{node.Name} could not be read as a level.";
                    return;
                }

                MapViewerPlaceholder.Visibility = Visibility.Collapsed;
                Level2dMap.Visibility = Visibility.Visible;
                Level2dMap.SetSource(source);
            },
            source => (source as IDisposable)?.Dispose());
    }

    /// <summary>
    ///     Opens a supported movie, or hides every video surface for anything else.
    ///     <para>
    ///         <see cref="ClassicVideoRouting" /> makes the one routing decision: an admitted Arena
    ///         FLC/CEL plays natively through <see cref="AssetFlicPreview" /> and the stock transport,
    ///         while every other movie keeps the frame-timer preview and its own transport. Indexed
    ///         classic formats materialise their frames before playback; Bink, Smacker and Interplay
    ///         MVE decode on demand. Opening runs off the UI thread because the eager formats can
    ///         require substantial decoding work.
    ///     </para>
    /// </summary>
    private void ShowVideo(AssetNode node)
    {
        var version = ++_videoSelectionVersion;
        var session = _session;
        var snapshot = _sourceSnapshot;
        var route = session is null ? ClassicVideoRoute.None : ClassicVideoRouting.Select(snapshot, node);
        if (route == ClassicVideoRoute.Native && snapshot is { } current)
        {
            _videoLoad.Cancel();
            DisposeVideo();
            VideoPreviewImage.Visibility = Visibility.Collapsed;
            AudioTransportPanel.Visibility = Visibility.Collapsed;
            NativeVideoPreview.Visibility = Visibility.Visible;
            SetPreviewStatus("Decoding movie...");
            _nativeVideoShown = true;
            _ = ShowNativeVideoAsync(current, node, version);
            return;
        }

        HideNativeVideo();
        if (session is null || route != ClassicVideoRoute.Legacy)
        {
            _videoLoad.Cancel();
            DisposeVideo();
            VideoPreviewImage.Visibility = Visibility.Collapsed;
            return;
        }

        AudioStatusText.Text = "Decoding movie...";
        AudioTransportPanel.Visibility = Visibility.Visible;
        _ = RunPreviewAsync(_videoLoad,
            token => ClassicVideoClip.TryOpenAnyVideo(session, node, token),
            clip => ShowLegacyClip(node, clip));
    }

    /// <summary>Adopts decoded legacy frames into the frame-timer preview, or reports why there is nothing to show.</summary>
    /// <param name="node">The selected movie leaf.</param>
    /// <param name="clip">The decoded frames, or null when the bytes could not be read as a movie.</param>
    private void ShowLegacyClip(AssetNode node, IVideoFrameSource? clip)
    {
        DisposeVideo();
        if (clip is null || clip.FrameCount == 0)
        {
            AudioStatusText.Text = $"{node.Name} — could not be read as a movie";
            VideoPreviewImage.Visibility = Visibility.Collapsed;
            return;
        }

        _video = new AssetVideoPreview(clip);
        if (_video.ErrorMessage is { } error)
        {
            DisposeVideo();
            AudioStatusText.Text = $"{node.Name} — {error}";
            VideoPreviewImage.Visibility = Visibility.Collapsed;
            return;
        }

        _video.Progressed += (_, _) => UpdateTransport();
        _video.Failed += (_, message) => AudioStatusText.Text = $"{node.Name} — {message}";

        VideoPreviewImage.Source = _video.Surface;
        VideoPreviewImage.Visibility = Visibility.Visible;
        AudioStatusText.Text = $"{clip.Width}×{clip.Height} · {clip.FrameCount:N0} frames";
        UpdateTransport();
    }

    /// <summary>
    ///     Prepares and presents an admitted FLC/CEL natively, or hands a strict decline's detached
    ///     frames to the legacy preview without reading the source again.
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

            if (prepared.LegacyClip is { } clip)
            {
                // Strict decline: these frames were decoded from the bytes preparation already read.
                _nativeVideoShown = false;
                NativeVideoPreview.Visibility = Visibility.Collapsed;
                SetPreviewStatus(string.Empty);
                AudioTransportPanel.Visibility = Visibility.Visible;
                ShowLegacyClip(node, clip);
                return;
            }

            if (_flic.CurrentVideoFormat is { } format)
            {
                SetPreviewStatus($"{format.StoredWidth}×{format.StoredHeight} · {DescribeDuration(_flic.CurrentDuration)}");
                return;
            }

            // Neither decoder accepted the bytes: nothing is presented, so only the status remains.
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
            SetPreviewStatus(exception.Message);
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
            SetPreviewStatus(message);
        }
    }

    private void DisposeVideo()
    {
        _video?.Dispose();
        _video = null;
        VideoPreviewImage.Source = null;
    }

    /// <summary>
    ///     Prepares the selected single-sound asset for native playback without starting it.
    ///     Each selection retires the previous prepared input, including unsupported or failed selections.
    /// </summary>
    private void ShowAudio(AssetNode node)
    {
        var version = ++_audioSelectionVersion;
        AudioTransportPanel.Visibility = Visibility.Collapsed;
        if (_sourceSnapshot is not { } snapshot || !AssetAudioSource.CanPlay(node))
        {
            NativeAudioPanel.Visibility = Visibility.Collapsed;
            _ = ClearAudioAsync();
            return;
        }

        NativeAudioPanel.Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(NativeAudioStatus, "Status_LoadingFile");
        _ = PrepareAudioAsync(snapshot, node, version);
    }

    /// <summary>Retains the selected source through decoding and transfers its lease with the prepared native input.</summary>
    /// <param name="snapshot">The exact source opening which owns the selected asset.</param>
    /// <param name="node">The single-sound asset whose existing decoder and container policy are preserved.</param>
    /// <param name="version">The selection generation allowed to update the status after preparation.</param>
    private async Task PrepareAudioAsync(BrowserSnapshot snapshot, AssetNode node, long version)
    {
        var sampleRate = 0;
        var bitsPerSample = 0;
        try
        {
            await _audioSession.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var source = (BethesdaBrowseSource)snapshot.Source;
                    var sound = await Task.Run(() => AssetAudioSource.TryLoad(source.Session, node, cancellationToken),
                        cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (sound is not { } playable)
                    {
                        throw new InvalidDataException(Strings.Get("AssetAudio_NotPlayable"));
                    }
                    sampleRate = playable.SampleRate;
                    bitsPerSample = playable.BitsPerSample;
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
            if (sampleRate > 0)
            {
                RuntimeLocalization.SetText(NativeAudioStatus, "AssetAudio_Format", sampleRate, bitsPerSample);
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
                RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, exception.Message);
            }
        }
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
            RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, message);
        }
    }

    /// <summary>Toggles the retained frame-based video preview while its pane is active.</summary>
    private void AudioPlayPause_Click(object sender, RoutedEventArgs e)
    {
        if (!_mediaActivity.IsActive)
        {
            return;
        }
        _video?.TogglePause();
    }

    /// <summary>Stops the existing video preview and resets its first frame.</summary>
    private void AudioStop_Click(object sender, RoutedEventArgs e)
    {
        _video?.Stop();
    }

    /// <summary>Seeks the frame-based video only for an actual transport value change.</summary>
    private void AudioPosition_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        // The timer writes this slider as playback advances; only a real user drag should seek.
        if (_suppressSeek)
        {
            return;
        }

        if (_video is not null)
        {
            _video.Seek(e.NewValue / 1000.0);
        }
    }

    /// <summary>Reflects the frame-based video preview in its existing transport.</summary>
    private void UpdateTransport()
    {
        double fraction;
        bool playing;

        if (_video is { } video)
        {
            playing = video.IsPlaying;
            fraction = video.FrameCount > 1 ? (double)video.FrameIndex / (video.FrameCount - 1) : 0;
        }
        else
        {
            return;
        }

        AudioPlayPauseIcon.Glyph = playing ? "\uE769" : "\uE768";

        _suppressSeek = true;
        AudioPositionSlider.Value = Math.Clamp(fraction * 1000.0, 0, 1000);
        _suppressSeek = false;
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
        var isLevel = session is not null && ClassicLevelPreviewSource.CanPreview(session, node);
        if (AssetLevel2DSource.ThreeDimensionalOnlyNote(node, isLevel) is { } mapsNote)
        {
            // ShowLevel2D has just put up the idle prompt, which asks for a map file while one is selected; a level
            // that exists only in 3D says where it is shown instead.
            MapViewerPlaceholder.Text = mapsNote;
        }

        if (session is null || (!isLevel && !ClassicMeshPreviewSource.CanPreview(session, node)))
        {
            HideMesh();
            ShowNoPreview(node);
            return;
        }

        SetPreviewStatus(isLevel ? $"Assembling {node.Name}..." : $"Loading {node.Name}...");
        _ = RunPreviewAsync(_meshLoad,
            token => isLevel
                ? ClassicLevelPreviewSource.TryLoad(session, node, token)
                : ClassicMeshPreviewSource.TryLoad(session, node, token),
            scene =>
            {
                if (scene is null)
                {
                    // Retire the previous scene first: the viewer stays visible otherwise, so a level that
                    // resolved nothing left the last one on screen beside this node's failure message.
                    HideMesh();
                    ShowNoPreview(node);
                    SetPreviewStatus(isLevel
                        ? $"{node.Name} - resolved no geometry against the meshes beside it"
                        : $"{node.Name} - could not be read as a mesh");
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
                viewer.SetScene(scene);

                // A source note states an approximation the assembler made (a Redguard placeholder drawn in
                // its keyframe pose, for one); it is shown, never dropped.
                SetPreviewStatus(scene.SourceNotes.Count == 0
                    ? $"{node.Name} - {scene.Nodes.Count:N0} node(s)"
                    : $"{node.Name} - {scene.Nodes.Count:N0} node(s) - {string.Join("; ", scene.SourceNotes)}");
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
        _meshViewer = viewer;
        return viewer;
    }

    /// <summary>Builds one node and its subtree, registering every instance so the type filter can reuse it.</summary>
    private TreeViewNode BuildTreeNode(AssetNode node)
    {
        var treeNode = new TreeViewNode { Content = node };
        _treeNodes[node] = treeNode;
        foreach (var child in node.Children)
        {
            treeNode.Children.Add(BuildTreeNode(child));
        }

        return treeNode;
    }

    /// <summary>Revokes source admission immediately and serializes complete source retirement before another attachment.</summary>
    /// <returns>The captured close attempt; failure retains native prerequisites and blocks later attachment.</returns>
    public ValueTask CloseSourceAsync()
    {
        var generation = ++_sourceGeneration;
        _audioSelectionVersion++;
        _shadowkeySourceClosing = true;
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
            await previous;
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
        await ClearShadowkeySourceAsync();
        // Retain all source fields until Shared's worker has actually stopped reading their bytes.
        // A failed drain remains observable on this loader and must never release its prerequisite lease.
        await RetireGalleryLoaderAsync();
        ClearGallerySource();
        // The listed actors belong to this source's tree; their tile loader drains before the source is released.
        await ReleaseActorBranchAsync();
        var lease = _sourceLease;
        _sourceLease = null;
        _sourceSnapshot = null;
        _selection = null;
        _session = null;
        _videoLoad.Cancel();
        _levelLoad.Cancel();
        _skyLoad.Cancel();
        SkyBackdropImage.Source = null;
        SkyBackdropImage.Visibility = Visibility.Collapsed;
        Level2dMap.SetSource(null);
        Level2dMap.Visibility = Visibility.Collapsed;
        MapViewerPlaceholder.Visibility = Visibility.Visible;
        MapViewerPlaceholder.Text = MapViewerPrompt;
        // The world viewer retires with the source: its loads are cancelled and its files released before another
        // source attaches; Maps falls back to the classic pane until one with a world adapter does.
        await _worldMaps.CloseSourceAsync();
        UpdateMapSurfaces();
        DisposeVideo();
        NativeVideoPreview.Visibility = Visibility.Collapsed;
        _nativeVideoShown = false;
        NativeAudioPanel.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, string.Empty);
        AudioTransportPanel.Visibility = Visibility.Collapsed;
        HideMesh();
        ClearPreview();
        ClearTypeFilterSource();
        AssetTreeView.RootNodes.Clear();
        OpenSelectedArchiveButton.IsEnabled = false;
        RuntimeLocalization.SetRaw(AssetTreeStatusText, TextBlock.TextProperty, "No source opened.");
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
        if (generation == _sourceGeneration) _shadowkeySourceClosing = false;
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
        try { _mediaActivity.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _videoLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _levelLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _skyLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _meshLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { _imageLoad.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        try { DisposeTypeFilter(); }
        catch (Exception failure) { failures.Add(failure); }
        _audioSession.Failed -= AudioSession_Failed;
        _flic.Failed -= FlicPreview_Failed;
        try { if (_exportCancellation is { } cancellation) await cancellation.CancelAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        // This drain is independent of native retirement: a failed native clear still cancels thumbnail work.
        try { await RetireGalleryLoaderAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await ReleaseActorBranchAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await _sourceCloseWork; }
        catch (Exception failure) { failures.Add(failure); }
        try { await DisposeShadowkeyAsync(); }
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
