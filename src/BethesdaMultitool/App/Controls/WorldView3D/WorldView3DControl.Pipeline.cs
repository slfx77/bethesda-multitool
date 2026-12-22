using BethesdaMultitool.CLI;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Detail;
using Microsoft.UI.Xaml;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    /// <summary>
    ///     Why the placed-object (reference) pipeline is unavailable, or null when it initialized.
    ///     Surfaced persistently by <c>UpdateHud</c> so a silent loss of every REFR is impossible.
    /// </summary>
    private string? _referencePipelineInitError;

    /// <summary>
    ///     The render cache this pipeline published its Fallout 4 precombined art source to (FO4-PRECOMBINE 3.29), or
    ///     null. Remembered rather than read from <c>_data</c>: <c>LoadData</c> assigns the next world's data before it
    ///     retires this pipeline, and the old world's cache must not keep a source over a disposed archive set.
    /// </summary>
    private WorldRenderCache? _combinedArtRenderCache;

    /// <summary>
    ///     How long a pipeline build waits for the Performance settings' first load (started by <c>MainWindow</c> at
    ///     startup, a read of one small file). Past it the build draws with the defaults and the load's completion
    ///     applies the saved values through <see cref="ApplyViewerDetail" />. The grid build never waits
    ///     (<see cref="ResolveViewerDetailWithoutWaiting" />).
    /// </summary>
    private static readonly TimeSpan ViewerDetailLoadWait = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     The Performance values the current reference pipeline was built with (design PERF-SECTION 3.3), or null
    ///     before the first build. <see cref="ApplyViewerDetail" /> compares a change against it and, when no rebuild
    ///     is needed, stores the newer View rows in it (Merged models stays the built value).
    /// </summary>
    private ResolvedViewerDetail? _resolvedViewerDetail;

    /// <summary>
    ///     The data object <see cref="_resolvedViewerDetail" /> was resolved for: set with it by every reference
    ///     pipeline build (which needs a device), cleared by ResetData. The grid build reuses the pipeline's resolve
    ///     only while this is the data object it builds for (<see cref="ResolveViewerDetailWithoutWaiting" />); a
    ///     new data object has no such resolve until its own pipeline build.
    /// </summary>
    private object? _resolvedViewerDetailData;

    /// <summary>
    ///     The view's one follow-up on the Performance settings' first load, whichever resolve finds it unfinished
    ///     (the pipeline build past its wait, the grid build without one): it queues <see cref="ApplyViewerDetail" />
    ///     when the load lands. UI thread.
    /// </summary>
    private readonly WindowDetailView.LoadFollowUp _viewerDetailFollowUp = new();

    /// <summary>
    ///     The data object whose world the View rows were last applied to (design PERF-P3B 4.6), or null: none since
    ///     the last reset. A new data object or a new cell size applies them again in TryBuildCellGrid; until then
    ///     ApplyViewerDetail's View rows leave full detail alone (<see cref="WindowDetailView.AppliedToWorld" />).
    /// </summary>
    private object? _viewAppliedData;

    /// <summary>
    ///     The resolve the view last applied to its full detail distance (null: none since the last reset). The view's
    ///     own record, apart from the pipeline's <c>_resolvedViewerDetail</c>: that one is set only when a reference
    ///     pipeline is built and is never cleared, so it can be stale or another world's.
    /// </summary>
    private ResolvedViewerDetail? _appliedView;

    /// <summary>
    ///     Collects texture-BSA paths from the primary data file plus every Load Order entry.
    ///     Each unique parent directory is globbed once (so a load order with 5 ESMs in the same
    ///     Data folder doesn't issue 5 identical filesystem scans). The result preserves Load
    ///     Order ordering: primary file first, then load-order entries in order, with first-source priority under the declared BMT policy. This is not engine archive-order evidence.
    /// </summary>
    private static string[] DiscoverTextureBsaPaths(WorldViewData data)
        => WorldDataBsaPathResolver.DiscoverTextureBsaPaths(data);

    /// <summary>
    ///     Mesh-BSA parallel of <see cref="DiscoverTextureBsaPaths" />. Globs the primary file's
    ///     directory + every Load Order entry's directory + every asset-only donor directory for
    ///     the BSA(s) that <c>BsaDiscovery</c> classifies as meshes archives (the primary + each
    ///     entry's extras). Dedupes by full path so identical Load Order entries don't open the
    ///     same BSA twice. Result order is priority order — <c>MeshArchiveSet</c> layers the
    ///     archives first-write-wins, so an earlier donor build outranks a later one.
    /// </summary>
    private static string[] DiscoverMeshBsaPaths(WorldViewData data) =>
        WorldDataBsaPathResolver.DiscoverSources(data).MeshesBsaPaths;

    /// <summary>
    ///     "Resolve Renames" (memory dumps only): runs the DMP→ESM conversion's donor fuzzy pass
    ///     (<see cref="MeshRenameMapService" />) over every mesh path in the loaded dump, persists
    ///     the resulting map as a sidecar next to the dump, and reopens the mesh pipeline so the
    ///     preview immediately uses the same resolutions the converter would apply.
    /// </summary>
    private async void ResolveRenamesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_data is not { IsMemoryDump: true } data || data.SourceFilePath is not { } dumpPath) return;

        ResolveRenamesButton.IsEnabled = false;
        try
        {
            var donorDirs = CollectRenameDonorDataDirs(data);
            var assetRevision = data.AssetRevision;
            var meshPaths = data.ModelPathIndex.Values.ToArray();
            var sidecar = MeshRenameMapService.SidecarPathFor(dumpPath);
            var built = await Task.Run(() =>
                MeshRenameMapService.Build(meshPaths, donorDirs, CancellationToken.None));

            if (!ReferenceEquals(_data, data)) return;
            if (data.AssetRevision != assetRevision)
            {
                ShowStatus("Assets changed; retry rename resolution.");
                return;
            }
            MeshRenameMapService.Save(sidecar, built.Renames, donorDirs);
            data.MeshPathRenames = built.Renames;
            Log.Info(
                "ResolveRenames: {0} mesh paths considered, {1} renamed, {2} exact, {3} missing, {4} cross-root declined -> {5}",
                built.Considered, built.Renamed, built.Exact, built.Missing,
                built.CrossRootDeclined, sidecar);

            // The shared asset revision retires both views' bindings and the old worker pipelines.
        }
        catch (Exception ex)
        {
            Log.Warn("ResolveRenames failed: {0}: {1}", ex.GetType().Name, ex.Message);
        }
        finally
        {
            ResolveRenamesButton.IsEnabled = true;
        }
    }

    /// <summary>
    ///     Donor Data folders for the rename pass, in the same priority order the mesh-BSA
    ///     discovery walks: load-order entry directories first, asset-only donors after.
    ///     Build roots descend into their <c>Data\</c> folder, since that is what
    ///     <c>DataFolderIndex</c> indexes.
    /// </summary>
    private static List<string> CollectRenameDonorDataDirs(WorldViewData data)
    {
        var dirs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in data.AdditionalDataPaths)
        {
            Add(Path.GetDirectoryName(Path.GetFullPath(path)));
        }

        foreach (var dir in data.AssetDataDirectories)
        {
            Add(dir);
        }

        return dirs;

        void Add(string? candidate)
        {
            if (string.IsNullOrEmpty(candidate) || !Directory.Exists(candidate)) return;
            var full = Path.GetFullPath(candidate);
            var dataDir = Path.Combine(full, "Data");
            if (Directory.Exists(dataDir) && !Directory.EnumerateFiles(full, "*.bsa").Any())
            {
                full = dataDir;
            }

            if (seen.Add(full)) dirs.Add(full);
        }
    }

    /// <summary>
    ///     Placed-object pipeline init. Mirrors the terrain pipeline init in
    ///     <see cref="LoadData" /> but lives in its own method since it needs the Meshes BSA
    ///     discovery in addition to the textures BSAs. Soft-fails when no Meshes BSA is found
    ///     (REFRs simply don't render — terrain still does).
    /// </summary>
    private void TryInitReferencePipeline(BsaDiscoveryResult? selectedSources = null)
    {
        var data = _data;
        if (data is null) return;

        // The Performance card's Merged models (design PERF-SECTION 4): resolved on every build, the first included,
        // and set before the art source below is published, so every bake of this pipeline reads the user's choice.
        // A change rebuilds through RefreshResidentAssets (ApplyViewerDetail): DisposeReferencePipeline clears the art
        // source, which drops the baked lists of every cell with XCRI, and they bake again under the new value.
        _resolvedViewerDetail = ResolveViewerDetail(data.Game);
        _resolvedViewerDetailData = data;
        data.RenderCache.UseCombinedObjects = _resolvedViewerDetail.MergedModels.Value;
        // The resolve line (design PERF-PRESETS 7): the preset, the changed rows, the rows unlike the game and the rows
        // whose game value is not read yet, for every build of this pipeline (a world load and each reload after a
        // Performance change), so the log always names the values the frames draw with.
        Log.Info(ViewerDetailPresets.FirstResolveLine(_resolvedViewerDetail));
        // Fallout 4 references drawn unlike render world's default, Faithful (design PERF-PRESETS 4), whatever the
        // value's source: a changed row or a preset.
        if (ViewerDetailPresets.UnlikeRenderWorldLine(_resolvedViewerDetail) is { } unlikeRenderWorld)
        {
            Log.Info(unlikeRenderWorld);
        }

        try
        {
            // Clear any prior failure — this runs again on every ESM switch.
            _referencePipelineInitError = null;
            var assetSources = selectedSources ?? WorldDataBsaPathResolver.DiscoverSources(data);
            var meshBsas = assetSources.MeshesBsaPaths;
            if (!assetSources.HasMeshes)
            {
                Log.Warn(
                    "WorldView3DControl: no *Meshes*.bsa from '{0}' or {1} Load Order paths — REFRs will be skipped. Add an ESM whose Data folder contains a Meshes BSA to the Load Order.",
                    Path.GetDirectoryName(data.SourceFilePath ?? "") ?? "(unknown)",
                    data.AdditionalDataPaths.Count);
                return;
            }

            var textureBsas = assetSources.TexturePlan?.Mounts.Select(m => m.Path).ToArray() ?? [];
            var meshPlan = assetSources.MeshPlan!;
            var texturePlan = assetSources.TexturePlan!;
            // Memory dumps reference prototype mesh paths that were renamed before the shipped
            // archives, so enable the fuzzy renamed-asset fallback (+ loose-file overrides) for
            // dumps only; ESM/ESP browsing stays exact-only.
            _meshArchives = MeshArchiveSet.Open(meshPlan,
                enableFuzzy: data.IsMemoryDump, pathRenames: data.MeshPathRenames);
            _referenceTextureResolver = new NifTextureResolver(texturePlan);
            _referenceGpuTextureResolver12 =
                new BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.NifGpuTextureResolver(texturePlan);

            if (_gpu12 is null ||
                _commandRecorder12 is null ||
                _ringBuffer12 is null ||
                _rootSignature12 is null ||
                _cbvSrvUavHeap12 is null ||
                _deletionQueue12 is null)
            {
                return;
            }

            _referenceTextureCache12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTextureCache12(
                    _gpu12, _commandRecorder12, _cbvSrvUavHeap12!, _referenceGpuTextureResolver12, _deletionQueue12)
                .RegisterWith(BethesdaMultitool.Core.Diagnostics.ResourceRegistry.Instance, "reference");
            // Capacity/budget env knobs are diagnostic levers for eviction-pressure stress gates
            // (e.g. capacity 64 + 16 MB makes the LRU eviction cascade fire constantly); defaults
            // preserve the shipped behavior. Read here, not in the cache — same as `capacity` always was.
            _referenceMeshCache12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceMeshCache12(
                _gpu12, _meshArchives, _referenceTextureResolver, _referenceTextureCache12,
                _deletionQueue12, _commandRecorder12,
                capacity: BethesdaMultitool.Core.EnvironmentVariables.GetClampedInt(
                    BethesdaMultitool.Core.EnvironmentVariables.Viewer.ReferenceMeshCapacity,
                    defaultValue: 2048, min: 8, max: 65_536),
                // Default SCALES WITH SYSTEM RAM (the decoded payloads are CPU memory) — see
                // AdaptiveMemoryDefaults; the env knob still pins it for eviction stress gates.
                decodedCacheByteBudget: BethesdaMultitool.Core.EnvironmentVariables.GetClampedLong(
                    BethesdaMultitool.Core.EnvironmentVariables.Viewer.ReferenceDecodedCacheMegabytes,
                    defaultValue: BethesdaMultitool.Core.Resources.AdaptiveMemoryDefaults.DecodedMeshCacheMegabytes(
                        BethesdaMultitool.Core.Resources.AdaptiveMemoryDefaults.SystemMemoryMb),
                    min: 4, max: 8_192) * 1024L * 1024L,
                // Auto-size the resident-mesh cap to each worldspace's working set UNLESS the capacity
                // knob is explicitly set (then honor the pinned value — used by eviction stress gates).
                autoSizeMeshCapacity: BethesdaMultitool.Core.EnvironmentVariables.Get(
                    BethesdaMultitool.Core.EnvironmentVariables.Viewer.ReferenceMeshCapacity) is null,
                // Authoritative leaf atlas from the TREE record's ICON (the .spt's dev material often never shipped).
                speedTreeLeafTextures: data.SpeedTreeLeafTextures,
                // TREE CNAM canopy-depth dimming (leaf + branch scalars) — engine-applied per tree.
                speedTreeDimming: data.SpeedTreeDimming,
                actorScenes: data.ActorCatalog is { } actorCatalog && data.SourceFilePath is { } actorSource
                    ? new BethesdaMultitool.Core.WorldData.WorldActorSceneSource(
                        actorCatalog, actorSource, meshBsas, textureBsas, meshPlan, texturePlan)
                    : null,
                // Oblivion's FlameNode STAT table (null elsewhere): placed hosts attach their flames (OB-FIRE2).
                flameForms: data.FlameForms,
                // Lights whose script plays "on" and "off" by the hour: their models carry both states.
                dayNight: data.DayNightSchedule);
            // Fallout 4 precombined art (FO4-PRECOMBINE R6b): the bake hides a listed reference only where this
            // pipeline can draw what replaces it. Published before the worldspace selection bakes its first cell, so a
            // normal load rebakes nothing; a new source (an asset refresh) rebakes the cells with XCRI.
            if (data.Game == Core.Games.BethesdaGame.Fallout4)
            {
                data.RenderCache.SetCombinedArt(_referenceMeshCache12.CombinedArt);
                _combinedArtRenderCache = data.RenderCache;
                MainWindow.Instance?.ReportLiveMergedModels(this, true);
            }

            _references = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRenderer12(
                _gpu12, _commandRecorder12, _ringBuffer12, _rootSignature12,
                _cbvSrvUavHeap12, _referenceMeshCache12, _deletionQueue12, data.Game,
                _referenceEnabledOverrides)
            {
                DetailedProfilingEnabled = _profileLogging,
                ShowInitiallyDisabled = _showDisabled, // persist the toggle across ESM reloads
                // Markers/imposters are hidden by default to match the game; markers are also
                // toggleable from the toolbar (_showMarkers persists across reloads).
                ShowMarkers = _showMarkers,
                ShowGrass = _showGrass,
                ShowImposters = BethesdaMultitool.Core.EnvironmentVariables.IsEnabled(
                    BethesdaMultitool.Core.EnvironmentVariables.Viewer.ShowImposters),
                AnimationsEnabled = _animationsEnabled, // persist the toolbar toggle across reloads
                // FormID heatmap: persist the Overlays toggle + range across ESM reloads. The range
                // is whole cells end to end; the renderer resolves its own grid's cell size.
                FormIdHeatmapEnabled = _formIdHeatmap,
                FormIdHeatmapRangeCells = _formIdHeatmapRangeCells,
                // Video-expander toggles: persist across ESM reloads like the visibility toggles.
                GrassShadowsEnabled = _grassShadowsEnabled,
                TreeShadowsEnabled = _canopyShadowsEnabled,
                WindowReflectionsEnabled = _windowReflectionsEnabled,
                // Scripted day/night reference states (street lights, glow FX) follow the game hour.
                DayNightStates = _dayNightStates
            };
            _references.SetHiddenCategories(_hiddenCategories);
            Log.Info("WorldView3DControl: reference pipeline initialized ({0} meshes BSA(s), {1} textures BSA(s)).",
                meshBsas.Length, textureBsas.Length);
        }
        catch (Exception ex)
        {
            // This is the QUIETEST failure in the viewer and the one that per-game shader work makes
            // more likely: the reference pipeline compiles the placed-object shaders, so when it
            // throws, terrain still renders and every REFR silently disappears. Unlike the
            // device-level path (Lifecycle.cs surfaces "3D view unavailable"), nothing told the user
            // anything, and .Message discarded the FXC diagnostics. Log the whole exception at ERROR
            // and latch the reason for the HUD — a persistent ShowStatus is not usable here because
            // TryInitReferencePipeline runs BEFORE the worldspace load, whose own
            // "Loading worldspace…" status would immediately overwrite it.
            Log.Error("WorldView3DControl: reference pipeline init failed: {0}", ex);
            _referencePipelineInitError = ex.Message;
            DisposeReferencePipeline();
        }

        RaiseCanRenderTopDownChanged();
    }

    /// <summary>
    ///     Resolves a placed-ref's requested mesh path against the open archive set and returns the
    ///     SUBSTITUTED path when the renamed-asset fuzzy fallback matched a different file. Returns
    ///     null when no substitution occurred (exact hit, miss, fuzzy disabled / non-DMP view, or the
    ///     pipeline isn't built). Lets the inspect panel surface "Fallback Mesh" for prototype refs
    ///     whose mesh was renamed before the shipped archives. Resolves against the same normalized
    ///     lookup the decoder uses, so the answer matches what actually rendered.
    /// </summary>
    internal string? TryResolveFallbackMeshPath(string requestedModelPath)
    {
        if (_meshArchives is null || _data is null || !_data.IsMemoryDump ||
            string.IsNullOrWhiteSpace(requestedModelPath))
        {
            return null;
        }

        var lookup = BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12
            .ReferenceMeshDecoder12.NormalizeModelPath(requestedModelPath);
        return _meshArchives.TryResolvePath(lookup, out _, out var resolved) &&
               !string.Equals(resolved, lookup, StringComparison.OrdinalIgnoreCase)
            ? resolved
            : null;
    }

    /// <summary>Releases every resource owned by the placed-object pipeline in safe order.</summary>
    private void DisposeReferencePipeline()
    {
        // First: the bake must never probe an archive set this disposal is about to close. Clearing the source also
        // drops the baked lists of the cells with XCRI, so they bake per reference until a new source is set.
        _combinedArtRenderCache?.SetCombinedArt(null);
        _combinedArtRenderCache = null;
        MainWindow.Instance?.ReportLiveMergedModels(this, false);

        if (_referenceMeshCache12 is not null || _referenceTextureCache12 is not null)
        {
            _commandRecorder12?.WaitForGpuIdle();
        }

        // The mesh cache releases every referenced texture during its disposal. Snapshot the opt-in
        // alias telemetry first so the reference-cache summary describes the final live scene rather
        // than the intentionally empty cache left by that release cascade.
        _referenceTextureCache12?.EmitTraceSummary();
        var hadReferences = _references is not null;
        _references?.Dispose();
        _references = null;
        if (hadReferences) RaiseCanRenderTopDownChanged();
        _referenceMeshCache12?.Dispose();
        _referenceMeshCache12 = null;
        _referenceTextureCache12?.Dispose();
        _referenceTextureCache12 = null;
        _referenceGpuTextureResolver12?.Dispose();
        _referenceGpuTextureResolver12 = null;
        _referenceTextureResolver?.Dispose();
        _referenceTextureResolver = null;
        _meshArchives?.Dispose();
        _meshArchives = null;
    }

    /// <summary>
    ///     Resolves the Performance values for <paramref name="game" /> (design PERF-SECTION 3.3): the saved settings
    ///     of the window's store with <see cref="DetailMode.Saved" />, after waiting for the store's first load so the
    ///     first world is not drawn with the defaults by mistake. A host without BMT's main window (the profilers) has no
    ///     store and resolves with <see cref="DetailMode.Defaults" />. Both resolve for a perspective view
    ///     (<see cref="DetailView.Perspective" />, design PERF-P3B 4.6), the frame this window draws, so Draw distance
    ///     and LOD distance apply in Morrowind to Starfield, and Cell LODs in no game. Past
    ///     <see cref="ViewerDetailLoadWait" /> it registers the view's one follow-up. The pipeline build and
    ///     <see cref="ApplyViewerDetail" /> call it; the grid build calls
    ///     <see cref="ResolveViewerDetailWithoutWaiting" />, which never waits.
    /// </summary>
    /// <param name="game">The game being drawn.</param>
    /// <returns>The resolved values.</returns>
    private ResolvedViewerDetail ResolveViewerDetail(Core.Games.BethesdaGame game)
    {
        if (MainWindow.Instance?.ViewerDetail is not { } store)
        {
            return ViewerDetailResolver.Resolve(new ViewerDetailSettings(), DetailMode.Defaults, game,
                Core.EnvironmentVariables.Get, DetailView.Perspective);
        }

        var ready = store.Ready;
        if (!ready.IsCompleted && !Core.Orchestration.NonPumpingWait.Wait(ready, ViewerDetailLoadWait))
        {
            // The load never faults; when it lands, the view's one follow-up queues ApplyViewerDetail, which
            // rebuilds or moves full detail if the saved values differ.
            Log.Warn(
                "WorldView3DControl: the Performance settings did not load within {0} s; the defaults apply until they do.",
                ViewerDetailLoadWait.TotalSeconds);
            _ = _viewerDetailFollowUp.Register(ready, QueueApplyViewerDetail);
        }

        return ViewerDetailResolver.Resolve(store.Current, DetailMode.Saved, game, Core.EnvironmentVariables.Get,
            DetailView.Perspective);
    }

    /// <summary>
    ///     The resolve the grid build applies to a new world (UI thread), never waiting for the Performance settings'
    ///     first load: the pipeline build's resolve when it was made for <paramref name="data" />
    ///     (<see cref="WindowDetailView.SameWorldSnapshot" />), else what the store holds now
    ///     (<see cref="WindowDetailView.ResolveWithoutWaiting" />): the saved settings once the load is done; before,
    ///     the defaults, and the view's one follow-up applies the saved rows through <see cref="ApplyViewerDetail" />
    ///     when the load lands. One line is logged when this call registers that follow-up, none when the load is done
    ///     or the follow-up was registered already.
    /// </summary>
    /// <param name="data">The data object the grid is built for.</param>
    /// <returns>The resolved values, for a perspective view.</returns>
    private ResolvedViewerDetail ResolveViewerDetailWithoutWaiting(WorldViewData data)
    {
        if (WindowDetailView.SameWorldSnapshot(_resolvedViewerDetail, _resolvedViewerDetailData, data) is { } built)
        {
            return built;
        }

        var resolved = WindowDetailView.ResolveWithoutWaiting(MainWindow.Instance?.ViewerDetail, data.Game,
            Core.EnvironmentVariables.Get, _viewerDetailFollowUp, QueueApplyViewerDetail, out var followUpRegistered);
        if (followUpRegistered)
        {
            Log.Info("WorldView3DControl: the Performance settings are still loading; they apply when they land.");
        }

        return resolved;
    }

    /// <summary>
    ///     Sets full detail R from the resolved View rows and the world's cell size through the unsaved funnel
    ///     (<see cref="SetRenderDistance" />) and records the resolve as applied (design PERF-P3B 4.6). A game the rows
    ///     do not apply to keeps the 16-cell default. Never saves and adds no limit of its own: the funnel's clamp and
    ///     step P4's memory policy decide the distance the view draws, which <see cref="LogAppliedView" /> reports
    ///     once the caller's path has run. Fallout 76's Ground detail (FO76-CLIPMAP-DRAW addendum B10, part B C5): the
    ///     row's level-0 width, in cells of 256 texels, is the ground policy's request, and the policy's effective
    ///     cells go to the ground grids through <c>TerrainClipmapMemoryPlan.Level0WidthFromCells</c> (review C-5);
    ///     every other game asks for the game's width (4 cells). Unsaved.
    /// </summary>
    /// <param name="resolved">
    ///     A resolve for a perspective view (<see cref="ResolveViewerDetailWithoutWaiting" /> or
    ///     <see cref="ResolveViewerDetail" />).
    /// </param>
    private void ApplyResolvedView(ResolvedViewerDetail resolved)
    {
        // PERF-P3B S3: the Performance card's world, reported for every game (a classic or Unknown world too, so the
        // card says "Nothing changes in this world." there); the view's clamp, never a memory limit.
        MainWindow.Instance?.ReportLiveWorld(this, new DetailWorld(resolved.Game, _cellSize, MaxRenderDistance));
        _appliedView = resolved;
        // The ground's full detail is its level-0 width (addendum B10): requested from the ground policy, never from
        // the radius funnel; the policy's effective cells (its memory step may hold them narrower) reach the grids.
        _groundDetailMemoryPolicy.Request(GroundDetail.Level0Width(resolved) / (float)GroundDetail.TexelsPerCell,
            blockGrowth: _memoryDistanceAdaptationEnabled && LiveMemoryGrowthBlocked);
        _terrainClipmap?.SetLevel0Width(
            Core.WorldData.TerrainClipmap.TerrainClipmapMemoryPlan.Level0WidthFromCells(
                _groundDetailMemoryPolicy.EffectiveCells));
        if (DetailDistances.For(resolved, _cellSize) is not { } distances)
        {
            SetRenderDistance(DefaultRenderDistanceCells * _cellSize);
            return;
        }

        SetRenderDistance(distances.FullDetailUnits);
    }

    /// <summary>
    ///     Logs <see cref="WindowDetailView.AppliedLine" /> for the applied resolve with the distance the view draws
    ///     now (<c>_renderDistance</c>: the request after the funnel's clamp and any memory limit); nothing for a game
    ///     the rows do not apply to. Its callers run it after every statement of their applying path, so the line
    ///     reports the actual effective distance.
    /// </summary>
    private void LogAppliedView()
    {
        if (_appliedView is not { } applied || DetailDistances.For(applied, _cellSize) is not { } distances)
        {
            return;
        }

        Log.Info(WindowDetailView.AppliedLine(applied, distances, _cellSize, _renderDistance));
    }
}
