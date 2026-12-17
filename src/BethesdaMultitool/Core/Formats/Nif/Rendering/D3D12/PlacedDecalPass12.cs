#if WINDOWS_GUI
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;
using Vortice.Direct3D12;
using static BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRendererConstants12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Lays the placed decals over the finished opaque picture. The game only has the decals of the cells around the
///     player; they are small, so here too only the near ones are drawn.
/// </summary>
/// <param name="meshes">The models, which keep each decal's box and textures.</param>
/// <param name="pipelines">The pipelines.</param>
/// <param name="ringBuffer">The memory of the frame.</param>
/// <param name="constants">Gives the constants of a batch whose instances start at 0.</param>
internal sealed class PlacedDecalPass12(
    ReferenceMeshCache12 meshes,
    ReferencePipelineFactory12 pipelines,
    GpuRingBuffer12 ringBuffer,
    Func<OpaqueBatchState, InstanceDrawConstants> constants)
{
    // Fallout 4 loads two cells around the player's.
    private const float CellsAway = 3f;

    // A decal whose radius is less than this part of its distance covers a pixel or two.
    private const float SmallestVisible = 0.002f;

    private const int UploadsPerFrame = 8;

    private readonly PlacedDecalSurfaces12 _surfaces = new(
        (path, category) => meshes.GetOrWarmCollisionMesh(path, category, 0f));

    private readonly Dictionary<(uint Base, int Quarter), PlacedDecalGroup12> _groups = [];

    /// <summary>How many decals the last frame drew.</summary>
    internal int Drawn { get; private set; }

    /// <summary>How many decals still look for the surface they lie on.</summary>
    internal int Searching => _surfaces.Searching;

    /// <summary>How many decals have no surface in front of them.</summary>
    internal int WithoutSurface => _surfaces.WithoutSurface;

    /// <summary>Forgets the decals of the last world.</summary>
    internal void Clear()
    {
        _surfaces.Clear();
        _groups.Clear();
        Drawn = 0;
    }

    /// <summary>Collects the decals that this frame shows.</summary>
    /// <param name="cells">The cells in reach, the nearest first.</param>
    /// <param name="exterior">The cells of an exterior by their place, or null.</param>
    /// <param name="cache">The world.</param>
    /// <param name="camera">Where the camera is.</param>
    /// <param name="renderOrigin">The origin that the frame's positions are relative to.</param>
    /// <param name="frustum">What the camera sees.</param>
    /// <param name="cellSize">The size of a cell.</param>
    /// <param name="isVisible">Whether the viewer's filters leave a decal in.</param>
    /// <returns>Whether there is anything to draw.</returns>
    internal bool Collect(
        IEnumerable<CellRecord> cells,
        Dictionary<(int gx, int gy), CellRecord>? exterior,
        WorldRenderCache cache,
        Vector3 camera,
        Vector3 renderOrigin,
        in Frustum frustum,
        float cellSize,
        Func<PlacedDecal, bool> isVisible)
    {
        foreach (var group in _groups.Values)
        {
            group.Boxes.Clear();
        }

        _surfaces.BeginFrame();
        var reach = CellsAway * cellSize;
        var any = false;
        foreach (var cell in cells)
        {
            if (!IsNear(cell, camera, cellSize))
            {
                continue;
            }

            foreach (var decal in cache.GetPlacedDecals(cell))
            {
                var away = Vector3.Distance(decal.Center, camera);
                if (away - decal.Radius > reach || decal.Radius < away * SmallestVisible || !isVisible(decal))
                {
                    continue;
                }

                var box = decal.Box;
                if (decal.FindsSurface)
                {
                    if (!_surfaces.TryGet(decal, cell, exterior, cache, out var surface) || surface is not { } point)
                    {
                        continue;
                    }

                    box.Translation = point;
                }

                if (!frustum.IntersectsSphere(box.Translation, decal.Radius))
                {
                    continue;
                }

                box.Translation -= renderOrigin;
                box.M14 = decal.Opacity;
                var key = (decal.BaseFormId, decal.Quarter);
                if (!_groups.TryGetValue(key, out var group))
                {
                    _groups.Add(key, group = new PlacedDecalGroup12());
                }

                group.Boxes.Add(box);
                any = true;
            }
        }

        return any;
    }

    private static bool IsNear(CellRecord cell, Vector3 camera, float cellSize)
    {
        if (cell.IsInterior || cell.GridX is not { } x || cell.GridY is not { } y)
        {
            return true;
        }

        var away = Vector2.Abs(new Vector2(camera.X, camera.Y) / cellSize - new Vector2(x + 0.5f, y + 0.5f));
        return MathF.Max(away.X, away.Y) <= CellsAway + 1f;
    }

    /// <summary>Draws the collected decals. The scene's depth must be readable and the frame's constants bound.</summary>
    /// <param name="commands">The open command list.</param>
    /// <param name="frameIndex">The frame of the ring buffer.</param>
    /// <param name="cache">The world.</param>
    /// <param name="depth">The scene's depth.</param>
    internal unsafe void Draw(
        ID3D12GraphicsCommandList commands, int frameIndex, WorldRenderCache cache, NifSceneDepthView depth)
    {
        Drawn = 0;
        var uploads = UploadsPerFrame;
        var pipelineSet = false;
        foreach (var (key, group) in _groups)
        {
            if (group.Boxes.Count == 0)
            {
                continue;
            }

            var model = Model(commands, cache, key.Base, ref uploads);
            if (model is not { IsDisposed: false, TexturesReady: true, Submeshes: [var box, ..] })
            {
                continue;
            }

            if (!ReferenceEquals(group.Batch?.Submesh, box))
            {
                group.Batch = new OpaqueBatchState(
                    box, pipelines.GetProjectedDecalPipeline(), false, false, 0f, false, 0);
            }

            var boxes = CollectionsMarshal.AsSpan(group.Boxes);
            var bytes = (uint)(boxes.Length * sizeof(Matrix4x4));
            if (!ringBuffer.TryAllocate(frameIndex, bytes, out var instances, (uint)sizeof(Matrix4x4)) ||
                !ringBuffer.TryAllocate(frameIndex, (uint)sizeof(InstanceDrawConstants), out var settings,
                    GpuRingBuffer12.CbAlignment))
            {
                return;
            }

            boxes.CopyTo(new Span<Matrix4x4>((void*)instances.CpuPtr, boxes.Length));
            *(InstanceDrawConstants*)settings.CpuPtr = constants(group.Batch!) with
            {
                SoftParticle = new Vector4(
                    NifSoftParticleDepthBinding.Encode(depth.BindlessIndex, depth.SampleCount), depth.Near, depth.Far,
                    box.DecalUv?.OpacityClamps == true ? 1f : 0f),
                // A decal neither sways nor is grass, so its shader finds its places in the textures here.
                Wind = box.DecalUv?.Surface ?? PlacedDecalUv.OfQuarter(key.Quarter),
                TallGrassWind = box.DecalUv?.Opacity ?? default
            };

            if (!pipelineSet)
            {
                commands.SetPipelineState(group.Batch!.Pso);
                pipelineSet = true;
            }

            commands.SetGraphicsRootShaderResourceView(
                (uint)GpuRootSignature12.Slots.ReferenceInstanceSrv, instances.GpuAddress);
            commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, settings.GpuAddress);
            commands.IASetVertexBuffers(0, box.EffectiveVertexBufferView);
            commands.IASetIndexBuffer(box.IndexBufferView);
            commands.DrawIndexedInstanced((uint)box.IndexCount, (uint)boxes.Length, 0, 0, 0);
            Drawn += boxes.Length;
        }
    }

    private CachedNifMesh12? Model(
        ID3D12GraphicsCommandList commands, WorldRenderCache cache, uint baseFormId, ref int uploads)
    {
        if (cache.TextureSetIndex?.TryGetValue(baseFormId, out var set) == true)
        {
            return meshes.GetOrUploadDecal(commands, set, cache.Game, ref uploads);
        }

        return cache.ProjectedDecals?.TryGetValue(baseFormId, out var decal) == true
            ? meshes.GetOrUploadDecal(commands, decal, ref uploads)
            : null;
    }
}
#endif
