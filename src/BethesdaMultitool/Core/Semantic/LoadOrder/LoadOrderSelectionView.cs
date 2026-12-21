using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;

namespace BethesdaMultitool.Core.Semantic.LoadOrder;

/// <summary>
/// Shared explicit load-order selection view. Selects physical winners before merging, so an unparsed override
/// or a cleared field cannot inherit an older value and acquire the newer plugin's provenance.
/// Derived dialogue and terrain views are rebuilt from selected physical records, without earlier-field fallback.
/// </summary>
internal sealed class LoadOrderSelectionView
{
    private readonly Dictionary<uint, Dictionary<uint, PlacedReference>> _placements = [];
    private readonly List<SelectedLandComponent> _terrain = [];
    private readonly List<SelectedLandPresence> _landPresence = [];
    private readonly Lazy<FormIdResolver> _resolver;
    private readonly List<GameSettingSource> _gameSettingSources = [];
    private bool _gameSettingEvidenceValid = true;

    private LoadOrderSelectionView(PluginLoadOrder order, LoadOrderRecordIndex index)
    {
        if (order.Entries.Count + order.MissingMasters.Count > 128)
        {
            throw new NotSupportedException("Typed load-order views support at most 128 loaded/reserved slots: script locals reserve the high bit.");
        }
        Order = order;
        Index = index;
        _resolver = new(() => Records.CreateResolver());
        GameSettingSources = _gameSettingSources.AsReadOnly();
    }

    internal PluginLoadOrder Order { get; }
    internal LoadOrderRecordIndex Index { get; }
    internal RecordCollection Records { get; private set; } = new();
    internal FormIdResolver Resolver => _resolver.Value;
    internal HashSet<uint> IncludedFormIds { get; } = [];
    internal IReadOnlyList<SelectedLandComponent> TerrainComponents => _terrain;
    internal List<PlacementOccurrence> PhysicalPlacements { get; } = [];
    /// <summary>Original, unmerged GMST inventories in the supplied source order, before winner filtering/rebasing.</summary>
    internal IReadOnlyList<GameSettingSource> GameSettingSources { get; }
    /// <summary>Every loaded source and physical GMST has an unambiguous typed counterpart; missing masters refuse playback.</summary>
    internal bool HasCompleteGameSettingSources => _gameSettingEvidenceValid && Order.MissingMasters.Count == 0 &&
        _gameSettingSources.Count == Order.Entries.Count;

