using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Writes per-frame renderer profiling samples to a JSON trace file (thread-safe): one JSON object per line, each
///     opening with <c>event</c>, a round-trip <c>timestamp</c> (when the line was written) and <c>sessionId</c>.
///     <para>
///         The events a renderer-profiler run (<c>BethesdaRendererProfiler</c>, <c>--profile-jsonl</c>) scores and
///         compares on, in the order a settled live profile writes them:
///     </para>
///     <list type="bullet">
///         <item><description><c>startup</c>: the run's options and architectural overrides (profiler).</description></item>
///         <item>
///             <description>
///                 <c>scene-load</c>: one event per load milestone, <c>milestone</c> = <c>data-load-start</c>,
///                 <c>data-loaded</c>, <c>cell-grid-built</c>, <c>first-presented-frame</c>,
///                 <c>streaming-quiescent</c>, then <c>summary</c> (<c>dataLoadToCellGridBuiltMs</c>,
///                 <c>dataLoadToFirstPresentedFrameMs</c>, <c>dataLoadToStreamingQuiescentMs</c>,
///                 <c>dataLoadToDataLoadedMs</c>, <c>complete</c>). Every milestone carries its own monotonic
///                 <c>sinceProcessStartMs</c> and <c>sinceDataLoadStartMs</c>; quiescence and the summary are written
///                 only by a settled live profile, <c>--profile-settle-timeout-seconds</c> (profiler).
///             </description>
///         </item>
///         <item>
///             <description>
///                 <c>profile-window</c>: <c>phase</c> = <c>settling</c>, <c>settled</c>, <c>timeout</c> or
///                 <c>start</c> (with <c>firstScoredFrame</c>), each with the process-memory fields below (profiler).
///             </description>
///         </item>
///         <item>
///             <description>
///                 <c>frame-aggregate</c>: one per <c>--profile-interval-ms</c> over the scored window: fps median,
///                 average and 1% low, frame p99, stage averages, allocations, <c>managedHeapMb</c>, persistent
///                 descriptors, VRAM used/budget/peak, and the process-memory fields (World tab).
///             </description>
///         </item>
///         <item><description><c>gpu-frame</c>: per-pass and per-cascade GPU timings of one scored frame (World tab).</description></item>
///         <item><description><c>frame-stall</c>: one scored frame at or over the stall threshold (World tab).</description></item>
///         <item>
///             <description>
///                 <c>capture-image</c>, <c>capture-render-path</c>, <c>capture-scope</c> (offscreen captures) and
///                 <c>profile-end-capture</c> (the pinned frame after a timed profile, with <c>pixelSha256</c>).
///             </description>
///         </item>
///         <item><description><c>shutdown</c>: the exit reason (profiler).</description></item>
///     </list>
///     <para>
///         Process-memory fields (<see cref="RendererProcessMemorySample" />), sampled at the aggregate cadence and never
///         per frame: <c>processPrivateBytes</c>, <c>processWorkingSetBytes</c>, <c>processPeakWorkingSetBytes</c>,
///         <c>processPeakPagefileBytes</c> (the lifetime commit peak), <c>managedHeapBytes</c>,
///         <c>managedCommittedBytes</c> (what the collector held after its last collection),
///         <c>processMemorySampleMicroseconds</c>, <c>processMemorySource</c>, and <c>processMemoryError</c> only when
///         the counters could not be read. Other events (resource, PSO, geometry-arena, fixture and capture diagnostics) are diagnostic and
///         outside this list. <c>tools/scripts/Compare-RendererProfiles.ps1</c> compares runs from these events.
///     </para>
/// </summary>
internal static class RendererProfilerTrace
{
    private static readonly Lock Sync = new();

    private static TextWriter? _writer;
    private static bool _ownsWriter;
    private static bool _initialized;
    private static string _sessionId = CreateSessionId();

