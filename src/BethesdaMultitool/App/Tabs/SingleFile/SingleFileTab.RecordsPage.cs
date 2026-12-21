using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Records;
using Slfx77.Multitool.WinUI.Workspaces;

namespace BethesdaMultitool;

/// <summary>
///     Explore &gt; Data &gt; Records on Shared's Records page (RECORDS-DESIGN.md): the record types, the table and the
///     record's panels read the Records tree through <see cref="BethesdaRecordSource" />. The record's buttons, the quest
///     page and the song and voice player are the old panel's own controls, moved onto the page when it is made; the
///     old tree and panel stay in the markup, collapsed, until the owner has tested the page.
/// </summary>
public sealed partial class SingleFileTab
{
    private const string QuestPageId = "quest";
    private const string AudioPageId = "audio";
    private const string DetailsPageId = "Details";
    private RecordsPage? _recordsPage;
    private BethesdaRecordSource? _recordSource;
    private (Border Quest, Border Audio)? _recordPageHosts;
    private long _recordsPageGeneration;
    private bool _lastRecordOfferedQuest;

    // Quest or Fields, as the person last chose on a quest record (the old Quest | Fields switch kept it): Quest at first.
    private bool _questPagePreferred = true;

    /// <summary>
    ///     Makes the Records page over the tree just published (the ESM and dump tree, or a save's), showing its first
    ///     type; a page made for an older tree or source is dropped.
    /// </summary>
    private async Task ShowRecordsPageAsync()
    {
        if (_esmBrowserTree is not { } tree)
        {
            return;
        }

        var generation = ++_recordsPageGeneration;
        var sourceGeneration = _navAuthority.SourceGeneration;
        await RetireRecordsPageAsync(_recordsPage);
        _recordsPage = null;
        _recordSource = null;

        // The worker's inputs, captured on the UI thread (EffectiveResolver enumerates the UI thread's load order).
        var records = _session.EffectiveRecords;
        var resolver = _session.EffectiveResolver;
        var placements = _placementIndex;
        var usage = _usageIndex;
        var races = _raceLookup;
        var factions = _factionMembersIndex;
        var words = Strings.Display.Catalog;
        var catalog = new RecordsPageCatalog([.. tree], category => EsmBrowserTreeBuilder.LoadCategoryChildren(category, words),
            type => EsmBrowserTreeBuilder.LoadRecordTypeChildren(type, records, resolver, placements, usage, races, factions,
                words));
        // Shared retains these hosts inside its ScrollViewers, even when a tab is hidden. Each page gets
        // fresh hosts so the reusable Bethesda controls can move without relying on the scroll template.
        var questHost = new Border();
        var audioHost = new Border();
        WorkspacePage[] pages =
        [
            new(QuestPageId, "Records_QuestModeQuest.Text", questHost),
            new(AudioPageId, "Records_AudioPage", audioHost)
        ];
        var source = new BethesdaRecordSource(catalog, new RecordsPageHost(this, words, pages),
            records?.Game ?? BethesdaGame.Unknown, resolver,
            formId => placements is null ? null : placements.GetValueOrDefault(formId)?.Count ?? 0);
        RecordsPage page;
        try
        {
            page = await RecordsPage.CreateAsync(source, MainWindow.Instance!.Localization);
        }
        catch (Exception failure) when (failure is InvalidOperationException or ArgumentException)
        {
            Core.Diagnostics.Logger.Instance.Error("[Records] page not made: {0}: {1}", failure.GetType().Name,
                failure.Message);
            return;
        }

        if (generation != _recordsPageGeneration || sourceGeneration != _navAuthority.SourceGeneration)
        {
            await page.DisposeAsync();
            return;
        }

        _recordPageHosts = (questHost, audioHost);
        questHost.Child = QuestPageSlot;
        audioHost.Child = MusicRecordPanel;
        _recordsPage = page;
        _recordSource = source;
        page.RecordShown += OnRecordsPageRecordShown;
        page.View.PanelPicked += OnRecordsPanelPicked;
        RecordsPageSlot.Content = page.View;
        // The page showed its first record while it was made, before this tab listened.
        if (source.LastShown is { } first)
        {
            PublishAsNavigation(() => ShowPageRecord(first));
        }
    }

