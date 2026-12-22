using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Resolves a Fallout 4 / Fallout 76 material file (<c>.bgsm</c> lighting / <c>.bgem</c> effect)
///     to its diffuse texture path. FO4/FO76 shapes don't carry an inline texture set — the shader's
///     Name points at a material under <c>materials\</c> whose texture-path table drives rendering.
///     Shared by both the CPU (<see cref="NifTextureResolver" />) and GPU
///     (<c>NifGpuTextureResolver</c>) texture resolvers so the worldspace viewer and the standalone
///     render/export pipelines resolve materials identically.
/// </summary>
internal static class MaterialTexturePathResolver
{
    /// <summary>Data-relative path of Starfield's compiled material database.</summary>
    private const string StarfieldMaterialDatabasePath = @"materials\materialsbeta.cdb";

    /// <summary>
    ///     Reserved cache-key suffix selecting slot 1 (normal) instead of slot 0 (diffuse) from a
    ///     Starfield material. <c>|</c> cannot occur in a Windows asset filename, so this cannot
    ///     collide with retail content.
    /// </summary>
    internal const string StarfieldNormalMapSuffix = "|sfmat-normal";

    /// <summary>Reserved role suffix selecting CE2 layer-0 texture-set slot 2 (opacity).</summary>
    internal const string StarfieldOpacityMapSuffix = "|sfmat-opacity";

    /// <summary>
    ///     One parsed material database per source set. Keyed weakly on the source list so a viewer
    ///     session that swaps games drops the old database with its sources; parsing the retail 105 MB
    ///     file takes ~0.6 s and yields half a million objects, so it must happen once, not per shape.
    /// </summary>
    private static readonly ConditionalWeakTable<object, Lazy<StarfieldMaterialDatabase?>> MaterialDatabases = [];
    private static readonly ConditionalWeakTable<object, SelectedDatabaseCache> SelectedMaterialDatabases = [];

    /// <summary>The databases that operations running on this thread have pinned, innermost first.</summary>
    [ThreadStatic] private static DatabasePin? t_pinnedDatabase;

    /// <summary>
    ///     Lets one synchronous operation on this thread work from one material database. A mesh decode asks the
    ///     database about ten questions for each shape, and every lookup outside a pin first checks the declared
    ///     mounts for a changed database file: a stat of each mount and a hash, under one lock. Inside a pin the
    ///     first lookup makes that check and the later ones use its database, each still reporting the database's
    ///     receipts to the caller's read scope as a cached lookup does. A database replaced during the operation is
    ///     seen by the first lookup after it; a database whose read failed is read again by the next lookup, pinned
    ///     or not. Null when an enclosing operation already pinned these sources. Dispose on the pinning thread.
    /// </summary>
    internal static IDisposable? PinMaterialDatabase(IReadOnlyList<INifTextureSource> sources)
    {
        for (var pin = t_pinnedDatabase; pin is not null; pin = pin.Outer)
        {
            if (ReferenceEquals(pin.Sources, sources))
            {
                return null;
            }
        }

        return t_pinnedDatabase = new DatabasePin(sources, t_pinnedDatabase);
    }

    private sealed class DatabasePin(IReadOnlyList<INifTextureSource> sources, DatabasePin? outer) : IDisposable
    {
        private IReadOnlyList<(SelectedAssetTextureSource Source, AssetSelectionReceipt Receipt)> _reads = [];
        private StarfieldMaterialDatabase? _value;
        private bool _held;

        internal IReadOnlyList<INifTextureSource> Sources { get; } = sources;
        internal DatabasePin? Outer { get; } = outer;

        internal StarfieldMaterialDatabase? Get()
        {
            if (!_held)
            {
                _value = GetCurrentMaterialDatabase(Sources, out _reads, out _held);
                return _value;
            }

            foreach (var read in _reads) read.Source.Selection.ObserveCached([read.Receipt]);
            return _value;
        }

        public void Dispose()
        {
            Unpin(this);
        }
    }

    private static void Unpin(DatabasePin pin)
    {
        if (ReferenceEquals(t_pinnedDatabase, pin))
        {
            t_pinnedDatabase = pin.Outer;
        }
    }

    private sealed class SelectedDatabaseCache
    {
        private readonly object _gate = new();
        private string? _identity;
        private StarfieldMaterialDatabase? _value;
        private bool _initialized;
        private List<(SelectedAssetTextureSource Source, AssetSelectionReceipt Receipt)> _reads = [];

