namespace BethesdaMultitool.Core.WorldData;

internal sealed record ParticleRenderTelemetry(
    int BlockIndex,
    string SourceTypeName,
    string Support,
    string? DiffuseTexture,
    int Capacity,
    int RenderedCount,
    int UvFrame,
    int AtlasFrameCount,
    uint DeterministicSeed,
    string? EmitterShape,
    string? EmitFrom,
    string? VelocityType,
    IReadOnlyList<string> OrderedModifiers,
    bool LiveFrame,
    string? FallbackReason);

internal sealed class WorldRenderStats
{
    internal int VisibleCandidates { get; set; }
    internal int TerrainDraws { get; set; }
    internal int TerrainQuadrantDraws { get; set; }

    /// <summary>Whether the main terrain pass had a valid frustum/origin context this frame.</summary>
    internal bool TerrainFrustumCullingActive { get; set; }

    /// <summary>
    ///     Resident terrain cells from the main cylinder gather — including cached cells in its
    ///     one-cell draw-only hysteresis margin — rejected only from the color/depth draw by their
    ///     conservative AABB/frustum test. Streaming/build admission is not included.
    /// </summary>
    internal int TerrainFrustumRejected { get; set; }

    /// <summary>
    ///     Terrain cells whose per-draw ring allocation soft-failed this frame — a silent
    ///     draw skip that would otherwise be un-observable (it reads as a missing cell on screen).
    /// </summary>
    internal int TerrainDrawsTruncated { get; set; }

    /// <summary>
    ///     Terrain cells evicted by the GPU byte-budget sweep this frame (farthest-first, never
    ///     inside the retain or shadow-caster ring). A steady non-zero count means the worldspace's
    ///     visible set is near the planned VRAM share and cells are cycling — the signal that
    ///     distinguishes "budget is working" from "budget is thrashing".
    /// </summary>
    internal int CellsEvictedForBudget { get; set; }

    internal int NewUploads { get; set; }

    /// <summary>
    ///     Nonresident, nonterminal near-terrain cells in the current pass's admitted demand before
    ///     uploads. Includes queued, active, completed and admission-deferred builds. A cell uploaded
    ///     this frame remains pending until the next gather; <see cref="NewUploads" /> gates that
    ///     frame independently. The count does not include retained work outside the current demand.
    /// </summary>
    internal int TerrainCellsPending { get; set; }

    /// <summary>
    ///     The current terrain source/pass has not completed its demand census. Keeps an early
    ///     setup failure or world replacement from publishing a misleading zero pending count.
    /// </summary>
    internal bool TerrainDemandIncomplete { get; set; }

    /// <summary>
    ///     Fallout 76 ground grids (the clipmap, FO76-CLIPMAP-DRAW design 4.1): levels of the set asked for whose
    ///     drawn center differs from the target center for the camera, plus every level of it whose textures do
    ///     not exist yet (all five before the first plan), so the grids still draw another window (or nothing)
    ///     there. Zero once every level has switched to the camera's targets. Only the clipmap renderer's stats
    ///     set it; the capture gate waits on it like near-terrain uploads
    ///     (<see cref="StreamingQuiescence.IsQuiesced" />, <see cref="CaptureSceneCensus.From" />).
    /// </summary>
    internal int TerrainClipmapLevelsPending { get; set; }

    internal int NewPreUploads { get; set; }
    internal int TextureCacheMisses { get; set; }
    internal int TextureCompressedUploads { get; set; }
    internal int TextureRgbaFallbackUploads { get; set; }
    internal int TextureQueuedResolves { get; set; }
    internal int TextureActiveResolves { get; set; }
    internal int TexturePendingResolves { get; set; }
    internal int TexturePendingUploads { get; set; }
    internal int WaterDraws { get; set; }
    internal string? WaterPipeline { get; set; }
    internal string? WaterTechnique { get; set; }
    internal IReadOnlyList<string> WaterMapPaths { get; set; } = [];
    internal IReadOnlyList<string> WaterMapRoles { get; set; } = [];
    internal IReadOnlyList<bool> WaterMapResolved { get; set; } = [];
    internal int WaterAnimationFrame { get; set; } = -1;
    internal float WaterAnimationFps { get; set; }
    internal float WaterAnimationSeconds { get; set; }
    internal bool WaterNoisePrepassUsed { get; set; }
    internal string? WaterTelemetryUnavailableReason { get; set; }

    /// <summary>
    ///     Unified-transparency stream cost + loss, exposed because both regressed invisibly once:
    ///     the drain cuts a run at every blended reference draw, so runs used to scale with visible
    ///     CELLS rather than materials, and a ring exhaustion mid-drain silently dropped every
    ///     remaining (nearer) water entry — which reads to the user as "some pools are missing".
    ///     <see cref="WaterStreamEntries" /> is what was queued, <see cref="WaterStreamRuns" /> how
    ///     many draws that collapsed into, and <see cref="WaterStreamDroppedEntries" /> what never
    ///     drew. Dropped > 0 is always a defect, never a tuning outcome.
    /// </summary>
    internal int WaterStreamEntries { get; set; }

    internal int WaterStreamRuns { get; set; }
    internal int WaterStreamNoisePrepasses { get; set; }
    internal int WaterStreamDroppedEntries { get; set; }

    /// <summary>
    ///     Visible WATR materials that found no free per-material noise tile this frame and fell
    ///     back to their authored normal map. Non-zero means the slot pool is undersized for the
    ///     scene — a quality reduction that would otherwise be invisible.
    /// </summary>
    internal int WaterNoiseSlotOverflows { get; set; }

    internal int WireframeDraws { get; set; }
    internal double CpuFrameMilliseconds { get; set; }
    internal double StateSetupMilliseconds { get; set; }
    internal double VisibleGatherMilliseconds { get; set; }
    internal double VisibleSortMilliseconds { get; set; }
    internal double DrawLoopMilliseconds { get; set; }
    internal double MeshBuildUploadMilliseconds { get; set; }
    internal double NeighborPreUploadMilliseconds { get; set; }
    internal double QuadrantDrawMilliseconds { get; set; }
    internal double InstanceBuildMilliseconds { get; set; }
    internal double GpuUploadMilliseconds { get; set; }
    internal double DrawCallMilliseconds { get; set; }
    internal double ResourceResizeMilliseconds { get; set; }

    // ReferenceRenderer per-stage profiling. Counters answer "what is the
    // visible workload?" Times answer "where is the CPU going?" The split between
    // ReferenceCbUpdate / ReferenceSrvBind / ReferenceDrawCall identifies whether
    // GPU instancing would help or whether the bottleneck is elsewhere
    // (mesh cache thrash on motion, texture upload, GC pressure, etc.).
    internal int ReferenceCellsVisited { get; set; }
    internal int ReferenceCandidates { get; set; } // sum of PlacedObjects across visited cells
    internal int ReferenceCulled { get; set; } // dropped by per-REFR cylinder test

    // ReferenceCulled by the test that made each rejection: the visibility key, the non-frustum reach
    // (square footprint, grass hard end, small-prop distance LOD), and the frustum. Frustum rejections
    // inside a shadow caster ring are counted apart, as they still cast.
    internal int ReferenceCulledHidden { get; set; }
    internal int ReferenceCulledReach { get; set; }
    internal int ReferenceCulledFrustum { get; set; }
    internal int ReferenceShadowOnlyCasters { get; set; }

    // Whether this frame REUSED the cached cull survivor set instead of re-testing every candidate.
    // The single most motion-sensitive state in the renderer, and previously unreported: the hit rate
    // could only be inferred from ReferenceCullMilliseconds == 0, which is fragile. A rotating camera
    // drives this to 0% while straight-line travel holds it near 75%.
    internal bool ReferenceCullCacheHit { get; set; }
    internal bool ReferenceBatchesReused { get; set; }

    /// <summary>
    ///     First cull-cache clause that failed this frame (ReferenceRenderer12.CullCacheVeto).
    ///     Reported because "the cull cache missed" alone does not say WHICH invariant moved, and two
    ///     plausible-sounding culprits have already cost an experiment cycle apiece.
    /// </summary>
    internal int ReferenceCullCacheVeto { get; set; }

    /// <summary>
    ///     First reuse-gate clause that failed this frame (ReferenceRenderer12.BatchReuseBlocker).
    ///     0 = reused. The resolve+batch pass is the largest CPU item in the frame, so knowing WHY it
    ///     re-runs is the difference between fixing it and guessing at it.
    /// </summary>
    internal int ReferenceBatchReuseBlocker { get; set; }

    internal bool ReferenceBatchBuildInProgress { get; set; }
    internal bool ReferenceCullRefreshPending { get; set; }
    internal bool ReferenceBatchBuildIncrementalAdvanced { get; set; }
    internal bool ReferenceBatchBuildPublished { get; set; }
    internal bool ReferenceBatchBuildSynchronousFallback { get; set; }
    internal int ReferenceBatchBuildTrigger { get; set; }
    internal int ReferenceBatchBuildPhase { get; set; }
    internal int ReferenceBatchBuildProcessed { get; set; }
    internal int ReferenceBatchBuildTotal { get; set; }
    internal double ReferenceBatchBuildBudgetMilliseconds { get; set; }

    /// <summary>This frame re-culled ahead of the camera and started a staged pose refresh.</summary>
    internal bool ReferencePoseRefreshStarted { get; set; }

    /// <summary>This frame showed that the last staged pose refresh was not needed: the camera stayed inside the
    /// envelope it replaced for twice the build estimate, or the next pose refresh published first.</summary>
    internal bool ReferencePoseRefreshUnneeded { get; set; }

    /// <summary>The camera was outside the envelope of the published batches, so this frame had to publish.</summary>
    internal bool ReferencePublishedEnvelopeLeft { get; set; }

    /// <summary>A staged build was completed unbudgeted because the published envelope, or the render origin of the
    /// published batches, was left.</summary>
    internal bool ReferenceStagedBuildFinishedEarly { get; set; }

    /// <summary>
    ///     This Render call drew no reference although it was asked to: the frame's ring slot had no room for the
    ///     pass's constants, or a batch build that lost meshes to eviction while it ran was not completed in its three
    ///     attempts and the published batches were cleared. Such a pass shows none of its objects, so it is never
    ///     settled, and a consumer that shows passes one after another (the 2D map's Rendered models) keeps the last
    ///     one it showed.
    /// </summary>
    internal bool ReferencePassAbandoned { get; set; }

