using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     GUI-facing service wrapping the NPC render/export pipelines.
///     No Spectre.Console dependency — suitable for WinUI 3 consumption.
/// </summary>
internal sealed partial class NpcBrowserService : IDisposable
{
    private static readonly Logger Log = Logger.Instance;

    // Shared caches (same as CLI pipelines)
    private readonly NpcCompositionCaches _compositionCaches = new();

    // Pre-resolved appearances from DMP (null for ESM-only mode)
    private readonly Dictionary<uint, NpcAppearance>? _dmpAppearances;
    private readonly BethesdaGame _game;

    /// <summary>The retained source game's identity, used to validate explicit preview requests before composition.</summary>
    internal BethesdaGame Game => _game;
    private readonly MeshArchiveSet _meshArchives;

    // Composition caches contain ordinary dictionaries, and generated FaceGen/EGT keys are stable
    // per actor. Keep each compose/capture/evict transaction exclusive so a concurrent preview,
    // export, render, or batch item cannot evict another operation's in-flight payload.
    private readonly NpcBrowserOperationGate _operationGate = new();
    private readonly NpcModelFamilyAnimations _modelFamilyAnimations = new();
    private readonly string _pluginName;
    private readonly NpcRenderCaches _renderCaches = new();

    private readonly NpcAppearanceResolver _resolver;

    // MW-ACTORS-VIEW: a Morrowind source's actors come from its TES3 records (null for every other source); its
    // resolver is then empty, so no TES4-family member of this service finds a Morrowind actor.
    private readonly MorrowindActorSource? _morrowind;
    private readonly NifTextureResolver _textureResolver;
    private readonly string[] _textureSourcePaths;
    private RetiredResourceDisposal? _retiredResources;
    private readonly AssetDependencyCache _actorMeshDependencies = new();
    private readonly AssetDependencyCache _actorTextureDependencies = new();
    // World rendering asks for these admission keys on every frame. Meshes and textures share
    // the bounded stat-probe lifetime used by other placed models; actual reads still revalidate.
    internal string GetAssetCacheIdentity(string key) =>
        _actorMeshDependencies.Qualify(_meshArchives.Selection, key, "meshes/__actor_dependencies__.nif", AssetProbeFreshness.Recent) +
        _actorTextureDependencies.Qualify(_textureResolver.AssetSelection, key, "textures/__actor_dependencies__.dds", AssetProbeFreshness.Recent);
    internal void RememberActorAssets(string key, IReadOnlyList<AssetSelectionReceipt> receipts)
    {
        _actorMeshDependencies.Remember(key, receipts.Where(r => r.PlanIdentity == _meshArchives.Selection.Plan.Identity).ToArray());
        if (_textureResolver.AssetSelection is { } textures)
            _actorTextureDependencies.Remember(key, receipts.Where(r => r.PlanIdentity == textures.Plan.Identity).ToArray());
    }
    private void ClearSelectedCompositionCaches()
    {
        if (!_meshArchives.RequiresActualReadReceipt) return;
        _compositionCaches.EgmFiles.Clear();
        _compositionCaches.EgtFiles.Clear();
        _compositionCaches.SkeletonPlans.Clear();
    }
    internal IReadOnlyList<AssetSelectionReceipt> AssetReceipts => _meshArchives.Selection.Receipts()
        .Concat(_textureResolver.AssetSelection?.Receipts() ?? []).ToArray();

    private NpcBrowserService(
        NpcAppearanceResolver resolver,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        string[] textureSourcePaths,
        string pluginName,
        Dictionary<uint, NpcAppearance>? dmpAppearances = null,
        OriginalSkyrimWeaponAdjustmentMultiplierResolution? originalSkyrimMultiplier = null,
        MorrowindActorSource? morrowind = null)
    {
        _resolver = resolver;
        _morrowind = morrowind;
        _meshArchives = meshArchives;
        _textureResolver = textureResolver;
        _textureSourcePaths = (string[])textureSourcePaths.Clone();
        _pluginName = pluginName;
        _game = ResolveGame(resolver.Game, pluginName);
        _dmpAppearances = dmpAppearances;
        _originalSkyrimMultiplier = originalSkyrimMultiplier;
    }

    public int NpcCount => _morrowind?.NpcCount ?? _dmpAppearances?.Count ?? _resolver.NpcCount;
    public int CreatureCount => _morrowind?.CreatureCount ?? _resolver.CreatureCount;
    public int RaceCount => _resolver.RaceCount;
    public bool IsDmpMode => _dmpAppearances != null;

    public void Dispose()
    {
        _operationGate.DisposeResources(() =>
        {
            if (_retiredResources is null)
            {
                var retired = new RetiredResourceDisposal();
                retired.Add(_meshArchives, "actor mesh archives");
                retired.Add(_textureResolver, "actor texture sources");
                _retiredResources = retired;
            }
            _retiredResources.Dispose();
        });
    }

    /// <summary>
    ///     Prefers the game established from record structure over a master-file name. Filename
    ///     inference remains a fallback for incomplete legacy scans and renamed plugins therefore
    ///     retain the authoritative family decoded by the appearance index.
    /// </summary>
    internal static BethesdaGame ResolveGame(BethesdaGame indexedGame, string pluginName)
    {
        return indexedGame != BethesdaGame.Unknown
            ? indexedGame
            : GameProfiles.ResolveByNames([pluginName]) ?? BethesdaGame.Unknown;
    }

    /// <summary>
    ///     Creates a browser service for an ESM and its discovered mesh/texture archives, or <c>null</c> if assets can't
    ///     be opened.
    /// </summary>
    public static NpcBrowserService? TryCreate(
        byte[] esmData,
        bool bigEndian,
        string esmPath,
        BsaDiscoveryResult bsaPaths)
    {
        return TryCreate(
            esmData,
            bigEndian,
            esmPath,
            bsaPaths,
            null,
            default);
    }

    internal static NpcBrowserService? TryCreate(
        byte[] esmData,
        bool bigEndian,
        string esmPath,
        BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (!bsaPaths.HasMeshes)
        {
            return null;
        }

        return TryCreateCore(
            () => NpcAppearanceResolver.Build(
                esmData,
                bigEndian,
                timing => LogAppearanceIndexTiming(timing, "whole-file-rescan"),
                cancellationToken,
                LocalizedStringTables.TryLoad(esmPath)),
            esmPath,
            bsaPaths,
            progress,
            "whole-file-rescan",
            cancellationToken);
    }

    /// <summary>
    ///     Creates an ESM browser from the session's retained record descriptors and memory mapping.
    ///     This is the GUI path: it reads only appearance-relevant record payloads and never rereads
    ///     or rescans the complete plugin.
    /// </summary>
    internal static NpcBrowserService? TryCreateFromAnalyzedEsm(
        IMemoryAccessor esmAccessor,
        long esmLength,
        EsmRecordScanResult analyzedRecords,
        bool bigEndian,
        string esmPath,
        BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress>? progress = null,
        CancellationToken cancellationToken = default,
        LoadOrderSelectionView? selectedSources = null,
        bool useExternalStrings = true)
    {
        ArgumentNullException.ThrowIfNull(esmAccessor);
        ArgumentNullException.ThrowIfNull(analyzedRecords);
        if (!bsaPaths.HasMeshes || analyzedRecords.MainRecords.Count == 0)
        {
            return null;
        }

        return TryCreateCore(
            () => NpcAppearanceResolver.Build(
                esmAccessor,
                esmLength,
                analyzedRecords.MainRecords,
                bigEndian,
                analyzedRecords.Game,
                timing => LogAppearanceIndexTiming(timing, "analyzed-session-index"),
                cancellationToken,
                useExternalStrings ? LocalizedStringTables.TryLoad(esmPath) : null),
            esmPath,
            bsaPaths,
            progress,
            "analyzed-session-index",
            cancellationToken,
            analyzedRecords.Game == BethesdaGame.Skyrim && selectedSources is not null
                ? OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(selectedSources, cancellationToken)
                : null);
    }