    /// <summary>Drops the Records page (a new source, a reset, a load-order change); the tree's next publish makes another.</summary>
    private void CloseRecordsPage()
    {
        ++_recordsPageGeneration;
        var page = _recordsPage;
        _recordsPage = null;
        _recordSource = null;
        _lastRecordOfferedQuest = false;
        RecordsPageSlot.Content = null;
        _ = RetireRecordsPageAsync(page);
    }

    /// <summary>The tab's close: no page is made after this, and the one shown retires (its source and its view).</summary>
    private Task RetireRecordsPageForCloseAsync()
    {
        ++_recordsPageGeneration;
        var page = _recordsPage;
        _recordsPage = null;
        _recordSource = null;
        return RetireRecordsPageAsync(page);
    }

    /// <summary>
    ///     Takes the tab's own controls back from a page (they move onto the next) and disposes it; the page's view
    ///     keeps no control of the tab after this.
    /// </summary>
    private async Task RetireRecordsPageAsync(RecordsPage? page)
    {
        foreach (var control in RecordCommandButtons())
        {
            DetachFromParent(control);
        }

        if (_recordPageHosts is { } hosts)
        {
            // A hidden or unloaded element may report no parent while its Content is still assigned.
            hosts.Quest.Child = null;
            hosts.Audio.Child = null;
            _recordPageHosts = null;
        }
        else
        {
            DetachFromParent(QuestPageSlot);
            DetachFromParent(MusicRecordPanel);
        }
        if (page is null)
        {
            return;
        }

        page.RecordShown -= OnRecordsPageRecordShown;
        page.View.PanelPicked -= OnRecordsPanelPicked;
        await page.DisposeAsync();
    }

    private Button[] RecordCommandButtons() => [ViewNpcButton, ViewWorldspaceButton, ViewInWorldButton, ViewLayoutButton];

    /// <summary>Takes a control out of the panel, content control or border that holds it.</summary>
    private static void DetachFromParent(FrameworkElement control)
    {
        switch (control.Parent)
        {
            case Panel panel:
                panel.Children.Remove(control);
                break;
            case ContentControl holder when ReferenceEquals(holder.Content, control):
                holder.Content = null;
                break;
            case Border border when ReferenceEquals(border.Child, control):
                border.Child = null;
                break;
        }
    }

    private void OnRecordsPageRecordShown(object? sender, WorkspaceRecord? record)
    {
        if (ReferenceEquals(sender, _recordsPage))
        {
            ShowPageRecord(record);
        }
    }

    /// <summary>
    ///     The person opened another page of a quest record's pane: Quest or Details (the old switch's Fields) is the
    ///     choice the next quest record opens on; Links and Columns leave it as it was.
    /// </summary>
    private void OnRecordsPanelPicked(object? sender, string page)
    {
        if (!ReferenceEquals(sender, _recordsPage?.View) || !_lastRecordOfferedQuest)
        {
            return;
        }

        if (page == QuestPageId)
        {
            _questPagePreferred = true;
        }
        else if (page == DetailsPageId)
        {
            _questPagePreferred = false;
        }
    }

    /// <summary>
    ///     What the tab keeps for the record the page shows: the selection the window's history and the record buttons
    ///     read, the quest page and the player; a record the user picked (not a navigation) is pushed on the history.
    /// </summary>
    private void ShowPageRecord(WorkspaceRecord? record)
    {
        var node = record is null ? null : _recordSource?.Node(record.Id);
        if (node is null)
        {
            _selectedBrowserNode = null;
            _questDetails?.Leave();
            MusicRecordPanel.Leave();
            return;
        }

        if (!_isNavigating && _selectedBrowserNode is { NodeType: "Record" } previous && !ReferenceEquals(previous, node))
        {
            PushUnifiedNav();
        }

        _selectedBrowserNode = node;
        // A failed link's message belongs to the record it was made from.
        RecordsErrorBar.IsOpen = false;
        _questDetails?.Select(node);
        MusicRecordPanel.Select(node.DataObject);
        // A quest record opens on the person's last choice of Quest or Fields (Quest at first), as the old switch did;
        // between two quest records the open page stays.
        var offersQuest = _questDetails?.Offers(node) == true;
        if (offersQuest && !_lastRecordOfferedQuest && _questPagePreferred)
        {
            _recordsPage?.View.ShowPanel(QuestPageId);
        }

        _lastRecordOfferedQuest = offersQuest;
    }

