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
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Lifetime;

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
        // Merged models (design PERF-SECTION 6): a command-line capture resolves the Performance values with
        // DetailMode.Defaults and never reads the app's saved settings, so a capture does not change with what someone
        // saved on the app's Settings page. Set before the first bake; Fallout 4 alone reads it.
        context.Cache.UseCombinedObjects = ViewerDetailResolver.Resolve(new ViewerDetailSettings(),
            DetailMode.Defaults, context.Cache.Game, BethesdaMultitool.Core.EnvironmentVariables.Get).MergedModels.Value;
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
        ref Vector3 maximum, CancellationToken token)
    {
        var oldMin = minimum;
        var oldMax = maximum;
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
                placement.WorldMatrix, ref minimum, ref maximum);
        }
        _prefetchPending |= _meshes.PendingDecodeCount != 0 || _meshes.FrameActiveDecodes != 0 ||
            _meshes.PendingMaterializationRetryCount != 0 || _meshes.PendingTextureResolves != 0 ||
            _meshes.PendingTextureUploads != 0 || budget != 16;
        return minimum != oldMin || maximum != oldMax;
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