    /// <summary>Opens configured assets around an explicitly selected appearance resolver.</summary>
    internal static NpcBrowserService? TryCreateFromResolver(
        NpcAppearanceResolver resolver,
        string primaryPath,
        BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress>? progress = null,
        CancellationToken cancellationToken = default,
        LoadOrderSelectionView? selectedSources = null,
        OriginalSkyrimWeaponAdjustmentMultiplierResolution? originalSkyrimMultiplier = null)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        if (originalSkyrimMultiplier is not null &&
            (resolver.Game != BethesdaGame.Skyrim || selectedSources is not null))
        {
            throw new ArgumentException("A detached original Skyrim setting resolution requires a Skyrim resolver and no competing selected source view.",
                nameof(originalSkyrimMultiplier));
        }
        if (!bsaPaths.HasMeshes) { return null; }
        var multiplier = resolver.Game == BethesdaGame.Skyrim && selectedSources is not null
            ? OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(selectedSources, cancellationToken)
            : originalSkyrimMultiplier;
        return TryCreateCore(() => resolver, primaryPath, bsaPaths, progress,
            "selected-load-order", cancellationToken, multiplier);
    }

    /// <summary>
    ///     Creates the Actors service of a Morrowind record collection (TES3) and its archives (MW-ACTORS-VIEW): the
    ///     actors are composed from the TES3 records by <see cref="MorrowindActorSource" />, never through the
    ///     TES4-family appearance index, whose resolver stays empty. Null when no archive holds meshes.
    /// </summary>
    /// <exception cref="ArgumentException">The collection is not a TES3 collection.</exception>
    internal static NpcBrowserService? TryCreateMorrowind(
        RecordCollection records,
        string primaryPath,
        BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(bsaPaths);
        if (!records.IsTes3)
        {
            throw new ArgumentException("A Morrowind actor source needs TES3 records.", nameof(records));
        }

        if (!bsaPaths.HasMeshes) { return null; }
        return TryCreateCore(() => NpcAppearanceResolver.Empty(BethesdaGame.Morrowind), primaryPath, bsaPaths,
            progress, "morrowind-records", cancellationToken,
            morrowindFactory: () => new MorrowindActorSource(records));
    }

    private static NpcBrowserService? TryCreateCore(
        Func<NpcAppearanceResolver> resolverFactory,
        string esmPath,
        BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress>? progress,
        string recordSource,
        CancellationToken cancellationToken,
        OriginalSkyrimWeaponAdjustmentMultiplierResolution? originalSkyrimMultiplier = null,
        Func<MorrowindActorSource>? morrowindFactory = null,
        Dictionary<uint, NpcAppearance>? dmpAppearances = null)
    {
        var totalTimer = Stopwatch.StartNew();
        Log.Info(
            "NPC Browser load started for '{0}' source={1}; CPU record/archive preparation only " +
            "(renderer and shaders remain cold until actor selection).",
            Path.GetFileName(esmPath),
            recordSource);

        progress?.Report(new NpcBrowserLoadProgress(
            recordSource == "analyzed-session-index"
                ? NpcBrowserLoadStage.ReusingRecordIndex
                : NpcBrowserLoadStage.ReadingEsm,
            recordSource == "analyzed-session-index"
                ? "Reusing analyzed ESM record index..."
                : "Scanning NPC records..."));

        var resolver = TimeLoadStage(
            NpcBrowserLoadStage.DecodingAppearanceRecords,
            recordSource == "selected-load-order" ? "Using selected NPC appearance records..." : "Reading NPC appearance records...",
            resolverFactory,
            progress,
            $"source={recordSource}");
        cancellationToken.ThrowIfCancellationRequested();
        resolver.DescribeSingleSource(esmPath);

        MeshArchiveSet? meshArchives = null;
        NifTextureResolver? textureResolver = null;
        NpcBrowserService? service = null;
        try
        {
            // Own each result before TimeLoadStage invokes the synchronous completion callback.
            meshArchives = TimeLoadStage(
                NpcBrowserLoadStage.IndexingMeshArchives,
                "Indexing mesh archives...",
                () => meshArchives = bsaPaths.MeshPlan is { } meshPlan ? MeshArchiveSet.Open(meshPlan) : MeshArchiveSet.Open(
                    bsaPaths.MeshesBsaPaths[0],
                    bsaPaths.MeshesBsaPaths.Length > 1 ? bsaPaths.MeshesBsaPaths[1..] : null),
                progress,
                $"archives={bsaPaths.MeshesBsaPaths.Length}");
            cancellationToken.ThrowIfCancellationRequested();
            textureResolver = TimeLoadStage(
                NpcBrowserLoadStage.IndexingTextureArchives,
                "Indexing texture archives...",
                () => textureResolver = new NifTextureResolver(
                    bsaPaths.TexturePlan ?? AssetSourcePlan.FromPaths(bsaPaths.TexturesBsaPaths)),
                progress,
                $"archives={bsaPaths.TexturesBsaPaths.Length}");
            cancellationToken.ThrowIfCancellationRequested();

            service = new NpcBrowserService(
                resolver,
                meshArchives,
                textureResolver,
                (bsaPaths.TexturePlan?.Mounts.Select(m => m.Path) ?? bsaPaths.TexturesBsaPaths).ToArray(),
                Path.GetFileName(esmPath), dmpAppearances: dmpAppearances, originalSkyrimMultiplier: originalSkyrimMultiplier,
                morrowind: morrowindFactory?.Invoke());
            textureResolver = null;

            totalTimer.Stop();
            var detail =
                $"source={recordSource} npcs={service.NpcCount} creatures={service.CreatureCount} " +
                $"races={service.RaceCount}";
            Log.Info(
                "NPC Browser load completed in {0:N2} ms ({1}).",
                totalTimer.Elapsed.TotalMilliseconds,
                detail);
            progress?.Report(new NpcBrowserLoadProgress(
                NpcBrowserLoadStage.Complete,
                $"Loaded {service.NpcCount + service.CreatureCount:N0} actors",
                totalTimer.Elapsed,
                detail));
            return service;
        }
        catch (Exception failure)
        {
            var retired = new RetiredResourceDisposal();
            if (service != null)
            {
                retired.Add(service, "actor browser service");
            }
            else
            {
                retired.Add(textureResolver, "actor texture sources");
                retired.Add(meshArchives, "actor mesh archives");
            }

            try
            {
                retired.Dispose();
            }
            catch (Exception cleanupFailure)
            {
                // Preserve the load/callback exception and keep failed releases available for retry.
                failure.Data["NpcBrowserLoadCleanupFailure"] = cleanupFailure;
                failure.Data["NpcBrowserLoadCleanupResources"] = retired;
            }

            throw;
        }
    }

    private static T TimeLoadStage<T>(
        NpcBrowserLoadStage stage,
        string message,
        Func<T> action,
        IProgress<NpcBrowserLoadProgress>? progress,
        string detail)
    {
        progress?.Report(new NpcBrowserLoadProgress(stage, message, Detail: detail));
        var timer = Stopwatch.StartNew();
        try
        {
            var result = action();
            timer.Stop();
            Log.Info(
                "NPC Browser load stage={0} outcome=completed elapsed={1:N2} ms {2}.",
                stage,
                timer.Elapsed.TotalMilliseconds,
                detail);
            progress?.Report(new NpcBrowserLoadProgress(stage, message, timer.Elapsed, detail));
            return result;
        }
        catch
        {
            timer.Stop();
            Log.Info(
                "NPC Browser load stage={0} outcome=failed elapsed={1:N2} ms {2}.",
                stage,
                timer.Elapsed.TotalMilliseconds,
                detail);
            throw;
        }
    }

    private static void LogAppearanceIndexTiming(NpcAppearanceIndexBuildTiming timing, string source)
    {
        Log.Info(
            "NPC Browser appearance-index stage={0} elapsed={1:N2} ms source={2} " +
            "recordsVisited={3:N0} recordsDecoded={4:N0} bytesRead={5:N0}.",
            timing.Stage,
            timing.Elapsed.TotalMilliseconds,
            source,
            timing.RecordsVisited,
            timing.RecordsDecoded,
            timing.BytesRead);
    }

    /// <summary>
    ///     Creates a service from a DMP memory dump, using a game Data directory for ESM and BSA assets.
    ///     Resolves all NPC appearances from DMP runtime memory at initialization time.
    /// </summary>
    public static NpcBrowserService? TryCreateFromDmp(
        MemoryMappedViewAccessor accessor,
        long fileSize,
        MinidumpInfo minidumpInfo,
        EsmRecordScanResult scanResult,
        RecordCollection captured,
        NpcAppearanceResolver resolver,
        string esmPath,
        BsaDiscoveryResult bsaPaths,
        IProgress<NpcBrowserLoadProgress> progress,
        CancellationToken cancellationToken)
    {
        if (!bsaPaths.HasMeshes)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        resolver.DescribeSingleSource(esmPath);
        resolver.UseCapturedCreatures(captured.Creatures);
        var pluginName = Path.GetFileName(esmPath);

        // Get NPC_ entries from DMP runtime hash table (FormType 0x2A = NPC_)
        var npcEntries = scanResult.RuntimeEditorIds
            .Where(e => e.FormType == 0x2A)
            .ToList();

        var dmpAppearances = new Dictionary<uint, NpcAppearance>();
        var parsed = captured.Npcs.ToLookup(npc => npc.FormId);
        RuntimeStructReader? structReader = null;
        foreach (var entry in npcEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.TesFormOffset is not { } offset || dmpAppearances.ContainsKey(entry.FormId)) continue;

            // Reuse an already decoded runtime struct. Only probe memory again when the parser
            // retained a carved NPC_ at another offset or did not recover this actor.
            var npc = parsed[entry.FormId].FirstOrDefault(record => record.Offset == offset);
            if (npc is null)
            {
                structReader ??= RuntimeStructReader.CreateWithAutoDetect(accessor, fileSize, minidumpInfo,
                    scanResult.RuntimeRefrFormEntries, npcEntries);
                npc = structReader.ReadRuntimeNpc(entry);
            }
            if (npc is not null)
                dmpAppearances.Add(entry.FormId, resolver.ResolveFromDmpRecord(npc, pluginName));
        }

        foreach (var npc in captured.Npcs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!dmpAppearances.ContainsKey(npc.FormId))
                dmpAppearances.Add(npc.FormId, resolver.ResolveFromDmpRecord(npc, pluginName));
        }

        if (dmpAppearances.Count == 0 && resolver.CreatureCount == 0)
        {
            Log.Warn("No captured actors could be resolved for DMP browsing");
            return null;
        }

        Log.Info(
            "Resolved {0} captured NPC appearances and {1} captured creatures for DMP browsing",
            dmpAppearances.Count,
            resolver.CreatureCount);

        return TryCreateCore(() => resolver, esmPath, bsaPaths, progress, "capture-with-master",
            cancellationToken, dmpAppearances: dmpAppearances);
    }

    /// <summary>
    ///     Auto-detects ESM endianness by comparing TES4 header data size as LE vs BE.
    /// </summary>
    internal static bool DetectEsmBigEndian(byte[] esmData)
    {
        if (esmData.Length < 8)
        {
            return false;
        }

        // TES4 header: bytes 0-3 = "TES4", bytes 4-7 = data size
        var sizeLE = BitConverter.ToUInt32(esmData, 4);
        var sizeBE = (uint)((esmData[4] << 24) | (esmData[5] << 16) | (esmData[6] << 8) | esmData[7]);

        // TES4 data size is typically < 1 KB; never > 1 MB
        if (sizeBE < sizeLE && sizeBE < 0x100000)
        {
            return true;
        }

        return false;
    }

    /// <summary>Returns the browsable actor list (from ESM or DMP), optionally limited to named actors.</summary>
    public List<NpcListItem> GetNpcList(bool namedOnly = false)
    {
        using var operation = _operationGate.Enter();

        if (_morrowind is not null)
        {
            return _morrowind.GetActorList(namedOnly);
        }

        if (_dmpAppearances != null)
        {
            return GetNpcListFromDmp(namedOnly);
        }

        var npcs = _resolver.GetAllNpcs();
        var creatures = _resolver.GetAllCreatures();
        var list = new List<NpcListItem>(npcs.Count + creatures.Count);

        foreach (var (formId, npc) in npcs)
        {
            if (namedOnly && string.IsNullOrEmpty(npc.FullName))
            {
                continue;
            }

            list.Add(new NpcListItem(formId, npc.EditorId, npc.FullName, npc.IsFemale, npc.RaceFormId));
        }

        foreach (var (formId, creature) in creatures)
        {
            if (namedOnly && string.IsNullOrEmpty(creature.FullName))
            {
                continue;
            }

            list.Add(new NpcListItem(formId, creature.EditorId, creature.FullName, creature.ResolveBodyModelPath(),
                creature.GetCreatureTypeName(_game)));
        }

        list.Sort((a, b) =>
            string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));

        return list;
    }

    /// <summary>
    ///     Composes an NPC into the renderer-neutral native-viewer scene, or <c>null</c> if the NPC
    ///     can't be resolved. Appearance resolution, FaceGen morphs, equipment, weapon, skeleton,
    ///     and skin assembly all remain owned by the existing NPC composition pipeline.
    /// </summary>
    public BethesdaViewerScene? BuildViewerScene(
        uint npcFormId,
        bool headOnly,
        bool noEquip,
        bool noWeapon,
        bool bindPose = false,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null,
        CancellationToken cancellationToken = default,
        BethesdaViewerHavokSelection? explicitHavokSelection = null,
        bool includeModelFamilyAnimations = false)
    {
        return BuildViewerScene(npcFormId, new NpcCompositionOptions
        {
            HeadOnly = headOnly,
            IncludeEquipment = !noEquip,
            IncludeWeapon = !noEquip && !noWeapon,
            BindPose = bindPose
        }, previewPlayerLevel, generation, cancellationToken, explicitHavokSelection, includeModelFamilyAnimations);
    }

    /// <summary>Composes a source-bound native scene with the caller's existing morph, equipment, and pose options.</summary>
    /// <param name="npcFormId">Selected actor identity in this service's source view.</param>
    /// <param name="options">Composition options shared with render and export workflows.</param>
    /// <param name="previewPlayerLevel">Optional level used by existing actor resolution.</param>
    /// <param name="generation">Optional repeatable inventory generation.</param>
    /// <param name="cancellationToken">Cancels preparation before publication.</param>
    /// <param name="explicitHavokSelection">An explicit source clip taking precedence over the authored initial preview pose.</param>
    /// <param name="includeModelFamilyAnimations">Retain the assembled skeleton path so Browse can discover its KFs.</param>
    /// <returns>The prepared scene, including source receipts and owned generated textures, or null if unresolved.</returns>
    internal BethesdaViewerScene? BuildViewerScene(
        uint npcFormId,
        NpcCompositionOptions options,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null,
        CancellationToken cancellationToken = default,
        BethesdaViewerHavokSelection? explicitHavokSelection = null,
        bool includeModelFamilyAnimations = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        if (_morrowind is not null)
        {
            // Morrowind has no separate head, morph or pose option: the plan is the whole actor (MW-ACTORS-VIEW).
            return BuildMorrowindScene(npcFormId, creature: false, cancellationToken);
        }

        ClearSelectedCompositionCaches();
        using var meshReads = _meshArchives.Selection.CaptureReads();
        using var textureReads = _textureResolver.AssetSelection?.CaptureReads();
        var appearance = ResolveAppearance(npcFormId, previewPlayerLevel, generation);
        if (appearance == null)
        {
            return null;
        }

        if (_game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76)
        {
            if (explicitHavokSelection is not null)
                throw new NotSupportedException("Explicit HKX binding requires an original Skyrim NPC.");

            var scene = FalloutActorSceneBuilder.Build(appearance, options, _meshArchives, _textureResolver,
                _textureSourcePaths, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (scene is not null)
            {
                BindActorSourcesAndPortrait(scene, appearance, options.HeadOnly, meshReads, textureReads);
            }
            return scene;
        }

        try
        {
            var plan = NpcCompositionPlanner.CreatePlan(
                appearance,
                _meshArchives,
                _textureResolver,
                _compositionCaches,
                options);
            cancellationToken.ThrowIfCancellationRequested();
            var exportScene = NpcCompositionExportAdapter.BuildNpc(
                plan,
                _meshArchives,
                _textureResolver,
                _compositionCaches);
            cancellationToken.ThrowIfCancellationRequested();

            if (exportScene == null || exportScene.MeshParts.Count == 0)
            {
                return null;
            }

            var viewerScene = BethesdaViewerSceneGlbAdapter.FromGlbScene(
                exportScene,
                BuildNpcSourceLabel(appearance, generation),
                BethesdaViewerScenePurpose.NpcAppearance,
                game: _game,
                textureSourcePaths: _textureSourcePaths);
            if (_game == BethesdaGame.Skyrim && !IsDmpMode && !options.HeadOnly &&
                (!options.BindPose || explicitHavokSelection is not null))
                SkyrimActorPoseFallback.Try(viewerScene, "pose of the bow",
                    () => PrepareFixedHavokAttachments(viewerScene, plan, cancellationToken));
            if (explicitHavokSelection is { } selected)
            {
                AttachExplicitHavokAnimation(viewerScene, selected.AnimationPath, selected.SkeletonPath,
                    selected.TimeSeconds, cancellationToken);
            }
            else if (_game == BethesdaGame.Skyrim && !IsDmpMode && !options.BindPose && !options.HeadOnly)
            {
                if (!SkyrimActorPoseFallback.Try(viewerScene, "start pose",
                        () => AttachAuthoredInitialHavokPose(viewerScene, plan, cancellationToken)))
                    SkyrimActorPoseFallback.Attach(viewerScene, appearance, _meshArchives, cancellationToken);
            }
            BindActorSourcesAndPortrait(viewerScene, appearance, options.HeadOnly, meshReads, textureReads);
            if (includeModelFamilyAnimations && BethesdaViewerActorIdleAnimation.AppliesTo(_game) && !options.HeadOnly &&
                plan.Skeleton is { } skeleton)
                viewerScene.ModelFamilySkeletonPath = skeleton.SkeletonNifPath;
            CaptureReferencedGeneratedTextures(viewerScene, appearance);
            viewerScene.ActorIdlePose =
                _game == BethesdaGame.Skyrim || options.HeadOnly ? null : plan.Skeleton?.IdlePose;
            NpcBoundaryVertexStitcher.PopulateViewerSceneBoundaryGroups(viewerScene);
            return viewerScene;
        }
        finally
        {
            EvictNpcGeneratedTextures(appearance);
        }
    }

    /// <summary>Binds the assets read during this composition and frames the assembled actor for gallery capture.</summary>
    private void BindActorSourcesAndPortrait(BethesdaViewerScene scene, NpcAppearance appearance, bool headOnly,
        AssetSelectionSession.AssetReadScope meshReads, AssetSelectionSession.AssetReadScope? textureReads)
    {
        scene.TexturePlan = _textureResolver.AssetSelection?.Plan;
        scene.AssetReadReceipts = meshReads.Receipts.Concat(textureReads?.Receipts ?? []).Distinct().ToArray();
        scene.AssetUses = SceneAssetUses.WithResolvedTextureReads(scene.AssetUses, _textureResolver, scene.AssetReadReceipts)
            .Bind(scene.AssetReadReceipts);
        scene.ActorPortrait = headOnly ? null : BethesdaActorPortraitPolicy.Bind(scene, appearance);
    }

    /// <summary>
    ///     Composes a creature into the renderer-neutral native-viewer scene, or <c>null</c> if the
    ///     creature can't be resolved. The existing record-driven skeleton, body, weapon, and skin
    ///     assembly remains unchanged.
    /// </summary>
    public BethesdaViewerScene? BuildCreatureViewerScene(uint creatureFormId, bool bindPose = false,
        CancellationToken cancellationToken = default, bool includeModelFamilyAnimations = false)
    {
        return BuildCreatureViewerScene(creatureFormId, new CreatureCompositionOptions
        {
            IncludeWeapon = true,
            BindPose = bindPose
        }, cancellationToken, includeModelFamilyAnimations);
    }

    /// <summary>Composes the same full creature scene while preserving existing command composition choices.</summary>
    internal BethesdaViewerScene? BuildCreatureViewerScene(uint creatureFormId, CreatureCompositionOptions options,
        CancellationToken cancellationToken = default, bool includeModelFamilyAnimations = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        if (_morrowind is not null)
        {
            return BuildMorrowindScene(creatureFormId, creature: true, cancellationToken);
        }

        using var meshReads = _meshArchives.Selection.CaptureReads();
        using var textureReads = _textureResolver.AssetSelection?.CaptureReads();
        ClearSelectedCompositionCaches();
        var creatures = _resolver.GetAllCreatures();
        if (!creatures.TryGetValue(creatureFormId, out var creature))
        {
            return null;
        }

        if (creature.SkeletonPath == null || creature.BodyModelPaths is not { Length: > 0 })
        {
            return null;
        }

        var plan = CreatureCompositionPlanner.CreatePlan(
            creature,
            _meshArchives,
            _resolver,
            options);
        if (plan != null)
        {
            Log.Info(
                "NPC Browser creature animation formId=0x{0:X8} source={1} composedOverrides={2:N0}.",
                creatureFormId,
                plan.AnimationSourcePath ?? "(bind/rest pose)",
                plan.AnimationOverrides?.Count ?? 0);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var exportScene = plan == null ? null : NpcCompositionExportAdapter.BuildCreature(plan, _meshArchives);
        cancellationToken.ThrowIfCancellationRequested();

        if (exportScene == null || exportScene.MeshParts.Count == 0)
        {
            return null;
        }

        var viewerScene = BethesdaViewerSceneGlbAdapter.FromGlbScene(
            exportScene,
            BuildCreatureSourceLabel(creatureFormId, creature),
            BethesdaViewerScenePurpose.CreatureAppearance,
            game: _game,
            textureSourcePaths: _textureSourcePaths);
        viewerScene.TexturePlan = _textureResolver.AssetSelection?.Plan;
        viewerScene.AssetReadReceipts = meshReads.Receipts.Concat(textureReads?.Receipts ?? []).Distinct().ToArray();
        viewerScene.AssetUses = BethesdaMultitool.Core.Formats.Nif.Rendering.Scene.SceneAssetUses.WithResolvedTextureReads(
                viewerScene.AssetUses, _textureResolver, viewerScene.AssetReadReceipts).Bind(viewerScene.AssetReadReceipts);
        viewerScene.ActorIdlePose = plan?.IdlePose;
        if (includeModelFamilyAnimations && BethesdaViewerActorIdleAnimation.AppliesTo(_game) && plan is not null)
            viewerScene.ModelFamilySkeletonPath = plan.SkeletonNifPath;
        NpcBoundaryVertexStitcher.PopulateViewerSceneBoundaryGroups(viewerScene);
        return viewerScene;
    }

    /// <summary>
    /// Static world preview through the same actor assembler. Morph/skeleton working caches do not
    /// accumulate across a world's actor population; retained scenes belong to the mesh LRU.
    /// </summary>
    internal BethesdaViewerScene? BuildWorldViewerScene(uint formId, bool creature,
        CancellationToken cancellationToken)
    {
        using var operation = _operationGate.Enter();
        try
        {
            return creature
                ? BuildCreatureViewerScene(formId, cancellationToken: cancellationToken)
                : BuildViewerScene(formId, headOnly: false, noEquip: false, noWeapon: false,
                    cancellationToken: cancellationToken);
        }
        finally
        {
            _compositionCaches.EgmFiles.Clear();
            _compositionCaches.EgtFiles.Clear();
            _compositionCaches.SkeletonPlans.Clear();
            _textureResolver.ReleaseDecodedTextures();
        }
    }

    /// <summary>
    ///     The last refusal of a Morrowind actor (MW-ACTORS-VIEW), for the view's one plain sentence; null for a drawn
    ///     actor, an actor never asked, or a source that is not Morrowind's.
    /// </summary>
    internal MorrowindActorRefusalReport? MorrowindRefusal(uint formId) => _morrowind?.LastRefusal(formId);

    /// <summary>
    ///     The "not drawn" line of a Morrowind actor's last build (MW-ACTORS-VIEW): its plan notes and its skipped
    ///     parts by kind, items by their display names; empty for a source that is not Morrowind's.
    /// </summary>
    internal IReadOnlyList<MorrowindNotDrawnGroup> MorrowindNotDrawn(uint formId) =>
        _morrowind?.LastNotDrawn(formId) ?? [];

    /// <summary>
    ///     The parts and shapes a Morrowind actor's last build left out (MW-ACTORS-VIEW), for the command line; empty
    ///     for a source that is not Morrowind's.
    /// </summary>
    internal IReadOnlyList<MorrowindSceneSkip> MorrowindSkips(uint formId) => _morrowind?.LastSkips(formId) ?? [];

    /// <summary>The display name of a Morrowind item id (its FNAM), else the id (MW-ACTORS-VIEW).</summary>
    internal string MorrowindItemName(string id) => _morrowind?.ItemName(id) ?? id;

    /// <summary>
    ///     A Morrowind actor's scene from its plan, carrying the same read receipts and asset uses the TES4-family
    ///     scenes carry, so a later tile can state its inputs. Called under the operation gate.
    /// </summary>
    private BethesdaViewerScene? BuildMorrowindScene(uint formId, bool creature, CancellationToken cancellationToken)
    {
        using var meshReads = _meshArchives.Selection.CaptureReads();
        using var textureReads = _textureResolver.AssetSelection?.CaptureReads();
        var scene = _morrowind!.BuildScene(formId, creature, _meshArchives, _textureSourcePaths, cancellationToken);
        if (scene is null)
        {
            return null;
        }

        scene.TexturePlan = _textureResolver.AssetSelection?.Plan;
        scene.AssetReadReceipts = meshReads.Receipts.Concat(textureReads?.Receipts ?? []).Distinct().ToArray();
        scene.AssetUses = BethesdaMultitool.Core.Formats.Nif.Rendering.Scene.SceneAssetUses.WithResolvedTextureReads(
            scene.AssetUses, _textureResolver, scene.AssetReadReceipts).Bind(scene.AssetReadReceipts);
        return scene;
    }

    /// <summary>
    ///     Binds the idle an Oblivion, Fallout 3 or New Vegas actor's static pose was sampled from and lets its rigid
    ///     parts follow their bones. The scene changes only when a clip is accepted; call before publication.
    /// </summary>
    internal BethesdaViewerActorIdleReport AttachAuthoredIdleAnimation(BethesdaViewerScene scene,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        return BethesdaViewerActorIdleAnimation.Attach(scene, ReadActorIdleSource, cancellationToken);
    }

    private byte[]? ReadActorIdleSource(string virtualPath) =>
        _meshArchives.TryExtractFileBounded(virtualPath, (int)BethesdaViewerKfAnimationBinder.MaximumPayloadBytes,
            out var data, out _, out _)
            ? data
            : null;

    /// <summary>Lists KFs for the assembled actor when the user opens Browse.</summary>
    internal NifModelFamilyAnimationCatalog? DiscoverModelFamilyAnimations(BethesdaViewerScene scene,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var operation = _operationGate.Enter();
        return scene.ModelFamilySkeletonPath is { } path
            ? _modelFamilyAnimations.Discover(scene, path, _meshArchives.Selection, cancellationToken)
            : null;
    }

    /// <summary>Reads a catalogued KF from this actor's current winning mesh source and binds it to the assembled scene.</summary>
    internal BethesdaViewerKfBindingResult LoadModelFamilyAnimation(BethesdaViewerScene scene,
        NifModelFamilyAnimationAsset asset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var operation = _operationGate.Enter();
        return NpcModelFamilyAnimations.Load(scene, asset, _meshArchives.Selection, cancellationToken);
    }

    /// <summary>
    ///     Serializes a native viewer scene to GLB for compatibility/export callers. Generated
    ///     actor textures are restored to the resolver immediately before serialization so the
    ///     export does not depend on the resolver cache lifetime used during composition.
    /// </summary>
    public byte[] ExportViewerSceneToGlb(BethesdaViewerScene scene, bool forCompatibilityPreview = false)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && !forCompatibilityPreview)
            throw new NotSupportedException("Fallout actor export requires the original skin bindings.");

        using var operation = _operationGate.Enter();

        try
        {
            foreach (var (texturePath, texture) in scene.GeneratedTextures)
            {
                _textureResolver.InjectTexture(texturePath, texture);
            }

            var exportScene = BethesdaViewerSceneGlbAdapter.ToGlbScene(scene).WithoutParticleClouds();
            return GlbWriter.WriteToBytes(exportScene, _textureResolver);
        }
        finally
        {
            foreach (var texturePath in scene.GeneratedTextures.Keys)
            {
                _textureResolver.EvictTexture(texturePath);
            }
        }
    }

    /// <summary>Composes and exports an NPC to GLB bytes, or <c>null</c> if the NPC can't be resolved.</summary>
    public byte[]? BuildGlb(uint npcFormId, bool headOnly, bool noEquip, bool noWeapon,
        bool bindPose = false,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null)
    {
        using var operation = _operationGate.Enter();

        var scene = BuildViewerScene(
            npcFormId,
            headOnly,
            noEquip,
            noWeapon,
            bindPose,
            previewPlayerLevel,
            generation);
        return scene == null ? null : ExportViewerSceneToGlb(scene);
    }

    /// <summary>Composes and exports a creature to GLB bytes, or <c>null</c> if the creature can't be resolved.</summary>
    public byte[]? BuildCreatureGlb(uint creatureFormId, bool bindPose = false)
    {
        using var operation = _operationGate.Enter();

        var scene = BuildCreatureViewerScene(creatureFormId, bindPose);
        return scene == null ? null : ExportViewerSceneToGlb(scene);
    }

    /// <summary>
    ///     Composes and renders an NPC to PNG bytes, or <c>null</c> if the NPC can't be resolved or rendered. This
    ///     is the PNG encoding of <see cref="RenderSprite" /> and never cancels; the Actors tab's PNG export takes
    ///     it, so its bytes are the GUI route's bytes.
    /// </summary>
    public byte[]? RenderPng(
        uint npcFormId,
        bool headOnly,
        bool noEquip,
        bool noWeapon,
        int spriteSize,
        float azimuth,
        float elevation,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null)
    {
        var result = RenderSprite(
            npcFormId,
            headOnly,
            noEquip,
            noWeapon,
            spriteSize,
            azimuth,
            elevation,
            previewPlayerLevel,
            generation,
            CancellationToken.None);

        return result == null ? null : PngWriter.EncodeRgba(result.Pixels, result.Width, result.Height);
    }

    /// <summary>
    ///     Composes and rasterizes an NPC to a transparent RGBA sprite, or <c>null</c> if the NPC can't be resolved
    ///     or rendered. The operation gate is held for the whole composition, so a queued caller waits for the one
    ///     in flight. <paramref name="cancellationToken" /> is observed once the gate is entered and again between
    ///     the plan, build and render phases; the rasterizer takes no token, so a request made during the final
    ///     phase is seen only after it completes. A cancellation observed inside the composition still evicts the
    ///     actor's generated textures before the <see cref="OperationCanceledException" /> leaves.
    /// </summary>
    public SpriteResult? RenderSprite(
        uint npcFormId,
        bool headOnly,
        bool noEquip,
        bool noWeapon,
        int spriteSize,
        float azimuth,
        float elevation,
        ushort? previewPlayerLevel,
        ActorInventoryGeneration? generation,
        CancellationToken cancellationToken)
    {
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();

        var appearance = ResolveAppearance(npcFormId, previewPlayerLevel, generation);
        if (appearance == null)
        {
            return null;
        }

        var settings = new NpcRenderSettings
        {
            MeshesBsaPath = string.Empty,
            EsmPath = string.Empty,
            OutputDir = string.Empty,
            HeadOnly = headOnly,
            NoEquip = noEquip,
            NoWeapon = noWeapon,
            SpriteSize = spriteSize
        };

        try
        {
            var plan = NpcCompositionPlanner.CreatePlan(
                appearance,
                _meshArchives,
                _textureResolver,
                _renderCaches.Composition,
                NpcCompositionOptions.From(settings));
            cancellationToken.ThrowIfCancellationRequested();

            var model = NpcCompositionRenderAdapter.BuildNpc(
                plan,
                _meshArchives,
                _textureResolver,
                _renderCaches.Composition,
                _renderCaches.RenderModels);
            if (model == null)
            {
                return null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return NifSpriteRenderer.Render(
                model, _textureResolver, 1.0f, 32, spriteSize, azimuth, elevation, spriteSize);
        }
        finally
        {
            EvictNpcGeneratedTextures(appearance);
        }
    }

    /// <summary>Exports a batch of NPCs to GLB files, reporting progress and honoring cancellation.</summary>
    public async Task BatchExportGlbAsync(
        string outputDir,
        bool headOnly,
        bool noEquip,
        bool noWeapon,
        IProgress<(int Done, int Total, string Name)> progress,
        CancellationToken ct,
        IReadOnlyList<uint>? selectedFormIds = null)
    {
        List<NpcAppearance> appearances;
        using (var operation = _operationGate.Enter())
        {
            appearances = FilterBySelection(GetAllAppearances(), selectedFormIds);
        }

        var total = appearances.Count;

        var settings = new NpcExportSettings
        {
            MeshesBsaPath = string.Empty,
            EsmPath = string.Empty,
            OutputDir = outputDir,
            HeadOnly = headOnly,
            NoEquip = noEquip,
            IncludeWeapon = !noWeapon
        };

        Directory.CreateDirectory(outputDir);
        await Task.Run(() =>
        {
            var done = 0;
            foreach (var npc in appearances)
            {
                ct.ThrowIfCancellationRequested();
                using (_operationGate.Enter())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var plan = NpcCompositionPlanner.CreatePlan(
                            npc,
                            _meshArchives,
                            _textureResolver,
                            _compositionCaches,
                            NpcCompositionOptions.From(settings));
                        var scene = NpcCompositionExportAdapter.BuildNpc(
                            plan,
                            _meshArchives,
                            _textureResolver,
                            _compositionCaches);
                        if (scene != null && scene.MeshParts.Count > 0)
                        {
                            var outputPath = Path.Combine(outputDir, NpcExportFileNaming.BuildFileName(npc));
                            GlbWriter.Write(scene.WithoutParticleClouds(), _textureResolver, outputPath);
                        }
                    }
                    catch
                    {
                        // Skip failures in batch mode
                    }
                    finally
                    {
                        EvictNpcGeneratedTextures(npc);
                    }
                }

                done++;
                progress.Report((done, total, npc.FullName ?? npc.EditorId ?? $"0x{npc.NpcFormId:X8}"));
            }
        }, ct);
    }

    /// <summary>Renders a batch of NPCs to PNG files, reporting progress and honoring cancellation.</summary>
    public async Task BatchRenderPngAsync(
        string outputDir,
        bool headOnly,
        bool noEquip,
        bool noWeapon,
        int spriteSize,
        CameraConfig camera,
        IProgress<(int Done, int Total, string Name)> progress,
        CancellationToken ct,
        IReadOnlyList<uint>? selectedFormIds = null)
    {
        List<NpcAppearance> appearances;
        using (var operation = _operationGate.Enter())
        {
            appearances = FilterBySelection(GetAllAppearances(), selectedFormIds);
        }

        var total = appearances.Count;
        var views = camera.ResolveViews(90f);

        var settings = new NpcRenderSettings
        {
            MeshesBsaPath = string.Empty,
            EsmPath = string.Empty,
            OutputDir = outputDir,
            HeadOnly = headOnly,
            NoEquip = noEquip,
            NoWeapon = noWeapon,
            SpriteSize = spriteSize,
            Camera = camera
        };

        Directory.CreateDirectory(outputDir);
        var caches = new NpcRenderCaches();

        await Task.Run(() =>
        {
            var done = 0;
            foreach (var npc in appearances)
            {
                ct.ThrowIfCancellationRequested();
                using (_operationGate.Enter())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        foreach (var (suffix, azimuth, elevation) in views)
                        {
                            var plan = NpcCompositionPlanner.CreatePlan(
                                npc,
                                _meshArchives,
                                _textureResolver,
                                caches.Composition,
                                NpcCompositionOptions.From(settings));
                            var model = NpcCompositionRenderAdapter.BuildNpc(
                                plan,
                                _meshArchives,
                                _textureResolver,
                                caches.Composition,
                                caches.RenderModels);

                            if (model == null)
                            {
                                continue;
                            }

                            var result = NifSpriteRenderer.Render(
                                model, _textureResolver, 1.0f, 32, spriteSize, azimuth, elevation, spriteSize);
                            if (result == null)
                            {
                                continue;
                            }

                            var name = NpcTextureHelpers.BuildNpcRenderName(npc);
                            var fileName = $"{name}{suffix}.png";
                            PngWriter.SaveRgba(result.Pixels, result.Width, result.Height,
                                Path.Combine(outputDir, fileName));
                        }
                    }
                    catch
                    {
                        // Skip failures in batch mode
                    }
                    finally
                    {
                        EvictNpcGeneratedTextures(npc);
                    }
                }

                done++;
                progress.Report((done, total, npc.FullName ?? npc.EditorId ?? $"0x{npc.NpcFormId:X8}"));
            }
        }, ct);
    }

    /// <summary>Resolves plugin appearance from a captured generation, preserving authoritative DMP appearance and rejecting simulated overrides there.</summary>
    private NpcAppearance? ResolveAppearance(
        uint npcFormId,
        ushort? previewPlayerLevel = null,
        ActorInventoryGeneration? generation = null)
    {
        if (_dmpAppearances != null)
        {
            if (generation is not null)
            {
                throw new InvalidOperationException("Generated inventory previews require a plugin NPC source.");
            }

            return _dmpAppearances.GetValueOrDefault(npcFormId);
        }

        return _resolver.ResolveHeadOnly(npcFormId, _pluginName, previewPlayerLevel, generation);
    }

    /// <summary>
    ///     Why this service cannot state everything a composition reads (actor tile persistence, plan slice A4), or None
    ///     when it can: its mesh and texture archives were opened from source plans, so every read leaves a receipt
    ///     carrying the SHA-256 of the bytes it returned, and its game's compositions were reviewed for completeness. A
    ///     memory dump's service and a path-list archive set (no texture source plan) leave no receipts; a game other than
    ///     Oblivion, Fallout 3, New Vegas and Skyrim is unreviewed. Skyrim admission covers only native full-actor tiles;
    ///     the legacy CPU sprite route remains refused. The native path also reads its authored HKX
    ///     project, graphs and clips through the mesh selection; its original BS83 composition rejects unsupported
    ///     source profiles before producing a tile. Other games' tiles never reach the disk.
    /// </summary>
    internal ActorTileRefusal TileDependencyRefusal
    {
        get
        {
            if (_dmpAppearances is not null)
            {
                return ActorTileRefusal.MemoryDump;
            }

            if (!_meshArchives.RequiresActualReadReceipt || _textureResolver.AssetSelection is null)
            {
                return ActorTileRefusal.NoDependencyReceipts;
            }

            return _game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim
                ? ActorTileRefusal.None
                : ActorTileRefusal.UnreviewedGame;
        }
    }

    /// <summary>Whether this service can state everything a composition reads: <see cref="TileDependencyRefusal" /> is None.</summary>
    internal bool CanStateTileDependencies => TileDependencyRefusal == ActorTileRefusal.None;

    /// <summary>Skyrim's native qualification does not admit the separate legacy CPU sprite composition or its disk reads.</summary>
    internal ActorTileRefusal SpriteTileDependencyRefusal =>
        _game == BethesdaGame.Skyrim ? ActorTileRefusal.UnreviewedGame : TileDependencyRefusal;

    /// <summary>Verifies stated tile inputs against this service's own sources, or null when it cannot state them.</summary>
    /// <returns>A reader over this service's mesh and texture source plans; it must not outlive the service.</returns>
    internal IActorTileDependencyReader? CreateTileDependencyReader()
    {
        return CanStateTileDependencies && _textureResolver.AssetSelection is { } textures
            ? new SelectionActorTileDependencyReader(_meshArchives, textures)
            : null;
    }

    /// <summary>
    ///     Draws exactly the sprite <see cref="RenderSprite" /> draws for an actor tile's recipe (with no inventory
    ///     generation) and states every input the composition looked up, so the tile may be stored under its full
    ///     identity (plan slice A4). The composition is RenderSprite itself, inside the same operation gate (Monitor is
    ///     reentrant) and with its cancellation between phases; around it the mesh and texture read receipts and the
    ///     mesh archives' unreceipted lookups are captured.
    ///     <para>
    ///         RenderSprite reuses parsed EGM, EGT, skeleton and head-mesh data across actors, and a cache hit reads
    ///         nothing, so it would leave no receipt. Those caches are dropped first, as BuildViewerScene drops its own
    ///         under the same receipt rule, so this composition reads, and therefore states, every mesh input it uses.
    ///         Decoded textures replay the receipts of the read that produced them (NifTextureResolver.GetTexture), so the
    ///         texture cache stays warm. Dropping parsed data changes no pixel: the same bytes parse to the same data.
    ///     </para>
    /// </summary>
    /// <param name="npcFormId">The NPC's list FormID.</param>
    /// <param name="recipe">The tile recipe: composition switches, sprite size, camera and preview level.</param>
    /// <param name="cancellationToken">Observed as RenderSprite observes it: after the gate and between phases.</param>
    /// <returns>
    ///     The sprite with its stated inputs; the sprite alone with the reason when the inputs cannot be stated; or
    ///     <see cref="ActorSpriteComposition.Nothing" /> when the NPC composes to nothing.
    /// </returns>
    internal ActorSpriteComposition RenderSpriteWithDependencies(
        uint npcFormId,
        ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken)
    {
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        return ComposeStated(() => RenderTileSprite(npcFormId, recipe, cancellationToken), dropParsedMeshes: true);
    }

    /// <summary>
    ///     Runs one tile composition with its read receipts and its mesh archives' unreceipted lookups captured, and
    ///     states them. The caller holds the operation gate.
    /// </summary>
    /// <param name="compose">The composition; it observes its own cancellation.</param>
    /// <param name="dropParsedMeshes">Whether to drop RenderSprite's parsed-mesh caches first, so every input is read.</param>
    /// <returns>The sprite with its statement, the sprite with the reason it has none, or nothing.</returns>
    private ActorSpriteComposition ComposeStated(Func<SpriteResult?> compose, bool dropParsedMeshes)
    {
        var unstated = SpriteTileDependencyRefusal;
        if (unstated != ActorTileRefusal.None || _textureResolver.AssetSelection is not { } textures)
        {
            return ActorSpriteComposition.FromUnstated(compose(),
                unstated == ActorTileRefusal.None ? ActorTileRefusal.NoDependencyReceipts : unstated);
        }

        var switchesAtDefaults = ActorTileRasterizerSwitches.AreDefault();
        if (dropParsedMeshes)
        {
            ClearSpriteCompositionCaches();
        }

        using var meshReads = _meshArchives.Selection.CaptureReads();
        using var textureReads = textures.CaptureReads();
        using var meshObservations = _meshArchives.CaptureObservations();
        var sprite = compose();
        if (sprite is null)
        {
            return ActorSpriteComposition.Nothing;
        }

        if (!switchesAtDefaults || !ActorTileRasterizerSwitches.AreDefault())
        {
            return ActorSpriteComposition.FromUnstated(sprite, ActorTileRefusal.RasterizerSwitches);
        }

        var dependencies = ActorTileDependencySet.TryCreate(
            meshReads.Receipts,
            textureReads.Receipts,
            meshObservations.Observations,
            out var refusal);
        return dependencies is null
            ? ActorSpriteComposition.FromUnstated(sprite, refusal)
            : ActorSpriteComposition.Stated(sprite, dependencies);
    }

    /// <summary>States a complete native tile's composition reads together with its retired GPU texture reads.</summary>
    /// <remarks>
    /// The native callback uses BuildViewerScene or BuildCreatureViewerScene, whose cache clearing and nested read
    /// scopes remain unchanged. The outer mesh observation scope also retains idle probes and bounded morph reads.
    /// The callback must return only after its native texture workers and source leases have retired.
    /// </remarks>
    /// <param name="compose">Composes and captures one actor, returning pixels, native reads and effective-profile admission.</param>
    /// <returns>The complete dependency statement, or the drawn sprite with an explicit persistence refusal.</returns>
    internal ActorSpriteComposition ComposeNativeTileWithDependencies(
        Func<(SpriteResult? Sprite, IReadOnlyList<AssetSelectionReceipt>? TextureReads, bool ProfileAdmitted)> compose)
    {
        ArgumentNullException.ThrowIfNull(compose);
        using var operation = _operationGate.Enter();
        var refusal = TileDependencyRefusal;
        if (refusal != ActorTileRefusal.None || _textureResolver.AssetSelection is not { } textures)
        {
            return ActorSpriteComposition.FromUnstated(compose().Sprite,
                refusal == ActorTileRefusal.None ? ActorTileRefusal.NoDependencyReceipts : refusal);
        }

        var defaultsBefore = NativeActorTilePersistencePolicy.HasDefaultEnvironment();
        using var meshReads = _meshArchives.Selection.CaptureReads();
        using var textureReads = textures.CaptureReads();
        using var observations = _meshArchives.CaptureObservations();
        var captured = compose();
        if (captured.Sprite is not { } sprite)
        {
            return ActorSpriteComposition.Nothing;
        }
        if (!defaultsBefore || !NativeActorTilePersistencePolicy.HasDefaultEnvironment() || !captured.ProfileAdmitted)
        {
            return ActorSpriteComposition.FromUnstated(sprite, ActorTileRefusal.NativeRenderingProfile);
        }
        if (captured.TextureReads is null)
        {
            return ActorSpriteComposition.FromUnstated(sprite, ActorTileRefusal.IncompleteDependencies);
        }

        var dependencies = ActorTileDependencySet.TryCreate(meshReads.Receipts,
            textureReads.Receipts.Concat(captured.TextureReads), observations.Observations, out refusal);
        return dependencies is null
            ? ActorSpriteComposition.FromUnstated(sprite, refusal)
            : ActorSpriteComposition.Stated(sprite, dependencies);
    }

    /// <summary>RenderSprite at a tile recipe; a tile never composes an inventory generation.</summary>
    private SpriteResult? RenderTileSprite(uint npcFormId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken)
    {
        return RenderSprite(
            npcFormId,
            recipe.HeadOnly,
            recipe.NoEquip,
            recipe.NoWeapon,
            recipe.CellPixels,
            recipe.Azimuth,
            recipe.Elevation,
            recipe.PreviewPlayerLevel,
            generation: null,
            cancellationToken);
    }

    /// <summary>Drops the parsed meshes RenderSprite reuses across actors, so the next composition reads each of them.</summary>
    private void ClearSpriteCompositionCaches()
    {
        _renderCaches.Composition.EgmFiles.Clear();
        _renderCaches.Composition.EgtFiles.Clear();
        _renderCaches.Composition.SkeletonPlans.Clear();
        _renderCaches.RenderModels.HeadMeshes.Clear();
    }

    /// <summary>
    ///     Composes and rasterizes a creature for an actor tile (plan slice A7); RenderSprite composes NPC_ records only.
    ///     The calls are the command line's CPU creature render (NpcCreatureRenderer.BuildCreatureModel and its
    ///     NifSpriteRenderer.Render, with the same arguments): CreatureCompositionPlanner with the options a render
    ///     settings object gives (weapon unless Armor or Weapon is off, the idle pose, EGM and EGT on), then
    ///     NpcCompositionRenderAdapter.BuildCreature, then the CPU rasterizer at the recipe's cell and camera. A creature
    ///     has no head-only form, so the recipe's head-only switch does not apply: the whole creature is drawn.
    ///     <para>
    ///         The operation gate is held for the whole composition, as RenderSprite holds it, and the token is observed
    ///         once the gate is entered and between the plan, build and rasterize phases (<see cref="ActorSpritePhases" />).
    ///         Creature composition generates no textures, so there is nothing to evict afterwards.
    ///     </para>
    /// </summary>
    /// <param name="creatureFormId">The creature's list FormID.</param>
    /// <param name="recipe">The tile recipe.</param>
    /// <param name="cancellationToken">Observed after the gate and between phases.</param>
    /// <returns>The sprite, or null when the creature is unknown or composes to nothing.</returns>
    internal SpriteResult? RenderCreatureSprite(uint creatureFormId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken)
    {
        using var operation = _operationGate.Enter();
        return RenderCreatureTileSprite(creatureFormId, recipe, cancellationToken);
    }

    /// <summary>
    ///     Draws exactly the sprite <see cref="RenderCreatureSprite" /> draws and states every input the composition looked
    ///     up, including the planner's idle-animation probes, so a creature tile may be stored under its full identity.
    ///     Creature composition caches no parsed meshes, so every input is read, and receipted, by the composition itself.
    /// </summary>
    /// <param name="creatureFormId">The creature's list FormID.</param>
    /// <param name="recipe">The tile recipe.</param>
    /// <param name="cancellationToken">Observed after the gate and between phases.</param>
    /// <returns>The sprite with its statement, the sprite with the reason it has none, or nothing.</returns>
    internal ActorSpriteComposition RenderCreatureSpriteWithDependencies(uint creatureFormId,
        ActorThumbnailRecipe recipe, CancellationToken cancellationToken)
    {
        using var operation = _operationGate.Enter();
        return ComposeStated(() => RenderCreatureTileSprite(creatureFormId, recipe, cancellationToken),
            dropParsedMeshes: false);
    }

    /// <summary>The creature composition's three phases; the caller holds the operation gate.</summary>
    private SpriteResult? RenderCreatureTileSprite(uint creatureFormId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken)
    {
        var settings = new NpcRenderSettings
        {
            MeshesBsaPath = string.Empty,
            EsmPath = string.Empty,
            OutputDir = string.Empty,
            HeadOnly = recipe.HeadOnly,
            NoEquip = recipe.NoEquip,
            NoWeapon = recipe.NoWeapon,
            SpriteSize = recipe.CellPixels
        };

        return ActorSpritePhases.Run(
            () => _resolver.GetAllCreatures().TryGetValue(creatureFormId, out var creature)
                ? CreatureCompositionPlanner.CreatePlan(
                    creature,
                    _meshArchives,
                    _resolver,
                    CreatureCompositionOptions.From(settings))
                : null,
            plan => NpcCompositionRenderAdapter.BuildCreature(plan, _meshArchives, _textureResolver),
            model => NifSpriteRenderer.Render(
                model, _textureResolver, 1.0f, 32, recipe.CellPixels, recipe.Azimuth, recipe.Elevation,
                recipe.CellPixels),
            cancellationToken);
    }

    private void CaptureReferencedGeneratedTextures(
        BethesdaViewerScene scene,
        NpcAppearance appearance)
    {
        var referencedDiffusePaths = scene.MeshParts
            .Select(static meshPart => meshPart.Submesh.DiffuseTexturePath)
            .Where(static path => !string.IsNullOrWhiteSpace(path))
            .Select(static path => NifTexturePathUtility.Normalize(path!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var textureKey in NpcTextureHelpers.BuildNpcGeneratedTextureKeys(appearance))
        {
            if (!referencedDiffusePaths.Contains(NifTexturePathUtility.Normalize(textureKey)))
            {
                continue;
            }

            var texture = _textureResolver.GetTexture(textureKey);
            if (texture != null)
            {
                scene.AddGeneratedTexture(textureKey, texture);
            }
        }
    }

    private void EvictNpcGeneratedTextures(NpcAppearance appearance)
    {
        foreach (var textureKey in NpcTextureHelpers.BuildNpcGeneratedTextureKeys(appearance))
        {
            _textureResolver.EvictTexture(textureKey);
        }
    }

    /// <summary>Labels the actor and the supplied preview context without presenting generated equipment as observed runtime state.</summary>
    /// <param name="appearance">Resolved actor identity and any authored leveled-weapon context.</param>
    /// <param name="generation">The exact retained inventory preview, or null for authored equipment resolution.</param>
    /// <returns>A display label describing actor identity and supplied preview provenance.</returns>
    private static string BuildNpcSourceLabel(
        NpcAppearance appearance,
        ActorInventoryGeneration? generation)
    {
        var actorName = appearance.FullName ?? appearance.EditorId ?? $"0x{appearance.NpcFormId:X8}";
        var variant = string.IsNullOrWhiteSpace(appearance.RenderVariantLabel)
            ? string.Empty
            : $" [{appearance.RenderVariantLabel}]";
        var leveledWeapon = appearance.WeaponVisual?.LeveledListTrace;
        var weaponContext = string.Empty;
        if (leveledWeapon is not null)
        {
            weaponContext = leveledWeapon.PreviewPlayerLevel.HasValue
                ? $" [weapon LVLI 0x{leveledWeapon.ListFormId:X8}, preview Lv{leveledWeapon.PreviewPlayerLevel}, tier {leveledWeapon.SelectedEntryLevel}]"
                : $" [weapon LVLI 0x{leveledWeapon.ListFormId:X8} omitted: preview level required]";
        }

        var generatedContext = string.Empty;
        if (generation is not null)
        {
            var suffix = generation.Complete ? "]" : ", incomplete]";
            generatedContext = $" [generated inventory seed {generation.Seed}, preview level {generation.Level}{suffix}";
        }
        return $"{actorName}{variant} (NPC_ 0x{appearance.NpcFormId:X8}){weaponContext}{generatedContext}";
    }

    private static string BuildCreatureSourceLabel(uint creatureFormId, CreatureScanEntry creature)
    {
        var actorName = creature.FullName ?? creature.EditorId ?? $"0x{creatureFormId:X8}";
        return $"{actorName} (CREA 0x{creatureFormId:X8})";
    }

    private List<NpcAppearance> GetAllAppearances()
    {
        if (_dmpAppearances != null)
        {
            return _dmpAppearances.Values.ToList();
        }

        return _resolver.ResolveAllHeadOnly(_pluginName);
    }

    private List<NpcListItem> GetNpcListFromDmp(bool namedOnly)
    {
        return BuildDmpActorList(
            _dmpAppearances!,
            _resolver.GetAllCreatures(),
            _game,
            namedOnly);
    }

    /// <summary>
    ///     Lists recovered actors. Creature models can use same-ID definitions from the selected build.
    /// </summary>
    internal static List<NpcListItem> BuildDmpActorList(
        IReadOnlyDictionary<uint, NpcAppearance> dmpAppearances,
        IReadOnlyDictionary<uint, CreatureScanEntry> creatures,
        BethesdaGame game,
        bool namedOnly)
    {
        ArgumentNullException.ThrowIfNull(dmpAppearances);
        ArgumentNullException.ThrowIfNull(creatures);

        var list = new List<NpcListItem>(dmpAppearances.Count + creatures.Count);

        foreach (var (formId, npc) in dmpAppearances)
        {
            if (namedOnly && string.IsNullOrEmpty(npc.FullName))
            {
                continue;
            }

            list.Add(new NpcListItem(formId, npc.EditorId, npc.FullName, npc.IsFemale, null));
        }

        foreach (var (formId, creature) in creatures)
        {
            if (namedOnly && string.IsNullOrEmpty(creature.FullName))
            {
                continue;
            }

            list.Add(new NpcListItem(
                formId,
                creature.EditorId,
                creature.FullName,
                creature.ResolveBodyModelPath(),
                creature.GetCreatureTypeName(game)));
        }

        list.Sort((a, b) =>
            string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));

        return list;
    }

    private static List<NpcAppearance> FilterBySelection(
        List<NpcAppearance> appearances,
        IReadOnlyList<uint>? selectedFormIds)
    {
        if (selectedFormIds == null || selectedFormIds.Count == 0)
        {
            return appearances;
        }

        var idSet = new HashSet<uint>(selectedFormIds);
        return appearances.Where(npc => idSet.Contains(npc.NpcFormId)).ToList();
    }
}
