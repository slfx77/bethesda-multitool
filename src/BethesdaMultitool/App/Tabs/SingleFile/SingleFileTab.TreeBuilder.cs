using System.Collections.ObjectModel;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Slfx77.Multitool.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     Tree building: ESM browser tree events, filtering, search, tree UI helpers
/// </summary>
public sealed partial class SingleFileTab
{
    private const int TreeNodeBatchSize = RecordTreeReveal.RealizationBatchSize;

    /// <summary>
    ///     Max batches loaded per scroll settle (look-ahead), one batch per dispatcher tick.
    ///     A FIXED cap — never driven by the post-insert <c>ExtentHeight</c>, which is stale until the
    ///     next layout pass and would otherwise cascade through an entire huge section in back-to-back
    ///     ticks, freezing the UI thread (and starving container realization → stale rows).
    /// </summary>
    private const int MaxBatchesPerScroll = 6;

    /// <summary>The most matches the Records search shows (FilterAndRebuildTreeView stops there).</summary>
    private const int RecordsSearchLimit = 200;

    /// <summary>Type-ahead of the Records tab's record tree (TreeTypeAhead: prefix, case ignored, 1 s reset).</summary>
    private readonly TreeTypeAhead _recordsTypeAhead = new(TimeProvider.System);

    /// <summary>Type-ahead of the Dialogue tab's quest and topic tree.</summary>
    private readonly TreeTypeAhead _dialogueTypeAhead = new(TimeProvider.System);

    /// <summary>The browser trees' context menus, made on first use: one per tree, keyed by the tree.</summary>
    private readonly Dictionary<TreeView, MenuFlyout> _browserTreeMenus = new();

    /// <summary>The row the open browser tree menu acts on.</summary>
    private EsmBrowserNode? _browserMenuNode;

    /// <summary>Which Records search is still wanted after the index build's await (M1).</summary>
    private readonly BrowserSearchRequests _recordsSearchRequests = new();

    /// <summary>Tracks expanded nodes that have more children to load on scroll.</summary>
    private readonly Dictionary<TreeViewNode, (ObservableCollection<EsmBrowserNode> AllChildren, int LoadedCount)>
        _pendingTreeLoads = new();

    /// <summary>
    ///     RecordType nodes whose (expensive) data-model children are being built on a background
    ///     thread right now. Guards against starting a second build if the user re-expands mid-load.
    ///     UI-thread-only access (expand handlers + the post-await continuation), so no lock needed.
    /// </summary>
    private readonly HashSet<EsmBrowserNode> _recordTypeLoadsInFlight = [];

    /// <summary>
    ///     Remaining look-ahead batches for the current scroll settle (see
    ///     <see cref="MaxBatchesPerScroll" />). Decremented per loaded batch; a fresh settle refills it.
    /// </summary>
    private int _treeLoadBudget;

    /// <summary>
    ///     In-flight guard for the coalesced, dispatcher-deferred tree-node load. Multiple
    ///     <see cref="TreeScrollViewer_ViewChanged" /> triggers collapse into a single enqueued
    ///     load so node insertion never runs synchronously inside the scroll/layout pass.
    /// </summary>
    private bool _treeLoadScheduled;

    private ScrollViewer? _treeScrollViewer;

    #region TreeView Events

