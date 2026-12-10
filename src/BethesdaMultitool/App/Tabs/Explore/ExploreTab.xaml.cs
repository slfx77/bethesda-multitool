using System.Diagnostics;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.WinUI.Controls;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Workflows;
using Windows.ApplicationModel.DataTransfer;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>Coordinates one source across the rich data, native map, and asset views.</summary>
public sealed partial class ExploreTab : UserControl, IAsyncDisposable
{
    private readonly AppBarButton _openWorkspaceButton;
    private readonly AppBarButton _reloadWorkspaceButton;
    private readonly AppBarButton _cancelWorkspaceButton;
    private readonly AppBarButton _loadOrderWorkspaceButton;
    private readonly BrowserSession _browser = new();
    private bool _browserRetired;
    private readonly SemaphoreSlim _sourceGate = new(1, 1);
    private readonly DaggerfallQuestPreviewOwner _questPreviews = new();
    private readonly DaggerfallQuestReturnSlot _questReturn = new();
    private readonly ExploreArchiveTrail _archiveTrail = new();
    private readonly Dictionary<string, StagedAssetArchive> _stagedArchives = new(ExploreSourcePlan.PathComparer);
    private LoadOrderDialogResult? _dumpArchiveReturn;
    private CancellationTokenSource? _openCancellation;
    private ExploreSourcePlan? _plan;
    private bool _allowLoadNavigation;
    private bool _hasRecords;
    private Task? _disposeTask;
    private bool _disposed;

    /// <summary>Creates persistent data and asset hosts and connects their navigation and busy state to the shared shell.</summary>
    public ExploreTab()
    {
        InitializeComponent();
        InfoBarPadding.MakeEven(WorkspaceStatus);
        var localization = MainWindow.Instance?.Localization
            ?? throw new InvalidOperationException("Create the Explore workspace after its owning window.");
        WorkspaceSourceToolbar.SetLocalization(localization, "Explore_SourcePath.PlaceholderText", "WorkspaceSourcePath",
            "Explore_SourcePath.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name");
        _openWorkspaceButton = WorkspaceSourceToolbar.AddCommand("Explore_Open.Content", "OpenWorkspaceButton", new SymbolIcon(Symbol.OpenFile));
        var openMenu = new MenuFlyout();
        var openFile = new MenuFlyoutItem();
        localization.Bind(openFile, MenuFlyoutItem.TextProperty, "Explore_OpenFile.Text");
        openFile.Click += OpenFile_Click;
        openMenu.Items.Add(openFile);
        var openFolder = new MenuFlyoutItem();
        localization.Bind(openFolder, MenuFlyoutItem.TextProperty, "Explore_OpenFolder.Text");
        openFolder.Click += OpenFolder_Click;
        openMenu.Items.Add(openFolder);
        _openWorkspaceButton.Flyout = openMenu;
        _reloadWorkspaceButton = WorkspaceSourceToolbar.AddCommand("Explore_Reload.Content", "ReloadWorkspaceButton", new SymbolIcon(Symbol.Refresh), Reload_Click);
        _reloadWorkspaceButton.IsEnabled = false;
        _loadOrderWorkspaceButton = WorkspaceSourceToolbar.AddCommand("Explore_LoadOrder.Content", "WorkspaceLoadOrderButton", new SymbolIcon(Symbol.List), LoadOrder_Click);
        _loadOrderWorkspaceButton.IsEnabled = false;
        _cancelWorkspaceButton = WorkspaceSourceToolbar.AddCommand("Explore_Cancel.Content", "CancelWorkspaceButton", new SymbolIcon(Symbol.Cancel), Cancel_Click);
        _cancelWorkspaceButton.Visibility = Visibility.Collapsed;
        DataBrowser.ConfigureWorkspaceHost(recovery: false);
        DataBrowser.RecordAssets = new RecordAssetLinks(AssetsBrowser, () => WorkspaceShell.SelectedView = "assets");
        // Both panes' Daggerfall quest pages share one preview service per opening, and one way back from a relayed
        // link.
        DataBrowser.ConfigureQuestPages(_questPreviews, RelayQuestLink, () => AssetsBrowser.CanOpenQuestMaps);
        AssetsBrowser.ConfigureQuestPages(_questPreviews, RelayQuestLink);
        AssetsBrowser.QuestReturnRequested += OnQuestReturnRequested;
        AssetsBrowser.AssetsPresentationFailed += OnAssetsPresentationFailed;
        AssetsBrowser.ArchiveOpenRequested += OnArchiveOpenRequested;
        AssetsBrowser.MapViewRequested += OnMapViewRequested;
        AssetsBrowser.ArchiveReturnRequested += OnArchiveReturnRequested;
        AssetsBrowser.ActorsRequested += OnAssetActorsRequested;
        DataBrowser.AssetActorSourceChanged += OnAssetActorSourceChanged;
        DataBrowser.ExploreMapSelected += OnDataMapSelected;
        DataBrowser.ExploreSelectionChanged += OnDataSelectionChanged;
        DataBrowser.BusyChanged += OnDataBusyChanged;
        RegisterPanes();
        WorkspaceShell.NavigationSelectionChanged += OnNavigationSelectionChanged;
        WorkspaceShell.EffectivePresentationChanged += OnEffectivePresentationChanged;
        UpdateAvailability();
        Loaded += OnLoaded;
    }