    /// <summary>
    ///     Identifies one configured writer lifetime. Trace files append by design, so timestamps
    ///     and event names alone cannot safely distinguish two profiler processes that reused a path.
    /// </summary>
    internal static string SessionId
    {
        get
        {
            lock (Sync)
            {
                return _sessionId;
            }
        }
    }

    internal static bool IsEnabled
    {
        get
        {
            EnsureInitialized();
            return _writer is not null;
        }
    }

    internal static string? OutputPath { get; private set; }

    internal static void Configure(string? path)
    {
        lock (Sync)
        {
            CloseLocked();
            _initialized = true;
            _sessionId = CreateSessionId();
            OutputPath = string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
            if (OutputPath is null)
            {
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath)!);
            _writer = new StreamWriter(
                    new FileStream(OutputPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                { AutoFlush = true };
            _ownsWriter = true;
        }
    }

    internal static void SetWriterForTesting(TextWriter writer)
    {
        lock (Sync)
        {
            CloseLocked();
            _initialized = true;
            _sessionId = CreateSessionId();
            OutputPath = null;
            _writer = writer;
            _ownsWriter = false;
        }
    }

    internal static void ResetForTesting()
    {
        lock (Sync)
        {
            CloseLocked();
            _initialized = false;
            _sessionId = CreateSessionId();
            OutputPath = null;
        }
    }

    /// <summary>
    ///     Writes one trace line: the event name, a round-trip timestamp and the session id, then
    ///     <paramref name="fields" /> in order, through <see cref="RendererProfilerTraceJson" />, which
    ///     reflects over nothing and so also writes in the trimmed CLI. No-op when no writer is configured.
    /// </summary>
    /// <param name="eventType">The event name, written as the <c>event</c> field.</param>
    /// <param name="fields">The event's fields; a field named like a header field replaces it.</param>
    internal static void Event(string eventType, IReadOnlyDictionary<string, object?>? fields = null)
    {
        EnsureInitialized();
        TextWriter? writer;
        lock (Sync)
        {
            writer = _writer;
            if (writer is null)
            {
                return;
            }

            var payload = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["event"] = eventType,
                ["timestamp"] = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
                ["sessionId"] = _sessionId
            };

            if (fields is not null)
            {
                foreach (var field in fields)
                {
                    payload[field.Key] = field.Value;
                }
            }

            writer.WriteLine(RendererProfilerTraceJson.Serialize(payload));
        }
    }

    internal static Dictionary<string, object?> CameraPoseFields(RendererProfilerCameraPose pose)
    {
        return new Dictionary<string, object?>
        {
            ["cameraX"] = pose.Position.X,
            ["cameraY"] = pose.Position.Y,
            ["cameraZ"] = pose.Position.Z,
            ["cameraYaw"] = pose.Yaw,
            ["cameraPitch"] = pose.Pitch,
            ["renderDistance"] = pose.RenderDistance
        };
    }

    internal static Dictionary<string, object?> StatsFields(string prefix, WorldRenderStats? stats)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (stats is null)
        {
            return result;
        }

