using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Resolves and caches GPU-ready texture payloads (BSA read + DDX→DDS transcode + BCn parse).
///     The cache is a <see cref="ConcurrentLazyCache{TKey,TValue}" /> (single-flight per path,
///     negative caching, faulted-entry retry) registered with the <see cref="ResourceRegistry" />;
///     decoded payloads are explicitly <see cref="Release" />d after GPU upload, so steady-state
///     CPU bytes stay near zero while negatives keep missing textures from being re-searched.
/// </summary>
internal sealed class NifGpuTextureResolver : IDisposable
{
    /// <summary>
    ///     Cache-key suffix requesting an ALPHA-WEIGHTED mip rebuild of the texture (foliage/leaf
    ///     atlases whose shipped mips average leaf color with the atlas background — see
    ///     <see cref="AlphaWeightedMipChainBuilder" />). Appended to the texture path by the consumer
    ///     (e.g. <c>"textures\trees\leaves\x.dds" + LeafAtlasMipsSuffix</c>) so the variant keys its own
    ///     cache entries end-to-end (resolver cache, GPU texture cache); the suffix is stripped here
    ///     before the archive lookup.
    /// </summary>
    internal const string LeafAtlasMipsSuffix = "|leafmips";

    /// <summary>
    ///     RGBA fallback decodes that produce more than this many bytes (mip 0 + chain) are
    ///     logged at warning level. The uncompressed fallback path allocates <c>w*h*4</c> per
    ///     mip — a 4096² fallback is ~85 MB and a confirmed render-thread upload spike source
    ///     (it exceeds the per-frame texture upload budget on its own). Surfacing it makes the
    ///     spike attributable instead of an unexplained frame stall.
    /// </summary>
    private const long LargeRgbaFallbackWarnBytes = 16L * 1024L * 1024L;

    private static readonly Logger Log = Logger.Instance;

    private readonly ConcurrentLazyCache<string, GpuTexturePayload> _cache;
    private readonly IReadOnlyDictionary<string, DecodedTexture>? _generatedTextures;
    private readonly Func<string, GpuTexturePayload?>? _loadTextureOverride;
    private readonly List<INifTextureSource> _sources;
    private readonly OblivionXboxTextureSetLookup _textureSets = new();
    internal AssetSelectionSession? AssetSelection { get; }
    private readonly AssetDependencyCache _dependencies = new();
    private int _unstatedReads;

    /// <summary>False after a resolver failure or an unreceipted external payload; generated scene textures are stated by composition.</summary>
    internal bool HasCompleteReadReceipts => AssetSelection is not null && Volatile.Read(ref _unstatedReads) == 0;

    internal NifGpuTextureResolver(AssetSourcePlan plan)
    {
        var source = new SelectedAssetTextureSource(plan);
        AssetSelection = source.Selection;
        _sources = [source];
        _cache = CreateCache().RegisterWith(ResourceRegistry.Instance);
    }

    internal NifGpuTextureResolver(AssetSourcePlan plan, IReadOnlyDictionary<string, DecodedTexture> generatedTextures)
        : this(plan) => _generatedTextures = generatedTextures;

    public NifGpuTextureResolver(params string[] textureSourcePaths)
    {
        _sources = NifTextureArchiveSourceFactory.Create(textureSourcePaths);
        _cache = CreateCache().RegisterWith(ResourceRegistry.Instance);
    }

    /// <summary>
    ///     Creates a resolver for a native viewer scene. Scene-generated RGBA textures (FaceGen/EGT
    ///     composites) take precedence over archives, while all authored material and texture paths
    ///     continue through the normal source set and cache pipeline.
    /// </summary>
    internal NifGpuTextureResolver(
        IReadOnlyList<string> textureSourcePaths,
        IReadOnlyDictionary<string, DecodedTexture> generatedTextures)
        : this(textureSourcePaths.ToArray())
    {
        ArgumentNullException.ThrowIfNull(generatedTextures);
        _generatedTextures = generatedTextures;
    }

