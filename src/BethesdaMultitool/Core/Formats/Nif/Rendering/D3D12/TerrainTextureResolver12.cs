using System.Diagnostics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     v3 Pass 4 Step 2c — D3D12 analog of <c>TerrainTextureResolver</c>. Resolves
///     LTEX FormIDs to texture entries via the same LTEX → TXST texture-set chain;
///     uploads through <see cref="GpuTextureCache12" /> instead of the old <c>GpuTextureCache</c>.
///     <para>
///         Owns both the <see cref="NifTextureResolver" /> (backend-agnostic decode) and
///         the <see cref="GpuTextureCache12" /> (D3D12 upload). The renderer borrows the
///         resolver for the lifetime of a worldspace load.
///     </para>
/// </summary>
internal sealed class TerrainTextureResolver12 : IDisposable
{
    private readonly Dictionary<uint, GpuTextureCache12.Entry> _byLtex = new();
    private readonly BethesdaGame _game;
    private readonly IReadOnlyDictionary<uint, LandscapeTextureRecord> _ltexByFormId;
    private readonly Dictionary<uint, GpuTextureCache12.Entry?> _normalByLtex = new();
    private readonly GpuTextureCache12 _textureCache;
    private readonly NifGpuTextureResolver _textureResolver;
    private readonly IReadOnlyDictionary<uint, TextureSetRecord> _txstByFormId;

    private GpuTextureCache12.Entry? _engineDefault;
    private GpuTextureCache12.Entry? _engineDefaultNormal;

    // Timestamp of the previous ResetFrameStats call (time-based streaming pace; 0 = first frame).
    private long _lastFrameTimestamp;

    /// <summary>
    ///     EMA of the observed frame duration that drives the streaming budget scale. Smoothed
    ///     because the raw previous frame is partly a RESULT of this budget — see StreamingFrameBudgetScaler.
    /// </summary>
    private double _smoothedFrameSeconds;

    public TerrainTextureResolver12(
        GpuDevice12 gpu,
        GpuCommandRecorder12 recorder,
        GpuDescriptorHeapAllocator12 heap,
        GpuDeletionQueue12 deletionQueue,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> ltexByFormId,
        IReadOnlyDictionary<uint, TextureSetRecord> txstByFormId,
        string[] texturesBsaPaths,
        BethesdaGame game = BethesdaGame.Unknown,
        BethesdaMultitool.Core.Assets.AssetSourcePlan? assetPlan = null)
    {
        _ltexByFormId = ltexByFormId;
        _txstByFormId = txstByFormId;
        _game = game;
        _textureResolver = assetPlan is null ? new NifGpuTextureResolver(texturesBsaPaths) : new NifGpuTextureResolver(assetPlan);
        _textureCache = new GpuTextureCache12(gpu, recorder, heap, _textureResolver, deletionQueue)
            .RegisterWith(ResourceRegistry.Instance, "terrain");
    }

    /// <summary>1×1 white texture returned only when even the engine-default fails.</summary>
    public GpuTextureCache12.Entry WhiteFallback => _textureCache.WhitePixel;

    /// <summary>
    ///     The flat-normal placeholder (encoded (0,0,1)) — e.g. the water renderer's
    ///     ripples-off substitute surface.
    /// </summary>
    public GpuTextureCache12.Entry FlatNormalFallback => _textureCache.FlatNormal;

    /// <summary>
    ///     Engine-default landscape diffuse for the active game (FNV DirtWasteland01, FO4
    ///     CommonwealthDefault01, …). Lazy — first access uploads it via the texture cache (which records
    ///     onto the current frame's command list). Game-keyed so a non-FNV worldspace's no-BTXT quadrants
    ///     don't bind FNV's texture (absent in their archives → white base).
    ///     <para>
    ///         Cached like <see cref="EngineDefaultNormal" />: terrain asks for it once per unauthored slot, up to 16
    ///         times per uploaded cell, and each uncached call rebuilt the admission key and took one more reference.
    ///         The terrain cache never releases its entries, so the cached entry stays the live node for its key until
    ///         <see cref="Dispose" />.
    ///     </para>
    /// </summary>
    public GpuTextureCache12.Entry EngineDefault =>
        _engineDefault ??= _textureCache.GetOrUpload(EngineDefaultLandscapeTexture.DiffuseFor(_game));

    /// <summary>
    ///     The recovered layered-normal pass, enabled for the classic Fallout pair. FO3 parity
    ///     2026-08-10: all 16 shader packages are byte-identical between FO3 and FNV (the SLS
    ///     landscape family included) and FO3 ships the same landscape _N.dds chain, so the FNV
    ///     recovery applies verbatim. Other games keep their geometric-normal path until their own
    ///     shader families are recovered and verified.
    /// </summary>
    /// <summary>
    ///     The loaded game's exterior cell edge in world units, so the terrain renderer can express
    ///     texture tiling per CELL rather than per fixed world distance.
    /// </summary>
    public float CellWorldSize => GameProfiles.CellWorldSizeOrDefault(_game);