    /// <summary>
    ///     Opens a record of the current tree on the page under <paramref name="ticket" />: its type is read when needed,
    ///     then the page selects it (the page's own history records it; the window's is the navigation's).
    /// </summary>
    private async Task<RecordNavigationOutcome> RevealOnPageAsync(EsmBrowserNode target, RecordNavigationTicket ticket)
    {
        if (!_navAuthority.MayPublish(ticket))
        {
            return RecordNavigationOutcome.Superseded;
        }

        if (_recordsPage is not { } page || _recordSource is not { } source ||
            !new RecordTreeSurface(this, null).TryFindParents(target, out _, out var typeNode) || typeNode is null)
        {
            return RecordNavigationOutcome.PanelOnly;
        }

        var id = await source.IdentityAsync(typeNode, target);
        if (!_navAuthority.MayPublish(ticket) || !ReferenceEquals(page, _recordsPage))
        {
            return RecordNavigationOutcome.Superseded;
        }

        if (id is null)
        {
            return RecordNavigationOutcome.PanelOnly;
        }

        await PublishAsNavigationAsync(() => page.OpenAsync(id));
        return RecordNavigationOutcome.Revealed;
    }

    /// <summary>
    ///     A FormID link that names several placements (one per occurrence): All types lists every record whose FormID
    ///     holds it, so the user picks one, as the tree's search did; the bar says why.
    /// </summary>
    private async Task ShowOccurrencesOnPageAsync(uint formId)
    {
        if (_recordsPage is not { } page)
        {
            return;
        }

        var hex = "0x" + formId.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
        page.View.SearchText = hex;
        await PublishAsNavigationAsync(page.ShowAllAsync);
        RecordsErrorBar.IsOpen = false;
        RecordsErrorBar.Severity = InfoBarSeverity.Informational;
        RecordsErrorBar.Message = Strings.GetFormat("Records_ChooseOccurrence", hex);
        RecordsErrorBar.IsOpen = true;
    }

    /// <summary>Runs an asynchronous publication with the navigation flag set, restoring the flag afterwards.</summary>
    private async Task PublishAsNavigationAsync(Func<Task> publish)
    {
        var previous = _isNavigating;
        _isNavigating = true;
        try
        {
            await publish();
        }
        finally
        {
            _isNavigating = previous;
        }
    }

    /// <summary>
    ///     A file field that names no file the source holds: the bar says so (Records_AssetUnavailable), as the old
    ///     row's own line did.
    /// </summary>
    private void ShowRecordAssetUnavailable()
    {
        RecordsErrorBar.IsOpen = false;
        RecordsErrorBar.Severity = InfoBarSeverity.Warning;
        RecordsErrorBar.Message = Strings.Get("Records_AssetUnavailable");
        RecordsErrorBar.IsOpen = true;
    }