    /// <summary>Borrows the containing window's native graphics and workflow services for the retained asset pane.</summary>
    /// <param name="graphics">Window-owned graphics retained until NativeResourcesRetired is true.</param>
    /// <param name="window">The same window's borrowed localization, picker and diagnostic services.</param>
    /// <remarks>The asset pane's native document preview (Shadowkey's pack slots) tracks and drains its preparation and
    /// adoption, then awaits its presenter before publishing NativeResourcesRetired. This bridge owns no second presenter;
    /// Brotherhood of Steel levels open in the Map Viewer instead of this preview.</remarks>
    internal void EnableShadowkeyPreview(Direct3D12Graphics graphics, IWindowWorkflowServices window)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        AssetsBrowser.EnableNativeDocumentPreview(graphics, window);
        UpdateNativePresentation();
    }

    /// <summary>Borrows the containing window's native graphics for the Maps world viewer's 3D scenes (slice S5).</summary>
    /// <param name="graphics">Window-owned graphics retained until WindowResourcesRetired is true.</param>
    internal void EnableWorldScenes(Direct3D12Graphics graphics)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        AssetsBrowser.EnableWorldScenes(graphics);
    }

    /// <summary>Publishes native retirement independently of unrelated data or source cleanup failures.</summary>
    internal bool NativeResourcesRetired => AssetsBrowser.NativeResourcesRetired && DataBrowser.WindowResourcesRetired;

    /// <summary>Publishes the complete scene/thumbnail prerequisite before workspace or window owners can retire.</summary>
    internal bool WindowResourcesRetired => AssetsBrowser.WindowResourcesRetired && DataBrowser.WindowResourcesRetired && _browserRetired;

    /// <summary>Stops native activity on outer navigation while retaining the selected asset and camera.</summary>
    /// <param name="active">Whether this Explore workspace is the window's presented destination.</param>
    internal void SetPresentationActive(bool active)
    {
        if (_disposed) return;
        WorkspaceShell.SetHostActive(active);
    }

    /// <summary>The rich browser retains its record/world navigation history.</summary>
    internal SingleFileTab Records => DataBrowser;
    internal event EventHandler<(string Path, long Offset)>? DumpOffsetRequested
    {
        add { DataBrowser.DumpOffsetRequested += value; AssetsBrowser.DumpOffsetRequested += value; }
        remove { DataBrowser.DumpOffsetRequested -= value; AssetsBrowser.DumpOffsetRequested -= value; }
    }
    internal event EventHandler? SourceSettled;

    /// <summary>Updates shared labels and existing data viewers while retaining source, selection and render state.</summary>
    internal void RefreshLocalization()
    {
        WorkspaceShell.RefreshLocalization(SharedStrings.Create(Strings.Display.Culture, Strings.Display.IsPseudoLocalized));
        DataBrowser.RefreshLocalization();
    }

    /// <summary>The shared Data, Maps and Assets items mounted in the window's Explore navigation group.</summary>
    internal IReadOnlyList<NavigationViewItem> NavigationItems => WorkspaceShell.NavigationItems;

    /// <summary>The sidebar item representing the current source view.</summary>
    internal NavigationViewItem SelectedNavigationItem => WorkspaceShell.SelectedRouteNavigationItem;

    /// <summary>Notifies the window when source opening or cross-record navigation changes the view.</summary>
    internal event EventHandler? NavigationSelectionChanged;

    /// <summary>Notifies the window only after the Shared shell settles a registered presentation.</summary>
    internal event EventHandler? EffectivePresentationChanged;

    /// <summary>The successfully active pane, independent of requested navigation tags.</summary>
    internal string? EffectivePaneId => WorkspaceShell.EffectivePresentation?.PaneId;

    /// <summary>Routes only this workspace's available sidebar items through the shared view selection.</summary>
    /// <param name="item">The item selected in the window navigation.</param>
    /// <returns>Whether the selected item belongs to this Explore workspace.</returns>
    internal bool TrySelectNavigation(object? item) => WorkspaceShell.TrySelectNavigationItem(item);

    /// <summary>Routes existing command-line source and view arguments through the same workspace.</summary>
    /// <remarks>
    ///     Scripted verification opens sources here (--file or --asset-source) or through the Assets pane's
    ///     open-selected-archive command, never through a native picker: driving a picker means synthetic
    ///     keystrokes into whatever window has focus.
    /// </remarks>
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        var path = Program.AutoAssetSource ?? Program.AutoLoadFile;
        if (!string.IsNullOrWhiteSpace(path))
        {
            await OpenTrackedAsync(path, ExploreOpeningRoute.Other, autoOpen: Program.AutoAssetSource is null);
        }
    }

    /// <summary>Opens an explicitly selected file through the workspace source planner.</summary>
    private async void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        if (await picker.PickSingleFileAsync() is { } file)
        {
            await OpenTrackedAsync(file.Path, ExploreOpeningRoute.Other);
        }
    }

    /// <summary>Opens an explicitly selected folder as the workspace's record and asset source.</summary>
    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        if (await picker.PickSingleFolderAsync() is { } folder)
        {
            await OpenTrackedAsync(folder.Path, ExploreOpeningRoute.Other);
        }
    }

    /// <summary>
    ///     Accepts a file or folder dragged from Explorer as the next source, under the rule the Open button
    ///     follows: not while an opening or a record load runs (the button is disabled then,
    ///     <see cref="SetBusy" />).
    /// </summary>
    /// <param name="sender">Explore's root.</param>
    /// <param name="e">The drag.</param>
    private void Workspace_DragOver(object sender, DragEventArgs e)
    {
        if (_disposed || !_openWorkspaceButton.IsEnabled || !e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Link;
        if (e.DragUIOverride is { } overlay)
        {
            overlay.Caption = Strings.Get("OpenSource_DropCaption");
        }
    }

    /// <summary>
    ///     Opens the first dropped item through the same planner as Open; further items are ignored. A failure to read
    ///     the dropped items shows the error as an opening's failure does (<see cref="OpenSourceAsync" />).
    /// </summary>
    /// <param name="sender">Explore's root.</param>
    /// <param name="e">The drop.</param>
    private async void Workspace_Drop(object sender, DragEventArgs e)
    {
        if (_disposed || !_openWorkspaceButton.IsEnabled || !e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        e.Handled = true;
        string? path;
        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            path = items.Count > 0 ? items[0].Path : null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ShowStatus(exception.Message, InfoBarSeverity.Error);
            return;
        }
        finally
        {
            deferral.Complete();
        }

        // An item with no file system path (a file inside a zip folder, a library item) has nothing to open: say so.
        if (string.IsNullOrEmpty(path))
        {
            ShowLocalizedStatus("OpenSource_DropNoPath", InfoBarSeverity.Informational);
            return;
        }

        await OpenTrackedAsync(path, ExploreOpeningRoute.Other);
    }

    /// <summary>
    ///     Reopens the current source path so replacement bytes receive a new source generation; inside a container
    ///     opened from a folder's tree the way back stays (the same source is opened again).
    /// </summary>
    private async void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_plan is { } plan)
        {
            await OpenTrackedAsync(plan.SourcePath, ExploreOpeningRoute.Reload);
        }
    }

    /// <summary>Requests cancellation of the current source opening or record selection without closing Recovery.</summary>
    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_openCancellation is { } cancellation) await cancellation.CancelAsync();
    }

    /// <summary>
    ///     Opens an original loose archive (the Open archive button, or a double-click in the tree) through the
    ///     workspace's normal replacement ownership; the trail keeps the way back to the source it was opened from
    ///     (<see cref="ExploreArchiveTrail.Settle" />).
    /// </summary>
    private async void OnArchiveOpenRequested(AssetArchiveOpenRequest request)
    {
        if (_disposed || _openCancellation is not null || DataBrowser.IsBusy ||
            !ReferenceEquals(request.Snapshot, _browser.Current) ||
            request.Snapshot.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        await OpenTrackedAsync(request.Path, ExploreOpeningRoute.Tree, request.Node.VirtualPath, member: request);
    }

    /// <summary>
    ///     Up one level at the root of a container opened from a folder's tree (the Assets pane's button or Alt+Up):
    ///     reopens that source through the same planner, then selects and reveals the container in its tree. When it
    ///     does not open again, the container stays open with the opening's error and the way back stays.
    /// </summary>
    private async void OnArchiveReturnRequested()
    {
        if (_disposed || _openCancellation is not null || DataBrowser.IsBusy || _archiveTrail.Current is not { } back)
        {
            return;
        }

        var decision = await OpenTrackedAsync(back.SourcePath, ExploreOpeningRoute.Back);
        if (decision is { Change: ExploreTrailChange.Leave, Left: { } left })
        {
            // The folder is attached; wait for its tree before selecting the container we left.
            try { await AssetsBrowser.RevealNodeAsync(left.SelectedVirtualPath); }
            catch (OperationCanceledException) { /* A newer opening owns the selection. */ }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                if (!_disposed)
                {
                    ShowStatus(failure.Message, InfoBarSeverity.Error);
                }
            }
        }
    }

    /// <summary>
    ///     Opens through <see cref="OpenSourceAsync" /> and settles the way back from plain values: the route, whether
    ///     the source was replaced (the plan changed; nothing else sets it while an opening runs, see below) and the
    ///     plans' paths before and after. Then Up one level shows what the trail answers. Load Order also assigns the
    ///     plan, but its guard reads <c>_openCancellation</c>, which every opening sets synchronously when it starts,
    ///     and every route here is refused while one runs, so no other assignment falls between the two reads.
    /// </summary>
    /// <param name="path">The file or folder to open.</param>
    /// <param name="route">The route, as far as the way back cares.</param>
    /// <param name="selectedVirtualPath">For a tree opening, the container's virtual path; else null.</param>
    /// <param name="autoOpen">Applies startup view arguments during the initial command-line opening.</param>
    /// <returns>The trail's decision.</returns>
    private async Task<ExploreTrailDecision> OpenTrackedAsync(string path, ExploreOpeningRoute route,
        string? selectedVirtualPath = null, bool autoOpen = false, AssetArchiveOpenRequest? member = null)
    {
        var before = _plan;
        LoadOrderDialogResult? leavingDump = null;
        if (route == ExploreOpeningRoute.Tree && before?.AssetKind == ExploreAssetSourceKind.MemoryDump)
        {
            var entries = DataBrowser.CreateExploreLoadOrderEntries();
            // History needs the selected paths, not the parsed master records or the renderer's data.
            foreach (var entry in entries) entry.Dispose();
            leavingDump = new LoadOrderDialogResult(LoadOrderDialogAction.Apply, entries, DataBrowser.ExploreSubtitleCsvPath, before.SourcePath);
        }
        var restore = route == ExploreOpeningRoute.Back && ExploreSourcePlan.PathComparer.Equals(path, _dumpArchiveReturn?.PrimaryFilePath)
            ? _dumpArchiveReturn : null;
        await OpenSourceAsync(path, autoOpen, member, restore);
        var decision = _archiveTrail.Settle(route, !ReferenceEquals(_plan, before), before?.SourcePath,
            before?.AssetPath, selectedVirtualPath, _plan?.AssetPath);
        if (decision.Change == ExploreTrailChange.Enter && leavingDump is not null) _dumpArchiveReturn = leavingDump;
        if (_dumpArchiveReturn?.PrimaryFilePath is { } dump && !_archiveTrail.NeedsSource(dump)) _dumpArchiveReturn = null;
        ShowLevels();
        ReleaseStagedArchives();
        return decision;
    }

    private void ReleaseStagedArchives(bool closing = false)
    {
        foreach (var (path, staged) in _stagedArchives.ToArray())
        {
            if (!closing && (ExploreSourcePlan.PathComparer.Equals(path, _plan?.SourcePath) || _archiveTrail.NeedsSource(path))) continue;
            try
            {
                staged.Dispose();
                _stagedArchives.Remove(path);
            }
            catch (IOException error) { Logger.Instance.Warn("[Explore] Archive staging cleanup: {0}", error.Message); }
            catch (UnauthorizedAccessException error) { Logger.Instance.Warn("[Explore] Archive staging cleanup: {0}", error.Message); }
        }
    }

    /// <summary>
    ///     Gives the Assets pane the way back out of the current container (the trail's newest step, or none) after
    ///     each opening; its Up one level button follows.
    /// </summary>
    private void ShowLevels()
    {
        if (_disposed)
        {
            return;
        }

        AssetsBrowser.SetLevelContext(_archiveTrail.Current);
    }

    /// <summary>
    ///     Shows the Map Viewer for the Assets pane's Open in Map Viewer, as the Data pane's map selection does; the viewer
    ///     was already told what to open. Navigation reads no record, so neither the busy record pane nor an opening's
    ///     record load (a classic install keeps its cancellation through record synthesis) holds it back.
    /// </summary>
    /// <param name="request">The pane's request.</param>
    private void OnMapViewRequested(AssetMapViewRequest request)
    {
        if (_disposed || !ReferenceEquals(request.Snapshot, _browser.Current) ||
            request.Snapshot.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        WorkspaceShell.SelectedView = "maps";
    }

    /// <summary>
    ///     Opens a Daggerfall quest page's place or movie link in Explore &gt; Maps or Assets, for a page of the
    ///     current opening only, and keeps the way back (the Assets pane's Back to quest, and Alt+Left there). Reads no
    ///     record, so neither the busy record pane nor an opening's record load holds it back.
    /// </summary>
    /// <param name="request">The followed link and the page it came from.</param>
    /// <returns>What the relay did; the page shows the reason of a link that did not open.</returns>
    private DaggerfallQuestRelayOutcome RelayQuestLink(DaggerfallQuestRelayRequest request)
    {
        if (_disposed || !request.Return.IsValidFor(_browser.Current))
        {
            return DaggerfallQuestRelayOutcome.Stale;
        }

        var map = request.Target.Kind == DaggerfallQuestLinkKind.MapLocation;
        var outcome = request.Target.Kind switch
        {
            DaggerfallQuestLinkKind.MapLocation => AssetsBrowser.OpenQuestMap(request),
            DaggerfallQuestLinkKind.Asset => AssetsBrowser.RevealQuestAsset(request),
            _ => DaggerfallQuestRelayOutcome.Unavailable(DaggerfallQuestPageStatus.LinkNotAvailable())
        };
        if (outcome.Status != DaggerfallQuestRelayStatus.Opened)
        {
            return outcome;
        }

        _questReturn.Set(request.Return);
        AssetsBrowser.ShowQuestReturn(request.Return.QuestName);
        WorkspaceShell.SelectedView = map ? "maps" : "assets";
        return outcome;
    }

    /// <summary>
    ///     Back to quest (the Assets pane's button, or Alt+Left there): restores the page a relayed link left, in its
    ///     own pane, with its mode and scroll position, when it belongs to the current opening; a stale one is dropped.
    /// </summary>
    private async void OnQuestReturnRequested(object? sender, EventArgs args)
    {
        try
        {
            AssetsBrowser.HideQuestReturn();
            if (_disposed || _questReturn.TryTake(_browser.Current) is not { } context)
            {
                return;
            }

            if (context.Host == DaggerfallQuestPageHostKind.Data)
            {
                WorkspaceShell.SelectedView = "data";
                await DataBrowser.RestoreQuestPageAsync(context);
            }
            else
            {
                WorkspaceShell.SelectedView = "assets";
                AssetsBrowser.RestoreQuestPreview(context);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Explore] The quest page could not be restored: {0}", exception.Message);
        }
    }

    /// <summary>
    ///     Opens off-thread and serializes publication with record loading and source replacement. Every route opens
    ///     here through <see cref="OpenTrackedAsync" /> (Open file, Open folder, a drop, the launch arguments, Open
    ///     archive, a double-click in the tree, Back, Reload), so every one is planned by
    ///     <see cref="ExploreSourcePlanner.Create" />. A program whose game the data does not confirm opens nothing:
    ///     the current source stays and the planner's sentence shows.
    /// </summary>
    /// <param name="path">The file or folder to open.</param>
    /// <param name="autoOpen">Applies startup view arguments during the initial command-line opening.</param>
    internal async Task OpenSourceAsync(string path, bool autoOpen = false, AssetArchiveOpenRequest? member = null,
        LoadOrderDialogResult? restoreOrder = null)
    {
        if (_disposed) return;
        var cancellation = new CancellationTokenSource();
        var previous = _openCancellation;
        _openCancellation = cancellation;
        if (previous is not null) await previous.CancelAsync();
        var entered = false;
        var retiring = false;
        BethesdaBrowseSource? pendingSource = null;
        StagedAssetArchive? pendingArchive = null;
        try
        {
            await _sourceGate.WaitAsync(cancellation.Token);
            entered = true;
            SetBusy(true);
            ShowLocalizedStatus("Explore_Opening", InfoBarSeverity.Informational);
            if (member is not null && !ReferenceEquals(member.Snapshot, _browser.Current)) return;
            _stagedArchives.TryGetValue(path, out var staged);
            if (member?.IsEmbedded == true)
            {
                var display = _plan is not null && _stagedArchives.TryGetValue(_plan.SourcePath, out var parent)
                    ? parent.DisplayPath + "!" + member.Node.VirtualPath : member.Path;
                pendingArchive = await Task.Run(() => member.StageAsync(display, cancellation.Token), cancellation.Token);
                staged = pendingArchive;
            }
            var plan = staged is null
                ? await Task.Run(() => ExploreSourcePlanner.Create(path, cancellation.Token), cancellation.Token)
                : new ExploreSourcePlan(staged.Path, staged.Path, ExploreAssetSourceKind.Archive, null, AnalysisFileType.Unknown, []);
            if (ExploreSourceNotice.OpensNothing(plan))
            {
                // Its archive plan could only fail ("does not open as any archive ..."): nothing is replaced.
                ShowResolutionStatus(plan.Resolution);
                return;
            }

            var transition = ExploreSourcePlanner.PlanReplacement(_plan, plan);
            plan = transition.Plan;
            // The gallery, its kind filter and the preview routing read node kinds, so Explore's opening runs the content
            // sniff (nameless archive entries named by their first bytes) and a superseding opening cancels it.
            var sourceTimer = Stopwatch.StartNew();
            var donors = restoreOrder is not null ? restoreOrder.Entries.Select(e => e.FilePath).ToArray() :
                transition.PreserveLoadOrder ? DumpDonorSelection() : [];
            pendingSource = await Task.Run(
                () => BethesdaBrowseSource.Open(plan, sniffContent: true, cancellation.Token, deferDataTree: true,
                    dumpLoadOrder: donors),
                cancellation.Token);
            Logger.Instance.Info("[Explore] Source mount completed in {0:F1} ms.",
                sourceTimer.Elapsed.TotalMilliseconds);
            cancellation.Token.ThrowIfCancellationRequested();
            retiring = true;
            BeginRetiringQuestPreviews();
            await DataBrowser.ClearExploreSourceAsync(preserveLoadOrder: transition.PreserveLoadOrder);
            if (restoreOrder is not null) DataBrowser.StageExploreLoadOrder(restoreOrder);
            _hasRecords = false;
            await AssetsBrowser.CloseSourceAsync();
            // Both quest pages drained above; the old opening's preview service finishes retiring before the source.
            await RetireQuestPreviewsAsync();
            await _browser.ReplaceAsync(pendingSource, cancellation.Token);
            pendingSource = null;
            _questPreviews.Attach(_browser.Current!);
            _plan = plan;
            if (pendingArchive is not null)
            {
                _stagedArchives.Add(pendingArchive.Path, pendingArchive);
                pendingArchive = null;
            }
            _hasRecords = false;
            sourceTimer.Restart();
            if (plan.AssetKind != ExploreAssetSourceKind.MemoryDump)
            {
                await AssetsBrowser.AttachWorkspaceSourceAsync(_browser.Current!, cancellation.Token);
                DataBrowser.RecordAssets?.SetSource(_browser.Current);
            }
            Logger.Instance.Info("[Explore] Asset source attachment completed in {0:F1} ms.",
                sourceTimer.Elapsed.TotalMilliseconds);
            DataBrowser.AttachDialogueAudioSource(_browser.Current!);
            DataBrowser.AttachMusicRecordSource(_browser.Current!);
            WorkspaceSourceToolbar.SourcePath = staged?.DisplayPath ?? plan.SourcePath;
            UpdateRecordSourceSummary();
            var primaryPath = plan.MountedPrimary?.Identity ?? plan.AnalysisPath;
            if (primaryPath is null)
            {
                RuntimeLocalization.SetText(RecordPlaceholder, plan.RecordCandidates.Count + plan.MountedCandidates.Count > 1
                    ? "Explore_ChoosePlugin" : "Explore_NoRecords");
                WorkspaceShell.SelectedView = "assets";
                if (plan.RecordCandidates.Count + plan.MountedCandidates.Count <= 1)
                {
                    // The Actors tab says why it lists nothing in place of its ESM prompt: the Redguard demo's folder
                    // is named (look 88 of November 24), any other source gets the plain sentence.
                    var redguardDemo = await Task.Run(() => RedguardDemoFolder.Matches(plan.SourcePath),
                        cancellation.Token);
                    cancellation.Token.ThrowIfCancellationRequested();
                    DataBrowser.ShowActorsWithoutRecords(redguardDemo);
                }
            }
            else
            {
                if (transition.IsInitialSource && WorkspaceShell.SelectedView != "maps") WorkspaceShell.SelectedView = "data";
                await LoadRecordsAsync(primaryPath, autoOpen, plan.MountedPrimary, cancellation.Token);
                if (plan.AssetKind == ExploreAssetSourceKind.MemoryDump)
                {
                    var source = (BethesdaBrowseSource)_browser.Current!.Source;
                    ((DumpAssetFileSystem)source.Session.FileSystem).SupplyAnalysis(DataBrowser.ExploreDumpAnalysis);
                    await AssetsBrowser.AttachWorkspaceSourceAsync(_browser.Current, cancellation.Token);
                    DataBrowser.RecordAssets?.SetSource(_browser.Current);
                    SynchronizeAssetActors();
                }
            }
            cancellation.Token.ThrowIfCancellationRequested();
            ShowResolutionStatus(plan.Resolution);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (ReferenceEquals(_openCancellation, cancellation))
                ShowLocalizedStatus("Explore_LoadCanceled", InfoBarSeverity.Informational);
        }
        catch (Exception exception)
        {
            if (ReferenceEquals(_openCancellation, cancellation)) ShowStatus(exception.Message, InfoBarSeverity.Error);
        }
        finally
        {
            if (pendingSource is not null && !ReferenceEquals(_browser.Current?.Source, pendingSource))
                await pendingSource.DisposeAsync();
            if (pendingArchive is not null)
            {
                _stagedArchives[pendingArchive.Path] = pendingArchive;
                ReleaseStagedArchives();
            }
            // A replacement that failed after this call began retiring the quest previews attaches the opening that is
            // still current again: its pages get a new service, and nothing the retiring one returns is published. A
            // call canceled while it waited for the gate began nothing, so it attaches nothing.
            if (retiring && !_disposed && _questPreviews.Current is null && _browser.Current is { } kept)
                _questPreviews.Attach(kept);
            if (entered) _sourceGate.Release();
            if (ReferenceEquals(_openCancellation, cancellation))
            {
                _openCancellation = null;
                SetBusy(false);
                UpdateAvailability();
                SourceSettled?.Invoke(this, EventArgs.Empty);
            }
            cancellation.Dispose();
        }
    }

    /// <summary>
    ///     Starts retiring the old opening's quest pages before either pane drains them: the way back goes, and the
    ///     preview service stops admitting work and cancels its shared index build, so a page waiting on that build
    ///     drains at once rather than after the whole build (<see cref="DaggerfallQuestPreviewOwner.BeginRetire" />).
    /// </summary>
    private void BeginRetiringQuestPreviews()
    {
        _questReturn.Clear();
        AssetsBrowser.HideQuestReturn();
        _questPreviews.BeginRetire();
    }

    /// <summary>
    ///     Finishes retiring the old opening's quest preview service; a service that keeps its source is retained for
    ///     the next retirement and for disposal, and logged, never blocking the replacement.
    /// </summary>
    private async Task RetireQuestPreviewsAsync()
    {
        if (await _questPreviews.RetireAsync() is { } failure)
        {
            Logger.Instance.Warn("[Explore] A quest preview service kept its source: {0}", failure.Message);
        }
    }

    /// <summary>
    ///     Shows the detected game and its verified platform, with installation details available on the source title.
    /// </summary>
    private void UpdateRecordSourceSummary()
    {
        var resolution = _plan?.Resolution;
        if (resolution is { Game: not BethesdaGame.Unknown })
        {
            RuntimeLocalization.Set(RecordSourceSummary, TextBlock.TextProperty, GameSourceText.GameKey(resolution.Game));
            RuntimeLocalization.Bind(RecordSourceSummary, ToolTipService.ToolTipProperty,
                catalog => GameSourceText.FoundLine(resolution, catalog) ?? catalog.GetString(GameSourceText.GameKey(resolution.Game)));
            var hasPlatform = resolution.Platform != GameSourcePlatform.Unknown;
            if (hasPlatform)
            {
                RuntimeLocalization.Set(RecordSourcePlatform, TextBlock.TextProperty,
                    GameSourceText.PlatformKey(resolution.Platform));
            }
            RecordSourcePlatformBadge.Visibility = hasPlatform ? Visibility.Visible : Visibility.Collapsed;
            RecordSourceIdentity.Visibility = Visibility.Visible;
            return;
        }

        var name = _plan?.MountedPrimary?.Name ?? Path.GetFileName(_plan?.AnalysisPath) ?? string.Empty;
        RuntimeLocalization.SetRaw(RecordSourceSummary, TextBlock.TextProperty, name);
        RuntimeLocalization.SetRaw(RecordSourceSummary, ToolTipService.ToolTipProperty, name);
        RecordSourcePlatformBadge.Visibility = Visibility.Collapsed;
        RecordSourceIdentity.Visibility = string.IsNullOrEmpty(name) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Combines discovered primaries and supplementary ordering without changing the current pane.</summary>
    private async void LoadOrder_Click(object sender, RoutedEventArgs e)
    {
        if (_disposed || _openCancellation is not null || DataBrowser.IsBusy || _plan is not { } sourcePlan) return;
        var currentPrimary = sourcePlan.MountedPrimary?.Identity ?? sourcePlan.AnalysisPath;
        var result = await LoadOrderDialogService.ShowAsync(XamlRoot, DataBrowser.CreateExploreLoadOrderEntries(),
            new LoadOrderDialogOptions
            {
                Title = Strings.Get("LoadOrder_Title"),
                IntroText = Strings.Get("LoadOrder_ExploreIntro"),
                RecordCandidates = [.. sourcePlan.RecordCandidates, .. sourcePlan.MountedCandidates.Select(entry => entry.Identity)],
                FindMountedCandidate = sourcePlan.FindMountedCandidate,
                PrimaryFilePath = currentPrimary,
                AllowedExtensions = [".esm", ".esp", ".esl", ".dmp"],
                AllowSubtitleCsv = true,
                SubtitleCsvPath = DataBrowser.ExploreSubtitleCsvPath
            });
        if (result.Action == LoadOrderDialogAction.Cancel || _disposed ||
            !ReferenceEquals(_plan, sourcePlan) || _openCancellation is not null) return;
        var path = result.Action == LoadOrderDialogAction.ClearAll
            ? currentPrimary
            : result.PrimaryFilePath ?? currentPrimary;
        if (path is null) return;
        using var cancellation = new CancellationTokenSource();
        _openCancellation = cancellation;
        var entered = false;
        try
        {
            await _sourceGate.WaitAsync(cancellation.Token);
            entered = true;
            SetBusy(true);
            if (_hasRecords && string.Equals(path, currentPrimary, StringComparison.OrdinalIgnoreCase))
                await DataBrowser.ApplyExploreLoadOrderAsync(result, cancellation.Token);
            else
            {
                DataBrowser.StageExploreLoadOrder(result);
                await DataBrowser.ClearExploreSourceAsync(preserveLoadOrder: true);
                _hasRecords = false;
                DataBrowser.AttachDialogueAudioSource(_browser.Current!);
                DataBrowser.AttachMusicRecordSource(_browser.Current!);
                DataBrowser.RecordAssets?.SetSource(_browser.Current);
                var mounted = sourcePlan.FindMountedCandidate(path);
                await LoadRecordsAsync(path, autoOpen: false, mounted: mounted, cancellationToken: cancellation.Token);
                var sourceType = DataBrowser.SourceType;
                var resolution = mounted is null && sourceType == AnalysisFileType.EsmFile
                    ? await Task.Run(() => GameSourceResolver.DescribePluginFile(path, Path.GetDirectoryName(path)!,
                        sourcePlan.RecordCandidates), cancellation.Token)
                    : null;
                _plan = mounted is not null ? sourcePlan.SelectMountedCandidate(mounted)
                    : sourcePlan with { AnalysisPath = path, AnalysisType = sourceType, Resolution = resolution };
                UpdateRecordSourceSummary();
            }
            cancellation.Token.ThrowIfCancellationRequested();
            if (sourcePlan.AssetKind == ExploreAssetSourceKind.MemoryDump || DataBrowser.SourceType == AnalysisFileType.Minidump)
                await RefreshDumpAssetsAsync(path, cancellation.Token);
            WorkspaceStatus.IsOpen = false;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ShowLocalizedStatus("Explore_RecordsCanceled", InfoBarSeverity.Informational);
        }
        catch (Exception exception) { ShowStatus(exception.Message, InfoBarSeverity.Error); }
        finally
        {
            if (entered) _sourceGate.Release();
            if (ReferenceEquals(_openCancellation, cancellation)) _openCancellation = null;
            SetBusy(false);
            UpdateAvailability();
            SourceSettled?.Invoke(this, EventArgs.Empty);
        }
    }

    private string[] DumpDonorSelection() =>
        DataBrowser.CreateExploreLoadOrderEntries().Select(entry => entry.FilePath).ToArray();

    private async Task RefreshDumpAssetsAsync(string primary, CancellationToken token)
    {
        var donors = DumpDonorSelection();
        if (_browser.Current?.Source is BethesdaBrowseSource current &&
            current.Session.FileSystem is DumpAssetFileSystem dump && dump.HasSelection(primary, donors))
            return;
        var analysis = DataBrowser.ExploreDumpAnalysis;
        var plan = await Task.Run(() => ExploreSourcePlanner.Create(primary, token), token);
        var source = await Task.Run(() => BethesdaBrowseSource.Open(plan, sniffContent: true, token,
            deferDataTree: true, dumpLoadOrder: donors, dumpAnalysis: analysis), token);
        try
        {
            BeginRetiringQuestPreviews();
            await DataBrowser.ClearExploreMediaAsync();
            await AssetsBrowser.CloseSourceAsync();
            await RetireQuestPreviewsAsync();
            await _browser.ReplaceAsync(source, token);
            var snapshot = _browser.Current!;
            _plan = plan;
            WorkspaceSourceToolbar.SourcePath = plan.SourcePath;
            UpdateRecordSourceSummary();
            _questPreviews.Attach(snapshot);
            DataBrowser.AttachDialogueAudioSource(snapshot);
            DataBrowser.AttachMusicRecordSource(snapshot);
            await AssetsBrowser.AttachWorkspaceSourceAsync(snapshot, token);
            DataBrowser.RecordAssets?.SetSource(snapshot);
            SynchronizeAssetActors();
        }
        finally
        {
            if (!ReferenceEquals(_browser.Current?.Source, source)) await source.DisposeAsync();
            if (!_disposed && _questPreviews.Current is null && _browser.Current is { } kept)
                _questPreviews.Attach(kept);
        }
    }

    /// <summary>Loads records while retaining the selected workspace pane and honoring explicit startup navigation.</summary>
    /// <param name="path">The primary plugin, save, dump, or supported classic data path.</param>
    /// <param name="autoOpen">Applies startup view arguments during the initial command-line opening.</param>
    /// <param name="mounted">The selected cabinet entry, when the plugin lives on installer media.</param>
    /// <param name="cancellationToken">Cancels record analysis for a superseded opening.</param>
    private async Task LoadRecordsAsync(string path, bool autoOpen, Core.Vfs.InstallerPluginSource? mounted,
        CancellationToken cancellationToken)
    {
        ShowLocalizedStatus("Explore_LoadingRecords", InfoBarSeverity.Informational);
        RecordPlaceholder.Visibility = Visibility.Collapsed;
        _allowLoadNavigation = autoOpen;
        try { await DataBrowser.LoadExploreSourceAsync(path, cancellationToken, autoOpen, mounted); }
        finally { _allowLoadNavigation = false; }
        _hasRecords = DataBrowser.SourceType != AnalysisFileType.Unknown;
        UpdateAvailability();
        SynchronizeAssetActors();
    }

    /// <summary>
    ///     Lends the Data pane's actor record source to the Assets pane (plan slice A9): the plugin whose actors the Actors
    ///     tab lists, and the tab's list once it exists. Runs when records load and whenever the list is published or
    ///     retired; a dump lends nothing.
    /// </summary>
    private void SynchronizeAssetActors()
    {
        if (_disposed) return;
        AssetsBrowser.SetActorSource(DataBrowser.AssetActorPluginPath, DataBrowser.AssetActorSource);
    }

    /// <summary>Relays a published, replaced or retired Actors-tab list to the Assets pane.</summary>
    private void OnAssetActorSourceChanged(object? sender, EventArgs args)
    {
        SynchronizeAssetActors();
    }

    /// <summary>
    ///     Builds the Actors tab's list when the Assets pane expands the opened plugin's node, through the populate the
    ///     Actors tab itself runs; the list arrives through <see cref="OnAssetActorSourceChanged" />. The request never
    ///     faults, and the relay afterwards also restores the Assets pane's status line when nothing was listed.
    /// </summary>
    private async void OnAssetActorsRequested(object? sender, EventArgs args)
    {
        if (_disposed) return;
        await DataBrowser.RequestAssetActorsAsync();
        SynchronizeAssetActors();
    }

    /// <summary>Keeps source controls disabled while either native record work or workspace opening is active.</summary>
    private void OnDataBusyChanged(object? sender, bool busy)
    {
        SetBusy(busy || _openCancellation is not null);
    }

    /// <summary>Reflects native record/map navigation in the shared shell's selected view.</summary>
    private void OnDataMapSelected(object? sender, bool maps)
    {
        if (_openCancellation is not null && !_allowLoadNavigation) return;
        WorkspaceShell.SelectedView = maps ? "maps" : "data";
    }

    /// <summary>Updates the record overlay when the user selects the independently usable Dialogue view.</summary>
    /// <param name="sender">The retained record browser's tab selector.</param>
    /// <param name="args">The completed selection change.</param>
    private void OnDataSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        // Source loading already hides the overlay; its settlement updates availability below.
        if (!_disposed && _openCancellation is null && !DataBrowser.IsBusy)
        {
            UpdateRecordPlaceholder();
        }
    }

    /// <summary>Leaves standalone Dialogue states to their own view while retaining the normal records empty state.</summary>
    private void UpdateRecordPlaceholder()
    {
        if (!_disposed)
        {
            RecordPlaceholder.Visibility = _hasRecords || DataBrowser.IsStandaloneDialogueViewSelected
                ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Registers persistent controls once; Shared owns route, variant, and visibility projection.</summary>
    private void RegisterPanes()
    {
        WorkspaceShell.RegisterPane(new ExplorePaneRegistration(ExploreViewPolicy.DataPane, () => DataPane,
            SetPresentationActive: DataBrowser.SetPresentationActive,
            SelectVariant: variant => DataBrowser.ShowExploreMaps(variant == "maps")));
        WorkspaceShell.RegisterPane(new ExplorePaneRegistration(ExploreViewPolicy.AssetsPane, () => AssetsBrowser,
            SetPresentationActive: active =>
            {
                if (!active)
                {
                    AssetsBrowser.SetAssetsPresentationActive(false);
                    AssetsBrowser.SetNativeDocumentPresentationActive(false);
                    AssetsBrowser.SetWorldPresentationActive(false);
                }
            },
            SelectVariant: variant => AssetsBrowser.ShowWorkspaceMaps(variant == "maps")));
        WorkspaceShell.RegisterRoute(new ExploreRouteRegistration("data.records", "data",
            new ExplorePresentation(ExploreViewPolicy.DataPane, "data"), IsDefault: true));
        WorkspaceShell.RegisterRoute(new ExploreRouteRegistration("maps.records", "maps",
            new ExplorePresentation(ExploreViewPolicy.DataPane, "maps"), IsDefault: true));
        WorkspaceShell.RegisterRoute(new ExploreRouteRegistration("assets.browse", "assets",
            new ExplorePresentation(ExploreViewPolicy.AssetsPane, "assets"), IsDefault: true));
    }

    /// <summary>
    ///     Applies BMT source policy without replacing panes or changing remembered navigation, and tells the Assets pane
    ///     whether Maps routes to it (only then do its files get an Open in Map Viewer target).
    /// </summary>
    private void UpdateAvailability()
    {
        UpdateRecordPlaceholder();
        var overrides = new Dictionary<string, ExplorePresentation>(StringComparer.Ordinal);
        var classicMaps = ExploreViewPolicy.UsesClassicMaps(_hasRecords, DataBrowser.SourceType);
        if (classicMaps)
        {
            overrides.Add("maps", new ExplorePresentation(ExploreViewPolicy.AssetsPane, "maps"));
        }
        WorkspaceShell.ApplyAvailability(new ExploreAvailability([], [], overrides));
        AssetsBrowser.SetMapsRouteOwned(classicMaps);
    }

    /// <summary>Forwards route selection so the owning window can synchronize its active sidebar.</summary>
    private void OnNavigationSelectionChanged(object? sender, EventArgs args)
    {
        NavigationSelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Publishes status and navigation ownership only after successful presentation settlement.</summary>
    private void OnEffectivePresentationChanged(object? sender, EventArgs args)
    {
        UpdateNativePresentation();
        EffectivePresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Runs each retained native viewer only for its own presented variant: the asset preview for Assets, the world
    ///     viewer for a classic source's Maps.
    /// </summary>
    private void UpdateNativePresentation()
    {
        if (AssetsBrowser.SetAssetsPresentationActive(
            WorkspaceShell.EffectivePresentation is { PaneId: ExploreViewPolicy.AssetsPane, Variant: "assets" })
            is { } failure)
            ShowStatus(failure.Message, InfoBarSeverity.Error);
        AssetsBrowser.SetNativeDocumentPresentationActive(
            WorkspaceShell.EffectivePresentation is { PaneId: ExploreViewPolicy.AssetsPane, Variant: "assets" });
        AssetsBrowser.SetWorldPresentationActive(
            WorkspaceShell.EffectivePresentation is { PaneId: ExploreViewPolicy.AssetsPane, Variant: "maps" });
    }

    /// <summary>Uses the existing error surface when the first visible Assets demand fails after source opening.</summary>
    private void OnAssetsPresentationFailed(Exception failure)
    {
        if (!_disposed)
        {
            ShowStatus(failure.Message, InfoBarSeverity.Error);
        }
    }

    /// <summary>Updates source-opening controls and exposes cancellation only while a cancellable operation exists.</summary>
    private void SetBusy(bool busy)
    {
        _openWorkspaceButton.IsEnabled = !busy;
        _reloadWorkspaceButton.IsEnabled = !busy && _plan is not null;
        _loadOrderWorkspaceButton.IsEnabled = !busy &&
            (_plan?.AnalysisPath is not null || _plan?.RecordCandidates.Count > 0 || _plan?.MountedCandidates.Count > 0);
        _cancelWorkspaceButton.Visibility = busy && _openCancellation is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Displays the current source operation's localized status or error in the workspace infobar.</summary>
    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        // Raw, so a language change does not put back a sentence or status bound before this message.
        RuntimeLocalization.SetRaw(WorkspaceStatus, InfoBar.MessageProperty, message);
        WorkspaceStatus.Severity = severity;
        WorkspaceStatus.IsOpen = true;
    }

    /// <summary>
    ///     Shows the opening's one sentence (a program with no game beside it, a disc image whose records need an
    ///     installed folder, several games, nothing found), or closes the status when the opening has none: a placed
    ///     source says what it found in <c>RecordSourceSummary</c> instead.
    /// </summary>
    /// <param name="resolution">The plan's resolution, or null where the planner did not ask the resolver.</param>
    private void ShowResolutionStatus(GameSourceResolution? resolution)
    {
        if (resolution is null || GameSourceText.Sentence(resolution, Strings.Display) is null)
        {
            WorkspaceStatus.IsOpen = false;
            return;
        }

        RuntimeLocalization.Bind(WorkspaceStatus, InfoBar.MessageProperty,
            catalog => GameSourceText.Sentence(resolution, catalog) ?? string.Empty);
        WorkspaceStatus.Severity = InfoBarSeverity.Informational;
        WorkspaceStatus.IsOpen = true;
    }

    /// <summary>Tracks the current operation's resource key without changing the operation itself.</summary>
    /// <param name="key">The status resource identifier.</param>
    /// <param name="severity">The existing status severity.</param>
    private void ShowLocalizedStatus(string key, InfoBarSeverity severity)
    {
        RuntimeLocalization.Set(WorkspaceStatus, InfoBar.MessageProperty, key);
        WorkspaceStatus.Severity = severity;
        WorkspaceStatus.IsOpen = true;
    }

    /// <summary>Cancels opening and releases viewers before retiring their shared source.</summary>
    /// <returns>Completion after every viewer and the shared source have attempted teardown.</returns>
    /// <exception cref="AggregateException">One or more owner cleanup operations failed.</exception>
    public ValueTask DisposeAsync()
    {
        if (_disposeTask is not null) return new ValueTask(_disposeTask);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _disposeTask = completion.Task;
        _ = DisposeExploreObservedAsync(completion);
        return new ValueTask(completion.Task);
    }

    /// <summary>Publishes complete retirement to the result retained before callbacks can reenter disposal.</summary>
    /// <param name="completion">The already published disposal result shared by all callers.</param>
    /// <returns>Completion after the original retirement outcome is forwarded without implicit retry.</returns>
    private async Task DisposeExploreObservedAsync(TaskCompletionSource completion)
    {
        try { await DisposeCoreAsync(); completion.TrySetResult(); }
        catch (Exception failure) { completion.TrySetException(failure); }
    }

    /// <summary>Retains one teardown result and preserves source prerequisites when native retirement fails.</summary>
    /// <returns>Completion after the pending source operation and each dependent viewer retire.</returns>
    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        AssetsBrowser.ArchiveOpenRequested -= OnArchiveOpenRequested;
        AssetsBrowser.MapViewRequested -= OnMapViewRequested;
        AssetsBrowser.ArchiveReturnRequested -= OnArchiveReturnRequested;
        _archiveTrail.Clear();
        AssetsBrowser.QuestReturnRequested -= OnQuestReturnRequested;
        AssetsBrowser.AssetsPresentationFailed -= OnAssetsPresentationFailed;
        _questReturn.Clear();
        AssetsBrowser.ActorsRequested -= OnAssetActorsRequested;
        DataBrowser.AssetActorSourceChanged -= OnAssetActorSourceChanged;
        DataBrowser.ExploreSelectionChanged -= OnDataSelectionChanged;
        List<Exception>? failures = null;
        // A failed pane deactivation callback must not skip the viewer and source retirement below.
        try { WorkspaceShell.SetHostActive(false); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        AssetsBrowser.SetAssetsPresentationActive(false);
        try { AssetsBrowser.SetNativeDocumentPresentationActive(false); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        if (_openCancellation is { } cancellation)
        {
            try { await cancellation.CancelAsync(); }
            catch (Exception exception) { (failures ??= []).Add(exception); }
        }
        await _sourceGate.WaitAsync();
        try
        {
            // The quest preview services stop admitting and cancel their index build first: both panes drain at once.
            try { _questPreviews.BeginRetire(); }
            catch (Exception exception) { (failures ??= []).Add(exception); }
            try { await AssetsBrowser.DisposeAsync(); }
            catch (Exception exception) { (failures ??= []).Add(exception); }
            try { await DataBrowser.DisposeAsync(); }
            catch (Exception exception) { (failures ??= []).Add(exception); }
            // Both panes drained their quest pages; their shared preview services retire before the source.
            var questPreviewsRetired = false;
            try
            {
                await _questPreviews.DisposeAsync();
                questPreviewsRetired = true;
            }
            catch (Exception exception) { (failures ??= []).Add(exception); }
            if (AssetsBrowser.WindowResourcesRetired && DataBrowser.WindowResourcesRetired && questPreviewsRetired)
            {
                try
                {
                    await _browser.DisposeAsync();
                    _browserRetired = true;
                    ReleaseStagedArchives(closing: true);
                }
                catch (Exception exception) { (failures ??= []).Add(exception); }
            }
            else
            {
                (failures ??= []).Add(new InvalidOperationException(
                    "The workspace retains its source because scene or thumbnail retirement is incomplete."));
            }
            if (failures is { Count: > 0 })
            {
                throw new AggregateException("Workspace owner cleanup failed.", failures);
            }
        }
        finally { _sourceGate.Release(); }
    }
}
