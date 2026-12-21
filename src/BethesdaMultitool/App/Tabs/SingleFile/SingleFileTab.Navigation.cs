using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Layouts;
using Slfx77.Multitool.Core.Workflows;

namespace BethesdaMultitool;

// ── Unified Navigation Location Types ──
#pragma warning disable S2094 // Abstract base for sealed record hierarchy (pattern matching)
/// <summary>Base type for an entry in the tab's unified back/forward navigation history.</summary>
internal abstract record UnifiedNavLocation;
#pragma warning restore S2094
/// <summary>
///     A navigation history entry pointing at a node in the data browser tree, with the quest page's mode and scroll
///     position when the node is a Daggerfall quest record (<see cref="QuestRecordDetails" />).
/// </summary>
internal sealed record DataBrowserNavLocation(EsmBrowserNode Node, DaggerfallQuestPageState? Quest = null,
    TriggerListExpansion? Triggers = null)
    : UnifiedNavLocation;

/// <summary>A navigation history entry capturing a world map view state.</summary>
internal sealed record WorldMapNavLocation(WorldMapControl.WorldNavState State) : UnifiedNavLocation;

/// <summary>A named Morrowind place reached from the map or framed by its 3D action.</summary>
internal sealed record MorrowindPlaceNavLocation(WorldViewFocus MapFocus, bool Show3D) : UnifiedNavLocation;

/// <summary>A sidecar document and its viewport within the currently loaded set of diagrams.</summary>
internal sealed record DialogueViewNavLocation(int Revision, int Index, double X, double Y, float Zoom,
    string? PluginEntryId = null, string? PluginNodeId = null) : UnifiedNavLocation;

/// <summary>
///     A navigation history entry for the dialogue viewer: the step (its topic, the player's line, where it came from,
///     the selected response, the filters and how it was entered), the response list's first visible row (the scroll
///     anchor, QUEST-DIALOGUE-UI P3-1, M7), and the topic node shown with the dialogue tree it belongs to: a restore
///     uses that node while the tree is the loaded one (a dump's synthetic id-0 topics share one id), else it
///     resolves the step's ids again. It also carries the conversation path (the trail, its current stop stamped at
///     the capture): a restore puts it back while the tree is the loaded one, else the path starts at the step.
/// </summary>
internal sealed record DialogueNavLocation(
    Core.EsmView.Dialogue.DialogueStep Step,
    int FirstVisibleRow,
    Core.Formats.Esm.Models.Dialogue.TopicDialogueNode? Node = null,
    Core.Formats.Esm.Models.Dialogue.DialogueTreeResult? Tree = null,
    Core.EsmView.Dialogue.DialogueTrail? Trail = null) : UnifiedNavLocation;

/// <summary>A navigation history entry for the Layouts tab: the entry shown and its page, from zero.</summary>
internal sealed record LayoutNavLocation(LayoutEntry Entry, int Page) : UnifiedNavLocation;

/// <summary>
///     A FormID-indexed record node plus its parent chain, captured while the index build walks the
///     tree — navigation's parent lookup is O(1) instead of an O(all-records) reference scan over
///     every type group's children.
/// </summary>
internal readonly record struct FormIdNodeEntry(
    EsmBrowserNode Node,
    EsmBrowserNode Category,
    EsmBrowserNode Type);

/// <summary>
///     Navigation: unified back/forward history across all tabs, and FormID link navigation. The sequencing (every
///     wait, the ticket checks, the commit-point history push) is Core's <see cref="RecordLinkNavigation" /> and
///     <see cref="RecordTreeReveal" />; this file supplies their WinUI steps.
/// </summary>
public sealed partial class SingleFileTab
{
    /// <summary>Publication authority of this document's navigations (NAV-AUTHORITY).</summary>
    private readonly RecordNavigationAuthority _navAuthority = new();

    /// <summary>
    ///     The unified Back and Forward history; each entry carries the source generation it was made under.
    /// </summary>
    private readonly RecordNavigationHistory<UnifiedNavLocation> _navHistory = new();

    private Task? _formIdBuildTask;
    private Dictionary<uint, FormIdNodeEntry>? _formIdNodeIndex;
    private HashSet<uint> _ambiguousPlacementFormIds = [];

    /// <summary>
    ///     True only while a navigation publishes synchronously (the record panel, a restored location), so the
    ///     selection, dialogue and world map handlers it triggers push no history entry of their own.
    /// </summary>
    private bool _isNavigating;

    /// <summary>
    ///     Invalidation token for in-flight index builds. ResetNavigation bumps it; a build
    ///     orphaned by a reload/load-order change sees the mismatch and skips publication,
    ///     so it can never install a stale index (or _flatListBuilt) over the next load's state.
    /// </summary>
    private int _navIndexGeneration;