    /// <summary>Trigger (BatchReuseBlocker code) of the last staged build discarded inside this Render call;
    /// 0 = none.</summary>
    internal int ReferenceDiscardedBuildTrigger { get; set; }

    /// <summary>Which key of the staged build this Render call found changed (StagedBuildMismatch code); 0 when no
    /// build was staged or it could continue. A frame that reports one rebuilds every batch before it draws.</summary>
    internal int ReferenceStagedBuildMismatch { get; set; }

    /// <summary>Frames the build published this frame advanced over (1 for a one-frame build); 0 = none.</summary>
    internal int ReferencePublishedBuildFrames { get; set; }

    /// <summary>Least per-axis slack (units) left inside the published envelope at this frame's build decision,
    /// before any publication of this frame; negative when outside. 0 without a tolerant record, so it is read
    /// only on frames that published a staged pose refresh.</summary>
    internal double ReferencePublishedSlackLeft { get; set; }

    /// <summary>Current estimate (ms) of a staged pose refresh from its re-cull to its publication.</summary>
    internal double ReferencePoseRefreshEstimateMilliseconds { get; set; }

    /// <summary>Predicted time (ms, at most 10,000) until the camera's position leaves the published envelope;
    /// -1 when not predicted this frame.</summary>
    internal double ReferencePoseRefreshExitMilliseconds { get; set; } = -1.0;

    /// <summary>Shadow replay of this frame: 0 = capture not armed, 1 = armed with a full replay for every
    /// cascade, 2 = armed with per-cascade prefixes.</summary>
    internal int ReferenceShadowCascadePrefixState { get; set; }

    internal int ReferenceMeshMissing { get; set; } // GetOrUpload returned null this frame
    internal int ReferenceShadowMeshMissing { get; set; }
    internal int ReferenceTexturePending { get; set; } // mesh ready, but at least one texture still streaming
    internal int ReferenceDrawn { get; set; } // REFRs that issued ≥1 submesh draw
    internal int ReferenceSubmeshDraws { get; set; } // total DrawIndexed calls
    internal int ReferenceSrvBinds { get; set; } // distinct PSSetShaderResource calls (post BindSrvIfChanged dedup)
    internal int ReferenceCullModeFlips { get; set; } // RSSetState calls (post SetCullModeIfChanged dedup)
    internal int ReferenceMeshCacheMisses { get; set; } // NIF parse + GPU upload events this frame
    internal int ReferenceDecodeRequests { get; set; }
    internal int ReferenceQueuedDecodes { get; set; }
    internal int ReferenceDecodeStarts { get; set; }
    internal int ReferenceActiveDecodes { get; set; }
    internal int ReferenceCpuDecodedMeshCacheHits { get; set; }
    internal int ReferenceCpuDecodedMeshCacheMisses { get; set; }
    internal int ReferenceCpuDecodedMeshNegativeHits { get; set; }
    internal int ReferenceGpuUploads { get; set; }
    internal int ReferenceMeshMaterializationFailures { get; set; }
    internal int ReferenceMeshMaterializationRetriesPending { get; set; }
    internal int ReferenceUploadByteBudgetDeferrals { get; set; }
    internal int ReferenceCompressedTextureUploads { get; set; }
    internal int ReferenceRgbaTextureUploads { get; set; }
    internal int ReferenceTextureQueuedResolves { get; set; }
    internal int ReferenceTextureActiveResolves { get; set; }
    internal int ReferenceTexturePendingResolves { get; set; }
    internal int ReferenceTexturePendingUploads { get; set; }

    /// <summary>The drawn objects' textures do not all have the level of this viewpoint yet (Fallout 4).</summary>
    internal bool ReferenceTextureLevelsPending { get; set; }
    internal int ReferenceBatches { get; set; }
    internal int ReferenceInstances { get; set; }
    internal int ReferenceInstancedDraws { get; set; }

    // Opaque main-scene submission shape. Active is the pre-filter batch workload; Surviving and
    // every field below describe post-filter draws in current submission order. The mutually
    // exclusive lane counts sum to SurvivingDraws and size a future PSO-grouped/indirect path
    // without changing ordering today.
    internal int ReferenceOpaqueActiveDraws { get; set; }
    internal int ReferenceOpaqueSurvivingDraws { get; set; }
    internal int ReferenceOpaquePsoTransitions { get; set; }
    internal int ReferenceOpaqueUniquePsos { get; set; }
    internal int ReferenceOpaqueOrdinaryDraws { get; set; }
    internal int ReferenceOpaqueDecalDraws { get; set; }
    internal int ReferenceOpaqueGrassCutoutDraws { get; set; }
    internal int ReferenceOpaqueGrassDepthWriteDraws { get; set; }
    internal bool ReferenceOpaqueIndirectActive { get; set; }
    internal int ReferenceOpaqueDirectDraws { get; set; }
    internal int ReferenceOpaqueIndirectDraws { get; set; }
    internal int ReferenceOpaqueIndirectExecuteCalls { get; set; }
    internal int ReferenceBlendedIndirectDraws { get; set; }
    internal int ReferenceBlendedIndirectExecuteCalls { get; set; }
    // Static transparent draws: draws served from a current persistent block, blocks rewritten because they
    // were stale, live constant slots, blocks whose translation was patched for a new render origin, the
    // time spent assigning slots after a publication, and of that assignment's static draws those that renewed
    // the slot of the previously published set's draw at the walking cursor (hinted) and those looked up.
    internal int ReferenceBlendedStaticServedDraws { get; set; }
    internal int ReferenceBlendedStaticRewrittenBlocks { get; set; }
    internal int ReferenceBlendedStaticLiveSlots { get; set; }
    internal int ReferenceBlendedStaticOriginPatches { get; set; }
    internal double ReferenceBlendedStaticAssignmentMilliseconds { get; set; }
    internal int ReferenceBlendedStaticHintedDraws { get; set; }
    internal int ReferenceBlendedStaticLookedUpDraws { get; set; }
    internal int ReferenceOpaqueIndirectArgumentBytes { get; set; }
    internal int ReferenceOpaqueIndirectFallbackReason { get; set; }
    internal bool ReferenceOpaqueFrontToBackActive { get; set; }
    internal int ReferenceOpaqueFrontToBackBatches { get; set; }
    internal int ReferenceOpaqueFrontToBackInstances { get; set; }
    internal int ReferenceOpaqueFrontToBackFallbackReason { get; set; }
    internal bool ReferenceModernStandardShaderActive { get; set; }
    internal int ReferenceModernStandardBatches { get; set; }
    internal int ReferenceModernStandardInstances { get; set; }
    internal bool ReferenceStaticOpaquePacketActive { get; set; }
    internal bool ReferenceStaticOpaquePacketHit { get; set; }
    internal int ReferenceStaticOpaquePacketBatches { get; set; }
    internal int ReferenceStaticOpaquePacketInstances { get; set; }
    internal int ReferenceStaticOpaquePacketRuns { get; set; }
    internal int ReferenceStaticOpaquePacketBytes { get; set; }
    internal double ReferenceStaticOpaquePacketBuildMilliseconds { get; set; }
    internal int ReferenceStaticOpaquePacketSavedMatrixBytes { get; set; }
    internal int ReferenceStaticOpaquePacketSavedConstantBytes { get; set; }
    internal int ReferenceStaticOpaquePacketSavedArgumentBytes { get; set; }
    internal int ReferenceStaticOpaquePacketFallbackReason { get; set; }
    // SF-LAYERS Part B (N3): Starfield layer stacks bound with a record this frame, and the stacks that lost their
    // record because the ring could not hold the frame's table (they drew their base-layer fallback instead).
    internal int ReferenceStarfieldStacks { get; set; }
    internal int ReferenceStarfieldStacksTruncated { get; set; }

    // Candidates selected for a depth sort after water partitioning, before culling and reservation.
    internal int ReferenceBlendedSortCandidates { get; set; }
    internal int ReferenceBlendedDraws { get; set; }

    // Dormant PS1 audit counters. Retail does not submit SLS1009/SLS1013; these must remain zero.
    internal int ReferenceFnvSls1009Draws { get; set; }
    internal int ReferenceFnvSls1009Instances { get; set; }
    internal int ReferenceFnvSls1013Draws { get; set; }
    internal int ReferenceFnvSls1013Instances { get; set; }
    internal int ReferencePlacedLightCount { get; set; }
    internal double ReferencePlacedLightTileBuildMilliseconds { get; set; }
    internal int ReferencePlacedLightTileCount { get; set; }
    internal int ReferencePlacedLightTileUploadBytes { get; set; }
    internal double ReferencePlacedLightTileAverageLights { get; set; }
    internal int ReferencePlacedLightTileMaxLights { get; set; }
    internal double ReferencePlacedLightTileEmptyPercent { get; set; }
    internal string? ReferencePlacedLightTileFallbackReason { get; set; }
    internal bool ReferenceFnvClassicBasicLightingEnabled { get; set; }
    internal int ReferenceFnvClassicBasicFallbackDraws { get; set; }
    internal int ReferenceFnvClassicBasicFallbackInstances { get; set; }

    internal string? ReferenceFnvClassicBasicFallbackReason { get; set; }

    // Main-scene color draws that actually selected the bounded active retail
    // ID193/BSSM_ADT/SLS2000 route. Shadow replay is deliberately excluded.
    internal int ReferenceFnvActiveAdtBaseDraws { get; set; }
    internal int ReferenceFnvActiveAdtBaseInstances { get; set; }
    internal int ReferenceFnvActiveAdtBaseVertexColorDraws { get; set; }
    internal int ReferenceFnvActiveAdtBaseVertexColorInstances { get; set; }
    internal bool ReferenceFnvActiveAdtBaseEnabled { get; set; }
    internal int ReferenceFnvActiveAdtBaseFallbackDraws { get; set; }
    internal int ReferenceFnvActiveAdtBaseFallbackInstances { get; set; }

    internal string? ReferenceFnvActiveAdtBaseFallbackReason { get; set; }

