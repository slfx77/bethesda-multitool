using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Coverage;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Subtitles;
using BethesdaMultitool.Core.RuntimeBuffer;
using BethesdaMultitool.Core.Strings;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Shared state for an analysis session. Owns the MemoryMappedViewAccessor
///     and caches derived analysis products (coverage, semantic parse results).
///     Disposed when the user loads a new file or closes the tab.
/// </summary>
internal sealed class AnalysisSessionState : ITrackableResource, IDisposable
{
    private MemoryMappedFile? _mmf;
    private ResourceRegistration? _registration;
    private Core.Formats.Esm.Land.BtdTerrainInjection? _terrainInjection;
    private ResourceRegistration? _worldRenderCacheRegistration;

    // ── World Map derived data ──
    private WorldViewData? _worldViewData;

    public string ResourceName => "AnalysisSession";

    public ResourceCategory Category => ResourceCategory.SessionScope;

    public string? FilePath { get; private set; }
    public long FileSize { get; private set; }
    public AnalysisResult? AnalysisResult { get; private set; }
    public MemoryMappedViewAccessor? Accessor { get; private set; }

    /// <summary>The type of file being analyzed (ESM file vs memory dump).</summary>
    public AnalysisFileType FileType { get; private set; }

    /// <summary>Coverage analysis result (computed on demand after analysis).</summary>
    public CoverageResult? CoverageResult { get; set; }

    /// <summary>Semantic parse result (computed on demand for reports/data browser).</summary>
    public RecordCollection? SemanticResult { get; set; }

    /// <summary>Selected plugin records, or the original records for a single source or capture.</summary>
    internal RecordCollection? EffectiveRecords =>
        LoadOrder.SelectedView?.Records ?? LoadOrder.Tes3View?.Records ?? SemanticResult;

    /// <summary>Unified FormID resolver built from SemanticResult. Set when SemanticResult is assigned.</summary>
    public FormIdResolver? Resolver { get; set; }

    // ── Dialogue derived data ──
    public DialogueTreeResult? DialogueTree { get; set; }
    public Dictionary<uint, List<TopicDialogueNode>>? TopicsBySpeaker { get; set; }
    public Dictionary<uint, TopicDialogueNode>? DialogueFormIdIndex { get; set; }
    internal DialogueQuestTopicIndex? DialogueQuestTopics { get; set; }

    /// <summary>The Morrowind ids and merged dialogue the Dialogue tab shows; null for every other game.</summary>
    internal Tes3DialogueContext? DialogueTes3 { get; set; }

    /// <summary>
    ///     The classic install's conversations the Dialogue tab shows (Fallout and Fallout 2: FalloutDialogueView;
    ///     Battlespire: BattlespireDialogueView; Fallout Tactics: TacticsDialogueView; Daggerfall:
    ///     DaggerfallDialogueView; Van Buren: VanBurenDialogueView; Arena: ArenaDialogueView; Redguard:
    ///     RedguardDialogueView), read on its first populate; null for every other source.
    /// </summary>
    internal IClassicDialogueView? DialogueClassic { get; set; }

    /// <summary>
    ///     The names the Dialogue tab resolves while <see cref="DialogueClassic" /> is set: its quest nodes' and
    ///     speakers' view ids over the session's resolver; null otherwise (the tab reads
    ///     <see cref="EffectiveResolver" />).
    /// </summary>
    internal FormIdResolver? DialogueResolver { get; set; }

    /// <summary>
    ///     Bumped whenever the load order changes (SingleFileTab.OnLoadOrderChanged) and when the session is disposed:
    ///     a Morrowind dialogue merge that started under another generation is dropped.
    /// </summary>
    internal int DialogueLoadOrderGeneration { get; set; }

    public bool DialogueViewerPopulated { get; set; }

    /// <summary>
    ///     The loaded world view. Setting it re-points the render cache's diagnostics
    ///     registration, so the panel row appears with the world and disappears when it is dropped.
    /// </summary>
    public WorldViewData? WorldViewData
    {
        get => _worldViewData;
        set
        {
            if (ReferenceEquals(_worldViewData, value))
            {
                return;
            }

            _worldRenderCacheRegistration?.Dispose();
            _worldRenderCacheRegistration = null;
            _worldViewData = value;
            if (value is not null)
            {
                _worldRenderCacheRegistration =
                    ResourceRegistry.Instance.Register(value.RenderCache, "world");
            }
        }
    }

