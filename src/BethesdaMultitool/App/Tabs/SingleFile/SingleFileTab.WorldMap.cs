using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.UI.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool;

/// <summary>
///     World Map tab: initialization, data loading, and object inspection.
/// </summary>
public sealed partial class SingleFileTab
{
    private CellRecord? _selectedWorldCell;
    private PlacedReference? _selectedWorldObject;
    private bool _suppressReferenceStateSelectionChanged;

    // Only an explicit preview borrows missing LAND from the retail build.
    private bool _useMasterTerrainPreview;

    private bool _worldProgressActive;

    private bool CanReportWorldProgress(bool is3D) =>
        _retirement?.IsStopping != true && _worldProgressActive && _session.WorldMapPopulated &&
        WorldViewerHost.Visibility == Visibility.Visible && !_transferringWorldFocus &&
        (WorldViewModeComboBox.SelectedIndex == 1) == is3D;

    private void ReportWorldProgress(MapLoadProgress progress, bool is3D)
    {
        if (!CanReportWorldProgress(is3D) || progress.ToStatus() is not { } status) return;

        // A queued status can outlive a view swap, world selection, map reset or source replacement.
        var generation = Volatile.Read(ref _worldMapLoadGeneration);
        var scene = WorldView3DControl.Profiler_SceneLoadStamps.Generation;
        CaptureStatus()?.WithAuthority(() =>
            generation == Volatile.Read(ref _worldMapLoadGeneration) && CanReportWorldProgress(is3D) &&
            (!is3D || scene == WorldView3DControl.Profiler_SceneLoadStamps.Generation))
            .SetStatusResource(status.Key, status.Arguments);
    }

    private void RefreshWorldProgress()
    {
        _statusOwner?.RefreshValidity();
        if (CanReportWorldProgress(is3D: true)) WorldView3DControl.RefreshLoadProgress();
        else if (CanReportWorldProgress(is3D: false)) WorldMapControl.RefreshLoadProgress();
    }

    private async Task PopulateWorldMapAsync(CancellationToken cancellationToken)
    {
        // The populate is single-flight (RunExclusiveAsync "populate-worldmap" returns the
        // in-flight task to a second caller), so a reset + re-fire that lands MID-populate — a
        // Load Order change or the master-terrain toggle, both of which bump
        // _worldMapLoadGeneration via ResetWorldMap — schedules nothing new, while the in-flight
        // pass discards its now-stale result. Historically that left the map stuck on the
        // placeholder until the user switched sub-tabs. So the exclusive task loops: whenever a
        // pass ends STALE (generation moved on, map still unpopulated, session still has data),
        // run another pass for the newest generation instead of returning.
        while (await PopulateWorldMapPassAsync(cancellationToken)
               && !_session.WorldMapPopulated
               && (_session.HasEsmRecords || _session.IsSaveFile))
        {
            // The whole retry condition lives in the loop test; each pass is the body.
        }
    }

    /// <summary>
    ///     One populate attempt. Returns true only when the attempt was discarded as STALE (a
    ///     generation bump invalidated it mid-run) — the caller then retries; every terminal
    ///     outcome (populated, no data, save with no terrain source) returns false.
    /// </summary>
    private async Task<bool> PopulateWorldMapPassAsync(CancellationToken cancellationToken)
    {
        var loadGeneration = Volatile.Read(ref _worldMapLoadGeneration);
        if (_session.WorldMapPopulated)
        {
            return false;
        }

        // Cancellation while WAITING throws before the gate is acquired (outside the try), so the
        // finally's Release stays balanced.
        await _worldMapLoadGate.WaitAsync(cancellationToken);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsCurrentWorldMapLoad(loadGeneration) || _session.WorldMapPopulated)
            {
                return IsStaleDiscard(loadGeneration);
            }

            // Show progress
            WorldMapProgressBar.Visibility = Visibility.Visible;
            WorldMapProgressBar.IsIndeterminate = true;
            WorldMapStatusText.Text = _session.IsEsmFile
                ? Strings.Status_LoadingWorldData
                : Strings.Status_ParsingWorldData;

            // Save file path: build world data from supplementary ESM or save positions
            if (_session.IsSaveFile)
            {
                var worldData = await BuildSaveWorldDataAsync();
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsCurrentWorldMapLoad(loadGeneration))
                {
                    return IsStaleDiscard(loadGeneration);
                }

                if (worldData == null)
                {
                    WorldMapStatusText.Text = "No world data available. Use Load Order to load an ESM for terrain.";
                    return false;
                }