    /// <summary>Diffuse texture repeats per world unit for the current game's exterior cells.</summary>
    public float DiffuseUvScale => TerrainTextureTiling.RepeatsPerCell(_game) / CellWorldSize;

    public bool LandscapeNormalMappingEnabled =>
        _game is BethesdaGame.FalloutNewVegas
            or BethesdaGame.Fallout3;

    /// <summary>
    ///     Engine-default landscape normal for FNV's no-BTXT/base-layer sentinel. Null means there is
    ///     no authored default normal, in which case the shader retains the geometric LAND normal.
    /// </summary>
    public GpuTextureCache12.Entry? EngineDefaultNormal
    {
        get
        {
            if (!LandscapeNormalMappingEnabled) return null;
            var path = EngineDefaultLandscapeTexture.NormalFor(_game);
            if (string.IsNullOrWhiteSpace(path)) return null;
            return _engineDefaultNormal ??= _textureCache.GetOrUpload(path, true);
        }
    }

    public int FrameCacheMisses { get; private set; }

    public int FrameCompressedTextureUploads => _textureCache.FrameCompressedUploads;

    public int FrameRgbaTextureUploads => _textureCache.FrameRgbaFallbackUploads;

    public int FrameQueuedTextureResolves => _textureCache.FrameQueuedResolves;

    public int FrameActiveTextureResolves => _textureCache.FrameActiveResolves;

    public int PendingTextureResolves => _textureCache.PendingResolveCount;

    public int PendingTextureUploads => _textureCache.PendingUploadCount;
    internal IReadOnlyList<BethesdaMultitool.Core.Assets.AssetSelectionReceipt> AssetReadReceipts =>
        _textureResolver.AssetSelection?.Receipts() ?? [];
    internal bool AssetReceiptsTruncated => _textureResolver.AssetSelection?.ReceiptsTruncated == true;

    public void Dispose()
    {
        _byLtex.Clear();
        _normalByLtex.Clear();
        _engineDefault = null;
        _engineDefaultNormal = null;
        _textureCache.Dispose();
        _textureResolver.Dispose();
    }

    /// <summary>Gets whether streamed allocations still await actual copy/deferred resource release.</summary>
    internal bool StreamedRetirementPending => _textureCache.StreamedRetirementPending;

    /// <summary>Gets charged streamed DEFAULT allocation bytes, including in-flight and retiring resources.</summary>
    internal long StreamedDefaultAllocationBytes => _textureCache.StreamedDefaultAllocationBytes;

    /// <summary>Gets charged streamed UPLOAD allocation bytes until copy-fence retirement releases them.</summary>
    internal long StreamedUploadAllocationBytes => _textureCache.StreamedUploadAllocationBytes;

    /// <summary>Gets whether a resolved streamed upload is deferred by the live pressure hold.</summary>
    internal bool LiveUploadAdmissionBlocked => _textureCache.LiveUploadAdmissionBlocked;

    /// <summary>Gets actual upload/copy progress, excluding the held CPU dispatch queue.</summary>
    internal bool LiveUploadProgressPending => _textureCache.LiveUploadProgressPending;

    /// <summary>Tests the exact entry borrowed by a current demanded cell.</summary>
    /// <param name="entry">Borrowed diffuse or normal entry used by the cell.</param>
    /// <returns>Whether this exact entry has resolved work held by live admission.</returns>
    internal bool IsLiveAdmissionHeld(GpuTextureCache12.Entry? entry) => _textureCache.IsLiveAdmissionHeld(entry);

    /// <summary>Sets the world pass's streamed texture admission policy before dispatching uploads.</summary>
    /// <param name="enabled">True for adaptive live perspective frames, false for exact captures.</param>
    /// <param name="growthBlocked">Whether the existing pressure signal currently forbids growth.</param>
    internal void SetLiveMemoryAdmission(bool enabled, bool growthBlocked) =>
        _textureCache.SetLiveMemoryAdmission(enabled, growthBlocked);

    public void ResetFrameStats()
    {
        FrameCacheMisses = 0;
        // Self-measured frame duration → time-based dispatch pace (StreamingFrameBudgetScaler), so
        // terrain texture streaming keeps its throughput when the frame rate collapses under GPU
        // contention. Same pattern as ReferenceMeshCache12.ResetFrameStats.
        // Driven from a SMOOTHED frame time so one hitch cannot license the burst that sustains it.
        var now = Stopwatch.GetTimestamp();
        double scale;
        if (_lastFrameTimestamp == 0)
        {
            scale = 1.0;
        }
        else
        {
            _smoothedFrameSeconds = StreamingFrameBudgetScaler.SmoothFrameSeconds(
                _smoothedFrameSeconds,
                Stopwatch.GetElapsedTime(_lastFrameTimestamp, now).TotalSeconds);
            scale = StreamingFrameBudgetScaler.Scale(_smoothedFrameSeconds);
        }

        _lastFrameTimestamp = now;
        _textureCache.ResetFrameStats(scale);
    }

