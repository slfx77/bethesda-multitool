using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Slfx77.Multitool.WinUI.Workflows;

namespace BethesdaMultitool;

/// <summary>
///     Wires the pane's one native document preview (<see cref="AssetNativeDocumentPreview" />) into selection, source close
///     and disposal, and presents Brotherhood of Steel levels through it (BoS level plan, slice S6); Shadowkey's pack slots,
///     frame and skin stay in their own part and borrow the same preview.
/// </summary>
/// <remarks>
///     A level is read by <see cref="BosLevelPreviewSource" /> off the dispatcher; the selected <c>.DDF</c> and its level
///     <c>.CLP</c> are one level, so selecting the other keeps the presented document and its camera, and returning to the
///     last level shown after other selections restores the camera it was left at (the level is read again; only its
///     camera is kept). A decline shows its reason in the status line and the reader's diagnostics in the notes below it; a
///     failure shows its message and goes to the diagnostic log.
/// </remarks>
public sealed partial class AssetBrowserTab
{
    private AssetNativeDocumentPreview? _nativeDocument;
    private bool _nativeDocumentActive;
    private bool _sourceClosing;
    private BosLevelSelection? _bosLevel;
    private BosLevelCamera? _bosLevelCamera;

    /// <summary>Proves that this pane no longer borrows window graphics or native localization bindings.</summary>
    /// <remarks>True before configuration and only after successful asynchronous native retirement thereafter.</remarks>
    public bool NativeResourcesRetired { get; private set; } = true;

