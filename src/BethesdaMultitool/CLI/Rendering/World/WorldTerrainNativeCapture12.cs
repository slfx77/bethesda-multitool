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
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Slfx77.Multitool.Core.Lifetime;
using Vortice.Mathematics;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Captures bounded plugin-era terrain through the live native renderer, without a window or desktop input.</summary>
/// <remarks>
/// The transferred semantic source, CPU builders, textures and graphics remain owned through retirement.
/// After capture admission, a failed retirement retains the whole graph on its creating thread.
/// Before admission, failed source cleanup remains rooted by its preallocated source lease for a creating-thread retry.
/// This presents terrain, optional placed geometry and explicit CELL water under fixed neutral lighting, unless --hour
/// selects the viewer's Fallout 3 / New Vegas / Fallout 4 atmosphere for one hour and one weather (WorldAtmosphereCaptureContext).
/// Water uses the viewer's orthographic export path; contextual weather and perspective refraction remain separate.
/// CaptureGrids (FO76-GROUND-CLI) draws instead one perspective frame of Fallout 76's ground grids through the live
/// frame's own entry points, in the same device, target, readback and retirement; no near terrain is drawn there.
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
    [SuppressMessage("Usage", "CA2213",
        Justification = "Ground grids retire at stage 0 after GPU fencing, before their borrowed texture resolver.")]
    private TerrainClipmapRenderer12? _clipmap;
    private RetiredResourceDisposal? _retirement;
    private bool _running;
    private bool _unfencedSubmission;
    private bool _gpuRetired;

    /// <summary>Takes source ownership before validation, native allocation or cancellation can fail.</summary>
    private WorldTerrainNativeCapture12(WorldTerrainCaptureSourceLease? sourceLifetime) => _sourceLifetime = sourceLifetime;

    /// <summary>Returns detached pixels only after exact selected coverage, texture residency and native retirement succeed.</summary>
    /// <param name="cells">Selected square plus its one-cell context halo; halo geometry is never admitted.</param>
    /// <param name="game">An existing 4096-unit Oblivion, Fallout 3, New Vegas, Skyrim, Fallout 4 or Fallout 76 renderer profile.</param>
    /// <param name="landTextures">The selected source view's LTEX records.</param>
    /// <param name="textureSets">The same view's TXST records.</param>
    /// <param name="texturePlan">Immutable ordered texture mounts retained by the native resolver.</param>
    /// <param name="imageSize">Square output size, 64–4096 pixels.</param>
    /// <param name="x">Requested west grid coordinate.</param>
    /// <param name="y">Requested south grid coordinate.</param>
    /// <param name="cellCount">Requested square side, 1–32 cells.</param>
    /// <param name="imageSpace">Optional display-grade selection; neutral remains the command default.</param>
    /// <param name="sourceLifetime">Preallocated source lease; ownership transfers at entry, including failed admission.</param>
    /// <param name="token">Command cancellation, observed throughout the bounded preparation and streaming loop.</param>
    /// <param name="references">Optional selected placed-object and actor sources; null preserves terrain-only capture.</param>
    /// <param name="water">Optional bounded CELL water; null preserves existing dry captures.</param>
    /// <param name="atmosphere">Optional --hour atmosphere; null keeps the neutral b3 constants byte for byte.</param>
    internal static WorldTerrainCaptureResult Capture(Dictionary<(int X, int Y), CellRecord> cells, BethesdaGame game,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures, IReadOnlyDictionary<uint, TextureSetRecord> textureSets,
        AssetSourcePlan texturePlan, int imageSize, int x, int y, int cellCount, WorldTerrainImageSpaceContext imageSpace,
        WorldTerrainCaptureSourceLease? sourceLifetime, CancellationToken token, WorldReferenceCaptureContext? references = null,
        WorldWaterCaptureContext? water = null, WorldAtmosphereCaptureContext? atmosphere = null)
    {
        var owner = new WorldTerrainNativeCapture12(sourceLifetime);
        WorldTerrainCaptureResult? result = null;
        Exception? failure = null;
        try
        {
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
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
        var gridSize = WorldTerrainCaptureGeometry.GridSizeForGame(game);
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
            if (cylinder.ContainsCell(key.X, key.Y) != inside)
            {
                throw new NotSupportedException("Terrain coordinates cannot preserve the requested cell boundary and vertex spacing in the native renderer.");
            }
            WorldTerrainCaptureGeometry.ValidateVertexSpacing(key.X, key.Y, gridSize);
            WorldTerrainCaptureGeometry.ValidateCellGrid(cell, game);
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
        var framing = new WorldCaptureBounds();
        var expectedQuadrants = 0;
        var requiredIds = new HashSet<uint>();
        foreach (var (cell, decoded) in visible)
        {
            token.ThrowIfCancellationRequested();
            var cx = cell.GridX!.Value;
            var cy = cell.GridY!.Value;
            WorldTerrainCaptureGeometry.IncludeBounds(cell, decoded, gridSize, ref minimum, ref maximum, token, framing);
            for (var quadrant = 0; quadrant < 4; quadrant++)
            {
                if (!LandQuadrants.IsHidden(decoded.HiddenQuadrants, quadrant)) { expectedQuadrants++; }
            }
            var set = TerrainCellCpuBuilder.BuildCellTextureSet((cx, cy), cell, sourceCells, gridSize,
                TerrainSurfaceTopology.ForGame(game));
            requiredIds.Add(0); // shader fallback and padded/default slots
            if (set is not null)
            {
                for (var binding = 0; binding < set.BindingCount; binding++)
                {
                    if (set.BindingCount == 4 && LandQuadrants.IsHidden(decoded.HiddenQuadrants, binding)) continue;
                    foreach (var id in set.TextureIds(binding)) requiredIds.Add(id);
                }
            }
        }
        foreach (var id in requiredIds)
        {
            if (id != 0 && LandscapeTexturePathResolver.ResolveDiffuse(id, landTextures, textureSets) is null)
            {
                throw new InvalidDataException($"Required terrain LTEX 0x{id:X8} has no selected diffuse texture chain; no default substitution was captured.");
            }
        }
        water?.IncludeBounds(ref minimum, ref maximum, framing);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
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
        return Record(camera, minimum, maximum, framing, cylinder, requiredIds, visible.Count, expectedQuadrants, imageSize, display,
            atmosphere, token);
    }

    /// <summary>Runs the existing terrain stream until every required texture and selected cell is ready, then fences readback.</summary>
    private WorldTerrainCaptureResult Record(WorldTerrainCaptureCamera camera, Vector3 minimum, Vector3 maximum,
        WorldCaptureBounds framing, VisibilityCylinder cylinder,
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
                if (_references?.PrepareFrame(graphics, ref minimum, ref maximum, framing, token) == true)
                {
                    camera = WorldTerrainCaptureCamera.Create(minimum, maximum, framing);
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

    /// <summary>
    ///     Draws ONE perspective frame of Fallout 76's ground grids (FO76-GROUND-CLI design D4) through the live
    ///     frame's own entry points and returns detached pixels once the existing settlement gate
    ///     (<see cref="StreamingQuiescence.IsQuiesced" /> over the grids' stats, with patches listed) has held for
    ///     three frames and the drawn level-0 width is the width asked for. Shares <see cref="Capture" />'s
    ///     gate, source ownership, two-minute deadline, retirement and readback; creates no near terrain, placed-object
    ///     pipeline or water.
    /// </summary>
    /// <param name="cells">The selected square (no halo).</param>
    /// <param name="game">Fallout 76; any other game is refused.</param>
    /// <param name="landTextures">The source's LTEX records.</param>
    /// <param name="textureSets">The source's TXST records.</param>
    /// <param name="texturePlan">Immutable ordered texture mounts retained by the native resolver.</param>
    /// <param name="imageSize">Square output size, 64 to 4,096 pixels.</param>
    /// <param name="x">Requested west grid coordinate.</param>
    /// <param name="y">Requested south grid coordinate.</param>
    /// <param name="cellCount">Requested square side, 1 to 32 cells.</param>
    /// <param name="imageSpace">Display-grade selection, resolved at the camera's target.</param>
    /// <param name="sourceLifetime">Preallocated source lease; ownership transfers at entry, including failed admission.</param>
    /// <param name="btdPath">The world's loose terrain file (TerrainClipmapCaptureSources).</param>
    /// <param name="lodSettings">The world's <c>.lod</c> grid.</param>
    /// <param name="level0Width">The level-0 width asked for (GroundDetail.Level0Width of the resolved values).</param>
    /// <param name="renderDistanceUnits">The draw distance R the far plane takes, world units.</param>
    /// <param name="token">Command cancellation, observed throughout preparation and the frame loop.</param>
    /// <returns>The pixels with the grids' figures (<see cref="WorldTerrainCaptureResult.Grids" />).</returns>
    [SuppressMessage("Reliability", "CA2000",
        Justification = "The finally block calls Dispose; the source lease retains failed source cleanup and _retained preserves the admitted native graph.")]
    internal static WorldTerrainCaptureResult CaptureGrids(Dictionary<(int X, int Y), CellRecord> cells,
        BethesdaGame game, IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures,
        IReadOnlyDictionary<uint, TextureSetRecord> textureSets, AssetSourcePlan texturePlan, int imageSize, int x,
        int y, int cellCount, WorldTerrainImageSpaceContext imageSpace, WorldTerrainCaptureSourceLease? sourceLifetime,
        string btdPath, ObjectLodSettings lodSettings, int level0Width, float renderDistanceUnits,
        CancellationToken token)
    {
        var owner = new WorldTerrainNativeCapture12(sourceLifetime);
        WorldTerrainCaptureResult? result = null;
        Exception? failure = null;
        try
        {
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
            lock (CaptureGate)
            {
                token.ThrowIfCancellationRequested();
                if (_retained is { } previous)
                {
                    previous.VerifyAccess();
                    if (previous._running)
                    {
                        throw new InvalidOperationException(CliText.Get("Cli_WorldTerrain_GridsActive"));
                    }

                    previous.Dispose();
                }

                _retained = owner;
                owner._running = true;
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(2));
            result = owner.CaptureGridsCore(cells, game, landTextures, textureSets, texturePlan, imageSize, x, y,
                cellCount, imageSpace, btdPath, lodSettings, level0Width, renderDistanceUnits, deadline.Token);
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            try
            {
                owner.Dispose();
            }
            catch (Exception exception)
            {
                failure = failure is null
                    ? exception
                    : new AggregateException(CliText.Get("Cli_WorldTerrain_GridsRetirementPending"), failure,
                        exception);
            }
            finally
            {
                lock (CaptureGate)
                {
                    owner._running = false;
                }
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        return result ?? throw new InvalidOperationException(CliText.Get("Cli_WorldTerrain_GridsNoPixels"));
    }

    /// <summary>
    ///     Admits the square and finds its highest visible ground (the camera's height) before any native allocation,
    ///     then creates the graphics, the texture resolver (as <see cref="CaptureCore" /> does), the grids' renderer at
    ///     the width asked for and the target, and loads the world into the grids.
    /// </summary>
    private WorldTerrainCaptureResult CaptureGridsCore(Dictionary<(int X, int Y), CellRecord> cells,
        BethesdaGame game, IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures,
        IReadOnlyDictionary<uint, TextureSetRecord> textureSets, AssetSourcePlan texturePlan, int imageSize, int x,
        int y, int cellCount, WorldTerrainImageSpaceContext imageSpace, string btdPath,
        ObjectLodSettings lodSettings, int level0Width, float renderDistanceUnits, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(landTextures);
        ArgumentNullException.ThrowIfNull(textureSets);
        ArgumentNullException.ThrowIfNull(texturePlan);
        ArgumentNullException.ThrowIfNull(imageSpace);
        ArgumentException.ThrowIfNullOrEmpty(btdPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(imageSize, 64);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(imageSize, 4096);
        ArgumentOutOfRangeException.ThrowIfLessThan(cellCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cellCount, 32);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(renderDistanceUnits);
        if (!float.IsFinite(renderDistanceUnits))
        {
            throw new ArgumentOutOfRangeException(nameof(renderDistanceUnits));
        }

        _ = TerrainClipmapMemoryPlan.CellsFromLevel0Width(level0Width);
        if (game != BethesdaGame.Fallout76)
        {
            throw new NotSupportedException(CliText.Format("Cli_WorldTerrain_GridsGame", game));
        }

        token.ThrowIfCancellationRequested();
        var gridSize = WorldTerrainCaptureGeometry.GridSizeForGame(game);
        var sourceCells = new Dictionary<(int X, int Y), CellRecord>(cells);
        var selected = new List<CellRecord>();
        foreach (var (key, cell) in sourceCells)
        {
            token.ThrowIfCancellationRequested();
            if (cell is null || cell.IsInterior || cell.GridX != key.X || cell.GridY != key.Y ||
                key.X < x || key.Y < y || (long)key.X >= (long)x + cellCount || (long)key.Y >= (long)y + cellCount)
            {
                throw new InvalidDataException(CliText.Get("Cli_WorldTerrain_GridsSquare"));
            }

            WorldTerrainCaptureGeometry.ValidateCellGrid(cell, game);
            selected.Add(cell);
        }

        // The camera's height: the largest visible native height of the square (design D3), the same extrema the
        // orthographic capture's bounds take (IncludeBounds: every visible 129-grid vertex, strict BTD reads).
        var visible = HeightmapRenderer.GetTerrainCells(selected, cancellationToken: token);
        if (visible.Count == 0)
        {
            throw new InvalidOperationException(CliText.Get("Cli_WorldTerrain_GridsNoGround"));
        }

        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        foreach (var (cell, decoded) in visible)
        {
            WorldTerrainCaptureGeometry.IncludeBounds(cell, decoded, gridSize, ref minimum, ref maximum, token);
        }

        var camera = TerrainClipmapCaptureCamera.Create(x, y, cellCount, maximum.Z);
        var target = new Vector3(TerrainClipmapCaptureCamera.Target(x, y, cellCount), maximum.Z);
        var display = imageSpace.Resolve(sourceCells, target);
        token.ThrowIfCancellationRequested();
        if (Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") == "0")
        {
            throw new NotSupportedException(CliText.Get("Cli_WorldTerrain_GridsHdrOff"));
        }

        _graphics = BethesdaSceneViewerGraphicsContext12.CreateIndependent();
        _textures = new TerrainTextureResolver12(_graphics.Gpu, _graphics.Recorder, _graphics.DescriptorHeap,
            _graphics.DeletionQueue, landTextures, textureSets, [], game, texturePlan);
        _clipmap = new TerrainClipmapRenderer12(_graphics.Gpu, _graphics.Recorder, _graphics.RingBuffer,
            _graphics.RootSignature, _graphics.DescriptorHeap, _graphics.DeletionQueue, _textures, level0Width);
        _clipmap.SetDebugModes(true, true);
        _clipmap.LoadWorld(btdPath, lodSettings);
        if (!_clipmap.IsLoaded)
        {
            // The renderer logs its reason (a Starfield-style or unreadable file, an unusable .lod grid, too many
            // texture slots, a failed bootstrap) and exposes no text: the log holds it. Never the near ground instead.
            throw new InvalidOperationException(CliText.Format("Cli_WorldTerrain_GridsNotLoaded", btdPath));
        }

        _target = GpuOffscreenSceneTarget12.CreateRetained(_graphics.Gpu, imageSize, imageSize,
            created => _target = created);
        _target.TonemapSettings = display.Settings;
        return RecordGrids(camera, target, level0Width, renderDistanceUnits, imageSize, cellCount, display, token);
    }

    /// <summary>
    ///     Records the grids' frames in the live frame's order (WorldView3DControl.Frame.cs): Update at the eye, the
    ///     far plane from the reach, the live pass's cut, the draw; reads back once the gate has held for three frames,
    ///     then refuses a picture of another level-0 width.
    /// </summary>
    private WorldTerrainCaptureResult RecordGrids(CameraState camera, Vector3 target, int level0Width,
        float renderDistanceUnits, int imageSize, int cellCount, WorldTerrainImageSpace display,
        CancellationToken token)
    {
        var graphics = _graphics!;
        var textures = _textures!;
        var clipmap = _clipmap!;
        var gpuTarget = _target!;
        var eye = camera.Position;
        var eyeXY = new Vector2(eye.X, eye.Y);
        var started = Stopwatch.GetTimestamp();
        var frames = 0;
        var readyFrames = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(90))
            {
                // Every term of the gate as the last frame left it, so a timeout says what it waited for.
                var last = clipmap.LastStats;
                throw new TimeoutException(CliText.Format("Cli_WorldTerrain_GridsTimeout",
                    last.TerrainClipmapLevelsPending, level0Width, last.NewUploads, last.TerrainDemandIncomplete,
                    last.TextureActiveResolves, last.TexturePendingResolves, last.TexturePendingUploads,
                    last.TerrainDrawsTruncated, last.TerrainDraws, frames));
            }

            // As the orthographic loop: no earlier frame may still reference what this one rewrites.
            graphics.WaitForGpuIdle();
            bool captured;
            using (var recording = graphics.BeginFrame())
            {
                var commands = graphics.Recorder.CommandList;
                gpuTarget.Bind(commands, new Color4(0.04f, 0.045f, 0.055f, 1f));
                BethesdaViewerFrameConstants12.Bind(commands, graphics.Recorder.FrameIndex, graphics.RingBuffer);
                // The live frame's order: refill and choose the set, then the far plane takes the reach, then the
                // live pass's own cut, then the draw (absolute world frame: render origin zero).
                clipmap.Update(eyeXY);
                camera.FarPlane = TerrainClipmapViewPolicy.PerspectiveFarPlane(renderDistanceUnits, eye.Z, CellSize,
                    clipmap.Reach);
                clipmap.PrepareLivePass(camera, TerrainClipmapCaptureCamera.Aspect, camera.FarPlane);
                var viewProjection = TerrainClipmapCaptureCamera.ViewProjection(camera);
                clipmap.Render(viewProjection, Vector3.Zero);
                frames++;
                token.ThrowIfCancellationRequested();
                // The existing settlement gate over this frame's grids stats (after Update, PrepareLivePass and
                // Render): no band copied, no level of the width asked for pending at the eye, the demand complete,
                // no texture resolve or upload pending, no patch truncated; and the live pass listed patches.
                // Three consecutive ready frames, as the placed-object capture waits.
                captured = StreamingQuiescence.IsQuiesced(null, null, strict: true,
                    terrainClipmap: clipmap.LastStats) && clipmap.LastStats.TerrainDraws > 0;
                readyFrames = captured ? readyFrames + 1 : 0;
                captured &= readyFrames >= 3;
                if (captured)
                {
                    if (textures.AssetReceiptsTruncated)
                    {
                        throw new InvalidOperationException(CliText.Get("Cli_WorldTerrain_GridsEvidenceTruncated"));
                    }

                    gpuTarget.RecordReadback(graphics.Recorder);
                }
                else
                {
                    gpuTarget.FinishFrameWithoutReadback(commands);
                }

                var submission = recording.Submit();
                if (!submission.Succeeded)
                {
                    _unfencedSubmission = submission.CommandListMayHaveReachedQueue;
                    if (_unfencedSubmission)
                    {
                        graphics.TerminalizeDeviceAfterUnfencedSubmission();
                    }

                    submission.ThrowIfFailed();
                }
            }

            if (captured)
            {
                graphics.WaitForGpuIdle();
                token.ThrowIfCancellationRequested();
                var pixels = gpuTarget.ReadbackToBytes();
                // Never the fallback's picture as the width asked for (design D5).
                if (clipmap.Level0Width != level0Width)
                {
                    throw new InvalidOperationException(CliText.Format("Cli_WorldTerrain_GridsWidth",
                        clipmap.Level0Width, level0Width));
                }

                for (var offset = 0; offset < pixels.Length; offset += 4)
                {
                    (pixels[offset], pixels[offset + 2]) = (pixels[offset + 2], pixels[offset]);
                }

                var extent = cellCount * CellSize;
                var image = new SpriteResult
                {
                    Pixels = pixels,
                    Width = imageSize,
                    Height = imageSize,
                    BoundsWidth = extent,
                    BoundsHeight = extent,
                    HasTexture = true
                };
                var grids = new WorldTerrainGridsCaptureResult(clipmap.Level0Width, clipmap.DrawnLevelCount,
                    clipmap.LastLiveCut, clipmap.LastFarPlane, clipmap.Reach, eye, target, frames);
                return new WorldTerrainCaptureResult(image, 0, 0, 0, textures.AssetReadReceipts.ToArray(),
                    graphics.IsSoftwareAdapter, display)
                {
                    Grids = grids
                };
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
            _retirement.Add(_clipmap, "native terrain grids renderer");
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