        Add("cpuMs", stats.CpuFrameMilliseconds);
        Add("stateMs", stats.StateSetupMilliseconds);
        Add("gatherMs", stats.VisibleGatherMilliseconds);
        Add("sortMs", stats.VisibleSortMilliseconds);
        Add("loopMs", stats.DrawLoopMilliseconds);
        Add("meshUploadMs", stats.MeshBuildUploadMilliseconds);
        Add("preUploadMs", stats.NeighborPreUploadMilliseconds);
        Add("quadrantMs", stats.QuadrantDrawMilliseconds);
        Add("instanceBuildMs", stats.InstanceBuildMilliseconds);
        Add("gpuUploadMs", stats.GpuUploadMilliseconds);
        Add("drawCallMs", stats.DrawCallMilliseconds);
        Add("resizeMs", stats.ResourceResizeMilliseconds);
        Add("visibleCandidates", stats.VisibleCandidates);
        Add("terrainDraws", stats.TerrainDraws);
        Add("terrainQuadrantDraws", stats.TerrainQuadrantDraws);
        Add("terrainFrustumActive", stats.TerrainFrustumCullingActive);
        Add("terrainFrustumRejected", stats.TerrainFrustumRejected);
        Add("cellsEvictedForBudget", stats.CellsEvictedForBudget);
        Add("newUploads", stats.NewUploads);
        Add("terrainCellsPending", stats.TerrainCellsPending);
        Add("terrainDemandIncomplete", stats.TerrainDemandIncomplete);
        Add("newPreUploads", stats.NewPreUploads);
        Add("textureMisses", stats.TextureCacheMisses);
        Add("textureCompressedUploads", stats.TextureCompressedUploads);
        Add("textureRgbaUploads", stats.TextureRgbaFallbackUploads);
        Add("textureQueuedResolves", stats.TextureQueuedResolves);
        Add("textureActiveResolves", stats.TextureActiveResolves);
        Add("texturePendingResolves", stats.TexturePendingResolves);
        Add("texturePendingUploads", stats.TexturePendingUploads);
        Add("waterDraws", stats.WaterDraws);
        if (stats.WaterPipeline is not null)
        {
            Add("waterPipeline", stats.WaterPipeline);
        }

        if (stats.WaterTechnique is not null)
        {
            Add("waterTechnique", stats.WaterTechnique);
        }

        if (stats.WaterTelemetryUnavailableReason is not null)
        {
            Add("waterFallbackReason", stats.WaterTelemetryUnavailableReason);
        }

