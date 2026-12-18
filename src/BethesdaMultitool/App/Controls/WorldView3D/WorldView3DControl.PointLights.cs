using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;
using Vortice.Direct3D12;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    private float _placedLightDistanceCells = 16f;
    private int _placedLightLimit;

    private static readonly bool PlacedLightsEnvEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.PlacedLights) != "0";

    // Default-on exact tiled-forward A/B gate. Zero binds a one-tile all-active mask, preserving
    // the prior shader workload and image while keeping the root/buffer ABI identical.
    private static readonly bool PlacedLightTilesEnabled =
        EnvironmentVariables.Get(EnvironmentVariables.Viewer.PlacedLightTiles) != "0";

    private readonly List<PlacedLight> _cellPlacedLightScratch = new(64);

    private readonly List<PlacedLight> _framePlacedLights = new(64);
    private readonly List<WorldSpatialCell> _placedLightCellScratch = [];
    private readonly List<PlacedLight> _placedLightTileCachedLights = new(64);

    private PlacedLightTileFrameTelemetry _lastPlacedLightTileTelemetry;
    private ulong _lastPointLightTilesGpuAddress;
    private int _placedLightTileCachedEmptyTiles;
    private int _placedLightTileCachedMaskCount;
    private ulong[] _placedLightTileCachedMasks = new ulong[1];
    private int _placedLightTileCachedMaxLights;
    private Vector3 _placedLightTileCachedRenderOrigin;
    private PlacedLightTileCullResult _placedLightTileCachedResult;
    private long _placedLightTileCachedTotalLights;
    private int _placedLightTileCachedViewportHeight;
    private int _placedLightTileCachedViewportWidth;
    private Matrix4x4 _placedLightTileCachedViewProjection;
    private bool _placedLightTileCacheValid;
    private ulong[] _placedLightTileMaskScratch = new ulong[1];

    /// <summary>
    ///     Selects visible-cell emitters, uploads one global structured buffer, and binds root SRV
    ///     t9 before terrain/references draw. A 64-byte dummy is always bound for the zero-light case
    ///     so every PSO sees an initialized root descriptor.
    ///     <para>
    ///         Exteriors used to additionally require <c>FALLOUT_VIEWER_EXTERIOR_LIGHTS=1</c>, which
    ///         nothing sets — so every exterior uploaded zero lights no matter what the UI toggle said,
    ///         in every game (the gate was game-agnostic, so it silently suppressed Oblivion, FO3,
    ///         Skyrim and FO4 exteriors too). The toggle now governs both cell kinds; what the env gate
    ///         was really protecting against — an unbounded upload in dense worldspaces — is handled
    ///         by the independent draw distance and optional user budget.
    ///     </para>
    /// </summary>
    private unsafe int BindPlacedLights(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        VisibilityCylinder? visibility,
        Vector3 renderOrigin,
        bool lightingEnabled,
        Matrix4x4? lightViewProjection = null,
        int lightViewportWidth = 0,
        int lightViewportHeight = 0)
    {
        _framePlacedLights.Clear();
        TakeSavedPlacedLighting();

        if (PlacedLightsEnvEnabled && _placedLightsEnabled && lightingEnabled && _data is not null)
        {
            var center = visibility?.Position ?? _camera.Position;
            if (ProjectionActive) center.Z = _projectionFocus.Z;
            var distance = _placedLightDistanceCells * _cellSize;
            if (_selectedInterior is { } interior)
            {
                AppendCellLights(interior, center, distance);
            }
            else if (_spatialIndex is not null)
            {
                _spatialIndex.QueryCellsInRadius(center.X, -center.Y, distance, _placedLightCellScratch);
                foreach (var spatialCell in _placedLightCellScratch)
                    AppendCellLights(spatialCell.Cell, center, distance);
            }
            if (_placedLightLimit > 0 && _framePlacedLights.Count > _placedLightLimit)
            {
                PlacedLightDistanceOrder.Sort(_framePlacedLights, center);
                _framePlacedLights.RemoveRange(_placedLightLimit, _framePlacedLights.Count - _placedLightLimit);
            }
        }

        var elementCount = Math.Max(_framePlacedLights.Count, 1);
        var alloc = _ringBuffer12!.Allocate(
            frameIndex,
            checked((uint)elementCount * GpuPointLight.ByteSize),
            alignment: 16);
        var destination = (GpuPointLight*)alloc.CpuPtr;
        if (_framePlacedLights.Count == 0)
        {
            destination[0] = default;
        }
        else
        {
            var tes3 = _data?.Tes3LightAttenuation;
            // Flickering and pulsing lamps change in the upload only, on the references' animation clock (pinned for
            // captures). The tile cull keeps their steady place, which their movement leaves by a few units. With the
            // Animations switch off a lamp holds one moment of its flicker: at its set brightness it would be brighter
            // than the game ever draws it.
            var game = _data?.Game ?? BethesdaMultitool.Core.Games.BethesdaGame.Unknown;
            var clock = _references is { AnimationsEnabled: true } moving ? moving.AnimationClockSeconds : (double?)null;
            for (var i = 0; i < _framePlacedLights.Count; i++)
            {
                var light = clock is { } seconds
                    ? _framePlacedLights[i].At(game, seconds)
                    : _framePlacedLights[i].AtRest(game);
                destination[i] = new GpuPointLight(light, renderOrigin, tes3);
            }
        }

        cmd.SetGraphicsRootShaderResourceView(
            (uint)GpuRootSignature12.Slots.PointLightsSrv,
            alloc.GpuAddress);

        BindPlacedLightTiles(
            cmd,
            frameIndex,
            lightViewProjection,
            lightViewportWidth,
            lightViewportHeight,
            renderOrigin);
        return _framePlacedLights.Count;
    }

    /// <summary>
    ///     Takes the Performance card's saved Placed lighting values for this frame: the switch, the light draw
    ///     distance in cells and the largest number of lights, as the Performance settings store holds them now
    ///     (the defaults until its load is done; a save from any open map's card at once). While no data is bound,
    ///     and in a host without BMT's main window (the profilers), the fields keep what they hold: the defaults, or
    ///     the values last taken.
    /// </summary>
    private void TakeSavedPlacedLighting()
    {
        if (_viewerDetailStore?.Current is not { } saved)
        {
            return;
        }

        _placedLightsEnabled = saved.PlacedLights;
        _placedLightDistanceCells = saved.PlacedLightDistance;
        _placedLightLimit = saved.PlacedLightLimit;
    }

    /// <summary>
    ///     Builds and binds the exact-superset tiled-forward mask. Every fallback is all-active:
    ///     failure can cost performance, but cannot remove illumination relative to the old loop.
    /// </summary>
    private unsafe void BindPlacedLightTiles(
        ID3D12GraphicsCommandList cmd,
        int frameIndex,
        Matrix4x4? viewProjection,
        int viewportWidth,
        int viewportHeight,
        Vector3 renderOrigin)
    {
        var started = StartProfileTimestamp();
        var lightCount = _framePlacedLights.Count;
        if (lightCount > PlacedLightTileCuller.MaxLights)
        {
            BindPagedLightTiles(cmd, frameIndex, viewProjection, viewportWidth, viewportHeight, renderOrigin, started);
            return;
        }
        var activeMask = lightCount == PlacedLightTileCuller.MaxLights
            ? ulong.MaxValue
            : (1UL << lightCount) - 1UL;

        var tileCountX = 1;
        var tileCountY = 1;
        var tileCount = 1;
        var maskSource = _placedLightTileMaskScratch;
        var reusedCachedMasks = false;
        var storeBuiltMasks = false;
        var builtResult = default(PlacedLightTileCullResult);
        string? fallbackReason = null;
        EnsurePlacedLightTileMaskCapacity(1);
        _placedLightTileMaskScratch[0] = activeMask;

        if (!PlacedLightTilesEnabled)
        {
            fallbackReason = "Disabled";
        }
        else if (lightCount == 0)
        {
            // Do not build thousands of empty frustums. A one-tile zero mask is exact.
            _placedLightTileMaskScratch[0] = 0;
        }
        else if (viewProjection is not { } matrix)
        {
            fallbackReason = "MissingViewProjection";
        }
        else
        {
            var required = PlacedLightTileCuller.RequiredMaskCount(viewportWidth, viewportHeight);
            EnsurePlacedLightTileMaskCapacity(required);
            maskSource = _placedLightTileMaskScratch;
            if (TryReusePlacedLightTileMasks(
                    matrix, viewportWidth, viewportHeight, renderOrigin, required, out var cachedResult))
            {
                maskSource = _placedLightTileCachedMasks;
                tileCountX = cachedResult.TileCountX;
                tileCountY = cachedResult.TileCountY;
                tileCount = cachedResult.TileCount;
                reusedCachedMasks = true;
            }
            else
            {
                builtResult = PlacedLightTileCuller.Build(
                    matrix,
                    viewportWidth,
                    viewportHeight,
                    renderOrigin,
                    CollectionsMarshal.AsSpan(_framePlacedLights),
                    _placedLightTileMaskScratch.AsSpan(0, required));
                fallbackReason = builtResult.UsedFallback ? builtResult.FallbackReason.ToString() : null;
                if (!builtResult.UsedFallback)
                {
                    tileCountX = builtResult.TileCountX;
                    tileCountY = builtResult.TileCountY;
                    tileCount = builtResult.TileCount;
                    storeBuiltMasks = true;
                }
                else
                {
                    // The culler filled every requested tile all-active. Collapse that equivalent
                    // fallback to one element so an invalid matrix cannot also waste ring capacity.
                    _placedLightTileMaskScratch[0] = activeMask;
                }
            }
        }

        var totalLights = reusedCachedMasks ? _placedLightTileCachedTotalLights : 0L;
        var maxLights = reusedCachedMasks ? _placedLightTileCachedMaxLights : 0;
        var emptyTiles = reusedCachedMasks ? _placedLightTileCachedEmptyTiles : 0;
        if (!reusedCachedMasks)
        {
            for (var i = 0; i < tileCount; i++)
            {
                var count = BitOperations.PopCount(maskSource[i]);
                totalLights += count;
                maxLights = Math.Max(maxLights, count);
                if (count == 0) emptyTiles++;
            }
        }

        if (storeBuiltMasks)
        {
            StorePlacedLightTileMasks(
                viewProjection!.Value,
                viewportWidth,
                viewportHeight,
                renderOrigin,
                builtResult,
                totalLights,
                maxLights,
                emptyTiles);
        }

        // uint2 header + one uint2 mask per tile. ulong writes are layout-identical on the
        // little-endian D3D12 host: low/high dwords map to uint2.x/y.
        var uploadBytes = checked((uint)((tileCount + 1) * sizeof(ulong)));
        var tileAlloc = _ringBuffer12!.Allocate(frameIndex, uploadBytes, alignment: 16);
        var destination = (ulong*)tileAlloc.CpuPtr;
        destination[0] = (uint)tileCountX | ((ulong)(uint)tileCountY << 32);
        for (var i = 0; i < tileCount; i++)
        {
            destination[i + 1] = maskSource[i];
        }

        _lastPointLightTilesGpuAddress = tileAlloc.GpuAddress;
        cmd.SetGraphicsRootShaderResourceView(
            (uint)GpuRootSignature12.Slots.PointLightTilesSrv,
            tileAlloc.GpuAddress);

        _lastPlacedLightTileTelemetry = new PlacedLightTileFrameTelemetry(
            ElapsedMilliseconds(started),
            tileCount,
            (int)uploadBytes,
            tileCount == 0 ? 0 : (double)totalLights / tileCount,
            maxLights,
            tileCount == 0 ? 0 : 100.0 * emptyTiles / tileCount,
            fallbackReason);
    }

    private void EnsurePlacedLightTileMaskCapacity(int required)
    {
        if (_placedLightTileMaskScratch.Length >= required) return;
        Array.Resize(ref _placedLightTileMaskScratch, required);
    }

    private bool TryReusePlacedLightTileMasks(
        Matrix4x4 viewProjection,
        int viewportWidth,
        int viewportHeight,
        Vector3 renderOrigin,
        int requiredMaskCount,
        out PlacedLightTileCullResult result)
    {
        result = default;
        if (!_placedLightTileCacheValid ||
            _placedLightTileCachedMaskCount != requiredMaskCount ||
            !PlacedLightTileCachePolicy.Matches(
                _placedLightTileCachedViewProjection,
                _placedLightTileCachedViewportWidth,
                _placedLightTileCachedViewportHeight,
                _placedLightTileCachedRenderOrigin,
                CollectionsMarshal.AsSpan(_placedLightTileCachedLights),
                viewProjection,
                viewportWidth,
                viewportHeight,
                renderOrigin,
                CollectionsMarshal.AsSpan(_framePlacedLights)))
        {
            return false;
        }

        result = _placedLightTileCachedResult;
        return true;
    }

    private void StorePlacedLightTileMasks(
        Matrix4x4 viewProjection,
        int viewportWidth,
        int viewportHeight,
        Vector3 renderOrigin,
        PlacedLightTileCullResult result,
        long totalLights,
        int maxLights,
        int emptyTiles)
    {
        var maskCount = result.TileCount;
        if (_placedLightTileCachedMasks.Length < maskCount)
        {
            Array.Resize(ref _placedLightTileCachedMasks, maskCount);
        }

        _placedLightTileMaskScratch.AsSpan(0, maskCount)
            .CopyTo(_placedLightTileCachedMasks);
        _placedLightTileCachedLights.Clear();
        _placedLightTileCachedLights.AddRange(_framePlacedLights);
        _placedLightTileCachedViewProjection = viewProjection;
        _placedLightTileCachedViewportWidth = viewportWidth;
        _placedLightTileCachedViewportHeight = viewportHeight;
        _placedLightTileCachedRenderOrigin = renderOrigin;
        _placedLightTileCachedMaskCount = maskCount;
        _placedLightTileCachedResult = result;
        _placedLightTileCachedTotalLights = totalLights;
        _placedLightTileCachedMaxLights = maxLights;
        _placedLightTileCachedEmptyTiles = emptyTiles;
        _placedLightTileCacheValid = true;
    }

    private void AppendCellLights(CellRecord cell, Vector3 center, float distance)
    {
        PlacedLightSelector.AppendNearest(_data!.RenderCache.GetPlacedLights(cell), center, int.MaxValue,
            enabledOverrides: _referenceEnabledOverrides, includeInitiallyDisabled: _showDisabled,
            destination: _framePlacedLights, scratch: _cellPlacedLightScratch, dayNightStates: _dayNightStates,
            drawDistance: distance);
    }

    // Each page supplies the same 64-bit masks as the single-page path. All pages share one tile grid.
    private unsafe void BindPagedLightTiles(ID3D12GraphicsCommandList cmd, int frameIndex, Matrix4x4? viewProjection,
        int width, int height, Vector3 origin, long started)
    {
        var lights = CollectionsMarshal.AsSpan(_framePlacedLights);
        const int pageSize = PlacedLightTileCuller.MaxLights;
        var pages = (lights.Length + pageSize - 1) / pageSize;
        var tiles = PlacedLightTileCuller.RequiredMaskCount(width, height);
        var bytes = (1L + (long)pages * tiles) * sizeof(ulong);
        ulong address;
        long total = 0;
        var max = 0;
        var empty = 0;
        string? fallback = null;
        if (PlacedLightTilesEnabled && viewProjection is { } matrix && bytes <= uint.MaxValue &&
            _ringBuffer12!.TryAllocate(frameIndex, (uint)bytes, out var buffer, 16))
        {
            // Compose and count bits in CPU memory. Read-modify-write on a D3D upload heap
            // serializes the tile loop; the completed table needs only one sequential copy.
            var maskCount = checked(pages * tiles);
            EnsurePlacedLightTileMaskCapacity(maskCount);
            var masks = _placedLightTileMaskScratch.AsSpan(0, maskCount);
            var (columns, rows) = PlacedLightTileCuller.BuildPages(matrix, width, height, origin, lights, masks);
            var output = (ulong*)buffer.CpuPtr;
            output[0] = (uint)columns | ((ulong)(uint)rows << 32);
            masks.CopyTo(new Span<ulong>(output + 1, maskCount));
            if (started != 0)
            {
                for (var tile = 0; tile < tiles; tile++)
                {
                    var count = 0;
                    for (var page = 0; page < pages; page++) count += BitOperations.PopCount(masks[page * tiles + tile]);
                    total += count;
                    max = Math.Max(max, count);
                    if (count == 0) empty++;
                }
            }
            address = buffer.GpuAddress;
        }
        else
        {
            // A zero header selects the shader's full light loop if the mask table cannot fit this frame.
            var bufferHeader = _ringBuffer12!.Allocate(frameIndex, sizeof(ulong), alignment: 16);
            *(ulong*)bufferHeader.CpuPtr = 0;
            address = bufferHeader.GpuAddress;
            bytes = sizeof(ulong);
            tiles = 1;
            total = max = lights.Length;
            fallback = "Untiled";
        }
        _lastPointLightTilesGpuAddress = address;
        cmd.SetGraphicsRootShaderResourceView((uint)GpuRootSignature12.Slots.PointLightTilesSrv, address);
        _lastPlacedLightTileTelemetry = new(ElapsedMilliseconds(started), tiles, (int)bytes,
            (double)total / tiles, max, 100d * empty / tiles, fallback);
    }

    private readonly record struct PlacedLightTileFrameTelemetry(
        double BuildMilliseconds,
        int TileCount,
        int UploadBytes,
        double AverageLightsPerTile,
        int MaxLightsPerTile,
        double EmptyTilePercent,
        string? FallbackReason);
}