    /// <summary>Connects the native document preview to the existing window owners without opening a source.</summary>
    /// <param name="graphics">Window graphics kept alive until native retirement succeeds.</param>
    /// <param name="window">The same window's localization, picker and diagnostic services.</param>
    public void EnableNativeDocumentPreview(Direct3D12Graphics graphics, IWindowWorkflowServices window)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(window);
        if (_nativeDocument is not null) throw new InvalidOperationException("The native document preview is already configured.");
        NativeResourcesRetired = false;
        _nativeDocument = new AssetNativeDocumentPreview(NativeDocumentView, graphics, window,
            () => _disposed || _sourceClosing, _nativeDocumentActive, _previewCollapsed);
        _nativeDocument.PresentationFailed += NativeDocumentPresentationFailed;
    }

    /// <summary>Suspends the native preview when Explore or its Assets pane is hidden; a collapsed preview column also does.</summary>
    /// <param name="active">Whether this exact pane is visible in the containing window.</param>
    public void SetNativeDocumentPresentationActive(bool active)
    {
        _nativeDocumentActive = active;
        if (!active) NativeDocumentNotesFlyout.Hide();
        _nativeDocument?.SetActive(active);
    }

    /// <summary>
    ///     Gives the selection to the native document preview when its surface is one (a Shadowkey pack, a Brotherhood of
    ///     Steel level); otherwise clears the preview, keeping the camera of a level it leaves.
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <param name="surface">The node's routed surface.</param>
    /// <returns>Whether the native document preview took the selection.</returns>
    private bool SelectNativeDocument(AssetNode node, AssetPreviewSurface surface)
    {
        ResetShadowkeyCatalog();
        if (!_disposed && _nativeDocument is { } preview)
        {
            if (surface == AssetPreviewSurface.BosLevel && SelectBosLevel(preview, node)) return true;
            RetainBosLevelCamera();
            _bosLevel = null;
            if (surface == AssetPreviewSurface.ShadowkeyPack && SelectShadowkeyPack(preview, node)) return true;
            preview.QueueClear();
        }

        HideNativeDocumentPanel();
        return false;
    }

    /// <summary>Shows the native document panel; the slot list and the frame and skin boxes only for a Shadowkey pack.</summary>
    /// <param name="shadowkey">Whether the document is a Shadowkey pack slot.</param>
    private void ShowNativeDocumentPanel(bool shadowkey)
    {
        HideMesh();
        NativeDocumentPanel.Visibility = Visibility.Visible;
        ShadowkeySlots.Visibility = shadowkey ? Visibility.Visible : Visibility.Collapsed;
        ShadowkeyOptions.Visibility = shadowkey ? Visibility.Visible : Visibility.Collapsed;
        if (shadowkey) SetNativeDocumentNotes(null);
    }

    /// <summary>Collapses the native document panel and empties its notes.</summary>
    private void HideNativeDocumentPanel()
    {
        NativeDocumentPanel.Visibility = Visibility.Collapsed;
        SetNativeDocumentNotes(null);
    }

    /// <summary>Offers a level's notes in an on-demand flyout (live in the window's language), or hides the notes.</summary>
    /// <param name="notes">The notes, or null to hide them.</param>
    private void SetNativeDocumentNotes(BosLevelPreviewNotes? notes)
    {
        NativeDocumentNotesFlyout.Hide();
        RuntimeLocalization.Set(NativeDocumentNotesButton, ContentControl.ContentProperty, "AssetPreview_Notes.Header");
        if (notes is null || notes.IsEmpty)
        {
            RuntimeLocalization.SetRaw(NativeDocumentNotes, TextBlock.TextProperty, string.Empty);
            NativeDocumentNotesButton.Visibility = Visibility.Collapsed;
            return;
        }

        RuntimeLocalization.Bind(NativeDocumentNotes, TextBlock.TextProperty, notes.Format);
        NativeDocumentNotesButton.Visibility = Visibility.Visible;
    }

    /// <summary>Rejects replaced sources and stale asynchronous completions before any UI publication.</summary>
    /// <param name="snapshot">The originally selected source.</param>
    /// <param name="generation">The captured browser generation.</param>
    /// <param name="revision">The exact queued request.</param>
    /// <param name="token">Linked cancellation checked before identity.</param>
    private void RequireNativeDocumentCurrent(BrowserSnapshot snapshot, int generation, long revision,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_disposed || _sourceClosing || generation != _sourceGeneration || _nativeDocument?.IsCurrent(revision) != true ||
            !ReferenceEquals(snapshot, _sourceSnapshot) || snapshot.CancellationToken.IsCancellationRequested)
            throw new OperationCanceledException(token);
    }

    /// <summary>
    ///     Takes a Brotherhood of Steel level file or level clump: keeps the level already shown or being read when the
    ///     selection is the same level, else queues one preparation and adoption.
    /// </summary>
    /// <param name="preview">The native document preview.</param>
    /// <param name="node">The selected level file or level clump.</param>
    /// <returns>Whether the preview took the selection.</returns>
    private bool SelectBosLevel(AssetNativeDocumentPreview preview, AssetNode node)
    {
        var snapshot = _sourceSnapshot;
        if (snapshot is null || !IsCurrentAssetNode(node) || BosLevelPreviewSource.DataFileNode(node) is not { } dataFile)
            return false;
        ShowNativeDocumentPanel(shadowkey: false);
        if (_bosLevel is { } current && ReferenceEquals(current.Snapshot, snapshot) &&
            ReferenceEquals(current.DataFile, dataFile) && preview.IsCurrent(current.Revision))
            return true;

        RetainBosLevelCamera();
        var retained = _bosLevelCamera is { } kept && ReferenceEquals(kept.Snapshot, snapshot) &&
                       ReferenceEquals(kept.DataFile, dataFile)
            ? kept.Camera
            : null;
        var selection = new BosLevelSelection(snapshot, node, dataFile);
        _bosLevel = selection;
        SetNativeDocumentNotes(null);
        RuntimeLocalization.SetText(NativeDocumentStatus, "BosLevel_Reading", dataFile.VirtualPath);
        var generation = _sourceGeneration;
        selection.Revision = preview.Queue(snapshot,
            (revision, token) => AdoptBosLevelAsync(preview, selection, retained, generation, revision, token),
            ShowBosLevelFailure);
        return true;
    }

    /// <summary>Prepares the level off the dispatcher and adopts its document, or states why there is none.</summary>
    /// <param name="preview">The native document preview.</param>
    /// <param name="selection">The immutable level selection.</param>
    /// <param name="retainedCamera">The camera the same level was left at, or null for fresh framing.</param>
    /// <param name="generation">The browser source generation captured by the UI.</param>
    /// <param name="revision">The serialized request.</param>
    /// <param name="token">Linked source and selection cancellation.</param>
    /// <returns>Completion of preparation and adoption, including an explicit decline.</returns>
    private async Task AdoptBosLevelAsync(AssetNativeDocumentPreview preview, BosLevelSelection selection,
        NativeSceneCameraState? retainedCamera, int generation, long revision, CancellationToken token)
    {
        var level = await BosLevelPreviewSource.PrepareAsync(selection.Snapshot, selection.Node, token);
        RequireBosLevel(selection, generation, revision, token);
        SetNativeDocumentNotes(level.Notes);
        if (level.Presentation is not { } presentation)
        {
            await preview.ClearAsync();
            RequireBosLevel(selection, generation, revision, token);
            RuntimeLocalization.SetText(NativeDocumentStatus, "BosLevel_Unsupported", selection.DataFile.Name,
                level.Reason ?? string.Empty);
            return;
        }

        var adopted = await preview.ShowAsync(cancellation =>
        {
            RequireBosLevel(selection, generation, revision, cancellation);
            return Task.FromResult<NativeScenePresentation?>(new NativeScenePresentation(presentation.Document,
                presentation.Bounds, selection, BosLevelPreviewSource.FrameCamera));
        }, selection.Snapshot, retainedCamera, token);
        RequireBosLevel(selection, generation, revision, token);
        if (!adopted)
        {
            await preview.ClearAsync();
            RequireBosLevel(selection, generation, revision, token);
            RuntimeLocalization.SetText(NativeDocumentStatus, "BosLevel_Unavailable", selection.DataFile.Name);
            return;
        }

        selection.Adopted = true;
        preview.ApplyActivity();
        RuntimeLocalization.SetText(NativeDocumentStatus, "BosLevel_Ready", level.LevelName, level.Platform,
            presentation.DrawnNodes, presentation.Triangles, presentation.Images, level.Diagnostics.Count);
    }

    /// <summary>Also verifies that the level selection is still the current one after asynchronous work.</summary>
    /// <param name="selection">The level selection whose document may be adopted.</param>
    /// <param name="generation">The original source generation.</param>
    /// <param name="revision">The current request revision.</param>
    /// <param name="token">The source and selection lifetime.</param>
    private void RequireBosLevel(BosLevelSelection selection, int generation, long revision, CancellationToken token)
    {
        RequireNativeDocumentCurrent(selection.Snapshot, generation, revision, token);
        if (!ReferenceEquals(selection, _bosLevel)) throw new OperationCanceledException(token);
    }

    /// <summary>Shows a level request's failure in the status line.</summary>
    /// <param name="failure">The failure, also reported to the diagnostic log.</param>
    private void ShowBosLevelFailure(Exception failure)
    {
        RuntimeLocalization.SetText(NativeDocumentStatus, "BosLevel_Failed", failure.Message);
    }

    /// <summary>Keeps the camera of the level on screen before another request replaces it.</summary>
    private void RetainBosLevelCamera()
    {
        if (_bosLevel is { Adopted: true } shown && _nativeDocument?.CaptureCameraState() is { } camera)
            _bosLevelCamera = new BosLevelCamera(shown.Snapshot, shown.DataFile, camera);
    }

    /// <summary>Routes a current adoption's rendering failure to the adapter that adopted it.</summary>
    /// <param name="identity">The adapter identity supplied with the adopted document.</param>
    /// <param name="snapshot">The presenter's borrowed source.</param>
    /// <param name="request">The native request identity.</param>
    /// <param name="failure">The presentation failure.</param>
    private void NativeDocumentPresentationFailed(object identity, BrowserSnapshot? snapshot, long request,
        Exception failure)
    {
        if (_disposed || _sourceClosing || snapshot is null || !ReferenceEquals(snapshot, _sourceSnapshot) ||
            _nativeDocument is not { } preview || !preview.IsCurrentPresentation(identity, snapshot, request))
            return;
        if (identity is ShadowkeyPackSelection selection)
        {
            ShadowkeyPresentationFailed(preview, selection, snapshot, failure);
            return;
        }

        if (identity is not BosLevelSelection level || !ReferenceEquals(level, _bosLevel)) return;
        preview.Report(failure);
        _ = preview.Queue(snapshot, (_, _) =>
        {
            ShowBosLevelFailure(failure);
            return Task.CompletedTask;
        }, ShowBosLevelFailure);
    }

    /// <summary>Revokes every native document selection: Shadowkey's catalog and slot, the level and its kept camera.</summary>
    private void ResetNativeDocumentSelections()
    {
        ResetShadowkeyCatalog();
        _bosLevel = null;
        _bosLevelCamera = null;
        HideNativeDocumentPanel();
    }

    /// <summary>Revokes all selection authority and drains preparation and adoption before releasing the source lease.</summary>
    /// <returns>Successful native clearing, or a failure that keeps the existing source owner retained.</returns>
    private async Task ClearNativeDocumentSourceAsync()
    {
        if (_nativeDocument is { } preview) await preview.ClearSourceAsync(ResetNativeDocumentSelections);
        else ResetNativeDocumentSelections();
    }

    /// <summary>Drains all caller tasks before the native preview retires its controls, source and graphics borrows.</summary>
    /// <returns>Successful retirement proof; failures remain observable by the window close gate.</returns>
    private async Task DisposeNativeDocumentPreviewAsync()
    {
        if (_nativeDocument is not { } preview)
        {
            ResetNativeDocumentSelections();
            if (!NativeResourcesRetired)
                throw new InvalidOperationException(
                    "The native document preview's configuration did not complete; retirement is unproven.");
            return;
        }

        preview.PresentationFailed -= NativeDocumentPresentationFailed;
        try { await preview.RetireAsync(ResetNativeDocumentSelections); }
        finally
        {
            if (preview.IsRetired)
            {
                NativeResourcesRetired = true;
                _nativeDocument = null;
            }
        }
    }

    /// <summary>One level selection: the presenter's identity for its document, compared by reference.</summary>
    /// <param name="snapshot">The source opening it reads.</param>
    /// <param name="node">The selected level file or level clump.</param>
    /// <param name="dataFile">The level file both route to.</param>
    private sealed class BosLevelSelection(BrowserSnapshot snapshot, AssetNode node, AssetNode dataFile)
    {
        /// <summary>The source opening it reads.</summary>
        internal BrowserSnapshot Snapshot { get; } = snapshot;

        /// <summary>The selected level file or level clump.</summary>
        internal AssetNode Node { get; } = node;

        /// <summary>The level file both route to.</summary>
        internal AssetNode DataFile { get; } = dataFile;

        /// <summary>The request revision that reads it.</summary>
        internal long Revision { get; set; }

        /// <summary>Whether the presenter adopted its document.</summary>
        internal bool Adopted { get; set; }
    }

    /// <summary>The camera a level was left at, restored when the same level of the same source is selected again.</summary>
    /// <param name="Snapshot">The source opening.</param>
    /// <param name="DataFile">The level file.</param>
    /// <param name="Camera">The camera and its mode.</param>
    private sealed record BosLevelCamera(BrowserSnapshot Snapshot, AssetNode DataFile, NativeSceneCameraState Camera);
}