        Add("wireframeDraws", stats.WireframeDraws);
        Add("refCellsVisited", stats.ReferenceCellsVisited);
        Add("refCandidates", stats.ReferenceCandidates);
        Add("refCulled", stats.ReferenceCulled);
        Add("refCulledHidden", stats.ReferenceCulledHidden);
        Add("refCulledReach", stats.ReferenceCulledReach);
        Add("refCulledFrustum", stats.ReferenceCulledFrustum);
        Add("refShadowOnlyCasters", stats.ReferenceShadowOnlyCasters);
        Add("refShadowTrianglesC0", stats.ReferenceShadowTrianglesC0);
        Add("refShadowTrianglesC1", stats.ReferenceShadowTrianglesC1);
        Add("refShadowTrianglesC2", stats.ReferenceShadowTrianglesC2);
        Add("refShadowTrianglesC3", stats.ReferenceShadowTrianglesC3);
        Add("refCullCacheHit", stats.ReferenceCullCacheHit);
        Add("refCullCacheVeto", stats.ReferenceCullCacheVeto);
        Add("refBatchesReused", stats.ReferenceBatchesReused);
        Add("refReuseBlocker", stats.ReferenceBatchReuseBlocker);
        Add("refBatchBuildInProgress", stats.ReferenceBatchBuildInProgress);
        Add("refCullRefreshPending", stats.ReferenceCullRefreshPending);
        Add("refBatchBuildIncrementalAdvanced", stats.ReferenceBatchBuildIncrementalAdvanced);
        Add("refBatchBuildPublished", stats.ReferenceBatchBuildPublished);
        Add("refBatchBuildSyncFallback", stats.ReferenceBatchBuildSynchronousFallback);
        Add("refBatchBuildTrigger", stats.ReferenceBatchBuildTrigger);
        Add("refBatchBuildPhase", stats.ReferenceBatchBuildPhase);
        Add("refBatchBuildProcessed", stats.ReferenceBatchBuildProcessed);
        Add("refBatchBuildTotal", stats.ReferenceBatchBuildTotal);
        Add("refBatchBuildBudgetMs", stats.ReferenceBatchBuildBudgetMilliseconds);
        Add("refPoseRefreshStarted", stats.ReferencePoseRefreshStarted);
        Add("refPoseRefreshUnneeded", stats.ReferencePoseRefreshUnneeded);
        Add("refPublishedEnvelopeLeft", stats.ReferencePublishedEnvelopeLeft);
        Add("refStagedBuildFinishedEarly", stats.ReferenceStagedBuildFinishedEarly);
        Add("refDiscardedBuildTrigger", stats.ReferenceDiscardedBuildTrigger);
        Add("refStagedBuildMismatch", stats.ReferenceStagedBuildMismatch);
        Add("refPublishedBuildFrames", stats.ReferencePublishedBuildFrames);
        Add("refPublishedSlackLeft", stats.ReferencePublishedSlackLeft);
        Add("refPoseRefreshEstimateMs", stats.ReferencePoseRefreshEstimateMilliseconds);
        Add("refPoseRefreshExitMs", stats.ReferencePoseRefreshExitMilliseconds);
        Add("refShadowCascadePrefixState", stats.ReferenceShadowCascadePrefixState);
        Add("refMeshMissing", stats.ReferenceMeshMissing);
        Add("refShadowMeshMissing", stats.ReferenceShadowMeshMissing);
        Add("refTexturePending", stats.ReferenceTexturePending);
        Add("refDrawn", stats.ReferenceDrawn);
        Add("refSubmeshDraws", stats.ReferenceSubmeshDraws);
        Add("refSrvBinds", stats.ReferenceSrvBinds);
        Add("refCullFlips", stats.ReferenceCullModeFlips);
        Add("refMeshCacheMisses", stats.ReferenceMeshCacheMisses);
        Add("refDecodeRequests", stats.ReferenceDecodeRequests);
        Add("refQueuedDecodes", stats.ReferenceQueuedDecodes);
        Add("refDecodeStarts", stats.ReferenceDecodeStarts);
        Add("refActiveDecodes", stats.ReferenceActiveDecodes);
        Add("refCpuDecodedHits", stats.ReferenceCpuDecodedMeshCacheHits);
        Add("refCpuDecodedMisses", stats.ReferenceCpuDecodedMeshCacheMisses);
        Add("refCpuDecodedNegativeHits", stats.ReferenceCpuDecodedMeshNegativeHits);
        Add("refGpuUploads", stats.ReferenceGpuUploads);
        Add("refMeshMaterializationFailures", stats.ReferenceMeshMaterializationFailures);
        Add("refMeshMaterializationPending", stats.ReferenceMeshMaterializationRetriesPending);
        Add("refUploadByteDeferrals", stats.ReferenceUploadByteBudgetDeferrals);
        Add("refCompressedTextureUploads", stats.ReferenceCompressedTextureUploads);
        Add("refRgbaTextureUploads", stats.ReferenceRgbaTextureUploads);
        Add("refTextureQueuedResolves", stats.ReferenceTextureQueuedResolves);
        Add("refTextureActiveResolves", stats.ReferenceTextureActiveResolves);
        Add("refTexturePendingResolves", stats.ReferenceTexturePendingResolves);
        Add("refTexturePendingUploads", stats.ReferenceTexturePendingUploads);
        Add("refBatches", stats.ReferenceBatches);
        Add("refInstances", stats.ReferenceInstances);
        Add("refInstancedDraws", stats.ReferenceInstancedDraws);
        Add("refOpaqueActiveDraws", stats.ReferenceOpaqueActiveDraws);
        Add("refOpaqueSurvivingDraws", stats.ReferenceOpaqueSurvivingDraws);
        Add("refOpaquePsoTransitions", stats.ReferenceOpaquePsoTransitions);
        Add("refOpaqueUniquePsos", stats.ReferenceOpaqueUniquePsos);
        Add("refOpaqueOrdinaryDraws", stats.ReferenceOpaqueOrdinaryDraws);
        Add("refOpaqueDecalDraws", stats.ReferenceOpaqueDecalDraws);
        Add("refOpaqueGrassCutoutDraws", stats.ReferenceOpaqueGrassCutoutDraws);
        Add("refOpaqueGrassDepthWriteDraws", stats.ReferenceOpaqueGrassDepthWriteDraws);
        Add("refOpaqueIndirectActive", stats.ReferenceOpaqueIndirectActive);
        Add("refOpaqueDirectDraws", stats.ReferenceOpaqueDirectDraws);
        Add("refOpaqueIndirectDraws", stats.ReferenceOpaqueIndirectDraws);
        Add("refOpaqueIndirectExecuteCalls", stats.ReferenceOpaqueIndirectExecuteCalls);
        Add("refBlendedIndirectDraws", stats.ReferenceBlendedIndirectDraws);
        Add("refBlendedIndirectExecuteCalls", stats.ReferenceBlendedIndirectExecuteCalls);
        Add("refBlendedStaticServedDraws", stats.ReferenceBlendedStaticServedDraws);
        Add("refBlendedStaticRewrittenBlocks", stats.ReferenceBlendedStaticRewrittenBlocks);
        Add("refBlendedStaticLiveSlots", stats.ReferenceBlendedStaticLiveSlots);
        Add("refBlendedStaticOriginPatches", stats.ReferenceBlendedStaticOriginPatches);
        Add("refBlendedStaticAssignMs", stats.ReferenceBlendedStaticAssignmentMilliseconds);
        Add("refBlendedStaticHintedDraws", stats.ReferenceBlendedStaticHintedDraws);
        Add("refBlendedStaticLookedUpDraws", stats.ReferenceBlendedStaticLookedUpDraws);
        Add("refOpaqueIndirectArgumentBytes", stats.ReferenceOpaqueIndirectArgumentBytes);
        Add("refOpaqueIndirectFallbackReason", stats.ReferenceOpaqueIndirectFallbackReason);
        Add("refOpaqueFrontToBackActive", stats.ReferenceOpaqueFrontToBackActive);
        Add("refOpaqueFrontToBackBatches", stats.ReferenceOpaqueFrontToBackBatches);
        Add("refOpaqueFrontToBackInstances", stats.ReferenceOpaqueFrontToBackInstances);
        Add("refOpaqueFrontToBackFallbackReason", stats.ReferenceOpaqueFrontToBackFallbackReason);
        Add("refModernStandardShaderActive", stats.ReferenceModernStandardShaderActive);
        Add("refModernStandardBatches", stats.ReferenceModernStandardBatches);
        Add("refModernStandardInstances", stats.ReferenceModernStandardInstances);
        Add("refStaticOpaquePacketActive", stats.ReferenceStaticOpaquePacketActive);
        Add("refStaticOpaquePacketHit", stats.ReferenceStaticOpaquePacketHit);
        Add("refStaticOpaquePacketBatches", stats.ReferenceStaticOpaquePacketBatches);
        Add("refStaticOpaquePacketInstances", stats.ReferenceStaticOpaquePacketInstances);
        Add("refStaticOpaquePacketRuns", stats.ReferenceStaticOpaquePacketRuns);
        Add("refStaticOpaquePacketBytes", stats.ReferenceStaticOpaquePacketBytes);
        Add("refStaticOpaquePacketBuildMs", stats.ReferenceStaticOpaquePacketBuildMilliseconds);
        Add("refStaticOpaquePacketSavedMatrixBytes", stats.ReferenceStaticOpaquePacketSavedMatrixBytes);
        Add("refStaticOpaquePacketSavedConstantBytes", stats.ReferenceStaticOpaquePacketSavedConstantBytes);
        Add("refStaticOpaquePacketSavedArgumentBytes", stats.ReferenceStaticOpaquePacketSavedArgumentBytes);
        Add("refStaticOpaquePacketFallbackReason", stats.ReferenceStaticOpaquePacketFallbackReason);
        Add("refBlendedDraws", stats.ReferenceBlendedDraws);
        Add("refBlendedSortCandidates", stats.ReferenceBlendedSortCandidates);
        Add("refFnvSls1009Draws", stats.ReferenceFnvSls1009Draws);
        Add("refFnvSls1009Instances", stats.ReferenceFnvSls1009Instances);
        Add("refFnvSls1013Draws", stats.ReferenceFnvSls1013Draws);
        Add("refFnvSls1013Instances", stats.ReferenceFnvSls1013Instances);
        Add("refPlacedLightCount", stats.ReferencePlacedLightCount);
        Add("refPlacedLightTileBuildMs", stats.ReferencePlacedLightTileBuildMilliseconds);
        Add("refPlacedLightTileCount", stats.ReferencePlacedLightTileCount);
        Add("refPlacedLightTileUploadBytes", stats.ReferencePlacedLightTileUploadBytes);
        Add("refPlacedLightTileAverageLights", stats.ReferencePlacedLightTileAverageLights);
        Add("refPlacedLightTileMaxLights", stats.ReferencePlacedLightTileMaxLights);
        Add("refPlacedLightTileEmptyPercent", stats.ReferencePlacedLightTileEmptyPercent);
        if (stats.ReferencePlacedLightTileFallbackReason is not null)
        {
            Add("refPlacedLightTileFallbackReason", stats.ReferencePlacedLightTileFallbackReason);
        }

