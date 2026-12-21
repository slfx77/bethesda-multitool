using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Layouts;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Layouts;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>Hosts the existing rich record and world views inside the shared Explore workspace.</summary>
public sealed partial class SingleFileTab
{
    private Core.Vfs.InstallerPluginSource? _mountedPlugin;
    private BrowserSnapshot? _layoutSource;
    private RecordCollection? _layoutRecords;
    private (LayoutEntry Entry, int Page)? _layoutBeforeSourceChange;
    private LayoutCatalog _layoutsCatalog = LayoutCatalog.Empty;
    private FalloutTerminalLayoutsView? _terminalLayouts;
    private bool HasLayouts => _layoutsCatalog.Entries.Count > 0 || _terminalLayouts?.HasEntries == true;
    private (LayoutEntry Entry, int Page)? CurrentLayout => _terminalLayouts?.Current ?? LayoutsPanel.Current;
    private bool _exploreHost;
    private bool _recoveryHost;
    private bool _exploreMaps;
    private bool _presentationActive = true;
    private Grid? _exploreTabStrip;
    private AnalysisSubTab _lastExploreDataTab = AnalysisSubTab.Summary;
    private QuestRecordDetails? _questDetails;
    private (RecordCollection Records, DialogueQuestTopicIndex Index)? _questViewTopics;
    private (uint QuestFormId, RecordNavigationTicket Ticket)? _pendingQuestOpen;

    internal event EventHandler<(string Path, long Offset)>? DumpOffsetRequested;

    private AnalysisResult? _linkedExploreDump;
    internal bool HasLinkedExploreDump => _linkedExploreDump is not null && ReferenceEquals(_analysisResult, _linkedExploreDump);

    internal Task SyncExploreDumpAsync(SingleFileTab explore, bool visible, long? offset, Func<bool> current) =>
        RunPaneOperationAsync(async () =>
        {
            if (!current() || IsBusy) return;
            var dump = visible ? explore.ExploreDumpAnalysis : null;
            if (!ReferenceEquals(dump, _analysisResult))
            {
                if (dump is null && !HasLinkedExploreDump) return;
                await _tasks.CancelAllAndDrainAsync();
                if (!current() || IsBusy || (visible && !ReferenceEquals(dump, explore.ExploreDumpAnalysis))) return;
                _navAuthority.RenewSource();
                _statusOwner?.RenewSource();
                ResetSubTabs();
                _allCarvedFiles.Clear();
                _carvedFiles.ReplaceAll([]);
                _analysisResult = null;
                _lastInputPath = dump?.FilePath ?? string.Empty;
                MinidumpPathTextBox.Text = _lastInputPath;
                if (dump is null)
                {
                    ConfigureSubTabsForFileType(AnalysisFileType.Unknown);
                    UpdateButtonStates();
                    return;
                }
                _session.Open(dump.FilePath, dump, AnalysisFileType.Minidump);
                _analysisResult = _linkedExploreDump = dump;
                _session.SemanticResult = explore._session.SemanticResult;
                _session.CoverageResult = explore._session.CoverageResult;
                _session.Resolver = explore._session.Resolver;
                _session.RuntimeMeshes = dump.RuntimeMeshes;
                _session.RuntimeTextures = dump.RuntimeTextures;
                _session.SceneGraphMap = dump.SceneGraphMap;
                ConfigureSubTabsForFileType(AnalysisFileType.Minidump);
                UpdateFileInfoCard();
                RefreshRawFileTable(force: true);
                HexViewer.DeferData(dump.FilePath, dump, _session.Accessor!);
                if (_session.CoverageResult is { Error: null } coverage)
                    await HexViewer.AddCoverageGapRegionsAsync(coverage, dump.RecoverableGapCandidates);
                TrySelectSubTab(AnalysisSubTab.RawView);
                UpdateButtonStates();
            }
            if (dump is null) return;
            if (offset.HasValue) TrySelectSubTab(AnalysisSubTab.RawView);
            if (ReferenceEquals(SubTabView.SelectedItem, RawViewTab))
            {
                await HexViewer.EnsureDataLoadedAsync();
                if (current() && ReferenceEquals(dump, _analysisResult) && offset is >= 0 && offset < dump.FileSize)
                    HexViewer.ShowSourceByte(offset.Value);
            }
        });

