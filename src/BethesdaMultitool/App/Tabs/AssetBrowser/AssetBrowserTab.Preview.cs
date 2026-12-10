using System.Diagnostics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Routes one selected node to exactly one preview surface and owns the full-size image surface.
///     <para>
///         <see cref="AssetPreviewRouting" /> makes the byte-free decision; the existing Show* methods
///         still run for every selection because each retires its own surface and carries the lifetime
///         rules (window-close gate, native hosts, deferred mesh viewer). Only a
///         <see cref="AssetPreviewSurface.ContentProbe" /> node reaches the mesh and level probes, which
///         read a file head. A plugin's actor (<see cref="AssetPreviewSurface.Actor" />, plan slice A9) is
///         composed by the Actors tab's viewer route into the same deferred 3D viewer. A Shadowkey pack goes to the one
///         native document preview (<see cref="AssetNativeDocumentPreview" />), which reads and declines on its own surface.
///     </para>
///     <para>
///         A file that opens in the Map Viewer is not rendered (<see cref="AssetPreviewSurface.MapCard" />): a card names
///         it with the Open in Map Viewer command (<see cref="AssetMapCommand" />). Outside an installed game the card
///         stands on the classic 2D pane's own load of the file (<see cref="ShowLevel2D" />): provisional until that load
///         finishes, kept when the pane shows the file, and gone when it cannot, so the file keeps its own preview. The
///         target is resolved again when the source's catalog arrives, Explore's Maps route changes or a 2D load
///         finishes; the node is routed again only when the card appears or leaves.
///     </para>
///     <para>
///         The one exception (the owner's decision of 2026-10-28): outside an installed game an Arena .MIF level or .RMD
///         wilderness block keeps its 3D preview (<see cref="AssetPreviewRouting.KeepsArenaLevelPreview" />), with the
///         status row's compact Open in Map Viewer button beside it while it has a target; when the probes build no 3D
///         view for it (a raw city-quarter .RMD, or a level whose 3D assembly yields no scene, its reason on the status
///         line), it shows the card instead (<see cref="AssetPreviewRouting.WhenProbesDecline" />) and is not probed again
///         when its target is resolved again (<see cref="AssetPreviewRouting.AfterReresolve" />).
///     </para>
///     <para>
///         A Daggerfall quest's .QBN or .QRC (<see cref="AssetPreviewSurface.Quest" />) shows the quest page
///         (<see cref="DaggerfallQuestPageHost" />), prepared through Explore's quest preview service; its record links
///         are display-only here, so an Assets page never starts the records analysis.
///     </para>
///     <para>
///         A Fallout .MSG message file (<see cref="AssetPreviewSurface.Messages" />) shows its table with the "Filter
///         lines" box, and a Fallout .INT script (<see cref="AssetPreviewSurface.ScriptListing" />) its statement
///         listing, or with no install around it the sentence that the file does not say its game
///         (AssetBrowserTab.FalloutText.cs).
///     </para>
///     <para>
///         A compiled Papyrus script (<see cref="AssetPreviewSurface.Papyrus" />) shows its source with Open Papyrus view
///         (<see cref="AssetPapyrusPreview" />), and a NIF's published scene the Model details expander under it
///         (<see cref="AssetModelDetailsPanel" />), whose texture sources of the person's choosing reload the preview
///         (<see cref="ReloadModelPreview" />). Any scene the 3D viewer shows has the Save pictures expander under it
///         (<see cref="AssetViewCapture" />): Save view as PNG, and a NIF's sprite pictures in the pane's export slot
///         (<see cref="RunPreviewExportAsync" />).
///     </para>
/// </summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>Transparent source pixels between sprite-sheet cells.</summary>
    private const int ImageSheetGutter = 1;

    // The Papyrus surface, the Model details expander and the Save pictures expander: collaborators the constructor
    // creates over their named controls (CreatePapyrusPreview, CreateModelDetailsPanel, CreateViewCapture).
    private readonly AssetPapyrusPreview _papyrus;
    private readonly AssetModelDetailsPanel _modelDetails;
    private readonly AssetViewCapture _viewCapture;
    private readonly LatestOnlyJob _imageLoad = new();
    private AssetImagePreview? _imagePreview;
    private byte[][]? _imageFramesBgra;
    private SpriteSheetLayout? _imageSheetLayout;
    private int _imageFrameIndex;
    private bool _updatingImageFrame;
    private bool _updatingImagePalette;
    private string? _imagePaletteSource;
    private bool _mirroringTreeSelection;
    private AssetNode? _previewNode;
    private AssetMapTarget? _previewMapTarget;
    private bool _mapCardShown;
    private bool _previewProbesDeclined;
    private readonly Dictionary<int, byte[]> _spriteCanvasFrames = [];
    private DispatcherQueueTimer? _spriteTimer;
    private SpriteSequenceCanvas? _spriteCanvas;
    private int _spriteCanvasSequence = -1;
    private int _spriteSequence = -1;
    private int _spriteStartPosition;
    private long _spriteStarted;
    private bool _updatingImagePlay;

    private long? GetDumpOffset(AssetNode node) =>
        (_session?.FileSystem as DumpAssetFileSystem)?.SourceOffset(node.VirtualPath);

    private void ViewDumpOffset(long offset)
    {
        if (_session?.FileSystem is DumpAssetFileSystem dump)
            DumpOffsetRequested?.Invoke(this, (dump.Label, offset));
    }

    private void ViewPreviewOffset_Click(object sender, RoutedEventArgs args)
    {
        if (_previewNode is { } node && IsCurrentAssetNode(node) && GetDumpOffset(node) is { } offset)
            ViewDumpOffset(offset);
    }

    /// <summary>The single entry point: shows <paramref name="node" /> on its surface and retires every other one.</summary>
    /// <param name="node">The selected current-source node; a folder shows the placeholder.</param>
    /// <param name="forExtraction">Uses the checked item as the trim or palette source while preserving the gallery focus.</param>
    private void ShowPreview(AssetNode node, bool forExtraction = false)
    {
        if (!forExtraction) _extraction.BrowsedAsset = node;
        if (_extraction.IsOpen && !PreviewPanel.IsCollapsed && (_extraction.ClipNode ?? _extraction.SettingsImage) is { } required && node != required)
            return;
        // Retire the previous model and its animation work before the next asynchronous preparation.
        HideMesh();
        _previewNode = node;
        AssetPreviewViewOffset.Visibility = GetDumpOffset(node).HasValue ? Visibility.Visible : Visibility.Collapsed;
        _previewProbesDeclined = false;
        _previewMapTarget = _mapCommand.Resolve(node);
        var surface = AssetPreviewRouting.Select(_sourceSnapshot, node, _nativeDocument is not null, _previewMapTarget);
        AssetPreviewPlaceholder.Visibility = Visibility.Collapsed;
        SetPreviewStatus(string.Empty);
        ShowMapTarget(node, surface);
        if (!SelectNativeDocument(node, surface))
        {
            if (surface == AssetPreviewSurface.ContentProbe) ShowMeshOrLevel(node);
            else if (surface == AssetPreviewSurface.Actor) ShowActor(node);
            else HideMesh();
        }

        ShowAudio(node);
        ShowVideo(node);
        ShowSky(node);
        if (surface == AssetPreviewSurface.Image) ShowImage(node);
        else HideImage();
        ShowQuest(node, surface);
        ShowFalloutText(node, surface);
        if (!_papyrus.Show(_session, node, surface)) ShowNoPreview(node);
        if (surface == AssetPreviewSurface.None) ShowNoPreview(node);
    }

    /// <summary>
    ///     Creates the Papyrus surface's owner (<see cref="AssetPapyrusPreview" />) over this pane's named controls; the
    ///     constructor calls it once the markup is loaded. Its reads go through <see cref="RunPreviewAsync{T}" /> under
    ///     the source's lease, and a result is shown only while its node of the same source is still previewed.
    /// </summary>
    /// <returns>The surface, collapsed.</returns>
    private AssetPapyrusPreview CreatePapyrusPreview()
    {
        return new AssetPapyrusPreview((job, work, apply) => RunPreviewAsync(job, work, apply),
            (node, session) => !_disposed && ReferenceEquals(_previewNode, node) && ReferenceEquals(_session, session))
        {
            PapyrusPanel = PapyrusPanel,
            PapyrusStatusText = PapyrusStatusText,
            PapyrusSourceText = PapyrusSourceText,
            OpenPapyrusButton = OpenPapyrusButton
        };
    }

    /// <summary>
    ///     Creates the Model details expander's owner (<see cref="AssetModelDetailsPanel" />) over this pane's named
    ///     controls; the constructor calls it once the markup is loaded. It reads the source's path and header census
    ///     when it is filled, and its Apply reloads the previewed model (<see cref="ReloadModelPreview" />).
    /// </summary>
    /// <returns>The panel, collapsed, with no texture source of the person's choosing.</returns>
    private AssetModelDetailsPanel CreateModelDetailsPanel()
    {
        return new AssetModelDetailsPanel(() => _session?.SourcePath,
            node => _consoleFormats?.FormatOf(node) ?? AssetConsoleFormat.None, ReloadModelPreview, PickFolderAsync)
        {
            ModelDetails = ModelDetails,
            ModelInfoText = ModelInfoText,
            ModelBlockTypesText = ModelBlockTypesText,
            ModelTextureSourcesText = ModelTextureSourcesText,
            TextureOverrideBox = TextureOverrideBox,
            ModelStatusText = ModelStatusText
        };
    }

    /// <summary>
    ///     Creates the Save pictures expander's owner (<see cref="AssetViewCapture" />) over this pane's named controls;
    ///     the constructor calls it once the markup is loaded. Its sprite pictures take the texture sources Model details
    ///     applied and run in the pane's export slot (<see cref="RunPreviewExportAsync" />); the 3D viewer is attached
    ///     when it is realized (<see cref="RealizeMeshViewer" />).
    /// </summary>
    /// <returns>The expander's owner, collapsed.</returns>
    private AssetViewCapture CreateViewCapture()
    {
        var capture = new AssetViewCapture(() => _session, () => _modelDetails.AppliedOverride, RunPreviewExportAsync,
            () => _disposed)
        {
            RenderPictures = RenderPictures,
            AssetRenderPane = AssetRenderPane,
            SaveViewButton = SaveViewButton,
            AssetPreviewStatusText = AssetPreviewStatusText,
            SpritePictures = SpritePictures,
            SpriteViews = SpriteViews,
            SpriteElevationLabel = SpriteElevationLabel,
            SpriteElevation = SpriteElevation,
            SpriteElevationText = SpriteElevationText,
            SpriteSize = SpriteSize,
            SaveSpritesButton = SaveSpritesButton,
            SpriteStatusText = SpriteStatusText
        };
        capture.ShowLabels();
        return capture;
    }

    /// <summary>
    ///     Model details' Apply or Use automatic textures: loads the previewed NIF again with the texture sources now
    ///     applied. The shown scene stays until the new one is published, or the failure line replaces it.
    /// </summary>
    private void ReloadModelPreview()
    {
        if (_disposed || _sourceClosing || _previewNode is not { } node || !IsCurrentAssetNode(node) ||
            !AssetNifPreviewSource.IsCandidate(node) || node.IsRecoveredRuntimeMesh)
        {
            return;
        }

        ShowMeshOrLevel(node);
    }

    // The Papyrus surface's, Model details' and Save pictures' XAML handlers; their behavior is the collaborators'.
    // The slider can raise its change while InitializeComponent still runs, before Save pictures' owner exists.
    private async void OpenPapyrus_Click(object sender, RoutedEventArgs args) => await _papyrus.OpenAsync();
    private async void TextureArchive_Click(object sender, RoutedEventArgs args) => await _modelDetails.AddArchiveAsync();
    private async void TextureFolder_Click(object sender, RoutedEventArgs args) => await _modelDetails.AddFolderAsync();
    private void TextureApply_Click(object sender, RoutedEventArgs args) => _modelDetails.Apply();
    private void TextureClear_Click(object sender, RoutedEventArgs args) => _modelDetails.UseAutomatic();
    private async void SaveView_Click(object sender, RoutedEventArgs args) => await _viewCapture.SaveViewAsync();
    private async void SaveSprites_Click(object sender, RoutedEventArgs args) => await _viewCapture.SaveSpritesAsync();
    private void SpriteElevation_ValueChanged(object sender,
        Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args) => _viewCapture?.ShowElevation();

    /// <summary>
    ///     The extraction page's preview of the single checked clip or image, as its trim or palette source: the file's
    ///     2D load first (<see cref="ShowLevel2D" />), as at every entry point, then the preview. The page
    ///     (<see cref="AssetExtractionSettingsPane" />) decides whether to ask and has no other way to preview it.
    /// </summary>
    /// <param name="required">The checked clip or image.</param>
    private void ShowExtractionPreview(AssetNode required)
    {
        ShowLevel2D(required);
        ShowPreview(required, forExtraction: true);
    }

    /// <summary>
    ///     The preview page's return to the browsed asset when the sidebar leaves the extraction page: the file's 2D
    ///     load first (<see cref="ShowLevel2D" />), then the preview. Asked by
    ///     <see cref="AssetExtractionSettingsPane" />.
    /// </summary>
    /// <param name="browsed">The asset the pane last previewed for browsing.</param>
    private void ShowBrowsedPreview(AssetNode browsed)
    {
        ShowLevel2D(browsed);
        ShowPreview(browsed);
    }

    /// <summary>
    ///     Shows a Daggerfall quest leaf's page, or hides it for any other node; the page has its own status line.
    /// </summary>
    /// <param name="node">The previewed node.</param>
    /// <param name="surface">Its routed surface.</param>
    private void ShowQuest(AssetNode node, AssetPreviewSurface surface)
    {
        if (_questPreview is not { } host)
        {
            if (surface == AssetPreviewSurface.Quest) ShowNoPreview(node);
            return;
        }

        if (surface != AssetPreviewSurface.Quest || _sourceSnapshot is not { } snapshot)
        {
            host.Hide();
            return;
        }

        host.Show(snapshot, node, QuestLinkPolicy(), 0, DaggerfallQuestPageMode.Quest);
        SetPreviewStatus(string.Empty);
    }

    /// <summary>
    ///     What an Assets quest page opens: places while Maps shows this source's world, and movies; never records.
    /// </summary>
    /// <returns>The policy.</returns>
    private DaggerfallQuestLinkPolicy QuestLinkPolicy() =>
        DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets, CanOpenQuestMaps);

    /// <summary>
    ///     Shows the previewed quest leaf's page again when the node is selected again (an invoked tree item, the way
    ///     back), which raises no selection change: a page whose last run ended on a status (Busy) is prepared again, a
    ///     page in flight or shown is left as it is (<see cref="DaggerfallQuestPagePublication.LeavesAlone" />), and
    ///     any other node's preview is untouched.
    /// </summary>
    /// <param name="node">The node selected again.</param>
    private void ShowQuestAgain(AssetNode node)
    {
        if (ReferenceEquals(node, _previewNode) &&
            AssetPreviewRouting.Select(_sourceSnapshot, node, _nativeDocument is not null, _previewMapTarget) ==
            AssetPreviewSurface.Quest)
        {
            ShowQuest(node, AssetPreviewSurface.Quest);
        }
    }

    /// <summary>
    ///     Decodes every frame of a picture node at full size off the UI thread and shows frame zero.
    ///     <para>
    ///         The worker converts each frame to premultiplied BGRA (thread-agnostic); only the
    ///         dispatcher builds a bitmap, and only for the frame on screen. Frames stay resident for
    ///         the selected node alone; <see cref="AssetImagePreviewSource.MaximumFramePixels" /> caps
    ///         what is decoded at all.
    ///     </para>
    /// </summary>
    /// <param name="node">A node <see cref="AssetThumbnailSource.CanRender" /> admits.</param>
    private void ShowImage(AssetNode node)
    {
        var session = _session;
        if (session is null)
        {
            HideImage();
            return;
        }

        _imageLoad.Cancel();
        _imagePreview = null;
        _imageFramesBgra = null;
        _imageFrameIndex = 0;
        StopSpritePlayback();
        ResetSpriteCanvas();
        ImagePlayToggle.Visibility = Visibility.Collapsed;
        _imagePaletteSource = null;
        ImagePalettePanel.Visibility = Visibility.Collapsed;
        ImageIndexZeroText.Visibility = Visibility.Collapsed;
        ImageFramePanel.Visibility = Visibility.Collapsed;
        ImagePreview.Clear();
        ImagePreview.SetLoading(true);
        ImagePreview.Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_Decoding", node.Name);
        LoadImagePalette(session, node, null);
    }

    /// <summary>Publishes only the latest node/session/palette decode; a failed explicit choice keeps the previous picture.</summary>
    private void LoadImagePalette(AssetBrowseSession session, AssetNode node, string? paletteSource)
    {
        ImagePreview.SetLoading(true);
        _ = RunPreviewAsync(_imageLoad,
            token => DecodeImagePreview(session, node, paletteSource, token),
            decoded =>
            {
                if (_disposed || !ReferenceEquals(_previewNode, node) || !ReferenceEquals(_session, session)) return;
                ImagePreview.SetLoading(false);
                if (decoded.Error is not null || decoded.FramesBgra is null && _imagePreview is not null)
                {
                    SetImagePaletteChoices(_imagePreview);
                    object sourceLabel = paletteSource is null ? new ResourceArgument("AssetPreview_PaletteAutomatic") : paletteSource;
                    if (string.IsNullOrEmpty(decoded.Error))
                        RuntimeLocalization.SetText(ImagePaletteSourceText, "AssetPreview_PaletteUnavailable", sourceLabel);
                    else
                        RuntimeLocalization.SetText(ImagePaletteSourceText, "AssetPreview_PaletteFailed", sourceLabel,
                            ShownMessage(decoded.Error));
                    return;
                }

                _imagePaletteSource = paletteSource;
                PresentImage(node, decoded.Preview, decoded.FramesBgra, _imageFrameIndex);
            });
    }

    /// <summary>Decodes the node and premultiplies every frame on the worker.</summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">The selected picture node.</param>
    /// <param name="paletteSource">The selected Arena screen source, or null for Automatic.</param>
    /// <param name="token">The job's cancellation, checked between frames.</param>
    /// <returns>The decoded preview (null when the node has no picture) and its premultiplied frames.</returns>
    private static (AssetImagePreview? Preview, byte[][]? FramesBgra, string? Error) DecodeImagePreview(
        AssetBrowseSession session, AssetNode node, string? paletteSource, CancellationToken token)
    {
        AssetImagePreview? preview;
        try
        {
            preview = AssetImagePreviewSource.TryLoad(session, node, token, paletteSource);
        }
        catch (Exception exception) when (paletteSource is not null &&
                                          exception is IOException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            return (null, null, exception.Message);
        }

        if (preview is null || preview.Frames.Count == 0)
        {
            return (preview, null, paletteSource is not null ? string.Empty : null);
        }

        var frames = new byte[preview.Frames.Count][];
        for (var i = 0; i < frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            frames[i] = PremultipliedBgra.FromRgba(preview.Frames[i].Rgba);
        }

        return (preview, frames, null);
    }

    /// <summary>Adopts a decoded result on the dispatcher: frames, a decline, or nothing to show.</summary>
    /// <param name="node">The node the result belongs to.</param>
    /// <param name="preview">The decoded preview, or null when the bytes were not a picture.</param>
    /// <param name="frames">The premultiplied frames, or null when nothing was decoded.</param>
    /// <param name="preferredFrame">The latest chosen frame, retained while a palette request was pending.</param>
    private void PresentImage(AssetNode node, AssetImagePreview? preview, byte[][]? frames, int preferredFrame = 0)
    {
        if (preview is null || frames is null || frames.Length == 0)
        {
            HideImage();
            if (preview is { DeclineReasonKey: { } key, Info: { } declined })
            {
                AssetPreviewPlaceholder.Visibility = Visibility.Visible;
                RuntimeLocalization.SetText(AssetPreviewPlaceholder, key, node.Name, declined.Width, declined.Height);
                SetPreviewStatus(string.Empty);
                return;
            }

            if (preview is { Reason: { } reason })
            {
                // A texture the shared decode declines or fails with a stated reason (an Oblivion Xbox 360 texture, an
                // Xbox 360 DDX format DDXConv does not map exactly): the pane says why, as the tile does.
                AssetPreviewPlaceholder.Visibility = Visibility.Visible;
                RuntimeLocalization.Bind(AssetPreviewPlaceholder, TextBlock.TextProperty,
                    catalog => reason.Resolve(catalog));
                SetPreviewStatus(string.Empty);
                return;
            }

            ShowNoPreview(node);
            return;
        }

        _imagePreview = preview;
        _extraction.UpdateExportImageOptions();
        _imageFramesBgra = frames;
        _imageSheetLayout = null;
        StopSpritePlayback();
        ResetSpriteCanvas();
        ImagePlayToggle.Visibility = preview.Animation is null ? Visibility.Collapsed : Visibility.Visible;
        _imageFrameIndex = Math.Clamp(preferredFrame, 0, frames.Length - 1);
        SetImagePaletteChoices(preview);
        _updatingImageFrame = true;
        try
        {
            ImageFrame.Maximum = frames.Length - 1;
            ImageFrame.Value = _imageFrameIndex;
        }
        finally { _updatingImageFrame = false; }
        RuntimeLocalization.SetUid(ImageFrame, preview.IsMipChain ? "AssetPreview_Mip" : "AssetPreview_Frame");
        ImageSheetToggle.Visibility = preview.IsMipChain ? Visibility.Collapsed : Visibility.Visible;
        ImageFramePanel.Visibility = frames.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        // The sheet choice persists across selections: the next multi-frame picture opens the way the last one was left.
        if (!preview.IsMipChain && frames.Length > 1 && ImageSheetToggle.IsChecked == true) ShowImageSheet();
        else ShowImageFrame(_imageFrameIndex);
    }

    /// <summary>Preserves unchanged palette items and restores selection without starting another request.</summary>
    private void SetImagePaletteChoices(AssetImagePreview? preview)
    {
        _updatingImagePalette = true;
        try
        {
            var choices = preview?.PaletteChoices;
            if (!ImagePaletteChoicesMatch(choices))
            {
                // Retain native item containers when a palette decode leaves the catalog unchanged.
                ImagePalette.Items.Clear();
                var automatic = new ComboBoxItem();
                RuntimeLocalization.Set(automatic, ContentControl.ContentProperty, "AssetPreview_PaletteAutomatic");
                ImagePalette.Items.Add(automatic);
                if (choices is not null)
                {
                    foreach (var source in choices)
                        ImagePalette.Items.Add(new ComboBoxItem { Content = source, Tag = source });
                }
            }

            var selected = 0;
            if (choices is not null)
            {
                for (var index = 0; index < choices.Count; index++)
                {
                    if (string.Equals(choices[index], _imagePaletteSource, StringComparison.OrdinalIgnoreCase))
                        selected = index + 1;
                }
            }

            if (ImagePalette.SelectedIndex != selected) ImagePalette.SelectedIndex = selected;
            ImagePalettePanel.Visibility = choices is not null ? Visibility.Visible : Visibility.Collapsed;
            ImagePalette.Visibility = choices is { Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { _updatingImagePalette = false; }
    }

    /// <summary>Checks the ordered source tags so repeated palette results reuse the same ComboBox items.</summary>
    /// <param name="choices">The current preview's palette sources, excluding Automatic.</param>
    /// <returns>Whether the existing items already represent this exact catalog.</returns>
    private bool ImagePaletteChoicesMatch(IReadOnlyList<string>? choices)
    {
        var count = choices?.Count ?? 0;
        if (ImagePalette.Items.Count != count + 1 || ImagePalette.Items[0] is not ComboBoxItem { Tag: null })
            return false;
        for (var index = 0; index < count; index++)
        {
            if (ImagePalette.Items[index + 1] is not ComboBoxItem item ||
                !string.Equals(item.Tag as string, choices![index], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <summary>Changes the palette for this node only; the existing job guard rejects obsolete selections.</summary>
    private void ImagePalette_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingImagePalette || _disposed || _session is not { } session || _previewNode is not { } node ||
            _imagePreview is null || ImagePalette.SelectedItem is not ComboBoxItem item) return;
        var selected = item.Tag as string;
        LoadImagePalette(session, node, selected);
    }

    /// <summary>Names the actual source per frame (including fallback), or all distinct frame sources on a sheet.</summary>
    private void ShowImagePaletteSource(bool sheet = false)
    {
        if (_imagePreview?.PaletteSources is not { Count: > 0 } sources) return;
        var text = sheet && sources.Distinct(StringComparer.Ordinal).Skip(1).Any()
            ? string.Join("; ", sources.Select((source, index) => $"f{index:D2}: {source}"))
            : sources[Math.Min(_imageFrameIndex, sources.Count - 1)];
        if (string.Equals(text, "embedded", StringComparison.Ordinal))
            RuntimeLocalization.SetText(ImagePaletteSourceText, "AssetPreview_PaletteEmbedded");
        else
            RuntimeLocalization.SetText(ImagePaletteSourceText, "AssetPreview_PaletteSource", text);
    }

    /// <summary>
    ///     Shows what index 0 of the shown Daggerfall TEXTURE frame (or sheet) is in the game, under the palette panel,
    ///     or hides the line for any other picture.
    /// </summary>
    /// <param name="key">The line's resource key (<see cref="SpriteIndexZeroText" />), or null to hide it.</param>
    private void ShowImageIndexZero(string? key)
    {
        if (key is null)
        {
            ImageIndexZeroText.Visibility = Visibility.Collapsed;
            return;
        }

        RuntimeLocalization.SetText(ImageIndexZeroText, key);
        ImageIndexZeroText.Visibility = Visibility.Visible;
    }

    /// <summary>Builds the bitmap for one retained frame and describes it in the status line.</summary>
    /// <param name="index">The zero-based frame index within the retained node.</param>
    private void ShowImageFrame(int index)
    {
        if (_imagePreview is not { } preview || _imageFramesBgra is not { } frames || (uint)index >= (uint)frames.Length)
        {
            return;
        }

        _imageSheetLayout = null;
        ImageFrame.IsEnabled = true;
        ImagePlayToggle.IsEnabled = true;
        _imageFrameIndex = index;
        ShowImagePaletteSource();
        string? indexZeroKey = null;
        if (preview.TextureDraws is { } draws && (uint)index < (uint)draws.Count)
        {
            indexZeroKey = SpriteIndexZeroText.Key(draws[index]);
        }

        ShowImageIndexZero(indexZeroKey);
        var frame = preview.Frames[index];
        // A frame of a playable sequence is shown placed on its sequence's canvas, stepping included (owner decision
        // O3), so pausing never jumps; any other frame, or a sequence over the canvas bounds, shows as stored.
        var placed = SpriteCanvasFrame(preview, frames, index);
        if (placed is { } canvas)
        {
            ImagePreview.SetSource(
                AssetBitmapFactory.FromPremultipliedBgra(canvas.Width, canvas.Height, canvas.Pixels));
        }
        else
        {
            ImagePreview.SetSource(
                AssetBitmapFactory.FromPremultipliedBgra(frame.Width, frame.Height, frames[index]));
        }

        ImagePreview.Visibility = Visibility.Visible;
        if (_spriteSequence >= 0 && preview.Animation is { } playing && playing.SequenceOf(index) == _spriteSequence)
        {
            var (sequence, width, height, count) = (_spriteSequence, frame.Width, frame.Height, frames.Length);
            var position = playing.PositionOf(sequence, index);
            RuntimeLocalization.Bind(AssetPreviewStatusText, TextBlock.TextProperty, catalog =>
                SpritePlaybackText.Status(catalog, width, height, index, count, playing, sequence, position));
        }
        else if (_previewNode is { } node && OblivionPspDictionaryImages.IsCandidate(node))
        {
            RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_PspDictionaryRaster",
                frame.Label, frame.Width, frame.Height, index, frames.Length);
        }
        else if (placed is { } stepped && preview.Animation is { } placing)
        {
            // A stepped frame shown on its sequence's canvas says so: the stored size, the canvas's and the placement.
            var (width, height, count, placement) = (frame.Width, frame.Height, frames.Length, placing.Placement);
            RuntimeLocalization.Bind(AssetPreviewStatusText, TextBlock.TextProperty, catalog =>
                SpritePlaybackText.Stepped(catalog, width, height, stepped.Width, stepped.Height, index, count,
                    placement));
        }
        else if (preview.IsMipChain)
        {
            var reason = index == 0 ? preview.ApproximationReason : preview.MipChainReason;
            if (reason is null)
                RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_MipSize", frame.Width, frame.Height, index, frames.Length - 1);
            else
                RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ImageFormatApproximate", frame.Width, frame.Height, reason);
        }
        else if (frames.Length > 1)
        {
            RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ImageFrames", frame.Width, frame.Height,
                index, frames.Length);
        }
        else if (preview.ApproximationReason is { } reason)
        {
            // An Xbox 360 DDX the DDX gate does not pass draws, and the status line says so (the tile's tooltip too).
            RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ImageFormatApproximate", frame.Width,
                frame.Height, reason);
        }
        else
        {
            RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ImageFormat", frame.Width, frame.Height);
        }
    }

    /// <summary>Shows the whole-number frame the user chose, or restores the box to the frame on screen.</summary>
    /// <param name="sender">The frame box.</param>
    /// <param name="args">The committed value.</param>
    private void ImageFrame_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_updatingImageFrame || _disposed || _imageFramesBgra is not { } frames) return;
        var value = args.NewValue;
        if (double.IsNaN(value) || !double.IsInteger(value) || value < 0 || value >= frames.Length)
        {
            _updatingImageFrame = true;
            try { sender.Value = _imageFrameIndex; }
            finally { _updatingImageFrame = false; }
            return;
        }

        var index = (int)value;
        if (index == _imageFrameIndex) return;
        // While playing, a chosen frame of a playable sequence restarts playback in that sequence (a direction, record
        // or image); a frame of no playable sequence stops playback and shows that frame.
        if (_spriteSequence >= 0 && _imagePreview?.Animation?.SequenceOf(index) is not null)
        {
            StartSpritePlayback(index);
            return;
        }

        StopSpritePlayback();
        ShowImageFrame(index);
    }

    /// <summary>
    ///     Shows every retained frame at once in equal cells laid out for the current pane, or keeps the single
    ///     frame and says why when the sheet would exceed <see cref="SpriteSheetLayout.MaximumPixels" />.
    /// </summary>
    /// <remarks>
    ///     A layout equal to the one on screen is not rebuilt, so a resize that keeps the arrangement keeps the
    ///     bitmap and the user's zoom and pan. The frames are already premultiplied BGRA; the composer copies whole
    ///     pixels, so no conversion runs here.
    /// </remarks>
    private void ShowImageSheet()
    {
        if (_imagePreview is not { } preview || _imageFramesBgra is not { } frames || frames.Length < 2) return;
        var (viewportWidth, viewportHeight) = ImageSheetViewport();
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var sizes = preview.Frames.Select(frame => (frame.Width, frame.Height)).ToArray();
        var layout = SpriteSheetLayout.ForViewport(sizes, viewportWidth * scale, viewportHeight * scale,
            ImageSheetGutter);
        // Asking for the sheet stops playback first, so a sheet too large keeps its message on the status line.
        StopSpritePlayback();
        if (layout is null)
        {
            ShowImageFrame(_imageFrameIndex);
            RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_SheetTooLarge", frames.Length);
            return;
        }

        // The sheet shows every frame at once: Play waits for the single-frame view.
        ImagePlayToggle.IsEnabled = false;
        if (layout.Equals(_imageSheetLayout)) return;
        var sheet = SpriteSheetComposer.Compose(layout,
            preview.Frames.Select((frame, index) => (frame.Width, frame.Height, frames[index])).ToArray());
        _imageSheetLayout = layout;
        ShowImagePaletteSource(sheet: true);
        ShowImageIndexZero(SpriteIndexZeroText.SheetKey(preview.TextureDraws));
        ImageFrame.IsEnabled = false;
        ImagePreview.SetSource(AssetBitmapFactory.FromPremultipliedBgra(layout.Width, layout.Height, sheet));
        ImagePreview.Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_Sheet", frames.Length, layout.Columns,
            layout.Rows, layout.CellWidth, layout.CellHeight);
    }

    /// <summary>Switches between one frame at a time and the sprite sheet for the picture on screen.</summary>
    /// <param name="sender">The sprite-sheet toggle.</param>
    /// <param name="args">The checked-state change.</param>
    private void ImageSheetToggle_Changed(object sender, RoutedEventArgs args)
    {
        if (_disposed || _imageFramesBgra is null || _imagePreview?.IsMipChain == true) return;
        if (ImageSheetToggle.IsChecked == true) ShowImageSheet();
        else ShowImageFrame(_imageFrameIndex);
    }

    /// <summary>Plays or stops the current frame's sequence; stopping restores the stepping status line.</summary>
    /// <param name="sender">The Play toggle.</param>
    /// <param name="args">The checked-state change.</param>
    private void ImagePlayToggle_Changed(object sender, RoutedEventArgs args)
    {
        if (_updatingImagePlay || _disposed) return;
        if (ImagePlayToggle.IsChecked == true)
        {
            StartSpritePlayback(_imageFrameIndex);
            return;
        }

        StopSpritePlayback();
        ShowImageFrame(_imageFrameIndex);
    }

    /// <summary>
    ///     Starts at the frame (or the first playable one) and shows frames by elapsed time (SpritePlaybackClock); a
    ///     sequence over the canvas bounds is refused with its reason on the status line.
    /// </summary>
    /// <param name="frameIndex">The frame to start at, zero-based in the decoded order.</param>
    private void StartSpritePlayback(int frameIndex)
    {
        if (_imagePreview is not { Animation: { } animation } preview || _imageFramesBgra is not { } frames)
        {
            StopSpritePlayback();
            return;
        }

        var start = animation.PlayableStart(frameIndex);
        var sequence = animation.SequenceOf(start)!.Value;
        if (SpriteCanvasFrame(preview, frames, start) is null)
        {
            StopSpritePlayback();
            RuntimeLocalization.SetText(AssetPreviewStatusText, SpritePlaybackText.TooLargeKey,
                AssetImagePreviewSource.MaximumFramePixels, SpriteSequenceCanvas.MaximumSequenceBytes);
            return;
        }

        _spriteSequence = sequence;
        _spriteStartPosition = animation.PositionOf(sequence, start);
        _spriteStarted = Stopwatch.GetTimestamp();
        if (_spriteTimer is null)
        {
            _spriteTimer = DispatcherQueue.CreateTimer();
            _spriteTimer.IsRepeating = true;
            _spriteTimer.Tick += SpriteTimer_Tick;
        }

        // The interval has a floor (B-5); the frame shown still follows the elapsed time at the sequence's own rate.
        _spriteTimer.Interval = SpritePlaybackClock.TimerInterval(animation.RateOf(sequence).FrameDuration);
        SetImagePlayChecked(true);
        SetImageFrameBox(start);
        ShowImageFrame(start);
        _spriteTimer.Start();
    }

    /// <summary>
    ///     Shows the frame the elapsed time names; a late tick skips frames, never slows the rate. A tick after the
    ///     control retired stops the timer, detaches it and releases the canvas without touching a control.
    /// </summary>
    /// <param name="sender">The playback timer.</param>
    /// <param name="args">The tick.</param>
    private void SpriteTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        if (_disposed)
        {
            sender.Stop();
            sender.Tick -= SpriteTimer_Tick;
            _spriteTimer = null;
            _spriteSequence = -1;
            ResetSpriteCanvas();
            return;
        }

        if (_spriteSequence < 0 || _imagePreview is not { Animation: { } animation })
        {
            StopSpritePlayback();
            return;
        }

        var sequence = animation.Sequences[_spriteSequence];
        var position = SpritePlaybackClock.PositionAt(_spriteStartPosition, sequence.Frames.Count,
            animation.RateOf(_spriteSequence).FrameDuration, Stopwatch.GetElapsedTime(_spriteStarted));
        var index = sequence.Frames[position];
        if (index == _imageFrameIndex) return;
        // The box is not rewritten while the user is in it: digits being typed would be replaced before Enter.
        if (!ImageFrameHasFocus()) SetImageFrameBox(index);
        ShowImageFrame(index);
    }

    /// <summary>Whether keyboard focus is in the frame box (its text field or one of its parts).</summary>
    /// <returns>True while the user is in the box.</returns>
    private bool ImageFrameHasFocus()
    {
        if (XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is not DependencyObject focused) return false;
        for (var current = focused; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ImageFrame)) return true;
        }

        return false;
    }

    /// <summary>Stops the timer and releases the toggle; the frame on screen stays.</summary>
    private void StopSpritePlayback()
    {
        _spriteTimer?.Stop();
        _spriteSequence = -1;
        SetImagePlayChecked(false);
    }

    /// <summary>Stops playback and releases the sequence canvas: the Assets pane is no longer presented.</summary>
    private void ReleaseSpritePlayback()
    {
        StopSpritePlayback();
        ResetSpriteCanvas();
    }

    /// <summary>Sets the Play toggle without running its handler.</summary>
    /// <param name="value">Whether the toggle shows playing.</param>
    private void SetImagePlayChecked(bool value)
    {
        if (ImagePlayToggle.IsChecked == value) return;
        _updatingImagePlay = true;
        try { ImagePlayToggle.IsChecked = value; }
        finally { _updatingImagePlay = false; }
    }

    /// <summary>Moves the frame box to the frame on screen without running its handler.</summary>
    /// <param name="index">The zero-based frame index.</param>
    private void SetImageFrameBox(int index)
    {
        _updatingImageFrame = true;
        try { ImageFrame.Value = index; }
        finally { _updatingImageFrame = false; }
    }

    /// <summary>Drops the placed frames of the last sequence; the next placed frame builds its canvas again.</summary>
    private void ResetSpriteCanvas()
    {
        _spriteCanvasFrames.Clear();
        _spriteCanvas = null;
        _spriteCanvasSequence = -1;
    }

    /// <summary>The frame placed on its sequence's canvas, or null (no playable sequence, or too large).</summary>
    /// <param name="preview">The picture on screen.</param>
    /// <param name="frames">Its premultiplied frames.</param>
    /// <param name="index">The zero-based frame index.</param>
    /// <returns>The canvas size and the placed frame's premultiplied pixels, or null.</returns>
    private (int Width, int Height, byte[] Pixels)? SpriteCanvasFrame(AssetImagePreview preview, byte[][] frames,
        int index)
    {
        if (preview.Animation is not { } animation || animation.SequenceOf(index) is not { } sequence) return null;
        if (sequence != _spriteCanvasSequence)
        {
            _spriteCanvasFrames.Clear();
            _spriteCanvasSequence = sequence;
            _spriteCanvas = SpriteSequenceCanvas.For(animation, sequence,
                preview.Frames.Select(static frame => (frame.Width, frame.Height)).ToArray());
        }

        if (_spriteCanvas is not { } canvas) return null;
        if (!_spriteCanvasFrames.TryGetValue(index, out var pixels))
        {
            var frame = preview.Frames[index];
            pixels = canvas.Compose(animation.PositionOf(sequence, index), frame.Width, frame.Height, frames[index]);
            _spriteCanvasFrames[index] = pixels;
        }

        return (canvas.Width, canvas.Height, pixels);
    }

    /// <summary>Lays the sheet out again when the pane is resized; an unchanged arrangement is kept as it is.</summary>
    /// <param name="sender">The image surface.</param>
    /// <param name="args">The size change.</param>
    private void ImagePreview_SizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (_disposed || _imageSheetLayout is null) return;
        ShowImageSheet();
    }

    /// <summary>
    ///     The area the image surface fits pictures into, in DIPs: its named scrolling viewport, which excludes the
    ///     surface's own zoom toolbar, or the whole surface if that part is not found.
    /// </summary>
    /// <returns>The viewport's width and height.</returns>
    /// <remarks>Interim lookup by the Shared template's part name until the control exposes its viewport size.</remarks>
    private (double Width, double Height) ImageSheetViewport()
    {
        FrameworkElement viewport = ImagePreview;
        var pending = new Stack<DependencyObject>();
        pending.Push(ImagePreview);
        while (pending.TryPop(out var current))
        {
            if (current is FrameworkElement { Name: "Scroller" } named && !ReferenceEquals(named, ImagePreview))
            {
                viewport = named;
                break;
            }

            for (var child = VisualTreeHelper.GetChildrenCount(current) - 1; child >= 0; child--)
                pending.Push(VisualTreeHelper.GetChild(current, child));
        }

        return (viewport.ActualWidth, viewport.ActualHeight);
    }

    /// <summary>Cancels a pending decode and drops the retained frames and the image surface.</summary>
    private void HideImage()
    {
        _imageLoad.Cancel();
        _imagePreview = null;
        _imageFramesBgra = null;
        _imageSheetLayout = null;
        ImageFrame.IsEnabled = true;
        _imageFrameIndex = 0;
        StopSpritePlayback();
        ResetSpriteCanvas();
        ImagePlayToggle.Visibility = Visibility.Collapsed;
        _imagePaletteSource = null;
        ImagePalettePanel.Visibility = Visibility.Collapsed;
        ImageIndexZeroText.Visibility = Visibility.Collapsed;
        _updatingImagePalette = true;
        try { ImagePalette.Items.Clear(); }
        finally { _updatingImagePalette = false; }
        ImagePreview.Clear();
        ImagePreview.Visibility = Visibility.Collapsed;
        ImageFramePanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Cancels a pending mesh load and collapses the realized viewer, if any, and Model details and Save pictures with
    ///     it, without touching the gallery.
    /// </summary>
    private void HideMesh()
    {
        _meshLoad.Cancel();
        _meshNifSource = null;
        _meshViewer?.ClearScene();
        if (_meshViewer is not null) _meshViewer.Visibility = Visibility.Collapsed;
        _modelDetails.Hide();
        _viewCapture.Hide();
    }

    /// <summary>
    ///     Shows the placeholder naming the node and its kind, also for a map file the classic 2D map pane could not open
    ///     and the probes do not claim. A file the pane opens shows the map card instead
    ///     (<see cref="AssetPreviewSurface.MapCard" />), and so does an Arena level kept for its 3D view whose probes
    ///     build none (<see cref="AssetPreviewRouting.WhenProbesDecline" />).
    /// </summary>
    /// <param name="node">The node with no surface of its own.</param>
    private void ShowNoPreview(AssetNode node)
    {
        if (ReferenceEquals(node, _previewNode) &&
            AssetPreviewRouting.WhenProbesDecline(node, _previewMapTarget) == AssetPreviewSurface.MapCard)
        {
            // An Arena level outside an installed game kept the probes for its 3D view and they built none (a raw city
            // quarter, or an assembly that failed, for which the caller then writes the short "no 3D preview" line and
            // logs the reason): it has no preview of its own, so it shows the card as every other file the Map Viewer
            // opens.
            _previewProbesDeclined = true;
            AssetPreviewPlaceholder.Visibility = Visibility.Collapsed;
            ShowMapTarget(node, AssetPreviewSurface.MapCard);
            SetPreviewStatus(string.Empty);
            return;
        }

        ShowNoPreviewPlaceholder(node);
        SetPreviewStatus(string.Empty);
    }

    /// <summary>Shows the placeholder naming the node and its kind; the status line is left as it is.</summary>
    /// <param name="node">The node with no surface of its own.</param>
    private void ShowNoPreviewPlaceholder(AssetNode node)
    {
        AssetPreviewPlaceholder.Visibility = Visibility.Visible;
        if (AssetThumbnailSource.IsUndecodableMovie(node))
        {
            // A Bink 2 movie: the pane names the missing decoder, as the tile does, not a bare "no preview".
            RuntimeLocalization.SetText(AssetPreviewPlaceholder, AssetThumbnailSource.Bink2PreviewKey, node.Name);
        }
        else
        {
            RuntimeLocalization.SetText(AssetPreviewPlaceholder, "AssetPreview_NoPreview", node.Name,
                new ResourceArgument(AssetKindLabels.CaptionKey(node.Kind)));
        }
    }

    /// <summary>
    ///     Shows the map card for a <see cref="AssetPreviewSurface.MapCard" /> node, and the status row's compact Open in
    ///     Map Viewer button for an Arena level that keeps its 3D preview while it has a target
    ///     (<see cref="AssetPreviewRouting.KeepsArenaLevelPreview" />); hides both for anything else.
    /// </summary>
    /// <param name="node">The previewed node.</param>
    /// <param name="surface">Its routed surface.</param>
    private void ShowMapTarget(AssetNode node, AssetPreviewSurface surface)
    {
        var target = _previewMapTarget;
        _mapCardShown = surface == AssetPreviewSurface.MapCard && target is not null;
        AssetMapCard.Visibility = _mapCardShown ? Visibility.Visible : Visibility.Collapsed;
        AssetPreviewOpenInMapsButton.Visibility = AssetPreviewRouting.ShowsCompactButton(node, target, _mapCardShown)
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (_mapCardShown && target is not null)
        {
            UpdateMapCard(node, target);
        }
    }

    /// <summary>
    ///     Names the file on the card and says whether it opens in the Map Viewer; an entry that offers no view disables
    ///     the button, whose help text then carries the reason.
    /// </summary>
    /// <param name="node">The file.</param>
    /// <param name="target">Its target: a world entry, or a file the classic 2D map pane opens.</param>
    private void UpdateMapCard(AssetNode node, AssetMapTarget target)
    {
        RuntimeLocalization.SetRaw(AssetMapCardTitle, TextBlock.TextProperty, node.Name);
        AssetOpenInMapsButton.IsEnabled = target.OffersView;
        if (target.OffersView)
        {
            RuntimeLocalization.SetText(AssetMapCardText, "AssetMapCard_Opens", node.Name);
            RuntimeLocalization.Set(AssetOpenInMapsButton, AutomationProperties.HelpTextProperty,
                "AssetPreview_OpenInMaps.AutomationProperties.HelpText");
            return;
        }

        if (target.UnavailableReason is { } reason)
        {
            RuntimeLocalization.SetText(AssetMapCardText, "AssetMapCard_Unavailable", node.Name, reason);
            RuntimeLocalization.Set(AssetOpenInMapsButton, AutomationProperties.HelpTextProperty,
                "AssetMapCard_Unavailable", node.Name, reason);
        }
        else
        {
            RuntimeLocalization.SetText(AssetMapCardText, "AssetMapCard_UnavailableNoReason", node.Name);
            RuntimeLocalization.Set(AssetOpenInMapsButton, AutomationProperties.HelpTextProperty,
                "AssetMapCard_UnavailableNoReason", node.Name);
        }
    }

    /// <summary>
    ///     Resolves the previewed file's target again (a catalog arrived, the Maps route changed, a 2D load finished):
    ///     routes the file again when the card appears or leaves, else updates the card and the status row's button in
    ///     place. An Arena level whose probes already declined it is judged as they left it and moves between the card and
    ///     the no-preview line in place, its status line kept, so it is neither read nor probed again
    ///     (<see cref="AssetPreviewRouting.AfterReresolve" />, <see cref="AssetPreviewRouting.RoutesAgain" />).
    /// </summary>
    private void RefreshMapTarget()
    {
        if (_disposed || _previewNode is not { } node || !IsCurrentAssetNode(node))
        {
            return;
        }

        var target = _mapCommand.Resolve(node);
        var surface = AssetPreviewRouting.AfterReresolve(_sourceSnapshot, node, _nativeDocument is not null, target,
            _previewProbesDeclined);
        if (AssetPreviewRouting.RoutesAgain(surface, _mapCardShown, _previewProbesDeclined))
        {
            // Past the callers' same-node returns: the surface itself changed.
            ShowPreview(node);
            return;
        }

        _previewMapTarget = target;
        ShowMapTarget(node, surface);
        if (_previewProbesDeclined)
        {
            // The probes declined this file once: the card, or the no-preview line once the 2D pane refused it too.
            if (_mapCardShown) AssetPreviewPlaceholder.Visibility = Visibility.Collapsed;
            else ShowNoPreviewPlaceholder(node);
        }
    }

    /// <summary>Returns the pane to its empty prompt when the source closes.</summary>
    private void ClearPreview()
    {
        _previewNode = null;
        AssetPreviewViewOffset.Visibility = Visibility.Collapsed;
        _previewMapTarget = null;
        _mapCardShown = false;
        _previewProbesDeclined = false;
        AssetMapCard.Visibility = Visibility.Collapsed;
        AssetPreviewOpenInMapsButton.Visibility = Visibility.Collapsed;
        HideImage();
        HideFalloutText();
        _papyrus.Hide();
        AssetPreviewPlaceholder.Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(AssetPreviewPlaceholder, "AssetPreview_Empty.Text");
        SetPreviewStatus(string.Empty);
    }

    /// <summary>
    ///     Writes untranslated preview status text, replacing any keyed binding, and hides the Info button a model's
    ///     placement line shows beside the line, clearing its detail (tooltip, help text and flyout text).
    /// </summary>
    /// <param name="text">The message, or empty to clear the line.</param>
    private void SetPreviewStatus(string text)
    {
        RuntimeLocalization.SetRaw(AssetPreviewStatusText, TextBlock.TextProperty, text);
        AssetPreviewPlacementInfo.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(AssetPreviewPlacementInfo, ToolTipService.ToolTipProperty, null);
        RuntimeLocalization.SetRaw(AssetPreviewPlacementInfo, AutomationProperties.HelpTextProperty, string.Empty);
        RuntimeLocalization.SetRaw(AssetPreviewPlacementDetail, TextBlock.TextProperty, string.Empty);
    }
}