    public bool WorldMapPopulated { get; set; }

    // ── NPC Browser derived data ──
    public bool NpcBrowserPopulated { get; set; }
    public string? NpcBsaDirectory { get; set; }

    // ── Coverage derived data ──
    public List<CoverageGapEntry> CoverageGaps { get; set; } = [];
    public bool CoveragePopulated { get; set; }

    // ── Reports derived data ──
    public StringPoolSummary? StringPool { get; set; }
    public RuntimeStringOwnershipAnalysis? StringOwnership { get; set; }

    // ── Runtime asset data ──
    public List<ExtractedMesh>? RuntimeMeshes { get; set; }
    public List<ExtractedTexture>? RuntimeTextures { get; set; }
    public Dictionary<long, Core.Formats.Esm.Runtime.Readers.Scanning.SceneGraphInfo>? SceneGraphMap { get; set; }

    // ── Summary derived data ──
    public bool RecordBreakdownPopulated { get; set; }

    // ── Save file data ──
    public Core.Formats.SaveGame.Models.SaveFile? SaveData { get; set; }
    public Dictionary<int, DecodedFormData>? DecodedForms { get; set; }

    // ── Load order data ──
    public LoadOrder LoadOrder { get; } = new();

    /// <summary>
    ///     Uses selected plugin identities when available. Other source modes retain their original resolver merge.
    /// </summary>
    public FormIdResolver? EffectiveResolver
    {
        get
        {
            if (LoadOrder.SelectedView is { } selected) { return selected.Resolver; }
            if (LoadOrder.Tes3View is { } tes3) { return tes3.Resolver; }
            var primary = Resolver;
            var loadOrderMerged = LoadOrder.BuildMergedResolver();
            if (primary != null && loadOrderMerged != null)
                return primary.MergeWith(loadOrderMerged);
            return primary ?? loadOrderMerged;
        }
    }

    /// <summary>Subtitle index from load order data, if loaded.</summary>
    public SubtitleIndex? EffectiveSubtitles => LoadOrder.Subtitles;

    internal async Task<Core.Semantic.LoadOrder.LoadOrderSelectionView?> GetSelectedViewAsync(bool forDialogue = false)
    {
        if (SemanticResult is { IsTes3: true } tes3)
        {
            await LoadOrder.PrepareTes3ViewAsync(FilePath, FileType, tes3, AnalysisResult?.MountedPluginMasters);
            return null;
        }

        return await LoadOrder.GetSelectedViewAsync(FilePath, FileType, SemanticResult, AnalysisResult?.EsmRecords, forDialogue);
    }

    public bool IsAnalyzed => AnalysisResult != null;
    public bool HasAccessor => Accessor != null;
    public bool HasEsmRecords => AnalysisResult?.EsmRecords != null;

    /// <summary>
    ///     True when this source has records the Summary, Records and Dialogue tabs can browse.
    ///     <para>
    ///         Wider than <see cref="HasEsmRecords" /> on purpose: that one means "an ESM
    ///         byte-scan produced offset-addressed descriptors", which a classic install never
    ///         has. The tabs that only need something to display use this; the ones that
    ///         genuinely need the byte stream — the NPC browser, the world map, reports — keep
    ///         the strict test.
    ///     </para>
    /// </summary>
    public bool HasBrowsableRecords =>
        AnalysisRecordAvailability.SupportsRecordBrowsing(FileType, HasEsmRecords);

    /// <summary>True if analyzing a standalone ESM/ESP file (not a memory dump).</summary>
    public bool IsEsmFile => FileType == AnalysisFileType.EsmFile;

    /// <summary>True if analyzing a Fallout save file (.fxs/.fos).</summary>
    public bool IsSaveFile => FileType == AnalysisFileType.SaveFile;

    /// <summary>
    ///     Session-scope row: bytes are the mapped file's length (file-backed, not committed RAM).
    ///     The session is the document — it is never trimmed, only dropped wholesale on a new load.
    /// </summary>
    public ResourceStats GetStats() => new() { EstimatedBytes = FileSize };