    /// <summary>
    ///     The tab as the record source needs it: the panel callbacks of the old property panel, one place. A record
    ///     built after a language change reads the new language; a save is read with the language of the tree it lists.
    /// </summary>
    private sealed class RecordsPageHost(SingleFileTab tab, IStringCatalog treeWords, IReadOnlyList<WorkspacePage> pages)
        : IRecordsPageHost
    {
        private BethesdaGame Game => tab._session.SemanticResult?.Game ?? BethesdaGame.Unknown;

        public IStringCatalog Words => Strings.Display.Catalog;

        public IReadOnlyList<WorkspacePage> Pages => pages;

        public bool IsFormIdNavigable(uint formId) => tab.IsFormIdNavigable(formId);

        // A file field is a link only while Assets can open it (the old row asked RecordAssets for its link).
        public AssetNodeKind? AssetKind(string label, string value) =>
            tab.RecordAssets is null ? null : RecordAssetPath.FromField(label, value, Game)?.Kind;

        public bool CanViewOffset(EsmBrowserNode node) => tab.CanViewDumpOffset(node);

        public string Caption(EsmBrowserNode node)
        {
            var words = Words;
            var kind = node.DataObject is ClassicSaveSlotRecord
                ? words.GetString("ClassicSave_BrowserKind")
                : RecordNamesGame.KindOf(RecordSignatureOf(node.DataObject), tab._session.EffectiveRecords);
            // The kind line, then the FormID after the same separator, as the design's record head reads.
            var line = PanelRowRules.KindLine(kind, node.EditorId, node.DisplayName, words);
            return PanelRowRules.KindLine(line, node.FormIdHex, null, words) ?? string.Empty;
        }

        public UIElement[] Commands(EsmBrowserNode node)
        {
            var shown = new List<Button>(4);
            if (node.DataObject is NpcRecord && tab._session.HasEsmRecords)
            {
                shown.Add(tab.ViewNpcButton);
            }

            if (node.DataObject is WorldspaceRecord)
            {
                shown.Add(tab.ViewWorldspaceButton);
            }

            if (tab.HasWorldPlacements(node))
            {
                shown.Add(tab.ViewInWorldButton);
            }

            if (tab.FindRecordLayout(WorldRecordId(node)) is not null)
            {
                shown.Add(tab.ViewLayoutButton);
            }

            foreach (var button in shown)
            {
                DetachFromParent(button);
                button.Visibility = Visibility.Visible;
            }

            return [.. shown];
        }

        public bool ShowsPage(EsmBrowserNode node, string page) => page switch
        {
            QuestPageId => tab._questDetails?.Offers(node) == true,
            AudioPageId => tab.MusicRecordPanel.Offers(node.DataObject),
            _ => false
        };

        public List<EsmPropertyEntry>? ReadSave(ClassicSaveSlotRecord slot)
        {
            try
            {
                return slot.ReadRows(treeWords.GetString);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                                              or ArgumentException or OverflowException or NotSupportedException)
            {
                Core.Diagnostics.Logger.Instance.Warn("Could not read save {0}: {1}", slot.SavePath, error.Message);
                return null;
            }
        }

        public async Task OpenLinkAsync(object target)
        {
            switch (target)
            {
                case RecordFormLink form:
                    tab.NavigateToFormId(form.FormId);
                    break;
                // "Open all {0} in the Dialogue tab" goes through the record navigation, which routes a dialogue record
                // to the Dialogue tab and records the origin (P3-0's ruling S1).
                case RecordDialogueLink dialogue:
                    tab.NavigateToFormId(dialogue.FormId);
                    break;
                case RecordCellLink cell:
                    await tab._tasks.RunExclusiveAsync("populate-worldmap", tab.PopulateWorldMapAsync);
                    tab.NavigateToCellInWorldMap(cell.CellFormId);
                    tab.TrySelectSubTab(AnalysisSubTab.World);
                    break;
                case RecordAssetLink asset when tab.RecordAssets is { } assets:
                    if (!await assets.OpenAsync(asset.Label, asset.Value, Game, asset.MusicRecord))
                    {
                        tab.ShowRecordAssetUnavailable();
                    }

                    break;
                case PapyrusScriptLink script:
                    await tab.OpenPapyrusScriptAsync(script);
                    break;
                case RecordOffsetLink:
                    tab.GoToSelectedRecordOffset();
                    break;
            }
        }

        public FrameworkElement? Picture(RecordAssetLink link) => tab.RecordAssets?.Detail(link.Label, link.Value, Game, link.MusicRecord);
    }
}