    /// <summary>
    ///     The search box's sets made by code (the deep-target filter jump, the occurrence list, a reveal clearing the
    ///     filter) whose TextChanged has not been handled yet: WinUI raises it after the set returns, so
    ///     <c>EsmSearchBox_TextChanged</c> asks this first and leaves the tree the set built (look 114, X1).
    /// </summary>
    private readonly SearchBoxTextSets _searchBoxSets = new();

    /// <summary>
    ///     Builds a lookup from FormID to EsmBrowserNode by walking the data model tree.
    ///     Runs on a background thread (pre-build) or the UI thread (fallback). All inputs are
    ///     parameters captured at launch: re-reading instance fields mid-task would race a reload
    ///     that swaps them, and _session.EffectiveResolver enumerates LoadOrder.Entries — an
    ///     ObservableCollection the UI thread Clear()s/Add()s, so it must never be evaluated here.
    /// </summary>
    private void BuildFormIdNodeIndex(
        ObservableCollection<EsmBrowserNode> tree,
        RecordCollection? allRecords,
        FormIdResolver? resolver,
        Dictionary<uint, List<WorldPlacement>>? placementIndex,
        FormUsageIndex? usageIndex,
        IReadOnlyDictionary<uint, RaceRecord>? raceLookup,
        Dictionary<uint, List<(uint FormId, string? Name)>>? factionMembersIndex,
        int generation)
    {
        // Ensure all children are loaded (same as search index building)
        if (!_flatListBuilt)
        {
            EnsureAllChildrenLoaded(
                tree,
                allRecords,
                resolver,
                placementIndex,
                usageIndex,
                raceLookup,
                factionMembersIndex);
            if (generation != Volatile.Read(ref _navIndexGeneration)) return;
            _flatListBuilt = true;
        }

        var index = new Dictionary<uint, FormIdNodeEntry>();
        var placementIds = new HashSet<uint>();
        var ambiguousPlacements = new HashSet<uint>();

        foreach (var category in tree)
        {
            // Snapshot each level under its collection lock — a UI re-sort (SortRecordChildren)
            // can Clear+Add these same ObservableCollections while this background walk reads them.
            List<EsmBrowserNode> typeNodes;
            lock (category.Children)
            {
                typeNodes = category.Children.ToList();
            }

            foreach (var typeNode in typeNodes)
            {
                List<EsmBrowserNode> records;
                lock (typeNode.Children)
                {
                    records = typeNode.Children.ToList();
                }

                foreach (var record in records)
                {
                    if (record.FormIdHex != null &&
                        uint.TryParse(record.FormIdHex.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null,
                            out var formId))
                    {
                        // The walk is already at the parent chain — capture it so navigation never
                        // has to search for it.
                        index.TryAdd(formId, new FormIdNodeEntry(record, category, typeNode));
                        if (record.DataObject is PlacementBrowserEntry && !placementIds.Add(formId))
                        { ambiguousPlacements.Add(formId); }
                    }
                }
            }
        }

        if (generation != Volatile.Read(ref _navIndexGeneration)) return;
        _formIdNodeIndex = index;
        _ambiguousPlacementFormIds = ambiguousPlacements;
    }

    // ── Unified Navigation ──

    /// <summary>Captures the current location across all tabs.</summary>
    private UnifiedNavLocation? CaptureCurrentLocation()
    {
        if (ReferenceEquals(SubTabView.SelectedItem, DialogueViewsTab))
        {
            return DialogueViewsSidecar.CaptureLocation();
        }

        if (ReferenceEquals(SubTabView.SelectedItem, DataBrowserTab))
        {
            return _selectedBrowserNode?.NodeType == "Record"
                ? new DataBrowserNavLocation(_selectedBrowserNode, _questDetails?.CaptureState(_selectedBrowserNode),
                    _triggerList?.Copy())
                : null;
        }

        if (ReferenceEquals(SubTabView.SelectedItem, WorldMapTab))
        {
            if (_selectedWorldObject is { } place && FindMorrowindPlaceTarget(place).HasValue)
            {
                return new MorrowindPlaceNavLocation(WorldMapControl.CaptureViewFocus() with { Selected = place },
                    WorldViewModeComboBox.SelectedIndex == 1);
            }
            return new WorldMapNavLocation(WorldMapControl.CaptureNavState());
        }

        if (ReferenceEquals(SubTabView.SelectedItem, DialogueViewerTab))
        {
            return _currentDialogueStep != null
                ? new DialogueNavLocation(_currentDialogueStep, DialogueFirstVisibleRow(),
                    _currentDialogueTopic, _session.DialogueTree, _dialogueStepper?.Capture())
                : null;
        }

        if (ReferenceEquals(SubTabView.SelectedItem, LayoutsTab))
        {
            return CurrentLayout is { } shown ? new LayoutNavLocation(shown.Entry, shown.Page) : null;
        }

        return null;
    }

