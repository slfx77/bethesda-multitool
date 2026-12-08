using System.Collections.Concurrent;
using System.Threading;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     LTEX → diffuse-texture tile cache for the "Terrain textures" layer.
///     Resolves LTEX → TXST → BSA → DDS, decodes the texture, and builds a square
///     <see cref="MipLevelCount" />-level <b>mip pyramid</b> (<see cref="TileSize" />→1) from the
///     DDS's own pre-filtered levels, then serves per-pixel samples wrapped in world-space.
///     The per-cell rasterizer picks the pyramid level matching its render footprint (how many
///     texels one output pixel spans), so zoomed-out composites read from a small, area-averaged
///     mip — the textbook fix for the minification moire/graininess a single-level tile produced.
///     Cached per selected record snapshot and asset revision. Retiring a palette drains its reads;
///     existing CPU samples belong only to that cancelled view generation.
/// </summary>
internal sealed class LandscapeTexturePalette : IMemoryPressureParticipant, IDisposable
{
    /// <summary>
    ///     Top (mip 0) tile resolution. 256 matches the Xbox native landscape-texture size (PC ships 512,
    ///     downsized here), so a zoomed-in cell at the highest per-cell tier (1056 px/cell ⇒ ~132 texels
    ///     per 512-unit tile-repeat) samples real detail instead of an upscaled 128 tile. Lower mips
    ///     (128…1) are derived below it for the zoomed-out footprints. Memory is ~4× a 128 tile per LTEX
    ///     but bounded by the worldspace's LTEX count.
    /// </summary>
    internal const int TileSize = 256;

    private const int TileBytes = TileSize * TileSize * 4;

    /// <summary>
    ///     Mip levels per cached pyramid: TileSize(256), 128, 64, 32, 16, 8, 4, 2, 1 — i.e. log2(256)+1 = 9.
    ///     Level <c>i</c> has dimension <c>TileSize &gt;&gt; i</c>.
    /// </summary>
    internal const int MipLevelCount = 9;

    /// <summary>Highest valid pyramid index (the 1×1 average-color level).</summary>
    internal const int MaxMipLevel = MipLevelCount - 1;

    /// <summary>
    ///     Bytes of one full pyramid: (256² + 128² + … + 1²) × 4 ≈ <see cref="TileBytes" /> × 4/3.
    ///     Used for the cache's memory accounting.
    /// </summary>
    private const int PyramidBytes =
        (256 * 256 + 128 * 128 + 64 * 64 + 32 * 32 + 16 * 16 + 8 * 8 + 4 * 4 + 2 * 2 + 1 * 1) * 4;

    /// <summary>Period used by the legacy tile-fraction helper. Drawn ground uses the loaded game.</summary>
    internal const float WorldUnitsPerTile = 512f;

    private static readonly Logger Log = Logger.Instance;

    private static readonly ConditionalWeakTable<WorldViewData, PaletteSlot> s_cache = new();
    private static readonly object s_cacheLock = new();
    private sealed record PaletteSlot(WorldAssetSnapshot Snapshot, LandscapeTexturePalette Palette);
    private readonly ReaderWriterLockSlim _sourceAdmission = new();
    private ResourceRegistration? _registration;
    private volatile bool _disposed;

    /// <summary>A decoded terrain tile with its optional Starfield material transform or solid albedo.</summary>
    private sealed record LandTile(byte[][]? Pyramid, StarfieldTerrainUv? Uv = null, uint? Solid = null);

    // The engine-default landscape texture is game-keyed: EngineDefaultLandscapeTexture.DiffuseFor(game)
    // reads it from the game's GameProfile (Core/Games/). Shared with the 3D viewer's
    // TerrainTextureResolver so both views fall back to the same per-game asset.

    private readonly WorldViewData _data;
    private readonly List<INifTextureSource> _sources;
    private readonly OblivionXboxTextureSetLookup _textureSets = new();

