using BethesdaMultitool.Localization;
using BethesdaMultitool.CLI.Rendering.Nif;
using System.Diagnostics;
using BethesdaMultitool.CLI;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Orchestration;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Pickers;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Ui;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     NPC Browser tab: 3D viewer, render/export controls, batch operations.
/// </summary>
public sealed partial class SingleFileTab
{
    private ActorThumbnailGalleryController? _actorGallery;
    private readonly NpcBrowserController _npcBrowser = new();
    private bool _npcActorKindChangeInProgress;
    private CancellationTokenSource? _npcBatchCts;
    private NpcBrowserService? _npcBrowserService;
    private bool _npcFileOperationInProgress;
    private bool _npcListRefreshInProgress;
    private CancellationTokenSource? _npcRenderOptionDebounce;
    private NpcSelectionState _npcSelectionState = NpcSelectionState.Empty;
    private bool _npcViewerDisposed;
    private bool _npcNativeDisposalStarted;
    private bool _npcNativeResourcesRetired;
    private Task? _npcAssetSourceRetirement;
    private readonly UserDrain _npcOperations = new();
    private UserDrain _npcAnimationReads = new();
    private CancellationTokenSource? _npcViewerLoadCts;
    private int _npcViewerLoadGeneration;
    private Task? _npcViewerLoadTask;
    private TaskCompletionSource<BethesdaSceneViewerRenderState>? _npcViewerNativeOutcome;
    private int _npcViewerNativeOutcomeGeneration;
    private BethesdaViewerScene? _npcViewerNativeOutcomeScene;
    private bool _npcViewerNativeReady;
    // ACTOR-PREVIEW-ANIM: the scene and actor published without their idle because the native viewer was not yet
    // ready; the promotion reloads that actor once so its idle attaches before publication.
    private BethesdaViewerScene? _npcIdleDeferredScene;
    private NpcListItem? _npcIdleDeferredActor;
    private BethesdaViewerScene? _npcViewerScene;
    private Action? _npcStartAuthoredIdle;
    private Task? _webViewInitializationTask;
    private bool _webViewInitialized;

    #region Cross-Tab Navigation

