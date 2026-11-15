using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Detail;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    private WorldAssetBinding? _assetBinding;
    private long _boundAssetRevision = -1;

    // The Fallout 76 distant terrain lane (FO76-TERRLOD 4.11, 4.13): created in RebuildAssetPipelines only when the
    // loaded game is Fallout 76, so it is null for every other game and every hook that reads it takes today's path.
    // Loaded per exterior world in TryBuildCellGrid (WorldView3DControl.Cells.cs) from the loose BTD and the world's
    // .lod, unloaded for interiors.
    private BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.TerrainLodRenderer12? _terrainLod;

    // The world's object LOD index (its .lod grid), opened beside the lane for Fallout 76 exterior worlds only and
    // disposed on every rebuild; FO76-OBJLOD package C is to reuse it instead of opening its own (9.1).
    private BethesdaMultitool.Core.WorldData.ObjectLod.ObjectLodArchiveIndex? _objectLodIndex;

    // True when the last live frame updated and drew the lane (a perspective frame with terrain shown and the lane
    // loaded). Projection frames leave the lane's LastStats and drawn set as the last perspective frame left them, so
    // the capture, the capture gate, the census and the HUD read the lane only while this holds.
    private bool _terrainLodLiveFrameDrawn;

    // The Performance card's store (MainWindow.ViewerDetail) while data is bound, and the dispatcher its Changed event
    // is marshalled through (design PERF-SECTION 3.2). Null while unbound, and in a host without BMT's main window (the
    // profilers), which resolves the defaults.
    private BethesdaMultitool.Core.WorldData.Detail.ViewerDetailSettingsStore? _viewerDetailStore;
    private Microsoft.UI.Dispatching.DispatcherQueue? _viewerDetailDispatcher;

    private void BindAssetSources(WorldViewData data)
    {
        _assetBinding = new WorldAssetBinding(data, action => DispatcherQueue.TryEnqueue(() => action()),
            RefreshResidentAssets);
        BindViewerDetail();
    }

    private void UnbindAssetSources()
    {
        UnbindViewerDetail();
        _assetBinding?.Dispose();
        _assetBinding = null;
    }

    /// <summary>Subscribes to the Performance settings while data is bound; <see cref="UnbindViewerDetail" /> ends it.</summary>
    private void BindViewerDetail()
    {
        if (_viewerDetailStore is not null || MainWindow.Instance?.ViewerDetail is not { } store)
        {
            return;
        }

        _viewerDetailDispatcher = DispatcherQueue;
        _viewerDetailStore = store;
        store.Changed += OnViewerDetailChanged;
        store.Restored += OnViewerDetailChanged;
    }

    /// <summary>Ends the subscription (every unbind: a new load, a reset and the control's disposal).</summary>
    private void UnbindViewerDetail()
    {
        if (_viewerDetailStore is { } store)
        {
            store.Changed -= OnViewerDetailChanged;
            store.Restored -= OnViewerDetailChanged;
        }

        _viewerDetailStore = null;
        _viewerDetailDispatcher = null;
        // PERF-P3B S3: the card's world goes with the binding; ignored unless this view reported last.
        MainWindow.Instance?.ReportLiveWorld(this, null);
    }

    /// <summary>Raised on the writing thread (Changed, or Restored after a failed write): marshals to the dispatcher.</summary>
    /// <param name="sender">The store.</param>
    /// <param name="settings">The settings now stored (the view resolves the store's current values).</param>
    private void OnViewerDetailChanged(object? sender,
        BethesdaMultitool.Core.WorldData.Detail.ViewerDetailSettings settings)
    {
        QueueApplyViewerDetail();
    }

    /// <summary>Queues <see cref="ApplyViewerDetail" /> on the UI thread; nothing when unbound.</summary>
    private void QueueApplyViewerDetail()
    {
        _viewerDetailDispatcher?.TryEnqueue(ApplyViewerDetail);
    }

    /// <summary>
    ///     Applies a changed Performance setting live (UI thread), in every game, with or without a device: queued by
    ///     the store's Changed and Restored events and by the view's one follow-up on the settings' first load, all of
    ///     which come after that load. Merged models: when this view draws a Fallout 4 world with its art source
    ///     published and the resolved value differs from what the pipeline was built with, it reloads through
    ///     <see cref="RefreshResidentAssets" />, the path an asset change takes (camera, world and panel switches
    ///     stay); otherwise the pipeline's record takes the new View rows and keeps the Merged models it was built
    ///     with. The View rows (design PERF-P3B 4.6): only in the world they were last applied to, at its cell size
    ///     (<see cref="WindowDetailView.AppliedToWorld" />), and when they differ from what the view last applied,
    ///     full detail moves through <see cref="ApplyResolvedView" /> and the applied line is logged; between a new
    ///     data object and its first grid build that build applies the rows it has instead, and a follow-up queued
    ///     after it applies a later value. Nothing is saved.
    /// </summary>
    private void ApplyViewerDetail()
    {
        if (_viewerDetailStore is null || _data is not { } data)
        {
            return;
        }

        var resolved = ResolveViewerDetail(data.Game);
        if (_resolvedViewerDetail is { } built)
        {
            if (_combinedArtRenderCache is not null && resolved.MergedModels.Value != built.MergedModels.Value)
            {
                Log.Info("WorldView3DControl: Merged models {0} (Performance settings); reloading the placed objects.",
                    resolved.MergedModels.Value ? "on" : "off");
                // Rebuilds the pipeline, which resolves again into _resolvedViewerDetail; its grid build keeps the
                // view's distance in a world already applied (the same data and cell size), so the test below is what
                // moves it, and applies that new resolve in a world whose first grid build has not run yet.
                RefreshResidentAssets();
            }
            else
            {
                // Merged models stays the value the pipeline was built with: only a rebuild changes it.
                _resolvedViewerDetail = resolved with { MergedModels = built.MergedModels };
            }
        }

        // Only the world the rows were applied to, at its cell size: a queued event between LoadData's new data
        // object and that world's first grid build leaves full detail to that build, which applies the rows it has
        // (a follow-up queued after it applies a later value).
        if (WindowDetailView.AppliedToWorld(_viewAppliedData, _cellSize, data, data.CellWorldSize) &&
            _appliedView is { } applied && WindowDetailView.ViewRowsDiffer(applied, resolved))
        {
            ApplyResolvedView(resolved);
            LogAppliedView();
        }
    }

    private void RefreshResidentAssets()
    {
        if (_data is not { } data) return;
        try
        {
            var generation = BeginSceneSelection();
            RebuildAssetPipelines();
            TryBuildCellGrid();
            RefreshAtmosphereForCurrentWorldspace();
            RequestClearAdaptedLight();
            MarkSceneSelectionReady(generation);
            if (data.UnwatchedAssetRoots.Count > 0)
                ShowStatus("Asset watching unavailable; reload to refresh.");
        }
        catch (Exception ex)
        {
            Log.Warn("World assets refresh failed: {0}", ex);
            ShowStatus("Asset refresh failed; reload to retry.");
        }
    }

    internal void ResetData()
    {
        UnbindAssetSources();
        BeginSceneSelection();
        RetireAssetPipelines();
        _data = null;
        _viewAppliedData = null;
        _appliedView = null;
        _resolvedViewerDetailData = null;
        _spatialIndex = null;
        _cellGridLookup = null;
        ClearSelection3D();
    }

    private void RetireAssetPipelines()
    {
        if (_topDownReadbackTask is { IsCompleted: false } readback)
        {
            Core.Orchestration.NonPumpingWait.Wait(readback);
            _ = readback.Exception;
        }
        _commandRecorder12?.WaitForGpuIdle();
        DisposeReferencePipeline();
        // The distant terrain borrows the near terrain's texture resolver: it goes first.
        _terrainLod?.Dispose();
        _terrainLod = null;
        _terrainLodLiveFrameDrawn = false;
        _objectLodIndex?.Dispose();
        _objectLodIndex = null;
        _terrain?.Dispose();
        _terrain = null;
        _textureResolver12?.Dispose();
        _textureResolver12 = null;
        _skyGeometry?.Clear();
        _shadowMap?.InvalidateContent();
    }

    private void RebuildAssetPipelines()
    {
        if (_data is null) return;
        var snapshot = _data.AssetSnapshot;
        RetireAssetPipelines();
        // The sky textures (sun/moon/cloud/star) are bindless indices INTO this resolver's heap region;
        // recreating the resolver invalidates them, so force a re-resolve even if the climate key is
        // unchanged, and blank the indices so nothing samples a stale slot until the re-resolve lands.
        // The MODL-NIF harvest is keyed by mesh path; drop it too so a new game can't reuse a stale one.
        _skyTexKey = null;
        _skyNifTextures = null;
        _skyNifModlKey = null;
        _sunDiscTexIndex = _sunGlareTexIndex = _moonTexIndex = _moonSecundaTexIndex = uint.MaxValue;
        Array.Fill(_moonPhaseTexIndices, uint.MaxValue);
        Array.Fill(_moonSecundaPhaseTexIndices, uint.MaxValue);

        if (_gpu12 is not null)
        {
            try
            {
                var bsas = snapshot.Sources.TexturePlan?.Mounts.Select(m => m.Path).ToArray() ?? [];
                if (bsas.Length == 0)
                {
                    Log.Warn(
                        "WorldView3DControl: no *Textures*.bsa from '{0}' or {1} Load Order paths - terrain will render white-tinted.",
                        Path.GetDirectoryName(_data.SourceFilePath ?? "") ?? "(unknown)",
                        _data.AdditionalDataPaths.Count);
                }
                else
                {
                    Log.Info("WorldView3DControl: discovered {0} texture BSA(s) for terrain.", bsas.Length);
                }

                _textureResolver12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.TerrainTextureResolver12(
                    _gpu12, _commandRecorder12!, _cbvSrvUavHeap12!, _deletionQueue12!,
                    _data.LandTexturesByFormId, _data.TextureSetsByFormId, bsas, _data.Game,
                    snapshot.Sources.TexturePlan);
                var terrain12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.TerrainRenderer12(
                    _gpu12, _commandRecorder12!, _ringBuffer12!, _rootSignature12!,
                    _cbvSrvUavHeap12!, _deletionQueue12!,
                    _textureResolver12);
                terrain12.SetDebugModes(_showTerrainTextures, _showVertexColors);
                terrain12.DetailedProfilingEnabled = _profileLogging;
                _terrain = terrain12;
            }
            catch (Exception ex)
            {
                Log.Warn("WorldView3DControl: terrain pipeline init failed: {0}", ex.Message);
                _terrain = null;
                _textureResolver12?.Dispose();
                _textureResolver12 = null;
            }

            // Fallout 76 alone gets the distant terrain lane (FO76-TERRLOD T9), right after the near terrain and with
            // the same seven borrowed objects, its texture resolver included. Its own try: a failure leaves the near
            // terrain drawing as today.
            if (_data.Game == BethesdaMultitool.Core.Games.BethesdaGame.Fallout76 &&
                _terrain is not null && _textureResolver12 is not null)
            {
                try
                {
                    var terrainLod12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.TerrainLodRenderer12(
                        _gpu12, _commandRecorder12!, _ringBuffer12!, _rootSignature12!,
                        _cbvSrvUavHeap12!, _deletionQueue12!,
                        _textureResolver12);
                    terrainLod12.SetDebugModes(_showTerrainTextures, _showVertexColors);
                    terrainLod12.DetailedProfilingEnabled = _profileLogging;
                    _terrainLod = terrainLod12;
                }
                catch (Exception ex)
                {
                    Log.Warn("WorldView3DControl: distant terrain pipeline init failed: {0}", ex.Message);
                    _terrainLod = null;
                }
            }

            TryInitReferencePipeline(snapshot.Sources);
        }

        _boundAssetRevision = snapshot.Revision;
        Core.Formats.Nif.Rendering.Profiling.RendererProfilerTrace.Event("asset-revision-bound",
            new Dictionary<string, object?>
            {
                ["source"] = _data.SourceFilePath,
                ["revision"] = snapshot.Revision,
                ["meshPlan"] = snapshot.Sources.MeshPlan?.Identity,
                ["texturePlan"] = snapshot.Sources.TexturePlan?.Identity,
                ["memoryDumpSource"] = _data.IsMemoryDump,
                ["recordMode"] = _data.AssetRecords.Mode
            });
        // A watcher can advance while old workers drain. Never leave that newer generation unserved.
        if (_data.AssetRevision != _boundAssetRevision) _data.RefreshAssetSources();
    }
}
