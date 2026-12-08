using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Workflows;

namespace BethesdaMultitool;

/// <summary>Runs selected extraction and texture conversion independently of browsing source changes.</summary>
public sealed partial class AssetBrowserTab
{
    private CancellationTokenSource? _exportCancellation;
    private readonly RetainedWorkflowOperation _assetExports;
    private Task _assetExportRetirement = Task.CompletedTask;
    private readonly AssetExtractionSettingsPane _extraction;

    /// <summary>
    ///     Creates the owner of the extraction selection and of the sidebar's extraction settings page
    ///     (<see cref="AssetExtractionSettingsPane" />) over this pane's named controls; the constructor calls it once
    ///     the markup is loaded. Each getter reads this pane's field when the page asks, and the page previews a file
    ///     only through <see cref="ShowExtractionPreview" /> and <see cref="ShowBrowsedPreview" />, which start the
    ///     file's 2D load first.
    /// </summary>
    /// <returns>The page's owner.</returns>
    private AssetExtractionSettingsPane CreateExtractionSettingsPane()
    {
        return new AssetExtractionSettingsPane(
            selection: () => _selection,
            exportCancellation: () => _exportCancellation,
            previewNode: () => _previewNode,
            imagePreview: () => _imagePreview,
            flic: () => _flic,
            meshViewer: () => _meshViewer,
            nativeDocument: () => _nativeDocument,
            previewCollapsed: () => _previewCollapsed,
            showExtractionPreview: ShowExtractionPreview,
            showBrowsedPreview: ShowBrowsedPreview)
        {
            ExtractSelectedButton = ExtractSelectedButton,
            StartExtraction = StartExtraction,
            ArchiveSettings = ArchiveSettings,
            RecursiveArchives = RecursiveArchives,
            TextureSettings = TextureSettings,
            BitmapSettings = BitmapSettings,
            AudioSettings = AudioSettings,
            VideoSettings = VideoSettings,
            MeshSettings = MeshSettings,
            PreviewPanel = PreviewPanel,
            AssetSidebarTitle = AssetSidebarTitle,
            PreviewSurfaces = PreviewSurfaces,
            PreviewSurfaceRow = PreviewSurfaceRow,
            ExtractionSettingsRow = ExtractionSettingsRow,
            ExtractionSettings = ExtractionSettings,
            PreviewRailButton = PreviewRailButton,
            ExtractionRailButton = ExtractionRailButton,
            ClipRange = ClipRange,
            ClipStart = ClipStart,
            ClipEnd = ClipEnd,
            ClipTimeline = ClipTimeline,
            ClipStartHandle = ClipStartHandle,
            ClipEndHandle = ClipEndHandle,
            ClipSelectionBand = ClipSelectionBand,
            SaveMips = SaveMips,
            BitmapPalette = BitmapPalette,
            ConvertTextures = ConvertTextures,
            PcMeshes = PcMeshes,
            ConvertMeshes = ConvertMeshes,
            TextureOutput = TextureOutput,
            SaveAtlas = SaveAtlas,
            ConvertBitmaps = ConvertBitmaps,
            BitmapOutput = BitmapOutput,
            BitmapFrames = BitmapFrames,
            ConvertAudio = ConvertAudio,
            AudioOutput = AudioOutput,
            SequenceMidi = SequenceMidi,
            ConvertVideo = ConvertVideo,
            FlicGif = FlicGif,
            MeshOutput = MeshOutput
        };
    }

