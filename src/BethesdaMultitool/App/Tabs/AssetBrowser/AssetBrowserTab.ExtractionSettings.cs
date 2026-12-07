using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

public sealed partial class AssetBrowserTab
{
    private readonly HashSet<AssetNode> _checkedAssets = [];
    private readonly int[] _categoryCounts = new int[Enum.GetValues<ExtractionCategory>().Length];
    private bool _extractionOpen;
    private bool _changingRange;
    private AssetNode? _clipNode;
    private AssetNode? _browsedAsset;
    private AssetNode? _rangeNode;
    private AssetNode? _settingsImage;
    private IReadOnlyList<string>? _exportPaletteChoices;
    private bool? _titleIsExtraction;

    private void ExtractionChecksChanged(object? sender, AssetChecksChangedEventArgs<AssetNode> args)
    {
        if (!ReferenceEquals(sender, _selection)) return;
        foreach (var change in args.Changes)
        {
            if (!change.Node.IsExtractable) continue;
            var category = (int)AssetExtractionOptions.Category(change.Node);
            if (change.IsChecked == true && _checkedAssets.Add(change.Node)) _categoryCounts[category]++;
            else if (change.IsChecked != true && _checkedAssets.Remove(change.Node)) _categoryCounts[category]--;
        }
        UpdateExtractionSelection();
    }