    internal event EventHandler<bool>? ExploreMapSelected;
    internal event EventHandler<bool>? BusyChanged;
    internal bool IsBusy => _pipelinePhase != AnalysisPipelinePhase.Idle;
    internal AnalysisFileType SourceType => _session.FileType;
    internal BethesdaGame AnalyzedGame => _session.SemanticResult?.Game ?? BethesdaGame.Unknown;

    internal AnalysisResult? ExploreDumpAnalysis => SourceType == AnalysisFileType.Minidump ? _analysisResult : null;
    internal RecordAssetLinks? RecordAssets { get; set; }

    /// <summary>
    ///     Stops and clears everything in the pane that plays or reads the browse source: record asset links, the
    ///     dialogue audio panel, the music record panel and the Layouts tab's pages. The source is replaced after it.
    /// </summary>
    internal async Task ClearExploreMediaAsync()
    {
        _layoutBeforeSourceChange ??= CurrentLayout;
        _layoutSource = null;
        UpdateLayoutViews();
        RecordAssets?.SetSource(null);
        if (RecordAssets is not null) await RecordAssets.StopAudioAsync();
        await DialogueAudioPanel.ClearAsync();
        await MusicRecordPanel.ClearAsync();
    }

    /// <summary>Suspends the retained pane's viewers without retiring its source, scene or camera.</summary>
    /// <param name="active">Whether the owning workspace currently presents this pane.</param>
    internal void SetPresentationActive(bool active)
    {
        if (_retirement?.IsStopping == true)
        {
            return;
        }

        _presentationActive = active;
        UpdatePresentationActivity();
    }

    /// <summary>Combines outer workspace activity with the selected sub-tab, including delayed publications.</summary>
    private void UpdatePresentationActivity()
    {
        // SelectionChanged can fire while InitializeComponent is still assigning named children.
        if (NpcSceneViewer is null || DialogueAudioPanel is null || WorldView3DControl is null)
        {
            return;
        }

        var selected = SubTabView.SelectedItem;
        if ((!_presentationActive || !ReferenceEquals(selected, DataBrowserTab)) && RecordAssets is { IsPlaying: true } links)
            _ = links.StopAudioAsync();
        var actorsActive = _presentationActive && ReferenceEquals(selected, NpcBrowserTab);
        NpcSceneViewer.SetPresentationActive(actorsActive);
        _classicActorMeshViewer?.SetPresentationActive(actorsActive &&
            ClassicActorPanel.MeshHost.Visibility == Visibility.Visible);
        ClassicActorPanel.SetPresentationActive(actorsActive && ClassicActorPanel.Visibility == Visibility.Visible);
        _actorGallery?.SetPresentationActive(actorsActive);
        DialogueAudioPanel.SetPresentationActive(_presentationActive && ReferenceEquals(selected, DialogueViewerTab));
        _reportView?.SetPresentationActive(_presentationActive && ReferenceEquals(selected, ReportsTab));
        var mapActive = _presentationActive && ReferenceEquals(selected, WorldMapTab);
        WorldView3DControl.SetPresentationActive(mapActive);
        if (_worldProgressActive != mapActive)
        {
            _worldProgressActive = mapActive;
            RefreshWorldProgress();
        }
    }

    /// <summary>Identifies the authored Dialogue Views tab whose picker and states work without a record source.</summary>
    internal bool IsStandaloneDialogueViewSelected =>
        _exploreHost && ReferenceEquals(SubTabView.SelectedItem, DialogueViewsTab);

    /// <summary>Forwards retained tab selection so Explore can project its record-only empty state.</summary>
    internal event SelectionChangedEventHandler ExploreSelectionChanged
    {
        add => SubTabView.SelectionChanged += value;
        remove => SubTabView.SelectionChanged -= value;
    }

