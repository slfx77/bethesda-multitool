// SPDX-License-Identifier: 0BSD
#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Capture-owned CELL water using the viewer's existing orthographic export policy and renderer.</summary>
/// <remarks>The parent fences GPU work before disposal; the terrain texture resolver is borrowed, never disposed here.</remarks>
internal sealed class WorldWaterNativeCapture12(WorldWaterCaptureContext context) : IDisposable
{
    private WaterRenderer12? _renderer;
    private readonly Dictionary<(string Path, bool Normal), GpuTextureCache12.Entry> _entries = [];
    private uint? _boundWater;
    private bool _bound;

    internal WaterRenderer12 Renderer => _renderer ?? throw new InvalidOperationException("CELL water is not initialized.");
    internal int AdmittedCells => context.Index.WaterCells.Count;

    /// <summary>Called inside the current command list after descriptor retirement; binds only admitted water materials.</summary>
    internal void Prepare(BethesdaSceneViewerGraphicsContext12 graphics, TerrainTextureResolver12 textures,
        Vector3 eye, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_renderer is null)
        {
            _renderer = new WaterRenderer12(graphics.Gpu, graphics.Recorder, graphics.RingBuffer,
                graphics.RootSignature, graphics.DescriptorHeap, graphics.DeletionQueue);
            _renderer.SetGame(context.Game);
            _renderer.FlatNormalBindlessIndex = textures.FlatNormalFallback.BindlessIndex;
            _renderer.SetSceneDepth(uint.MaxValue, 1f, 2f);
            if (context.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
            {
                var materials = new Dictionary<uint, WaterRenderer12.FnvWaterMaterialBinding>();
                foreach (var water in context.Index.WaterCells)
                {
                    token.ThrowIfCancellationRequested();
                    var selection = BethesdaMultitool.Core.WorldData.WaterAppearanceSelectionResolver.Resolve(
                        water.Cell, context.World, context.Waters, context.Game, false, context.Catalog);
                    if (selection.WaterFormId is not { } id || materials.ContainsKey(id)) { continue; }
                    var appearance = WaterAppearance.FromWaterRecord(selection.Water);
                    materials.Add(id, new(appearance, ResolveNormals(appearance, textures)));
                }
                _renderer.SetFnvWaterMaterialCatalog(materials);
            }
        }
        if (AdmittedCells == 0) { return; }
        var selected = context.Select(eye);
        if (_bound && _boundWater == selected.WaterFormId) { return; }
        var current = WaterAppearance.FromWaterRecord(selected.Water);
        var normals = ResolveNormals(current, textures);
        BindLegacyFrames(current, textures, token);
        _renderer.SetOblivionDetailTexture(WaterProfile.ForGame(context.Game).UsesWatrDetailTexture &&
            selected.Water?.SurfaceTexture is { Length: > 0 } detail ? Resolve(detail, false, textures) : null);
        var defaults = context.Catalog.Get(context.World.FormId);
        _renderer.LoadData(context.Cells, defaults.Height, context.Index, current, normals);
        _renderer.SetFnvWater001WaterTypeContext(selected.WaterFormId, selected.WorldWater?.WaterFormId);
        _boundWater = selected.WaterFormId;
        _bound = true;
    }

    /// <summary>Rejects authored textures that reached a failed final state rather than capturing their placeholder descriptors.</summary>
    internal bool IsReady
    {
        get
        {
            var failed = _entries.Values.FirstOrDefault(entry => entry.IsReady && !entry.IsResident);
            if (failed is not null) { throw new InvalidDataException($"Required water texture could not be decoded/uploaded: {failed.CacheKey}."); }
            return Renderer.LastStats.WaterDraws == AdmittedCells &&
                _entries.Values.All(entry => entry.IsReady && entry.IsResident);
        }
    }

    /// <summary>Uses the production orthographic fallback at a fixed clock; no perspective refraction is claimed.</summary>
    internal int Render(WorldTerrainCaptureCamera camera) => Renderer.RenderAtTime(camera.ViewProjection,
        context.CreateCylinder(camera.Eye), default, 0f, isPerspectiveProjection: false);

