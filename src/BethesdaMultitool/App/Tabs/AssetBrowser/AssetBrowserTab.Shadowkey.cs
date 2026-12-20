using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;

namespace BethesdaMultitool;

/// <summary>
///     Owns Shadowkey's pack-slot, playback and skin selection through the Assets pane's native document preview
///     (<see cref="AssetNativeDocumentPreview" />).
/// </summary>
public sealed partial class AssetBrowserTab
{
    private ShadowkeyPackPreviewSource? _shadowkeyCatalog;
    private ShadowkeyPackSelection? _shadowkeySelection;
    private bool _shadowkeyUpdatingOptions;
    private NativeSceneCameraState? _shadowkeyRetainedCamera;

    /// <summary>Selects only a real current models.huge leaf without changing its tree or export checks.</summary>
    /// <param name="preview">The native document preview.</param>
    /// <param name="node">The original selected tree object, routed as a Shadowkey pack.</param>
    /// <returns>Whether this selection belongs to the Shadowkey pack workflow.</returns>
    private bool SelectShadowkeyPack(AssetNativeDocumentPreview preview, AssetNode node)
    {
        var snapshot = _sourceSnapshot;
        if (snapshot is null || !IsCurrentAssetNode(node) || !ShadowkeyPackPreviewSource.IsCandidate(node)) return false;

        ShowNativeDocumentPanel(shadowkey: true);
        RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_Opening", node.VirtualPath);
        var generation = _sourceGeneration;
        _ = preview.Queue(snapshot, async (revision, token) =>
        {
            var catalog = await ShadowkeyPackPreviewSource.OpenAsync(snapshot, node, token);
            RequireNativeDocumentCurrent(snapshot, generation, revision, token);
            if (!IsCurrentAssetNode(node)) throw new OperationCanceledException(token);
            _shadowkeyCatalog = catalog;
            ShadowkeySlots.ItemsSource = catalog.Entries;
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_SelectSlot", catalog.Entries.Count);
            if (catalog.Entries.Count != 0) ShadowkeySlots.SelectedIndex = 0;
        }, ShowShadowkeyFailure);
        return true;
    }

    /// <summary>Invalidates catalog and selection authority before clearing the retained slot controls.</summary>
    private void ResetShadowkeyCatalog()
    {
        _shadowkeyCatalog = null;
        _shadowkeySelection = null;
        _shadowkeyRetainedCamera = null;
        _shadowkeyUpdatingOptions = true;
        try
        {
            ShadowkeySlots.ItemsSource = null;
            ShadowkeyStillFrame.IsChecked = false;
            ShadowkeyFrame.Value = 0;
            ShadowkeySkin.Value = 0;
            SetShadowkeyRanges(0, 0);
        }
        finally { _shadowkeyUpdatingOptions = false; }
    }

