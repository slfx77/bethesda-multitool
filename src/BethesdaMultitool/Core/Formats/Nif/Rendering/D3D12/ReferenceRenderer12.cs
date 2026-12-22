#if WINDOWS_GUI
using System.Buffers;
using Slfx77.Multitool.Core.Lifetime;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Abstractions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Procedural;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Orchestration;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using static BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRendererConstants12;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     D3D12 placed-object renderer. Opaque/cutout references are batched by cached submesh
///     and rendered with instancing; blended/effect submeshes remain sorted back-to-front.
/// </summary>
internal sealed partial class ReferenceRenderer12 : Abstractions.IReferenceRenderer
{
    // viewProj (64) + the 4 SpeedTree wind-v2 sway matrices (4 × 64) — see reference_instanced.vert.hlsl
    // PerFrame. The shadow pass keeps its own shorter PerFrame; its shader variant never reads the matrices.
    private const uint PerFrameByteSize = 64 + 256;
    // 3 float4 (material) + uint4 (tex indices) + uint base + uint3 pad + float4 specular
    // + float4 camRight + float4 camUp (leaf billboard basis) + float4 wind
    // + float4 effect tint + float4 effect falloff + float4 env map + float4 soft-particle
    // + float4 TallGrass wind + float4 specular-LOD bounds + float4 specular-LOD params = 256 bytes.
    private const uint InstanceDrawByteSize = 256;
    private const uint NoSceneDepth = 0xFFFFFFFFu;
    private const float FrustumCullMargin = 512f;

    // Cold mesh realization is render-thread work. By DEFAULT there is no per-frame COUNT cap: the
    // wall-clock time budget (MaxUploadMillisecondsPerFrame) + the mesh cache's byte budget pace
    // uploads, so the per-frame *cost* is bounded by frame-TIME rather than an arbitrary mesh count.
    // A count cap couples loading rate to frame rate (N meshes × FPS); time-budgeting keeps the
    // per-frame cost constant regardless of FPS, which is the correct "spend a fixed slice of each
    // frame" pacing. The env var still imposes an explicit count for profiling.
    private static readonly int MaxNewUploadsPerFrame = EnvironmentVariables.GetClampedInt(
        EnvironmentVariables.Viewer.ReferenceUploadsPerFrame,
        defaultValue: int.MaxValue,
        min: 1,
        max: int.MaxValue);

    // Wall-clock ceiling on render-thread mesh-upload work per frame: the primary pacer now that the
    // count cap is lifted by default. Caps *how long* uploading may take so a frame entering a dense
    // area can't spike. A single very large mesh can still consume a frame, but this stops clusters
    // of completed decoded meshes from being realized together.
    private static readonly double MaxUploadMillisecondsPerFrame = ParsePositiveDoubleEnvironment(
        EnvironmentVariables.Viewer.ReferenceUploadMillisecondsPerFrame,
        defaultValue: 2.0,
        min: 0.25,
        max: 10.0);

    // A5 — distance LOD for tiny clutter only. References whose bounding radius is below this are
    // culled past SmallPropDistanceFraction of the view distance. Kept deliberately small (96) so
    // it only drops debris/rocks/small props — solar reflectors (~150-200), cars, shacks and
    // buildings stay visible to the far plane (a prior 256 threshold dropped reflector rows).
    private const float SmallPropLodRadius = 96f;
    private const float SmallPropDistanceFraction = 0.6f;
    // "Dist" loads a SQUARE of half-extent cylinderRadius (Chebyshev). The per-cell sub-cell broadphase
    // is a circular radius query, so widen its radius by √2 to reach the square's corners; the exact
    // per-REFR Chebyshev test below then trims back to the square (the broadphase only over-includes).
    private const float SquareBroadphaseFactor = 1.41422f;

    private readonly GpuDevice12 _gpu;
    private readonly GpuCommandRecorder12 _recorder;
    private readonly GpuRingBuffer12 _ringBuffer;
    private readonly GpuDescriptorHeapAllocator12 _cbvSrvUavHeap;
    private readonly GpuDeletionQueue12 _deletionQueue;
    private readonly ReferenceMeshCache12 _meshCache;
    private readonly ReferenceEnabledOverrideStore _enabledOverrides;
    private readonly ReferencePipelineFactory12 _pipelines;
    private readonly PlacedDecalPass12 _placedDecals;
    private readonly ID3D12CommandSignature? _opaqueIndirectSignature;
    private readonly BlendedIndirectSubmission12? _blendedIndirect;
    private readonly BlendedStaticConstants12? _blendedStatic;
    private readonly BlendedMaterialPass12 _blendedMaterials = new();
    private readonly ReferenceTextureLevels12? _textureLevels;
    // The published set is immutable between batch publications. Refresh-only rebuilds populate the
    // other set over several render-thread slices, then swap the aggregate in one assignment so no
    // draw pass can observe a partial opaque/blended/shadow snapshot.
    private ReferenceBatchSet _publishedBatchSet = new();
    private ReferenceBatchSet _stagingBatchSet = new();
    private readonly ReferenceOpaqueBatchCache<CachedSubmesh12, OpaqueBatchState> _opaqueRoutes = new();
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
        Justification = "Borrowed after EnqueueDisposeAfterCurrentFrame transfers sole disposal ownership to the recorder's exact submission lifetime.")]
    private GpuMeshRecordingResidency12? _recordedMeshPins;
    private ulong _meshPinRecordingGeneration;
    private ulong _capturedRecordingGeneration;
    // Double-buffered ReferenceBatchSet object identity is ABA-prone (A -> B -> A). Packet reuse
    // therefore keys on a publication ordinal that advances on every swap, even when the rebuilt
    // content fingerprint happens to be unchanged.
    private ulong _publishedBatchIdentity;
    private int _publishedBatchGeneration;
    private OpaqueSubmissionPacket12? _opaqueSubmissionPacket;
    private StaticOpaquePacketReuseKey? _opaquePacketCandidateKey;
    private int _opaquePacketCandidateFrames;
    private OpaqueBatchRegistry12 _opaqueBatches => _publishedBatchSet.OpaqueBatches;
    private List<BlendedReferenceDraw> _blendedDraws => _publishedBatchSet.BlendedDraws;
    private readonly WaterTransparencyClassificationCache _waterClassifications = new();
    // Retained scratch for opaque-submission telemetry. Reference identity is the batch-key
    // contract for PSOs too, and retaining the set avoids a per-frame allocation on this hot path.
    private readonly HashSet<ID3D12PipelineState> _opaqueSubmissionPsos =
        new(ReferenceEqualityComparer.Instance);
    private enum DeferredWaterPartition
    {
        All,
        WhollyBelow,
        NotWhollyBelow,
        // Draws no queued water surface can occlude (bounds bottom AND camera above the highest
        // queued surface). Issued after the whole stream + water drain — the unified-stream
        // complement of WhollyBelow. NotWhollyBelow excludes these when the unified path supplies
        // a finite queued-surface plane.
        WhollyAboveAllWater,
    }
    private readonly HashSet<LiveParticleOwner12> _liveParticleOwners = [];
    private readonly List<global::BethesdaMultitool.Core.WorldData.ParticleRenderTelemetry> _particleTelemetry = [];
    // Depth-writing blend foliage (effects-folder shapes the engine marks ZBuffer_Write, e.g. NVSeaPlant02):
    // kept as alpha blend but drawn INLINE before the water pass with a depth-writing PSO, so water occludes
    // them from above. Separate from _blendedDraws, which defers to after the water pass.
    private List<BlendedReferenceDraw> _depthWritingBlendDraws => _publishedBatchSet.DepthWritingBlendDraws;
    private GrassDistanceEnvelope _grassDistanceEnvelope;
    private ClassicSpecularLodProfile _classicSpecularLodProfile;
    private bool _tallGrassWindSupported;

    // True only for the game whose grass draws through the INSTANCED+BLENDED route (TES4). Scopes the
    // grass shadow-caster exclusion below to that route, because the batch-level grass marker
    // (UsesGrassDistanceEnvelope) is NOT game-specific — Skyrim (3500/1000) and FO3/FNV (7000/1000)
    // set an envelope too, so keying the exclusion on it alone silently stopped THEIR grass casting.
    private bool _instancedBlendGrassSupported;
    private readonly HashSet<float> _tallGrassWaveMultipliers = [];

    // Sun-shadow pass replay list: one entry per instanced opaque draw recorded this frame (VB/IB
    // views + the frame's ring-buffer InstanceDraw-CB / instance-SRV GPU addresses), captured at
    // main-draw time and replayed by RenderShadowDepth with the depth-only shadow PSOs. Armed by
    // the host once per frame (ArmShadowCapture) and consumed within that SAME host frame — the
    // captured ring addresses are only valid inside the frame that allocated them. Decals are
    // excluded (coplanar overlays would double-cast onto their backing surface); blended draws
    // don't cast (matching the engine's shadow-caster set).
    private readonly List<ShadowDraw> _shadowDraws = new(512);
    private bool _shadowCaptureArmed;
    // Fixed for this renderer's entire lifetime. Every live/prime/export replay uses the same
    // caster set, so a diagnostic capture can never publish filtered maps into an unfiltered run.
    private readonly bool _omitFo4SplineShadows = Fo4SplineShadowDiagnosticPolicy.IsEnabled(
        Environment.GetEnvironmentVariable(Fo4SplineShadowDiagnosticPolicy.EnvironmentVariable));

    public bool OmitsFo4SplineShadows => _omitFo4SplineShadows;

    // Inherited-state trace (R1 instrument C0.3c): read-only views of the per-call state a render body inherits
    // from the body before it. Nothing reads them unless FALLOUT_VIEWER_INHERITED_STATE_TRACE=1.

    /// <summary>The SpeedTree leaf-card right axis the next draw uses (W is the leaf-lighting strength).</summary>
    internal Vector4 LeafBillboardRight => _leafBillboardRight;

    /// <summary>The SpeedTree leaf-card up axis the next draw uses.</summary>
    internal Vector4 LeafBillboardUp => _leafBillboardUp;

    /// <summary>The transparency-routing flag batches are built under (<see cref="SetTransparencyStreamActive" />).</summary>
    internal bool TransparencyStreamActive => _transparencyStreamActive;

    /// <summary>True while the sun-shadow caster capture is armed (<see cref="ArmShadowCapture" />).</summary>
    internal bool ShadowCaptureArmed => _shadowCaptureArmed;

    /// <summary>True when the pinned capture wind rig drives animation instead of the live one.</summary>
    internal bool CaptureWindActive => _captureWindActive;

    /// <summary>The reference animation clock, in seconds.</summary>
    internal double AnimationClockSeconds => _animationClockSeconds;

    /// <summary>The scene-depth SRV of the deferred blended pass (<see cref="SetSceneDepth" />).</summary>
    internal uint DeferredSceneDepthIndex => _deferredSceneDepthIndex;

    /// <summary>The sample count of <see cref="DeferredSceneDepthIndex" />; 0 when none is bound.</summary>
    internal int DeferredSceneDepthSampleCount => _deferredSceneDepthSampleCount;

    // Shadow-only caster ring (world units; 0 = off): frustum-rejected refs within it are kept as
    // casters for the shadow replay. Cached with the cull survivors (see _cachedShadowOnlyCasters).
    private float _shadowCasterRingRadius;

    // Outer band of the same mechanism, admitting LANDMARK-scale refs only (see the FAR RING note in
    // TestCandidate). Derived from the cascade radii at arm time so it tracks the shadow map's real
    // coverage instead of a second magic number.
    private float _shadowCasterFarRingRadius;

    /// <summary>Widest cascade radius whose texel density still resolves a recognisable shadow, and
    /// therefore the outer bound of the landmark caster band. The 4-cascade ladder is
    /// {2048, 8192, 32768, 131072}; at a 2048-px map the 32768 cascade is ~16 world units/texel
    /// (a landmark shadow is still tens of texels) while the 131072 cascade is ~64, where a missing
    /// off-screen caster genuinely is hard to notice — the assumption the ORIGINAL 8192 ring made one
    /// cascade too early.</summary>
    private const float ShadowCasterFarRingCap = 32768f;

    // Cascade geometry for this frame's capture (see ArmShadowCapture). Null ⇒ no per-cascade culling.
    private (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? _cascadeFit;

    /// <summary>
    ///     The sun-shadow caster reach of this renderer's game, chosen once at construction
    ///     (<see cref="SunShadowCasterReachRule.For" />). The per-cascade classification (the reach precompute of
    ///     <see cref="SnapshotCascadeFitForBuild" /> and the shadow-only spheres) and the host's frustum fit
    ///     (WorldView3DControl.Frame.RecordSunShadowPass) read this one object, so what is submitted and what is
    ///     rasterized take the same reach. Every game but Fallout 4 holds <see cref="SunShadowCasterReachRule.Standard" />.
    /// </summary>
    internal SunShadowCasterReachRule ShadowCasterReachRule { get; }

    // Anchor from the frame that established the widened cull survivor set. Incremental rebuilds
    // classify around this fixed horizontal centre so every later camera pose accepted by that cull
    // epoch is within one (not two opposing) CullPositionSlack envelope of the published prefixes.
    // Z stays on the current post-cull shadow fit because its loaded-extent clamp can legitimately
    // change immediately after a mesh-bounds recull.
    private Vector2? _cullCacheCascadeAnchorXY;

    // Scratch for the per-batch counting sort that orders instances by smallest containing cascade.
    private readonly List<int> _cascadeBucketScratch = new(256);
    private readonly List<Matrix4x4> _cascadeSortMatrices = new(256);
    private readonly List<Vector4> _cascadeSortBounds = new(256);
    private readonly List<uint> _cascadeSortSeeds = new(256);
    private readonly List<uint> _cascadeSortHeatmapIds = new(256);

    private readonly List<CullSurvivor> _cachedShadowOnlyCasters = new(512);
    private float _cullCacheShadowRing;
    private float _cullCacheShadowFarRing;

    /// <summary>Instance count this draw must submit for each cascade. Because the block is in cascade
    /// order these are prefixes, so a cascade draws <c>[0, Count(i))</c> — exactly what the captured
    /// per-draw CB's fixed instance base allows.</summary>
    private readonly record struct CascadeCounts(int C0, int C1, int C2, int C3)
    {
        public int this[int index] => index switch
        {
            0 => C0,
            1 => C1,
            2 => C2,
            _ => C3
        };

        public static CascadeCounts Uniform(int count) => new(count, count, count, count);

        public static CascadeCounts From(ReadOnlySpan<int> counts, int fallback) => counts.Length < 4
            ? Uniform(fallback)
            : new CascadeCounts(counts[0], counts[1], counts[2], counts[3]);
    }

    private readonly record struct ShadowDraw(
        VertexBufferView VertexBufferView, IndexBufferView IndexBufferView, int IndexCount,
        ulong PerDrawCbAddress, ulong InstanceSrvAddress, int DrawCount, bool AlphaTested,
        CascadeCounts Cascades,
        bool UsesTallGrassWind,
        bool IsFo4BendableSpline,
        CachedNifMesh12? OwnerMesh,
        bool IsDynamic,
        bool PositionOnly);

    /// <summary>
    ///     Whether a captured caster belongs to the dynamic set a near cascade redraws on every animated refresh
    ///     (see <see cref="ShadowCasterMotionPolicy" />). Reads structural submesh facts only, so the answer for one
    ///     caster cannot change between the frame that filled a static cache and a refresh that copies it.
    /// </summary>
    private static bool IsDynamicShadowCaster(CachedSubmesh12 sub, bool usesTallGrassWind) =>
        ShadowCasterMotionPolicy.IsDynamic(new ShadowCasterMotionFacts(
            IsLeafBillboard: sub.IsLeafBillboard,
            HasSpeedTree: sub.IsSpeedTreeBranch || sub.SpeedTreeLod is not null,
            HasSkinOrCpuPose: sub.Skin is not null || sub.AnimatedVertexBufferView is not null,
            HasKeyframeAnimation: sub.OwnerMesh?.Animation is not null,
            HasPhysicsLiteSway: sub.PhysicsLiteSway is not null,
            HasRigidNodeAnimation: sub.RigidNodeAnimation is not null,
            UsesTallGrassWind: usesTallGrassWind || sub.IsTallGrass,
            UsesBendableSplineWind: sub.IsBendableSplineWind,
            HasLiveParticles: sub.LiveParticles is not null || sub.ParticleCenters is not null,
            AlphaTested: sub.AlphaTest,
            HasUvScroll: sub.UvScrollVelocity != Vector2.Zero,
            HasFlipbook: sub.Flipbook is not null,
            HasMaterialAlphaController: sub.MaterialAlphaController is not null));

    /// <summary>
    ///     Whether a captured caster draws through the position-only shadow pipeline (see
    ///     <see cref="ShadowPositionOnlyPolicy" />). Reads the stored texture state: the per-draw resolve changes only
    ///     z bits 10 to 13, which the shadow shader never reads.
    /// </summary>
    private static bool IsPositionOnlyShadowCaster(CachedSubmesh12 sub, bool usesTallGrassWind) =>
        ShadowPositionOnlyPolicy.Qualifies(sub.AlphaTest, IsDynamicShadowCaster(sub, usesTallGrassWind),
            sub.TextureState);

    /// <summary>
    ///     One captured instanced-opaque COLOR draw for the water-reflection mirror replay: the
    ///     original PSO plus the frame-local ring addresses of its per-draw constants and t8
    ///     instance window — valid exactly until the frame's allocations recycle, so the replay
    ///     must run in the SAME frame (unlike sky-only reflection content). Main-frustum survivors
    ///     only (no shadow-only tail); decals and grass are excluded at capture.
    /// </summary>
    private readonly record struct MirrorDraw(
        VertexBufferView VertexBufferView, IndexBufferView IndexBufferView, int IndexCount,
        ulong PerDrawCbAddress, ulong InstanceSrvAddress, int DrawCount,
        ID3D12PipelineState Pso, CachedNifMesh12? OwnerMesh);

    private readonly List<MirrorDraw> _mirrorDraws = new(512);
    private bool _mirrorCaptureArmed;

    // SF-LAYERS Part B (N3, item 17): this frame's Starfield layer-stack records, bound to root slot 13 every frame
    // before the first opaque draw (the 448-byte zero record alone when no stack draws; the frame's constant buffer,
    // which no draw reads, when the ring cannot hold even that).
    private readonly StarfieldLayerStackFrameTable12 _starfieldStacks = new();

    /// <summary>Arms per-frame mirror-draw capture (call before the main render; the list is
    /// consumed by <see cref="RenderMirrorColor" /> the same frame).</summary>
    public void ArmMirrorCapture()
    {
        _mirrorDraws.Clear();
        _mirrorCaptureArmed = true;
    }

    /// <summary>Disarms mirror capture and drops any captured draws.</summary>
    public void DisarmMirrorCapture()
    {
        _mirrorCaptureArmed = false;
        _mirrorDraws.Clear();
    }

    /// <summary>Number of mirror draws captured this frame (diagnostics/capture parity).</summary>
    public int MirrorDrawCount => _mirrorDraws.Count;

    /// <summary>Bumped when the loaded reference population, resident drawable content
    /// (GPU upload/eviction), or animation eligibility changes. Camera-driven cull/batch rebuilds
    /// deliberately do not bump it. The shadow
    /// cache combines this with <see cref="VisibilityKey" /> so non-spatial filters invalidate shadows
    /// without treating every camera rebuild as new content.</summary>
    public int BatchContentVersion { get; private set; }

    /// <summary>True when this frame's draw pass captured at least one shadow-caster draw.</summary>
    public bool HasShadowDraws => _shadowDraws.Count > 0;

    /// <summary>Number of shadow-caster draws captured this frame (diagnostics).</summary>
    public int ShadowDrawCount => _shadowDraws.Count;

    /// <summary>Exact draw-call count submitted by the most recent
    /// <see cref="RenderShadowDepth" /> invocation, after per-cascade filtering.</summary>
    public int LastShadowSubmittedDrawCount { get; private set; }

    /// <summary>Exact instance count submitted by the most recent
    /// <see cref="RenderShadowDepth" /> invocation, after per-cascade filtering.</summary>
    public int LastShadowSubmittedInstanceCount { get; private set; }

    public int LastShadowOmittedSplineDrawCount { get; private set; }
    public int LastShadowOmittedSplineInstanceCount { get; private set; }
    public int LastShadowSubmittedSplineDrawCount { get; private set; }
    public int LastShadowSubmittedSplineInstanceCount { get; private set; }

    /// <summary>
    ///     True when the latest cascade replay reached an authoritative result, including the valid
    ///     zero-draw case where no captured instance belongs to that cascade. False only when replay
    ///     could not run (for example, ring allocation failed).
    /// </summary>
    public bool LastShadowReplayCompleted { get; private set; }

    /// <summary>True when this frame's captured shadow casters include WIND-ANIMATED leaf cards —
    /// the host then re-renders the map every frame (a cached map freezes the swaying canopy's
    /// shadow into a slideshow that only advances on camera/sun changes).</summary>
    public bool ShadowDrawsIncludeAnimatedLeaves { get; private set; }

    /// <summary>True when this frame's captured shadow casters include a KEYFRAME-ANIMATED mesh
    /// (a CPU-skinned banner) or FNV physics-lite instance matrices — same host contract as
    /// <see cref="ShadowDrawsIncludeAnimatedLeaves" />: the map re-renders while one is casting.</summary>
    public bool ShadowDrawsIncludeAnimatedMeshes { get; private set; }

    /// <summary>Arms the shadow-draw capture for the frame about to be rendered (clears the prior
    /// list). Must be followed by <see cref="RenderShadowDepth" /> within the same host frame when
    /// the map is re-rendered; the addresses go stale with the frame's ring allocations.
    /// <paramref name="casterRingRadius" /> (world units) bounds the SHADOW-ONLY caster set: refs
    /// within it that fail the camera frustum still cast (their shadows can land on-screen), at the
    /// cost of streaming their meshes. 0 disables the augmentation.</summary>
    /// <param name="cascadeFit">
    ///     World-space centre the cascades will be fitted around this frame, and the sun direction they
    ///     will be fitted to. Supplied at ARM time so the per-cascade instance classification below uses
    ///     bit-identical inputs to the frustums the pass later builds — classifying against a slightly
    ///     different anchor would let a caster be sorted into a cascade whose box no longer contains it.
    ///     Snaps carries each cascade's pose-key snap quantum: a cascade re-rendered in place replays
    ///     its PUBLISHED frustum, whose fit anchor may lag the classification anchor by up to the snap
    ///     per axis — the classifier widens each cascade's reach by its own quantum so those casters
    ///     survive the prefix. Null keeps the whole caster set in every cascade (no per-cascade culling).
    /// </param>
    public void ArmShadowCapture(
        float casterRingRadius,
        (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? cascadeFit = null)
    {
        _shadowDraws.Clear();
        ShadowDrawsIncludeAnimatedLeaves = false;
        ShadowDrawsIncludeAnimatedMeshes = false;
        _shadowCaptureArmed = true;
        _shadowCasterRingRadius = MathF.Max(casterRingRadius, 0f);
        // Track the shadow map's actual coverage, capped where texel density stops resolving a
        // shadow. With no cascade fit (capture paths) fall back to the cap itself — those are
        // one-shot renders where streaming a few extra landmark meshes costs nothing per-frame.
        var farRing = ShadowCasterFarRingCap;
        if (cascadeFit is { Radii: { Length: > 0 } radii })
        {
            farRing = MathF.Min(radii[^1], ShadowCasterFarRingCap);
        }

        _shadowCasterFarRingRadius = MathF.Max(_shadowCasterRingRadius, farRing);
        _cascadeFit = cascadeFit;
    }

    /// <summary>Disarms the capture (shadows off / interior): the next cull keeps no shadow-only
    /// casters and the copy pass uploads none.</summary>
    public void DisarmShadowCapture()
    {
        _shadowCaptureArmed = false;
        _shadowCasterRingRadius = 0f;
        _shadowCasterFarRingRadius = 0f;
    }

    // TEMP transparency diagnostic — set FALLOUT_VIEWER_ALPHA_DEBUG=<path-substring> (e.g. "maniasm25")
    // to append each matching mesh's per-submesh alpha classification + actual render pass to
    // %TEMP%\alpha_debug.txt (once per mesh). Tells us whether a "transparent" mesh is genuinely in the
    // OPAQUE pass (→ deeper GPU-state cause) or routed to BLEND at runtime. Remove after diagnosis.
    private static readonly string? AlphaDebugFilter = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_ALPHA_DEBUG");
    private readonly HashSet<string> _alphaDebugLogged = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _referenceOverrideTraceLogged = new(StringComparer.Ordinal);

    // Camera world-space right/up for per-card SpeedTree leaf billboards, set each frame by the host
    // (WorldView3DControl) from the inverse view matrix — same source as the sky billboards. Defaults to
    // the world basis so leaves still render sanely if the host never sets it.
    // NOTE: _leafBillboardRight.W is NOT padding — it carries the STLEAF LeafLighting.y per-corner
    // normal-puff strength to both VSes as uCameraRight.w. Zeroing it flattens leaf shading.
    private Vector4 _leafBillboardRight = new(1f, 0f, 0f, LeafLightingAdjust);
    private Vector4 _leafBillboardUp = new(0f, 0f, 1f, 0f);

    // STLEAF's LeafLighting.y (PC STLEAF000.vso c17.y): scales the per-corner outward lean of each
    // leaf-card normal so the card shades as a rounded cluster instead of a flat plate. Engine value
    // recovered from the FNV 360 MemDebug: SpeedTreeLeafShader::UpdatePipelineForInstance (Fn_82AA14D8)
    // fills a float4 shaped (0, y, 0, 0) — matching the VS's .yyyy-only consumption at every STLEAF
    // site — with y = 0.4 (0x3ECCCCCD) on the standard shader path (mode global == 9) and 0 on the
    // reduced path. The c17 binding is via the serialized shader-package constant map (not a name
    // string), so the register pairing is one inference step; FALLOUT_VIEWER_SPT_LEAF_LIGHTING
    // overrides it for tuning (clamped 0..2).
    private static readonly float LeafLightingAdjust = ReadLeafLightingAdjust();

    private static float ReadLeafLightingAdjust()
    {
        var raw = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_SPT_LEAF_LIGHTING");
        return float.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v, 0f, 2f)
            : 0.4f;
    }
    // SpeedTree leaf wind uniform: (rockAmount, rockPhase, rustleAmount, rustlePhase) — see SetWind.
    // Direction/turbulence are retained separately for FO4 generated bendable splines. Defaults
    // preserve a finite rest pose for renderer hosts that never supply weather.
    private Vector4 _wind;
    private float _windStrength;
    private Vector2 _windDirection = Vector2.UnitX;
    private float _windTurbulence;
    private readonly Core.Formats.SpeedTree.SpeedTreeWindRig _windRig = new();
    private readonly Core.Formats.SpeedTree.SpeedTreeWindRig _captureWindRig = new();
    private bool _captureWindActive;

    // NIF animation clock (seconds), captured from the SetWind timeSeconds the host already sends
    // every frame. Drives UV-scroll offsets (NiUVController) and the CPU skinner's keyframe pose.
    // Stays 0 on paths that never call SetWind → those render the authored base frame / rest pose.
    private double _animationClockSeconds;
    private readonly Animation.CpuMeshSkinner12 _skinner = new();

    private bool _animationsEnabled = true;

    /// <summary>Master switch for NIF keyframe/UV/physics-lite playback (GUI "Animations" toggle).
    /// Off ⇒ UV offsets stay (0,0), the skinner clears its overrides, and sway matrices remain at
    /// the byte-identical static rest pose. Each actual transition invalidates the batch-content
    /// version once so a cached sun-shadow map refreshes into or out of animated rest.</summary>
    public bool AnimationsEnabled
    {
        get => _animationsEnabled;
        set
        {
            if (!ReferenceAnimationToggle.TryApply(ref _animationsEnabled, value))
            {
                return;
            }

            unchecked
            {
                BatchContentVersion++;
            }
        }
    }

    private bool _formIdHeatmapEnabled;

    /// <summary>
    ///     Debug "FormID heatmap" overlay: placed REFRs within
    ///     <see cref="FormIdHeatmapRangeCells" /> of the camera render in a smooth blue→red ramp
    ///     keyed on FormID (sequential at authoring time — cold = authored early, hot = authored
    ///     late), normalized against the min/max FormID currently in range. Mirrors
    ///     <see cref="AnimationsEnabled" />'s <see cref="BatchContentVersion" /> bump on each real
    ///     transition, and additionally invalidates the last build: the build loop records
    ///     per-instance FormIDs (<c>OpaqueBatchState.HeatmapFormIds</c>) only while enabled, so a
    ///     frozen batch from the other state can never serve — the next frame's
    ///     <c>ResolveReuseBlocker</c> then re-runs the resolve+batch pass (the cull cache may stand;
    ///     the survivor set itself is unchanged).
    /// </summary>
    public bool FormIdHeatmapEnabled
    {
        get => _formIdHeatmapEnabled;
        set
        {
            if (_formIdHeatmapEnabled == value)
            {
                return;
            }

            _formIdHeatmapEnabled = value;
            _lastBuildValid = false;
            unchecked { _batchInvalidationGeneration++; }
            unchecked
            {
                BatchContentVersion++;
            }
        }
    }

    private bool _grassShadowsEnabled = true;

    /// <summary>
    ///     Video-settings "Shadows on grass" (retail <c>bShadowsOnGrass:Display</c>): whether grass
    ///     RECEIVES the sun shadow map. Grass never CASTS, matching the engine — this only gates
    ///     the receive term. Off ORs <see cref="FnvActiveAdtBasePolicy.RuntimeFnvGrassNoSunShadowFlag" />
    ///     into every grass submesh's packed texture state (the per-game grass shaders honor it),
    ///     so the setter forces a batch rebuild like <see cref="FormIdHeatmapEnabled" />.
    /// </summary>
    public bool GrassShadowsEnabled
    {
        get => _grassShadowsEnabled;
        set
        {
            if (_grassShadowsEnabled == value)
            {
                return;
            }

            _grassShadowsEnabled = value;
            _lastBuildValid = false;
            unchecked { _batchInvalidationGeneration++; }
            unchecked { BatchContentVersion++; }
        }
    }

    private bool _windowReflectionsEnabled = true;

    /// <summary>
    ///     Video-settings "Window reflections" (retail <c>bDynamicWindowReflections:Display</c>):
    ///     gates the classic environment-map term (window/glass materials) at per-draw constants
    ///     fill. Off suppresses the env-map slot so tinted glass renders as plain textured
    ///     geometry. Setter forces a batch rebuild like <see cref="FormIdHeatmapEnabled" />.
    /// </summary>
    public bool WindowReflectionsEnabled
    {
        get => _windowReflectionsEnabled;
        set
        {
            if (_windowReflectionsEnabled == value)
            {
                return;
            }

            _windowReflectionsEnabled = value;
            _lastBuildValid = false;
            unchecked { _batchInvalidationGeneration++; }
            unchecked { BatchContentVersion++; }
        }
    }

    private bool _treeShadowsEnabled = true;

    /// <summary>
    ///     Video-settings "Tree canopy shadows" (retail <c>bDoCanopyShadowPass:Display</c>): whether
    ///     tree canopy geometry casts into the sun shadow map (the viewer's real cascades stand in
    ///     for retail's projected canopy textures). Off excludes SpeedTree leaf cards and branch
    ///     geometry from shadow capture and from the off-frustum caster resolve — the trees remain
    ///     fully VISIBLE (this is a caster-only gate, unlike the category hides). The setter bumps
    ///     <see cref="BatchContentVersion" /> so cached shadow cascades re-render without the stale
    ///     caster set.
    /// </summary>
    public bool TreeShadowsEnabled
    {
        get => _treeShadowsEnabled;
        set
        {
            if (_treeShadowsEnabled == value)
            {
                return;
            }

            _treeShadowsEnabled = value;
            _lastBuildValid = false;
            unchecked { _batchInvalidationGeneration++; }
            unchecked { BatchContentVersion++; }
        }
    }

    /// <summary>
    ///     Heatmap selection range in WHOLE cells: a ref participates when its position's cell is
    ///     within this many cells of the camera's cell on both axes (Chebyshev — a full
    ///     (2N+1)×(2N+1) block of the cell grid, never a circular slice through cells).
    ///     <see cref="float.PositiveInfinity" /> = unlimited (the whole loaded visible set — the
    ///     min/max scan still clamps to the render cylinder, since nothing beyond it can draw).
    ///     Read per frame by the copy pass, so changing it needs no rebuild.
    /// </summary>
    public float FormIdHeatmapRangeCells { get; set; } = float.PositiveInfinity;

    /// <summary>
    ///     The oldest/newest FormID the last frame's scan ranked (over every VISIBLE placed ref in the
    ///     selected cells), or null while the heatmap is off / no eligible ref is in range. Feeds the
    ///     settings panel's live key labels; written and read on the UI thread (the render loop is
    ///     <c>CompositionTarget.Rendering</c>).
    /// </summary>
    public (uint Min, uint Max)? FormIdHeatmapWindow =>
        _frameHeatmapActive ? (_frameHeatmapRanking.Min, _frameHeatmapRanking.Max) : null;

    /// <summary>
    ///     How many distinct FormIDs the last scan ranked — the number of ramp steps in use. Shown
    ///     beside the key so the user can tell "one colour because one step" from "one colour because
    ///     the gradient collapsed".
    /// </summary>
    public int FormIdHeatmapRankedCount => _frameHeatmapActive ? _frameHeatmapRanking.DistinctCount : 0;

    /// <summary>
    ///     Temporary opt-in legacy live-particle owner. Defaults from
    ///     <c>FALLOUT_VIEWER_LIVE_PARTICLES=1</c>; false keeps immutable cached particle clouds.
    /// </summary>
    public bool LiveParticlesEnabled { get; set; } = ParticleLiveSettings.Enabled;
    private readonly List<global::BethesdaMultitool.Core.WorldData.WorldSpatialCell> _candidateCells = new();

    // Runs of a cell's placements the per-cell spatial broadphase admits, before the exact sphere/frustum cull.
    private readonly List<ReferencePlacementRange> _cullRangeScratch = new(64);

    // Visible cells materialized once per establishment so the cull can index (and partition) them.
    private readonly List<CellRecord> _cullCellScratch = new(1024);

    /// <summary>Outcome of one candidate's establishment test (see the cull's TestCandidate).</summary>
    private enum CullVerdict
    {
        Survivor,

        /// <summary>Frustum-rejected but inside the sun-shadow caster ring: casts, never drawn.</summary>
        ShadowOnlyCaster,

        /// <summary>Hidden by the visibility key (category, override, marker, grass or day/night state).</summary>
        CulledHidden,

        /// <summary>Outside the square footprint, the grass hard end or the small-prop distance LOD.</summary>
        CulledReach,

        /// <summary>Outside the view frustum and outside both shadow caster rings.</summary>
        CulledFrustum,
    }

    /// <summary>
    ///     Rejections of one establishment cull by the test that made them, so a profile shows which
    ///     test does the culling. Their sum plus <see cref="ShadowOnly" /> is the HUD's culled count.
    /// </summary>
    private struct CullReasonCounts
    {
        public int Hidden;
        public int Reach;
        public int Frustum;
        public int ShadowOnly;

        public void Count(CullVerdict verdict)
        {
            switch (verdict)
            {
                case CullVerdict.CulledHidden:
                    Hidden++;
                    break;
                case CullVerdict.CulledReach:
                    Reach++;
                    break;
                case CullVerdict.CulledFrustum:
                    Frustum++;
                    break;
                case CullVerdict.ShadowOnlyCaster:
                    ShadowOnly++;
                    break;
            }
        }

        public void Add(in CullReasonCounts other)
        {
            Hidden += other.Hidden;
            Reach += other.Reach;
            Frustum += other.Frustum;
            ShadowOnly += other.ShadowOnly;
        }
    }

    /// <summary>Per-partition scratch for the parallel establishment cull. Reused across frames —
    /// an establishment allocating fresh lists would undo the frame's allocation budget.</summary>
    private sealed class CullPartitionState
    {
        public readonly List<ReferencePlacementRange> Ranges = new(64);
        public readonly List<CullSurvivor> Survivors = new(1024);
        public readonly List<CullSurvivor> ShadowOnly = new(128);
        public readonly ReferencePlacementQueryCounters QueryCounters = new();
        public int CellsVisited;
        public int CandidateCount;
        public int Culled;
        public CullReasonCounts Reasons;

        public void Reset()
        {
            Survivors.Clear();
            ShadowOnly.Clear();
            QueryCounters.Reset();
            CellsVisited = 0;
            CandidateCount = 0;
            Culled = 0;
            Reasons = default;
        }
    }

    private CullPartitionState[]? _cullPartitions;

    /// <summary>Upper bound on establishment partitions — past this the merge and the shared spatial
    /// index dominate, and the render thread should not monopolise every core.</summary>
    private const int MaxCullPartitions = 8;

    /// <summary>Cells per partition below which threading costs more than it saves.</summary>
    private const int ParallelCullMinCellsPerPartition = 24;

    /// <summary>Parallel establishment cull (default ON). "0" restores the single-threaded loop —
    /// the A/B lever for proving the partitioned merge is order-identical.</summary>
    private static readonly bool ParallelCullEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.ParallelCull) != "0";

    // Opt-in until a settled direct/indirect capture proves both the CPU win and GPU non-regression.
    private static readonly bool OpaqueIndirectRequested =
        EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.ReferenceOpaqueIndirect);
    private static readonly string? BlendedIndirectOverride =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.ReferenceBlendedIndirect);

    // Opt-in until the settled direct/packet capture proves the CPU saving and GPU non-regression.
    private static readonly bool StaticOpaquePacketRequested =
        EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.ReferenceStaticOpaquePacket);

    // Opt-in until strict paired captures prove that coarse batch ordering reduces real PS work.
    private static readonly bool OpaqueFrontToBackRequested =
        EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.ReferenceOpaqueFrontToBack);

    private void EnsureCullPartitions(int count)
    {
        if (_cullPartitions is not null && _cullPartitions.Length >= count) return;
        var grown = new CullPartitionState[count];
        for (var i = 0; i < count; i++)
        {
            grown[i] = _cullPartitions is not null && i < _cullPartitions.Length
                ? _cullPartitions[i]
                : new CullPartitionState();
        }

        _cullPartitions = grown;
    }

    // Profiler fix #4 — cached cull survivors. The render loop runs the cull (broadphase + per-REFR
    // sphere/frustum tests) and the mesh-resolve/batch build as two SEPARATE passes. When the camera
    // pose, the mesh-bounds generation (grows as meshes resolve and tighten their cull spheres), and
    // the visibility filters are all unchanged frame-to-frame, the cull is SKIPPED and this survivor
    // list is reused — static / settled frames otherwise re-test ~15k candidates every frame (the
    // dominant late-frame cost). The resolve+batch pass still runs each frame so streamed-in meshes
    // appear. Persists across frames (it's the cache); cleared only on a fresh cull or LoadData.
    private readonly List<CullSurvivor> _cachedCullSurvivors = new(2048);
    private bool _liveMemoryPolicy;

    // The live memory census: its own sliced pass over the drawn radius plus its slack, apart from the drawn
    // cull, published into the mesh cache only when complete (design FO76-REFS-MOTION).
    private readonly ReferenceMemoryCensusGatherer12<CellRecord> _memoryCensus;
    private readonly List<global::BethesdaMultitool.Core.WorldData.WorldSpatialCell> _memoryCensusSpatialCells = new();
    private readonly List<CellRecord> _memoryCensusCells = new();
    private ReferenceMemoryCensusRequest12? _publishedCensus;
    private ReferenceMemoryCensusRequest12? _memoryCensusOverflowLatch;
    private bool _memoryCensusRefreshQueued;
    private int _memoryCensusEscapeStreak;
    private long _memoryStandInSinceTimestamp;
    private int _memoryStandInFrames;
    private int _worldGeneration;
    // C.7: the largest known resolved local radius, and the sequential cull's resolved-bounds counts.
    private float _maxMeshLocalRadius;
    private readonly ReferencePlacementQueryCounters _cullQueryCounters = new();
    // C.4: the largest resolved-bounds enlargement since the census in flight, and the published one, began.
    private float _inFlightBoundsGrowth;
    private float _publishedBoundsGrowth;
    // C-2: advanced at every recorded growth (a new radius or a raised one); the cull cache re-culls when it moves.
    private int _resolvedBoundsGrowthGeneration;
    // C.6 and C.8: a full protection set is reported to the governor once per overflow.
    private ReferenceMemoryCensusRequest12? _memoryProtectionOverflowLatch;
    private bool _memoryProtectionOverflowConsumed;

    /// <summary>Gets the complete live reference demand and exact retirement witness.</summary>
    public ReferenceMemoryDemandSnapshot12 ReferenceMemoryDemand => _meshCache.MemoryDemand;

    /// <summary>Retires inactive references after a live policy radius reduction, preserving exact GPU retirement.</summary>
    public void RetireInactiveMemoryDemand() => _meshCache.RetireInactiveMemoryDemand();

    private bool _cullCacheValid;
    private Matrix4x4 _cullCacheViewProj;
    // The camera cylinder (position + radius) is part of the cache key because the camera-relative scene
    // viewProj (1G) is translation-INVARIANT — it changes only with rotation — so viewProj alone would not
    // detect the camera moving. The cylinder captures translation; together they cover the full pose.
    private VisibilityCylinder _cullCacheCylinder;
    private int _cullCacheMeshRadiusCount;
    private int _cullCacheBoundsGrowthGeneration;
    private bool _cullCacheShowMarkers;
    private bool _cullCacheShowGrass;
    private bool _cullCacheShowImposters;
    private bool _cullCacheShowDisabled;
    private int _cullCacheEnabledOverrideVersion;
    private int _cullCacheDayNightVersion;
    private int _cullCacheCellsVisited;
    private int _cullCacheCandidates;
    private int _cullCacheCulled;
    private CullReasonCounts _cullCacheCullReasons;

    // MeshId → the mesh's local bounding-sphere radius (around the NIF origin), recorded the first
    // time a mesh resolves. Lets the per-REFR cull use the ACTUAL geometry extent (conservative)
    // instead of the OBND/256 fallback, so large meshes stop popping at screen edges / near camera.
    // Persists across frames + worldspaces (radius is static per NIF); bounded by unique-mesh count.
    private readonly Dictionary<uint, float> _meshLocalRadius = new(512);

    // MeshId → the mesh's local AABB (min/max around the NIF origin), recorded alongside the radius on
    // the first resident sighting. Feeds the selection highlight a tight box for refs with no OBND
    // (OBLIV-1). Grows in lockstep with _meshLocalRadius, so the cull cache's radius-count gate covers it.
    private readonly Dictionary<uint, (Vector3 Min, Vector3 Max)> _meshLocalBounds = new(512);
    private long _meshBoundsVersion;

    // Grows when a recorded mesh bound changes; a first record does not count, because no draw of any batch set
    // was built from a bound that did not exist. A publication refreshes every transparent draw of its set only
    // when this moved while the set was staged (records are never removed, so nothing else can make a draw stale).
    private long _meshBoundsChangeGeneration;

    /// <summary>The resolved local bounding-sphere radius for a mesh (around its NIF origin), or false
    /// when that mesh hasn't streamed yet. Lets object picking use the real geometry extent for refs that
    /// have no OBND, instead of the oversized fallback sphere (the "massive click zone" symptom).</summary>
    internal bool TryGetMeshLocalRadius(uint meshId, out float radius) =>
        _meshLocalRadius.TryGetValue(meshId, out radius);

    // The resolved mesh's local AABB (min/max), once it has been seen resident at least once. Used by the
    // selection highlight to box no-OBND refs to their real geometry (OBLIV-1). False until first sighting.
    internal bool TryGetMeshLocalBounds(uint meshId, out Vector3 min, out Vector3 max)
    {
        if (_meshLocalBounds.TryGetValue(meshId, out var bounds))
        {
            min = bounds.Min;
            max = bounds.Max;
            return true;
        }

        min = default;
        max = default;
        return false;
    }

    /// <summary>
    ///     World-space Z extent (min/max) over every reference rendered in the last cull whose mesh AABB
    ///     has streamed in — i.e. the actual geometric vertical span of the loaded scene. The 2D map's
    ///     interior top-down overlay clips just below <c>Max</c> to remove the ceiling: interiors are
    ///     room-meshes with floor-level origins, so placed-object Z can't reveal the roof height, but the
    ///     transformed mesh bounds can. Returns null until at least one survivor's mesh bounds are
    ///     resident (the overlay re-renders while streaming, so the clip converges to the real ceiling).
    /// </summary>
    /// <summary>
    ///     <see cref="GetRenderedSceneWorldZExtent" /> memoized per cull epoch — the full scan is
    ///     O(survivors) with a dictionary lookup each, too hot for the per-frame shadow pass that
    ///     anchors the cascade center vertically. The survivor set only changes when the cull
    ///     re-runs, so the epoch is the exact invalidation signal.
    /// </summary>
    internal (float Min, float Max)? GetRenderedSceneWorldZExtentCached()
    {
        // While a tolerant set is published the shadow fit describes the DRAWN set: its record holds the Z extent of
        // the survivors it was built from. During a staged refresh the live survivor lists already hold the newer
        // cull and must not feed the host's anchor or span.
        if (_lastBuildValid && _poseRefresh.Published is { } published)
        {
            return published.SceneZExtent;
        }

        if (_zExtentEpoch != _cullEpoch)
        {
            _zExtentCache = GetRenderedSceneWorldZExtent();
            _zExtentEpoch = _cullEpoch;
        }

        return _zExtentCache;
    }

    private int _zExtentEpoch = -1;
    private (float Min, float Max)? _zExtentCache;

    internal (float Min, float Max)? GetRenderedSceneWorldZExtent()
    {
        var extent = new SceneZExtentAccumulator();
        foreach (var survivor in _cachedCullSurvivors)
        {
            AddSurvivorZExtent(extent, in survivor.Reference);
        }

        return extent.Extent;
    }

    /// <summary>Adds one survivor's transformed mesh AABB; skipped until its mesh bounds are resident.</summary>
    private void AddSurvivorZExtent(SceneZExtentAccumulator extent, in RenderableReference r)
    {
        if (_meshLocalBounds.TryGetValue(r.MeshId, out var bounds))
        {
            // The accumulator takes the matrix by reference: copy the record's property to a local first.
            var world = r.WorldMatrix;
            extent.Add(bounds.Min, bounds.Max, in world);
        }
    }

    // === FormID-heatmap frame state ===
    // Computed once per frame by UpdateFormIdHeatmapScan; consumed by the instanced copy passes and
    // the blended per-draw path via ApplyFormIdHeatmapTint. The ranking holds the distinct FormIDs of
    // the VISIBLE non-grass placed refs in the selected whole-cell block around the camera's cell, so
    // each one gets its own evenly-spaced ramp step; Active is false when the heatmap is off or the
    // scan found no eligible ref.
    private bool _frameHeatmapActive;
    private readonly FormIdHeatmapRanking _frameHeatmapRanking = new();
    // Whole-cell selection gate shared by the scan and the per-instance tint: camera cell +
    // Chebyshev radius in cells (int.MaxValue = unlimited) on the active grid's cell size.
    private int _frameHeatmapCamCellX;
    private int _frameHeatmapCamCellY;
    private int _frameHeatmapCellRadius = int.MaxValue;
    private float _frameHeatmapCellSize = WorldGridConstants.CellSize;
    // Memo key — the same shape as GetRenderedSceneWorldZExtentCached's epoch memo, extended by the
    // camera CELL and range because a cell-block scan depends on both: the scan is O(refs in
    // range), so a static frame must not re-walk every placement list. Keying on the cell (not the
    // position) also keeps the window fixed while the camera moves inside one cell.
    private int _heatmapScanEpoch = -1;
    private int _heatmapScanCamCellX;
    private int _heatmapScanCamCellY;
    private int _heatmapScanCellRadius;
    private float _heatmapScanRadius;
    // The visibility gates the scan honored. Hiding a ref (per-instance override, category, Show
    // Disabled, day/night) must RE-RANK the survivors, which is the point of excluding them: the
    // user prunes noise and the remaining refs spread back over the whole ramp.
    private ReferenceVisibilityKey _heatmapScanVisibilityKey;

    /// <summary>
    ///     Recomputes the frame's FormID-heatmap ranking: the distinct FormIDs of every VISIBLE placed
    ///     (non-grass, non-synthetic) reference whose position falls inside the selected block of WHOLE
    ///     cells centred on the camera's cell (Chebyshev distance ≤ N on the cell grid — full cells,
    ///     never a circular slice, so the selection is exactly "these cells").
    ///     <para>
    ///         The ranking is ORDINAL (see <see cref="FormIdHeatmapRanking" />): consecutive refs in
    ///         authoring order are consecutive ramp steps regardless of the numeric gaps between their
    ///         FormIDs, which is what keeps the gradient readable in a worldspace with late additions.
    ///     </para>
    ///     <para>
    ///         Refs the current visibility gates hide are EXCLUDED — a ref the user manually switched to
    ///         Hidden, a hidden category, an initially-disabled ref while Show Disabled is off, or a
    ///         day/night ref that is off at this hour. Nothing draws for them, so letting them consume
    ///         ramp steps would only compress the refs that do draw; excluding them makes manual pruning
    ///         an effective way to spread the survivors back out.
    ///     </para>
    ///     Deliberately no frustum — the selection, and therefore every ref's colour, is stable under
    ///     camera ROTATION and only re-ranks when the camera crosses a cell boundary, the range changes,
    ///     or a visibility gate changes. Enumeration clamps to the loaded visible radius: cells wholly
    ///     beyond it cannot draw. Memoized per (cull epoch, camera cell, range, visible radius,
    ///     visibility key).
    /// </summary>
    private void UpdateFormIdHeatmapScan(float cameraX, float cameraY, float cameraZ, float visibleRadius)
    {
        if (!_formIdHeatmapEnabled || _renderCache is null)
        {
            _frameHeatmapActive = false;
            _heatmapScanEpoch = -1;
            return;
        }

        var cellSize = _spatialIndex?.CellSize ?? WorldGridConstants.CellSize;
        var range = FormIdHeatmapRangeCells;
        var visibilityKey = VisibilityKey;
        _frameHeatmapCellSize = cellSize;
        _frameHeatmapCamCellX = (int)MathF.Floor(cameraX / cellSize);
        _frameHeatmapCamCellY = (int)MathF.Floor(cameraY / cellSize);
        _frameHeatmapCellRadius = float.IsPositiveInfinity(range)
            ? int.MaxValue
            : Math.Max(0, (int)MathF.Round(range));
#pragma warning disable S1244 // memoization identity: exact compare of cached snapshot values detects change, not proximity
        if (_heatmapScanEpoch == _cullEpoch &&
            _heatmapScanCamCellX == _frameHeatmapCamCellX &&
            _heatmapScanCamCellY == _frameHeatmapCamCellY &&
            _heatmapScanCellRadius == _frameHeatmapCellRadius &&
            _heatmapScanRadius == visibleRadius &&
            _heatmapScanVisibilityKey == visibilityKey)
        {
            return;
        }
#pragma warning restore S1244

        _heatmapScanEpoch = _cullEpoch;
        _heatmapScanCamCellX = _frameHeatmapCamCellX;
        _heatmapScanCamCellY = _frameHeatmapCamCellY;
        _heatmapScanCellRadius = _frameHeatmapCellRadius;
        _heatmapScanRadius = visibleRadius;
        _heatmapScanVisibilityKey = visibilityKey;

        // Cylinder radius covering the selected cell block's farthest corner (the camera can sit
        // on its cell's edge, so the block reaches (N+1) cells along an axis — √2× that on the
        // diagonal), clamped to the loaded visible radius.
        var scanRadius = _frameHeatmapCellRadius == int.MaxValue
            ? visibleRadius
            : MathF.Min(visibleRadius, MathF.Sqrt(2f) * (_frameHeatmapCellRadius + 1) * cellSize);
        _frameHeatmapRanking.Reset();
        foreach (var cell in EnumerateVisibleCells(
                     new VisibilityCylinder(new Vector3(cameraX, cameraY, cameraZ), scanRadius)))
        {
            // The ranking reads no grass, so a cell baked without its grass stays that way.
            var placements = _renderCache.GetPlacementListGrassOptional(cell);
            for (var i = 0; i < placements.Length; i++)
            {
                var r = placements[i];
                // Synthetic placements (engine-scattered grass, FormId 0) carry no authoring order.
                if (r.IsGrass || r.FormId == 0)
                {
                    continue;
                }

                // Exactly the cull's own gate, so the ranked set is the set that renders.
                if (!visibilityKey.IsVisible(r, _enabledOverrides, DayNightStates))
                {
                    continue;
                }

                var position = r.WorldMatrix.Translation;
                if (!IsInsideHeatmapCellBlock(position.X, position.Y))
                {
                    continue;
                }

                _frameHeatmapRanking.Add(r.FormId);
            }
        }

        _frameHeatmapRanking.Seal();
        _frameHeatmapActive = !_frameHeatmapRanking.IsEmpty;
    }

    /// <summary>
    ///     Whether a world position lies inside the frame's selected block of whole cells. The
    ///     SAME predicate gates the scan and the per-instance tint, so the normalization window and
    ///     the tinted set always describe the same cells (a ref placed outside its authoring cell
    ///     is judged by where it stands — the selection is a clean grid-aligned square in space).
    /// </summary>
    private bool IsInsideHeatmapCellBlock(float worldX, float worldY)
    {
        if (_frameHeatmapCellRadius == int.MaxValue)
        {
            return true;
        }

        return Math.Abs((int)MathF.Floor(worldX / _frameHeatmapCellSize) - _frameHeatmapCamCellX) <= _frameHeatmapCellRadius &&
               Math.Abs((int)MathF.Floor(worldY / _frameHeatmapCellSize) - _frameHeatmapCamCellY) <= _frameHeatmapCellRadius;
    }

    /// <summary>
    ///     Writes the FormID-heatmap tint into <paramref name="world" />'s otherwise-unused w-lanes
    ///     (M14/M24/M34 = ramp rgb, M44 = 2.0 active flag — read as HLSL <c>world[3]</c>): the same
    ///     channel FNV grass packs its lighting payload into, which is why grass instances are
    ///     excluded (recorded as FormID 0). The 2.0 flag is unambiguous — affine matrices carry
    ///     exactly 1.0 there and the grass payload's baked light is clamped ≤ 0.99. Both reference
    ///     VSes force <c>worldPos.w</c> back to 1.0 after transforming, so the payload never reaches
    ///     clip space; the shadow VS/PS never read the new interpolant, so casters are unaffected.
    ///     No-ops for refs outside the selected cell block — those render normally.
    /// </summary>
    private void ApplyFormIdHeatmapTint(ref Matrix4x4 world, uint formId, float worldX, float worldY)
    {
        if (formId == 0)
        {
            return;
        }

        if (!IsInsideHeatmapCellBlock(worldX, worldY))
        {
            return;
        }

        var rgb = FormIdHeatmapPalette.ToVector3(_frameHeatmapRanking.Normalize(formId));
        world.M14 = rgb.X;
        world.M24 = rgb.Y;
        world.M34 = rgb.Z;
        world.M44 = 2f;
    }

    // Placed-NIF water geometry (WaterShaderProperty triangles diverted out of the drawable submesh
    // set at upload), retained together with its owning REFR. Each surface is transformed exactly once;
    // the registry dynamically republishes only owners that pass the renderer's non-spatial gates.
    private readonly PlacedNifWaterRegistry _nifWaterRegistry = new();
    private readonly bool _disableReferenceFrustum =
        EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.DisableReferenceFrustum);

    // A5 distance-LOD is now OFF by default — it was removing things the user wanted to see.
    // Opt back in with FALLOUT_VIEWER_REFERENCE_DISTANCE_LOD=1 once the bounds are trusted.
    private readonly bool _enableDistanceLod =
        EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.ReferenceDistanceLod);

    private Dictionary<(int gx, int gy), CellRecord>? _cells;
    private global::BethesdaMultitool.Core.WorldData.WorldSpatialIndex? _spatialIndex;
    private global::BethesdaMultitool.Core.WorldData.WorldRenderCache? _renderCache;
    private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
    private RetiredResourceDisposal? _retiredResources;
    private bool _disposed;

    // 3D-8: when Render(deferBlended: true) is used, the blended (transparent) reference submeshes are
    // NOT drawn inside Render — the caller invokes RenderBlendedDeferred() after the water pass so water
    // never paints over them. We stash the per-frame CBV address + frame index because the water pass
    // rebinds PerFrameCbv (its own uniforms) and the DSV, which RenderBlendedDeferred must re-establish.
    private ulong _deferredPerFrameCbvAddress;
    private int _deferredFrameIndex;
    private uint _deferredSceneDepthIndex = NoSceneDepth;
    private float _deferredSceneDepthNear;
    private float _deferredSceneDepthFar;
    private int _deferredSceneDepthSampleCount;

    public ReferenceRenderer12(
        GpuDevice12 gpu,
        GpuCommandRecorder12 recorder,
        GpuRingBuffer12 ringBuffer,
        GpuRootSignature12 rootSignature,
        GpuDescriptorHeapAllocator12 cbvSrvUavHeap,
        ReferenceMeshCache12 meshCache,
        GpuDeletionQueue12 deletionQueue,
        BethesdaGame game,
        ReferenceEnabledOverrideStore? enabledOverrides = null)
    {
        _gpu = gpu;
        _recorder = recorder;
        _ringBuffer = ringBuffer;
        _cbvSrvUavHeap = cbvSrvUavHeap;
        _deletionQueue = deletionQueue;
        _meshCache = meshCache;
        _enabledOverrides = enabledOverrides ?? new ReferenceEnabledOverrideStore();
        _memoryCensus = new ReferenceMemoryCensusGatherer12<CellRecord>(
            QueryMemoryCensusCell,
            IncludeInMemoryCensus,
            meshCache.GetMemoryDemandSourceKey,
            meshCache.GetMemoryDemandIdentity,
            Stopwatch.GetTimestamp);

        _pipelines = new ReferencePipelineFactory12(gpu, rootSignature, game);
        _placedDecals = new PlacedDecalPass12(meshCache, _pipelines, ringBuffer,
            batch => BuildOpaqueInstanceDrawConstants(batch, 0, out _));
        ShadowCasterReachRule = SunShadowCasterReachRule.For(game);
        if (game == BethesdaGame.Fallout4)
        {
            _textureLevels = new ReferenceTextureLevels12(meshCache.TextureCache);
            meshCache.TextureCache.ReadsWaitForLevels = true;
        }

        var blendedIndirectRequested = BlendedIndirectSubmissionPolicy.IsEnabled(game, BlendedIndirectOverride);
        if (OpaqueIndirectRequested || StaticOpaquePacketRequested || blendedIndirectRequested)
        {
            try
            {
                var indirectArguments = new IndirectArgumentDescription[4];
                indirectArguments[0].Type = IndirectArgumentType.ConstantBufferView;
                indirectArguments[0].ConstantBufferView.RootParameterIndex =
                    GpuRootSignature12.Slots.PerDrawCbv;
                indirectArguments[1].Type = IndirectArgumentType.VertexBufferView;
                indirectArguments[1].VertexBuffer.Slot = 0;
                indirectArguments[2].Type = IndirectArgumentType.IndexBufferView;
                indirectArguments[3].Type = IndirectArgumentType.DrawIndexed;
                var indirectSignatureDescription = new CommandSignatureDescription
                {
                    ByteStride = OpaqueIndirectCommand12.ByteStride,
                    IndirectArguments = indirectArguments,
                };
                _opaqueIndirectSignature = gpu.Device.CreateCommandSignature<ID3D12CommandSignature>(
                    indirectSignatureDescription,
                    rootSignature.RootSignature);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Core.Diagnostics.Logger.Instance.Warn(
                    "ReferenceRenderer12: ExecuteIndirect disabled because command-signature " +
                    "creation failed: {0}",
                    ex.Message);
            }
        }
        if (blendedIndirectRequested && _opaqueIndirectSignature is { } signature)
        {
            _blendedIndirect = new BlendedIndirectSubmission12(gpu, recorder, signature, LastStats);
        }
        if (_blendedIndirect is not null && BlendedStaticConstantsPolicy.IsEnabled(game))
        {
            _blendedStatic = new BlendedStaticConstants12(recorder, _blendedIndirect, LastStats);
        }
    }

    public int ReferencesDrawnLastFrame { get; private set; }
    public global::BethesdaMultitool.Core.WorldData.WorldRenderStats LastStats { get; } = new();

    /// <summary>
    ///     Model paths whose mesh resolved to nothing in the last resolve pass — the names behind
    ///     <c>ReferenceMeshMissing</c>. While streaming is in flight this also contains
    ///     still-decoding paths; sampled AFTER quiescence it is exactly the terminally-unresolvable
    ///     set, which is what capture harnesses report.
    /// </summary>
    public IReadOnlyList<string> LastFrameMissingMeshPaths => _lastFrameMissingMeshPaths;

    private readonly List<string> _lastFrameMissingMeshPaths = [];
    public bool DetailedProfilingEnabled { get; set; }
    public bool ShowInitiallyDisabled { get; set; }
    private int _placedLightCount;
    private double _placedLightTileBuildMilliseconds;
    private int _placedLightTileCount;
    private int _placedLightTileUploadBytes;
    private double _placedLightTileAverageLights;
    private int _placedLightTileMaxLights;
    private double _placedLightTileEmptyPercent;
    private string? _placedLightTileFallbackReason;
    private bool _fnvActiveAdtLightingEnabled;
    private bool _fnvProjectedSunShadowActive;
    private bool _fnvActiveAdtFogEnabled;
    private bool _fnvActiveAdtFogSupported;
    private float _externalEmittanceGameHour = 12f;
    private AtmosphereState.ClimateTiming? _externalEmittanceClimateTiming;

    /// <summary>
    ///     Sets the number of point lights uploaded to t9 for the current scene pass. Active retail
    ///     ID193/BSSM_ADT is exact only at zero: any positive world list fails closed because retail
    ///     associates and orders non-shadow lights per geometry rather than camera-globally.
    /// </summary>
    public void SetPlacedLightCount(int count) => _placedLightCount = Math.Max(count, 0);

    /// <summary>
    ///     Supplies the host-built tiled-forward mask telemetry for the next main reference pass.
    ///     Mirror/capture bindings may replace the pending values after that pass, but cannot mutate
    ///     the already-published <see cref="LastStats" /> row.
    /// </summary>
    public void SetPlacedLightTileTelemetry(
        double buildMilliseconds,
        int tileCount,
        int uploadBytes,
        double averageLights,
        int maxLights,
        double emptyPercent,
        string? fallbackReason)
    {
        _placedLightTileBuildMilliseconds = Math.Max(0, buildMilliseconds);
        _placedLightTileCount = Math.Max(0, tileCount);
        _placedLightTileUploadBytes = Math.Max(0, uploadBytes);
        _placedLightTileAverageLights = Math.Max(0, averageLights);
        _placedLightTileMaxLights = Math.Max(0, maxLights);
        _placedLightTileEmptyPercent = Math.Clamp(emptyPercent, 0, 100);
        _placedLightTileFallbackReason = fallbackReason;
    }

    /// <summary>
    ///     Supplies the global gates for the bounded active ID193/BSSM_ADT path. SLS2000 has no
    ///     projected-shadow sampler. Fog requires the finite, unrepaired source subset and the
    ///     exact effective atmosphere values bound for this pass; unsupported states retain fallback.
    /// </summary>
    public void SetFnvActiveAdtBaseState(
        bool lightingEnabled,
        bool projectedSunShadowActive,
        bool fogEnabled,
        bool hasSupportedFog = false)
    {
        _fnvActiveAdtLightingEnabled = lightingEnabled;
        _fnvProjectedSunShadowActive = projectedSunShadowActive;
        _fnvActiveAdtFogEnabled = fogEnabled;
        _fnvActiveAdtFogSupported = hasSupportedFog;
    }

    /// <summary>
    ///     Supplies the clock used by weather-backed REGN XEMI sources. This only changes draw
    ///     constants; geometry, placement lists, and decoded mesh identities remain reusable.
    /// </summary>
    public void SetExternalEmittanceState(
        float gameHour,
        AtmosphereState.ClimateTiming? climateTiming)
    {
        _externalEmittanceGameHour = float.IsFinite(gameHour) ? gameHour : 12f;
        _externalEmittanceClimateTiming = climateTiming;
    }

    /// <summary>
    ///     Selects the R32 scene-depth SRV used by eligible effects in the next deferred blended
    ///     pass. The host must transition the resource to DepthRead|PixelShaderResource and bind
    ///     its read-only DSV before <see cref="RenderBlendedDeferred" />. <see cref="NoSceneDepth" />
    ///     retains the established hardware-only path.
    /// </summary>
    public void SetSceneDepth(uint depthBindlessIndex, float nearPlane, float farPlane, int sampleCount = 1)
    {
        if (depthBindlessIndex == NoSceneDepth || !float.IsFinite(nearPlane) ||
            !float.IsFinite(farPlane) || nearPlane <= 0f || farPlane <= nearPlane || sampleCount < 1)
        {
            _deferredSceneDepthIndex = NoSceneDepth;
            _deferredSceneDepthNear = 0f;
            _deferredSceneDepthFar = 0f;
            _deferredSceneDepthSampleCount = 0;
            return;
        }

        _deferredSceneDepthIndex = depthBindlessIndex;
        _deferredSceneDepthNear = nearPlane;
        _deferredSceneDepthFar = farPlane;
        _deferredSceneDepthSampleCount = sampleCount;
    }

    /// <summary>How many placed decals the last frame drew.</summary>
    internal int PlacedDecalsDrawn => _placedDecals.Drawn;

    /// <summary>How many placed decals still look for the surface they lie on.</summary>
    internal int PlacedDecalsSearching => _placedDecals.Searching;

    /// <summary>How many placed decals have no surface in front of them.</summary>
    internal int PlacedDecalsWithoutSurface => _placedDecals.WithoutSurface;

    /// <summary>
    ///     Collects the placed decals that the frame drawn last by
    ///     <see cref="Render(Matrix4x4, VisibilityCylinder, bool, Matrix4x4?, Vector3, CullCameraPose?, Vector3?, Vector3?, bool, bool, int, Vector3?)" />
    ///     shows.
    /// </summary>
    /// <param name="cylinder">What the viewer draws.</param>
    /// <returns>Whether <see cref="RenderPlacedDecals" /> has anything to draw.</returns>
    internal bool CollectPlacedDecals(VisibilityCylinder cylinder)
    {
        if (_cells is null || _renderCache is not { HasDecalRecords: true } cache || _deferredPerFrameCbvAddress == 0)
        {
            return false;
        }

        var visibility = VisibilityKey;
        return _placedDecals.Collect(EnumerateVisibleCells(cylinder), _cells, cache, cylinder.Position,
            _frameRenderOrigin, in _frameFrustum, _spatialIndex?.CellSize ?? WorldGridConstants.CellSize,
            decal => visibility.IsVisible(decal, _enabledOverrides, DayNightStates));
    }

    /// <summary>
    ///     Draws what <see cref="CollectPlacedDecals" /> collected. The host has made the depth readable, bound its
    ///     read-only view and passed it to <see cref="SetSceneDepth" />.
    /// </summary>
    internal void RenderPlacedDecals()
    {
        if (_deferredPerFrameCbvAddress == 0 || _deferredSceneDepthIndex == NoSceneDepth || _renderCache is not { } cache)
        {
            return;
        }

        var commands = _recorder.CommandList;
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, _deferredPerFrameCbvAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(commands, _cbvSrvUavHeap.BindlessHeapStartGpu);
        _placedDecals.Draw(commands, _deferredFrameIndex, cache, new NifSceneDepthView(
            _deferredSceneDepthIndex, _deferredSceneDepthSampleCount, _deferredSceneDepthNear, _deferredSceneDepthFar));
    }

    /// <summary>
    ///     When <c>false</c> (default), engine "marker" objects (XMarker/heading, map/travel/door
    ///     markers, encounter/idle markers) are culled — matching the game, which never renders them
    ///     in play. Driven by <c>RenderableReference.IsMarker</c> (model-path classification).
    /// </summary>
    public bool ShowMarkers { get; set; }

    /// <summary>
    ///     LAND/GRAS vegetation visibility. On by default; filtered before mesh resolution so an
    ///     off toggle avoids decoding and uploading grass NIFs.
    /// </summary>
    public bool ShowGrass { get; set; } = true;

    /// <summary>
    ///     When <c>false</c> (default), imposter references (low-detail distant LOD stand-ins) are
    ///     culled. In a full-detail render the whole worldspace is loaded, so the real STAT/SCOL
    ///     geometry each imposter stands in for is already present — matching the engine, which hides
    ///     the imposter once that geometry's region loads. Driven by <c>RenderableReference.IsImposter</c>.
    /// </summary>
    public bool ShowImposters { get; set; }

    /// <summary>
    ///     Current-hour day/night reference states (scripted street lights, glow FX, fire barrels).
    ///     Owned and re-evaluated by the host as the game hour advances; its Version joins
    ///     <see cref="VisibilityKey" /> so every cull/shadow/water cache refreshes when a scripted
    ///     light network flips at dawn or dusk.
    /// </summary>
    public DayNightRefStateStore? DayNightStates { get; set; }

    /// <summary>
    ///     Exact non-spatial visibility snapshot for renderer-adjacent caches. This intentionally omits
    ///     camera/cylinder state and the host's global Meshes parent.
    /// </summary>
    internal ReferenceVisibilityKey VisibilityKey => ReferenceVisibilityKey.Capture(
        _enabledOverrides,
        _hiddenCategories,
        ShowInitiallyDisabled,
        ShowGrass,
        ShowMarkers,
        ShowImposters,
        DayNightStates);

    // Per-category visibility filter. References whose RenderableReference.Category is in this set are
    // culled (e.g. activators hidden by the user in the 3D view; the 2D legend's hidden set for the
    // top-down overlay). Mutated only via SetHiddenCategories, which invalidates the cull cache.
    private readonly HashSet<PlacedObjectCategory> _hiddenCategories = [];

    /// <summary>
    ///     Replaces the set of <see cref="PlacedObjectCategory" /> values whose references are hidden.
    ///     Invalidates the cull cache so the next frame re-filters. Pass an empty set to show all.
    /// </summary>
    public void SetHiddenCategories(IEnumerable<PlacedObjectCategory> hidden)
    {
        // Change-DETECTING: the cull cache key does not carry the category set, so this setter is the
        // only thing that invalidates for it — but invalidating on an IDENTICAL set is pure waste.
        // The 2D map's top-down overlay calls this twice per render pass (apply the legend's set, then
        // restore the 3D view's own set in its finally block), which pinned the cull cache invalid on
        // every pass of a static whole-worldspace overlay: measured cullCacheHit=False on 583/583
        // WastelandNV zoom-to-fit passes at 52-130 ms of cull each, re-testing 1.29 M candidates that
        // could not have changed. With both sets equal — the common case, and always so when neither
        // view hides anything — this is now a no-op and the cache survives.
        _categoryScratch.Clear();
        foreach (var category in hidden) _categoryScratch.Add(category);
        if (_categoryScratch.SetEquals(_hiddenCategories)) return;

        _hiddenCategories.Clear();
        foreach (var category in _categoryScratch) _hiddenCategories.Add(category);
        _cullCacheValid = false;
    }

    /// <summary>Reusable buffer for <see cref="SetHiddenCategories" />'s change detection (render
    /// thread only, like the rest of the cull scratch state).</summary>
    private readonly HashSet<PlacedObjectCategory> _categoryScratch = [];

    /// <summary>
    ///     Number of per-draw allocations that didn't fit the shared ring buffer this frame and were
    ///     skipped (instead of throwing + abandoning the whole frame). Non-zero means the scene is
    ///     denser than the ring can hold in one frame — raise <c>FALLOUT_VIEWER_RING_BUFFER_MB</c>.
    ///     Surfaced in the HUD so the soft cap is visible rather than silent.
    /// </summary>
    public int LastFrameDrawsTruncated { get; private set; }

    /// <summary>
    ///     World-space authored water geometry detected on currently eligible placed-reference NIFs
    ///     (cave/pool/reflecting-pool water). The host hands this to
    ///     <see cref="WaterRenderer12.SetNifWaterPlanes" /> so placed water renders with the real water
    ///     shader instead of a flat slab. The published list reference remains stable while its contents
    ///     track per-reference, authored, category, grass, marker, and imposter visibility. It remains
    ///     independent of the host's global Meshes parent because the water pass is a sibling layer.
    /// </summary>
    public IReadOnlyList<NifWaterGeometry> NifWaterPlanes =>
        _nifWaterRegistry.GetPublished(VisibilityKey, _enabledOverrides);

    private bool _streamingThrottled = true;

    /// <summary>
    ///     When <c>false</c>, the per-frame mesh-streaming budget (upload count + time + bytes, decode
    ///     starts + concurrency) is lifted so a single <see cref="Render(Matrix4x4, VisibilityCylinder)"/> loads everything visible
    ///     instead of the live loop's smoothness-preserving trickle. Used by the on-demand top-down
    ///     overlay, which has no framerate target; the live 60fps loop leaves it <c>true</c>.
    ///     Forwards to the shared <see cref="ReferenceMeshCache12.StreamingThrottled"/>.
    /// </summary>
    public bool StreamingThrottled
    {
        get => _streamingThrottled;
        set
        {
            _streamingThrottled = value;
            _meshCache.StreamingThrottled = value;
        }
    }

    public void LoadData(
        global::BethesdaMultitool.Core.WorldData.WorldRenderCache renderCache,
        Dictionary<(int gx, int gy), CellRecord> cells,
        global::BethesdaMultitool.Core.WorldData.WorldSpatialIndex? spatialIndex)
    {
        // The game is deliberately not part of the frame reuse key: this explicit world-load seam
        // invalidates both the packet and its debounced candidate before the new game is visible.
        RetireOpaqueSubmissionPacket();
        ReleaseBatchResidency();
        _meshCache.ResetMemoryDemand();
        // The census holds the old world's cells; cancel and clear it before they are replaced.
        CancelLiveMemoryCensus(CensusCancelReason.World);
        _publishedCensus = null;
        _memoryCensusOverflowLatch = null;
        _memoryCensusEscapeStreak = 0;
        _memoryCensusRefreshQueued = false;
        _memoryStandInFrames = 0;
        _memoryStandInSinceTimestamp = 0;
        _inFlightBoundsGrowth = 0f;
        _publishedBoundsGrowth = 0f;
        _memoryProtectionOverflowLatch = null;
        _memoryProtectionOverflowConsumed = false;
        unchecked { _worldGeneration++; }
        _renderCache = renderCache;
        _cells = cells;
        _spatialIndex = spatialIndex;
        _placedDecals.Clear();
        _tallGrassWindSupported = FnvTallGrassWind.IsSupported(renderCache.Game);
        _instancedBlendGrassSupported = GrassShaderProfile.InstancedBlendForGame(renderCache.Game).Enabled;
        _grassDistanceEnvelope = GrassScatterProfile.ForGame(renderCache.Game).DistanceEnvelope;
        _classicSpecularLodProfile = ClassicSpecularLodProfile.ForGame(renderCache.Game);
        // Per-game grass shaders. Resolved here — beside the other ForGame registries — because this
        // is where the loaded game first reaches the renderer; the pipeline factory is constructed
        // earlier, so its grass PSOs are built lazily on first grass draw.
        _pipelines.SetGrassShaderProfile(GrassShaderProfile.ForGame(renderCache.Game));
        _pipelines.SetInstancedGrassShaderProfile(
            GrassShaderProfile.InstancedForGame(renderCache.Game));
        _pipelines.SetInstancedBlendGrassShaderProfile(
            GrassShaderProfile.InstancedBlendForGame(renderCache.Game));
        if (_grassDistanceEnvelope.Enabled)
        {
            Core.Diagnostics.Logger.Instance.Info(
                "ReferenceRenderer12: grass distance envelope start={0} range={1} hardEnd={2}; " +
                "the active horizontal render radius may cap the hard end.",
                _grassDistanceEnvelope.FadeStart,
                _grassDistanceEnvelope.FadeRange,
                _grassDistanceEnvelope.HardEnd);
        }
        // The reference set + spatial index changed — the cached cull survivors are stale, and so
        // are any frozen batches built from them.
        _cullCacheValid = false;
        _lastBuildValid = false;
        unchecked { _batchInvalidationGeneration++; }
        unchecked { BatchContentVersion++; }
        _poseRefresh.Reset();
        // Drop placed-NIF water ownership so it cannot leak across worldspace loads. The registry
        // clears its stable publication list in place for consumers that retained the reference.
        _nifWaterRegistry.Clear();

        // Size the resident-mesh LRU to this worldspace's distinct-mesh working set so it holds the
        // whole set rather than thrashing (evict → re-decode → re-upload) when the count exceeds the
        // default cap. No-op when the capacity env knob pins a fixed cap (auto-size off).
        var uniqueMeshKeys = global::BethesdaMultitool.Core.WorldData.WorldMeshKeyCount.Count(renderCache, cells.Values);
        var plannedCapacity = Core.Resources.ReferenceMeshCapacityPlanner.Plan(uniqueMeshKeys);
        Core.Diagnostics.Logger.Instance.Info(
            "ReferenceRenderer12: {0} distinct mesh keys (re-skin variants, actors, decals, grass) → mesh LRU capacity {1}.",
            uniqueMeshKeys, plannedCapacity);
        _meshCache.SetMeshCapacity(plannedCapacity);
    }

    /// <summary>
    ///     Applies the bounded active-retail ID193/BSSM_ADT identity at submission time. The decoded
    ///     PS1-family mode is reused only as a conservative ordinary-static material classifier;
    ///     no dormant SLS1009/SLS1013 pass is activated or counted.
    /// </summary>
    private Vector4 ResolveTextureState(CachedSubmesh12 submesh)
    {
        var state = submesh.TextureState;
        // SpeedTree leaf cards never receive a sun shadow in retail (STLEAF*.vso declare no shadow
        // input; STLEAF2000/2001.pso bind only DiffuseMap). Applied to FO3 as well as FNV because they
        // share the STLEAF shader family and the same .spt pipeline. Kept OUTSIDE the FNV block below
        // deliberately: that block also decides ADT-base eligibility, which is recovered for FNV only,
        // and widening it would drag FO3 onto an unrecovered path for an unrelated reason.
        // Oblivion joined 2026-08-19 (user report: hard shadow edge halfway down each leaf card at
        // noon): TES4 ships NO shadow-map sampling in any shaderpackage shader — its tree darkening
        // is the authored CNAM canopy dimming, which the viewer already applies. Sampling our
        // cascades on a CAMERA-facing card whose caster was re-faced LIGHT-perpendicular
        // (SHADOW_CARD_LIGHT_FACING) self-shadows the card's lower half with a hard boundary at
        // the caster plane. Leaves keep casting (canopy shadows on trunks/ground are the feature);
        // only the leaf RECEIVE is exempt, exactly like FNV/FO3.
        if (_renderCache?.Game is Core.Games.BethesdaGame.FalloutNewVegas
            or Core.Games.BethesdaGame.Fallout3
            or Core.Games.BethesdaGame.Oblivion && submesh.IsLeafBillboard)
        {
            state.Z = (uint)MathF.Round(state.Z)
                | FnvActiveAdtBasePolicy.RuntimeSpeedTreeLeafNoSunShadowFlag;
        }

        // Grass shadow fallback follows the STLEAF pattern above — hoisted OUT of the FNV-only ADT
        // block (FO3 parity 2026-08-10): both games ship byte-identical GRASS2002 shaders, so the
        // shared-shader fallback approximation applies to FO3 grass too now that FO3 plants grass.
        // Shared-shader fallback only: retail shadows grass's SUN term but never its ambient
        // (GRASS2002.pso), which the shared shader cannot express — exempting the draw entirely is
        // the closer approximation there. The per-game grass shader implements the real split and
        // ignores this bit.
        if (_renderCache?.Game is Core.Games.BethesdaGame.FalloutNewVegas
            or Core.Games.BethesdaGame.Fallout3 && submesh.IsTallGrass)
        {
            state.Z = (uint)MathF.Round(state.Z)
                | FnvActiveAdtBasePolicy.RuntimeFnvGrassNoSunShadowFlag;
        }

        // Video-settings "Shadows on grass" OFF: TallGrass carries the no-sun-shadow bit here;
        // scattered LAND grass has no submesh marker, so its OR happens at the instanced-batch
        // call site where the grass route is known. Retail semantics are receive-only — the
        // caster side is already excluded unconditionally (grassNeverCasts).
        if (!_grassShadowsEnabled && submesh.IsTallGrass)
        {
            state.Z = (uint)MathF.Round(state.Z)
                | FnvActiveAdtBasePolicy.RuntimeFnvGrassNoSunShadowFlag;
        }

        if (_renderCache?.Game == Core.Games.BethesdaGame.FalloutNewVegas)
        {
            // ADT-base eligibility stays FNV-only per the documented recovery scope; the grass
            // bit above is already set, and ApplyRuntimeFlags preserves incoming flags.
            var eligibility = ResolveFnvActiveAdtBaseEligibility(submesh);
            state.Z = FnvActiveAdtBasePolicy.ApplyRuntimeFlags(
                eligibility,
                (uint)MathF.Round(state.Z),
                allowAlphaTested: FnvAdtAlphaTestEnabled);
        }
        return state;
    }

    /// <summary>
    ///     Applies the "Window reflections" video setting (<see cref="WindowReflectionsEnabled" />,
    ///     retail <c>bDynamicWindowReflections</c>) at per-draw constants fill: when OFF, every
    ///     window-flagged classic env-map draw — FNV BSShaderFlags bit 21 SLS2058 glass AND the
    ///     TES3/TES4-era NiTextureEffect sphere maps, which ride the same window sign convention —
    ///     has its env slot suppressed (x = −1, scale 0) so the glass renders as plain textured
    ///     geometry. Ordinary non-window env maps (FO3/FNV shiny metal, FO4 BGSM cubes) are
    ///     untouched. The .w lane is the per-draw fog code the fog term reads for every draw regardless of env
    ///     state: the blend equation, and for Fallout 3 / New Vegas the shader family and the engine's
    ///     destination-blend toggles (<see cref="ClassicFogRule" />, FNV-SKYFX B1, B2).
    /// </summary>
    private Vector4 ResolveEnvMapState(CachedSubmesh12 submesh)
    {
        var state = submesh.EnvMapState;
        if (!_windowReflectionsEnabled && submesh.ClassicEnvMapUsesWindowReflection)
        {
            state.X = -1f;
            state.Y = 0f;
            state.Z = 0f;
        }

        state.W = ClassicFogRule.EncodeShaderCode(
            submesh.BlendOperation,
            ClassicFogRule.ResolveFamily(
                _renderCache?.Game ?? BethesdaGame.Unknown,
                submesh.IsNoLightingShader),
            submesh.AlphaBlend,
            submesh.DstBlendMode);
        return state;
    }

    private FnvActiveAdtBaseEligibility ResolveFnvActiveAdtBaseEligibility(CachedSubmesh12 submesh) =>
        new(
            _renderCache?.Game ?? Core.Games.BethesdaGame.Unknown,
            _fnvActiveAdtLightingEnabled,
            _placedLightCount,
            _fnvProjectedSunShadowActive,
            _fnvActiveAdtFogEnabled,
            submesh.AlphaBlend,
            submesh.AlphaTest,
            submesh.MaterialAlpha,
            submesh.MaterialAlphaController is not null,
            submesh.ClassicBasicShaderMode,
            submesh.AlphaTestFunction,
            _fnvActiveAdtFogSupported);

    private string? ResolveFnvActiveAdtBaseFallbackReason()
    {
        if (_renderCache?.Game != Core.Games.BethesdaGame.FalloutNewVegas)
        {
            return null;
        }

        if (!_fnvActiveAdtLightingEnabled)
        {
            return "lighting-disabled";
        }

        if (_placedLightCount > 0)
        {
            return "per-geometry-local-light-selection-unrecovered";
        }

        if (_fnvProjectedSunShadowActive)
        {
            return "projected-shadow-permutation-unrecovered";
        }

        return _fnvActiveAdtFogEnabled && !_fnvActiveAdtFogSupported
            ? "fog-source-outside-finite-adt-subset"
            : null;
    }

    /// <summary>
    ///     Records color-pass submissions that selected a recovered route or hit its explicit
    ///     fail-closed fallback. The decoded mode alone is not sufficient: BS34 assets are shared
    ///     with Fallout 3, where <see cref="ResolveTextureState" /> intentionally leaves both route
    ///     and FNV fallback telemetry disabled.
    /// </summary>
    private void ObserveFnvActiveAdtBaseDraw(
        CachedSubmesh12 submesh,
        Vector4 textureState,
        int instanceCount)
    {
        if (instanceCount <= 0 ||
            _renderCache?.Game != Core.Games.BethesdaGame.FalloutNewVegas)
        {
            return;
        }

        var flags = (uint)MathF.Round(textureState.Z);
        if (submesh.ClassicBasicShaderMode == FnvClassicBasicShaderMode.None)
        {
            return;
        }

        if ((flags & FnvActiveAdtBasePolicy.RuntimeActiveAdtFlag) == 0)
        {
            LastStats.ReferenceFnvActiveAdtBaseFallbackDraws++;
            LastStats.ReferenceFnvActiveAdtBaseFallbackInstances += instanceCount;
            LastStats.ReferenceFnvClassicBasicFallbackDraws++;
            LastStats.ReferenceFnvClassicBasicFallbackInstances += instanceCount;
            var reason = ResolveFnvActiveAdtBaseFallbackReason()
                ?? "outside-active-adt-base-subset";
            LastStats.ReferenceFnvActiveAdtBaseFallbackReason ??= reason;
            LastStats.ReferenceFnvClassicBasicFallbackReason ??= reason;
            return;
        }

        LastStats.ReferenceFnvActiveAdtBaseDraws++;
        LastStats.ReferenceFnvActiveAdtBaseInstances += instanceCount;
        if ((flags & FnvActiveAdtBasePolicy.RuntimeActiveAdtVertexColorFlag) != 0)
        {
            LastStats.ReferenceFnvActiveAdtBaseVertexColorDraws++;
            LastStats.ReferenceFnvActiveAdtBaseVertexColorInstances += instanceCount;
        }
    }

    /// <summary>
    ///     Sets the camera world-space right/up basis used to re-face SpeedTree leaf cards to the camera
    ///     in the leaf-billboard vertex shader. The host computes it from the inverse view matrix (the
    ///     same source as <c>SkyBillboardRenderer12</c>) and calls this each frame before <see cref="Render(Matrix4x4, VisibilityCylinder, bool, Matrix4x4?, Vector3, CullCameraPose?, Vector3?, Vector3?, bool, bool, int, Vector3?)" />.
    /// </summary>
    public void SetLeafBillboardBasis(Vector3 cameraRight, Vector3 cameraUp)
    {
        // .W = LeafLighting.y normal-puff strength (see the field comment) — must survive every update.
        _leafBillboardRight = new Vector4(cameraRight, LeafLightingAdjust);
        _leafBillboardUp = new Vector4(cameraUp, 0f);
    }

    /// <summary>
    ///     Sets the SpeedTree wind state used by the leaf-billboard vertex shader to sway leaf cards
    ///     Engine leaf rock/rustle (BSTreeManager::UpdateWindMatrices + SpeedTreeLeafShader
    ///     wind timers, ported in <see cref="Core.Formats.SpeedTree.SpeedTreeWindRig" />). The
    ///     shader-facing uWind packs (rockAmount, rockPhase, rustleAmount, rustlePhase) — both
    ///     engine <c>RockParams.z</c>/<c>RustleParams.z</c> scalars are constructor-1.0, so they
    ///     need no uniform. <paramref name="direction" /> is unused by those two recovered models
    ///     (TallGrass uses fixed world +Y), but drives the distinct FO4 bendable-spline equation;
    ///     <paramref name="strength" /> = the weather wind-speed byte / 255 (0 is SpeedTree rest;
    ///     TallGrass still applies its recovered minimum magnitude);
    ///     <paramref name="timeSeconds" /> the animation clock; <paramref name="turbulence" /> is
    ///     the FO4 WTHR DATA byte 19 fraction. Call each frame before
    ///     <see cref="Render(Matrix4x4, VisibilityCylinder, bool, Matrix4x4?, Vector3, CullCameraPose?, Vector3?, Vector3?, bool, bool, int, Vector3?)" />.
    ///     <para>
    ///         LIVE-LOOP ONLY. Unlike the leaf billboard basis, this is not per-frame state a later frame
    ///         re-supplies: the rig INTEGRATES its oscillator clocks from the (strength, time) history it
    ///         is fed. A one-shot offscreen render that pins a pose through here (map overlay, export,
    ///         thumbnail) therefore corrupts the live sway — passing time 0 leaves foldStrength 0, and the
    ///         next live frame's phase-continuity rescale (<c>_matrixTimes *= foldStrength / S</c>) zeroes
    ///         every oscillator, restarting all four canopy groups in unison at the cos extreme. Use
    ///         <see cref="SetWindForCapture" /> for anything that is not the live per-frame loop.
    ///     </para>
    /// </summary>
    public void SetWind(
        Vector2 direction,
        float strength,
        float timeSeconds,
        float turbulence = 0f)
    {
        _captureWindActive = false;
        _windDirection = Fo4BendableSplineWind.NormalizeDirection(direction);
        _windStrength = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0f;
        _windTurbulence = float.IsFinite(turbulence) ? Math.Clamp(turbulence, 0f, 1f) : 0f;
        _animationClockSeconds = float.IsFinite(timeSeconds) ? timeSeconds : 0f;
        _windRig.Tick(_windStrength, (float)_animationClockSeconds);
        _wind = new Vector4(_windRig.RockAmount, _windRig.RockPhase, _windRig.RustleAmount, _windRig.RustlePhase);
    }

    /// <summary>
    ///     Selects a deterministic profiler-capture pose without mutating the live history-driven wind
    ///     rig. The capture rig replays constant current wind from rest at its canonical fixed cadence.
    ///     <para>
    ///         This is the seam EVERY non-live renderer must use — profiler captures, the 2D map's
    ///         top-down overlay, one-shot exports. The selection is per-render host state that the live
    ///         loop's <see cref="SetWind" /> clears on its next tick, so an offscreen pose pin can never
    ///         perturb the live rig's integrated phase.
    ///     </para>
    /// </summary>
    public void SetWindForCapture(
        Vector2 direction,
        float strength,
        float timeSeconds,
        float turbulence = 0f)
    {
        _windDirection = Fo4BendableSplineWind.NormalizeDirection(direction);
        _windStrength = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0f;
        _windTurbulence = float.IsFinite(turbulence) ? Math.Clamp(turbulence, 0f, 1f) : 0f;
        _animationClockSeconds = float.IsFinite(timeSeconds) ? timeSeconds : 0f;
        _captureWindRig.ResetAndReplayConstantWind(_windStrength, (float)_animationClockSeconds);
        _captureWindActive = true;
        _wind = new Vector4(
            _captureWindRig.RockAmount,
            _captureWindRig.RockPhase,
            _captureWindRig.RustleAmount,
            _captureWindRig.RustlePhase);
    }

    /// <summary>
    ///     Per-game <c>fLeaf*</c> wind settings for the rig (Oblivion ships them as esm GMSTs with
    ///     values that change behavior — steady amounts, slower rock; FNV/FO3 run compiled
    ///     defaults). Idempotent; call whenever the loaded game is known.
    /// </summary>
    public void SetWindProfile(Core.Formats.SpeedTree.SpeedTreeWindProfile profile)
    {
        _windRig.Profile = profile;
        _captureWindRig.Profile = profile;
    }

    /// <summary>
    ///     Camera pose key for the translation-TOLERANT cull cache — see the
    ///     <c>cullCameraPose</c> parameter docs on the main <c>Render</c> overload.
    /// </summary>
    public readonly record struct CullCameraPose(Vector3 Forward, float FovYRadians, float Aspect);

    /// <summary>Max camera drift (world units, Chebyshev) the tolerant cull cache absorbs.</summary>
    private const float CullPositionSlack = 512f;

    /// <summary>
    ///     Max camera ROTATION (degrees) the tolerant cull cache absorbs, the angular twin of
    ///     <see cref="CullPositionSlack" />. The establishment cull widens its frustum half-angles by
    ///     the same amount, so the cached survivor set stays a provable SUPERSET for any orientation
    ///     within the slack — the draw pass then trims it back with the frame's exact frustum
    ///     (<see cref="PassesExactCull" />), so the drawn set is unchanged.
    ///     <para>
    ///         Without this the pose compare was byte-exact on the camera basis, so a single pixel of
    ///         mouse movement re-culled the whole candidate set: measured at a 0% cache hit rate and
    ///         ~55 ms of cull per frame for the entire duration of a turn, against 70-75% and ~0 ms
    ///         while travelling in a straight line.
    ///     </para>
    ///     <para>
    ///         4 deg is ~2x the slack a steady orbit needs before translation becomes the binding
    ///         constraint again, and costs ~9% more survivors (the widened frustum's extra solid
    ///         angle). Larger values buy longer reuse during fast turns at the cost of a bigger
    ///         batched superset — hence the 20 deg clamp.
    ///     </para>
    /// </summary>
    private static readonly float CullAngleSlackRadians =
        EnvironmentVariables.GetClampedInt(EnvironmentVariables.Viewer.TolerantCullDegrees, 4, 0, 20)
        * (MathF.PI / 180f);

    /// <summary>Keeps the broadphase frustum armed while the shadow caster ring is active (see the
    /// broadphase comment in Render). "0" restores the previous unfiltered broadphase.</summary>
    private static readonly bool BroadphaseShadowFrustumEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.BroadphaseShadowFrustum) != "0";

    /// <summary>Per-cascade culling of the shadow replay (see SortBatchInstancesByCascade).
    /// "0" submits the whole caster set to every cascade — the pre-change behaviour.</summary>
    private static readonly bool ShadowCascadeCullEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.ShadowCascadeCull) != "0";

    /// <summary>
    ///     Tolerant-mode debounce for the mesh-bounds generation: a NEW mesh resolve tightens cull
    ///     spheres, which the exact path treats as an immediate invalidation — but during active
    ///     streaming that means a re-cull EVERY frame (each frame resolves something), which is
    ///     precisely the 6-7ms/frame cost this cache exists to kill. Bounds tightening is a visual
    ///     nicety (edge refs pop in with the corrected sphere), not a safety property — the widened
    ///     establishment cull keeps everything already visible — so the tolerant path refreshes for
    ///     it at most once per this many frames (~0.5s at 60fps).
    /// </summary>
    private const int CullStreamingRefreshFrames = 30;

    private CullCameraPose? _cullCachePose;
    private Vector3 _cullCachePosition;
    private float _cullCacheRadius;

    /// <summary>
    ///     cos(angular slack) the ESTABLISHMENT cull was widened by, captured when the cache was
    ///     written. Storing the establishment-time value rather than reading the constant at compare
    ///     time keeps the cache honest if the slack ever becomes dynamic, and lets a declined widening
    ///     (orthographic) fall back to an exact compare via the 1f sentinel. Never read unless
    ///     <see cref="_cullCacheValid" /> is set, so it needs no explicit reset.
    /// </summary>
    private float _cullCacheForwardCos = 1f;

    private int _framesSinceCull;

    /// <summary>Bumped on every fresh cull — identifies the survivor-set generation (batch reuse keys on it).</summary>
    private int _cullEpoch;

    /// <summary>
    ///     Published envelope (with its survivors' Z extent), camera motion and build estimate of the tolerant pose
    ///     refresh: the cull is refreshed ahead of the camera before it leaves the envelope the published batches
    ///     were culled for.
    /// </summary>
    private readonly ReferencePoseRefreshState _poseRefresh = new();

    // === Batch reuse on quiesced frames ===
    // When the cull cache hit, the render origin (snapped by the host) is unchanged, and the LAST
    // build frame streamed nothing (quiescent: every mesh + texture resolved, zero uploads/misses,
    // hence zero evictions mid-build), the frozen batches re-draw. Refresh-only blockers may also
    // spend a bounded slice populating an invisible staging set while those batches draw. Safety
    // rails: any resident-mesh eviction bumps the cache's
    // EvictionGeneration (frozen batches reference CachedSubmesh12 GPU buffers), and the draw pass
    // re-tests every instance against the current exact frustum (PassesExactCull), so a frozen
    // WIDENED batch stays visually exact while the camera drifts inside the cull slack.
    private static readonly bool BatchReuseEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.BatchReuse) != "0";

    /// <summary>Unified transparency stream (default ON): blended reference draws and FNV water
    /// batches merge into ONE back-to-front sequence — the engine's single depth-sorted alpha
    /// stream (decompile-proven; see the fnv_alpha_zwrite_order_re memory note). "0" restores the
    /// split hoisted-blend → below-water → water → deferred-blend pass order.</summary>
    internal static readonly bool UnifiedTransparencyEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.UnifiedTransparency) != "0";

    /// <summary>Engine z-write rule inside the unified stream (default ON): per-draw z-write is
    /// the decompile-proven ambient-ON minus the authored exceptions baked into
    /// <c>CachedSubmesh12.EngineZWriteOff</c> (decal / hair flag / NoLighting flags2-bit0-clear) —
    /// so an ordinary blended LIT shape writes depth, which is what resolves WhiteHorseNettle.
    /// "0" falls back to the legacy blend+test+threshold classification for the per-draw choice.
    /// Effective ONLY while the stream is interleaving (stream-off routes always use the legacy
    /// hoist, decided at routing time — the serialized bits are env-blind).</summary>
    internal static readonly bool EngineZWriteEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.EngineZWrite) != "0";

    /// <summary>
    ///     Diagnostic: FALLOUT_VIEWER_BLEND_TRACE=&lt;hex REFR FormID&gt; logs every unified-stream
    ///     draw belonging to that placed reference — sorted position, source shape block, view-depth
    ///     key, and the resolved depth write/test — the exact data needed to diagnose "shape A
    ///     composites over shape B" reports. 0 (unset) in normal runs.
    /// </summary>
    private static readonly uint BlendTraceFormId =
        uint.TryParse(
            EnvironmentVariables.Get("FALLOUT_VIEWER_BLEND_TRACE")?.Replace("0x", "", StringComparison.OrdinalIgnoreCase),
            System.Globalization.NumberStyles.HexNumber, null, out var blendTraceId)
            ? blendTraceId
            : 0;

    /// <summary>
    ///     Opt-in provenance audit for one placed reference. When the target reaches a texture-ready
    ///     main-scene batch, <c>reference-texture-override</c> records the retained REFR/base/MODS
    ///     identity and verifies the resolved DDS keys are present on the materialized GPU submesh.
    ///     Unset in normal runs, so there is no per-reference work on the hot path.
    /// </summary>
    private static readonly uint ReferenceOverrideTraceFormId =
        uint.TryParse(
            EnvironmentVariables.Get(EnvironmentVariables.Viewer.ReferenceOverrideTrace)
                ?.Replace("0x", "", StringComparison.OrdinalIgnoreCase),
            System.Globalization.NumberStyles.HexNumber, null, out var referenceOverrideTraceId)
            ? referenceOverrideTraceId
            : 0;

    /// <summary>
    ///     Diagnostic companion to <see cref="BlendTraceFormId" />:
    ///     FALLOUT_VIEWER_BLEND_SKIP_BLOCK=&lt;n&gt; suppresses the traced reference's submesh with
    ///     that source block index, isolating which shape paints contested pixels.
    /// </summary>
    private static readonly int BlendSkipBlock =
        int.TryParse(EnvironmentVariables.Get("FALLOUT_VIEWER_BLEND_SKIP_BLOCK"), out var blendSkip)
            ? blendSkip
            : -1;

    // View-axis depth column (clip-space w row of the frame's scene viewProj), captured at Render
    // so the blended sort keys use the SAME metric — numerically, not just ordinally — as the
    // water renderer's batch depths. That is what makes the two streams mergeable.
    private Vector4 _frameWColumn;

    /// <summary>
    ///     Consecutive QUIET build frames (no uploads, no cache misses, no pending textures)
    ///     required before reuse engages. A single quiet frame is not proof the scene finished
    ///     filling — decode waves have sub-second lulls, and freezing on one stalled the fill at
    ///     ~80% (drawn froze while 12k meshes were still decoding). A half-second streak is.
    /// </summary>
    private const int QuietBuildStreakFrames = 30;

    /// <summary>
    ///     Reuse ceiling for a build made while content was still streaming (not settled).
    ///     <para>
    ///         Measured: with settling as a hard PRECONDITION, "not quiesced" was the first failing
    ///         reuse clause on 58.7% of frames during motion — streaming never quiesces while the
    ///         camera moves, so the 7-11 ms resolve+batch pass re-ran even on cull-cached frames.
    ///         Reuse itself is safe mid-stream (the draw pass re-tests every instance against the
    ///         frame's exact frustum, and eviction still invalidates separately); the only cost is
    ///         that content resolved since the build appears late. So hold such a build on a SHORT
    ///         leash rather than refusing to hold it at all.
    ///     </para>
    /// </summary>
    private static readonly int BatchReuseStreamingMaxFrames = EnvironmentVariables.GetClampedInt(
        EnvironmentVariables.Viewer.BatchReuseStreamingFrames, 4, 1, 60);

    /// <summary>
    ///     Best-effort render-thread allowance for a refresh-only batch rebuild. Upload pacing is
    ///     independent; this budget covers reference traversal, instance bucketing, inactive registry
    ///     reset and cascade ordering. Work is checked only between bounded quanta so the cursor always
    ///     advances; collection clears and publication refresh can still overshoot and are exposed by
    ///     the split profiler timings.
    /// </summary>
    private static readonly double IncrementalBatchBuildBudgetMilliseconds = ParsePositiveDoubleEnvironment(
        EnvironmentVariables.Viewer.ReferenceBatchBuildMillisecondsPerFrame,
        defaultValue: 2.0,
        min: 0.25,
        max: 10.0);

    /// <summary>Why a frame did not reuse its cached cull survivors. Ordered as the gate tests them,
    /// so the reported value is the FIRST failing clause.</summary>
    internal enum CullCacheVeto
    {
        None = 0,
        /// <summary>Something explicitly invalidated the cache (LoadData / SetHiddenCategories).</summary>
        Invalidated,
        /// <summary>A mesh resolved since the snapshot and no debounce applied.</summary>
        MeshBounds,
        ShowMarkers,
        ShowGrass,
        ShowImposters,
        ShowDisabled,
        EnabledOverrides,
        ShadowRing,
        /// <summary>Tolerant mode: camera pose left the reuse tolerance.</summary>
        Pose,
        /// <summary>Exact mode: the view-projection differs from the snapshot.</summary>
        ViewProj,
        /// <summary>Exact mode: the visibility cylinder differs from the snapshot.</summary>
        Cylinder,
        /// <summary>Tolerant mode: the pose is still inside the tolerance but predicted to leave it before a staged
        /// rebuild could finish, so the cull is refreshed now and rebuilt behind the published set.</summary>
        PoseRefresh,
    }

    /// <summary>Why a frame did not reuse its frozen batches. Ordered as the gate tests them, so the
    /// reported value is the FIRST failing clause.</summary>
    internal enum BatchReuseBlocker
    {
        None = 0,
        Disabled = 1,
        CullCacheMiss = 2,
        NoBuild = 3,
        FrameCeiling = CaptureSceneCensus.FrameCeilingBatchBuildTriggerCode,
        CullEpoch = 5,
        RenderOrigin = 6,
        NotQuiesced = 7,
        Eviction = 8,
        StreamRouting = 9,
        /// <summary>The build being considered still had unresolved meshes; freezing it would stop
        /// the resolve pass from ever requesting their decodes.</summary>
        MeshesMissing = 10,
        /// <summary>Build trigger only, never a reuse blocker: a staged pose refresh (CullCacheVeto.PoseRefresh).
        /// 11; not 4, which capture settlement treats as FrameCeiling maintenance.</summary>
        PoseRefresh = ReferenceBatchBuildPolicy.PoseRefreshTriggerCode
    }

    /// <summary>Which key of a staged build no longer matches the frame: the first one in the order
    /// <c>BatchBuildMatchesCurrent</c> tests them. Reported, like the reuse blocker, because a frame that drops a
    /// staged build rebuilds every batch at once, and the blocker alone does not say which key changed.</summary>
    internal enum StagedBuildMismatch
    {
        None = 0,
        /// <summary>The state was not building into the staging set.</summary>
        Target = 1,
        /// <summary>Nothing is published for the staged build to replace.</summary>
        NoPublishedBuild = 2,
        /// <summary>A cull ran after the build started.</summary>
        CullEpoch = 3,
        Invalidation = 4,
        RenderOrigin = 5,
        StreamRouting = 6,
        Widening = 7,
        /// <summary>The mesh cache evicted or abandoned a mesh after the build started.</summary>
        Eviction = 8
    }

    internal enum BatchBuildPhase
    {
        None = 0,
        Reset = 1,
        References = 2,
        ShadowCasters = 3,
        CascadeSort = 4,
        Complete = 5
    }

    private enum BatchBuildAdvanceResult
    {
        Incomplete,
        Complete,
        EvictionInvalidated
    }

    private enum CascadeBatchSortPhase
    {
        Initialize,
        MainClassify,
        MainScatter,
        MainCopy,
        ShadowInitialize,
        ShadowClassify,
        ShadowScatter,
        ShadowCopy,
        Complete
    }

    /// <summary>
    ///     Cursor for one opaque batch's stable cascade counting-sort. A common FO76 batch carries
    ///     roughly 82k placements, so treating the whole sort as one "work item" defeats a 2 ms
    ///     frame budget even when every reference-resolution loop is sliced.
    /// </summary>
    private sealed class CascadeBatchSortState(OpaqueBatchState batch)
    {
        public OpaqueBatchState Batch { get; private set; } = batch;
        public CascadeBatchSortPhase Phase { get; set; } = CascadeBatchSortPhase.Initialize;
        public int Index { get; set; }
        public int Count { get; set; }
        public int Cascades { get; set; }
        public float Slack { get; set; }
        public bool HasSeeds { get; set; }
        public bool HasHeatmapIds { get; set; }
        public int[] BucketCounts { get; } = new int[ShadowMapRenderer12.CascadeCount + 1];
        public int[] WriteCursor { get; } = new int[ShadowMapRenderer12.CascadeCount + 1];

        /// <summary>Starts over on the next batch: one cursor serves every batch of a build.</summary>
        public void Retarget(OpaqueBatchState next)
        {
            Batch = next;
            Phase = CascadeBatchSortPhase.Initialize;
            Index = 0;
        }
    }

    private sealed class BatchBuildState(
        ReferenceBatchSet target,
        BatchReuseBlocker trigger,
        int cullEpoch,
        int invalidationGeneration,
        Vector3 renderOrigin,
        bool streamActive,
        bool widened,
        int evictionGeneration,
        int resetTotal,
        OpaqueFrontToBackBuildView opaqueFrontToBackView)
    {
        public ReferenceBatchSet Target { get; } = target;
        public BatchReuseBlocker Trigger { get; } = trigger;
        public int CullEpoch { get; } = cullEpoch;
        public int InvalidationGeneration { get; } = invalidationGeneration;
        public Vector3 RenderOrigin { get; } = renderOrigin;
        public bool StreamActive { get; } = streamActive;
        public bool Widened { get; } = widened;
        public int StartEvictionGeneration { get; } = evictionGeneration;
        public int ResetTotal { get; } = resetTotal;
        public OpaqueFrontToBackBuildView OpaqueFrontToBackView { get; set; } =
            opaqueFrontToBackView;
        public BatchBuildPhase Phase { get; set; } = BatchBuildPhase.Reset;
        public int ResetProcessed { get; set; }
        public int ReferenceIndex { get; set; }
        public int ShadowIndex { get; set; }
        public int SortIndex { get; set; } = -1;
        public CascadeBatchSortState? CascadeSort { get; set; }
        // The renderer's mesh bounds change generation when the state was created: its publication refreshes
        // every transparent draw only when a recorded bound changed since.
        public long MeshBoundsChangeGeneration { get; init; }
        public int MainMissing { get; set; }
        public int ShadowMissing { get; set; }
        public int TexturePending { get; set; }
        public int Drawn { get; set; }
        public int DrawableSubmeshPlacements { get; set; }
        public bool SawNonQuietActivity { get; set; }
        public bool SawGpuUpload { get; set; }
        public bool EvictionChanged { get; set; }
        public int ObservedFrames { get; set; }
        public ulong ContentFingerprint { get; set; }
        public Dictionary<CachedNifMesh12, float> PendingSkinnerRegistrations { get; } =
            new(ReferenceEqualityComparer.Instance);
        public (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? CascadeFit { get; set; }
        // When the state was created; a staged pose refresh's duration feeds the build estimate.
        public long StartTimestamp { get; } = Stopwatch.GetTimestamp();
        // Budget of the current frame's slice; set by the caller before every budgeted advance.
        public double SliceBudgetMilliseconds { get; set; } = IncrementalBatchBuildBudgetMilliseconds;
        // Whether the current advance revisits a reference whose upload the frame's budget deferred, rather than
        // recording its mesh missing for the rest of the build (AdvanceBatchBuild sets it on every advance), and
        // the mesh cache's upload count when that advance began.
        public bool RetryDeferredUploads { get; set; }
        public int AdvanceStartGpuUploads { get; set; }
        // Set by ResolveBatchMesh when it deferred the reference being processed; the cursor steps back to it.
        public bool UploadDeferred { get; set; }
        // Z extent of the survivors a widened build processed: its own shadow-fit band and, once published, the
        // drawn set's.
        public SceneZExtentAccumulator SurvivorZExtent { get; } = new();
    }

    private bool _lastBuildValid;
    private int _batchInvalidationGeneration;
    private BatchBuildState? _batchBuildState;
    // Mesh residency can change during a staged build that is later abandoned by a hard cull-key
    // change. Keep the dirty signal outside the disposable cursor so the replacement publication
    // still invalidates cached shadow/reflection content exactly once.
    private bool _batchContentDirtyPending;
    private int _framesSinceBuild;
    // This frame's reuse decision, captured for the geometry draw validator's violation context.
    private bool _frameReusedBatches;
    private int _quietBuildStreak;
    private int _lastBuildCullEpoch;
    private Vector3 _lastBuildRenderOrigin;
    // Depth-writing blends route to the hoisted pre-water list OR the unified stream depending on
    // _transparencyStreamActive AT BUILD TIME. Frozen lists built under the other routing must not
    // be replayed after the flag flips (e.g. the last water cell leaves the gather) — the hoist
    // would draw an empty list while the stream never sees the depth-writing draws, or vice versa.
    private bool _lastBuildStreamActive;
    private bool _lastBuildQuiesced;
    private int _lastBuildEvictionGen;
    private int _lastBuildDrawn;
    private int _lastBuildMissing;
    private int _lastBuildShadowMissing;
    private int _lastBuildDrawableSubmeshPlacements;
    private ulong _lastBuildContentFingerprint;

    /// <summary>
    ///     Consecutive completed builds whose unresolved-mesh count matched the one before it. Reaching
    ///     <see cref="MissingStallStreakBuilds" /> means the remainder is permanently unresolvable
    ///     rather than still streaming in, which lets batch reuse resume (see the MeshesMissing clause).
    /// </summary>
    private int _missingStallStreak;

    /// <summary>
    ///     Builds with an unchanged miss count before the remainder counts as stalled. Two consecutive
    ///     repeats (not one) so a single frame landing between two decode waves cannot freeze a build
    ///     that is still filling in.
    /// </summary>
    private const int MissingStallStreakBuilds = 2;
    private int _lastBuildTexturePending;

    // True while the CURRENT batch content came from a widened (tolerant) cull — the draw pass
    // must then apply the per-instance exact refilter. Set on build frames, carried across reuse.
    private bool _batchesWidened;

    // Current frame's exact cull context for PassesExactCull (set every Render before the draws).
    private Frustum _frameFrustum;
    private bool _frameRefilterActive;
    private float _frameCylinderX;
    private float _frameCylinderY;
    private float _frameCylinderRadius;
    private Vector3 _frameCameraPosition;
    private Vector3 _frameRenderOrigin;
    private float _frameSmallPropCutoffSq;

    // IWorldRenderer entry point — draws opaque + blended inline (no deferral). Used by the 2D
    // top-down overlay, which has no water pass.
    public int Render(Matrix4x4 viewProj, VisibilityCylinder cylinder)
        => Render(viewProj, cylinder, deferBlended: false, cameraForward: -Vector3.UnitZ);

    /// <summary>
    ///     Draws the visible reference submeshes for this frame — opaque always, blended either inline or
    ///     deferred until after the water pass — and returns the number of references drawn.
    /// </summary>
    /// <param name="deferBlended">
    ///     When true, the blended (transparent) reference submeshes are NOT drawn in this call — the
    ///     caller must invoke <see cref="RenderBlendedDeferred" /> after the water pass so water does
    ///     not paint over them (3D-8). False draws opaque + blended inline.
    /// </param>
    /// <param name="cullViewProj">
    ///     The <b>world-space (absolute)</b> view·projection used to derive the CPU culling frustum.
    ///     When camera-relative rendering is on, <paramref name="viewProj" /> is translation-free (its
    ///     frustum apex sits at the world origin), but the cull geometry — <c>WorldMatrix.Translation</c>,
    ///     bounds centers, bucket AABBs — is in absolute world space. Building the frustum from the
    ///     translation-free matrix would only keep objects roughly along the camera's forward ray from
    ///     the origin, culling everything else (the "only visible facing one direction" bug). Pass the
    ///     absolute viewProj so the frustum matches the cull geometry's space. Null ⇒ use
    ///     <paramref name="viewProj" /> (correct when it is already absolute, e.g. the top-down overlay).
    /// </param>
    /// <param name="renderOrigin">
    ///     The world-space point <paramref name="viewProj" /> treats as its origin — i.e. the same value
    ///     the caller binds as <c>uCameraOrigin</c> in the shared atmosphere CB (b3). It is folded into
    ///     each uploaded world matrix's TRANSLATION on the CPU so the reference VS projects small
    ///     near-camera coordinates (the reference VS no longer subtracts <c>uCameraOrigin</c> itself);
    ///     this keeps float32 depth precision far from the world origin, killing the coplanar-surface
    ///     Z-fighting on distant architecture. Camera-relative live path passes the camera position;
    ///     the absolute paths (top-down / scene-capture / export / headless, all with
    ///     <c>uCameraOrigin == 0</c>) pass <see cref="Vector3.Zero" /> (the default), making the fold a
    ///     no-op. The CPU cull below stays in ABSOLUTE space (uses <c>r.WorldMatrix</c>, not the folded
    ///     copy) — only the GPU upload is shifted.
    /// </param>
    /// <param name="cullCameraPose">
    ///     Camera pose key for the translation-TOLERANT cull cache. When supplied, the cached cull
    ///     survivors stay valid while the camera drifts up to <see cref="CullPositionSlack" /> from
    ///     the establishment position with an unchanged view basis/FOV/aspect — instead of requiring
    ///     a byte-identical viewProj, which NEVER matches while walking (the far plane is recomputed
    ///     from |camera.Z| every frame, so the old exact compare re-culled ~100k candidates per walk
    ///     frame). The establishment cull widens every bound by the slack so the survivor set is a
    ///     SUPERSET of the exact set for any camera inside the slack box; the draw passes re-test
    ///     each instance against the current exact bounds, so the drawn set stays exact.
    /// </param>
    /// <param name="cameraPosition">
    ///     The actual world-space rendering eye used for blended ordering, billboard facing, particle
    ///     quad sorting, and runtime SpeedTree LOD. Null falls back to <paramref name="cylinder" />'s
    ///     position, which is exact for the perspective and legacy top-down paths. Tilted orthographic
    ///     views must pass their look-at eye because their covering cylinder is centered on the visible
    ///     footprint rather than on that eye.
    /// </param>
    /// <param name="cameraForward">
    ///     The actual normalized view direction used by face-camera billboard modes. This is independent
    ///     of <paramref name="cullCameraPose" />: exact-cull, capture, projection, and export paths still
    ///     need the correct facing even when they deliberately do not use the tolerant cull cache.
    /// </param>
    /// <param name="liveMemoryPolicy">Opt-in for an interactive render; exact capture/export callers leave false.</param>
    /// <param name="liveMemoryGrowthBlocked">Watch hold for attributed mesh bytes; only effective for live policy.</param>
    /// <param name="maxMeshUploads">Per-pass cap on newly realized GPU meshes.</param>
    /// <param name="nextRenderOrigin">
    ///     The origin the caller moves to once batches are staged for it, when <paramref name="renderOrigin" /> came
    ///     from <see cref="ResolveRenderOrigin" /> and is still the previous one. Batches built behind the published
    ///     set are folded for this origin and publish in the first frame drawn at it. Null means this frame's origin.
    /// </param>
    public int Render(
        Matrix4x4 viewProj, VisibilityCylinder cylinder, bool deferBlended, Matrix4x4? cullViewProj = null,
        Vector3 renderOrigin = default, CullCameraPose? cullCameraPose = null,
        Vector3? cameraPosition = null, Vector3? cameraForward = null,
        bool liveMemoryPolicy = false, bool liveMemoryGrowthBlocked = false, int maxMeshUploads = int.MaxValue,
        Vector3? nextRenderOrigin = null)
    {
        if (_liveMemoryPolicy != liveMemoryPolicy)
        {
            // An exact pass suspends the live census and never resets it (decision C.9).
            _cullCacheValid = false;
            _lastBuildValid = false;
        }
        _liveMemoryPolicy = liveMemoryPolicy;
        _meshCache.SetLiveMemoryPolicy(liveMemoryPolicy, liveMemoryGrowthBlocked);
        ReferencesDrawnLastFrame = 0;
        LastFrameDrawsTruncated = 0;
        // Capture the streaming depths BEFORE Reset() clears them. The cull-cache debounce below
        // asks "was streaming in flight?", and the only frame that can answer is the previous one:
        // this frame's counters are not written until the very end of Render (the LastStats.Reference*
        // assignments after the batch pass). Reading them post-Reset returned 0/0/0 unconditionally,
        // which made `streamingDrained` permanently TRUE and silently deleted the debounce — measured
        // 2026-08-25 as a MeshBounds cull-cache veto on 99.6% of 529 FO76 frames, i.e. a full batch
        // rebuild (55.9 ms, 64% of the frame) every single frame. The one-frame lag is inherent and
        // harmless: the debounce is multi-frame hysteresis already.
        var streamingInFlightLastFrame = LastStats.ReferenceQueuedDecodes != 0 ||
                                         LastStats.ReferenceActiveDecodes != 0 ||
                                         LastStats.ReferenceGpuUploads != 0;
        LastStats.Reset();
        // Clip-w row of the scene viewProj — the blended sort key's metric. The water renderer
        // derives its batch depths from the SAME matrix, so the two streams merge numerically.
        _frameWColumn = new Vector4(viewProj.M14, viewProj.M24, viewProj.M34, viewProj.M44);
        _tallGrassWaveMultipliers.Clear();
        var frameWindRig = _captureWindActive ? _captureWindRig : _windRig;
        LastStats.ReferenceSpeedTreeWindStrength = _windStrength;
        LastStats.ReferenceSpeedTreeRockAmount = frameWindRig.RockAmount;
        LastStats.ReferenceSpeedTreeRockPhase = frameWindRig.RockPhase;
        LastStats.ReferenceSpeedTreeRustleAmount = frameWindRig.RustleAmount;
        LastStats.ReferenceSpeedTreeRustlePhase = frameWindRig.RustlePhase;
        LastStats.ReferenceSpeedTreeAnimationSeconds = (float)_animationClockSeconds;
        LastStats.ReferenceSpeedTreeRuntimeLodEnabled = SpeedTreeRuntimeLod.Enabled;
        LastStats.ReferenceTallGrassWindSupported = _tallGrassWindSupported;
        var splineWindConstants = Fo4BendableSplineWind.BuildConstants(
            _windDirection,
            _windStrength,
            _windTurbulence,
            flexibility: 0f,
            _animationClockSeconds,
            AnimationsEnabled);
        LastStats.ReferenceFo4BendableSplineWindSupported =
            _renderCache?.Game == Core.Games.BethesdaGame.Fallout4;
        LastStats.ReferenceFo4BendableSplineAnimationsEnabled = AnimationsEnabled;
        LastStats.ReferenceFo4BendableSplineNormalizedSpeed = _windStrength;
        LastStats.ReferenceFo4BendableSplineNormalizedTurbulence = _windTurbulence;
        LastStats.ReferenceFo4BendableSplineDirectionX = _windDirection.X;
        LastStats.ReferenceFo4BendableSplineDirectionY = _windDirection.Y;
        LastStats.ReferenceFo4BendableSplineDirectionRadians = splineWindConstants.WindVector.X;
        LastStats.ReferenceFo4BendableSplineAnimationSeconds = (float)_animationClockSeconds;
        LastStats.ReferenceFo4BendableSplinePackedTimer = splineWindConstants.WindVector.W;
        LastStats.ReferenceFo4BendableSplineMinimumSpeedWorldUnits =
            splineWindConstants.WindVectorEx.X;
        LastStats.ReferenceFo4BendableSplineMaximumSpeedWorldUnits =
            splineWindConstants.WindVectorEx.Y;
        LastStats.ReferenceFo4BendableSplineFrequency = splineWindConstants.WindVectorEx.Z;
        LastStats.ReferencePlacedLightCount = _placedLightCount;
        LastStats.ReferencePlacedLightTileBuildMilliseconds = _placedLightTileBuildMilliseconds;
        LastStats.ReferencePlacedLightTileCount = _placedLightTileCount;
        LastStats.ReferencePlacedLightTileUploadBytes = _placedLightTileUploadBytes;
        LastStats.ReferencePlacedLightTileAverageLights = _placedLightTileAverageLights;
        LastStats.ReferencePlacedLightTileMaxLights = _placedLightTileMaxLights;
        LastStats.ReferencePlacedLightTileEmptyPercent = _placedLightTileEmptyPercent;
        LastStats.ReferencePlacedLightTileFallbackReason = _placedLightTileFallbackReason;
        LastStats.ReferenceBatchBuildBudgetMilliseconds = IncrementalBatchBuildBudgetMilliseconds;
        var isFalloutNewVegas =
            _renderCache?.Game == Core.Games.BethesdaGame.FalloutNewVegas;
        // The dormant PS1 route remains off even when the active SLS2000 subset is enabled.
        LastStats.ReferenceFnvClassicBasicLightingEnabled = false;
        LastStats.ReferenceFnvActiveAdtBaseEnabled =
            isFalloutNewVegas &&
            _fnvActiveAdtLightingEnabled &&
            _placedLightCount == 0 &&
            !_fnvProjectedSunShadowActive &&
            (!_fnvActiveAdtFogEnabled || _fnvActiveAdtFogSupported);
        var activeAdtFallbackReason = ResolveFnvActiveAdtBaseFallbackReason();
        LastStats.ReferenceFnvActiveAdtBaseFallbackReason = activeAdtFallbackReason;
        // Preserve the historical candidate/fallback diagnostic keys for existing traces while
        // naming the actually submitted route with the active-ADT counters above.
        LastStats.ReferenceFnvClassicBasicFallbackReason = activeAdtFallbackReason;
        if (_tallGrassWindSupported)
        {
            LastStats.ReferenceTallGrassAnimationsEnabled = AnimationsEnabled;
            LastStats.ReferenceTallGrassNormalizedStrength = _windStrength;
            LastStats.ReferenceTallGrassMagnitudeWorldUnits = AnimationsEnabled
                ? FnvTallGrassWind.ComputeWindMagnitude(_windStrength)
                : 0f;
            LastStats.ReferenceTallGrassDirectionX = Vector2.UnitY.X;
            LastStats.ReferenceTallGrassDirectionY = Vector2.UnitY.Y;
            LastStats.ReferenceTallGrassAnimationSeconds = AnimationsEnabled
                ? (float)_animationClockSeconds
                : 0f;
        }
        // Hand the cache its per-frame upload-time allowance BEFORE ResetFrameStats snapshots it.
        _meshCache.UploadMillisecondsPerFrame = MaxUploadMillisecondsPerFrame;
        _meshCache.ResetFrameStats();
        if (_cells is null || _cells.Count == 0 || _renderCache is null) return 0;

        var started = StartTiming();
        var frameCameraPosition = cameraPosition ?? cylinder.Position;
        var frameCameraForward = cameraForward ?? Vector3.Zero;
        var cmd = _recorder.CommandList;
        var frameIndex = _recorder.FrameIndex;

        var segmentStarted = StartTiming();
        // Soft-fail on ring exhaustion (dense whole-map frames): skip the reference pass this
        // frame instead of throwing and killing the render loop. Zeroing the deferred CBV makes
        // RenderBlendedDeferred a no-op too (its state would otherwise be stale this frame).
        if (!_ringBuffer.TryAllocate(frameIndex, PerFrameByteSize, out var perFrameAlloc, GpuRingBuffer12.CbAlignment))
        {
            _deferredPerFrameCbvAddress = 0;
            LastStats.ReferencePassAbandoned = true;
            return 0;
        }
        unsafe
        {
            *(Matrix4x4*)perFrameAlloc.CpuPtr = viewProj;
            // Wind v2: the 4 slow sway matrices (identity at S = 0, so a calm frame is byte-static).
            // The offset is shared with the SHADOW variant's cbuffer — see
            // InstancedShadowPerFrameConstants.WindMatricesOffset, which pins these two together.
            var windDst = (Matrix4x4*)((byte*)perFrameAlloc.CpuPtr
                + InstancedShadowPerFrameConstants.WindMatricesOffset);
            for (var w = 0; w < 4; w++)
            {
                windDst[w] = frameWindRig.WindMatrix(w);
            }
        }
        _deferredPerFrameCbvAddress = perFrameAlloc.GpuAddress;
        _deferredFrameIndex = frameIndex;

        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        // Bindless: bind the unbounded SRV alias tables once per frame to heap slot 0
        // (the persistent region's start). All bindless `textures[index]` accesses by the
        // PS resolve through these bindings for the rest of the frame.
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);
        LastStats.ReferenceStateSetupMilliseconds = ElapsedMilliseconds(segmentStarted);

        var drawn = 0;
        var throttled = _streamingThrottled;
        var uploadBudget = throttled ? Math.Min(MaxNewUploadsPerFrame, maxMeshUploads) : maxMeshUploads;
        var cylinderRadius = cylinder.Radius;
        var cylinderX = cylinder.Position.X;
        var cylinderY = cylinder.Position.Y;
        // One exact snapshot drives both the main cull and renderer-adjacent retained content.
        var visibilityKey = VisibilityKey;
        var hasFrustum = !_disableReferenceFrustum;
        // Cull in WORLD space: the frustum must come from the absolute viewProj (apex at the camera,
        // not the origin) because every cull test below is against absolute coordinates. The
        // camera-relative `viewProj` is uploaded to the GPU CB above (the VS subtracts CameraOrigin),
        // but it must NOT drive the frustum — see the cullViewProj parameter docs.
        var cullFrustumSource = cullViewProj ?? viewProj;
        var frustum = hasFrustum ? Frustum.FromViewProjection(cullFrustumSource) : default;
        // Shadow caster ring in effect for THIS render pass (0 when the shadow capture isn't
        // armed — top-down/export/capture paths cull without shadow-only augmentation). The
        // broadphase keeps its frustum filter and WIDENS it by the ring instead of dropping it: a
        // bucket outside the frustum-or-ring envelope can hold neither a visible ref nor a ring
        // caster, so off-screen casters still reach the per-REFR loop that collects them. Dropping
        // the filter (the previous behaviour) pushed every bucket in the full square through that
        // loop — measured at ~540k candidates/frame against ~190k with the filter armed, i.e. the
        // ring was silently costing 2.9x the cull time it needed to.
        var shadowRing = _shadowCaptureArmed ? _shadowCasterRingRadius : 0f;
        // Landmark-only band beyond the near ring (see the FAR RING note in TestCandidate).
        var shadowFarRing = _shadowCaptureArmed ? _shadowCasterFarRingRadius : 0f;

        // === Establishment frustum (tolerant cull) ===
        // The cached survivor set must remain a SUPERSET of the exact set for every camera pose the
        // cache still accepts — including ROTATED ones. The draw pass re-tests each instance against
        // the frame's EXACT frustum (PassesExactCull), so widening here can only add candidates, never
        // change what is drawn. `frustum` itself stays exact and is what _frameFrustum is assigned.
        var tolerant = cullCameraPose is not null;
        // Camera motion over a window of tolerant frames, and the lead that centres a tolerant re-cull's envelope
        // where the camera is predicted to be when its batches publish. Exact views keep no motion and no lead.
        var poseNowSeconds = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (tolerant)
        {
            _poseRefresh.ObserveFrame(
                cylinder.Position, cullCameraPose!.Value.Forward, poseNowSeconds, CullPositionSlack);
        }
        else
        {
            _poseRefresh.ForgetMotion();
        }

        var cullLead = tolerant ? _poseRefresh.CullLead(CullPositionSlack) : Vector3.Zero;
        var exitMargin = WorldGridConstants.CellSize;
        var maxCullReach =
            ((cylinder.Radius + exitMargin) * SquareBroadphaseFactor) + (CullPositionSlack * 1.41422f);
        var angularWidened = false;
        // The establishment cull is the cull a camera at the lead centre would make. The actual camera stays inside
        // that envelope (the lead is at most 0.75 x slack long), so the superset argument above is unchanged.
        // `frustum` itself stays exact and is what _frameFrustum is assigned.
        var leadFrustum = hasFrustum && cullLead != Vector3.Zero ? frustum.Translate(cullLead) : frustum;
        var establishmentFrustum = hasFrustum && tolerant && CullAngleSlackRadians > 0f
            ? leadFrustum.WidenAngular(CullAngleSlackRadians, maxCullReach, out angularWidened)
            : leadFrustum;
        // Declined widening (orthographic capture paths) falls back to an exact-forward compare.
        var effectiveAngleSlack = angularWidened ? CullAngleSlackRadians : 0f;

        Frustum? broadphaseFrustum = hasFrustum && (BroadphaseShadowFrustumEnabled || shadowRing <= 0f)
            ? establishmentFrustum
            : null;
        // Only forward a ring to the broadphase when it is actually filtering by frustum (a null
        // frustum admits everything already) and a ring is genuinely active — otherwise the drift
        // slack added at the call site would turn into a small always-on admit square.
        // The broadphase must admit the WIDER of the two rings: a bucket rejected here never reaches
        // TestCandidate, so a near-ring-sized broadphase would silently defeat the far ring.
        var effectiveRing = MathF.Max(shadowRing, shadowFarRing);
        var broadphaseRing = broadphaseFrustum is not null && effectiveRing > 0f ? effectiveRing : 0f;

        double cullMs = 0;
        double batchBuildMs = 0;
        double meshResolveMs = 0;
        double instanceBucketingMs = 0;
        double batchFinalizeMs = 0;
        double blendedRefreshMs = 0;
        double cbUpdateMs = 0;
        double srvBindMs = 0;
        double drawCallMs = 0;
        int cellsVisited = 0;
        int candidates = 0;
        int culled = 0;
        var cullReasons = default(CullReasonCounts);
        int missingMeshes = 0;
        int shadowMissingMeshes = 0;
        int texturePending = 0;
        int referencesWithReadyMesh = 0;
        int submeshDraws = 0;
        int srvBinds = 0;

        // === Cull pass (or cache reuse) ===
        // The cull (per-cell broadphase + per-REFR filter/sphere/frustum tests) is reused from the
        // previous frame when the camera pose, the mesh-bounds generation (the count of resolved
        // meshes — each new resolve can tighten a cull sphere), and the visibility filters are ALL
        // unchanged. With a CullCameraPose the compare is translation-TOLERANT (see the type docs):
        // same basis/FOV/aspect + drift under CullPositionSlack reuses the widened establishment
        // cull, so walking a straight line stops re-testing ~100k candidates per frame. Without a
        // pose (top-down / capture paths) the compare stays byte-exact on the viewProj. Rotation is
        // absorbed the same way: the establishment frustum was opened by CullAngleSlackRadians, so any
        // orientation within that cone still describes a subset of the cached survivors.
        _framesSinceCull++;
        // A STATIC exact-mode view (the 2D map's top-down overlay, one-shot exports) re-issues the
        // SAME viewProj + cylinder pass after pass while the scene streams. Without the debounce
        // below, every such pass resolved a few meshes, grew _meshLocalRadius, and therefore vetoed
        // the cache — measured on WastelandNV zoom-to-fit: cullCacheHit=False on 150/150 passes at
        // 57-130 ms of cull each, re-testing 1.29 M candidates to add ~25 meshes. Bounds tightening
        // is the same visual nicety here as in tolerant mode (the cached survivor set was culled
        // with the LARGER placeholder radii, so it is a superset of the exact set, and the draw pass
        // re-tests every instance against the frame's exact bounds), so give the static exact view
        // the identical CullStreamingRefreshFrames debounce the live tolerant path already gets.
        var viewIsStatic = !tolerant
                           && _cullCacheViewProj == cullFrustumSource
                           && _cullCacheCylinder == cylinder;
        // The ordinary debounce holds only WHILE streaming is in flight — that is the thrash it
        // exists to kill (every streaming frame resolves something and would re-cull). Once the
        // pipes drain, a pending bounds delta normally vetoes immediately: the placeholder radii
        // are not reliably larger than the real bounds (a re-cull after drain admitted 1,547
        // candidates where the placeholder cull had admitted 1,360). The one exception below is an
        // already-valid staged build, whose live survivor lists must remain stable until publication;
        // capture/quiescence gates count that cursor as pending work, so the temporary defer can
        // never be mistaken for a settled image. The next frame after publication refreshes bounds.
        // Sampled before LastStats.Reset() at the top of this method — see the note there for why
        // reading it here instead is a no-op that disables the debounce entirely.
        var streamingDrained = !streamingInFlightLastFrame;
        // Batches staged behind the published set are folded for the origin the host moves to next
        // (ReferenceRenderOriginHandover). A staged build folded for this frame's origin finishes and publishes
        // here first.
        var buildOrigin = nextRenderOrigin ?? renderOrigin;
        // A staged build indexes the live _cachedCullSurvivors / _cachedShadowOnlyCasters lists.
        // A bounds-only re-cull would clear those lists, change their epoch and restart a 100k+
        // sweep before it can ever publish. Hold ONLY the mesh-bounds generation while the cursor
        // still matches every hard batch key; cullCacheStructureValid below remains independent, so
        // a camera/filter/ring change still performs a fresh cull and invalidates the staged state.
        var stagedBuildPinsCullSnapshot = _batchBuildState is not null
                                          && BatchBuildMatchesCurrent(
                                              _batchBuildState, StagedBuildOrigin(renderOrigin, buildOrigin), tolerant);
        // C-2: a raised radius that keeps the count is a growth too; the growth generation makes it re-cull.
        var meshBoundsCurrent = (_cullCacheMeshRadiusCount == _meshLocalRadius.Count &&
                                 _cullCacheBoundsGrowthGeneration == _resolvedBoundsGrowthGeneration)
                                || stagedBuildPinsCullSnapshot
                                || ((tolerant || viewIsStatic) && !streamingDrained &&
                                    _framesSinceCull < CullStreamingRefreshFrames);
#pragma warning disable S1244 // cull-cache identity: exact compare of a cached snapshot detects change, not proximity
#pragma warning disable S3358 // the veto chain below IS the gate order; flattening it loses the priority it encodes
        var cullCacheStructureValid =
            _cullCacheValid
            && _cullCacheShowMarkers == ShowMarkers
            && _cullCacheShowGrass == ShowGrass
            && _cullCacheShowImposters == ShowImposters
            && _cullCacheShowDisabled == ShowInitiallyDisabled
            && _cullCacheEnabledOverrideVersion == _enabledOverrides.Version
            && _cullCacheDayNightVersion == (DayNightStates?.Version ?? 0)
            && _cullCacheShadowRing == shadowRing
            && _cullCacheShadowFarRing == shadowFarRing
            && (tolerant
                ? _cullCachePose is not null
                  && _cullCachePose.Value.FovYRadians == cullCameraPose!.Value.FovYRadians
                  && _cullCachePose.Value.Aspect == cullCameraPose.Value.Aspect
                  && ForwardWithin(
                      _cullCachePose.Value.Forward, cullCameraPose.Value.Forward, _cullCacheForwardCos)
                  && _cullCacheRadius == cylinder.Radius
                  && ChebyshevWithin(cylinder.Position, _cullCachePosition, CullPositionSlack)
                : _cullCacheViewProj == cullFrustumSource && _cullCacheCylinder == cylinder);
        var cullCacheValid = meshBoundsCurrent && cullCacheStructureValid;
        // A bounds-only refresh is safe to publish late: the old frozen set remains drawable while
        // the newly re-culled survivor set is staged. This is the critical MeshesMissing transition
        // where a landed mesh grows _meshLocalRadius; forcing the replacement batch pass to run
        // synchronously here would recreate the exact hitch incremental rebuilding is meant to remove.
        var meshBoundsOnlyCullRefresh = !meshBoundsCurrent && cullCacheStructureValid;

        // Which clause vetoed, in gate order. Reported (not inferred) for the same reason the batch
        // reuse blocker is: a cull miss has eight possible causes and guessing has been expensive.
        LastStats.ReferenceCullCacheVeto = (int)(
            !_cullCacheValid ? CullCacheVeto.Invalidated
            : !meshBoundsCurrent ? CullCacheVeto.MeshBounds
            : _cullCacheShowMarkers != ShowMarkers ? CullCacheVeto.ShowMarkers
            : _cullCacheShowGrass != ShowGrass ? CullCacheVeto.ShowGrass
            : _cullCacheShowImposters != ShowImposters ? CullCacheVeto.ShowImposters
            : _cullCacheShowDisabled != ShowInitiallyDisabled ? CullCacheVeto.ShowDisabled
            : _cullCacheEnabledOverrideVersion != _enabledOverrides.Version ? CullCacheVeto.EnabledOverrides
            : _cullCacheDayNightVersion != (DayNightStates?.Version ?? 0) ? CullCacheVeto.EnabledOverrides
            : _cullCacheShadowRing != shadowRing ? CullCacheVeto.ShadowRing
            : _cullCacheShadowFarRing != shadowFarRing ? CullCacheVeto.ShadowRing
            : cullCacheValid ? CullCacheVeto.None
            : tolerant ? CullCacheVeto.Pose
            : _cullCacheViewProj != cullFrustumSource ? CullCacheVeto.ViewProj
            : CullCacheVeto.Cylinder);
#pragma warning restore S3358
#pragma warning restore S1244

        // === Published envelope and pose refresh ===
        // The published batches are a superset only inside the envelope of the cull they were built from. While a
        // staged build of a newer cull is in flight the cull cache describes that newer cull, so the drawn set's
        // own record is tested. A frame outside it must publish before it draws (ResolveBuildMode below).
        var framePose = cullCameraPose.GetValueOrDefault();
        var publishedEnvelopeLeft = tolerant && _lastBuildValid
                                    && !_poseRefresh.PublishedContains(
                                        cylinder.Position,
                                        framePose.Forward,
                                        framePose.FovYRadians,
                                        framePose.Aspect,
                                        cylinder.Radius,
                                        CullPositionSlack);
        var publishedSlackLeft = tolerant ? _poseRefresh.SlackLeft(cylinder.Position, CullPositionSlack) : null;
        LastStats.ReferencePublishedEnvelopeLeft = publishedEnvelopeLeft;
        LastStats.ReferencePublishedSlackLeft = publishedSlackLeft ?? 0.0;
        // A synchronous rebuild after the POSITION left the envelope, when the frame before could have started a
        // refresh in every respect but the policy's timing, is a refresh the estimate did not allow. It lowers the
        // estimate a little, so a too-high one cannot keep refreshes off. (Read before this frame is noted below.)
        var missedPoseRefresh = publishedEnvelopeLeft && publishedSlackLeft is <= 0f
                                && _poseRefresh.HasMotion
                                && _poseRefresh.RefreshRefusedLastFrame;
        var positionExitSeconds = tolerant
            ? _poseRefresh.SecondsToPublishedPositionExit(cylinder.Position, CullPositionSlack)
            : double.PositiveInfinity;
        var coneExitSeconds = tolerant
            ? _poseRefresh.SecondsToPublishedConeExit(framePose.Forward)
            : double.PositiveInfinity;
        // Re-cull at the lead-shifted pose and stage its batches while the published set, still valid here, keeps
        // drawing. Each condition of "eligible" is one CanAmortize needs, so a due frame never builds
        // synchronously; the epoch term lets a staged newer cull finish first instead of restarting it. Only the
        // position starts a refresh; the policy also refuses one that a turn or a too-slow build would waste.
        var poseRefreshEligible = tolerant && throttled && BatchReuseEnabled && _lastBuildValid
                                  && cullCacheValid && !publishedEnvelopeLeft
                                  && _lastBuildCullEpoch == _cullEpoch
                                  && _lastBuildRenderOrigin == renderOrigin
                                  && _lastBuildEvictionGen == _meshCache.EvictionGeneration
                                  && _lastBuildStreamActive == _transparencyStreamActive;
        var poseRefreshDue = poseRefreshEligible
                             && ReferenceBatchBuildPolicy.IsPoseRefreshDue(
                                 _poseRefresh.HasMotion,
                                 positionExitSeconds,
                                 coneExitSeconds,
                                 _poseRefresh.BuildEstimateSeconds,
                                 ReferenceBatchBuildPolicy.LedCrossingSeconds(
                                     cullLead, _poseRefresh.Velocity, CullPositionSlack),
                                 _poseRefresh.AngularSpeed,
                                 effectiveAngleSlack);
        // Only a refusal by the timing rules is noted. A refusal by a turn that even the shortest build could
        // not outrun says nothing about the build estimate and must not lower it. The turn is tested against
        // the shortest build, not the current estimate: a raised estimate makes the turn veto bind at a gentle
        // turn, and such a refusal is the estimate's own doing and must stay able to lower it.
        _poseRefresh.NoteRefreshRefused(
            poseRefreshEligible
            && _poseRefresh.HasMotion
            && !poseRefreshDue
            && _poseRefresh.AngularSpeed
            * (ReferenceBatchBuildPolicy.MinimumBuildEstimateSeconds
               + ReferenceBatchBuildPolicy.PoseRefreshSafetySeconds)
            <= effectiveAngleSlack);
        if (poseRefreshDue)
        {
            LastStats.ReferenceCullCacheVeto = (int)CullCacheVeto.PoseRefresh;
        }

        LastStats.ReferencePoseRefreshUnneeded = tolerant && _poseRefresh.ObserveReplacedEnvelope(
            cylinder.Position,
            framePose.Forward,
            framePose.FovYRadians,
            framePose.Aspect,
            cylinder.Radius,
            CullPositionSlack,
            poseNowSeconds);
        LastStats.ReferencePoseRefreshExitMilliseconds = double.IsFinite(positionExitSeconds)
            ? Math.Min(positionExitSeconds, 10.0) * 1000.0
            : -1.0;
        LastStats.ReferencePoseRefreshEstimateMilliseconds = _poseRefresh.BuildEstimateSeconds * 1000.0;
        // Wall time of this frame's cull, for the slice budget: cullMs is 0 unless detailed profiling is on, and
        // the application must slice exactly as the profiler does.
        var cullWallMs = 0.0;

        // === Batch reuse decision ===
        // cullCacheValid ⇒ no re-cull this frame ⇒ _cullEpoch is stable, so an epoch match means
        // the frozen batches were built from exactly the survivor set this frame would iterate.
        // Settled terminal snapshots no longer have a timer-driven rebuild, so keep this diagnostic
        // age monotonic instead of allowing a very long-running viewer to wrap back through zero.
        if (_framesSinceBuild < int.MaxValue)
        {
            _framesSinceBuild++;
        }
        // NOTE (measured 2026-08-02): during motion this evaluates false on ~97-100% of frames, so the
        // 7-11 ms resolve+batch pass re-runs even on the ~40-80% of frames whose cull was cached. That
        // is the largest single CPU cost left in the frame. Relaxing the quiescence requirement was
        // tried and did NOT help (reuse rose only 0% -> ~3%), and pinning a 60,000-entry mesh cache to
        // eliminate EvictionGeneration churn did not help either (~2.8%) — so neither quiescence nor
        // eviction is the binding term. The blocker is still unidentified; instrument WHICH clause
        // fails before changing this again.
        // Which clause vetoed reuse this frame. Reported so the blocker is identified from data
        // instead of inferred: two plausible-sounding candidates (quiescence, eviction churn) were
        // each tried and measured to be irrelevant, which cost a full experiment cycle apiece.
        BatchReuseBlocker ResolveReuseBlocker()
        {
            if (!BatchReuseEnabled)
            {
                return BatchReuseBlocker.Disabled;
            }

            if (!cullCacheValid || poseRefreshDue)
            {
                return BatchReuseBlocker.CullCacheMiss;
            }

            if (!_lastBuildValid)
            {
                return BatchReuseBlocker.NoBuild;
            }

            if (_lastBuildCullEpoch != _cullEpoch)
            {
                return BatchReuseBlocker.CullEpoch;
            }

            // Never stop advancing a build whose missing meshes are still ARRIVING. The resolve pass
            // is the only thing that calls GetOrUpload — i.e. the only thing that requests decodes.
            // On the on-demand top-down path, freezing without a staged slice is a hard
            // deadlock, not just a delay: the very first (cold) pass builds with everything missing, the
            // second pass reuses it, no decodes are ever requested, streaming therefore reports
            // quiesced, the overlay declares itself complete and stops re-rendering — a permanently
            // EMPTY overlay (reproduced the moment the cull cache started hitting: drawn=0 at pass 2,
            // settled=True). The live 60fps path never showed it because its camera moves, which misses
            // the cull cache and forces a rebuild anyway.
            //
            // The test is PROGRESS, not an absolute count. A dense worldspace holds thousands of
            // permanently unresolvable meshes (Appalachia sits at miss ≈ 22,000, FO4 downtown at
            // 10-20k) that never reach zero, so an absolute test vetoes reuse on literally every frame
            // forever — measured 2026-08-18 on Fallout 76: blocker 10 on 100 of 104 frames, re-running
            // the ~250 ms resolve+batch pass (93k survivors, an 82k-instance sort) each time. That is
            // the ~97-100% veto rate the note above asked to have identified. Once the miss count has
            // repeated unchanged across builds with no decode queued or running, nothing is in flight
            // that another resolve pass could advance, so freezing is safe — and any camera move,
            // eviction or cull-epoch change still forces a rebuild through the clauses around this one.
            var hasMissingMeshes = _lastBuildMissing > 0 || _lastBuildShadowMissing > 0;
            var missingMeshesStalled = hasMissingMeshes && MissingMeshesStalled();
            if (_meshCache.PendingMaterializationRetryCount > 0 ||
                (hasMissingMeshes && !missingMeshesStalled))
            {
                return BatchReuseBlocker.MeshesMissing;
            }

            // A fully settled snapshot has no timer-driven work left. In accepted FO76 run
            // 20260828_202603, the unconditional ceiling accounted for 1,865/5,291 scored frames
            // (35.25%) even though all 59 profile samples held miss=476 with zero decode, upload, or
            // texture work, and every rebuild republished the same 97,047 references. Keep the short
            // ceiling only while streaming is not yet quiesced; hard identity changes below still
            // invalidate immediately, while materialization retry debt and a changing missing
            // population are handled above.
            if (!ReferenceBatchBuildPolicy.CanSkipPeriodicRefresh(
                    _lastBuildQuiesced,
                    hasMissingMeshes,
                    missingMeshesStalled,
                    _meshCache.PendingMaterializationRetryCount)
                && _framesSinceBuild >= BatchReuseStreamingMaxFrames)
            {
                return BatchReuseBlocker.FrameCeiling;
            }

            if (_lastBuildRenderOrigin != renderOrigin)
            {
                return BatchReuseBlocker.RenderOrigin;
            }

            if (_lastBuildEvictionGen != _meshCache.EvictionGeneration)
            {
                return BatchReuseBlocker.Eviction;
            }

            if (_lastBuildStreamActive != _transparencyStreamActive)
            {
                return BatchReuseBlocker.StreamRouting;
            }

            return BatchReuseBlocker.None;
        }

        // True once the unresolved-mesh population has repeated unchanged across consecutive builds
        // with nothing queued or decoding — i.e. no resolve pass could change it, so it is the
        // worldspace's permanently unresolvable remainder rather than a stream still landing.
        // PendingDecodeCount is the queue's real depth. FrameQueuedDecodes counts only first-time
        // queue entries this frame, so a steady backlog reports zero — trusting it here would freeze
        // the batches mid-stream. The MeshesMissing blocker must keep scheduling staged resolve work
        // or nothing requests another decode: the world would stop filling in and the miss count would sit
        // frozen, looking exactly like the "permanently unresolvable" population it is not.
        bool MissingMeshesStalled() =>
            _missingStallStreak >= MissingStallStreakBuilds &&
            _meshCache.PendingDecodeCount == 0 &&
            _meshCache.FrameActiveDecodes == 0;

        var reuseBlocker = ResolveReuseBlocker();
        var reuseBatches = reuseBlocker == BatchReuseBlocker.None && !publishedEnvelopeLeft;
        LastStats.ReferenceBatchReuseBlocker = (int)reuseBlocker;
        _frameReusedBatches = reuseBatches;

        LastStats.ReferenceCullCacheHit = cullCacheValid && !poseRefreshDue;

        if (cullCacheValid && !poseRefreshDue)
        {
            // Restore the cull HUD counters so they don't read zero while the survivor set is reused.
            cellsVisited = _cullCacheCellsVisited;
            candidates = _cullCacheCandidates;
            culled = _cullCacheCulled;
            cullReasons = _cullCacheCullReasons;
        }
        else
        {
            var cullStarted = StartTiming();
            var cullWallStarted = Stopwatch.GetTimestamp();
            _cachedCullSurvivors.Clear();
            _cachedShadowOnlyCasters.Clear();
            _cullQueryCounters.Reset();
            // Tolerant mode widens every cull bound by the drift slack so the survivor set is a
            // SUPERSET of the exact set for any camera position within CullPositionSlack of the
            // establishment position: √2× for the square footprint's corner reach, √3× for the 3D
            // frustum drift, 1× for the per-axis Chebyshev test and the small-prop LOD ring.
            var driftSlack = tolerant ? CullPositionSlack : 0f;
            var frustumSlack = tolerant ? CullPositionSlack * 1.7321f : 0f;
            // The envelope's centre. Every cull test below uses it; the frame's exact values keep the camera.
            var cullPosition = cylinder.Position + cullLead;
            var cullX = cullPosition.X;
            var cullY = cullPosition.Y;
            // exitMargin (one cell, hoisted above) matches the terrain/water gathers' draw hysteresis
            // so a boundary cell's references leave the screen in lockstep with its terrain instead
            // of popping a frame earlier at the strict square edge.
            var cullCylinder = new VisibilityCylinder(
                cullPosition, cylinder.Radius + exitMargin + driftSlack);
            var smallPropCutoff = (cylinderRadius * SmallPropDistanceFraction) + driftSlack;
            var smallPropCutoffSq = smallPropCutoff * smallPropCutoff;
            var broadphaseReach =
                ((cylinderRadius + exitMargin) * SquareBroadphaseFactor) + (driftSlack * 1.41422f);
            var broadphaseRingReach = broadphaseRing > 0f ? broadphaseRing + driftSlack : 0f;
            // Grass wholly beyond its hard end is left out of the candidates: TestCandidate rejects each such
            // placement by this same reach (IsOutsideReach, with this radius and this slack).
            var grassReachSquared = GrassDistanceCullPolicy.ReachSquared(
                in _grassDistanceEnvelope, cylinderRadius, driftSlack);

            // Per-candidate verdict, hoisted out of the loop so the sequential and PARALLEL paths
            // below run byte-identical logic. Reads only frame-constant locals and immutable-for-the
            // -duration state (_meshLocalRadius is written by the resolve pass, which runs after this
            // cull; the override/category tables are mutated only by UI actions on this same thread),
            // so it is safe to call concurrently.
            CullVerdict TestCandidate(in RenderableReference r)
            {
                    // Authored/per-instance, category, grass, marker, and imposter decisions share
                    // the exact policy used by retained placed-water and shadow content. Count any
                    // hidden state as culled so the HUD still reflects the aggregate filter.
                    if (!visibilityKey.IsVisible(r, _enabledOverrides, DayNightStates)) return CullVerdict.CulledHidden;
                    // Cull bounds: once a mesh is resident, use its ACTUAL local bounding sphere (radius
                    // around the NIF origin, scaled into world) instead of the OBND-or-cell-sized fallback
                    // baked at LoadData. The mesh sphere is conservative (contains all geometry) and centered at
                    // the placement point, so large meshes (highways/buildings) with a missing/tiny OBND no
                    // longer get culled at the screen edge or when the camera is close. Falls back to the
                    // OBND sphere until the mesh first resolves (it then self-corrects on later frames).
                    // The square footprint, the grass hard end and the A5 small-prop distance LOD are the
                    // shared non-frustum rule (ReferencePlacementReach12), which the live memory census runs
                    // too; the drawn cull passes its drift slack for both slacks, so its verdicts are unchanged.
                    ReferencePlacementReach12.ResolveCullSphere(
                        in r, _meshLocalRadius, out var cullCenter, out var cullRadius);
                    var rejected = ReferencePlacementReach12.IsOutsideReach(
                        in r,
                        cullCenter,
                        cullRadius,
                        cullX,
                        cullY,
                        cylinderRadius,
                        exitMargin,
                        FrustumCullMargin,
                        driftSlack,
                        driftSlack,
                        in _grassDistanceEnvelope,
                        _enableDistanceLod,
                        SmallPropLodRadius,
                        smallPropCutoffSq,
                        out var dx,
                        out var dy);
                    // Track the FRUSTUM-only rejection separately: an off-screen ref inside the
                    // shadow caster ring still CASTS (its shadow can land on-screen — without this,
                    // shadows pop when their caster leaves the frustum). Kept in a shadow-only list
                    // the resolve pass batches for the shadow replay; the main draw never sees it.
                    if (!rejected && hasFrustum &&
                        !establishmentFrustum.IntersectsSphere(
                            cullCenter, cullRadius + FrustumCullMargin + frustumSlack))
                    {
                        var ringReach = shadowRing + cullRadius + driftSlack;
                        if (shadowRing > 0f && MathF.Abs(dx) <= ringReach && MathF.Abs(dy) <= ringReach)
                        {
                            // Frustum-rejected but inside the caster ring: still counts as culled for
                            // the HUD, and rides the shadow-only list.
                            return CullVerdict.ShadowOnlyCaster;
                        }

                        // FAR RING (2026-08-11). The near ring matches the MID cascade (8192), on the
                        // old assumption that past it "the far cascades' coarse texels make a missing
                        // off-screen caster's shadow hard to notice". Measured false: the cascades
                        // reach 131,072 units, and at a Hoover-dam overlook a 1.7-degree yaw dropped
                        // 126 casters (shadowDraws 1254 -> 1128) and visibly deleted a shadow the user
                        // was looking at. Admitting every ref out to the last cascade would stream the
                        // whole worldspace for the shadow pass, so the far band takes only
                        // LANDMARK-SCALE geometry — the same size split A5 distance-LOD already uses
                        // (small props are clutter whose far shadows really are sub-texel). Cheap:
                        // one extra Chebyshev test on refs that were about to be rejected outright.
                        var farRing = shadowFarRing;
                        if (farRing > shadowRing && cullRadius >= SmallPropLodRadius)
                        {
                            var farReach = farRing + cullRadius + driftSlack;
                            if (MathF.Abs(dx) <= farReach && MathF.Abs(dy) <= farReach)
                            {
                                return CullVerdict.ShadowOnlyCaster;
                            }
                        }

                        return CullVerdict.CulledFrustum;
                    }

                    return rejected ? CullVerdict.CulledReach : CullVerdict.Survivor;
            }

            _cullCellScratch.Clear();
            foreach (var cell in EnumerateVisibleCells(cullCylinder))
            {
                _cullCellScratch.Add(cell);
            }

            // Cells seen for the first time, and cells that came within the grass reach and were baked without
            // their grass, before the partitions below, which hand out cells in fixed runs.
            _renderCache.BuildMissingPlacementIndexes(
                _cullCellScratch, ParallelCullEnabled ? MaxCullPartitions : 1, cullX, cullY, grassReachSquared);

            // The establishment is the turn-stutter spike: it re-tests every candidate in the visible
            // square (~217k at 16 cells) whenever the pose leaves the cached tolerance, and it is the
            // dominant term on slow frames while orbiting. The per-cell work is independent — the
            // spatial index is a ConcurrentDictionary of immutable per-cell indexes and every test
            // above is a pure read — so partition the CELLS across the pool and merge the per-partition
            // results in cell order afterwards. Merging in order keeps the survivor sequence (and
            // therefore batch/draw order) bit-identical to the sequential path, which matters because
            // blended draw order is visible.
            var cellCount = _cullCellScratch.Count;
            var partitionCount = ParallelCullEnabled
                ? Math.Clamp(Math.Min(Environment.ProcessorCount - 1, cellCount / ParallelCullMinCellsPerPartition), 1, MaxCullPartitions)
                : 1;

            if (partitionCount <= 1)
            {
                for (var ci = 0; ci < cellCount; ci++)
                {
                    // Candidates are tested where the cell stores them, and a survivor names its placement there.
                    _cullRangeScratch.Clear();
                    var placements = _renderCache.QueryPlacementRanges(
                        _cullCellScratch[ci], cullX, cullY, broadphaseReach, broadphaseFrustum,
                        FrustumCullMargin + frustumSlack, _cullRangeScratch, out var cellCandidates,
                        broadphaseRingReach, _meshLocalRadius, _maxMeshLocalRadius, _cullQueryCounters,
                        grassReachSquared);
                    if (cellCandidates == 0) continue;

                    cellsVisited++;
                    candidates += cellCandidates;
                    foreach (var range in _cullRangeScratch)
                    {
                        var rangeEnd = range.Start + range.Count;
                        for (var i = range.Start; i < rangeEnd; i++)
                        {
                            ref readonly var r = ref placements[i];
                            var verdict = TestCandidate(in r);
                            switch (verdict)
                            {
                                case CullVerdict.Survivor:
                                    _cachedCullSurvivors.Add(new CullSurvivor(placements, i));
                                    break;
                                case CullVerdict.ShadowOnlyCaster:
                                    _cachedShadowOnlyCasters.Add(new CullSurvivor(placements, i));
                                    culled++;
                                    break;
                                default:
                                    culled++;
                                    break;
                            }

                            cullReasons.Count(verdict);
                        }
                    }
                }
            }
            else
            {
                EnsureCullPartitions(partitionCount);
                var perPartition = (cellCount + partitionCount - 1) / partitionCount;
                // NOT Parallel.For: this runs inside CompositionTarget.Rendering on the STA UI
                // thread, and Parallel.For blocks the caller through ManualResetEventSlim.Wait —
                // a COM PUMPING wait. The pump dispatches input back into XAML mid-callback and
                // CXcpDispatcher::CheckReentrancy fail-fasts the process (0xc000027b). That is the
                // crash this line caused on 2026-08-07/08-11/08-14/08-23; the dump's faulting stack
                // was Monitor.Wait <- Parallel.For <- Render <- OnRendering. NonPumpingParallel
                // keeps the identical partitioning (and still runs partition 0 on this thread) but
                // joins with a non-alertable sleep that cannot pump.
                Core.Orchestration.NonPumpingParallel.For(0, partitionCount, p =>
                {
                    var state = _cullPartitions![p];
                    state.Reset();
                    var start = p * perPartition;
                    var end = Math.Min(start + perPartition, cellCount);
                    for (var ci = start; ci < end; ci++)
                    {
                        state.Ranges.Clear();
                        var placements = _renderCache.QueryPlacementRanges(
                            _cullCellScratch[ci], cullX, cullY, broadphaseReach, broadphaseFrustum,
                            FrustumCullMargin + frustumSlack, state.Ranges, out var cellCandidates,
                            broadphaseRingReach, _meshLocalRadius, _maxMeshLocalRadius, state.QueryCounters,
                            grassReachSquared);
                        if (cellCandidates == 0) continue;

                        state.CellsVisited++;
                        state.CandidateCount += cellCandidates;
                        foreach (var range in state.Ranges)
                        {
                            var rangeEnd = range.Start + range.Count;
                            for (var i = range.Start; i < rangeEnd; i++)
                            {
                                ref readonly var r = ref placements[i];
                                var verdict = TestCandidate(in r);
                                switch (verdict)
                                {
                                    case CullVerdict.Survivor:
                                        state.Survivors.Add(new CullSurvivor(placements, i));
                                        break;
                                    case CullVerdict.ShadowOnlyCaster:
                                        state.ShadowOnly.Add(new CullSurvivor(placements, i));
                                        state.Culled++;
                                        break;
                                    default:
                                        state.Culled++;
                                        break;
                                }

                                state.Reasons.Count(verdict);
                            }
                        }
                    }
                });

                for (var p = 0; p < partitionCount; p++)
                {
                    var state = _cullPartitions![p];
                    _cachedCullSurvivors.AddRange(state.Survivors);
                    _cachedShadowOnlyCasters.AddRange(state.ShadowOnly);
                    cellsVisited += state.CellsVisited;
                    candidates += state.CandidateCount;
                    culled += state.Culled;
                    cullReasons.Add(in state.Reasons);
                    _cullQueryCounters.ResolvedChecks += state.QueryCounters.ResolvedChecks;
                    _cullQueryCounters.ResolvedAdmissions += state.QueryCounters.ResolvedAdmissions;
                }
            }
            cullMs = ElapsedMilliseconds(cullStarted);
            cullWallMs = Stopwatch.GetElapsedTime(cullWallStarted).TotalMilliseconds;
            LastStats.ReferenceBroadphaseResolvedChecks = _cullQueryCounters.ResolvedChecks;
            LastStats.ReferenceBroadphaseResolvedAdmissions = _cullQueryCounters.ResolvedAdmissions;

            // Snapshot the cache key. MeshRadiusCount is captured BEFORE the resolve pass (below) adds
            // this frame's newly-resolved radii, so the next frame re-culls iff a new mesh resolved.
            _cullEpoch++;
            _framesSinceCull = 0;
            _cullCacheValid = true;
            _cullCacheViewProj = cullFrustumSource;
            _cullCacheCylinder = cylinder;
            _cullCachePose = cullCameraPose;
            _cullCachePosition = cullPosition;
            _cullCacheRadius = cylinder.Radius;
            // How far the survivor set above tolerates rotation. 1f (no widening applied) keeps the
            // historical exact-forward compare.
            _cullCacheForwardCos = effectiveAngleSlack > 0f ? MathF.Cos(effectiveAngleSlack) : 1f;
            _cullCacheMeshRadiusCount = _meshLocalRadius.Count;
            _cullCacheBoundsGrowthGeneration = _resolvedBoundsGrowthGeneration;
            _cullCacheCascadeAnchorXY = _cascadeFit is { } cullFit
                ? new Vector2(cullFit.Anchor.X + cullLead.X, cullFit.Anchor.Y + cullLead.Y)
                : null;
            _cullCacheShowMarkers = ShowMarkers;
            _cullCacheShowGrass = ShowGrass;
            _cullCacheShowImposters = ShowImposters;
            _cullCacheShowDisabled = ShowInitiallyDisabled;
            _cullCacheEnabledOverrideVersion = _enabledOverrides.Version;
            _cullCacheDayNightVersion = DayNightStates?.Version ?? 0;
            _cullCacheShadowRing = shadowRing;
            _cullCacheShadowFarRing = shadowFarRing;
            _cullCacheCellsVisited = cellsVisited;
            _cullCacheCandidates = candidates;
            _cullCacheCulled = culled;
            _cullCacheCullReasons = cullReasons;
        }

        // === Resolve + batch pass (time-sliced behind the published set for refresh-only blockers) ===
        // Exact (unwidened) small-prop LOD cutoff for the draw passes' per-instance refilter — the
        // tolerant establishment cull's cutoff carries the drift slack, so the batches hold a ring
        // of distance-LOD'd clutter that must not survive the draw-time exact cull.
        var exactSmallPropCutoff = cylinderRadius * SmallPropDistanceFraction;
        var exactSmallPropCutoffSq = exactSmallPropCutoff * exactSmallPropCutoff;
        _frameFrustum = frustum;
        _frameCylinderX = cylinderX;
        _frameCylinderY = cylinderY;
        _frameCylinderRadius = cylinderRadius;
        AdvanceLiveMemoryCensus(cylinderX, cylinderY, cylinderRadius, visibilityKey);
        _meshCache.UpdateMemoryDemandOrigin(new Vector2(cylinderX, cylinderY));
        _frameCameraPosition = frameCameraPosition;
        _frameRenderOrigin = renderOrigin;
        _frameSmallPropCutoffSq = exactSmallPropCutoffSq;
        // FormID-heatmap normalization window for this frame (no-op while the overlay is off).
        // After the cull block so the epoch part of its memo key is settled for this frame.
        UpdateFormIdHeatmapScan(cylinderX, cylinderY, cylinder.Position.Z, cylinderRadius);
        // === Resolve + batch publication ===
        // A rebuild caused only by the periodic refresh ceiling or by still-arriving content can be
        // spread across frames while the complete published set keeps drawing. Every structural key
        // is checked independently: the first reported blocker may be soft even when a later gate
        // (origin, routing or eviction) also changed.
        // While the host stays at the published origin, batches for its next origin are a refresh the published
        // set can draw through. It decides only a frame nothing else blocks: every hard key below is still tested.
        var originHandoverWanted = buildOrigin != renderOrigin;
        var refreshOnlyBlocker =
            reuseBlocker is BatchReuseBlocker.FrameCeiling or BatchReuseBlocker.MeshesMissing
            || meshBoundsOnlyCullRefresh
            || poseRefreshDue
            || originHandoverWanted;
        var stagedOrigin = StagedBuildOrigin(renderOrigin, buildOrigin);
        var stagedBuildMismatch = _batchBuildState is null
            ? StagedBuildMismatch.None
            : ResolveStagedBuildMismatch(_batchBuildState, stagedOrigin, tolerant);
        LastStats.ReferenceStagedBuildMismatch = (int)stagedBuildMismatch;
        var validStagedContinuation = _batchBuildState is not null
                                      && stagedBuildMismatch == StagedBuildMismatch.None;
        // A staged build publishes only in a frame drawn at its origin, and the published set draws only at its own:
        // a frame at another origin publishes before it draws, like a frame outside the published envelope.
        var stagedForThisOrigin = validStagedContinuation && stagedOrigin == renderOrigin;
        var publishedOriginLeft = _lastBuildValid && _lastBuildRenderOrigin != renderOrigin;
        var canBuildIncrementally = ReferenceBatchBuildPolicy.CanAmortize(
            streamingThrottled: throttled,
            refreshOnlyBlocker: refreshOnlyBlocker || validStagedContinuation,
            cullCacheHit: cullCacheValid || meshBoundsOnlyCullRefresh,
            publishedBuildValid: BatchReuseEnabled && _lastBuildValid,
            // A staged state was born from the current survivor snapshot and
            // BatchBuildMatchesCurrent proved its epoch explicitly. Comparing only the older
            // published epoch here discarded that valid continuation one frame after a
            // mesh-bounds refresh, turning each bounded slice into a full synchronous rebuild.
            cullEpochMatches: validStagedContinuation
                              || _lastBuildCullEpoch == _cullEpoch
                              || meshBoundsOnlyCullRefresh
                              || poseRefreshDue,
            renderOriginMatches: _lastBuildRenderOrigin == renderOrigin || stagedForThisOrigin,
            evictionGenerationMatches: _lastBuildEvictionGen == _meshCache.EvictionGeneration,
            streamRoutingMatches: _lastBuildStreamActive == _transparencyStreamActive);
        // A frame outside the published envelope publishes before it draws: by finishing the staged build of the
        // newer cull whose envelope this frame's cull cache accepted, or synchronously. So does a frame at another
        // origin than the published set's, with the build staged for its origin.
        var buildMode = ReferenceBatchBuildPolicy.ResolveBuildMode(
            canBuildIncrementally, publishedEnvelopeLeft || publishedOriginLeft, stagedForThisOrigin);
        // Only a frame that slices can stage the next origin's batches; any other keeps the published set as it is.
        var originHandoverDue = originHandoverWanted && buildMode == ReferenceBatchBuildMode.Slice;
        var buildPublished = false;
        var incrementalAdvanced = false;
        var synchronousFallback = false;
        BatchBuildState? frameBuildState = null;

        if (reuseBatches && !validStagedContinuation && !originHandoverDue)
        {
            // A completed publication is the only path that can make the gate reusable again. This is
            // defensive cleanup for a future policy change that might otherwise strand staging state.
            DiscardBatchBuild();
        }
        else
        {
            // A staged refresh remains authoritative even if its original missing-mesh blocker
            // becomes "stalled" while the cursor is in flight. Finish it so newly admitted content
            // is not discarded after the refresh trigger clears.
            var buildStarted = StartTiming();
            var blendedRefreshBeforeBuild = blendedRefreshMs;
            if (buildMode != ReferenceBatchBuildMode.Synchronous)
            {
                // Charge fresh-state setup to the same best-effort slice as traversal. StartBatchBuild
                // clears auxiliary staging collections synchronously; starting the clock afterwards
                // allowed that reset cost plus a new full budget in the first incremental frame.
                var batchSliceStarted = Stopwatch.GetTimestamp();
                incrementalAdvanced = true;
                if (_batchBuildState is not null &&
                    !BatchBuildMatchesCurrent(_batchBuildState, stagedOrigin, tolerant))
                {
                    DiscardBatchBuild();
                }

                // A build started with nothing blocking reuse is the one for the host's next origin. Only a slice
                // starts a build for another origin than this frame's; a finish-now frame has its own already.
                _batchBuildState ??= StartBatchBuild(
                    originHandoverDue && reuseBlocker == BatchReuseBlocker.None
                        ? BatchReuseBlocker.RenderOrigin
                        : poseRefreshDue ? BatchReuseBlocker.PoseRefresh : reuseBlocker,
                    buildMode == ReferenceBatchBuildMode.Slice ? buildOrigin : renderOrigin,
                    tolerant,
                    frameCameraPosition,
                    frameCameraForward);
                frameBuildState = _batchBuildState;
                // The pose budget serves a pose refresh, and any staged build of a newer cull once the camera is about
                // to leave the published envelope. Only those slices are charged this frame's cull.
                var urgentSlice = frameBuildState.Trigger == BatchReuseBlocker.PoseRefresh
                                  || (frameBuildState.CullEpoch != _lastBuildCullEpoch
                                      && positionExitSeconds <= _poseRefresh.BuildEstimateSeconds
                                      + ReferenceBatchBuildPolicy.PoseRefreshSafetySeconds);
                frameBuildState.SliceBudgetMilliseconds = ReferenceBatchBuildPolicy.SliceBudgetMilliseconds(
                    urgentSlice, IncrementalBatchBuildBudgetMilliseconds, cullWallMs);
                LastStats.ReferenceBatchBuildBudgetMilliseconds = frameBuildState.SliceBudgetMilliseconds;
                LastStats.ReferencePoseRefreshStarted = poseRefreshDue;
                if (poseRefreshDue)
                {
                    _poseRefresh.BeginBuild();
                }

                // What a finish-now frame knows of the staged build before it completes the rest unbudgeted.
                var stagedSeconds = Stopwatch.GetElapsedTime(frameBuildState.StartTimestamp).TotalSeconds;
                var stagedFraction = BatchBuildProcessed(frameBuildState)
                                     / (double)Math.Max(BatchBuildTotal(frameBuildState), 1);
                // A build for the host's next origin was complete before this frame and only waited for it.
                var stagedWasComplete = frameBuildState.Phase == BatchBuildPhase.Complete;
                var advance = AdvanceBatchBuild(
                    frameBuildState,
                    cmd,
                    budgeted: buildMode == ReferenceBatchBuildMode.Slice,
                    retryDeferredUploads: !urgentSlice,
                    sliceStartedTimestamp: batchSliceStarted,
                    cylinderX,
                    cylinderY,
                    frameCameraPosition,
                    frameCameraForward,
                    ref uploadBudget,
                    ref meshResolveMs,
                    ref instanceBucketingMs,
                    ref batchFinalizeMs);
                ObserveBatchBuildActivity(frameBuildState);

                if (advance == BatchBuildAdvanceResult.EvictionInvalidated)
                {
                    // Logical eviction removes a mesh from visibility even while residency pins
                    // preserve its submitted uses. Rebuild a stable set before this frame draws.
                    synchronousFallback = true;
                    LastStats.ReferenceStagedBuildMismatch = (int)StagedBuildMismatch.Eviction;
                    DiscardBatchBuild();
                    if (TryCompleteSynchronousBatchBuild(
                            reuseBlocker,
                            renderOrigin,
                            tolerant,
                            cmd,
                            cylinderX,
                            cylinderY,
                            frameCameraPosition,
                            frameCameraForward,
                            ref uploadBudget,
                            ref meshResolveMs,
                            ref instanceBucketingMs,
                            ref batchFinalizeMs,
                            out var completed))
                    {
                        frameBuildState = completed;
                        PublishBatchBuild(
                            completed!,
                            frameCameraPosition,
                            frameCameraForward,
                            renderOrigin,
                            ref blendedRefreshMs);
                        buildPublished = true;
                        reuseBatches = false;
                    }
                    else
                    {
                        ClearPublishedBatchSnapshotAfterEviction();
                        LastStats.ReferencePassAbandoned = true;
                        reuseBatches = false;
                    }
                }
                else if (advance == BatchBuildAdvanceResult.Complete
                         && frameBuildState.RenderOrigin != renderOrigin)
                {
                    // Built for the origin the host moves to: ResolveRenderOrigin now reports it complete, the next
                    // frame is drawn at that origin and publishes it. The published set draws this frame.
                    reuseBatches = true;
                }
                else if (advance == BatchBuildAdvanceResult.Complete)
                {
                    var finishedEarly = buildMode == ReferenceBatchBuildMode.FinishNow && !stagedWasComplete;
                    if (frameBuildState.Trigger == BatchReuseBlocker.PoseRefresh)
                    {
                        // A completion inside the budget measures the whole staged build. A finish-now completion
                        // measures the part that was staged; the estimate scales it by the fraction of work done.
                        _poseRefresh.CompleteBuild(
                            finishedEarly
                                ? stagedSeconds
                                : Stopwatch.GetElapsedTime(frameBuildState.StartTimestamp).TotalSeconds,
                            finishedEarly ? stagedFraction : 1.0);
                    }

                    LastStats.ReferenceStagedBuildFinishedEarly = finishedEarly;
                    PublishBatchBuild(
                        frameBuildState,
                        frameCameraPosition,
                        frameCameraForward,
                        renderOrigin,
                        ref blendedRefreshMs);
                    DiscardBatchBuild();
                    buildPublished = true;
                    reuseBatches = false;
                }
                else
                {
                    // The inactive aggregate remains invisible until every main/shadow list and every
                    // cascade prefix is complete.
                    reuseBatches = true;
                }
            }
            else
            {
                synchronousFallback = _batchBuildState is not null;
                DiscardBatchBuild();
                if (TryCompleteSynchronousBatchBuild(
                        reuseBlocker == BatchReuseBlocker.None ? BatchReuseBlocker.CullCacheMiss : reuseBlocker,
                        renderOrigin,
                        tolerant,
                        cmd,
                        cylinderX,
                        cylinderY,
                        frameCameraPosition,
                        frameCameraForward,
                        ref uploadBudget,
                        ref meshResolveMs,
                        ref instanceBucketingMs,
                        ref batchFinalizeMs,
                        out var completed))
                {
                    frameBuildState = completed;
                    PublishBatchBuild(
                        completed!,
                        frameCameraPosition,
                        frameCameraForward,
                        renderOrigin,
                        ref blendedRefreshMs);
                    buildPublished = true;
                }
                else
                {
                    // Three attempts lost meshes to eviction while they ran (a dense unthrottled pass filling the
                    // residency caps): this frame draws nothing (measured 27 of 588 whole-WastelandNV overlay passes).
                    ClearPublishedBatchSnapshotAfterEviction();
                    LastStats.ReferencePassAbandoned = true;
                }

                reuseBatches = false;
                if (missedPoseRefresh)
                {
                    _poseRefresh.NoteMissedRefresh();
                }
            }

            batchBuildMs = Math.Max(
                0.0,
                ElapsedMilliseconds(buildStarted) - (blendedRefreshMs - blendedRefreshBeforeBuild));
        }

        drawn = _lastBuildDrawn;
        referencesWithReadyMesh = _lastBuildDrawn;
        missingMeshes = _lastBuildMissing;
        shadowMissingMeshes = _lastBuildShadowMissing;
        texturePending = _lastBuildTexturePending;

        if (reuseBatches)
        {
            var refreshStarted = StartTiming();
            RefreshBlendedDraws(
                _publishedBatchSet,
                frameCameraPosition,
                frameCameraForward,
                renderOrigin,
                refreshAll: BlendedDrawsStale(_publishedBatchSet, renderOrigin));
            blendedRefreshMs += ElapsedMilliseconds(refreshStarted);
        }

        _frameReusedBatches = reuseBatches;
        LastStats.ReferenceBatchesReused = reuseBatches;
        LastStats.ReferenceBatchBuildInProgress = _batchBuildState is not null;
        // Publication can land meshes whose real radii were unknown when this survivor snapshot was
        // culled. Even though the staged batch itself is complete, the next bounds refresh/build is
        // still pending and capture must not advance its clean-snapshot count in this one-frame gap.
        LastStats.ReferenceCullRefreshPending =
            _cullCacheMeshRadiusCount != _meshLocalRadius.Count ||
            _cullCacheBoundsGrowthGeneration != _resolvedBoundsGrowthGeneration;
        LastStats.ReferenceBatchBuildIncrementalAdvanced = incrementalAdvanced;
        LastStats.ReferenceBatchBuildPublished = buildPublished;
        LastStats.ReferenceBatchBuildSynchronousFallback = synchronousFallback;
        LastStats.ReferencePublishedBuildFrames = buildPublished && frameBuildState is not null
            ? frameBuildState.ObservedFrames
            : 0;
        LastStats.ReferenceBatchBuildTrigger = (int)(frameBuildState?.Trigger ?? BatchReuseBlocker.None);
        LastStats.ReferenceBatchBuildPhase = (int)(frameBuildState?.Phase ?? BatchBuildPhase.None);
        LastStats.ReferenceBatchBuildProcessed = frameBuildState is null
            ? 0
            : BatchBuildProcessed(frameBuildState);
        LastStats.ReferenceBatchBuildTotal = frameBuildState is null
            ? 0
            : BatchBuildTotal(frameBuildState);

        // Generic cylinder/LOD/frustum refiltering requires a real frustum. Enabled grass-distance
        // batches independently force their own exact per-instance copy in DrawOpaqueBatches, so
        // disabling reference-frustum culling never samples the default frustum and never bypasses
        // the FNV hard end.
        _frameRefilterActive = _batchesWidened && hasFrustum;
        // Legacy live particles: every visible unique particle submesh receives one coherent transient
        // VB/IB update before either blended pass binds geometry. Ring exhaustion/malformed controller data
        // clears the override and draws the existing immutable static cloud for this frame.
        var meshPinRetainStarted = StartTiming();
        RetainPublishedMeshesForRecording();
        LastStats.ReferenceMeshPinRetainMilliseconds = ElapsedMilliseconds(meshPinRetainStarted);
        _capturedRecordingGeneration = _recorder.RecordingGeneration;
        var particleFramesStarted = StartTiming();
        UpdateLiveParticleFrames(frameIndex);
        LastStats.ReferenceParticleFramesMilliseconds = ElapsedMilliseconds(particleFramesStarted);

        // Keyframe playback: re-pose + CPU-skin every in-budget animated mesh into fresh ring
        // allocations (or clear all overrides when disabled) BEFORE any pass binds a vertex buffer —
        // both the opaque draws and the shadow capture below read EffectiveVertexBufferView.
        // resolveRan means a COMPLETE resolve/publication pass, not merely that this frame advanced a
        // staged slice. Partial slices buffer new sightings and must not expire/decay published meshes
        // that their cursor has not reached yet.
        var skinningTickStarted = StartTiming();
        _skinner.Tick(
            frameIndex, _ringBuffer, _animationClockSeconds, cylinder.Position, AnimationsEnabled,
            resolveRan: buildPublished);
        LastStats.ReferenceSkinningTickMilliseconds = ElapsedMilliseconds(skinningTickStarted);

        ID3D12PipelineState? currentPso = null;
        var opaqueSubmissionStarted = StartTiming();
        DrawOpaqueBatches(cmd, frameIndex, ref currentPso, ref srvBindMs, ref drawCallMs, ref srvBinds, ref submeshDraws);
        LastStats.ReferenceOpaqueSubmissionMilliseconds = ElapsedMilliseconds(opaqueSubmissionStarted);
        // Depth-writing blend foliage draws here — INLINE, after the opaque batches but before the water
        // pass — with a depth-writing blend PSO, so the water surface occludes it from above (a no-depth
        // blend drawn after water painted over the surface). Runs every frame regardless of deferBlended.
        var blendedSubmissionStarted = StartTiming();
        DrawDepthWritingBlend(cmd, frameIndex, ref currentPso, ref cbUpdateMs, ref submeshDraws);
        LastStats.ReferenceBlendedSubmissionMilliseconds += ElapsedMilliseconds(blendedSubmissionStarted);
        // 3D-8: blended submeshes draw now (inline, e.g. top-down overlay) or are deferred to after the
        // water pass via RenderBlendedDeferred() so water never paints over transparent meshes.
        if (!deferBlended)
        {
            blendedSubmissionStarted = StartTiming();
            DrawBlended(
                cmd, frameIndex, sceneDepthSampled: false,
                ref currentPso, ref cbUpdateMs, ref submeshDraws);
            LastStats.ReferenceBlendedSubmissionMilliseconds += ElapsedMilliseconds(blendedSubmissionStarted);
        }

        ReferencesDrawnLastFrame = drawn;
        LastStats.ReferenceCellsVisited = cellsVisited;
        LastStats.ReferenceCandidates = candidates;
        LastStats.ReferenceCulled = culled;
        LastStats.ReferenceCulledHidden = cullReasons.Hidden;
        LastStats.ReferenceCulledReach = cullReasons.Reach;
        LastStats.ReferenceCulledFrustum = cullReasons.Frustum;
        LastStats.ReferenceShadowOnlyCasters = cullReasons.ShadowOnly;
        LastStats.ReferenceMeshMissing = missingMeshes;
        LastStats.ReferenceShadowMeshMissing = shadowMissingMeshes;
        LastStats.ReferenceTexturePending = texturePending;
        LastStats.ReferenceDrawn = referencesWithReadyMesh;
        LastStats.ReferenceSubmeshDraws = submeshDraws;
        LastStats.ReferenceSrvBinds = srvBinds;
        LastStats.ReferenceMeshCacheMisses = _meshCache.FrameCacheMisses;
        LastStats.ReferenceDecodeRequests = _meshCache.FrameDecodeRequests;
        LastStats.ReferenceQueuedDecodes = _meshCache.FrameQueuedDecodes;
        LastStats.ReferenceDecodeStarts = _meshCache.FrameDecodeStarts;
        LastStats.ReferenceActiveDecodes = _meshCache.FrameActiveDecodes;
        LastStats.ReferenceCpuDecodedMeshCacheHits = _meshCache.FrameCpuDecodedCacheHits;
        LastStats.ReferenceCpuDecodedMeshCacheMisses = _meshCache.FrameCpuDecodedCacheMisses;
        LastStats.ReferenceCpuDecodedMeshNegativeHits = _meshCache.FrameCpuDecodedNegativeHits;
        LastStats.ReferenceGpuUploads = _meshCache.FrameGpuUploads;
        LastStats.ReferenceMeshMaterializationFailures = _meshCache.FrameMaterializationFailures;
        LastStats.ReferenceMeshMaterializationRetriesPending =
            _meshCache.PendingMaterializationRetryCount;
        LastStats.ReferenceUploadByteBudgetDeferrals = _meshCache.FrameByteBudgetDeferrals;
        LastStats.ReferenceCompressedTextureUploads = _meshCache.FrameCompressedTextureUploads;
        LastStats.ReferenceRgbaTextureUploads = _meshCache.FrameRgbaTextureUploads;
        LastStats.ReferenceTextureQueuedResolves = _meshCache.FrameQueuedTextureResolves;
        LastStats.ReferenceTextureActiveResolves = _meshCache.FrameActiveTextureResolves;
        LastStats.ReferenceTexturePendingResolves = _meshCache.PendingTextureResolves;
        LastStats.ReferenceTexturePendingUploads = _meshCache.PendingTextureUploads;
        _textureLevels?.Advance(
            _publishedBatchSet, _publishedBatchIdentity, frameCameraPosition, fullDetail: !_streamingThrottled);
        LastStats.ReferenceTextureLevelsPending = _textureLevels is { IsSettled: false };
        // The collision sampler's refusals happen before Render; the cache keeps them apart from its frame
        // counters (zeroed by ResetFrameStats), and a live frame takes them (BEH-9); an exact pass leaves them
        // for the next live frame's log (FB-7).
        var collisionRefusals = 0;
        string? collisionRefusedPath = null;
        if (_liveMemoryPolicy)
        {
            collisionRefusals = _meshCache.TakeCollisionStandInLruRefusals(out collisionRefusedPath);
        }
        LastStats.ReferenceMemoryStandInLruRefusals = _meshCache.FrameStandInLruRefusals + collisionRefusals;
        LastStats.ReferenceMemoryStandInBudgetRefusals = _meshCache.FrameStandInBudgetRefusals;
        LastStats.ReferenceMemoryStandInLastRefusedPath = _meshCache.LastStandInRefusedPath ?? collisionRefusedPath;
        LastStats.ReferenceMemoryStandInEvictions = _meshCache.FrameStandInEvictions;
        LastStats.ReferenceMemoryStandInRequestedKeys = _meshCache.StandInRequestedKeys;
        LastStats.ReferenceMemoryStandInRequestedOverflow = _meshCache.StandInRequestedOverflow;
        LastStats.ReferenceCullMilliseconds = cullMs;
        LastStats.ReferenceBatchBuildMilliseconds = batchBuildMs;
        LastStats.ReferenceMeshResolveMilliseconds = meshResolveMs;
        LastStats.ReferenceInstanceBucketingMilliseconds = instanceBucketingMs;
        LastStats.ReferenceBatchFinalizeMilliseconds = batchFinalizeMs;
        LastStats.ReferenceGpuUploadMilliseconds = _meshCache.FrameGpuUploadMilliseconds;
        LastStats.ReferenceBlendedRefreshMilliseconds = blendedRefreshMs;
        LastStats.ReferenceCbUpdateMilliseconds = cbUpdateMs;
        LastStats.ReferenceSrvBindMilliseconds = srvBindMs;
        LastStats.ReferenceDrawCallMilliseconds = drawCallMs;
        LastStats.CpuFrameMilliseconds = ElapsedMilliseconds(started);
        // What refs.cpuMs holds that no named timer of this stage covers (0 while detailed timing is off).
        LastStats.ReferenceUnattributedMilliseconds = Math.Max(
            0.0,
            LastStats.CpuFrameMilliseconds
            - LastStats.ReferenceStateSetupMilliseconds
            - cullMs
            - LastStats.ReferenceMemoryCensusStepMilliseconds
            - batchBuildMs
            - blendedRefreshMs
            - LastStats.ReferenceMeshPinRetainMilliseconds
            - LastStats.ReferenceParticleFramesMilliseconds
            - LastStats.ReferenceSkinningTickMilliseconds
            - LastStats.ReferenceOpaqueSubmissionMilliseconds
            - LastStats.ReferenceBlendedSubmissionMilliseconds);
        // Only a completed render may publish its current witness or advance a previously requested
        // trim. ResetFrameStats runs before culling and must never evict against the old spatial set.
        var demandPublishStarted = StartTiming();
        _meshCache.PublishMemoryDemandForFrame();
        LastStats.ReferenceMemoryDemandPublishMilliseconds = ElapsedMilliseconds(demandPublishStarted);
        return drawn;
    }

    private BatchBuildState StartBatchBuild(
        BatchReuseBlocker trigger,
        Vector3 renderOrigin,
        bool widened,
        Vector3 cameraPosition,
        Vector3 cameraForward)
    {
        // A new state performs a fresh desired-set traversal. Scope materialization retry debt to
        // that demand set; valid incremental continuations do not call StartBatchBuild and retain
        // the same generation until they finish.
        _meshCache.BeginMaterializationRetryDemandGeneration();
        var resetTotal = _stagingBatchSet.OpaqueBatches.ActiveBatches.Count;
        _stagingBatchSet.StartReset();
        return new BatchBuildState(
            _stagingBatchSet,
            trigger,
            _cullEpoch,
            _batchInvalidationGeneration,
            renderOrigin,
            _transparencyStreamActive,
            widened,
            _meshCache.EvictionGeneration,
            resetTotal,
            OpaqueFrontToBackPolicy.CreateBuildView(
                OpaqueFrontToBackRequested,
                cameraPosition,
                cameraForward))
        {
            MeshBoundsChangeGeneration = _meshBoundsChangeGeneration
        };
    }

    /// <summary>
    ///     The render origin the host should draw this frame at: <paramref name="snappedOrigin" />, or the origin of
    ///     the published batches while batches for the snapped one are being staged
    ///     (<see cref="ReferenceRenderOriginHandover" />). The host passes the result to <c>Render</c> as
    ///     <c>renderOrigin</c> and the snapped origin as <c>nextRenderOrigin</c>.
    /// </summary>
    internal Vector3 ResolveRenderOrigin(Vector3 snappedOrigin, Vector3 cameraPosition, float gridSize)
    {
        // An eviction since the publication, or since a staged build began, makes this frame rebuild every batch
        // whatever its origin: such a frame takes the snapped origin, so the rebuild is not repeated for it.
        var evictionGeneration = _meshCache.EvictionGeneration;
        return ReferenceRenderOriginHandover.Resolve(
            snappedOrigin,
            cameraPosition,
            gridSize,
            publishedValid: BatchReuseEnabled && _lastBuildValid && _lastBuildEvictionGen == evictionGeneration,
            _lastBuildRenderOrigin,
            stagedComplete: _batchBuildState is { Phase: BatchBuildPhase.Complete } staged
                            && staged.StartEvictionGeneration == evictionGeneration,
            _batchBuildState?.RenderOrigin ?? default);
    }

    /// <summary>The origin the staged build is held to: its own while that is the origin the host moves to next,
    /// otherwise this frame's.</summary>
    private Vector3 StagedBuildOrigin(Vector3 renderOrigin, Vector3 buildOrigin) =>
        _batchBuildState is { } state && state.RenderOrigin == buildOrigin ? buildOrigin : renderOrigin;

    private bool BatchBuildMatchesCurrent(
        BatchBuildState state,
        Vector3 renderOrigin,
        bool widened)
    {
        return ResolveStagedBuildMismatch(state, renderOrigin, widened) == StagedBuildMismatch.None;
    }

    /// <summary>The first key of a staged build that no longer matches this frame; None when it may continue.</summary>
    private StagedBuildMismatch ResolveStagedBuildMismatch(
        BatchBuildState state,
        Vector3 renderOrigin,
        bool widened)
    {
        if (!ReferenceEquals(state.Target, _stagingBatchSet))
        {
            return StagedBuildMismatch.Target;
        }

        if (!_lastBuildValid)
        {
            return StagedBuildMismatch.NoPublishedBuild;
        }

        if (state.CullEpoch != _cullEpoch)
        {
            return StagedBuildMismatch.CullEpoch;
        }

        if (state.InvalidationGeneration != _batchInvalidationGeneration)
        {
            return StagedBuildMismatch.Invalidation;
        }

        if (state.RenderOrigin != renderOrigin)
        {
            return StagedBuildMismatch.RenderOrigin;
        }

        if (state.StreamActive != _transparencyStreamActive)
        {
            return StagedBuildMismatch.StreamRouting;
        }

        if (state.Widened != widened)
        {
            return StagedBuildMismatch.Widening;
        }

        return state.StartEvictionGeneration == _meshCache.EvictionGeneration
            ? StagedBuildMismatch.None
            : StagedBuildMismatch.Eviction;
    }

    private BatchBuildAdvanceResult AdvanceBatchBuild(
        BatchBuildState state,
        ID3D12GraphicsCommandList commandList,
        bool budgeted,
        bool retryDeferredUploads,
        long sliceStartedTimestamp,
        float cylinderX,
        float cylinderY,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        ref int uploadBudget,
        ref double meshResolveMs,
        ref double instanceBucketingMs,
        ref double batchFinalizeMs)
    {
        // Only this synchronous advance shares routing. A yielded cursor may resume after renderer
        // settings or pipeline availability change, and must resolve those choices afresh.
        _opaqueRoutes.Clear();
        // Only a budgeted slice can leave work for the next frame; an unbudgeted advance (finish-now or
        // synchronous) records a deferred upload missing, as it always has.
        state.RetryDeferredUploads = budgeted && retryDeferredUploads;
        state.AdvanceStartGpuUploads = _meshCache.FrameGpuUploads;
        state.UploadDeferred = false;
        try
        {
            const int referenceWorkChunk = 64;
            var performedWork = false;

            bool ShouldYield() =>
                budgeted
                && performedWork
                && Stopwatch.GetElapsedTime(sliceStartedTimestamp).TotalMilliseconds >=
                state.SliceBudgetMilliseconds;

            BatchBuildAdvanceResult CheckBoundary()
            {
                if (state.StartEvictionGeneration != _meshCache.EvictionGeneration)
                {
                    state.EvictionChanged = true;
                    if (budgeted)
                    {
                        return BatchBuildAdvanceResult.EvictionInvalidated;
                    }
                }

                return ShouldYield()
                    ? BatchBuildAdvanceResult.Incomplete
                    : BatchBuildAdvanceResult.Complete;
            }

            while (true)
            {
                switch (state.Phase)
                {
                    case BatchBuildPhase.Reset:
                    {
                        var resetStarted = StartTiming();
                        var resetWork = Math.Max(
                            1,
                            Math.Min(referenceWorkChunk, state.ResetTotal - state.ResetProcessed));
                        var resetComplete = state.Target.OpaqueBatches.ContinueBegin(resetWork);
                        batchFinalizeMs += ElapsedMilliseconds(resetStarted);
                        if (state.ResetProcessed < state.ResetTotal)
                        {
                            state.ResetProcessed = Math.Min(
                                state.ResetProcessed + resetWork, state.ResetTotal);
                        }
                        performedWork = true;
                        if (resetComplete)
                        {
                            state.Phase = BatchBuildPhase.References;
                        }

                        var boundary = CheckBoundary();
                        if (boundary != BatchBuildAdvanceResult.Complete)
                        {
                            return boundary;
                        }
                        break;
                    }
                    case BatchBuildPhase.References:
                        if (state.ReferenceIndex >= _cachedCullSurvivors.Count)
                        {
                            state.Phase = BatchBuildPhase.ShadowCasters;
                            continue;
                        }

                        var mainChunkStarted = StartTiming();
                        var mainResolveBefore = meshResolveMs;
                        var mainStop = Math.Min(
                            state.ReferenceIndex + referenceWorkChunk, _cachedCullSurvivors.Count);
                        // A survivor names its placement (about 150 bytes) in the cell's array, where it is read. Only
                        // a cull adds to the list, and a cull never runs inside an advance.
                        var survivors = CollectionsMarshal.AsSpan(_cachedCullSurvivors);
                        while (state.ReferenceIndex < mainStop)
                        {
                            ref readonly var survivor = ref survivors[state.ReferenceIndex++].Reference;
                            ProcessMainBatchReference(
                                state,
                                commandList,
                                in survivor,
                                cylinderX,
                                cylinderY,
                                cameraPosition,
                                cameraForward,
                                ref uploadBudget,
                                ref meshResolveMs);
                            if (state.UploadDeferred)
                            {
                                // Nothing of this reference was recorded: the next slice starts with it.
                                state.ReferenceIndex--;
                                break;
                            }

                            // A tolerant build keeps its own survivors' Z band, sampled after the resolve that may
                            // land bounds; exact builds leave it to the per-epoch scan.
                            if (state.Widened)
                            {
                                AddSurvivorZExtent(state.SurvivorZExtent, in survivor);
                            }
                        }
                        instanceBucketingMs += Math.Max(
                            0.0, ElapsedMilliseconds(mainChunkStarted) - (meshResolveMs - mainResolveBefore));
                        performedWork = true;
                        {
                            var boundary = CheckBoundary();
                            if (boundary != BatchBuildAdvanceResult.Complete)
                            {
                                return boundary;
                            }

                            if (state.UploadDeferred)
                            {
                                return BatchBuildAdvanceResult.Incomplete;
                            }
                        }
                        break;
                    case BatchBuildPhase.ShadowCasters:
                        if (state.ShadowIndex >= _cachedShadowOnlyCasters.Count)
                        {
                            state.Phase = BatchBuildPhase.CascadeSort;
                            continue;
                        }

                        var shadowChunkStarted = StartTiming();
                        var shadowResolveBefore = meshResolveMs;
                        var shadowStop = Math.Min(
                            state.ShadowIndex + referenceWorkChunk, _cachedShadowOnlyCasters.Count);
                        var casters = CollectionsMarshal.AsSpan(_cachedShadowOnlyCasters);
                        while (state.ShadowIndex < shadowStop)
                        {
                            ProcessShadowBatchReference(
                                state,
                                commandList,
                                in casters[state.ShadowIndex++].Reference,
                                cylinderX,
                                cylinderY,
                                cameraPosition,
                                ref uploadBudget,
                                ref meshResolveMs);
                            if (state.UploadDeferred)
                            {
                                // Nothing of this caster was recorded: the next slice starts with it.
                                state.ShadowIndex--;
                                break;
                            }
                        }
                        instanceBucketingMs += Math.Max(
                            0.0, ElapsedMilliseconds(shadowChunkStarted) - (meshResolveMs - shadowResolveBefore));
                        performedWork = true;
                        {
                            var boundary = CheckBoundary();
                            if (boundary != BatchBuildAdvanceResult.Complete)
                            {
                                return boundary;
                            }

                            if (state.UploadDeferred)
                            {
                                return BatchBuildAdvanceResult.Incomplete;
                            }
                        }
                        break;
                    case BatchBuildPhase.CascadeSort:
                        if (state.SortIndex < 0)
                        {
                            var orderStarted = StartTiming();
                            state.Target.OpaqueBatches.OrderGrassBatchesLast();
                            var frontToBackView = state.OpaqueFrontToBackView;
                            state.Target.OpaqueBatches.OrderForSubmission(in frontToBackView);
                            state.CascadeFit = SnapshotCascadeFitForBuild(
                                state.Widened,
                                state.Target.CascadeCasterReaches,
                                state.SurvivorZExtent.Extent);
                            state.SortIndex = 0;
                            batchFinalizeMs += ElapsedMilliseconds(orderStarted);
                            performedWork = true;
                            var boundary = CheckBoundary();
                            if (boundary != BatchBuildAdvanceResult.Complete)
                            {
                                return boundary;
                            }
                        }

                        var activeBatches = state.Target.OpaqueBatches.ActiveBatches;
                        if (state.SortIndex >= activeBatches.Count)
                        {
                            state.Phase = BatchBuildPhase.Complete;
                            return state.EvictionChanged
                                ? BatchBuildAdvanceResult.EvictionInvalidated
                                : BatchBuildAdvanceResult.Complete;
                        }

                        var sortStarted = StartTiming();
                        var batchSortComplete = SortBatchInstancesByCascade(
                            state, activeBatches[state.SortIndex]);
                        if (batchSortComplete)
                        {
                            // The cursor stays: the next batch takes it over.
                            state.SortIndex++;
                        }
                        batchFinalizeMs += ElapsedMilliseconds(sortStarted);
                        performedWork = true;
                        {
                            var boundary = CheckBoundary();
                            if (boundary != BatchBuildAdvanceResult.Complete)
                            {
                                return boundary;
                            }
                        }
                        break;
                    case BatchBuildPhase.Complete:
                        return state.EvictionChanged
                            ? BatchBuildAdvanceResult.EvictionInvalidated
                            : BatchBuildAdvanceResult.Complete;
                    default:
                        throw new InvalidOperationException($"Unexpected batch-build phase {state.Phase}.");
                }
            }
        }
        catch
        {
            // An interrupted cursor cannot resume after its borrowed mesh set has been retired.
            if (ReferenceEquals(_batchBuildState, state)) { _batchBuildState = null; }
            if (!ReferenceEquals(state.Target, _publishedBatchSet)) { state.Target.ReleaseMeshSnapshots(); }
            throw;
        }
        finally
        {
            _opaqueRoutes.Clear();
            // The deferral belongs to this advance; the cursor already points back at its reference.
            state.UploadDeferred = false;
        }
    }

    private BatchMeshSnapshot ResolveBatchMesh(
        BatchBuildState state,
        ID3D12GraphicsCommandList commandList,
        in RenderableReference reference,
        float cylinderX,
        float cylinderY,
        bool registerAnimation,
        ref int uploadBudget,
        ref double meshResolveMs)
    {
        var key = reference.MeshId;
        if (state.Target.MeshSnapshots.TryGetValue(key, out var snapshot))
        {
            return snapshot.Mesh is { IsDisposed: true }
                ? BatchMeshSnapshot.Missing
                : snapshot;
        }

        var pdx = reference.BoundsCenter.X - cylinderX;
        var pdy = reference.BoundsCenter.Y - cylinderY;
        var deferralsBefore = _meshCache.FrameByteBudgetDeferrals;
        var resolveStarted = StartTiming();
        var mesh = reference.BendableSplineMesh is { } generatedSpline
            ? _meshCache.GetOrUploadGenerated(
                commandList,
                generatedSpline,
                ref uploadBudget)
            : _meshCache.GetOrUpload(
                commandList,
                reference.ModelPath,
                ref uploadBudget,
                (pdx * pdx) + (pdy * pdy),
                reference.AlternateTextures,
                reference.FlamesOff,
                reference.CombinedGeometryOrigin);
        meshResolveMs += ElapsedMilliseconds(resolveStarted);

        if (mesh is null && state.RetryDeferredUploads &&
            _meshCache.FrameByteBudgetDeferrals != deferralsBefore &&
            _meshCache.FrameGpuUploads > state.AdvanceStartGpuUploads)
        {
            // The frame's upload byte or time budget deferred this decoded mesh "to a later frame" (the mesh
            // cache's size-aware gates). Recording it missing would keep that verdict for the rest of the build,
            // while its payload waits a whole sweep in the bounded decoded cache. Fallout 4's sweeps outlasted
            // that cache: the payload was evicted, decoded again and landed sweeps later, and no Fallout 4 scene
            // settled (profiles of November 30). So nothing is recorded and the cursor revisits this reference in
            // the next frame, whose first upload the gates always admit. Requiring an upload in this advance first
            // means every slice that stops here has moved the cursor on.
            state.UploadDeferred = true;
            return BatchMeshSnapshot.Missing;
        }

        if (mesh is { IsDisposed: true }) { mesh = null; }
        var texturesReady = mesh?.TexturesReady ?? false;
        // A tree waits for its textures like every other model. Trees used to draw at once, so that a bark or leaf
        // atlas that never resolved could not hide the whole tree; the texture cache now marks a missing or failed
        // texture ready (MarkUnavailable), and drawing trees early only drew their leaves white until the atlas
        // arrived: white dots across the 2D map's overlay that vanished a pass later (owner report of December 18).
        snapshot = new BatchMeshSnapshot(mesh, texturesReady, mesh is not null && texturesReady);
        try { state.Target.AddSnapshot(key, snapshot); }
        catch { snapshot.Dispose(); throw; }
        AddMeshSnapshotToFingerprint(state, key, snapshot);

        if (mesh is not null)
        {
            var resolvedRadius = mesh.LocalBoundsRadius;
            if (!_meshLocalRadius.TryGetValue(reference.MeshId, out var priorRadius) || resolvedRadius > priorRadius)
            {
                RecordResolvedBoundsGrowth(reference.MeshId, resolvedRadius);
            }
            _meshLocalRadius[reference.MeshId] = resolvedRadius;
            ref var bounds = ref CollectionsMarshal.GetValueRefOrAddDefault(_meshLocalBounds, reference.MeshId, out var hadBounds);
            if (!hadBounds || bounds.Min != mesh.LocalBoundsMin || bounds.Max != mesh.LocalBoundsMax)
            {
                if (hadBounds)
                {
                    // A draw of a staged or published set may have been built from the bound being replaced.
                    _meshBoundsChangeGeneration++;
                }

                bounds = (mesh.LocalBoundsMin, mesh.LocalBoundsMax);
                _meshBoundsVersion++;
            }
            if (registerAnimation && mesh.Animation is not null)
            {
                var distanceSquared = (pdx * pdx) + (pdy * pdy);
                if (!state.PendingSkinnerRegistrations.TryGetValue(mesh, out var priorDistance) ||
                    distanceSquared < priorDistance)
                {
                    state.PendingSkinnerRegistrations[mesh] = distanceSquared;
                }
            }
        }

        return snapshot;
    }

    private static void AddMeshSnapshotToFingerprint(
        BatchBuildState state,
        uint meshId,
        in BatchMeshSnapshot snapshot)
    {
        static ulong Mix(ulong hash, uint value) => (hash ^ value) * 1099511628211UL;

        var hash = 1469598103934665603UL;
        hash = Mix(hash, meshId);
        hash = Mix(hash, snapshot.Mesh is null ? 0u : 1u);
        hash = Mix(hash, snapshot.TexturesReady ? 1u : 0u);
        hash = Mix(hash, snapshot.MainAdmitted ? 1u : 0u);
        hash = Mix(hash, unchecked((uint)(snapshot.Mesh?.Submeshes.Length ?? 0)));
        // One unique key contributes once, so XOR makes the set fingerprint independent of the
        // camera-distance cell order used by the cull enumerator.
        state.ContentFingerprint ^= hash;
    }

    private void ProcessMainBatchReference(
        BatchBuildState state,
        ID3D12GraphicsCommandList commandList,
        in RenderableReference r,
        float cylinderX,
        float cylinderY,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        ref int uploadBudget,
        ref double meshResolveMs)
    {
        var snapshot = ResolveBatchMesh(
            state, commandList, r, cylinderX, cylinderY, registerAnimation: true,
            ref uploadBudget, ref meshResolveMs);
        if (state.UploadDeferred)
        {
            return;
        }

        var mesh = snapshot.Mesh;
        if (mesh is null)
        {
            state.MainMissing++;
            if (state.Target.MissingPathSet.Add(r.ModelPath))
            {
                state.Target.MissingPaths.Add(r.ModelPath);
            }
            return;
        }

        if (mesh.WaterPlanesLocal.Count > 0 && !_nifWaterRegistry.ContainsOwner(r.FormId))
        {
            // Water ownership is intentionally global and visibility-filtered rather than part of
            // the reference batch aggregate. Keep the original discovery semantics inside the
            // budgeted reference work item so publication cannot inherit a water-heavy tail.
            AccumulateNifWaterPlanes(r, mesh.WaterPlanesLocal);
        }

        FollowTextureLevels(state, mesh, snapshot.TexturesReady, r.WorldMatrix, cameraPosition);
        if (!snapshot.TexturesReady)
        {
            state.TexturePending++;
            if (!snapshot.MainAdmitted)
            {
                return;
            }
        }

        TraceReferenceTextureOverrides(r, mesh);

        var anySubmeshDrawn = false;
        var relWorldMatrix = r.WorldMatrix;
        relWorldMatrix.Translation -= state.RenderOrigin;
        var boundsScaleBasis = new Vector3(r.WorldMatrix.M11, r.WorldMatrix.M12, r.WorldMatrix.M13);
        var referenceBounds = new Vector4(
            r.WorldMatrix.Translation, mesh.LocalBoundsRadius * boundsScaleBasis.Length());
        var frontToBackView = state.OpaqueFrontToBackView;
        var frontToBackDepthValid = OpaqueFrontToBackPolicy.TryGetNearestViewDepth(
            in frontToBackView,
            referenceBounds,
            out var nearestViewDepth);
        var alphaDebug = AlphaDebugFilter != null
            && !string.IsNullOrEmpty(r.ModelPath)
            && r.ModelPath.Contains(AlphaDebugFilter, StringComparison.OrdinalIgnoreCase)
            && _alphaDebugLogged.Add(r.ModelPath);
        var alphaDebugIndex = 0;

        foreach (var sub in mesh.Submeshes)
        {
            var externalEmittanceFormId = sub.UsesExternalEmittance
                ? r.ExternalEmittanceFormId ?? 0u
                : 0u;
            if (alphaDebug)
            {
                var opaquePass = sub.DoubleSided ? "OPAQUE/DoublePso" : "OPAQUE/BackPso";
                var pass = sub.AlphaRenderMode == NifAlphaRenderMode.Blend || sub.IsBillboard
                    ? "BLEND"
                    : opaquePass;
                try
                {
                    File.AppendAllText(
                        Path.Combine(Path.GetTempPath(), "alpha_debug.txt"),
                        $"{r.ModelPath} sub#{alphaDebugIndex++} mode={sub.AlphaRenderMode} " +
                        $"billboard={sub.IsBillboard} double={sub.DoubleSided} pass={pass} " +
                        $"alphaStateW={sub.AlphaState.W:0.##}{Environment.NewLine}");
                }
                catch
                {
                    // Diagnostic only.
                }
            }

            var instancedGrass = r.IsGrass
                                 && sub.AlphaRenderMode == NifAlphaRenderMode.Blend
                                 && !sub.IsBillboard
                                 && !sub.IsDecal
                                 && sub.DepthWritingBlend
                                 && sub.MaterialAlphaController is null
                                 && sub.LiveParticles is null
                                 && _pipelines.InstancedBlendGrassShaderAvailable;

            if ((sub.AlphaRenderMode == NifAlphaRenderMode.Blend && !instancedGrass) || sub.IsBillboard)
            {
                // SF-LAYERS Part B (B16, owner choice 7, provisional): the blended route never draws a layer stack,
                // so a stack-only submesh (a material that names no color) draws nothing here, never a fallback.
                if (StarfieldLayerStackFrameTable12.ChoiceWithoutStack(sub) == StarfieldLayerDrawChoice.Nothing)
                {
                    continue;
                }

                // The placement a publication refresh would compute from the same draw fields: one helper, so the
                // non-moving draws of a published set need no refresh of their own.
                var placement = ResolveBlendedPlacement(
                    sub, r.MeshId, r.FormId, r.WorldMatrix, cameraPosition, cameraForward, state.RenderOrigin);
                var blendedDraw = new BlendedReferenceDraw(
                    placement.World,
                    sub,
                    sub.AlphaState,
                    sub.RenderState,
                    sub.EffectiveSpecular,
                    r.WorldMatrix,
                    referenceBounds,
                    r.FormId,
                    r.IsGrass,
                    r.GrassWaveMultiplier,
                    placement.CenterZ,
                    placement.Radius,
                    placement.MaxZ,
                    placement.MinZ,
                    r.MeshId,
                    placement.CenterXY,
                    externalEmittanceFormId);
                state.Target.AddBlendedDraw(in blendedDraw,
                    sub.DepthWritingBlend && !sub.IsBillboard && !state.StreamActive && !IsSortedDepthWritingHair(sub));

                state.DrawableSubmeshPlacements++;
                anySubmeshDrawn = true;
                continue;
            }

            var batch = ResolveOpaqueBatch(state, sub, in r, externalEmittanceFormId, instancedGrass);
            if (state.OpaqueFrontToBackView.Valid &&
                !OpaqueBatchRegistry12.ObserveFrontToBackDepth(
                    batch,
                    frontToBackDepthValid,
                    nearestViewDepth))
            {
                state.OpaqueFrontToBackView = frontToBackView.Fail(
                    OpaqueFrontToBackFallbackReason.InvalidBounds);
            }
            batch.Instances.Add(relWorldMatrix);
            batch.InstanceBounds.Add(referenceBounds);
            if (sub.PhysicsLiteSway is not null)
            {
                batch.PhysicsLiteSeeds.Add(r.FormId);
            }
            if (_formIdHeatmapEnabled)
            {
                batch.HeatmapFormIds.Add(r.IsGrass ? 0u : r.FormId);
            }

            state.DrawableSubmeshPlacements++;
            anySubmeshDrawn = true;
        }

        if (anySubmeshDrawn)
        {
            state.Drawn++;
        }

    }

    /// <summary>Enters a placement into the distance rounds, and picks the first level of textures still loading.</summary>
    private void FollowTextureLevels(
        BatchBuildState state, CachedNifMesh12 mesh, bool texturesReady, in Matrix4x4 world, Vector3 cameraPosition)
    {
        if (_textureLevels is null)
        {
            return;
        }

        state.Target.TexturePlacements.Add(new ReferenceTexturePlacement(mesh, world));
        if (!texturesReady)
        {
            _textureLevels.StageLoading(mesh, world, cameraPosition, fullDetail: !_streamingThrottled);
        }
    }

    private void TraceReferenceTextureOverrides(
        in RenderableReference reference,
        CachedNifMesh12 mesh)
    {
        if (ReferenceOverrideTraceFormId == 0 || reference.FormId != ReferenceOverrideTraceFormId)
        {
            return;
        }

        var overrides = reference.AlternateTextures?.Overrides;
        if (overrides is null || overrides.Count == 0)
        {
            if (_referenceOverrideTraceLogged.Add($"{reference.FormId:x8}:missing"))
            {
                RendererProfilerTrace.Event("reference-texture-override", new Dictionary<string, object?>
                {
                    ["referenceFormIdHex"] = $"0x{reference.FormId:X8}",
                    ["baseFormIdHex"] = $"0x{reference.BaseFormId:X8}",
                    ["modelPath"] = reference.ModelPath,
                    ["meshVariantKey"] = reference.AlternateTextures?.VariantKey,
                    ["outcome"] = "missing-alternate-texture-set",
                    ["batchAdmitted"] = false,
                });
            }

            return;
        }

        foreach (var (shapeName, textureOverride) in overrides)
        {
            var signature =
                $"{reference.FormId:x8}:{reference.MeshId:x8}:{shapeName}:" +
                $"{textureOverride.TextureSetFormId:x8}:{textureOverride.Index}";
            var diffuseKey = textureOverride.Diffuse is { Length: > 0 } diffuse
                ? GpuTextureCache12.NormalizeCacheKey(diffuse)
                : null;
            var normalKey = textureOverride.Normal is { Length: > 0 } normal
                ? GpuTextureCache12.NormalizeCacheKey(normal, isNormalMap: true)
                : null;
            var matches = mesh.Submeshes.Where(submesh =>
                    (diffuseKey is null || string.Equals(
                        submesh.Diffuse.CacheKey, diffuseKey, StringComparison.OrdinalIgnoreCase)) &&
                    (normalKey is null || string.Equals(
                        submesh.Normal.CacheKey, normalKey, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            // Refresh diagnostic object identity on every registration: a cached mesh can be
            // evicted/recreated after its one-time provenance event has already been logged.
            RegisterFnvAdTarget(reference, shapeName, textureOverride, diffuseKey, normalKey, matches);
            if (!_referenceOverrideTraceLogged.Add(signature))
            {
                continue;
            }

            var first = matches.FirstOrDefault();
            string submissionRoute;
            if (first is null)
            {
                submissionRoute = "none";
            }
            else
            {
                submissionRoute = first.AlphaRenderMode == NifAlphaRenderMode.Blend || first.IsBillboard
                    ? "blended"
                    : "opaque-instanced";
            }

            RendererProfilerTrace.Event("reference-texture-override", new Dictionary<string, object?>
            {
                ["referenceFormIdHex"] = $"0x{reference.FormId:X8}",
                ["baseFormIdHex"] = $"0x{reference.BaseFormId:X8}",
                ["modelPath"] = reference.ModelPath,
                ["meshIdHex"] = $"0x{reference.MeshId:X8}",
                ["meshVariantKey"] = reference.AlternateTextures?.VariantKey,
                ["shapeName"] = shapeName,
                ["textureSetFormIdHex"] = $"0x{textureOverride.TextureSetFormId:X8}",
                ["modsIndex"] = textureOverride.Index,
                ["expectedDiffuse"] = diffuseKey,
                ["expectedNormal"] = normalKey,
                ["matchingGpuSubmeshes"] = matches.Length,
                ["sourceBlockIndex"] = first?.SourceBlockIndex ?? -1,
                ["diffuseResident"] = first?.Diffuse.IsResident ?? false,
                ["normalResident"] = first?.Normal.IsResident ?? false,
                ["submissionRoute"] = submissionRoute,
                ["outcome"] = matches.Length > 0 ? "override-applied-batch-admitted" : "override-not-applied",
                ["batchAdmitted"] = matches.Length > 0,
            });
        }
    }

    private void ProcessShadowBatchReference(
        BatchBuildState state,
        ID3D12GraphicsCommandList commandList,
        in RenderableReference r,
        float cylinderX,
        float cylinderY,
        Vector3 cameraPosition,
        ref int uploadBudget,
        ref double meshResolveMs)
    {
        var snapshot = ResolveBatchMesh(
            state, commandList, r, cylinderX, cylinderY, registerAnimation: false,
            ref uploadBudget, ref meshResolveMs);
        if (state.UploadDeferred)
        {
            return;
        }

        var mesh = snapshot.Mesh;
        if (mesh is null)
        {
            state.ShadowMissing++;
            if (state.Target.MissingPathSet.Add(r.ModelPath))
            {
                state.Target.MissingPaths.Add(r.ModelPath);
            }
            return;
        }

        FollowTextureLevels(state, mesh, snapshot.TexturesReady, r.WorldMatrix, cameraPosition);
        var relWorldMatrix = r.WorldMatrix;
        relWorldMatrix.Translation -= state.RenderOrigin;
        foreach (var sub in mesh.Submeshes)
        {
            if (sub.AlphaRenderMode == NifAlphaRenderMode.Blend || sub.IsBillboard || sub.IsDecal
                || (_tallGrassWindSupported && sub.IsTallGrass)
                || (!_treeShadowsEnabled &&
                    (sub.IsSpeedTreeBranch || sub.IsLeafBillboard || sub.SpeedTreeLod is not null)))
            {
                continue;
            }

            var externalEmittanceFormId = sub.UsesExternalEmittance
                ? r.ExternalEmittanceFormId ?? 0u
                : 0u;
            var batch = ResolveOpaqueBatch(state, sub, in r, externalEmittanceFormId, instancedGrass: false);
            batch.ShadowOnlyInstances.Add(relWorldMatrix);
            if (sub.PhysicsLiteSway is not null)
            {
                batch.ShadowOnlyPhysicsLiteSeeds.Add(r.FormId);
            }
            state.DrawableSubmeshPlacements++;
        }

    }

    private OpaqueBatchState ResolveOpaqueBatch(
        BatchBuildState state,
        CachedSubmesh12 sub,
        in RenderableReference reference,
        uint externalEmittanceFormId,
        bool instancedGrass)
    {
        var usesTallGrassWind = _tallGrassWindSupported && reference.IsGrass && sub.IsTallGrass;
        var route = new ReferenceOpaqueBatchRoute(
            reference.IsGrass,
            instancedGrass,
            GrassDistanceCullPolicy.UsesEnvelope(reference.IsGrass, in _grassDistanceEnvelope),
            usesTallGrassWind,
            usesTallGrassWind ? FnvTallGrassWind.SanitizeWaveMultiplier(reference.GrassWaveMultiplier) : 0f,
            externalEmittanceFormId,
            (uint)MathF.Round(sub.TextureState.Z),
            BitConverter.SingleToInt32Bits(sub.EffectiveSpecular.W));
        return _opaqueRoutes.GetOrCreate(
            sub, in route, (Renderer: this, Build: state),
            static (material, key, context) => context.Renderer.CreateOpaqueBatch(context.Build, material, key));
    }

    private OpaqueBatchState CreateOpaqueBatch(
        BatchBuildState state,
        CachedSubmesh12 sub,
        ReferenceOpaqueBatchRoute route)
    {
        var externalEmittanceFormId = route.ExternalEmittanceFormId;
        var pso = ResolveOpaquePipeline(
            sub, route.IsGrass, externalEmittanceFormId, out var usesModernStandardShader);
        if (route.InstancedBlendGrass)
        {
            pso = _pipelines.GetBlendDepthWritePipeline(
                sub.SrcBlendMode,
                sub.DstBlendMode,
                sub.DoubleSided,
                decal: false,
                grassRoute: true,
                depthTestOff: false,
                instancedGrass: true);
            usesModernStandardShader = false;
        }
        else if (route.IsGrass && sub.AlphaTest && !sub.IsDecal)
        {
            pso = _pipelines.GetGrassCutoutPso(sub.DoubleSided);
            usesModernStandardShader = false;
        }

        return state.Target.OpaqueBatches.GetOrCreate(
            sub, pso, route.UsesGrassDistanceEnvelope, route.UsesTallGrassWind, route.GrassWaveMultiplier,
            usesModernStandardShader, externalEmittanceFormId);
    }

    private ID3D12PipelineState ResolveOpaquePipeline(
        CachedSubmesh12 sub,
        bool isScatteredGrass,
        uint externalEmittanceFormId,
        out bool usesModernStandardShader)
    {
        var facts = new ModernStandardOpaqueShaderFacts(
            Game: _renderCache?.Game ?? Core.Games.BethesdaGame.Unknown,
            HeatmapEnabled: _formIdHeatmapEnabled,
            IsScatteredGrass: isScatteredGrass,
            AlphaBlend: sub.AlphaBlend,
            IsDecal: sub.IsDecal,
            IsEmissive: sub.IsEmissive,
            IsLighting30: sub.IsLighting30,
            HasLighting30GlowMap: sub.Lighting30GlowMap is not null,
            HasEffectFalloff: sub.HasEffectFalloff || sub.HasHairLight,
            IsEffectTintNeutral: sub.EffectTint == Vector3.One &&
                                 (!sub.UsesExternalEmittance || externalEmittanceFormId == 0),
            HasSoftParticle: sub.SoftParticle.Enabled,
            IsBillboard: sub.IsBillboard,
            IsLeafBillboard: sub.IsLeafBillboard,
            IsTallGrass: sub.IsTallGrass,
            IsParticle: sub.ParticleCenters is not null || sub.LiveParticles is not null,
            HasRuntimeSpeedTreeLod: sub.SpeedTreeLod is not null,
            HasClassicBasicShader: sub.ClassicBasicShaderMode != FnvClassicBasicShaderMode.None,
            HasClassicEnvironmentMap:
                sub.ClassicEnvMap is not null ||
                sub.ClassicEnvMask is not null ||
                sub.ClassicEnvMapUsesWindowReflection ||
                sub.ClassicEnvMapIsSphereMap,
            HasClassicParallax: sub.ClassicParallaxHeightMap is not null,
            HasGradientMap: sub.GradientMap is not null,
            StarfieldMaterialPath: sub.StarfieldMaterialPath,
            HasDerivedStarfieldNormal: sub.HasDerivedStarfieldNormal,
            TextureFeatureMask: (uint)MathF.Round(sub.TextureState.Z),
            HasBump: sub.HasBump,
            HasSpecularMap: sub.SpecularMap is not null,
            SpecularExponent: sub.EffectiveSpecular.W,
            ModernEnvironmentMapDeclared: sub.EnvMap is not null,
            ModernEnvironmentMapScale: sub.EnvMapScale,
            WrapTextureU: !sub.ClampTextureU,
            WrapTextureV: !sub.ClampTextureV,
            AlphaTestEnabled: sub.AlphaState.Y >= 0f,
            AlphaTestFunction: sub.AlphaTestFunction,
            DoubleSided: sub.DoubleSided);
        var variant = ModernStandardOpaqueShaderPolicy.Resolve(in facts);
        if (TryResolveStarfieldDiffuseLitVariant(variant, out var alphaGreater, out var doubleSided) &&
            _pipelines.TryGetStarfieldDiffuseLitPso(alphaGreater, doubleSided, out var starfieldPso))
        {
            // The frozen packet snapshots this route's bindless diffuse/normal descriptors and draw
            // constants. Mark the route specialized so the packet resource policy applies once all
            // resources are terminal.
            usesModernStandardShader = true;
            return starfieldPso!;
        }

        usesModernStandardShader = false;
        return (sub.DoubleSided, sub.IsDecal) switch
        {
            (true, true) => _pipelines.OpaqueDoubleDecalPso,
            (true, false) => _pipelines.OpaqueDoublePso,
            (false, true) => _pipelines.OpaqueBackDecalPso,
            (false, false) => _pipelines.OpaqueBackPso
        };
    }

    private static bool TryResolveStarfieldDiffuseLitVariant(
        ModernStandardOpaqueShaderVariant variant,
        out bool alphaGreater,
        out bool doubleSided)
    {
        (alphaGreater, doubleSided) = variant switch
        {
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque => (false, false),
            ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedOpaque => (false, true),
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedGreaterCutout => (true, false),
            ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedGreaterCutout => (true, true),
            _ => (false, false)
        };
        return variant is
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque or
            ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedOpaque or
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedGreaterCutout or
            ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedGreaterCutout;
    }

    /// <summary>
    ///     SF-LAYERS Part B (N3, item 17): gives this frame's Starfield layer stacks their record indices, in
    ///     first-draw order over the active batches drawn by the Starfield diffuse-lit family, and binds root slot
    ///     13 (<see cref="GpuRootSignature12.Slots.StarfieldLayerStacksSrv" />) before the packet decision and the
    ///     first opaque draw, to the 448-byte zero record alone when no stack draws (to this frame's per-frame constant
    ///     buffer, which no draw reads, when the ring cannot hold even that). Heatmap frames draw no stack.
    /// </summary>
    private void BeginStarfieldLayerStacks(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        IReadOnlyList<OpaqueBatchState> activeBatches)
    {
        _starfieldStacks.Begin(frameIndex);
        if (_renderCache?.Game == BethesdaGame.Starfield && !_frameHeatmapActive)
        {
            for (var batchIndex = 0; batchIndex < activeBatches.Count; batchIndex++)
            {
                var batchState = activeBatches[batchIndex];
                // A batch of shadow-only instances takes an index too while the shadow capture is armed, so a
                // stack-only submesh casts from its off-screen instances as well (its shadow tail is skipped
                // without an index).
                if ((batchState.Instances.Count == 0 &&
                     (!_shadowCaptureArmed || batchState.ShadowOnlyInstances.Count == 0)) ||
                    batchState.Submesh.OwnerMesh is { IsDisposed: true } ||
                    !IsStarfieldLayerStackPso(batchState.Pso))
                {
                    continue;
                }

                _starfieldStacks.Add(batchState.Submesh, frameDrawsStacks: true);
            }
        }

        _starfieldStacks.Bind(cmd, _ringBuffer, _deferredPerFrameCbvAddress);
        LastStats.ReferenceStarfieldStacks = _starfieldStacks.LastStackCount;
        LastStats.ReferenceStarfieldStacksTruncated = _starfieldStacks.LastTruncatedCount;
    }

    /// <summary>
    ///     The stack record index a batch draws with this frame (<c>uSoftParticle.y</c>): its submesh's index when the
    ///     batch goes through the Starfield diffuse-lit family, else 0 (B17's fallback, or nothing for a stack-only
    ///     submesh).
    /// </summary>
    private int ResolveStarfieldStackIndex(OpaqueBatchState batchState)
    {
        return IsStarfieldLayerStackPso(batchState.Pso) ? _starfieldStacks.IndexOf(batchState.Submesh) : 0;
    }

    /// <summary>True for the four Starfield diffuse-lit family PSOs, the only ones that read a stack record.</summary>
    private bool IsStarfieldLayerStackPso(ID3D12PipelineState pso)
    {
        return IsStarfieldDiffuseLitPso(pso, alphaGreater: false, doubleSided: false) ||
               IsStarfieldDiffuseLitPso(pso, alphaGreater: false, doubleSided: true) ||
               IsStarfieldDiffuseLitPso(pso, alphaGreater: true, doubleSided: false) ||
               IsStarfieldDiffuseLitPso(pso, alphaGreater: true, doubleSided: true);
    }

    private bool IsStarfieldDiffuseLitPso(ID3D12PipelineState pso, bool alphaGreater, bool doubleSided)
    {
        return _pipelines.TryGetStarfieldDiffuseLitPso(alphaGreater, doubleSided, out var family) &&
               ReferenceEquals(family, pso);
    }

    private void ObserveBatchBuildActivity(BatchBuildState state)
    {
        state.ObservedFrames++;
        state.SawGpuUpload |= _meshCache.FrameGpuUploads != 0;
        _batchContentDirtyPending |= _meshCache.FrameGpuUploads != 0;
        state.SawNonQuietActivity |=
            state.TexturePending != 0
            || _meshCache.FrameGpuUploads != 0
            || _meshCache.FrameCacheMisses != 0
            || _meshCache.FrameDecodeRequests != 0
            || _meshCache.FrameDecodeStarts != 0
            || _meshCache.FrameActiveDecodes != 0;
    }

    private bool TryCompleteSynchronousBatchBuild(
        BatchReuseBlocker trigger,
        Vector3 renderOrigin,
        bool widened,
        ID3D12GraphicsCommandList commandList,
        float cylinderX,
        float cylinderY,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        ref int uploadBudget,
        ref double meshResolveMs,
        ref double instanceBucketingMs,
        ref double batchFinalizeMs,
        out BatchBuildState? completed)
    {
        // The first pass after a staged eviction warms/touches the working set. A second pass is then
        // normally generation-stable; keep one final retry for an unusually dense insertion wave.
        const int maximumAttempts = 3;
        for (var attempt = 0; attempt < maximumAttempts; attempt++)
        {
            var state = StartBatchBuild(
                trigger,
                renderOrigin,
                widened,
                cameraPosition,
                cameraForward);
            var result = AdvanceBatchBuild(
                state,
                commandList,
                budgeted: false,
                retryDeferredUploads: false,
                sliceStartedTimestamp: 0,
                cylinderX,
                cylinderY,
                cameraPosition,
                cameraForward,
                ref uploadBudget,
                ref meshResolveMs,
                ref instanceBucketingMs,
                ref batchFinalizeMs);
            ObserveBatchBuildActivity(state);
            if (result == BatchBuildAdvanceResult.Complete)
            {
                completed = state;
                return true;
            }
        }

        completed = null;
        return false;
    }

    private void PublishBatchBuild(
        BatchBuildState state,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 renderOrigin,
        ref double blendedRefreshMs)
    {
        try
        {
            if (state.StartEvictionGeneration != _meshCache.EvictionGeneration ||
                state.CullEpoch != _cullEpoch ||
                state.InvalidationGeneration != _batchInvalidationGeneration ||
                state.RenderOrigin != renderOrigin ||
                state.StreamActive != _transparencyStreamActive)
            {
                throw new InvalidOperationException("Attempted to publish an invalidated reference batch build.");
            }

            // The build placed every draw for this render origin (checked above) through the helper a refresh
            // uses, so only the camera- and clock-dependent draws need this frame's placement, unless a recorded
            // mesh bound changed while the set was staged.
            var refreshStarted = StartTiming();
            RefreshBlendedDraws(
                state.Target,
                cameraPosition,
                cameraForward,
                renderOrigin,
                refreshAll: state.MeshBoundsChangeGeneration != _meshBoundsChangeGeneration);
            blendedRefreshMs += ElapsedMilliseconds(refreshStarted);

            foreach (var (mesh, distanceSquared) in state.PendingSkinnerRegistrations)
            {
                _skinner.Register(mesh, distanceSquared);
            }

            var sameSurvivorGeneration = _lastBuildValid && state.CullEpoch == _lastBuildCullEpoch;
            var contentChanged = _batchContentDirtyPending
                                 || state.SawGpuUpload
                                 || _lastBuildEvictionGen != _meshCache.EvictionGeneration
                                 || (sameSurvivorGeneration &&
                                     (state.ContentFingerprint != _lastBuildContentFingerprint
                                      || state.DrawableSubmeshPlacements != _lastBuildDrawableSubmeshPlacements));

            state.Target.CascadeFit = SnapshotCascadeFit(state.CascadeFit);

            // Publication identity always advances below, so the current packet can never match again.
            // Retire it at the invalidation seam instead of retaining its upload resource, tail snapshots,
            // and old batch graph indefinitely while a moving camera prevents a replacement debounce.
            RetireOpaqueSubmissionPacket();
            var oldPublished = _publishedBatchSet;
            _publishedBatchSet = state.Target;
            _stagingBatchSet = oldPublished;
            oldPublished.ReleaseMeshSnapshots();
            unchecked
            {
                _publishedBatchIdentity++;
                _publishedBatchGeneration++;
            }
            _blendedStatic?.AdvancePublication();

            _lastFrameMissingMeshPaths.Clear();
            _lastFrameMissingMeshPaths.AddRange(state.Target.MissingPaths);

            var buildQuiet = !state.SawNonQuietActivity
                             && state.TexturePending == 0
                             && _meshCache.PendingDecodeCount == 0
                             && _meshCache.FrameActiveDecodes == 0;
            _quietBuildStreak = buildQuiet
                ? _quietBuildStreak + Math.Max(state.ObservedFrames, 1)
                : 0;
            if (contentChanged)
            {
                unchecked { BatchContentVersion++; }
            }
            _batchContentDirtyPending = false;

            var missingPopulationStable =
                state.MainMissing == _lastBuildMissing &&
                state.ShadowMissing == _lastBuildShadowMissing;
            _missingStallStreak = missingPopulationStable ? _missingStallStreak + 1 : 0;
            _lastBuildValid = true;
            _framesSinceBuild = 0;
            _lastBuildCullEpoch = state.CullEpoch;
            _lastBuildRenderOrigin = state.RenderOrigin;
            _lastBuildEvictionGen = _meshCache.EvictionGeneration;
            _lastBuildQuiesced = _quietBuildStreak >= QuietBuildStreakFrames;
            _lastBuildStreamActive = state.StreamActive;
            _lastBuildDrawn = state.Drawn;
            _lastBuildMissing = state.MainMissing;
            _lastBuildShadowMissing = state.ShadowMissing;
            _lastBuildTexturePending = state.TexturePending;
            _lastBuildDrawableSubmeshPlacements = state.DrawableSubmeshPlacements;
            _lastBuildContentFingerprint = state.ContentFingerprint;
            _batchesWidened = state.Widened;
            // The envelope this set is a superset for, with the Z extent of the survivors it was built from. The
            // epoch check at the top proves the cull cache is this build's cull, so its lead-shifted centre and its
            // cone are that envelope. An exact build keeps no record.
            _poseRefresh.Publish(
                state.Widened && _cullCachePose is { } publishedPose
                    ? new ReferencePoseRefreshState.PublishedPose(
                        _cullCachePosition,
                        publishedPose.Forward,
                        _cullCacheForwardCos,
                        publishedPose.FovYRadians,
                        publishedPose.Aspect,
                        _cullCacheRadius,
                        state.SurvivorZExtent.Extent)
                    : null,
                state.Trigger == BatchReuseBlocker.PoseRefresh,
                Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
            state.Phase = BatchBuildPhase.Complete;
        }
        catch
        {
            // An interrupted cursor cannot resume after its borrowed mesh set has been retired.
            if (ReferenceEquals(_batchBuildState, state)) { _batchBuildState = null; }
            if (!ReferenceEquals(state.Target, _publishedBatchSet)) { state.Target.ReleaseMeshSnapshots(); }
            throw;
        }
    }

    private void ClearPublishedBatchSnapshotAfterEviction()
    {
        RetireOpaqueSubmissionPacket();
        DiscardBatchBuild();
        _stagingBatchSet.ReleaseMeshSnapshots();
        _publishedBatchSet.ReleaseMeshSnapshots();
        _publishedBatchSet.OpaqueBatches.Begin();
        _publishedBatchSet.ClearBlendedDraws();
        ClearBlendedStaticConstants();
        _publishedBatchSet.CascadeFit = null;
        _lastFrameMissingMeshPaths.Clear();
        _lastBuildValid = false;
        _lastBuildDrawn = 0;
        _lastBuildMissing = 0;
        _lastBuildShadowMissing = 0;
        _lastBuildTexturePending = 0;
        _lastBuildDrawableSubmeshPlacements = 0;
        _batchesWidened = false;
        _poseRefresh.ClearPublished();
        unchecked
        {
            _publishedBatchIdentity++;
            _publishedBatchGeneration++;
        }
        unchecked { BatchContentVersion++; }
    }

    private static int BatchBuildProcessed(BatchBuildState state)
    {
        return state.ResetProcessed
               + state.ReferenceIndex
               + state.ShadowIndex
               + Math.Max(state.SortIndex, 0)
               + (state.SortIndex >= 0 ? 1 : 0);
    }

    private int BatchBuildTotal(BatchBuildState state)
    {
        return state.ResetTotal
               + _cachedCullSurvivors.Count
               + _cachedShadowOnlyCasters.Count
               + state.Target.OpaqueBatches.ActiveBatches.Count
               + 1;
    }

    private (
        Vector3 Anchor,
        Vector3 SunDirection,
        float[] Radii,
        float[] Snaps,
        float SceneZSpan)? SnapshotCascadeFitForBuild(
        bool widened,
        Span<float> casterReaches,
        (float Min, float Max)? buildZExtent)
    {
        var snapshot = SnapshotCascadeFit(_cascadeFit);
        if (snapshot is not { } fit)
        {
            return null;
        }

        if (widened && _cullCacheCascadeAnchorXY is { } cullAnchor)
        {
            // Classify around the envelope centre (lead-shifted at the cull; the cull cache is this build's cull
            // while it is staged) and with THIS build's survivor Z band. The host's fit describes the drawn set,
            // which during a staged refresh is the older cull; after this build publishes the host derives its fit
            // from the same band, and the camera stays within the envelope of this centre on every axis, so
            // CascadeFitsCompatible holds.
            var centreZ = _cullCachePosition.Z;
            var anchorZ = buildZExtent is { } band ? Math.Clamp(centreZ, band.Min, band.Max) : centreZ;
            var sceneZSpan = buildZExtent is { } span ? MathF.Max(span.Max - span.Min, 0f) : 0f;
            fit = (new Vector3(cullAnchor.X, cullAnchor.Y, anchorZ), fit.SunDirection, fit.Radii, fit.Snaps,
                sceneZSpan);
        }

        if (ShadowCascadeCullEnabled)
        {
            // Both caster lists use this same fit, even when the build spans several frames. The reach comes from the
            // same rule the host's frustum fit calls (RecordSunShadowPass), with the same three inputs.
            var count = Math.Min(fit.Radii.Length, casterReaches.Length);
            for (var cascade = 0; cascade < count; cascade++)
            {
                casterReaches[cascade] = ShadowCasterReachRule.Reach(
                    fit.SunDirection, fit.Radii[cascade], fit.SceneZSpan);
            }
        }

        return fit;
    }

    private static (
        Vector3 Anchor,
        Vector3 SunDirection,
        float[] Radii,
        float[] Snaps,
        float SceneZSpan)? SnapshotCascadeFit(
        (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? fit)
    {
        return fit is not { } value
            ? null
            : (value.Anchor, value.SunDirection, value.Radii.ToArray(), value.Snaps.ToArray(), value.SceneZSpan);
    }

    private static bool CascadeFitsCompatible(
        (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? left,
        (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? right)
    {
        if (left.HasValue != right.HasValue)
        {
            return false;
        }
        if (left is not { } a || right is not { } b)
        {
            return true;
        }

        // ClassifyCascade deliberately expands every fitted volume by this exact anchor-drift
        // allowance. Requiring raw-float anchor equality would make a multi-frame build restart on
        // every walking/orbit frame and could prevent publication forever. Direction and ladder
        // geometry have no corresponding envelope, so those remain exact hard keys.
        var anchorDelta = a.Anchor - b.Anchor;
        var anchorCompatible = anchorDelta.LengthSquared() <=
                               CullPositionSlack * CullPositionSlack * 3.0001f;
        return anchorCompatible
               && a.SunDirection.Equals(b.SunDirection)
               && a.SceneZSpan.Equals(b.SceneZSpan)
               && a.Radii.AsSpan().SequenceEqual(b.Radii)
               && a.Snaps.AsSpan().SequenceEqual(b.Snaps);
    }

    /// <summary>
    ///     3D-8: draws the blended (transparent) reference submeshes accumulated by the most recent
    ///     <see cref="Render(Matrix4x4, VisibilityCylinder, bool, Matrix4x4?, Vector3, CullCameraPose?, Vector3?, Vector3?, bool, bool, int, Vector3?)" /> with <c>deferBlended: true</c>. Called AFTER the water pass so water
    ///     never paints over transparent meshes. The water pass rebinds <c>PerFrameCbv</c> to its own
    ///     uniforms (and may change topology), so this re-establishes the reference per-frame state
    ///     before issuing the blended draws. With a scene-depth SRV the host leaves the DSV unbound;
    ///     the shader reproduces reversed-Z opaque occlusion and feathers only eligible effects.
    ///     Otherwise the established hardware-depth PSO remains active.
    /// </summary>
    public void RenderBlendedDeferred()
    {
        // No split this frame: make that legible instead of leaving the previous frame's numbers
        // standing. A stale non-zero count here is exactly what disguised the below-water split
        // being disabled outdoors for a whole round of testing.
        ResetBelowWaterPartitionTelemetry();
        RenderBlendedDeferredCore(DeferredWaterPartition.All, probe: null, cameraZ: 0f, allowSceneDepth: true);
    }

    /// <summary>
    ///     Blended submeshes classified as wholly below the water surface by the most recent
    ///     below-water partition, alongside the candidate total and a representative surface height.
    ///     Surfaced in the HUD and the capture telemetry so "are submerged decals actually being
    ///     reordered?" is a readable number rather than a pixel-level judgement call. Reset whenever a
    ///     frame does not partition, so zero always means "not splitting".
    /// </summary>
    public int LastBelowWaterBlendedDraws { get; private set; }

    /// <inheritdoc cref="LastBelowWaterBlendedDraws" />
    public int LastPartitionedBlendedCandidates { get; private set; }

    /// <inheritdoc cref="LastBelowWaterBlendedDraws" />
    public float LastBelowWaterPartitionPlane { get; private set; }

    /// <summary>
    ///     Blended draws classified as wholly above every queued water surface by the most recent
    ///     above-all-water partition — the draws issued after the final water drain so no surface
    ///     can composite over them. Zero always means "not splitting", same discipline as the
    ///     below-water pair.
    /// </summary>
    public int LastAboveWaterBlendedDraws { get; private set; }

    private void ResetBelowWaterPartitionTelemetry()
    {
        LastBelowWaterBlendedDraws = 0;
        LastPartitionedBlendedCandidates = 0;
        LastBelowWaterPartitionPlane = float.NaN;
        LastAboveWaterBlendedDraws = 0;
    }

    /// <summary>
    ///     Draws only translucent geometry lying wholly below the water surface local to its own XY.
    ///     The host invokes this before the water pass so underwater decals and effects end up beneath
    ///     the surface — water writes no depth, so anything issued afterwards composites on top of it
    ///     regardless of where it sits in the world. Scene-depth sampling is deliberately disabled
    ///     here because the depth resource is still in its ordinary writable state.
    /// </summary>
    public void RenderBlendedDeferredBelowWater(IWaterHeightProbe probe, float cameraZ) =>
        RenderBlendedDeferredCore(
            DeferredWaterPartition.WhollyBelow,
            probe,
            cameraZ,
            allowSceneDepth: false,
            // Explicit, not defaulted: NaN keeps the above-all-water class EMPTY on the legacy
            // split path, so NotWhollyBelow retains its full legacy meaning (below vs the rest).
            // A finite plane here would silently drop the wholly-above draws from the post-water
            // pass that this path never issues. IsWhollyAboveAllWater pins NaN => false.
            maxQueuedWaterHeight: float.NaN);

    /// <summary>Draws the complementary intersecting/above-water translucent partition.</summary>
    public void RenderBlendedDeferredAtOrAboveWater(IWaterHeightProbe probe, float cameraZ) =>
        RenderBlendedDeferredCore(
            DeferredWaterPartition.NotWhollyBelow,
            probe,
            cameraZ,
            allowSceneDepth: true,
            // Same invariant as the below-water leg: the legacy split has no post-water
            // above-all-water pass, so the class must stay empty or these draws vanish.
            maxQueuedWaterHeight: float.NaN);

    // Set per frame by the host BEFORE Render: this frame's blended routing target. Deliberately
    // per-frame rather than the static env switch — a non-streaming frame (other game, no visible
    // FNV cell water) must keep the legacy hoisted depth-writing path.
    private bool _transparencyStreamActive;

    /// <summary>Tells the next <c>Render</c> whether this frame's transparency draws through the
    /// unified stream (see <see cref="RenderBlendedDeferredUnified" />).</summary>
    public void SetTransparencyStreamActive(bool active) => _transparencyStreamActive = active;

    /// <summary>
    ///     Unified transparency stream: draws the deferred blended submeshes back-to-front while
    ///     interleaving the water renderer's queued batches at their depths (the host drains the
    ///     remaining nearer water afterwards). Scene depth is the post-opaque snapshot, so soft
    ///     particles work across the whole stream while the live DSV stays writable for
    ///     depth-writing blends.
    ///     <para>
    ///         <paramref name="probe" /> restricts the stream to draws NOT wholly below the water
    ///         surface; the host draws the submerged complement through
    ///         <see cref="RenderBlendedDeferredBelowWater" /> beforehand. The global depth sort alone
    ///         cannot order those: water is queued per CELL, so its sort key is a 4096-unit quad's
    ///         CENTROID, and any submerged decal sitting in the near half of its own cell sorts
    ///         nearer than the surface above it and composites on top. That is exactly the residual
    ///         "decals underwater render above it, but not at all angles" — the submerged/above split
    ///         is a classification, not a distance, so it has to stay one.
    ///     </para>
    /// </summary>
    public void RenderBlendedDeferredUnified(
        ITransparencyInterleave interleave, IWaterHeightProbe? probe = null, float cameraZ = 0f,
        float maxQueuedWaterHeight = float.NaN)
    {
        // No probe = no split this frame. Clear the counters rather than leaving the previous
        // frame's standing, for the same reason RenderBlendedDeferred does: a stale non-zero is
        // what once disguised the below-water split being off outdoors for a whole test round.
        if (probe is null) ResetBelowWaterPartitionTelemetry();

        // Address 0 = the opaque pass skipped this frame (ring exhaustion) — nothing valid to bind.
        // The HOST still drains the water queue afterwards, so water survives such a frame.
        if (_blendedDraws.Count == 0 || _deferredPerFrameCbvAddress == 0) return;
        var cmd = _recorder.CommandList;

        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, _deferredPerFrameCbvAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        ID3D12PipelineState? currentPso = null;
        double cbUpdateMs = 0;
        var submeshDraws = 0;
        var sceneDepthSampled = _deferredSceneDepthIndex != NoSceneDepth;
        var submissionStarted = StartTiming();
        DrawBlended(
            cmd, _deferredFrameIndex, sceneDepthSampled,
            ref currentPso, ref cbUpdateMs, ref submeshDraws,
            probe is null ? DeferredWaterPartition.All : DeferredWaterPartition.NotWhollyBelow,
            probe, cameraZ, maxQueuedWaterHeight,
            interleave);
        LastStats.ReferenceBlendedSubmissionMilliseconds += ElapsedMilliseconds(submissionStarted);

        LastStats.ReferenceSubmeshDraws += submeshDraws;
        LastStats.ReferenceCbUpdateMilliseconds += cbUpdateMs;
    }

    /// <summary>
    ///     Draws the blended partition no queued water surface can occlude (bounds bottom and
    ///     camera both above this frame's highest queued surface). The host issues this AFTER the
    ///     unified stream and the final water drain: those draws are always in front of every
    ///     surface, and water writes no depth, so a surface issued after them composites on top —
    ///     the exact "cell water renders over smoke standing above it" defect. Pass the SAME
    ///     <paramref name="maxQueuedWaterHeight" /> the unified call used so the two partitions
    ///     stay complementary within the frame.
    /// </summary>
    public void RenderBlendedDeferredAboveAllWater(
        IWaterHeightProbe probe, float cameraZ, float maxQueuedWaterHeight) =>
        RenderBlendedDeferredCore(
            DeferredWaterPartition.WhollyAboveAllWater,
            probe,
            cameraZ,
            allowSceneDepth: true,
            maxQueuedWaterHeight);

    private void RenderBlendedDeferredCore(
        DeferredWaterPartition waterPartition,
        IWaterHeightProbe? probe,
        float cameraZ,
        bool allowSceneDepth,
        float maxQueuedWaterHeight = float.NaN)
    {
        // Address 0 = the opaque pass skipped this frame (ring exhaustion) — nothing valid to bind.
        if (_blendedDraws.Count == 0 || _deferredPerFrameCbvAddress == 0) return;
        var cmd = _recorder.CommandList;

        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, _deferredPerFrameCbvAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        ID3D12PipelineState? currentPso = null;
        double cbUpdateMs = 0;
        var submeshDraws = 0;
        var sceneDepthSampled = allowSceneDepth && _deferredSceneDepthIndex != NoSceneDepth;
        var submissionStarted = StartTiming();
        DrawBlended(
            cmd, _deferredFrameIndex, sceneDepthSampled,
            ref currentPso, ref cbUpdateMs, ref submeshDraws,
            waterPartition, probe, cameraZ, maxQueuedWaterHeight);
        LastStats.ReferenceBlendedSubmissionMilliseconds += ElapsedMilliseconds(submissionStarted);

        LastStats.ReferenceSubmeshDraws += submeshDraws;
        LastStats.ReferenceCbUpdateMilliseconds += cbUpdateMs;
    }

    // The shadow VS's PerFrame ABI lives in ReferenceRendererConstants12 as
    // InstancedShadowPerFrameConstants, so platform-neutral tests can reflect its exact layout —
    // the field ORDER is what keeps uWindMatrices at the same offset in both shader variants.

    /// <summary>
    ///     The wind rig this frame's draws were built against. The shadow replay MUST use the same
    ///     one as the main pass or the caster and the visible geometry sway out of step, which is the
    ///     defect the shared cbuffer layout exists to prevent.
    /// </summary>
    private Core.Formats.SpeedTree.SpeedTreeWindRig FrameWindRig =>
        _captureWindActive ? _captureWindRig : _windRig;

    /// <summary>
    ///     Replays this frame's captured opaque draws into the (already bound) shadow-map depth
    ///     target from the light's view. The host binds the shadow DSV/viewport first
    ///     (<c>ShadowMapRenderer12.BeginRender</c>); this method only sets its own per-frame CB
    ///     (the light viewProj + leaf-card basis at b0), the depth-only PSOs, and each draw's
    ///     captured InstanceDraw-CB / instance-SRV addresses — all frame-local ring allocations,
    ///     so it MUST run in the same host frame that captured them (see
    ///     <see cref="ArmShadowCapture" />).
    ///     Returns true only when at least one post-cascade-filter draw was submitted. See
    ///     <see cref="LastShadowReplayCompleted" /> to distinguish an authoritative empty cascade
    ///     from a replay that could not run.
    /// </summary>
    /// <param name="cascadeIndex">
    ///     Which cascade is being filled. Each captured draw carries a per-cascade instance count (a
    ///     prefix into its cascade-ordered block), so a near cascade submits only the casters that can
    ///     actually reach it instead of the whole scene.
    /// </param>
    /// <param name="casters">
    ///     Which side of <see cref="ShadowCasterMotionPolicy" /> to submit: a near cascade with a static cache
    ///     replays the static set into the cache and the dynamic set over its copy.
    /// </param>
    /// <param name="slice">
    ///     For a refit spread over several frames, the share of the casters this frame draws (by owner mesh); the
    ///     default is every caster.
    /// </param>
    public bool RenderShadowDepth(
        in SunShadowMath.LightFrustum frustum, int cascadeIndex = 0, ShadowCasterSet casters = ShadowCasterSet.All,
        ShadowSlice slice = default)
    {
        _shadowCaptureArmed = false;
        LastShadowSubmittedDrawCount = 0;
        LastShadowSubmittedInstanceCount = 0;
        LastShadowOmittedSplineDrawCount = 0;
        LastShadowOmittedSplineInstanceCount = 0;
        LastShadowSubmittedSplineDrawCount = 0;
        LastShadowSubmittedSplineInstanceCount = 0;
        LastShadowReplayCompleted = false;
        if (!_recorder.IsRecording) { return false; }
        if (_shadowDraws.Count == 0)
        {
            LastShadowReplayCompleted = true;
            return false;
        }
        if (_capturedRecordingGeneration != _recorder.RecordingGeneration) { return false; }

        // Avoid consuming ring space when captured batches exist but this cascade's fitted box
        // contains none of their instances. This is an authoritative empty result, not a failure.
        var hasCascadeInstances = false;
        foreach (var draw in _shadowDraws)
        {
            if (draw.OwnerMesh is { IsDisposed: true }) { continue; }
            if (!ShadowCasterMotionPolicy.Includes(casters, draw.IsDynamic)) { continue; }
            if (!slice.Includes(draw.OwnerMesh)) { continue; }
            var cascadeInstances = ShadowCascadeSubmissionPolicy.ClampInstanceCount(
                draw.DrawCount, draw.Cascades[cascadeIndex]);
            if (cascadeInstances <= 0) continue;
            if (Fo4SplineShadowDiagnosticPolicy.ShouldOmit(_omitFo4SplineShadows, draw.IsFo4BendableSpline))
            {
                LastShadowOmittedSplineDrawCount++;
                LastShadowOmittedSplineInstanceCount += cascadeInstances;
                continue;
            }

            // Keep scanning to count every omitted positive prefix, even when this cascade has
            // other casters. An all-omitted cascade remains an authoritative empty replay.
            hasCascadeInstances = true;
            if (!_omitFo4SplineShadows)
            {
                break; // preserve the ordinary replay's first-positive-prefix fast path
            }
        }

        if (!hasCascadeInstances)
        {
            LastShadowReplayCompleted = true;
            return false;
        }

        var cmd = _recorder.CommandList;
        if (!_ringBuffer.TryAllocate(
                _recorder.FrameIndex, InstancedShadowPerFrameConstants.ByteSize, out var perFrameAlloc,
                GpuRingBuffer12.CbAlignment))
        {
            return false; // the host disables this cleared cascade and falls through to a farther map
        }

        unsafe
        {
            // Same wind rig the main pass used this frame (FrameWindRig), so the caster deforms
            // exactly like the geometry it is casting for. Uploading these is what the corrected
            // cbuffer layout unlocked — the wind terms were previously preprocessed out of the
            // shadow VS because they fell outside a 96-byte allocation.
            var windRig = FrameWindRig;
            var constants = new InstancedShadowPerFrameConstants
            {
                ViewProj = frustum.ViewProj,
                CardRight = new Vector4(frustum.CardRight, 0f),
                CardUp = new Vector4(frustum.CardUp, 0f),
            };
            for (var w = 0; w < 4; w++)
            {
                constants.WindMatrices[w] = windRig.WindMatrix(w);
            }

            *(InstancedShadowPerFrameConstants*)perFrameAlloc.CpuPtr = constants;
        }
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        ID3D12PipelineState? currentPso = null;
        ulong currentInstanceAddress = 0;
        // Position-only casters first, then the other opaque ones, then the alpha-tested ones: early depth then rejects
        // hidden alpha-tested fragments and the pipeline changes twice. Reversed-Z depth keeps the nearest fragment in
        // any order, and every pipeline shares one rasterizer and bias, so the map is the same.
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var draw in _shadowDraws)
            {
                if (ShadowDrawPass(in draw) != pass) { continue; }
                if (draw.OwnerMesh is { IsDisposed: true }) { continue; }
                if (!ShadowCasterMotionPolicy.Includes(casters, draw.IsDynamic)) { continue; }
                if (!slice.Includes(draw.OwnerMesh)) { continue; }
                // Tested BEFORE any state binding: a batch that cannot reach this cascade should cost
                // nothing at all, not a PSO/SRV/CB/IA setup followed by a zero-instance draw.
                var cascadeInstances = ShadowCascadeSubmissionPolicy.ClampInstanceCount(
                    draw.DrawCount, draw.Cascades[cascadeIndex]);
                if (cascadeInstances <= 0)
                {
                    continue;
                }

                if (Fo4SplineShadowDiagnosticPolicy.ShouldOmit(_omitFo4SplineShadows, draw.IsFo4BendableSpline))
                {
                    continue;
                }

                var pso = ShadowPipelineFor(in draw);
                if (!ReferenceEquals(currentPso, pso))
                {
                    cmd.SetPipelineState(pso);
                    currentPso = pso;
                }

                if (draw.InstanceSrvAddress != currentInstanceAddress)
                {
                    cmd.SetGraphicsRootShaderResourceView(
                        (uint)GpuRootSignature12.Slots.ReferenceInstanceSrv, draw.InstanceSrvAddress);
                    currentInstanceAddress = draw.InstanceSrvAddress;
                }

                cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, draw.PerDrawCbAddress);
                cmd.IASetVertexBuffers(0, draw.VertexBufferView);
                cmd.IASetIndexBuffer(draw.IndexBufferView);
                cmd.DrawIndexedInstanced((uint)draw.IndexCount, (uint)cascadeInstances, 0, 0, 0);
                LastShadowSubmittedDrawCount++;
                LastShadowSubmittedInstanceCount += cascadeInstances;
                LastStats.AddReferenceShadowTriangles(cascadeIndex, (long)(draw.IndexCount / 3) * cascadeInstances);
                if (draw.IsFo4BendableSpline)
                {
                    LastShadowSubmittedSplineDrawCount++;
                    LastShadowSubmittedSplineInstanceCount += cascadeInstances;
                }
                if (draw.UsesTallGrassWind)
                {
                    LastStats.ReferenceTallGrassShadowDraws++;
                    LastStats.ReferenceTallGrassShadowInstances += cascadeInstances;
                }
            }
        }

        LastShadowReplayCompleted = true;
        return LastShadowSubmittedDrawCount > 0;
    }

    /// <summary>
    ///     True when this frame's captured casters of <paramref name="casters" /> put at least one instance into
    ///     cascade <paramref name="cascadeIndex" /> that <see cref="RenderShadowDepth" /> would submit. Lets the host
    ///     leave a near cascade untouched when nothing in it moves and its map already equals its static cache.
    /// </summary>
    public bool HasShadowCasters(int cascadeIndex, ShadowCasterSet casters)
    {
        foreach (var draw in _shadowDraws)
        {
            if (SubmitsShadowCaster(draw, cascadeIndex, casters))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     How many of this frame's captured draws of <paramref name="casters" /> a whole replay of cascade
    ///     <paramref name="cascadeIndex" /> would submit: the measure a refit is sliced by
    ///     (<see cref="ShadowRefitSlicePolicy" />).
    /// </summary>
    public int CountShadowCasterDraws(int cascadeIndex, ShadowCasterSet casters)
    {
        var count = 0;
        foreach (var draw in _shadowDraws)
        {
            if (SubmitsShadowCaster(draw, cascadeIndex, casters))
            {
                count++;
            }
        }

        return count;
    }

    private bool SubmitsShadowCaster(in ShadowDraw draw, int cascadeIndex, ShadowCasterSet casters) =>
        draw.OwnerMesh is not { IsDisposed: true } &&
        ShadowCasterMotionPolicy.Includes(casters, draw.IsDynamic) &&
        ShadowCascadeSubmissionPolicy.ClampInstanceCount(draw.DrawCount, draw.Cascades[cascadeIndex]) > 0 &&
        !Fo4SplineShadowDiagnosticPolicy.ShouldOmit(_omitFo4SplineShadows, draw.IsFo4BendableSpline);

    /// <summary>The replay pass a caster draws in: 0 position-only, 1 other opaque, 2 alpha-tested.</summary>
    private static int ShadowDrawPass(in ShadowDraw draw)
    {
        if (draw.PositionOnly)
        {
            return 0;
        }

        return draw.AlphaTested ? 2 : 1;
    }

    /// <summary>The shadow pipeline a caster draws with; the position-only casters are never alpha-tested.</summary>
    private ID3D12PipelineState ShadowPipelineFor(in ShadowDraw draw)
    {
        if (draw.PositionOnly)
        {
            return _pipelines.ShadowPositionPso;
        }

        return draw.AlphaTested ? _pipelines.ShadowAlphaTestPso : _pipelines.ShadowOpaquePso;
    }

    /// <summary>
    ///     Water-reflection mirror COLOR replay: re-issues this frame's captured instanced-opaque
    ///     draws with the mirrored view-projection into the already-bound reflection target. One
    ///     fresh b0 (mirror viewProj + the SAME wind rig the main pass used) is the only new GPU
    ///     allocation — each draw reuses its original PSO (winding-flipped twin via
    ///     <see cref="ReferencePipelineFactory12.GetMirrorPso" />), per-draw constants, and t8
    ///     instance window, all frame-local ring addresses. No cull, no batch, no cache touch.
    ///     The caller has bound the mirror b3 (clip plane + mirrored shading camera). Returns
    ///     false on ring exhaustion — the reflection keeps its sky content for the frame.
    /// </summary>
    public bool RenderMirrorColor(Matrix4x4 mirrorViewProj)
    {
        _mirrorCaptureArmed = false;
        if (!_recorder.IsRecording || _capturedRecordingGeneration != _recorder.RecordingGeneration)
        {
            return false;
        }
        if (_mirrorDraws.Count == 0)
        {
            return false;
        }

        var cmd = _recorder.CommandList;
        if (!_ringBuffer.TryAllocate(
                _recorder.FrameIndex, PerFrameByteSize, out var perFrameAlloc, GpuRingBuffer12.CbAlignment))
        {
            return false;
        }

        unsafe
        {
            *(Matrix4x4*)perFrameAlloc.CpuPtr = mirrorViewProj;
            var windRig = FrameWindRig;
            var windDst = (Matrix4x4*)((byte*)perFrameAlloc.CpuPtr
                + InstancedShadowPerFrameConstants.WindMatricesOffset);
            for (var w = 0; w < 4; w++)
            {
                windDst[w] = windRig.WindMatrix(w);
            }
        }

        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, perFrameAlloc.GpuAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);

        ID3D12PipelineState? currentPso = null;
        ulong currentInstanceAddress = 0;
        foreach (var draw in _mirrorDraws)
        {
            if (draw.OwnerMesh is { IsDisposed: true }) { continue; }
            var pso = _pipelines.GetMirrorPso(draw.Pso);
            if (!ReferenceEquals(currentPso, pso))
            {
                cmd.SetPipelineState(pso);
                currentPso = pso;
            }

            if (draw.InstanceSrvAddress != currentInstanceAddress)
            {
                cmd.SetGraphicsRootShaderResourceView(
                    (uint)GpuRootSignature12.Slots.ReferenceInstanceSrv, draw.InstanceSrvAddress);
                currentInstanceAddress = draw.InstanceSrvAddress;
            }

            cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, draw.PerDrawCbAddress);
            cmd.IASetVertexBuffers(0, draw.VertexBufferView);
            cmd.IASetIndexBuffer(draw.IndexBufferView);
            cmd.DrawIndexedInstanced((uint)draw.IndexCount, (uint)draw.DrawCount, 0, 0, 0);
        }

        return true;
    }

    /// <summary>Retires submission state and releases caller-retired pipeline ownership, retaining failures for retry.</summary>
    /// <remarks>The caller establishes GPU retirement. Packet transfer must succeed before command-signature
    /// and pipeline releases begin; subsequent calls retry only failed or blocked actions.</remarks>
    /// <exception cref="InvalidOperationException">Called from another managed thread.</exception>
    /// <exception cref="AggregateException">One or more releases remain pending.</exception>
    public void Dispose()
    {
        VerifyDisposalAccess();
        // The census owns only managed lists: cancel it and drop their capacity before the retired stages.
        CancelLiveMemoryCensus(CensusCancelReason.World);
        _memoryCensus.ReleaseStorage();
        if (!_disposed)
        {
            var retired = new RetiredResourceDisposal();
            retired.Add(RetireOpaqueSubmissionPacket, "reference opaque submission packet");
            retired.Add(ReleaseBatchResidency, "reference batch and animation residency");
            retired.Add(ClearBlendedStaticConstants, "reference transparent static constants");
            retired.Add(_blendedIndirect, "reference transparent indirect upload", stage: 1);
            retired.Add(_opaqueIndirectSignature, "reference indirect command signature", stage: 1);
            retired.Add(_pipelines, "reference pipelines", stage: 1);
            _retiredResources = retired;
            _disposed = true;
        }
        _retiredResources!.Dispose();
    }

    /// <summary>Returns abandoned staging borrows without releasing a successfully published set.</summary>
    private void DiscardBatchBuild()
    {
        if (_batchBuildState is { } state && !ReferenceEquals(state.Target, _publishedBatchSet))
        {
            LastStats.ReferenceDiscardedBuildTrigger = (int)state.Trigger;
            state.Target.ReleaseMeshSnapshots();
        }
        _batchBuildState = null;
    }

    /// <summary>Retires CPU batch and animation ownership; current recording borrows remain recorder-owned.</summary>
    private void ReleaseBatchResidency()
    {
        List<Exception>? failures = null;
        Release(DiscardBatchBuild);
        Release(_stagingBatchSet.ReleaseMeshSnapshots);
        Release(_publishedBatchSet.ReleaseMeshSnapshots);
        Release(_skinner.Clear);
        _shadowDraws.Clear();
        _mirrorDraws.Clear();
        _waterClassifications.Clear();
        _opaqueRoutes.ReleaseScratch();
        _publishedBatchSet.ClearBlendedDraws();
        ClearBlendedStaticConstants();
        _publishedBatchSet.OpaqueBatches.Begin();
        _poseRefresh.ClearPublished();
        if (failures is not null) { throw new AggregateException("Reference residency remains owned for retry.", failures); }

        // Each collection retains its own failed release; independent siblings can still return theirs.
        void Release(Action release)
        {
            try { release(); }
            catch (Exception error) { (failures ??= []).Add(error); }
        }
    }

    /// <summary>Registers retirement before copying or drawing any unique published mesh in this recording.</summary>
    /// <exception cref="InvalidOperationException">No command recording is active.</exception>
    private void RetainPublishedMeshesForRecording()
    {
        if (!_recorder.IsRecording) { throw new InvalidOperationException("Mesh use requires an active command recording."); }
        if (_recordedMeshPins is null || _meshPinRecordingGeneration != _recorder.RecordingGeneration)
        {
            var pins = new GpuMeshRecordingResidency12();
            _recorder.EnqueueDisposeAfterCurrentFrame(pins);
            _recordedMeshPins = pins;
            _meshPinRecordingGeneration = _recorder.RecordingGeneration;
        }
        _recordedMeshPins.Retain(_publishedBatchSet.GetResidencyCohort());
    }

    /// <summary>Rejects cross-thread disposal before stopped state or GPU ownership can change.</summary>
    /// <exception cref="InvalidOperationException">Called from a thread other than the creating thread.</exception>
    private void VerifyDisposalAccess()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            throw new InvalidOperationException("Reference renderers must be disposed on their creating thread.");
        }
    }

    /// <summary>
    ///     Angular bound for the tolerant cull cache: true when the camera has rotated no further than
    ///     the establishment frustum was widened. <paramref name="cosSlack" /> of 1 means "no widening
    ///     was applied" (orthographic, or the slack is configured off) and degrades to an exact compare
    ///     — a <c>Dot &gt;= 1f</c> test would be flaky at ~0.99999994, so it is spelled out.
    ///     Both vectors are unit (CameraState.Forward, RendererCameraMotion.ForwardFromYawPitch), so
    ///     <c>Dot &gt;= cos θ</c> is exactly "angle &lt;= θ".
    /// </summary>
    private static bool ForwardWithin(Vector3 cached, Vector3 current, float cosSlack) =>
        ReferenceBatchBuildPolicy.ForwardWithin(cached, current, cosSlack);

    // Per-axis drift bound for the tolerant cull cache (see CullCameraPose).
    private static bool ChebyshevWithin(Vector3 a, Vector3 b, float slack)
        => ReferenceBatchBuildPolicy.ChebyshevWithin(a, b, slack);

    private IEnumerable<CellRecord> EnumerateVisibleCells(VisibilityCylinder cylinder)
    {
        // Nearest cell first. The resolve pass consumes the per-frame upload + disk-load budget in
        // enumeration order, and the spatial query returns row-major scan order — so a cold dense
        // area streamed in from the top-left corner of the visible square while the meshes right in
        // front of the camera waited their turn. Distance-sorting the cells makes streaming radiate
        // out from the camera, and gives a shared mesh its NEAREST instance's decode-queue priority
        // (the per-MeshId priority is captured on first sighting).
        if (_spatialIndex is not null)
        {
            _spatialIndex.QueryCellsInRadius(
                cylinder.Position.X,
                -cylinder.Position.Y,
                cylinder.Radius,
                _candidateCells);
            var camCanvas = new Vector2(cylinder.Position.X, -cylinder.Position.Y);
            _candidateCells.Sort((a, b) =>
                Vector2.DistanceSquared(a.CenterCanvas, camCanvas)
                    .CompareTo(Vector2.DistanceSquared(b.CenterCanvas, camCanvas)));
            foreach (var candidate in _candidateCells)
            {
                yield return candidate.Cell;
            }
            yield break;
        }

        var matches = new List<(float DistSq, CellRecord Cell)>();
        foreach (var (key, cell) in _cells!)
        {
            if (cylinder.ContainsCell(key.gx, key.gy))
            {
                var dx = (key.gx + 0.5f) * WorldGridConstants.CellSize - cylinder.Position.X;
                var dy = (key.gy + 0.5f) * WorldGridConstants.CellSize - cylinder.Position.Y;
                matches.Add((dx * dx + dy * dy, cell));
            }
        }

        matches.Sort(static (a, b) => a.DistSq.CompareTo(b.DistSq));
        foreach (var (_, cell) in matches)
        {
            yield return cell;
        }
    }

    /// <summary>
    ///     Step 2 of a live frame, after the drawn cull and before any admission: tells the mesh cache whether a
    ///     published census covers the camera (else its readers are on the stand-in), cancels, starts and advances
    ///     the sliced memory census, publishes it in one call when complete, and writes the census fields of the
    ///     frame log. An exact pass leaves the census suspended (decision C.9).
    /// </summary>
    /// <param name="cylinderX">Camera world X.</param>
    /// <param name="cylinderY">Camera world Y.</param>
    /// <param name="cylinderRadius">Drawn radius in world units.</param>
    /// <param name="visibilityKey">This frame's visibility key.</param>
    private void AdvanceLiveMemoryCensus(float cylinderX, float cylinderY, float cylinderRadius,
        ReferenceVisibilityKey visibilityKey)
    {
        if (!_liveMemoryPolicy)
        {
            LastStats.ReferenceMemoryCensusCoverage = (int)CensusCoverage.Off;
            return;
        }

        var stepStarted = StartTiming();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var gen0Before = GC.CollectionCount(0);
        var gen1Before = GC.CollectionCount(1);
        var gen2Before = GC.CollectionCount(2);
        var camera = new Vector2(cylinderX, cylinderY);
        var cancelReason = CensusCancelReason.None;
        var overflows = 0;
        var budgetMilliseconds = 0.0;
        var sliceMilliseconds = 0.0;
        var collectMilliseconds = 0.0;
        var publishMilliseconds = 0.0;
        var publishedThisFrame = false;

        if (_memoryCensus.Phase == CensusPhase.Gathering)
        {
            var inFlight = _memoryCensus.Request;
            var reason = ReferenceMemoryCensusPolicy12.InFlightCancelReason(
                inFlight.WorldGeneration != _worldGeneration,
                inFlight.Visibility != visibilityKey,
                !inFlight.Radius.Equals(cylinderRadius),
                !ReferenceMemoryCensusPolicy12.Covers(
                    inFlight.Origin, inFlight.Radius, inFlight.Slack, camera, cylinderRadius, CullPositionSlack));
            if (reason != CensusCancelReason.None)
            {
                if (reason == CensusCancelReason.Escaped)
                {
                    _memoryCensusEscapeStreak++;
                }
                CancelLiveMemoryCensus(reason);
                cancelReason = reason;
            }
        }

        // Both overflow latches clear on a radius, visibility or world change (C.8); the cache's overflow is
        // cleared only when neither holds.
        if (_memoryCensusOverflowLatch is { } latch &&
            (!latch.Radius.Equals(cylinderRadius) || latch.Visibility != visibilityKey ||
             latch.WorldGeneration != _worldGeneration))
        {
            _memoryCensusOverflowLatch = null;
        }
        if (_memoryProtectionOverflowLatch is { } protectionLatch &&
            (!protectionLatch.Radius.Equals(cylinderRadius) || protectionLatch.Visibility != visibilityKey ||
             protectionLatch.WorldGeneration != _worldGeneration))
        {
            _memoryProtectionOverflowLatch = null;
        }
        if (_memoryCensusOverflowLatch is null && _memoryProtectionOverflowLatch is null)
        {
            _meshCache.ClearMemoryDemandOverflow();
        }

        // Decided once a frame, before the first admission (decision C.2).
        var coverage = ClassifyMemoryCensus(camera, cylinderRadius, visibilityKey);
        _meshCache.SetMemoryDemandCoverage(coverage == CensusCoverage.Covered);

        // C.6: a full protection set stops eviction and is reported to the governor once per overflow; it
        // re-arms only after the set stops overflowing. It does not stop the census: a publication recovers it.
        var protectionOverflow = _meshCache.MemoryProtectionOverflow;
        if (!protectionOverflow)
        {
            ReleaseRecoveredProtectionOverflow();
        }
        else if (!_memoryProtectionOverflowConsumed)
        {
            _memoryProtectionOverflowLatch = new ReferenceMemoryCensusRequest12(
                camera, cylinderRadius, 0f, visibilityKey, _worldGeneration, 0);
            _meshCache.MarkMemoryDemandOverflowed(cylinderRadius);
            _memoryProtectionOverflowConsumed = true;
            Core.Diagnostics.Logger.Instance.Warn(
                "ReferenceRenderer12: a memory protection set reached its bound at radius {0}; live eviction " +
                "stops until it recovers and the radius governor is told.",
                cylinderRadius);
        }

        // C.10: a changed asset identity seen at admission asks for a census that holds its new key.
        if (_meshCache.TakeMemoryChangedIdentityDetected())
        {
            _memoryCensusRefreshQueued = true;
        }

        var offset = 0f;
        var coverageReach = 0f;
        var radiusChanged = false;
        if (_publishedCensus is { } current)
        {
            offset = ReferenceMemoryCensusPolicy12.ChebyshevDistance(camera, current.Origin);
            coverageReach = ReferenceMemoryCensusPolicy12.CoverageReach(current.Slack, CullPositionSlack);
            radiusChanged = !current.Radius.Equals(cylinderRadius);
        }
        if (ReferenceMemoryCensusPolicy12.ShouldStart(
                _memoryCensus.Phase == CensusPhase.Gathering,
                _memoryCensusOverflowLatch is not null,
                coverage,
                offset,
                coverageReach,
                radiusChanged,
                _memoryCensusRefreshQueued))
        {
            var collectStarted = StartTiming();
            var slack = ReferenceMemoryCensusPolicy12.EnvelopeSlack(cylinderRadius);
            var request = new ReferenceMemoryCensusRequest12(
                camera, cylinderRadius, slack, visibilityKey, _worldGeneration, _meshLocalRadius.Count);
            CollectMemoryCensusCells(cylinderX, cylinderY, cylinderRadius + WorldGridConstants.CellSize + slack);
            _memoryCensus.Begin(in request, _memoryCensusCells);
            _memoryCensusCells.Clear();
            _memoryCensusRefreshQueued = false;
            _inFlightBoundsGrowth = 0f;
            collectMilliseconds = ElapsedMilliseconds(collectStarted);
        }

        if (_memoryCensus.Phase == CensusPhase.Gathering)
        {
            budgetMilliseconds = ReferenceMemoryCensusPolicy12.SliceBudgetMilliseconds(
                IncrementalBatchBuildBudgetMilliseconds,
                coverage != CensusCoverage.Covered,
                _memoryCensusEscapeStreak);
            var sliceStarted = StartTiming();
            var result = _memoryCensus.Advance(Stopwatch.GetTimestamp(), budgetMilliseconds, _worldGeneration);
            sliceMilliseconds = ElapsedMilliseconds(sliceStarted);
            // Read before publication or cancellation clears the census's own storage.
            LastStats.ReferenceMemoryCensusCellsVisited = _memoryCensus.SliceCellsVisited;
            LastStats.ReferenceMemoryCensusCellBakes = _memoryCensus.SliceCellBakes;
            LastStats.ReferenceMemoryCensusMaxCellMilliseconds = _memoryCensus.SliceMaxCellMilliseconds;
            LastStats.ReferenceMemoryCensusPlacementsWalked = _memoryCensus.SlicePlacementsWalked;
            LastStats.ReferenceMemoryCensusSourceKeyCalls = _memoryCensus.SliceSourceKeyCalls;
            LastStats.ReferenceMemoryCensusCellsDone = _memoryCensus.CellsDone;
            LastStats.ReferenceMemoryCensusCellsTotal = _memoryCensus.CellsTotal;
            LastStats.ReferenceMemoryCensusPlacements = _memoryCensus.PlacementsIncluded;
            LastStats.ReferenceMemoryCensusDistinctPaths = _memoryCensus.DistinctPaths;
            LastStats.ReferenceMemoryCensusDistinctIdentities = _memoryCensus.DistinctIdentities;
            LastStats.ReferenceMemoryCensusGatherFrames = _memoryCensus.GatherFrames;
            if (result == ReferenceMemoryCensusAdvanceResult12.Complete)
            {
                var completed = _memoryCensus.Request;
                var publishStarted = StartTiming();
                _meshCache.PublishMemoryDemand(_memoryCensus.Builder);
                publishMilliseconds = ElapsedMilliseconds(publishStarted);
                _publishedCensus = completed;
                _publishedBoundsGrowth = _inFlightBoundsGrowth;
                _memoryCensusEscapeStreak = 0;
                _memoryCensus.Builder.Clear();
                publishedThisFrame = true;
                // This frame's admissions already see the new census (BoundsGrew if its own growth fails C.4).
                coverage = ClassifyMemoryCensus(camera, cylinderRadius, visibilityKey);
                _meshCache.SetMemoryDemandCoverage(coverage == CensusCoverage.Covered);
                // Publication clears the demand's overflow. A protection set this publication recovered reports
                // none in this frame's snapshot (FB-3); one still full (changed identities kept, FB-1) keeps its
                // latched reason.
                if (_memoryProtectionOverflowLatch is { } keptLatch && _meshCache.MemoryProtectionOverflow)
                {
                    _meshCache.MarkMemoryDemandOverflowed(keptLatch.Radius);
                }
                else
                {
                    ReleaseRecoveredProtectionOverflow();
                }
            }
            else if (result == ReferenceMemoryCensusAdvanceResult12.Overflowed)
            {
                var overflowed = _memoryCensus.Request;
                Core.Diagnostics.Logger.Instance.Warn(
                    "ReferenceRenderer12: the live memory census at radius {0} reached a storage bound " +
                    "({1} placements, bound {2}; {3} keys, bound {4}) and is not published; the radius " +
                    "governor is told.",
                    overflowed.Radius,
                    _memoryCensus.PlacementsIncluded,
                    ReferenceMemoryCensusPolicy12.MaxCensusPlacements,
                    _memoryCensus.DistinctIdentities,
                    ReferenceMemoryCensusPolicy12.MaxCensusKeys);
                _memoryCensusOverflowLatch = overflowed;
                _meshCache.MarkMemoryDemandOverflowed(overflowed.Radius);
                CancelLiveMemoryCensus(CensusCancelReason.Overflow);
                cancelReason = CensusCancelReason.Overflow;
                overflows = 1;
                coverage = ClassifyMemoryCensus(camera, cylinderRadius, visibilityKey);
            }
            else if (result == ReferenceMemoryCensusAdvanceResult12.Cancelled)
            {
                cancelReason = _memoryCensus.LastCancelReason;
            }
        }

        if (coverage == CensusCoverage.Covered)
        {
            _memoryStandInFrames = 0;
            _memoryStandInSinceTimestamp = 0;
        }
        else
        {
            if (_memoryStandInFrames == 0)
            {
                _memoryStandInSinceTimestamp = Stopwatch.GetTimestamp();
            }
            _memoryStandInFrames++;
        }

        // refMemoryCensusMs is the slice alone (its budget bound is checkable); the cell collection of a start
        // frame and the publication have their own timers, and the whole step is refMemoryCensusStepMs.
        LastStats.ReferenceMemoryCensusMilliseconds = sliceMilliseconds;
        LastStats.ReferenceMemoryCensusCollectMilliseconds = collectMilliseconds;
        LastStats.ReferenceMemoryCensusPublishMilliseconds = publishMilliseconds;
        LastStats.ReferenceMemoryCensusStepMilliseconds = ElapsedMilliseconds(stepStarted);
        LastStats.ReferenceMemoryCensusBudgetMilliseconds = budgetMilliseconds;
        LastStats.ReferenceMemoryCensusPhase = (int)ReportedMemoryCensusPhase(publishedThisFrame);
        LastStats.ReferenceMemoryCensusCoverage = (int)coverage;
        LastStats.ReferenceMemoryCensusCancelReason = (int)cancelReason;
        LastStats.ReferenceMemoryCensusEscapeStreak = _memoryCensusEscapeStreak;
        LastStats.ReferenceMemoryCensusOverflows = overflows;
        LastStats.ReferenceMemoryCensusBoundsGrowth = _publishedBoundsGrowth;
        LastStats.ReferenceMemoryProtectionOverflow = protectionOverflow;
        LastStats.ReferenceMemoryOverflowKind = (_memoryCensusOverflowLatch, _memoryProtectionOverflowLatch) switch
        {
            ({ }, _) => 1,
            (null, { }) => 2,
            _ => 0
        };
        LastStats.ReferenceMemoryChangedIdentities = _meshCache.MemoryChangedIdentities;
        LastStats.ReferenceMemoryCensusThreadAllocatedBytes =
            GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        LastStats.ReferenceMemoryCensusGcGen0 = GC.CollectionCount(0) - gen0Before;
        LastStats.ReferenceMemoryCensusGcGen1 = GC.CollectionCount(1) - gen1Before;
        LastStats.ReferenceMemoryCensusGcGen2 = GC.CollectionCount(2) - gen2Before;
        if (_publishedCensus is { } reported)
        {
            LastStats.ReferenceMemoryCensusOffset = ReferenceMemoryCensusPolicy12.ChebyshevDistance(
                camera, reported.Origin);
            LastStats.ReferenceMemoryCensusSlack = reported.Slack;
        }
        LastStats.ReferenceMemoryCensusGeneration = _meshCache.MemoryDemand.Generation;
        LastStats.ReferenceMemoryStandInFrames = _memoryStandInFrames;
        LastStats.ReferenceMemoryStandInMilliseconds = _memoryStandInFrames == 0
            ? 0
            : Stopwatch.GetElapsedTime(_memoryStandInSinceTimestamp).TotalMilliseconds;
    }

    /// <summary>
    ///     A resolved radius was added or raised (C.4, C.7): raises the largest known radius for the drawn
    ///     broadphase and the growth bound since the census in flight and the published one began. Runs for exact
    ///     passes too: any resolve can grow a radius the census relied on. A radius that is not finite or is
    ///     negative is ignored here (FB-6): MathF.Max would carry a NaN into every later broadphase test. Such a
    ///     mesh is still written to _meshLocalRadius, where the broadphase skips its group (stored-bounds verdict
    ///     for its bucket) and its candidates keep the per-candidate test they had before the package. Each
    ///     recorded growth also advances the generation the cull cache is keyed on (C-2).
    /// </summary>
    /// <param name="meshId">The resolved mesh.</param>
    /// <param name="localRadius">Its new resolved local radius.</param>
    private void RecordResolvedBoundsGrowth(uint meshId, float localRadius)
    {
        if (!float.IsFinite(localRadius) || localRadius < 0f)
        {
            return;
        }
        unchecked { _resolvedBoundsGrowthGeneration++; }
        _maxMeshLocalRadius = MathF.Max(_maxMeshLocalRadius, localRadius);
        if (_renderCache is not { } renderCache)
        {
            return;
        }
        var enlargement = renderCache.ResolvedBoundsEnlargement(meshId, localRadius);
        _inFlightBoundsGrowth = MathF.Max(_inFlightBoundsGrowth, enlargement);
        _publishedBoundsGrowth = MathF.Max(_publishedBoundsGrowth, enlargement);
    }

    /// <summary>The census phase the frame log reports: Published only on the frame that published.</summary>
    /// <param name="publishedThisFrame">Whether this frame published a census.</param>
    /// <returns>The reported phase.</returns>
    private CensusPhase ReportedMemoryCensusPhase(bool publishedThisFrame)
    {
        if (publishedThisFrame)
        {
            return CensusPhase.Published;
        }
        if (_memoryCensus.Phase == CensusPhase.Gathering)
        {
            return CensusPhase.Gathering;
        }
        return _memoryCensusOverflowLatch is not null ? CensusPhase.Overflowed : CensusPhase.Idle;
    }

    /// <summary>
    ///     A protection set that is no longer full re-arms its edge and withdraws its latch, and the cache's
    ///     overflow when no census overflow is latched, so no radius reduction lands later for an overflow that
    ///     has recovered (FB-3). An overflow still present when retirement clears keeps its one reduction; one that
    ///     recurs after recovery is a new overflow, reported once again.
    /// </summary>
    private void ReleaseRecoveredProtectionOverflow()
    {
        if (_meshCache.MemoryProtectionOverflow)
        {
            return;
        }
        _memoryProtectionOverflowConsumed = false;
        if (_memoryProtectionOverflowLatch is null)
        {
            return;
        }
        _memoryProtectionOverflowLatch = null;
        if (_memoryCensusOverflowLatch is null)
        {
            _meshCache.ClearMemoryDemandOverflow();
        }
    }

    /// <summary>Classifies what the mesh-cache readers stand on against the published census.</summary>
    /// <param name="camera">Camera position.</param>
    /// <param name="cameraRadius">Drawn radius.</param>
    /// <param name="visibilityKey">This frame's visibility key.</param>
    /// <returns>The coverage.</returns>
    private CensusCoverage ClassifyMemoryCensus(Vector2 camera, float cameraRadius,
        ReferenceVisibilityKey visibilityKey)
    {
        var latched = _memoryCensusOverflowLatch is not null;
        if (_publishedCensus is not { } published)
        {
            return ReferenceMemoryCensusPolicy12.Classify(
                hasPublished: false, superseded: false, radiusGrew: false, covers: false, overflowLatched: latched);
        }
        var offset = ReferenceMemoryCensusPolicy12.ChebyshevDistance(camera, published.Origin);
        var coverageReach = ReferenceMemoryCensusPolicy12.CoverageReach(published.Slack, CullPositionSlack);
        return ReferenceMemoryCensusPolicy12.Classify(
            hasPublished: true,
            superseded: published.Visibility != visibilityKey || published.WorldGeneration != _worldGeneration,
            radiusGrew: cameraRadius > published.Radius,
            covers: ReferenceMemoryCensusPolicy12.Covers(
                published.Origin, published.Radius, published.Slack, camera, cameraRadius, CullPositionSlack),
            overflowLatched: latched,
            boundsGrew: !ReferenceMemoryCensusPolicy12.BoundsGrowthCovered(
                offset, coverageReach, _publishedBoundsGrowth, _enableDistanceLod));
    }

    /// <summary>Cancels the live census and clears the renderer's own census cell lists (decision C.5).</summary>
    /// <param name="reason">Why the census stops.</param>
    private void CancelLiveMemoryCensus(CensusCancelReason reason)
    {
        _memoryCensus.Cancel(reason);
        _memoryCensusCells.Clear();
        _memoryCensusSpatialCells.Clear();
    }

    /// <summary>
    ///     Collects the census cells at a query radius: the spatial-index query of
    ///     <see cref="EnumerateVisibleCells" />, or its <c>_cells</c> branch without a spatial index, both without the
    ///     distance sort (which only orders streaming).
    /// </summary>
    /// <param name="originX">Census origin X.</param>
    /// <param name="originY">Census origin Y.</param>
    /// <param name="queryRadius">Drawn radius plus one cell plus the census slack.</param>
    private void CollectMemoryCensusCells(float originX, float originY, float queryRadius)
    {
        _memoryCensusCells.Clear();
        if (_spatialIndex is not null)
        {
            _spatialIndex.QueryCellsInRadius(originX, -originY, queryRadius, _memoryCensusSpatialCells);
            foreach (var candidate in _memoryCensusSpatialCells)
            {
                _memoryCensusCells.Add(candidate.Cell);
            }
            _memoryCensusSpatialCells.Clear();
            return;
        }
        if (_cells is null)
        {
            return;
        }
        var cylinder = new VisibilityCylinder(new Vector3(originX, originY, 0f), queryRadius);
        foreach (var (key, cell) in _cells)
        {
            if (cylinder.ContainsCell(key.gx, key.gy))
            {
                _memoryCensusCells.Add(cell);
            }
        }
    }

    /// <summary>The census's cell query: every bucket within the census's bucket reach, no frustum.</summary>
    /// <param name="cell">Census cell.</param>
    /// <param name="request">The census being gathered.</param>
    /// <param name="destination">The gatherer's scratch list.</param>
    /// <returns>Whether the cell's placement index existed before this query.</returns>
    private bool QueryMemoryCensusCell(CellRecord cell, ReferenceMemoryCensusRequest12 request,
        List<RenderableReference> destination)
    {
        if (_renderCache is not { } renderCache)
        {
            return true;
        }
        var indexExisted = renderCache.HasPlacementIndex(cell);
        var reach = ((request.Radius + WorldGridConstants.CellSize) * SquareBroadphaseFactor) +
                    (request.Slack * ReferenceMemoryCensusPolicy12.RadialSlackFactor);
        // The grass reach is the filter's own (IncludeInMemoryCensus), from the census origin: a cell with no grass
        // within it may answer without its grass.
        var grassReachSquared = GrassDistanceCullPolicy.ReachSquared(
            in _grassDistanceEnvelope, request.Radius,
            request.Slack * ReferenceMemoryCensusPolicy12.RadialSlackFactor);
        renderCache.QueryPlacementCandidates(
            cell, request.Origin.X, request.Origin.Y, reach, null, 0f, destination, 0f,
            grassReachSquared: grassReachSquared);
        return indexExisted;
    }

    /// <summary>
    ///     The census's filter: the drawn cull's visibility test and its non-frustum reach at the census origin, with
    ///     the census slack S for the per-axis terms and 1.41422 x S for the straight-line terms (decision C.3).
    /// </summary>
    /// <param name="reference">Placement under test.</param>
    /// <param name="request">The census being gathered.</param>
    /// <returns>Whether the placement belongs to the census.</returns>
    private bool IncludeInMemoryCensus(in RenderableReference reference, in ReferenceMemoryCensusRequest12 request)
    {
        if (!request.Visibility.IsVisible(reference, _enabledOverrides, DayNightStates))
        {
            return false;
        }
        ReferencePlacementReach12.ResolveCullSphere(
            in reference, _meshLocalRadius, out var cullCenter, out var cullRadius);
        var radialSlack = request.Slack * ReferenceMemoryCensusPolicy12.RadialSlackFactor;
        var smallPropCutoff = (request.Radius * SmallPropDistanceFraction) + radialSlack;
        return !ReferencePlacementReach12.IsOutsideReach(
            in reference,
            cullCenter,
            cullRadius,
            request.Origin.X,
            request.Origin.Y,
            request.Radius,
            WorldGridConstants.CellSize,
            FrustumCullMargin,
            request.Slack,
            radialSlack,
            in _grassDistanceEnvelope,
            _enableDistanceLod,
            SmallPropLodRadius,
            smallPropCutoff * smallPropCutoff,
            out _,
            out _);
    }

    // Applies the placement matrix to each authored water vertex. Bounds are recomputed only for
    // culling; WaterRenderer12 consumes the transformed positions + original indices, matching the
    // retail FNV WATER000 vertex path instead of expanding a flat AABB-derived quad.
    private void AccumulateNifWaterPlanes(
        in RenderableReference owner,
        IReadOnlyList<NifWaterGeometry> localPlanes)
    {
        var placedPlanes = new List<NifWaterGeometry>(localPlanes.Count);
        for (var pi = 0; pi < localPlanes.Count; pi++)
        {
            var placed = localPlanes[pi].Transform(owner.WorldMatrix);
            if (placed is null)
            {
                continue;
            }

            // Water renders with the type of WHERE IT IS: stamp the surface with its own cell's
            // XCWT at placement time (0 → the renderer falls back to the worldspace default).
            // Without this, placed surfaces rendered with the CAMERA cell's sticky selection and
            // changed look wholesale when the camera crossed an XCWT boundary mid-flight.
            placedPlanes.Add(placed.WithWaterFormId(ResolveNifWaterPlaneFormId(placed)));
        }

        _nifWaterRegistry.Register(owner, placedPlanes);
    }

    /// <summary>The XCWT of the cell containing the placed surface's centroid, or 0 when the cell
    /// is unknown or authors no override.</summary>
    private uint ResolveNifWaterPlaneFormId(NifWaterGeometry placed)
    {
        if (_cells is null)
        {
            return 0;
        }

        var center = (placed.BoundsMin + placed.BoundsMax) * 0.5f;
        var cellSize = _spatialIndex?.CellSize ?? WorldGridConstants.CellSize;
        return PlacedNifWaterCellResolver.Resolve(_cells, new Vector2(center.X, center.Y), cellSize);
    }

    private InstanceDrawConstants BuildOpaqueInstanceDrawConstants(
        OpaqueBatchState batchState,
        uint instanceBase,
        out Vector4 textureState)
    {
        var sub = batchState.Submesh;
        textureState = ResolveTextureState(sub);
        var splineWind = sub.IsBendableSplineWind
            ? Fo4BendableSplineWind.BuildConstants(
                _windDirection,
                _windStrength,
                _windTurbulence,
                sub.BendableSplineWindFlexibility,
                _animationClockSeconds,
                AnimationsEnabled)
            : default;
        // Video-settings "Shadows on grass" OFF for SCATTERED grass: the submesh has no grass
        // marker (scatter identity lives on the reference/batch), so the no-sun-shadow bit is
        // ORed here, where the batch's grass route is known. The per-game grass shaders honor
        // the bit; TallGrass got it inside ResolveTextureState.
        if (!_grassShadowsEnabled && batchState.UsesGrassDistanceEnvelope)
        {
            textureState.Z = (uint)MathF.Round(textureState.Z)
                | FnvActiveAdtBasePolicy.RuntimeFnvGrassNoSunShadowFlag;
        }

        // SpeedTree billboards are pre-baked at a fixed pose, so they take no wind vector at all;
        // everything else scales the frame's wind by the submesh's own SpeedTree speeds.
        Vector4 wind;
        if (sub.IsBendableSplineWind)
        {
            wind = splineWind.WindVector;
        }
        else if (sub.SpeedTreeLod?.Component == SpeedTreeLodComponent.Billboard)
        {
            wind = Vector4.Zero;
        }
        else
        {
            wind = new Vector4(
                _wind.X,
                _wind.Y * sub.SpeedTreeWindSpeeds.X,
                _wind.Z,
                _wind.W * sub.SpeedTreeWindSpeeds.Y);
        }

        var effectiveSpecular = MaterialGlowConstants12.Specular(
            sub, _animationClockSeconds, AnimationsEnabled, DayNightStates);
        return new InstanceDrawConstants(
            sub.AlphaState,
            sub.RenderState,
            textureState,
            // A TES4 flipbook (design OB-FIRE2) cycles here on the stored phase: an instanced batch has no single
            // reference. Attached flames are billboard or blended cards and take the per-draw route below instead.
            new TexIndexQuad(
                sub.ResolveDiffuseIndex(_animationClockSeconds, AnimationsEnabled, 0u), sub.Normal.BindlessIndex,
                sub.ResolveAuxiliaryTextureIndex(0),
                sub.FourthTexture?.BindlessIndex ?? 0),
            instanceBase,
            UvOffsetU: WrapUv(sub.UvScrollVelocity.X, UvScrollClock),
            UvOffsetV: WrapUv(sub.UvScrollVelocity.Y, UvScrollClock),
            WindMatrixValid: 1,
            Specular: effectiveSpecular,
            CameraRight: _leafBillboardRight,
            CameraUp: _leafBillboardUp,
            Wind: wind,
            EffectTint: new Vector4(
                ResolveEffectTint(sub, batchState.ExternalEmittanceFormId),
                sub.EffectMode),
            EffectFalloff: ResolveEffectFalloffConstants(
                sub, batchState.ExternalEmittanceFormId),
            EnvMap: ResolveEnvMapState(sub),
            // SF-LAYERS Part B (item 17): y carries the Starfield layer-stack record index (0 = none: B17's fallback);
            // x stays 0, so the uber mirror twin's soft-particle feather stays off.
            SoftParticle: new Vector4(0f, ResolveStarfieldStackIndex(batchState), 0f, 0f),
            TallGrassWind: sub.IsBendableSplineWind
                ? splineWind.WindVectorEx
                : BuildTallGrassWindConstants(
                    batchState.UsesTallGrassWind,
                    batchState.GrassWaveMultiplier),
            SpecularLodBounds: new Vector4(sub.LocalBoundsCenter, sub.LocalBoundsRadius),
            // The FO3/FNV SM3003 hair lobe (TextureState.w -8, Specular.w 0) takes the fade too (DESIGN-2 OPEN 3).
            SpecularLodParams: _classicSpecularLodProfile.ShaderParameters(
                specularEligible: FalloutHairMaterialPolicy.TakesSpecularLodFade(effectiveSpecular, textureState)));
    }

    private Vector3 ResolveEffectTint(CachedSubmesh12 submesh, uint externalEmittanceFormId)
    {
        if (submesh.IsLighting30 || !submesh.UsesExternalEmittance ||
            !TryResolveExternalEmittanceColor(externalEmittanceFormId, out var externalColor))
        {
            return submesh.EffectTint;
        }

        return submesh.EffectTint * ExternalEmittanceResolver.Modulation(
            externalColor, submesh.ExternalEmittanceInfluence);
    }

    private bool TryResolveExternalEmittanceColor(uint formId, out Vector3 color)
    {
        var renderCache = _renderCache;
        if (formId != 0 && renderCache is not null &&
            renderCache.ExternalEmittanceIndex?.TryGetValue(formId, out var source) == true)
        {
            return source.TryResolve(
                _externalEmittanceGameHour,
                _externalEmittanceClimateTiming,
                renderCache.Game,
                out color);
        }

        color = Vector3.One;
        return false;
    }

    private Vector4 ResolveEffectFalloffConstants(
        CachedSubmesh12 submesh,
        uint externalEmittanceFormId)
    {
        // SF-LAYERS Part B (item 17): the constant Lerp and the layer stack's constant Multiply fallback (B17) share
        // the EffectFalloff lane.
        if (submesh.MorrowindSphereRotation is { } sphere)
        {
            return new Vector4(sphere.X, sphere.Y, sphere.Z, sphere.W);
        }

        if (submesh.StarfieldMaterialColor.UsesEffectFalloffLane)
        {
            System.Diagnostics.Debug.Assert(
                submesh.StarfieldMaterialPath is not null &&
                !submesh.HasEffectFalloff &&
                !submesh.IsLighting30,
                "Starfield constant Lerp and Multiply must not alias an active effect/Lighting30 payload.");
            return submesh.StarfieldMaterialColor.LinearTint;
        }

        if (submesh.HasBgsmEmission)
        {
            System.Diagnostics.Debug.Assert(
                submesh.StarfieldMaterialPath is null &&
                !submesh.IsEmissive &&
                !submesh.IsLighting30 &&
                !submesh.HasEffectFalloff &&
                !submesh.SoftParticle.Enabled,
                "Regular BGSM emission must not alias another EffectFalloff union payload.");
            return submesh.EmissionParams;
        }

        if (submesh.Fallout4SkinTint is { } skinTint)
        {
            return skinTint;
        }

        if (submesh.HasHairLight)
        {
            return submesh.HairLightParams;
        }

        if (submesh.HasEffectFalloff)
        {
            return submesh.EffectFalloffParams;
        }

        var lighting30Emission = MaterialGlowConstants12.Lighting30Emission(
            submesh, _animationClockSeconds, AnimationsEnabled, DayNightStates);
        if (submesh.IsLighting30 && submesh.UsesExternalEmittance &&
            TryResolveExternalEmittanceColor(externalEmittanceFormId, out var externalColor))
        {
            lighting30Emission = new Vector4(externalColor, lighting30Emission.W);
        }

        return lighting30Emission;
    }

    /// <summary>Reuses an exact packet or retires its predecessor before recording a replacement upload.</summary>
    /// <param name="cmd">Current open command list receiving the replacement copy.</param>
    /// <param name="activeBatches">Ordered batches admitted to the current opaque submission.</param>
    /// <param name="useCascadePrefixes">Whether the captured shadow tails use per-cascade prefixes.</param>
    /// <param name="fallbackReason">Why the existing transient draw route must be used, or None for a complete packet.</param>
    /// <param name="buildMilliseconds">Elapsed time spent preparing a replacement, excluding cached hits.</param>
    /// <returns>The borrowed complete packet, or null when no exact packet can be built for this frame.</returns>
    private OpaqueSubmissionPacket12? ResolveOpaqueSubmissionPacket(
        ID3D12GraphicsCommandList cmd,
        IReadOnlyList<OpaqueBatchState> activeBatches,
        bool useCascadePrefixes,
        out StaticOpaquePacketFallbackReason fallbackReason,
        out double buildMilliseconds)
    {
        buildMilliseconds = 0;
        foreach (var snapshot in _publishedBatchSet.MeshSnapshots.Values)
        {
            if (snapshot.Mesh is not { IsDisposed: true }) { continue; }
            RetireOpaqueSubmissionPacket();
            fallbackReason = StaticOpaquePacketFallbackReason.KeyMismatch;
            return null;
        }
        if (!StaticOpaquePacketRequested)
        {
            fallbackReason = StaticOpaquePacketFallbackReason.Disabled;
            return null;
        }

        if (_opaqueIndirectSignature is null)
        {
            fallbackReason = StaticOpaquePacketFallbackReason.SignatureUnavailable;
            return null;
        }
        if (GeometryArenaDiagnostics.Enabled)
        {
            fallbackReason = StaticOpaquePacketFallbackReason.Diagnostics;
            return null;
        }
        if (_frameHeatmapActive)
        {
            fallbackReason = StaticOpaquePacketFallbackReason.Heatmap;
            return null;
        }
        if (_starfieldStacks.LastStackCount > 0)
        {
            // SF-LAYERS Part B (item 17): a stack's record index is frame-local and the packet freezes its draw
            // constants, so a frame that draws a Starfield layer stack keeps the transient route.
            fallbackReason = StaticOpaquePacketFallbackReason.StarfieldLayerStack;
            return null;
        }

        var game = _renderCache?.Game switch
        {
            Core.Games.BethesdaGame.Fallout76 => StaticOpaquePacketGame.Fallout76,
            Core.Games.BethesdaGame.Starfield => StaticOpaquePacketGame.Starfield,
            _ => StaticOpaquePacketGame.Unknown,
        };
        if (game == StaticOpaquePacketGame.Unknown)
        {
            fallbackReason = StaticOpaquePacketFallbackReason.UnsupportedGame;
            return null;
        }

        var frameKey = StaticOpaquePacketReuseKey.Create(
            _publishedBatchIdentity,
            _publishedBatchGeneration,
            _meshCache.EvictionGeneration,
            _frameRenderOrigin,
            _frameRefilterActive,
            in _frameFrustum,
            _frameCylinderX,
            _frameCylinderY,
            _frameCylinderRadius,
            _frameSmallPropCutoffSq,
            _enableDistanceLod,
            _shadowCaptureArmed,
            useCascadePrefixes);
        if (_opaqueSubmissionPacket is { IsDisposed: false } current &&
            StaticOpaquePacketPolicy.CanReuse(current.Key, frameKey))
        {
            fallbackReason = StaticOpaquePacketFallbackReason.None;
            _opaquePacketCandidateKey = null;
            _opaquePacketCandidateFrames = 0;
            return current;
        }

        // Avoid allocating and retiring a committed resource on every moving-camera frame. A
        // candidate must survive one complete frame unchanged; a stationary capture pays one legacy
        // frame, then receives packet hits until an exact dependency changes.
        if (_opaquePacketCandidateKey is not { } candidate || candidate != frameKey)
        {
            _opaquePacketCandidateKey = frameKey;
            _opaquePacketCandidateFrames = 1;
            fallbackReason = StaticOpaquePacketFallbackReason.KeyMismatch;
            return null;
        }

        _opaquePacketCandidateFrames++;
        if (_opaquePacketCandidateFrames < 2)
        {
            fallbackReason = StaticOpaquePacketFallbackReason.KeyMismatch;
            return null;
        }
        var started = Stopwatch.GetTimestamp();
        var inputs = new List<OpaqueSubmissionPacket12.DrawInput>(
            Math.Max(_opaqueBatches.ModernStandardBatchCount, 4));
        for (var submissionIndex = 0; submissionIndex < activeBatches.Count; submissionIndex++)
        {
            var batch = activeBatches[submissionIndex];
            var sub = batch.Submesh;
            // SF-LAYERS Part B (B16, owner choice 7, provisional): the packet draws no stack, so a stack-only
            // submesh never enters it (its transient draw then draws nothing); a stack candidate enters with index 0
            // and draws B17's fallback.
            if (StarfieldLayerStackFrameTable12.ChoiceWithoutStack(sub) == StarfieldLayerDrawChoice.Nothing)
            {
                continue;
            }

            var exactInputsCaptured = !_frameRefilterActive ||
                                      batch.InstanceBounds.Count == batch.Instances.Count;
            var environmentTerminal = sub.EnvMap is null ||
                                      sub.EnvMap is { IsReady: true } environment &&
                                      (!environment.IsResident || environment.IsCubemap);
            var facts = new StaticOpaquePacketFacts(
                Requested: StaticOpaquePacketRequested,
                Game: game,
                IsOrdinaryLane: OpaqueIndirectSubmissionPolicy.IsOrdinaryLane(
                    sub.DepthWritingBlend, batch.UsesGrassDistanceEnvelope, sub.IsDecal),
                UsesModernStandardShader: batch.UsesModernStandardShader,
                IsGrass: batch.UsesGrassDistanceEnvelope,
                IsTallGrass: sub.IsTallGrass || batch.UsesTallGrassWind,
                HasSpeedTree: sub.IsSpeedTreeBranch || sub.SpeedTreeLod is not null,
                IsLeaf: sub.IsLeafBillboard,
                HasPhysicsLiteSway: sub.PhysicsLiteSway is not null,
                HasRigidNodeAnimation: sub.RigidNodeAnimation is not null,
                HasSkin: sub.Skin is not null || sub.AnimatedVertexBufferView is not null,
                HasLiveParticles: sub.LiveParticles is not null || sub.ParticleCenters is not null,
                HasUvScroll: sub.UvScrollVelocity != Vector2.Zero,
                HasFlipbook: sub.Flipbook is not null,
                HasExternalEmittance:
                    sub.UsesExternalEmittance && batch.ExternalEmittanceFormId != 0,
                DiagnosticsEnabled: GeometryArenaDiagnostics.Enabled,
                HeatmapEnabled: _frameHeatmapActive,
                TexturesTerminal: sub.TexturesReady,
                EnvironmentMapTerminal: environmentTerminal,
                MirrorReplaySupported: true,
                ExactRefilterActive: _frameRefilterActive,
                ExactRefilterInputsCaptured: exactInputsCaptured);
            if (StaticOpaquePacketPolicy.Resolve(in facts) != StaticOpaquePacketFallbackReason.None ||
                !TryBuildOpaquePacketMainMatrices(
                    batch, useCascadePrefixes, out var matrices, out var cascades))
            {
                continue;
            }

            var tailCount = _shadowCaptureArmed
                ? ShadowCascadeSubmissionPolicy.UsefulSourceTailCount(
                    batch.ShadowOnlyInstances.Count,
                    batch.ShadowOnlyCascadePrefix,
                    useCascadePrefixes)
                : 0;
            ReadOnlyMemory<Matrix4x4> tailMatrices = tailCount == 0
                ? default
                : CollectionsMarshal.AsSpan(batch.ShadowOnlyInstances).Slice(0, tailCount).ToArray();
            var tailCascades = useCascadePrefixes
                ? new OpaqueSubmissionPacket12.CascadeCounts(
                    batch.ShadowOnlyCascadePrefix[0],
                    batch.ShadowOnlyCascadePrefix[1],
                    batch.ShadowOnlyCascadePrefix[2],
                    batch.ShadowOnlyCascadePrefix[3])
                : OpaqueSubmissionPacket12.CascadeCounts.Uniform(tailCount);
            var constants = BuildOpaqueInstanceDrawConstants(batch, 0, out _);
            inputs.Add(new OpaqueSubmissionPacket12.DrawInput(
                submissionIndex,
                batch,
                sub,
                batch.Pso,
                matrices,
                constants,
                cascades,
                tailMatrices,
                tailCascades));
        }

        if (inputs.Count == 0)
        {
            buildMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            fallbackReason = StaticOpaquePacketFallbackReason.NoEligibleBatches;
            return null;
        }

        // Transfer the predecessor before creating a replacement that records GPU copy commands.
        // A rejected transfer leaves the old owner reachable; a failed build keeps the transient fallback.
        if (_opaqueSubmissionPacket is { } prior)
        {
            _deletionQueue.EnqueueDispose(prior);
            _opaqueSubmissionPacket = null;
        }

        if (!OpaqueSubmissionPacket12.TryCreate(
                _gpu, cmd, _deletionQueue, in frameKey, inputs, out var replacement))
        {
            _opaquePacketCandidateKey = null;
            _opaquePacketCandidateFrames = 0;
            buildMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            fallbackReason = StaticOpaquePacketFallbackReason.BuildFailed;
            return null;
        }

        _opaqueSubmissionPacket = replacement;
        _opaquePacketCandidateKey = null;
        _opaquePacketCandidateFrames = 0;
        buildMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        fallbackReason = StaticOpaquePacketFallbackReason.None;
        return replacement;
    }

    private bool TryBuildOpaquePacketMainMatrices(
        OpaqueBatchState batch,
        bool useCascadePrefixes,
        out ReadOnlyMemory<Matrix4x4> matrices,
        out OpaqueSubmissionPacket12.CascadeCounts cascades)
    {
        var worlds = CollectionsMarshal.AsSpan(batch.Instances);
        if (worlds.Length == 0 ||
            (_frameRefilterActive && batch.InstanceBounds.Count != worlds.Length))
        {
            matrices = default;
            cascades = default;
            return false;
        }

        if (!_frameRefilterActive)
        {
            matrices = worlds.ToArray();
            cascades = useCascadePrefixes
                ? new OpaqueSubmissionPacket12.CascadeCounts(
                    batch.CascadePrefix[0], batch.CascadePrefix[1],
                    batch.CascadePrefix[2], batch.CascadePrefix[3])
                : OpaqueSubmissionPacket12.CascadeCounts.Uniform(worlds.Length);
            return true;
        }

        var filtered = new Matrix4x4[worlds.Length];
        Span<int> filteredPrefixes = stackalloc int[ShadowMapRenderer12.CascadeCount];
        var bounds = CollectionsMarshal.AsSpan(batch.InstanceBounds);
        var written = 0;
        var cascadeCursor = 0;
        for (var i = 0; i < worlds.Length; i++)
        {
            while (useCascadePrefixes && cascadeCursor < filteredPrefixes.Length &&
                   i >= batch.CascadePrefix[cascadeCursor])
            {
                filteredPrefixes[cascadeCursor++] = written;
            }

            if (!PassesExactCull(bounds[i]))
            {
                continue;
            }
            filtered[written++] = worlds[i];
        }

        while (cascadeCursor < filteredPrefixes.Length)
        {
            filteredPrefixes[cascadeCursor++] = written;
        }
        if (written == 0)
        {
            matrices = default;
            cascades = default;
            return false;
        }

        if (written != filtered.Length)
        {
            Array.Resize(ref filtered, written);
        }
        matrices = filtered;
        cascades = useCascadePrefixes
            ? new OpaqueSubmissionPacket12.CascadeCounts(
                filteredPrefixes[0], filteredPrefixes[1],
                filteredPrefixes[2], filteredPrefixes[3])
            : OpaqueSubmissionPacket12.CascadeCounts.Uniform(written);
        return true;
    }

    /// <summary>Transfers the retained submission packet for deferred release and resets its replacement candidate.</summary>
    /// <remarks>A failed queue transfer leaves the packet reachable for the next retirement attempt.</remarks>
    private void RetireOpaqueSubmissionPacket()
    {
        if (_opaqueSubmissionPacket is { } packet)
        {
            _deletionQueue.EnqueueDispose(packet);
            _opaqueSubmissionPacket = null;
        }
        _opaquePacketCandidateKey = null;
        _opaquePacketCandidateFrames = 0;
    }

    private void DrawOpaqueBatches(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        ref ID3D12PipelineState? currentPso,
        ref double srvBindMs,
        ref double drawCallMs,
        ref int srvBinds,
        ref int submeshDraws)
    {
        var activeBatches = _opaqueBatches.ActiveBatches;
        LastStats.ReferenceOpaqueFrontToBackActive = _opaqueBatches.FrontToBackActive;
        LastStats.ReferenceOpaqueFrontToBackBatches = _opaqueBatches.FrontToBackBatchCount;
        LastStats.ReferenceOpaqueFrontToBackInstances = _opaqueBatches.FrontToBackInstanceCount;
        LastStats.ReferenceOpaqueFrontToBackFallbackReason =
            (int)_opaqueBatches.FrontToBackFallbackReason;
        LastStats.ReferenceModernStandardShaderActive = _renderCache?.Game switch
        {
            BethesdaGame.Starfield => _pipelines.StarfieldDiffuseLitOpaqueAvailable,
            _ => false
        };
        LastStats.ReferenceModernStandardBatches = _opaqueBatches.ModernStandardBatchCount;
        LastStats.ReferenceModernStandardInstances = _opaqueBatches.ModernStandardInstanceCount;
        _opaqueSubmissionPsos.Clear();
        // SF-LAYERS Part B (item 17): every frame, before the packet decision and the first opaque draw.
        BeginStarfieldLayerStacks(cmd, frameIndex, activeBatches);
        // Shadow-only casters are uploaded only when the shadow capture is armed this frame (they
        // ride AFTER each batch's main instances in the same block — see the copy pass below).
        var includeShadow = _shadowCaptureArmed;
        // Prefixes are conservative only inside the fit envelope they were classified for. If the
        // sun/ladder/Z clamp changes before the next batch publication, keep shadows correct by
        // replaying the full copied range for every cascade on those frames.
        var useCascadePrefixes = CascadeFitsCompatible(_publishedBatchSet.CascadeFit, _cascadeFit);
        // 0 = shadow capture not armed, 1 = armed with a full replay for every cascade, 2 = armed with prefixes.
        var shadowCascadePrefixState = 0;
        if (includeShadow)
        {
            shadowCascadePrefixState = useCascadePrefixes ? 2 : 1;
        }

        LastStats.ReferenceShadowCascadePrefixState = shadowCascadePrefixState;
        var packet = ResolveOpaqueSubmissionPacket(
            cmd, activeBatches, useCascadePrefixes, out var packetFallback, out var packetBuildMs);
        GpuRingBuffer12.RingAllocation packetTailAllocation = default;
        ulong packetTailInstanceAddress = 0;
        if (packet is { TailInstanceCount: > 0 })
        {
            var tailBytes = checked((uint)packet.TailInstanceCount * OpaqueSubmissionPacket12.MatrixStride);
            if (!_ringBuffer.TryAllocate(
                    frameIndex,
                    tailBytes + OpaqueSubmissionPacket12.MatrixStride - 1,
                    out packetTailAllocation,
                    alignment: 16))
            {
                // No packet command has been issued and no packet main has been excluded from the
                // census yet, so the complete legacy frame (main + tails) remains available.
                packet = null;
                packetFallback = StaticOpaquePacketFallbackReason.ShadowTailAllocationFailed;
            }
            else
            {
                var tailByteOffset = AlignUp(
                    packetTailAllocation.ByteOffset, OpaqueSubmissionPacket12.MatrixStride);
                var tailCpuPtr = packetTailAllocation.CpuPtr +
                                 (int)(tailByteOffset - packetTailAllocation.ByteOffset);
                unsafe
                {
                    var destination = new Span<Matrix4x4>(
                        (void*)tailCpuPtr, packet.TailInstanceCount);
                    var tailBindingsValid = true;
                    foreach (ref readonly var packetDraw in packet.Draws)
                    {
                        if (packetDraw.TailCount == 0)
                        {
                            continue;
                        }
                        if (packetDraw.TailPerDrawCbAddress == 0 ||
                            (ulong)packetDraw.TailInstanceBase + (uint)packetDraw.TailCount >
                            (uint)packet.TailInstanceCount)
                        {
                            tailBindingsValid = false;
                            break;
                        }
                        packetDraw.ShadowTailMatrices.Span.CopyTo(
                            destination.Slice((int)packetDraw.TailInstanceBase, packetDraw.TailCount));
                    }
                    if (!tailBindingsValid)
                    {
                        packet = null;
                        packetFallback = StaticOpaquePacketFallbackReason.BuildFailed;
                    }
                }
                if (packet is not null)
                {
                    packetTailInstanceAddress = packetTailAllocation.GpuAddress +
                                                (tailByteOffset - packetTailAllocation.ByteOffset);
                }
            }
        }

        var packetBatchCount = packet?.DrawCount ?? 0;
        var packetInstanceCount = packet?.InstanceCount ?? 0;
        var packetRunCount = packet?.RunCount ?? 0;
        LastStats.ReferenceStaticOpaquePacketActive =
            StaticOpaquePacketRequested && _opaqueIndirectSignature is not null;
        LastStats.ReferenceStaticOpaquePacketHit = packet is not null;
        LastStats.ReferenceStaticOpaquePacketBatches = packetBatchCount;
        LastStats.ReferenceStaticOpaquePacketInstances = packetInstanceCount;
        LastStats.ReferenceStaticOpaquePacketRuns = packetRunCount;
        LastStats.ReferenceStaticOpaquePacketBytes = packet is null
            ? 0
            : checked((int)packet.ByteLength);
        LastStats.ReferenceStaticOpaquePacketBuildMilliseconds = packetBuildMs;
        LastStats.ReferenceStaticOpaquePacketSavedMatrixBytes = packet is null
            ? 0
            : checked(LastStats.ReferenceStaticOpaquePacketInstances *
                      (int)OpaqueSubmissionPacket12.MatrixStride);
        LastStats.ReferenceStaticOpaquePacketSavedConstantBytes = packet is null
            ? 0
            : checked((packet.DrawCount + packet.TailDrawCount) * (int)InstanceDrawByteSize);
        LastStats.ReferenceStaticOpaquePacketSavedArgumentBytes = packet is null
            ? 0
            : checked(LastStats.ReferenceStaticOpaquePacketBatches * OpaqueIndirectCommand12.ByteStride);
        LastStats.ReferenceStaticOpaquePacketFallbackReason = (int)packetFallback;
        var totalInstances = 0;
        var activeBatchCount = 0;
        var activeMainDrawCount = 0;
        var ordinaryMainDrawCapacity = 0;
        var packetCensusDrawCursor = 0;
        for (var submissionIndex = 0; submissionIndex < activeBatches.Count; submissionIndex++)
        {
            var batchState = activeBatches[submissionIndex];
            if (batchState.Submesh.OwnerMesh is { IsDisposed: true })
            {
                batchState.FrameDrawCount = 0;
                batchState.FrameShadowOnlyCount = 0;
                continue;
            }
            var packetized = packet is not null && packet.TryTakeDraw(
                submissionIndex, batchState, ref packetCensusDrawCursor, out _);
            var sourceInstanceCount = batchState.Instances.Count;
            if (sourceInstanceCount != 0)
            {
                // One potential main-scene draw before this frame's exact instance filters run.
                activeMainDrawCount++;
            }

            // Packet inputs are validated non-empty at construction. Their persistent main and
            // optional tail never enter the transient census, so avoid even inspecting tail state.
            if (packetized)
            {
                activeBatchCount++;
                continue;
            }

            var submesh = batchState.Submesh;
            if (sourceInstanceCount != 0 && OpaqueIndirectSubmissionPolicy.IsOrdinaryLane(
                    submesh.DepthWritingBlend,
                    batchState.UsesGrassDistanceEnvelope,
                    submesh.IsDecal))
            {
                ordinaryMainDrawCapacity++;
            }
            var usefulShadowSourceCount = includeShadow
                ? ShadowCascadeSubmissionPolicy.UsefulSourceTailCount(
                    batchState.ShadowOnlyInstances.Count,
                    batchState.ShadowOnlyCascadePrefix,
                    useCascadePrefixes)
                : 0;
            var count = sourceInstanceCount + usefulShadowSourceCount;
            if (count == 0) continue;
            totalInstances += count;
            activeBatchCount++;
        }
        LastStats.ReferenceOpaqueActiveDraws = activeMainDrawCount;
        if (totalInstances == 0 && packet is null) return;

        var instanceStride = (uint)Marshal.SizeOf<Matrix4x4>();
        var instanceBytes = instanceStride * (uint)totalInstances;
        // Instance-SRV GPU address currently bound at t8 — captured per shadow draw so the shadow
        // replay can rebind exactly what each draw's uInstanceBase indexes into (the shared block,
        // or a per-batch fallback block).
        ulong boundInstanceAddress = 0;
        // Actual t8 state on the command list. Packet runs temporarily replace the legacy shared
        // binding, so the next mixed/dynamic segment must explicitly restore it.
        ulong commandListInstanceAddress = 0;
        // Fast path: one contiguous block holds every batch's world matrices (single bulk memcpy +
        // one SRV bind, per-batch draws index into it via StartInstance). When a dense frame can't
        // fit that single allocation, fall back to a per-batch block inside the loop below — the
        // frame degrades to skipping only the batches that no longer fit instead of dropping the
        // ENTIRE opaque pass (which read as "the whole city un-renders" on dense downtown frames).
        GpuRingBuffer12.RingAllocation instanceAlloc = default;
        var haveSharedBlock = totalInstances > 0 && _ringBuffer.TryAllocate(
            frameIndex, instanceBytes + instanceStride - 1, out instanceAlloc, alignment: 16);
        var refilter = _frameRefilterActive;
        // CPU-mapped base of the shared instance block, kept for the geometry draw validator: it
        // reads back the exact matrices each batch's draw will fetch (0 when there is no shared block).
        nint sharedInstanceCpuBase = 0;
        if (haveSharedBlock)
        {
            var instanceByteOffset = AlignUp(instanceAlloc.ByteOffset, instanceStride);
            var instanceCpuPtr = instanceAlloc.CpuPtr + (int)(instanceByteOffset - instanceAlloc.ByteOffset);
            sharedInstanceCpuBase = instanceCpuPtr;

            var offset = 0;
            unsafe
            {
                // Copy each batch's world matrices into the shared block. Ordinary exact-cull mode
                // uses one bulk memcpy per batch. A widened generic cull OR an enabled grass-distance
                // envelope switches to per-instance copy: generic bounds call PassesExactCull only
                // while a real frustum is armed, while grass independently restores its zero-slack
                // hard end even under the reference-frustum kill switch.
                var span = new Span<Matrix4x4>((void*)instanceCpuPtr, totalInstances);
                var packetCopyDrawCursor = 0;
                for (var submissionIndex = 0; submissionIndex < activeBatches.Count; submissionIndex++)
                {
                    var batchState = activeBatches[submissionIndex];
                    if (batchState.Submesh.OwnerMesh is { IsDisposed: true })
                    {
                        batchState.FrameDrawCount = 0;
                        batchState.FrameShadowOnlyCount = 0;
                        continue;
                    }
                    if (packet is not null && packet.TryTakeDraw(
                            submissionIndex, batchState, ref packetCopyDrawCursor, out _))
                    {
                        continue;
                    }
                    var worlds = batchState.Instances;
                    var shadowWorlds = includeShadow ? batchState.ShadowOnlyInstances : null;
                    var shadowCount = shadowWorlds is null
                        ? 0
                        : ShadowCascadeSubmissionPolicy.UsefulSourceTailCount(
                            shadowWorlds.Count,
                            batchState.ShadowOnlyCascadePrefix,
                            useCascadePrefixes);
                    var filterSpeedTreeLod = batchState.Submesh.SpeedTreeLod is not null;
                    var filterMainGrassDistance = batchState.UsesGrassDistanceEnvelope;
                    var exactMainPerInstance = GrassDistanceCullPolicy.RequiresExactPerInstanceFiltering(
                        refilter,
                        filterMainGrassDistance);
                    var animatePhysicsLite = AnimationsEnabled &&
                                             batchState.Submesh.PhysicsLiteSway is not null &&
                                             batchState.PhysicsLiteSeeds.Count == worlds.Count;
                    // Rigid node-animated statics (saloon sign): one shared delta per frame, no
                    // per-reference seed, applied to every copied instance world.
                    var animateRigidNode = AnimationsEnabled &&
                                           batchState.Submesh.RigidNodeAnimation is not null;
                    // Forces the per-instance branch while the heatmap is on (same trick as
                    // animatePhysicsLite) so every copied matrix can take its tint in the w-lanes.
                    var applyHeatmap = _frameHeatmapActive &&
                                       batchState.HeatmapFormIds.Count == worlds.Count;
                    if (worlds.Count == 0 && shadowCount == 0)
                    {
                        batchState.FrameDrawCount = 0;
                        batchState.FrameShadowOnlyCount = 0;
                        continue;
                    }
                    if (!exactMainPerInstance && !filterSpeedTreeLod && !animatePhysicsLite &&
                        !animateRigidNode && !applyHeatmap)
                    {
                        CollectionsMarshal.AsSpan(worlds).CopyTo(span.Slice(offset, worlds.Count));
                        offset += worlds.Count;
                        batchState.FrameDrawCount = worlds.Count;
                        // Nothing was dropped, so the build-time prefixes still describe the block.
                        if (useCascadePrefixes)
                        {
                            // Exactly four cascades. Array.Copy's general type/rank/bounds machinery
                            // dominated this dense steady-state loop even though every copy is only
                            // sixteen bytes (19k+ calls/frame in the FO76 profile).
                            var source = batchState.CascadePrefix;
                            var destination = batchState.FrameCascadeCount;
                            destination[0] = source[0];
                            destination[1] = source[1];
                            destination[2] = source[2];
                            destination[3] = source[3];
                        }
                        else
                        {
                            batchState.FrameCascadeCount.AsSpan().Fill(worlds.Count);
                        }
                    }
                    else
                    {
                        var worldSpan = CollectionsMarshal.AsSpan(worlds);
                        var boundsSpan = CollectionsMarshal.AsSpan(batchState.InstanceBounds);
                        var physicsSeeds = CollectionsMarshal.AsSpan(batchState.PhysicsLiteSeeds);
                        var heatmapIds = applyHeatmap
                            ? CollectionsMarshal.AsSpan(batchState.HeatmapFormIds)
                            : default;
                        var batchStart = offset;
                        // Instances are in cascade order, so the prefixes only need re-deriving against
                        // what SURVIVES the filters: as each source index crosses a build-time prefix
                        // boundary, that cascade's frame count is the number written so far.
                        var cascadeCursor = 0;
                        for (var i = 0; i < worldSpan.Length; i++)
                        {
                            while (useCascadePrefixes &&
                                   cascadeCursor < batchState.FrameCascadeCount.Length &&
                                   i >= batchState.CascadePrefix[cascadeCursor])
                            {
                                batchState.FrameCascadeCount[cascadeCursor++] = offset - batchStart;
                            }

                            if (filterMainGrassDistance && !PassesExactGrassDistance(
                                    new Vector3(boundsSpan[i].X, boundsSpan[i].Y, boundsSpan[i].Z),
                                    isGrass: true)) continue;
                            if (refilter && !PassesExactCull(boundsSpan[i])) continue;
                            if (filterSpeedTreeLod &&
                                !PassesSpeedTreeLod(batchState.Submesh, worldSpan[i], boundsSpan[i])) continue;
                            var world = animatePhysicsLite
                                ? ApplyPhysicsLiteSway(batchState.Submesh, physicsSeeds[i], worldSpan[i])
                                : worldSpan[i];
                            if (animateRigidNode)
                            {
                                world = ApplyRigidNodeAnimation(batchState.Submesh, world);
                            }
                            if (applyHeatmap)
                            {
                                // InstanceBounds xy = the instance's ABSOLUTE world center — exactly
                                // what the range test wants (the copied matrix is origin-relative).
                                ApplyFormIdHeatmapTint(
                                    ref world, heatmapIds[i], boundsSpan[i].X, boundsSpan[i].Y);
                            }
                            span[offset++] = world;
                        }

                        batchState.FrameDrawCount = offset - batchStart;
                        // Any cascade whose boundary was never crossed spans everything written.
                        while (cascadeCursor < batchState.FrameCascadeCount.Length)
                        {
                            batchState.FrameCascadeCount[cascadeCursor++] = offset - batchStart;
                        }
                    }

                    // Shadow-only casters go AFTER the main instances so the main draw's count
                    // excludes them while the shadow replay's count includes them. They do not need
                    // the camera exact-cull, but runtime SpeedTrees must still select one LOD or every
                    // generated level would overlap in the shadow map.
                    if (shadowCount > 0)
                    {
                        var filterGrassDistance = batchState.UsesGrassDistanceEnvelope;
                        var animateShadowPhysicsLite = AnimationsEnabled &&
                                                       batchState.Submesh.PhysicsLiteSway is not null &&
                                                       batchState.ShadowOnlyPhysicsLiteSeeds.Count == shadowWorlds!.Count;
                        if (!filterSpeedTreeLod && !animateShadowPhysicsLite && !animateRigidNode &&
                            !filterGrassDistance)
                        {
                            CollectionsMarshal.AsSpan(shadowWorlds!).Slice(0, shadowCount)
                                .CopyTo(span.Slice(offset, shadowCount));
                            offset += shadowCount;
                            if (useCascadePrefixes)
                            {
                                var source = batchState.ShadowOnlyCascadePrefix;
                                var destination = batchState.FrameShadowOnlyCascadeCount;
                                destination[0] = source[0];
                                destination[1] = source[1];
                                destination[2] = source[2];
                                destination[3] = source[3];
                            }
                            else
                            {
                                batchState.FrameShadowOnlyCascadeCount.AsSpan().Fill(shadowCount);
                            }
                        }
                        else
                        {
                            var shadowStart = offset;
                            var shadowSpan = CollectionsMarshal.AsSpan(shadowWorlds!).Slice(0, shadowCount);
                            var shadowPhysicsSeeds =
                                CollectionsMarshal.AsSpan(batchState.ShadowOnlyPhysicsLiteSeeds);
                            var cascadeCursor = 0;
                            for (var i = 0; i < shadowSpan.Length; i++)
                            {
                                while (useCascadePrefixes &&
                                       cascadeCursor < batchState.FrameShadowOnlyCascadeCount.Length &&
                                       i >= batchState.ShadowOnlyCascadePrefix[cascadeCursor])
                                {
                                    batchState.FrameShadowOnlyCascadeCount[cascadeCursor++] =
                                        offset - shadowStart;
                                }

                                if (filterGrassDistance && !PassesExactGrassDistance(
                                        shadowSpan[i].Translation + _frameRenderOrigin,
                                        isGrass: true)) continue;
                                if (!PassesSpeedTreeLod(batchState.Submesh, shadowSpan[i])) continue;
                                var shadowWorld = animateShadowPhysicsLite
                                    ? ApplyPhysicsLiteSway(
                                        batchState.Submesh, shadowPhysicsSeeds[i], shadowSpan[i])
                                    : shadowSpan[i];
                                if (animateRigidNode)
                                {
                                    shadowWorld = ApplyRigidNodeAnimation(batchState.Submesh, shadowWorld);
                                }
                                span[offset++] = shadowWorld;
                            }

                            shadowCount = offset - shadowStart;
                            while (cascadeCursor < batchState.FrameShadowOnlyCascadeCount.Length)
                            {
                                batchState.FrameShadowOnlyCascadeCount[cascadeCursor++] = shadowCount;
                            }
                        }
                    }
                    batchState.FrameShadowOnlyCount = shadowCount;
                }
            }

            var instanceGpuAddress = instanceAlloc.GpuAddress + (instanceByteOffset - instanceAlloc.ByteOffset);
            BindReferenceInstanceBuffer(cmd, instanceGpuAddress, ref srvBinds, ref srvBindMs);
            boundInstanceAddress = instanceGpuAddress;
            commandListInstanceAddress = instanceGpuAddress;
        }

        GpuRingBuffer12.RingAllocation indirectArgumentAllocation = default;
        var indirectArgumentBytes = checked((uint)(ordinaryMainDrawCapacity * OpaqueIndirectCommand12.ByteStride));
        var remainingRingBytes = (ulong)(_ringBuffer.AllocationLimitBytes - _ringBuffer.CurrentFrameBytes);
        // Preserve the opaque loop's existing soft-failure behavior: only spend argument bytes when
        // every active batch's main CB and worst-case shadow-tail CB still have room afterward.
        var opaqueCbReserve = ((ulong)activeBatchCount * InstanceDrawByteSize * (includeShadow ? 2UL : 1UL))
                              + GpuRingBuffer12.CbAlignment - 1;
        var indirectFallback = OpaqueIndirectSubmissionPolicy.ResolvePreallocationFallback(
            OpaqueIndirectRequested,
            _opaqueIndirectSignature is not null,
            ordinaryMainDrawCapacity,
            haveSharedBlock,
            GeometryArenaDiagnostics.Enabled,
            remainingRingBytes,
            (ulong)indirectArgumentBytes + opaqueCbReserve);
        var useOpaqueIndirect = indirectFallback == OpaqueIndirectFallbackReason.None;
        if (useOpaqueIndirect && !_ringBuffer.TryAllocate(
                frameIndex,
                indirectArgumentBytes,
                out indirectArgumentAllocation,
                alignment: 4))
        {
            useOpaqueIndirect = false;
            indirectFallback = OpaqueIndirectFallbackReason.ArgumentAllocationFailed;
        }

        // A packet-only ordinary lane has no transient argument allocation to attempt. Report the
        // successful persistent ExecuteIndirect route, rather than a misleading Disabled or
        // NoOrdinaryDraws fallback from the transient lane's preallocation policy.
        var reportedIndirectFallback = packet is not null && ordinaryMainDrawCapacity == 0
            ? OpaqueIndirectFallbackReason.None
            : indirectFallback;

        LastStats.ReferenceOpaqueIndirectActive = useOpaqueIndirect || packet is not null;
        LastStats.ReferenceOpaqueIndirectArgumentBytes = useOpaqueIndirect ? (int)indirectArgumentBytes : 0;
        LastStats.ReferenceOpaqueIndirectFallbackReason = (int)reportedIndirectFallback;

        var startInstance = 0u;
        ID3D12PipelineState? previousOpaquePso = null;
        ID3D12PipelineState? pendingIndirectPso = null;
        var pendingIndirectStart = 0;
        var pendingIndirectCount = 0;
        var indirectWriteCount = 0;
        var packetSubmissionDrawCursor = 0;
        var packetSubmissionRunCursor = 0;
        for (var submissionIndex = 0; submissionIndex < activeBatches.Count; submissionIndex++)
        {
            var batchState = activeBatches[submissionIndex];
            if (batchState.Submesh.OwnerMesh is { IsDisposed: true })
            {
                batchState.FrameDrawCount = 0;
                batchState.FrameShadowOnlyCount = 0;
                continue;
            }
            if (packet is not null && packet.TryTakeDraw(
                    submissionIndex,
                    batchState,
                    ref packetSubmissionDrawCursor,
                    out var packetDrawIndex))
            {
                ref readonly var packetDraw = ref packet.DrawAt(packetDrawIndex);
                var packetSub = packetDraw.Submesh;
                var packetDrawCount = packetDraw.InstanceCount;

                if (packet.TryTakeRun(
                        submissionIndex,
                        ref packetSubmissionRunCursor,
                        out var packetRunIndex))
                {
                    ref readonly var packetRun = ref packet.RunAt(packetRunIndex);
                    // Every draw in the run is consecutive and uses this PSO. Aggregate counters
                    // and the unique-PSO probe once without changing the surrounding mixed order.
                    LastStats.ReferenceOpaqueSurvivingDraws += packetRun.DrawCount;
                    LastStats.ReferenceOpaqueOrdinaryDraws += packetRun.DrawCount;
                    _opaqueSubmissionPsos.Add(packetRun.Pso);
                    if (previousOpaquePso is not null &&
                        !ReferenceEquals(previousOpaquePso, packetRun.Pso))
                    {
                        LastStats.ReferenceOpaquePsoTransitions++;
                    }
                    previousOpaquePso = packetRun.Pso;
                    submeshDraws += packetRun.DrawCount;
                    LastStats.ReferenceInstancedDraws += packetRun.DrawCount;
                    LastStats.ReferenceInstances += packetRun.InstanceCount;

                    // A transient indirect run owns a different argument resource and may depend on
                    // the legacy shared t8 binding. Drain it before the immutable packet changes t8.
                    FlushOpaqueIndirectRun(
                        cmd,
                        frameIndex,
                        indirectArgumentAllocation,
                        pendingIndirectStart,
                        ref pendingIndirectCount,
                        ref pendingIndirectPso,
                        ref currentPso,
                        ref drawCallMs);
                    if (commandListInstanceAddress != packet.InstanceSrvAddress)
                    {
                        BindReferenceInstanceBuffer(
                            cmd, packet.InstanceSrvAddress, ref srvBinds, ref srvBindMs);
                        commandListInstanceAddress = packet.InstanceSrvAddress;
                    }

                    var packetStarted = StartTiming();
                    if (!ReferenceEquals(currentPso, packetRun.Pso))
                    {
                        cmd.SetPipelineState(packetRun.Pso);
                        currentPso = packetRun.Pso;
                    }
                    cmd.ExecuteIndirect(
                        _opaqueIndirectSignature!,
                        (uint)packetRun.DrawCount,
                        packet.ArgumentBuffer,
                        packetRun.ArgumentBufferOffset,
                        countBuffer: null,
                        countBufferOffset: 0);
                    drawCallMs += ElapsedMilliseconds(packetStarted);
                    LastStats.ReferenceOpaqueIndirectDraws += packetRun.DrawCount;
                    LastStats.ReferenceOpaqueIndirectExecuteCalls++;
                }

                if (_mirrorCaptureArmed)
                {
                    _mirrorDraws.Add(new MirrorDraw(
                        packetDraw.VertexBufferView,
                        packetDraw.IndexBufferView,
                        packetDraw.IndexCount,
                        packetDraw.PerDrawCbAddress,
                        packet.InstanceSrvAddress,
                        packetDrawCount,
                        packetDraw.Pso, packetSub.OwnerMesh));
                }

                if (_shadowCaptureArmed)
                {
                    var packetMainCascades = new CascadeCounts(
                        packetDraw.Cascades.C0,
                        packetDraw.Cascades.C1,
                        packetDraw.Cascades.C2,
                        packetDraw.Cascades.C3);
                    if (ShadowCascadeSubmissionPolicy.HasAnyInstances(
                            packetDrawCount,
                            packetMainCascades.C0,
                            packetMainCascades.C1,
                            packetMainCascades.C2,
                            packetMainCascades.C3))
                    {
                        _shadowDraws.Add(new ShadowDraw(
                            packetDraw.VertexBufferView,
                            packetDraw.IndexBufferView,
                            packetDraw.IndexCount,
                            packetDraw.PerDrawCbAddress,
                            packet.InstanceSrvAddress,
                            packetDrawCount,
                            packetSub.AlphaTest,
                            packetMainCascades,
                            UsesTallGrassWind: false,
                            IsFo4BendableSpline: Fo4SplineShadowDiagnosticPolicy.IsCaster(
                                _renderCache?.Game ?? BethesdaGame.Unknown, packetSub.IsBendableSplineWind),
                            OwnerMesh: packetSub.OwnerMesh,
                            IsDynamic: IsDynamicShadowCaster(packetSub, usesTallGrassWind: false),
                            PositionOnly: IsPositionOnlyShadowCaster(packetSub, usesTallGrassWind: false)));
                    }

                    if (packetDraw.TailCount > 0)
                    {
                        var tailCascades = new CascadeCounts(
                            packetDraw.TailCascades.C0,
                            packetDraw.TailCascades.C1,
                            packetDraw.TailCascades.C2,
                            packetDraw.TailCascades.C3);
                        _shadowDraws.Add(new ShadowDraw(
                            packetDraw.VertexBufferView,
                            packetDraw.IndexBufferView,
                            packetDraw.IndexCount,
                            packetDraw.TailPerDrawCbAddress,
                            packetTailInstanceAddress,
                            packetDraw.TailCount,
                            packetSub.AlphaTest,
                            tailCascades,
                            UsesTallGrassWind: false,
                            IsFo4BendableSpline: Fo4SplineShadowDiagnosticPolicy.IsCaster(
                                _renderCache?.Game ?? BethesdaGame.Unknown, packetSub.IsBendableSplineWind),
                            OwnerMesh: packetSub.OwnerMesh,
                            IsDynamic: IsDynamicShadowCaster(packetSub, usesTallGrassWind: false),
                            PositionOnly: IsPositionOnlyShadowCaster(packetSub, usesTallGrassWind: false)));
                    }
                }

                if (packetDrawCount > 0)
                {
                    ObserveFo4BendableSplineWindDraw(packetSub, packetDrawCount);
                }

                continue;
            }

            var batch = batchState.Instances;
            var shadowOnly = includeShadow ? batchState.ShadowOnlyInstances : null;
            var usefulShadowSourceCount = shadowOnly is null
                ? 0
                : ShadowCascadeSubmissionPolicy.UsefulSourceTailCount(
                    shadowOnly.Count,
                    batchState.ShadowOnlyCascadePrefix,
                    useCascadePrefixes);
            if (batch.Count == 0 && usefulShadowSourceCount == 0) continue;

            var drawStartInstance = startInstance;
            var drawInstanceCpuBase = sharedInstanceCpuBase;
            int drawCount;
            int shadowCount;
            if (!haveSharedBlock)
            {
                // Per-batch fallback block: small (count × 64 B), so it fits where the frame-wide
                // block could not. Rebind the instance SRV at this batch's base and draw from 0.
                var fallbackShadowCount = usefulShadowSourceCount;
                var batchBytes = instanceStride * (uint)(batch.Count + fallbackShadowCount);
                if (!_ringBuffer.TryAllocate(
                        frameIndex, batchBytes + instanceStride - 1, out var batchAlloc, alignment: 16))
                {
                    LastFrameDrawsTruncated += batch.Count;
                    continue;
                }

                var batchByteOffset = AlignUp(batchAlloc.ByteOffset, instanceStride);
                var batchCpuPtr = batchAlloc.CpuPtr + (int)(batchByteOffset - batchAlloc.ByteOffset);
                var filterSpeedTreeLod = batchState.Submesh.SpeedTreeLod is not null;
                var filterMainGrassDistance = batchState.UsesGrassDistanceEnvelope;
                var exactMainPerInstance = GrassDistanceCullPolicy.RequiresExactPerInstanceFiltering(
                    refilter,
                    filterMainGrassDistance);
                var animatePhysicsLite = AnimationsEnabled &&
                                         batchState.Submesh.PhysicsLiteSway is not null &&
                                         batchState.PhysicsLiteSeeds.Count == batch.Count;
                var animateRigidNode = AnimationsEnabled &&
                                       batchState.Submesh.RigidNodeAnimation is not null;
                // Same per-instance forcing as the shared block: the tint rides the copied matrix.
                var applyHeatmap = _frameHeatmapActive &&
                                   batchState.HeatmapFormIds.Count == batch.Count;
                unsafe
                {
                    var span = new Span<Matrix4x4>((void*)batchCpuPtr, batch.Count + fallbackShadowCount);
                    if (!exactMainPerInstance && !filterSpeedTreeLod && !animatePhysicsLite &&
                        !animateRigidNode && !applyHeatmap)
                    {
                        CollectionsMarshal.AsSpan(batch).CopyTo(span);
                        drawCount = batch.Count;
                    }
                    else
                    {
                        var worldSpan = CollectionsMarshal.AsSpan(batch);
                        var boundsSpan = CollectionsMarshal.AsSpan(batchState.InstanceBounds);
                        var physicsSeeds = CollectionsMarshal.AsSpan(batchState.PhysicsLiteSeeds);
                        var heatmapIds = applyHeatmap
                            ? CollectionsMarshal.AsSpan(batchState.HeatmapFormIds)
                            : default;
                        drawCount = 0;
                        for (var i = 0; i < worldSpan.Length; i++)
                        {
                            if (filterMainGrassDistance && !PassesExactGrassDistance(
                                    new Vector3(boundsSpan[i].X, boundsSpan[i].Y, boundsSpan[i].Z),
                                    isGrass: true)) continue;
                            if (refilter && !PassesExactCull(boundsSpan[i])) continue;
                            if (filterSpeedTreeLod &&
                                !PassesSpeedTreeLod(batchState.Submesh, worldSpan[i], boundsSpan[i])) continue;
                            var world = animatePhysicsLite
                                ? ApplyPhysicsLiteSway(batchState.Submesh, physicsSeeds[i], worldSpan[i])
                                : worldSpan[i];
                            if (animateRigidNode)
                            {
                                world = ApplyRigidNodeAnimation(batchState.Submesh, world);
                            }
                            if (applyHeatmap)
                            {
                                ApplyFormIdHeatmapTint(
                                    ref world, heatmapIds[i], boundsSpan[i].X, boundsSpan[i].Y);
                            }
                            span[drawCount++] = world;
                        }
                    }

                    // Shadow-only casters after the main instances (same contract as the shared block).
                    if (fallbackShadowCount > 0)
                    {
                        var filterGrassDistance = batchState.UsesGrassDistanceEnvelope;
                        var animateShadowPhysicsLite = AnimationsEnabled &&
                                                       batchState.Submesh.PhysicsLiteSway is not null &&
                                                       batchState.ShadowOnlyPhysicsLiteSeeds.Count == shadowOnly!.Count;
                        if (!filterSpeedTreeLod && !animateShadowPhysicsLite && !animateRigidNode &&
                            !filterGrassDistance)
                        {
                            CollectionsMarshal.AsSpan(shadowOnly!).Slice(0, fallbackShadowCount)
                                .CopyTo(span.Slice(drawCount, fallbackShadowCount));
                            shadowCount = fallbackShadowCount;
                        }
                        else
                        {
                            shadowCount = 0;
                            var shadowSpan = CollectionsMarshal.AsSpan(shadowOnly!).Slice(0, fallbackShadowCount);
                            var shadowPhysicsSeeds =
                                CollectionsMarshal.AsSpan(batchState.ShadowOnlyPhysicsLiteSeeds);
                            for (var i = 0; i < shadowSpan.Length; i++)
                            {
                                if (filterGrassDistance && !PassesExactGrassDistance(
                                        shadowSpan[i].Translation + _frameRenderOrigin,
                                        isGrass: true)) continue;
                                if (!PassesSpeedTreeLod(batchState.Submesh, shadowSpan[i])) continue;
                                var shadowWorld = animateShadowPhysicsLite
                                    ? ApplyPhysicsLiteSway(
                                        batchState.Submesh, shadowPhysicsSeeds[i], shadowSpan[i])
                                    : shadowSpan[i];
                                if (animateRigidNode)
                                {
                                    shadowWorld = ApplyRigidNodeAnimation(batchState.Submesh, shadowWorld);
                                }
                                span[drawCount + shadowCount++] = shadowWorld;
                            }
                        }
                    }
                    else
                    {
                        shadowCount = 0;
                    }
                }
                // The fallback compacts each batch into its own ring allocation and historically
                // left these frame-prefix arrays carrying stale values from the prior shared-block
                // frame. Uniform counts are conservative and correct for this already-degraded path.
                batchState.FrameCascadeCount.AsSpan().Fill(drawCount);
                batchState.FrameShadowOnlyCascadeCount.AsSpan().Fill(shadowCount);
                if (drawCount + shadowCount == 0) continue;

                var batchInstanceAddress = batchAlloc.GpuAddress + (batchByteOffset - batchAlloc.ByteOffset);
                BindReferenceInstanceBuffer(cmd, batchInstanceAddress, ref srvBinds, ref srvBindMs);
                boundInstanceAddress = batchInstanceAddress;
                commandListInstanceAddress = batchInstanceAddress;
                drawStartInstance = 0;
                drawInstanceCpuBase = batchCpuPtr;
            }
            else
            {
                drawCount = batchState.FrameDrawCount;
                shadowCount = batchState.FrameShadowOnlyCount;
                if (drawCount + shadowCount == 0) continue;
            }

            var sub = batchState.Submesh;
            // SF-LAYERS Part B (B16, owner choice 7, provisional): a stack-only submesh without a stack index this
            // frame draws nothing (no color, shadow or mirror draw, never a fallback); its copied instance range
            // still advances the running base.
            if (ResolveStarfieldStackIndex(batchState) == 0 &&
                StarfieldLayerStackFrameTable12.ChoiceWithoutStack(sub) == StarfieldLayerDrawChoice.Nothing)
            {
                startInstance += (uint)(drawCount + shadowCount);
                continue;
            }

            // Retail FO3/FNV TallGrass and TES4's instanced blend-grass route have no matching
            // depth/caster permutation. The batch-level grass marker is not game-specific, hence
            // the separate route gates (Skyrim and ordinary FO3/FNV grass must remain untouched).
            var fnvGrassNeverCasts = _tallGrassWindSupported && sub.IsTallGrass;
            var grassNeverCasts = fnvGrassNeverCasts
                                  || (_instancedBlendGrassSupported && batchState.UsesGrassDistanceEnvelope);
            // Video-settings "Tree canopy shadows" is a caster-only gate; color stays visible.
            var treeNeverCasts = !_treeShadowsEnabled &&
                                 (sub.IsSpeedTreeBranch || sub.IsLeafBillboard || sub.SpeedTreeLod is not null);
            var tailHasCascadeInstances =
                ShadowCascadeSubmissionPolicy.HasAnyInstances(
                    shadowCount, batchState.FrameShadowOnlyCascadeCount);
            var shadowCasterEligible = _shadowCaptureArmed &&
                                       !sub.IsDecal && !grassNeverCasts && !treeNeverCasts;
            var canCaptureShadowTail = shadowCasterEligible && tailHasCascadeInstances;
            if (drawCount == 0 && !canCaptureShadowTail)
            {
                // No color command and no addressable shadow instance: do not manufacture main-pass
                // PSO/root/IA work for a batch that cannot submit anything. The copied span still
                // owns this range, so preserve the next batch's instance base.
                startInstance += (uint)shadowCount;
                continue;
            }

            if (drawCount > 0 && commandListInstanceAddress != boundInstanceAddress)
            {
                BindReferenceInstanceBuffer(
                    cmd, boundInstanceAddress, ref srvBinds, ref srvBindMs);
                commandListInstanceAddress = boundInstanceAddress;
            }

            var ordinaryLane = OpaqueIndirectSubmissionPolicy.IsOrdinaryLane(
                sub.DepthWritingBlend,
                batchState.UsesGrassDistanceEnvelope,
                sub.IsDecal);
            if (drawCount > 0)
            {
                // These are post-filter main-scene commands, before the opt-in geometry validator.
                // They are the commands an ExecuteIndirect/grouping path would need to represent.
                LastStats.ReferenceOpaqueSurvivingDraws++;
                _opaqueSubmissionPsos.Add(batchState.Pso);
                if (previousOpaquePso is not null &&
                    !ReferenceEquals(previousOpaquePso, batchState.Pso))
                {
                    LastStats.ReferenceOpaquePsoTransitions++;
                }
                previousOpaquePso = batchState.Pso;

                // Mutually-exclusive order lanes. Ordinary opaque/cutout draws can be PSO-grouped;
                // decals retain their overlay order; depth-writing blended grass retains the
                // grass-last correctness boundary. Cutout grass is separated because the registry
                // deliberately keeps it in that same late lane for early-Z efficiency.
                var submesh = batchState.Submesh;
                if (submesh.DepthWritingBlend)
                {
                    // A blended shape reaches this opaque-instanced path only through the explicit
                    // instanced-grass admission above. Classify it even if its distance envelope is
                    // disabled, since DepthWritingBlend is the correctness-relevant order boundary.
                    LastStats.ReferenceOpaqueGrassDepthWriteDraws++;
                }
                else if (batchState.UsesGrassDistanceEnvelope)
                {
                    LastStats.ReferenceOpaqueGrassCutoutDraws++;
                }
                else if (submesh.IsDecal)
                {
                    LastStats.ReferenceOpaqueDecalDraws++;
                }
                else if (ordinaryLane)
                {
                    LastStats.ReferenceOpaqueOrdinaryDraws++;
                }
            }

            var submitIndirect = useOpaqueIndirect && drawCount > 0 && ordinaryLane;
            if (pendingIndirectCount > 0 && drawCount > 0 &&
                (!submitIndirect || OpaqueIndirectSubmissionPolicy.BeginsNewRun(
                    pendingIndirectCount,
                    pendingIndirectPso,
                    batchState.Pso)))
            {
                FlushOpaqueIndirectRun(
                    cmd,
                    frameIndex,
                    indirectArgumentAllocation,
                    pendingIndirectStart,
                    ref pendingIndirectCount,
                    ref pendingIndirectPso,
                    ref currentPso,
                    ref drawCallMs);
            }

            if (!submitIndirect && drawCount > 0 && !ReferenceEquals(currentPso, batchState.Pso))
            {
                cmd.SetPipelineState(batchState.Pso);
                currentPso = batchState.Pso;
            }

            // Per-batch material/texture state pulled from the submesh (the batch key) — these
            // are identical for every instance in the batch, so they live here, not per instance.
            if (drawCount > 0 &&
                (sub.IsSpeedTreeBranch || sub.IsLeafBillboard || sub.SpeedTreeLod is not null))
            {
                var lod = sub.SpeedTreeLod;
                var component = lod?.Component
                                ?? (sub.IsLeafBillboard
                                    ? SpeedTreeLodComponent.Leaf
                                    : SpeedTreeLodComponent.Branch);
                switch (component)
                {
                    case SpeedTreeLodComponent.Branch:
                        LastStats.ReferenceSpeedTreeBranchInstances += drawCount;
                        break;
                    case SpeedTreeLodComponent.Leaf:
                        LastStats.ReferenceSpeedTreeLeafInstances += drawCount;
                        break;
                    case SpeedTreeLodComponent.Billboard:
                        LastStats.ReferenceSpeedTreeBillboardInstances += drawCount;
                        break;
                }

                if (lod is { } metadata)
                {
                    LastStats.ReferenceSpeedTreeMinimumLod =
                        LastStats.ReferenceSpeedTreeMinimumLod < 0
                            ? metadata.Level
                            : Math.Min(LastStats.ReferenceSpeedTreeMinimumLod, metadata.Level);
                    LastStats.ReferenceSpeedTreeMaximumLod =
                        Math.Max(LastStats.ReferenceSpeedTreeMaximumLod, metadata.Level);
                }
            }
            var instanceDraw = BuildOpaqueInstanceDrawConstants(
                batchState, drawStartInstance, out var textureState);
            if (!_ringBuffer.TryAllocate(frameIndex, InstanceDrawByteSize, out var instanceDrawAlloc, GpuRingBuffer12.CbAlignment))
            {
                LastFrameDrawsTruncated += batch.Count;
                break;
            }
            unsafe { *(InstanceDrawConstants*)instanceDrawAlloc.CpuPtr = instanceDraw; }
            if (drawCount > 0 && !submitIndirect)
            {
                cmd.SetGraphicsRootConstantBufferView(
                    GpuRootSignature12.Slots.PerDrawCbv, instanceDrawAlloc.GpuAddress);
            }
            // FALLOUT_VIEWER_GEOMETRY_VALIDATE: prove the geometry views and compacted instance
            // matrices this draw will read are sane. A violation only suppresses the cmd.* calls
            // (under _SKIP_DRAW) — the startInstance accounting below MUST advance regardless,
            // because every batch's instances were already compacted at fixed offsets.
            var drawLiveness = !GeometryArenaDiagnostics.Enabled ||
                               GeometryDrawValidator12.ValidateOpaqueDraw(
                                   batchState, _meshCache, drawInstanceCpuBase, drawStartInstance,
                                   drawCount, shadowCount, _framesSinceBuild, _lastBuildEvictionGen,
                                   _frameReusedBatches);

            if (drawCount > 0)
            {
                if (submitIndirect)
                {
                    if (drawLiveness)
                    {
                        if (pendingIndirectCount == 0)
                        {
                            pendingIndirectStart = indirectWriteCount;
                            pendingIndirectPso = batchState.Pso;
                        }

                        var command = new OpaqueIndirectCommand12
                        {
                            PerDrawCbAddress = instanceDrawAlloc.GpuAddress,
                            VertexBufferView = sub.EffectiveVertexBufferView,
                            IndexBufferView = sub.IndexBufferView,
                            Draw = new OpaqueIndirectDrawIndexedArguments
                            {
                                IndexCountPerInstance = (uint)sub.IndexCount,
                                InstanceCount = (uint)drawCount,
                                StartIndexLocation = 0,
                                BaseVertexLocation = 0,
                                StartInstanceLocation = 0,
                            },
                        };
                        unsafe
                        {
                            var destination = (byte*)indirectArgumentAllocation.CpuPtr
                                              + (indirectWriteCount * OpaqueIndirectCommand12.ByteStride);
                            *(OpaqueIndirectCommand12*)destination = command;
                        }

                        indirectWriteCount++;
                        pendingIndirectCount++;
                        ObserveFnvActiveAdtBaseDraw(sub, textureState, drawCount);
                        ObserveFo4BendableSplineWindDraw(sub, drawCount);
                    }
                }
                else
                {
                    cmd.IASetVertexBuffers(0, batchState.Submesh.EffectiveVertexBufferView);
                    cmd.IASetIndexBuffer(batchState.Submesh.IndexBufferView);
                    if (drawLiveness)
                    {
                        // The main scene draw excludes the shadow-only tail of the instance range.
                        cmd.DrawIndexedInstanced((uint)batchState.Submesh.IndexCount, (uint)drawCount, 0, 0, 0);
                        LastStats.ReferenceOpaqueDirectDraws++;
                        ObserveFnvActiveAdtBaseDraw(sub, textureState, drawCount);
                        ObserveFnvAdTargetInstancedDraw(
                            sub, textureState, instanceDraw.AlphaState,
                            drawInstanceCpuBase, drawStartInstance, drawCount);
                        ObserveFo4BendableSplineWindDraw(sub, drawCount);
                        if (batchState.UsesTallGrassWind)
                        {
                            LastStats.ReferenceTallGrassInstancedDraws++;
                            LastStats.ReferenceTallGrassInstancedInstances += drawCount;
                            ObserveTallGrassWaveMultiplier(batchState.GrassWaveMultiplier);
                        }
                    }
                }
            }
            // Water-reflection mirror capture: MAIN-frustum draws only (never the shadow-only
            // tail — the mirror wants the visible set), original PSO + the per-draw CB / t8
            // window just bound. Decals are coplanar overlays that need their own biased mirror
            // PSO (excluded v1); grass reuses the caster classification — retail's default
            // reflection is land + sky (bUseWaterReflectionsMisc/Statics/Trees ship 0) and no
            // grass ini exists at all. SF-LAYERS Part B (B16, B17): the mirror replays through the uber twin, which
            // draws no stack: a stack candidate replays its B17 fallback, a stack-only submesh is not replayed.
            if (_mirrorCaptureArmed && drawCount > 0 && drawLiveness &&
                !sub.IsDecal && !grassNeverCasts &&
                StarfieldLayerStackFrameTable12.ChoiceWithoutStack(sub) != StarfieldLayerDrawChoice.Nothing)
            {
                _mirrorDraws.Add(new MirrorDraw(
                    sub.EffectiveVertexBufferView, sub.IndexBufferView, sub.IndexCount,
                    instanceDrawAlloc.GpuAddress, boundInstanceAddress, drawCount, batchState.Pso, sub.OwnerMesh));
            }
            var mainCascades = CascadeCounts.From(batchState.FrameCascadeCount, drawCount);
            var shadowTailCascades =
                CascadeCounts.From(batchState.FrameShadowOnlyCascadeCount, shadowCount);
            var mainHasCascadeInstances = ShadowCascadeSubmissionPolicy.HasAnyInstances(
                drawCount,
                mainCascades.C0,
                mainCascades.C1,
                mainCascades.C2,
                mainCascades.C3);
            if (shadowCasterEligible && drawLiveness &&
                (mainHasCascadeInstances || tailHasCascadeInstances))
            {
                // Record this draw for the frame-end shadow replay: the ring-buffer CB just bound
                // (uInstanceBase et al.) + the t8 instance block it indexes stay valid until the
                // frame's allocations are recycled, i.e. exactly the replay window. The replay's
                // instance count INCLUDES the shadow-only casters appended after the main range.
                // The shadow-only casters sit AFTER the main range, so a cascade's set spans two
                // disjoint sub-ranges — which the replay cannot express, since it may only truncate a
                // draw's instance count from the tail (the start offset lives in the immutable CB just
                // bound). Emit the tail as its own draw with its own instance base so each range stays
                // a clean prefix. Its CB is allocated HERE, inside the main pass, so the shadow pass's
                // protected ring reservation is unaffected.
                var shadowTailCb = 0UL;
                if (tailHasCascadeInstances &&
                    _ringBuffer.TryAllocate(
                        frameIndex, InstanceDrawByteSize, out var shadowTailAlloc,
                        GpuRingBuffer12.CbAlignment))
                {
                    unsafe
                    {
                        *(InstanceDrawConstants*)shadowTailAlloc.CpuPtr =
                            instanceDraw with { InstanceBase = drawStartInstance + (uint)drawCount };
                    }

                    shadowTailCb = shadowTailAlloc.GpuAddress;
                }

                if (tailHasCascadeInstances && shadowTailCb == 0UL)
                {
                    // No room for the tail's own CB: fall back to one unculled draw covering both
                    // ranges. Correct, just not cascade-culled for this batch this frame.
                    _shadowDraws.Add(new ShadowDraw(
                        sub.EffectiveVertexBufferView, sub.IndexBufferView, sub.IndexCount,
                        instanceDrawAlloc.GpuAddress, boundInstanceAddress, drawCount + shadowCount,
                        sub.AlphaTest, CascadeCounts.Uniform(drawCount + shadowCount),
                        batchState.UsesTallGrassWind,
                        IsFo4BendableSpline: Fo4SplineShadowDiagnosticPolicy.IsCaster(
                            _renderCache?.Game ?? BethesdaGame.Unknown, sub.IsBendableSplineWind),
                        OwnerMesh: sub.OwnerMesh,
                        IsDynamic: IsDynamicShadowCaster(sub, batchState.UsesTallGrassWind),
                        PositionOnly: IsPositionOnlyShadowCaster(sub, batchState.UsesTallGrassWind)));
                }
                else
                {
                    if (mainHasCascadeInstances)
                    {
                        _shadowDraws.Add(new ShadowDraw(
                            sub.EffectiveVertexBufferView, sub.IndexBufferView, sub.IndexCount,
                            instanceDrawAlloc.GpuAddress, boundInstanceAddress, drawCount,
                            sub.AlphaTest, mainCascades, batchState.UsesTallGrassWind,
                            IsFo4BendableSpline: Fo4SplineShadowDiagnosticPolicy.IsCaster(
                                _renderCache?.Game ?? BethesdaGame.Unknown, sub.IsBendableSplineWind),
                        OwnerMesh: sub.OwnerMesh,
                        IsDynamic: IsDynamicShadowCaster(sub, batchState.UsesTallGrassWind),
                        PositionOnly: IsPositionOnlyShadowCaster(sub, batchState.UsesTallGrassWind)));
                    }

                    if (tailHasCascadeInstances)
                    {
                        _shadowDraws.Add(new ShadowDraw(
                            sub.EffectiveVertexBufferView, sub.IndexBufferView, sub.IndexCount,
                            shadowTailCb, boundInstanceAddress, shadowCount,
                            sub.AlphaTest,
                            shadowTailCascades,
                            // Tall-grass shadow telemetry is attributed to the main draw only, so the
                            // tail must not double-count it.
                            UsesTallGrassWind: false,
                            IsFo4BendableSpline: Fo4SplineShadowDiagnosticPolicy.IsCaster(
                                _renderCache?.Game ?? BethesdaGame.Unknown, sub.IsBendableSplineWind),
                        OwnerMesh: sub.OwnerMesh,
                        IsDynamic: IsDynamicShadowCaster(sub, batchState.UsesTallGrassWind),
                        PositionOnly: IsPositionOnlyShadowCaster(sub, batchState.UsesTallGrassWind)));
                    }
                }
                if (batchState.UsesTallGrassWind)
                {
                    ObserveTallGrassWaveMultiplier(batchState.GrassWaveMultiplier);
                }
#pragma warning disable S1244 // exactly-zero rock/rustle amounts mean wind authored off by design
                if (sub.IsLeafBillboard &&
                    sub.SpeedTreeLod?.Component != SpeedTreeLodComponent.Billboard &&
                    (_wind.X != 0f || _wind.Z != 0f))
#pragma warning restore S1244
                {
                    // Swaying canopy in the map → the host re-renders it every frame (rock/rustle
                    // AMOUNTS gate motion; the phases advance regardless).
                    ShadowDrawsIncludeAnimatedLeaves = true;
                }
                if (sub.AnimatedVertexBufferView is not null)
                {
                    // A CPU-skinned pose is casting: its ring VB is only valid this frame, so the
                    // host must re-render the map every frame it casts (same as animated leaves).
                    ShadowDrawsIncludeAnimatedMeshes = true;
                }
                if (AnimationsEnabled &&
                    (sub.PhysicsLiteSway is not null || sub.RigidNodeAnimation is not null))
                {
                    // Reuse the host's general animated-mesh shadow contract: physics-lite and
                    // rigid node animation change only per-instance matrices, but they have the
                    // same requirement that a cached sun map be refreshed every frame while the
                    // GUI Animations switch is on.
                    ShadowDrawsIncludeAnimatedMeshes = true;
                }
                if (AnimationsEnabled && batchState.UsesTallGrassWind)
                {
                    // TallGrass changes only in the VS, just like physics-lite changes only its
                    // instance matrix. Its recovered minimum amplitude remains nonzero even at
                    // weather strength zero, so the cached sun map must always advance while enabled.
                    ShadowDrawsIncludeAnimatedMeshes = true;
                }
                if (AnimationsEnabled && sub.IsBendableSplineWind)
                {
                    // Spline motion executes in the shared main/shadow VS with this draw's CB.
                    // Refresh a cached sun map while such a caster is present so both phases agree.
                    ShadowDrawsIncludeAnimatedMeshes = true;
                }
            }
            startInstance += (uint)(drawCount + shadowCount);
            if (drawCount > 0)
            {
                // These counters describe color submissions; shadow-only records replay later and
                // have their own per-cascade submitted-draw/instance telemetry.
                submeshDraws++;
                LastStats.ReferenceInstancedDraws++;
                LastStats.ReferenceInstances += drawCount;
            }
        }

        FlushOpaqueIndirectRun(
            cmd,
            frameIndex,
            indirectArgumentAllocation,
            pendingIndirectStart,
            ref pendingIndirectCount,
            ref pendingIndirectPso,
            ref currentPso,
            ref drawCallMs);

        LastStats.ReferenceBatches = activeBatchCount;
        LastStats.ReferenceOpaqueUniquePsos = _opaqueSubmissionPsos.Count;
    }

    private void FlushOpaqueIndirectRun(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        GpuRingBuffer12.RingAllocation argumentAllocation,
        int pendingStart,
        ref int pendingCount,
        ref ID3D12PipelineState? pendingPso,
        ref ID3D12PipelineState? currentPso,
        ref double drawCallMs)
    {
        if (pendingCount == 0)
        {
            return;
        }

        var pso = pendingPso ?? throw new InvalidOperationException(
            "An opaque indirect run has commands but no pipeline state.");
        var started = StartTiming();
        if (!ReferenceEquals(currentPso, pso))
        {
            cmd.SetPipelineState(pso);
            currentPso = pso;
        }

        var commandSignature = _opaqueIndirectSignature ?? throw new InvalidOperationException(
            "An opaque indirect run cannot execute without a command signature.");
        cmd.ExecuteIndirect(
            commandSignature: commandSignature,
            maxCommandCount: (uint)pendingCount,
            argumentBuffer: argumentAllocation.Buffer!,
            argumentBufferOffset: argumentAllocation.ByteOffset
                                  + ((ulong)pendingStart * OpaqueIndirectCommand12.ByteStride),
            countBuffer: null,
            countBufferOffset: 0);
        drawCallMs += ElapsedMilliseconds(started);
        LastStats.ReferenceOpaqueIndirectDraws += pendingCount;
        LastStats.ReferenceOpaqueIndirectExecuteCalls++;
        pendingCount = 0;
        pendingPso = null;
    }

    /// <summary>Drops every persistent transparent constant block and the submesh objects its tables hold.</summary>
    private void ClearBlendedStaticConstants() => _blendedStatic?.Clear();

    /// <summary>
    ///     Whether this transparent pass may serve static draws from persistent constant blocks. The heatmap
    ///     rewrites per-draw data and the blend trace inspects each draw, so either keeps every draw on the
    ///     per-frame path; the rest is decided by <see cref="BlendedStaticConstants12.BeginPass" />. Every
    ///     transparent pass asks, the live view's and a capture's alike, so a capture draws with the same code.
    /// </summary>
    private bool BeginBlendedStaticPass(int frameIndex) =>
        _blendedStatic is not null && !_frameHeatmapActive && BlendTraceFormId == 0 &&
        _blendedStatic.BeginPass(frameIndex, _publishedBatchSet, _stagingBatchSet);

    /// <summary>
    ///     Decides, in the key loop and in list order, whether a selected draw is served from its persistent
    ///     block: it must have a slot, be drawable by the exact tests of this frame, and have a material whose
    ///     lanes of this pass allow it. Its pipeline state is resolved exactly as the sorted loop resolves it.
    /// </summary>
    private void ClassifyBlendedStaticDraw(int drawIndex, in BlendedReferenceDraw draw,
        ref ReferenceBlendPass12 blendPass)
    {
        var statics = _blendedStatic!;
        if (!statics.HasSlot(drawIndex))
        {
            return;
        }

        // The drawable test of ReserveNearestBlendedDrawConstants.
        var drawable = draw.Submesh.OwnerMesh is not { IsDisposed: true } &&
                       draw.Submesh.EffectiveIndexCount > 0 &&
                       (!_frameRefilterActive || PassesExactCull(draw.ReferenceBounds)) &&
                       PassesExactGrassDistance(draw.SourceWorld.Translation, draw.IsGrass);
        if (!drawable)
        {
            return;
        }

        if (!statics.TryGetMaterial(drawIndex, out var version, out var eligible))
        {
            var lanes = BuildBlendedMaterialLanes(in draw);
            eligible = BlendedStaticConstantsPolicy.AreLanesEligible(in lanes, _classicSpecularLodProfile.Enabled);
            version = statics.SetMaterial(drawIndex, in lanes, eligible);
        }

        if (!eligible)
        {
            return;
        }

        // The pipeline state the sorted loop resolves for the same draw.
        var engineRule = _lastBuildStreamActive && EngineZWriteEnabled;
        var writesDepth = !draw.Submesh.IsBillboard &&
                          (engineRule
                              ? !draw.Submesh.EngineZWriteOff
                              : draw.Submesh.DepthWritingBlend);
        var depthTestOff = engineRule && draw.Submesh.DepthTestOff;
        var depthWrite = _lastBuildStreamActive ? writesDepth : IsSortedDepthWritingHair(draw.Submesh);
        var key = new ReferenceBlendPipelineKey(draw.Submesh.SrcBlendMode, draw.Submesh.DstBlendMode,
            draw.Submesh.DoubleSided, draw.Submesh.IsDecal, depthTestOff);
        statics.Classify(drawIndex, version, blendPass.Resolve(_pipelines, key,
            depthWrite: depthWrite, grassRoute: draw.IsGrass));
    }

    /// <summary>
    ///     Draws a static draw after the water interleave handling. A current draw is served from its block. A
    ///     stale draw goes through <see cref="DrawBlendedSubmesh" /> with its persistent block as the
    ///     allocation, so the block holds exactly what the per-frame path writes, and is then recorded as written.
    /// </summary>
    /// <returns>False when nothing was drawn, so the caller counts no draw.</returns>
    private bool DrawBlendedStaticSubmesh(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        in BlendedReferenceDraw draw,
        int drawIndex,
        byte staticClass,
        bool sceneDepthSampled,
        ref ID3D12PipelineState? currentPso)
    {
        var statics = _blendedStatic!;
        if (staticClass == BlendedStaticConstants12.Current)
        {
            statics.DrawCurrent(cmd, drawIndex, ref currentPso);
            LastStats.ReferenceBlendedDraws++;
            return true;
        }

        if (draw.Submesh.OwnerMesh is { IsDisposed: true })
        {
            // DrawBlendedSubmesh would write nothing, and a block that was not written must not be recorded.
            return false;
        }

        var block = statics.BeginRewrite(drawIndex, out var pso);
        DrawBlendedSubmesh(cmd, frameIndex, in draw, pso, block, sceneDepthSampled, ref currentPso);
        statics.EndRewrite(drawIndex, in draw);
        return true;
    }

    /// <summary>Selects original draw indices without copying the published draw structs.</summary>
    private int SelectBlendedDrawIndices(
        ReadOnlySpan<BlendedReferenceDraw> draws,
        Span<int> order,
        DeferredWaterPartition waterPartition,
        IWaterHeightProbe? probe,
        float cameraZ,
        float maxQueuedWaterHeight)
    {
        if (waterPartition == DeferredWaterPartition.All || probe is null)
        {
            for (var i = 0; i < draws.Length; i++)
            {
                order[i] = i;
            }
            return draws.Length;
        }

        var selectedCount = 0;
        _waterClassifications.Begin(
            _blendedDraws, _capturedRecordingGeneration, probe, cameraZ, draws.Length);
        var belowCount = 0;
        var aboveCount = 0;
        var surfaceSum = 0f;
        for (var drawIndex = 0; drawIndex < draws.Length; drawIndex++)
        {
            ref readonly var draw = ref draws[drawIndex];
            // Each draw is tested against the water surface local to its OWN XY — no single
            // global plane works across a view containing several water bodies at different
            // heights (see WaterTransparencyPartition for the measured failure).
            var below = _waterClassifications.IsWhollyBelow(
                drawIndex,
                draw.WorldBoundsCenterXY.X,
                draw.WorldBoundsCenterXY.Y,
                draw.WorldBoundsMaxZ,
                out var surface);
            // The complement classification is GLOBAL on purpose: "no drawn surface can occlude
            // this" must hold against every queued water body, so it tests the frame's highest
            // queued surface (NaN outside the unified stream = the class is empty and
            // NotWhollyBelow keeps its legacy meaning). Disjoint from below by construction —
            // a draw wholly under its local surface cannot have its bottom above the maximum.
            var above = !below && WaterTransparencyPartition.IsWhollyAboveAllWater(
                draw.WorldBoundsMinZ, cameraZ, maxQueuedWaterHeight);
            if (below)
            {
                belowCount++;
                surfaceSum += surface;
            }
            else if (above)
            {
                aboveCount++;
            }

            if ((waterPartition == DeferredWaterPartition.WhollyBelow && below) ||
                (waterPartition == DeferredWaterPartition.NotWhollyBelow && !below && !above) ||
                (waterPartition == DeferredWaterPartition.WhollyAboveAllWater && above))
            {
                order[selectedCount++] = drawIndex;
            }
        }

        // Recorded on the below-water leg only, so the pair describes one classification rather
        // than the complement overwriting it. Without this the split was invisible to every
        // user-facing surface, which is what let it sit dead outdoors unnoticed. The reported
        // height is the mean surface across the submerged draws — with per-XY lookup there is no
        // longer a single plane to quote.
        if (waterPartition == DeferredWaterPartition.WhollyBelow)
        {
            LastBelowWaterBlendedDraws = belowCount;
            LastPartitionedBlendedCandidates = draws.Length;
            LastBelowWaterPartitionPlane = belowCount > 0 ? surfaceSum / belowCount : float.NaN;
            // The below pass opens every partitioned frame (legacy split included), so this is
            // the one place that can guarantee a legacy frame never shows the previous
            // streaming frame's above-water count.
            LastAboveWaterBlendedDraws = 0;
        }

        // The above-water leg draws LAST, so recording here cannot be overwritten by a later
        // partition call this frame — same stale-count discipline as the below-water pair.
        if (waterPartition == DeferredWaterPartition.WhollyAboveAllWater)
        {
            LastAboveWaterBlendedDraws = aboveCount;
        }

        return selectedCount;
    }

    /// <summary>
    ///     Whether a draw is tested FO3/FNV hair: a depth-writing blend (FalloutHairAlphaPolicy.WritesDepth) that the game
    ///     draws in its sorted alpha pass with z-write on. With the stream off it stays in the sorted blended list and
    ///     writes depth there, instead of joining the pre-water hoist that serves foliage cards: hoisted ahead of every
    ///     other blend, its soft edges would hide fire, glass or smoke behind it, which would then fail the depth test.
    /// </summary>
    /// <param name="submesh">The cached draw.</param>
    /// <returns>True for tested hair-program blends; false for eyebrows and every other shape.</returns>
    private static bool IsSortedDepthWritingHair(CachedSubmesh12 submesh) =>
        submesh.FalloutHair is not null && submesh.DepthWritingBlend && !submesh.IsBillboard;

    private void DrawBlended(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        bool sceneDepthSampled,
        ref ID3D12PipelineState? currentPso,
        ref double cbUpdateMs,
        ref int submeshDraws,
        DeferredWaterPartition waterPartition = DeferredWaterPartition.All,
        IWaterHeightProbe? probe = null,
        float cameraZ = 0f,
        float maxQueuedWaterHeight = float.NaN,
        ITransparencyInterleave? interleave = null)
    {
        if (!_recorder.IsRecording || _capturedRecordingGeneration != _recorder.RecordingGeneration) { return; }
        if (_blendedDraws.Count == 0) return;

        // The published list is immutable during this pass; selection retains its original indices.
        ReadOnlySpan<BlendedReferenceDraw> draws = CollectionsMarshal.AsSpan(_blendedDraws);
        var order = ArrayPool<int>.Shared.Rent(draws.Length);
        ulong[]? sortKeys = null;
        GpuRingBuffer12.RingAllocation[]? reservations = null;
        try
        {
            var count = SelectBlendedDrawIndices(
                draws, order, waterPartition, probe, cameraZ, maxQueuedWaterHeight);
            if (count == 0) return;
            sortKeys = ArrayPool<ulong>.Shared.Rent(count);
            reservations = ArrayPool<GpuRingBuffer12.RingAllocation>.Shared.Rent(count);
            LastStats.ReferenceBlendedSortCandidates += count;
            // Static draws whose persistent constant block is current skip the per-draw constant rebuild below.
            var staticPass = BeginBlendedStaticPass(frameIndex);
            var staticClasses = staticPass ? _blendedStatic!.Classes : null;
            var staticBlendPass = new ReferenceBlendPass12();
            var keyStarted = StartTiming();
            for (var i = 0; i < count; i++)
            {
                var drawIndex = order[i];
                // Water and transparent geometry both use clip-space W at the world bounds center.
                ref readonly var draw = ref draws[drawIndex];
                var depth = (draw.WorldBoundsCenterXY.X * _frameWColumn.X)
                            + (draw.WorldBoundsCenterXY.Y * _frameWColumn.Y)
                            + (draw.WorldBoundsCenterZ * _frameWColumn.Z)
                            + _frameWColumn.W;
                sortKeys[i] = BlendedDrawDepthOrder.Pack(depth, drawIndex);
                if (staticPass)
                {
                    ClassifyBlendedStaticDraw(drawIndex, in draw, ref staticBlendPass);
                }
            }
            LastStats.ReferenceBlendedKeyMilliseconds += ElapsedMilliseconds(keyStarted);

            var sortStarted = StartTiming();
            BlendedDrawDepthOrder.Sort(sortKeys.AsSpan(0, count), order.AsSpan(0, count));
            LastStats.ReferenceBlendedSortMilliseconds += ElapsedMilliseconds(sortStarted);
            // Reserve per-draw CBs nearest-first, then issue the surviving suffix back-to-front.
            // Optional particle-sort index allocations happen only after every survivor's CB is safe,
            // so later transient allocations can degrade sorting but can never evict a nearer object.
            var reservationStarted = StartTiming();
            var firstSelected = ReserveNearestBlendedDrawConstants(
                frameIndex, draws, order.AsSpan(0, count), reservations, out var truncated,
                staticClasses);
            cbUpdateMs += ElapsedMilliseconds(reservationStarted);
            LastFrameDrawsTruncated += truncated;
            if (staticPass)
            {
                // Static draws take no ring space, so a farther static draw survives ring truncation. The loop
                // then starts at 0, and the rented entries below the surviving suffix were never written.
                Array.Clear(reservations, 0, firstSelected);
            }
            var blendPass = new ReferenceBlendPass12();
            for (var i = staticPass ? 0 : firstSelected; i < count; i++)
            {
                // i walks the SORTED positions (reservations are keyed to them); order[i] maps back to
                // the draw itself, which was never moved.
                ref readonly var draw = ref draws[order[i]];
                var staticClass = staticClasses is null
                    ? BlendedStaticConstants12.Dynamic
                    : staticClasses[order[i]];
                if (staticClass == BlendedStaticConstants12.Dynamic &&
                    (reservations[i].Size == 0 || draw.Submesh.OwnerMesh is { IsDisposed: true } ||
                     draw.Submesh.EffectiveIndexCount <= 0))
                {
                    continue;
                }
                // Draw queued water at or beyond this depth first, then restore the reference bindings.
                var drawDepth = BlendedDrawDepthOrder.Depth(sortKeys[i]);
                if (_blendedIndirect is not null && interleave is not null &&
                    interleave.MayDrawAtOrBeyond(drawDepth))
                {
                    _blendedIndirect.Flush(cmd, ref currentPso);
                }
                if (interleave is not null && interleave.DrainDownTo(drawDepth))
                {
                    if (BlendTraceFormId != 0)
                    {
                        Core.Diagnostics.Logger.Instance.Info(
                            $"[blend-trace] water-drain before sorted#{i} " +
                            $"(down to depth {drawDepth:F1})");
                    }
                    cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
                    cmd.SetGraphicsRootConstantBufferView(
                        GpuRootSignature12.Slots.PerFrameCbv, _deferredPerFrameCbvAddress);
                    GpuRootSignature12.SetGraphicsBindlessTables(
                        cmd, _cbvSrvUavHeap.BindlessHeapStartGpu);
                    currentPso = null;
                    blendPass = default;
                    _blendedMaterials.Clear();
                }
                if (staticClass != BlendedStaticConstants12.Dynamic)
                {
                    if (DrawBlendedStaticSubmesh(cmd, frameIndex, in draw, order[i], staticClass, sceneDepthSampled,
                            ref currentPso))
                    {
                        submeshDraws++;
                        if (sceneDepthSampled)
                        {
                            LastStats.ReferenceSceneDepthBlendedDraws++;
                        }
                    }

                    continue;
                }
                // In the unified stream a depth-writing blend is a per-draw PSO choice (the hoisted
                // pre-water list no longer exists there). With the ENGINE rule active (default),
                // z-write is the decompile-proven ambient-ON minus the authored exceptions baked
                // into EngineZWriteOff; FALLOUT_VIEWER_ENGINE_ZWRITE=0 falls back to the legacy
                // blend+test+threshold classification. Billboards keep z-write off on BOTH arms —
                // a deliberate viewer deviation (the engine's 16 SetZWriteEnable sites include no
                // billboard case): their camera-facing quads are not occluders, and most are
                // NoLighting (authored write-off) anyway.
                //
                // The rule keys on the STREAM ROUTING MODE the draw lists were built under — NOT on
                // whether THIS pass carries the water interleave. The stream frame issues up to
                // three DrawBlended passes (submerged partition, interleaved core, above-all-water
                // tail) and only the core one holds the interleave; gating on it silently dropped
                // depth writes for every draw in the above-all-water tail, so any queued water
                // ANYWHERE in the visible radius made elevated meshes resolve by paint order alone
                // (the Goodsprings saloon sign's south chain compositing over its own nearer post —
                // the sort centers disagree with per-pixel depth, which only z-writes can fix).
                var engineRule = _lastBuildStreamActive && EngineZWriteEnabled;
                var writesDepth = !draw.Submesh.IsBillboard &&
                                  (engineRule
                                      ? !draw.Submesh.EngineZWriteOff
                                      : draw.Submesh.DepthWritingBlend);
                // NoLighting "zbuffer test" bit 31 CLEAR ⇒ hardware depth test OFF. Applied only
                // under the engine rule so stream-off frames stay byte-identical.
                var depthTestOff = engineRule && draw.Submesh.DepthTestOff;
                // Stream off, the sorted list writes depth only for tested FO3/FNV hair, which stays here instead of
                // joining the pre-water hoist (IsSortedDepthWritingHair).
                var depthWrite = _lastBuildStreamActive ? writesDepth : IsSortedDepthWritingHair(draw.Submesh);
                if (BlendTraceFormId != 0 && draw.PhysicsLiteSeed == BlendTraceFormId)
                {
                    Core.Diagnostics.Logger.Instance.Info(
                        $"[blend-trace] sorted#{i} block={draw.Submesh.SourceBlockIndex} " +
                        $"depthKey={drawDepth:F1} zwrite={depthWrite} " +
                        $"ztestOff={depthTestOff} mode={draw.Submesh.AlphaRenderMode} " +
                        $"billboard={draw.Submesh.IsBillboard} " +
                        $"center=({draw.WorldBoundsCenterXY.X:F0},{draw.WorldBoundsCenterXY.Y:F0}," +
                        $"{draw.WorldBoundsCenterZ:F0})");
                    if (BlendSkipBlock >= 0 && draw.Submesh.SourceBlockIndex == BlendSkipBlock)
                    {
                        continue;
                    }
                }
                var material = new ReferenceBlendPipelineKey(draw.Submesh.SrcBlendMode, draw.Submesh.DstBlendMode,
                    draw.Submesh.DoubleSided, draw.Submesh.IsDecal, depthTestOff);
                var pso = blendPass.Resolve(_pipelines, material, depthWrite: depthWrite, grassRoute: draw.IsGrass);
                DrawBlendedSubmesh(
                    cmd,
                    frameIndex,
                    in draw,
                    pso,
                    reservations[i],
                    sceneDepthSampled,
                    ref currentPso);
                submeshDraws++;
                if (sceneDepthSampled)
                {
                    LastStats.ReferenceSceneDepthBlendedDraws++;
                    if (draw.Submesh.SoftParticle.Enabled)
                    {
                        LastStats.ReferenceSoftParticleDraws++;
                        LastStats.ReferenceSoftParticleDepthSampleCount =
                            Math.Max(LastStats.ReferenceSoftParticleDepthSampleCount, _deferredSceneDepthSampleCount);
                        if (draw.Submesh.SoftParticle.Source == NifSoftParticleSource.AuthoredSoftEffect)
                        {
                            LastStats.ReferenceSoftParticleAuthoredDraws++;
                        }
                        else
                        {
                            LastStats.ReferenceSoftParticleFallbackDraws++;
                        }
                    }
                }
                if (draw.Submesh.LiveParticles is { HasLiveFrame: true })
                {
                    LastStats.ReferenceLiveParticleDraws++;
                }
            }
            _blendedIndirect?.Flush(cmd, ref currentPso);
        }
        finally
        {
            _blendedMaterials.Clear();
            _blendedIndirect?.DiscardPending();
            if (reservations is not null)
            {
                ArrayPool<GpuRingBuffer12.RingAllocation>.Shared.Return(reservations);
            }
            if (sortKeys is not null)
            {
                ArrayPool<ulong>.Shared.Return(sortKeys);
            }
            ArrayPool<int>.Shared.Return(order);
        }
    }

    /// <summary>
    ///     Draws the depth-writing blend submeshes (effects-folder foliage the engine marks ZBuffer_Write,
    ///     e.g. NVSeaPlant02) accumulated by the most recent <see cref="Render(Matrix4x4, VisibilityCylinder, bool, Matrix4x4?, Vector3, CullCameraPose?, Vector3?, Vector3?, bool, bool, int, Vector3?)" />.
    ///     Unlike <see cref="DrawBlended" /> these run INLINE — after the opaque batches but before the
    ///     water pass — with a depth-WRITING blend PSO, so the water surface occludes them from above
    ///     instead of them painting over it. Sorted back-to-front so overlapping cards blend correctly.
    /// </summary>
    private void DrawDepthWritingBlend(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        ref ID3D12PipelineState? currentPso,
        ref double cbUpdateMs,
        ref int submeshDraws)
    {
        if (!_recorder.IsRecording || _capturedRecordingGeneration != _recorder.RecordingGeneration) { return; }
        if (_depthWritingBlendDraws.Count == 0) return;

        // Index sort, same reasoning as DrawBlended: permute 4-byte indices rather than ~220-byte draws.
        ReadOnlySpan<BlendedReferenceDraw> draws = CollectionsMarshal.AsSpan(_depthWritingBlendDraws);
        var count = draws.Length;
        var order = ArrayPool<int>.Shared.Rent(count);
        var sortKeys = ArrayPool<float>.Shared.Rent(count);
        var reservations = ArrayPool<GpuRingBuffer12.RingAllocation>.Shared.Rent(count);
        try
        {
            LastStats.ReferenceBlendedSortCandidates += count;
            var keyStarted = StartTiming();
            for (var i = 0; i < count; i++)
            {
                order[i] = i;
                ref readonly var draw = ref draws[i];
                var center = new Vector3(draw.WorldBoundsCenterXY, draw.WorldBoundsCenterZ);
                sortKeys[i] = -Vector3.DistanceSquared(center, _frameCameraPosition); // ascending => farthest first
            }
            LastStats.ReferenceBlendedKeyMilliseconds += ElapsedMilliseconds(keyStarted);

            var sortStarted = StartTiming();
            Array.Sort(sortKeys, order, 0, count);
            LastStats.ReferenceBlendedSortMilliseconds += ElapsedMilliseconds(sortStarted);

            var reservationStarted = StartTiming();
            var firstSelected = ReserveNearestBlendedDrawConstants(
                frameIndex, draws, order.AsSpan(0, count), reservations, out var truncated);
            cbUpdateMs += ElapsedMilliseconds(reservationStarted);
            LastFrameDrawsTruncated += truncated;
            var blendPass = new ReferenceBlendPass12();
            for (var i = firstSelected; i < count; i++)
            {
                ref readonly var draw = ref draws[order[i]];
                if (reservations[i].Size == 0 || draw.Submesh.OwnerMesh is { IsDisposed: true } ||
                    draw.Submesh.EffectiveIndexCount <= 0) continue;
                // BOTH blend sites must pass grassRoute. Oblivion grass authors 0x12ED (blend AND
                // test) and BuildAlphaState keeps the test live for a depth-writing blend, so grass
                // reaches this list as well as the plain one — routing only the other site would
                // light half the carpet with the shared shader and half with the per-game one.
                var material = new ReferenceBlendPipelineKey(draw.Submesh.SrcBlendMode, draw.Submesh.DstBlendMode,
                    draw.Submesh.DoubleSided, draw.Submesh.IsDecal);
                var pso = blendPass.Resolve(_pipelines, material, depthWrite: true, grassRoute: draw.IsGrass);
                DrawBlendedSubmesh(
                    cmd,
                    frameIndex,
                    in draw,
                    pso,
                    reservations[i],
                    sceneDepthSampled: false,
                    ref currentPso);
                submeshDraws++;
                if (draw.Submesh.LiveParticles is { HasLiveFrame: true })
                {
                    LastStats.ReferenceLiveParticleDraws++;
                }
            }
            _blendedIndirect?.Flush(cmd, ref currentPso);
        }
        finally
        {
            _blendedMaterials.Clear();
            _blendedIndirect?.DiscardPending();
            ArrayPool<GpuRingBuffer12.RingAllocation>.Shared.Return(reservations);
            ArrayPool<float>.Shared.Return(sortKeys);
            ArrayPool<int>.Shared.Return(order);
        }
    }

    /// <summary>
    ///     Reserves constant-buffer space from nearest to farthest and returns the first draw in the
    ///     back-to-front suffix that survived. Quiet live-particle entries require no reservation and
    ///     are not counted as truncated draws.
    /// </summary>
    /// <param name="order">
    ///     Sorted positions into <paramref name="draws" /> (farthest first). Everything here — the
    ///     drawable mask, the capacity plan and <paramref name="reservations" /> — is keyed to the
    ///     SORTED position, not to the draw's index in the list.
    /// </param>
    private int ReserveNearestBlendedDrawConstants(
        int frameIndex,
        ReadOnlySpan<BlendedReferenceDraw> draws,
        ReadOnlySpan<int> order,
        Span<GpuRingBuffer12.RingAllocation> reservations,
        out int truncated,
        byte[]? staticClasses = null)
    {
        var drawable = ArrayPool<byte>.Shared.Rent(order.Length);
        try
        {
            for (var i = 0; i < order.Length; i++)
            {
                ref readonly var draw = ref draws[order[i]];
                if (staticClasses is not null && staticClasses[order[i]] != BlendedStaticConstants12.Dynamic)
                {
                    // A static draw keeps its constants in a persistent block and asks the ring for nothing.
                    drawable[i] = 0;
                    continue;
                }
                drawable[i] = draw.Submesh.OwnerMesh is not { IsDisposed: true } &&
                              draw.Submesh.EffectiveIndexCount > 0 &&
                              (!_frameRefilterActive || PassesExactCull(draw.ReferenceBounds)) &&
                              PassesExactGrassDistance(
                                  draw.SourceWorld.Translation,
                                  draw.IsGrass)
                    ? (byte)1
                    : (byte)0;
            }

            return BlendedConstantReservations.Reserve(_ringBuffer, frameIndex,
                drawable.AsSpan(0, order.Length), reservations, out truncated);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(drawable);
        }
    }

    private void DrawBlendedSubmesh(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        in BlendedReferenceDraw draw,
        ID3D12PipelineState pso,
        GpuRingBuffer12.RingAllocation perDrawAlloc,
        bool sceneDepthSampled,
        ref ID3D12PipelineState? currentPso)
    {
        if (draw.Submesh.OwnerMesh is { IsDisposed: true }) { return; }
        var effectiveIndexCount = draw.Submesh.EffectiveIndexCount;
        Debug.Assert(effectiveIndexCount > 0, "Quiet live-particle frames must be filtered before drawing.");

        var alphaState = draw.AlphaState;
        if (draw.Submesh.MaterialAlphaController is { } alphaController)
        {
            var playing = alphaController.At(DayNightStates?.GroupsOf(alphaController.HourGroups?.ModelPath));
            var sampledAlpha = playing.ResolveTargetAlpha(
                (float)_animationClockSeconds, AnimationsEnabled);
            // NiAlphaController::Update writes the interpolator result directly into the target
            // NiMaterialProperty alpha field. Do not multiply by the NIF's initial field value:
            // SandDust02's sStorm03/sStorm04 materials intentionally initialize it to zero.
            alphaState.Z = sampledAlpha;
            if (LastStats.ReferenceMaterialAlphaControllerDraws == 0)
            {
                LastStats.ReferenceMaterialAlphaControllerMinimum = sampledAlpha;
                LastStats.ReferenceMaterialAlphaControllerMaximum = sampledAlpha;
            }
            else
            {
                LastStats.ReferenceMaterialAlphaControllerMinimum = Math.Min(
                    LastStats.ReferenceMaterialAlphaControllerMinimum, sampledAlpha);
                LastStats.ReferenceMaterialAlphaControllerMaximum = Math.Max(
                    LastStats.ReferenceMaterialAlphaControllerMaximum, sampledAlpha);
            }

            LastStats.ReferenceMaterialAlphaControllerDraws++;
        }

        var usesTallGrassWind = _tallGrassWindSupported &&
                                draw.IsGrass && draw.Submesh.IsTallGrass;
        var tallGrassWind = BuildTallGrassWindConstants(
            usesTallGrassWind,
            draw.GrassWaveMultiplier);
        ref readonly var material = ref ResolveBlendedMaterial(in draw);
        var effectiveSpecular = material.Specular;
        // The FO3/FNV SM3003 hair lobe (TextureState.w -8, Specular.w 0) takes the fade too (DESIGN-2 OPEN 3).
        var specularLodFade = ClassicSpecularLodFade.Compute(
            in _classicSpecularLodProfile,
            draw.Submesh.LocalBoundsCenter,
            draw.Submesh.LocalBoundsRadius,
            draw.World,
            _frameCameraPosition - _frameRenderOrigin,
            specularEligible: FalloutHairMaterialPolicy.TakesSpecularLodFade(effectiveSpecular, material.TextureState));
        var textureState = material.TextureState;
        // FormID heatmap on the blended/billboard per-draw path — same w-lane channel as the
        // instanced copy pass. PhysicsLiteSeed carries the owning REFR's FormID on EVERY blended
        // draw (not just sway meshes — see the BlendedReferenceDraw construction); grass is
        // excluded because its matrix w-lanes are the FNV grass lighting payload.
        var heatmapWorld = draw.World;
        if (_frameHeatmapActive && !draw.IsGrass)
        {
            ApplyFormIdHeatmapTint(
                ref heatmapWorld, draw.PhysicsLiteSeed,
                draw.WorldBoundsCenterXY.X, draw.WorldBoundsCenterXY.Y);
        }
        var perDraw = new PerDrawConstants
        {
            World = heatmapWorld,
            AlphaState = alphaState,
            RenderState = draw.RenderState,
            TextureState = textureState,
            // Bindless TexIndices on the blended draw path. Same convention as the instanced
            // path: .x = diffuse, .y = normal, .z = FO4 specular mask OR classic environment mask
            // OR classic simple-parallax height map,
            // .w = gradient palette OR the classified Lighting30 glow map. TextureState bits
            // disambiguate both unions.
            // The flipbook frame (design OB-FIRE2): an attached flame takes its reference's phase (PhysicsLiteSeed is
            // the drawn REFR's FormID on every blended draw).
            TexIndices = new TexIndexQuad(
                draw.Submesh.ResolveDiffuseIndex(_animationClockSeconds, AnimationsEnabled, draw.PhysicsLiteSeed),
                material.NormalIndex, material.AuxiliaryIndex, material.GradientIndex),
            Specular = effectiveSpecular,
            // Leaf-billboard camera basis (consumed only when TextureState.y marks a leaf submesh, e.g. a
            // baked particle cloud) so the blended-path VS can re-face the quads to the camera.
            CameraRight = _leafBillboardRight,
            CameraUp = _leafBillboardUp,
            EffectTint = material.EffectTint,
            EffectFalloff = material.EffectFalloff,
            EnvMap = material.EnvMap,
            UvScroll = new Vector4(material.UvOffset, specularLodFade, 0f),
            // TallGrass and soft-particle material routes are mutually exclusive. The VS consumes
            // this union as WindData and zeroes vSoftParticle before the reference PS sees it.
            SoftParticle = usesTallGrassWind
                ? tallGrassWind
                : BuildSoftParticleConstants(draw.Submesh, sceneDepthSampled),
        };
        unsafe { *(PerDrawConstants*)perDrawAlloc.CpuPtr = perDraw; }
        var indexBufferView = draw.Submesh.EffectiveIndexBufferView;
        if (draw.Submesh.EffectiveParticleCenters is { Length: > 1 } centers)
        {
            var sortedIndexCount = checked(centers.Length * ParticleDepthSort.IndicesPerQuad);
            var indexBytes = checked((uint)(sortedIndexCount * sizeof(ushort)));
            if (_ringBuffer.TryAllocate(frameIndex, indexBytes, out var sortedIndexAlloc, sizeof(ushort)))
            {
                var scratch = ArrayPool<ParticleDepthSort.Entry>.Shared.Rent(centers.Length);
                try
                {
                    unsafe
                    {
                        var destination = new Span<ushort>((void*)sortedIndexAlloc.CpuPtr, sortedIndexCount);
                        ParticleDepthSort.WriteBackToFrontQuadIndices(
                            centers,
                            draw.SourceWorld,
                            _frameCameraPosition,
                            scratch.AsSpan(0, centers.Length),
                            destination);
                    }
                }
                finally
                {
                    ArrayPool<ParticleDepthSort.Entry>.Shared.Return(scratch);
                }

                indexBufferView = new IndexBufferView
                {
                    BufferLocation = sortedIndexAlloc.GpuAddress,
                    SizeInBytes = indexBytes,
                    Format = Vortice.DXGI.Format.R16_UInt
                };
            }
        }
        // Particle geometry and its optional sorted indices retain the direct path. Every ordinary
        // command still owns the exact per-draw constants and effective views selected above.
        var vertexBufferView = draw.Submesh.EffectiveVertexBufferView;
        var queued = false;
        if (_blendedIndirect is not null && !draw.IsGrass &&
            draw.Submesh.LiveParticles is null && draw.Submesh.EffectiveParticleCenters is null)
        {
            var indirectCommand = new OpaqueIndirectCommand12
            {
                PerDrawCbAddress = perDrawAlloc.GpuAddress,
                VertexBufferView = vertexBufferView,
                IndexBufferView = indexBufferView,
                Draw = new OpaqueIndirectDrawIndexedArguments
                {
                    IndexCountPerInstance = (uint)effectiveIndexCount,
                    InstanceCount = 1,
                },
            };
            queued = _blendedIndirect.TryAppend(cmd, pso, in indirectCommand, ref currentPso);
        }
        if (!queued)
        {
            _blendedIndirect?.Flush(cmd, ref currentPso);
            if (!ReferenceEquals(currentPso, pso))
            {
                cmd.SetPipelineState(pso);
                currentPso = pso;
            }
            cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, perDrawAlloc.GpuAddress);
            cmd.IASetVertexBuffers(0, vertexBufferView);
            cmd.IASetIndexBuffer(indexBufferView);
            cmd.DrawIndexedInstanced((uint)effectiveIndexCount, 1, 0, 0, 0);
        }
        LastStats.ReferenceBlendedDraws++;
        ObserveFnvActiveAdtBaseDraw(draw.Submesh, textureState, 1);
        ObserveFnvAdTargetIndividualDraw(draw, textureState, alphaState, effectiveIndexCount);
        if (usesTallGrassWind)
        {
            LastStats.ReferenceTallGrassDirectDraws++;
            LastStats.ReferenceTallGrassDirectInstances++;
            ObserveTallGrassWaveMultiplier(draw.GrassWaveMultiplier);
        }
    }

    /// <summary>Resolves only the material lanes shared by matching placements during this uninterrupted pass.</summary>
    private ref readonly BlendedMaterialPass12.Material ResolveBlendedMaterial(in BlendedReferenceDraw draw)
    {
        ref var material = ref _blendedMaterials.GetSlot(draw.MeshId, draw.Submesh.SourceBlockIndex, draw.Submesh,
            draw.ExternalEmittanceFormId, out var reused);
        if (!reused)
        {
            // Lighting gates, resident texture views, environment toggles and animation time are render-thread
            // inputs for this pass. A water interleave and each pass exit invalidate all borrowed material state.
            material = BuildBlendedMaterialLanes(in draw);
        }
        return ref material;
    }

    /// <summary>
    ///     Computes the material lanes of one blended draw from its submesh and external emittance. The per-pass
    ///     cache above and the static-constant material table both call this one function, so a persistent block
    ///     is compared against exactly the lanes the per-frame path would write.
    /// </summary>
    private BlendedMaterialPass12.Material BuildBlendedMaterialLanes(in BlendedReferenceDraw draw)
    {
        var textureState = ResolveTextureState(draw.Submesh);
        return new BlendedMaterialPass12.Material
        {
            TextureState = textureState,
            Specular = MaterialGlowConstants12.Specular(
                draw.Submesh, _animationClockSeconds, AnimationsEnabled, DayNightStates),
            EffectTint = new Vector4(ResolveEffectTint(draw.Submesh, draw.ExternalEmittanceFormId),
                draw.Submesh.EffectMode),
            EffectFalloff = ResolveEffectFalloffConstants(draw.Submesh, draw.ExternalEmittanceFormId),
            EnvMap = ResolveEnvMapState(draw.Submesh),
            UvOffset = new Vector2(WrapUv(draw.Submesh.UvScrollVelocity.X, UvScrollClock),
                WrapUv(draw.Submesh.UvScrollVelocity.Y, UvScrollClock)),
            NormalIndex = draw.Submesh.Normal.BindlessIndex,
            AuxiliaryIndex = draw.Submesh.ResolveAuxiliaryTextureIndex(0),
            GradientIndex = draw.Submesh.FourthTexture?.BindlessIndex ?? 0,
        };
    }

    /// <summary>
    ///     Advances each visible shared particle owner once. A model can have many placed references, but its
    ///     local particle simulation is identical for the global animation clock and uploads only one geometry
    ///     snapshot which every placement draws. Batch-reuse frames retain the same submesh objects, so this
    ///     still runs while the resolve/build pass is frozen.
    /// </summary>
    private void UpdateLiveParticleFrames(int frameIndex)
    {
        _liveParticleOwners.Clear();
        _particleTelemetry.Clear();
        LastStats.ReferenceParticleSystems = _particleTelemetry;
        var liveStart = _ringBuffer.CurrentFrameBytes;
        // The shared ring still needs room for per-draw constants and sorted indices. Live particles may
        // consume at most 1/16 of a slot (capped at 8 MiB) and always leave its final quarter untouched.
        var liveBudget = Math.Min(_ringBuffer.BytesPerFrame / 16, 8u * 1024 * 1024);
        var ringReserve = _ringBuffer.BytesPerFrame / 4;
        UpdateList(_blendedDraws);
        UpdateList(_depthWritingBlendDraws);
        LastStats.ReferenceLiveParticleOwners = _liveParticleOwners.Count;
        LastStats.ReferenceLiveParticleUploadBytes = _ringBuffer.CurrentFrameBytes - liveStart;
        return;

        void UpdateList(List<BlendedReferenceDraw> draws)
        {
            foreach (var draw in draws)
            {
                if (draw.Submesh.OwnerMesh is { IsDisposed: true } ||
                    draw.Submesh.LiveParticles is not { } owner || !_liveParticleOwners.Add(owner))
                {
                    continue;
                }

                LastStats.ReferenceLiveParticleAtlasFrameCount = Math.Max(
                    LastStats.ReferenceLiveParticleAtlasFrameCount, owner.AtlasFrameCount);
                LastStats.ReferenceLiveParticleAuthoredCapacity = Math.Max(
                    LastStats.ReferenceLiveParticleAuthoredCapacity, owner.AuthoredCapacity);

                string? fallbackReason = null;
                if (!LiveParticlesEnabled || !AnimationsEnabled)
                {
                    owner.UseStaticFallback();
                    if (LiveParticlesEnabled)
                    {
                        LastStats.ReferenceLiveParticleFallbacks++;
                    }
                    fallbackReason = !LiveParticlesEnabled
                        ? "live-particle path is disabled; static baked geometry is rendered"
                        : "animation playback is disabled; static baked geometry is rendered";
                }
                else
                {
                    var liveUsed = _ringBuffer.CurrentFrameBytes - liveStart;
                    var liveRemaining = liveUsed < liveBudget ? liveBudget - liveUsed : 0;
                    var ringRemaining = _ringBuffer.CurrentFrameBytes < _ringBuffer.AllocationLimitBytes
                        ? _ringBuffer.AllocationLimitBytes - _ringBuffer.CurrentFrameBytes
                        : 0;
                    var safeRingRemaining = ringRemaining > ringReserve ? ringRemaining - ringReserve : 0;
                    var ownerBudget = Math.Min(liveRemaining, safeRingRemaining);
                    if (ownerBudget == 0)
                    {
                        owner.UseStaticFallback();
                        LastStats.ReferenceLiveParticleFallbacks++;
                        fallbackReason =
 "transient live-particle GPU budget is exhausted; static baked geometry is rendered";
                    }
                    else if (!owner.TryAdvance(
                                 frameIndex, _ringBuffer, _animationClockSeconds, ownerBudget))
                    {
                        LastStats.ReferenceLiveParticleFallbacks++;
                        fallbackReason = owner.LastFailure ??
                                         "live-particle update failed; static baked geometry is rendered";
                    }
                }

                var renderedCount = draw.Submesh.EffectiveParticleCenters?.Length ?? 0;
                LastStats.ReferenceParticleRenderedCount += renderedCount;
                _particleTelemetry.Add(owner.CaptureTelemetry(renderedCount, fallbackReason));
                if (!owner.HasLiveFrame)
                {
                    continue;
                }

                LastStats.ReferenceLiveParticleParticles += owner.ParticleCenters?.Length ?? 0;
                if (LastStats.ReferenceLiveParticleUvFrame < 0 && owner.CurrentUvFrame >= 0)
                {
                    LastStats.ReferenceLiveParticleUvFrame = owner.CurrentUvFrame;
                }
            }
        }
    }

    private void BindReferenceInstanceBuffer(
        ID3D12GraphicsCommandList cmd,
        ulong instanceGpuAddress,
        ref int srvBinds,
        ref double srvBindMs)
    {
        var srvStarted = StartTiming();
        cmd.SetGraphicsRootShaderResourceView((uint)GpuRootSignature12.Slots.ReferenceInstanceSrv, instanceGpuAddress);
        srvBinds++;
        srvBindMs += ElapsedMilliseconds(srvStarted);
    }

    private long StartTiming() => DetailedProfilingEnabled ? Stopwatch.GetTimestamp() : 0;

    private static double ElapsedMilliseconds(long started) =>
        started == 0 ? 0 : Stopwatch.GetElapsedTime(started).TotalMilliseconds;


    private static double ParsePositiveDoubleEnvironment(string name, double defaultValue, double min, double max)
    {
        var raw = EnvironmentVariables.Get(name);
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return defaultValue;
        }

        return Math.Clamp(value, min, max);
    }

    private static uint AlignUp(uint value, uint alignment) =>
        alignment == 0 ? value : ((value + alignment - 1) / alignment) * alignment;

    // NiUVController scroll clock, gated by the Animations toggle (off ⇒ every offset is exactly 0,
    // so a disabled frame is byte-identical to a pre-animation build).
    private double UvScrollClock => AnimationsEnabled ? _animationClockSeconds : 0.0;

    /// <summary>Fractional UV phase for a scrolling material: frac(velocity × clock), computed in
    /// double so a long-running clock keeps sub-texel precision before the wrap. Zero velocity
    /// returns exactly 0 — non-scrolling submeshes stay byte-static.</summary>
    private static float WrapUv(float velocity, double clockSeconds)
    {
#pragma warning disable S1244 // exactly-zero velocity keeps non-scrolling submeshes byte-static by design
        if (velocity == 0f)
#pragma warning restore S1244
        {
            return 0f;
        }

        var phase = velocity * clockSeconds;
        return (float)(phase - Math.Floor(phase));
    }

    /// <summary>
    ///     GRASS2000 WindData: xy = fixed world +Y; z = lerp of the recovered 5/125 setting defaults
    ///     by the weather wind fraction; w = wrapped time phase in radians. Retail uses
    ///     BSShaderManager's default timer, whose units remain unproven; this renderer adapts its
    ///     existing animation-clock value directly. The raw GRAS field is a direct multiplier,
    ///     never a reciprocal. Disabled animations rest.
    /// </summary>
    private Vector4 BuildTallGrassWindConstants(bool enabled, float grassWaveMultiplier)
    {
        if (!enabled)
        {
            return Vector4.Zero;
        }

        return new Vector4(
            Vector2.UnitY,
            AnimationsEnabled ? FnvTallGrassWind.ComputeWindMagnitude(_windStrength) : 0f,
            FnvTallGrassWind.ComputeTimePhaseRadians(
                AnimationsEnabled ? _animationClockSeconds : 0.0,
                grassWaveMultiplier));
    }

    private void ObserveTallGrassWaveMultiplier(float grassWaveMultiplier)
    {
        var multiplier = FnvTallGrassWind.SanitizeWaveMultiplier(grassWaveMultiplier);
#pragma warning disable S1244 // SanitizeWaveMultiplier returns the exact 0f sentinel for no-wave grass
        if (multiplier == 0f)
#pragma warning restore S1244
        {
            return;
        }

        var phase = FnvTallGrassWind.ComputeTimePhaseRadians(
            AnimationsEnabled ? _animationClockSeconds : 0.0,
            multiplier);
        if (_tallGrassWaveMultipliers.Count == 0)
        {
            LastStats.ReferenceTallGrassWaveMultiplierMinimum = multiplier;
            LastStats.ReferenceTallGrassWaveMultiplierMaximum = multiplier;
            LastStats.ReferenceTallGrassTemporalPhaseRadiansMinimum = phase;
            LastStats.ReferenceTallGrassTemporalPhaseRadiansMaximum = phase;
        }
        else
        {
            LastStats.ReferenceTallGrassWaveMultiplierMinimum = Math.Min(
                LastStats.ReferenceTallGrassWaveMultiplierMinimum, multiplier);
            LastStats.ReferenceTallGrassWaveMultiplierMaximum = Math.Max(
                LastStats.ReferenceTallGrassWaveMultiplierMaximum, multiplier);
            LastStats.ReferenceTallGrassTemporalPhaseRadiansMinimum = Math.Min(
                LastStats.ReferenceTallGrassTemporalPhaseRadiansMinimum, phase);
            LastStats.ReferenceTallGrassTemporalPhaseRadiansMaximum = Math.Max(
                LastStats.ReferenceTallGrassTemporalPhaseRadiansMaximum, phase);
        }

        _tallGrassWaveMultipliers.Add(multiplier);
        LastStats.ReferenceTallGrassWaveMultiplierDistinctCount = _tallGrassWaveMultipliers.Count;
    }

    private void ObserveFo4BendableSplineWindDraw(CachedSubmesh12 submesh, int instanceCount)
    {
        if (!submesh.IsBendableSplineWind || instanceCount <= 0)
        {
            return;
        }

        if (LastStats.ReferenceFo4BendableSplineWindDraws == 0)
        {
            LastStats.ReferenceFo4BendableSplineFlexibilityMinimum =
                submesh.BendableSplineWindFlexibility;
            LastStats.ReferenceFo4BendableSplineFlexibilityMaximum =
                submesh.BendableSplineWindFlexibility;
        }
        else
        {
            LastStats.ReferenceFo4BendableSplineFlexibilityMinimum = Math.Min(
                LastStats.ReferenceFo4BendableSplineFlexibilityMinimum,
                submesh.BendableSplineWindFlexibility);
            LastStats.ReferenceFo4BendableSplineFlexibilityMaximum = Math.Max(
                LastStats.ReferenceFo4BendableSplineFlexibilityMaximum,
                submesh.BendableSplineWindFlexibility);
        }

        LastStats.ReferenceFo4BendableSplineWindDraws++;
        LastStats.ReferenceFo4BendableSplineWindInstances += instanceCount;
    }

    /// <summary>
    ///     Per-draw scene-depth contract. Only policy-approved effects get a depth slot; ordinary
    ///     transparency keeps the read-only DSV's exact hardware test. Positive falloff fades
    ///     alpha, while negative falloff fades RGB (multiplicative neutrality is selected from
    ///     EnvMap.w in the shader).
    /// </summary>
    private Vector4 BuildSoftParticleConstants(CachedSubmesh12 submesh, bool sceneDepthSampled)
    {
        return sceneDepthSampled && _deferredSceneDepthIndex != NoSceneDepth
            ? new NifSceneDepthView(_deferredSceneDepthIndex, _deferredSceneDepthSampleCount,
                _deferredSceneDepthNear, _deferredSceneDepthFar).Lane(submesh.SoftParticle)
            : Vector4.Zero;
    }

    /// <summary>
    ///     Builds the authored camera-facing world matrix for a submesh that sat under a
    ///     <c>NiBillboardNode</c>. Rotate-about-up modes spin only around world Z; face-camera and
    ///     face-center modes can pitch as well as yaw. The REFR placement rotation is ignored — only its world
    ///     position and uniform scale are kept. The bake already dropped the billboard node's own
    ///     rotation (NifSceneGraphWalker.WalkNode), so the quad sits at <paramref name="worldCenter" />
    ///     in its authored local orientation, re-aimable here.
    ///     <para>
    ///         The local front axis comes from the submesh's indexed winding. This preserves the
    ///         historical +Y route while correctly handling effects such as FNV FireBall09, whose
    ///         single-sided visible front is authored along -Y.
    ///     </para>
    ///     <para>
    ///         A TES4 rotate-about-up card with a <paramref name="nodeFrame" /> (modes 1 and 5) instead faces as
    ///         Oblivion.exe's NiBillboardNode::RotateToCamera does: in its node frame under the placement, turned
    ///         about the node origin, translation and scale untouched (design FIRE-1 part C, D-5 and D-6 verified).
    ///         A rigid Skyrim card with one (modes 2 and 4) turns about the node origin too, with the camera's axes.
    ///     </para>
    /// </summary>
    private static Matrix4x4 BuildBillboardWorld(
        Vector3 localBoundsCenter, NifBillboardMode mode, Vector3 authoredFrontNormal, Matrix4x4? nodeFrame,
        Matrix4x4 world, Vector3 worldCenter, Vector3 cameraPosition, Vector3 cameraForward,
        Vector3 renderOrigin)
    {
        if (nodeFrame is { } frame && NifBillboardFacing.TurnsAboutNode(mode))
        {
            // A grass placement's per-instance record rides the w-lanes (GrassInstancePayload): keep it.
            return GrassInstancePayload.CarryFrom(
                NifBillboardFacing.ResolveNodeWorld(mode, frame, world, cameraPosition, cameraForward, renderOrigin), world);
        }

        var toCam = cameraPosition - worldCenter;
        // Uniform scale = length of the placement matrix's first row (X axis).
        var scale = new Vector3(world.M11, world.M12, world.M13).Length();
        var rs = Matrix4x4.CreateScale(scale) * NifBillboardFacing.ResolveRotation(
            mode, authoredFrontNormal, toCam, cameraForward);
        // Anchor the quad so its local bounds center maps to the placement's world position, then fold in
        // the camera-relative render origin (0 on absolute paths) so the uploaded matrix matches the
        // camera-relative space the reference VS now projects in — see the Render(renderOrigin) docs.
        rs.Translation = worldCenter - Vector3.TransformNormal(localBoundsCenter, rs) - renderOrigin;
        return GrassInstancePayload.CarryFrom(rs, world);
    }

    /// <summary>True when <see cref="BuildBillboardWorld" /> turns this submesh about its node.</summary>
    private static bool UsesNodeFrameBillboard(CachedSubmesh12 submesh)
    {
        return submesh.IsBillboard && submesh.BillboardNodeFrame is not null &&
               NifBillboardFacing.TurnsAboutNode(submesh.BillboardMode);
    }

    private static float ResolveWorldBoundsRadius(CachedSubmesh12 submesh, Matrix4x4 world)
    {
        var scaleX = new Vector3(world.M11, world.M12, world.M13).Length();
        var scaleY = new Vector3(world.M21, world.M22, world.M23).Length();
        var scaleZ = new Vector3(world.M31, world.M32, world.M33).Length();
        return submesh.LocalBoundsRadius * MathF.Max(scaleX, MathF.Max(scaleY, scaleZ));
    }

    /// <summary>
    ///     The world-space TOP of a blended submesh, used to decide whether it lies under a water
    ///     surface. Prefers the exact maximum of the mesh's transformed local AABB; the bounding
    ///     SPHERE's top (<c>centerZ + radius</c>) is far too pessimistic for the flat decal cards this
    ///     mainly exists to classify — measured NiBound radii are 70-125 units (ssLogoDecal 70.7,
    ///     DamageDecal01 125.5), so a wide decal lying a few units under the surface never qualified as
    ///     submerged and composited on top of the water instead of being refracted by it.
    ///     <para>
    ///         Billboards keep the sphere bound: their world matrix is rebuilt to face the camera every
    ///         frame, so a placement-matrix AABB would not describe the geometry actually drawn.
    ///     </para>
    ///     <para>
    ///         The cached AABB spans the whole mesh, not this one submesh, so a multi-submesh mesh
    ///         over-estimates the top. That errs toward "not below", i.e. toward the previous
    ///         behaviour, which is the safe direction: it can only fail to submerge something, never
    ///         wrongly bury geometry that straddles the surface.
    ///     </para>
    /// </summary>
    private float ResolveWorldBoundsMaxZ(
        uint meshId, CachedSubmesh12 submesh, Matrix4x4 world, float worldCenterZ, float worldRadius)
    {
        var sphereTop = worldCenterZ + worldRadius;
        if (submesh.IsBillboard || !_meshLocalBounds.TryGetValue(meshId, out var bounds))
        {
            return sphereTop;
        }

        // A degenerate/empty mesh is recorded as Min > Max (see CachedNifMesh12.LocalBoundsMin);
        // running the corner arithmetic on an inverted box yields a meaningless top.
        if (bounds.Min.X > bounds.Max.X || bounds.Min.Y > bounds.Max.Y || bounds.Min.Z > bounds.Max.Z)
        {
            return sphereTop;
        }

        // Max Z of the transformed box: worldZ = x·M13 + y·M23 + z·M33 + M43, so take the larger
        // endpoint of each axis independently. No need to materialize all eight corners.
        var maxZ = world.M43
                   + MathF.Max(bounds.Min.X * world.M13, bounds.Max.X * world.M13)
                   + MathF.Max(bounds.Min.Y * world.M23, bounds.Max.Y * world.M23)
                   + MathF.Max(bounds.Min.Z * world.M33, bounds.Max.Z * world.M33);
        return float.IsFinite(maxZ) ? MathF.Min(maxZ, sphereTop) : sphereTop;
    }

    /// <summary>
    ///     World-space BOTTOM of the submesh's bounds — the exact mirror of
    ///     <see cref="ResolveWorldBoundsMaxZ" />, with the same fallbacks and the same error
    ///     direction: a sphere-only answer extends LOWER than the true box, which can only demote a
    ///     draw from the above-all-water partition back to the interleaved status quo, never
    ///     wrongly lift water-adjacent geometry above the surface.
    /// </summary>
    private float ResolveWorldBoundsMinZ(
        uint meshId, CachedSubmesh12 submesh, Matrix4x4 world, float worldCenterZ, float worldRadius)
    {
        var sphereBottom = worldCenterZ - worldRadius;
        if (submesh.IsBillboard || !_meshLocalBounds.TryGetValue(meshId, out var bounds))
        {
            return sphereBottom;
        }

        if (bounds.Min.X > bounds.Max.X || bounds.Min.Y > bounds.Max.Y || bounds.Min.Z > bounds.Max.Z)
        {
            return sphereBottom;
        }

        var minZ = world.M43
                   + MathF.Min(bounds.Min.X * world.M13, bounds.Max.X * world.M13)
                   + MathF.Min(bounds.Min.Y * world.M23, bounds.Max.Y * world.M23)
                   + MathF.Min(bounds.Min.Z * world.M33, bounds.Max.Z * world.M33);
        return float.IsFinite(minZ) ? MathF.Max(minZ, sphereBottom) : sphereBottom;
    }

    /// <summary>
    ///     The placement of one transparent draw: its uploaded world matrix and its world bounds. The build
    ///     calls it when it adds a draw and the refresh when it places a draw again, with the same inputs (the
    ///     submesh, the mesh id, the physics-lite seed and the source world of the draw, the camera and the
    ///     render origin), so a draw the build placed holds bit for bit what a refresh would write. Only the
    ///     camera (billboards) and the animation clock (rigid-node and physics-lite draws, the moving draws of
    ///     <see cref="ReferenceBatchSet.AddBlendedDraw" />) and the recorded mesh bounds can change the result
    ///     for the same draw.
    /// </summary>
    private (Matrix4x4 World, float CenterZ, float Radius, float MaxZ, float MinZ, Vector2 CenterXY)
        ResolveBlendedPlacement(
            CachedSubmesh12 submesh,
            uint meshId,
            uint physicsLiteSeed,
            in Matrix4x4 sourceWorld,
            Vector3 cameraPosition,
            Vector3 cameraForward,
            Vector3 renderOrigin)
    {
        var sampledSourceWorld = ApplyRigidNodeAnimation(
            submesh, ApplyPhysicsLiteSway(submesh, physicsLiteSeed, sourceWorld));
        var worldCenter = Vector3.Transform(submesh.LocalBoundsCenter, sampledSourceWorld);
        var worldRadius = ResolveWorldBoundsRadius(submesh, sampledSourceWorld);
        var sampledRelativeWorld = sampledSourceWorld;
        sampledRelativeWorld.Translation -= renderOrigin;
        var world = submesh.IsBillboard
            ? BuildBillboardWorld(
                submesh.LocalBoundsCenter,
                submesh.BillboardMode,
                submesh.BillboardFrontNormal,
                submesh.BillboardNodeFrame,
                sampledSourceWorld,
                worldCenter,
                cameraPosition,
                cameraForward,
                renderOrigin)
            : sampledRelativeWorld;
        if (UsesNodeFrameBillboard(submesh))
        {
            // A node-frame card turns about its node origin (FIRE-1 part C), so its bounds center follows the
            // faced matrix: the sort distance, center Z, max/min Z and center XY below all take it.
            worldCenter = Vector3.Transform(submesh.LocalBoundsCenter, world) + renderOrigin;
        }

        // Max and min Z are recomputed rather than carried over: physics-lite sway rotates the placement, which
        // moves the box top independently of its centre.
        return (
            world,
            worldCenter.Z,
            worldRadius,
            ResolveWorldBoundsMaxZ(meshId, submesh, sampledSourceWorld, worldCenter.Z, worldRadius),
            ResolveWorldBoundsMinZ(meshId, submesh, sampledSourceWorld, worldCenter.Z, worldRadius),
            new Vector2(worldCenter.X, worldCenter.Y));
    }

    /// <summary>
    ///     True when the set's placements predate the render origin or the mesh bounds version of now, so a
    ///     reuse frame refreshes every draw instead of only the moving ones.
    /// </summary>
    private bool BlendedDrawsStale(ReferenceBatchSet batch, Vector3 renderOrigin) =>
        batch.BlendedRenderOrigin != renderOrigin || batch.BlendedBoundsVersion != _meshBoundsVersion;

    /// <summary>
    ///     Refreshes every placement when <paramref name="refreshAll" /> is set: on a reuse frame after a rebase
    ///     or new mesh bounds, on a publication only when a recorded mesh bound changed while the set was staged.
    ///     Otherwise only billboards and animated placements need new transforms. Both passes sort the
    ///     resulting world-space centers against the current camera on every draw.
    /// </summary>
    private void RefreshBlendedDraws(
        ReferenceBatchSet batch,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 renderOrigin,
        bool refreshAll)
    {
        RefreshBlendedDrawList(batch.BlendedDraws, batch.MovingBlendedDraws, refreshAll, cameraPosition, cameraForward, renderOrigin);
        RefreshBlendedDrawList(batch.DepthWritingBlendDraws, batch.MovingDepthWritingDraws, refreshAll, cameraPosition, cameraForward, renderOrigin);
        batch.BlendedBoundsVersion = _meshBoundsVersion;
        batch.BlendedRenderOrigin = renderOrigin;
    }

    private void RefreshBlendedDrawList(
        List<BlendedReferenceDraw> draws, List<int> movingIndices, bool refreshAll,
        Vector3 cameraPosition, Vector3 cameraForward, Vector3 renderOrigin)
    {
        var span = CollectionsMarshal.AsSpan(draws);
        var moving = CollectionsMarshal.AsSpan(movingIndices);
        var count = refreshAll ? span.Length : moving.Length;
        for (var i = 0; i < count; i++)
        {
            ref var draw = ref span[refreshAll ? i : moving[i]];
            var placement = ResolveBlendedPlacement(
                draw.Submesh, draw.MeshId, draw.PhysicsLiteSeed, draw.SourceWorld, cameraPosition, cameraForward,
                renderOrigin);
            draw = draw with
            {
                World = placement.World,
                WorldBoundsCenterZ = placement.CenterZ,
                WorldBoundsRadius = placement.Radius,
                WorldBoundsMaxZ = placement.MaxZ,
                WorldBoundsMinZ = placement.MinZ,
                WorldBoundsCenterXY = placement.CenterXY,
            };
        }
    }

    /// <summary>
    ///     Applies a baked rigid-node playback delta before the REFR placement (row-vector order:
    ///     delta * placement, mirroring <see cref="ApplyPhysicsLiteSway" />). One evaluation per
    ///     call on the shared global animation clock — all placements of a model stay in sync, the
    ///     engine's controller-manager behavior. Animations off returns the rest matrix unchanged.
    /// </summary>
    private Matrix4x4 ApplyRigidNodeAnimation(CachedSubmesh12 submesh, Matrix4x4 restWorld)
    {
        if (!AnimationsEnabled || submesh.RigidNodeAnimation is not { } track)
        {
            return restWorld;
        }

        // delta x placement would rotate a grass placement's w-lane record and add the delta's translation into M44.
        return GrassInstancePayload.CarryFrom(track.Evaluate(_animationClockSeconds) * restWorld, restWorld);
    }

    /// <summary>
    ///     Applies the strict FNV physics-lite descriptor before the REFR placement. The descriptor
    ///     lives in baked mesh-root-local space, so row-vector order is sway * placement. Turning the
    ///     GUI Animations switch off returns the byte-identical rest matrix; no batch rebuild or disk
    ///     cache invalidation is required.
    /// </summary>
    private Matrix4x4 ApplyPhysicsLiteSway(
        CachedSubmesh12 submesh,
        uint placedReferenceSeed,
        Matrix4x4 restWorld)
    {
        if (!AnimationsEnabled || submesh.PhysicsLiteSway is not { } descriptor)
        {
            return restWorld;
        }

        var sample = descriptor.Evaluate(_animationClockSeconds, placedReferenceSeed);
        return sample.Applied ? GrassInstancePayload.CarryFrom(sample.Transform * restWorld, restWorld) : restWorld;
    }

    /// <summary>
    ///     Per-instance generic exact cull for draw passes with an armed frustum, mirroring the
    ///     establishment cull's
    ///     resident-mesh tests WITHOUT the tolerant drift slack: square footprint reach, small-prop
    ///     distance LOD, frustum sphere. The batches hold the widened survivor superset; this keeps
    ///     the actually-drawn set exact for the CURRENT camera every frame — including on frozen
    ///     (reused) batches, where it is what makes camera drift inside the cull slack artifact-free.
    ///     The grass hard end is intentionally separate in the copy loops so disabling reference
    ///     frustum culling cannot call <c>IntersectsSphere</c> on an uninitialized frustum.
    /// </summary>
    /// <summary>
    ///     Reorders every active batch's instances so that all casters belonging to cascade 0 come
    ///     first, then those first reached by cascade 1, and so on — leaving
    ///     <see cref="OpaqueBatchState.CascadePrefix" /> as the count each cascade must draw.
    ///     <para>
    ///         Without this the replay submits the ENTIRE caster set to every cascade. Cascade 0 spans
    ///         2048 units of a 65,536-unit render radius, so ~99.7% of what it received was clipped
    ///         after full vertex shading; measured, the two near cascades cost ~11 ms of GPU each,
    ///         every frame.
    ///     </para>
    ///     <para>
    ///         A per-batch UNION bound would be useless here: batches key on submesh, so one common
    ///         rock model's batch spans the whole world and would never cull. Sorting works because
    ///         the cascades are concentric and nested, making "smallest containing cascade" a total
    ///         order whose prefixes are exactly the per-cascade sets.
    ///     </para>
    /// </summary>
    private bool SortBatchInstancesByCascade(BatchBuildState build, OpaqueBatchState batch)
    {
        const int sortWorkChunk = 512;
        if (build.CascadeSort is not { } cursor)
        {
            cursor = new CascadeBatchSortState(batch);
            build.CascadeSort = cursor;
        }
        else if (!ReferenceEquals(cursor.Batch, batch))
        {
            cursor.Retarget(batch);
        }

        // One call runs phases until it has moved a chunk of instances. Most batches hold a few instances and
        // are sorted whole in one call (it took five, each timed and checked by the caller); a large batch
        // still returns to the caller after every chunk.
        var budget = sortWorkChunk;
        while (true)
        {
            var next = cursor.Phase is CascadeBatchSortPhase.Initialize or CascadeBatchSortPhase.ShadowInitialize
                ? 1
                : Math.Min(sortWorkChunk, cursor.Count - cursor.Index);
            if (next > budget && budget < sortWorkChunk)
            {
                return false;
            }

            if (AdvanceCascadeSort(build, batch, cursor, sortWorkChunk))
            {
                return true;
            }

            budget -= next;
        }
    }

    /// <summary>Runs one phase step of a batch's cascade sort; true once the batch is sorted.</summary>
    private bool AdvanceCascadeSort(
        BatchBuildState build, OpaqueBatchState batch, CascadeBatchSortState cursor, int sortWorkChunk)
    {
        switch (cursor.Phase)
        {
            case CascadeBatchSortPhase.Initialize:
                Array.Clear(batch.CascadePrefix);
                Array.Clear(batch.ShadowOnlyCascadePrefix);
                // No fit (capture/export paths, or the kill switch): every cascade keeps the whole
                // caster set. Zero prefixes mean "no caster", so fill them explicitly.
                if (!ShadowCascadeCullEnabled || build.CascadeFit is not { } initialFit ||
                    initialFit.Radii.Length == 0)
                {
                    batch.CascadePrefix.AsSpan().Fill(batch.Instances.Count);
                    batch.ShadowOnlyCascadePrefix.AsSpan().Fill(batch.ShadowOnlyInstances.Count);
                    cursor.Phase = CascadeBatchSortPhase.Complete;
                    return true;
                }

                cursor.Cascades = Math.Min(initialFit.Radii.Length, ShadowMapRenderer12.CascadeCount);
                cursor.Slack = CullPositionSlack * 1.7321f;
                cursor.Count = batch.Instances.Count;
                cursor.Index = 0;
                cursor.HasSeeds = batch.PhysicsLiteSeeds.Count == cursor.Count;
                cursor.HasHeatmapIds = batch.HeatmapFormIds.Count == cursor.Count;
                Array.Clear(cursor.BucketCounts);
                _cascadeBucketScratch.Clear();
                _cascadeBucketScratch.EnsureCapacity(cursor.Count);
                if (cursor.Count == 0)
                {
                    cursor.Phase = CascadeBatchSortPhase.ShadowInitialize;
                }
                else if (batch.InstanceBounds.Count != cursor.Count)
                {
                    batch.CascadePrefix.AsSpan().Fill(cursor.Count);
                    cursor.Phase = CascadeBatchSortPhase.ShadowInitialize;
                }
                else
                {
                    cursor.Phase = CascadeBatchSortPhase.MainClassify;
                }
                return false;

            case CascadeBatchSortPhase.MainClassify:
            {
                var fit = build.CascadeFit!.Value;
                var casterReaches = build.Target.CascadeCasterReaches.AsSpan(0, cursor.Cascades);
                var lateralBasis = SunShadowMath.LateralBasis(fit.SunDirection);
                var stop = Math.Min(cursor.Index + sortWorkChunk, cursor.Count);
                var bounds = CollectionsMarshal.AsSpan(batch.InstanceBounds);
                while (cursor.Index < stop)
                {
                    var bucket = ClassifyCascade(
                        bounds[cursor.Index], fit, lateralBasis, casterReaches, cursor.Slack);
                    _cascadeBucketScratch.Add(bucket);
                    cursor.BucketCounts[bucket]++;
                    cursor.Index++;
                }

                if (cursor.Index == cursor.Count)
                {
                    PrepareCascadeScatter(
                        cursor.BucketCounts, cursor.WriteCursor,
                        batch.CascadePrefix, cursor.Cascades);
                    _cascadeSortMatrices.Clear();
                    _cascadeSortBounds.Clear();
                    _cascadeSortSeeds.Clear();
                    _cascadeSortHeatmapIds.Clear();
                    EnsureCapacity(_cascadeSortMatrices, cursor.Count);
                    EnsureCapacity(_cascadeSortBounds, cursor.Count);
                    if (cursor.HasSeeds) EnsureCapacity(_cascadeSortSeeds, cursor.Count);
                    if (cursor.HasHeatmapIds) EnsureCapacity(_cascadeSortHeatmapIds, cursor.Count);
                    cursor.Index = 0;
                    cursor.Phase = CascadeBatchSortPhase.MainScatter;
                }
                return false;
            }

            case CascadeBatchSortPhase.MainScatter:
            {
                var stop = Math.Min(cursor.Index + sortWorkChunk, cursor.Count);
                var sourceMatrices = CollectionsMarshal.AsSpan(batch.Instances);
                var sourceBounds = CollectionsMarshal.AsSpan(batch.InstanceBounds);
                var sourceSeeds = CollectionsMarshal.AsSpan(batch.PhysicsLiteSeeds);
                var sourceHeatmapIds = CollectionsMarshal.AsSpan(batch.HeatmapFormIds);
                var targetMatrices = CollectionsMarshal.AsSpan(_cascadeSortMatrices);
                var targetBounds = CollectionsMarshal.AsSpan(_cascadeSortBounds);
                var targetSeeds = CollectionsMarshal.AsSpan(_cascadeSortSeeds);
                var targetHeatmapIds = CollectionsMarshal.AsSpan(_cascadeSortHeatmapIds);
                while (cursor.Index < stop)
                {
                    var slot = cursor.WriteCursor[_cascadeBucketScratch[cursor.Index]]++;
                    targetMatrices[slot] = sourceMatrices[cursor.Index];
                    targetBounds[slot] = sourceBounds[cursor.Index];
                    if (cursor.HasSeeds) targetSeeds[slot] = sourceSeeds[cursor.Index];
                    if (cursor.HasHeatmapIds) targetHeatmapIds[slot] = sourceHeatmapIds[cursor.Index];
                    cursor.Index++;
                }

                if (cursor.Index == cursor.Count)
                {
                    cursor.Index = 0;
                    cursor.Phase = CascadeBatchSortPhase.MainCopy;
                }
                return false;
            }

            case CascadeBatchSortPhase.MainCopy:
            {
                var length = Math.Min(sortWorkChunk, cursor.Count - cursor.Index);
                var sourceMatrices = CollectionsMarshal.AsSpan(_cascadeSortMatrices);
                var sourceBounds = CollectionsMarshal.AsSpan(_cascadeSortBounds);
                sourceMatrices.Slice(cursor.Index, length).CopyTo(
                    CollectionsMarshal.AsSpan(batch.Instances).Slice(cursor.Index, length));
                sourceBounds.Slice(cursor.Index, length).CopyTo(
                    CollectionsMarshal.AsSpan(batch.InstanceBounds).Slice(cursor.Index, length));
                if (cursor.HasSeeds)
                {
                    CollectionsMarshal.AsSpan(_cascadeSortSeeds).Slice(cursor.Index, length).CopyTo(
                        CollectionsMarshal.AsSpan(batch.PhysicsLiteSeeds).Slice(cursor.Index, length));
                }
                if (cursor.HasHeatmapIds)
                {
                    CollectionsMarshal.AsSpan(_cascadeSortHeatmapIds).Slice(cursor.Index, length).CopyTo(
                        CollectionsMarshal.AsSpan(batch.HeatmapFormIds).Slice(cursor.Index, length));
                }
                cursor.Index += length;
                if (cursor.Index == cursor.Count)
                {
                    cursor.Phase = CascadeBatchSortPhase.ShadowInitialize;
                }
                return false;
            }

            case CascadeBatchSortPhase.ShadowInitialize:
                cursor.Count = batch.ShadowOnlyInstances.Count;
                cursor.Index = 0;
                cursor.HasSeeds = batch.ShadowOnlyPhysicsLiteSeeds.Count == cursor.Count;
                cursor.HasHeatmapIds = false;
                Array.Clear(cursor.BucketCounts);
                _cascadeBucketScratch.Clear();
                _cascadeBucketScratch.EnsureCapacity(cursor.Count);
                if (cursor.Count == 0)
                {
                    cursor.Phase = CascadeBatchSortPhase.Complete;
                    return true;
                }
                cursor.Phase = CascadeBatchSortPhase.ShadowClassify;
                return false;

            case CascadeBatchSortPhase.ShadowClassify:
            {
                var fit = build.CascadeFit!.Value;
                var casterReaches = build.Target.CascadeCasterReaches.AsSpan(0, cursor.Cascades);
                var lateralBasis = SunShadowMath.LateralBasis(fit.SunDirection);
                var stop = Math.Min(cursor.Index + sortWorkChunk, cursor.Count);
                var instances = CollectionsMarshal.AsSpan(batch.ShadowOnlyInstances);
                var submesh = batch.Submesh;
                while (cursor.Index < stop)
                {
                    // Shadow-only matrices are render-origin relative; the fit is absolute. These casters carry no
                    // bounds list: the rule gives the sphere about the instance origin, radius 0 (a point, as always)
                    // for every game but Fallout 4.
                    var center = instances[cursor.Index].Translation + build.RenderOrigin;
                    var radius = ShadowCasterReachRule.ShadowOnlyCasterRadius(
                        submesh.LocalBoundsCenter, submesh.LocalBoundsRadius, in instances[cursor.Index]);
                    var bucket = ClassifyCascade(
                        new Vector4(center, radius), fit, lateralBasis, casterReaches, cursor.Slack);
                    _cascadeBucketScratch.Add(bucket);
                    cursor.BucketCounts[bucket]++;
                    cursor.Index++;
                }

                if (cursor.Index == cursor.Count)
                {
                    PrepareCascadeScatter(
                        cursor.BucketCounts, cursor.WriteCursor,
                        batch.ShadowOnlyCascadePrefix, cursor.Cascades);
                    _cascadeSortMatrices.Clear();
                    _cascadeSortSeeds.Clear();
                    EnsureCapacity(_cascadeSortMatrices, cursor.Count);
                    if (cursor.HasSeeds) EnsureCapacity(_cascadeSortSeeds, cursor.Count);
                    cursor.Index = 0;
                    cursor.Phase = CascadeBatchSortPhase.ShadowScatter;
                }
                return false;
            }

            case CascadeBatchSortPhase.ShadowScatter:
            {
                var stop = Math.Min(cursor.Index + sortWorkChunk, cursor.Count);
                var sourceMatrices = CollectionsMarshal.AsSpan(batch.ShadowOnlyInstances);
                var sourceSeeds = CollectionsMarshal.AsSpan(batch.ShadowOnlyPhysicsLiteSeeds);
                var targetMatrices = CollectionsMarshal.AsSpan(_cascadeSortMatrices);
                var targetSeeds = CollectionsMarshal.AsSpan(_cascadeSortSeeds);
                while (cursor.Index < stop)
                {
                    var slot = cursor.WriteCursor[_cascadeBucketScratch[cursor.Index]]++;
                    targetMatrices[slot] = sourceMatrices[cursor.Index];
                    if (cursor.HasSeeds) targetSeeds[slot] = sourceSeeds[cursor.Index];
                    cursor.Index++;
                }

                if (cursor.Index == cursor.Count)
                {
                    cursor.Index = 0;
                    cursor.Phase = CascadeBatchSortPhase.ShadowCopy;
                }
                return false;
            }

            case CascadeBatchSortPhase.ShadowCopy:
            {
                var length = Math.Min(sortWorkChunk, cursor.Count - cursor.Index);
                CollectionsMarshal.AsSpan(_cascadeSortMatrices).Slice(cursor.Index, length).CopyTo(
                    CollectionsMarshal.AsSpan(batch.ShadowOnlyInstances).Slice(cursor.Index, length));
                if (cursor.HasSeeds)
                {
                    CollectionsMarshal.AsSpan(_cascadeSortSeeds).Slice(cursor.Index, length).CopyTo(
                        CollectionsMarshal.AsSpan(batch.ShadowOnlyPhysicsLiteSeeds).Slice(cursor.Index, length));
                }
                cursor.Index += length;
                if (cursor.Index == cursor.Count)
                {
                    cursor.Phase = CascadeBatchSortPhase.Complete;
                    return true;
                }
                return false;
            }

            case CascadeBatchSortPhase.Complete:
                return true;
            default:
                throw new InvalidOperationException($"Unexpected cascade-sort phase {cursor.Phase}.");
        }
    }

    private static void PrepareCascadeScatter(
        int[] bucketCounts,
        int[] writeCursor,
        int[] prefix,
        int cascades)
    {
        var running = 0;
        for (var c = 0; c <= cascades; c++)
        {
            writeCursor[c] = running;
            running += bucketCounts[c];
            if (c < cascades) prefix[c] = running;
        }

        // Bucket `cascades` is outside every supplied cascade and deliberately excluded. Any
        // renderer cascade beyond the supplied radii inherits the widest real prefix.
        for (var c = cascades; c < prefix.Length; c++)
        {
            prefix[c] = prefix[cascades - 1];
        }
    }

    /// <summary>Returns the smallest containing cascade's index, or the cascade count when none contains the caster.</summary>
    private static int ClassifyCascade(
        Vector4 bounds,
        (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan) fit,
        in SunShadowMath.CascadeLateralBasis lateralBasis,
        ReadOnlySpan<float> casterReaches,
        float slack)
    {
        var delta = new Vector3(bounds.X, bounds.Y, bounds.Z) - fit.Anchor;
        for (var c = 0; c < casterReaches.Length; c++)
        {
            // A replayed cascade renders through its PUBLISHED frustum, whose anchor may lag this
            // frame's classification anchor by up to the cascade's own snap quantum per axis — widen
            // this cascade's reach by that quantum so the lag cannot truncate a caster out of the box
            // that actually draws it.
            var snap = c < fit.Snaps.Length ? fit.Snaps[c] : 0f;
            // The up-sun reach MUST come from the same rule the pass's BuildLightFrustum call uses
            // (ShadowCasterReachRule, which WorldView3DControl.Frame.RecordSunShadowPass reads) — this decides
            // what is submitted, that decides what is rasterized, and a mismatch is a silent hole in the near
            // cascade.
            if (SunShadowMath.CascadeContains(
                    delta, fit.SunDirection, lateralBasis, fit.Radii[c], bounds.W, slack, snap, casterReaches[c]))
            {
                return c;
            }
        }

        return casterReaches.Length;
    }

    private static void EnsureCapacity<T>(List<T> list, int count)
    {
        if (list.Capacity < count) list.Capacity = count;
        CollectionsMarshal.SetCount(list, count);
    }

    private bool PassesExactCull(Vector4 bounds)
    {
        var rdx = MathF.Abs(bounds.X - _frameCylinderX);
        var rdy = MathF.Abs(bounds.Y - _frameCylinderY);
        var reach = _frameCylinderRadius + bounds.W + FrustumCullMargin;
        if (rdx > reach || rdy > reach)
        {
            return false;
        }

        var horizontalDistanceSquared = (rdx * rdx) + (rdy * rdy);
        if (_enableDistanceLod && bounds.W < SmallPropLodRadius
                               && horizontalDistanceSquared > _frameSmallPropCutoffSq)
        {
            return false;
        }

        return _frameFrustum.IntersectsSphere(
            new Vector3(bounds.X, bounds.Y, bounds.Z), bounds.W + FrustumCullMargin);
    }

    private bool PassesExactGrassDistance(Vector3 absolutePlacement, bool isGrass)
        => PassesExactGrassDistance(
            HorizontalDistanceSquared(absolutePlacement, _frameCylinderX, _frameCylinderY),
            isGrass);

    private bool PassesExactGrassDistance(float horizontalDistanceSquared, bool isGrass)
        => GrassDistanceCullPolicy.Passes(
            isGrass,
            in _grassDistanceEnvelope,
            horizontalDistanceSquared,
            _frameCylinderRadius);

    private static float HorizontalDistanceSquared(Vector3 placement, float cameraX, float cameraY)
    {
        var dx = placement.X - cameraX;
        var dy = placement.Y - cameraY;
        return (dx * dx) + (dy * dy);
    }

    /// <summary>
    ///     Per-instance runtime SpeedTree LOD selection. Every component batch carries all placements;
    ///     filtering while copying worlds into the frame ring keeps exactly one logical LOD active even
    ///     when batch reuse freezes the CPU-side lists while the camera continues moving.
    /// </summary>
    private bool PassesSpeedTreeLod(
        CachedSubmesh12 submesh,
        Matrix4x4 world,
        Vector4 absoluteBounds)
    {
        if (submesh.SpeedTreeLod is not { IsValid: true } metadata)
        {
            return true;
        }

        var placement = new Vector3(absoluteBounds.X, absoluteBounds.Y, absoluteBounds.Z);
        return SelectsSpeedTreeLod(world, placement, metadata);
    }

    /// <summary>Shadow-only placements do not carry a parallel bounds array; recover their absolute
    /// origin from the render-origin-folded world matrix.</summary>
    private bool PassesSpeedTreeLod(CachedSubmesh12 submesh, Matrix4x4 world)
    {
        if (submesh.SpeedTreeLod is not { IsValid: true } metadata)
        {
            return true;
        }

        var placement = world.Translation + _frameRenderOrigin;
        return SelectsSpeedTreeLod(world, placement, metadata);
    }

    private bool SelectsSpeedTreeLod(
        Matrix4x4 world,
        Vector3 absolutePlacement,
        in SpeedTreeLodMetadata metadata)
    {
        var scaleBasis = new Vector3(world.M11, world.M12, world.M13);
        var uniformScale = scaleBasis.Length();
        var distance = Vector3.Distance(_frameCameraPosition, absolutePlacement);
        return SpeedTreeRuntimeLod.SelectLevelForPlacement(distance, uniformScale, metadata) == metadata.Level;
    }


}
#endif