    /// <summary>Detaches the completed draw evidence before renderer retirement.</summary>
    internal WorldWaterCaptureResult GetResult() => new(context.Index.WaterCells.Count, Renderer.LastStats.WaterDraws,
        _entries.Count, Renderer.LastStats.WaterPipeline, Renderer.LastStats.WaterTechnique,
        Renderer.LastStats.WaterTelemetryUnavailableReason);

    /// <summary>Resolves the authored normal array, falling back to the single noise texture when no array exists.</summary>
    /// <param name="appearance">Selected material, or null when the renderer uses its default appearance.</param>
    /// <param name="textures">Borrowed resolver that owns decoded textures and GPU residency.</param>
    /// <returns>One descriptor per authored normal, one noise descriptor, or null when neither is supplied.</returns>
    /// <remarks>Allocates one descriptor array proportional to the selected normal count. Descriptors may still be loading;
    /// <see cref="IsReady"/> checks residency before capture publication.</remarks>
    private uint?[]? ResolveNormals(WaterAppearance? appearance, TerrainTextureResolver12 textures) =>
        appearance?.NormalTextures is { Count: > 0 } normals
            ? normals.Select(path => (uint?)Resolve(path, true, textures)).ToArray()
            : appearance?.NoiseTexture is { Length: > 0 } noise ? [Resolve(noise, true, textures)] : null;

    /// <summary>Reuses this capture's texture entry for the same path and normal-map interpretation.</summary>
    /// <param name="path">Authored texture path passed unchanged to the existing resolver.</param>
    /// <param name="normal">Whether the descriptor must use normal-map decoding.</param>
    /// <param name="textures">Borrowed owner of the cached entry and its GPU resources.</param>
    /// <returns>The entry's stable descriptor index; availability alone does not establish residency.</returns>
    /// <remarks>The local dictionary lookup has expected constant cost. A miss delegates loading to the resolver;
    /// this capture retains the entry for readiness checks without taking over its disposal.</remarks>
    private uint Resolve(string path, bool normal, TerrainTextureResolver12 textures)
    {
        var key = (path, normal);
        if (!_entries.TryGetValue(key, out var entry))
        {
            entry = textures.ResolveTexture(path, normal);
            _entries.Add(key, entry);
        }
        return entry.BindlessIndex;
    }

    /// <summary>Matches the viewer's authored-frame preference and Oblivion FFT/Sobel fallback.</summary>
    private void BindLegacyFrames(WaterAppearance? appearance, TerrainTextureResolver12 textures, CancellationToken token)
    {
        var role = WaterProfile.ForGame(context.Game).LegacyFrames;
        if (role == LegacySurfaceFrameRole.None) { return; }
        var frames = new List<uint>(LegacyWaterAnimation.FrameCount);
        foreach (var path in LegacyWaterAnimation.ExistingFramePaths(textures.TextureExists))
        {
            token.ThrowIfCancellationRequested();
            frames.Add(Resolve(path, role != LegacySurfaceFrameRole.Diffuse, textures));
        }
        var source = frames.Count > 0 ? LegacySurfaceFrameSource.AuthoredDisk : LegacySurfaceFrameSource.None;
        if (frames.Count == 0 && context.Game == BethesdaGame.Oblivion && role == LegacySurfaceFrameRole.GlobalNormal)
        {
            token.ThrowIfCancellationRequested();
            var high = Environment.GetEnvironmentVariable(BethesdaMultitool.Core.EnvironmentVariables.Viewer.OblivionWaterHighResolution) != "0";
            var size = OblivionWaterSurfaceSynthesizer.GetTextureSize(high);
            var synthesized = OblivionWaterSurfaceSynthesizer.GenerateFrames(appearance?.Surface, high);
            var key = OblivionWaterSurfaceSynthesizer.GetSettingsKey(appearance?.Surface, high);
            for (var i = 0; i < synthesized.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                frames.Add(textures.GetOrCreateSyntheticBindlessIndex($"synthetic:oblivion-water-surface:rgba8-nomips:{key}:{i:D2}",
                    size, size, synthesized[i], generateMips: false));
            }
            source = LegacySurfaceFrameSource.OblivionFftSobel;
        }
        Renderer.SetLegacyAnimatedFrames(frames.Count > 0 ? frames.ToArray() : null, source);
    }

    /// <summary>The parent has already fenced submissions and keeps borrowed texture/graphics owners alive.</summary>
    public void Dispose() => _renderer?.Dispose();
}
#endif
