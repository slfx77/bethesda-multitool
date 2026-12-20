using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.WorldData;
using Microsoft.UI.Xaml;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

public sealed partial class WorldMapControl
{
    private BrowserSnapshot? _bakedMapSource;
    private GameFileEntry? _bakedMapEntry;
    private CancellationTokenSource? _bakedMapLoad;
    private WorldMapBakedImages? _bakedImages;

    private WorldMapBakedImages? ActiveBakedMap => SettingsPanel.BakedMapToggle.IsChecked == true ? _bakedImages : null;

    private void SetBakedMapSource(BrowserSnapshot? snapshot)
    {
        ResetBakedMapSource();
        if (_data?.Game != BethesdaGame.Morrowind || snapshot?.Source is not BethesdaBrowseSource source ||
            snapshot.CancellationToken.IsCancellationRequested) return;

        var files = source.Session.FileSystem;
        _bakedMapEntry = files.TryStat(MorrowindXboxMapFile.FileName)
                         ?? files.TryStat("Data Files\\" + MorrowindXboxMapFile.FileName);
        if (_bakedMapEntry is null) return;

        _bakedMapSource = snapshot;
        SettingsPanel.BakedMapToggle.Visibility = Visibility.Visible;
    }

    private async void BakedMapToggle_Click(object sender, RoutedEventArgs args)
    {
        MapCanvas.Invalidate();
        if (SettingsPanel.BakedMapToggle.IsChecked == true) await LoadBakedMapAsync();
    }

    private async Task LoadBakedMapAsync()
    {
        if (_bakedMapLoad is not null || _bakedImages is not null || _bakedMapEntry is not { } entry ||
            _bakedMapSource is not { Source: BethesdaBrowseSource source } snapshot ||
            snapshot.CancellationToken.IsCancellationRequested) return;

        using var request = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken);
        _bakedMapLoad = request;
        try
        {
            await using var lease = snapshot.AcquireLease();
            var map = await Task.Run(() =>
            {
                request.Token.ThrowIfCancellationRequested();
                var read = source.Session.FileSystem.TryReadAllBytesBounded(entry.Path, MorrowindXboxMapFile.MaximumSourceBytes);
                if (read is null || !string.Equals(read.Entry.Source, entry.Source, StringComparison.Ordinal) ||
                    !VfsPath.Comparer.Equals(read.Entry.Path, entry.Path))
                    throw new IOException("The selected source no longer supplies its baked map.");

                request.Token.ThrowIfCancellationRequested();
                return new MorrowindXboxBakedMap(MorrowindXboxMapFile.Parse(read.Data, entry.Path));
            }, request.Token);
            if (!ReferenceEquals(_bakedMapLoad, request) || request.IsCancellationRequested) return;
            _bakedImages = new WorldMapBakedImages(map);
            MapCanvas.Invalidate();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception failure) when (failure is IOException or InvalidDataException or InvalidOperationException or NotSupportedException)
        {
            if (!ReferenceEquals(_bakedMapLoad, request) || request.IsCancellationRequested) return;
            SettingsPanel.BakedMapToggle.IsChecked = false;
            Logger.Instance.Warn("Could not load the Morrowind Xbox baked map: {0}", failure.Message);
            MapCanvas.Invalidate();
        }
        finally
        {
            if (ReferenceEquals(_bakedMapLoad, request)) _bakedMapLoad = null;
        }
    }

    private void ResetBakedMapSource()
    {
        var load = _bakedMapLoad;
        _bakedMapLoad = null;
        load?.Cancel();
        _bakedImages?.Dispose();
        _bakedImages = null;
        _bakedMapSource = null;
        _bakedMapEntry = null;
        SettingsPanel.BakedMapToggle.IsChecked = false;
        SettingsPanel.BakedMapToggle.Visibility = Visibility.Collapsed;
    }
}