        Add("refFnvClassicBasicLightingEnabled", stats.ReferenceFnvClassicBasicLightingEnabled);
        Add("refFnvClassicBasicFallbackDraws", stats.ReferenceFnvClassicBasicFallbackDraws);
        Add("refFnvClassicBasicFallbackInstances", stats.ReferenceFnvClassicBasicFallbackInstances);
        if (stats.ReferenceFnvClassicBasicFallbackReason is not null)
        {
            Add("refFnvClassicBasicFallbackReason", stats.ReferenceFnvClassicBasicFallbackReason);
        }

        Add("refFnvActiveAdtBaseDraws", stats.ReferenceFnvActiveAdtBaseDraws);
        Add("refFnvActiveAdtBaseInstances", stats.ReferenceFnvActiveAdtBaseInstances);
        Add("refFnvActiveAdtBaseVertexColorDraws", stats.ReferenceFnvActiveAdtBaseVertexColorDraws);
        Add("refFnvActiveAdtBaseVertexColorInstances", stats.ReferenceFnvActiveAdtBaseVertexColorInstances);
        Add("refFnvActiveAdtBaseEnabled", stats.ReferenceFnvActiveAdtBaseEnabled);
        Add("refFnvActiveAdtBaseFallbackDraws", stats.ReferenceFnvActiveAdtBaseFallbackDraws);
        Add("refFnvActiveAdtBaseFallbackInstances", stats.ReferenceFnvActiveAdtBaseFallbackInstances);
        if (stats.ReferenceFnvActiveAdtBaseFallbackReason is not null)
        {
            Add("refFnvActiveAdtBaseFallbackReason", stats.ReferenceFnvActiveAdtBaseFallbackReason);
        }

