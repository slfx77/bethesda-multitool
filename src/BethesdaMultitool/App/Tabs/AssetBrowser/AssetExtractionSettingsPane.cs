using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>
///     Owns the Assets pane's extraction selection and the extraction settings page of its sidebar: the checked assets
///     and their categories, whether the sidebar shows the page or the preview, the settings groups shown for what is
///     checked, the clip range of a single checked movie, the palette choices of a single checked image, and the
///     options an extraction reads.
/// </summary>
/// <remarks>
///     <para>
///         A collaborator of <see cref="AssetBrowserTab" />, which creates it once its markup is loaded, forwards the
///         page's XAML handlers to it and asks it for the page's state. It is handed the pane's named controls it reads
///         and writes, under their XAML names, and getters that read the pane's own state at the time it asks.
///     </para>
///     <para>
///         It cannot preview a file by itself. The pane gives it two operations, one for the checked clip or image and
///         one for the browsed asset, and each starts the file's 2D load before its preview. Use on the UI thread.
///     </para>
/// </remarks>
internal sealed class AssetExtractionSettingsPane
{
    private readonly HashSet<AssetNode> _checkedAssets = [];
    private long _checkedBytes;
    private readonly int[] _categoryCounts = new int[Enum.GetValues<ExtractionCategory>().Length];
    private bool _extractionOpen;
    private bool _changingRange;
    private AssetNode? _clipNode;
    private AssetNode? _browsedAsset;
    private AssetNode? _rangeNode;
    private AssetNode? _settingsImage;
    private IReadOnlyList<string>? _exportPaletteChoices;
    private bool? _titleIsExtraction;

    private readonly Func<AssetTreeSelection?> _selection;
    private readonly Func<CancellationTokenSource?> _exportCancellation;
    private readonly Func<AssetNode?> _previewNode;
    private readonly Func<AssetImagePreview?> _imagePreview;
    private readonly Func<AssetFlicPreview> _flic;
    private readonly Func<BethesdaSceneViewerControl?> _meshViewer;
    private readonly Func<AssetNativeDocumentPreview?> _nativeDocument;
    private readonly Func<bool> _previewCollapsed;
    private readonly Action<AssetNode> _showExtractionPreview;
    private readonly Action<AssetNode> _showBrowsedPreview;