    private async void ViewNpc_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBrowserNode?.DataObject is not NpcRecord npc)
        {
            return;
        }

        PushUnifiedNav();
        // Switch to NPC Browser tab
        TrySelectSubTab(AnalysisSubTab.Actors);

        // Ensure the NPC browser is populated
        if (!_session.NpcBrowserPopulated)
        {
            await _tasks.RunExclusiveAsync("populate-npcs", PopulateNpcBrowserAsync);
        }

        ApplyNpcActorKind(NpcActorKind.Npc);

        // Select the NPC in the list
        if (_npcBrowser.FilteredList.Count > 0)
        {
            var match = _npcBrowser.FindVisible(npc.FormId);
            if (match == null && _npcBrowser.FullList.Count > 0)
            {
                // NPC may be filtered out â€” clear filters and refresh
                NpcNamedOnlyCheckBox.IsChecked = false;
                NpcSearchBox.Text = "";
                RefreshNpcList();
                match = _npcBrowser.FindVisible(npc.FormId);
            }

            if (match != null)
            {
                NpcListView.SelectedItem = match;
                // Defer the scroll past layout: calling ScrollIntoView synchronously right after an
                // ItemsSource change forces a full synchronous measure of every intervening item (the
                // multi-second freeze). Running it on the dispatcher lets it scroll the realized viewport.
                var target = match;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => NpcListView.ScrollIntoView(target));
            }
        }
    }

    /// <summary>
    ///     Applies an explicit unattended-startup selector after the complete browser list exists.
    ///     Resolution is exact and fail-closed; normal interactive startup never calls this method.
    /// </summary>
    private void SelectAutoOpenActor(string selector, Logger log)
    {
        var resolution = NpcStartupActorSelector.Resolve(_npcBrowser.FullList, selector);
        if (!resolution.IsResolved)
        {
            log.Warn(
                "[AutoOpen] actor selector='{0}' outcome={1} matches={2} detail={3}",
                selector,
                resolution.Status,
                resolution.MatchCount,
                resolution.Diagnostic);
            return;
        }

        var resolvedActor = resolution.Actor!;
        ApplyNpcActorKind(resolvedActor.IsCreature ? NpcActorKind.Creature : NpcActorKind.Npc);
        var visibleActor = _npcBrowser.FindVisible(resolvedActor.FormId);
        if (visibleActor is null)
        {
            // An exact Editor ID may legitimately target an unnamed actor hidden by Named only, or
            // an unattended launch may inherit a XAML-default search value. Clear those filters as
            // one transaction, then publish the complete list once.
            _npcListRefreshInProgress = true;
            try
            {
                NpcNamedOnlyCheckBox.IsChecked = false;
                NpcSearchBox.Text = string.Empty;
            }
            finally
            {
                _npcListRefreshInProgress = false;
            }

            ApplyNpcListState(_npcBrowser.Refresh(
                namedOnly: false,
                searchText: string.Empty,
                showEditorId: NpcShowEditorIdCheckBox.IsChecked == true));
            visibleActor = _npcBrowser.FindVisible(resolvedActor.FormId);
        }

        if (visibleActor is null)
        {
            log.Warn(
                "[AutoOpen] actor selector='{0}' outcome=failed detail=resolved FormID 0x{1:X8} was not visible after clearing filters.",
                selector,
                resolvedActor.FormId);
            return;
        }

        NpcListView.SelectedItem = visibleActor;
        DispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Low,
            () => NpcListView.ScrollIntoView(visibleActor));
        log.Info(
            "[AutoOpen] actor selector='{0}' outcome=selected formId=0x{1:X8} editorId='{2}' fullName='{3}'.",
            selector,
            visibleActor.FormId,
            visibleActor.EditorId ?? "(none)",
            visibleActor.FullName ?? "(none)");
    }

    #endregion

    #region Initialization

    private async Task PopulateNpcBrowserAsync(CancellationToken cancellationToken)
    {
        if (_session.NpcBrowserPopulated)
        {
            BindActorInspectorToParsedRecords();
            return;
        }

        var isDmp = _session.FileType == AnalysisFileType.Minidump;
        Core.Semantic.LoadOrder.LoadOrderSelectionView? selectedView = null;
        // Skyrim, Morrowind and an unclassified plugin build from the semantic records (ActorsTabSourcePolicy).
        if (isDmp || _session.LoadOrder.Entries.Count > 0 ||
            (_session.AnalysisResult?.EsmRecords is { } actorScan &&
             ActorsTabSourcePolicy.WaitsForSemanticRecords(actorScan.Game)))
        {
            await EnsureSemanticParseAsync();
            cancellationToken.ThrowIfCancellationRequested();
            // Early tab selection can arrive before the semantic task has been started. Leave the
            // browser unpublished; analysis will populate it after adopting the retained source.
            if (_session.SemanticResult is null)
            {
                RuntimeLocalization.SetText(NpcBrowserStatusText, "Status_ParsingEsmRecords");
                return;
            }
            try
            {
                if (!isDmp) selectedView = await GetSelectedLoadOrderViewAsync();
                cancellationToken.ThrowIfCancellationRequested();
                if (_session.SemanticResult.Game == Core.Games.BethesdaGame.Skyrim && selectedView is null)
                {
                    RuntimeLocalization.SetText(NpcBrowserStatusText, "NpcBrowser_SelectedSourceUnavailable");
                    return;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                RuntimeLocalization.SetRaw(NpcBrowserStatusText, TextBlock.TextProperty,
                    $"Load-order selection unavailable: {ex.Message}");
                return;
            }
        }
        if (_session.EffectiveRecords is { } records) { _actorInspector = CreateActorInspector(records); }

        if (!isDmp && (!_session.HasEsmRecords || _session.FilePath == null))
        {
            NpcBrowserStatusText.Text = "Open a plugin or memory dump to browse NPCs.";
            return;
        }

        if (isDmp && _session.FilePath == null)
        {
            return;
        }

        NpcBrowserProgressBar.Visibility = Visibility.Visible;
        NpcBrowserStatusText.Text = "Detecting archives...";
        var loadProgress = new Progress<NpcBrowserLoadProgress>(update =>
        {
            if (cancellationToken.IsCancellationRequested || _session.NpcBrowserPopulated)
            {
                return;
            }

            NpcBrowserStatusText.Text = update.Elapsed is { } elapsed
                ? $"{update.Message.TrimEnd('.')} ({elapsed.TotalSeconds:N1}s)"
                : update.Message;
        });

        NpcBrowserService? service = null;
        try
        {
            var esmPath = _session.FilePath!;
            string? dumpMaster = null;

            BsaDiscoveryResult bsaPaths;
            if (_mountedPlugin is { } mounted)
            {
                bsaPaths = Core.Assets.AssetSourceDiscovery.FromInstaller(mounted);
            }
            else if (!isDmp)
            {
                bsaPaths = await Task.Run(() => BethesdaMultitool.Core.Assets.AssetSourceDiscovery.Discover(
                    _session.NpcBsaDirectory is { } configured
                        ? Path.Combine(configured, Path.GetFileName(esmPath)) : esmPath,
                    selectedView?.Order.Entries.Select(entry => entry.Path),
                    includeLooseFiles: true, cancellationToken: cancellationToken), cancellationToken);
            }
            else
            {
                var selectedPlugins = _session.LoadOrder.Entries
                    .Where(entry => entry.FileType == AnalysisFileType.EsmFile && entry.MountedSource is null)
                    .Select(entry => entry.FilePath).ToArray();
                var configuredDirectory = _session.NpcBsaDirectory;
                dumpMaster = await Task.Run(() => DumpActorMaster.Find(configuredDirectory, selectedPlugins), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (dumpMaster is null)
                {
                    NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
                    RuntimeLocalization.SetText(NpcBrowserStatusText, "ActorDetails_DumpPreviewNeedsBuild");
                    NpcBsaPathPanel.Visibility = Visibility.Visible;
                    PopulateActorsWithoutMeshes();
                    return;
                }

                bsaPaths = await Task.Run(() => AssetSourceDiscovery.Discover(dumpMaster, selectedPlugins,
                    includeLooseFiles: true, cancellationToken: cancellationToken), cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();

            if (!bsaPaths.HasMeshes)
            {
                NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
                NpcBrowserStatusText.Text = isDmp
                    ? "No meshes BSA found in configured directory. Point to a game Data directory."
                    : "No meshes BSA found alongside ESM. Configure BSA paths to browse NPCs.";
                NpcBsaPathPanel.Visibility = Visibility.Visible;
                PopulateActorsWithoutMeshes();
                return;
            }

            // MW-ACTORS-VIEW: a Morrowind plugin's actors come from its parsed TES3 records (the semantic parse above
            // runs for it: ActorsTabSourcePolicy names Morrowind; before MW-GAME-IDENTITY it ran because the scan game
            // was Unknown), never through the TES4-family appearance scan.
            var tes3Records = isDmp ? null : _session.EffectiveRecords;
            if (tes3Records is { IsTes3: true })
            {
                service = await NpcBrowserWorkflowService.CreateMorrowindAsync(
                    tes3Records, esmPath, bsaPaths, loadProgress, cancellationToken);
            }
            else if (dumpMaster is not null)
            {
                service = await PopulateFromDmpAsync(dumpMaster, bsaPaths, loadProgress, cancellationToken);
            }
            else if (selectedView is not null && _session.LoadOrder.Entries.Count > 0)
            {
                service = await NpcBrowserWorkflowService.CreateFromSelectedViewAsync(
                    selectedView, esmPath, bsaPaths, loadProgress, cancellationToken);
            }
            else if (_mountedPlugin is not null)
            {
                var bytes = _session.AnalysisResult?.MountedPluginBytes;
                var scan = _session.AnalysisResult?.EsmRecords;
                service = bytes is not null && scan is not null
                    ? await Task.Run(() => NpcBrowserService.TryCreateFromAnalyzedEsm(
                        new Core.Formats.Esm.Runtime.ByteArrayMemoryAccessor(bytes), bytes.LongLength,
                        scan, scan.BigEndianRecords > 0, esmPath, bsaPaths, loadProgress, cancellationToken,
                        useExternalStrings: false), cancellationToken)
                    : null;
            }
            else
            {
                NpcBrowserStatusText.Text = "Scanning NPC records...";

                var bigEndian = _session.AnalysisResult?.EsmRecords?.BigEndianRecords > 0;
                var analyzedRecords = _session.AnalysisResult?.EsmRecords;
                service = _session.Accessor != null && analyzedRecords is { MainRecords.Count: > 0 }
                    ? await NpcBrowserWorkflowService.CreateFromAnalyzedEsmAsync(
                        esmPath,
                        bigEndian,
                        bsaPaths,
                        _session.Accessor,
                        _session.FileSize,
                        analyzedRecords,
                        loadProgress,
                        cancellationToken,
                        selectedSources: selectedView)
                    : await NpcBrowserWorkflowService.CreateFromEsmAsync(
                        esmPath,
                        bigEndian,
                        bsaPaths,
                        loadProgress,
                        cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (service == null)
            {
                NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
                NpcBrowserStatusText.Text = "Failed to initialize NPC browser.";
                PopulateActorsWithoutMeshes();
                return;
            }

            var materializeStarted = Stopwatch.GetTimestamp();
            var actorList = service.GetNpcList();
            var materializeElapsed = Stopwatch.GetElapsedTime(materializeStarted);
            cancellationToken.ThrowIfCancellationRequested();

            var filterStarted = Stopwatch.GetTimestamp();
            var listState = _npcBrowser.LoadList(
                actorList,
                NpcNamedOnlyCheckBox.IsChecked == true,
                NpcSearchBox.Text,
                NpcShowEditorIdCheckBox.IsChecked == true);
            var filterElapsed = Stopwatch.GetElapsedTime(filterStarted);

            ClearNpcHavokSelection();
            _npcBrowserService = service;
            var tileSource = CreateActorThumbnailSource(isDmp, dumpMaster, selectedView, bsaPaths);
            ActorGallery?.Attach(service, tileSource.Identity, tileSource.Records);
            var publishStarted = Stopwatch.GetTimestamp();
            ApplyNpcListState(listState);
            UpdateNpcActorKindPresentation(_npcBrowser.ActorKind);
            _session.NpcBrowserPopulated = true;
            // The Assets pane lists the same rows under the opened plugin's node (plan slice A9).
            PublishAssetActors(actorList, service);
            var publishElapsed = Stopwatch.GetElapsedTime(publishStarted);
            Logger.Instance.Info(
                "NPC Browser list publication completed actors={0:N0} visible={1:N0} " +
                "materialize={2:N2} ms filter={3:N2} ms uiBind={4:N2} ms.",
                actorList.Count,
                listState.Items.Count,
                materializeElapsed.TotalMilliseconds,
                filterElapsed.TotalMilliseconds,
                publishElapsed.TotalMilliseconds);

            NpcBrowserPlaceholder.Visibility = Visibility.Collapsed;
            NpcBrowserContent.Visibility = Visibility.Visible;
            NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
            // Keep the compatibility host cold until a selected actor fails native D3D12 setup.
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
            if (selectedView is not null)
            {
                PopulateActorsWithoutMeshes();
                RuntimeLocalization.SetRaw(NpcBrowserStatusText, TextBlock.TextProperty,
                    $"Mesh preview: Unavailable. {ex.Message}");
            }
            else { NpcBrowserStatusText.Text = $"Error: {ex.Message}"; }
        }
        finally
        {
            if (!ReferenceEquals(service, _npcBrowserService)) service?.Dispose();
        }
    }

    private async Task<NpcBrowserService?> PopulateFromDmpAsync(string esmFile, BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress> progress, CancellationToken cancellationToken)
    {
        var scanResult = _session.AnalysisResult?.EsmRecords;
        var minidumpInfo = _session.AnalysisResult?.MinidumpInfo;
        if (scanResult == null || minidumpInfo == null || _session.Accessor == null ||
            _session.SemanticResult is not { } captured)
        {
            NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
            NpcBrowserStatusText.Text = "DMP analysis data not available. Run analysis first.";
            return null;
        }

        NpcBrowserStatusText.Text = "Reading ESM and resolving NPC appearances from memory dump...";

        return await NpcBrowserWorkflowService.CreateFromDmpAsync(
            esmFile,
            _session.Accessor,
            _session.FileSize,
            minidumpInfo,
            scanResult,
            captured,
            bsaPaths,
            _session.LoadOrder.Entries.FirstOrDefault(entry =>
                string.Equals(entry.FilePath, esmFile, StringComparison.OrdinalIgnoreCase))?.SelectionEvidence,
            progress,
            cancellationToken);
    }

    private async Task InitializeWebViewAsync()
    {
        if (_npcViewerDisposed || _npcViewerNativeReady || _webViewInitialized)
        {
            return;
        }

        if (_webViewInitializationTask is { } pending)
        {
            await pending;
            return;
        }

        var initialization = InitializeWebViewCoreAsync();
        _webViewInitializationTask = initialization;
        try
        {
            await initialization;
        }
        finally
        {
            if (ReferenceEquals(_webViewInitializationTask, initialization))
            {
                _webViewInitializationTask = null;
            }
        }
    }

    private async Task InitializeWebViewCoreAsync()
    {
        try
        {
            await NpcModelViewer.EnsureCoreWebView2Async();

            // Chromium startup is not cancellable. Native Ready or tab disposal can win while
            // this await is in flight, so establish ownership first and immediately tear the
            // fallback back down instead of making it visible after the native promotion.
            _webViewInitialized = true;
            // Final disposal awaits this startup and performs the retryable close itself.
            if (_npcViewerDisposed) return;
            if (_npcViewerNativeReady)
            {
                CloseNpcViewerCompatibilityHost();
                return;
            }

            // Serve local assets via virtual host mapping
            var assetsDir = Path.Combine(AppContext.BaseDirectory, "App", "Assets");
            NpcModelViewer.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "npc-viewer-assets",
                assetsDir,
                CoreWebView2HostResourceAccessKind.Allow);

            NpcModelViewer.CoreWebView2.NavigationCompleted += async (_, _) =>
                await CompatibilityViewerLocalization.RefreshAsync(NpcModelViewer, "Viewer_SelectNpc");
            NpcModelViewer.CoreWebView2.Navigate(
#pragma warning disable S1075 // URIs should not be hardcoded
                "https://npc-viewer-assets/npc-viewer.html"
#pragma warning restore S1075
            );

            if (_npcViewerDisposed) return;
            if (_npcViewerNativeReady)
            {
                CloseNpcViewerCompatibilityHost();
                return;
            }

            NpcModelViewer.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            if (_npcViewerDisposed) return;

            CloseNpcViewerCompatibilityHost();
            NpcBrowserStatusText.Text = $"WebView2 init failed: {ex.Message}";
            NpcNativeViewerWarning.Message =
                $"Compatibility preview failed to initialize; the native renderer will continue preparing. {ex.Message}";
            NpcNativeViewerWarning.IsOpen = true;
            // Compatibility failure must not hide the native viewer or the rest of the browser.
            // The native control reports its own preparing/faulted state in-place.
            NpcBrowserContent.Visibility = Visibility.Visible;
        }
    }

    #endregion

    #region NPC List

    private async void NpcActorKindTabView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_npcActorKindChangeInProgress ||
            NpcSearchBox is null ||
            NpcListView is null ||
            NpcBatchHelpText is null ||
            NpcBatchExportGlbButton is null ||
            NpcBatchRenderPngButton is null)
        {
            return;
        }

        var requestedKind = GetSelectedNpcActorKind();
        if (_npcBrowser.ActorKind == requestedKind)
        {
            UpdateNpcActorKindPresentation(requestedKind);
            return;
        }

        CancelNpcRenderOptionDebounce();
        unchecked
        {
            _npcViewerLoadGeneration++;
        }

        _npcViewerScene = null;
        NpcSceneViewer.ClearScene();
        ApplyNpcSelectionState(NpcSelectionState.Empty);
        // Publish the list that belongs to the already-visible tab before an old scene load is
        // drained. A second tab click can then publish its own state immediately; it cannot leave
        // a Creatures header over stale NPC rows while the canceled load unwinds.
        ApplyNpcActorKind(requestedKind);
        await CancelNpcViewerLoadAndDrainAsync();
        RefreshNpcInteractionState();
    }

    private void ApplyNpcActorKind(NpcActorKind actorKind)
    {
        _npcActorKindChangeInProgress = true;
        try
        {
            NpcActorKindTabView.SelectedItem = actorKind == NpcActorKind.Creature
                ? NpcCreatureListTab
                : NpcNpcListTab;
            var listState = _npcBrowser.SetActorKind(
                actorKind,
                NpcNamedOnlyCheckBox.IsChecked == true,
                NpcSearchBox.Text,
                NpcShowEditorIdCheckBox.IsChecked == true);
            UpdateNpcActorKindPresentation(actorKind);
            ApplyNpcListState(listState);
        }
        finally
        {
            _npcActorKindChangeInProgress = false;
        }
    }

    private NpcActorKind GetSelectedNpcActorKind()
    {
        return ReferenceEquals(NpcActorKindTabView.SelectedItem, NpcCreatureListTab)
            ? NpcActorKind.Creature
            : NpcActorKind.Npc;
    }

    private void UpdateNpcActorKindPresentation(NpcActorKind actorKind)
    {
        NpcSearchBox.PlaceholderText = actorKind == NpcActorKind.Creature
            ? "Search creatures..."
            : "Search NPCs...";
        NpcBatchHelpText.Text = actorKind == NpcActorKind.Creature
            ? "Batch operations are currently available for NPCs only"
            : "Uses display and render settings above";
        if (_npcBrowserService?.Game == Core.Games.BethesdaGame.Morrowind)
        {
            // MW-ACTORS-VIEW: the one line saying why a Morrowind source's sprite, batch, level and inventory
            // controls are off.
            NpcBatchHelpText.Text = Strings.Get("NpcBrowser_MorrowindUnavailable");
        }
        RefreshNpcInteractionState();
    }

    private void RefreshNpcList()
    {
        if (_npcBrowser.FullList.Count == 0)
        {
            return;
        }

        ApplyNpcListState(_npcBrowser.Refresh(
            NpcNamedOnlyCheckBox.IsChecked == true,
            NpcSearchBox.Text,
            NpcShowEditorIdCheckBox.IsChecked == true));
    }

    private void ApplyNpcListState(NpcListState state)
    {
        // Replacing ItemsSource raises SelectionChanged with a transient null selection before a
        // retained item can be restored. That is list bookkeeping, not an explicit request to
        // discard the currently rendered actor. Suppress both synthetic events so filtering from
        // one actor to another can replace the scene directly and retain the native swap chain.
        _npcListRefreshInProgress = true;
        try
        {
            NpcListView.ItemsSource = state.Items;
            NpcListView.SelectedItem = state.RestoredSelection;
            ActorGallery?.Publish(state.Items, state.RestoredSelection);
        }
        finally
        {
            _npcListRefreshInProgress = false;
        }

        NpcCountText.Text = state.CountText;
        RefreshNpcInteractionState();
    }

    private void NpcSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_npcListRefreshInProgress) return;
        RefreshNpcList();
    }

    /// <summary>
    ///     Shared by the "Named only" and "Show Editor ID" checkboxes: both simply re-project the
    ///     actor list, which already reads each checkbox's current state.
    /// </summary>
    private void NpcListOptionCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_npcListRefreshInProgress) return;
        RefreshNpcList();
    }

    private async void NpcListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_npcListRefreshInProgress) return;

        var source = _npcBrowserService;
        var actor = NpcListView.SelectedItem as NpcListItem;
        try
        {
            await HandleNpcSelectionChangedAsync();
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            ReportNpcViewerLoadFailure(source, actor, error);
        }
    }

    /// <summary>Runs the existing selection/source drain while the event boundary observes failed retirement.</summary>
    /// <returns>Completion after the selected actor is published or the original failure propagates.</returns>
    private async Task HandleNpcSelectionChangedAsync()
    {
        ClearNpcHavokSelection();
        _actorGallery?.ShowSelection(NpcListView.SelectedItem as NpcListItem, scrollIntoView: true);
        CancelNpcRenderOptionDebounce();

        if (NpcListView.SelectedItem is not NpcListItem npc ||
            !IsActorInCurrentFamily(npc))
        {
            var emptyGeneration = unchecked(++_npcViewerLoadGeneration);
            await CancelNpcViewerLoadAndDrainAsync();
            if (emptyGeneration != _npcViewerLoadGeneration ||
                NpcListView.SelectedItem is NpcListItem)
            {
                return;
            }

            _npcViewerScene = null;
            NpcSceneViewer.EmptySceneMessage = Strings.Get("Viewer_SelectNpc");
            NpcSceneViewer.ClearScene();
            ApplyNpcSelectionState(NpcSelectionState.Empty);
            return;
        }

        ApplyNpcSelectionState(_npcBrowser.Select(npc));
        if (_npcBrowserService is null)
        {
            await CancelNpcViewerLoadAndDrainAsync();
            if (!IsCurrentNpcSelection(npc) || _npcBrowserService is not null) return;
            if (_session.FileType == AnalysisFileType.Minidump)
            {
                NpcSceneViewer.EmptySceneMessage = Strings.Get("ActorDetails_DumpPreviewNeedsBuild");
            }
            NpcSceneViewer.ClearScene();
            return;
        }

        var load = LoadNpcIntoViewerAsync(npc);
        _npcViewerLoadTask = load;
        RefreshNpcInteractionState();
        try
        {
            await load;
        }
        finally
        {
            if (ReferenceEquals(_npcViewerLoadTask, load))
            {
                RefreshNpcInteractionState();
            }
        }
    }

    /// <summary>Observes an event-boundary failure without erasing the failed source-retirement task.</summary>
    /// <param name="source">The source captured by the UI request.</param>
    /// <param name="actor">The selected actor captured by that request, if any.</param>
    /// <param name="error">The original failed drain or publication operation.</param>
    private void ReportNpcViewerLoadFailure(NpcBrowserService? source, NpcListItem? actor, Exception error)
    {
        Logger.Instance.Warn("NPC Viewer: load or retirement remains incomplete: {0}", error.Message);
        if (!_npcViewerDisposed && ReferenceEquals(source, _npcBrowserService) &&
            (actor is null ? NpcListView.SelectedItem is null : IsCurrentNpcSelection(actor)))
        {
            NpcBrowserStatusText.Text = $"Error: {error.Message}";
        }
    }

    private void ApplyNpcSelectionState(NpcSelectionState state)
    {
        _npcSelectionState = state;
        NpcDetailHeading.Visibility = state == NpcSelectionState.Empty ? Visibility.Collapsed : Visibility.Visible;
        NpcDetailName.Text = state.Name;
        NpcDetailInfo.Text = state.DetailText;
        _ = RefreshActorUseCountAsync(state == NpcSelectionState.Empty ? null : NpcListView.SelectedItem as NpcListItem);
        UpdateActorDetails();
        RefreshNpcInteractionState();
    }

    private void RefreshNpcInteractionState()
    {
        var interactionAvailable =
            (_npcBrowserService is not null || _actorInspector is not null) &&
            _npcBatchCts is null &&
            !_npcFileOperationInProgress;
        var actorFileActionsAvailable =
            interactionAvailable && _npcBrowserService is not null &&
            !IsActorInventoryPreviewBlocked &&
            _npcRenderOptionDebounce is null &&
            _npcViewerLoadTask is not { IsCompleted: false };
        var morrowindSource = _npcBrowserService?.Game == Core.Games.BethesdaGame.Morrowind;
        var staticFalloutActor = _npcBrowserService?.Game is Core.Games.BethesdaGame.Fallout4 or Core.Games.BethesdaGame.Fallout76;
        var legacyRenderAvailable = !morrowindSource && !staticFalloutActor;
        var npcBatchSelectionAvailable =
            interactionAvailable &&
            _npcBrowser.ActorKind == NpcActorKind.Npc &&
            _npcBrowser.FilteredList.Count > 0 && legacyRenderAvailable;

        NpcActorKindTabView.IsEnabled = interactionAvailable;
        NpcSearchBox.IsEnabled = interactionAvailable;
        NpcNamedOnlyCheckBox.IsEnabled = interactionAvailable;
        NpcShowEditorIdCheckBox.IsEnabled = interactionAvailable;
        NpcListView.IsEnabled = interactionAvailable;
        ActorThumbnailGallery.IsEnabled = interactionAvailable;
        NpcThumbnailsToggle.IsEnabled = interactionAvailable && _actorGallery is { CanShow: true };
        NpcSelectAllButton.IsEnabled = npcBatchSelectionAvailable;
        NpcDeselectAllButton.IsEnabled = npcBatchSelectionAvailable;

        var humanoidOptionsAvailable = interactionAvailable && _npcBrowserService is not null &&
                                       _npcSelectionState.CanToggleHumanoidOptions && !morrowindSource;
        NpcFullBodyCheckBox.IsEnabled = humanoidOptionsAvailable;
        NpcArmorCheckBox.IsEnabled = humanoidOptionsAvailable;
        NpcWeaponCheckBox.IsEnabled = humanoidOptionsAvailable && !staticFalloutActor;
        NpcIdlePoseCheckBox.IsEnabled = humanoidOptionsAvailable && !staticFalloutActor;
        NpcPreviewPlayerLevelNumberBox.IsEnabled =
            interactionAvailable && NpcListView.SelectedItem is NpcListItem && !morrowindSource;
        if (ActorInventoryGenerateButton is not null)
        {
            ActorInventoryGenerateButton.IsEnabled =
                interactionAvailable && CanGenerateActorInventory() && !morrowindSource;
            ActorInventorySeedNumberBox.IsEnabled = ActorInventoryGenerateButton.IsEnabled;
            ActorInventoryAuthoredButton.IsEnabled =
                interactionAvailable && HasActorInventoryPreviewIntent && !morrowindSource;
        }

        var softwareRenderAvailable = actorFileActionsAvailable && _npcSelectionState.CanRenderPng && legacyRenderAvailable;
        NpcPerspectiveComboBox.IsEnabled = softwareRenderAvailable;
        NpcElevationSlider.IsEnabled = softwareRenderAvailable;
        NpcSizeNumberBox.IsEnabled = softwareRenderAvailable;
        NpcExportGlbButton.IsEnabled = actorFileActionsAvailable && _npcSelectionState.CanExportGlb && !staticFalloutActor;
        NpcRenderPngButton.IsEnabled = softwareRenderAvailable;
        NpcCaptureNativePngButton.IsEnabled =
            actorFileActionsAvailable &&
            _npcSelectionState.CanCaptureNative &&
            _npcViewerScene is not null &&
            NpcSceneViewer.RenderState == BethesdaSceneViewerRenderState.Ready;
        SetNpcBatchButtonsEnabled(actorFileActionsAvailable && legacyRenderAvailable);
    }

    private bool IsActorInCurrentFamily(NpcListItem npc)
    {
        return npc.IsCreature == (_npcBrowser.ActorKind == NpcActorKind.Creature);
    }

    private bool IsCurrentNpcSelection(NpcListItem npc)
    {
        return IsActorInCurrentFamily(npc) &&
               NpcListView.SelectedItem is NpcListItem selected &&
               selected.FormId == npc.FormId &&
               selected.IsCreature == npc.IsCreature;
    }

    private bool TryBeginNpcFileOperation()
    {
        if (_npcViewerDisposed || _npcFileOperationInProgress ||
            IsActorInventoryPreviewBlocked ||
            _npcBatchCts is not null ||
            _npcRenderOptionDebounce is not null ||
            _npcViewerLoadTask is { IsCompleted: false })
        {
            return false;
        }

        if (!_npcOperations.TryEnter()) return false;
        _npcFileOperationInProgress = true;
        try
        {
            RefreshNpcInteractionState();
            return true;
        }
        catch
        {
            _npcFileOperationInProgress = false;
            _npcOperations.Exit();
            throw;
        }
    }

    private void EndNpcFileOperation()
    {
        _npcFileOperationInProgress = false;
        _npcOperations.Exit();
        RefreshNpcInteractionState();
    }

    #endregion

    #region 3D Viewer

    /// <summary>Composes the selected actor and publishes it only while its source, options and load generation remain current.</summary>
    /// <param name="npc">Requested actor row, rechecked after cancellation and asynchronous preparation.</param>
    /// <returns>A task completing after publication and any required native-readiness or compatibility work.</returns>
    /// <remarks>The Actors view owns the single pending authored-idle request. Scene construction and export are
    /// delegated costs; canceled or superseded work cannot replace the current scene.</remarks>
    private async Task LoadNpcIntoViewerAsync(NpcListItem npc)
    {
        await LoadNpcIntoViewerAsync(npc, null);
    }

    /// <summary>Stages an explicit choice without replacing the accepted pair while source reads or native setup run.</summary>
    /// <param name="npc">The actor captured by the requesting handler.</param>
    /// <param name="selectionRequest">Explicit pending intent, or null for an ordinary accepted-choice reload.</param>
    /// <param name="prepareIdleCatalog">Keep the current actor's catalog visible until its deferred native idle is ready.</param>
    /// <returns>Completion after preparation, native acknowledgement and current-owner cleanup.</returns>
    private async Task LoadNpcIntoViewerAsync(NpcListItem npc, NpcHavokPreviewSelection.Request? selectionRequest,
        bool prepareIdleCatalog = false)
    {
        var service = _npcBrowserService;
        if (service is null || _npcViewerDisposed || !IsCurrentNpcSelection(npc) || IsActorInventoryPreviewBlocked)
        {
            return;
        }

        var compositionOptions = BuildNpcRenderOptions();
        var request = selectionRequest ?? _npcHavokSelection.BeginReload(service, npc.FormId, npc.IsCreature);
        await CancelNpcViewerLoadAndDrainAsync();
        // Register intent before the drain: a newer same-actor request must also supersede this wait.
        if (_npcViewerDisposed || !ReferenceEquals(service, _npcBrowserService) ||
            !IsCurrentNpcSelection(npc) || IsActorInventoryPreviewBlocked ||
            !Equals(compositionOptions, BuildNpcRenderOptions()) ||
            !_npcHavokSelection.IsCurrent(request, service, npc.FormId, npc.IsCreature))
        {
            _npcHavokSelection.Discard(request);
            return;
        }

        var options = BuildNpcPreviewOptions();
        options = options with
        {
            HavokAnimationPath = request.Choice?.AnimationPath,
            HavokSkeletonPath = request.Choice?.SkeletonPath
        };
        var previousScene = _npcViewerScene;
        var loadCts = new CancellationTokenSource();
        _npcViewerLoadCts = loadCts;
        var cancellationToken = loadCts.Token;
        var generation = unchecked(++_npcViewerLoadGeneration);
        TaskCompletionSource<BethesdaSceneViewerRenderState>? nativeOutcome = null;
        BethesdaSceneViewerControl.SceneReplacement? replacement = null;
        BethesdaViewerScene? candidateScene = null;
        var publishedScene = false;

        NpcSceneViewer.EmptySceneMessage = Strings.Get("Viewer_LoadingModel");
        // The reload that adds the idle animation and the animation list runs over the actor already drawn: it leaves
        // the ring off, which turned on again over a finished actor (owner question, December 7).
        if (!prepareIdleCatalog)
        {
            NpcModelLoadingRing.IsActive = true;
            NpcModelLoadingRing.Visibility = Visibility.Visible;
        }

        try
        {
            // Actor tiles wait while the selected actor composes, and the tile in flight stops at its next check
            // (ActorTileScheduler), so the 3D view never queues behind thumbnails on the service's operation gate.
            BethesdaViewerScene? scene;
            using (HoldActorTiles())
            {
                scene = await _npcHavokSelection.PrepareAsync(request,
                    token => NpcBrowserWorkflowService.BuildViewerSceneAsync(service, npc, options, token,
                        includeModelFamilyAnimations: true),
                    cancellationToken);
            }

            if (!IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken))
            {
                return;
            }

            if (scene == null)
            {
                if (request.ChangesSelection)
                {
                    throw new NotSupportedException(Strings.Get("Viewer_HavokUnsupported"));
                }
                if (service.MorrowindRefusal(npc.FormId) is { } morrowindRefusal)
                {
                    // MW-ACTORS-VIEW: a Morrowind actor that cannot be drawn says why in one plain sentence.
                    _npcViewerScene = null;
                    NpcSceneViewer.ClearScene();
                    await SetNpcViewerFallbackStatusAsync(FormatMorrowindRefusal(morrowindRefusal));
                    return;
                }
                var label = npc.IsCreature ? "creature" : "NPC";
                _npcViewerScene = null;
                NpcSceneViewer.ClearScene();
                await SetNpcViewerFallbackStatusAsync($"No geometry for this {label}");
                return;
            }

            // Oblivion, Fallout 3 and New Vegas play the idle their standing pose comes from (ACTOR-PREVIEW-ANIM).
            // Bound before publication so the session starts it from the first upload. Only while the native
            // viewer is ready: the WebView compatibility fallback then serializes exactly the static scene it did
            // before. A scene published before readiness is remembered, and the promotion reloads it once.
            string? actorIdleStatus = null;
            // An explicit animation choice (request.ChangesSelection) keeps the foundation's replacement path.
            var idleApplies = !request.ChangesSelection &&
                BethesdaViewerActorIdleAnimation.AppliesTo(service.Game,
                    !npc.IsCreature && options.HeadOnly, options.BindPose, options.HasHavokSelection);
            _npcIdleDeferredScene = idleApplies && !_npcViewerNativeReady ? scene : null;
            _npcIdleDeferredActor = _npcIdleDeferredScene is null ? null : npc;
            if (idleApplies && _npcViewerNativeReady)
            {
                BethesdaViewerActorIdleReport idleReport;
                using (HoldActorTiles())
                {
                    idleReport = await Task.Run(() =>
                    {
                        var report = service.AttachAuthoredIdleAnimation(scene, cancellationToken);
                        // The original scene stays on screen while the replacement validates its rig and catalog.
                        // Publish the idle and its available choices together so the dropdown never collapses to Idle.
                        if (prepareIdleCatalog && service.DiscoverModelFamilyAnimations(scene, cancellationToken) is { } catalog)
                            scene.SetModelFamilyAnimations(catalog);
                        return report;
                    }, cancellationToken);
                }

                if (!IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken))
                {
                    return;
                }

                actorIdleStatus = FormatActorIdleStatus(idleReport);
                Logger.Instance.Info(
                    "NPC Browser actor idle formId=0x{0:X8} outcome={1} source={2} following={3} still={4}.",
                    npc.FormId, idleReport.Outcome, idleReport.SourcePath ?? "(none)",
                    idleReport.FollowingRigidPartCount, idleReport.StillRigidPartCount);
            }

            // MW-ACTORS-VIEW: a Morrowind actor shows, on the viewer's status line, the one plain line of what it
            // carries and the view does not draw (no idle plays for Morrowind, so the line is free).
            if (service.Game == Core.Games.BethesdaGame.Morrowind &&
                FormatMorrowindNotDrawn(service.MorrowindNotDrawn(npc.FormId)) is { } morrowindNotDrawn)
            {
                actorIdleStatus = morrowindNotDrawn;
            }

            if (!request.ChangesSelection && (!_npcViewerNativeReady || options.HasHavokSelection))
            {
                nativeOutcome = new TaskCompletionSource<BethesdaSceneViewerRenderState>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _npcViewerNativeOutcome = nativeOutcome;
                _npcViewerNativeOutcomeScene = scene;
                _npcViewerNativeOutcomeGeneration = generation;
            }

            // Retain live playback at publication, not at the beginning of a potentially slow source read.
            previousScene = _npcViewerScene;
            candidateScene = scene;
            _npcViewerScene = scene;
            // Only this interactive Actors view opts in. Capture/tiles and the separate speech viewer retain
            // the source-authored static pose. Keep the original request guards until the scene is actually ready.
            _npcStartAuthoredIdle = !options.HeadOnly && !options.BindPose && !options.HasHavokSelection &&
                !npc.IsCreature && service.Game == Core.Games.BethesdaGame.Skyrim
                ? () =>
                {
                    if (!_npcViewerDisposed && ReferenceEquals(scene, _npcViewerScene) &&
                        IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken))
                    {
                        NpcSceneViewer.TryStartAuthoredActorPlayback(scene);
                    }
                }
                : null;
            // Analysis rebuilds the TabView item collection after startup auto-selection. A
            // delayed SelectionChanged from that rebuild can leave the presenter's cached active
            // flag stale even though Actors is visibly selected. Reassert ownership at the scene
            // publication boundary so the first SwapChainPanel frame never requires a tab toggle.
            UpdatePresentationActivity();
            if (request.ChangesSelection)
            {
                var candidateSession = new BethesdaViewerRenderSession12();
                try
                {
                    replacement = NpcSceneViewer.BeginSceneReplacement(scene, candidateSession);
                }
                catch
                {
                    candidateSession.Dispose();
                    throw;
                }
            }
            else
            {
                NpcSceneViewer.SetScene(scene);
            }
            publishedScene = true;
            if (replacement is null)
            {
                NpcSceneViewer.FrameScene("npc-scene-publication");
            }
            NpcSceneViewer.InvalidateViewport();
            if (actorIdleStatus is not null)
            {
                NpcSceneViewer.SetAnimationStatus(scene, actorIdleStatus);
            }

            // Let CompositionTarget produce one real native frame before deciding whether a
            // compatibility process is needed. The fallback serializes this exact assembled scene;
            // it never recomposes the actor.
            if (replacement is not null || nativeOutcome is not null)
            {
                if (nativeOutcome is not null && NpcSceneViewer.RenderState == BethesdaSceneViewerRenderState.Faulted)
                {
                    nativeOutcome.TrySetResult(BethesdaSceneViewerRenderState.Faulted);
                }

                var nativeFailure = Strings.Get("Viewer_HavokNativeRequired");
                BethesdaSceneViewerRenderState nativeState;
                if (replacement is not null)
                {
                    var outcome = await replacement.Completion.WaitAsync(cancellationToken);
                    nativeState = outcome.Ready
                        ? BethesdaSceneViewerRenderState.Ready
                        : BethesdaSceneViewerRenderState.Faulted;
                    nativeFailure = outcome.Message ?? nativeFailure;
                }
                else
                {
                    ArgumentNullException.ThrowIfNull(nativeOutcome);
                    nativeState = await nativeOutcome.Task.WaitAsync(cancellationToken);
                }
                if (!IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken))
                {
                    return;
                }

                if (nativeState == BethesdaSceneViewerRenderState.Faulted &&
                    (options.HasHavokSelection || request.ChangesSelection))
                {
                    RestoreNpcAfterHavokFailure(previousScene, nativeFailure, restoreScene: replacement is null);
                    return;
                }

                if (nativeState == BethesdaSceneViewerRenderState.Ready &&
                    (replacement is null || replacement.TryCommit()) &&
                    _npcHavokSelection.TryCommit(request, scene, nativeReady: true))
                {
                    NpcNativeViewerWarning.IsOpen = false;
                    TryStartNpcAuthoredIdle();
                }

                if (nativeState == BethesdaSceneViewerRenderState.Faulted && !_npcViewerNativeReady)
                {
                    await InitializeWebViewAsync();
                    if (!IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken) ||
                        !ReferenceEquals(scene, _npcViewerScene))
                    {
                        return;
                    }

                    if (!_npcViewerNativeReady && _webViewInitialized)
                    {
                        try
                        {
                            await NpcModelViewer.ExecuteScriptAsync("setLocalizedStatus('Viewer_BuildingCompatibility')");
                            byte[] glbBytes;
                            using (HoldActorTiles())
                            {
                                glbBytes = await Task.Run(
                                    () => service.ExportViewerSceneToGlb(scene, forCompatibilityPreview: true),
                                    cancellationToken);
                            }
                            if (!IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken) ||
                                !ReferenceEquals(scene, _npcViewerScene) ||
                                _npcViewerNativeReady)
                            {
                                return;
                            }

                            var base64 = Convert.ToBase64String(glbBytes);
                            await NpcModelViewer.ExecuteScriptAsync($"loadModel('{base64}')");
                        }
                        catch (Exception ex) when (_npcViewerNativeReady)
                        {
                            // Promotion closes the compatibility host. A racing script completion must not
                            // clear the already-valid native scene through the outer failure path.
                            Logger.Instance.Warn(
                                "NPC Viewer: compatibility load ended during native promotion: {0}",
                                ex.Message);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer actor/options state owns the visible preview.
        }
        catch (Exception ex)
        {
            if (IsCurrentNpcViewerLoad(service, npc, options, generation, request, cancellationToken))
            {
                // A rejected explicit source selection must not clear the preceding valid scene or
                // substitute a static compatibility render for the requested animation.
                if (options.HasHavokSelection || request.ChangesSelection)
                {
                    RestoreNpcAfterHavokFailure(previousScene, ex.Message, restoreScene: replacement is null);
                }
                // Native readiness belongs to the host, not necessarily to this actor's composition.
                else if (!publishedScene || !_npcViewerNativeReady)
                {
                    _npcViewerScene = null;
                    NpcSceneViewer.ClearScene();
                    await SetNpcViewerFallbackStatusAsync($"Error: {ex.Message}");
                }
                else
                {
                    Logger.Instance.Warn("NPC Viewer: post-promotion UI update failed: {0}", ex.Message);
                }
            }
        }
        finally
        {
            try
            {
                if (replacement is not null)
                {
                    if (ReferenceEquals(_npcViewerScene, candidateScene))
                    {
                        _npcStartAuthoredIdle = null;
                    }
                    await replacement.RollbackAsync();
                    if (ReferenceEquals(_npcViewerScene, candidateScene) &&
                        ReferenceEquals(NpcSceneViewer.Scene, previousScene))
                    {
                        _npcViewerScene = previousScene;
                    }
                }
            }
            finally
            {
                _npcHavokSelection.Discard(request);
                if (ReferenceEquals(_npcViewerNativeOutcome, nativeOutcome))
                {
                    _npcViewerNativeOutcome = null;
                    _npcViewerNativeOutcomeScene = null;
                }

                if (ReferenceEquals(_npcViewerLoadCts, loadCts))
                {
                    _npcViewerLoadCts = null;
                    NpcModelLoadingRing.IsActive = false;
                    NpcModelLoadingRing.Visibility = Visibility.Collapsed;
                }

                loadCts.Dispose();
            }
        }
    }

    private async void NpcRenderOption_Changed(object sender, RoutedEventArgs e)
    {
        await ReloadNpcAfterRenderOptionChangeAsync();
    }

    private async void NpcPreviewPlayerLevelNumberBox_ValueChanged(
        NumberBox sender,
        NumberBoxValueChangedEventArgs args)
    {
        UpdateActorDetails();
        RefreshNpcInteractionState();
        if (!IsActorInventoryPreviewBlocked) await ReloadNpcAfterRenderOptionChangeAsync();
    }

    private async Task ReloadNpcAfterRenderOptionChangeAsync()
    {
        if (NpcListView.SelectedItem is not NpcListItem npc ||
            _npcBrowserService == null ||
            IsActorInventoryPreviewBlocked ||
            !IsActorInCurrentFamily(npc))
        {
            return;
        }

        var source = _npcBrowserService;
        // Debounce rapid toggling
        CancelNpcRenderOptionDebounce();
        var debounce = new CancellationTokenSource();
        _npcRenderOptionDebounce = debounce;
        var token = debounce.Token;
        RefreshNpcInteractionState();

        try
        {
            // Publish the latest-wins token before awaiting the active viewer load. A second option
            // event or actor selection can now cancel this operation while the drain is in flight.
            await CancelNpcViewerLoadAndDrainAsync();
            token.ThrowIfCancellationRequested();
            await Task.Delay(300, token);
            if (!token.IsCancellationRequested &&
                ReferenceEquals(source, _npcBrowserService) &&
                NpcListView.SelectedItem is NpcListItem selectedNpc &&
                selectedNpc.FormId == npc.FormId &&
                selectedNpc.IsCreature == npc.IsCreature)
            {
                var load = LoadNpcIntoViewerAsync(selectedNpc);
                _npcViewerLoadTask = load;
                RefreshNpcInteractionState();
                try
                {
                    await load;
                }
                finally
                {
                    if (ReferenceEquals(_npcViewerLoadTask, load))
                    {
                        RefreshNpcInteractionState();
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Expected on rapid toggling
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            ReportNpcViewerLoadFailure(source, npc, error);
        }
        finally
        {
            if (ReferenceEquals(_npcRenderOptionDebounce, debounce))
            {
                _npcRenderOptionDebounce = null;
            }

            debounce.Dispose();
            RefreshNpcInteractionState();
        }
    }

    #endregion

    #region Export & Render

    private async void NpcExportGlb_Click(object sender, RoutedEventArgs e)
    {
        var workflowStatus = CaptureStatus();
        var service = _npcBrowserService;
        if (NpcListView.SelectedItem is not NpcListItem npc ||
            service == null ||
            !IsActorInCurrentFamily(npc) ||
            !TryBeginNpcFileOperation())
        {
            return;
        }

        try
        {
            var options = BuildNpcRenderOptions();
            var picker = new FileSavePicker();
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.FileTypeChoices.Add("GLB File", [".glb"]);
            picker.SuggestedFileName = NpcBrowserController.BuildDefaultFileName(npc, ".glb");
            InitializeWithWindow.Initialize(picker, NpcGetWindowHandle());

            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            byte[]? glbBytes;
            using (HoldActorTiles())
            {
                glbBytes = await NpcBrowserWorkflowService.BuildGlbAsync(
                    service,
                    npc,
                    options);
            }

            if (glbBytes != null)
            {
                await File.WriteAllBytesAsync(file.Path, glbBytes);
                workflowStatus?.SetStatus($"Exported: {file.Name}");
            }
            else if (service.MorrowindRefusal(npc.FormId) is { } morrowindRefusal)
            {
                // MW-ACTORS-VIEW: a refused Morrowind actor's export says the preview's one sentence.
                workflowStatus?.SetStatus(FormatMorrowindRefusal(morrowindRefusal));
            }
            else
            {
                workflowStatus?.SetStatus($"No geometry for this {(npc.IsCreature ? "creature" : "NPC")}");
            }
        }
        catch (Exception ex)
        {
            workflowStatus?.SetStatus($"Export failed: {ex.Message}");
        }
        finally
        {
            EndNpcFileOperation();
        }
    }

    private async void NpcRenderPng_Click(object sender, RoutedEventArgs e)
    {
        var workflowStatus = CaptureStatus();
        var service = _npcBrowserService;
        if (NpcListView.SelectedItem is not NpcListItem npc ||
            npc.IsCreature ||
            service == null ||
            !IsActorInCurrentFamily(npc) ||
            !TryBeginNpcFileOperation())
        {
            return;
        }

        try
        {
            var options = BuildNpcRenderOptions();
            var spriteSize = GetSelectedSpriteSize();
            var camera = BuildCameraConfig();
            var picker = new FileSavePicker();
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.FileTypeChoices.Add("PNG Image", [".png"]);
            picker.SuggestedFileName = NpcBrowserController.BuildDefaultFileName(npc, ".png");
            InitializeWithWindow.Initialize(picker, NpcGetWindowHandle());

            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            int viewCount;
            using (HoldActorTiles())
            {
                viewCount = await NpcBrowserWorkflowService.RenderPngViewsAsync(
                    service,
                    npc.FormId,
                    file.Path,
                    options,
                    spriteSize,
                    camera);
            }

            workflowStatus?.SetStatus(NpcBrowserController.FormatRenderStatus(viewCount, file.Name));
        }
        catch (Exception ex)
        {
            workflowStatus?.SetStatus($"Render failed: {ex.Message}");
        }
        finally
        {
            EndNpcFileOperation();
        }
    }

    #endregion

    #region Batch Operations

    private async void NpcBatchExportGlb_Click(object sender, RoutedEventArgs e)
    {
        if (HasActorInventoryPreviewIntent)
        {
            RuntimeLocalization.SetText(NpcBatchStatusText, "ActorInventory_BatchUnavailable");
            return;
        }
        if (_npcBrowser.ActorKind != NpcActorKind.Npc)
        {
            NpcBatchStatusText.Text = "Batch operations are currently available for NPCs only.";
            return;
        }

        var outputDir = await PickOutputFolderAsync();
        if (outputDir == null ||
            _npcBrowserService == null ||
            _npcBrowser.ActorKind != NpcActorKind.Npc)
        {
            return;
        }

        var selectedIds = _npcBrowser.GetSelectedVisibleFormIds();
        await RunBatchOperationAsync("Exporting GLBs", async (progress, ct) =>
        {
            var options = BuildNpcRenderOptions();

            await _npcBrowserService.BatchExportGlbAsync(
                outputDir, options.HeadOnly, options.NoEquip, options.NoWeapon, progress, ct, selectedIds);
        });
    }

    private async void NpcBatchRenderPng_Click(object sender, RoutedEventArgs e)
    {
        if (HasActorInventoryPreviewIntent)
        {
            RuntimeLocalization.SetText(NpcBatchStatusText, "ActorInventory_BatchUnavailable");
            return;
        }
        if (_npcBrowser.ActorKind != NpcActorKind.Npc)
        {
            NpcBatchStatusText.Text = "Batch operations are currently available for NPCs only.";
            return;
        }

        var outputDir = await PickOutputFolderAsync();
        if (outputDir == null ||
            _npcBrowserService == null ||
            _npcBrowser.ActorKind != NpcActorKind.Npc)
        {
            return;
        }

        var selectedIds = _npcBrowser.GetSelectedVisibleFormIds();
        await RunBatchOperationAsync("Rendering PNGs", async (progress, ct) =>
        {
            var options = BuildNpcRenderOptions();
            var spriteSize = GetSelectedSpriteSize();
            var camera = BuildCameraConfig();

            await _npcBrowserService.BatchRenderPngAsync(
                outputDir,
                options.HeadOnly,
                options.NoEquip,
                options.NoWeapon,
                spriteSize,
                camera,
                progress,
                ct,
                selectedIds);
        });
    }

    private async Task RunBatchOperationAsync(
        string operationName,
        Func<IProgress<(int Done, int Total, string Name)>, CancellationToken, Task> work)
    {
        if (_npcViewerDisposed || _npcBatchCts is not null ||
            _npcFileOperationInProgress ||
            _npcRenderOptionDebounce is not null ||
            _npcViewerLoadTask is { IsCompleted: false })
        {
            return;
        }

        var batchCts = new CancellationTokenSource();
        if (!_npcOperations.TryEnter())
        {
            batchCts.Dispose();
            return;
        }
        _npcBatchCts = batchCts;

        var progress = new Progress<(int Done, int Total, string Name)>(p =>
        {
            if (_npcViewerDisposed) return;
            NpcBatchProgressBar.Maximum = p.Total;
            NpcBatchProgressBar.Value = p.Done;
            NpcBatchStatusText.Text = NpcBrowserController.FormatBatchProgress(
                operationName,
                p.Done,
                p.Total,
                p.Name);
        });

        try
        {
            RefreshNpcInteractionState();
            NpcBatchProgressBar.Visibility = Visibility.Visible;
            NpcBatchProgressBar.Value = 0;
            NpcBatchStatusText.Text = $"{operationName}...";
            // A batch composes through the same operation gate as the tiles, so tiles pause for its whole run.
            using (HoldActorTiles())
            {
                await work(progress, batchCts.Token);
            }

            NpcBatchStatusText.Text = NpcBrowserController.FormatBatchCompleted(operationName);
        }
        catch (OperationCanceledException)
        {
            NpcBatchStatusText.Text = NpcBrowserController.FormatBatchCancelled(operationName);
        }
        catch (Exception ex)
        {
            NpcBatchStatusText.Text = NpcBrowserController.FormatBatchFailed(operationName, ex);
        }
        finally
        {
            if (ReferenceEquals(_npcBatchCts, batchCts))
            {
                _npcBatchCts = null;
            }

            batchCts.Dispose();
            _npcOperations.Exit();
            NpcBatchProgressBar.Visibility = Visibility.Collapsed;
            RefreshNpcInteractionState();
        }
    }

    private void SetNpcBatchButtonsEnabled(bool enabled)
    {
        var npcBatchAvailable = enabled &&
                                _npcBrowserService is not null &&
                                !HasActorInventoryPreviewIntent &&
                                _npcBrowser.ActorKind == NpcActorKind.Npc;
        NpcBatchExportGlbButton.IsEnabled = npcBatchAvailable;
        NpcBatchRenderPngButton.IsEnabled = npcBatchAvailable;
    }

    #endregion

    #region Selection

    private void NpcSelectAll_Click(object sender, RoutedEventArgs e)
    {
        SetAllNpcSelected(true);
    }

    private void NpcDeselectAll_Click(object sender, RoutedEventArgs e)
    {
        SetAllNpcSelected(false);
    }

    private void NpcItemCheckBox_Click(object sender, RoutedEventArgs e)
    {
        UpdateNpcSelectionCountText();
    }

    private void SetAllNpcSelected(bool selected)
    {
        if (_npcBrowser.ActorKind != NpcActorKind.Npc ||
            _npcBatchCts is not null ||
            _npcFileOperationInProgress ||
            _npcBrowser.FilteredList.Count == 0)
        {
            return;
        }

        _npcBrowser.SetAllVisibleSelected(selected);
        UpdateNpcSelectionCountText();
    }

    private void UpdateNpcSelectionCountText()
    {
        if (_npcBrowser.FilteredList.Count == 0 && _npcBrowser.FullList.Count == 0)
        {
            return;
        }

        NpcCountText.Text = _npcBrowser.BuildSelectionCountText();
    }

    #endregion

    #region Actor Thumbnails

    /// <summary>
    ///     The thumbnail view's controller (plan slice A3), made on first use because it binds the window's live display
    ///     language; null before the window exists and once the tab's viewer resources are disposed.
    /// </summary>
    private ActorThumbnailGalleryController? ActorGallery
    {
        get
        {
            if (_actorGallery is null && !_npcViewerDisposed && MainWindow.Instance is { } window)
            {
                _actorGallery = new ActorThumbnailGalleryController(
                    ActorThumbnailGallery,
                    NpcListView,
                    NpcThumbnailsToggle,
                    window.DisplayLanguage,
                    new ActorRaceNames(() => _session.EffectiveRecords),
                    _presentationActive && ReferenceEquals(SubTabView.SelectedItem, NpcBrowserTab),
                    actor => NpcListView.SelectedItem = actor,
                    UpdateNpcSelectionCountText);
            }

            return _actorGallery;
        }
    }

    private void NpcThumbnailsToggle_Click(object sender, RoutedEventArgs e)
    {
        ActorGallery?.SetWantsThumbnails(
            NpcThumbnailsToggle.IsChecked == true,
            NpcListView.SelectedItem as NpcListItem);
    }

    /// <summary>
    ///     Holds actor tiles back while a foreground composition (the selected actor, an export, a batch) runs; null when
    ///     no thumbnail view exists, which a using statement accepts.
    /// </summary>
    private IDisposable? HoldActorTiles()
    {
        return _actorGallery?.HoldForForeground();
    }

    /// <summary>
    ///     States what the new actor service was built from: the dump and its companion master, the selected load order,
    ///     or the single plugin, plus the archive plans the service opened. The identity keys the session cache (null
    ///     refuses thumbnails); the record files are the disk cache's, hashed in full in the background (plan slice A4).
    /// </summary>
    private (ActorThumbnailSourceIdentity? Identity, ActorRecordSources Records) CreateActorThumbnailSource(bool isDmp,
        string? dumpMaster,
        Core.Semantic.LoadOrder.LoadOrderSelectionView? selectedView, BsaDiscoveryResult bsaPaths)
    {
        ActorThumbnailSourceKind kind;
        string?[] sources;
        if (isDmp)
        {
            kind = ActorThumbnailSourceKind.MemoryDump;
            sources = [_session.FilePath, dumpMaster];
        }
        else if (selectedView is not null)
        {
            kind = ActorThumbnailSourceKind.LoadOrder;
            sources = [.. selectedView.Order.Entries.Select(static entry => entry.Path)];
        }
        else
        {
            kind = ActorThumbnailSourceKind.Plugin;
            sources = [_session.FilePath];
        }

        var identity = ActorThumbnailSourceIdentity.TryCreate(
            kind,
            sources,
            bsaPaths.MeshPlan ?? AssetSourcePlan.FromPaths(bsaPaths.MeshesBsaPaths),
            bsaPaths.TexturePlan ?? AssetSourcePlan.FromPaths(bsaPaths.TexturesBsaPaths));
        return (identity, ActorRecordSources.Capture(kind, sources));
    }

    /// <summary>Retires the thumbnail view after the tab released its actor service; awaited by tab teardown.</summary>
    private async Task DisposeActorGalleryAsync()
    {
        if (_actorGallery is { } gallery)
        {
            await gallery.DisposeAsync();
        }
    }

    private static void ReportRetainedActorService(Exception failure)
    {
        Logger.Instance.Error(
            "[ActorGallery] the actor service is retained because a user of it failed to drain: {0}",
            failure.Message);
    }

    #endregion

    #region BSA Configuration

    private async void NpcBrowserConfigureBsa_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, NpcGetWindowHandle());

        var folder = await picker.PickSingleFolderAsync();
        if (folder == null)
        {
            return;
        }

        NpcBsaPathTextBox.Text = folder.Path;
    }

    private void NpcBsaPathTextBox_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            NpcBsaLoadButton_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private async void NpcBsaLoadButton_Click(object sender, RoutedEventArgs e)
    {
        var bsaDir = NpcBsaPathTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(bsaDir) || !Directory.Exists(bsaDir))
        {
            NpcBrowserStatusText.Text = "Directory does not exist.";
            return;
        }

        var esmPath = _session.FilePath;
        if (esmPath == null)
        {
            return;
        }

        var pseudoEsmPath = Path.Combine(bsaDir, Path.GetFileName(esmPath));
        var bsaPaths = BsaDiscovery.Discover(pseudoEsmPath);

        if (!bsaPaths.HasMeshes)
        {
            NpcBrowserStatusText.Text = "No meshes archive found in selected directory.";
            return;
        }

        _session.NpcBsaDirectory = bsaDir;
        NpcBsaPathPanel.Visibility = Visibility.Collapsed;
        _session.NpcBrowserPopulated = false;
        await _tasks.RunExclusiveAsync("populate-npcs", PopulateNpcBrowserAsync);
    }

    #endregion

    #region Helpers

    private void NpcElevationSlider_ValueChanged(object sender,
        Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (NpcElevationLabel != null)
        {
            NpcElevationLabel.Text = $"{(int)e.NewValue}";
        }
    }

    private int GetSelectedSpriteSize()
    {
        return NpcBrowserController.ClampSpriteSize(NpcSizeNumberBox.Value);
    }

    private NpcRenderOptions BuildNpcRenderOptions()
    {
        var options = NpcBrowserController.BuildRenderOptions(
            NpcFullBodyCheckBox.IsChecked == true,
            NpcArmorCheckBox.IsChecked == true,
            NpcWeaponCheckBox.IsChecked == true,
            NpcIdlePoseCheckBox.IsChecked == true,
            NpcPreviewPlayerLevelNumberBox.Value);
        return options with { Generation = _actorGeneratedInspection?.Generation };
    }

    private CameraConfig BuildCameraConfig()
    {
        var perspective = "front";
        if (NpcPerspectiveComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            perspective = tag;
        }

        return NpcBrowserController.BuildCameraConfig(perspective, NpcElevationSlider.Value);
    }

    private static async Task<string?> PickOutputFolderAsync()
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, NpcGetWindowHandle());

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    private static nint NpcGetWindowHandle()
    {
        return WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow);
    }

    private bool IsCurrentNpcViewerLoad(
        NpcBrowserService service,
        NpcListItem npc,
        NpcRenderOptions options,
        int generation,
        NpcHavokPreviewSelection.Request request,
        CancellationToken cancellationToken)
    {
        return !cancellationToken.IsCancellationRequested &&
               !IsActorInventoryPreviewBlocked &&
               generation == _npcViewerLoadGeneration &&
               ReferenceEquals(service, _npcBrowserService) &&
               NpcListView.SelectedItem is NpcListItem selected &&
               selected.FormId == npc.FormId &&
               selected.IsCreature == npc.IsCreature &&
               _npcHavokSelection.IsCurrent(request, service, selected.FormId, selected.IsCreature) &&
               Equals(options with { HavokAnimationPath = null, HavokSkeletonPath = null }, BuildNpcRenderOptions());
    }

    private async Task SetNpcViewerFallbackStatusAsync(string message)
    {
        NpcSceneViewer.EmptySceneMessage = message;
        if (_npcViewerNativeReady || !_webViewInitialized) return;

        try
        {
            await NpcModelViewer.ExecuteScriptAsync($"setStatus('{EscapeJsString(message)}')");
        }
        catch
        {
            NpcBrowserStatusText.Text = message;
        }
    }

    private async void NpcCaptureNativePng_Click(object sender, RoutedEventArgs e)
    {
        var workflowStatus = CaptureStatus();
        var npc = NpcListView.SelectedItem as NpcListItem;
        if (_npcViewerScene is null ||
            NpcSceneViewer.RenderState != BethesdaSceneViewerRenderState.Ready ||
            npc is null ||
            !IsActorInCurrentFamily(npc) ||
            !TryBeginNpcFileOperation())
        {
            return;
        }

        try
        {
            var outputPath = EnvironmentVariables.Get(EnvironmentVariables.Viewer.NativeCaptureOutput);
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                var picker = new FileSavePicker();
                picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
                picker.FileTypeChoices.Add("PNG Image", [".png"]);
                picker.SuggestedFileName = Path.ChangeExtension(
                    NpcBrowserController.BuildDefaultFileName(npc, ".png"),
                    ".native.png");
                InitializeWithWindow.Initialize(picker, NpcGetWindowHandle());

                var file = await picker.PickSaveFileAsync();
                if (file == null) return;
                outputPath = file.Path;
            }
            else
            {
                outputPath = Path.GetFullPath(outputPath);
                var outputDirectory = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(outputDirectory))
                {
                    Directory.CreateDirectory(outputDirectory);
                }
            }

            var pngBytes = await NpcSceneViewer.CapturePngAsync();
            await File.WriteAllBytesAsync(outputPath, pngBytes);
            workflowStatus?.SetStatus($"Captured native viewport: {Path.GetFileName(outputPath)}");
        }
        catch (Exception ex)
        {
            workflowStatus?.SetStatus($"Native capture failed: {ex.Message}");
        }
        finally
        {
            EndNpcFileOperation();
        }
    }

    /// <summary>Clears pending automatic playback, cancels the preceding actor load and waits for that captured operation.</summary>
    /// <returns>A task completing after the preceding load retires; its expected cancellation is absorbed.</returns>
    /// <remarks>Snapshots the old task before awaiting cancellation so a newly registered load cannot wait for itself.</remarks>
    private async Task CancelNpcViewerLoadAndDrainAsync()
    {
        _npcStartAuthoredIdle = null;
        // Snapshot the previous operation before the first await. The selection/options handler
        // stores the newly returned task as soon as CancelAsync yields; reading the field afterward
        // would make this operation await itself forever.
        var load = _npcViewerLoadTask;
        var cancellation = _npcViewerLoadCts;
        if (cancellation is not null && !cancellation.IsCancellationRequested)
        {
            await cancellation.CancelAsync();
        }

        if (load is null || load.IsCompleted) return;

        try
        {
            await load;
        }
        catch (OperationCanceledException)
        {
            // Expected when selection, options, or source supersedes the load.
        }
    }

    private void CancelNpcRenderOptionDebounce()
    {
        var debounce = _npcRenderOptionDebounce;
        _npcRenderOptionDebounce = null;
        if (debounce is null) return;

        if (!debounce.IsCancellationRequested)
        {
            debounce.Cancel();
        }

        debounce.Dispose();
    }

    /// <summary>Resolves the Core status sentences of an actor idle binding; null when nothing applies.</summary>
    private static string? FormatActorIdleStatus(BethesdaViewerActorIdleReport report)
    {
        var lines = BethesdaViewerActorIdleAnimation.DescribeForViewer(report);
        return lines.Length == 0
            ? null
            : string.Join(" ", lines.Select(static line => Strings.GetFormat(line.ResourceKey, line.Arguments)));
    }

    /// <summary>
    ///     MW-ACTORS-VIEW: the one plain line of what a Morrowind actor carries and the view does not draw, and of the
    ///     parts it could not draw, one phrase per kind (<see cref="MorrowindNotDrawnLine" />); null when nothing is
    ///     left out.
    /// </summary>
    private static string? FormatMorrowindNotDrawn(IReadOnlyList<MorrowindNotDrawnGroup> groups)
    {
        return groups.Count == 0
            ? null
            : Strings.GetFormat("NpcBrowser_MorrowindNotDrawn", string.Join("; ", groups.Select(static group =>
                Strings.GetFormat(MorrowindNotDrawnLine.ResourceKey(group.Kind), group.NamesText))));
    }

    /// <summary>MW-ACTORS-VIEW: why a Morrowind actor is not drawn, in one plain sentence.</summary>
    private static string FormatMorrowindRefusal(MorrowindActorRefusalReport refusal)
    {
        return Strings.GetFormat(MorrowindNotDrawnLine.RefusalResourceKey(refusal.Kind), refusal.Subject ?? "");
    }

    /// <summary>Consumes a publication's automatic-play request once, after its current native scene is ready.</summary>
    /// <remarks>Clearing before invocation prevents readiness refreshes or reentrant notifications from restarting a paused actor.</remarks>
    private void TryStartNpcAuthoredIdle()
    {
        if (NpcSceneViewer.RenderState != BethesdaSceneViewerRenderState.Ready)
        {
            return;
        }

        var start = _npcStartAuthoredIdle;
        _npcStartAuthoredIdle = null;
        start?.Invoke();
    }

    /// <summary>Consumes current native readiness, starts the pending authored idle once and updates preview ownership.</summary>
    /// <param name="sender">The subscribed native scene viewer.</param>
    /// <param name="e">Observable native state; Ready is gated on a successful first Present.</param>
    /// <remarks>Faults retire the pending automatic-play request. Later readiness refreshes do not restart paused playback.</remarks>
    private void NpcSceneViewer_RenderStateChanged(
        object? sender,
        BethesdaSceneViewerRenderStateChangedEventArgs e)
    {
        if (_npcViewerDisposed) return;
        if (e.State == BethesdaSceneViewerRenderState.Ready)
        {
            TryStartNpcAuthoredIdle();
        }
        else if (e.State == BethesdaSceneViewerRenderState.Faulted)
        {
            _npcStartAuthoredIdle = null;
        }

        CompleteNpcViewerNativeOutcome(e.State);
        RefreshNpcInteractionState();

        if (e.State == BethesdaSceneViewerRenderState.Faulted)
        {
            if (_npcViewerScene?.AnimationClips.Any(static clip => clip.HavokAnimation is not null) == true)
            {
                NpcNativeViewerWarning.Message = Strings.GetFormat("Viewer_HavokFailed", e.Message);
            }
            else
            {
                NpcNativeViewerWarning.Message = _npcViewerNativeReady
                    ? $"The native renderer could not display this assembled actor. {e.Message}"
                    : $"Opening the compatibility preview. {e.Message}";
            }
            NpcNativeViewerWarning.IsOpen = true;
            return;
        }

        if (e.State != BethesdaSceneViewerRenderState.Ready || _npcViewerNativeReady) return;

        _npcViewerNativeReady = true;
        NpcNativeViewerWarning.IsOpen = false;
        NpcModelViewer.Visibility = Visibility.Collapsed;
        CloseNpcViewerCompatibilityHost();
        if (_npcViewerScene is not null)
        {
            NpcSceneViewer.SetScene(_npcViewerScene);
            NpcSceneViewer.FrameScene("npc-native-ready-promotion");
            NpcSceneViewer.InvalidateViewport();
        }

        // ACTOR-PREVIEW-ANIM: the actor published before readiness got no idle; reload it once (this promotion runs
        // once per tab, and the reload runs with the viewer ready, so it never defers again).
        var deferredScene = _npcIdleDeferredScene;
        var deferredActor = _npcIdleDeferredActor;
        _npcIdleDeferredScene = null;
        _npcIdleDeferredActor = null;
        if (deferredScene is not null && deferredActor is not null &&
            ReferenceEquals(deferredScene, _npcViewerScene) && _npcBrowserService is { } deferredService)
        {
            _ = ReloadNpcForDeferredIdleAsync(deferredService, deferredActor, deferredScene, _npcViewerLoadTask);
        }
    }

    /// <summary>
    ///     Reloads the actor whose scene was published before the native viewer was ready, so its authored idle is
    ///     attached before publication. Waits for the load that published it to finish, then runs the same load a
    ///     selection runs only while that actor, its scene and the source are still current and nothing newer started.
    /// </summary>
    private async Task ReloadNpcForDeferredIdleAsync(NpcBrowserService service, NpcListItem actor,
        BethesdaViewerScene publishedScene, Task? publishingLoad)
    {
        try
        {
            if (publishingLoad is { IsCompleted: false })
            {
                await publishingLoad;
            }
        }
        catch (Exception exception)
        {
            // The publishing load reports its own failures; a superseded or failed load is never reloaded.
            Logger.Instance.Info("NPC Viewer: no deferred actor idle reload: {0}", exception.Message);
            return;
        }

        if (_npcViewerDisposed ||
            !ReferenceEquals(_npcViewerLoadTask, publishingLoad) ||
            !ReferenceEquals(_npcViewerScene, publishedScene) ||
            !ReferenceEquals(_npcBrowserService, service) ||
            _npcRenderOptionDebounce is not null ||
            _npcBatchCts is not null ||
            _npcFileOperationInProgress ||
            !IsCurrentNpcSelection(actor))
        {
            return;
        }

        var load = LoadNpcIntoViewerAsync(actor, null, prepareIdleCatalog: true);
        _npcViewerLoadTask = load;
        RefreshNpcInteractionState();
        try
        {
            await load;
        }
        catch (Exception exception)
        {
            Logger.Instance.Warn("NPC Viewer: the deferred actor idle reload ended: {0}", exception.Message);
        }
        finally
        {
            if (ReferenceEquals(_npcViewerLoadTask, load))
            {
                RefreshNpcInteractionState();
            }
        }
    }

    private void CompleteNpcViewerNativeOutcome(BethesdaSceneViewerRenderState state)
    {
        if (state is not (BethesdaSceneViewerRenderState.Ready or BethesdaSceneViewerRenderState.Faulted) ||
            _npcViewerNativeOutcome is not { } outcome ||
            _npcViewerNativeOutcomeGeneration != _npcViewerLoadGeneration ||
            !ReferenceEquals(_npcViewerNativeOutcomeScene, _npcViewerScene))
        {
            return;
        }

        outcome.TrySetResult(state);
    }

    private void CloseNpcViewerCompatibilityHost()
    {
        if (!_webViewInitialized) return;

        try
        {
            // Close releases the Chromium process, decoded GLB, and WebView compositor resources;
            // merely hiding the compatibility control would keep all of them resident.
            NpcModelViewer.Close();
        }
        catch (Exception ex)
        {
            Logger.Instance.Warn("NPC Viewer: compatibility WebView close failed: {0}", ex.Message);
        }
        finally
        {
            _webViewInitialized = false;
            NpcModelViewer.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Retires the actor's native viewer after producers drain, retaining failed native cleanup for explicit retry.</summary>
    private void DisposeNpcViewerResources()
    {
        if (_npcNativeResourcesRetired) return;
        _npcViewerDisposed = true;
        DisposeClassicActorMeshViewer();
        _npcStartAuthoredIdle = null;
        if (!_npcNativeDisposalStarted)
        {
            unchecked { _npcViewerLoadGeneration++; }
            NpcSceneViewer.RenderStateChanged -= NpcSceneViewer_RenderStateChanged;
            NpcSceneViewer.HavokAnimationRequested -= NpcSceneViewer_HavokAnimationRequested;
            ClearNpcHavokSelection();
            NpcSceneViewer.ClearScene();
            _npcNativeDisposalStarted = true;
        }
        NpcSceneViewer.Dispose();
        if (!NpcSceneViewer.NativeResourcesRetired)
            throw new InvalidOperationException("The actor viewer still owns native render resources.");
        if (_webViewInitialized)
        {
            // Final retirement must retain and report a failed close, rather than the presentation path's warning.
            NpcModelViewer.Close();
            _webViewInitialized = false;
        }
        NpcModelViewer.Visibility = Visibility.Collapsed;
        _npcViewerScene = null;
        _npcNativeResourcesRetired = true;
    }

    /// <summary>Releases the exact actor service only after its native viewer, gallery and lent scene users have retired.</summary>
    private async Task RetireNpcServiceAsync()
    {
        if (!_npcNativeResourcesRetired)
            throw new InvalidOperationException("Actor native retirement is incomplete; its service remains retained.");
        // Capture the stable drain before withdrawing publication: a subscriber failure must not lose its owner.
        _npcAssetSourceRetirement ??= _assetActorSource?.RetireAsync() ?? Task.CompletedTask;
        _ = RetireAssetActorSource();
        await DisposeActorGalleryAsync();
        await _npcAssetSourceRetirement;
        await _npcAnimationReads.RetireAsync();
        _npcBrowserService?.Dispose();
        _npcBrowserService = null;
    }

    private async Task<T> ReadNpcAnimationAsync<T>(BethesdaViewerScene scene, CancellationToken token,
        Func<NpcBrowserService, T> read)
    {
        token.ThrowIfCancellationRequested();
        var users = _npcAnimationReads;
        if (_npcViewerDisposed || _npcBrowserService is not { } service || !ReferenceEquals(scene, _npcViewerScene) ||
            !users.TryEnter())
            throw new OperationCanceledException(token);
        try
        {
            return await Task.Run(() => read(service), token).ConfigureAwait(false);
        }
        finally
        {
            users.Exit();
        }
    }

    private Task<NifModelFamilyAnimationCatalog?> DiscoverNpcModelFamilyAnimationsAsync(BethesdaViewerScene scene,
        CancellationToken token)
    {
        return ReadNpcAnimationAsync(scene, token, service => service.DiscoverModelFamilyAnimations(scene, token));
    }

    /// <summary>Binds only the live actor's selection. The service owns its source through the background read.</summary>
    private Task<BethesdaViewerKfBindingResult> LoadNpcModelFamilyAnimationAsync(BethesdaViewerScene scene,
        NifModelFamilyAnimationAsset asset, CancellationToken token)
    {
        return ReadNpcAnimationAsync(scene, token, service => service.LoadModelFamilyAnimation(scene, asset, token));
    }

    private void ResetNpcBrowser()
    {
        ReleaseClassicActorSource();
        ClearNpcHavokSelection();
        CancelActorDetails();
        _actorInspector = null;
        _actorDisplayedInspection = null;
        _actorDisplayedInspector = null;
        ClearActorInventoryGeneration();
        _npcBatchCts?.Cancel();
        _npcBatchCts?.Dispose();
        _npcBatchCts = null;

        _npcRenderOptionDebounce?.Cancel();
        _npcRenderOptionDebounce?.Dispose();
        _npcRenderOptionDebounce = null;

        unchecked
        {
            _npcViewerLoadGeneration++;
        }

        _npcViewerLoadCts?.Cancel();
        _npcViewerLoadCts = null;
        _npcViewerScene = null;
        // Reset suppresses synthetic list-selection events, so restore the empty prompt here.
        NpcSceneViewer.EmptySceneMessage = Strings.Get("Viewer_SelectNpc");
        NpcSceneViewer.ClearScene();

        var service = _npcBrowserService;
        _npcBrowserService = null;
        // The Assets pane's scene builds through the lent source return before the service is released (plan slice A9).
        var assetRetirement = RetireAssetActorSource();
        // The actor-tile loader drains before its service is released, as the 3D load does; its tile route waits for the
        // Assets pane's tiles.
        var tileRetirement = _actorGallery?.Detach();
        var animationReads = _npcAnimationReads.RetireAsync();
        _npcAnimationReads = new UserDrain();
        _ = DeferredDisposal.DisposeAfter(service, ReportRetainedActorService, _npcViewerLoadTask, tileRetirement,
            assetRetirement, animationReads);

        _npcBrowser.Reset();
        ApplyNpcSelectionState(NpcSelectionState.Empty);
        ApplyNpcActorKind(NpcActorKind.Npc);

        if (_webViewInitialized)
        {
            _ = NpcModelViewer.ExecuteScriptAsync("clearModel()");
        }

        NpcBrowserPlaceholder.Visibility = Visibility.Visible;
        NpcBrowserContent.Visibility = Visibility.Collapsed;
        NpcBrowserProgressBar.Visibility = Visibility.Collapsed;
        NpcBsaPathPanel.Visibility = Visibility.Collapsed;
        // SetRaw retires a sentence bound by key (ShowActorsWithoutRecords, Status_ParsingEsmRecords), which a plain
        // Text assignment left bound: a language change would have brought the old sentence back.
        RuntimeLocalization.SetRaw(NpcBrowserStatusText, TextBlock.TextProperty,
            "Open a plugin or memory dump to browse NPCs.");
        NpcNativeViewerWarning.IsOpen = false;
        NpcBatchProgressBar.Visibility = Visibility.Collapsed;
        NpcBatchStatusText.Text = "";
    }

    /// <summary>
    ///     Says why the Actors tab lists nothing for an Explore source without a record file, in place of the ESM
    ///     prompt the tab keeps from its reset: the 1998 Redguard demo's folder is named (RedguardDemoFolder; the demo
    ///     is not read as a game, since its text database is ENGDEMO.RTX and the install markers name ENGLISH.RTX),
    ///     and any other source gets the plain sentence. Look 88 of November 24 showed "Run analysis on an ESM to
    ///     browse NPCs" for the demo. The sentence is bound by key, and the next source's reset retires it
    ///     (ResetNpcBrowser).
    /// </summary>
    /// <param name="redguardDemo">Whether the source is the Redguard demo's game folder.</param>
    internal void ShowActorsWithoutRecords(bool redguardDemo)
    {
        RuntimeLocalization.SetText(NpcBrowserStatusText,
            redguardDemo ? "NpcBrowser_RedguardDemo" : "NpcBrowser_NoRecordSource");
    }

    private static string EscapeJsString(string s)
    {
        return s.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\n", "\\n").Replace("\r", "");
    }

    #endregion
}