        Add("refSceneDepthBlendedDraws", stats.ReferenceSceneDepthBlendedDraws);
        Add("refSoftParticleDraws", stats.ReferenceSoftParticleDraws);
        Add("refSoftParticleAuthoredDraws", stats.ReferenceSoftParticleAuthoredDraws);
        Add("refSoftParticleFallbackDraws", stats.ReferenceSoftParticleFallbackDraws);
        Add("refSoftParticleDepthSamples", stats.ReferenceSoftParticleDepthSampleCount);
        Add("refLiveParticleOwners", stats.ReferenceLiveParticleOwners);
        Add("refLiveParticleParticles", stats.ReferenceLiveParticleParticles);
        Add("refLiveParticleDraws", stats.ReferenceLiveParticleDraws);
        Add("refLiveParticleFallbacks", stats.ReferenceLiveParticleFallbacks);
        Add("refLiveParticleUploadBytes", stats.ReferenceLiveParticleUploadBytes);
        Add("refLiveParticleUvFrame", stats.ReferenceLiveParticleUvFrame);
        Add("refLiveParticleAtlasFrames", stats.ReferenceLiveParticleAtlasFrameCount);
        Add("refLiveParticleAuthoredCapacity", stats.ReferenceLiveParticleAuthoredCapacity);
        Add("refStateMs", stats.ReferenceStateSetupMilliseconds);
        Add("refCullMs", stats.ReferenceCullMilliseconds);
        Add("refBatchBuildMs", stats.ReferenceBatchBuildMilliseconds);
        // Compatibility alias for existing traces, handoff gates and analysis scripts. This field
        // historically measured the entire resolve + batch-build pass, not just GPU mesh upload.
        Add("refMeshUploadMs", stats.ReferenceBatchBuildMilliseconds);
        Add("refMeshResolveMs", stats.ReferenceMeshResolveMilliseconds);
        Add("refInstanceBucketMs", stats.ReferenceInstanceBucketingMilliseconds);
        Add("refBatchFinalizeMs", stats.ReferenceBatchFinalizeMilliseconds);
        Add("refGpuUploadMs", stats.ReferenceGpuUploadMilliseconds);
        Add("refBlendedRefreshMs", stats.ReferenceBlendedRefreshMilliseconds);
        Add("refOpaqueSubmissionMs", stats.ReferenceOpaqueSubmissionMilliseconds);
        Add("refBlendedSubmissionMs", stats.ReferenceBlendedSubmissionMilliseconds);
        Add("refBlendedKeyMs", stats.ReferenceBlendedKeyMilliseconds);
        Add("refBlendedSortMs", stats.ReferenceBlendedSortMilliseconds);
        Add("refCbUpdateMs", stats.ReferenceCbUpdateMilliseconds);
        Add("refSrvBindMs", stats.ReferenceSrvBindMilliseconds);
        Add("refDrawCallMs", stats.ReferenceDrawCallMilliseconds);
        // The live memory census, the stand-in its readers use without one, and the frame's formerly
        // untimed statements (design FO76-REFS-MOTION section 4).
        Add("refMemoryCensusMs", stats.ReferenceMemoryCensusMilliseconds);
        Add("refMemoryCensusCollectMs", stats.ReferenceMemoryCensusCollectMilliseconds);
        Add("refMemoryCensusStepMs", stats.ReferenceMemoryCensusStepMilliseconds);
        Add("refMemoryCensusPublishMs", stats.ReferenceMemoryCensusPublishMilliseconds);
        Add("refBroadphaseResolvedChecks", stats.ReferenceBroadphaseResolvedChecks);
        Add("refBroadphaseResolvedAdmissions", stats.ReferenceBroadphaseResolvedAdmissions);
        Add("refMemoryCensusBoundsGrowthUnits", stats.ReferenceMemoryCensusBoundsGrowth);
        Add("refMemoryProtectionOverflow", stats.ReferenceMemoryProtectionOverflow);
        Add("refMemoryOverflowKind", stats.ReferenceMemoryOverflowKind);
        Add("refMemoryChangedIdentities", stats.ReferenceMemoryChangedIdentities);
        Add("refMemoryCensusBudgetMs", stats.ReferenceMemoryCensusBudgetMilliseconds);
        Add("refMemoryCensusPhase", stats.ReferenceMemoryCensusPhase);
        Add("refMemoryCensusCoverage", stats.ReferenceMemoryCensusCoverage);
        Add("refMemoryCensusCancelReason", stats.ReferenceMemoryCensusCancelReason);
        Add("refMemoryCensusEscapeStreak", stats.ReferenceMemoryCensusEscapeStreak);
        Add("refMemoryCensusOverflows", stats.ReferenceMemoryCensusOverflows);
        Add("refMemoryCensusCellsVisited", stats.ReferenceMemoryCensusCellsVisited);
        Add("refMemoryCensusCellBakes", stats.ReferenceMemoryCensusCellBakes);
        Add("refMemoryCensusMaxCellMs", stats.ReferenceMemoryCensusMaxCellMilliseconds);
        Add("refMemoryCensusCellsDone", stats.ReferenceMemoryCensusCellsDone);
        Add("refMemoryCensusCellsTotal", stats.ReferenceMemoryCensusCellsTotal);
        Add("refMemoryCensusPlacementsWalked", stats.ReferenceMemoryCensusPlacementsWalked);
        Add("refMemoryCensusSourceKeyCalls", stats.ReferenceMemoryCensusSourceKeyCalls);
        Add("refMemoryCensusPlacements", stats.ReferenceMemoryCensusPlacements);
        Add("refMemoryCensusDistinctPaths", stats.ReferenceMemoryCensusDistinctPaths);
        Add("refMemoryCensusDistinctIdentities", stats.ReferenceMemoryCensusDistinctIdentities);
        Add("refMemoryCensusGatherFrames", stats.ReferenceMemoryCensusGatherFrames);
        Add("refMemoryCensusThreadAllocatedBytes", stats.ReferenceMemoryCensusThreadAllocatedBytes);
        Add("refMemoryCensusGcGen0", stats.ReferenceMemoryCensusGcGen0);
        Add("refMemoryCensusGcGen1", stats.ReferenceMemoryCensusGcGen1);
        Add("refMemoryCensusGcGen2", stats.ReferenceMemoryCensusGcGen2);
        Add("refMemoryCensusOffsetUnits", stats.ReferenceMemoryCensusOffset);
        Add("refMemoryCensusSlackUnits", stats.ReferenceMemoryCensusSlack);
        Add("refMemoryCensusGeneration", stats.ReferenceMemoryCensusGeneration);
        Add("refMemoryStandInFrames", stats.ReferenceMemoryStandInFrames);
        Add("refMemoryStandInMs", stats.ReferenceMemoryStandInMilliseconds);
        Add("refMemoryStandInLruRefusals", stats.ReferenceMemoryStandInLruRefusals);
        Add("refMemoryStandInBudgetRefusals", stats.ReferenceMemoryStandInBudgetRefusals);
        if (stats.ReferenceMemoryStandInLastRefusedPath is not null)
        {
            Add("refMemoryStandInLastRefusedPath", stats.ReferenceMemoryStandInLastRefusedPath);
        }

