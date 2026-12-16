// SPDX-License-Identifier: 0BSD
#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Slfx77.Multitool.Core.Lifetime;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>One capture's placed-object pipeline; the parent owns GPU fencing and retains this owner before initialization.</summary>
internal sealed class WorldReferenceNativeCapture12 : IDisposable
{
    private MeshArchiveSet? _archives;
    private NifTextureResolver? _cpuTextures;
    private NifGpuTextureResolver? _gpuTextures;
    private GpuTextureCache12? _textures;
    private WorldActorSceneSource? _actors;
    private ReferenceMeshCache12? _meshes;
    private ReferenceRenderer12? _renderer;
    private readonly ReferenceEnabledOverrideStore _overrides = new();
    private RenderableReference[] _placements = [];
    private readonly HashSet<string> _missing = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<uint> _water = [];
    private RetiredResourceDisposal? _retirement;
    private bool _prefetchPending;
    // The render cache Initialize published the art source to (Fallout 4 only); Dispose clears it first.
    private WorldRenderCache? _combinedArtRenderCache;

    /// <summary>Installs exact selected asset mounts and the GUI's existing material/actor pipeline.</summary>
    /// <param name="graphics">The capture's graphics context.</param>
    /// <param name="context">The selected placements and asset mounts.</param>
    /// <param name="atmosphereLit">True when --hour binds the 3D view's atmosphere (lighting on); false keeps the
    /// neutral b3 constants, whose lighting lane is off.</param>
    internal void Initialize(BethesdaSceneViewerGraphicsContext12 graphics, WorldReferenceCaptureContext context,
        bool atmosphereLit = false)
    {
        _archives = MeshArchiveSet.Open(context.Meshes);
        _cpuTextures = new NifTextureResolver(context.Textures);
        _gpuTextures = new NifGpuTextureResolver(context.Textures);
        _textures = new GpuTextureCache12(graphics.Gpu, graphics.Recorder, graphics.DescriptorHeap,
            _gpuTextures, graphics.DeletionQueue);
        // A source without an actor catalog (standalone Fallout 4) draws no actor; the mesh cache takes a null source,
        // as the 3D view's does, and every other placement draws as usual.
        _actors = context.Cache.ActorCatalog is { } actorCatalog
            ? new WorldActorSceneSource(actorCatalog, context.PrimaryPath,
                context.Meshes.Mounts.Select(mount => mount.Path).ToArray(),
                context.Textures.Mounts.Select(mount => mount.Path).ToArray(), context.Meshes, context.Textures)
            : null;
        _meshes = new ReferenceMeshCache12(graphics.Gpu, _archives, _cpuTextures, _textures,
            graphics.DeletionQueue, graphics.Recorder, capacity: 2048,
            speedTreeLeafTextures: context.TreeLeaves, speedTreeDimming: context.TreeDimming, actorScenes: _actors,
            flameForms: context.FlameForms)
        { StreamingThrottled = false };
        // Merged models (design PERF-PRESETS 2.4 and 4): the values the command resolved once from --detail and prints in
        // its receipt, so the receipt is what this capture drew. The default, faithful (DetailMode.Defaults), never reads
        // the app's saved settings. Set before the first bake; Fallout 4 alone reads it.
        context.Cache.UseCombinedObjects = context.Detail.MergedModels.Value;
        // Fallout 4: publish the mesh cache's precombined art source before the first bake (GetPlacementList below), as
        // WorldView3DControl.Pipeline.cs does, so the capture hides and merges exactly what the 3D view does
        // (FO4-PRECOMBINE R6b). Dispose clears it before the mesh cache and its archives are released.
        if (context.Cache.Game == BethesdaGame.Fallout4)
        {
            context.Cache.SetCombinedArt(_meshes.CombinedArt);
            _combinedArtRenderCache = context.Cache;
        }
        _renderer = new ReferenceRenderer12(graphics.Gpu, graphics.Recorder, graphics.RingBuffer,
            graphics.RootSignature, graphics.DescriptorHeap, _meshes, graphics.DeletionQueue,
            context.Cache.Game, _overrides) { StreamingThrottled = false };
        // The viewer's per-frame material gate (WorldView3DControl.Frame.cs, SetFnvActiveAdtBaseState) in the state
        // this capture draws: lighting as the bound b3 says, no projected sun shadow, no fog, and no placed lights
        // (none is ever selected here). So under --hour ordinary New Vegas materials take the active ADT (SLS2000)
        // route the 3D view takes at that hour with fog off, never the "lighting-disabled" fallback.
        _renderer.SetFnvActiveAdtBaseState(
            lightingEnabled: atmosphereLit, projectedSunShadowActive: false, fogEnabled: false);
        _renderer.LoadData(context.Cache, context.Cells, null);
        var visibility = _renderer.VisibilityKey;
        _placements = context.Cells.Values.SelectMany(context.Cache.GetPlacementList)
            .Where(placement => visibility.IsVisible(placement, _overrides)).ToArray();
    }

