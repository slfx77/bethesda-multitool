using System.Collections.Concurrent;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     Resolves and caches textures for NIF rendering while delegating parsing and archive I/O
///     to focused texture helpers. The cache itself is a <see cref="ConcurrentLazyCache{TKey,TValue}" />
///     (single-flight per path, negative caching, faulted-entry retry) registered with the
///     <see cref="ResourceRegistry" /> so decoded-texture memory is visible in diagnostics and
///     trimmable under memory pressure (entries rebuild transparently from the sources).
/// </summary>
internal sealed class NifTextureResolver : IDisposable
{
    private readonly ConcurrentLazyCache<string, DecodedTexture> _cache;
    private readonly Func<string, DecodedTexture?>? _loadTextureOverride;

    private readonly ConcurrentDictionary<string, BgsmMaterial?> _materialCache =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly object _selectedMaterialGate = new();
    private readonly ReaderWriterLockSlim _selectedMaterialAdmission = new();
    private readonly Dictionary<string, MaterialReaders> _selectedMaterialReaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly LruCache<string, MaterialEntry> _selectedMaterials = new(
        "NifSelectedMaterials", ResourceCategory.CpuCache, maxEntries: 4096, comparer: StringComparer.OrdinalIgnoreCase);
    private bool _selectedMaterialsDisposed;

    private readonly List<INifTextureSource> _sources;
    private readonly OblivionXboxTextureSetLookup _textureSets = new();
    internal AssetSelectionSession? AssetSelection { get; }
    private readonly AssetDependencyCache _dependencies = new();
    private readonly ConcurrentDictionary<string, GeneratedAssetDependency> _generatedInputs = new(StringComparer.OrdinalIgnoreCase);
    internal GeneratedAssetDependency? GeneratedInput(string path) => _generatedInputs.GetValueOrDefault(NifTexturePathUtility.Normalize(path));
    internal IReadOnlyList<AssetSelectionReceipt> ObservedReads(string path) => _dependencies.Recall(NifTexturePathUtility.Normalize(path));

    internal NifTextureResolver(AssetSourcePlan plan, TimeProvider? clock = null)
    {
        var source = new SelectedAssetTextureSource(plan, clock);
        AssetSelection = source.Selection;
        _sources = [source];
        StarfieldMaterialDatabaseCacheIdentity =
            plan.Identity + "|" + MaterialTexturePathResolver.ResolveStarfieldMaterialDatabaseCacheIdentity(_sources);
        _cache = CreateCache().RegisterWith(ResourceRegistry.Instance);
    }

    public NifTextureResolver(params string[] texturesBsaPaths)
    {
        _sources = NifTextureArchiveSourceFactory.Create(texturesBsaPaths);
        StarfieldMaterialDatabaseCacheIdentity =
            MaterialTexturePathResolver.ResolveStarfieldMaterialDatabaseCacheIdentity(_sources);
        _cache = CreateCache().RegisterWith(ResourceRegistry.Instance);
    }

    internal NifTextureResolver(Func<string, DecodedTexture?> loadTexture)
    {
        _sources = [];
        _loadTextureOverride = loadTexture ?? throw new ArgumentNullException(nameof(loadTexture));
        _cache = CreateCache(); // test instances stay out of the global registry
    }

    /// <summary>
    ///     Test/diagnostic source injection that exercises the same material-database and texture
    ///     lookup path as archive-backed sessions without registering its short-lived cache globally.
    /// </summary>
    internal NifTextureResolver(IReadOnlyList<INifTextureSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = [.. sources];
        StarfieldMaterialDatabaseCacheIdentity =
            MaterialTexturePathResolver.ResolveStarfieldMaterialDatabaseCacheIdentity(_sources);
        _cache = CreateCache();
    }

    /// <summary>
    ///     Identity of the ordered sources containing Starfield's compiled material database, or
    ///     null for games/source sets without a candidate. Decoded-mesh persistence includes this
    ///     dependency because Starfield material policy is baked into its vertex output.
    /// </summary>
    internal string? StarfieldMaterialDatabaseCacheIdentity { get; }

    public int CacheHits => (int)_cache.Hits;

    public int CacheMisses => (int)_cache.Misses;
    internal int CacheEntryCount => _cache.Count;
    internal int SelectedMaterialCacheEntryCount { get { lock (_selectedMaterialGate) return _selectedMaterials.Count; } }