    /// <summary>
    ///     Resolves an LTEX FormID to its diffuse texture entry. Never returns null; falls
    ///     back to <see cref="EngineDefault" /> when the chain breaks. Result is cached
    ///     per <paramref name="ltexFormId" />.
    /// </summary>
    public GpuTextureCache12.Entry Resolve(uint ltexFormId)
    {
        if (_byLtex.TryGetValue(ltexFormId, out var cached)) return cached;
        FrameCacheMisses++;

        var path = LandscapeTexturePathResolver.ResolveDiffuse(ltexFormId, _ltexByFormId, _txstByFormId);
        if (path is null)
        {
            var fallback = EngineDefault;
            _byLtex[ltexFormId] = fallback;
            return fallback;
        }

        var entry = _textureCache.GetOrUpload(path);
        _byLtex[ltexFormId] = entry;
        return entry;
    }

    /// <summary>
    ///     Resolves an FNV LTEX FormID through TNAM to TXST slot 1 (TX01). A missing link/path returns
    ///     null so the terrain shader can use an exact flat tangent-space normal instead of inventing
    ///     a filename. Results, including misses, are cached per LTEX.
    /// </summary>
    public GpuTextureCache12.Entry? ResolveLandscapeNormal(uint ltexFormId)
    {
        if (!LandscapeNormalMappingEnabled) return null;
        if (_normalByLtex.TryGetValue(ltexFormId, out var cached)) return cached;
        FrameCacheMisses++;

        var path = LandscapeTexturePathResolver.ResolveNormal(ltexFormId, _ltexByFormId, _txstByFormId);
        var entry = path is null ? null : _textureCache.GetOrUpload(path, true);
        _normalByLtex[ltexFormId] = entry;
        return entry;
    }

    /// <summary>
    ///     Resolves an arbitrary texture path (e.g. a WATR NNAM noise/normal map) as a normal map
    ///     and returns its stable bindless SRV index, or <c>null</c> when no path is given. The
    ///     upload streams asynchronously through the same <see cref="GpuTextureCache12" /> as
    ///     terrain — the index is valid in the slot-4 bindless table immediately (pointing at the
    ///     flat-normal placeholder until the real texture lands). Used by the water renderer so it
    ///     samples the engine's actual NNAM perturbation instead of a procedural stand-in.
    /// </summary>
    public uint? ResolveNormalMapBindlessIndex(string? texturePath)
    {
        if (string.IsNullOrWhiteSpace(texturePath)) return null;
        return _textureCache.GetOrUpload(texturePath, true).BindlessIndex;
    }

    /// <summary>Retains an arbitrary texture in this resolver and exposes its actual readiness to bounded captures.</summary>
    internal GpuTextureCache12.Entry ResolveTexture(string texturePath, bool isNormalMap) =>
        _textureCache.GetOrUpload(texturePath, isNormalMap);

    /// <summary>
    ///     Uploads (once, keyed) a synthesized RGBA8 texture and returns its stable bindless index.
    ///     Used for the Oblivion water-surface animation frames the engine generates at runtime
    ///     (retail ships no <c>water00-31.dds</c>) — see <c>OblivionWaterSurfaceSynthesizer</c>.
    /// </summary>
    public uint GetOrCreateSyntheticBindlessIndex(
        string key,
        int width,
        int height,
        byte[] rgba,
        bool generateMips = true)
    {
        return _textureCache.GetOrCreateSynthetic(key, width, height, rgba, generateMips).BindlessIndex;
    }

    /// <summary>
    ///     Resolves an arbitrary diffuse texture path (e.g. the CLMT sun texture or a fixed sky texture
    ///     like <c>textures\sky\sun.dds</c>) to its stable bindless SRV index, or <c>null</c> when no
    ///     path is given. Streams through the same <see cref="GpuTextureCache12" /> as terrain (the
    ///     index is valid in the slot-4 bindless table immediately, pointing at a placeholder until the
    ///     real texture lands). Used by the sky-billboard renderer for the sun / moon textures.
    /// </summary>
    public uint? ResolveDiffuseBindlessIndex(string? texturePath)
    {
        if (string.IsNullOrWhiteSpace(texturePath)) return null;
        return _textureCache.GetOrUpload(texturePath).BindlessIndex;
    }

    /// <summary>
    ///     Whether <paramref name="texturePath" /> exists in the loaded texture archives / loose files,
    ///     without uploading it. Lets the sky resolver probe the loaded game's own assets (e.g. its moon
    ///     texture) so nothing is shown that the game doesn't actually ship — no per-game path table.
    /// </summary>
    public bool TextureExists(string? texturePath)
    {
        return !string.IsNullOrWhiteSpace(texturePath) && _textureResolver.Exists(texturePath);
    }

    /// <summary>
    ///     The stored top-level width of <paramref name="texturePath" />, decoded through the resolver the cache streams
    ///     from (its decode cache keeps the payload for the upload); null when the texture does not resolve or cannot
    ///     be read. Morrowind's sea lattice needs frame 00's width (MorrowindSeaLattice).
    /// </summary>
    internal int? TryGetStoredWidth(string texturePath)
    {
        try
        {
            return _textureResolver.GetTexture(texturePath) is { Width: > 0 } payload ? payload.Width : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                       NotSupportedException)
        {
            return null;
        }
    }
}
