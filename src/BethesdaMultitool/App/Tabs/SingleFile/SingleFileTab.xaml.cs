using Slfx77.Multitool.Core.Workflows;
using System.Collections.ObjectModel;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Collections;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinRT.Interop;
using SharedPanelCollapseController = Slfx77.Multitool.WinUI.Layout.PanelCollapseController;

namespace BethesdaMultitool;

/// <summary>
///     Main code-behind for the SingleFileTab UserControl.
///     This partial class is split across multiple files:
///     - SingleFileTab.xaml.cs (this file): Fields, constructor, main event handlers
///     - SingleFileTab.Analysis.cs: Analysis methods and orchestration
///     - SingleFileTab.Display.cs: Display/UI update methods
///     - SingleFileTab.FileOperations.cs: File save/export/load operations
///     - SingleFileTab.TreeBuilder.cs: ESM browser tree building and filtering
///     - SingleFileTab.Helpers.cs: Helper/utility methods
/// </summary>
public sealed partial class SingleFileTab : UserControl, IDisposable, IAsyncDisposable
{
    private SingleFileRetirement? _retirement;
    private readonly UserDrain _paneOperations = new();
    private PaneStatusOwner? _statusOwner;
    private WorldPanelRailController? _worldPanelRail;
    private WorldExportPaneController? _worldExportPane;
    private SharedPanelCollapseController? _npcListCollapse;
    private SharedPanelCollapseController? _npcSidePanelCollapse;

    /// <summary>Connects this retained document to its own registered status slot.</summary>
    /// <param name="controller">The borrowed window controller.</param>
    /// <param name="paneId">Explore Data or the independent Recovery identity.</param>
    internal void ConfigureStatus(WorkflowStatusController controller, string paneId)
    {
        _statusOwner = new PaneStatusOwner(controller, paneId);
    }

    /// <summary>Captures the current source before an operation schedules asynchronous work.</summary>
    /// <returns>A reporter retaining this document and source generation.</returns>
    private WorkflowStatusReporter? CaptureStatus() => _statusOwner?.Capture();

    #region IDisposable

    /// <summary>Starts observed asynchronous cleanup for existing synchronous owners.</summary>
    public void Dispose() => _ = DisposeAndReportAsync();

    /// <summary>Drains producers and every native/borrowed preview before releasing the original record session.</summary>
    /// <returns>The active cleanup attempt; only unfinished owners are revisited after an explicit failed-attempt retry.</returns>
    public ValueTask DisposeAsync() => new((_retirement ??= CreateRetirement()).RetireAsync());

    /// <summary>Permits the owning workspace to release its shared source and mounted window only after actual retirement.</summary>
    internal bool WindowResourcesRetired => _retirement?.IsRetired == true;