                worldData.AssetRecords = WorldAssetRecordCatalog.Unavailable("SaveOverlay");
                worldData.AdditionalDataPaths = CollectLoadOrderPaths();
                ApplyWorldMapData(worldData);
                return false;
            }

            // Ensure semantic parse is complete
            if (_session.SemanticResult == null)
            {
                WorldMapProgressBar.IsIndeterminate = false;
                await EnsureSemanticParseAsync();
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsCurrentWorldMapLoad(loadGeneration))
                {
                    return IsStaleDiscard(loadGeneration);
                }
            }

            var selectedView = await GetSelectedLoadOrderViewAsync();
            cancellationToken.ThrowIfCancellationRequested();
            var tes3Selection = _session.LoadOrder.Tes3View;
            var semantic = selectedView?.Records ?? tes3Selection?.Records ?? _session.SemanticResult;
            if (semantic == null)
            {
                RuntimeLocalization.SetText(WorldMapStatusText, "Status_NoWorldData");
                return false;
            }

            // Snapshot UI-thread-owned state before going off-thread: LoadOrder.Entries is a
            // UI-mutated ObservableCollection, so the allocation-heavy merge below must work from a
            // snapshot — it used to run right here on the UI thread and hard-froze the map populate
            // for seconds with a DLC-sized load order.
            var loadOrderEntries = _session.LoadOrder.Entries.ToList();
            // Full path, not just the name: the mapper reads this file's MAST list to place its
            // masters on the slots its own raw FormIDs already name (Tes4LoadOrderFormIdMapper).
            var primaryFilePath = _session.IsEsmFile ? _session.FilePath : null;
            var primaryMasters = _session.AnalysisResult?.MountedPluginMasters;
            var isEsmFile = _session.IsEsmFile;
            var isSaveFile = _session.IsSaveFile;
            var filePath = _session.FilePath;
            var useMasterTerrain = _useMasterTerrainPreview;
            var primaryScan = _session.AnalysisResult?.EsmRecords;

            RuntimeLocalization.SetText(WorldMapStatusText, "Status_BuildingWorldIndex");

            // Merge the load order + build world data on a background thread.
            var esmWorldData = await Task.Run(() =>
            {
                var actorSelection = selectedView;
                if (actorSelection is null && isEsmFile && loadOrderEntries.Count == 0 &&
                    primaryScan is not null &&
                    semantic.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
                {
                    var order = PrimaryPluginOrder.Create(filePath!, [], PluginLoadOrder.ReadMasters);
                    actorSelection = LoadOrderSelectionView.FromParsedSources(order,
                        [(order.Entries[0], semantic, primaryScan)]);
                }
                var records = actorSelection?.Records ?? semantic;

                var loadOrderRecords = selectedView == null && tes3Selection == null
                    ? LoadOrder.BuildMergedRecordsFrom(loadOrderEntries, primaryFilePath, primaryMasters) : null;
                if (loadOrderRecords is not null)
                {
                    if (!isEsmFile && !isSaveFile)
                    {
                        records = records.CreateDumpWorldPreview(loadOrderRecords, useMasterTerrain);
                    }
                    else
                    {
                        records = isEsmFile ? records.MergeWith(loadOrderRecords) : loadOrderRecords.MergeWith(records);
                        records.RelinkWorldspaceCells().ResolvePlacedModels();
                        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(records, isEsmFile ? null : loadOrderRecords);
                    }
                }

                var world = WorldMapOverlayBuilder.BuildFromRecords(records, filePath);
                world.AssetRecords = actorSelection is not null
                    ? WorldAssetRecordCatalog.Selected(actorSelection)
                    : WorldAssetRecordCatalog.Unavailable(isEsmFile ? "StoredRecords" : isSaveFile ? "SaveOverlay" :
                        useMasterTerrain ? "CapturedWithMasterPreview" : "Captured");
                if (actorSelection is not null)
                    world.ActorCatalog = new WorldActorCatalog(NpcAppearanceResolver.Build(
                        actorSelection.Order, actorSelection.Index, cancellationToken), actorSelection, cancellationToken);
                else if (isEsmFile && loadOrderEntries.Count == 0 && primaryScan is not null)
                    world.ActorCatalog = StandaloneFalloutWorldActors.TryCreate(filePath!, primaryScan, cancellationToken);
                return world;
            });
            await Task.Run(WorldLoadMemory.ReleaseLeftovers);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsCurrentWorldMapLoad(loadGeneration))
            {
                return IsStaleDiscard(loadGeneration);
            }

            esmWorldData.AdditionalDataPaths = CollectLoadOrderPaths();
            ApplyWorldMapData(esmWorldData);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (IsCurrentWorldMapLoad(loadGeneration))
            {
                BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                    "World map population failed: {0}", ex);
                WorldMapStatusText.Text = $"World map failed: {ex.GetType().Name}: {ex.Message}";
            }

            return false;
        }
        finally
        {
            if (IsCurrentWorldMapLoad(loadGeneration))
            {
                WorldMapProgressBar.Visibility = Visibility.Collapsed;
            }

            _worldMapLoadGate.Release();
        }
    }

    private bool IsCurrentWorldMapLoad(int loadGeneration) =>
        Volatile.Read(ref _worldMapLoadGeneration) == loadGeneration &&
        (_session.HasEsmRecords || _session.IsSaveFile);

    /// <summary>
    ///     True when a populate pass died specifically because the load generation moved on while
    ///     the map is still unpopulated — the one outcome <see cref="PopulateWorldMapAsync" />
    ///     retries. A teardown (no records, no save) with an unchanged generation is terminal.
    /// </summary>
    private bool IsStaleDiscard(int loadGeneration) =>
        Volatile.Read(ref _worldMapLoadGeneration) != loadGeneration && !_session.WorldMapPopulated;

    private void ApplyWorldMapData(WorldViewData worldData)
    {
        // A reload can race a pending top-down request from the old scene. Unwire first, then
        // rewire after the 3D scene has accepted the same WorldViewData instance.
        WorldMapControl.TopDownProvider = null;
        _session.WorldViewData = worldData;

        // Memory dumps get the renamed-asset fuzzy mesh fallback + loose-file overrides in the 3D
        // viewer; ESM/ESP/save views stay exact-only. Set before LoadData so the mesh pipeline opens
        // its archive set with the right resolution mode.
        worldData.IsMemoryDump = !_session.IsEsmFile && !_session.IsSaveFile;

        // A persisted rename map (the user-triggered conversion-parity resolution pass) is picked
        // up automatically; building one is the explicit "Resolve renamed assets" action.
        if (worldData.IsMemoryDump && _session.FilePath is { } dumpPath)
        {
            worldData.MeshPathRenames ??=
                MeshRenameMapService.TryLoad(MeshRenameMapService.SidecarPathFor(dumpPath));
        }

        WorldMapControl.LoadData(worldData, _layoutSource);
        WorldView3DControl.LoadData(worldData);
        WorldPerformance.SetWorld(worldData);
        if (WorldPanelRail.SettingsToggle.IsEnabled == false)
            _worldPanelRail?.Reveal(WorldPanelSection.Settings);

        // Let the 2D map borrow the 3D control's D3D12 stack for the top-down "Rendered
        // models" overlay. Set after 3D LoadData so its reference pipeline is up.
        WorldMapControl.TopDownProvider = WorldView3DControl;
        _session.WorldMapPopulated = true;
        ShowWorldInspectionContext();

        WorldMapPlaceholder.Visibility = Visibility.Collapsed;
        WorldViewerHost.Visibility = Visibility.Visible;
        WorldViewModeComboBox.IsEnabled = true;
        RefreshWorldProgress();
        WorldPanelRail.SettingsToggle.IsEnabled = WorldPanelRail.InspectionToggle.IsEnabled = WorldPanelRail.ExportToggle.IsEnabled = true;

        // World data is the single largest CPU-cache load; give trimmable caches a chance to
        // shed older session weight right away instead of waiting for the timer tick.
        MemoryBudgetCoordinator.Instance.CheckNow("world-load");
    }

    /// <summary>
    ///     Snapshots the file paths of every loaded entry in the active Load Order so the 3D
    ///     viewer can discover BSAs in their parent Data folders. Especially load-bearing for
    ///     DMP loads, which carry no adjacent BSAs of their own; without Load Order entries the
    ///     3D viewer would have nowhere to source ground textures and would render all-white.
    /// </summary>
    private IReadOnlyList<string> CollectLoadOrderPaths()
    {
        if (_session.LoadOrder.Entries.Count == 0) return Array.Empty<string>();
        var paths = new List<string>(_session.LoadOrder.Entries.Count);
        foreach (var entry in _session.LoadOrder.Entries)
        {
            if (!string.IsNullOrEmpty(entry.FilePath)) paths.Add(entry.FilePath);
        }

        return paths;
    }

    /// <summary>
    ///     Builds WorldViewData for a save file. Uses supplementary ESM for terrain if available,
    ///     then overlays changed form positions from the save.
    /// </summary>
    private async Task<WorldViewData?> BuildSaveWorldDataAsync()
    {
        var save = _session.SaveData;
        if (save == null) return null;

        var suppRecords = _session.LoadOrder.GetTerrainRecords();
        var resolver = _session.EffectiveResolver ?? FormIdResolver.Empty;
        var supplementaryEsmPath = _session.LoadOrder.GetTerrainFilePath();

        WorldMapStatusText.Text = "Building world map from save data...";

        return await Task.Run(() =>
            WorldMapOverlayBuilder.BuildFromSave(save, suppRecords, resolver, supplementaryEsmPath));
    }

    private void World_InspectionContextChanged(object? sender, EventArgs e)
    {
        var is3D = WorldViewModeComboBox.SelectedIndex == 1;
        if (!_session.WorldMapPopulated || _transferringWorldFocus ||
            !ReferenceEquals(sender, is3D ? (object)WorldView3DControl : WorldMapControl)) return;
        var index = is3D ? WorldView3DControl.InspectionWorldspaceIndex : WorldMapControl.InspectionWorldspaceIndex;
        var worlds = _session.WorldViewData?.Worldspaces;
        if (_selectedWorldObject is not null && _selectedWorldCell is { IsInterior: false } owner &&
            worlds is not null && index >= 0 && index < worlds.Count && worlds[index].FormId == owner.WorldspaceFormId)
            WorldMap_InspectCell(sender, owner);
        else
            ShowWorldInspectionContext();
    }

    private void WorldMap_EscapeInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        var closed = WorldViewModeComboBox.SelectedIndex == 1
            ? WorldView3DControl.DismissPicker(focus: true) : WorldMapControl.DismissPicker(focus: true);
        if (closed)
        {
            args.Handled = true;
            return;
        }
        if (_selectedWorldObject is null || TextEntryFocusGuard.IsTextEntryFocused(XamlRoot) ||
            WorldViewModeComboBox.IsDropDownOpen) return;
        InspectWorldParent();
        args.Handled = true;
    }

    private void InspectionBack_Click(object sender, RoutedEventArgs e) => InspectWorldParent();

    private void InspectWorldParent()
    {
        var source = WorldViewModeComboBox.SelectedIndex == 1 ? (object)WorldView3DControl : WorldMapControl;
        if (ReferenceEquals(source, WorldView3DControl)) WorldView3DControl.SelectObject(null);
        else WorldMapControl.SelectObject(null);
        if (_selectedWorldObject is not null && _selectedWorldCell is { } owner)
            WorldMap_InspectCell(source, owner);
        else
            ShowWorldInspectionContext(showWorldspace: true);
    }

    private void ShowWorldInspectionContext(bool showWorldspace = false)
    {
        if (_session.WorldViewData is not { } data) return;
        var is3D = WorldViewModeComboBox.SelectedIndex == 1;
        var index = is3D ? WorldView3DControl.InspectionWorldspaceIndex : WorldMapControl.InspectionWorldspaceIndex;
        var openInterior = is3D ? WorldView3DControl.InspectionInterior : WorldMapControl.InspectionInterior;
        if (!showWorldspace && openInterior is { } interior)
        {
            WorldMap_InspectCell(is3D ? (object)WorldView3DControl : WorldMapControl, interior);
            return;
        }
        var ws = index >= 0 && index < data.Worldspaces.Count
            ? data.Worldspaces[index] : null;
        _selectedWorldObject = null;
        _selectedWorldCell = null;
        InspectionBackButton.Visibility = Visibility.Collapsed;
        ViewCellInDetailButton.Visibility = ViewBaseInBrowserButton.Visibility = ReferenceStatePanel.Visibility = Visibility.Collapsed;
        ViewPlaceIn3DButton.Visibility = Visibility.Collapsed;
        WorldObjectTitle.Text = ws?.FullName ?? ws?.EditorId ?? "Unlinked exterior cells";
        var cells = ws?.Cells ?? data.UnlinkedExteriorCells;
        List<EsmPropertyEntry> properties = [];
        if (ws is not null)
            properties.Add(new() { Name = "Worldspace", Value = $"{ws.EditorId} (0x{ws.FormId:X8})" });
        properties.Add(new() { Name = "Cells", Value = cells.Count.ToString("N0") });
        properties.Add(new() { Name = "Placed objects", Value = cells.Sum(cell => (long)cell.PlacedObjects.Count).ToString("N0") });
        BuildWorldPropertyPanel(properties);
        _worldExportPane?.SelectionChanged();
    }

    private bool _transferringWorldFocus;

    private void WorldMap_InspectCell(object? sender, CellRecord cell)
    {
        // Inspecting shows the Inspection section, unless an export's Live preview runs: the pane then stays on Export.
        _worldPanelRail?.RevealInspection(_worldExportPane?.PreviewActive == true);
        InspectionBackButton.Visibility = cell.IsInterior ? Visibility.Collapsed : Visibility.Visible;
        _selectedWorldCell = cell;
        _selectedWorldObject = null;
        _worldExportPane?.SelectionChanged();
        ViewBaseInBrowserButton.Visibility = Visibility.Collapsed;
        ViewCellInDetailButton.Visibility = Visibility.Visible;
        ViewPlaceIn3DButton.Visibility = Visibility.Collapsed;
        ReferenceStatePanel.Visibility = Visibility.Collapsed;

        // Mirror the guard in WorldMap_InspectObject: a cell inspected from the 3D viewer must
        // not clear the hidden 2D map's selection (the 3D viewer owns its own highlight).
        if (!ReferenceEquals(sender, WorldView3DControl))
        {
            WorldMapControl?.SelectObject(null);
        }

        var name = cell.EditorId ?? cell.FullName ?? $"0x{cell.FormId:X8}";
        WorldObjectTitle.Text = cell.GridX.HasValue && cell.GridY.HasValue
            ? $"Cell [{cell.GridX.Value}, {cell.GridY.Value}]: {name}"
            : $"Cell: {name}";

        var worldResolver = _session.WorldViewData?.Resolver ?? _session.Resolver;
        BuildWorldPropertyPanel(
            WorldMapCellPropertyBuilder.BuildCellProperties(cell, _session.WorldViewData, worldResolver));
    }

    private void ViewCellInDetail_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWorldCell is not { } cell) return;
        if (WorldViewModeComboBox.SelectedIndex == 1) WorldView3DControl.NavigateToCell(cell);
        else WorldMapControl.NavigateToCell(cell);
    }

    private void ViewBaseInBrowser_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWorldObject?.BaseFormId is > 0)
        {
            NavigateToFormId(_selectedWorldObject.BaseFormId);
        }
    }

    private (float X, float Y)? FindMorrowindPlaceTarget(PlacedReference place)
    {
        if (_session.WorldViewData is not { Game: BethesdaGame.Morrowind } data ||
            !Tes3LocationMarkers.IsPlace(place, data.Game)) return null;

        var exterior = data.Worldspaces.Find(world => world.FormId == WorldspaceRecord.Tes3SyntheticExteriorFormId);
        return exterior is null ? null : Tes3LocationMarkers.FindViewTarget(place, exterior.Cells);
    }

    private void ViewPlaceIn3D_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedWorldObject is not { } place || FindMorrowindPlaceTarget(place) is not { } target) return;
        if (WorldViewModeComboBox.SelectedIndex != 1) PushUnifiedNav();
        PublishAsNavigation(() => ShowMorrowindPlaceIn3D(place, target));
    }

    private void ShowMorrowindPlaceIn3D(PlacedReference place, (float X, float Y) target)
    {
        WorldViewModeComboBox.SelectedIndex = 1;
        if (WorldView3DControl.TryFrameMorrowindPlace(target.X, target.Y))
            WorldMap_InspectObject(WorldView3DControl, place);
    }

    private void RestoreMorrowindPlaceLocation(MorrowindPlaceNavLocation location)
    {
        if (location.MapFocus.Selected is not { } place || FindMorrowindPlaceTarget(place) is not { } target) return;
        TrySelectSubTab(AnalysisSubTab.World);
        if (location.Show3D)
        {
            WorldMapControl.ApplyViewFocus(location.MapFocus);
            ShowMorrowindPlaceIn3D(place, target);
        }
        else
        {
            WorldViewModeComboBox.SelectedIndex = 0;
            WorldMapControl.ApplyViewFocus(location.MapFocus);
            WorldMap_InspectObject(WorldMapControl, place);
        }
    }

    private void WorldMap_InspectObject(object? sender, PlacedReference obj)
    {
        // Inspecting shows the Inspection section, unless an export's Live preview runs: the pane then stays on Export.
        _worldPanelRail?.RevealInspection(_worldExportPane?.PreviewActive == true);
        InspectionBackButton.Visibility = Visibility.Visible;
        _selectedWorldObject = obj;
        _selectedWorldCell = _session.WorldViewData?.PlacedRefs.TryGetCell(obj.FormId, out var ownerCell) == true
            ? ownerCell
            : null;
        _worldExportPane?.SelectionChanged();

        // Named TES3 places have an exterior destination in place of a base record.
        var place = Tes3LocationMarkers.IsPlace(obj, _session.WorldViewData?.Game ?? BethesdaGame.Unknown);
        ViewBaseInBrowserButton.Visibility = place ? Visibility.Collapsed : Visibility.Visible;
        ViewCellInDetailButton.Visibility = Visibility.Collapsed;
        ViewPlaceIn3DButton.Visibility = place && FindMorrowindPlaceTarget(obj).HasValue
            ? Visibility.Visible : Visibility.Collapsed;
        var navigable = obj.BaseFormId > 0 && IsFormIdNavigable(obj.BaseFormId);
        ViewBaseInBrowserButton.IsEnabled = navigable;
        ToolTipService.SetToolTip(ViewBaseInBrowserButton, navigable
            ? "View the base record in Records"
            : "Base record not available in Records (record type not reconstructed)");

        // A pick in the 3D viewer must NOT drive the 2D map's selection — the 3D viewer owns its
        // own highlight, and the picked object may belong to a different worldspace than the 2D map is
        // showing (the leak this guards against). Only sync the 2D-map selection when the inspect came
        // from the 2D map or a 2D-map navigation (sender == null), not from WorldView3DControl.
        if (!ReferenceEquals(sender, WorldView3DControl))
        {
            WorldMapControl?.SelectObject(obj);
        }

        var worldResolver = _session.WorldViewData?.Resolver ?? _session.Resolver;
        WorldObjectTitle.Text = PlacedObjectCategoryResolver.GetObjectInspectionTitle(
            obj, _session.WorldViewData, worldResolver);
        UpdateReferenceStateInspection(obj);

        WorldPropertyPanel.Children.Clear();
        var properties = PlacedObjectCategoryResolver.BuildObjectProperties(obj, _session.WorldViewData, worldResolver);

        // When the viewer rendered this ref from a fuzzy-substituted mesh (a renamed prototype path,
        // memory-dump browsing only), surface the path it actually used right after the "Model" row.
        // The requested path is computed the same way BuildObjectProperties does (the ref's own
        // enriched ModelPath, else the base record's ModelPathIndex entry).
        var requestedModel = obj.ModelPath;
        if (string.IsNullOrEmpty(requestedModel) &&
            _session.WorldViewData?.ModelPathIndex.TryGetValue(obj.BaseFormId, out var mp) == true)
        {
            requestedModel = mp;
        }

        if (!string.IsNullOrEmpty(requestedModel) &&
            WorldView3DControl.TryResolveFallbackMeshPath(requestedModel) is { } fallbackMesh)
        {
            var fallbackEntry = new EsmPropertyEntry
                { Name = "Fallback Mesh", Value = fallbackMesh, Category = "Identity" };
            var modelIndex = properties.FindIndex(p => p.Name == "Model" && p.Category == "Identity");
            if (modelIndex >= 0)
            {
                properties.Insert(modelIndex + 1, fallbackEntry);
            }
            else
            {
                properties.Add(fallbackEntry);
            }
        }

        BuildWorldPropertyPanel(properties);
    }

    /// <summary>
    ///     Shows the per-instance 3D visibility preview for any selected placed reference. The
    ///     authored label is resolved from both the placement flag and its XESP parent chain.
    /// </summary>
    private void UpdateReferenceStateInspection(PlacedReference obj)
    {
        var hasReferencePreview = WorldView3DControl.CanPreviewReferenceVisibility(obj);
        ReferenceStatePanel.Visibility = hasReferencePreview ? Visibility.Visible : Visibility.Collapsed;
        if (!hasReferencePreview) return;

        var enabledOverride = WorldView3DControl.GetReferenceEnabledOverride(obj.FormId);
        _suppressReferenceStateSelectionChanged = true;
        ReferenceStateComboBox.SelectedIndex = (int)enabledOverride;
        _suppressReferenceStateSelectionChanged = false;
        UpdateReferenceStateHint(obj, enabledOverride);
    }

    private void ReferenceStateComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressReferenceStateSelectionChanged || _selectedWorldObject is not { } obj) return;
        if (ReferenceStateComboBox.SelectedIndex is < 0 or > 2) return;

        var enabledOverride = (ReferenceEnabledOverride)ReferenceStateComboBox.SelectedIndex;
        WorldView3DControl.SetReferenceEnabledOverride(obj.FormId, enabledOverride);
        UpdateReferenceStateHint(obj, enabledOverride);
    }

    private void WorldView3D_ReferenceEnabledOverridesReset(object? sender, EventArgs e)
    {
        if (_selectedWorldObject is { } obj) UpdateReferenceStateInspection(obj);
    }

    /// <summary>
    ///     DMP-only "Master ESM terrain" toggle. Terrain source is decided at world-data BUILD time
    ///     (the merge + enrichment in <see cref="PopulateWorldMapAsync" />), and every per-cell
    ///     render cache keys off CellRecord references — so flipping it rebuilds the whole
    ///     WorldViewData through the same reset path a Load Order change uses, keeping the 2D map
    ///     and the 3D view on one consistent data set.
    /// </summary>
    private void WorldView3D_MasterTerrainPreviewToggled(object? sender, bool useMasterTerrain)
    {
        if (_useMasterTerrainPreview == useMasterTerrain) return;
        _useMasterTerrainPreview = useMasterTerrain;
        // Both panels carry a checkbox for this one tab-owned state (the 3D panel's and the 2D
        // panel's — the default view mode is 2D, so the toggle must be reachable there too). Keep
        // the other one in step: writing the same value to the source checkbox is a no-op, and the
        // other's Checked/Unchecked re-enters this handler only to hit the equality early-out.
        WorldMapControl.SettingsPanel.MasterTerrainCheckBox.IsChecked = useMasterTerrain;
        WorldView3DControl.SettingsPanel.MasterTerrainCheckBox.IsChecked = useMasterTerrain;
        // If another reset+re-fire (e.g. a Load Order change) already has a populate in flight,
        // the single-flight runner schedules nothing new here — PopulateWorldMapAsync's
        // stale-retry loop is what guarantees the newest generation still gets built.
        if (_session.IsEsmFile || _session.IsSaveFile) return;

        _session.WorldMapPopulated = false;
        _session.WorldViewData = null;
        ResetWorldMap();

        var selected = SubTabView.SelectedItem;
        if (selected != null)
        {
            SubTabView_SelectionChanged(this, new SelectionChangedEventArgs([], [selected]));
        }
    }

    private void UpdateReferenceStateHint(PlacedReference obj, ReferenceEnabledOverride enabledOverride)
    {
        var placementAuthored = WorldView3DControl.IsReferenceAuthoredEnabled(obj) ? "Shown" : "Hidden";
        var lightAuthored = WorldView3DControl.IsReferenceBaseLightAuthoredEnabled(obj) switch
        {
            true => "; base LIGH emission: On",
            false => "; base LIGH emission: Off By Default",
            null => string.Empty
        };
        ReferenceStateHint.Text = enabledOverride switch
        {
            ReferenceEnabledOverride.Authored =>
                $"Authored placement state: {placementAuthored} (REFR/XESP){lightAuthored}. Quest/script runtime changes are not simulated.",
            ReferenceEnabledOverride.On =>
                $"Preview forces Form ID 0x{obj.FormId:X8} Shown at the authored-state gate; independent layer, category, lighting, and water filters still apply.",
            _ =>
                $"Preview hides Form ID 0x{obj.FormId:X8} from supported 3D output (mesh, light, and embedded water as applicable), picks, collision preview, and walk collision; the parsed record is unchanged."
        };
    }

    private void BuildWorldPropertyPanel(List<EsmPropertyEntry> properties)
    {
        WorldPropertyPanel.Children.Clear();

        // Use a single Grid matching Records layout (shared column widths)
        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // icon/spacer
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // name
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // value

        var currentRow = 0;
        var propertyRowIndex = 0;
        string? lastCategory = null;

        var foregroundBrush = (Microsoft.UI.Xaml.Media.SolidColorBrush)
            Application.Current.Resources["TextFillColorPrimaryBrush"];
        var altRowBrush = CreateAlternatingRowBrush();

        foreach (var prop in properties)
        {
            // Category header
            if (prop.Category != null && prop.Category != lastCategory)
            {
                lastCategory = prop.Category;
                propertyRowIndex = 0;
                AddCategoryHeader(mainGrid, prop.Category, currentRow, 3, foregroundBrush);
                currentRow++;
            }

            if (prop.IsExpandable && prop.SubItems?.Count > 0)
            {
                currentRow = AddExpandablePropertyRow(
                    mainGrid, prop, currentRow, ref propertyRowIndex, altRowBrush);
            }
            else
            {
                AddNormalPropertyRow(mainGrid, prop, currentRow, ref propertyRowIndex, altRowBrush);
                currentRow++;
            }
        }

        WorldPropertyPanel.Children.Add(mainGrid);
    }

    private int AddExpandablePropertyRow(
        Grid mainGrid, EsmPropertyEntry prop, int currentRow,
        ref int propertyRowIndex, Microsoft.UI.Xaml.Media.SolidColorBrush altRowBrush)
    {
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddAlternatingRowBackground(mainGrid, currentRow, 3, propertyRowIndex, altRowBrush);

        var expandIcon = new TextBlock
        {
            Text = "\u25B6",
            FontSize = 10,
            Width = 18,
            Padding = new Thickness(4, 3, 0, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["AppSecondaryTextStyle"]
        };
        Grid.SetRow(expandIcon, currentRow);
        Grid.SetColumn(expandIcon, 0);
        mainGrid.Children.Add(expandIcon);

        var nameButton = new HyperlinkButton
        {
            Content = prop.Name,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Padding = new Thickness(2, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 0,
            MinHeight = 0,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameButton, $"{prop.Name}: {prop.Value}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(nameButton, $"Maps.Inspection.Expand.{prop.Name}");
        Grid.SetRow(nameButton, currentRow);
        Grid.SetColumn(nameButton, 1);
        mainGrid.Children.Add(nameButton);

        var countText = new TextBlock
        {
            Text = prop.Value,
            FontSize = 12,
            Padding = new Thickness(0, 3, 4, 2),
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            Style = (Style)Application.Current.Resources["AppSecondaryTextStyle"]
        };
        Grid.SetRow(countText, currentRow);
        Grid.SetColumn(countText, 2);
        mainGrid.Children.Add(countText);

        currentRow++;

        // Sub-items grid (collapsible)
        var subItemsGrid = BuildSubItemsGrid(prop.SubItems!);

        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(subItemsGrid, currentRow);
        Grid.SetColumnSpan(subItemsGrid, 3);
        mainGrid.Children.Add(subItemsGrid);

        // Toggle expand/collapse on header click
        var capturedIcon = expandIcon;
        var capturedSubItems = subItemsGrid;
        nameButton.Click += (_, _) => ToggleExpandSection(capturedIcon, capturedSubItems);
        expandIcon.Tapped += (_, _) => ToggleExpandSection(capturedIcon, capturedSubItems);
        countText.Tapped += (_, _) => ToggleExpandSection(capturedIcon, capturedSubItems);

        currentRow++;
        propertyRowIndex++;
        return currentRow;
    }

    private Grid BuildSubItemsGrid(List<EsmPropertyEntry> subItems)
    {
        var subItemsGrid = new Grid { Visibility = Visibility.Collapsed };
        // Col 0: editor ID / name (clickable for in-map nav)
        // Col 1: full base name (in-game FULL), auto-sized
        // Col 2: FormID / value (link to Records when navigable)
        // Col 3: optional contextual link (door destination, etc.)
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        subItemsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var subRow = 0;
        foreach (var sub in subItems)
        {
            subItemsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Sub-item name / editor ID (clickable to navigate in map)
            var subName = new TextBlock
            {
                Text = sub.Col1 ?? sub.Name,
                FontSize = 11,
                Padding = new Thickness(22, 1, 12, 1),
                IsTextSelectionEnabled = true,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 200
            };

            Action? navigate = null;
            // Cell navigation links (linked cells, door destinations)
            if (sub.CellNavigationFormId is > 0)
            {
                var capturedFormId = sub.CellNavigationFormId.Value;
                navigate = () => NavigateToCellInWorldMap(capturedFormId);
            }
            // In-map navigation to a placed reference
            else
            {
                var placedRefFormId = sub.PlacedReferenceFormId ?? sub.Col3FormId;
                if (placedRefFormId is > 0 && _selectedWorldCell != null)
                {
                    var targetFormId = placedRefFormId.Value;
                    var placedObj = _selectedWorldCell.PlacedObjects
                        .FirstOrDefault(o => o.FormId == targetFormId);
                    if (placedObj != null)
                    {
                        var capturedObj = placedObj;
                        var capturedCell = _selectedWorldCell;
                        navigate = () =>
                        {
                            if (WorldViewModeComboBox.SelectedIndex == 1)
                            {
                                WorldView3DControl.NavigateToObject(capturedObj);
                                WorldMap_InspectObject(WorldView3DControl, capturedObj);
                            }
                            else
                            {
                                WorldMapControl?.NavigateToPlacement(capturedObj, capturedCell);
                                WorldMap_InspectObject(WorldMapControl, capturedObj);
                            }
                        };
                    }
                }
            }

            FrameworkElement nameElement = subName;
            if (navigate is not null)
            {
                var nameLink = new HyperlinkButton
                {
                    Content = subName,
                    Padding = subName.Padding,
                    MinWidth = 0,
                    MinHeight = 0,
                    MaxWidth = subName.MaxWidth,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    HorizontalContentAlignment = HorizontalAlignment.Left
                };
                subName.Padding = new Thickness(0);
                subName.IsTextSelectionEnabled = false;
                subName.IsHitTestVisible = false;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(nameLink, subName.Text);
                ToolTipService.SetToolTip(nameLink, subName.Text);
                nameLink.Click += (_, _) => navigate();
                nameElement = nameLink;
            }
            nameElement.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(nameElement, subRow);
            Grid.SetColumn(nameElement, 0);
            subItemsGrid.Children.Add(nameElement);

            // Optional full-name column (Col2)
            if (!string.IsNullOrEmpty(sub.Col2))
            {
                var fullName = new TextBlock
                {
                    Text = sub.Col2,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(0, 1, 12, 1),
                    IsTextSelectionEnabled = true,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Style = (Style)Application.Current.Resources["AppSecondaryTextStyle"]
                };
                Grid.SetRow(fullName, subRow);
                Grid.SetColumn(fullName, 1);
                subItemsGrid.Children.Add(fullName);
            }

            // Sub-item FormID column — prefer LinkedFormId (base record) for Records navigation,
            // falling back to Col3FormId for legacy callers.
            var subFormIdText = sub.Col3 ?? sub.Value;
            var subFormId = sub.LinkedFormId ?? sub.Col3FormId;
            if (subFormId is > 0 && IsFormIdNavigable(subFormId.Value))
            {
                var link = CreateFormIdLink(subFormIdText, subFormId.Value, 11, monospace: true);
                link.Margin = new Thickness(0, 0, 4, 0);
                link.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetRow(link, subRow);
                Grid.SetColumn(link, 2);
                subItemsGrid.Children.Add(link);
            }
            else
            {
                var subVal = new TextBlock
                {
                    Text = subFormIdText,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(0, 1, 4, 1),
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetRow(subVal, subRow);
                Grid.SetColumn(subVal, 2);
                subItemsGrid.Children.Add(subVal);
            }

            if (!string.IsNullOrEmpty(sub.Col4))
            {
                var col4Text = new TextBlock
                {
                    Text = sub.Col4,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(0, 1, 4, 1),
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.Wrap
                };

                FrameworkElement col4Element = col4Text;
                if (sub.Col4CellNavigationFormId is > 0)
                {
                    // A cell link takes focus and Tab like the cell link of AddNormalPropertyRow; its text is the
                    // button's content and inherits the app's link color.
                    col4Text.TextDecorations = TextDecorations.Underline;
                    col4Text.IsTextSelectionEnabled = false;
                    var col4Link = new HyperlinkButton
                    {
                        Content = col4Text,
                        Padding = new Thickness(0),
                        BorderThickness = new Thickness(0),
                        MinWidth = 0,
                        MinHeight = 0,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(col4Link, sub.Col4);
                    var capturedFormId = sub.Col4CellNavigationFormId.Value;
                    col4Link.Click += (_, _) => NavigateToCellInWorldMap(capturedFormId);
                    col4Element = col4Link;
                }

                Grid.SetRow(col4Element, subRow);
                Grid.SetColumn(col4Element, 3);
                subItemsGrid.Children.Add(col4Element);
            }

            subRow++;
        }

        return subItemsGrid;
    }

    private void AddNormalPropertyRow(
        Grid mainGrid, EsmPropertyEntry prop, int currentRow,
        ref int propertyRowIndex, Microsoft.UI.Xaml.Media.SolidColorBrush altRowBrush)
    {
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddAlternatingRowBackground(mainGrid, currentRow, 3, propertyRowIndex, altRowBrush);

        // Spacer for icon column alignment
        var spacer = new TextBlock { Width = 18, Padding = new Thickness(4, 3, 0, 2) };
        Grid.SetRow(spacer, currentRow);
        Grid.SetColumn(spacer, 0);
        mainGrid.Children.Add(spacer);

        var nameText = new TextBlock
        {
            Text = prop.Name,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Padding = new Thickness(0, 3, 16, 2),
            IsTextSelectionEnabled = true
        };
        Grid.SetRow(nameText, currentRow);
        Grid.SetColumn(nameText, 1);
        mainGrid.Children.Add(nameText);

        // Value column: cell navigation link, FormID link, or plain text
        if (prop.CellNavigationFormId is > 0)
        {
            var linkText = new TextBlock
            {
                Text = prop.Value,
                TextDecorations = TextDecorations.Underline,
                FontSize = 12
            };
            var cellLink = new HyperlinkButton
            {
                Content = linkText, MinHeight = 0, MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2, 0, 2, 0)
            };
            var capturedCellFormId = prop.CellNavigationFormId.Value;
            cellLink.Click += (_, _) => NavigateToCellInWorldMap(capturedCellFormId);
            cellLink.Margin = new Thickness(0, 2, 4, 2);
            Grid.SetRow(cellLink, currentRow);
            Grid.SetColumn(cellLink, 2);
            mainGrid.Children.Add(cellLink);
        }
        else if (prop.LinkedFormId is > 0 && IsFormIdNavigable(prop.LinkedFormId.Value))
        {
            var link = CreateFormIdLink(prop.Value, prop.LinkedFormId.Value, 12, monospace: true);
            link.Margin = new Thickness(0, 2, 4, 2);
            Grid.SetRow(link, currentRow);
            Grid.SetColumn(link, 2);
            mainGrid.Children.Add(link);
        }
        else
        {
            var valueText = new TextBlock
            {
                Text = prop.Value,
                FontSize = 12,
                Padding = new Thickness(0, 3, 4, 2),
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            };
            Grid.SetRow(valueText, currentRow);
            Grid.SetColumn(valueText, 2);
            mainGrid.Children.Add(valueText);
        }

        propertyRowIndex++;
    }

    private void NavigateToCellInWorldMap(uint cellFormId)
    {
        if (_session.WorldViewData?.CellByFormId.TryGetValue(cellFormId, out var cell) != true || cell == null)
        {
            return;
        }

        // Route the jump to whichever viewer is active. A door-destination link clicked while the
        // 3D view is showing must drive the 3D camera, not silently re-select the hidden 2D map
        // (WorldViewModeComboBox: 0 = 2D Map, 1 = 3D View).
        if (WorldViewModeComboBox.SelectedIndex == 1)
        {
            WorldView3DControl.NavigateToCell(cell);
            WorldView3DControl.SelectObject(null);
            WorldMap_InspectCell(WorldView3DControl, cell);
            return;
        }

        // For exterior cells, navigate to worldspace first
        if (cell.WorldspaceFormId is > 0)
        {
            var wsIdx = _session.WorldViewData.Worldspaces.FindIndex(ws => ws.FormId == cell.WorldspaceFormId.Value);
            if (wsIdx >= 0)
            {
                WorldMapControl.NavigateToWorldspaceAndCell(wsIdx, cell);
                WorldMap_InspectCell(WorldMapControl, cell);
                return;
            }
        }

        WorldMapControl.NavigateToCell(cell);
        WorldMap_InspectCell(WorldMapControl, cell);
    }

    private async void ViewWorldspace_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedBrowserNode?.DataObject is not WorldspaceRecord ws)
        {
            return;
        }

        await _tasks.RunExclusiveAsync("populate-worldmap", PopulateWorldMapAsync);
        if (_session.WorldViewData == null)
        {
            return;
        }

        var wsIdx = _session.WorldViewData.Worldspaces.FindIndex(w => w.FormId == ws.FormId);
        if (wsIdx < 0)
        {
            return;
        }

        PushUnifiedNav();
        PublishAsNavigation(() =>
        {
            TrySelectSubTab(AnalysisSubTab.World);
            if (WorldViewModeComboBox.SelectedIndex == 1)
            {
                WorldView3DControl.NavigateToWorldspace(wsIdx);
                WorldView3DControl.SelectObject(null);
            }
            else
            {
                WorldMapControl.NavigateToWorldspace(wsIdx);
                WorldMapControl.SelectObject(null);
            }
            ShowWorldInspectionContext(showWorldspace: true);
        });
    }

    private async void ViewInWorld_Click(object sender, RoutedEventArgs e)
    {
        if (OblivionPspRecordLinks.Of(_selectedBrowserNode?.DataObject) is { MapPlacement: { } pspPlacement })
        {
            RecordAssets?.OpenPspPlacement(pspPlacement);
            return;
        }

        if (_selectedBrowserNode?.DataObject == null || _placementIndex == null)
        {
            return;
        }

        var formId = WorldRecordId(_selectedBrowserNode);

        if (formId == 0 || !_placementIndex.TryGetValue(formId, out var placements) || placements.Count == 0)
        {
            return;
        }

        await _tasks.RunExclusiveAsync("populate-worldmap", PopulateWorldMapAsync);
        if (_session.WorldViewData == null)
        {
            return;
        }

        var index = _session.WorldViewData.PlacedRefs;
        var found = placements.FirstOrDefault(p => index.TryGetCell(p.Ref.FormId, out _));
        if (found is null || !index.TryGetEntry(found.Ref.FormId, out var placement)) return;
        PushUnifiedNav();
        PublishAsNavigation(() =>
        {
            TrySelectSubTab(AnalysisSubTab.World);
            if (WorldViewModeComboBox.SelectedIndex == 1)
            {
                WorldView3DControl.NavigateToObject(placement.Ref);
                WorldMap_InspectObject(WorldView3DControl, placement.Ref);
            }
            else
            {
                WorldMapControl.NavigateToPlacement(placement.Ref, placement.Cell);
                WorldMap_InspectObject(WorldMapControl, placement.Ref);
            }
        });
    }

    private void ResetWorldMap()
    {
        Interlocked.Increment(ref _worldMapLoadGeneration);
        _selectedWorldCell = null;
        _selectedWorldObject = null;
        _worldPanelRail?.Reveal(WorldPanelSection.Performance);
        ViewBaseInBrowserButton.Visibility = Visibility.Collapsed;
        ViewCellInDetailButton.Visibility = Visibility.Collapsed;
        ViewPlaceIn3DButton.Visibility = Visibility.Collapsed;
        WorldMapPlaceholder.Visibility = Visibility.Visible;
        WorldMapProgressBar.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(WorldMapStatusText, "Empty_RunAnalysisForWorldMap");
        WorldViewerHost.Visibility = Visibility.Collapsed;
        WorldViewModeComboBox.IsEnabled = false;
        WorldPanelRail.SettingsToggle.IsEnabled = WorldPanelRail.InspectionToggle.IsEnabled = WorldPanelRail.ExportToggle.IsEnabled = false;
        WorldMapControl.TopDownProvider = null;
        _statusOwner?.RefreshValidity();
        WorldMapControl?.Reset();
        WorldView3DControl?.ResetData();
        WorldPerformance.SetWorld(null);
    }

    private void WorldViewMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectedIndex 0 = 2D Map, 1 = 3D View. Swap Visibility instead of re-parenting so
        // neither view has to rebuild on toggle.
        //
        // The XAML loader fires SelectionChanged when SelectedIndex="0" is applied during
        // initial construction — BEFORE WorldMapControl and WorldView3DControl x:Name fields
        // are assigned (they appear later in the document). The null guards keep the first
        // synthetic fire harmless.
        if (WorldMapControl is null || WorldView3DControl is null) return;

        var show3D = WorldViewModeComboBox.SelectedIndex == 1;

        // Carry the outgoing view's location + selection into the incoming view so the user stays in the
        // same area (and keeps their selection) across the switch. Capture from the still-visible source
        // BEFORE toggling visibility. Only once the world data is loaded (the combo also fires this
        // handler during XAML init).
        if (_session.WorldMapPopulated)
        {
            _transferringWorldFocus = true;
            try
            {
                WorldMapControl.DismissPicker();
                WorldView3DControl.DismissPicker();
                if (show3D) WorldView3DControl.ApplyViewFocus(WorldMapControl.CaptureViewFocus());
                else WorldMapControl.ApplyViewFocus(WorldView3DControl.CaptureViewFocus());
            }
            finally { _transferringWorldFocus = false; }
        }

        WorldMapControl.Visibility = show3D ? Visibility.Collapsed : Visibility.Visible;
        WorldView3DControl.Visibility = show3D ? Visibility.Visible : Visibility.Collapsed;

        // The Settings tab always shows the ACTIVE viewer's settings panel. Content swap (not
        // visibility) so each panel keeps its Expander state; the panels are owned by the viewers.
        WorldSettingsPresenter.Content = show3D
            ? (UIElement)WorldView3DControl.SettingsPanel
            : WorldMapControl.SettingsPanel;

        // The Export section lists the ACTIVE view's export types (WorldExportPaneController): a type the incoming
        // view does not offer closes back to the list, a running Live preview follows the view or ends, and the
        // incoming viewer recomputes its captured bounds + output-size readout from the active worldspace. Each
        // viewer keeps owning its export panel, so its Expander state and typed folder/name survive the switch.
        _worldExportPane?.SetView(show3D);
        RefreshWorldProgress();
    }

    /// <summary>
    ///     The icon rail opened, switched or collapsed the world-map right panel (WorldPanelRailController shows the
    ///     section's host). Export counts only while it is on screen: open, not collapsed. Leaving it turns the
    ///     export's Live preview off; opening it re-reads the selected cell and refreshes the active viewer's export
    ///     bounds/output size, which covers a worldspace/interior change since it was last open.
    /// </summary>
    private void WorldPanelRail_Changed(object? sender, EventArgs args)
    {
        WorldPerformance.SetPanelShowing(_worldPanelRail?.IsShowing(WorldPanelSection.Performance) == true);
        var export = _worldPanelRail?.IsShowing(WorldPanelSection.Export) == true;
        _worldExportPane?.SetSectionShowing(export);
    }
}
