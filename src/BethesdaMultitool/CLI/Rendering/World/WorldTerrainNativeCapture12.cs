// SPDX-License-Identifier: 0BSD
#if WINDOWS_GUI
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.ExceptionServices;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Lifetime;
using Vortice.Mathematics;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Captures bounded plugin-era terrain through the live native renderer, without a window or desktop input.</summary>
/// <remarks>
/// The transferred semantic source, CPU builders, textures and graphics remain owned through retirement.
/// A failed retirement retains the whole graph on its creating thread, as the native NPC capture does.
/// This presents terrain, optional placed geometry and explicit CELL water under fixed neutral lighting, unless --hour
/// selects the viewer's Fallout 3 / New Vegas / Fallout 4 atmosphere for one hour and one weather (WorldAtmosphereCaptureContext).
/// Water uses the viewer's orthographic export path; contextual weather and perspective refraction remain separate.
/// </remarks>
internal sealed class WorldTerrainNativeCapture12 : IDisposable
{
    private const float CellSize = 4096f;
    private static readonly object CaptureGate = new();
    private static WorldTerrainNativeCapture12? _retained;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    [SuppressMessage("Usage", "CA2213", Justification = "Transferred source is released by RetiredResourceDisposal stage 3 only after native children and graphics retire.")]
    private readonly IDisposable? _sourceLifetime;
    [SuppressMessage("Usage", "CA2213", Justification = "Graphics are released by RetiredResourceDisposal stage 2 after renderer, target and texture retirement.")]
    private BethesdaSceneViewerGraphicsContext12? _graphics;
    [SuppressMessage("Usage", "CA2213", Justification = "Renderer is retained by staged disposal; failed GPU retirement keeps its CPU/source prerequisites alive.")]
    private TerrainRenderer12? _terrain;
    [SuppressMessage("Usage", "CA2213", Justification = "Texture resolver is released by RetiredResourceDisposal stage 1, after terrain and before graphics/source.")]
    private TerrainTextureResolver12? _textures;
    [SuppressMessage("Usage", "CA2213", Justification = "Target is retained before allocation and released by staged disposal after proven GPU retirement.")]
    private GpuOffscreenSceneTarget12? _target;
    [SuppressMessage("Usage", "CA2213", Justification = "Placed-object pipeline is retained before allocation and released after proven GPU retirement.")]
    private WorldReferenceNativeCapture12? _references;
    [SuppressMessage("Usage", "CA2213", Justification = "Water retires after GPU fencing and before its borrowed texture resolver.")]
    private WorldWaterNativeCapture12? _water;
    private RetiredResourceDisposal? _retirement;
    private bool _running;
    private bool _unfencedSubmission;
    private bool _gpuRetired;

    /// <summary>Takes source ownership before validation, native allocation or cancellation can fail.</summary>
    private WorldTerrainNativeCapture12(IDisposable? sourceLifetime) => _sourceLifetime = sourceLifetime;