    /// <summary>Pushes a navigation location onto the unified back stack.</summary>
    private void PushUnifiedNav()
    {
        var location = CaptureCurrentLocation();
        if (location == null)
        {
            return;
        }

        _navHistory.Push(location, _navAuthority.SourceGeneration);
        UpdateUnifiedNavButtons();
    }

    internal async void UnifiedBack_Click(object _, RoutedEventArgs _e)
    {
        // With the Dialogue tab in front, Back steps the conversation path first; it adds no window history entry.
        var dialogueInFront = ReferenceEquals(SubTabView.SelectedItem, DialogueViewerTab);
        if (Core.EsmView.Dialogue.DialogueStepKeys.PathFirst(dialogueInFront, _dialogueStepper?.Trail.CanBack == true))
        {
            _ = _dialogueStepper!.TryBack();
            return;
        }

        var latest = _navAuthority.Latest;
        if (!_navHistory.CanGoBack(latest))
        {
            return;
        }

        // A link still waiting answers Back with its own origin (the old push at the click); else the newest entry.
        var current = CaptureCurrentLocation();
        if (!_navHistory.TryReturnToPending(current, latest, out var target) &&
            !_navHistory.TryBack(current, _navAuthority.SourceGeneration, out target))
        {
            // Only entries of a replaced source were left; they were dropped, never restored.
            UpdateUnifiedNavButtons();
            return;
        }

        try
        {
            await RestoreNavLocationAsync(target, _navAuthority.Begin());
        }
        catch (OperationCanceledException)
        {
            // A cancelled stage is no failure: this move publishes nothing more.
        }
        catch (Exception exception)
        {
            LogNavigationFailure(exception);
        }
        finally
        {
            // The history already moved: the buttons show it as it stands, also after a failed restore.
            UpdateUnifiedNavButtons();
        }
    }

    internal async void UnifiedForward_Click(object _, RoutedEventArgs _e)
    {
        // With the Dialogue tab in front, Forward steps the conversation path first, as Back does.
        var dialogueInFront = ReferenceEquals(SubTabView.SelectedItem, DialogueViewerTab);
        if (Core.EsmView.Dialogue.DialogueStepKeys.PathFirst(dialogueInFront,
                _dialogueStepper?.Trail.CanForward == true))
        {
            _ = _dialogueStepper!.TryForward();
            return;
        }

        if (!_navHistory.CanGoForward(_navAuthority.Latest))
        {
            return;
        }

        if (!_navHistory.TryForward(CaptureCurrentLocation(), _navAuthority.SourceGeneration, out var target))
        {
            UpdateUnifiedNavButtons();
            return;
        }

        try
        {
            await RestoreNavLocationAsync(target, _navAuthority.Begin());
        }
        catch (OperationCanceledException)
        {
            // A cancelled stage is no failure: this move publishes nothing more.
        }
        catch (Exception exception)
        {
            LogNavigationFailure(exception);
        }
        finally
        {
            UpdateUnifiedNavButtons();
        }
    }

    /// <summary>
    ///     Logs a navigation whose stage failed; nothing more is published, and the history and the selection stay as
    ///     the sequence left them. The handlers that await a navigation are async void: an exception reaching one
    ///     would end the process.
    /// </summary>
    private static void LogNavigationFailure(Exception exception) =>
        Core.Diagnostics.Logger.Instance.Warn("[Records] Navigation failed: {0}", exception);