    // Deferred blend depth diagnostics. SceneDepth counts transparent draws issued while a sampled
    // read-only depth view is active; SoftParticle is the eligible subset doing shader-side reject/fade.
    internal int ReferenceSceneDepthBlendedDraws { get; set; }
    internal int ReferenceSoftParticleDraws { get; set; }
    internal int ReferenceSoftParticleAuthoredDraws { get; set; }
    internal int ReferenceSoftParticleFallbackDraws { get; set; }

    internal int ReferenceSoftParticleDepthSampleCount { get; set; }

    // NiControllerSequence → NiAlphaController diagnostics for material-opacity animation.
    internal int ReferenceMaterialAlphaControllerDraws { get; set; }
    internal float ReferenceMaterialAlphaControllerMinimum { get; set; }

    internal float ReferenceMaterialAlphaControllerMaximum { get; set; }

    // Opt-in live-particle diagnostics. Owners is the number of unique particle systems visible in
    // the frame (including when the opt-in is disabled); the remaining counters describe geometry
    // actually produced by the live path. Draws counts placed-reference draw calls, so one shared
    // owner can legitimately produce multiple draws while uploading its snapshot only once.
    internal int ReferenceLiveParticleOwners { get; set; }
    internal int ReferenceLiveParticleParticles { get; set; }
    internal int ReferenceLiveParticleDraws { get; set; }
    internal int ReferenceLiveParticleFallbacks { get; set; }
    internal uint ReferenceLiveParticleUploadBytes { get; set; }
    internal int ReferenceLiveParticleUvFrame { get; set; } = -1;
    internal int ReferenceLiveParticleAtlasFrameCount { get; set; }
    internal int ReferenceLiveParticleAuthoredCapacity { get; set; }
    internal int ReferenceParticleRenderedCount { get; set; }
    internal IReadOnlyList<ParticleRenderTelemetry> ReferenceParticleSystems { get; set; } = [];
    internal float ReferenceSpeedTreeWindStrength { get; set; }
    internal float ReferenceSpeedTreeRockAmount { get; set; }
    internal float ReferenceSpeedTreeRockPhase { get; set; }
    internal float ReferenceSpeedTreeRustleAmount { get; set; }
    internal float ReferenceSpeedTreeRustlePhase { get; set; }
    internal float ReferenceSpeedTreeAnimationSeconds { get; set; }
    internal bool ReferenceSpeedTreeRuntimeLodEnabled { get; set; }
    internal int ReferenceSpeedTreeBranchInstances { get; set; }
    internal int ReferenceSpeedTreeLeafInstances { get; set; }
    internal int ReferenceSpeedTreeBillboardInstances { get; set; }
    internal int ReferenceSpeedTreeMinimumLod { get; set; } = -1;

    internal int ReferenceSpeedTreeMaximumLod { get; set; } = -1;

    // FNV TallGrassShaderProperty diagnostics. These are CPU-side observations of draws that used
    // the recovered GRASS2000 wind route; they deliberately do not alter any shader/GPU layout.
    internal bool ReferenceTallGrassWindSupported { get; set; }
    internal bool ReferenceTallGrassAnimationsEnabled { get; set; }
    internal float ReferenceTallGrassNormalizedStrength { get; set; }
    internal float ReferenceTallGrassMagnitudeWorldUnits { get; set; }
    internal float ReferenceTallGrassDirectionX { get; set; }
    internal float ReferenceTallGrassDirectionY { get; set; }
    internal float ReferenceTallGrassAnimationSeconds { get; set; }
    internal int ReferenceTallGrassInstancedDraws { get; set; }
    internal int ReferenceTallGrassInstancedInstances { get; set; }
    internal int ReferenceTallGrassDirectDraws { get; set; }
    internal int ReferenceTallGrassDirectInstances { get; set; }
    internal int ReferenceTallGrassShadowDraws { get; set; }
    internal int ReferenceTallGrassShadowInstances { get; set; }

    // Triangles the reference replay submitted to each sun-shadow cascade this frame (index count / 3
    // times the cascade's instance prefix); zero for a cascade that was not refit or refreshed.
    internal long ReferenceShadowTrianglesC0 { get; set; }
    internal long ReferenceShadowTrianglesC1 { get; set; }
    internal long ReferenceShadowTrianglesC2 { get; set; }
    internal long ReferenceShadowTrianglesC3 { get; set; }
    internal float ReferenceTallGrassWaveMultiplierMinimum { get; set; }
    internal float ReferenceTallGrassWaveMultiplierMaximum { get; set; }
    internal int ReferenceTallGrassWaveMultiplierDistinctCount { get; set; }
    internal float ReferenceTallGrassTemporalPhaseRadiansMinimum { get; set; }
    internal float ReferenceTallGrassTemporalPhaseRadiansMaximum { get; set; }

    // Fallout 4 generated BNDS wind diagnostics. Draw/instance counts describe live color
    // submissions; the remaining fields are the effective recovered constant producer.
    internal bool ReferenceFo4BendableSplineWindSupported { get; set; }
    internal bool ReferenceFo4BendableSplineAnimationsEnabled { get; set; }
    internal float ReferenceFo4BendableSplineNormalizedSpeed { get; set; }
    internal float ReferenceFo4BendableSplineNormalizedTurbulence { get; set; }
    internal float ReferenceFo4BendableSplineDirectionX { get; set; }
    internal float ReferenceFo4BendableSplineDirectionY { get; set; }
    internal float ReferenceFo4BendableSplineDirectionRadians { get; set; }
    internal float ReferenceFo4BendableSplineAnimationSeconds { get; set; }
    internal float ReferenceFo4BendableSplinePackedTimer { get; set; }
    internal float ReferenceFo4BendableSplineMinimumSpeedWorldUnits { get; set; }
    internal float ReferenceFo4BendableSplineMaximumSpeedWorldUnits { get; set; }
    internal float ReferenceFo4BendableSplineFrequency { get; set; }
    internal int ReferenceFo4BendableSplineWindDraws { get; set; }
    internal int ReferenceFo4BendableSplineWindInstances { get; set; }
    internal float ReferenceFo4BendableSplineFlexibilityMinimum { get; set; }
    internal float ReferenceFo4BendableSplineFlexibilityMaximum { get; set; }
    internal double ReferenceStateSetupMilliseconds { get; set; }
    internal double ReferenceCullMilliseconds { get; set; } // per-REFR cylinder cull + placement-list walk
    internal double ReferenceBatchBuildMilliseconds { get; set; }
    internal double ReferenceMeshResolveMilliseconds { get; set; }
    internal double ReferenceInstanceBucketingMilliseconds { get; set; }
    internal double ReferenceBatchFinalizeMilliseconds { get; set; }
    internal double ReferenceGpuUploadMilliseconds { get; set; }
    internal double ReferenceBlendedRefreshMilliseconds { get; set; }

    /// <summary>
    ///     Coarse wall time for the complete opaque submission pass. This deliberately replaces
    ///     per-batch stopwatch reads: on dense FO76 scenes those reads ran tens of thousands of
    ///     times per frame and materially changed the frame time being measured.
    /// </summary>
    internal double ReferenceOpaqueSubmissionMilliseconds { get; set; }

    /// <summary>
    ///     Coarse wall time for all depth-writing and deferred blended submission passes recorded
    ///     against this frame's stats. Measured once per pass, never once per draw.
    /// </summary>
    internal double ReferenceBlendedSubmissionMilliseconds { get; set; }
    internal double ReferenceBlendedKeyMilliseconds { get; set; }
    internal double ReferenceBlendedSortMilliseconds { get; set; }

    // Legacy low-frequency timing remnants. Per-draw/per-batch stopwatch reads were removed after
    // CPU sampling proved that the observer cost dominated the work. Use the coarse submission
    // fields above for complete pass costs; these now cover only explicitly timed reservations/binds.
    internal double ReferenceCbUpdateMilliseconds { get; set; } // Nearest-first blended constant reservation.
    internal double ReferenceSrvBindMilliseconds { get; set; } // BindSrvIfChanged + SetCullModeIfChanged
    internal double ReferenceDrawCallMilliseconds { get; set; }