        /// <summary>Returns the database of the selected sources, reading it once and keeping it while every
        /// read succeeded.</summary>
        /// <param name="sources">The ordered sources this cache belongs to.</param>
        /// <param name="databaseReads">The reads the returned database came from.</param>
        /// <param name="held">False when a read failed, so the next lookup must read again.</param>
        internal StarfieldMaterialDatabase? Get(
            IReadOnlyList<INifTextureSource> sources,
            out IReadOnlyList<(SelectedAssetTextureSource Source, AssetSelectionReceipt Receipt)> databaseReads,
            out bool held)
        {
            lock (_gate)
            {
                var identity = ResolveStarfieldMaterialDatabaseCacheIdentity(sources);
                if (_initialized && identity == _identity)
                {
                    foreach (var read in _reads) read.Source.Selection.ObserveCached([read.Receipt]);
                    databaseReads = _reads;
                    held = true;
                    return _value;
                }
                var reads = new List<(SelectedAssetTextureSource Source, AssetSelectionReceipt Receipt)>();
                var value = LoadMaterialDatabase(sources, reads);
                // A concurrent file change must not bind old parsed bytes to the new stat key.
                _initialized = identity == ResolveStarfieldMaterialDatabaseCacheIdentity(sources) &&
                    !reads.Any(read => read.Receipt.Attempts.Any(attempt =>
                            attempt.Status.StartsWith("read-failed:", StringComparison.Ordinal) ||
                            attempt.Status.StartsWith("source-unavailable:", StringComparison.Ordinal)));
                _identity = identity;
                _value = value;
                _reads = reads;
                databaseReads = reads;
                held = _initialized;
                return value;
            }
        }
    }

    /// <summary>
    ///     Resolves a Starfield <c>.mat</c> reference to a texture path through the compiled material
    ///     database. Starfield ships no per-file materials — a mesh's shader Name and a landscape
    ///     texture's <c>LTEX.BNAM</c> both name a <c>.mat</c> that exists only as a record inside
    ///     <c>materialsbeta.cdb</c> — so this is the only route to a diffuse for either.
    ///     Returns null when the database is absent or the material declares no such slot.
    /// </summary>
    internal static string? ResolveStarfieldTexturePath(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources,
        bool normalMap = false)
    {
        return ResolveStarfieldSlot(materialPath, sources, normalMap).TexturePath;
    }

    /// <summary>
    ///     Resolves a Starfield <c>.mat</c> slot to EITHER a texture path or a flat colour. Callers that
    ///     can only consume a path lose the colour case and render those surfaces untextured — measured
    ///     at 26% of the shapes drawn in three retail worldspaces — so prefer this over
    ///     <see cref="ResolveStarfieldTexturePath" /> wherever a solid colour can be honoured.
    /// </summary>
    internal static StarfieldMaterialSlot ResolveStarfieldSlot(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources,
        bool normalMap = false)
    {
        var database = GetMaterialDatabase(sources);
        if (database is null)
        {
            return default;
        }

        var slot = normalMap
            ? database.ResolveNormalSlot(materialPath)
            : database.ResolveDiffuseSlot(materialPath);

        return slot.TexturePath is { Length: > 0 } path
            ? new StarfieldMaterialSlot(NifTexturePathUtility.Normalize(path), null)
            : slot;
    }

    internal static (StarfieldMaterialSlot Albedo, StarfieldTerrainUv Uv)? ResolveStarfieldTerrain(
        string materialPath, IReadOnlyList<INifTextureSource> sources)
    {
        var db = GetMaterialDatabase(sources);
        if (db is null || db.ResolveTerrainUv(materialPath) is not { } uv) return null;
        var slot = db.ResolveDiffuseSlot(materialPath);
        return slot.IsResolved ? (slot, uv) : null;
    }

    /// <summary>
    ///     Resolves the base layer's effective colour policy from Starfield's compiled material
    ///     database. A default value means the path/database/object chain could not be resolved;
    ///     callers must fail closed rather than treating the mesh's decoded colour bytes as albedo.
    /// </summary>
    internal static StarfieldMaterialColorPolicy ResolveStarfieldBaseColorPolicy(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return default;
        }