    /// <summary>Returns detached pixels only after exact selected coverage, texture residency and native retirement succeed.</summary>
    /// <param name="cells">Selected square plus its one-cell context halo; halo geometry is never admitted.</param>
    /// <param name="game">An existing 4096-unit Oblivion, Fallout 3, New Vegas, Skyrim or Fallout 4 renderer profile.</param>
    /// <param name="landTextures">The selected source view's LTEX records.</param>
    /// <param name="textureSets">The same view's TXST records.</param>
    /// <param name="texturePlan">Immutable ordered texture mounts retained by the native resolver.</param>
    /// <param name="imageSize">Square output size, 64–4096 pixels.</param>
    /// <param name="x">Requested west grid coordinate.</param>
    /// <param name="y">Requested south grid coordinate.</param>
    /// <param name="cellCount">Requested square side, 1–32 cells.</param>
    /// <param name="imageSpace">Optional display-grade selection; neutral remains the command default.</param>
    /// <param name="sourceLifetime">Ownership transfers at entry, including failed admission; the caller must not dispose it afterward.</param>
    /// <param name="token">Command cancellation, observed throughout the bounded preparation and streaming loop.</param>
    /// <param name="references">Optional selected placed-object and actor sources; null preserves terrain-only capture.</param>
    /// <param name="water">Optional bounded CELL water; null preserves existing dry captures.</param>
    /// <param name="atmosphere">Optional --hour atmosphere; null keeps the neutral b3 constants byte for byte.</param>
    internal static WorldTerrainCaptureResult Capture(Dictionary<(int X, int Y), CellRecord> cells, BethesdaGame game,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures, IReadOnlyDictionary<uint, TextureSetRecord> textureSets,
        AssetSourcePlan texturePlan, int imageSize, int x, int y, int cellCount, WorldTerrainImageSpaceContext imageSpace,
        IDisposable? sourceLifetime, CancellationToken token, WorldReferenceCaptureContext? references = null,
        WorldWaterCaptureContext? water = null, WorldAtmosphereCaptureContext? atmosphere = null)
    {
        var owner = new WorldTerrainNativeCapture12(sourceLifetime);
        WorldTerrainCaptureResult? result = null;
        Exception? failure = null;
        try
        {
            lock (CaptureGate)
            {
                token.ThrowIfCancellationRequested();
                if (_retained is { } previous)
                {
                    previous.VerifyAccess();
                    if (previous._running) { throw new InvalidOperationException("A native terrain capture is already active."); }
                    previous.Dispose();
                }
                _retained = owner;
                owner._running = true;
            }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(2));
            result = owner.CaptureCore(cells, game, landTextures, textureSets, texturePlan, imageSize, x, y, cellCount,
                imageSpace, deadline.Token, references, water, atmosphere);
        }
        catch (Exception exception) { failure = exception; }
        finally
        {
            try { owner.Dispose(); }
            catch (Exception exception)
            {
                failure = failure is null ? exception : new AggregateException(
                    "Native terrain capture failed and resource retirement remains pending.", failure, exception);
            }
            finally { lock (CaptureGate) { owner._running = false; } }
        }
        if (failure is not null) { ExceptionDispatchInfo.Capture(failure).Throw(); }
        return result ?? throw new InvalidOperationException("Native terrain capture completed without pixels.");
    }

    /// <summary>Prepares bounded coverage before allocating native resources, then records the existing terrain pass.</summary>
    private WorldTerrainCaptureResult CaptureCore(Dictionary<(int X, int Y), CellRecord> cells, BethesdaGame game,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures, IReadOnlyDictionary<uint, TextureSetRecord> textureSets,
        AssetSourcePlan texturePlan, int imageSize, int x, int y, int cellCount, WorldTerrainImageSpaceContext imageSpace,
        CancellationToken token, WorldReferenceCaptureContext? references, WorldWaterCaptureContext? water,
        WorldAtmosphereCaptureContext? atmosphere)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(landTextures);
        ArgumentNullException.ThrowIfNull(textureSets);
        ArgumentNullException.ThrowIfNull(texturePlan);
        ArgumentNullException.ThrowIfNull(imageSpace);
        ArgumentOutOfRangeException.ThrowIfLessThan(imageSize, 64);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(imageSize, 4096);
        if (game is not (BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Fallout4))
        {
            throw new NotSupportedException("Native terrain capture currently supports the 4096-unit Oblivion, Fallout 3, New Vegas, Skyrim and Fallout 4 profiles.");
        }
        if (game == BethesdaGame.Fallout4 && references is not null)
        {
            throw new NotSupportedException("Fallout 4 placed-reference capture is not qualified; use render world-terrain for terrain-only capture.");
        }
        if (cellCount is < 1 or > 32 || (long)x - 2 < int.MinValue || (long)y - 2 < int.MinValue ||
            (long)x + cellCount + 1 > int.MaxValue || (long)y + cellCount + 1 > int.MaxValue ||
            cells.Count > (cellCount + 2) * (cellCount + 2))
        {
            throw new ArgumentOutOfRangeException(nameof(cellCount), "Capture requires 1–32 cells per side and a safe one-cell context halo.");
        }
        token.ThrowIfCancellationRequested();
        var sourceCells = new Dictionary<(int X, int Y), CellRecord>(cells);
        var cylinder = new VisibilityCylinder(new Vector3((x + cellCount * 0.5f) * CellSize,
            (y + cellCount * 0.5f) * CellSize, 0), cellCount * CellSize * 0.5f);
        var selected = new List<CellRecord>();
        foreach (var (key, cell) in sourceCells)
        {
            token.ThrowIfCancellationRequested();
            if (cell is null || cell.IsInterior || cell.GridX != key.X || cell.GridY != key.Y ||
                (long)key.X < (long)x - 1 || (long)key.Y < (long)y - 1 ||
                (long)key.X > (long)x + cellCount || (long)key.Y > (long)y + cellCount)
            {
                throw new InvalidDataException("Terrain source cells do not match the requested square and context halo.");
            }
            var inside = key.X >= x && key.Y >= y && (long)key.X < (long)x + cellCount && (long)key.Y < (long)y + cellCount;
            if (cylinder.ContainsCell(key.X, key.Y) != inside ||
                (float)((double)key.X * CellSize + 128) - key.X * CellSize != 128 ||
                (float)((double)key.Y * CellSize + 128) - key.Y * CellSize != 128)
            {
                throw new NotSupportedException("Terrain coordinates cannot preserve the requested cell boundary and vertex spacing in the native renderer.");
            }
            if (TerrainMeshBuilder.ResolveGridSize(cell) != 33)
            {
                throw new NotSupportedException("This native capture requires uniform 33-by-33 terrain grids.");
            }
            if (inside) { selected.Add(cell); }
        }
        var visible = HeightmapRenderer.GetTerrainCells(selected, cancellationToken: token);
        if (visible.Count == 0 && water?.Index.WaterCells.Count is not > 0)
        {
            throw new InvalidOperationException(water is null ? "The selected region has no visible terrain." :
                "The selected region has no visible terrain or requested CELL water.");
        }
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        var expectedQuadrants = 0;
        var requiredIds = new HashSet<uint>();
        foreach (var (cell, decoded) in visible)
        {
            token.ThrowIfCancellationRequested();
            var cx = cell.GridX!.Value;
            var cy = cell.GridY!.Value;
            for (var row = 0; row < 33; row++)
            {
                for (var column = 0; column < 33; column++)
                {
                    if (LandQuadrants.IsVertexHidden(decoded.HiddenQuadrants, column, row, 33)) { continue; }
                    var height = decoded.HeightAt(column, row);
                    if (!float.IsFinite(height)) { throw new InvalidDataException("Selected terrain contains a non-finite visible height."); }
                    var point = new Vector3(cx * CellSize + column * 128f, cy * CellSize + row * 128f, height);
                    minimum = Vector3.Min(minimum, point);
                    maximum = Vector3.Max(maximum, point);
                }
            }
            for (var quadrant = 0; quadrant < 4; quadrant++)
            {
                if (!LandQuadrants.IsHidden(decoded.HiddenQuadrants, quadrant)) { expectedQuadrants++; }
            }
            var set = TerrainCellCpuBuilder.BuildCellTextureSet((cx, cy), cell, sourceCells, 33);
            for (var slot = 0; slot < CellTerrainTextureSet.MaxSlots; slot++)
            {
                requiredIds.Add(set is not null && slot < set.ActiveSlotCount ? set.SlotFormIds[slot] : 0);
            }
        }
        foreach (var id in requiredIds)
        {
            if (id != 0 && LandscapeTexturePathResolver.ResolveDiffuse(id, landTextures, textureSets) is null)
            {
                throw new InvalidDataException($"Required terrain LTEX 0x{id:X8} has no selected diffuse texture chain; no default substitution was captured.");
            }
        }
        water?.IncludeBounds(ref minimum, ref maximum);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum);
        var display = imageSpace.Resolve(sourceCells, camera.Center);
        token.ThrowIfCancellationRequested();
        if (Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") == "0")
        {
            throw new NotSupportedException("Native terrain capture requires the existing HDR target and display pass; FALLOUT_VIEWER_HDR=0 disables that path.");
        }
        _graphics = BethesdaSceneViewerGraphicsContext12.CreateIndependent();
        _textures = new TerrainTextureResolver12(_graphics.Gpu, _graphics.Recorder, _graphics.DescriptorHeap,
            _graphics.DeletionQueue, landTextures, textureSets, [], game, texturePlan);
        _terrain = new TerrainRenderer12(_graphics.Gpu, _graphics.Recorder, _graphics.RingBuffer,
            _graphics.RootSignature, _graphics.DescriptorHeap, _graphics.DeletionQueue, _textures) { StreamingThrottled = false };
        _terrain.SetDebugModes(true, true);
        // The live view's topology for this game: the cache-less load alone draws the fixed diagonal.
        _terrain.LoadData(sourceCells, TerrainSurfaceTopology.ForGame(game));
        if (references is not null)
        {
            _references = new WorldReferenceNativeCapture12();
            _references.Initialize(_graphics, references, atmosphereLit: atmosphere is not null);
        }
        if (water is not null) { _water = new WorldWaterNativeCapture12(water); }
        _target = GpuOffscreenSceneTarget12.CreateRetained(_graphics.Gpu, imageSize, imageSize, target => _target = target);
        _target.TonemapSettings = display.Settings;
        return Record(camera, minimum, maximum, cylinder, requiredIds, visible.Count, expectedQuadrants, imageSize, display,
            atmosphere, token);
    }

    /// <summary>Runs the existing terrain stream until every required texture and selected cell is ready, then fences readback.</summary>
    private WorldTerrainCaptureResult Record(WorldTerrainCaptureCamera camera, Vector3 minimum, Vector3 maximum, VisibilityCylinder cylinder,
        HashSet<uint> requiredIds, int expectedCells, int expectedQuadrants, int imageSize, WorldTerrainImageSpace display,
        WorldAtmosphereCaptureContext? atmosphere, CancellationToken token)
    {
        var graphics = _graphics!;
        var textures = _textures!;
        var terrain = _terrain!;
        var target = _target!;
        var entries = new HashSet<GpuTextureCache12.Entry>();
        var started = Stopwatch.GetTimestamp();
        var readyFrames = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(90))
            {
                throw new TimeoutException($"Native terrain did not settle: {terrain.LastStats.TerrainDraws}/{expectedCells} cells and {entries.Count(entry => entry.IsResident)}/{entries.Count} textures.");
            }
            // Promotion rewrites persistent descriptors. No previous terrain frame may still reference them.
            graphics.WaitForGpuIdle();
            bool captured;
            using (var recording = graphics.BeginFrame())
            {
                var commands = graphics.Recorder.CommandList;
                target.Bind(commands, new Color4(0.04f, 0.045f, 0.055f, 1f));
                // Packed per frame: the placed-object pass may refit the camera, whose eye is the shading camera.
                BethesdaViewerFrameConstants12.Bind(commands, graphics.Recorder.FrameIndex, graphics.RingBuffer,
                    atmosphere?.Pack(display, camera.Eye));
                if (_references?.PrepareFrame(graphics, ref minimum, ref maximum, token) == true)
                {
                    camera = WorldTerrainCaptureCamera.Create(minimum, maximum);
                    readyFrames = 0;
                }
                _water?.Prepare(graphics, textures, camera.Eye, token);
                if (entries.Count == 0)
                {
                    foreach (var id in requiredIds)
                    {
                        entries.Add(id == 0 ? textures.EngineDefault : textures.Resolve(id));
                        var normal = id == 0 ? textures.EngineDefaultNormal : textures.ResolveLandscapeNormal(id);
                        if (normal is not null) { entries.Add(normal); }
                    }
                    if (entries.Any(entry => entry.CacheKey is null))
                    {
                        throw new InvalidDataException("A required terrain texture resolved to an unstated solid fallback.");
                    }
                }
                terrain.Render(camera.ViewProjection, cylinder);
                _references?.Render(camera, cylinder, deferBlended: _water is not null);
                if (_water is not null)
                {
                    // As in the viewer's orthographic export: normal DSV testing, no perspective depth SRV.
                    // The bounded water index prevents the renderer's gathering margin from adding halo cells.
                    _references?.RenderBelowWater(_water.Renderer, camera.Eye.Z);
                    var drawn = _water.Render(camera);
                    if (drawn > _water.AdmittedCells)
                    {
                        throw new InvalidOperationException("Native water drew outside the admitted CELL surfaces.");
                    }
                    _references?.RenderAboveWater(_water.Renderer, camera.Eye.Z);
                }
                token.ThrowIfCancellationRequested();
                var failed = entries.FirstOrDefault(entry => entry.IsReady && !entry.IsResident);
                if (failed is not null)
                {
                    throw new InvalidDataException($"Required native terrain texture could not be decoded/uploaded: {failed.CacheKey}.");
                }
                if (terrain.LastStats.TerrainDraws > expectedCells || terrain.LastStats.TerrainQuadrantDraws > expectedCells)
                {
                    throw new InvalidOperationException("Native terrain drew geometry outside the admitted selected coverage.");
                }
                // TerrainQuadrantDraws is historically named: the current renderer increments it once per drawn cell.
                captured = terrain.LastStats.TerrainDraws == expectedCells && terrain.LastStats.TerrainQuadrantDraws == expectedCells &&
                    terrain.LastStats.TerrainDrawsTruncated == 0 && terrain.LastStats.TerrainFrustumRejected == 0 &&
                    entries.All(entry => entry.IsReady && entry.IsResident) &&
                    textures.PendingTextureResolves == 0 && textures.PendingTextureUploads == 0 &&
                    (_references is null || _references.IsReady) && (_water is null || _water.IsReady);
                readyFrames = captured ? readyFrames + 1 : 0;
                captured &= _references is null || readyFrames >= 3;
                if (captured)
                {
                    if (textures.AssetReceiptsTruncated) { throw new InvalidOperationException("Native terrain texture source evidence was truncated."); }
                    target.RecordReadback(graphics.Recorder);
                }
                else { target.FinishFrameWithoutReadback(commands); }
                var submission = recording.Submit();
                if (!submission.Succeeded)
                {
                    _unfencedSubmission = submission.CommandListMayHaveReachedQueue;
                    if (_unfencedSubmission) { graphics.TerminalizeDeviceAfterUnfencedSubmission(); }
                    submission.ThrowIfFailed();
                }
            }
            if (captured)
            {
                graphics.WaitForGpuIdle();
                token.ThrowIfCancellationRequested();
                var pixels = target.ReadbackToBytes();
                for (var offset = 0; offset < pixels.Length; offset += 4)
                {
                    (pixels[offset], pixels[offset + 2]) = (pixels[offset + 2], pixels[offset]);
                }
                return new(new SpriteResult
                {
                    Pixels = pixels, Width = imageSize, Height = imageSize, BoundsWidth = camera.Size.X,
                    BoundsHeight = camera.Size.Y, HasTexture = true
                }, expectedCells, expectedQuadrants, entries.Count, textures.AssetReadReceipts.ToArray(), graphics.IsSoftwareAdapter, display)
                { References = _references?.GetResult(), Water = _water?.GetResult() };
            }
            token.WaitHandle.WaitOne(10);
        }
    }

    /// <summary>Rejects a thread change before touching native state or retrying retirement.</summary>
    private void VerifyAccess()
    {
        if (_threadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException("Native terrain capture must stay on its creating thread.");
        }
    }

    /// <summary>Retires native submissions, drains CPU/texture work, then releases graphics and the transferred source.</summary>
    public void Dispose()
    {
        VerifyAccess();
        if (!_gpuRetired && _graphics is { } graphics)
        {
            if (!graphics.IsDeviceTerminal)
            {
                if (_unfencedSubmission) { graphics.TerminalizeDeviceAfterUnfencedSubmission(); }
                else { graphics.WaitForGpuIdle(); }
            }
            _gpuRetired = true;
        }
        if (_retirement is null)
        {
            _retirement = new RetiredResourceDisposal();
            _retirement.Add(_terrain, "native terrain renderer and CPU builders");
            _retirement.Add(_references, "native placed-object pipeline");
            _retirement.Add(_water, "native CELL-water renderer");
            _retirement.Add(_target, "native terrain offscreen target");
            _retirement.Add(_textures, "native terrain texture sources", 1);
            _retirement.Add(_graphics, "native terrain graphics", 2);
            _retirement.Add(_sourceLifetime, "terrain semantic source", 3);
        }
        _retirement.Dispose();
        lock (CaptureGate)
        {
            if (ReferenceEquals(_retained, this)) { _retained = null; }
        }
    }
}
#endif