    /// <summary>Releases rebuildable pixel buffers after a world actor's scene captured its generated pixels.</summary>
    internal void ReleaseDecodedTextures() => _cache.Trim(TrimLevel.Aggressive);

    public void Dispose()
    {
        _cache.Dispose();
        _generatedInputs.Clear();
        _selectedMaterialAdmission.EnterWriteLock();
        try
        {
            _selectedMaterialsDisposed = true;
            lock (_selectedMaterialGate)
            {
                _selectedMaterials.Dispose();
            }

            foreach (var source in _sources)
            {
                source.Dispose();
            }
        }
        finally { _selectedMaterialAdmission.ExitWriteLock(); }
    }

    /// <summary>Resolves the diffuse texture path from a shape's shader property blocks.</summary>
    public static string? ResolveDiffusePath(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        return NifShaderTexturePropertyReader.ResolveDiffusePath(data, nif, propertyRefs);
    }

    /// <summary>Reads the full shader/texture-slot metadata from a shape's shader property blocks.</summary>
    public static NifShaderTextureMetadata? ReadShaderMetadata(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        return NifShaderTexturePropertyReader.ReadShaderMetadata(data, nif, propertyRefs);
    }

    /// <summary>Reads the BSShaderFlags2 bitfield from a shape's shader property blocks.</summary>
    public static uint? ReadShaderFlags2(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        return NifShaderTexturePropertyReader.ReadShaderFlags2(data, nif, propertyRefs);
    }

    /// <summary>Reads both BSShaderFlags1 and BSShaderFlags2 bitfields from a shape's shader property blocks.</summary>
    public static (uint ShaderFlags, uint ShaderFlags2)? ReadShaderFlagsBoth(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        return NifShaderTexturePropertyReader.ReadShaderFlagsBoth(data, nif, propertyRefs);
    }

    /// <summary>Reads the shader flags and environment-map scale used for reflection rendering.</summary>
    public static (uint ShaderFlags, float EnvMapScale)? ReadEnvMapInfo(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        return NifShaderTexturePropertyReader.ReadEnvMapInfo(data, nif, propertyRefs);
    }

    /// <summary>Resolves the normal-map texture path from a shape's shader property blocks.</summary>
    public static string? ResolveNormalMapPath(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        return NifShaderTexturePropertyReader.ResolveNormalMapPath(data, nif, propertyRefs);
    }

    /// <summary>
    ///     Injects a pre-built texture into the cache under the given path key.
    /// </summary>
    public void InjectTexture(string texturePath, DecodedTexture texture,
        GeneratedAssetDependency? dependency = null)
    {
        var path = NifTexturePathUtility.Normalize(texturePath);
        _cache.Inject(_dependencies.Qualify(AssetSelection, path, path), texture);
        if (dependency is not null) _generatedInputs[path] = dependency;
        else _generatedInputs.TryRemove(path, out _);
    }

    /// <summary>
    ///     Removes a previously injected texture from the CPU cache.
    /// </summary>
    public void EvictTexture(string texturePath)
    {
        var path = NifTexturePathUtility.Normalize(texturePath);
        _cache.Evict(_dependencies.Qualify(AssetSelection, path, path));
        _generatedInputs.TryRemove(path, out _);
    }

    /// <summary>
    ///     Load and cache a decoded texture by its BSA-relative path.
    /// </summary>
    public DecodedTexture? GetTexture(string texturePath)
    {
        var path = NifTexturePathUtility.Normalize(texturePath);
        var key = _dependencies.Qualify(AssetSelection, path, path);
        var texture = _cache.GetOrCreate(key);
        if (AssetSelection is not null &&
            (texture is null || key != _dependencies.Qualify(AssetSelection, path, path))) _cache.Evict(key);
        if (texture is not null) AssetSelection?.ObserveCached(texture.AssetReadReceipts);
        return texture;
    }

    /// <summary>
    ///     Records a cache hit observed by a caller outside this resolver.
    /// </summary>
    public void RecordCacheHit()
    {
        _cache.RecordExternalHit();
    }