        Add("refMemoryStandInEvictions", stats.ReferenceMemoryStandInEvictions);
        Add("refMemoryStandInRequestedKeys", stats.ReferenceMemoryStandInRequestedKeys);
        Add("refMemoryStandInRequestedOverflow", stats.ReferenceMemoryStandInRequestedOverflow);
        Add("refMeshPinRetainMs", stats.ReferenceMeshPinRetainMilliseconds);
        Add("refParticleFramesMs", stats.ReferenceParticleFramesMilliseconds);
        Add("refSkinningTickMs", stats.ReferenceSkinningTickMilliseconds);
        Add("refMemoryDemandPublishMs", stats.ReferenceMemoryDemandPublishMilliseconds);
        Add("refUnattributedMs", stats.ReferenceUnattributedMilliseconds);
        return result;

        void Add(string name, object value)
        {
            result[prefix + name] = value;
        }
    }

    internal static void Close()
    {
        lock (Sync)
        {
            CloseLocked();
            _initialized = false;
            OutputPath = null;
        }
    }

    private static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        lock (Sync)
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            _sessionId = CreateSessionId();
            var path = EnvironmentVariables.Get(EnvironmentVariables.Viewer.ProfileJsonl);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            OutputPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath)!);
            _writer = new StreamWriter(
                    new FileStream(OutputPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                { AutoFlush = true };
            _ownsWriter = true;
        }
    }

    private static void CloseLocked()
    {
        if (_ownsWriter)
        {
            _writer?.Dispose();
        }
        else
        {
            _writer?.Flush();
        }

        _writer = null;
        _ownsWriter = false;
    }

    private static string CreateSessionId()
    {
        return Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
    }
}
