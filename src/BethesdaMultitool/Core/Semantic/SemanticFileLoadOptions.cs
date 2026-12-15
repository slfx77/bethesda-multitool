using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Recovery;

namespace BethesdaMultitool.Core.Semantic;

/// <summary>
///     Options for loading a semantic analysis session from an ESM/ESP or DMP source.
/// </summary>
internal sealed record SemanticFileLoadOptions
{
    /// <summary>
    ///     Explicit file type override. When null, the loader auto-detects the source type.
    /// </summary>
    public AnalysisFileType? FileType { get; init; }

    /// <summary>Opens the selected cabinet member, whose bytes back both scan and parse.</summary>
    public Func<Stream>? MountedPluginOpenRead { get; init; }

    /// <summary>
    ///     Progress sink for the format-specific analysis phase.
    /// </summary>
    public IProgress<AnalysisProgress>? AnalysisProgress { get; init; }

    /// <summary>
    ///     Progress sink for the semantic parsing phase.
    /// </summary>
    public IProgress<(int percent, string phase)>? ParseProgress { get; init; }

    /// <summary>
    ///     Retain the exact parsing context for forensic readers while the loaded result owns its
    ///     source mapping. Ordinary browsing releases the parser's caches after parsing.
    /// </summary>
    public bool RetainParserContext { get; init; }

    /// <summary>Optional TES3 object types to load as typed definitions without world, dialogue or display trees.</summary>
    public IReadOnlySet<string>? Tes3DefinitionTypes { get; init; }

    /// <summary>
    ///     The FormIDs or editor IDs the caller looks up, when it reads nothing else of the result. If each one names
    ///     definitions only, the plugin loads without its placed world (<see cref="EsmDefinitionScanner" />): those
    ///     records, every name and every script link are the full load's, and there are no cells, placements or
    ///     landscape. If any of them does not, or the source is not such a plugin, the load is the full one.
    /// </summary>
    public IReadOnlyList<string>? DefinitionIds { get; init; }

    /// <summary>
    ///     Whether minidump analysis should include metadata extraction.
    /// </summary>
    public bool IncludeMetadata { get; init; } = true;

    /// <summary>
    ///     Whether minidump analysis should run in verbose mode.
    /// </summary>
    public bool VerboseMinidumpAnalysis { get; init; }

    /// <summary>
    ///     Whether ESM/ESP analysis should emit verbose diagnostics.
    /// </summary>
    public bool VerboseEsmAnalysis { get; init; }

    /// <summary>
    ///     Explicit Cell FormID to Worldspace FormID authority map to apply to minidump
    ///     semantic records after parsing.
    /// </summary>
    public IReadOnlyDictionary<uint, uint>? CellWorldspaceAuthority { get; init; }

    /// <summary>
    ///     Explicit Cell FormID to authoritative cell metadata map to apply to minidump
    ///     semantic records after parsing. Includes worldspace ownership, interior state,
    ///     exterior grid coordinates, and optional labels.
    /// </summary>
    public IReadOnlyDictionary<uint, CellAuthorityMetadata>? CellMetadataAuthority { get; init; }

    /// <summary>
    ///     Optional authoritative placed-reference FormID to parent CELL FormID map. Used to
    ///     move refs out of DMP unresolved buckets when the corpus authority knows their
    ///     authored parent cell.
    /// </summary>
    public IReadOnlyDictionary<uint, uint>? CellReferenceParentAuthority { get; init; }

    /// <summary>
    ///     Optional pinned offset windows for refs whose FormIDs are not present in the
    ///     authoritative parent map. Each window maps still-unresolved placements near an
    ///     anchor/reference offset into the specified parent CELL.
    /// </summary>
    public IReadOnlyList<CellReferenceParentWindow>? CellReferenceParentWindows { get; init; }

    /// <summary>
    ///     Optional set of master REFR/ACHR/ACRE FormIDs eligible for resident-ref recovery.
    ///     When supplied, a vtable heap sweep finds master refs resident in the dump that the
    ///     engine's form-table walk missed (broken hash buckets in a partial dump) and appends
    ///     them to the runtime ref scan so they're emitted in their owning cell instead of
    ///     deleted as "uncaptured". Master-scoped to keep recovery pure (proto data, master only
    ///     used for cell attribution).
    /// </summary>
    public IReadOnlySet<uint>? ResidentRecoveryMasterFormIds { get; init; }

    /// <summary>
    ///     Optional worldspace FormID to EditorID/name map from the authority JSON. Used to
    ///     label synthesized worldspace records when a DMP has cells but no WRLD record.
    /// </summary>
    public IReadOnlyDictionary<uint, string>? CellWorldspaceAuthorityWorldspaceNames { get; init; }

    /// <summary>
    ///     Optional path to a cell authority JSON. When null and default authority loading is
    ///     enabled, the loader probes the packaged/current-directory default path.
    /// </summary>
    public string? CellWorldspaceAuthorityPath { get; init; }

    /// <summary>
    ///     Automatically apply the packaged/default authority JSON to minidump semantic loads
    ///     when no explicit authority map is provided.
    /// </summary>
    public bool ApplyDefaultCellWorldspaceAuthority { get; init; } = true;

    /// <summary>
    ///     Optional DMP gap recovery discovery/promotion. Discovery is safe for browser/audit;
    ///     promotion mutates parse inputs and should be enabled only by explicit conversion options.
    /// </summary>
    public DmpGapRecoveryOptions GapRecovery { get; init; } = DmpGapRecoveryOptions.Disabled;
}
