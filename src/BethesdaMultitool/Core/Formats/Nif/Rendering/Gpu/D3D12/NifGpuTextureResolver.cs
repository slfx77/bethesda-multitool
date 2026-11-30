using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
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
    ///     cache entries end-to-end (resolver cache, persistent disk cache, GPU texture cache); the
    ///     suffix is stripped here before the archive lookup.
    /// </summary>
    internal const string LeafAtlasMipsSuffix = "|leafmips";

    // Persistent-cache revision scoped to the normal maps whose Xbox 360 `_s.ddx` companion is
    // now folded into DXT5 alpha. A global DecoderVersion bump would throw away every warm diffuse,
    // sky, water, and material texture even though their decoded bytes are unchanged.
    private const string XboxNormalSpecularCacheRevision = "|x360-normal-spec-v1";

    // Older opacity-role entries may cache a miss from an unnormalized Data\Textures path.
    // Invalidate only that role; diffuse, normal and other texture payloads keep their keys.
    private const string StarfieldOpacityPathCacheRevision = "|sf-opacity-path-v1";

    // Persistent-cache revision scoped to the requests that can resolve through a `.ddx` entry (a `.ddx` request, or a
    // `.dds` request with its `.ddx` spelling in a source). Until PS3-3PZO a New Vegas PS3 3PZO container there
    // decoded to nothing and the negative was stored. The key is formed before any byte is read, so the Xbox 360
    // `.ddx` entries (bytes and decode unchanged) are decoded once more too; every request with no `.ddx` spelling in
    // its source set keeps its key and its warm entry.
    internal const string DdxSpellingCacheRevision = "|ddx-3pzo-v1";

    // Persistent-cache revision scoped to the requests named .tga or .bmp whose stored file exists in a source. Until
    // CS-TGA-TEXTURES such a request whose .dds spelling was missing decoded to nothing (a TGA or BMP is not a DDS) and
    // the negative was stored; it now decodes the stored image (DecodeAuthoredImage). Every request with no stored TGA
    // or BMP in its source set (retail Morrowind's archives hold only the .dds spellings) keeps its key and its entry.
    internal const string AuthoredImageCacheRevision = "|tga-bmp-v1";

    // Persistent-cache revision appended after AuthoredImageCacheRevision to the requests named .tga whose stored file
    // exists in a source. Until TGA-IDFIELD a TGA with an image ID field decoded with the field read as pixels (see
    // WithoutTgaImageId in StandardImageDecoder), so a stored payload of one of the Construction Set's 75 such files
    // holds the wrong colors. The key is formed before any byte is read, so every stored TGA's entry is decoded once
    // more (those without an ID field decode as before). A .bmp request keeps its key and its warm entry: a BMP
    // decodes as it did, since the change reaches only the bytes StandardImageDecoder hands ImageMagick for a TGA.
    internal const string TgaImageIdCacheRevision = "|tga-id-v1";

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
    private readonly ReferenceDecodedTextureDiskCache12? _persistentCache;
    private readonly List<INifTextureSource> _sources;
    private readonly string _sourceSetIdentity;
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
        _sourceSetIdentity = plan.Identity;
        // This contract records actual read/fallback provenance. The existing persistent cache
        // stores only pixels, so keep its per-session bounded cache until receipts are persisted too.
        _persistentCache = null;
        _cache = CreateCache().RegisterWith(ResourceRegistry.Instance);
    }

    internal NifGpuTextureResolver(AssetSourcePlan plan, IReadOnlyDictionary<string, DecodedTexture> generatedTextures)
        : this(plan) => _generatedTextures = generatedTextures;

    public NifGpuTextureResolver(params string[] textureSourcePaths)
    {
        _sources = NifTextureArchiveSourceFactory.Create(textureSourcePaths);
        _sourceSetIdentity = ScopeStarfieldSrgbRevision(BuildSourceSetIdentity(textureSourcePaths),
            ExistsExactlyInAnySource(@"materials\materialsbeta.cdb"));
        _persistentCache = ReferenceDecodedTextureDiskCache12.CreateFromEnvironment();
        _cache = CreateCache().RegisterWith(ResourceRegistry.Instance);
    }

    /// <summary>
    ///     Creates a resolver for a native viewer scene. Scene-generated RGBA textures (FaceGen/EGT
    ///     composites) take precedence over archives and deliberately bypass the persistent decoded
    ///     cache, while all authored material and texture paths continue through the normal source
    ///     set and cache pipeline.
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
        _sourceSetIdentity = "test";
        _persistentCache = null;
        _loadTextureOverride = loadTexture ?? throw new ArgumentNullException(nameof(loadTexture));
        _cache = CreateCache(); // test instances stay out of the global registry
    }

    public int CacheHits => (int)_cache.Hits;

    public int CacheMisses => (int)_cache.Misses;
    internal int CacheEntryCount => _cache.Count;

    /// <summary>The source-set identity that keys persistent entries (tests read the stored-sRGB scope).</summary>
    internal string SourceSetIdentity => _sourceSetIdentity;

    public void Dispose()
    {
        _cache.Dispose();
        _persistentCache?.LogStatistics();
        foreach (var source in _sources)
        {
            source.Dispose();
        }
    }

    /// <summary>
    ///     Stable identity for the texture source set — each source path plus its length and
    ///     last-write time (for files) so the persistent texture cache invalidates wholesale when any
    ///     BSA/loose source changes. Combined with the requested path to key a cached decode.
    /// </summary>
    private static string BuildSourceSetIdentity(string[] textureSourcePaths)
    {
        var builder = new StringBuilder(256);
        builder.Append("decoder=").Append(ReferenceDecodedTextureDiskCache12.DecoderVersion).Append('\n');
        foreach (var path in textureSourcePaths)
        {
            builder.Append(path).Append('|');
            try
            {
                if (File.Exists(path))
                {
                    var info = new FileInfo(path);
                    builder.Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks);
                }
                else if (Directory.Exists(path))
                {
                    builder.Append("dir|").Append(new DirectoryInfo(path).LastWriteTimeUtc.Ticks);
                }
                else
                {
                    builder.Append("missing");
                }
            }
            catch
            {
                builder.Append("err");
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Scopes a source-set identity to the stored-sRGB payload revision (SF-LAYERS Part B, B23): a Starfield
    ///     source set (one that holds <c>materials\materialsbeta.cdb</c>) appends <c>|sf-srgb-v1</c>, so no persistent
    ///     entry written before <see cref="GpuTexturePayload.StoredSrgb" /> existed is read for it; every other source
    ///     set keeps its identity and its warm entries.
    /// </summary>
    /// <param name="identity">The source-set identity.</param>
    /// <param name="holdsStarfieldMaterialDatabase">Whether a source holds the Starfield material database.</param>
    /// <returns>The identity, with the revision appended when the set is Starfield's.</returns>
    internal static string ScopeStarfieldSrgbRevision(string identity, bool holdsStarfieldMaterialDatabase)
    {
        return holdsStarfieldMaterialDatabase ? string.Concat(identity, "|sf-srgb-v1") : identity;
    }

    /// <summary>
    ///     Resolves a texture path to a GPU payload, normalizing the path and caching the decoded result.
    ///     Trailing leaf-mip and Starfield material-slot markers survive as part of the cache key but
    ///     are stripped for path normalization and source lookup.
    /// </summary>
    public GpuTexturePayload? GetTexture(string texturePath)
    {
        try
        {
            var key = texturePath != AssetCacheIdentity.PathOf(texturePath)
                ? texturePath : GetCacheKey(texturePath);
            var payload = _cache.GetOrCreate(key);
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

    private bool ExistsExactlyInAnySource(string normalizedPath)
    {
        foreach (var source in _sources)
        {
            // Unlike INifTextureSource.Exists, metadata lookup never performs the loose-directory
            // `.dds` <-> `.ddx` convenience fallback. Pair detection needs the spelling that will
            // actually reach DecodeRawTexture so its scoped cache revision agrees with the decode.
            if (source.TryGetAssetMetadata(normalizedPath, out _))
            {
                return true;
            }
        }

        return false;
    }

    private string BuildPersistentCacheKey(string cachePath, string sourcePath)
    {
        if (SplitVariantKey(cachePath).StarfieldOpacityMap)
        {
            return string.Concat(_sourceSetIdentity, "|", cachePath, StarfieldOpacityPathCacheRevision);
        }

        var key = CanDecodePairedXboxNormal(sourcePath, ExistsExactlyInAnySource)
            ? string.Concat(_sourceSetIdentity, "|", cachePath, XboxNormalSpecularCacheRevision)
            : string.Concat(_sourceSetIdentity, "|", cachePath);
        return ScopeAuthoredImageRevision(ScopeDdxSpellingRevision(key, sourcePath, ExistsExactlyInAnySource),
            sourcePath, ExistsExactlyInAnySource);
    }

    /// <summary>
    ///     Appends <see cref="AuthoredImageCacheRevision" /> to a persistent key when the request is named .tga or .bmp
    ///     (<see cref="NifTexturePathUtility.TrySwapTes3TextureExtension" />) and that stored spelling exists exactly
    ///     in a source (metadata only): every request whose result changed when the stored image began to decode has
    ///     one. Such a .tga request (any letter case) also takes <see cref="TgaImageIdCacheRevision" />: its result
    ///     changed again when a TGA's image ID field stopped being read as pixels. Any other key comes back unchanged.
    /// </summary>
    /// <param name="key">The key built so far.</param>
    /// <param name="sourcePath">The request's archive path, its variant markers stripped.</param>
    /// <param name="existsExactly">Whether a path exists exactly in a source (no extension fallback).</param>
    /// <returns>The key, with the revision when a stored TGA or BMP exists (a TGA's also the image ID one).</returns>
    internal static string ScopeAuthoredImageRevision(string key, string sourcePath, Func<string, bool> existsExactly)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(existsExactly);
        if (!NifTexturePathUtility.TrySwapTes3TextureExtension(sourcePath, out _) || !existsExactly(sourcePath))
        {
            return key;
        }

        return sourcePath.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)
            ? string.Concat(key, AuthoredImageCacheRevision, TgaImageIdCacheRevision)
            : string.Concat(key, AuthoredImageCacheRevision);
    }

    /// <summary>
    ///     Appends <see cref="DdxSpellingCacheRevision" /> to a persistent key when the request can resolve through a
    ///     <c>.ddx</c> entry: a <c>.ddx</c> request, or a <c>.dds</c> request whose <c>.ddx</c> spelling exists
    ///     exactly in a source (metadata only; the spelling <see cref="LoadTextureUncached" /> falls back to). Any
    ///     other key comes back unchanged.
    /// </summary>
    /// <param name="key">The key built so far.</param>
    /// <param name="sourcePath">The request's archive path, its variant markers stripped.</param>
    /// <param name="existsExactly">Whether a path exists exactly in a source (no extension fallback).</param>
    /// <returns>The key, with the revision when a <c>.ddx</c> spelling exists.</returns>
    internal static string ScopeDdxSpellingRevision(string key, string sourcePath, Func<string, bool> existsExactly)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(existsExactly);
        string ddxPath;
        if (sourcePath.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase))
        {
            ddxPath = sourcePath;
        }
        else if (sourcePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
        {
            ddxPath = string.Concat(sourcePath.AsSpan(0, sourcePath.Length - 4), ".ddx");
        }
        else
        {
            return key;
        }

        return existsExactly(ddxPath) ? string.Concat(key, DdxSpellingCacheRevision) : key;
    }

    /// <summary>
    ///     True when the uncached loader can select an Xbox normal plus its separately-stored
    ///     specular companion. A <c>.dds</c> request always probes its <c>.ddx</c> fallback even when
    ///     an exact <c>.dds</c> entry exists: that primary entry can be present but undecodable, in
    ///     which case <see cref="LoadTextureUncached" /> continues to the paired DDX. Giving every
    ///     possible paired result the scoped revision prevents a stale pre-pair payload from being
    ///     returned or stored under the old key. The probes use metadata only; they do not extract
    ///     or decode any texture.
    /// </summary>
    internal static bool CanDecodePairedXboxNormal(
        string sourcePath,
        Func<string, bool> existsExactly)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(existsExactly);

        if (!NormalMapMerge.IsNormalMapPath(sourcePath))
        {
            return false;
        }

        string resolvedNormalPath;
        if (sourcePath.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase))
        {
            resolvedNormalPath = sourcePath;
        }
        else if (sourcePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
        {
            resolvedNormalPath = string.Concat(sourcePath.AsSpan(0, sourcePath.Length - 4), ".ddx");
        }
        else
        {
            return false;
        }

        if (!existsExactly(resolvedNormalPath))
        {
            return false;
        }

        var specularPath = NormalMapMerge.ComputeSpecularPath(resolvedNormalPath);
        return specularPath is not null && existsExactly(specularPath);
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
            path =>
            {
                using var scope = AssetSelection?.CaptureReads();
                var payload = LoadTexture(path);
                if (scope is null) return payload;
                var receipts = scope.Receipts;
                _dependencies.Remember(AssetCacheIdentity.PathOf(path), receipts);
                return payload is not null ? payload with { AssetReadReceipts = receipts } : null;
            },
            static payload => payload.RetainedByteSize,
            StringComparer.OrdinalIgnoreCase);
    }

    private GpuTexturePayload? LoadTexture(string path)
    {
        path = AssetCacheIdentity.PathOf(path);
        if (string.Equals(path, OblivionEyeCubePayload.RequestPath, StringComparison.OrdinalIgnoreCase))
        {
            // Resolve the original through the usual archive/cache path, but keep the cube under
            // a separate in-memory key. This avoids changing ordinary 2D users or stale disk entries.
            return OblivionEyeCubePayload.Create(LoadTexture(OblivionEyeCubePayload.SourcePath));
        }

        // Variant markers are part of the cache key (distinct resolver/disk/GPU entries) but not of
        // the archive/material path. The Starfield marker also selects CDB slot 1 rather than slot 0.
        var variants = SplitVariantKey(path);
        var sourcePath = variants.SourcePath;

        // Runtime-composited actor textures are authoritative for their canonical path. They must
        // be checked before the disk cache: a previous actor can legitimately use the same logical
        // FaceGen key with different pixels, and persisting either payload would cross-contaminate
        // later viewer scenes.
        if (_generatedTextures is not null &&
            _generatedTextures.TryGetValue(NifTexturePathUtility.Normalize(sourcePath), out var generated))
        {
            return GpuTexturePayload.FromRgba(generated);
        }

        if (_loadTextureOverride is not null)
        {
            return _loadTextureOverride(sourcePath);
        }

        // Persistent disk cache (default on): on warm runs this returns the already-transcoded
        // payload (DDX→DDS LZX + untile + parse skipped entirely). Negatives are cached too, so a
        // missing texture isn't re-searched across the BSAs each session. The marker-inclusive key
        // keeps rebuilt mips and Starfield diffuse/normal roles in separate persistent entries.
        if (_persistentCache is not null)
        {
            var keyText = BuildPersistentCacheKey(path, sourcePath);
            if (_persistentCache.TryLoad(keyText, out var cachedPayload, out _))
            {
                return cachedPayload;
            }

            var loaded = LoadTextureUncached(
                sourcePath,
                variants.LeafAtlasMips,
                variants.StarfieldNormalMap,
                variants.StarfieldOpacityMap);
            _persistentCache.Store(keyText, loaded);
            return loaded;
        }

        return LoadTextureUncached(
            sourcePath,
            variants.LeafAtlasMips,
            variants.StarfieldNormalMap,
            variants.StarfieldOpacityMap);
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
        bool starfieldOpacityMap = false)
    {
        // Fallout 4 / Fallout 76 shapes point at a .bgsm/.bgem material under materials\ instead of an
        // inline texture set; the material's diffuse path is the real texture. The CPU NifTextureResolver
        // already follows this — without the same branch here every FO4/FO76 shape in the D3D12 worldspace
        // viewer resolves no diffuse (the material file fails to decode as a DDS) and renders white.
        if (path.EndsWith(".bgsm", StringComparison.Ordinal) || path.EndsWith(".bgem", StringComparison.Ordinal))
        {
            var materialDiffuse = MaterialTexturePathResolver.ResolveDiffuseTexturePath(path, _sources);
            return materialDiffuse is null ? null : TryLoadFromSources(materialDiffuse, leafAtlasMips);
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

        var texture = TryLoadFromSources(path, leafAtlasMips);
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
        return TryLoadFromSources(ddxPath, leafAtlasMips);
    }

    private GpuTexturePayload? TryLoadFromSources(string path, bool leafAtlasMips = false, bool authoredImage = false)
    {
        if (AssetSelection is not null)
            return AssetSelection.Read(path, bytes => DecodeRawTexture(bytes, path, leafAtlasMips, authoredImage))
                .Value;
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