    /// <summary>Resolves speech timing only from the complete original inventories, never the merged display records.</summary>
    internal SpeechDelayResolution ResolveSpeechDelay(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!HasCompleteGameSettingSources)
        {
            throw new InvalidOperationException("Speech timing requires every ordered original plugin's complete GMST inventory.");
        }
        return SpeechDelayResolver.Resolve(GameSettingSources, cancellationToken);
    }
    internal IEnumerable<(uint CellFormId, PlacedReference Reference)> PlacementComponents =>
        _placements.SelectMany(c => c.Value.Values.Select(r => (c.Key, r)));

    /// <summary>
    ///     Uses headers retained from the same parse as the typed records; no second file scan. A console split INFO
    ///     the parse read as one record is one version: the headers of the records merged into it are left out
    ///     (ConsoleSplitInfo.MergedRecordOffsets: the schema path's response halves on the Skyrim and Oblivion Xbox
    ///     360 masters; on the Fallout 3 and New Vegas Xbox 360 and PS3 masters the typed path's records but the one
    ///     at the INFO's Offset, so the version kept is the header the INFO names), or the FormID would hold two
    ///     records of one plugin, an ambiguous winner, and the merged record would leave the view.
    /// </summary>
    internal static LoadOrderSelectionView FromParsedSources(PluginLoadOrder order,
        IReadOnlyList<(PluginLoadOrderEntry Entry, RecordCollection Records, EsmRecordScanResult Scan)> sources,
        bool keepSingleMasterSchemaTreesLazy = false)
    {
        var versions = sources.SelectMany(source =>
        {
            var editorIds = source.Scan.EditorIds.GroupBy(e => e.Offset).ToDictionary(g => g.Key, g => g.Last().Name);
            var merged = ConsoleSplitInfo.MergedRecordOffsets(source.Records);
            return source.Scan.MainRecords.Where(h => h.FormId != 0 && !IsMergedRecord(h, merged)).Select(h =>
            {
                var id = order.Map(source.Entry.Path, h.FormId);
                return new LoadOrderRecordVersion(source.Entry.Name, source.Entry.Path, h.FormId, id.LoadOrderFormId,
                    h.RecordType, editorIds.GetValueOrDefault(h.Offset), h.Flags, h.Offset, id.WasClamped);
            });
        });
        var index = LoadOrderRecordIndex.Create(order, versions);
        var view = new LoadOrderSelectionView(order, index);
        foreach (var source in sources)
        {
            view.CaptureGameSettings(source.Entry, source.Records, source.Scan);
            // Append selects placements from their physical groups below. Complete then attaches the winners
            // to the selected cells. Including them in the cell clone would copy the same children twice.
            var keepTreesLazy = keepSingleMasterSchemaTreesLazy && sources.Count == 1 && order.Entries.Count == 1 &&
                                source.Entry.Masters.Count == 0 && source.Records.Game == BethesdaGame.Skyrim;
            view.Append(source.Entry, LoadOrderChildEvidence.WithPhysicalCells(source.Records, source.Scan),
                LoadOrderChildEvidence.ReadPlacementParents(source.Records, source.Scan), keepTreesLazy);
            view._terrain.AddRange(LoadOrderChildEvidence.ReadTerrain(source.Records, source.Scan, order, source.Entry, index));
            view._landPresence.AddRange(LoadOrderChildEvidence.ReadLandPresence(source.Scan, order, source.Entry, index));
        }
        view.Complete();
        return view;
    }

    /// <summary>Whether a scanned header is a record of a split INFO the parse read into another record.</summary>
    private static bool IsMergedRecord(DetectedMainRecord header, HashSet<long> mergedRecords) =>
        header.RecordType == "INFO" && mergedRecords.Contains(header.Offset);

    internal static async Task<LoadOrderSelectionView> LoadAsync(PluginLoadOrder order,
        bool retainPhysicalPlacements = false, CancellationToken cancellationToken = default)
    {
        if (order.Entries.Count + order.MissingMasters.Count > 128)
        {
            throw new NotSupportedException("Typed load-order reports support at most 128 loaded/reserved slots: the script model reserves the high bit for SCRV local-variable indexes.");
        }
        var view = new LoadOrderSelectionView(order, LoadOrderRecordIndex.Build(order, cancellationToken));
        foreach (var entry in order.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var loaded = await SemanticFileLoader.LoadAsync(entry.Path,
                new SemanticFileLoadOptions { FileType = AnalysisFileType.EsmFile }, cancellationToken);
            if (retainPhysicalPlacements)
            {
                view.PhysicalPlacements.AddRange(LoadOrderPlacementQuery.WinningOccurrences(view, entry,
                    PlacementQuery.Read(loaded, cancellationToken: cancellationToken)));
            }
            var records = LoadOrderChildEvidence.WithPhysicalPlacements(loaded, cancellationToken);
            view.CaptureGameSettings(entry, loaded.Records, loaded.RawResult.EsmRecords);
            view._terrain.AddRange(LoadOrderChildEvidence.ReadTerrain(loaded, order, entry, view.Index));
            view._landPresence.AddRange(
                LoadOrderChildEvidence.ReadLandPresence(loaded.RawResult.EsmRecords, order, entry, view.Index));
            view.Append(entry, records, LoadOrderChildEvidence.ReadPlacementParents(loaded.Records, loaded.RawResult.EsmRecords));
        }
        view.Complete();
        return view;
    }

    /// <summary>Same selection boundary for already-parsed sources, still in each file's local namespace.</summary>
    internal static LoadOrderSelectionView FromSources(PluginLoadOrder order, LoadOrderRecordIndex index,
        IEnumerable<(PluginLoadOrderEntry Entry, RecordCollection Records)> sources,
        IEnumerable<SelectedLandComponent>? terrain = null)
    {
        var view = new LoadOrderSelectionView(order, index);
        foreach (var (entry, records) in sources)
        {
            view.CaptureGameSettings(entry, records, null);
            view.Append(entry, records);
        }
        if (terrain != null) { view._terrain.AddRange(terrain.Where(t => view.IsWinner(t.FormId, t.Plugin))); }
        view.Complete();
        return view;
    }

    internal string Status(LoadOrderRecordIdentity identity)
    {
        if (identity.HasAmbiguousWinningRecords) { return "excluded-ambiguous-winner"; }
        if (identity.TypeConflict) { return "excluded-type-conflict"; }
        if (identity.DeletedByWinner) { return "excluded-deleted"; }
        return IncludedFormIds.Contains(identity.LoadOrderFormId) ? "included-in-typed-view" : "not-in-typed-view";
    }

    private bool IsWinner(uint id, string plugin)
    {
        return Index.Records.TryGetValue(id, out var identity) &&
               !identity.HasAmbiguousWinningRecords && !identity.TypeConflict && !identity.DeletedByWinner &&
               identity.Winner.Plugin.Equals(plugin, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Copies originals while physical headers can still prove that no GMST was lost in parsing or selection.</summary>
    private void CaptureGameSettings(PluginLoadOrderEntry entry, RecordCollection records, EsmRecordScanResult? scan)
    {
        var position = _gameSettingSources.Count;
        var expected = position < Order.Entries.Count ? Order.Entries[position] : null;
        var headers = scan?.MainRecords.Where(header => header.RecordType == "GMST").ToArray();
        var physical = headers?.Select(header => (header.Offset, header.FormId, header.IsBigEndian)).Order().ToArray();
        var parsed = records.GameSettings.Select(setting => (setting.Offset, setting.FormId, setting.IsBigEndian)).Order().ToArray();
        _gameSettingEvidenceValid &= expected == entry && physical is not null &&
            physical.AsSpan().SequenceEqual(parsed) &&
            headers!.All(header => (header.Flags & 0x20u) == 0) &&
            records.GameSettings.All(setting => !string.IsNullOrWhiteSpace(setting.EditorId)) &&
            physical.Distinct().Count() == physical.Length;
        _gameSettingSources.Add(new GameSettingSource(entry.Path, records.GameSettings));
    }

    private void Append(PluginLoadOrderEntry entry, RecordCollection source,
        IEnumerable<(uint ParentCellFormId, PlacedReference Reference)>? physicalPlacements = null,
        bool keepSchemaTreesLazy = false)
    {
        var rebased = RebaseSource(source, Order, entry.Path, keepSchemaTreesLazy);

        // A CELL override does not override its independently identified child records. Collect
        // those before dropping the old CELL envelope; a moved/deleted REFR must not survive there.
        var placements = physicalPlacements == null
            ? rebased.Cells.SelectMany(cell =>
                cell.AllPlacements().Select(reference => (cell.FormId, Reference: reference)))
            : physicalPlacements.Select(p => (Order.Map(entry.Path, p.ParentCellFormId).LoadOrderFormId,
                Reference: RecordCollectionFormIdRebaser.RebaseModel(p.Reference, id => Order.Map(entry.Path, id).LoadOrderFormId, source.Game)));
        foreach (var (parentCellId, reference) in placements.Where(p => IsWinner(p.Reference.FormId, entry.Name)))
        {
            if (!_placements.TryGetValue(parentCellId, out var children))
            {
                children = [];
                _placements.Add(parentCellId, children);
            }
            children[reference.FormId] = reference;
        }
        foreach (var recordList in RecordCollectionRecordLists.All)
        {
            recordList.RemoveWhere(rebased, recordFormId => !IsWinner(recordFormId, entry.Name));
        }

        // Name/model lookups must obey the same winner boundary; a missing EDID/FULL in the
        // winner cannot revive a name from an earlier plugin. Source text and opaque bytes remain
        // verbatim and are explicitly outside the rebased typed-field namespace.
        rebased = rebased with
        {
            DialogueTree = null,
            FormIdToEditorId = SelectDictionary(rebased.FormIdToEditorId, entry.Name),
            FormIdToDisplayName = SelectDictionary(rebased.FormIdToDisplayName, entry.Name),
            ModelPathIndex = SelectDictionary(rebased.ModelPathIndex, entry.Name),
            DecodedTreesByFormId = SelectDictionary(rebased.DecodedTreesByFormId, entry.Name),
            AlternateTexturesByFormId = SelectDictionary(rebased.AlternateTexturesByFormId, entry.Name),
            DestructionByFormId = SelectDictionary(rebased.DestructionByFormId, entry.Name),
            TextureHashesByFormId = SelectDictionary(rebased.TextureHashesByFormId, entry.Name),
            BaseMaterialSwapFormIds = SelectDictionary(rebased.BaseMaterialSwapFormIds, entry.Name),
            BaseColorRemapIndices = SelectDictionary(rebased.BaseColorRemapIndices, entry.Name),
            PackInCellFormIds = SelectDictionary(rebased.PackInCellFormIds, entry.Name),
            ProjectedDecals = SelectDictionary(rebased.ProjectedDecals, entry.Name),
            UnparsedTypeCounts = []
        };
        // Every retained top-level ID now occurs in only one source, so MergeWith cannot apply
        // cross-plugin field fallback. Child references are attached separately in Complete.
        Records = Records.MergeWith(rebased, carryBaseTerrainIntoCells: false);
    }

    private static RecordCollection RebaseSource(RecordCollection source, PluginLoadOrder order, string path,
        bool keepSchemaTreesLazy) =>
        RecordCollectionFormIdRebaser.Rebase(source, id => order.Map(path, id).LoadOrderFormId,
            id => order.Map(path, id) is { OwnerLoaded: true, WasClamped: false } mapped
                ? mapped.LoadOrderFormId : null, keepSchemaTreesLazy);

    private Dictionary<uint, T> SelectDictionary<T>(IReadOnlyDictionary<uint, T> values, string plugin)
    {
        return values.Where(p => IsWinner(p.Key, plugin)).ToDictionary(p => p.Key, p => p.Value);
    }

    private void Complete()
    {
        SelectedDialogueAttribution.Rebuild(Records);
        var scripts = Records.Scripts.ToDictionary(script => script.FormId);
        for (var i = 0; i < Records.Quests.Count; i++)
        {
            var quest = Records.Quests[i];
            Records.Quests[i] = quest with
            {
                Variables = quest.Script is { } scriptId && scripts.TryGetValue(scriptId, out var script)
                    ? script.Variables.ToList() : [],
                RelatedNpcFormIds = Records.Dialogues.Where(info => info.QuestFormId == quest.FormId && info.SpeakerFormId is > 0)
                    .Select(info => info.SpeakerFormId!.Value).Distinct().Order().ToList()
            };
        }
        // These per-source caches cannot survive a PROJ override. Keep the direct record links;
        // projectile_report.txt/CSV carry the winning physics without duplicating that model here.
        for (var i = 0; i < Records.Weapons.Count; i++)
        {
            Records.Weapons[i] = Records.Weapons[i] with { ProjectileData = null };
        }
        var projectiles = Records.Projectiles.ToDictionary(projectile => projectile.FormId);
        for (var i = 0; i < Records.Ammo.Count; i++)
        {
            var ammo = Records.Ammo[i];
            var projectileId = ammo.HasRecordLocalProjectileSnapshot ? ammo.RecordLocalProjectileFormId : ammo.ProjectileFormId;
            Records.Ammo[i] = ammo with
            {
                ProjectileFormId = projectileId,
                ProjectileFormIds = projectileId is > 0 ? [projectileId.Value] : [],
                ProjectileModelPath = projectileId is { } linkedId && projectiles.TryGetValue(linkedId, out var projectile)
                    ? projectile.ModelPath : null
            };
        }
        var bounds = ObjectBoundsIndex.Build(Records);
        var models = ObjectBoundsIndex.BuildModelPathIndex(Records);
        // What a reference to a leveled list shows was settled when its plugin was read.
        var leveledLists = Records.GenericRecords.Where(ObjectBoundsIndex.IsLeveledList).Select(r => r.FormId).ToHashSet();
        var terrainByCell = _terrain.Where(t => t.ParentCellFormId.HasValue)
            .GroupBy(t => t.ParentCellFormId!.Value).ToDictionary(g => g.Key, g => g.ToArray());
        // Every winning LAND identity, a LAND with DATA alone included (it reaches no terrain component), by cell.
        var landIdentitiesByCell = _terrain.Select(t => (t.FormId, t.ParentCellFormId))
            .Concat(_landPresence.Select(p => (p.FormId, p.ParentCellFormId)))
            .Where(p => p.ParentCellFormId.HasValue)
            .GroupBy(p => p.ParentCellFormId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(p => p.FormId).Distinct().Count());
        for (var i = 0; i < Records.Cells.Count; i++)
        {
            var cell = Records.Cells[i];
            var placed = _placements.TryGetValue(cell.FormId, out var children)
                ? children.Values.Select(reference => reference with
                {
                    BaseEditorId = Records.FormIdToEditorId.GetValueOrDefault(reference.BaseFormId),
                    ModelPath = leveledLists.Contains(reference.BaseFormId)
                        ? reference.ModelPath
                        : models.GetValueOrDefault(reference.BaseFormId),
                    Bounds = leveledLists.Contains(reference.BaseFormId)
                        ? reference.Bounds
                        : bounds.GetValueOrDefault(reference.BaseFormId),
                    // Its plugin's parse moved it out of this cell; it is back under its physical parent here, and the
                    // move below takes it to its grid cell again.
                    OriginCellFormId = reference.OriginCellFormId == cell.FormId ? null : reference.OriginCellFormId,
                    AssignmentSource = reference.OriginCellFormId == cell.FormId
                        ? "CellGrup"
                        : reference.AssignmentSource
                }).ToList()
                : [];
            var terrain = terrainByCell.TryGetValue(cell.FormId, out var candidates) && candidates.Length == 1
                ? candidates[0] : null;
            Records.Cells[i] = cell with
            {
                PlacedObjects = placed.FindAll(static p => !PlacedRecordTypes.IsHazard(p.RecordType)),
                PlacedHazards = placed.FindAll(static p => PlacedRecordTypes.IsHazard(p.RecordType)),
                HasPersistentObjects = placed.Any(reference => reference.IsPersistent),
                // LAND has its own winner. Multiple surviving LAND identities in one cell remain
                // ambiguous in component provenance; do not guess engine precedence between them.
                Heightmap = terrain?.Heightmap,
                CapturedLandHeightmap = null,
                LandVisualData = terrain?.VisualData,
                HasLandRecord = landIdentitiesByCell.ContainsKey(cell.FormId),
                // Reset to the winning LAND; a plugin parse may have set an own LAND aside or hidden quadrants,
                // and the land rules below set both again from the selected records.
                OwnLandHeightmap = null,
                OwnLandVisualData = null,
                HiddenLandQuadrants = 0,
                LandShownAfterLoadingScreen = false,
                RuntimeTerrainMesh = null
            };
        }
        // A worldspace keeps its persistent references under one container CELL, and the engine files each under the
        // grid cell its position falls in (TESWorldSpace::AssignPersistentRefsToCell). The maps draw the grid cells and
        // never the container, so left there FalloutNV.esm's 6,060 (doors, people, the REPCONN launch dome) were
        // missing from every view of a plugin opened this way. The same move as a plain parse's; PlacementComponents
        // keep the physical parents.
        CellLinkageHandler.RedistributePersistentRefs(Records.Cells,
            new RecordParserContext(new EsmRecordScanResult()));
        Records.RelinkWorldspaceCells();
        // The reset above draws each cell's winning LAND. In Fallout 3, New Vegas and Skyrim a WRLD PNAM bit 0
        // child then holds its source worldspace's winning LAND in every exterior cell, and every exterior cell takes
        // its hidden quadrants from the selected references and CELL records
        // (CellLinkageHandler.InheritTerrainFromParentWorldspaces). The engine searches the source worldspace's
        // files from the last; taking each LAND record's winner matches that (Inferred) except where a later plugin
        // adds a second LAND identity to a source cell, which this view leaves without terrain. The TES4-era WNAM
        // rule is not applied in this view.
        // The same pass lays CreateLandscape's flat plane in the gridded cells of a world that does not remap its LAND,
        // treating the view as a load order except where it cannot know a cell's LAND: two surviving LAND identities
        // (no terrain above), or a CELL a missing master owns with no LAND the loaded plugins hold (its LAND may sit in
        // that master), and a world whose parent a missing master may hold.
        if (Records.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim)
        {
            CellLinkageHandler.InheritTerrainFromParentWorldspaces(Records.Worldspaces, Records.Game,
                EngineDefaultLandScope.LoadOrder with
                {
                    CellsWithUnknownLand = UnknownLandCells(landIdentitiesByCell),
                    ParentWorldsComplete = Order.MissingMasters.Count == 0
                });
        }
        foreach (var recordList in RecordCollectionRecordLists.All)
        {
            recordList.ForEachFormId(Records, recordFormId => IncludedFormIds.Add(recordFormId));
        }
        foreach (var (_, reference) in PlacementComponents)
        {
            IncludedFormIds.Add(reference.FormId);
        }
        foreach (var terrain in _terrain) { IncludedFormIds.Add(terrain.FormId); }
        Records = Records with
        {
            DialogueTree = Records.Dialogues.Count == 0 && Records.DialogTopics.Count == 0
                ? null : SelectedDialogueViewBuilder.Build(Records),
            TotalRecordsProcessed = Index.Records.Count,
            UnparsedTypeCounts = Index.Records.Values.Where(r => Status(r) == "not-in-typed-view")
                .GroupBy(r => r.Winner.Signature, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal)
        };
    }

    /// <summary>
    ///     The cells whose LAND this view cannot determine, so no flat plane goes under them: two surviving LAND
    ///     identities, or a CELL a missing master owns that holds no LAND the loaded plugins hold (a plugin opened alone
    ///     draws a LAND-less plane under its own CELLs only, owner call O-3).
    /// </summary>
    private HashSet<uint> UnknownLandCells(Dictionary<uint, int> landIdentitiesByCell)
    {
        var unknown = new HashSet<uint>();
        foreach (var cell in Records.Cells)
        {
            var identities = landIdentitiesByCell.GetValueOrDefault(cell.FormId);
            if (identities > 1 ||
                (identities == 0 && Order.MissingMasters.Count > 0 && Order.GetOwner(cell.FormId) is { } owner &&
                 Order.MissingMasters.Contains(owner, StringComparer.OrdinalIgnoreCase)))
            {
                unknown.Add(cell.FormId);
            }
        }

        return unknown;
    }
}