    /// <summary>
    ///     Guards only the engine-default tile's two-field publication (<see cref="_engineDefaultTile" />
    ///     + <see cref="_engineDefaultLoaded" />) and its reset in <see cref="Trim" />. Tile loads
    ///     themselves run concurrently: the <see cref="INifTextureSource" /> readers are
    ///     memory-mapped with lock-free position-independent reads — the 3D viewer's parallel
    ///     decode workers extract from the same source types with no lock. (An earlier comment
    ///     here claimed concurrent reads "corrupt the BSA file handle"; that was never true of the
    ///     mmap-backed extractors and the coarse per-tile lock it justified has been removed.)
    /// </summary>
    private readonly object _tileLoadLock = new();

    /// <summary>
    ///     <see cref="ConcurrentDictionary{TKey, TValue}" /> so the per-pixel
    ///     <see cref="Sample" /> path is fully lock-free on a cache hit. With 6 parallel
    ///     workers × millions of samples, a regular Dictionary lock made this the worst
    ///     bottleneck in the streaming pipeline. A tile may carry a mip pyramid (see
    ///     <see cref="MipLevelCount" />); a null entry is a cached miss.
    /// </summary>
    private readonly ConcurrentDictionary<uint, LandTile?> _tiles = new();

    private int _engineDefaultLoaded; // 0 = not loaded, 1 = loaded; written via Volatile to publish the tile
    private byte[][]? _engineDefaultTile;

    private LandscapeTexturePalette(WorldViewData data, List<INifTextureSource> sources)
    {
        _data = data;
        _sources = sources;
    }

    public string ResourceName => nameof(LandscapeTexturePalette);

    public ResourceCategory Category => ResourceCategory.CpuCache;

    public int TrimPriority => 30;

    public TrimAffinity TrimAffinity => TrimAffinity.AnyThread;