    /// <summary>Connects the page to the pane's state and its two preview operations; reads no control yet.</summary>
    /// <param name="selection">The pane's current-source selection owner, or null while none is attached.</param>
    /// <param name="exportCancellation">The pane's running export, or null while none runs.</param>
    /// <param name="previewNode">The node the preview shows, or null.</param>
    /// <param name="imagePreview">The previewed node's decoded picture, or null.</param>
    /// <param name="flic">The pane's movie preview, read when the page asks; the pane makes it after the page.</param>
    /// <param name="meshViewer">The pane's 3D viewer, or null until a model realizes it.</param>
    /// <param name="nativeDocument">The pane's native document preview, or null until it is configured.</param>
    /// <param name="previewCollapsed">Whether the preview panel is collapsed, as the pane last recorded it.</param>
    /// <param name="showExtractionPreview">Starts the checked clip's or image's 2D load, then previews it.</param>
    /// <param name="showBrowsedPreview">Starts the browsed asset's 2D load, then previews it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetExtractionSettingsPane(Func<AssetTreeSelection?> selection,
        Func<CancellationTokenSource?> exportCancellation, Func<AssetNode?> previewNode,
        Func<AssetImagePreview?> imagePreview, Func<AssetFlicPreview> flic,
        Func<BethesdaSceneViewerControl?> meshViewer, Func<AssetNativeDocumentPreview?> nativeDocument,
        Func<bool> previewCollapsed, Action<AssetNode> showExtractionPreview, Action<AssetNode> showBrowsedPreview)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(exportCancellation);
        ArgumentNullException.ThrowIfNull(previewNode);
        ArgumentNullException.ThrowIfNull(imagePreview);
        ArgumentNullException.ThrowIfNull(flic);
        ArgumentNullException.ThrowIfNull(meshViewer);
        ArgumentNullException.ThrowIfNull(nativeDocument);
        ArgumentNullException.ThrowIfNull(previewCollapsed);
        ArgumentNullException.ThrowIfNull(showExtractionPreview);
        ArgumentNullException.ThrowIfNull(showBrowsedPreview);
        _selection = selection;
        _exportCancellation = exportCancellation;
        _previewNode = previewNode;
        _imagePreview = imagePreview;
        _flic = flic;
        _meshViewer = meshViewer;
        _nativeDocument = nativeDocument;
        _previewCollapsed = previewCollapsed;
        _showExtractionPreview = showExtractionPreview;
        _showBrowsedPreview = showBrowsedPreview;
    }

    /// <summary>Whether the sidebar shows the extraction settings page, else the preview.</summary>
    internal bool IsOpen => _extractionOpen;

    /// <summary>The single checked movie whose clip range the page edits, or null.</summary>
    internal AssetNode? ClipNode => _clipNode;

    /// <summary>The single checked bitmap or texture whose decoded picture sets the image options, or null.</summary>
    internal AssetNode? SettingsImage => _settingsImage;

    /// <summary>The asset last previewed for browsing, which the preview page returns to; null without one.</summary>
    internal AssetNode? BrowsedAsset
    {
        get => _browsedAsset;
        set => _browsedAsset = value;
    }

    /// <summary>
    ///     Forgets every checked asset when the source closes; <see cref="UpdateExtractionSelection" /> then clears the
    ///     category counts.
    /// </summary>
    internal void ClearCheckedAssets()
    {
        _checkedAssets.Clear();
        _checkedBytes = 0;
    }

    /// <summary>How many files are checked for extraction (the page's status line says it).</summary>
    internal int CheckedCount => _checkedAssets.Count;

    /// <summary>The checked files' sizes added up, as the source reports them.</summary>
    internal long CheckedBytes => _checkedBytes;

    // The pane's named controls this page reads and writes, each under its name in AssetBrowserTab.xaml and required
    // at creation.
    internal required Button ExtractSelectedButton { get; init; }
    internal required Button StartExtraction { get; init; }
    internal required Expander ArchiveSettings { get; init; }
    internal required CheckBox RecursiveArchives { get; init; }
    internal required Expander TextureSettings { get; init; }
    internal required Expander BitmapSettings { get; init; }
    internal required Expander AudioSettings { get; init; }
    internal required Expander VideoSettings { get; init; }
    internal required Expander MeshSettings { get; init; }
    internal required Slfx77.Multitool.WinUI.Layout.CollapsiblePanel PreviewPanel { get; init; }
    internal required TextBlock AssetSidebarTitle { get; init; }
    internal required Grid PreviewSurfaces { get; init; }
    internal required RowDefinition PreviewSurfaceRow { get; init; }
    internal required RowDefinition ExtractionSettingsRow { get; init; }
    internal required Grid ExtractionSettings { get; init; }
    internal required ToggleButton PreviewRailButton { get; init; }
    internal required ToggleButton ExtractionRailButton { get; init; }
    internal required StackPanel ClipRange { get; init; }
    internal required NumberBox ClipStart { get; init; }
    internal required NumberBox ClipEnd { get; init; }
    internal required Grid ClipTimeline { get; init; }
    internal required Thumb ClipStartHandle { get; init; }
    internal required Thumb ClipEndHandle { get; init; }
    internal required Border ClipSelectionBand { get; init; }
    internal required CheckBox SaveMips { get; init; }
    internal required ComboBox BitmapPalette { get; init; }
    internal required CheckBox ConvertTextures { get; init; }
    internal required CheckBox PcMeshes { get; init; }
    internal required CheckBox ConvertMeshes { get; init; }
    internal required ComboBox TextureOutput { get; init; }
    internal required CheckBox SaveAtlas { get; init; }
    internal required CheckBox ConvertBitmaps { get; init; }
    internal required ComboBox BitmapOutput { get; init; }
    internal required ComboBox BitmapFrames { get; init; }
    internal required CheckBox ConvertAudio { get; init; }
    internal required ComboBox AudioOutput { get; init; }
    internal required CheckBox SequenceMidi { get; init; }
    internal required CheckBox ConvertVideo { get; init; }
    internal required CheckBox FlicGif { get; init; }
    internal required ComboBox MeshOutput { get; init; }
    internal required CheckBox ExtractIntoOneFolder { get; init; }

    internal void ExtractionChecksChanged(object? sender, AssetChecksChangedEventArgs<AssetNode> args)
    {
        if (!ReferenceEquals(sender, _selection())) return;
        foreach (var change in args.Changes)
        {
            if (!change.Node.IsExtractable) continue;
            var category = (int)AssetExtractionOptions.Category(change.Node);
            if (change.IsChecked == true && _checkedAssets.Add(change.Node))
            {
                _categoryCounts[category]++;
                _checkedBytes += Math.Max(0, change.Node.Size);
            }
            else if (change.IsChecked != true && _checkedAssets.Remove(change.Node))
            {
                _categoryCounts[category]--;
                _checkedBytes -= Math.Max(0, change.Node.Size);
            }
        }
        UpdateExtractionSelection();
    }

    internal void UpdateExtractionSelection()
    {
        if (_checkedAssets.Count == 0) Array.Clear(_categoryCounts);
        ExtractSelectedButton.IsEnabled = StartExtraction.IsEnabled = _checkedAssets.Count > 0 && _exportCancellation() is null;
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
        if (_extractionOpen && !PreviewPanel.IsCollapsed && required is not null && !ReferenceEquals(_previewNode(), required))
        {
            _showExtractionPreview(required);
        }
        UpdateExportImageOptions();
        UpdateExtractionPanels();
        Visibility Has(ExtractionCategory category) => includeMembers || _categoryCounts[(int)category] > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void UpdateExtractionPanels()
    {
        if (_titleIsExtraction != _extractionOpen)
        {
            _titleIsExtraction = _extractionOpen;
            RuntimeLocalization.Set(AssetSidebarTitle, TextBlock.TextProperty, _extractionOpen ? "AssetExtract_Settings" : "Assets_PreviewPanel");
        }
        var showMovie = _extractionOpen && _clipNode is not null && ReferenceEquals(_clipNode, _previewNode());
        var showPreview = !_extractionOpen || showMovie;
        PreviewSurfaces.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewSurfaceRow.Height = showPreview ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ExtractionSettingsRow.Height = _extractionOpen ? new GridLength(1.15, GridUnitType.Star) : new GridLength(0);
        ExtractionSettings.Visibility = _extractionOpen ? Visibility.Visible : Visibility.Collapsed;
        PreviewRailButton.IsChecked = !PreviewPanel.IsCollapsed && !_extractionOpen;
        ExtractionRailButton.IsChecked = !PreviewPanel.IsCollapsed && _extractionOpen;
        _meshViewer()?.SetPresentationActive(!_previewCollapsed() && !_extractionOpen);
        _nativeDocument()?.SetCollapsed(_previewCollapsed() || _extractionOpen);
        if (!showMovie || _flic()?.CurrentDuration is not { TotalSeconds: > 0 } duration)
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

    internal void PositionClipHandles()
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

    internal void ClipHandle_DragDelta(object sender, DragDeltaEventArgs args)
    {
        if (_rangeNode is null || ClipTimeline.ActualWidth <= 0) return;
        var delta = args.HorizontalChange * ClipEnd.Maximum / ClipTimeline.ActualWidth;
        if (ReferenceEquals(sender, ClipStartHandle)) ClipStart.Value = Math.Clamp(ClipStart.Value + delta, 0, ClipEnd.Value);
        else ClipEnd.Value = Math.Clamp(ClipEnd.Value + delta, ClipStart.Value, ClipEnd.Maximum);
    }

    internal void ChangeClipBoundary(NumberBox sender, NumberBoxValueChangedEventArgs args, bool start)
    {
        if (_changingRange || _rangeNode is null) return;
        var value = double.IsFinite(args.NewValue) ? args.NewValue : (start ? 0 : ClipEnd.Maximum);
        var boundary = start ? Math.Clamp(value, 0, ClipEnd.Value) : Math.Clamp(value, ClipStart.Value, ClipEnd.Maximum);
        _changingRange = true;
        try { sender.Value = boundary; } finally { _changingRange = false; }
        PositionClipHandles();
        _flic().Seek(TimeSpan.FromSeconds(boundary));
    }

    internal void RecursiveArchives_Changed(object sender, RoutedEventArgs args)
    {
        if (MeshSettings is not null) UpdateExtractionSelection();
    }

    internal void UpdateExportImageOptions()
    {
        if (SaveMips is null || BitmapPalette is null) return;
        var image = _settingsImage is not null && ReferenceEquals(_settingsImage, _previewNode()) ? _imagePreview() : null;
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

    internal void SetExtractionPage(bool extraction, bool toggle)
    {
        var collapse = toggle && _extractionOpen == extraction && !PreviewPanel.IsCollapsed;
        _extractionOpen = extraction;
        PreviewPanel.SetCollapsed(collapse);
        if (!extraction && !collapse && _browsedAsset is { } browsed && !ReferenceEquals(_previewNode(), browsed))
        {
            _showBrowsedPreview(browsed);
        }
        UpdateExtractionSelection();
    }

    internal void MeshConversion_Changed(object sender, RoutedEventArgs args)
    {
        if (PcMeshes is not null) PcMeshes.IsEnabled = ConvertMeshes.IsChecked != true;
    }

    /// <summary>
    ///     Turns on the conversion Select console files needs (<see cref="AssetConsoleChecks" />). For console models,
    ///     Convert meshes is turned off FIRST: while it is on, PcMeshes is disabled and the extraction writes .glb or
    ///     .blend instead of a PC NIF, and its Unchecked handler (<see cref="MeshConversion_Changed" />) enables PcMeshes
    ///     again; then PcMeshes is ticked. For DDX textures, Convert textures is ticked, with the texture output left as
    ///     chosen (DDS is its first item and its default).
    /// </summary>
    /// <param name="meshes">Whether console models are checked.</param>
    /// <param name="textures">Whether DDX textures are checked.</param>
    /// <returns>Whether Convert meshes was on and was turned off, so the result line can say so.</returns>
    internal bool TurnOnConsoleConversion(bool meshes, bool textures)
    {
        var meshesTurnedOff = false;
        if (meshes)
        {
            meshesTurnedOff = ConvertMeshes.IsChecked == true;
            ConvertMeshes.IsChecked = false;
            PcMeshes.IsChecked = true;
        }

        if (textures)
        {
            ConvertTextures.IsChecked = true;
        }

        return meshesTurnedOff;
    }

    internal AssetExtractionOptions ReadExtractionOptions() => new(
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
            RecursiveArchives = RecursiveArchives.IsChecked == true,
            OneFolder = ExtractIntoOneFolder.IsChecked == true
        };
}