    /// <summary>Builds one retained dependency graph; no callback executes before its attempt is published.</summary>
    private SingleFileRetirement CreateRetirement() => new(DrainClosingProducersAsync,
    [
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(ToolOptionsPanel.Dispose)),
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(() => _worldPanelRail?.Dispose())),
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(() => _worldExportPane?.Dispose())),
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(() => _npcListCollapse?.Dispose())),
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(() => _npcSidePanelCollapse?.Dispose())),
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(ClassicActorPanel.Dispose)),
        SingleFileRetirement.RetainAttempt(() => DialogueAudioPanel.DisposeAsync().AsTask()),
        SingleFileRetirement.RetainAttempt(RetireClassicSpeakerAsync),
        SingleFileRetirement.RetainAttempt(() => _questDetails is { } quest ? quest.DisposeAsync().AsTask() : Task.CompletedTask),
        SingleFileRetirement.RetainAttempt(() => MusicRecordPanel.DisposeAsync().AsTask()),
        SingleFileRetirement.RetainAttempt(() => RecordAssets?.DisposeAsync() ?? Task.CompletedTask),
        SingleFileRetirement.RetainAttempt(() => WorldPerformance.RetireAsync().AsTask()),
        RetireWorldViewerAsync,
        () => RetireSynchronous(DisposeNpcViewerResources),
        RetireNpcServiceAsync,
        SingleFileRetirement.RetainAttempt(() => HexViewer.DisposeAsync().AsTask()),
        SingleFileRetirement.RetainAttempt(() => RetireSynchronous(() => _searchDebounceToken?.Dispose()))
    ], _session.Dispose);

    /// <summary>Adapts synchronous owners without discarding a thrown native-release failure.</summary>
    private static Task RetireSynchronous(Action release)
    {
        release();
        return Task.CompletedTask;
    }

    /// <summary>Retains the session for direct UI operations that are not jobs in the background runner.</summary>
    private async Task RunPaneOperationAsync(Func<Task> operation)
    {
        if (_retirement?.IsStopping == true || !_paneOperations.TryEnter()) return;
        try { await operation(); }
        finally { _paneOperations.Exit(); }
    }

    /// <summary>Awaits the live-frame/readback boundary while the session and native window remain mounted.</summary>
    private async Task RetireWorldViewerAsync()
    {
        WorldMapControl.TopDownProvider = null;
        await WorldView3DControl.DisposeAsync();
        if (!WorldView3DControl.RenderResourcesRetired)
            throw new InvalidOperationException("The world viewer still owns native render resources.");
    }

    /// <summary>Observes cleanup failures from the legacy synchronous interface.</summary>
    private async Task DisposeAndReportAsync()
    {
        try { await DisposeAsync(); }
        catch (Exception exception) { Logger.Instance.Warn("[SingleFile] Teardown failed: {0}", exception); }
    }

    /// <summary>Closes admission before draining every producer that can still publish into or read this session.</summary>
    private async Task DrainClosingProducersAsync()
    {
        IsEnabled = false;
        _deferredRawFileList = null;
        _statusOwner?.Retire();
        _navAuthority.RenewSource();
        _npcViewerDisposed = true;
        _reportIndexing?.Cancel();
        _reportSearching?.Cancel();
        var paneOperations = _paneOperations.RetireAsync();
        List<Exception>? failures = null;
        // Dispose closes runner admission; its asynchronous drain preserves the UI context without pumping a wait.
        try { _tasks.Dispose(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { CancelActorDetails(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { LogDialogueTeardown(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { _searchDebounceToken?.Cancel(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { ReleaseClassicActorSource(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try
        {
            _npcRenderOptionDebounce?.Cancel();
            _npcRenderOptionDebounce?.Dispose();
            _npcRenderOptionDebounce = null;
        }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { if (_npcBatchCts is { } batch) await batch.CancelAsync(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        var npcOperations = _npcOperations.RetireAsync();
        try { await _tasks.CancelAllAndDrainAsync(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { await CancelNpcViewerLoadAndDrainAsync(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { if (_webViewInitializationTask is { } initialization) await initialization; }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { await npcOperations; }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { await paneOperations; }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        if (failures is { Count: > 0 })
        {
            throw new AggregateException("Data pane producers failed to retire; dependent owners remain retained.", failures);
        }
    }

    #endregion

    #region Tab Selection Events

    private async void SubTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await RunPaneOperationAsync(() => HandleSubTabSelectionAsync(sender, e));
    }

    private async Task HandleSubTabSelectionAsync(object sender, SelectionChangedEventArgs e)
    {
        if (_retirement?.IsStopping == true) return;
        var selected = SubTabView.SelectedItem;
        UpdatePresentationActivity();
        // The window's Back and Forward follow the tab shown: the conversation path counts only with Dialogue in front.
        UpdateUnifiedNavButtons();
        if (!ReferenceEquals(selected, ReportsTab) && ReportListView?.SelectedItem != null)
            ReportListView.SelectedItem = null;
        if (e.AddedItems.Count == 0 || _pipelinePhase != AnalysisPipelinePhase.Idle) return;

        if (ReferenceEquals(selected, RawViewTab))
        {
            try
            {
                EnsureDeferredRawFileTable();
            }
            catch (Exception exception)
            {
                // Keep this opening pending so leaving and returning to Raw can retry.
                Logger.Instance.Error("[Raw] Row preparation failed: {0}", exception);
                CaptureStatus()?.SetStatusResource("Status_RawTableFailed");
                return;
            }

            await HexViewer.EnsureDataLoadedAsync();
        }

        if (ReferenceEquals(selected, NpcBrowserTab))
        {
            NpcSceneViewer.InvalidateViewport();
        }

        if (ReferenceEquals(selected, SummaryTab) && !_session.RecordBreakdownPopulated &&
            _session.HasBrowsableRecords)
        {
            await EnsureSemanticParseAsync();
            PopulateRecordBreakdown();
        }

        if (ReferenceEquals(selected, CoverageTab) && !_session.CoveragePopulated && _session.FileType == AnalysisFileType.Minidump)
        {
            await EnsureCoverageTabAsync();
        }

        // Auto-populate Records when first selected
        if (ReferenceEquals(selected, DataBrowserTab) &&
            DataBrowserContent.Visibility == Visibility.Collapsed)
        {
            if (_session.IsSaveFile && _session.SaveData != null)
            {
                await PopulateSaveBrowserAsync();
            }
            else if (_session.HasBrowsableRecords)
            {
                ParseButton_Click(sender, new RoutedEventArgs());
            }
        }

        // Auto-populate Dialogue when first selected
        if (ReferenceEquals(selected, DialogueViewerTab) &&
            !_session.DialogueViewerPopulated &&
            _session.HasBrowsableRecords)
        {
            _tasks.Post("populate-dialogue", PopulateDialogueViewerAsync);
        }

        // Auto-populate World Map when first selected (also available for save files)
        if (ReferenceEquals(selected, WorldMapTab) &&
            !_session.WorldMapPopulated &&
            (_session.HasEsmRecords || _session.IsSaveFile))
        {
            await _tasks.RunExclusiveAsync("populate-worldmap", PopulateWorldMapAsync);
        }

        // A classic install takes the Actors tab over entirely — its list is synchronous and needs
        // no archive, so it runs here rather than through the NPC browser's async populate.
        if (ReferenceEquals(selected, NpcBrowserTab) && TryShowClassicActors(_session.FileType))
        {
            return;
        }

        // Auto-populate NPC Browser when first selected
        if (ReferenceEquals(selected, NpcBrowserTab) &&
            !_session.NpcBrowserPopulated &&
            _session.HasEsmRecords)
        {
            _tasks.Post("populate-npcs", PopulateNpcBrowserAsync);
        }

        // Auto-generate reports when first selected (ESM or save files)
        if (ReferenceEquals(selected, ReportsTab) &&
            !_reportsReady &&
            (_session.HasEsmRecords || _session.IsSaveFile))
        {
            _tasks.Post("generate-reports", GenerateReportsAsync);
        }
    }

    #endregion

    #region Constructor

    public SingleFileTab()
    {
        InitializeComponent();
        ToolOptionsPanel.Initialize(ToolOptionsColumn, ToolOptionsSplitter, MainWindow.Instance!.Localization,
            "Recovery_FilterTitle", "Recovery.SingleFileTab.Options", collapseToRight: true);
        // Nothing is loaded yet, so the full surface shows; the type-specific pass runs once the
        // analyze pass knows what the file is.
        ConfigureSubTabsForFileType(AnalysisFileType.Unknown);
        ResultsListView.ItemsSource = _carvedFiles;
        ReportListView.ItemsSource = _reportEntries;
        SetupTextBoxContextMenus();
        NpcSceneViewer.RenderStateChanged += NpcSceneViewer_RenderStateChanged;
        NpcSceneViewer.IsActorBrowserPreview = true;
        NpcModelViewer.ActualThemeChanged += async (_, _) =>
            await CompatibilityViewerLocalization.RefreshAsync(NpcModelViewer, "Viewer_SelectNpc");
        NpcSceneViewer.ActorProjectCatalogLoader = GetNpcProjectClipsAsync;
        NpcSceneViewer.ActorProjectClipLoader = SelectNpcProjectClipAsync;
        NpcSceneViewer.ModelFamilyAnimationLoader = LoadNpcModelFamilyAnimationAsync;
        NpcSceneViewer.ModelFamilyCatalogLoader = DiscoverNpcModelFamilyAnimationsAsync;
        NpcSceneViewer.HavokAnimationRequested += NpcSceneViewer_HavokAnimationRequested;
        NpcSceneViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
        UpdatePresentationActivity();
        WorldMapControl.BeforeNavigate += WorldMap_BeforeNavigate;
        // Choosing another row in Layouts leaves the entry shown: record it, as a record click does in Records.
        LayoutsPanel.EntryChanging += (_, _) => PushUnifiedNav();
        // World-map right panel: seed the Settings section with the default (2D) viewer's panel; the Export
        // section lists that view's export types (an inspected object's cell is not a selected cell); its icon
        // rail (SetupCollapsiblePanels) opens the pane on Settings.
        WorldSettingsPresenter.Content = WorldMapControl.SettingsPanel;
        WorldView3DControl.AttachPerformanceControls(WorldPerformance);
        _worldExportPane = new WorldExportPaneController(WorldExportHost, WorldMapControl, WorldView3DControl,
            () => _selectedWorldObject is null ? _selectedWorldCell : null);
        SetupCollapsiblePanels();
        KeyDown += SingleFileTab_KeyDown;
        Loaded += SingleFileTab_Loaded;
    }

    /// <summary>
    ///     Connects the world pane to its icon rail and the actor panels to the shared width and focus
    ///     controller. Every panel starts open; toggles and resized widths survive navigation in this
    ///     document only, without reading or writing persisted application preferences.
    /// </summary>
    private void SetupCollapsiblePanels()
    {
        _worldPanelRail = new WorldPanelRailController(WorldPanelRail, WorldRightPanelColumn, WorldRightSplitter,
            WorldRightPanelContent, CollapseWorldPanelButton, WorldPanelTitle,
            WorldSettingsHost, WorldInspectionHost, WorldExportHost, WorldPerformanceHost);
        _worldPanelRail.Changed += WorldPanelRail_Changed;
        WorldPanelRail.SettingsToggle.IsEnabled = WorldPanelRail.InspectionToggle.IsEnabled = WorldPanelRail.ExportToggle.IsEnabled = false;
        _worldPanelRail.Reveal(WorldPanelSection.Performance);
        _npcListCollapse = new SharedPanelCollapseController(
            NpcListColumn, NpcLeftSplitter, NpcListPanelContent,
            NpcListCollapsedStrip, CollapseNpcListPanelButton, ExpandNpcListPanelButton);
        _npcSidePanelCollapse = new SharedPanelCollapseController(
            NpcSidePanelColumn, NpcRightSplitter, NpcSidePanelContent,
            NpcSideCollapsedStrip, CollapseNpcSidePanelButton, ExpandNpcSidePanelButton);
    }

    /// <summary>
    ///     Rebuilds the sub-tab strip for the loaded file's type, in
    ///     <see cref="AnalysisSubTabPolicy" /> order. A plugin has no carved-file list and no gap
    ///     coverage, so showing those tabs invites the user to open panes that can only ever be
    ///     empty; hiding them is what makes this tab read as a data browser rather than a dump
    ///     tool that happens to open plugins.
    ///     <para>
    ///         The current selection is carried across when the new set still contains it, and
    ///         falls back to Summary when it does not.
    ///     </para>
    /// </summary>
    private bool _configuringSubTabs;

    private void ConfigureSubTabsForFileType(AnalysisFileType fileType)
    {
        _configuringSubTabs = true;
        try { ConfigureSubTabsCore(fileType); }
        finally { _configuringSubTabs = false; }
    }

    private void ConfigureSubTabsCore(AnalysisFileType fileType)
    {
        var previous = SubTabOf(SubTabView.SelectedItem as Microsoft.UI.Xaml.Controls.TabViewItem)
                       ?? AnalysisSubTab.Summary;
        IReadOnlyList<AnalysisSubTab> visibleTabs;
        if (_exploreHost)
            visibleTabs = ExplorePanePolicy.ForExplore(fileType, _exploreMaps);
        else if (_recoveryHost)
            visibleTabs = ExplorePanePolicy.ForRecovery(fileType);
        else
            visibleTabs = AnalysisSubTabPolicy.VisibleFor(fileType);
        if (fileType != AnalysisFileType.Unknown && !SupportsDialogueViews(_session.AnalysisResult?.EsmRecords))
            visibleTabs = visibleTabs.Where(tab => tab != AnalysisSubTab.DialogueViews).ToArray();
        // Layouts is in the strip only while the loaded records offer something to lay out (RefreshLayouts).
        visibleTabs = AnalysisSubTabPolicy.WithLayouts(visibleTabs, LayoutsPanel.HasEntries);
        var visibleItems = visibleTabs.Select(SubTabItem).ToArray();
        var selectedItem = SubTabView.SelectedItem as Microsoft.UI.Xaml.Controls.TabViewItem;
        var retainSelected = selectedItem is not null &&
                             visibleItems.Contains(selectedItem) &&
                             SubTabView.TabItems.Contains(selectedItem);

        if (retainSelected)
        {
            // Keep the selected content mounted while rebuilding the strip in canonical policy
            // order. Clearing and immediately re-adding the selected item can deliver a deferred
            // Unloaded without a compensating Loaded; the native SwapChainPanel then remains
            // logically selected but asleep until the user toggles tabs.
            for (var i = SubTabView.TabItems.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(SubTabView.TabItems[i], selectedItem))
                {
                    SubTabView.TabItems.RemoveAt(i);
                }
            }

            for (var i = 0; i < visibleItems.Length; i++)
            {
                var item = visibleItems[i];
                if (ReferenceEquals(item, selectedItem)) continue;
                SubTabView.TabItems.Insert(i, item);
            }
        }
        else
        {
            // The selected item is going away (or there is no selection), so no live subtree can
            // be retained. Rebuild directly to guarantee the policy's canonical order.
            SubTabView.TabItems.Clear();
            foreach (var item in visibleItems)
            {
                SubTabView.TabItems.Add(item);
            }
        }

        if (visibleTabs.Count > 0)
            TrySelectSubTab(visibleTabs.Contains(previous) ? previous : visibleTabs[0]);
    }

    /// <summary>The TabViewItem backing a policy sub-tab.</summary>
    private Microsoft.UI.Xaml.Controls.TabViewItem SubTabItem(AnalysisSubTab tab) => tab switch
    {
        AnalysisSubTab.Summary => SummaryTab,
        AnalysisSubTab.Records => DataBrowserTab,
        AnalysisSubTab.World => WorldMapTab,
        AnalysisSubTab.Dialogue => DialogueViewerTab,
        AnalysisSubTab.DialogueViews => DialogueViewsTab,
        AnalysisSubTab.Actors => NpcBrowserTab,
        AnalysisSubTab.Layouts => LayoutsTab,
        AnalysisSubTab.Reports => ReportsTab,
        AnalysisSubTab.RawView => RawViewTab,
        AnalysisSubTab.Coverage => CoverageTab,
        _ => SummaryTab
    };

    /// <summary>The policy sub-tab a TabViewItem stands for, or null if it is not one of them.</summary>
    private AnalysisSubTab? SubTabOf(Microsoft.UI.Xaml.Controls.TabViewItem? item)
    {
        if (item is null) return null;
        if (ReferenceEquals(item, SummaryTab)) return AnalysisSubTab.Summary;
        if (ReferenceEquals(item, DataBrowserTab)) return AnalysisSubTab.Records;
        if (ReferenceEquals(item, WorldMapTab)) return AnalysisSubTab.World;
        if (ReferenceEquals(item, DialogueViewerTab)) return AnalysisSubTab.Dialogue;
        if (ReferenceEquals(item, DialogueViewsTab)) return AnalysisSubTab.DialogueViews;
        if (ReferenceEquals(item, NpcBrowserTab)) return AnalysisSubTab.Actors;
        if (ReferenceEquals(item, LayoutsTab)) return AnalysisSubTab.Layouts;
        if (ReferenceEquals(item, ReportsTab)) return AnalysisSubTab.Reports;
        if (ReferenceEquals(item, RawViewTab)) return AnalysisSubTab.RawView;
        if (ReferenceEquals(item, CoverageTab)) return AnalysisSubTab.Coverage;
        return null;
    }

    /// <summary>
    ///     Gives the Layouts tab the records now loaded (<see cref="LayoutsView.SetRecords" />) and rebuilds the strip
    ///     when what they offer changed, so the tab appears for a source with something to lay out and for no other.
    ///     Called once the analyze pass has adopted its records: the strip's first pass for the file type runs before
    ///     they exist.
    /// </summary>
    private void RefreshLayouts()
    {
        var offered = LayoutsPanel.HasEntries;
        LayoutsPanel.SetRecords(_session.EffectiveRecords);
        if (LayoutsPanel.HasEntries != offered)
        {
            ConfigureSubTabsForFileType(_session.FileType);
        }
    }

    /// <summary>
    ///     Selects a sub-tab if it is currently shown, and does nothing when it is not. Every
    ///     navigation path goes through this rather than assigning <c>SelectedItem</c> directly:
    ///     assigning a TabViewItem that is not in <c>TabItems</c> silently clears the selection,
    ///     which would leave the pane blank with no tab highlighted.
    /// </summary>
    private void TrySelectSubTab(AnalysisSubTab tab)
    {
        if (!_configuringSubTabs && _exploreHost && tab is not (AnalysisSubTab.RawView or AnalysisSubTab.Coverage) &&
            AnalysisSubTabPolicy.VisibleFor(_session.FileType).Contains(tab) &&
            _exploreMaps != (tab == AnalysisSubTab.World))
            ShowExploreMaps(tab == AnalysisSubTab.World);
        var item = SubTabItem(tab);
        if (!SubTabView.TabItems.Contains(item))
        {
            return;
        }

        SubTabView.SelectedItem = item;
        if (_exploreHost && !_configuringSubTabs) ExploreMapSelected?.Invoke(this, tab == AnalysisSubTab.World);

        // Clearing and rebuilding TabItems can leave SelectedItem pointing at the same
        // TabViewItem instance. Reassigning that instance does not necessarily raise
        // SelectionChanged, even though the item becomes visible/selected again. Keep the
        // native actor presenter in sync explicitly so its first scene cannot wait forever for
        // a CompositionTarget frame while _isPresentationActive is still false.
        var actorsSelected = ReferenceEquals(item, NpcBrowserTab);
        UpdatePresentationActivity();
        if (actorsSelected)
        {
            NpcSceneViewer.InvalidateViewport();
        }
    }

    #endregion

    #region Fields

    private readonly List<CarvedFileEntry> _allCarvedFiles = [];
    private readonly BulkObservableCollection<CarvedFileEntry> _carvedFiles = [];
    private readonly ObservableCollection<ReportEntry> _reportEntries = [];
    private readonly AnalysisSessionState _session = new();
    private readonly CarvedFilesSorter _sorter = new();

    /// <summary>
    ///     Session-scoped background populates (dialogue/world/NPC/reports). Single-flight per key;
    ///     drained before the session is reopened or disposed so no populate outlives the state it
    ///     reads (the torn-collection bug class).
    /// </summary>
    private readonly SessionTaskRunner _tasks =
        new SessionTaskRunner(nameof(SingleFileTab)).RegisterWith(ResourceRegistry.Instance);

    private readonly SemaphoreSlim _worldMapLoadGate = new(1, 1);

    private AnalysisResult? _analysisResult;
    private CarvedFileEntry? _contextMenuTarget;
    private bool _coverageGapSortAscending = true;
    private CoverageGapSortColumn _coverageGapSortColumn = CoverageGapSortColumn.Index;
    private ObservableCollection<EsmBrowserNode>? _esmBrowserTree;
    private bool _flatListBuilt;
    private Dictionary<uint, List<(uint FormId, string? Name)>>? _factionMembersIndex;
    private Dictionary<uint, List<WorldPlacement>>? _placementIndex;
    private IReadOnlyDictionary<uint, RaceRecord>? _raceLookup;
    private FormUsageIndex? _usageIndex;
    private CancellationTokenSource? _searchDebounceToken;
    private string? _lastInputPath;
    private ReportPreviewDocument? _reportDocument;
    private CancellationTokenSource? _reportIndexing;
    private CancellationTokenSource? _reportSearching;
    private string[] _reportPage = [];
    private long _reportSearchIndex;
    private ReportSearchIndex _reportSearchMatches = new("");
    private int _reportViewportLineCount = 20;
    private double _measuredLineHeight;
    private EsmBrowserNode? _selectedBrowserNode;
    private Task<UnifiedAnalysisResult>? _semanticLoadTask;
    private string _currentSearchQuery = "";
    private AnalysisPipelinePhase _pipelinePhase;
    private int _worldMapLoadGeneration;

    #endregion

    #region Lifecycle Events

    private async void SingleFileTab_Loaded(object sender, RoutedEventArgs e)
    {
        await RunPaneOperationAsync(() => HandleLoadedAsync(sender, e));
    }

    private async Task HandleLoadedAsync(object sender, RoutedEventArgs e)
    {
        Loaded -= SingleFileTab_Loaded;
        if (_retirement?.IsStopping == true) return;

        // Workspace hosts receive launch arguments from their owning source selector.
        if (_exploreHost || _recoveryHost) return;

        var autoLoadFile = Program.AutoLoadFile;

        // A classic install is a DIRECTORY, exactly as AnalyzeButton_Click accepts one. Testing
        // only File.Exists here left --file silently doing nothing for all nine pre-plugin
        // games: the window opened empty with no error, which reads as the flag being ignored.
        if (string.IsNullOrEmpty(autoLoadFile) ||
            (!File.Exists(autoLoadFile) && !Directory.Exists(autoLoadFile)))
        {
            return;
        }

        MinidumpPathTextBox.Text = autoLoadFile;
        UpdateButtonStates();

        // Pre-select the requested sub-tab BEFORE analysis. AnalyzeButton_Click captures the selected
        // tab at the START and auto-populates THAT tab at the END (after the semantic parse), so this is
        // what makes the world map populate as part of the analyze pass — instead of a second, race-prone
        // populate afterward (HasEsmRecords flips true mid-analysis, well before the parse finishes).
        var targetTab = ResolveAutoOpenTab();
        if (targetTab is { } requested) TrySelectSubTab(requested);
        if (!string.IsNullOrWhiteSpace(Program.AutoOpenActor) && targetTab != AnalysisSubTab.Actors)
        {
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                "[AutoOpen] actor selector='{0}' outcome=ignored detail=--actor requires --view actors.",
                Program.AutoOpenActor);
        }

        // Wait for the Analyze button to enable (the dependency check + file setup can lag well past a
        // fixed delay) before kicking analysis — the auto-open below depends on it actually running.
        for (var i = 0; i < 200 && !AnalyzeButton.IsEnabled; i++) await Task.Delay(50);
        if (AnalyzeButton.IsEnabled) AnalyzeButton_Click(this, new RoutedEventArgs());

        if (targetTab is { } requestedView)
        {
            var sourceToken = _tasks.Token;
            try
            {
                await AutoOpenRequestedViewAsync(requestedView, sourceToken);
            }
            catch (OperationCanceledException) when (sourceToken.IsCancellationRequested)
            {
                // Source replacement or shutdown owns cancellation of startup completion.
            }
        }
    }

    private static AnalysisSubTab? ResolveAutoOpenTab() =>
        Program.AutoOpenView?.Trim().ToLowerInvariant() switch
        {
            "worldmap" or "world" or "map" or "2d" or "3d" => AnalysisSubTab.World,
            "dialogue" => AnalysisSubTab.Dialogue,
            "data" or "databrowser" => AnalysisSubTab.Records,
            "actors" or "npcs" => AnalysisSubTab.Actors,
            "reports" => AnalysisSubTab.Reports,
            _ => null
        };

    /// <summary>
    ///     Finishes driving the GUI to the screen requested via the startup flags (<c>--view</c> /
    ///     <c>--worldspace</c> / <c>--layer</c> / <c>--rendered-models</c>) with NO manual clicks — the
    ///     tab was pre-selected before analysis. This joins Actors population even without an actor
    ///     selector, or waits for world population before applying the requested map presentation.
    /// </summary>
    /// <param name="targetTab">The requested startup destination.</param>
    /// <param name="cancellationToken">Cancellation for the source opening that requested this destination.</param>
    private async Task AutoOpenRequestedViewAsync(AnalysisSubTab targetTab, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var view = Program.AutoOpenView?.Trim().ToLowerInvariant() ?? "";
        var log = BethesdaMultitool.Core.Diagnostics.Logger.Instance;
        log.Info("[AutoOpen] view={0} ws={1} layer={2} actor={3} — waiting for analysis + requested view…",
            view,
            Program.AutoOpenWorldspace ?? "(densest)",
            Program.AutoOpenLayer ?? "(default)",
            Program.AutoOpenActor ?? "(none)");

        if (targetTab == AnalysisSubTab.Actors)
        {
            var actorSelector = Program.AutoOpenActor?.Trim();
            // For a known non-Skyrim plugin whose Actors tab was selected at analysis start, the
            // browser is populated from the structural index before the unrelated semantic parse.
            // Join that early publication as soon as Parsing begins; Idle remains the fallback for
            // Skyrim, unclassified plugins, DMPs and failed/unsupported structural population.
            var actorsReadyOrAnalysisFinished = await WaitForAsync(
                () => (_session.NpcBrowserPopulated &&
                       _pipelinePhase is AnalysisPipelinePhase.Parsing or AnalysisPipelinePhase.LoadingMap)
                      || _pipelinePhase == AnalysisPipelinePhase.Idle,
                timeoutMs: 120_000, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (actorsReadyOrAnalysisFinished && TryShowClassicActors(_session.FileType))
            {
                TrySelectSubTab(AnalysisSubTab.Actors);
                if (!string.IsNullOrEmpty(actorSelector))
                {
                    log.Warn(
                        "[AutoOpen] actor selector='{0}' outcome=unsupported detail=exact actor selection is unavailable for classic actor lists.",
                        actorSelector);
                }

                return;
            }

            if (!actorsReadyOrAnalysisFinished || !_session.HasEsmRecords)
            {
                log.Warn(
                    "[AutoOpen] actor selector='{0}' outcome=failed detail=analysis did not complete with ESM records.",
                    actorSelector);
                return;
            }

            // Keep population owned by the session runner; a canceled opening only stops this join.
            // Source replacement drains that runner before retiring the previous source.
            await _tasks.RunExclusiveAsync("populate-npcs", PopulateNpcBrowserAsync).WaitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!_session.NpcBrowserPopulated || (_npcBrowserService is null && _actorInspector is null))
            {
                log.Warn(
                    "[AutoOpen] actor selector='{0}' outcome=failed detail=NPC browser population did not succeed.",
                    actorSelector);
                return;
            }

            TrySelectSubTab(AnalysisSubTab.Actors);
            if (string.IsNullOrEmpty(actorSelector))
            {
                return; // Preserve interactive behavior: opening Actors never picks an arbitrary row.
            }

            SelectAutoOpenActor(actorSelector, log);
            return;
        }

        if (targetTab != AnalysisSubTab.World)
        {
            return; // non-map tabs: AnalyzeButton_Click's own end-of-run auto-populate is enough.
        }

        // AnalyzeButton_Click populates the world map at the end of its run (it captured this tab at
        // start); wait for that to finish + the worldspace picker to fill.
        var mapReady = await WaitForAsync(
            () => _session.WorldMapPopulated && WorldMapControl.Profiler_WorldspaceCount > 0,
            timeoutMs: 120_000, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        log.Info("[AutoOpen] worldmap populated={0} worldspaces={1}",
            mapReady, WorldMapControl.Profiler_WorldspaceCount);
        if (!mapReady) return;

        // Re-assert the tab selection (analysis resets sub-tab content) so the map is actually shown.
        TrySelectSubTab(targetTab);

        // Select the requested worldspace before handing the map focus to the 3D viewer. The
        // mode-change handler copies this selection and its occupied-cell bounds into the 3D view.
        // Without a name, keep the existing densest-worldspace fallback.
        SelectAutoWorldspace(Program.AutoOpenWorldspace);

        if (view == "3d" && WorldViewModeComboBox is not null)
        {
            if (WorldViewModeComboBox.SelectedIndex == 1)
            {
                // A retained 3D mode raises no SelectionChanged event; apply the same handoff explicitly.
                WorldView3DControl.ApplyViewFocus(WorldMapControl.CaptureViewFocus());
                WorldView3DControl.RefreshExportBounds();
            }
            else
            {
                WorldViewModeComboBox.SelectedIndex = 1;
            }
        }

        // Layer (e.g. --layer textures).
        if (TryParseWorldMapLayer(Program.AutoOpenLayer, out var layer))
        {
            WorldMapControl.Profiler_Layer = layer;
        }

        // Rendered-models overlay — routed through the real checkbox, which only enables once the 3D
        // provider reports ready, so retry briefly.
        if (Program.AutoRenderedModels)
        {
            for (var i = 0; i < 120 && !WorldMapControl.Profiler_ShowRenderedObjects; i++)
            {
                WorldMapControl.Profiler_ShowRenderedObjects = true;
                if (WorldMapControl.Profiler_ShowRenderedObjects) break;
                await Task.Delay(250);
            }
        }

        log.Info("[AutoOpen] done: worldspace='{0}' layer={1} renderedModels={2}",
            WorldMapControl.Profiler_WorldspaceSelectedIndex >= 0
                ? WorldMapControl.Profiler_WorldspaceLabels[WorldMapControl.Profiler_WorldspaceSelectedIndex]
                : "(none)",
            WorldMapControl.Profiler_Layer,
            WorldMapControl.Profiler_ShowRenderedObjects);

        if (Program.AutoReproLayerToggle)
        {
            await ReproLayerToggleAsync();
        }
    }

    /// <summary>
    ///     Repro harness for the "terrain textures render until you switch layers and back" bug: logs
    ///     cache/aggregate state, switches to Heightmap, then back to the original layer, logging again at
    ///     each step so the broken post-switch state is visible in the trace.
    /// </summary>
    private async Task ReproLayerToggleAsync()
    {
        var log = BethesdaMultitool.Core.Diagnostics.Logger.Instance;
        var original = WorldMapControl.Profiler_Layer;

        void LogState(string tag) => log.Info(
            "[Repro] {0}: layer={1} zoom={2:F5} aggActive={3} aggBmp={4} aggUnavail={5} hmBmp={6} cacheSize={7} cellLayer={8} buildVer={9} cacheGen={10}",
            tag, WorldMapControl.Profiler_Layer, WorldMapControl.Profiler_Zoom,
            WorldMapControl.Profiler_TerrainAggregateActive, WorldMapControl.Profiler_AggregateBitmapPresent,
            WorldMapControl.Profiler_AggregateUnavailable, WorldMapControl.Profiler_HeightmapBitmapPresent,
            WorldMapControl.Profiler_CacheCount, WorldMapControl.Profiler_CellBitmapsLayer,
            WorldMapControl.Profiler_BuildVersion, WorldMapControl.Profiler_CacheGen);

        async Task Toggle(string phase, int heightmapDwellMs)
        {
            log.Info("[Repro] === {0} (heightmap dwell {1}ms) ===", phase, heightmapDwellMs);
            await Task.Delay(3000);
            LogState(phase + " initial");

            WorldMapControl.Profiler_Layer = WorldMapLayer.Heightmap;
            await Task.Delay(heightmapDwellMs);
            LogState(phase + " after-heightmap");

            WorldMapControl.Profiler_Layer = original;
            // Observe the post-switchback state OVER TIME — the heightmap-wins bug surfaces a beat later
            // when a late async build lands, not in the first frame after the switch.
            var elapsed = 0;
            foreach (var step in new[] { 1500, 1500, 3000, 5000 })
            {
                await Task.Delay(step);
                elapsed += step;
                LogState($"{phase} switchback+{elapsed}ms");
            }
        }

        // First, at the landing zoom (zoomed way out → aggregate LOD path), fast switch-back to race
        // the in-flight build.
        await Toggle("zoomed-out", heightmapDwellMs: 800);

        // Then, zoomed in so the per-cell streaming path is active; fast switch-back here too.
        log.Info("[Repro] zooming in to per-cell (~245 px/cell)…");
        WorldMapControl.Profiler_CenterOnActiveCells(0.06f);
        await Task.Delay(5000);
        await Toggle("zoomed-in", heightmapDwellMs: 800);

        log.Info("[Repro] scenario complete — exiting in 3s.");
        await Task.Delay(3000);
        Microsoft.UI.Xaml.Application.Current.Exit();
    }

    /// <summary>Polls <paramref name="condition" /> every 100 ms up to <paramref name="timeoutMs" />.</summary>
    private static async Task<bool> WaitForAsync(Func<bool> condition, int timeoutMs,
        CancellationToken cancellationToken)
    {
        for (var elapsed = 0; elapsed < timeoutMs; elapsed += 100)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (condition()) return true;
            await Task.Delay(100, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return condition();
    }

    /// <summary>
    ///     Selects the world map worldspace: by <paramref name="nameSubstring" /> when given, else the
    ///     densest (highest cell count parsed from the "Name — N cells" picker labels).
    /// </summary>
    private void SelectAutoWorldspace(string? nameSubstring)
    {
        var labels = WorldMapControl.Profiler_WorldspaceLabels;
        if (labels.Count == 0) return;

        if (!string.IsNullOrWhiteSpace(nameSubstring))
        {
            for (var i = 0; i < labels.Count; i++)
            {
                if (labels[i].Contains(nameSubstring, StringComparison.OrdinalIgnoreCase))
                {
                    WorldMapControl.Profiler_WorldspaceSelectedIndex = i;
                    return;
                }
            }
        }

        var bestIndex = -1;
        var bestCells = -1;
        for (var i = 0; i < labels.Count; i++)
        {
            var cells = ParseCellCount(labels[i]);
            if (cells > bestCells)
            {
                bestCells = cells;
                bestIndex = i;
            }
        }

        if (bestIndex >= 0) WorldMapControl.Profiler_WorldspaceSelectedIndex = bestIndex;
    }

    /// <summary>Pulls the integer that precedes "cells" in a "Name — N cells" picker label (0 if none).</summary>
    private static int ParseCellCount(string label)
    {
        var idx = label.IndexOf("cells", StringComparison.OrdinalIgnoreCase);
        if (idx <= 0) return 0;
        var end = idx;
        while (end > 0 && !char.IsDigit(label[end - 1])) end--;
        var start = end;
        while (start > 0 && char.IsDigit(label[start - 1])) start--;
        return start < end && int.TryParse(label.AsSpan(start, end - start), out var n) ? n : 0;
    }

    private static bool TryParseWorldMapLayer(string? name, out WorldMapLayer layer)
    {
        layer = WorldMapLayer.Heightmap;
        if (string.IsNullOrWhiteSpace(name)) return false;
        switch (name.Trim().ToLowerInvariant())
        {
            case "textures" or "texture" or "textured" or "terraintextures":
                layer = WorldMapLayer.TerrainTextures;
                return true;
            case "heightmap" or "height":
                layer = WorldMapLayer.Heightmap;
                return true;
            case "vertexcolors" or "vertex":
                layer = WorldMapLayer.VertexColors;
                return true;
            case "regions" or "terrainregions":
                layer = WorldMapLayer.TerrainRegions;
                return true;
            case "slope":
                layer = WorldMapLayer.Slope;
                return true;
            default:
                return false;
        }
    }

    private void SingleFileTab_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_retirement?.IsStopping == true) return;
        var altDown = Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (!altDown) return;

        if (e.Key == Windows.System.VirtualKey.Left)
        {
            UnifiedBack_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Right)
        {
            UnifiedForward_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    #endregion

    #region Main Button Event Handlers

    private async void AnalyzeButton_Click(object sender, RoutedEventArgs e)
    {
        await AnalyzeCurrentSourceAsync(CancellationToken.None);
    }

    /// <summary>Runs analysis serially; cancellation prevents publication of a superseded source.</summary>
    private async Task AnalyzeCurrentSourceAsync(CancellationToken cancellationToken)
    {
        await RunPaneOperationAsync(() => AnalyzeCurrentSourceCoreAsync(cancellationToken));
    }

    private async Task AnalyzeCurrentSourceCoreAsync(CancellationToken cancellationToken)
    {
        if (_retirement?.IsStopping == true) return;
        var filePath = MinidumpPathTextBox.Text;
        if (string.IsNullOrEmpty(filePath)) return;
        cancellationToken.ThrowIfCancellationRequested();
        _statusOwner?.RenewSource();
        // Every navigation of the outgoing source loses its authority before the drain below yields.
        _navAuthority.RenewSource();
        AnalysisResult openedSource;
        EsmLoadProfile? profile = null;
        var workflowStatus = CaptureStatus();
        try
        {
            // Save selected tab before disabling — SelectedItem may not be readable while disabled
            var selectedTabForAutoPopulate = SubTabView.SelectedItem;
            SetPipelinePhase(AnalysisPipelinePhase.Scanning);

            // The phase gate stops NEW populates; this stops the OLD session's in-flight ones
            // before their state is torn down and reopened below.
            await _tasks.CancelAllAndDrainAsync();
            await CancelNpcViewerLoadAndDrainAsync();
            cancellationToken.ThrowIfCancellationRequested();
            if (_retirement?.IsStopping == true) return;

            _carvedFiles.ReplaceAll([]);
            _allCarvedFiles.Clear();
            _sorter.Reset();
            UpdateSortIcons();
            HexViewer.Clear();
            ResetSubTabs();

            // A classic pre-plugin-era install has no single file to point at, so the source may
            // be a DIRECTORY; FileTypeDetector recognizes both shapes.
            if (_mountedPlugin is null && !File.Exists(filePath) && !Directory.Exists(filePath))
            {
                if (_exploreHost) throw new FileNotFoundException($"Not found: {filePath}", filePath);
                await ShowDialogAsync("Analysis Failed", $"Not found: {filePath}");
                return;
            }

            var fileType = _mountedPlugin is null ? FileTypeDetector.Detect(filePath) : AnalysisFileType.EsmFile;
            if (fileType == AnalysisFileType.Unknown)
            {
                if (_exploreHost) throw new NotSupportedException($"Unknown file type: {filePath}");
                await ShowDialogAsync("Analysis Failed", $"Unknown file type: {filePath}");
                return;
            }

            workflowStatus?.SetStatusResource(fileType switch
            {
                AnalysisFileType.EsmFile => "Status_StartingEsmAnalysis",
                AnalysisFileType.SaveFile => "Status_ParsingSave",
                _ => "Status_StartingAnalysis"
            });

            ResetAnalysisProgress();
            var progress = new Progress<AnalysisProgress>(p => DispatcherQueue.TryEnqueue(() =>
            {
                if (cancellationToken.IsCancellationRequested || _retirement?.IsStopping == true) return;
                AnalysisProgressBar.IsIndeterminate = false;
                SetAnalysisProgress(fileType == AnalysisFileType.Minidump
                    ? p.PercentComplete * 0.8
                    : p.PercentComplete);
                var message = SingleFileAnalysisHelper.ResolvePhaseMessage(p, fileType);
                workflowStatus?.SetStatusResource(message.Key, message.Arguments);
            }));

            profile = fileType == AnalysisFileType.EsmFile ? new EsmLoadProfile() : null;
            var artifacts = profile == null
                ? await RunFileAnalysisWithArtifactsAsync(filePath, fileType, progress, cancellationToken)
                : await profile.TimeAsync("Analyze", () =>
                    RunFileAnalysisWithArtifactsAsync(filePath, fileType, progress, cancellationToken));

            cancellationToken.ThrowIfCancellationRequested();

            openedSource = artifacts.Result;
            _analysisResult = openedSource;

            // Build _allCarvedFiles but do NOT populate the observable _carvedFiles yet.
            if (fileType != AnalysisFileType.SaveFile && fileType != AnalysisFileType.EsmFile)
            {
                _allCarvedFiles.AddRange(SingleFileAnalysisHelper.BuildCarvedFileList(
                    _analysisResult, isEsmFile: fileType == AnalysisFileType.EsmFile));
            }

            // Keep standalone plugins mapped after analysis so follow-on views can reuse the
            // retained record descriptors without copying and rescanning the whole ESM/ESP.
            _session.Open(
                filePath,
                _analysisResult,
                fileType,
                openAccessor: _mountedPlugin is null && (fileType is AnalysisFileType.SaveFile or AnalysisFileType.EsmFile ||
                    !_exploreHost && fileType == AnalysisFileType.Minidump));

            // The type is settled now, so drop the sub-tabs that cannot apply to it.
            ConfigureSubTabsForFileType(fileType);
            // The outer Explore navigation is usable during the scan. Start early actor work only
            // if Actors is still the requested tab after the source type has been resolved.
            if (_exploreHost) selectedTabForAutoPopulate = SubTabView.SelectedItem;
            UpdateFileInfoCard();

            _session.RuntimeMeshes = _analysisResult.RuntimeMeshes;
            _session.RuntimeTextures = _analysisResult.RuntimeTextures;
            _session.SceneGraphMap = _analysisResult.SceneGraphMap;

            if (_pendingSaveData != null)
            {
                _session.SaveData = _pendingSaveData;
                _session.DecodedForms = _pendingDecodedForms;
                _pendingSaveData = null;
                _pendingDecodedForms = null;
            }

            // Known non-Skyrim Actors browsers need only immutable structural MainRecords descriptors
            // and the session mapping. Original Skyrim also needs selected GMST evidence, Morrowind's
            // actors come from its parsed TES3 records, so they and unclassified plugins wait for
            // semantic publication below (ActorsTabSourcePolicy). Awaiting this single-flight is
            // also the lifetime guard: AdoptSemanticSession replaces the session accessor, so the
            // structural reader must have finished with that accessor before semantic adoption.
            if (fileType == AnalysisFileType.EsmFile &&
                _session.AnalysisResult?.EsmRecords is { } structuralScan &&
                !ActorsTabSourcePolicy.WaitsForSemanticRecords(structuralScan.Game) &&
                ReferenceEquals(selectedTabForAutoPopulate, NpcBrowserTab))
            {
                // Structural analysis is complete and this population belongs to the parse stage.
                // Publishing that boundary before the awaited build lets --actor join the exact
                // list immediately; otherwise the waiter still sees Scanning and needlessly waits
                // for the unrelated semantic parse to start.
                SetPipelinePhase(AnalysisPipelinePhase.Parsing);
                workflowStatus?.SetStatus("Preparing actors from analyzed record index...");
                if (profile == null)
                {
                    await _tasks.RunExclusiveAsync("populate-npcs", PopulateNpcBrowserAsync);
                }
                else
                {
                    await profile.TimeAsync(
                        "Structural actor population",
                        () => _tasks.RunExclusiveAsync("populate-npcs", PopulateNpcBrowserAsync));
                }
            }

            // Run semantic parse BEFORE loading HexViewer. A classic install has no ESM byte
            // scan, so it is admitted by its parked result instead: ClassicGameAnalyzer already
            // built the finished collection, and this is the stage that adopts it. Without the
            // second test the collection is computed, parked and thrown away, and every
            // record-backed tab stays empty for all nine pre-plugin games.
            Core.Diagnostics.Logger.Instance.Debug(
                "[Analyze] type={0} esmRecords={1} pendingClassic={2}",
                fileType, _session.HasEsmRecords, _pendingClassicResult != null);

            if (_session.HasEsmRecords || _pendingClassicResult != null)
            {
                await RunSemanticParsePipelineAsync(artifacts.EsmFileBuffer, profile, cancellationToken,
                    refreshCarvedFiles: false);
            }

            cancellationToken.ThrowIfCancellationRequested();

            Core.Diagnostics.Logger.Instance.Debug(
                "[Analyze] after parse: semanticResult={0} records={1} browsable={2}",
                _session.SemanticResult != null,
                _session.SemanticResult?.TotalRecordsParsed ?? -1,
                _session.HasBrowsableRecords);

            // Apply any pre-analyze load-order selection now: AFTER _session.Open above (which
            // disposed the previous LoadOrder — entries staged earlier would have been wiped) and
            // BEFORE AutoPopulateCurrentTabAsync (populates read _session.LoadOrder at populate
            // time, so the first build sees the merged view without a double rebuild).
            await ApplyPendingLoadOrderAsync(filePath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // The records are adopted: list what they offer the Layouts tab and put the tab in the strip when they
            // offer something (the pass above ran before the records existed).
            RefreshLayouts();

            if (fileType != AnalysisFileType.SaveFile)
            {
                RefreshRawFileTable(profile);
            }
            else
            {
                BuildResultsFilterCheckboxes();
            }

            // Load HexViewer AFTER all analysis and parsing is complete — and only for a source
            // that is actually a mapped file. A classic install is a DIRECTORY: it has no
            // accessor and its RawView tab is hidden by policy, but HexDataManager still reached
            // new FileInfo(<directory>).Length, threw FileNotFoundException, and failed the whole
            // run with an "Analysis Failed" dialog after the records had loaded successfully.
            if (_session.HasAccessor && (fileType == AnalysisFileType.EsmFile || _exploreHost) &&
                !ReferenceEquals(selectedTabForAutoPopulate, RawViewTab))
            {
                // Maps/Records/Actors need no raw-region index. Offset navigation and Raw selection
                // demand it later. Explore's raw dump view is hosted by File Carver.
                HexViewer.DeferData(filePath, _analysisResult, _session.Accessor!);
                profile?.AddStage("Hex/raw metadata deferred", TimeSpan.Zero);
            }
            else if (_session.HasAccessor)
            {
                SetPipelinePhase(AnalysisPipelinePhase.LoadingMap);
                workflowStatus?.SetStatus("Preparing raw view...");
                if (profile == null)
                {
                    await HexViewer.LoadDataAsync(filePath, _analysisResult, _session.Accessor!);
                }
                else
                {
                    await profile.TimeAsync("Hex/raw metadata",
                        () => HexViewer.LoadDataAsync(filePath, _analysisResult, _session.Accessor!));
                }
            }

            if (!_exploreHost)
            {
                workflowStatus?.SetStatus("Preparing selected tab...");
                await PopulateLoadTabAsync(selectedTabForAutoPopulate);
            }

            // Run coverage analysis for memory dumps only. Stated as a positive test: the old
            // negative form also admitted classic installs, which reach CoverageAnalyzer with a
            // null accessor and are saved only by an early return inside it — a latent null
            // dereference that happened to be masked.
            if (_session.FileType == AnalysisFileType.Minidump && _session.HasAccessor)
            {
                await RunCoverageAnalysisAsync(cancellationToken);
                if (ReferenceEquals(SubTabView.SelectedItem, CoverageTab)) await EnsureCoverageTabAsync();
            }

            cancellationToken.ThrowIfCancellationRequested();
            // Selection events are suppressed while analysis is busy. Honor the current Raw
            // destination if it changed during a final awaited population or navigation.
            if (ReferenceEquals(SubTabView.SelectedItem, RawViewTab)) EnsureDeferredRawFileTable();

            // ESM completion counts describe structural records, not whether their Raw rows have
            // been displayed. BuildCarvedFileList contributes exactly one row per descriptor.
            var completionMessage = _session.IsEsmFile
                ? (Key: "Status_FoundRecords",
                    Arguments: new object?[] { _analysisResult.EsmRecords?.MainRecords.Count ?? 0 })
                : SingleFileAnalysisHelper.BuildCompletionMessage(_session, _allCarvedFiles);
            workflowStatus?.SetStatusResource(completionMessage.Key, completionMessage.Arguments);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _pendingClassicResult?.Dispose();
            _pendingClassicResult = null;
            _pendingSaveData = null;
            _pendingDecodedForms = null;
            throw;
        }
        catch (Exception ex)
        {
            // Log BEFORE the dialog. A dialog that fails to surface — no XamlRoot, another dialog
            // already open, the window closing — otherwise leaves a failed analysis with no trace
            // anywhere, which reads as the run silently doing nothing.
            Core.Diagnostics.Logger.Instance.Error(
                "[Analyze] FAILED for {0}: {1}", filePath, ex);
            if (_exploreHost) throw;
            await ShowDialogAsync("Analysis Failed", $"{ex.GetType().Name}: {ex.Message}\n\n{ex.StackTrace}",
                true);
            return;
        }
        finally
        {
            SetPipelinePhase(AnalysisPipelinePhase.Idle);
        }

        if (_exploreHost)
        {
            // The shell can switch between Data and Maps while their shared TabView is disabled.
            // Dispatch its live destination after re-enabling ordinary selection events, so a
            // further switch during an awaited population is handled normally.
            cancellationToken.ThrowIfCancellationRequested();
            if (_retirement?.IsStopping == true || !ReferenceEquals(openedSource, _session.AnalysisResult)) return;
            await PopulateLoadTabAsync(SubTabView.SelectedItem);
        }
        profile?.Log(filePath);

        async Task PopulateLoadTabAsync(object? selectedTabForAutoPopulate)
        {
            if (profile == null)
            {
                await AutoPopulateCurrentTabAsync(selectedTabForAutoPopulate);
            }
            else
            {
                await profile.TimeAsync("Current tab population",
                    () => AutoPopulateCurrentTabAsync(selectedTabForAutoPopulate));
            }
        }
    }

    private async void OpenMinidumpButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".dmp");
        picker.FileTypeFilter.Add(".esm");
        picker.FileTypeFilter.Add(".esp");
        picker.FileTypeFilter.Add(".fxs");
        picker.FileTypeFilter.Add(".fos");
        // A J2ME Travels title IS its JAR — one PKZIP that constitutes the whole install.
        picker.FileTypeFilter.Add(".jar");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var file = await picker.PickSingleFileAsync();
        if (file == null || _retirement?.IsStopping == true) return;

        MinidumpPathTextBox.Text = file.Path;
        _analysisResult = null;
        _carvedFiles.ReplaceAll([]);
        _allCarvedFiles.Clear();
        HexViewer.Clear();
        ResetSubTabs();
        UpdateButtonStates();
    }

    /// <summary>
    ///     Opens a classic game INSTALL as the analysis source. Those titles predate the plugin
    ///     era and ship no single master file, so the analyzable unit is the folder (or, for the
    ///     J2ME Travels titles, the one JAR that is the whole install, which the file picker takes).
    /// </summary>
    private async void OpenGameFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker,
            WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

        var folder = await picker.PickSingleFolderAsync();
        if (folder == null || _retirement?.IsStopping == true) return;

        MinidumpPathTextBox.Text = folder.Path;
        _analysisResult = null;
        _carvedFiles.ReplaceAll([]);
        _allCarvedFiles.Clear();
        HexViewer.Clear();
        ResetSubTabs();
        UpdateButtonStates();
    }

    private async void ParseButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPaneOperationAsync(ParseCurrentSourceAsync);
    }

    private async Task ParseCurrentSourceAsync()
    {
        if (_session.IsSaveFile && _session.SaveData != null)
        {
            await PopulateSaveBrowserAsync();
            return;
        }

        if (_session.SemanticResult == null)
        {
            await EnsureSemanticParseAsync();
        }

        if (_session.SemanticResult != null)
        {
            await PopulateDataBrowserAsync();
        }
    }

    #endregion

#region Results ListView Events

    private void ResultsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsListView.SelectedItem is CarvedFileEntry f) HexViewer.NavigateToOffset(f.Offset);
    }

    private void ResultsListView_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: CarvedFileEntry entry })
        {
            _contextMenuTarget = entry;
            CopyFilenameMenuItem.IsEnabled = !string.IsNullOrEmpty(entry.FileName);
        }
        else
        {
            _contextMenuTarget = ResultsListView.SelectedItem as CarvedFileEntry;
            CopyFilenameMenuItem.IsEnabled =
                _contextMenuTarget != null && !string.IsNullOrEmpty(_contextMenuTarget.FileName);
        }
    }

    private void CopyOffset_Click(object sender, RoutedEventArgs e)
    {
        var target = _contextMenuTarget ?? ResultsListView.SelectedItem as CarvedFileEntry;
        if (target != null) ClipboardHelper.CopyText($"0x{target.Offset:X8}");
    }

    private void CopyFilename_Click(object sender, RoutedEventArgs e)
    {
        var target = _contextMenuTarget ?? ResultsListView.SelectedItem as CarvedFileEntry;
        if (target != null && !string.IsNullOrEmpty(target.FileName)) ClipboardHelper.CopyText(target.FileName);
    }

    private void GoToStart_Click(object sender, RoutedEventArgs e)
    {
        var target = _contextMenuTarget ?? ResultsListView.SelectedItem as CarvedFileEntry;
        if (target != null) HexViewer.NavigateToOffset(target.Offset);
    }

    private void GoToEnd_Click(object sender, RoutedEventArgs e)
    {
        var target = _contextMenuTarget ?? ResultsListView.SelectedItem as CarvedFileEntry;
        if (target != null)
        {
            var endOffset = target.Offset + target.Length - 16;
            if (endOffset > 0) HexViewer.NavigateToOffset(endOffset);
        }
    }

    #endregion

    #region Text Changed Events

    private void MinidumpPathTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Explore owns source replacement and draining. WinUI can deliver this notification
        // after analysis has already started for a programmatically assigned path.
        if (_exploreHost)
        {
            UpdateButtonStates();
            return;
        }
        var currentPath = MinidumpPathTextBox.Text;
        if (currentPath != _lastInputPath && FileTypeDetector.IsSupportedSource(currentPath))
        {
            _lastInputPath = currentPath;
            if (_analysisResult != null)
            {
                _analysisResult = null;
                _carvedFiles.ReplaceAll([]);
                _allCarvedFiles.Clear();
                HexViewer.Clear();
                ResetSubTabs();
            }
        }

        UpdateButtonStates();
    }


    #endregion

    #region Results List Sorting

    private void SortByOffset_Click(object sender, RoutedEventArgs e) =>
        ApplySort(CarvedFilesSorter.SortColumn.Offset);

    private void SortByLength_Click(object sender, RoutedEventArgs e) =>
        ApplySort(CarvedFilesSorter.SortColumn.Length);

    private void SortByType_Click(object sender, RoutedEventArgs e) =>
        ApplySort(CarvedFilesSorter.SortColumn.Type);

    private void SortByFilename_Click(object sender, RoutedEventArgs e) =>
        ApplySort(CarvedFilesSorter.SortColumn.Filename);

    private void ApplySort(CarvedFilesSorter.SortColumn col)
    {
        _sorter.CycleSortState(col);
        UpdateSortIcons();
        RefreshSortedList();
    }

    #endregion
}