    private void UpdateExtractionSelection()
    {
        if (_checkedAssets.Count == 0) Array.Clear(_categoryCounts);
        ExtractSelectedButton.IsEnabled = StartExtraction.IsEnabled = _checkedAssets.Count > 0 && _exportCancellation is null;
        var archives = _categoryCounts[(int)ExtractionCategory.Archive] > 0;
        ArchiveSettings.Visibility = archives ? Visibility.Visible : Visibility.Collapsed;
        var includeMembers = archives && RecursiveArchives.IsChecked == true;
        TextureSettings.Visibility = Has(ExtractionCategory.Texture);
        BitmapSettings.Visibility = Has(ExtractionCategory.Bitmap);
        AudioSettings.Visibility = Has(ExtractionCategory.Audio);
        VideoSettings.Visibility = Has(ExtractionCategory.Video);
        MeshSettings.Visibility = Has(ExtractionCategory.Mesh);
        var single = _checkedAssets.Count == 1 ? _checkedAssets.First() : null;
        _clipNode = single?.Kind == AssetNodeKind.Video ? single : null;
        _settingsImage = single is not null && AssetExtractionOptions.Category(single) is ExtractionCategory.Bitmap or ExtractionCategory.Texture
            ? single : null;
        var required = _clipNode ?? _settingsImage;
        if (_extractionOpen && !PreviewPanel.IsCollapsed && required is not null && !ReferenceEquals(_previewNode, required))
        {
            ShowLevel2D(required);
            ShowPreview(required, forExtraction: true);
        }
        UpdateExportImageOptions();
        UpdateExtractionPanels();
        Visibility Has(ExtractionCategory category) => includeMembers || _categoryCounts[(int)category] > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateExtractionPanels()
    {
        if (_titleIsExtraction != _extractionOpen)
        {
            _titleIsExtraction = _extractionOpen;
            RuntimeLocalization.Set(AssetSidebarTitle, TextBlock.TextProperty, _extractionOpen ? "AssetExtract_Settings" : "Assets_PreviewPanel");
        }
        var showMovie = _extractionOpen && _clipNode is not null && ReferenceEquals(_clipNode, _previewNode);
        var showPreview = !_extractionOpen || showMovie;
        PreviewSurfaces.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewSurfaceRow.Height = showPreview ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ExtractionSettingsRow.Height = _extractionOpen ? new GridLength(1.15, GridUnitType.Star) : new GridLength(0);
        ExtractionSettings.Visibility = _extractionOpen ? Visibility.Visible : Visibility.Collapsed;
        PreviewRailButton.IsChecked = !PreviewPanel.IsCollapsed && !_extractionOpen;
        ExtractionRailButton.IsChecked = !PreviewPanel.IsCollapsed && _extractionOpen;
        _meshViewer?.SetPresentationActive(!_previewCollapsed && !_extractionOpen);
        _nativeDocument?.SetCollapsed(_previewCollapsed || _extractionOpen);
        if (!showMovie || _flic?.CurrentDuration is not { TotalSeconds: > 0 } duration)
        {
            ClipRange.Visibility = Visibility.Collapsed;
            if (_rangeNode != _clipNode) _rangeNode = null;
            return;
        }
        if (_rangeNode != _clipNode || ClipEnd.Maximum != duration.TotalSeconds)
        {
            _changingRange = true;
            ClipStart.Maximum = ClipEnd.Maximum = duration.TotalSeconds;
            ClipStart.Value = 0;
            ClipEnd.Value = duration.TotalSeconds;
            _rangeNode = _clipNode;
            _changingRange = false;
        }
        ClipRange.Visibility = Visibility.Visible;
        PositionClipHandles();
    }

    private void ClipTimeline_SizeChanged(object sender, SizeChangedEventArgs args) => PositionClipHandles();

    private void PositionClipHandles()
    {
        if (ClipTimeline is null || _rangeNode is null || ClipEnd.Maximum <= 0) return;
        var width = ClipTimeline.ActualWidth;
        var left = width * ClipStart.Value / ClipEnd.Maximum;
        var right = width * ClipEnd.Value / ClipEnd.Maximum;
        Canvas.SetLeft(ClipStartHandle, left - ClipStartHandle.Width / 2);
        Canvas.SetLeft(ClipEndHandle, right - ClipEndHandle.Width / 2);
        Canvas.SetLeft(ClipSelectionBand, left);
        ClipSelectionBand.Width = Math.Max(0, right - left);
    }

    private void ClipHandle_DragDelta(object sender, DragDeltaEventArgs args)
    {
        if (_rangeNode is null || ClipTimeline.ActualWidth <= 0) return;
        var delta = args.HorizontalChange * ClipEnd.Maximum / ClipTimeline.ActualWidth;
        if (ReferenceEquals(sender, ClipStartHandle)) ClipStart.Value = Math.Clamp(ClipStart.Value + delta, 0, ClipEnd.Value);
        else ClipEnd.Value = Math.Clamp(ClipEnd.Value + delta, ClipStart.Value, ClipEnd.Maximum);
    }

    private void ClipStart_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args) => ChangeClipBoundary(sender, args, true);
    private void ClipEnd_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args) => ChangeClipBoundary(sender, args, false);

    private void ChangeClipBoundary(NumberBox sender, NumberBoxValueChangedEventArgs args, bool start)
    {
        if (_changingRange || _rangeNode is null) return;
        var value = double.IsFinite(args.NewValue) ? args.NewValue : (start ? 0 : ClipEnd.Maximum);
        var boundary = start ? Math.Clamp(value, 0, ClipEnd.Value) : Math.Clamp(value, ClipStart.Value, ClipEnd.Maximum);
        _changingRange = true;
        try { sender.Value = boundary; } finally { _changingRange = false; }
        PositionClipHandles();
        _flic.Seek(TimeSpan.FromSeconds(boundary));
    }

    private void RecursiveArchives_Changed(object sender, RoutedEventArgs args)
    {
        if (MeshSettings is not null) UpdateExtractionSelection();
    }

    private void ImageConversion_Changed(object sender, RoutedEventArgs args) => UpdateExportImageOptions();

    private void UpdateExportImageOptions()
    {
        if (SaveMips is null || BitmapPalette is null) return;
        var image = _settingsImage is not null && ReferenceEquals(_settingsImage, _previewNode) ? _imagePreview : null;
        SaveMips.IsEnabled = ConvertTextures.IsChecked == true && (image is null || image.IsMipChain);
        var choices = image?.PaletteChoices;
        if (ReferenceEquals(choices, _exportPaletteChoices)) return;
        _exportPaletteChoices = choices;
        var previous = (BitmapPalette.SelectedItem as ComboBoxItem)?.Tag as string;
        while (BitmapPalette.Items.Count > 2) BitmapPalette.Items.RemoveAt(BitmapPalette.Items.Count - 1);
        if (choices is not null)
            foreach (var palette in choices)
            {
                var item = new ComboBoxItem { Content = palette, Tag = palette };
                BitmapPalette.Items.Add(item);
                if (palette == previous) BitmapPalette.SelectedItem = item;
            }
        if (BitmapPalette.SelectedIndex < 0) BitmapPalette.SelectedIndex = 0;
    }

    private void SetExtractionPage(bool extraction, bool toggle)
    {
        var collapse = toggle && _extractionOpen == extraction && !PreviewPanel.IsCollapsed;
        _extractionOpen = extraction;
        PreviewPanel.SetCollapsed(collapse);
        if (!extraction && !collapse && _browsedAsset is { } browsed && !ReferenceEquals(_previewNode, browsed))
        {
            ShowLevel2D(browsed);
            ShowPreview(browsed);
        }
        UpdateExtractionSelection();
    }

    private void ExtractionRail_Click(object sender, RoutedEventArgs args) => SetExtractionPage(true, true);
    private void PreviewRail_Click(object sender, RoutedEventArgs args) => SetExtractionPage(false, true);
    private void ExtractSelected_Click(object sender, RoutedEventArgs args) => SetExtractionPage(true, false);
    private async void StartExtraction_Click(object sender, RoutedEventArgs args) => await ExportSelectedAsync();

    private void MeshConversion_Changed(object sender, RoutedEventArgs args)
    {
        if (PcMeshes is not null) PcMeshes.IsEnabled = ConvertMeshes.IsChecked != true;
    }

    private AssetExtractionOptions ReadExtractionOptions() => new(
        ConvertTextures.IsChecked == true ? TextureOutput.SelectedIndex == 1 ? "png" : "dds" : null,
        SaveAtlas.IsChecked == true, SaveMips.IsChecked == true,
        ConvertBitmaps.IsChecked == true ? BitmapOutput.SelectedIndex == 1 ? "dds" : "png" : null,
        BitmapFrames.SelectedIndex == 1, BitmapPalette.SelectedIndex == 1,
        ConvertAudio.IsChecked == true ? AudioOutput.SelectedIndex switch { 1 => "mp3", 2 => "flac", _ => "wav" } : null,
        SequenceMidi.IsChecked == true, ConvertVideo.IsChecked == true, FlicGif.IsChecked == true,
        ConvertMeshes.IsChecked == true ? MeshOutput.SelectedIndex == 1 ? "blend" : "glb" : null,
        PcMeshes.IsChecked == true, _clipNode?.VirtualPath,
        _rangeNode == _clipNode && _rangeNode is not null ? ClipStart.Value : 0,
        _rangeNode == _clipNode && _rangeNode is not null && ClipEnd.Value < ClipEnd.Maximum ? ClipEnd.Value : null)
        {
            Palette = (BitmapPalette.SelectedItem as ComboBoxItem)?.Tag as string,
            RecursiveArchives = RecursiveArchives.IsChecked == true
        };
}