    /// <summary>
    ///     Restores a history location: its tab and state synchronously (with the navigation flag set), then, for a
    ///     record, the tree reveal under <paramref name="ticket" />.
    /// </summary>
    private async Task RestoreNavLocationAsync(UnifiedNavLocation location, RecordNavigationTicket ticket)
    {
        switch (location)
        {
            case DialogueViewNavLocation diagram when DialogueViewsSidecar.CanRestore(diagram):
                PublishAsNavigation(() =>
                {
                    TrySelectSubTab(AnalysisSubTab.DialogueViews);
                    DialogueViewsSidecar.RestoreLocation(diagram);
                });
                break;

            case DataBrowserNavLocation db:
                PublishAsNavigation(() =>
                {
                    TrySelectSubTab(AnalysisSubTab.Records);
                    _questDetails?.PrepareRestore(db.Node, db.Quest);
                });
                await RevealRecordAsync(db.Node, ticket, db.Triggers);
                break;

            case MorrowindPlaceNavLocation place:
                PublishAsNavigation(() => RestoreMorrowindPlaceLocation(place));
                break;

            case WorldMapNavLocation wm:
                PublishAsNavigation(() =>
                {
                    TrySelectSubTab(AnalysisSubTab.World);
                    WorldMapControl.RestoreNavState(wm.State);
                });
                break;

            case DialogueNavLocation dl:
                PublishAsNavigation(() =>
                {
                    TrySelectSubTab(AnalysisSubTab.Dialogue);
                    // The step restores its filters, its player line and its selection; a stale step shows its state.
                    // The list scrolls after its first layout to the selected row, else the first visible row it
                    // had, and the restored selected row takes the focus (M7, S2). The path comes back with it while
                    // the tree is the loaded one, else it starts at the step shown; a restore adds no stop (T3).
                    var sameTree = ReferenceEquals(dl.Tree, _session.DialogueTree);
                    if (NavigateToDialogueStep(dl.Step, pushToStack: false, sameTree ? dl.Node : null,
                            anchorRow: dl.FirstVisibleRow, focusList: dl.Step.SelectedResponseFormId is not null))
                    {
                        Stepper.Restore(sameTree && dl.Trail is { Current: not null } trail
                            ? trail
                            : Core.EsmView.Dialogue.DialogueTrail.Start(_currentDialogueStep!, _currentDialogueTopic));
                    }
                });
                break;

            case LayoutNavLocation layout:
                PublishAsNavigation(() =>
                {
                    TrySelectSubTab(AnalysisSubTab.Layouts);
                    ShowLayout(layout.Entry, layout.Page);
                });
                break;
        }
    }

    /// <summary>
    ///     The record's "View in Layouts": opens the selected record's entry in the Layouts tab, under the navigation
    ///     authority as "Open in the Dialogue tab" is (<see cref="OpenQuestInDialogue" />). A ticket is taken at the
    ///     click (a record link still waiting loses its authority), the origin, this record, is pushed with the
    ///     ticket's source generation, and the tab and the entry are shown in one synchronous publication, so Back
    ///     returns to the record and Forward to the entry.
    /// </summary>
    private void ViewLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBrowserNode is not { NodeType: "Record" } node ||
            FindRecordLayout(WorldRecordId(node)) is not { } entry)
        {
            return;
        }

        var ticket = _navAuthority.Begin();
        if (CaptureCurrentLocation() is { } origin)
        {
            _navHistory.Push(origin, ticket.SourceGeneration);
            UpdateUnifiedNavButtons();
        }

        PublishAsNavigation(() =>
        {
            TrySelectSubTab(AnalysisSubTab.Layouts);
            ShowLayout(entry, 0);
        });
    }

    /// <summary>Runs a synchronous publication with the navigation flag set, restoring the flag afterwards.</summary>
    private void PublishAsNavigation(Action publish)
    {
        var previous = _isNavigating;
        _isNavigating = true;
        try
        {
            publish();
        }
        finally
        {
            _isNavigating = previous;
        }
    }

    /// <summary>
    ///     Projects this document's history only when its owning pane has navigation authority. With the Dialogue tab
    ///     in front, a button is also enabled when the conversation path can move that way (the window's Back and
    ///     Forward ask the path first).
    /// </summary>
    internal void UpdateUnifiedNavButtons()
    {
        var latest = _navAuthority.Latest;
        var dialogueInFront = ReferenceEquals(SubTabView.SelectedItem, DialogueViewerTab);
        var trail = _dialogueStepper?.Trail;
        MainWindow.Instance?.SetNavButtonStates(this,
            _navHistory.CanGoBack(latest) ||
            Core.EsmView.Dialogue.DialogueStepKeys.PathFirst(dialogueInFront, trail?.CanBack == true),
            _navHistory.CanGoForward(latest) ||
            Core.EsmView.Dialogue.DialogueStepKeys.PathFirst(dialogueInFront, trail?.CanForward == true));
    }

    /// <summary>Called by WorldMapControl.BeforeNavigate to push unified nav state.</summary>
    private void WorldMap_BeforeNavigate()
    {
        if (!_isNavigating)
        {
            PushUnifiedNav();
        }
    }

    // ── FormID Navigation ──

    /// <summary>
    ///     Navigates to the record with the given FormID, updating the detail panel and tree selection.
    /// </summary>
#pragma warning disable S3168 // async void is required for UI event handler lambdas
    private async void NavigateToFormId(uint formId)