    // Live memory census (design FO76-REFS-MOTION section 4). The census is its own sliced pass after the
    // cull; these say what it cost this frame, how far it got, and what the mesh-cache readers stood on.
    /// <summary>The census slice alone (its Advance), so its budget bound is checkable; 0 when idle.</summary>
    internal double ReferenceMemoryCensusMilliseconds { get; set; }
    /// <summary>A start frame's cell collection and Begin (0 unless a census started this frame).</summary>
    internal double ReferenceMemoryCensusCollectMilliseconds { get; set; }
    /// <summary>The whole census step of this frame: coverage, collection, slice and publication.</summary>
    internal double ReferenceMemoryCensusStepMilliseconds { get; set; }
    /// <summary>Publication of a completed census into the mesh cache (0 unless published this frame).</summary>
    internal double ReferenceMemoryCensusPublishMilliseconds { get; set; }
    /// <summary>Drawn-broadphase buckets that reached the exact resolved-bounds stage (C.7); 0 on a cull hit.</summary>
    internal int ReferenceBroadphaseResolvedChecks { get; set; }
    /// <summary>Drawn-broadphase buckets admitted by their resolved bounds (C.7); 0 on a cull hit.</summary>
    internal int ReferenceBroadphaseResolvedAdmissions { get; set; }
    /// <summary>The largest resolved-bounds growth since the published census began (C.4).</summary>
    internal float ReferenceMemoryCensusBoundsGrowth { get; set; }
    /// <summary>Whether a protection set is full, which stops live eviction (C.6).</summary>
    internal bool ReferenceMemoryProtectionOverflow { get; set; }
    /// <summary>The latched overflow reported to the governor: 0 none, 1 storage, 2 protection (C.8).</summary>
    internal int ReferenceMemoryOverflowKind { get; set; }
    /// <summary>Changed asset identities seen at admission since the last publication (C.10).</summary>
    internal int ReferenceMemoryChangedIdentities { get; set; }
    /// <summary>The slice budget used this frame (0 when idle).</summary>
    internal double ReferenceMemoryCensusBudgetMilliseconds { get; set; }
    /// <summary>CensusPhase at frame end: 0 idle, 1 gathering, 2 published this frame, 3 overflowed.</summary>
    internal int ReferenceMemoryCensusPhase { get; set; }
    /// <summary>CensusCoverage the readers saw: 0 off, 1 covered, 2 to 6 the stand-in's causes.</summary>
    internal int ReferenceMemoryCensusCoverage { get; set; }
    /// <summary>CensusCancelReason of the last cancel this frame (0 none).</summary>
    internal int ReferenceMemoryCensusCancelReason { get; set; }
    /// <summary>Consecutive escaped cancels since the last publication.</summary>
    internal int ReferenceMemoryCensusEscapeStreak { get; set; }
    /// <summary>Censuses that overflowed a storage bound this frame (0 or 1).</summary>
    internal int ReferenceMemoryCensusOverflows { get; set; }
    /// <summary>Cell snapshots queried this slice; a retained snapshot's continuation does not query again.</summary>
    internal int ReferenceMemoryCensusCellsVisited { get; set; }
    /// <summary>Cells this slice visited whose placement index had to be built.</summary>
    internal int ReferenceMemoryCensusCellBakes { get; set; }
    /// <summary>Slowest cell portion of this slice, including its query when first visited.</summary>
    internal double ReferenceMemoryCensusMaxCellMilliseconds { get; set; }
    /// <summary>Cells the census in flight has gathered.</summary>
    internal int ReferenceMemoryCensusCellsDone { get; set; }
    /// <summary>Cells of the census in flight.</summary>
    internal int ReferenceMemoryCensusCellsTotal { get; set; }
    /// <summary>Placements this slice walked.</summary>
    internal int ReferenceMemoryCensusPlacementsWalked { get; set; }
    /// <summary>Source-key calls this slice made.</summary>
    internal int ReferenceMemoryCensusSourceKeyCalls { get; set; }
    /// <summary>Placements included so far (the census total on a published frame).</summary>
    internal int ReferenceMemoryCensusPlacements { get; set; }
    /// <summary>Distinct model paths of the census.</summary>
    internal int ReferenceMemoryCensusDistinctPaths { get; set; }
    /// <summary>Distinct admission keys of the census.</summary>
    internal int ReferenceMemoryCensusDistinctIdentities { get; set; }
    /// <summary>Frames the census in flight has advanced.</summary>
    internal int ReferenceMemoryCensusGatherFrames { get; set; }
    /// <summary>This thread's allocated bytes across the census step.</summary>
    internal long ReferenceMemoryCensusThreadAllocatedBytes { get; set; }
    /// <summary>Process gen0 collections across the census step.</summary>
    internal int ReferenceMemoryCensusGcGen0 { get; set; }
    /// <summary>Process gen1 collections across the census step.</summary>
    internal int ReferenceMemoryCensusGcGen1 { get; set; }
    /// <summary>Process gen2 collections across the census step.</summary>
    internal int ReferenceMemoryCensusGcGen2 { get; set; }
    /// <summary>Chebyshev camera offset from the published census origin, -1 without one.</summary>
    internal float ReferenceMemoryCensusOffset { get; set; } = -1f;
    /// <summary>Per-axis slack of the published census, 0 without one.</summary>
    internal float ReferenceMemoryCensusSlack { get; set; }
    /// <summary>The mesh cache's demand generation.</summary>
    internal long ReferenceMemoryCensusGeneration { get; set; }
    /// <summary>Frames of the current stand-in (0 when covered).</summary>
    internal int ReferenceMemoryStandInFrames { get; set; }
    /// <summary>Age of the current stand-in (0 when covered).</summary>
    internal double ReferenceMemoryStandInMilliseconds { get; set; }
    /// <summary>Live insertions refused on the stand-in this frame.</summary>
    internal int ReferenceMemoryStandInLruRefusals { get; set; }
    /// <summary>Live admissions declined by a budget on the stand-in this frame.</summary>
    internal int ReferenceMemoryStandInBudgetRefusals { get; set; }
    /// <summary>Decode path of the last insertion refused on the stand-in this frame, or null.</summary>
    internal string? ReferenceMemoryStandInLastRefusedPath { get; set; }
    /// <summary>Evictions chosen by the stand-in rule this frame.</summary>
    internal int ReferenceMemoryStandInEvictions { get; set; }
    /// <summary>Keys requested since coverage was lost (the stand-in request set).</summary>
    internal int ReferenceMemoryStandInRequestedKeys { get; set; }
    /// <summary>Whether the stand-in request set reached its bound.</summary>
    internal bool ReferenceMemoryStandInRequestedOverflow { get; set; }
    /// <summary>RetainPublishedMeshesForRecording.</summary>
    internal double ReferenceMeshPinRetainMilliseconds { get; set; }
    /// <summary>UpdateLiveParticleFrames.</summary>
    internal double ReferenceParticleFramesMilliseconds { get; set; }
    /// <summary>The CPU skinner's per-frame tick.</summary>
    internal double ReferenceSkinningTickMilliseconds { get; set; }
    /// <summary>PublishMemoryDemandForFrame (outside CpuFrameMilliseconds, inside the stage's frame time).</summary>
    internal double ReferenceMemoryDemandPublishMilliseconds { get; set; }
    /// <summary>
    ///     CpuFrameMilliseconds less state, cull, the whole census step, batch build, blended refresh, the pin,
    ///     particle and skinning timers and the inline submissions recorded by then.
    /// </summary>
    internal double ReferenceUnattributedMilliseconds { get; set; }

    /// <summary>Adds triangles submitted to one sun-shadow cascade (0 to 3).</summary>
    internal void AddReferenceShadowTriangles(int cascade, long triangles)
    {
        switch (cascade)
        {
            case 0:
                ReferenceShadowTrianglesC0 += triangles;
                break;
            case 1:
                ReferenceShadowTrianglesC1 += triangles;
                break;
            case 2:
                ReferenceShadowTrianglesC2 += triangles;
                break;
            case 3:
                ReferenceShadowTrianglesC3 += triangles;
                break;
        }
    }