    public void Dispose()
    {
        _sourceAdmission.EnterWriteLock();
        try
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var source in _sources) source.Dispose();
            _tiles.Clear();
            _engineDefaultTile = null;
            _registration?.Dispose();
            _registration = null;
        }
        finally { _sourceAdmission.ExitWriteLock(); }
    }

    internal static void Release(WorldViewData data)
    {
        LandscapeTexturePalette? retired = null;
        lock (s_cacheLock)
        {
            if (s_cache.TryGetValue(data, out var slot)) retired = slot.Palette;
            s_cache.Remove(data);
        }
        retired?.Dispose();
    }

    /// <summary>
    ///     No hit/miss counters here on purpose: <see cref="Sample" /> runs per pixel (millions of
    ///     calls per render) and must stay free of interlocked traffic. Bytes/entries are the
    ///     useful signals for this cache.
    /// </summary>
    public ResourceStats GetStats() => new()
    {
        EstimatedBytes = (long)_tiles.Count * PyramidBytes,
        EntryCount = _tiles.Count
    };

    /// <summary>
    ///     Sheds every cached tile; the miss path rebuilds them from the BSAs on next sample
    ///     (serialized by the tile-load lock, so a concurrent render stays correct — just slower
    ///     until re-warmed). Gentle passes skip this cache: there is no recency order to shed by.
    /// </summary>
    public long Trim(TrimLevel level)
    {
        if (level != TrimLevel.Aggressive)
        {
            return 0;
        }

        var released = (long)_tiles.Count * PyramidBytes;
        _tiles.Clear();
        lock (_tileLoadLock)
        {
            _engineDefaultTile = null;
            Volatile.Write(ref _engineDefaultLoaded, 0);
        }

        return released;
    }

    /// <summary>Palette ownership includes the selected record snapshot and asset revision.</summary>
    internal static LandscapeTexturePalette? GetOrCreate(WorldViewData data)
    {
        LandscapeTexturePalette? retired = null;
        LandscapeTexturePalette? palette = null;
        lock (s_cacheLock)
        {
            // Read the current snapshot after admission: a delayed old worker must not replace
            // (and dispose) a palette that another worker already created for a newer revision.
            var snapshot = data.AssetSnapshot;
            var plan = snapshot.Sources.TexturePlan;
            if (s_cache.TryGetValue(data, out var slot))
            {
                if (ReferenceEquals(slot.Snapshot, snapshot)) return slot.Palette;
                retired = slot.Palette;
                s_cache.Remove(data);
            }
            if (plan is { Mounts.Length: > 0 })
            {
                palette = new LandscapeTexturePalette(data, [new SelectedAssetTextureSource(plan)]);
                palette._registration = ResourceRegistry.Instance.Register(palette, Path.GetFileName(data.SourceFilePath));
                s_cache.Add(data, new(snapshot, palette));
            }
        }
        retired?.Dispose();
        return palette;
    }

    /// <summary>
    ///     Eagerly load tiles for every LTEX FormID referenced by the supplied cells.
    ///     Call this before rendering so the per-pixel sample path stays cache-hot.
    /// </summary>
    internal void Preload(IEnumerable<CellRecord> cells)
    {
        var unique = new HashSet<uint>();
        foreach (var cell in cells)
        {
            var visual = cell.LandVisualData;
            if (visual is null) continue;

            if (visual.TextureLayers is { } layers)
            {
                foreach (var layer in layers)
                {
                    if (layer.TextureFormId != 0) unique.Add(layer.TextureFormId);
                }
            }

            // VTEX-grid cells (Morrowind, and any FO76/Starfield cell whose BTD layer rebuild fell
            // back to the flat grid) were skipped entirely, so they always took the slow lazy-miss
            // path on first paint even though their FormIDs are known up front.
            if (visual.VtexTextureFormIds is { Length: > 0 } vtex)
            {
                foreach (var formId in vtex)
                {
                    if (formId != 0) unique.Add(formId);
                }
            }
        }

        foreach (var formId in unique)
        {
            _ = TryGetTile(formId);
        }

        // Load the engine-default tile here too. Any cell quadrant without a BTXT samples it,
        // so pre-warming keeps the parallel decode path off the default tile's two-field
        // publication lock. (The readers themselves are lock-free thread-safe; an earlier
        // comment claiming otherwise justified a coarse lock that has since been removed.)
        // Done after the LTEX loop so the lock is uncontended.
        _ = GetEngineDefaultTile();
    }

    internal Task PreloadAsync(IEnumerable<CellRecord> cells)
    {
        var snapshot = cells.ToList();
        return Task.Run(() => Preload(snapshot));
    }

    /// <summary>
    ///     Pick the mip-pyramid level for a render footprint of <paramref name="texelsPerPixel" />
    ///     mip-0 texels per output pixel, using a <b>prefer-downscale</b> policy: <c>floor(log2(texels))</c>
    ///     selects the SMALLEST level still at least the footprint resolution, so the tile is always
    ///     minified (≤2× per level) rather than upscaled from a too-small mip. That keeps the most detail
    ///     the footprint can carry — e.g. a tile-repeat displayed wider than 128 px reads from the 256 mip
    ///     and downscales, instead of blurrily magnifying a 128 mip. The all-the-way-out footprints still
    ///     land on the tiny pre-filtered mips (no moire). <c>≤1</c> texel/pixel (magnifying or 1:1) keeps
    ///     the full <see cref="TileSize" /> tile. The whole cell renders at one resolution, so the caller
    ///     selects this once and reuses it per pixel.
    /// </summary>
    internal static int MipLevelForFootprint(float texelsPerPixel)
    {
        if (texelsPerPixel <= 1f)
        {
            return 0;
        }

        var level = (int)MathF.Floor(MathF.Log2(texelsPerPixel));
        return Math.Clamp(level, 0, MaxMipLevel);
    }

    /// <summary>
    ///     Sample the diffuse color for this LTEX FormID at pre-resolved tile-space fractions, from
    ///     pyramid level <paramref name="mipLevel" /> (see <see cref="MipLevelForFootprint" />).
    ///     <paramref name="tileFracX" /> and <paramref name="tileFracY" /> must already be in
    ///     <c>[0, 1)</c> — the per-cell rasterizer seeds them from <see cref="WorldToTileFraction" />
    ///     once and advances them by a precomputed stride per pixel, keeping the float-modulo out of
    ///     the per-pixel inner loop.
    /// </summary>
    internal (byte R, byte G, byte B)? Sample(uint ltexFormId, float tileFracX, float tileFracY, int mipLevel)
    {
        var tile = TryGetTile(ltexFormId);
        return SampleTile(tile, mipLevel, tileFracX, tileFracY);
    }

    internal (byte R, byte G, byte B)? SampleStarfieldGround(
        uint formId, float worldX, float worldY, float unitsPerSample)
    {
        var tile = TryGetTile(formId);
        if (tile?.Uv is not { } uv || uv.Map(worldX, worldY) is not { } sample) return null;
        var mip = MipLevelForFootprint(unitsPerSample * MathF.Abs(uv.Scale) * TileSize);
        return SampleTile(tile, mip, sample.X, sample.Y);
    }

    private static (byte R, byte G, byte B)? SampleTile(LandTile? tile, int mipLevel, float u, float v)
    {
        if (tile?.Solid is { } rgba)
            return ((byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16));
        return tile?.Pyramid is { } pyramid ? SamplePyramid(pyramid, mipLevel, u, v) : null;
    }

    /// <summary>
    ///     Sample the game's engine-default landscape diffuse texture (<c>EngineDefaultLandscapeTexture</c>:
    ///     Fallout 3 and New Vegas <c>textures\landscape\DirtWasteland01</c>, Skyrim <c>Dirt02</c>, Oblivion
    ///     <c>Default</c>) at pre-resolved tile-space fractions, from pyramid level <paramref name="mipLevel" />.
    ///     Returns null only if the BSA doesn't ship that texture, in which case the caller should fall back to a
    ///     hardcoded RGB tint.
    /// </summary>
    internal (byte R, byte G, byte B)? SampleEngineDefault(float tileFracX, float tileFracY, int mipLevel)
    {
        var pyramid = GetEngineDefaultTile();
        if (pyramid is null) return null;
        return SamplePyramid(pyramid, mipLevel, tileFracX, tileFracY);
    }

    /// <summary>
    ///     Map a world coordinate to a tile-space fraction in <c>[0, 1)</c>. Wraps both
    ///     positive and negative inputs. Use this once per row/column at the start of a
    ///     per-cell render to seed the per-pixel stepper; the stepper advances by a
    ///     precomputed stride and wraps with a single subtract/add, so the per-pixel hot path
    ///     never executes a float-modulo.
    /// </summary>
    internal static float WorldToTileFraction(float worldCoord)
    {
        var fr = worldCoord % WorldUnitsPerTile;
        if (fr < 0f) fr += WorldUnitsPerTile;
        return fr / WorldUnitsPerTile;
    }

    private static (byte R, byte G, byte B) SamplePyramid(
        byte[][] pyramid, int mipLevel, float tileFracX, float tileFracY)
    {
        var level = Math.Clamp(mipLevel, 0, pyramid.Length - 1);
        return SampleFromTileFraction(pyramid[level], TileSize >> level, tileFracX, tileFracY);
    }

    private static (byte R, byte G, byte B) SampleFromTileFraction(
        byte[] tile, int tileSize, float tileFracX, float tileFracY)
    {
        // Caller-side stepper guarantees [0, 1); a defensive clamp here avoids out-of-bounds
        // reads if rounding error pushes the input slightly past 1.0 (e.g., accumulated
        // single-precision drift over a 528-pixel row).
        if (tileFracX < 0f) tileFracX = 0f;
        else if (tileFracX >= 1f) tileFracX = 0.9999999f;
        if (tileFracY < 0f) tileFracY = 0f;
        else if (tileFracY >= 1f) tileFracY = 0.9999999f;

        var x = tileFracX * tileSize;
        var y = tileFracY * tileSize;
        var x0 = (int)x;
        var y0 = (int)y;
        var x1 = (x0 + 1) % tileSize;
        var y1 = (y0 + 1) % tileSize;
        var fx = x - x0;
        var fy = y - y0;

        var c00 = Pixel(tile, tileSize, x0, y0);
        var c10 = Pixel(tile, tileSize, x1, y0);
        var c01 = Pixel(tile, tileSize, x0, y1);
        var c11 = Pixel(tile, tileSize, x1, y1);

        return (
            LerpByte(Lerp(c00.R, c10.R, fx), Lerp(c01.R, c11.R, fx), fy),
            LerpByte(Lerp(c00.G, c10.G, fx), Lerp(c01.G, c11.G, fx), fy),
            LerpByte(Lerp(c00.B, c10.B, fx), Lerp(c01.B, c11.B, fx), fy));
    }

    private byte[][]? GetEngineDefaultTile()
    {
        if (_disposed) return null;
        // Fast path: lock-free read of the published flag. Once Preload (or any earlier call)
        // has loaded the tile, all subsequent calls hit this branch — including all the
        // per-pixel SampleEngineDefault calls inside the parallel decode workers.
        if (Volatile.Read(ref _engineDefaultLoaded) != 0)
        {
            return _engineDefaultTile;
        }

        // Slow path: one-time load. The lock is for the two-field publication (tile + flag), not
        // for the BSA I/O — the sources are safe for concurrent reads.
        lock (_tileLoadLock)
        {
            if (_engineDefaultLoaded != 0) return _engineDefaultTile;
            // Game-keyed engine default (FNV DirtWasteland01, FO4 CommonwealthDefault01, …) — FNV's
            // texture is absent in other games' archives, so a hardcoded path renders their no-BTXT
            // quadrants white. _data.Game carries the detected engine.
            _engineDefaultTile = LoadTileFromPath(EngineDefaultLandscapeTexture.DiffuseFor(_data.Game));
            // Volatile.Write publishes the tile reference BEFORE the flag — readers using
            // Volatile.Read on the flag see both writes in order.
            Volatile.Write(ref _engineDefaultLoaded, 1);
            return _engineDefaultTile;
        }
    }

    private LandTile? TryGetTile(uint ltexFormId)
    {
        if (_disposed) return null;
        // Fast path: lock-free read on ConcurrentDictionary. After Preload, every parallel
        // worker hits this branch and never touches a lock — the critical perf win that lets
        // the streaming pipeline actually use its 6 worker threads.
        if (_tiles.TryGetValue(ltexFormId, out var cached))
        {
            return cached;
        }

        // Slow path: cache miss. Loads run CONCURRENTLY — the readers are memory-mapped with
        // position-independent reads, so two workers loading DIFFERENT tiles proceed in
        // parallel (previously a coarse lock serialized all misses on a false thread-safety
        // premise). A racing duplicate load of the SAME FormID is harmless: GetOrAdd keeps
        // exactly one pyramid and the loser's is dropped.
        var tile = LoadTileForLtex(ltexFormId);
        if (tile is null && _data.Game != BethesdaGame.Starfield && GetEngineDefaultTile() is { } fallback)
            tile = new LandTile(fallback);
        return _tiles.GetOrAdd(ltexFormId, tile);
    }

    private LandTile? LoadTileForLtex(uint ltexFormId)
    {
        var path = LandscapeTexturePathResolver.ResolveDiffuse(
            ltexFormId, _data.LandTexturesByFormId, _data.TextureSetsByFormId);
        if (path is null) return null;
        if (_data.Game != BethesdaGame.Starfield)
            return LoadTileFromPath(path) is { } other ? new LandTile(other) : null;

        _sourceAdmission.EnterReadLock();
        try
        {
            if (_disposed || MaterialTexturePathResolver.ResolveStarfieldTerrain(path, _sources) is not { } material)
                return null;
            if (material.Albedo.ReplacementRgba is { } solid)
                return new LandTile(null, material.Uv, solid);
            return material.Albedo.TexturePath is { } diffuse && LoadTileFromPathCore(diffuse) is { } pyramid
                ? new LandTile(pyramid, material.Uv) : null;
        }
        finally { _sourceAdmission.ExitReadLock(); }
    }

    private byte[][]? LoadTileFromPath(string ddsPath)
    {
        _sourceAdmission.EnterReadLock();
        try { return _disposed ? null : LoadTileFromPathCore(ddsPath); }
        finally { _sourceAdmission.ExitReadLock(); }
    }

    /// <summary>
    ///     A texture other than a land tile from the same sources, decoded whole with its stored mip chain: Morrowind's
    ///     sea frame for the 2D map's water (<c>MorrowindSeaSurface</c>). Null when no source holds it or the palette
    ///     is retired.
    /// </summary>
    internal Core.Formats.Dds.DecodedTexture? LoadTexture(string path)
    {
        _sourceAdmission.EnterReadLock();
        try
        {
            return _disposed ? null : NifTextureLoader.TryLoadFromSources(NifTexturePathUtility.Normalize(path), _sources);
        }
        finally { _sourceAdmission.ExitReadLock(); }
    }

    private byte[][]? LoadTileFromPathCore(string ddsPath)
    {
        var path = NifTexturePathUtility.Normalize(ddsPath);
        var texture = NifTextureLoader.TryLoadFromSources(path, _sources);
        if (texture is null && _sources.OfType<SelectedAssetTextureSource>().Any(source =>
                source.Selection.Probe(path).Status == BethesdaMultitool.Core.Assets.AssetSelectionStatus.Ambiguous)) return null;

        // Morrowind LTEX paths reference the authoring extension (.tga / .bmp) while the archive
        // stores the compiled .dds — retry with .dds when the literal lookup misses. Mirrors
        // NifTextureResolver.LoadTexture.
        if (texture is null && NifTexturePathUtility.TrySwapToDdsExtension(path, out var ddsSwapped))
        {
            texture = NifTextureLoader.TryLoadFromSources(ddsSwapped, _sources);
            path = ddsSwapped;
        }

        // Xbox 360 BSAs hold .ddx files (DXT compressed in a wrapper); TXST paths still say
        // .dds, so retry with the .ddx extension. Mirrors NifTextureResolver.LoadTexture.
        if (texture is null && path.EndsWith(".dds", StringComparison.Ordinal))
        {
            var ddxPath = string.Concat(path.AsSpan(0, path.Length - 4), ".ddx");
            texture = NifTextureLoader.TryLoadFromSources(ddxPath, _sources);

            // Oblivion on Xbox 360 keeps a land texture's variants (terrainjmgrassdirt_snow02.dds) inside the set of
            // its base (terrainjmgrassdirt.ddx, an XDDC). Mirrors NifTextureResolver.LoadTexture.
            texture ??= NifTextureLoader.TryLoadTextureSetMember(path, _sources, _textureSets);
        }

        if (texture is null || texture.MipLevels.Count == 0) return null;

        // Pick the smallest mip that's still at least TileSize × TileSize. Mips are stored
        // largest-first; iterating in order, the last one that still meets the threshold is
        // the best downsample source. If every mip is smaller, just use the largest.
        var bestMip = texture.MipLevels[0];
        foreach (var mip in texture.MipLevels)
        {
            if (mip.Width >= TileSize && mip.Height >= TileSize)
            {
                bestMip = mip;
            }
        }

        var baseTile = ResizeToTile(bestMip.Pixels, bestMip.Width, bestMip.Height);
        return BuildPyramid(baseTile);
    }

    /// <summary>
    ///     Builds the <see cref="MipLevelCount" />-level square pyramid from the mip-0
    ///     <paramref name="baseTile" /> (<see cref="TileSize" />²) by repeated 2× box-downsample.
    ///     A box reduction of an already box-filtered level is mathematically the same as box-filtering
    ///     the original full-resolution image to that size, so these levels match what the DDS's own
    ///     mip chain would give — without paying to resize each native mip separately.
    /// </summary>
    private static byte[][] BuildPyramid(byte[] baseTile)
    {
        var levels = new byte[MipLevelCount][];
        levels[0] = baseTile;
        for (var i = 1; i < MipLevelCount; i++)
        {
            levels[i] = Downsample2x(levels[i - 1], TileSize >> (i - 1));
        }

        return levels;
    }

    /// <summary>2× box-downsample of a <paramref name="srcSize" />² RGBA tile (averages each 2×2 block).</summary>
    private static byte[] Downsample2x(byte[] src, int srcSize)
    {
        var dstSize = Math.Max(1, srcSize / 2);
        var dst = new byte[dstSize * dstSize * 4];
        for (var dy = 0; dy < dstSize; dy++)
        {
            var sy0 = dy * 2;
            var sy1 = Math.Min(sy0 + 1, srcSize - 1);
            for (var dx = 0; dx < dstSize; dx++)
            {
                var sx0 = dx * 2;
                var sx1 = Math.Min(sx0 + 1, srcSize - 1);
                var i00 = (sy0 * srcSize + sx0) * 4;
                var i10 = (sy0 * srcSize + sx1) * 4;
                var i01 = (sy1 * srcSize + sx0) * 4;
                var i11 = (sy1 * srcSize + sx1) * 4;
                var d = (dy * dstSize + dx) * 4;
                for (var c = 0; c < 4; c++)
                {
                    dst[d + c] = (byte)((src[i00 + c] + src[i10 + c] + src[i01 + c] + src[i11 + c] + 2) >> 2);
                }
            }
        }

        return dst;
    }

    private static byte[] ResizeToTile(byte[] pixels, int width, int height)
    {
        var result = new byte[TileBytes];
        for (var ty = 0; ty < TileSize; ty++)
        {
            var sy = ((ty + 0.5f) * height / TileSize) - 0.5f;
            for (var tx = 0; tx < TileSize; tx++)
            {
                var sx = ((tx + 0.5f) * width / TileSize) - 0.5f;
                var dstIdx = (ty * TileSize + tx) * 4;
                var (r, g, b, a) = SampleSourceBilinear(pixels, width, height, sx, sy);
                result[dstIdx] = r;
                result[dstIdx + 1] = g;
                result[dstIdx + 2] = b;
                result[dstIdx + 3] = a;
            }
        }

        return result;
    }

    private static (byte R, byte G, byte B) Pixel(byte[] tile, int tileSize, int x, int y)
    {
        var idx = (y * tileSize + x) * 4;
        return (tile[idx], tile[idx + 1], tile[idx + 2]);
    }

    private static (byte R, byte G, byte B, byte A) SampleSourceBilinear(
        byte[] pixels, int width, int height, float x, float y)
    {
        x = Math.Clamp(x, 0f, width - 1f);
        y = Math.Clamp(y, 0f, height - 1f);

        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var x1 = Math.Min(x0 + 1, width - 1);
        var y1 = Math.Min(y0 + 1, height - 1);
        var fx = x - x0;
        var fy = y - y0;

        var c00 = SourcePixel(pixels, width, x0, y0);
        var c10 = SourcePixel(pixels, width, x1, y0);
        var c01 = SourcePixel(pixels, width, x0, y1);
        var c11 = SourcePixel(pixels, width, x1, y1);

        return (
            LerpByte(Lerp(c00.R, c10.R, fx), Lerp(c01.R, c11.R, fx), fy),
            LerpByte(Lerp(c00.G, c10.G, fx), Lerp(c01.G, c11.G, fx), fy),
            LerpByte(Lerp(c00.B, c10.B, fx), Lerp(c01.B, c11.B, fx), fy),
            LerpByte(Lerp(c00.A, c10.A, fx), Lerp(c01.A, c11.A, fx), fy));
    }

    private static (byte R, byte G, byte B, byte A) SourcePixel(byte[] pixels, int width, int x, int y)
    {
        var idx = (y * width + x) * 4;
        return (pixels[idx], pixels[idx + 1], pixels[idx + 2], pixels[idx + 3]);
    }

    private static float Lerp(byte a, byte b, float t) => a + (b - a) * t;

    private static byte LerpByte(float a, float b, float t) =>
        (byte)Math.Clamp(a + (b - a) * t, 0f, 255f);
}