    /// <summary>
    ///     Opens a new analysis session, disposing any previous one.
    /// </summary>
    public void Open(
        string filePath,
        AnalysisResult result,
        AnalysisFileType fileType = AnalysisFileType.Minidump,
        bool openAccessor = true)
    {
        Dispose();
        FilePath = filePath;
        // A classic install root is a DIRECTORY: no length to read and nothing to map.
        FileSize = result.MountedPluginBytes is null ? AnalysisSourcePath.SizeOf(filePath) : result.FileSize;
        AnalysisResult = result;
        FileType = fileType;
        if (openAccessor && AnalysisSourcePath.IsMappable(filePath))
        {
            _mmf = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
            Accessor = _mmf.CreateViewAccessor(0, FileSize, MemoryMappedFileAccess.Read);
        }

        _registration = ResourceRegistry.Instance.Register(this, Path.GetFileName(filePath));
        MemoryBudgetCoordinator.Instance.CheckNow("session-open");
    }

    /// <summary>Adopts the file, accessor, and parsed records from a completed unified analysis session.</summary>
    public void AdoptSemanticSession(UnifiedAnalysisResult session)
    {
        FilePath = session.FilePath;
        FileSize = session.RawResult is { MountedPluginBytes: not null } mounted
            ? mounted.FileSize : AnalysisSourcePath.SizeOf(session.FilePath);
        AnalysisResult = session.RawResult;
        FileType = session.FileType;

        Accessor?.Dispose();
        Accessor = null;
        _mmf?.Dispose();
        _mmf = null;
        _terrainInjection?.Dispose();
        _terrainInjection = null;

        var (mappedFile, accessor, terrainInjection) = session.DetachDisposables();
        // The lazy BTD height sources (FO76/Starfield terrain) follow the same adopt-or-die lifetime
        // as the file mapping: the session owns them until the next Open/Adopt/Dispose.
        _terrainInjection = terrainInjection;
        if (mappedFile != null && accessor != null)
        {
            _mmf = mappedFile;
            Accessor = accessor;
        }
        else if (session.RawResult?.MountedPluginBytes is null && AnalysisSourcePath.IsMappable(session.FilePath))
        {
            _mmf = MemoryMappedFile.CreateFromFile(session.FilePath, FileMode.Open, null, 0,
                MemoryMappedFileAccess.Read);
            Accessor = _mmf.CreateViewAccessor(0, FileSize, MemoryMappedFileAccess.Read);
        }

        SemanticResult = session.Records;
        Resolver = session.Resolver;

        _registration?.Dispose();
        _registration = ResourceRegistry.Instance.Register(this, AnalysisSourcePath.DisplayName(session.FilePath));
        MemoryBudgetCoordinator.Instance.CheckNow("session-adopt");
    }

    public void Dispose()
    {
        // Unregister first so the retired-stats record reflects the session as it was.
        _registration?.Dispose();
        _registration = null;

        // Core analysis data
        CoverageResult = null;
        SemanticResult = null;

        // Resolver
        Resolver = null;

        // Dialogue
        DialogueTree = null;
        TopicsBySpeaker = null;
        DialogueFormIdIndex = null;
        DialogueQuestTopics = null;
        DialogueTes3 = null;
        DialogueClassic = null;
        DialogueResolver = null;
        DialogueLoadOrderGeneration++;
        DialogueViewerPopulated = false;

        // World Map
        WorldViewData = null;
        WorldMapPopulated = false;

        // NPC Browser
        NpcBrowserPopulated = false;
        NpcBsaDirectory = null;

        // Coverage
        CoverageGaps = [];
        CoveragePopulated = false;

        // Reports
        StringPool = null;
        StringOwnership = null;

        // Runtime assets
        RuntimeMeshes = null;
        RuntimeTextures = null;
        SceneGraphMap = null;

        // Summary
        RecordBreakdownPopulated = false;

        // Save file data
        SaveData = null;
        DecodedForms = null;

        // Load order data
        LoadOrder.Dispose();

        // File resources
        Accessor?.Dispose();
        Accessor = null;
        _mmf?.Dispose();
        _mmf = null;
        _terrainInjection?.Dispose();
        _terrainInjection = null;
        AnalysisResult = null;
        FilePath = null;
        FileSize = 0;
        FileType = AnalysisFileType.Unknown;
    }
}