    /// <summary>Updates feedback and its layout together, including before the text box is realized.</summary>
    /// <param name="message">The current result, progress, or failure; empty text removes the feedback row.</param>
    private void SetAssetExportStatus(string message)
    {
        RuntimeLocalization.SetRaw(AssetExportStatus, TextBlock.TextProperty, message);
        AssetExportStatus.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Retains an export message independently of source and conversion lifetimes.</summary>
    /// <param name="key">The export message resource key.</param>
    /// <param name="arguments">The message's arguments.</param>
    private void SetLocalizedAssetExportStatus(string key, params object?[] arguments)
    {
        RuntimeLocalization.Set(AssetExportStatus, TextBlock.TextProperty, key, arguments);
        AssetExportStatus.Visibility = Visibility.Visible;
    }

    /// <summary>
    ///     Checks every current-source entry without changing the preview focus; while the search box or the type
    ///     filter narrows the gallery, only the files it shows (the owner's choice of December 7, "Only the items the
    ///     search and filters show"). A shown folder is not checked then, since checking it would check every file
    ///     inside it.
    /// </summary>
    private void SelectAllAssets_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentAssetSelection is not { } selection) return;
        var query = AssetGalleryFilter.Query;
        if (_galleryProjection is { } projection && (!string.IsNullOrWhiteSpace(query) || projection.Kinds.IsActive))
        {
            // A search of a listing above AssetGalleryRequest.SynchronousRows commits off the UI thread, so the shown
            // rows can still be the unsearched listing: the box's own text is searched here then, the same search
            // over the same rows. Blank text is no search, as in the gallery.
            IReadOnlyList<AssetNode> rows = string.IsNullOrWhiteSpace(query) ? projection.Items
                : string.Equals(query, projection.Query, StringComparison.Ordinal) ? projection.VisibleItems
                : AssetGalleryProjection.Search(projection.Items, query, projection.Actors, CancellationToken.None);
            var shown = rows
                .Where(node => node.Kind != AssetNodeKind.Folder && projection.Kinds.Admits(node.Kind) &&
                               selection.Checks.ContainsNode(node))
                .Select(node => new AssetCheckChange<AssetNode>(node, true)).ToArray();
            if (shown.Length > 0) selection.Checks.Apply(selection.Checks.Snapshot, shown);
            return;
        }
        selection.SetChecked(selection.Checks.Snapshot, selection.Session.Root, true);
    }

    /// <summary>Clears checked assets while leaving the current preview intact.</summary>
    private void ClearAssetSelection_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentAssetSelection is { } selection) selection.Checks.Clear(selection.Checks.Snapshot);
    }

    /// <summary>Cancels the active export without discarding completed outputs.</summary>
    private void CancelAssetExport_Click(object sender, RoutedEventArgs args) => _exportCancellation?.Cancel();

    /// <summary>Writes the previewed song's .mid with its loop count.</summary>
    private async void ExportMusicMidi_Click(object sender, RoutedEventArgs args) => await ExportSongAsync(false);

    /// <summary>Writes the previewed song's General MIDI render and its receipt with its loop count.</summary>
    private async void ExportMusicWav_Click(object sender, RoutedEventArgs args) => await ExportSongAsync(true);

    /// <summary>
    ///     Exports the previewed Daggerfall song through the CLI's service (<see cref="HmiMusicExport" />): its .mid, or
    ///     its General MIDI render (<c>&lt;stem&gt;.gm.wav</c>, 16-bit PCM, master volume 127) with the receipt
    ///     <c>&lt;stem&gt;.render.json</c>, over the loop count (owner decision D2: 1 is once through, as the game plays
    ///     a looping song before it repeats; a song without a loop point plays to its end). It takes the pane's export
    ///     slot before the folder picker opens, so Cancel export stops a render, no other export runs beside it, and a
    ///     picker failure is reported like any export failure; Replace existing outputs applies. A count above the most
    ///     an export of the song can take (<see cref="HmiMusicExport.MostPasses" />) is refused by name, in the pane's
    ///     words. Progress and the outcome go to the pane's export status, which a new selection does not hide.
    /// </summary>
    /// <param name="wave">The render, else the .mid.</param>
    private async Task ExportSongAsync(bool wave)
    {
        if (_exportCancellation is not null || _musicSong is not { } song) { return; }
        var loop = song.HasLoop ? AssetMusicSource.LoopFromCount(MusicLoopPasses.Value) : HmiLoopExport.Once;
        var overwrite = AssetExportOverwrite.IsChecked == true;
        var snapshot = _sourceSnapshot;
        var node = _previewNode;
        await RunAssetExportAsync(() => MediaInputLease.Own(snapshot?.AcquireLease()), async (_, token) =>
        {
            if (node is null)
                throw new InvalidOperationException("The song's original source identity is unavailable.");
            var inputPath = song.Source.Entry is not null ? node.Source
                : Path.Combine(node.Source, node.VirtualPath.Replace('/', Path.DirectorySeparatorChar)
                    .Replace('\\', Path.DirectorySeparatorChar));
            void ValidateOutput(string path) => HmiMusicExport.RefuseInputReplacement(inputPath, path);
            var output = await PickFolderAsync();
            if (output is null || _disposed)
            {
                return;
            }

            MusicSampleFormat? format = wave ? MusicSampleFormat.Pcm16 : null;
            if (loop.Passes > 1 && song.Device.Class != DaggerfallSongDeviceClass.Fm)
            {
                var most = await Task.Run(() => HmiMusicExport.MostPasses(song.Source.Song, HmiFile.DefaultDevice,
                    HmiPlayer.DefaultMasterVolume, format), token);
                if (loop.Passes > most)
                {
                    if (!_disposed)
                    {
                        SetLocalizedAssetExportStatus("AssetMusic_TooManyPasses", most, song.Name);
                    }

                    return;
                }
            }

            if (wave)
            {
                SetLocalizedAssetExportStatus("AssetMusic_Rendering", song.Name);
                if (song.Device.Class == DaggerfallSongDeviceClass.Fm)
                {
                    var fm = await Task.Run(() =>
                    {
                        var renderer = new FmRenderer(song.FmInstall ?? throw new NotSupportedException(
                            song.FmUnavailableReason ?? "The song's original FM driver data is unavailable."));
                        var fmRequest = new HmiRenderRequest((ushort)HmiDriverImage.FmDeviceId,
                            HmiPlayer.DefaultMasterVolume, loop, MusicSampleFormat.Pcm16);
                        var plan = HmiMusicExport.PlanFm(song.Source.Song, fmRequest, renderer, cancellationToken: token);
                        return HmiMusicExport.WriteFm(song.Source, plan, renderer, output, overwrite, ValidateOutput, token);
                    }, token);
                    if (!_disposed) SetLocalizedAssetExportStatus("AssetMusic_WroteWav", fm.WavePath,
                        Path.GetFileName(fm.ReceiptPath));
                    return;
                }
                var request = new HmiRenderRequest(HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume, loop,
                    MusicSampleFormat.Pcm16);
                var render = await Task.Run(() => HmiMusicExport.WriteGeneralMidi(song.Source, request,
                    ShippedGmRenderer.Get(), output, overwrite, ValidateOutput, token), token);
                if (!_disposed)
                {
                    SetLocalizedAssetExportStatus("AssetMusic_WroteWav", render.WavePath,
                        Path.GetFileName(render.ReceiptPath));
                }
            }
            else
            {
                var device = song.Device.Class == DaggerfallSongDeviceClass.Fm
                    ? (ushort)HmiDriverImage.FmDeviceId : HmiFile.DefaultDevice;
                var midi = await Task.Run(() => HmiMusicExport.WriteMidi(song.Source.Song, device,
                    HmiPlayer.DefaultMasterVolume, loop, output, overwrite, ValidateOutput, token), token);
                if (!_disposed)
                {
                    SetLocalizedAssetExportStatus("AssetMusic_WroteMidi", midi.Path);
                }
            }
        });
    }

    /// <summary>Retains the source and selected identities through picking and conversion.</summary>
    private async Task ExportSelectedAsync()
    {
        if (_exportCancellation is not null || CurrentAssetSelection is not { } selection) return;
        var snapshot = selection.Checks.Snapshot;
        var source = selection.Session;
        var overwrite = AssetExportOverwrite.IsChecked == true;
        var verbose = VerboseExtraction.IsChecked == true;
        var options = _extraction.ReadExtractionOptions();
        await RunAssetExportAsync(() => MediaInputLease.Own(snapshot.AcquireLease()), async (captureFailure, token) =>
        {
            var nodes = selection.CaptureSelected(snapshot).ToArray();
            if (nodes.Length == 0) return;
            var output = await PickFolderAsync();
            if (output is null || _disposed) return;
            ExtractionProgressTable.Items.Clear();
            ExtractionProgressTable.Visibility = Visibility.Visible;
            SetLocalizedAssetExportStatus("AssetExport_Progress", 0, 0, source.SourceLabel);
            var results = new ExtractionProgress();
            var succeeded = 0;
            var failed = 0;
            void Drain()
            {
                if (_disposed || results.IsEmpty) return;
                var written = Strings.Get("AssetExtract_Written");
                // A large archive may complete thousands of small entries between dispatcher ticks.
                for (var batch = 0; batch < 160 && results.TryDequeue(out var result); batch++)
                {
                    if (result.Success) succeeded++; else failed++;
                    ExtractionProgressTable.Items.Add(new ExtractionRow(result.VirtualPath,
                        result.Success ? (verbose ? result.OutputPath : written) : result.Error));
                }
                SetLocalizedAssetExportStatus("AssetExport_Progress", succeeded, failed, source.SourceLabel);
            }
            var timer = DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(150);
            timer.Tick += (_, _) => Drain();
            timer.Start();
            try
            {
                await AssetSelectionExtraction.RunAsync(source, nodes, options, output, overwrite, results, captureFailure, token);
            }
            finally
            {
                timer.Stop();
                while (!_disposed && !results.IsEmpty)
                {
                    Drain();
                    if (!results.IsEmpty) await Task.Delay(1);
                }
            }
        });
    }

    private sealed class ExtractionProgress : System.Collections.Concurrent.ConcurrentQueue<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult value) => Enqueue(value);
    }

    /// <summary>Retains one complete picker, processing and status action under the shared export owner.</summary>
    /// <param name="acquireSource">Captures the admitted original source before the picker can yield.</param>
    /// <param name="action">Application conversion and status policy with its original failure receiver and token.</param>
    /// <returns>Completion after the action drains; failed output prerequisites retain their original source lease.</returns>
    private async Task RunAssetExportAsync(Func<MediaInputLease> acquireSource,
        Func<Action<Exception>, CancellationToken, Task> action)
    {
        if (_disposed || _exportCancellation is not null) { return; }
        using var cancellation = new CancellationTokenSource();
        _exportCancellation = cancellation;
        _extraction.UpdateExtractionSelection();
        CancelAssetExportButton.IsEnabled = true;
        UpdateMusicExportButtons();
        try
        {
            await _assetExports.RunAsync(acquireSource, async () =>
            {
                var captureFailure = _assetExports.CaptureInputFailure();
                try { await action(captureFailure, cancellation.Token); }
                catch (OperationCanceledException error)
                {
                    captureFailure(error);
                    if (!_disposed) { SetLocalizedAssetExportStatus("AssetExport_Canceled"); }
                }
                catch (Exception error)
                {
                    captureFailure(error);
                    if (!_disposed) { SetAssetExportStatus(ShownMessage(error.Message)); }
                }
            });
        }
        catch (Exception error)
        {
            ReportAssetExportFailure(error);
        }
        finally
        {
            _exportCancellation = null;
            if (!_disposed)
            {
                _extraction.UpdateExtractionSelection();
                CancelAssetExportButton.IsEnabled = false;
                UpdateMusicExportButtons();
            }
        }
    }

    /// <summary>Preserves raw failure presentation while retaining diagnostics after the surface closes.</summary>
    /// <param name="failure">The original action, cleanup or source-release error.</param>
    private void ReportAssetExportFailure(Exception failure)
    {
        if (!_disposed) { SetAssetExportStatus(ShownMessage(failure.Message)); }
        else { BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn("[AssetBrowser] Export retirement failed: {0}", failure); }
    }
}

/// <summary>One extraction outcome as displayed and announced in the progress table.</summary>
public sealed record ExtractionRow(string VirtualPath, string? Detail)
{
    public override string ToString() => RowAccessibleName.Columns(VirtualPath, Detail);
}