    private void EsmTreeView_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Node.Content is not EsmBrowserNode browserNode) return;
        if (args.Node.Children.Count > 0) return; // Already has TreeViewNode children

        // RecordType nodes can hold tens of thousands of records; building their data-model children +
        // sort on the UI thread froze the tree on expand. Realize them WITHOUT blocking (synchronously
        // when a background pre-load already built them, otherwise on a worker thread). See
        // RealizeRecordTypeChildren.
        if (browserNode.NodeType == "RecordType")
        {
            _ = RealizeRecordTypeChildren(args.Node, browserNode);
            return;
        }

        // Categories are cheap (a handful of type sub-nodes) — build inline.
        if (browserNode.NodeType == "Category" && browserNode.Children.Count == 0)
        {
            EsmBrowserTreeBuilder.LoadCategoryChildren(browserNode);
        }

        // Add child TreeViewNodes with progressive loading for large sets
        AddChildNodesProgressively(args.Node, browserNode.Children);
        EnsureTreeScrollViewerHooked();
    }

    private void EsmTreeView_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not TreeViewNode treeNode) return;
        if (treeNode.Content is not EsmBrowserNode browserNode) return;

        // The user's own choice in the tree is the newest request: an older link still waiting never overrides it.
        _navAuthority.Supersede();

        // For Category/RecordType/expandable Record nodes, expand on click (not just chevron)
        if (browserNode.NodeType is "Category" or "RecordType"
            || (browserNode.NodeType == "Record" && browserNode.HasUnrealizedChildren))
        {
            if (!treeNode.IsExpanded)
            {
                // Load children if not yet loaded
                if (treeNode.Children.Count == 0)
                {
                    if (browserNode.NodeType == "RecordType")
                    {
                        // Off-thread build (or sync realize if already built) — never freezes the UI.
                        _ = RealizeRecordTypeChildren(treeNode, browserNode);
                    }
                    else
                    {
                        if (browserNode.NodeType == "Category" && browserNode.Children.Count == 0)
                            EsmBrowserTreeBuilder.LoadCategoryChildren(browserNode);
                        AddChildNodesProgressively(treeNode, browserNode.Children);
                        EnsureTreeScrollViewerHooked();
                    }
                }

                treeNode.IsExpanded = true;
            }
            else
            {
                treeNode.IsExpanded = false;
            }
        }

        SelectBrowserNode(browserNode);
    }

    /// <summary>
    ///     Realizes a RecordType node's child records into the tree WITHOUT freezing the UI. The
    ///     data-model build (<see cref="EsmBrowserTreeBuilder.LoadRecordTypeChildren" />) walks every
    ///     record — tens of thousands for a large DMP — extracting identity/name and sorting, which froze
    ///     the UI thread when run inline from the expand handlers. Here: if the background pre-load
    ///     (<c>BuildFormIdNodeIndex → EnsureAllChildrenLoaded</c>) already built the children, the first
    ///     batch realizes synchronously (cheap); otherwise a "Loading…" placeholder shows while the build
    ///     runs on a worker thread, then the real children realize on completion. Re-entry is guarded so a
    ///     collapse/re-expand mid-load can't start a second build.
    /// </summary>
    private async Task RealizeRecordTypeChildren(TreeViewNode treeNode, EsmBrowserNode browserNode)
    {
        if (treeNode.Children.Count > 0) return; // already realized (real children or a placeholder)

        // Fast path: the background pre-load already built the data-model children — realizing the first
        // batch of TreeViewNodes is cheap, so do it inline (no worker hop, no placeholder flicker).
        bool alreadyBuilt;
        lock (browserNode.Children)
        {
            alreadyBuilt = browserNode.Children.Count > 0;
        }

        if (alreadyBuilt)
        {
            AddChildNodesProgressively(treeNode, browserNode.Children);
            EnsureTreeScrollViewerHooked();
            return;
        }

        // Slow path: build off the UI thread. Guard against a second concurrent build for this node.
        if (!_recordTypeLoadsInFlight.Add(browserNode)) return;

        var placeholder = new TreeViewNode
        {
            Content = new EsmBrowserNode { DisplayName = "Loading…", NodeType = "Loading", IconGlyph = "" }
        };
        treeNode.Children.Add(placeholder);

        // Capture UI-thread state for the worker (instance fields can change on reload/load-order edits).
        var semanticResult = _session.EffectiveRecords;
        var resolver = _session.EffectiveResolver;
        var placementIndex = _placementIndex;
        var usageIndex = _usageIndex;
        var raceLookup = _raceLookup;
        var factionMembersIndex = _factionMembersIndex;
        var words = Strings.Display.Catalog;

        try
        {
            await Task.Run(() => EsmBrowserTreeBuilder.LoadRecordTypeChildren(
                browserNode, semanticResult, resolver, placementIndex, usageIndex, raceLookup, factionMembersIndex,
                words));
        }
        catch
        {
            // Build failed — leave the node empty rather than fault the background load.
        }
        finally
        {
            _recordTypeLoadsInFlight.Remove(browserNode);
        }

        // Back on the UI thread (await captured the WinUI dispatcher context). Swap the placeholder for
        // the real children, unless another path already realized them.
        treeNode.Children.Remove(placeholder);
        if (treeNode.Children.Count == 0)
        {
            AddChildNodesProgressively(treeNode, browserNode.Children);
            EnsureTreeScrollViewerHooked();
        }
    }

    #endregion

    #region Progressive Loading (scroll-based)

    /// <summary>
    ///     Adds child nodes to the tree with progressive loading for large sets.
    ///     Loads the first batch immediately; remaining items load automatically as the user scrolls.
    /// </summary>
    private void AddChildNodesProgressively(
        TreeViewNode parentNode,
        ObservableCollection<EsmBrowserNode> children)
    {
        // Snapshot under the collection's lock: a background pre-load task may still be populating
        // this same ObservableCollection. Indexing it mid-mutation is a torn read (GC hole).
        List<EsmBrowserNode> snapshot;
        lock (children)
        {
            snapshot = children.ToList();
        }

        var total = snapshot.Count;
        var batchEnd = Math.Min(TreeNodeBatchSize, total);

        for (var i = 0; i < batchEnd; i++)
        {
            var child = snapshot[i];
            var childNode = new TreeViewNode
            {
                Content = child,
                HasUnrealizedChildren = child.HasUnrealizedChildren ||
                                        child.NodeType is "Category" or "RecordType"
            };
            parentNode.Children.Add(childNode);
        }

        // Track remaining items for scroll-based loading
        if (batchEnd < total)
        {
            _pendingTreeLoads[parentNode] = (children, batchEnd);
        }
    }

    /// <summary>
    ///     Finds and hooks the TreeView's internal ScrollViewer to detect scroll position.
    /// </summary>
    private void EnsureTreeScrollViewerHooked()
    {
        if (_treeScrollViewer is not null) return;

        _treeScrollViewer = FindDescendant<ScrollViewer>(EsmTreeView);
        if (_treeScrollViewer is not null)
        {
            _treeScrollViewer.ViewChanged += TreeScrollViewer_ViewChanged;
        }
    }

    private void TreeScrollViewer_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (_pendingTreeLoads.Count == 0 || _treeScrollViewer is null) return;

        // Skip intermediate (inertial/momentum) scroll events: inserting nodes mid-scroll mutates
        // the flattened tree + forces a layout pass against a shifting ExtentHeight, so the visible
        // rows mismatch the thumb until the scroll settles, and any UI-thread work during momentum
        // starves container realization. Act only on the settled frame.
        if (e.IsIntermediate) return;

        if (IsNearTreeBottom())
        {
            _treeLoadBudget = MaxBatchesPerScroll; // refresh look-ahead for this settle
            ScheduleLoadNextPendingBatches();
        }
    }

    /// <summary>Within 2× viewport height of the bottom (and there is more to load).</summary>
    private bool IsNearTreeBottom()
    {
        if (_treeScrollViewer is null || _pendingTreeLoads.Count == 0) return false;
        var remaining = _treeScrollViewer.ExtentHeight
                        - _treeScrollViewer.VerticalOffset
                        - _treeScrollViewer.ViewportHeight;
        return remaining <= _treeScrollViewer.ViewportHeight * 2;
    }

    /// <summary>
    ///     Coalesces load requests and runs the actual node insertion OFF the synchronous
    ///     scroll/layout pass via the dispatcher, ONE batch per tick, so a fast flick can't thrash
    ///     layout and a huge section can't freeze the UI. The in-flight flag collapses multiple
    ///     triggers into one enqueued load; the per-settle budget (<see cref="_treeLoadBudget" />)
    ///     bounds the look-ahead. Continuation is gated on the budget counter — NOT on the
    ///     post-insert <c>ExtentHeight</c>, which is stale until the next layout pass and would
    ///     cascade through the whole section in back-to-back ticks (the freeze + stale-rows bug).
    /// </summary>
    private void ScheduleLoadNextPendingBatches()
    {
        if (_treeLoadScheduled) return;
        _treeLoadScheduled = true;

        // DispatcherQueue goes null once the tab content subtree unloads (TabView swaps content);
        // fall back to a single direct load so pending batches are never stranded.
        if (DispatcherQueue is null)
        {
            _treeLoadScheduled = false;
            LoadNextPendingBatches();
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            _treeLoadScheduled = false;
            var added = LoadNextPendingBatches();
            // Continue ONLY while the fixed per-settle budget remains and there was something to
            // load. One batch per tick keeps the UI responsive; the budget (not the stale extent)
            // prevents the runaway cascade that loaded an entire section and froze the app.
            if (added > 0 && --_treeLoadBudget > 0)
            {
                ScheduleLoadNextPendingBatches();
            }
        });
    }

    /// <summary>
    ///     Loads one batch of child nodes into each expanded pending parent. Returns the number
    ///     of nodes added this call (0 = nothing left to load / all pending parents collapsed).
    /// </summary>
    private int LoadNextPendingBatches()
    {
        var completed = new List<TreeViewNode>();
        var added = 0;

        foreach (var (parentNode, (allChildren, loadedCount)) in _pendingTreeLoads)
        {
            // Skip collapsed nodes — they aren't contributing to scroll extent
            if (!parentNode.IsExpanded)
            {
                continue;
            }

            var batchEnd = Math.Min(loadedCount + TreeNodeBatchSize, allChildren.Count);

            for (var i = loadedCount; i < batchEnd; i++)
            {
                var child = allChildren[i];
                var childNode = new TreeViewNode
                {
                    Content = child,
                    HasUnrealizedChildren = child.HasUnrealizedChildren ||
                                            child.NodeType is "Category" or "RecordType"
                };
                parentNode.Children.Add(childNode);
                added++;
            }

            if (batchEnd >= allChildren.Count)
            {
                completed.Add(parentNode);
            }
            else
            {
                _pendingTreeLoads[parentNode] = (allChildren, batchEnd);
            }
        }

        foreach (var key in completed)
        {
            _pendingTreeLoads.Remove(key);
        }

        return added;
    }

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var descendant = FindDescendant<T>(child);
            if (descendant is not null) return descendant;
        }

        return null;
    }

    #endregion

    #region Search

    private async void EsmSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // A set made by code (SetSearchTextFromCode: the filter jump, the occurrence list, a reveal clearing the
        // filter) built its tree itself; WinUI raises its TextChanged only after the set returned. Asked first, for
        // every change, so a set's record is spent by its own change (SearchBoxTextSets).
        var ownChange = _searchBoxSets.IsOwnChange(EsmSearchBox.Text);
        var query = EsmSearchBox.Text?.Trim() ?? "";

        // Every change of the box is a new request; an earlier one still awaiting is no longer wanted (M1).
        var request = _recordsSearchRequests.Begin();

        // The search's status is recomputed from the query, under its own box: an empty box hides it, even before a
        // tree exists (a new file clears the box, SingleFileTab.Display).
        if (string.IsNullOrEmpty(query))
        {
            ShowRecordsSearchStatus(null, 0);
        }

        if (_esmBrowserTree == null || _esmBrowserTree.Count == 0)
        {
            return;
        }

        _currentSearchQuery = query;

        // Cancel and dispose any pending search