        return GetMaterialDatabase(sources)?.ResolveBaseColorPolicy(materialPath) ?? default;
    }

    /// <summary>
    ///     Resolves the effective root CE2Material two-sided flag. Null is an unresolved or malformed
    ///     material chain; false is a resolved one-sided material. This never interprets the type-4
    ///     layer-material ParamBool, whose separate meaning is vertex-colour tint.
    /// </summary>
    internal static bool? ResolveStarfieldRootTwoSided(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return null;
        }

        return GetMaterialDatabase(sources)?.ResolveRootTwoSided(materialPath);
    }

    /// <summary>
    ///     Resolves the effective root-material AlphaSettings component. Material opacity/cutout is
    ///     deliberately independent from base-colour tint and its Lerp weight.
    /// </summary>
    internal static StarfieldMaterialAlphaPolicy ResolveStarfieldAlphaPolicy(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return default;
        }

        return GetMaterialDatabase(sources)?.ResolveAlphaPolicy(materialPath) ?? default;
    }

    /// <summary>
    ///     Resolves typed CE2 EffectSettings for the bounded Mesh Viewer glass-alpha lane. Texture
    ///     slots are normalized here so export can load them directly.
    /// </summary>
    internal static StarfieldMaterialEffectPolicy ResolveStarfieldEffectPolicy(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return default;
        }

        var policy = GetMaterialDatabase(sources)?.ResolveEffectPolicy(materialPath) ?? default;
        return policy with { OpacitySlot = NormalizeStarfieldSlot(policy.OpacitySlot) };
    }

    /// <summary>
    ///     Resolves a looping CE2 base-layer UV-offset curve when it is exactly representable as a
    ///     constant-rate native viewer scroll. Unsupported/nonlinear controller graphs fail closed.
    /// </summary>
    internal static StarfieldMaterialUvAnimationPolicy ResolveStarfieldBaseLayerUvAnimation(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return default;
        }

        return GetMaterialDatabase(sources)?.ResolveBaseLayerUvAnimation(materialPath) ?? default;
    }

    /// <summary>
    ///     Resolves the effective root CE2 ShaderRoute. Null is unresolved/malformed and must not
    ///     authorize a specialized renderer; Deferred is a valid resolved ordinary material.
    /// </summary>
    internal static StarfieldMaterialShaderRoute? ResolveStarfieldShaderRoute(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return null;
        }

        return GetMaterialDatabase(sources)?.ResolveShaderRoute(materialPath);
    }

    /// <summary>
    ///     Resolves the strict static-layer CE2 ORM policy used only by standards-based export.
    ///     Texture paths are normalized here so callers can load them directly without inventing a
    ///     role-qualified key that could accidentally become part of the live renderer contract.
    /// </summary>
    internal static StarfieldMaterialOrmPolicy ResolveStarfieldOrmPolicy(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return default;
        }

        var database = GetMaterialDatabase(sources);
        if (database is null)
        {
            return default;
        }

        var policy = database.ResolveOrmPolicy(materialPath);
        return policy with
        {
            RoughnessSlot = NormalizeStarfieldSlot(policy.RoughnessSlot),
            MetalnessSlot = NormalizeStarfieldSlot(policy.MetalnessSlot),
            AmbientOcclusionSlot = NormalizeStarfieldSlot(policy.AmbientOcclusionSlot)
        };
    }

    /// <summary>
    ///     Resolves a Starfield material's whole CE2 layer stack (SF-LAYERS Part A) with every texture path normalized
    ///     as the layer-0 slots are. Null when the path is not a <c>.mat</c> or no material database is found. No
    ///     renderer calls this yet: the draw route is SF-LAYERS Part B.
    /// </summary>
    internal static StarfieldLayerStack? ResolveStarfieldLayerStack(
        string? materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        if (string.IsNullOrWhiteSpace(materialPath) || !IsStarfieldMaterialPath(materialPath))
        {
            return null;
        }

        var database = GetMaterialDatabase(sources);
        if (database is null)
        {
            return null;
        }

        var stack = database.ResolveLayerStack(materialPath);
        return stack with
        {
            Layers = [.. stack.Layers.Select(NormalizeStackLayer)],
            Blenders = [.. stack.Blenders.Select(NormalizeStackBlender)]
        };
    }

    /// <summary>What a placed Starfield decal shows, or null when the material is unknown or nothing of it can be seen.</summary>
    /// <param name="materialPath">The material's path below the data folder.</param>
    /// <param name="sources">The ordered texture sources that hold the material database.</param>
    internal static StarfieldDecalMaterial? ResolveStarfieldDecal(
        string materialPath, IReadOnlyList<INifTextureSource> sources)
    {
        var decal = GetMaterialDatabase(sources)?.ResolveDecal(materialPath);
        return decal?.OpacityTexturePath is { Length: > 0 } path
            ? decal with { OpacityTexturePath = NifTexturePathUtility.Normalize(path) }
            : decal;
    }

    private static StarfieldStackLayer NormalizeStackLayer(StarfieldStackLayer layer)
    {
        return layer with
        {
            Color = NormalizeStarfieldSlot(layer.Color),
            Normal = NormalizeStarfieldSlot(layer.Normal),
            Opacity = NormalizeStarfieldSlot(layer.Opacity),
            Roughness = NormalizeStarfieldSlot(layer.Roughness),
            Metalness = NormalizeStarfieldSlot(layer.Metalness),
            Occlusion = NormalizeStarfieldSlot(layer.Occlusion)
        };
    }

    private static StarfieldStackBlender? NormalizeStackBlender(StarfieldStackBlender? blender)
    {
        return blender is null ? null : blender with { Mask = NormalizeStarfieldSlot(blender.Mask) };
    }

    /// <summary>Resolves an admitted static cutout's opacity slot to the same data-relative paths as other slots.</summary>
    /// <param name="materialPath">The source material's data-relative path.</param>
    /// <param name="sources">The ordered texture sources containing the material database.</param>
    /// <returns>The normalized opacity slot, or an unresolved slot when the cutout policy is unsupported.</returns>
    internal static StarfieldMaterialSlot ResolveStarfieldOpacitySlot(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        var policy = ResolveStarfieldAlphaPolicy(materialPath, sources);
        return policy.TryResolveStaticCutout(out _) ? NormalizeStarfieldSlot(policy.OpacitySlot) : default;
    }

    private static StarfieldMaterialSlot NormalizeStarfieldSlot(StarfieldMaterialSlot slot)
    {
        return slot.TexturePath is { Length: > 0 } path
            ? new StarfieldMaterialSlot(NifTexturePathUtility.Normalize(path), null)
            : slot;
    }

    /// <summary>
    ///     Cheap persistent-cache dependency identity for every ordered source that contains
    ///     Starfield's compiled material database. The loader may skip a present-but-invalid CDB and
    ///     parse a later candidate, so covering the whole candidate set makes either result coherent
    ///     without extracting and hashing any 105 MB payload on the caller thread. Changes to an
    ///     unused lower-priority candidate may conservatively invalidate decoded meshes.
    /// </summary>
    internal static string? ResolveStarfieldMaterialDatabaseCacheIdentity(
        IReadOnlyList<INifTextureSource> sources)
    {
        StringBuilder? builder = null;
        var candidateIndex = 0;
        for (var sourceIndex = 0; sourceIndex < sources.Count; sourceIndex++)
        {
            var source = sources[sourceIndex];
            if (source is SelectedAssetTextureSource selected)
            {
                // This source represents every declared mount, including shadowed, missing,
                // ambiguous and unreadable candidates. Probe-only first-winner metadata loses
                // the dependency that can become the next successfully parsed database.
                builder ??= new StringBuilder(512);
                Append("sourceIndex", sourceIndex);
                Append("assetPath", StarfieldMaterialDatabasePath);
                Append("sourcePlan", selected.Selection.Plan.Identity);
                Append("candidateStats", selected.Selection.StatIdentity(StarfieldMaterialDatabasePath));
                continue;
            }
            if (!source.Exists(StarfieldMaterialDatabasePath))
            {
                continue;
            }

            builder ??= new StringBuilder(512);
            Append("candidateIndex", candidateIndex++);
            Append("sourceIndex", sourceIndex);
            Append("assetPath", StarfieldMaterialDatabasePath);
            if (!source.TryGetAssetMetadata(StarfieldMaterialDatabasePath, out var metadata))
            {
                // Exists established that this is a candidate. Preserve its ordered presence even
                // when a transient stat failure prevents richer metadata; null is reserved for a
                // source set with no CDB candidate at all.
                Append("metadata", "unavailable");
                continue;
            }

            Append("sourcePath", metadata.SourcePath);
            Append("sourceLength", metadata.SourceLength);
            Append("sourceWriteUtcTicks", metadata.SourceLastWriteUtcTicks);
            Append("entryOffset", FormatNullable(metadata.EntryOffset));
            Append("entryRawSize", FormatNullable(metadata.EntryRawSize));
            Append("entrySize", FormatNullable(metadata.EntrySize));
            Append("entryNameHash", FormatNullable(metadata.EntryNameHash));
            Append("entryDirectoryHash", FormatNullable(metadata.EntryDirectoryHash));
            Append("entryIndex", FormatNullable(metadata.EntryIndex));
        }

        return builder?.ToString();

        void Append(string name, object value)
        {
            var target = builder ?? throw new InvalidOperationException("CDB identity builder was not initialized.");
            target.Append(name);
            target.Append('=');
            target.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
            target.Append('\n');
        }
    }

    /// <summary>True when <paramref name="path" /> is a Starfield material reference.</summary>
    internal static bool IsStarfieldMaterialPath(string path)
    {
        return path.Trim().EndsWith(".mat", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Builds the canonical role-qualified request used by the GPU and resolver texture caches
    ///     for a Starfield material's normal slot.
    /// </summary>
    internal static string BuildStarfieldNormalMapRequest(string materialPath)
    {
        var normalized = NifTexturePathUtility.Normalize(materialPath);
        if (!IsStarfieldMaterialPath(normalized))
        {
            throw new ArgumentException("The path must name a Starfield .mat material.", nameof(materialPath));
        }

        return string.Concat(normalized, StarfieldNormalMapSuffix);
    }

    /// <summary>Builds the role-qualified request for a supported CE2 opacity slot.</summary>
    internal static string BuildStarfieldOpacityMapRequest(string materialPath)
    {
        var normalized = NifTexturePathUtility.Normalize(materialPath);
        if (!IsStarfieldMaterialPath(normalized))
        {
            throw new ArgumentException("The path must name a Starfield .mat material.", nameof(materialPath));
        }

        return string.Concat(normalized, StarfieldOpacityMapSuffix);
    }

    /// <summary>Splits a role-qualified normal request back into its real material path.</summary>
    internal static bool TrySplitStarfieldNormalMapRequest(string requestPath, out string materialPath)
    {
        materialPath = requestPath;
        if (!requestPath.EndsWith(StarfieldNormalMapSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var candidate = requestPath[..^StarfieldNormalMapSuffix.Length];
        if (!IsStarfieldMaterialPath(candidate))
        {
            return false;
        }

        materialPath = candidate;
        return true;
    }

    /// <summary>Splits a role-qualified opacity request back into its real material path.</summary>
    internal static bool TrySplitStarfieldOpacityMapRequest(string requestPath, out string materialPath)
    {
        materialPath = requestPath;
        if (!requestPath.EndsWith(StarfieldOpacityMapSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var candidate = requestPath[..^StarfieldOpacityMapSuffix.Length];
        if (!IsStarfieldMaterialPath(candidate))
        {
            return false;
        }

        materialPath = candidate;
        return true;
    }

    /// <summary>
    ///     True when <paramref name="materialPath" /> exists in the database but resolves NO diffuse
    ///     in any form — neither a texture nor a flat replacement colour. That population is engine
    ///     content deliberately authored without an albedo: normal-only detail decals (bolts/trims),
    ///     glow-only strips, occlusion boxes, and <c>BlankNoRender</c> placeholders (measured 14k
    ///     placed shape instances in Akila City alone). The engine draws them through channels this
    ///     renderer does not implement yet — or never draws them — so the correct near-term treatment
    ///     is to SKIP the shape; binding the white fallback paints every building with bright white
    ///     overlay geometry. A material MISSING from the database returns false: that is broken
    ///     content and should stay loudly visible.
    /// </summary>
    internal static bool IsStarfieldNoDrawMaterial(
        string materialPath, IReadOnlyList<INifTextureSource> sources)
    {
        if (!IsStarfieldMaterialPath(materialPath))
        {
            return false;
        }

        var database = GetMaterialDatabase(sources);
        return database is not null &&
               database.Contains(materialPath) &&
               !database.ResolveDiffuseSlot(materialPath).IsResolved;
    }

    private static StarfieldMaterialDatabase? GetMaterialDatabase(IReadOnlyList<INifTextureSource> sources)
    {
        for (var pin = t_pinnedDatabase; pin is not null; pin = pin.Outer)
        {
            if (ReferenceEquals(pin.Sources, sources))
            {
                return pin.Get();
            }
        }

        return GetCurrentMaterialDatabase(sources, out _, out _);
    }

    /// <summary>The database as the declared mounts hold it now: checked against the disk during the call.</summary>
    private static StarfieldMaterialDatabase? GetCurrentMaterialDatabase(
        IReadOnlyList<INifTextureSource> sources,
        out IReadOnlyList<(SelectedAssetTextureSource Source, AssetSelectionReceipt Receipt)> databaseReads,
        out bool held)
    {
        if (sources.Any(source => source is SelectedAssetTextureSource))
        {
            return SelectedMaterialDatabases.GetValue(sources, static _ => new SelectedDatabaseCache())
                .Get(sources, out databaseReads, out held);
        }

        databaseReads = [];
        held = true;
        var lazy = MaterialDatabases.GetValue(
            sources,
            _ => new Lazy<StarfieldMaterialDatabase?>(
                () => LoadMaterialDatabase(sources), LazyThreadSafetyMode.ExecutionAndPublication));
        return lazy.Value;
    }

    private static StarfieldMaterialDatabase? LoadMaterialDatabase(IReadOnlyList<INifTextureSource> sources,
        List<(SelectedAssetTextureSource Source, AssetSelectionReceipt Receipt)>? reads = null)
    {
        foreach (var source in sources)
        {
            if (source is SelectedAssetTextureSource selected)
            {
                var read = selected.ReadDecoded(StarfieldMaterialDatabasePath,
                    static bytes => StarfieldMaterialDatabase.Parse(bytes));
                reads?.Add((selected, read.Receipt));
                if (read.Value is not null) return read.Value;
                if (read.Receipt.Status == AssetSelectionStatus.Ambiguous) return null;
                continue;
            }
            if (source.TryLoadRaw(StarfieldMaterialDatabasePath) is { Length: > 0 } raw &&
                StarfieldMaterialDatabase.Parse(raw) is { } database)
            {
                return database;
            }
        }

        return null;
    }

    private static string FormatNullable<T>(T? value) where T : struct, IFormattable
    {
        return value.HasValue ? value.Value.ToString(null, CultureInfo.InvariantCulture) : string.Empty;
    }

    /// <summary>
    ///     Loads <paramref name="materialPath" /> from the first source that has it, parses the
    ///     BGSM/BGEM, and returns its diffuse texture path normalized for archive lookup. Returns
    ///     <c>null</c> when the material is absent, unparseable, or carries no diffuse slot.
    /// </summary>
    internal static string? ResolveDiffuseTexturePath(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        var diffuse = ResolveMaterial(materialPath, sources)?.Diffuse;
        return string.IsNullOrEmpty(diffuse) ? null : NifTexturePathUtility.Normalize(diffuse);
    }

    /// <summary>
    ///     Loads <paramref name="materialPath" /> from the first source that has it and parses it.
    ///     Returns <c>null</c> when the material is absent or unparseable. The path is normalized
    ///     first: FO4 shaders commonly bake absolute developer build paths into the material Name
    ///     (e.g. <c>C:\Projects\Fallout4\Build\PC\Data\materials\…\SDMart1Letters.BGSM</c>) — without
    ///     peeling to the Data-relative form the archive lookup misses and the material's render
    ///     state (alpha cutout, two-sided, specular) silently never applies.
    /// </summary>
    internal static BgsmMaterial? ResolveMaterial(
        string materialPath,
        IReadOnlyList<INifTextureSource> sources)
    {
        var normalized = NifTexturePathUtility.Normalize(materialPath);
        foreach (var source in sources)
        {
            if (source is SelectedAssetTextureSource selected)
            {
                var read = selected.ReadDecoded(normalized, BgsmMaterial.Parse);
                if (read.Value is not null) return read.Value;
                if (read.Receipt.Status == AssetSelectionStatus.Ambiguous) return null;
                continue;
            }
            var raw = source.TryLoadRaw(normalized);
            if (raw is not null)
            {
                return BgsmMaterial.Parse(raw);
            }
        }

        return null;
    }
}