    internal NifGpuTextureResolver(Func<string, GpuTexturePayload?> loadTexture)
    {
        _sources = [];
        _loadTextureOverride = loadTexture ?? throw new ArgumentNullException(nameof(loadTexture));
        _cache = CreateCache(); // test instances stay out of the global registry
    }

    public int CacheHits => (int)_cache.Hits;

    public int CacheMisses => (int)_cache.Misses;
    internal int CacheEntryCount => _cache.Count;

    public void Dispose()
    {
        _cache.Dispose();
        foreach (var source in _sources)
        {
            source.Dispose();
        }
    }

    /// <summary>
    ///     Resolves a texture path to a GPU payload, normalizing the path and caching the decoded result.
    ///     Trailing leaf-mip and Starfield material-slot markers survive as part of the cache key but
    ///     are stripped for path normalization and source lookup.
    /// </summary>
    public GpuTexturePayload? GetTexture(string texturePath) => GetTextureLevel(texturePath, level: 0);

    /// <summary>
    ///     <see cref="GetTexture" /> for a viewer far enough away to ask for a level of
    ///     <see cref="Fallout4TextureDegradePolicy" />. The payload leaves out at most that level's mips: an archive gives
    ///     up whole chunks only, and any other source gives the whole file. It belongs to the caller alone and is not
    ///     cached here.
    /// </summary>
    internal GpuTexturePayload? GetTextureLevel(string texturePath, int level)
    {
        try
        {
            var key = texturePath != AssetCacheIdentity.PathOf(texturePath)
                ? texturePath : GetCacheKey(texturePath);
            var payload = level > 0 && AssetSelection is not null ? LoadRecorded(key, level) : _cache.GetOrCreate(key);
            if (AssetSelection is not null &&
                (payload is null || key != GetCacheKey(AssetCacheIdentity.PathOf(key)))) _cache.Evict(key);
            // A cached decode performs no read. Replay its original inputs into any enclosing tile capture.
            var receipts = payload?.AssetReadReceipts ?? _dependencies.Recall(AssetCacheIdentity.PathOf(key));
            AssetSelection?.ObserveCached(receipts);
            var sourcePath = SplitVariantKey(NormalizeKey(AssetCacheIdentity.PathOf(key))).SourcePath;
            if (receipts.Count == 0 && _generatedTextures?.ContainsKey(sourcePath) != true ||
                payload is not null && (payload.Width <= 0 || payload.Height <= 0 || payload.MipCount <= 0))
            {
                Interlocked.Exchange(ref _unstatedReads, 1);
            }
            return payload;
        }
        catch
        {
            // The existing resolve queue turns this into an unavailable texture. Such transient pixels must not persist.
            Interlocked.Exchange(ref _unstatedReads, 1);
            throw;
        }
    }

    /// <summary>
    ///     Normalizes the path portion of a texture cache key, preserving the leaf-mip and
    ///     Starfield material-slot variant markers outside the normalization.
    ///     <paramref name="freshness" /> is how recent the selection's stat probes must be:
    ///     <see cref="GpuTextureCache12.GetOrUpload" /> asks for <see cref="AssetProbeFreshness.Recent" />,
    ///     while <see cref="GetTexture" /> and <see cref="Release" /> keep the default.
    /// </summary>
    internal string GetCacheKey(string path, AssetProbeFreshness freshness = AssetProbeFreshness.Current)
    {
        var normalized = NormalizeKey(AssetCacheIdentity.PathOf(path));
        var source = SplitVariantKey(normalized).SourcePath;
        if (_generatedTextures?.ContainsKey(source) == true) return normalized;
        return _dependencies.Qualify(AssetSelection, normalized, source, freshness);
    }