    private ConcurrentLazyCache<string, DecodedTexture> CreateCache()
    {
        return new ConcurrentLazyCache<string, DecodedTexture>(
            nameof(NifTextureResolver),
            ResourceCategory.CpuCache,
            path =>
            {
                using var scope = AssetSelection?.CaptureReads();
                var texture = LoadTexture(path);
                if (scope is not null)
                {
                    var receipts = scope.Receipts;
                    _dependencies.Remember(AssetCacheIdentity.PathOf(path), receipts);
                    if (texture is not null) texture.AssetReadReceipts = receipts;
                }
                return texture;
            },
            static texture =>
                texture.MipLevels.Sum(static mip => (long)mip.Pixels.Length) + ByteSize.ObjectOverhead,
            StringComparer.OrdinalIgnoreCase);
    }

    private DecodedTexture? LoadTexture(string path)
    {
        path = AssetCacheIdentity.PathOf(path);
        if (_loadTextureOverride is not null)
        {
            return _loadTextureOverride(path);
        }

        // Fallout 4 / Fallout 76 shapes point at a .bgsm/.bgem material file (under materials\) instead
        // of carrying an inline texture set. Parse it and resolve its diffuse texture instead.
        if (path.EndsWith(".bgsm", StringComparison.Ordinal) || path.EndsWith(".bgem", StringComparison.Ordinal))
        {
            return LoadFromMaterial(path);
        }

        // Starfield: same indirection, but the material is a record inside the compiled database.
        // Role-qualified suffixes select normal or the separately-authored opacity slot for GLB/
        // software consumers; the unsuffixed .mat selects diffuse. Kept in lockstep with the GPU
        // resolver, which uses the same key convention.
        var starfieldNormal = MaterialTexturePathResolver.TrySplitStarfieldNormalMapRequest(
            path,
            out var starfieldMaterialPath);
        var starfieldOpacity = MaterialTexturePathResolver.TrySplitStarfieldOpacityMapRequest(
            path,
            out var starfieldOpacityMaterialPath);
        if (starfieldNormal || starfieldOpacity || MaterialTexturePathResolver.IsStarfieldMaterialPath(path))
        {
            string materialPath;
            if (starfieldNormal)
            {
                materialPath = starfieldMaterialPath;
            }
            else
            {
                materialPath = starfieldOpacity ? starfieldOpacityMaterialPath : path;
            }

            var slot = starfieldOpacity
                ? MaterialTexturePathResolver.ResolveStarfieldOpacitySlot(materialPath, _sources)
                : MaterialTexturePathResolver.ResolveStarfieldSlot(
                    materialPath,
                    _sources,
                    starfieldNormal);
            if (slot.TexturePath is { Length: > 0 } starfieldTexture)
            {
                return NifTextureLoader.TryLoadFromSources(starfieldTexture, _sources);
            }

            // Flat-colour slot (no image authored) — a 1×1 of the declared colour, matching the GPU
            // resolver's SolidColorPayload so both halves render the same surface.
            return slot.ReplacementRgba is { } rgba ? SolidColorTexture(rgba) : null;
        }

        var texture = NifTextureLoader.TryLoadFromSources(path, _sources);
        if (texture != null)
        {
            return texture;
        }
        if (AssetSelection?.Probe(path).Status == AssetSelectionStatus.Ambiguous) return null;

        // Older NIFs (Morrowind, some Oblivion) reference textures by their authoring extension
        // (.tga / .bmp) while the archive stores the compiled .dds. Bethesda's loader swaps to .dds;
        // mirror that when the literal lookup misses and the path isn't already a .dds/.ddx form.
        if (NifTexturePathUtility.TrySwapToDdsExtension(path, out var ddsSwapped))
        {
            texture = NifTextureLoader.TryLoadFromSources(ddsSwapped, _sources);
            if (texture != null)
            {
                return texture;
            }
        }

        if (!path.EndsWith(".dds", StringComparison.Ordinal))
        {
            return null;
        }

        var ddxPath = string.Concat(path.AsSpan(0, path.Length - 4), ".ddx");
        // Oblivion on Xbox 360 keeps x_n.dds, x_g.dds and the variants of x.dds inside the set x.ddx (XDDC).
        return NifTextureLoader.TryLoadFromSources(ddxPath, _sources) ??
               NifTextureLoader.TryLoadTextureSetMember(path, _sources, _textureSets);
    }