    /// <summary>Reformats retained presentation values without repeating analysis or changing the active scene.</summary>
    internal void RefreshLocalization()
    {
        RefreshActorDetailsText();
        _ = CompatibilityViewerLocalization.RefreshAsync(NpcModelViewer, "Viewer_SelectNpc");
        _terminalLayouts?.RefreshLocalization();
    }

    /// <summary>Configures this instance as an Explore document or an independent recovery document.</summary>
    internal void ConfigureWorkspaceHost(bool recovery)
    {
        _exploreHost = !recovery;
        _recoveryHost = recovery;
        // Recovery opens a file without reading it, so its Overview names the Analyze step (review of build 18).
        if (recovery) RuntimeLocalization.SetText(SummaryPlaceholder, "Empty_AnalyzeForSummary");
        DocumentLayout.Padding = new Thickness(recovery ? 16 : 0);
        SourceInputPanel.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        ToolOptionsPanel.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        ToolOptionsColumn.MinWidth = recovery ? 220 : 0;
        ToolOptionsColumn.Width = new GridLength(recovery ? 280 : 0);
        ToolOptionsSplitterColumn.Width = new GridLength(recovery ? 8 : 0);
        ToolOptionsSplitter.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        LoadOrderButton.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        LoadOrderStatusText.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        ConfigureSubTabsForFileType(_session.FileType);
        UpdateExploreTabStrip();
    }

    /// <summary>
    ///     Gives Data &gt; Records its Daggerfall quest page (a DQST record's Quest | Fields switch,
    ///     <see cref="QuestRecordDetails" />), prepared through Explore's quest preview service, and the Quest view of
    ///     a QUST record of Oblivion, Fallout 3 or New Vegas behind the same switch; once, Explore host only (a
    ///     recovery document never gets a quest page).
    /// </summary>
    /// <param name="previews">Explore's preview services.</param>
    /// <param name="relay">Explore's relay for place and movie links.</param>
    /// <param name="mapsAvailable">Whether Explore &gt; Maps can show the source's world now.</param>
    internal void ConfigureQuestPages(DaggerfallQuestPreviewOwner previews,
        Func<DaggerfallQuestRelayRequest, DaggerfallQuestRelayOutcome> relay, Func<bool> mapsAvailable)
    {
        ArgumentNullException.ThrowIfNull(previews);
        ArgumentNullException.ThrowIfNull(relay);
        ArgumentNullException.ThrowIfNull(mapsAvailable);
        if (!_exploreHost || _questDetails is not null) return;
        _questDetails = new QuestRecordDetails(new QuestRecordParts(QuestModeSelector, QuestModeQuestItem,
                QuestModeFieldsItem, RecordFieldsHost, QuestPageSlot), previews, relay, mapsAvailable, NavigateToFormId,
            new QuestSummaryRoutes(BuildQuestSummary, QuestViewStrings, OpenQuestInDialogue));
    }

    /// <summary>
    ///     The Quest view of a record node's data (QuestSummaryBuilder): null unless it is a QUST of Oblivion,
    ///     Fallout 3 or New Vegas whose record holds stage log entries (QuestSummaryBuilder.Offers: a memory dump's
    ///     runtime quest has none and keeps Fields only). The speakers and the topic count come from the Quest
    ///     picker's index: the Dialogue tab's when it has built one, else one built here from the records' dialogue
    ///     tree and kept for these records, so the view is the same before and after the Dialogue tab is opened.
    /// </summary>
    private QuestSummary? BuildQuestSummary(object? dataObject)
    {
        if (_session.EffectiveRecords is not { } records || _session.EffectiveResolver is not { } resolver ||
            QuestSummaryBuilder.TrySource(dataObject, records.Game, resolver) is not { } source ||
            !QuestSummaryBuilder.Offers(source))
        {
            return null;
        }

        var context = new ResponseWhenContext(records.Game, resolver, ConditionDisplayContext.From(records, resolver),
            QuestViewStrings(), null, null);
        var group = QuestViewTopicIndex(records)?.Find(source.FormId);
        return QuestSummaryBuilder.Build(source, context, QuestSummaryBuilder.SpeakersOf(source, group),
            group?.Topics.Count);
    }