    internal static string NormalizeKey(string texturePath)
    {
        var variants = SplitVariantKey(texturePath);
        var normalized = NifTexturePathUtility.Normalize(variants.SourcePath);
        if (variants.StarfieldNormalMap)
        {
            normalized = string.Concat(normalized, MaterialTexturePathResolver.StarfieldNormalMapSuffix);
        }
        else if (variants.StarfieldOpacityMap)
        {
            normalized = string.Concat(normalized, MaterialTexturePathResolver.StarfieldOpacityMapSuffix);
        }

        return variants.LeafAtlasMips
            ? string.Concat(normalized, LeafAtlasMipsSuffix)
            : normalized;
    }

    private static (
        string SourcePath,
        bool LeafAtlasMips,
        bool StarfieldNormalMap,
        bool StarfieldOpacityMap) SplitVariantKey(
            string texturePath)
    {
        var sourcePath = texturePath;
        var leafAtlasMips = false;
        var starfieldNormalMap = false;
        var starfieldOpacityMap = false;

        // Parse from the outside inward so the helper remains deterministic if variant markers are
        // ever composed. Production currently uses leaf mips only for diffuse atlases and the
        // Starfield marker only for .mat normal slots.
        if (sourcePath.EndsWith(LeafAtlasMipsSuffix, StringComparison.OrdinalIgnoreCase))
        {
            sourcePath = sourcePath[..^LeafAtlasMipsSuffix.Length];
            leafAtlasMips = true;
        }

        if (MaterialTexturePathResolver.TrySplitStarfieldNormalMapRequest(sourcePath, out var materialPath))
        {
            sourcePath = materialPath;
            starfieldNormalMap = true;
        }
        else if (MaterialTexturePathResolver.TrySplitStarfieldOpacityMapRequest(
                     sourcePath,
                     out var opacityMaterialPath))
        {
            sourcePath = opacityMaterialPath;
            starfieldOpacityMap = true;
        }

        return (sourcePath, leafAtlasMips, starfieldNormalMap, starfieldOpacityMap);
    }

    /// <summary>
    ///     Whether <paramref name="texturePath" /> is present in any backing source (archive index or
    ///     loose file), WITHOUT decoding it. A cheap load-time probe of the loaded game's own assets —
    ///     e.g. to decide whether to show a moon and which moon texture the game ships — so a texture is
    ///     never applied unless it actually exists. Mirrors the load path's .dds extension fallback.
    /// </summary>
    public bool Exists(string texturePath)
    {
        if (string.IsNullOrWhiteSpace(texturePath))
        {
            return false;
        }

        var normalized = NifTexturePathUtility.Normalize(texturePath);
        if (ExistsInAnySource(normalized))
        {
            return true;
        }

        return NifTexturePathUtility.TrySwapToDdsExtension(normalized, out var ddsSwapped) &&
               ExistsInAnySource(ddsSwapped);
    }