    /// <summary>Resets explicit sampling options for a newly selected original pack slot.</summary>
    /// <param name="sender">The retained typed entry list.</param>
    /// <param name="args">The completed selection notification.</param>
    private void ShadowkeySlots_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_shadowkeyUpdatingOptions || _disposed || _sourceClosing || _nativeDocument is not { } preview) return;
        if (_shadowkeyCatalog is null || ShadowkeySlots.SelectedItem is not ShadowkeyModelPackEntry)
        {
            _shadowkeySelection = null;
            preview.QueueClear();
            return;
        }
        _shadowkeyUpdatingOptions = true;
        try
        {
            ShadowkeyStillFrame.IsChecked = false;
            ShadowkeyFrame.Value = 0;
            ShadowkeySkin.Value = 0;
            SetShadowkeyRanges(0, 0);
        }
        finally { _shadowkeyUpdatingOptions = false; }
        PrepareShadowkeySelection();
    }

    /// <summary>Reprepares the exact slot after a whole-number frame or skin edit.</summary>
    /// <param name="sender">The frame or skin control.</param>
    /// <param name="args">The committed numeric value.</param>
    private void ShadowkeyOption_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args) =>
        PrepareShadowkeySelection();

    private void ShadowkeyStillFrame_Click(object sender, RoutedEventArgs args) =>
        PrepareShadowkeySelection();

    /// <summary>Captures immutable source, catalog, slot and sampling options before background preparation.</summary>
    private void PrepareShadowkeySelection()
    {
        if (_shadowkeyUpdatingOptions || _disposed || _sourceClosing || _nativeDocument is not { } preview ||
            _shadowkeyCatalog is not { } catalog || ShadowkeySlots.SelectedItem is not ShadowkeyModelPackEntry entry ||
            !ReferenceEquals(catalog.Snapshot, _sourceSnapshot) || catalog.Snapshot.CancellationToken.IsCancellationRequested ||
            (uint)entry.Index >= (uint)catalog.Entries.Count || !ReferenceEquals(catalog.Entries[entry.Index], entry)) return;
        var stillFrame = ShadowkeyStillFrame.IsChecked == true;
        var frame = !stillFrame && ShadowkeyStillFrame.IsEnabled ? 0 : ShadowkeyFrame.Value;
        var skin = ShadowkeySkin.Value;
        if (!double.IsInteger(frame) || !double.IsInteger(skin) ||
            frame < 0 || skin < 0 || frame > int.MaxValue || skin > int.MaxValue)
        {
            _shadowkeySelection = null;
            preview.QueueClear();
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_WholeNumbers");
            return;
        }

        ShadowkeyPackSelection selection;
        try { selection = catalog.CreateSelection(entry.Index, (int)frame, (int)skin, playClips: !stillFrame); }
        catch (OperationCanceledException)
        {
            _shadowkeySelection = null;
            preview.QueueClear();
            return;
        }
        // Recomposition retains the same slot's camera; a different catalog or slot starts with fresh framing.
        if (_shadowkeySelection is { } previous && ReferenceEquals(previous.Source, catalog) && previous.Slot == selection.Slot)
            _shadowkeyRetainedCamera = preview.CaptureCameraState() ?? _shadowkeyRetainedCamera;
        else
            _shadowkeyRetainedCamera = null;
        var retainedCamera = _shadowkeyRetainedCamera;
        _shadowkeySelection = selection;
        var generation = _sourceGeneration;
        RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_Preparing", selection.Slot);
        _ = preview.Queue(catalog.Snapshot, (revision, token) =>
            AdoptShadowkeyAsync(preview, selection, generation, revision, retainedCamera, token), ShowShadowkeyFailure);
    }

    /// <summary>Adopts only the exact admitted document and retains shared source ownership through presentation.</summary>
    /// <param name="preview">The native document preview.</param>
    /// <param name="selection">The immutable catalog and selected options.</param>
    /// <param name="generation">The browser source generation captured by the UI.</param>
    /// <param name="revision">The serialized preview request.</param>
    /// <param name="retainedCamera">A same-slot camera captured before cancellation, or null for fresh framing.</param>
    /// <param name="token">Linked source and selection cancellation.</param>
    /// <returns>Completion of background preparation and shared native adoption, including explicit decline clearing.</returns>
    private async Task AdoptShadowkeyAsync(AssetNativeDocumentPreview preview, ShadowkeyPackSelection selection,
        int generation, long revision, NativeSceneCameraState? retainedCamera, CancellationToken token)
    {
        var catalog = selection.Source;
        var prepared = await Task.Run(() => catalog.Prepare(selection, token), token);
        RequireShadowkeySelection(selection, generation, revision, token);
        _shadowkeyUpdatingOptions = true;
        try { SetShadowkeyRanges(prepared.FrameCount, prepared.SkinCount, prepared.CanPlayClips); }
        finally { _shadowkeyUpdatingOptions = false; }
        if (prepared.Scene is null)
        {
            await preview.ClearAsync();
            RequireShadowkeySelection(selection, generation, revision, token);
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_Unsupported", selection.Slot,
                prepared.UnsupportedReason);
            return;
        }

        var adopted = await preview.ShowAsync(async cancellation =>
        {
            var presentation = await Task.Run(() => ShadowkeyNativePresentation.Create(prepared, cancellation), cancellation);
            RequireShadowkeySelection(selection, generation, revision, cancellation);
            return presentation;
        }, catalog.Snapshot, retainedCamera, token);
        RequireShadowkeySelection(selection, generation, revision, token);
        if (!adopted)
        {
            await preview.ClearAsync();
            RequireShadowkeySelection(selection, generation, revision, token);
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_NativeUnavailable");
            return;
        }
        preview.ApplyActivity();
        if (prepared.Scene.Animations.Count != 0)
        {
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_ClipsReady",
                selection.Slot, prepared.Scene.Animations.Count, selection.Skin);
        }
        else if (prepared.PlaybackIssue is { } reason)
        {
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_PlaybackUnavailable", reason);
        }
        else
        {
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_Ready",
                selection.Slot, selection.Frame, selection.Skin);
        }
    }

    /// <summary>Updates the decoded slot's still-frame and skin ranges and exposes its available playback modes.</summary>
    /// <param name="frames">Actual decoded frame count; zero for an unavailable record.</param>
    /// <param name="skins">Actual decoded alternative skin count; zero for an unavailable record.</param>
    /// <param name="canPlayClips">Whether the original slot supplies playable clips.</param>
    private void SetShadowkeyRanges(int frames, int skins, bool canPlayClips = false)
    {
        ShadowkeyFrame.Maximum = Math.Max(0, frames - 1);
        ShadowkeySkin.Maximum = Math.Max(0, skins - 1);
        ShadowkeyStillFrame.IsEnabled = canPlayClips;
        ShadowkeyStillFrame.Visibility = canPlayClips ? Visibility.Visible : Visibility.Collapsed;
        var showsFrame = !canPlayClips || ShadowkeyStillFrame.IsChecked == true;
        ShadowkeyFrame.Visibility = showsFrame ? Visibility.Visible : Visibility.Collapsed;
        ShadowkeyFrame.IsEnabled = showsFrame && frames > 1;
        ShadowkeySkin.IsEnabled = skins > 1;
    }

    /// <summary>Shows a Shadowkey request's failure and leaves no selectable range behind.</summary>
    /// <param name="failure">The failure, also reported to the diagnostic log.</param>
    private void ShowShadowkeyFailure(Exception failure)
    {
        _shadowkeyUpdatingOptions = true;
        try { SetShadowkeyRanges(0, 0); }
        finally { _shadowkeyUpdatingOptions = false; }
        RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_Failed", ShownMessage(failure.Message));
    }

    /// <summary>Also verifies the exact catalog, selection object and selected slot after asynchronous work.</summary>
    /// <param name="selection">The immutable options whose document may be adopted.</param>
    /// <param name="generation">The original source generation.</param>
    /// <param name="revision">The current request revision.</param>
    /// <param name="token">The source and selection lifetime.</param>
    private void RequireShadowkeySelection(ShadowkeyPackSelection selection, int generation, long revision,
        CancellationToken token)
    {
        RequireNativeDocumentCurrent(selection.Source.Snapshot, generation, revision, token);
        if (!ReferenceEquals(selection.Source, _shadowkeyCatalog) || !ReferenceEquals(selection, _shadowkeySelection) ||
            ShadowkeySlots.SelectedItem is not ShadowkeyModelPackEntry entry || entry.Index != selection.Slot)
            throw new OperationCanceledException(token);
    }

    /// <summary>Queues the failure display only for the exact slot whose adopted document failed to render.</summary>
    /// <param name="preview">The native document preview.</param>
    /// <param name="selection">The immutable selection supplied with the adopted document.</param>
    /// <param name="snapshot">The presenter's original borrowed source.</param>
    /// <param name="failure">The asynchronous presentation failure.</param>
    private void ShadowkeyPresentationFailed(AssetNativeDocumentPreview preview, ShadowkeyPackSelection selection,
        BrowserSnapshot snapshot, Exception failure)
    {
        if (!ReferenceEquals(selection, _shadowkeySelection) || !ReferenceEquals(selection.Source, _shadowkeyCatalog))
            return;
        preview.Report(failure);
        _ = preview.Queue(snapshot, (_, _) =>
        {
            RuntimeLocalization.SetText(NativeDocumentStatus, "Shadowkey_Failed", ShownMessage(failure.Message));
            return Task.CompletedTask;
        }, ShowShadowkeyFailure);
    }
}