    /// <summary>Queues all admitted placements before culling, and fits actual decoded geometry rather than fallback spheres.</summary>
    internal bool PrepareFrame(BethesdaSceneViewerGraphicsContext12 graphics, ref Vector3 minimum,
        ref Vector3 maximum, WorldCaptureBounds framing, CancellationToken token)
    {
        var oldMin = minimum;
        var oldMax = maximum;
        var oldProjectedMin = framing.ProjectedMinimum;
        var oldProjectedMax = framing.ProjectedMaximum;
        var oldWorldBoxFallback = framing.RequiresWorldBox;
        _meshes!.ResetFrameStats();
        var budget = 16;
        _prefetchPending = false;
        _missing.Clear();
        foreach (var placement in _placements)
        {
            token.ThrowIfCancellationRequested();
            var mesh = placement.BendableSplineMesh is { } generated
                ? _meshes.GetOrUploadGenerated(graphics.Recorder.CommandList, generated, ref budget)
                : _meshes.GetOrUpload(graphics.Recorder.CommandList, placement.ModelPath, ref budget,
                    alternateTextures: placement.AlternateTextures, flamesOff: placement.FlamesOff,
                    combinedGeometryOrigin: placement.CombinedGeometryOrigin);
            if (mesh is null)
            {
                _missing.Add(placement.ModelPath);
                continue;
            }
            _prefetchPending |= !mesh.TexturesReady;
            if (mesh.WaterPlanesLocal.Count > 0) { _water.Add(placement.FormId); }
            WorldCaptureBounds.IncludeTransformed(mesh.LocalBoundsMin, mesh.LocalBoundsMax,
                placement.WorldMatrix, ref minimum, ref maximum, framing);
            IncludeDynamicBounds(mesh, placement, framing, ref minimum, ref maximum);
        }
        _prefetchPending |= _meshes.PendingDecodeCount != 0 || _meshes.FrameActiveDecodes != 0 ||
            _meshes.PendingMaterializationRetryCount != 0 || _meshes.PendingTextureResolves != 0 ||
            _meshes.PendingTextureUploads != 0 || budget != 16;
        // A newly decoded placement can extend the projection while remaining inside the world-axis union.
        return minimum != oldMin || maximum != oldMax || framing.ProjectedMinimum != oldProjectedMin ||
            framing.ProjectedMaximum != oldProjectedMax || framing.RequiresWorldBox != oldWorldBoxFallback;
    }

    /// <summary>Uses existing proven dynamic reach; unqualified deformation keeps the capture's previous world-box fit.</summary>
    private static void IncludeDynamicBounds(CachedNifMesh12 mesh, RenderableReference placement,
        WorldCaptureBounds framing, ref Vector3 minimum, ref Vector3 maximum)
    {
        if (mesh.Animation is not null)
        {
            RequireWorldBox(framing, placement, "skinned animation");
            return;
        }
        foreach (var submesh in mesh.Submeshes)
        {
            // Only the extractor's static blended particle cards have known symmetric corners and
            // stored centers. SpeedTree leaves and every composed/live deformation keep the fallback.
            var bakedParticleCards = submesh.IsLeafBillboard && submesh.ParticleCenters is { Length: > 0 } &&
                submesh.AlphaRenderMode == NifAlphaRenderMode.Blend && !submesh.IsBillboard &&
                !submesh.IsSpeedTreeBranch && submesh.SpeedTreeLod is null && submesh.LiveParticles is null &&
                submesh.Skin is null && submesh.RigidNodeAnimation is null && submesh.PhysicsLiteSway is null &&
                !submesh.IsTallGrass && !submesh.IsBendableSplineWind;
            // The cache radius does not compose these deformations. Preserve the previous conservative fit
            // until their actual draw-time bounds are supplied; do not infer reach from rest vertices.
            // TREE_ANIM changes only alpha provenance in the current reference/shadow pixel shaders;
            // the ordinary vertex route does not deform it (ModernStandardOpaqueShaderPolicy).
            var fallbackReason = submesh.RigidNodeAnimation is not null ? "rigid node animation" :
                submesh.Skin is not null ? "skinned submesh" :
                submesh.LiveParticles is not null ? "live particles" :
                submesh.IsLeafBillboard && !bakedParticleCards ? "leaf billboard" :
                submesh.IsTallGrass ? "tall grass" :
                submesh.IsBendableSplineWind ? "spline wind" :
                submesh.IsBillboard && submesh.PhysicsLiteSway is not null ? "billboard with sway" : null;
            if (fallbackReason is not null)
            {
                RequireWorldBox(framing, placement, fallbackReason);
                continue;
            }
            if (bakedParticleCards)
            {
                framing.IncludeBakedParticleCards(submesh.ParticleCenters!, submesh.LocalBoundsRadius,
                    placement.WorldMatrix, ref minimum, ref maximum);
                continue;
            }
            if (submesh.PhysicsLiteSway is not null || (submesh.IsBillboard && submesh.BillboardNodeFrame is not null &&
                NifBillboardFacing.TurnsAboutNode(submesh.BillboardMode)))
            {
                // ReferenceMeshCache12 expands this origin-centered sphere for hinge and node-frame reach.
                framing.IncludeSphere(Vector3.Zero, mesh.LocalBoundsRadius, placement.WorldMatrix, ref minimum, ref maximum);
            }
            else if (submesh.IsBillboard)
            {
                // BuildBillboardWorld rotates around the transformed bounds center and uses row-0 uniform scale.
                var world = placement.WorldMatrix;
                var center = Vector3.Transform(submesh.LocalBoundsCenter, world);
                var scale = new Vector3(world.M11, world.M12, world.M13).Length();
                framing.IncludeSphere(center, submesh.LocalBoundsRadius * scale, Matrix4x4.Identity, ref minimum, ref maximum);
            }
        }
    }