    internal void Reset()
    {
        VisibleCandidates = 0;
        TerrainDraws = 0;
        TerrainQuadrantDraws = 0;
        TerrainFrustumCullingActive = false;
        TerrainFrustumRejected = 0;
        TerrainDrawsTruncated = 0;
        CellsEvictedForBudget = 0;
        NewUploads = 0;
        TerrainCellsPending = 0;
        TerrainDemandIncomplete = false;
        TerrainClipmapLevelsPending = 0;
        NewPreUploads = 0;
        TextureCacheMisses = 0;
        TextureCompressedUploads = 0;
        TextureRgbaFallbackUploads = 0;
        TextureQueuedResolves = 0;
        TextureActiveResolves = 0;
        TexturePendingResolves = 0;
        TexturePendingUploads = 0;
        WaterDraws = 0;
        WaterPipeline = null;
        WaterTechnique = null;
        WaterMapPaths = [];
        WaterMapRoles = [];
        WaterMapResolved = [];
        WaterAnimationFrame = -1;
        WaterAnimationFps = 0f;
        WaterAnimationSeconds = 0f;
        WaterNoisePrepassUsed = false;
        WaterTelemetryUnavailableReason = null;
        WaterStreamEntries = 0;
        WaterStreamRuns = 0;
        WaterStreamNoisePrepasses = 0;
        WaterNoiseSlotOverflows = 0;
        WaterStreamDroppedEntries = 0;
        WireframeDraws = 0;
        CpuFrameMilliseconds = 0;
        StateSetupMilliseconds = 0;
        VisibleGatherMilliseconds = 0;
        VisibleSortMilliseconds = 0;
        DrawLoopMilliseconds = 0;
        MeshBuildUploadMilliseconds = 0;
        NeighborPreUploadMilliseconds = 0;
        QuadrantDrawMilliseconds = 0;
        InstanceBuildMilliseconds = 0;
        GpuUploadMilliseconds = 0;
        DrawCallMilliseconds = 0;
        ResourceResizeMilliseconds = 0;
        ReferenceCellsVisited = 0;
        ReferenceCandidates = 0;
        ReferenceCulled = 0;
        ReferenceCulledHidden = 0;
        ReferenceCulledReach = 0;
        ReferenceCulledFrustum = 0;
        ReferenceShadowOnlyCasters = 0;
        ReferenceCullCacheHit = false;
        ReferenceCullCacheVeto = 0;
        ReferenceBatchesReused = false;
        ReferenceBatchReuseBlocker = 0;
        ReferenceBatchBuildInProgress = false;
        ReferenceCullRefreshPending = false;
        ReferenceBatchBuildIncrementalAdvanced = false;
        ReferenceBatchBuildPublished = false;
        ReferenceBatchBuildSynchronousFallback = false;
        ReferenceBatchBuildTrigger = 0;
        ReferenceBatchBuildPhase = 0;
        ReferenceBatchBuildProcessed = 0;
        ReferenceBatchBuildTotal = 0;
        ReferenceBatchBuildBudgetMilliseconds = 0;
        ReferencePoseRefreshStarted = false;
        ReferencePoseRefreshUnneeded = false;
        ReferencePublishedEnvelopeLeft = false;
        ReferenceStagedBuildFinishedEarly = false;
        ReferencePassAbandoned = false;
        ReferenceDiscardedBuildTrigger = 0;
        ReferenceStagedBuildMismatch = 0;
        ReferencePublishedBuildFrames = 0;
        ReferencePublishedSlackLeft = 0;
        ReferencePoseRefreshEstimateMilliseconds = 0;
        ReferencePoseRefreshExitMilliseconds = -1.0;
        ReferenceShadowCascadePrefixState = 0;
        ReferenceMeshMissing = 0;
        ReferenceShadowMeshMissing = 0;
        ReferenceTexturePending = 0;
        ReferenceDrawn = 0;
        ReferenceSubmeshDraws = 0;
        ReferenceSrvBinds = 0;
        ReferenceCullModeFlips = 0;
        ReferenceMeshCacheMisses = 0;
        ReferenceDecodeRequests = 0;
        ReferenceQueuedDecodes = 0;
        ReferenceDecodeStarts = 0;
        ReferenceActiveDecodes = 0;
        ReferenceCpuDecodedMeshCacheHits = 0;
        ReferenceCpuDecodedMeshCacheMisses = 0;
        ReferenceCpuDecodedMeshNegativeHits = 0;
        ReferenceGpuUploads = 0;
        ReferenceMeshMaterializationFailures = 0;
        ReferenceMeshMaterializationRetriesPending = 0;
        ReferenceUploadByteBudgetDeferrals = 0;
        ReferenceCompressedTextureUploads = 0;
        ReferenceRgbaTextureUploads = 0;
        ReferenceTextureQueuedResolves = 0;
        ReferenceTextureActiveResolves = 0;
        ReferenceTexturePendingResolves = 0;
        ReferenceTexturePendingUploads = 0;
        ReferenceTextureLevelsPending = false;
        ReferenceBatches = 0;
        ReferenceInstances = 0;
        ReferenceInstancedDraws = 0;
        ReferenceOpaqueActiveDraws = 0;
        ReferenceOpaqueSurvivingDraws = 0;
        ReferenceOpaquePsoTransitions = 0;
        ReferenceOpaqueUniquePsos = 0;
        ReferenceOpaqueOrdinaryDraws = 0;
        ReferenceOpaqueDecalDraws = 0;
        ReferenceOpaqueGrassCutoutDraws = 0;
        ReferenceOpaqueGrassDepthWriteDraws = 0;
        ReferenceOpaqueIndirectActive = false;
        ReferenceOpaqueDirectDraws = 0;
        ReferenceOpaqueIndirectDraws = 0;
        ReferenceOpaqueIndirectExecuteCalls = 0;
        ReferenceBlendedIndirectDraws = 0;
        ReferenceBlendedIndirectExecuteCalls = 0;
        ReferenceBlendedStaticServedDraws = 0;
        ReferenceBlendedStaticRewrittenBlocks = 0;
        ReferenceBlendedStaticLiveSlots = 0;
        ReferenceBlendedStaticOriginPatches = 0;
        ReferenceBlendedStaticAssignmentMilliseconds = 0;
        ReferenceBlendedStaticHintedDraws = 0;
        ReferenceBlendedStaticLookedUpDraws = 0;
        ReferenceOpaqueIndirectArgumentBytes = 0;
        ReferenceOpaqueIndirectFallbackReason = 0;
        ReferenceOpaqueFrontToBackActive = false;
        ReferenceOpaqueFrontToBackBatches = 0;
        ReferenceOpaqueFrontToBackInstances = 0;
        ReferenceOpaqueFrontToBackFallbackReason = 0;
        ReferenceModernStandardShaderActive = false;
        ReferenceModernStandardBatches = 0;
        ReferenceModernStandardInstances = 0;
        ReferenceStaticOpaquePacketActive = false;
        ReferenceStaticOpaquePacketHit = false;
        ReferenceStaticOpaquePacketBatches = 0;
        ReferenceStaticOpaquePacketInstances = 0;
        ReferenceStaticOpaquePacketRuns = 0;
        ReferenceStaticOpaquePacketBytes = 0;
        ReferenceStaticOpaquePacketBuildMilliseconds = 0;
        ReferenceStaticOpaquePacketSavedMatrixBytes = 0;
        ReferenceStaticOpaquePacketSavedConstantBytes = 0;
        ReferenceStaticOpaquePacketSavedArgumentBytes = 0;
        ReferenceStaticOpaquePacketFallbackReason = 0;
        ReferenceStarfieldStacks = 0;
        ReferenceStarfieldStacksTruncated = 0;
        ReferenceBlendedSortCandidates = 0;
        ReferenceBlendedDraws = 0;
        ReferenceFnvSls1009Draws = 0;
        ReferenceFnvSls1009Instances = 0;
        ReferenceFnvSls1013Draws = 0;
        ReferenceFnvSls1013Instances = 0;
        ReferencePlacedLightCount = 0;
        ReferencePlacedLightTileBuildMilliseconds = 0;
        ReferencePlacedLightTileCount = 0;
        ReferencePlacedLightTileUploadBytes = 0;
        ReferencePlacedLightTileAverageLights = 0;
        ReferencePlacedLightTileMaxLights = 0;
        ReferencePlacedLightTileEmptyPercent = 0;
        ReferencePlacedLightTileFallbackReason = null;
        ReferenceFnvClassicBasicLightingEnabled = false;
        ReferenceFnvClassicBasicFallbackDraws = 0;
        ReferenceFnvClassicBasicFallbackInstances = 0;
        ReferenceFnvClassicBasicFallbackReason = null;
        ReferenceFnvActiveAdtBaseDraws = 0;
        ReferenceFnvActiveAdtBaseInstances = 0;
        ReferenceFnvActiveAdtBaseVertexColorDraws = 0;
        ReferenceFnvActiveAdtBaseVertexColorInstances = 0;
        ReferenceFnvActiveAdtBaseEnabled = false;
        ReferenceFnvActiveAdtBaseFallbackDraws = 0;
        ReferenceFnvActiveAdtBaseFallbackInstances = 0;
        ReferenceFnvActiveAdtBaseFallbackReason = null;
        ReferenceSceneDepthBlendedDraws = 0;
        ReferenceSoftParticleDraws = 0;
        ReferenceSoftParticleAuthoredDraws = 0;
        ReferenceSoftParticleFallbackDraws = 0;
        ReferenceSoftParticleDepthSampleCount = 0;
        ReferenceMaterialAlphaControllerDraws = 0;
        ReferenceMaterialAlphaControllerMinimum = 0f;
        ReferenceMaterialAlphaControllerMaximum = 0f;
        ReferenceLiveParticleOwners = 0;
        ReferenceLiveParticleParticles = 0;
        ReferenceLiveParticleDraws = 0;
        ReferenceLiveParticleFallbacks = 0;
        ReferenceLiveParticleUploadBytes = 0;
        ReferenceLiveParticleUvFrame = -1;
        ReferenceLiveParticleAtlasFrameCount = 0;
        ReferenceLiveParticleAuthoredCapacity = 0;
        ReferenceParticleRenderedCount = 0;
        ReferenceParticleSystems = [];
        ReferenceSpeedTreeWindStrength = 0f;
        ReferenceSpeedTreeRockAmount = 0f;
        ReferenceSpeedTreeRockPhase = 0f;
        ReferenceSpeedTreeRustleAmount = 0f;
        ReferenceSpeedTreeRustlePhase = 0f;
        ReferenceSpeedTreeAnimationSeconds = 0f;
        ReferenceSpeedTreeRuntimeLodEnabled = false;
        ReferenceSpeedTreeBranchInstances = 0;
        ReferenceSpeedTreeLeafInstances = 0;
        ReferenceSpeedTreeBillboardInstances = 0;
        ReferenceSpeedTreeMinimumLod = -1;
        ReferenceSpeedTreeMaximumLod = -1;
        ReferenceTallGrassWindSupported = false;
        ReferenceTallGrassAnimationsEnabled = false;
        ReferenceTallGrassNormalizedStrength = 0f;
        ReferenceTallGrassMagnitudeWorldUnits = 0f;
        ReferenceTallGrassDirectionX = 0f;
        ReferenceTallGrassDirectionY = 0f;
        ReferenceTallGrassAnimationSeconds = 0f;
        ReferenceTallGrassInstancedDraws = 0;
        ReferenceTallGrassInstancedInstances = 0;
        ReferenceTallGrassDirectDraws = 0;
        ReferenceTallGrassDirectInstances = 0;
        ReferenceTallGrassShadowDraws = 0;
        ReferenceTallGrassShadowInstances = 0;
        ReferenceShadowTrianglesC0 = 0;
        ReferenceShadowTrianglesC1 = 0;
        ReferenceShadowTrianglesC2 = 0;
        ReferenceShadowTrianglesC3 = 0;
        ReferenceTallGrassWaveMultiplierMinimum = 0f;
        ReferenceTallGrassWaveMultiplierMaximum = 0f;
        ReferenceTallGrassWaveMultiplierDistinctCount = 0;
        ReferenceTallGrassTemporalPhaseRadiansMinimum = 0f;
        ReferenceTallGrassTemporalPhaseRadiansMaximum = 0f;
        ReferenceFo4BendableSplineWindSupported = false;
        ReferenceFo4BendableSplineAnimationsEnabled = false;
        ReferenceFo4BendableSplineNormalizedSpeed = 0f;
        ReferenceFo4BendableSplineNormalizedTurbulence = 0f;
        ReferenceFo4BendableSplineDirectionX = 0f;
        ReferenceFo4BendableSplineDirectionY = 0f;
        ReferenceFo4BendableSplineDirectionRadians = 0f;
        ReferenceFo4BendableSplineAnimationSeconds = 0f;
        ReferenceFo4BendableSplinePackedTimer = 0f;
        ReferenceFo4BendableSplineMinimumSpeedWorldUnits = 0f;
        ReferenceFo4BendableSplineMaximumSpeedWorldUnits = 0f;
        ReferenceFo4BendableSplineFrequency = 0f;
        ReferenceFo4BendableSplineWindDraws = 0;
        ReferenceFo4BendableSplineWindInstances = 0;
        ReferenceFo4BendableSplineFlexibilityMinimum = 0f;
        ReferenceFo4BendableSplineFlexibilityMaximum = 0f;
        ReferenceStateSetupMilliseconds = 0;
        ReferenceCullMilliseconds = 0;
        ReferenceBatchBuildMilliseconds = 0;
        ReferenceMeshResolveMilliseconds = 0;
        ReferenceInstanceBucketingMilliseconds = 0;
        ReferenceBatchFinalizeMilliseconds = 0;
        ReferenceGpuUploadMilliseconds = 0;
        ReferenceBlendedRefreshMilliseconds = 0;
        ReferenceOpaqueSubmissionMilliseconds = 0;
        ReferenceBlendedSubmissionMilliseconds = 0;
        ReferenceBlendedKeyMilliseconds = 0;
        ReferenceBlendedSortMilliseconds = 0;
        ReferenceCbUpdateMilliseconds = 0;
        ReferenceSrvBindMilliseconds = 0;
        ReferenceDrawCallMilliseconds = 0;
        ReferenceMemoryCensusMilliseconds = 0;
        ReferenceMemoryCensusCollectMilliseconds = 0;
        ReferenceMemoryCensusStepMilliseconds = 0;
        ReferenceMemoryCensusPublishMilliseconds = 0;
        ReferenceBroadphaseResolvedChecks = 0;
        ReferenceBroadphaseResolvedAdmissions = 0;
        ReferenceMemoryCensusBoundsGrowth = 0f;
        ReferenceMemoryProtectionOverflow = false;
        ReferenceMemoryOverflowKind = 0;
        ReferenceMemoryChangedIdentities = 0;
        ReferenceMemoryCensusBudgetMilliseconds = 0;
        ReferenceMemoryCensusPhase = 0;
        ReferenceMemoryCensusCoverage = 0;
        ReferenceMemoryCensusCancelReason = 0;
        ReferenceMemoryCensusEscapeStreak = 0;
        ReferenceMemoryCensusOverflows = 0;
        ReferenceMemoryCensusCellsVisited = 0;
        ReferenceMemoryCensusCellBakes = 0;
        ReferenceMemoryCensusMaxCellMilliseconds = 0;
        ReferenceMemoryCensusCellsDone = 0;
        ReferenceMemoryCensusCellsTotal = 0;
        ReferenceMemoryCensusPlacementsWalked = 0;
        ReferenceMemoryCensusSourceKeyCalls = 0;
        ReferenceMemoryCensusPlacements = 0;
        ReferenceMemoryCensusDistinctPaths = 0;
        ReferenceMemoryCensusDistinctIdentities = 0;
        ReferenceMemoryCensusGatherFrames = 0;
        ReferenceMemoryCensusThreadAllocatedBytes = 0;
        ReferenceMemoryCensusGcGen0 = 0;
        ReferenceMemoryCensusGcGen1 = 0;
        ReferenceMemoryCensusGcGen2 = 0;
        ReferenceMemoryCensusOffset = -1f;
        ReferenceMemoryCensusSlack = 0f;
        ReferenceMemoryCensusGeneration = 0;
        ReferenceMemoryStandInFrames = 0;
        ReferenceMemoryStandInMilliseconds = 0;
        ReferenceMemoryStandInLruRefusals = 0;
        ReferenceMemoryStandInBudgetRefusals = 0;
        ReferenceMemoryStandInLastRefusedPath = null;
        ReferenceMemoryStandInEvictions = 0;
        ReferenceMemoryStandInRequestedKeys = 0;
        ReferenceMemoryStandInRequestedOverflow = false;
        ReferenceMeshPinRetainMilliseconds = 0;
        ReferenceParticleFramesMilliseconds = 0;
        ReferenceSkinningTickMilliseconds = 0;
        ReferenceMemoryDemandPublishMilliseconds = 0;
        ReferenceUnattributedMilliseconds = 0;
    }

