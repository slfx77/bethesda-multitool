using BethesdaMultitool.Core.AssetBrowse;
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

    /// <summary>Updates feedback and its layout together, including before the text box is realized.</summary>
    /// <param name="message">The current result, progress, or failure; empty text removes the feedback row.</param>
    private void SetAssetExportStatus(string message)
    {
        RuntimeLocalization.SetRaw(AssetExportStatus, TextBox.TextProperty, message);
        AssetExportStatus.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Retains an export message independently of source and conversion lifetimes.</summary>
    /// <param name="key">The export message resource key.</param>
    /// <param name="arguments">The message's arguments.</param>
    private void SetLocalizedAssetExportStatus(string key, params object?[] arguments)
    {
        RuntimeLocalization.Set(AssetExportStatus, TextBox.TextProperty, key, arguments);
        AssetExportStatus.Visibility = Visibility.Visible;
    }

    /// <summary>Checks every current-source entry without changing the preview focus.</summary>
    private void SelectAllAssets_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentAssetSelection is { } selection)
            selection.SetChecked(selection.Checks.Snapshot, selection.Session.Root, true);
    }

    /// <summary>Clears checked assets while leaving the current preview intact.</summary>
    private void ClearAssetSelection_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentAssetSelection is { } selection) selection.Checks.Clear(selection.Checks.Snapshot);
    }

    /// <summary>Starts original-payload extraction for the captured selection.</summary>
    private async void ExtractSelected_Click(object sender, RoutedEventArgs args) => await ExportSelectedAsync(AssetExportMode.Original);

    /// <summary>Starts DDX conversion for the captured checked texture selection.</summary>
    private async void ConvertSelectedDdx_Click(object sender, RoutedEventArgs args) => await ExportSelectedAsync(AssetExportMode.DdxToDds);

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
    private async Task ExportSelectedAsync(AssetExportMode mode)
    {
        if (_exportCancellation is not null || CurrentAssetSelection is not { } selection) { return; }
        var snapshot = selection.Checks.Snapshot;
        var source = selection.Session;
        var overwrite = AssetExportOverwrite.IsChecked == true;
        await RunAssetExportAsync(() => MediaInputLease.Own(snapshot.AcquireLease()), async (captureFailure, token) =>
        {
            var paths = selection.CaptureSelected(snapshot).Select(node => node.VirtualPath)
                .Where(path => mode != AssetExportMode.DdxToDds || path.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (paths.Length == 0)
            {
                SetLocalizedAssetExportStatus("AssetExport_Empty");
                return;
            }
            var filesystem = source.FileSystem;
            var output = await PickFolderAsync();
            if (output is null || _disposed) { return; }
            var succeeded = 0;
            var failed = 0;
            var sourceLabel = source.SourceLabel;
            var errors = new List<string>();
            var progress = new Progress<AssetExportResult>(result =>
            {
                if (_disposed) { return; }
                if (result.Success) { succeeded++; }
                else
                {
                    failed++;
                    if (errors.Count < 50) { errors.Add(ShownMessage(result.VirtualPath + ": " + result.Error)); }
                }
                var completedCount = succeeded;
                var failedCount = failed;
                var errorText = errors.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, errors) : string.Empty;
                RuntimeLocalization.Bind(AssetExportStatus, TextBox.TextProperty,
                    strings => strings.Format("AssetExport_Progress", completedCount, failedCount, sourceLabel) + errorText);
                AssetExportStatus.Visibility = Visibility.Visible;
            });
            await AssetExportService.ExportRetainedAsync(filesystem, paths, output, mode, overwrite, progress,
                expectedProvenance: null, captureFailure: captureFailure, cancellationToken: token);
        });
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
        ExtractSelectedButton.IsEnabled = ConvertSelectedDdxButton.IsEnabled = false;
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
                ExtractSelectedButton.IsEnabled = ConvertSelectedDdxButton.IsEnabled = true;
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
