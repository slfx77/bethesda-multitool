using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Workflows;

namespace BethesdaMultitool;

/// <summary>
///     Wires the pane's one native document preview (<see cref="AssetNativeDocumentPreview" />) into selection, source close
///     and disposal; Shadowkey's pack slots, frame and skin stay in their own part and present through it.
/// </summary>
/// <remarks>
///     A Brotherhood of Steel level is not rendered here: it shows the map card and opens in the Map Viewer
///     (<see cref="AssetPreviewSurface.MapCard" />, assets preview rework D2), whose adapter is the one reader of a level.
///     An adopted document's diagnostics go to the log (<see cref="NativeDocumentDiagnosticLog" />), never to the pane.
/// </remarks>
public sealed partial class AssetBrowserTab
{
    private AssetNativeDocumentPreview? _nativeDocument;
    private IWindowWorkflowServices? _window;
    private bool _nativeDocumentActive;
    private bool _sourceClosing;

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
        _window = window;
        _nativeDocument = new AssetNativeDocumentPreview(NativeDocumentView, graphics, window,
            () => _disposed || _sourceClosing, _nativeDocumentActive, AssetColumns.IsPreviewCollapsed);
        _nativeDocument.PresentationFailed += NativeDocumentPresentationFailed;
    }

    /// <summary>Suspends the native preview when Explore or its Assets pane is hidden; a collapsed preview column also does.</summary>
    /// <param name="active">Whether this exact pane is visible in the containing window.</param>
    public void SetNativeDocumentPresentationActive(bool active)
    {
        _nativeDocumentActive = active;
        _nativeDocument?.SetActive(active);
    }

    /// <summary>
    ///     Gives the selection to the native document preview when its surface is a Shadowkey pack; otherwise clears the
    ///     preview.
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <param name="surface">The node's routed surface.</param>
    /// <returns>Whether the native document preview took the selection.</returns>
    private bool SelectNativeDocument(AssetNode node, AssetPreviewSurface surface)
    {
        ResetShadowkeyCatalog();
        if (!_disposed && _nativeDocument is { } preview)
        {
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
    }

    /// <summary>Collapses the native document panel.</summary>
    private void HideNativeDocumentPanel()
    {
        NativeDocumentPanel.Visibility = Visibility.Collapsed;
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
        }
    }

    /// <summary>Revokes every native document selection: Shadowkey's catalog and slot.</summary>
    private void ResetNativeDocumentSelections()
    {
        ResetShadowkeyCatalog();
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
}