    /// <summary>
    ///     Resolves a FO4/FO76 material (<c>.bgsm</c>/<c>.bgem</c>) to a decoded texture: loads the raw
    ///     material from the sources (it lives under <c>materials\</c>), parses its texture-path table,
    ///     and resolves the diffuse texture. The materials archive must be among the configured sources.
    /// </summary>
    /// <summary>A 1×1 RGBA texture of <paramref name="rgba" /> (R in the low byte).</summary>
    private static DecodedTexture SolidColorTexture(uint rgba)
    {
        return new DecodedTexture
        {
            MipLevels =
            [
                new DecodedTextureMipLevel
                {
                    Width = 1,
                    Height = 1,
                    Pixels =
                    [
                        (byte)(rgba & 0xFF),
                        (byte)((rgba >> 8) & 0xFF),
                        (byte)((rgba >> 16) & 0xFF),
                        (byte)((rgba >> 24) & 0xFF)
                    ]
                }
            ]
        };
    }

    private DecodedTexture? LoadFromMaterial(string materialPath)
    {
        var diffuse = MaterialTexturePathResolver.ResolveDiffuseTexturePath(materialPath, _sources);
        return diffuse is null ? null : NifTextureLoader.TryLoadFromSources(diffuse, _sources);
    }

    /// <summary>
    ///     Loads + parses a FO4/FO76 material file so the geometry extractor can apply its render state
    ///     (alpha test/blend, two-sided, specular) — which the engine gives priority over the NIF's
    ///     inline properties — at decode time. Selected sources cache only clean successful reads under a current
    ///     source identity, replaying their original receipts; failures and fallbacks remain retryable. Other source
    ///     sets retain the existing path-only cache, including nulls.
    /// </summary>
    internal BgsmMaterial? TryGetMaterial(string materialPath)
    {
        if (AssetSelection is { } selection)
        {
            var path = NifTexturePathUtility.Normalize(materialPath);
            return ReadSelectedMaterial(path, selection);
        }

        return _materialCache.GetOrAdd(
            materialPath,
            static (path, sources) => MaterialTexturePathResolver.ResolveMaterial(path, sources),
            _sources);
    }

    private BgsmMaterial? ReadSelectedMaterial(string path, AssetSelectionSession selection)
    {
        // The source lifetime admits independent reads. Each path keeps its own gate until its last reader leaves.
        _selectedMaterialAdmission.EnterReadLock();
        try
        {
            ObjectDisposedException.ThrowIf(_selectedMaterialsDisposed, this);
            MaterialReaders readers;
            lock (_selectedMaterialGate)
            {
                if (!_selectedMaterialReaders.TryGetValue(path, out readers!))
                {
                    readers = new MaterialReaders();
                    _selectedMaterialReaders.Add(path, readers);
                }

                readers.Count++;
            }

            try
            {
                lock (readers)
                {
                    return ResolveSelectedMaterial(path, selection);
                }
            }
            finally
            {
                lock (_selectedMaterialGate)
                {
                    if (--readers.Count == 0) _selectedMaterialReaders.Remove(path);
                }
            }
        }
        finally { _selectedMaterialAdmission.ExitReadLock(); }
    }

    private BgsmMaterial? ResolveSelectedMaterial(string path, AssetSelectionSession selection)
    {
        // Every shape of every decoded model asks for its material, so this lookup shares the revalidation epoch that
        // the mesh keys use. What is stored below is still checked against the disk at that moment.
        var identity = AssetCacheIdentity.Qualify(selection, path, path, freshness: AssetProbeFreshness.Recent);
        MaterialEntry? cached;
        lock (_selectedMaterialGate)
        {
            if (!_selectedMaterials.TryGet(path, out cached) || cached.Identity != identity)
            {
                _selectedMaterials.Remove(path);
                cached = null;
            }
        }

        if (cached is not null)
        {
            selection.ObserveCached(cached.Receipts);
            return cached.Material;
        }

        using var reads = selection.CaptureReads();
        var material = MaterialTexturePathResolver.ResolveMaterial(path, _sources);
        var receipts = reads.Receipts;
        if (material is not null && receipts.Count > 0 && receipts.All(selection.IsCurrent) &&
            identity == AssetCacheIdentity.Qualify(selection, path, path, receipts, AssetProbeFreshness.Current))
        {
            lock (_selectedMaterialGate)
            {
                _selectedMaterials.Set(path, new MaterialEntry(identity, material, receipts));
            }
        }

        return material;
    }

    private sealed class MaterialReaders
    {
        internal int Count { get; set; }
    }