    internal WorldRenderStats Snapshot()
    {
        return new WorldRenderStats
        {
            VisibleCandidates = VisibleCandidates,
            CellsEvictedForBudget = CellsEvictedForBudget,
            TerrainDraws = TerrainDraws,
            TerrainQuadrantDraws = TerrainQuadrantDraws,
            TerrainFrustumCullingActive = TerrainFrustumCullingActive,
            TerrainFrustumRejected = TerrainFrustumRejected,
            TerrainDrawsTruncated = TerrainDrawsTruncated,
            NewUploads = NewUploads,
            TerrainCellsPending = TerrainCellsPending,
            TerrainDemandIncomplete = TerrainDemandIncomplete,
            TerrainClipmapLevelsPending = TerrainClipmapLevelsPending,
            NewPreUploads = NewPreUploads,
            TextureCacheMisses = TextureCacheMisses,
            TextureCompressedUploads = TextureCompressedUploads,
            TextureRgbaFallbackUploads = TextureRgbaFallbackUploads,
            TextureQueuedResolves = TextureQueuedResolves,
            TextureActiveResolves = TextureActiveResolves,
            TexturePendingResolves = TexturePendingResolves,
            TexturePendingUploads = TexturePendingUploads,
            WaterDraws = WaterDraws,
            WaterPipeline = WaterPipeline,
            WaterTechnique = WaterTechnique,
            WaterMapPaths = WaterMapPaths.ToArray(),
            WaterMapRoles = WaterMapRoles.ToArray(),
            WaterMapResolved = WaterMapResolved.ToArray(),
            WaterAnimationFrame = WaterAnimationFrame,
            WaterAnimationFps = WaterAnimationFps,
            WaterAnimationSeconds = WaterAnimationSeconds,
            WaterNoisePrepassUsed = WaterNoisePrepassUsed,
            WaterTelemetryUnavailableReason = WaterTelemetryUnavailableReason,
            WaterStreamEntries = WaterStreamEntries,
            WaterStreamRuns = WaterStreamRuns,
            WaterStreamNoisePrepasses = WaterStreamNoisePrepasses,
            WaterNoiseSlotOverflows = WaterNoiseSlotOverflows,
            WaterStreamDroppedEntries = WaterStreamDroppedEntries,
            WireframeDraws = WireframeDraws,
            CpuFrameMilliseconds = CpuFrameMilliseconds,
            StateSetupMilliseconds = StateSetupMilliseconds,
            VisibleGatherMilliseconds = VisibleGatherMilliseconds,
            VisibleSortMilliseconds = VisibleSortMilliseconds,
            DrawLoopMilliseconds = DrawLoopMilliseconds,
            MeshBuildUploadMilliseconds = MeshBuildUploadMilliseconds,
            NeighborPreUploadMilliseconds = NeighborPreUploadMilliseconds,
            QuadrantDrawMilliseconds = QuadrantDrawMilliseconds,
            InstanceBuildMilliseconds = InstanceBuildMilliseconds,
            GpuUploadMilliseconds = GpuUploadMilliseconds,
            DrawCallMilliseconds = DrawCallMilliseconds,
            ResourceResizeMilliseconds = ResourceResizeMilliseconds,
            ReferenceCellsVisited = ReferenceCellsVisited,
            ReferenceCandidates = ReferenceCandidates,
            ReferenceCulled = ReferenceCulled,
            ReferenceCulledHidden = ReferenceCulledHidden,
            ReferenceCulledReach = ReferenceCulledReach,
            ReferenceCulledFrustum = ReferenceCulledFrustum,
            ReferenceShadowOnlyCasters = ReferenceShadowOnlyCasters,
            ReferenceCullCacheHit = ReferenceCullCacheHit,
            ReferenceCullCacheVeto = ReferenceCullCacheVeto,
            ReferenceBatchesReused = ReferenceBatchesReused,
            ReferenceBatchReuseBlocker = ReferenceBatchReuseBlocker,
            ReferenceBatchBuildInProgress = ReferenceBatchBuildInProgress,
            ReferenceCullRefreshPending = ReferenceCullRefreshPending,
            ReferenceBatchBuildIncrementalAdvanced = ReferenceBatchBuildIncrementalAdvanced,
            ReferenceBatchBuildPublished = ReferenceBatchBuildPublished,
            ReferenceBatchBuildSynchronousFallback = ReferenceBatchBuildSynchronousFallback,
            ReferenceBatchBuildTrigger = ReferenceBatchBuildTrigger,
            ReferenceBatchBuildPhase = ReferenceBatchBuildPhase,
            ReferenceBatchBuildProcessed = ReferenceBatchBuildProcessed,
            ReferenceBatchBuildTotal = ReferenceBatchBuildTotal,
            ReferenceBatchBuildBudgetMilliseconds = ReferenceBatchBuildBudgetMilliseconds,
            ReferencePoseRefreshStarted = ReferencePoseRefreshStarted,
            ReferencePoseRefreshUnneeded = ReferencePoseRefreshUnneeded,
            ReferencePublishedEnvelopeLeft = ReferencePublishedEnvelopeLeft,
            ReferenceStagedBuildFinishedEarly = ReferenceStagedBuildFinishedEarly,
            ReferencePassAbandoned = ReferencePassAbandoned,
            ReferenceDiscardedBuildTrigger = ReferenceDiscardedBuildTrigger,
            ReferenceStagedBuildMismatch = ReferenceStagedBuildMismatch,
            ReferencePublishedBuildFrames = ReferencePublishedBuildFrames,
            ReferencePublishedSlackLeft = ReferencePublishedSlackLeft,
            ReferencePoseRefreshEstimateMilliseconds = ReferencePoseRefreshEstimateMilliseconds,
            ReferencePoseRefreshExitMilliseconds = ReferencePoseRefreshExitMilliseconds,
            ReferenceShadowCascadePrefixState = ReferenceShadowCascadePrefixState,
            ReferenceMeshMissing = ReferenceMeshMissing,
            ReferenceShadowMeshMissing = ReferenceShadowMeshMissing,
            ReferenceTexturePending = ReferenceTexturePending,
            ReferenceDrawn = ReferenceDrawn,
            ReferenceSubmeshDraws = ReferenceSubmeshDraws,
            ReferenceSrvBinds = ReferenceSrvBinds,
            ReferenceCullModeFlips = ReferenceCullModeFlips,
            ReferenceMeshCacheMisses = ReferenceMeshCacheMisses,
            ReferenceDecodeRequests = ReferenceDecodeRequests,
            ReferenceQueuedDecodes = ReferenceQueuedDecodes,
            ReferenceDecodeStarts = ReferenceDecodeStarts,
            ReferenceActiveDecodes = ReferenceActiveDecodes,
            ReferenceCpuDecodedMeshCacheHits = ReferenceCpuDecodedMeshCacheHits,
            ReferenceCpuDecodedMeshCacheMisses = ReferenceCpuDecodedMeshCacheMisses,
            ReferenceCpuDecodedMeshNegativeHits = ReferenceCpuDecodedMeshNegativeHits,
            ReferenceGpuUploads = ReferenceGpuUploads,
            ReferenceMeshMaterializationFailures = ReferenceMeshMaterializationFailures,
            ReferenceMeshMaterializationRetriesPending = ReferenceMeshMaterializationRetriesPending,
            ReferenceUploadByteBudgetDeferrals = ReferenceUploadByteBudgetDeferrals,
            ReferenceCompressedTextureUploads = ReferenceCompressedTextureUploads,
            ReferenceRgbaTextureUploads = ReferenceRgbaTextureUploads,
            ReferenceTextureQueuedResolves = ReferenceTextureQueuedResolves,
            ReferenceTextureActiveResolves = ReferenceTextureActiveResolves,
            ReferenceTexturePendingResolves = ReferenceTexturePendingResolves,
            ReferenceTexturePendingUploads = ReferenceTexturePendingUploads,
            ReferenceTextureLevelsPending = ReferenceTextureLevelsPending,
            ReferenceBatches = ReferenceBatches,
            ReferenceInstances = ReferenceInstances,
            ReferenceInstancedDraws = ReferenceInstancedDraws,
            ReferenceOpaqueActiveDraws = ReferenceOpaqueActiveDraws,
            ReferenceOpaqueSurvivingDraws = ReferenceOpaqueSurvivingDraws,
            ReferenceOpaquePsoTransitions = ReferenceOpaquePsoTransitions,
            ReferenceOpaqueUniquePsos = ReferenceOpaqueUniquePsos,
            ReferenceOpaqueOrdinaryDraws = ReferenceOpaqueOrdinaryDraws,
            ReferenceOpaqueDecalDraws = ReferenceOpaqueDecalDraws,
            ReferenceOpaqueGrassCutoutDraws = ReferenceOpaqueGrassCutoutDraws,
            ReferenceOpaqueGrassDepthWriteDraws = ReferenceOpaqueGrassDepthWriteDraws,
            ReferenceOpaqueIndirectActive = ReferenceOpaqueIndirectActive,
            ReferenceOpaqueDirectDraws = ReferenceOpaqueDirectDraws,
            ReferenceOpaqueIndirectDraws = ReferenceOpaqueIndirectDraws,
            ReferenceOpaqueIndirectExecuteCalls = ReferenceOpaqueIndirectExecuteCalls,
            ReferenceBlendedIndirectDraws = ReferenceBlendedIndirectDraws,
            ReferenceBlendedIndirectExecuteCalls = ReferenceBlendedIndirectExecuteCalls,
            ReferenceBlendedStaticServedDraws = ReferenceBlendedStaticServedDraws,
            ReferenceBlendedStaticRewrittenBlocks = ReferenceBlendedStaticRewrittenBlocks,
            ReferenceBlendedStaticLiveSlots = ReferenceBlendedStaticLiveSlots,
            ReferenceBlendedStaticOriginPatches = ReferenceBlendedStaticOriginPatches,
            ReferenceBlendedStaticAssignmentMilliseconds = ReferenceBlendedStaticAssignmentMilliseconds,
            ReferenceBlendedStaticHintedDraws = ReferenceBlendedStaticHintedDraws,
            ReferenceBlendedStaticLookedUpDraws = ReferenceBlendedStaticLookedUpDraws,
            ReferenceOpaqueIndirectArgumentBytes = ReferenceOpaqueIndirectArgumentBytes,
            ReferenceOpaqueIndirectFallbackReason = ReferenceOpaqueIndirectFallbackReason,
            ReferenceOpaqueFrontToBackActive = ReferenceOpaqueFrontToBackActive,
            ReferenceOpaqueFrontToBackBatches = ReferenceOpaqueFrontToBackBatches,
            ReferenceOpaqueFrontToBackInstances = ReferenceOpaqueFrontToBackInstances,
            ReferenceOpaqueFrontToBackFallbackReason = ReferenceOpaqueFrontToBackFallbackReason,
            ReferenceModernStandardShaderActive = ReferenceModernStandardShaderActive,
            ReferenceModernStandardBatches = ReferenceModernStandardBatches,
            ReferenceModernStandardInstances = ReferenceModernStandardInstances,
            ReferenceStaticOpaquePacketActive = ReferenceStaticOpaquePacketActive,
            ReferenceStaticOpaquePacketHit = ReferenceStaticOpaquePacketHit,
            ReferenceStaticOpaquePacketBatches = ReferenceStaticOpaquePacketBatches,
            ReferenceStaticOpaquePacketInstances = ReferenceStaticOpaquePacketInstances,
            ReferenceStaticOpaquePacketRuns = ReferenceStaticOpaquePacketRuns,
            ReferenceStaticOpaquePacketBytes = ReferenceStaticOpaquePacketBytes,
            ReferenceStaticOpaquePacketBuildMilliseconds = ReferenceStaticOpaquePacketBuildMilliseconds,
            ReferenceStaticOpaquePacketSavedMatrixBytes = ReferenceStaticOpaquePacketSavedMatrixBytes,
            ReferenceStaticOpaquePacketSavedConstantBytes = ReferenceStaticOpaquePacketSavedConstantBytes,
            ReferenceStaticOpaquePacketSavedArgumentBytes = ReferenceStaticOpaquePacketSavedArgumentBytes,
            ReferenceStaticOpaquePacketFallbackReason = ReferenceStaticOpaquePacketFallbackReason,
            ReferenceStarfieldStacks = ReferenceStarfieldStacks,
            ReferenceStarfieldStacksTruncated = ReferenceStarfieldStacksTruncated,
            ReferenceBlendedSortCandidates = ReferenceBlendedSortCandidates,
            ReferenceBlendedDraws = ReferenceBlendedDraws,
            ReferenceFnvSls1009Draws = ReferenceFnvSls1009Draws,
            ReferenceFnvSls1009Instances = ReferenceFnvSls1009Instances,
            ReferenceFnvSls1013Draws = ReferenceFnvSls1013Draws,
            ReferenceFnvSls1013Instances = ReferenceFnvSls1013Instances,
            ReferencePlacedLightCount = ReferencePlacedLightCount,
            ReferencePlacedLightTileBuildMilliseconds = ReferencePlacedLightTileBuildMilliseconds,
            ReferencePlacedLightTileCount = ReferencePlacedLightTileCount,
            ReferencePlacedLightTileUploadBytes = ReferencePlacedLightTileUploadBytes,
            ReferencePlacedLightTileAverageLights = ReferencePlacedLightTileAverageLights,
            ReferencePlacedLightTileMaxLights = ReferencePlacedLightTileMaxLights,
            ReferencePlacedLightTileEmptyPercent = ReferencePlacedLightTileEmptyPercent,
            ReferencePlacedLightTileFallbackReason = ReferencePlacedLightTileFallbackReason,
            ReferenceFnvClassicBasicLightingEnabled = ReferenceFnvClassicBasicLightingEnabled,
            ReferenceFnvClassicBasicFallbackDraws = ReferenceFnvClassicBasicFallbackDraws,
            ReferenceFnvClassicBasicFallbackInstances = ReferenceFnvClassicBasicFallbackInstances,
            ReferenceFnvClassicBasicFallbackReason = ReferenceFnvClassicBasicFallbackReason,
            ReferenceFnvActiveAdtBaseDraws = ReferenceFnvActiveAdtBaseDraws,
            ReferenceFnvActiveAdtBaseInstances = ReferenceFnvActiveAdtBaseInstances,
            ReferenceFnvActiveAdtBaseVertexColorDraws = ReferenceFnvActiveAdtBaseVertexColorDraws,
            ReferenceFnvActiveAdtBaseVertexColorInstances = ReferenceFnvActiveAdtBaseVertexColorInstances,
            ReferenceFnvActiveAdtBaseEnabled = ReferenceFnvActiveAdtBaseEnabled,
            ReferenceFnvActiveAdtBaseFallbackDraws = ReferenceFnvActiveAdtBaseFallbackDraws,
            ReferenceFnvActiveAdtBaseFallbackInstances = ReferenceFnvActiveAdtBaseFallbackInstances,
            ReferenceFnvActiveAdtBaseFallbackReason = ReferenceFnvActiveAdtBaseFallbackReason,
            ReferenceSceneDepthBlendedDraws = ReferenceSceneDepthBlendedDraws,
            ReferenceSoftParticleDraws = ReferenceSoftParticleDraws,
            ReferenceSoftParticleAuthoredDraws = ReferenceSoftParticleAuthoredDraws,
            ReferenceSoftParticleFallbackDraws = ReferenceSoftParticleFallbackDraws,
            ReferenceSoftParticleDepthSampleCount = ReferenceSoftParticleDepthSampleCount,
            ReferenceMaterialAlphaControllerDraws = ReferenceMaterialAlphaControllerDraws,
            ReferenceMaterialAlphaControllerMinimum = ReferenceMaterialAlphaControllerMinimum,
            ReferenceMaterialAlphaControllerMaximum = ReferenceMaterialAlphaControllerMaximum,
            ReferenceLiveParticleOwners = ReferenceLiveParticleOwners,
            ReferenceLiveParticleParticles = ReferenceLiveParticleParticles,
            ReferenceLiveParticleDraws = ReferenceLiveParticleDraws,
            ReferenceLiveParticleFallbacks = ReferenceLiveParticleFallbacks,
            ReferenceLiveParticleUploadBytes = ReferenceLiveParticleUploadBytes,
            ReferenceLiveParticleUvFrame = ReferenceLiveParticleUvFrame,
            ReferenceLiveParticleAtlasFrameCount = ReferenceLiveParticleAtlasFrameCount,
            ReferenceLiveParticleAuthoredCapacity = ReferenceLiveParticleAuthoredCapacity,
            ReferenceParticleRenderedCount = ReferenceParticleRenderedCount,
            ReferenceParticleSystems = ReferenceParticleSystems.ToArray(),
            ReferenceSpeedTreeWindStrength = ReferenceSpeedTreeWindStrength,
            ReferenceSpeedTreeRockAmount = ReferenceSpeedTreeRockAmount,
            ReferenceSpeedTreeRockPhase = ReferenceSpeedTreeRockPhase,
            ReferenceSpeedTreeRustleAmount = ReferenceSpeedTreeRustleAmount,
            ReferenceSpeedTreeRustlePhase = ReferenceSpeedTreeRustlePhase,
            ReferenceSpeedTreeAnimationSeconds = ReferenceSpeedTreeAnimationSeconds,
            ReferenceSpeedTreeRuntimeLodEnabled = ReferenceSpeedTreeRuntimeLodEnabled,
            ReferenceSpeedTreeBranchInstances = ReferenceSpeedTreeBranchInstances,
            ReferenceSpeedTreeLeafInstances = ReferenceSpeedTreeLeafInstances,
            ReferenceSpeedTreeBillboardInstances = ReferenceSpeedTreeBillboardInstances,
            ReferenceSpeedTreeMinimumLod = ReferenceSpeedTreeMinimumLod,
            ReferenceSpeedTreeMaximumLod = ReferenceSpeedTreeMaximumLod,
            ReferenceTallGrassWindSupported = ReferenceTallGrassWindSupported,
            ReferenceTallGrassAnimationsEnabled = ReferenceTallGrassAnimationsEnabled,
            ReferenceTallGrassNormalizedStrength = ReferenceTallGrassNormalizedStrength,
            ReferenceTallGrassMagnitudeWorldUnits = ReferenceTallGrassMagnitudeWorldUnits,
            ReferenceTallGrassDirectionX = ReferenceTallGrassDirectionX,
            ReferenceTallGrassDirectionY = ReferenceTallGrassDirectionY,
            ReferenceTallGrassAnimationSeconds = ReferenceTallGrassAnimationSeconds,
            ReferenceTallGrassInstancedDraws = ReferenceTallGrassInstancedDraws,
            ReferenceTallGrassInstancedInstances = ReferenceTallGrassInstancedInstances,
            ReferenceTallGrassDirectDraws = ReferenceTallGrassDirectDraws,
            ReferenceTallGrassDirectInstances = ReferenceTallGrassDirectInstances,
            ReferenceTallGrassShadowDraws = ReferenceTallGrassShadowDraws,
            ReferenceTallGrassShadowInstances = ReferenceTallGrassShadowInstances,
            ReferenceShadowTrianglesC0 = ReferenceShadowTrianglesC0,
            ReferenceShadowTrianglesC1 = ReferenceShadowTrianglesC1,
            ReferenceShadowTrianglesC2 = ReferenceShadowTrianglesC2,
            ReferenceShadowTrianglesC3 = ReferenceShadowTrianglesC3,
            ReferenceTallGrassWaveMultiplierMinimum = ReferenceTallGrassWaveMultiplierMinimum,
            ReferenceTallGrassWaveMultiplierMaximum = ReferenceTallGrassWaveMultiplierMaximum,
            ReferenceTallGrassWaveMultiplierDistinctCount = ReferenceTallGrassWaveMultiplierDistinctCount,
            ReferenceTallGrassTemporalPhaseRadiansMinimum = ReferenceTallGrassTemporalPhaseRadiansMinimum,
            ReferenceTallGrassTemporalPhaseRadiansMaximum = ReferenceTallGrassTemporalPhaseRadiansMaximum,
            ReferenceFo4BendableSplineWindSupported = ReferenceFo4BendableSplineWindSupported,
            ReferenceFo4BendableSplineAnimationsEnabled = ReferenceFo4BendableSplineAnimationsEnabled,
            ReferenceFo4BendableSplineNormalizedSpeed = ReferenceFo4BendableSplineNormalizedSpeed,
            ReferenceFo4BendableSplineNormalizedTurbulence = ReferenceFo4BendableSplineNormalizedTurbulence,
            ReferenceFo4BendableSplineDirectionX = ReferenceFo4BendableSplineDirectionX,
            ReferenceFo4BendableSplineDirectionY = ReferenceFo4BendableSplineDirectionY,
            ReferenceFo4BendableSplineDirectionRadians = ReferenceFo4BendableSplineDirectionRadians,
            ReferenceFo4BendableSplineAnimationSeconds = ReferenceFo4BendableSplineAnimationSeconds,
            ReferenceFo4BendableSplinePackedTimer = ReferenceFo4BendableSplinePackedTimer,
            ReferenceFo4BendableSplineMinimumSpeedWorldUnits = ReferenceFo4BendableSplineMinimumSpeedWorldUnits,
            ReferenceFo4BendableSplineMaximumSpeedWorldUnits = ReferenceFo4BendableSplineMaximumSpeedWorldUnits,
            ReferenceFo4BendableSplineFrequency = ReferenceFo4BendableSplineFrequency,
            ReferenceFo4BendableSplineWindDraws = ReferenceFo4BendableSplineWindDraws,
            ReferenceFo4BendableSplineWindInstances = ReferenceFo4BendableSplineWindInstances,
            ReferenceFo4BendableSplineFlexibilityMinimum = ReferenceFo4BendableSplineFlexibilityMinimum,
            ReferenceFo4BendableSplineFlexibilityMaximum = ReferenceFo4BendableSplineFlexibilityMaximum,
            ReferenceStateSetupMilliseconds = ReferenceStateSetupMilliseconds,
            ReferenceCullMilliseconds = ReferenceCullMilliseconds,
            ReferenceBatchBuildMilliseconds = ReferenceBatchBuildMilliseconds,
            ReferenceMeshResolveMilliseconds = ReferenceMeshResolveMilliseconds,
            ReferenceInstanceBucketingMilliseconds = ReferenceInstanceBucketingMilliseconds,
            ReferenceBatchFinalizeMilliseconds = ReferenceBatchFinalizeMilliseconds,
            ReferenceGpuUploadMilliseconds = ReferenceGpuUploadMilliseconds,
            ReferenceBlendedRefreshMilliseconds = ReferenceBlendedRefreshMilliseconds,
            ReferenceOpaqueSubmissionMilliseconds = ReferenceOpaqueSubmissionMilliseconds,
            ReferenceBlendedSubmissionMilliseconds = ReferenceBlendedSubmissionMilliseconds,
            ReferenceBlendedKeyMilliseconds = ReferenceBlendedKeyMilliseconds,
            ReferenceBlendedSortMilliseconds = ReferenceBlendedSortMilliseconds,
            ReferenceCbUpdateMilliseconds = ReferenceCbUpdateMilliseconds,
            ReferenceSrvBindMilliseconds = ReferenceSrvBindMilliseconds,
            ReferenceDrawCallMilliseconds = ReferenceDrawCallMilliseconds,
            ReferenceMemoryCensusMilliseconds = ReferenceMemoryCensusMilliseconds,
            ReferenceMemoryCensusCollectMilliseconds = ReferenceMemoryCensusCollectMilliseconds,
            ReferenceMemoryCensusStepMilliseconds = ReferenceMemoryCensusStepMilliseconds,
            ReferenceMemoryCensusPublishMilliseconds = ReferenceMemoryCensusPublishMilliseconds,
            ReferenceBroadphaseResolvedChecks = ReferenceBroadphaseResolvedChecks,
            ReferenceBroadphaseResolvedAdmissions = ReferenceBroadphaseResolvedAdmissions,
            ReferenceMemoryCensusBoundsGrowth = ReferenceMemoryCensusBoundsGrowth,
            ReferenceMemoryProtectionOverflow = ReferenceMemoryProtectionOverflow,
            ReferenceMemoryOverflowKind = ReferenceMemoryOverflowKind,
            ReferenceMemoryChangedIdentities = ReferenceMemoryChangedIdentities,
            ReferenceMemoryCensusBudgetMilliseconds = ReferenceMemoryCensusBudgetMilliseconds,
            ReferenceMemoryCensusPhase = ReferenceMemoryCensusPhase,
            ReferenceMemoryCensusCoverage = ReferenceMemoryCensusCoverage,
            ReferenceMemoryCensusCancelReason = ReferenceMemoryCensusCancelReason,
            ReferenceMemoryCensusEscapeStreak = ReferenceMemoryCensusEscapeStreak,
            ReferenceMemoryCensusOverflows = ReferenceMemoryCensusOverflows,
            ReferenceMemoryCensusCellsVisited = ReferenceMemoryCensusCellsVisited,
            ReferenceMemoryCensusCellBakes = ReferenceMemoryCensusCellBakes,
            ReferenceMemoryCensusMaxCellMilliseconds = ReferenceMemoryCensusMaxCellMilliseconds,
            ReferenceMemoryCensusCellsDone = ReferenceMemoryCensusCellsDone,
            ReferenceMemoryCensusCellsTotal = ReferenceMemoryCensusCellsTotal,
            ReferenceMemoryCensusPlacementsWalked = ReferenceMemoryCensusPlacementsWalked,
            ReferenceMemoryCensusSourceKeyCalls = ReferenceMemoryCensusSourceKeyCalls,
            ReferenceMemoryCensusPlacements = ReferenceMemoryCensusPlacements,
            ReferenceMemoryCensusDistinctPaths = ReferenceMemoryCensusDistinctPaths,
            ReferenceMemoryCensusDistinctIdentities = ReferenceMemoryCensusDistinctIdentities,
            ReferenceMemoryCensusGatherFrames = ReferenceMemoryCensusGatherFrames,
            ReferenceMemoryCensusThreadAllocatedBytes = ReferenceMemoryCensusThreadAllocatedBytes,
            ReferenceMemoryCensusGcGen0 = ReferenceMemoryCensusGcGen0,
            ReferenceMemoryCensusGcGen1 = ReferenceMemoryCensusGcGen1,
            ReferenceMemoryCensusGcGen2 = ReferenceMemoryCensusGcGen2,
            ReferenceMemoryCensusOffset = ReferenceMemoryCensusOffset,
            ReferenceMemoryCensusSlack = ReferenceMemoryCensusSlack,
            ReferenceMemoryCensusGeneration = ReferenceMemoryCensusGeneration,
            ReferenceMemoryStandInFrames = ReferenceMemoryStandInFrames,
            ReferenceMemoryStandInMilliseconds = ReferenceMemoryStandInMilliseconds,
            ReferenceMemoryStandInLruRefusals = ReferenceMemoryStandInLruRefusals,
            ReferenceMemoryStandInBudgetRefusals = ReferenceMemoryStandInBudgetRefusals,
            ReferenceMemoryStandInLastRefusedPath = ReferenceMemoryStandInLastRefusedPath,
            ReferenceMemoryStandInEvictions = ReferenceMemoryStandInEvictions,
            ReferenceMemoryStandInRequestedKeys = ReferenceMemoryStandInRequestedKeys,
            ReferenceMemoryStandInRequestedOverflow = ReferenceMemoryStandInRequestedOverflow,
            ReferenceMeshPinRetainMilliseconds = ReferenceMeshPinRetainMilliseconds,
            ReferenceParticleFramesMilliseconds = ReferenceParticleFramesMilliseconds,
            ReferenceSkinningTickMilliseconds = ReferenceSkinningTickMilliseconds,
            ReferenceMemoryDemandPublishMilliseconds = ReferenceMemoryDemandPublishMilliseconds,
            ReferenceUnattributedMilliseconds = ReferenceUnattributedMilliseconds
        };
    }
}