    /// <summary>Latches the existing conservative fit and reports only its first triggering placement.</summary>
    /// <param name="framing">The current capture's monotonic bounds state.</param>
    /// <param name="placement">The actual placement requiring the legacy fit.</param>
    /// <param name="reason">The first unqualified deformation on this placement.</param>
    private static void RequireWorldBox(WorldCaptureBounds framing, RenderableReference placement, string reason)
    {
        if (framing.RequiresWorldBox) return;
        framing.RequiresWorldBox = true;
        AnsiConsole.WriteLine($"Camera bounds: legacy world-box fit for {placement.ModelPath} ({reason}).");
    }

    /// <summary>Records the live opaque and blended material passes with the fitted capture camera.</summary>
    internal void Render(WorldTerrainCaptureCamera camera, VisibilityCylinder cylinder, bool deferBlended = false)
    {
        _renderer!.SetTransparencyStreamActive(false);
        _renderer.Render(camera.ViewProjection, cylinder, deferBlended: deferBlended,
            cameraPosition: camera.Eye, cameraForward: Vector3.Normalize(camera.Center - camera.Eye));
    }

    /// <summary>Uses the viewer's orthographic local-water partition before drawing the surface.</summary>
    internal void RenderBelowWater(WaterRenderer12 water, float eyeZ)
    {
        _renderer!.SetSceneDepth(uint.MaxValue, 1f, 2f);
        _renderer.RenderBlendedDeferredBelowWater(water, eyeZ);
    }

    /// <summary>Completes the same deferred list after water, which deliberately does not write depth.</summary>
    internal void RenderAboveWater(WaterRenderer12 water, float eyeZ) =>
        _renderer!.RenderBlendedDeferredAtOrAboveWater(water, eyeZ);

    /// <summary>Checks fresh renderer counters; permanent missing assets are reported, never treated as pending forever.</summary>
    internal bool IsReady => !_prefetchPending && _renderer!.LastFrameDrawsTruncated == 0 &&
        StreamingQuiescence.IsQuiesced(_renderer.LastStats, null, strict: true);

    /// <summary>Detaches counts and exact source reads while all sources remain alive.</summary>
    internal WorldReferenceCaptureResult GetResult()
    {
        var sessions = new[] { _archives!.Selection, _cpuTextures!.AssetSelection!, _gpuTextures!.AssetSelection! };
        if (sessions.Any(session => session.ReceiptsTruncated) || !_gpuTextures.HasCompleteReadReceipts)
        {
            throw new InvalidOperationException(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Native object capture source evidence is incomplete. " +
                $"Mesh: Sequence={sessions[0].Sequence}, ReceiptsTruncated={sessions[0].ReceiptsTruncated}; " +
                $"CPU textures: Sequence={sessions[1].Sequence}, ReceiptsTruncated={sessions[1].ReceiptsTruncated}; " +
                $"GPU textures: Sequence={sessions[2].Sequence}, ReceiptsTruncated={sessions[2].ReceiptsTruncated}; " +
                $"GPU HasCompleteReadReceipts={_gpuTextures.HasCompleteReadReceipts}."));
        }
        return new(_renderer!.ReferencesDrawnLastFrame,
            _missing.Concat(_renderer.LastFrameMissingMeshPaths).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray(),
            sessions.SelectMany(session => session.Receipts()).Distinct().ToArray(), _water.Count);
    }

    /// <summary>After the parent's GPU fence, stops render/decode producers before releasing their asset sources.</summary>
    public void Dispose()
    {
        // First: the cache must never hold an art source over the archive set this disposal is about to close.
        _combinedArtRenderCache?.SetCombinedArt(null);
        _combinedArtRenderCache = null;
        if (_retirement is null)
        {
            _retirement = new RetiredResourceDisposal();
            _retirement.Add(_renderer, "capture reference renderer");
            _retirement.Add(_meshes, "capture reference mesh cache", 1);
            // A successful mesh cache owns actor disposal; failed construction leaves ownership here.
            if (_meshes is null) { _retirement.Add(_actors, "capture actor source", 1); }
            _retirement.Add(_textures, "capture reference textures", 2);
            _retirement.Add(_cpuTextures, "capture CPU texture source", 3);
            _retirement.Add(_gpuTextures, "capture GPU texture source", 3);
            _retirement.Add(_archives, "capture mesh archives", 3);
        }
        _retirement.Dispose();
    }
}
#endif