    // Material-only receipts must not replace _dependencies: a texture requested by .bgsm also depends on its DDS.
    private sealed record MaterialEntry(string Identity, BgsmMaterial Material, IReadOnlyList<AssetSelectionReceipt> Receipts);

    /// <summary>
    ///     Resolves whether a Starfield material's base layer consumes external-mesh vertex colour
    ///     as tint, plus the authored colour-composition mode. Unresolved paths fail closed.
    /// </summary>
    internal StarfieldMaterialColorPolicy ResolveStarfieldBaseColorPolicy(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldBaseColorPolicy(materialPath, _sources);
    }

    /// <summary>What a placed Starfield decal with this material shows, or null when nothing of it can be seen.</summary>
    /// <param name="materialPath">The material's path below the data folder.</param>
    internal StarfieldDecalMaterial? ResolveStarfieldDecal(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldDecal(materialPath, _sources);
    }

    /// <summary>
    ///     Resolves a Starfield material's whole CE2 layer stack (SF-LAYERS) with its texture paths normalized. Null
    ///     when the path is not a <c>.mat</c> or no material database is found. Only forwards: the database is read
    ///     through the same per-source-list cache as every other Starfield material query here, which replays its
    ///     selected reads' receipts and retries a failed read.
    /// </summary>
    internal StarfieldLayerStack? ResolveStarfieldLayerStack(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldLayerStack(materialPath, _sources);
    }

    /// <summary>
    ///     Lets one synchronous operation on this thread, such as the extraction of one model, ask all its Starfield
    ///     material questions of one database: see <see cref="MaterialTexturePathResolver.PinMaterialDatabase" />.
    /// </summary>
    internal IDisposable? PinStarfieldMaterialDatabase()
    {
        return _sources.Count == 0 ? null : MaterialTexturePathResolver.PinMaterialDatabase(_sources);
    }

    /// <summary>
    ///     Resolves the effective root CE2Material two-sided flag. Null fails closed; the caller may
    ///     OR only a resolved positive value into render state shared by World Viewer and Mesh Viewer.
    /// </summary>
    internal bool? ResolveStarfieldRootTwoSided(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldRootTwoSided(materialPath, _sources);
    }

    /// <summary>
    ///     Resolves CE2 AlphaSettings independently of base-colour tint. Unsupported combinations
    ///     remain represented in the policy for diagnostics but fail closed in render/export helpers.
    /// </summary>
    internal StarfieldMaterialAlphaPolicy ResolveStarfieldAlphaPolicy(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldAlphaPolicy(materialPath, _sources);
    }

    /// <summary>
    ///     Resolves the exact CE2 effect settings used by the bounded Mesh Viewer glass-alpha path.
    /// </summary>
    internal StarfieldMaterialEffectPolicy ResolveStarfieldEffectPolicy(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldEffectPolicy(materialPath, _sources);
    }

    /// <summary>
    ///     Resolves an exactly representable looping UV-offset controller on CE2 material layer zero.
    /// </summary>
    internal StarfieldMaterialUvAnimationPolicy ResolveStarfieldBaseLayerUvAnimation(
        string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldBaseLayerUvAnimation(materialPath, _sources);
    }

    /// <summary>
    ///     Resolves the effective CE2 root ShaderRoute. Null fails closed; callers may select a
    ///     specialized renderer only from an explicitly decoded route.
    /// </summary>
    internal StarfieldMaterialShaderRoute? ResolveStarfieldShaderRoute(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldShaderRoute(materialPath, _sources);
    }

    /// <summary>
    ///     True only when a Starfield material exists in the compiled database but resolves no
    ///     diffuse image or flat replacement colour. Missing material records remain false so
    ///     callers can keep broken content visibly diagnostic instead of silently dropping it.
    /// </summary>
    internal bool IsStarfieldNoDrawMaterial(string materialPath)
    {
        return MaterialTexturePathResolver.IsStarfieldNoDrawMaterial(materialPath, _sources);
    }

    /// <summary>
    ///     Resolves the fail-closed CE2 ORM policy consumed by Mesh Viewer GLB export. This does not
    ///     opt the D3D12/world renderer into glTF PBR semantics.
    /// </summary>
    internal StarfieldMaterialOrmPolicy ResolveStarfieldOrmPolicy(string materialPath)
    {
        return MaterialTexturePathResolver.ResolveStarfieldOrmPolicy(materialPath, _sources);
    }
}