    private bool ExistsInAnySource(string normalizedPath)
    {
        foreach (var source in _sources)
        {
            if (source.Exists(normalizedPath))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Drops the cached decoded payload for <paramref name="texturePath" /> once it has been
    ///     uploaded to the GPU. The CPU-side mip <c>byte[]</c>s are dead weight after upload — the
    ///     texture lives on the GPU and the consumer (<see cref="GpuTextureCache12" />) caches the
    ///     resident SRV, so the path is never re-requested. Without this, every streamed texture's
    ///     decoded bytes accumulate in managed memory (thousands of textures → multi-GB heap → GC
    ///     stalls). Negative (null = not-found) entries are kept so a missing texture isn't
    ///     re-searched across the BSAs. Thread-safe.
    /// </summary>
    public void Release(string texturePath)
    {
        _cache.Release(texturePath != AssetCacheIdentity.PathOf(texturePath) ? texturePath : GetCacheKey(texturePath));
    }

    private ConcurrentLazyCache<string, GpuTexturePayload> CreateCache()
    {
        return new ConcurrentLazyCache<string, GpuTexturePayload>(
            nameof(NifGpuTextureResolver),
            ResourceCategory.CpuCache,
            path => LoadRecorded(path, level: 0),
            static payload => payload.RetainedByteSize,
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Loads a texture and attaches the receipts of every read it took.</summary>
    private GpuTexturePayload? LoadRecorded(string path, int level)
    {
        using var scope = AssetSelection?.CaptureReads();
        var payload = LoadTexture(path, level);
        if (scope is null) return payload;
        var receipts = scope.Receipts;
        _dependencies.Remember(AssetCacheIdentity.PathOf(path), receipts);
        return payload is not null ? payload with { AssetReadReceipts = receipts } : null;
    }

    private GpuTexturePayload? LoadTexture(string path, int level = 0)
    {
        path = AssetCacheIdentity.PathOf(path);
        if (string.Equals(path, OblivionEyeCubePayload.RequestPath, StringComparison.OrdinalIgnoreCase))
        {
            // Resolve the original through the usual archive path, but keep the cube under a
            // separate in-memory key. This avoids changing ordinary 2D users.
            return OblivionEyeCubePayload.Create(LoadTexture(OblivionEyeCubePayload.SourcePath));
        }

        // Variant markers are part of the cache key (distinct resolver/GPU entries) but not of the
        // archive/material path. The Starfield marker also selects CDB slot 1 rather than slot 0.
        var variants = SplitVariantKey(path);
        var sourcePath = variants.SourcePath;

        // Runtime-composited actor textures are authoritative for their canonical path, so they are
        // checked before any source is read.
        if (_generatedTextures is not null &&
            _generatedTextures.TryGetValue(NifTexturePathUtility.Normalize(sourcePath), out var generated))
        {
            return GpuTexturePayload.FromRgba(generated);
        }

        if (_loadTextureOverride is not null)
        {
            return _loadTextureOverride(sourcePath);
        }

        return LoadTextureUncached(
            sourcePath,
            variants.LeafAtlasMips,
            variants.StarfieldNormalMap,
            variants.StarfieldOpacityMap,
            variants.LeafAtlasMips ? 0 : level); // A leaf atlas builds its mips from the largest one.
    }

    /// <summary>
    ///     See <see cref="MaterialTexturePathResolver.IsStarfieldNoDrawMaterial" /> — true when the
    ///     material exists but resolves no albedo in any form, so its shape should be skipped rather
    ///     than drawn with the white fallback.
    /// </summary>
    internal bool IsStarfieldNoDrawMaterial(string materialPath)
    {
        return MaterialTexturePathResolver.IsStarfieldNoDrawMaterial(materialPath, _sources);
    }

    /// <summary>
    ///     Holds one Starfield material database for the calling thread's operation, so its lookups do not check every
    ///     mount each time. See <see cref="MaterialTexturePathResolver.PinMaterialDatabase" />.
    /// </summary>
    /// <returns>The pin to dispose when the operation ends; null without sources or inside an enclosing pin.</returns>
    internal IDisposable? PinStarfieldMaterialDatabase()
    {
        return _sources.Count == 0 ? null : MaterialTexturePathResolver.PinMaterialDatabase(_sources);
    }

    /// <summary>
    ///     True when a role-qualified Starfield normal request names a material with no authored
    ///     normal slot. That is a legitimate flat-normal fallback, not a missing archive asset. A
    ///     slot that names a texture which then fails to load returns false so the real asset failure
    ///     remains visible in diagnostics.
    /// </summary>
    internal bool IsUnauthoredStarfieldNormalMap(string requestPath)
    {
        return MaterialTexturePathResolver.TrySplitStarfieldNormalMapRequest(
                   requestPath,
                   out var materialPath) &&
               !MaterialTexturePathResolver.ResolveStarfieldSlot(
                   materialPath,
                   _sources,
                   true).IsResolved;
    }

    /// <summary>
    ///     A 1×1 RGBA8 texture of <paramref name="rgba" /> (R in the low byte), for a material slot
    ///     that declares a flat colour instead of an image.
    /// </summary>
    private static GpuTexturePayload SolidColorPayload(uint rgba)
    {
        byte[] pixel =
        [
            (byte)(rgba & 0xFF),
            (byte)((rgba >> 8) & 0xFF),
            (byte)((rgba >> 16) & 0xFF),
            (byte)((rgba >> 24) & 0xFF)
        ];

        return new GpuTexturePayload(
            GpuTexturePayloadFormat.Rgba8, 1, 1, [new GpuTextureMipPayload(1, 1, pixel)]);
    }

    private GpuTexturePayload? LoadTextureUncached(
        string path,
        bool leafAtlasMips = false,
        bool starfieldNormalMap = false,
        bool starfieldOpacityMap = false,
        int level = 0)
    {
        // Fallout 4 / Fallout 76 shapes point at a .bgsm/.bgem material under materials\ instead of an
        // inline texture set; the material's diffuse path is the real texture. The CPU NifTextureResolver
        // already follows this — without the same branch here every FO4/FO76 shape in the D3D12 worldspace
        // viewer resolves no diffuse (the material file fails to decode as a DDS) and renders white.
        if (path.EndsWith(".bgsm", StringComparison.Ordinal) || path.EndsWith(".bgem", StringComparison.Ordinal))
        {
            var materialDiffuse = MaterialTexturePathResolver.ResolveDiffuseTexturePath(path, _sources);
            return materialDiffuse is null ? null : TryLoadFromSources(materialDiffuse, leafAtlasMips, level: level);
        }

        // Starfield: the same indirection, but the material lives in the compiled database rather
        // than as its own file. One branch serves BOTH halves of the renderer — a mesh shader's Name
        // and a landscape LTEX's BNAM arrive here as the same kind of .mat path. (Materials that
        // resolve NO albedo at all are skipped before this point — see IsStarfieldNoDrawMaterial.)
        if (MaterialTexturePathResolver.IsStarfieldMaterialPath(path))
        {
            var slot = starfieldOpacityMap
                ? MaterialTexturePathResolver.ResolveStarfieldOpacitySlot(path, _sources)
                : MaterialTexturePathResolver.ResolveStarfieldSlot(
                    path,
                    _sources,
                    starfieldNormalMap);
            if (slot.TexturePath is { Length: > 0 } starfieldTexture)
            {
                return TryLoadFromSources(starfieldTexture, leafAtlasMips);
            }

            // No image for this slot, but the material declared a flat colour for it. Uploading a 1×1
            // of that colour is what the engine effectively draws; returning null here would leave the
            // shape on the white-pixel fallback instead of its authored plastic/paint colour.
            return slot.ReplacementRgba is { } rgba ? SolidColorPayload(rgba) : null;
        }

        // A name ending .tga or .bmp, in every game (this resolver has no game; these are Morrowind's authoring names):
        // the .dds spelling first and, only when no .dds spelling exists, the stored file in ONE read, decoded as a DDS
        // or, when it is none, as the TGA or BMP its name and content agree on (DecodeAuthoredImage). This is
        // Morrowind's rule as BMT reads it (NifModelTextureSource.MorrowindDdsRule: Morrowind.exe's ResolveFile
        // 0x47a960 swaps to .dds first and retries as stored; the order is the confirmed part of a partial verdict, a
        // stated approximation), choosing by existence: a .dds spelling that exists but draws nothing (ambiguous,
        // unreadable, undecodable) is not passed over. Before CS-TGA-TEXTURES the stored file was tried first but only
        // a DDS decoded. Every request that drew then draws the same now unless DDS bytes are stored under its .tga or
        // .bmp name: (a) a .dds of the same stem that decodes now wins, (b) one that exists but draws nothing now
        // leaves the request undrawn, (c) a TGA or BMP of the name in an earlier source now wins over the DDS bytes in
        // a later one. None of the 10,473 loose .tga and .bmp files under Sample\Builds starts with "DDS " (2026-11-29;
        // archive entries not scanned). Requests that drew nothing may now draw: the stored TGA or BMP, or the .dds
        // beside an ambiguous stored name. One read matters: a stored read that failed to decode and a second read of
        // the same file would leave an unavailable receipt, and a model tile is stored only when every receipt can be
        // stated. Every other extension keeps the stored-first, any-extension rule below (owner call 7.4).
        if (NifTexturePathUtility.TrySwapTes3TextureExtension(path, out var compiledSpelling))
        {
            var compiled = TryLoadFromSources(compiledSpelling, leafAtlasMips);
            if (compiled is not null)
            {
                return compiled;
            }

            var compiledExists = AssetSelection is not null
                ? AssetSelection.Probe(compiledSpelling).Status != AssetSelectionStatus.Missing
                : ExistsInAnySource(compiledSpelling);
            if (compiledExists)
            {
                return null;
            }

            return TryLoadFromSources(path, leafAtlasMips, authoredImage: true);
        }

        var texture = TryLoadFromSources(path, leafAtlasMips, level: level);
        if (texture != null)
        {
            return texture;
        }
        if (AssetSelection?.Probe(path).Status == AssetSelectionStatus.Ambiguous) return null;

        // Older NIFs (Morrowind, some Oblivion) reference textures by their authoring extension
        // (.tga / .bmp) while archives store the compiled .dds — fall back to the .dds variant.
        if (NifTexturePathUtility.TrySwapToDdsExtension(path, out var ddsSwapped))
        {
            texture = TryLoadFromSources(ddsSwapped, leafAtlasMips);
            if (texture != null)
            {
                return texture;
            }
        }

        if (!path.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var ddxPath = string.Concat(path.AsSpan(0, path.Length - 4), ".ddx");
        // Oblivion on Xbox 360 keeps x_n.dds, x_g.dds and the variants of x.dds inside the set x.ddx (XDDC).
        return TryLoadFromSources(ddxPath, leafAtlasMips) ?? TryLoadTextureSetMember(path, leafAtlasMips);
    }

    /// <summary>
    ///     The texture an Oblivion Xbox 360 texture set (XDDC) holds for a PC name no source holds under that name or
    ///     its <c>.ddx</c> spelling (<see cref="OblivionXboxTextureNames.SetCandidates" />, the CPU resolver's
    ///     <see cref="NifTextureLoader.TryLoadTextureSetMember" /> rule). A candidate container is read only when the
    ///     selection's probe (which records no receipt) finds it, or a source's index or stat holds it, so a game with
    ///     no <c>.ddx</c> pays no read and no receipt here, and a Fallout console build stops after its first read
    ///     (<see cref="OblivionXboxTextureSetLookup" />). A container that is read is read once, as raw bytes, through
    ///     the same selection or sources as every other request, so its receipt joins the request's and a container
    ///     that is no set, or a set without the member, is a stated read, never an unavailable one. The member it
    ///     rebuilds is decoded as the DDS it is under the request's own path, so the Fallout Xbox 360 <c>_s</c> fold,
    ///     which keys on a <c>.ddx</c> path, never applies. Null when no candidate's container holds the member.
    /// </summary>
    /// <param name="path">The requested <c>.dds</c> path.</param>
    /// <param name="leafAtlasMips">Whether the request asked for the alpha-weighted chain.</param>
    /// <returns>The payload, or null.</returns>
    private GpuTexturePayload? TryLoadTextureSetMember(string path, bool leafAtlasMips)
    {
        if (_textureSets.IsClosed)
        {
            return null;
        }

        foreach (var candidate in OblivionXboxTextureNames.SetCandidates(path))
        {
            if (AssetSelection is not null)
            {
                if (AssetSelection.Probe(candidate.ContainerPath).Status == AssetSelectionStatus.Missing ||
                    AssetSelection.Read(candidate.ContainerPath).Value is not { } selected)
                {
                    continue;
                }

                _textureSets.Observe(selected);
                if (_textureSets.IsClosed)
                {
                    return null;
                }

                if (DecodeTextureSetMember(selected, candidate.Member, path, leafAtlasMips) is { } payload)
                {
                    return payload;
                }

                continue;
            }

            foreach (var source in _sources)
            {
                if (!source.Exists(candidate.ContainerPath) ||
                    source.TryLoadRaw(candidate.ContainerPath) is not { } rawData)
                {
                    continue;
                }

                _textureSets.Observe(rawData);
                if (_textureSets.IsClosed)
                {
                    return null;
                }

                if (DecodeTextureSetMember(rawData, candidate.Member, path, leafAtlasMips) is { } fromSource)
                {
                    return fromSource;
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     The member of a set rebuilt and decoded under the request's path; null when the bytes hold none.
    /// </summary>
    private GpuTexturePayload? DecodeTextureSetMember(byte[] container, OblivionXboxTextureMember member, string path,
        bool leafAtlasMips)
    {
        return OblivionXboxTextureContainer.IsSet(container) &&
               OblivionXboxTextureContainer.TryRebuild(container, member, out var dds, out _)
            ? DecodeRawTexture(dds, path, leafAtlasMips)
            : null;
    }

    private GpuTexturePayload? TryLoadFromSources(string path, bool leafAtlasMips = false, bool authoredImage = false,
        int level = 0)
    {
        if (AssetSelection is not null)
        {
            // Whether the stored format is block compressed is not known yet; the rule for one that is omits no more.
            TextureMipOmission? omission = level <= 0
                ? null
                : (width, height, mipCount) => Fallout4TextureDegradePolicy.ApplicableLevel(
                    level, width, height, mipCount, blockCompressed: true);
            return AssetSelection.ReadTexture(path, omission, read =>
            {
                var payload = DecodeRawTexture(read.Bytes, path, leafAtlasMips, authoredImage);
                return read.OmittedMips == 0 || payload is null
                    ? payload
                    : payload with { OmittedMips = read.OmittedMips, FileSize = (read.Width, read.Height) };
            }).Value;
        }

        foreach (var source in _sources)
        {
            var rawData = source.TryLoadRaw(path);
            if (rawData is null)
            {
                continue;
            }

            var texture = DecodeRawTexture(rawData, path, leafAtlasMips, authoredImage);
            if (texture is not null)
            {
                return texture;
            }
        }

        return null;
    }

    private byte[]? TryLoadRawFromSources(string path)
    {
        foreach (var source in _sources)
        {
            if (source.TryLoadRaw(path) is { } rawData)
            {
                return rawData;
            }
        }

        return null;
    }

    private GpuTexturePayload? DecodeRawTexture(byte[] rawData, string path, bool leafAtlasMips = false,
        bool authoredImage = false)
    {
        string? pairStatus = null;
        var ddsData = NifTextureLoader.ConvertDdxNormalPairIfNeeded(
            rawData, path, TryLoadRawFromSources, status => pairStatus = status);
        // Whether the file stores sRGB texels (B23): read from the DX10 header, never from the name. Every payload
        // below carries it; only a drawn Starfield layer stack reads it, so no format or SRV changes.
        var storedSrgb = DdsStoredColorEncoding.IsStoredSrgb(ddsData);

        // Leaf atlases skip the BCn pass-through: their shipped mips average foliage color with the
        // atlas background (white for the Oblivion dogwood/maple composites), which washes distant
        // canopies toward the background color. Decode to RGBA and rebuild the chain alpha-weighted.
        if (leafAtlasMips)
        {
            var leafDecoded = DdsTextureDecoder.Decode(ddsData);
            if (leafDecoded is not null)
            {
                var rebuilt = new DecodedTexture
                {
                    MipLevels = AlphaWeightedMipChainBuilder.Build(
                        leafDecoded.Pixels, leafDecoded.Width, leafDecoded.Height)
                };
                return GpuTexturePayload.FromRgba(rebuilt) with { Derivation = pairStatus, StoredSrgb = storedSrgb };
            }
            // Undecodable as RGBA → fall through to the standard path (better polluted mips than none).
        }

        // Source reads return private arrays, as does DDX conversion. Keep their encoded storage
        // through upload instead of copying every mip; parsing never changes the receipt bytes.
        var compressed = DdsGpuTexturePayloadParser.ParseOwned(ddsData);
        if (compressed is not null)
        {
            return compressed with { Derivation = pairStatus, StoredSrgb = storedSrgb };
        }

        var decoded = DdsTextureDecoder.Decode(ddsData);
        if (decoded is null)
        {
            return authoredImage ? DecodeAuthoredImage(rawData, path, leafAtlasMips) : null;
        }

        var payload = GpuTexturePayload.FromRgba(decoded) with { Derivation = pairStatus, StoredSrgb = storedSrgb };
        // BCn parse failed → uncompressed RGBA fallback. This is the slow/large branch: it both
        // costs a full CPU decode here and produces a 4× larger upload than a BCn payload. Large
        // ones are a known per-frame upload spike, so make them visible in the log.
        if (payload.ByteSize >= LargeRgbaFallbackWarnBytes)
        {
            Log.Warn(
                "NifGpuTextureResolver: large uncompressed RGBA fallback for '{0}' ({1}x{2}, {3:N0} bytes). " +
                "BCn parse failed for this DDS/DDX; consider re-checking the source format.",
                path, payload.Width, payload.Height, payload.ByteSize);
        }

        return payload;
    }

    /// <summary>
    ///     The stored image of a .tga or .bmp request with no .dds spelling (CS-TGA-TEXTURES; each Elder Scrolls
    ///     Construction Set disc ships 5,798 loose meshes with 2,158 .tga and 1,752 .bmp files in Data Files\Textures
    ///     and no .dds anywhere): <see cref="StandardImageDecoder" />'s RGBA (rows top first, straight alpha, opaque
    ///     without an alpha channel), level 0 exactly the file's pixels. The smaller levels are built here by a 2 x 2
    ///     box filter (<see cref="DecodedTexture.BuildMipChain" />), alpha-weighted for a leaf atlas: an engine builds
    ///     the chain of a texture it loads from a TGA or BMP itself, and how was not read, so those levels are an
    ///     approximation.
    /// </summary>
    /// <param name="rawData">The stored file's bytes.</param>
    /// <param name="path">Its request path; only the extension is read.</param>
    /// <param name="leafAtlasMips">Whether the request asked for the alpha-weighted chain.</param>
    /// <returns>
    ///     An RGBA payload whose <see cref="GpuTexturePayload.Derivation" /> names the format, or null when the bytes
    ///     are not the TGA or BMP the name says, or the image is over <see cref="StandardImageDecoder.MaximumEdge" />
    ///     pixels on an edge.
    /// </returns>
    internal static GpuTexturePayload? DecodeAuthoredImage(byte[] rawData, string path, bool leafAtlasMips = false)
    {
        ArgumentNullException.ThrowIfNull(rawData);
        ArgumentNullException.ThrowIfNull(path);
        var format = StandardImageDecoder.FormatName(rawData, path);
        if (format is not ("TGA" or "BMP"))
        {
            return null;
        }

        DecodedTexture image;
        try
        {
            image = StandardImageDecoder.Decode(rawData, path);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        var level = image.GetMipLevel(0);
        var levels = leafAtlasMips
            ? AlphaWeightedMipChainBuilder.Build(level.Pixels, level.Width, level.Height)
            : DecodedTexture.BuildMipChain(level.Pixels, level.Width, level.Height);
        return GpuTexturePayload.FromRgba(new DecodedTexture { MipLevels = levels }) with
        {
            Derivation = "authored-image:" + format
        };
    }
}