    /// <summary>
    ///     The Quest picker's index for the Quest view: the session's once the Dialogue tab built it, else one built
    ///     from these records' dialogue tree (as the Dialogue tab builds it) and cached until the records change.
    /// </summary>
    private DialogueQuestTopicIndex? QuestViewTopicIndex(RecordCollection records)
    {
        if (_session.DialogueQuestTopics is { } shown)
        {
            return shown;
        }

        if (_questViewTopics is { } cached && ReferenceEquals(cached.Records, records))
        {
            return cached.Index;
        }

        if (records.DialogueTree is not { } tree)
        {
            return null;
        }

        var index = DialogueQuestTopicIndex.Build(tree, records.Game);
        _questViewTopics = (records, index);
        return index;
    }

    /// <summary>The display language, as the Dialogue tab reads it.</summary>
    private static IStringCatalog QuestViewStrings() =>
        MainWindow.Instance?.DisplayLanguage ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);

    /// <summary>
    ///     The Quest view's "Open in the Dialogue tab", under the navigation authority as a record link is (fix list
    ///     M2): a ticket is taken at the click (a record link still waiting loses its authority), the origin, this
    ///     record, is pushed with the ticket's source generation, and the Dialogue tab is selected. The quest shown is
    ///     the LAST one asked for (S1): when the tab must be built first, the posted continuation reads the pending
    ///     request and publishes only while its ticket may (no newer navigation, same source) and the post was not
    ///     cancelled. Showing it is P3-1's SelectDialoguePickerQuest (S4): the picker by quest, its search cleared,
    ///     the quest selected and expanded, the conversation pane empty.
    /// </summary>
    private void OpenQuestInDialogue(uint questFormId)
    {
        var ticket = _navAuthority.Begin();
        if (CaptureCurrentLocation() is { } origin)
        {
            _navHistory.Push(origin, ticket.SourceGeneration);
            UpdateUnifiedNavButtons();
        }

        TrySelectSubTab(AnalysisSubTab.Dialogue);
        _pendingQuestOpen = (questFormId, ticket);
        if (_session.DialogueViewerPopulated)
        {
            _ = PublishQuestOpenAsync();
            return;
        }

        if (_session.SemanticResult is null)
        {
            _pendingQuestOpen = null;
            return;
        }

        _tasks.Post("open-quest-dialogue", async openToken =>
        {
            await _tasks.RunExclusiveAsync("populate-dialogue", PopulateDialogueViewerAsync);
            if (!openToken.IsCancellationRequested)
            {
                await PublishQuestOpenAsync();
            }
        });
    }

    /// <summary>
    ///     Shows the pending quest in the Dialogue tab (P3-1's ShowDialoguePickerQuestAsync, expand: true) when its
    ///     ticket may still publish and the tab is built; forgets the request either way. The authority is asked
    ///     before the call and again inside it (mayContinue), after P3-1's bounded wait for the picker's rebuild and
    ///     before its pane clear and selection: a navigation begun during that wait makes it clear and select
    ///     nothing. A false return (no quest node, or the gate closed) changes nothing more here.
    /// </summary>
    private async Task PublishQuestOpenAsync()
    {
        if (_pendingQuestOpen is not { } pending)
        {
            return;
        }

        _pendingQuestOpen = null;
        if (!_navAuthority.MayPublish(pending.Ticket) || !_session.DialogueViewerPopulated)
        {
            return;
        }

        try
        {
            await ShowDialoguePickerQuestAsync(pending.QuestFormId, expand: true,
                () => _navAuthority.MayPublish(pending.Ticket));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogNavigationFailure(exception);
        }
    }

    /// <summary>Selects Data or Maps through the existing TabView content and render-surface lifecycle.</summary>
    internal void ShowExploreMaps(bool maps)
    {
        if (!_exploreHost || _exploreMaps == maps) return;
        if (maps && SubTabOf(SubTabView.SelectedItem as Microsoft.UI.Xaml.Controls.TabViewItem) is { } tab)
            _lastExploreDataTab = tab;
        _exploreMaps = maps;
        ConfigureSubTabsForFileType(_session.FileType);
        if (!maps) TrySelectSubTab(_lastExploreDataTab);
        UpdateExploreTabStrip();
    }

    /// <summary>Hides only the redundant Maps strip after the TabView template has been applied.</summary>
    private void ExploreSubTabView_Loaded(object sender, RoutedEventArgs args)
    {
        UpdateExploreTabStrip();
        if (_exploreTabStrip is null)
        {
            SubTabView.LayoutUpdated -= ExploreSubTabView_LayoutUpdated;
            SubTabView.LayoutUpdated += ExploreSubTabView_LayoutUpdated;
        }
    }

    /// <summary>Retires the template lookup when the owning view is unloaded.</summary>
    private void ExploreSubTabView_Unloaded(object sender, RoutedEventArgs args)
    {
        SubTabView.LayoutUpdated -= ExploreSubTabView_LayoutUpdated;
        _exploreTabStrip = null;
    }

    /// <summary>Retries only until the current TabView has created its template parts.</summary>
    private void ExploreSubTabView_LayoutUpdated(object? sender, object args) => UpdateExploreTabStrip();

    /// <summary>Preserves selected-content ownership while collapsing the pinned WinUI template's Auto strip row.</summary>
    private void UpdateExploreTabStrip()
    {
        if (_exploreTabStrip is null && VisualTreeHelper.GetChildrenCount(SubTabView) > 0 &&
            VisualTreeHelper.GetChild(SubTabView, 0) is Grid templateRoot &&
            templateRoot.Children.OfType<ContentPresenter>().Any(child => child.Name == "TabContentPresenter"))
        {
            // WinUI 2.3.6: these are sibling parts in Auto,* rows. Do not search nested map controls.
            _exploreTabStrip = templateRoot.Children.OfType<Grid>()
                .FirstOrDefault(child => child.Name == "TabContainerGrid");
        }
        if (_exploreTabStrip is not { } strip) return;
        // As Shared's DataTabStrip: the platform keeps 8 free before the first tab for edge lines this style does not
        // draw, so the tabs' list moves 8 left and the first tab's text stands at the panes' 12 DIP inset.
        if (FindDescendant<Microsoft.UI.Xaml.Controls.Primitives.TabViewListView>(strip) is { } tabs)
        {
            tabs.Margin = new Thickness(-8, 0, 0, 0);
        }

        var visibility = _exploreHost && _exploreMaps ? Visibility.Collapsed : Visibility.Visible;
        if (strip.Visibility != visibility) strip.Visibility = visibility;
        SubTabView.LayoutUpdated -= ExploreSubTabView_LayoutUpdated;
    }

    /// <summary>Shares Explore's browse source with music records and the Shared Layouts pane.</summary>
    internal void AttachMusicRecordSource(BrowserSnapshot snapshot)
    {
        MusicRecordPanel.SetSource(snapshot);
        _layoutSource = snapshot;
        var offered = HasLayouts;
        UpdateLayoutViews();
        if (HasLayouts != offered)
        {
            ConfigureSubTabsForFileType(_session.FileType);
        }
        if (_layoutBeforeSourceChange is { } previous)
        {
            _layoutBeforeSourceChange = null;
            ShowLayout(previous.Entry, previous.Page);
        }
    }

    private void RefreshLayouts()
    {
        var offered = HasLayouts;
        SetLayoutRecords(_session.EffectiveRecords);
        if (HasLayouts != offered)
        {
            ConfigureSubTabsForFileType(_session.FileType);
        }
    }

    private void SetLayoutRecords(RecordCollection? records)
    {
        if (ReferenceEquals(records, _layoutRecords))
        {
            return;
        }

        _layoutsCatalog = DaggerfallBookLayouts.CreateCatalog(records);
        _layoutRecords = records;
        _layoutBeforeSourceChange = null;
        UpdateLayoutViews();
    }

    private void UpdateLayoutViews()
    {
        LayoutsPanel.SetSource(_layoutSource, _layoutsCatalog);
        if (_layoutSource is not null && FalloutTerminalLayoutsView.CanShow(_layoutRecords))
        {
            if (_terminalLayouts is null)
            {
                _terminalLayouts = new FalloutTerminalLayoutsView(MainWindow.Instance!.Localization, NavigateToFormId);
                _terminalLayouts.EntryChanging += OnTerminalLayoutChanging;
                TerminalLayoutsHost.Content = _terminalLayouts.Workspace;
            }

            _terminalLayouts.SetRecords(_layoutRecords);
            TerminalLayoutsHost.Visibility = Visibility.Visible;
            LayoutsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        _terminalLayouts?.SetRecords(null);
        TerminalLayoutsHost.Visibility = Visibility.Collapsed;
        LayoutsPanel.Visibility = Visibility.Visible;
    }

    private LayoutEntry? FindRecordLayout(uint formId) =>
        _terminalLayouts?.FindForRecord(formId) ?? _layoutsCatalog.FindForRecord(DaggerfallBookLayouts.RecordKey(formId));

    private void ShowLayout(LayoutEntry entry, int page)
    {
        if (_terminalLayouts?.Show(entry, page) != true)
        {
            LayoutsPanel.Show(entry, page);
        }
    }

    private void OnTerminalLayoutChanging(object? sender, EventArgs args) => PushUnifiedNav();

    private void DisposeTerminalLayouts()
    {
        if (_terminalLayouts is { } layouts)
        {
            layouts.EntryChanging -= OnTerminalLayoutChanging;
            layouts.Dispose();
        }
    }

    /// <summary>Quiesces derived work before clearing the previous Explore document.</summary>
    internal async Task ClearExploreSourceAsync(bool preserveLoadOrder = false)
    {
        if (IsBusy) throw new InvalidOperationException("Wait for the current analysis to finish.");
        _statusOwner?.RenewSource();
        _navAuthority.RenewSource();
        await ClearExploreMediaAsync();
        // The quest page's preparation reads this source: cancel and drain every run (new ones are refused meanwhile)
        // before the records, and on a replacement the source, go.
        if (_questDetails is { } quest) await quest.ResetAsync();
        await _tasks.CancelAllAndDrainAsync();
        await CancelNpcViewerLoadAndDrainAsync();
        _carvedFiles.ReplaceAll([]);
        _allCarvedFiles.Clear();
        HexViewer.Clear();
        ResetSubTabs();
        _analysisResult = null;
        _mountedPlugin = null;
        MinidumpPathTextBox.Text = string.Empty;
        if (!preserveLoadOrder)
        {
            _pendingLoadOrderEntries = null;
            _pendingSubtitleCsvPath = null;
        }
        ConfigureSubTabsForFileType(AnalysisFileType.Unknown);
        UpdateButtonStates();
    }

    /// <summary>Loads a selected record source through the existing analysis pipeline.</summary>
    internal async Task LoadExploreSourceAsync(string path, CancellationToken cancellationToken, bool autoOpen = false,
        Core.Vfs.InstallerPluginSource? mounted = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _mountedPlugin = mounted;
        MinidumpPathTextBox.Text = path;
        UpdateButtonStates();
        var requested = autoOpen ? ResolveAutoOpenTab() : null;
        if (requested is { } tab) TrySelectSubTab(tab);
        await AnalyzeCurrentSourceAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (requested is { } view) await AutoOpenRequestedViewAsync(view, cancellationToken);
    }

    /// <summary>
    ///     Back to a Data quest page a place or movie link left (Explore's Back to quest): selects Records, then
    ///     restores the record's mode and scroll position in place when it is still selected, else selects it again
    ///     without a history entry (the page restores both when it is shown).
    /// </summary>
    /// <param name="context">The way back Explore took.</param>
    internal async Task RestoreQuestPageAsync(DaggerfallQuestReturnContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_questDetails is not { } quest) return;
        TrySelectSubTab(AnalysisSubTab.Records);
        if (!quest.RestoreInPlace(_selectedBrowserNode, context.RecordFormId, context.State))
            await NavigateToFormIdAsync(context.RecordFormId, pushHistory: false);
    }
}
