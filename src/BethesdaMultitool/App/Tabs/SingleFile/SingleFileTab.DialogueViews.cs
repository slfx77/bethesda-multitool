using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool;

/// <summary>Connects optional diagram links to the current record browser.</summary>
public sealed partial class SingleFileTab
{
    private EsmRecordScanResult? _dialogueViewsScan;
    private bool _supportsDialogueViews;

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
                !ReferenceEquals(SubTabView.SelectedItem, DialogueViewsTab)) { return; }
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
