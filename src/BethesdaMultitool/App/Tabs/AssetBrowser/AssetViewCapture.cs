using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Rendering;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     The Save pictures expander under the Assets preview's 3D view: Shared's render pane
///     (<see cref="SceneRenderPane" />) with Save view as PNG in its Capture section and a NIF's sprite pictures in its
///     Output section. The viewer keeps its own camera commands, so the pane's Camera section is not given.
///     <para>
///         Shown while the 3D viewer shows a scene, models, classic levels and actors alike: the tab hands it the
///         published node (<see cref="Show" />) and hides it with the mesh (<see cref="Hide" />). Save view captures the
///         frame the viewer draws (<see cref="BethesdaSceneViewerControl.CapturePngAsync" />); until the viewer's render
///         state is Ready the pane shows why in place of the button (<see cref="SceneRenderPane.UnavailableReason" />).
///         Its result goes to the preview's status line.
///     </para>
///     <para>
///         Sprite pictures are a NIF's only, never a mesh recovered from a memory dump
///         (<see cref="AssetNifSpritePictures.IsCandidate" />): the views, elevation and size are read here, on the
///         window's thread, with the texture sources Model details applied, and the picker and the render run in the
///         pane's export slot (the tab's RunAssetExportAsync), so Cancel export stops them and no other export runs
///         beside them. Their result and failure go to the section's own status line.
///     </para>
///     <para>
///         The save picker creates the chosen file before anything is written to it: when a save fails while that file is
///         still empty it is deleted, so no empty picture is left; a file that had content before (the person chose to
///         replace it) is never deleted. Failure text names local files inside the opened source
///         (<see cref="SourcePathDisplay" />), the log keeping it whole. Use on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetViewCapture
{
    private const string ElevationLabelKey = "AssetModel_SpriteElevation.Header";

    private readonly Func<AssetBrowseSession?> _session;
    private readonly Func<string[]?> _textureOverride;
    private readonly Func<Func<Action<Exception>, CancellationToken, Task>, Task> _runExport;
    private readonly Func<bool> _retired;
    private BethesdaSceneViewerControl? _viewer;
    private BethesdaSceneViewerRenderState _renderState = BethesdaSceneViewerRenderState.Initializing;
    private AssetNode? _node;
    private bool _savingView;

    /// <summary>Shows nothing until <see cref="Show" />.</summary>
    /// <param name="session">The open source, or null when none is open.</param>
    /// <param name="textureOverride">The texture sources Model details applied; null for the automatic ones.</param>
    /// <param name="runExport">Runs an action in the pane's export slot under the open source's lease.</param>
    /// <param name="retired">Whether the tab has closed.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetViewCapture(Func<AssetBrowseSession?> session, Func<string[]?> textureOverride,
        Func<Func<Action<Exception>, CancellationToken, Task>, Task> runExport, Func<bool> retired)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(textureOverride);
        ArgumentNullException.ThrowIfNull(runExport);
        ArgumentNullException.ThrowIfNull(retired);
        _session = session;
        _textureOverride = textureOverride;
        _runExport = runExport;
        _retired = retired;
    }

    // The pane's named controls, each under its name in AssetBrowserTab.xaml and required at creation.
    internal required Expander RenderPictures { get; init; }
    internal required SceneRenderPane AssetRenderPane { get; init; }
    internal required Button SaveViewButton { get; init; }
    internal required TextBlock AssetPreviewStatusText { get; init; }
    internal required StackPanel SpritePictures { get; init; }
    internal required ComboBox SpriteViews { get; init; }
    internal required TextBlock SpriteElevationLabel { get; init; }
    internal required Slider SpriteElevation { get; init; }
    internal required TextBlock SpriteElevationText { get; init; }
    internal required NumberBox SpriteSize { get; init; }
    internal required Button SaveSpritesButton { get; init; }
    internal required TextBlock SpriteStatusText { get; init; }

    /// <summary>
    ///     Binds the elevation's label, which stands for the slider's header (a Slider's header is not in the shared
    ///     localization vocabulary), and writes the elevation's value; the tab calls it once at creation.
    /// </summary>
    internal void ShowLabels()
    {
        RuntimeLocalization.SetText(SpriteElevationLabel, ElevationLabelKey);
        ShowElevation();
    }

    /// <summary>Follows the realized 3D viewer's render state; the tab calls it once, when it realizes the viewer.</summary>
    /// <param name="viewer">The viewer.</param>
    internal void Attach(BethesdaSceneViewerControl viewer)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        if (_viewer is not null)
        {
            return;
        }

        _viewer = viewer;
        _renderState = viewer.RenderState;
        viewer.RenderStateChanged += Viewer_RenderStateChanged;
    }

    /// <summary>
    ///     Shows the expander for the node whose scene the viewer was handed; its Output section only for a NIF that is
    ///     not a mesh recovered from a memory dump.
    /// </summary>
    /// <param name="node">The node whose scene was published.</param>
    internal void Show(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _node = node;
        SpritePictures.Visibility = AssetNifSpritePictures.IsCandidate(node) ? Visibility.Visible : Visibility.Collapsed;
        RuntimeLocalization.SetRaw(SpriteStatusText, TextBlock.TextProperty, string.Empty);
        ShowAvailability();
        RenderPictures.Visibility = Visibility.Visible;
    }

    /// <summary>Collapses the expander; a save already running finishes and states its result.</summary>
    internal void Hide()
    {
        _node = null;
        RenderPictures.Visibility = Visibility.Collapsed;
    }

    /// <summary>Writes the elevation slider's value beside it, in whole degrees.</summary>
    internal void ShowElevation() =>
        RuntimeLocalization.SetRaw(SpriteElevationText, TextBlock.TextProperty,
            ((int)Math.Round(SpriteElevation.Value)).ToString(CultureInfo.CurrentCulture));

    /// <summary>
    ///     Save view as PNG: the save picker, then the viewer's next frame (<see cref="BethesdaSceneViewerControl.CapturePngAsync" />)
    ///     written to the chosen file; the result on the preview's status line.
    /// </summary>
    /// <returns>Completion after the picture was written, the picker dismissed or the failure stated.</returns>
    internal async Task SaveViewAsync()
    {
        if (_savingView || _retired() || _viewer is not { } viewer || _node is not { } node ||
            _renderState != BethesdaSceneViewerRenderState.Ready)
        {
            return;
        }

        _savingView = true;
        SaveViewButton.IsEnabled = false;
        string? path = null;
        var replacing = false;
        try
        {
            path = await PickPngAsync(node);
            if (path is null || _retired())
            {
                return;
            }

            replacing = HasContent(path);
            var png = await viewer.CapturePngAsync();
            await File.WriteAllBytesAsync(path, png);
            if (!_retired())
            {
                RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_SavedView", path);
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            DeleteIfEmpty(path, replacing);
            // The line names files inside the opened source only; the log keeps the failure whole.
            Logger.Instance.Warn("[AssetBrowser] Save view failed: {0}", failure);
            var shown = SourcePathDisplay.Shorten(failure.Message, _session()?.SourcePath);
            if (!_retired())
            {
                RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_SaveViewFailed", shown);
            }
        }
        finally
        {
            _savingView = false;
            if (!_retired())
            {
                SaveViewButton.IsEnabled = true;
            }
        }
    }

    /// <summary>
    ///     Save sprite pictures: the views, elevation, size and applied texture sources read here, then the save picker
    ///     and the render in the pane's export slot; the result or the failure on the section's status line.
    /// </summary>
    /// <returns>Completion after the export slot was released.</returns>
    internal async Task SaveSpritesAsync()
    {
        if (_retired() || _node is not { } node || !AssetNifSpritePictures.IsCandidate(node) ||
            _session() is not { } session)
        {
            return;
        }

        var views = SpriteViews.SelectedItem is ComboBoxItem { Tag: string tag } &&
                    Enum.TryParse<AssetSpriteViewSet>(tag, out var chosen)
            ? chosen
            : AssetSpriteViewSet.Front;
        var camera = AssetSpriteViews.ToCamera(views, SpriteElevation.Value);
        var size = AssetSpriteViews.ClampSize(SpriteSize.Value);
        // The texture sources Model details applied, read here on the window's thread: the render runs off it.
        var textureOverride = _textureOverride();
        SaveSpritesButton.IsEnabled = false;
        try
        {
            await _runExport(async (captureFailure, token) =>
            {
                string? path = null;
                var replacing = false;
                try
                {
                    path = await PickPngAsync(node);
                    if (path is null || _retired())
                    {
                        return;
                    }

                    replacing = HasContent(path);
                    RuntimeLocalization.SetRaw(SpriteStatusText, TextBlock.TextProperty, string.Empty);
                    var written = await AssetNifSpritePictures.RenderAsync(session, node, path, size, camera,
                        textureOverride, token);
                    if (_retired())
                    {
                        return;
                    }

                    if (written.Count == 1)
                    {
                        RuntimeLocalization.SetText(SpriteStatusText, "AssetPreview_SavedView", written[0]);
                    }
                    else
                    {
                        var names = string.Join(", ", written.Select(static file => Path.GetFileName(file)));
                        RuntimeLocalization.SetText(SpriteStatusText, "AssetModel_SavedSprites", written.Count, names);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Cancel export: the export slot states it; an empty chosen file goes as on a failure.
                    DeleteIfEmpty(path, replacing);
                    throw;
                }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                {
                    // The section states its own failure: the export slot's own line is on the extraction page.
                    captureFailure(failure);
                    DeleteIfEmpty(path, replacing);
                    Logger.Instance.Warn("[AssetBrowser] Sprite pictures failed: {0}", failure);
                    var shown = SourcePathDisplay.Shorten(failure.Message, session.SourcePath);
                    if (!_retired())
                    {
                        RuntimeLocalization.SetText(SpriteStatusText, "AssetModel_SpritesFailed", shown);
                    }
                }
            });
        }
        finally
        {
            if (!_retired())
            {
                SaveSpritesButton.IsEnabled = true;
            }
        }
    }

    /// <summary>The viewer's notified render state decides whether the view can be saved.</summary>
    private void Viewer_RenderStateChanged(object? sender, BethesdaSceneViewerRenderStateChangedEventArgs args)
    {
        _renderState = args.State;
        ShowAvailability();
    }

    /// <summary>
    ///     While the viewer's render state is not Ready the pane shows why in place of Save view
    ///     (<see cref="SceneRenderPane.UnavailableReason" />); Ready clears it.
    /// </summary>
    private void ShowAvailability()
    {
        if (_renderState == BethesdaSceneViewerRenderState.Ready)
        {
            RuntimeLocalization.SetRaw(AssetRenderPane, SceneRenderPane.UnavailableReasonProperty, null);
        }
        else
        {
            RuntimeLocalization.Set(AssetRenderPane, SceneRenderPane.UnavailableReasonProperty,
                "AssetPreview_SaveViewUnavailable");
        }
    }

    /// <summary>The save picker for a PNG, suggesting the node's stem.</summary>
    /// <param name="node">The previewed node.</param>
    /// <returns>The chosen file, which the picker created; null when the picker was dismissed.</returns>
    private static async Task<string?> PickPngAsync(AssetNode node)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(node.Name) + ".png"
        };
        picker.FileTypeChoices.Add(Strings.Get("AssetPreview_PngFileType"), [".png"]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    /// <summary>Whether the chosen file held content before the save, so the person chose to replace it.</summary>
    private static bool HasContent(string path)
    {
        var file = new FileInfo(path);
        return file.Exists && file.Length > 0;
    }

    /// <summary>
    ///     Deletes the chosen file after a failed save when it is still empty, as the picker created it; a file that had
    ///     content before is kept.
    /// </summary>
    /// <param name="path">The chosen file; null when the picker had not answered.</param>
    /// <param name="replacing">Whether the file held content before the save.</param>
    private static void DeleteIfEmpty(string? path, bool replacing)
    {
        if (path is null || replacing)
        {
            return;
        }

        try
        {
            var file = new FileInfo(path);
            if (file.Exists && file.Length == 0)
            {
                file.Delete();
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup only; the failure line already says the save did not complete.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup only; the failure line already says the save did not complete.
        }
    }
}
