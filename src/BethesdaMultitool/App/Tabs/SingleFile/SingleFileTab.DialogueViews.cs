using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool;

/// <summary>Connects optional diagram links to the current record browser.</summary>
public sealed partial class SingleFileTab
{
    private EsmRecordScanResult? _dialogueViewsScan;
    private bool _supportsDialogueViews;

    private void InitializeDialogueViews()
    {
        DialogueViewsSidecar.Initialize(MainWindow.Instance!.Localization, LoadPluginDialogueViewsAsync);
        DialogueViewsSidecar.PluginReferenceRequested += DialogueViews_PluginReferenceRequested;
    }

    /// <summary>Builds the plugin view only on request and retains the exact selected records during the read.</summary>
    private async Task<PluginDialogueViewSource?> LoadPluginDialogueViewsAsync(CancellationToken token)
    {
        PluginDialogueViewSource? result = null;
        await RunPaneOperationAsync(async () =>
        {
            var generation = _navAuthority.SourceGeneration;
            var primary = _session.FilePath;
            if (!_session.IsEsmFile || !_session.HasBrowsableRecords ||
                _session.AnalysisResult?.EsmRecords?.Game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout4)) return;

            await EnsureSemanticParseAsync();
            token.ThrowIfCancellationRequested();
            if (generation != _navAuthority.SourceGeneration) return;
            var selected = await _session.GetSelectedViewAsync();
            if (generation != _navAuthority.SourceGeneration ||
                (selected?.Records ?? _session.EffectiveRecords) is not { } records) return;

            var catalog = await Task.Run(() => PluginDialogueViewCatalog.Build(records, selected?.Index,
                primary is null ? null : Path.GetFileName(primary), token), token);
            token.ThrowIfCancellationRequested();
            if (generation != _navAuthority.SourceGeneration || !ReferenceEquals(records, _session.EffectiveRecords)) return;
            Func<uint, uint?> resolve = authored => authored;
            if (selected is { } view && primary is not null)
            {
                var path = Path.GetFullPath(primary);
                resolve = authored => DialogueViewRecordReference.Resolve(view.Order, view.Index, path, authored);
            }
            result = new(catalog, resolve);
        });
        return result;
    }

    /// <summary>The plugin graph publishes already mapped record IDs from the exact selected catalog.</summary>
#pragma warning disable S3168 // async void is required for UI event handlers
    private async void DialogueViews_PluginReferenceRequested(object? sender, uint formId)
#pragma warning restore S3168
    {
        try
        {
            if (DialogueViewsSidecar.CurrentPluginSource is null ||
                !ReferenceEquals(SubTabView.SelectedItem, DialogueViewsTab)) return;
            await NavigateToFormIdAsync(formId, pushHistory: !_isNavigating, requireExistingRecord: true, authoredId: formId);
        }
        catch (OperationCanceledException)
        {
            // Source replacement cancels navigation to a retired catalog.
        }
        catch (Exception exception)
        {
            LogNavigationFailure(exception);
        }
    }

    private bool SupportsDialogueViews(EsmRecordScanResult? scan)
    {
        if (!ReferenceEquals(scan, _dialogueViewsScan))
        {
            _dialogueViewsScan = scan;
            _supportsDialogueViews = scan is not null && (scan.Game == BethesdaGame.Skyrim ||
                scan.MainRecords.Any(record => record.RecordType == "DLVW"));
        }
        return _supportsDialogueViews;
    }

    /// <summary>
    ///     Navigates a selected sidecar reference only when its record exists in the opened record set: in the dialogue
    ///     index, or in the record browser's FormID index once that is built. A name map alone never admits a
    ///     reference (it holds the synthetic PlayerRef and runtime EditorIDs without records, and misses records with
    ///     no name); a reference to no record keeps the tab and the history and shows the sidecar's notice.
    /// </summary>
#pragma warning disable S3168 // async void is required for UI event handlers
    private async void DialogueViews_ReferenceRequested(object? sender, uint formId)
#pragma warning restore S3168
    {
        try
        {
            var ticket = _navAuthority.Begin();
            var diagram = DialogueViewsSidecar.CurrentDocument;
            var primary = _session.FilePath;
            var selected = await _session.GetSelectedViewAsync();
            if (!_navAuthority.MayPublish(ticket) || !ReferenceEquals(diagram, DialogueViewsSidecar.CurrentDocument) ||
                !DialogueViewsSidecar.IsXmlMode || !ReferenceEquals(SubTabView.SelectedItem, DialogueViewsTab)) { return; }
            uint? target = formId;
            if (selected is not null && primary is not null)
            {
                target = DialogueViewRecordReference.Resolve(selected.Order, selected.Index, Path.GetFullPath(primary), formId);
            }
            if (target is null)
            {
                DialogueViewsSidecar.ShowUnresolvedReference(formId);
                return;
            }
            await NavigateToFormIdAsync(target.Value, pushHistory: !_isNavigating, requireExistingRecord: true, authoredId: formId);
        }
        catch (OperationCanceledException)
        {
            // A cancelled stage is no failure: this navigation publishes nothing more.
        }
        catch (Exception exception)
        {
            LogNavigationFailure(exception);
        }
    }
}