#pragma warning disable S6966 // Awaiting CancelAsync not feasible in synchronous event handler
        _searchDebounceToken?.Cancel();
#pragma warning restore S6966
        _searchDebounceToken?.Dispose();
        _searchDebounceToken = new CancellationTokenSource();
        var token = _searchDebounceToken.Token;

        // The set's own change: the searches still waiting are retired above, as for any change, and the tree the set
        // built stands. Rebuilding it here threw away the expansion and selection a link's reveal had just made
        // (look 114, X1).
        if (ownChange)
        {
            return;
        }

        if (string.IsNullOrEmpty(query))
        {
            // Restore full tree view immediately (no debounce for clearing)
            RebuildTreeViewFromSource();
            return;
        }

        // Debounce: wait 250ms after user stops typing before searching
        try
        {
            await Task.Delay(250, token);
        }
        catch (TaskCanceledException)
        {
            return; // User typed more, abort this search
        }

        // Ensure all children are loaded before filtering (lazy loading)
        if (!_flatListBuilt)
        {
            SetSearchStatusLine(EsmSearchStatus, Strings.Status_BuildingSearchIndex);
            var resolver = _session.EffectiveResolver;
            var tree = _esmBrowserTree;
            var allRecords = _session.EffectiveRecords;
            var placements = _placementIndex;
            var usageIndex = _usageIndex;
            var raceLookup = _raceLookup;
            var factionMembers = _factionMembersIndex;
            var words = Strings.Display.Catalog;
            try
            {
                await Task.Run(() => EnsureAllChildrenLoaded(
                        tree,
                        allRecords,
                        resolver,
                        placements,
                        usageIndex,
                        raceLookup,
                        factionMembers,
                        words),
                    token);
            }
            catch (OperationCanceledException)
            {
                return; // the box changed while the work item was still queued: a newer request owns the tree
            }

            // EnsureAllChildrenLoaded is idempotent and ran to its end: the index is built whatever happens next.
            _flatListBuilt = true;
        }

        // A search cleared or typed over while the index was building is dropped, never filtered under a box that
        // no longer asks for it (BrowserSearchRequests).
        if (!_recordsSearchRequests.IsWanted(request, query, EsmSearchBox.Text))
        {
            return;
        }

        // Filter tree and rebuild with only matching records; it shows the search's status under the box.
        FilterAndRebuildTreeView(query);
    }

    private void EsmSortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_esmBrowserTree == null || _esmBrowserTree.Count == 0) return;

        var mode = EsmSortComboBox.SelectedIndex switch
        {
            1 => EsmBrowserTreeBuilder.RecordSortMode.EditorId,
            2 => EsmBrowserTreeBuilder.RecordSortMode.FormId,
            _ => EsmBrowserTreeBuilder.RecordSortMode.Name
        };

        EsmBrowserTreeBuilder.SortRecordChildren(_esmBrowserTree, mode);

        // Rebuild tree view with new sort order, respecting any active filter
        if (!string.IsNullOrEmpty(_currentSearchQuery))
        {
            // Re-apply filter with new sort order
            FilterAndRebuildTreeView(_currentSearchQuery);
        }
        else
        {
            // No filter - rebuild full tree
            RebuildTreeViewFromSource();
        }
    }

    #endregion

    #region Tree Filtering

    private static void EnsureAllChildrenLoaded(
        ObservableCollection<EsmBrowserNode> tree,
        RecordCollection? allRecords,
        FormIdResolver? resolver,
        Dictionary<uint, List<WorldPlacement>>? placementIndex = null,
        FormUsageIndex? usageIndex = null,
        IReadOnlyDictionary<uint, RaceRecord>? raceLookup = null,
        Dictionary<uint, List<(uint FormId, string? Name)>>? factionMembersIndex = null,
        IStringCatalog? words = null)
    {
        // Snapshot collections before iterating — UI thread may modify Children
        // concurrently through tree expansion (EsmTreeView_Expanding).
        // Null-check nodes defensively since concurrent modification can produce nulls.
        var categories = tree.ToList();
        foreach (var categoryNode in categories)
        {
            if (categoryNode?.Children == null) continue;

            if (categoryNode.HasUnrealizedChildren && categoryNode.Children.Count == 0)
            {
                EsmBrowserTreeBuilder.LoadCategoryChildren(categoryNode, words);
            }

            List<EsmBrowserNode> typeNodes;
            lock (categoryNode.Children)
            {
                typeNodes = categoryNode.Children.ToList();
            }

            foreach (var typeNode in typeNodes)
            {
                if (typeNode?.Children == null) continue;

                if (typeNode.HasUnrealizedChildren && typeNode.Children.Count == 0)
                {
                    EsmBrowserTreeBuilder.LoadRecordTypeChildren(typeNode, allRecords, resolver,
                        placementIndex, usageIndex, raceLookup, factionMembersIndex, words);
                }
            }
        }
    }

    private int FilterAndRebuildTreeView(string query, int maxResults = RecordsSearchLimit)
    {
        if (_esmBrowserTree == null) return 0;

        _pendingTreeLoads.Clear(); // Stale refs after rebuild

        var totalMatches = 0;
        EsmTreeView.RootNodes.Clear();

        foreach (var categoryNode in _esmBrowserTree)
        {
            if (totalMatches >= maxResults) break; // Stop if limit reached

            var filteredCategoryNode = FilterCategoryNode(categoryNode, query, ref totalMatches, maxResults);
            if (filteredCategoryNode != null)
            {
                EsmTreeView.RootNodes.Add(filteredCategoryNode);
            }
        }

        ShowRecordsSearchStatus(query, totalMatches, maxResults);
        return totalMatches;
    }

    private static TreeViewNode? FilterCategoryNode(
        EsmBrowserNode category, string query, ref int totalMatches, int maxResults)
    {
        var matchingTypeNodes = new List<TreeViewNode>();
        var categoryMatchCount = 0;

        // Snapshot each level under its collection lock — the background pre-load task may still be
        // populating these ObservableCollections while this UI-thread filter enumerates them.
        List<EsmBrowserNode> typeNodes;
        lock (category.Children)
        {
            typeNodes = category.Children.ToList();
        }

        foreach (var typeNode in typeNodes)
        {
            if (totalMatches >= maxResults) break; // Stop if limit reached

            List<EsmBrowserNode> typeChildren;
            lock (typeNode.Children)
            {
                typeChildren = typeNode.Children.ToList();
            }

            // Filter records within this type (preserves existing sort order)
            // Only take up to remaining limit to avoid processing extra records
            var matchingRecords = typeChildren
                .Where(r => MatchesSearchQuery(r, query))
                .Take(maxResults - totalMatches)
                .ToList();

            if (matchingRecords.Count > 0)
            {
                totalMatches += matchingRecords.Count;
                categoryMatchCount += matchingRecords.Count;

                // Create type wrapper with the filtered count in its count column
                var filteredTypeNode = new EsmBrowserNode
                {
                    DisplayName = typeNode.DisplayName,
                    Count = matchingRecords.Count,
                    CountText = RecordUseWords.CountText(matchingRecords.Count, Strings.Display),
                    CountWords = RecordUseWords.CountWords(matchingRecords.Count, TreeCountNoun.Records,
                        Strings.Display),
                    TypeTooltip = typeNode.TypeTooltip,
                    IconGlyph = typeNode.IconGlyph,
                    NodeType = typeNode.NodeType
                };

                var typeTreeNode = new TreeViewNode
                {
                    Content = filteredTypeNode,
                    HasUnrealizedChildren = false,
                    IsExpanded = true // Auto-expand to show matches
                };

                foreach (var record in matchingRecords)
                {
                    typeTreeNode.Children.Add(new TreeViewNode { Content = record });
                }

                matchingTypeNodes.Add(typeTreeNode);
            }
        }

        if (matchingTypeNodes.Count > 0)
        {
            // Create category wrapper with the filtered count in its count column
            var filteredCategory = new EsmBrowserNode
            {
                DisplayName = category.DisplayName,
                Count = categoryMatchCount,
                CountText = RecordUseWords.CountText(categoryMatchCount, Strings.Display),
                CountWords = RecordUseWords.CountWords(categoryMatchCount, TreeCountNoun.Records, Strings.Display),
                IconGlyph = category.IconGlyph,
                NodeType = category.NodeType
            };

            var categoryTreeNode = new TreeViewNode
            {
                Content = filteredCategory,
                HasUnrealizedChildren = false,
                IsExpanded = true // Auto-expand to show matches
            };

            foreach (var typeNode in matchingTypeNodes)
            {
                categoryTreeNode.Children.Add(typeNode);
            }

            return categoryTreeNode;
        }

        return null;
    }

    /// <summary>
    ///     The row's name, editor ID, form ID or identity, never the detail's placement and use words, nor a Morrowind
    ///     response's topic name (BrowserSearchMatch, tested in Core).
    /// </summary>
    private static bool MatchesSearchQuery(EsmBrowserNode node, string query)
    {
        return BrowserSearchMatch.Matches(query, node.DisplayName, node.EditorId, node.FormIdHex, node.Identity,
            node.IdentityNamesAnotherRecord);
    }

    private void RebuildTreeViewFromSource()
    {
        if (_esmBrowserTree == null) return;

        _pendingTreeLoads.Clear(); // Stale refs after rebuild
        ShowRecordsSearchStatus(null, 0);

        EsmTreeView.RootNodes.Clear();
        foreach (var node in _esmBrowserTree)
        {
            // A category whose type rows are already built still opens: EsmBrowserTreeBuilder.LoadCategoryChildren
            // clears its flag, and a search builds every category's rows, so after a search was cleared every
            // top-level row lost its chevron (look 114, X2). Built rows or rows still to build both give it one, as
            // the populate gives every category; a row with neither (an empty save-tree group) still shows none.
            // Both read under the collection's lock: the background index build fills the rows and clears the flag
            // inside that one lock (LoadCategoryChildren), so a read between the two would see neither.
            bool opens;
            lock (node.Children)
            {
                opens = node.HasUnrealizedChildren || node.Children.Count > 0;
            }

            var treeNode = new TreeViewNode { Content = node, HasUnrealizedChildren = opens };
            EsmTreeView.RootNodes.Add(treeNode);
        }
    }

    #endregion

    #region Search status, type-ahead and row menu (both browser trees)

    /// <summary>
    ///     Shows the Records search's status (BrowserSearchStatus): the count under the box, or the nothing-found
    ///     message in the tree's area; both hidden for an empty query. Never the window's status line.
    /// </summary>
    private void ShowRecordsSearchStatus(string? query, int matches, int shownLimit = RecordsSearchLimit)
    {
        var status = BrowserSearchStatus.For(query, matches, shownLimit, BrowserSearchKind.Records, Strings.Display);
        SetSearchStatusLine(EsmSearchStatus, status.UnderBox);
        SetSearchStatusLine(EsmSearchEmptyText, status.InTree);
    }

    /// <summary>
    ///     Sets a search status text and shows it, or hides it for null; a changed text raises the live region event,
    ///     since a TextBlock's text change raises none by itself (ClassicFaithfulWalkView does the same).
    /// </summary>
    private static void SetSearchStatusLine(TextBlock line, string? text)
    {
        line.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (text is null || string.Equals(line.Text, text, StringComparison.Ordinal))
        {
            return;
        }

        line.Text = text;
        var peer = FrameworkElementAutomationPeer.FromElement(line) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(line);
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    ///     Type-ahead on both browser trees: a printable character picks the next visible row whose name starts with
    ///     the letters typed (TreeTypeAhead), selects it and brings it into view. The character is marked handled.
    /// </summary>
    private void BrowserTree_CharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs args)
    {
        if (sender is not TreeView tree || char.IsControl(args.Character))
        {
            return;
        }

        var typeAhead = ReferenceEquals(tree, EsmTreeView) ? _recordsTypeAhead : _dialogueTypeAhead;
        var rows = TypeAheadRows(tree);
        var names = rows.Select(row => row.Name).ToArray();
        var selected = tree.SelectedNode;
        var current = selected is null ? -1 : rows.FindIndex(row => ReferenceEquals(row.Row, selected));
        if (typeAhead.Next(args.Character, names, current) is { } index)
        {
            var target = rows[index];
            Core.Diagnostics.Logger.Instance.Debug(
                $"[BrowserTree] type-ahead \"{typeAhead.Prefix}\" moved the selection to \"{target.Name}\"" +
                (target.Row is null ? " (not loaded yet: revealed through the record tree's reveal)" : ""));
            if (target.Row is not null)
            {
                ShowTreeRow(tree, target.Row);
            }
            else if (target.Unrealized is not null)
            {
                // A row of a large type group not realized yet: the record tree's own reveal path loads the batches
                // up to it, selects it and brings it into view (RecordTreeReveal, as a record link does).
                _ = RevealRecordAsync(target.Unrealized, _navAuthority.Begin());
            }
        }

        args.Handled = true;
    }

    /// <summary>A row type-ahead can land on: a realized tree row, or a record of a group not realized yet.</summary>
    private readonly record struct TypeAheadRow(TreeViewNode? Row, EsmBrowserNode? Unrealized, string? Name);

    /// <summary>
    ///     The rows type-ahead searches, in display order: the roots and the children of every expanded row, then,
    ///     after an expanded group's realized rows, the records its later batches will add (_pendingTreeLoads). The
    ///     "Loading" placeholder has no name, so it is never matched.
    /// </summary>
    private List<TypeAheadRow> TypeAheadRows(TreeView tree)
    {
        var rows = new List<TypeAheadRow>();
        foreach (var root in tree.RootNodes)
        {
            AddTypeAheadRows(root, rows);
        }

        return rows;
    }

    private void AddTypeAheadRows(TreeViewNode node, List<TypeAheadRow> rows)
    {
        var content = node.Content as EsmBrowserNode;
        rows.Add(new TypeAheadRow(node, null, content?.NodeType == "Loading" ? null : content?.DisplayName));
        if (!node.IsExpanded)
        {
            return;
        }

        foreach (var child in node.Children)
        {
            AddTypeAheadRows(child, rows);
        }

        if (!_pendingTreeLoads.TryGetValue(node, out var pending))
        {
            return;
        }

        List<EsmBrowserNode> unrealized;
        lock (pending.AllChildren)
        {
            unrealized = pending.AllChildren.Skip(pending.LoadedCount).ToList();
        }

        rows.AddRange(unrealized.Select(record => new TypeAheadRow(null, record, record.DisplayName)));
    }

    /// <summary>
    ///     Selects a tree row, brings it into view (through the tree's inner list when the row is not realized yet)
    ///     and gives it keyboard focus, so arrows and Enter go on from there.
    /// </summary>
    private static void ShowTreeRow(TreeView tree, TreeViewNode row)
    {
        tree.SelectedNode = row;
        var container = tree.ContainerFromNode(row) as Control;
        if (container is null)
        {
            FindDescendant<ListView>(tree)?.ScrollIntoView(row);
            tree.UpdateLayout();
            container = tree.ContainerFromNode(row) as Control;
        }

        if (container is null)
        {
            return;
        }

        container.StartBringIntoView();
        container.Focus(FocusState.Keyboard);
    }

    /// <summary>
    ///     The row menu of both browser trees (M2, Q34): Copy name on every row, and on a record row Copy editor ID
    ///     (when it has one) and Copy form ID. Opened by a right-click on a row or by the context key on the focused
    ///     row (the selected row when the request did not come from a row).
    /// </summary>
    private void BrowserTree_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (sender is not TreeView tree)
        {
            return;
        }

        // A pointer opens the menu only on the row it hit (none on empty tree space); the keyboard opens it on the
        // focused row, which is the request's source, else the selected row.
        var byPointer = args.TryGetPosition(tree, out var point);
        var hit = RowOfElement(tree, args.OriginalSource as DependencyObject);
        var row = hit ?? (byPointer ? null : tree.SelectedNode);
        if (row?.Content is not EsmBrowserNode node || node.NodeType == "Loading")
        {
            return;
        }

        _browserMenuNode = node;
        var menu = BrowserTreeMenu(tree);

        // A Morrowind record has no form ID (TES3 records are named by id): the one the row holds is the app's
        // synthetic number, so the command is not offered.
        var tes3 = ReferenceEquals(tree, EsmTreeView) && _session.EffectiveRecords?.IsTes3 == true;
        menu.Items[1].Visibility = string.IsNullOrEmpty(node.EditorId) ? Visibility.Collapsed : Visibility.Visible;
        menu.Items[2].Visibility = string.IsNullOrEmpty(node.FormIdHex) || tes3
            ? Visibility.Collapsed
            : Visibility.Visible;
        if (byPointer)
        {
            menu.ShowAt(tree, new FlyoutShowOptions { Position = point });
        }
        else if (tree.ContainerFromNode(row) is FrameworkElement container)
        {
            menu.ShowAt(container);
        }
        else
        {
            menu.ShowAt(tree);
        }

        args.Handled = true;
    }

    /// <summary>The tree row an element belongs to: the TreeViewItem above it, mapped back to its node.</summary>
    private static TreeViewNode? RowOfElement(TreeView tree, DependencyObject? element)
    {
        for (var current = element; current is not null and not TreeView; current = VisualTreeHelper.GetParent(current))
        {
            if (current is TreeViewItem item)
            {
                return tree.NodeFromContainer(item);
            }
        }

        return null;
    }

    /// <summary>
    ///     The tree's menu, made once: three items in a fixed order (name, editor ID, form ID), their texts from the
    ///     resources, automation ids "Records.TreeMenu.*" or "Dialogue.TreeMenu.*".
    /// </summary>
    private MenuFlyout BrowserTreeMenu(TreeView tree)
    {
        if (_browserTreeMenus.TryGetValue(tree, out var existing))
        {
            return existing;
        }

        var prefix = ReferenceEquals(tree, EsmTreeView) ? "Records.TreeMenu" : "Dialogue.TreeMenu";
        var menu = new MenuFlyout();
        AutomationProperties.SetAutomationId(menu, prefix);
        menu.Items.Add(BrowserTreeMenuItem(prefix + ".CopyName", "Tree_CopyName", node => node.DisplayName));
        menu.Items.Add(BrowserTreeMenuItem(prefix + ".CopyEditorId", "Tree_CopyEditorId", node => node.EditorId));
        menu.Items.Add(BrowserTreeMenuItem(prefix + ".CopyFormId", "Tree_CopyFormId", node => node.FormIdHex));
        _browserTreeMenus[tree] = menu;
        return menu;
    }

    private MenuFlyoutItem BrowserTreeMenuItem(string automationId, string textKey, Func<EsmBrowserNode, string?> text)
    {
        var item = new MenuFlyoutItem { Text = Strings.Get(textKey) };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) =>
        {
            if (_browserMenuNode is { } node && text(node) is { Length: > 0 } copied)
            {
                ClipboardHelper.CopyText(copied);
            }
        };
        return item;
    }

    /// <summary>
    ///     Ctrl+C on either browser tree (its accelerator is scoped to the tree): copies the selected row's name.
    /// </summary>
#pragma warning disable CA1822 // XAML event handlers cannot be static
    private void BrowserTree_CopyInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
#pragma warning restore CA1822
    {
        if (args.Element is TreeView { SelectedNode.Content: EsmBrowserNode node } &&
            !string.IsNullOrEmpty(node.DisplayName))
        {
            ClipboardHelper.CopyText(node.DisplayName);
            args.Handled = true;
        }
    }

    /// <summary>
    ///     Shows a tree row's name tooltip only while the name is trimmed (both trees' templates), and the Dialogue
    ///     picker's detail tooltip only while the detail is (its 120 px cap: look 147's A1). The tooltip's content
    ///     stays bound to the row's text, so a recycled row never shows an old one; this only enables or disables it
    ///     when the trimming changes.
    /// </summary>
#pragma warning disable CA1822 // XAML event handlers cannot be static
    private void BrowserTreeName_IsTextTrimmedChanged(TextBlock sender, IsTextTrimmedChangedEventArgs args)
#pragma warning restore CA1822
    {
        if (ToolTipService.GetToolTip(sender) is ToolTip tip)
        {
            tip.IsEnabled = sender.IsTextTrimmed;
        }
    }

    #endregion
}