#pragma warning restore S3168
    {
        try
        {
            await NavigateToFormIdAsync(formId, pushHistory: !_isNavigating);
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

    /// <summary>
    ///     Navigates to the record with the given FormID, updating the detail panel and tree selection; pushes the
    ///     location of the click onto the unified history when <paramref name="pushHistory" /> is set (the way back to
    ///     a quest page navigates without a push), at the commit point only. With
    ///     <paramref name="requireExistingRecord" /> (Dialogue Views) the tab and the history stay as they are until
    ///     the record is found, and a reference to no record shows the sidecar's own notice.
    /// </summary>
    private async Task NavigateToFormIdAsync(uint formId, bool pushHistory, bool requireExistingRecord = false, uint? authoredId = null)
    {
        var host = new RecordLinkHost(this, CaptureStatus(), authoredId);
        var origin = pushHistory ? CaptureCurrentLocation() : null;
        await RecordLinkNavigation.NavigateAsync(
            host,
            _navAuthority,
            _navHistory,
            new RecordLinkRequest<UnifiedNavLocation>(formId, origin, requireExistingRecord),
            UpdateUnifiedNavButtons,
            RevealRecordAsync);
    }

    /// <summary>
    ///     Reveals a record of the current tree under <paramref name="ticket" /> (Core's sequence, WinUI steps).
    /// </summary>
    private Task<RecordNavigationOutcome> RevealRecordAsync(EsmBrowserNode target, RecordNavigationTicket ticket) =>
        RevealRecordAsync(target, ticket, null);

    private Task<RecordNavigationOutcome> RevealRecordAsync(EsmBrowserNode target, RecordNavigationTicket ticket,
        TriggerListExpansion? triggers) =>
        _recordsPage is not null
            ? RevealOnPageAsync(target, ticket)
            : RecordTreeReveal.RevealAsync(new RecordTreeSurface(this, triggers), RecordNavigationPause.Default,
                _navAuthority, ticket, target);

    /// <summary>
    ///     Returns true if the FormID resolves to a known record in the browser tree
    ///     or is present in the FormIdMap (unparsed but exists in the file).
    /// </summary>
    private bool IsFormIdNavigable(uint formId)
    {
        if (_formIdNodeIndex != null && _formIdNodeIndex.ContainsKey(formId))
        {
            return true;
        }

        // Dialogue topics and INFOs are navigable via the Dialogue Browser
        if (_session.DialogueFormIdIndex?.ContainsKey(formId) == true)
        {
            return true;
        }

        // Also check FormIdMap — the record exists in the file even if not in the tree index yet
        return _session.AnalysisResult?.FormIdMap?.ContainsKey(formId) == true;
    }

    /// <summary>
    ///     Resets navigation state (called from ResetSubTabs and OnLoadOrderChanged).
    /// </summary>
    private void ResetNavigation()
    {
        // Invalidate any in-flight background index build BEFORE clearing state — the orphaned
        // task keeps running (we can't await it here), but the generation mismatch stops it from
        // publishing a stale _formIdNodeIndex/_flatListBuilt over the next load's tree.
        Interlocked.Increment(ref _navIndexGeneration);
        // Every navigation still waiting belongs to the state this reset tears down: retire its ticket.
        _navAuthority.RenewSource();
        _navHistory.Clear();
        _formIdNodeIndex = null;
        _ambiguousPlacementFormIds = [];
        _formIdBuildTask = null;
        UpdateUnifiedNavButtons();
    }

    /// <summary>
    ///     Puts <paramref name="text" /> in the search box from code, recorded first (<see cref="SearchBoxTextSets" />)
    ///     so the TextChanged WinUI raises after this returns leaves the tree the caller builds. A box that already
    ///     holds the text is not set (no TextChanged would follow).
    /// </summary>
    private void SetSearchTextFromCode(string text)
    {
        if (_searchBoxSets.Begin(EsmSearchBox.Text, text))
        {
            EsmSearchBox.Text = text;
        }
    }

    /// <summary>
    ///     Lands on a record too deep in its type group to realize scroll context for: applies the
    ///     FormID as the search filter (so the tree shows just the target ± a handful of matches,
    ///     realized instantly) and selects it. The query stays visible in the search box — clearing
    ///     it restores the full tree, same as any search.
    /// </summary>
    private void JumpToNodeViaFilter(EsmBrowserNode target, string formIdHex)
    {
        // A set made by code: its TextChanged, raised after this returns, must not re-filter (and stomp the
        // selection) 250ms later.
        SetSearchTextFromCode(formIdHex);
        _currentSearchQuery = formIdHex;
        FilterAndRebuildTreeView(formIdHex);

        // The filtered tree is ≤200 wrapper nodes around the SAME EsmBrowserNode instances.
        foreach (var rootNode in EsmTreeView.RootNodes)
        {
            foreach (var typeNode in rootNode.Children)
            {
                foreach (var recordNode in typeNode.Children)
                {
                    if (!ReferenceEquals(recordNode.Content, target))
                    {
                        continue;
                    }

                    EsmTreeView.SelectedNode = recordNode;
                    EsmTreeView.UpdateLayout();
                    if (EsmTreeView.ContainerFromNode(recordNode) is UIElement container)
                    {
                        container.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true });
                    }

                    return;
                }
            }
        }
    }

    /// <summary>
    ///     Computes the approximate flat (visible) index of a record node in the TreeView,
    ///     accounting for expanded/collapsed nodes. Used for scroll position estimation.
    /// </summary>
    private int ComputeFlatNodeIndex(TreeViewNode categoryNode, TreeViewNode typeNode, int recordIndex)
    {
        var index = 0;
        foreach (var root in EsmTreeView.RootNodes)
        {
            index++; // The category node itself
            if (root == categoryNode)
            {
                if (root.IsExpanded)
                {
                    foreach (var child in root.Children)
                    {
                        index++; // The type node
                        if (child == typeNode)
                        {
                            return index + recordIndex;
                        }

                        if (child.IsExpanded)
                        {
                            index += child.Children.Count;
                        }
                    }
                }

                return index;
            }

            if (root.IsExpanded)
            {
                foreach (var child in root.Children)
                {
                    index++; // Type node
                    if (child.IsExpanded)
                    {
                        index += child.Children.Count;
                    }
                }
            }
        }

        return index;
    }

    /// <summary>
    ///     The record browser's steps of a link navigation (the bodies of the old NavigateToFormIdAsync).
    /// </summary>
    private sealed class RecordLinkHost(SingleFileTab tab, WorkflowStatusReporter? workflowStatus, uint? authoredId)
        : IRecordLinkHost<EsmBrowserNode>
    {
        /// <summary>The decision of TryNavigateToDialogueRecord, without its publication.</summary>
        public bool RoutesToDialogue(uint formId) => tab._session.DialogueFormIdIndex is { } index
            ? index.ContainsKey(formId)
            : tab.IsUnpopulatedTes3DialogueRecord(formId) || tab.IsUnpopulatedFalloutScriptLink(formId);

        public void RouteToDialogue(uint formId) => _ = tab.TryNavigateToDialogueRecord(formId);

        public void SelectRecordsTab()
        {
            // Switch to Records tab FIRST so progress bar is visible during loading
            if (!ReferenceEquals(tab.SubTabView.SelectedItem, tab.DataBrowserTab))
            {
                tab.TrySelectSubTab(AnalysisSubTab.Records);
            }
        }

        // Ensure Records tree is populated before FormID lookup. The tree lazily initializes on first tab visit via
        // SelectionChanged, but that handler is fire-and-forget; the navigation awaits it here.
        public bool TreeMissing => tab._esmBrowserTree == null && tab._session.HasBrowsableRecords;

        public Task PrepareRecordsAsync() => tab.EnsureSemanticParseAsync();

        public bool RecordsPrepared => tab._session.SemanticResult != null;

        public Task PopulateTreeAsync() => tab.PopulateDataBrowserAsync();

        public bool IndexReady => tab._formIdNodeIndex != null;

        public Task? IndexBuild => tab._formIdBuildTask;

        public void BeginIndexWait()
        {
            // Wait for the background index build WITH visible feedback: on a huge merged tree the
            // build walks every record and this wait is long; it used to read as a hang because the
            // populate's finally block had just cleared the status text the build set.
            tab.ParseProgressBar.Visibility = Visibility.Visible;
            tab.ParseProgressBar.IsIndeterminate = true;
            RuntimeLocalization.SetText(tab.ParseStatusText, "Status_BuildingNavIndex");
            workflowStatus?.SetStatusResource("Status_BuildingNavIndex");
        }

        public void EndIndexWait()
        {
            tab.ParseProgressBar.Visibility = Visibility.Collapsed;
            tab.ParseProgressBar.IsIndeterminate = false;
            RuntimeLocalization.SetRaw(tab.ParseStatusText, TextBlock.TextProperty, "");
            workflowStatus?.SetStatus("");
        }

        public void BuildIndexNow()
        {
            // Fallback: build synchronously if background didn't run. Safe to evaluate
            // _session.EffectiveResolver here; this path runs on the UI thread.
            if (tab._esmBrowserTree is { } currentTree)
            {
                tab.BuildFormIdNodeIndex(
                    currentTree,
                    tab._session.EffectiveRecords,
                    tab._session.EffectiveResolver,
                    tab._placementIndex,
                    tab._usageIndex,
                    tab._raceLookup,
                    tab._factionMembersIndex,
                    Volatile.Read(ref tab._navIndexGeneration));
            }
        }

        public bool IsAmbiguous(uint formId) => tab._ambiguousPlacementFormIds.Contains(formId);

        public EsmBrowserNode? Find(uint formId) =>
            tab._formIdNodeIndex is { } index && index.TryGetValue(formId, out var entry) ? entry.Node : null;

        public void ShowOccurrences(uint formId)
        {
            // A FormID link cannot choose between physical occurrences. Present the existing
            // searchable list with source/offset labels instead of silently selecting the first.
            if (tab._recordsPage is not null)
            {
                _ = tab.ShowOccurrencesOnPageAsync(formId);
                return;
            }

            tab.SetSearchTextFromCode($"{formId:X8}");
            tab._currentSearchQuery = tab.EsmSearchBox.Text;
            tab.FilterAndRebuildTreeView(tab._currentSearchQuery);
            tab._selectedBrowserNode = null;
            tab._questDetails?.Leave();
            tab.MusicRecordPanel.Leave();
            tab.PropertyPanel.Children.Clear();
            tab.ShowRecordTitleOnly();
            tab.ViewWorldspaceButton.Visibility = Visibility.Collapsed;
            tab.ViewInWorldButton.Visibility = Visibility.Collapsed;
            tab.ViewNpcButton.Visibility = Visibility.Collapsed;
            tab.ViewLayoutButton.Visibility = Visibility.Collapsed;
            RuntimeLocalization.SetText(tab.SelectedRecordTitle, "Records_ChooseOccurrence", $"0x{formId:X8}");
        }

        // A record not in the data browser tree: the Records pane's InfoBar says so (Records_NavigationFailed)
        public void ShowUnavailable(uint formId) => tab.ShowRecordLinkUnavailable(formId);

        public void ShowUnresolved(uint formId) => tab.DialogueViewsSidecar.ShowUnresolvedReference(authoredId ?? formId);
    }

    /// <summary>The record tree's steps of a reveal (the bodies of this file's former reveal method).</summary>
    private sealed class RecordTreeSurface(SingleFileTab tab, TriggerListExpansion? triggers) : IRecordTreeSurface<EsmBrowserNode, TreeViewNode>
    {
        // Update the detail panel; the selection's own history push is suppressed while a navigation publishes.
        public void ShowRecord(EsmBrowserNode record) => tab.PublishAsNavigation(() => tab.SelectBrowserNode(record, triggers));

        public void ClearSearchFilter()
        {
            // Clear any active search filter that might hide the target. The box's TextChanged comes after this
            // returns, during the reveal's first wait: as a set made by code it leaves this tree, which the reveal is
            // expanding, standing (look 114, X1).
            if (!string.IsNullOrEmpty(tab._currentSearchQuery))
            {
                tab._currentSearchQuery = "";
                tab.SetSearchTextFromCode("");
                tab.RebuildTreeViewFromSource();
            }
        }

        public bool HasTree => tab._esmBrowserTree != null;

        public bool TryFindParents(EsmBrowserNode record, out EsmBrowserNode? category, out EsmBrowserNode? type)
        {
            // Find the target's parent chain: O(1) via the FormID index when available (the index build
            // captured Category/Type alongside each node); the fallback full scan re-walks EVERY type
            // group's children on the UI thread.
            category = null;
            type = null;
            if (record.FormIdHex != null &&
                uint.TryParse(record.FormIdHex.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null,
                    out var targetFormId) &&
                tab._formIdNodeIndex?.TryGetValue(targetFormId, out var indexEntry) == true &&
                ReferenceEquals(indexEntry.Node, record))
            {
                category = indexEntry.Category;
                type = indexEntry.Type;
                return true;
            }

            if (tab._esmBrowserTree is not { } tree)
            {
                return false;
            }

            // Snapshot each level under its collection lock; the background _formIdBuildTask
            // (and the search pre-load) populate these same ObservableCollections concurrently;
            // a lock-free enumeration/Contains during their Adds is a torn-read GC hole.
            foreach (var candidateCategory in tree)
            {
                List<EsmBrowserNode> typeNodes;
                lock (candidateCategory.Children)
                {
                    typeNodes = [.. candidateCategory.Children];
                }

                foreach (var typeNode in typeNodes)
                {
                    bool containsTarget;
                    lock (typeNode.Children)
                    {
                        containsTarget = typeNode.Children.Contains(record);
                    }

                    if (containsTarget)
                    {
                        category = candidateCategory;
                        type = typeNode;
                        return true;
                    }
                }
            }

            return false;
        }

        public TreeViewNode? FindRoot(EsmBrowserNode category)
        {
            // Walk TreeView nodes to find matching category
            foreach (var rootNode in tab.EsmTreeView.RootNodes)
            {
                if (rootNode.Content == category)
                {
                    return rootNode;
                }
            }

            return null;
        }

        public TreeViewNode? FindChild(TreeViewNode parent, EsmBrowserNode content)
        {
            foreach (var child in parent.Children)
            {
                if (child.Content == content)
                {
                    return child;
                }
            }

            return null;
        }

        // Expanding a category triggers EsmTreeView_Expanding, which creates its type children; expanding a type
        // starts the progressive loading of its records.
        public bool ExpandNow(TreeViewNode item)
        {
            if (item.IsExpanded)
            {
                return false;
            }

            item.IsExpanded = true;
            return true;
        }

        public IRecordRealization? TakePendingRealization(TreeViewNode typeItem, EsmBrowserNode target)
        {
            // Take ownership of this node's pending realization so the scroll-based loader
            // (LoadNextPendingBatches) can't double-add to it while the reveal yields between batches.
            if (!tab._pendingTreeLoads.TryGetValue(typeItem, out var pending))
            {
                return null;
            }

            tab._pendingTreeLoads.Remove(typeItem);
            return new PendingRealization(tab, typeItem, pending.AllChildren, pending.LoadedCount,
                pending.AllChildren.IndexOf(target));
        }

        // Deep target: realizing tens of thousands of prefix TreeViewNodes into an expanded WinUI TreeView
        // effectively freezes the app (every Add resyncs the control's flat list). Jump via the existing search
        // filter instead; the target renders immediately in a ≤200-node filtered tree.
        public bool TryJumpViaFilter(EsmBrowserNode target)
        {
            if (target.FormIdHex is not { } formIdHex)
            {
                return false;
            }

            tab.JumpToNodeViaFilter(target, formIdHex);
            return true;
        }

        // Force layout so containers are realized for the newly added children
        public void UpdateLayout() => tab.EsmTreeView.UpdateLayout();

        public TreeViewNode? FindRecordItem(TreeViewNode typeItem, EsmBrowserNode target, out int index)
        {
            for (var i = 0; i < typeItem.Children.Count; i++)
            {
                if (typeItem.Children[i].Content == target)
                {
                    index = i;
                    return typeItem.Children[i];
                }
            }

            index = 0;
            return null;
        }

        public void SelectItem(TreeViewNode item) => tab.EsmTreeView.SelectedNode = item;

        public bool ScrollNear(TreeViewNode categoryItem, TreeViewNode typeItem, int recordIndex)
        {
            // Scroll the TreeView's internal ScrollViewer to the approximate position
            // so the virtualized container for this node gets realized
            tab.EnsureTreeScrollViewerHooked();
            if (tab._treeScrollViewer is not { } scrollViewer)
            {
                return false;
            }

            var flatIndex = tab.ComputeFlatNodeIndex(categoryItem, typeItem, recordIndex);

            // Measure actual row height from a realized container; fall back to 32px
            var rowHeight = 32.0;
            foreach (var root in tab.EsmTreeView.RootNodes)
            {
                if (tab.EsmTreeView.ContainerFromNode(root) is FrameworkElement { ActualHeight: > 0 } measured)
                {
                    rowHeight = measured.ActualHeight;
                    break;
                }
            }

            var estimatedOffset = flatIndex * rowHeight;
            var centeredOffset = Math.Max(0, estimatedOffset - scrollViewer.ViewportHeight / 2);
            scrollViewer.ChangeView(null, centeredOffset, null, disableAnimation: true);
            return true;
        }

        public bool TryBringIntoView(TreeViewNode item)
        {
            if (tab.EsmTreeView.ContainerFromNode(item) is not UIElement container)
            {
                return false;
            }

            container.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true });
            return true;
        }
    }

    /// <summary>A type group's pending rows taken over by a reveal (the old realization loop's state).</summary>
    private sealed class PendingRealization(
        SingleFileTab tab,
        TreeViewNode typeItem,
        ObservableCollection<EsmBrowserNode> allChildren,
        int loaded,
        int targetIndex) : IRecordRealization
    {
        public int Loaded => loaded;

        public int Count => allChildren.Count;

        public int TargetIndex => targetIndex;

        public void Realize(int index)
        {
            var child = allChildren[index];
            typeItem.Children.Add(new TreeViewNode
            {
                Content = child,
                HasUnrealizedChildren = child.HasUnrealizedChildren ||
                                        child.NodeType is "Category" or "RecordType"
            });
        }

        // Re-register the remainder (if the target wasn't near the end) for scroll-based loading.
        public void ReturnRemainder(int realizedUntil)
        {
            if (realizedUntil < allChildren.Count)
            {
                tab._pendingTreeLoads[typeItem] = (allChildren, realizedUntil);
            }
        }
    }
}
