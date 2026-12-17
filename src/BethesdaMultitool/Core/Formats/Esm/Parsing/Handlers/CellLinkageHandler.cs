using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Cells;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Static utility methods for linking cells to worldspaces, inferring worldspace membership,
///     and creating virtual cells for orphan placed references in DMP mode.
/// </summary>
internal static class CellLinkageHandler
{
    private const string SourceNoBoundsFallback = "NoBoundsFallback";
    private const string SourceUniqueBounds = "UniqueBounds";
    private const string SourceAmbiguousBounds = "AmbiguousBounds";
    private const string SourceFragmentRun = "FragmentRun";
    private const string SourceRuntimeCellMap = "RuntimeCellMap";

    /// <summary>TESWorldSpace::PARENT_USE_FLAG PU_LAND: WRLD PNAM bit 0, "Use Land Data".</summary>
    private const ushort ParentUseLandFlag = 0x0001;

    /// <summary>Skyrim WRLD DATA 0x10, "No Landscape": TESWorldSpace::GetNoLand (0x005546EA) tests it.</summary>
    private const byte SkyrimNoLandscapeFlag = 0x10;

    /// <summary>
    ///     Oblivion CELL DATA bit 3. For an exterior cell only 0x004C9890 reads it, and its one caller is the
    ///     remap-gated cull (0x004C58A4), so it hides a remapped LAND only; an interior cell's bit 3 is another flag,
    ///     read by 0x004CA6F0 and 0x004CBE50 (Oblivion 1.2.0416, Read and Emulated;
    ///     TestOutput/oblivion-remap-cull-20261026).
    /// </summary>
    private const uint OblivionHideLandDataFlag = 0x08;

    /// <summary>
    ///     A worldspace's default land height without a DNAM: TESWorldSpace::InitializeData's -2048.0 (New Vegas
    ///     0x823C4598, Fallout 3 0x007C7B0F, Skyrim 0x00551144).
    /// </summary>
    private const float EngineDefaultLandHeight = -2048f;

    /// <summary>Below this magnitude an int holds a persistent reference's truncated coordinate.</summary>
    private const float MaxKeyableCoordinate = 2.0e9f;

    /// <summary>
    ///     Owner call O-2 (rule R2), the one place the bound lives: a gridded CELL with no LAND record and no reference of
    ///     its own holds CreateLandscape's flat plane only when an authored grid of its world (record heights, a LAND
    ///     record or a reference) lies within this Chebyshev distance, the uGridsToLoad 5 grid a player standing in that
    ///     authored cell loads (FO3NV-B12, SK-B4-grid, OB-B4). Null is rule R1: every such CELL holds one. A display
    ///     compromise, not the engine's rule: the engine builds the plane for every LAND-less CELL and every CELL-less
    ///     grid it loads (FO3NV-B8, SK-B3, OB-B3), and BMT draws no CELL-less grid (owner call O-4), so within the bound
    ///     the CELL records show and the CELL-less grids beside them stay empty.
    /// </summary>
    private static readonly int? LandlessCellPlaneRadius = 2;

    /// <summary>
    ///     DMP fallback: infer worldspace membership for exterior cells by testing grid coordinates
    ///     against worldspace bounds (NAM0/NAM9 or MNAM cell ranges). Called when no GRUP hierarchy
    ///     is available to provide exact cell-to-worldspace mapping.
    /// </summary>
    internal static void InferCellWorldspaces(List<CellRecord> cells, List<WorldspaceRecord> worldspaces)
    {
        if (worldspaces.Count == 0)
        {
            return;
        }

        var worldspaceBounds = CellWorldspaceBoundsResolver.BuildWorldspaceBounds(worldspaces);

        if (worldspaceBounds.Count == 0)
        {
            // No worldspaces have bounds data; assign all exterior cells to the first worldspace
            // as a best-effort fallback.
            var fallback = worldspaces[0];
            for (var i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                if (!cell.IsInterior && cell.GridX.HasValue && cell.WorldspaceFormId is null or 0)
                {
                    cells[i] = cell with
                    {
                        WorldspaceFormId = fallback.FormId,
                        WorldspaceAssignmentSource = SourceNoBoundsFallback,
                        CandidateWorldspaceFormIds = [fallback.FormId]
                    };
                }
            }

            Logger.Instance.Debug(
                $"  [Semantic] InferCellWorldspaces: no bounds data, assigned all exterior cells to {fallback.EditorId ?? $"0x{fallback.FormId:X8}"}");
            return;
        }

        var inferredCount = 0;
        var ambiguousCount = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            if (cell.IsInterior || !cell.GridX.HasValue || cell.WorldspaceFormId is > 0)
            {
                continue;
            }

            var gx = cell.GridX.Value;
            var gy = cell.GridY!.Value;
            var candidates = CellWorldspaceBoundsResolver.FindCandidateWorldspaces(worldspaceBounds, gx, gy);
            if (candidates.Count == 0)
            {
                continue;
            }

            if (candidates.Count == 1)
            {
                cells[i] = cell with
                {
                    WorldspaceFormId = candidates[0],
                    WorldspaceAssignmentSource = SourceUniqueBounds,
                    CandidateWorldspaceFormIds = candidates
                };
                inferredCount++;
            }
            else
            {
                cells[i] = cell with
                {
                    WorldspaceAssignmentSource = SourceAmbiguousBounds,
                    CandidateWorldspaceFormIds = candidates
                };
                ambiguousCount++;
            }
        }

        Logger.Instance.Debug(
            $"  [Semantic] InferCellWorldspaces: inferred {inferredCount} cells, left {ambiguousCount} ambiguous across {worldspaceBounds.Count} worldspaces");
    }

    /// <summary>
    ///     Resolve ambiguous DMP cells by connected FormID/grid runs anchored by runtime pCellMap ownership.
    /// </summary>
    internal static int ResolveRuntimeAnchoredCellRuns(
        List<CellRecord> cells,
        List<WorldspaceRecord> worldspaces,
        IReadOnlyDictionary<uint, RuntimeWorldspaceData>? runtimeWorldspaceMaps)
    {
        if (cells.Count == 0 || runtimeWorldspaceMaps is not { Count: > 0 })
        {
            return 0;
        }

        var bounds = CellWorldspaceBoundsResolver.BuildWorldspaceBounds(worldspaces);
        var runtimeOwnerByCell = new Dictionary<uint, uint>();
        foreach (var (worldspaceFormId, worldspaceData) in runtimeWorldspaceMaps)
        {
            foreach (var entry in worldspaceData.Cells)
            {
                runtimeOwnerByCell.TryAdd(entry.CellFormId, worldspaceFormId);
            }
        }

        if (runtimeOwnerByCell.Count == 0)
        {
            return 0;
        }

        var indexByFormId = new Dictionary<uint, int>();
        for (var i = 0; i < cells.Count; i++)
        {
            if (!cells[i].IsInterior && cells[i].GridX.HasValue && cells[i].GridY.HasValue)
            {
                indexByFormId.TryAdd(cells[i].FormId, i);
            }
        }

        var visited = new HashSet<uint>();
        var reassigned = 0;
        var startFormIds = cells
            .Where(c => indexByFormId.ContainsKey(c.FormId))
            .Select(c => c.FormId)
            .ToList();
        foreach (var startFormId in startFormIds)
        {
            if (!visited.Add(startFormId))
            {
                continue;
            }

            var component = CellWorldspaceBoundsResolver.BuildAdjacentFormIdComponent(
                startFormId, cells, indexByFormId, visited);
            var anchorWorldspaces = component
                .Select(index => cells[index].FormId)
                .Where(runtimeOwnerByCell.ContainsKey)
                .Select(formId => runtimeOwnerByCell[formId])
                .Distinct()
                .ToList();
            if (anchorWorldspaces.Count != 1)
            {
                continue;
            }

            var anchorWorldspace = anchorWorldspaces[0];
            foreach (var index in component)
            {
                var candidate = cells[index];
                if (runtimeOwnerByCell.ContainsKey(candidate.FormId) ||
                    candidate.WorldspaceAssignmentSource is "CellGrup" or SourceRuntimeCellMap)
                {
                    continue;
                }

                if (!CellWorldspaceBoundsResolver.CanAssignToAnchoredWorldspace(candidate, anchorWorldspace, bounds))
                {
                    continue;
                }

                var candidates = candidate.CandidateWorldspaceFormIds.Count > 0
                    ? candidate.CandidateWorldspaceFormIds
                    : CellWorldspaceBoundsResolver.FindCandidateWorldspaces(
                        bounds, candidate.GridX!.Value, candidate.GridY!.Value);
                cells[index] = candidate with
                {
                    WorldspaceFormId = anchorWorldspace,
                    WorldspaceAssignmentSource = SourceFragmentRun,
                    CandidateWorldspaceFormIds = candidates.Count > 0 ? candidates : [anchorWorldspace]
                };
                reassigned++;
            }
        }

        if (reassigned > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] ResolveRuntimeAnchoredCellRuns: reassigned {reassigned} ambiguous cells from runtime-anchored fragments");
        }

        return reassigned;
    }

    /// <summary>
    ///     DMP fallback: assign worldspace ownership directly from the runtime pCellMap to any
    ///     exterior cell still lacking a worldspace. <see cref="ResolveRuntimeAnchoredCellRuns" />
    ///     only anchors ambiguous cells reachable from a runtime-owned FormID/grid run; an isolated
    ///     cell that <em>is</em> in a walked pCellMap but has no neighbors and no bounds candidates
    ///     would otherwise stay null. The pCellMap owner is authoritative (see
    ///     <c>RuntimeDataEnricher.EnrichWorldspaceCellMaps</c>), so this is a safe last-step backfill
    ///     mirroring the direct lookup the cell-inventory path already trusts. Grid is backfilled
    ///     from the map entry only when the cell lacks it (exterior cells need grid to emit).
    /// </summary>
    internal static int AssignRuntimeCellMapOwners(
        List<CellRecord> cells,
        IReadOnlyDictionary<uint, RuntimeWorldspaceData>? runtimeWorldspaceMaps)
    {
        if (cells.Count == 0 || runtimeWorldspaceMaps is not { Count: > 0 })
        {
            return 0;
        }

        var ownerByCell = new Dictionary<uint, RuntimeCellMapEntry>();
        var worldspaceByCell = new Dictionary<uint, uint>();
        foreach (var (worldspaceFormId, worldspaceData) in runtimeWorldspaceMaps)
        {
            foreach (var entry in worldspaceData.Cells)
            {
                if (worldspaceByCell.TryAdd(entry.CellFormId, worldspaceFormId))
                {
                    ownerByCell[entry.CellFormId] = entry;
                }
            }
        }

        if (worldspaceByCell.Count == 0)
        {
            return 0;
        }

        var assigned = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            if (cell.IsInterior || cell.IsPersistentCell || cell.WorldspaceFormId is > 0)
            {
                continue;
            }

            if (!worldspaceByCell.TryGetValue(cell.FormId, out var owner) || owner == 0)
            {
                continue;
            }

            var entry = ownerByCell[cell.FormId];
            cells[i] = cell with
            {
                WorldspaceFormId = owner,
                WorldspaceAssignmentSource = SourceRuntimeCellMap,
                GridX = cell.GridX ?? entry.GridX,
                GridY = cell.GridY ?? entry.GridY,
                CandidateWorldspaceFormIds = cell.CandidateWorldspaceFormIds.Count > 0
                    ? cell.CandidateWorldspaceFormIds
                    : [owner]
            };
            assigned++;
        }

        if (assigned > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] AssignRuntimeCellMapOwners: assigned {assigned} exterior cell(s) from runtime pCellMap");
        }

        return assigned;
    }

    /// <summary>
    ///     DMP fallback: reclassify structurally-interior cells that were captured with the interior
    ///     flag cleared. A valid <em>exterior</em> cell always carries both a parent worldspace and
    ///     grid coordinates; a cell flagged exterior yet missing <em>both</em> a worldspace and grid
    ///     cannot be exterior and is treated as interior so it emits via the interior path instead of
    ///     being skipped for "missing parent worldspace." Surfaced by cut/dev cells such as the
    ///     <c>HiddenValley*Sim</c> VR areas (cCellFlags 0x52 — no 0x01 interior bit, pWorldSpace null,
    ///     no grid). Runs after all worldspace inference so a cell that legitimately resolved a
    ///     worldspace (and therefore is exterior) is never flipped. Virtual orphan-recovery cells are
    ///     left untouched.
    /// </summary>
    internal static int NormalizeStructurallyInteriorCells(List<CellRecord> cells)
    {
        var reclassified = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            if (cell.IsInterior ||
                cell.IsVirtual ||
                cell.IsPersistentCell ||
                cell.WorldspaceFormId is > 0 ||
                cell.GridX.HasValue ||
                cell.GridY.HasValue)
            {
                continue;
            }

            cells[i] = cell with { Flags = cell.Flags | 0x01u };
            reclassified++;
        }

        if (reclassified > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] NormalizeStructurallyInteriorCells: reclassified {reclassified} worldspace-less, grid-less exterior cell(s) as interior");
        }

        return reclassified;
    }

    /// <summary>
    ///     DMP fallback: merge orphan-recovery VIRTUAL cells into a co-located non-virtual cell of
    ///     the same worldspace and grid. Orphan refs whose parent cell couldn't be resolved are
    ///     placed in synthetic virtual cells keyed by world position; when a non-virtual cell already
    ///     occupies that (worldspace, grid) the emission-time grid-collision dedup
    ///     (<c>PluginConversionPipeline._emittedExteriorCellCoords</c>) drops the virtual cell and loses its
    ///     refs. Seen in the cut <c>TheStripWorld</c>: the VStreetFluff travel markers were recovered
    ///     into a virtual (0,0) cell colliding with the worldspace persistent cell, so the markers
    ///     never emitted and every package referencing them dangled. Consolidate the refs into the
    ///     surviving non-virtual cell (deduping by FormID) and drop the now-redundant virtual cell so
    ///     the refs emit. Strictly recovers refs the dedup would otherwise discard.
    ///     <para>
    ///         <paramref name="masterFormIds" /> (master ESM record FormIDs) excludes master cells from
    ///         being keepers — recovery targets cut/proto content only. Merging orphan refs into a MASTER
    ///         cell (e.g. a live worldspace's persistent cell such as TheStripWorldNew's 0x0013B310)
    ///         corrupts a real game cell and crashes on GridCellArray attach; for master worldspaces the
    ///         orphan refs are redundant with master, so dropping them (the prior behavior) is correct.
    ///     </para>
    /// </summary>
    internal static int MergeColocatedVirtualOrphanCells(
        List<CellRecord> cells,
        IReadOnlySet<uint>? masterFormIds = null)
    {
        var keeperByKey = new Dictionary<(uint Worldspace, int GridX, int GridY), int>();
        for (var i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            if (c.IsVirtual || c.IsInterior || c.WorldspaceFormId is not > 0 ||
                !c.GridX.HasValue || !c.GridY.HasValue ||
                masterFormIds?.Contains(c.FormId) == true)
            {
                continue;
            }

            keeperByKey.TryAdd((c.WorldspaceFormId.Value, c.GridX.Value, c.GridY.Value), i);
        }

        if (keeperByKey.Count == 0)
        {
            return 0;
        }

        var mergedRefs = 0;
        var consumedVirtual = new HashSet<int>();
        for (var i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            if (!c.IsVirtual || c.IsInterior || c.IsUnresolvedBucket || c.WorldspaceFormId is not > 0 ||
                !c.GridX.HasValue || !c.GridY.HasValue || c.PlacedObjects.Count == 0)
            {
                continue;
            }

            if (!keeperByKey.TryGetValue((c.WorldspaceFormId.Value, c.GridX.Value, c.GridY.Value),
                    out var keeperIndex) || keeperIndex == i)
            {
                continue;
            }

            var keeper = cells[keeperIndex];
            var seen = new HashSet<uint>(keeper.PlacedObjects.Select(p => p.FormId));
            var additions = c.PlacedObjects.Where(p => seen.Add(p.FormId)).ToList();
            if (additions.Count > 0)
            {
                var newPlaced = new List<PlacedReference>(keeper.PlacedObjects);
                newPlaced.AddRange(additions);
                cells[keeperIndex] = keeper with { PlacedObjects = newPlaced };
                mergedRefs += additions.Count;
            }

            consumedVirtual.Add(i);
        }

        if (consumedVirtual.Count == 0)
        {
            return 0;
        }

        var kept = new List<CellRecord>(cells.Count - consumedVirtual.Count);
        for (var i = 0; i < cells.Count; i++)
        {
            if (!consumedVirtual.Contains(i))
            {
                kept.Add(cells[i]);
            }
        }

        cells.Clear();
        cells.AddRange(kept);

        Logger.Instance.Debug(
            $"  [Semantic] MergeColocatedVirtualOrphanCells: merged {mergedRefs} placed ref(s) from " +
            $"{consumedVirtual.Count} virtual cell(s) into co-located non-virtual cells");
        return mergedRefs;
    }

    /// <summary>
    ///     Links parsed cells to their parent worldspace's Cells list
    ///     based on CellRecord.WorldspaceFormId.
    /// </summary>
    internal static void LinkCellsToWorldspaces(List<CellRecord> cells, List<WorldspaceRecord> worldspaces)
    {
        var worldspaceByFormId = new Dictionary<uint, int>();
        for (var i = 0; i < worldspaces.Count; i++)
        {
            worldspaceByFormId.TryAdd(worldspaces[i].FormId, i);
        }

        var cellsByWorldspace = new Dictionary<uint, List<CellRecord>>();
        foreach (var cell in cells)
        {
            if (cell.WorldspaceFormId is > 0 &&
                worldspaceByFormId.ContainsKey(cell.WorldspaceFormId.Value))
            {
                if (!cellsByWorldspace.TryGetValue(cell.WorldspaceFormId.Value, out var list))
                {
                    list = [];
                    cellsByWorldspace[cell.WorldspaceFormId.Value] = list;
                }

                list.Add(cell);
            }
        }

        foreach (var (worldFormId, worldCells) in cellsByWorldspace)
        {
            if (worldspaceByFormId.TryGetValue(worldFormId, out var idx))
            {
                worldspaces[idx] = worldspaces[idx] with { Cells = worldCells };
            }
        }
    }

    /// <summary>
    ///     Child worldspaces that draw terrain they do not own, and the parts of a cell's terrain the engine does not
    ///     draw, per game. Runs after <see cref="LinkCellsToWorldspaces" />.
    ///     <para>
    ///         Fallout 3, New Vegas and Skyrim follow WRLD PNAM bit 0 (PU_LAND, "Use Land Data"): every exterior
    ///         cell of such a child holds its source worldspace's same-grid LAND (the parent, or further up while
    ///         each worldspace has bit 0 and a parent), its own LAND included, or the engine's flat default where that
    ///         worldspace has no LAND heights there (read in all three executables; see
    ///         <see cref="ApplyParentLandRules" />). The same pass sets <see cref="CellRecord.HiddenLandQuadrants" />
    ///         for every exterior cell of those games. The load-order view applies both again over the selected
    ///         records (<c>LoadOrderSelectionView</c>), and <see cref="ApplyParentLandRulesToMergedRecords" /> over a
    ///         fold of plugins parsed one at a time.
    ///     </para>
    ///     <para>
    ///         TES4-era child worldspaces inherit PARENT terrain per cell: retail city worlds carry cells
    ///         with no LAND at all (AnvilWorld's late 0x000CA4xx ring) and 579 pre-release relic LANDs
    ///         the engine ignores (uncompressed and layer-less, skipped at attach time by
    ///         <c>CellRecordHandler</c>), yet in-game those cells render the parent worldspace's textured
    ///         terrain (user-verified in-game A/B at AnvilWorld (-45,-8), 2026-07-21; ICMarketDistrict
    ///         flora planted at parent heights, 2026-07-22). Mirror that: any child-worldspace exterior cell
    ///         without an attached heightmap borrows the WNAM ancestor's same-grid cell heightmap and
    ///         visual data by reference. The shared heightmap keeps its parent-cell provenance stamp, so the
    ///         converter's captured-terrain policies (which check <c>SourceParentCellFormId</c>) are unaffected.
    ///     </para>
    ///     <para>
    ///         Oblivion also culls a remapped LAND (<see cref="ApplyOblivionRemapCull" />): every gridded cell of a
    ///         world whose WNAM resolves hides all four quadrants when it holds no reference or its CELL DATA has 0x08.
    ///         The heights the TES4 rule gives the cell stay, as the engine builds the collision before the cull.
    ///     </para>
    ///     <para>
    ///         Fallout 3, New Vegas, Skyrim and Oblivion draw TESObjectLAND::CreateLandscape's flat grid in a gridded
    ///         exterior cell of a worldspace that does not remap its LAND when the cell has no LAND record or its LAND
    ///         has no VHGT (<see cref="ApplyEngineDefaultPlanes" />). This form treats <paramref name="worldspaces" /> as
    ///         a whole load order (<see cref="EngineDefaultLandScope.LoadOrder" />).
    ///     </para>
    ///     Fallout 4 and later are left as parsed: their parent-land rule is unread.
    /// </summary>
    internal static void InheritTerrainFromParentWorldspaces(
        List<WorldspaceRecord> worldspaces, BethesdaGame game)
    {
        InheritTerrainFromParentWorldspaces(worldspaces, game, EngineDefaultLandScope.LoadOrder);
    }

    /// <summary>
    ///     <see cref="InheritTerrainFromParentWorldspaces(List{WorldspaceRecord}, BethesdaGame)" />, with the flat plane
    ///     scoped by what the collection can know about its LAND (<see cref="EngineDefaultLandScope" />): a memory dump
    ///     <see cref="EngineDefaultLandScope.None" />, a plugin parsed alone
    ///     <see cref="EngineDefaultLandScope.Plugin" />, a load order <see cref="EngineDefaultLandScope.LoadOrder" />.
    ///     The scope decides the plane, and in Skyrim whether a stand-in cell may be drawn as after a loading screen
    ///     (<see cref="EngineDefaultLandScope.SourceLandComplete" />): the PNAM source LAND, the cull and the TES4-era
    ///     rule run whatever it says.
    /// </summary>
    internal static void InheritTerrainFromParentWorldspaces(
        List<WorldspaceRecord> worldspaces, BethesdaGame game, EngineDefaultLandScope scope)
    {
        if (game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim)
        {
            ApplyParentLandRules(worldspaces, game, scope, preserveEffectiveTerrain: false);
            return;
        }

        if (GameProfiles.For(game).HasWorldspaceDefaultWaterHeight)
        {
            return; // Fallout 4 and later: the engine's parent-land rule is unread there.
        }

        var byFormId = new Dictionary<uint, WorldspaceRecord>(worldspaces.Count);
        foreach (var ws in worldspaces)
        {
            byFormId.TryAdd(ws.FormId, ws);
        }

        var parentGridCache = new Dictionary<uint, Dictionary<(int, int), CellRecord>>();
        var inheritedCells = 0;

        foreach (var ws in worldspaces)
        {
            if (ws.ParentWorldspaceFormId is not { } parentId || ws.Cells.Count == 0)
            {
                continue;
            }

            // Walk the WNAM chain (cycle-guarded) to the nearest ancestor with cells.
            var visited = new HashSet<uint> { ws.FormId };
            WorldspaceRecord? ancestor = null;
            uint? current = parentId;
            while (current is { } id && visited.Add(id) && byFormId.TryGetValue(id, out var candidate))
            {
                if (candidate.Cells.Count > 0)
                {
                    ancestor = candidate;
                    break;
                }

                current = candidate.ParentWorldspaceFormId;
            }

            if (ancestor is null)
            {
                continue;
            }

            if (!parentGridCache.TryGetValue(ancestor.FormId, out var parentByGrid))
            {
                parentByGrid = new Dictionary<(int, int), CellRecord>();
                foreach (var pc in ancestor.Cells)
                {
                    // Record heights only: a flat plane an earlier pass laid down is never a parent's LAND.
                    if (pc.GridX is { } pgx && pc.GridY is { } pgy && pc.Heightmap is { IsEngineDefault: false })
                    {
                        parentByGrid.TryAdd((pgx, pgy), pc);
                    }
                }

                parentGridCache[ancestor.FormId] = parentByGrid;
            }

            foreach (var cell in ws.Cells)
            {
                if (cell.IsInterior || cell.Heightmap is not null ||
                    cell.GridX is not { } gx || cell.GridY is not { } gy ||
                    !parentByGrid.TryGetValue((gx, gy), out var parentCell))
                {
                    continue;
                }

                cell.Heightmap = parentCell.Heightmap;
                cell.LandVisualData ??= parentCell.LandVisualData;
                inheritedCells++;
            }
        }

        if (inheritedCells > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] Inherited parent-worldspace terrain for {inheritedCells} child-worldspace cells");
        }

        if (game == BethesdaGame.Oblivion)
        {
            ApplyOblivionRemapCull(worldspaces);
            ApplyOblivionEngineDefaultPlanes(worldspaces, scope);
        }
    }

    /// <summary>
    ///     Applies the Fallout 3, New Vegas and Skyrim land rules
    ///     (<see cref="InheritTerrainFromParentWorldspaces(List{WorldspaceRecord}, BethesdaGame)" />)
    ///     again over <paramref name="merged" />, a <see cref="RecordCollection.MergeWith" /> fold of plugins parsed
    ///     one at a time, as <c>LoadOrderSelectionView</c> applies them over its selected records. Each parse applied
    ///     them to its own plugin, and MergeCellPair keeps the overriding cell's terrain and mask: a DLC that overrides
    ///     a child cell but carries no source LAND at its grid held CreateLandscape's flat default where the engine,
    ///     searching the source worldspace's files from the last, draws the master's LAND, and a mask from the DLC's
    ///     references alone (Skyrim.esm with Update, Dawnguard, HearthFires and Dragonborn: 20 child cells at
    ///     z -27,000, 8 of them drawn, and 3 hiding quadrants the engine draws).
    ///     <para>
    ///         Each gridded exterior cell is copied, since the merge shares the cells no later plugin overrides with
    ///         that plugin's parse. The copy draws its own LAND, sets none aside and hides no quadrant; the rules then
    ///         run over the merged worldspaces, relinked to the copies. A cell's own LAND is the one its parse set
    ///         aside, else what it draws; in a worldspace the merged records remap, a drawn component counts as its
    ///         own only while its provenance stamp names the cell, as a source cell's LAND, the flat default and
    ///         anything the TES4 load-order rebaser cloned (it copies no stamp) do not. MergeCellPair keeps the
    ///         overriding cell's own LAND only, so a master's own LAND under a later plugin's CELL stays out of
    ///         <see cref="CellRecord.OwnLandHeightmap" /> (7 Skyrim and 2 Fallout 3 child cells with the official
    ///         DLCs; nothing draws it). Nor is the own LAND of a plugin the rebaser cloned kept when that plugin's
    ///         parse drew it, having no parent WRLD to remap with (0 retail cells). A cell some plugin remapped
    ///         without an own LAND keeps that plugin's terrain if a later WRLD record clears PNAM bit 0 (no retail
    ///         plugin changes a world's bit 0 or WNAM).
    ///     </para>
    ///     <para>
    ///         <paramref name="landHideFlagSource" /> serves a memory dump merged over its Load Order: BMT reads no
    ///         XCLC byte 8 from a dump, so a merged cell without <see cref="CellRecord.LandHideFlags" /> takes the
    ///         same-FormID plugin cell's (Inferred: the engine loaded it from that record). Plugins alone pass null:
    ///         TESObjectCELL::Load's DATA case re-creates the exterior data with its hide flags 0 (CreateCellData, New
    ///         Vegas 0x823802E8 called at 0x823889A0, Fallout 3 0x00741A20 called at 0x007485F6, Skyrim 0x00513690
    ///         called at 0x005122F2) before XCLC fills it, so an override whose XCLC has no byte 8 hides nothing,
    ///         whatever its master stored.
    ///     </para>
    ///     <para>
    ///         CreateLandscape's flat plane (<see cref="ApplyEngineDefaultPlanes" />) is re-derived the same way, over the
    ///         merged worlds' DNAM, references and LAND presence: the copy holds no plane its plugin's parse laid down.
    ///         Oblivion takes that step and its remap cull. Its WNAM rule is not re-run: a WNAM child's cells stay as
    ///         merged but for a plane a plugin's parse laid down there (dropped: the merged order remaps that world),
    ///         and the plane pass runs over the worlds whose WNAM does not resolve. The cull is derived again over the
    ///         merged references and CELL records, each cell whose mask changes copied first
    ///         (<see cref="ApplyOblivionRemapCullToMergedRecords" />). <paramref name="preserveEffectiveTerrain" />
    ///         synthesizes no plane; the cull still runs. The merge carries no master list, so the pass takes it as a
    ///         complete load order (<see cref="EngineDefaultLandScope.LoadOrder" />): with a master missing, a CELL
    ///         that master owns and a world whose parent only it holds may hold a plane the complete order would not
    ///         (a stated approximation; <c>LoadOrderSelectionView</c> knows its missing masters and lays none
    ///         there), and such a world does not remap in the merge, so no remap cull hides its cells (stated as well).
    ///         The same reading reaches Skyrim's after-loading-screen rule (<see cref="ApplySourceLand" />): a fold
    ///         that lacks the source world's master gives a child cell CreateLandscape's stand-in, and when that
    ///         stand-in lies below the water the cell is drawn flat where the complete order would load the master's
    ///         LAND (stated, SA-L5; a dump preview passes <see cref="EngineDefaultLandScope.None" /> and is not
    ///         concerned).
    ///     </para>
    ///     Writes <paramref name="merged" />'s cell and worldspace lists in place, so <paramref name="merged" /> must
    ///     be a MergeWith product, whose lists are its own. Fallout 4 and later are left as merged.
    /// </summary>
    /// <param name="merged">The viewer-local merge whose LAND rules are recomputed.</param>
    /// <param name="landHideFlagSource">Optional plugin records supplying a dump's absent XCLC hide byte.</param>
    /// <param name="preserveEffectiveTerrain">
    ///     A dump's preview has already selected its captured geometry and optional master hole-fill. Keep that
    ///     effective terrain and its own/captured provenance unchanged; only recompute hide flags and culling.
    /// </param>
    internal static void ApplyParentLandRulesToMergedRecords(RecordCollection merged,
        RecordCollection? landHideFlagSource = null, bool preserveEffectiveTerrain = false)
    {
        if (merged.Game == BethesdaGame.Oblivion)
        {
            if (!preserveEffectiveTerrain)
            {
                ApplyEngineDefaultPlanesToMergedOblivion(merged);
            }

            // A draw rule over the merged references and CELL records: a dump preview keeps its terrain and culls.
            ApplyOblivionRemapCullToMergedRecords(merged);
            return;
        }

        if (merged.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim))
        {
            return;
        }

        var byFormId = new Dictionary<uint, WorldspaceRecord>(merged.Worldspaces.Count);
        foreach (var ws in merged.Worldspaces)
        {
            byFormId.TryAdd(ws.FormId, ws);
        }

        var remappedWorlds = new HashSet<uint>();
        foreach (var ws in merged.Worldspaces)
        {
            if (FindParentLandSource(ws, byFormId) is not null)
            {
                remappedWorlds.Add(ws.FormId);
            }
        }

        var recordHideFlags = LandHideFlagsByCell(landHideFlagSource);
        for (var i = 0; i < merged.Cells.Count; i++)
        {
            var cell = merged.Cells[i];
            if (IsGridCell(cell))
            {
                var remapped = cell.WorldspaceFormId is { } worldId && remappedWorlds.Contains(worldId);
                var hideFlags = LandHideFlagsOf(cell, recordHideFlags);
                merged.Cells[i] = preserveEffectiveTerrain
                    ? cell with
                    {
                        LandHideFlags = hideFlags, HiddenLandQuadrants = 0, LandShownAfterLoadingScreen = false
                    }
                    : WithOwnLandDrawn(cell, remapped, hideFlags);
            }
        }

        merged.RelinkWorldspaceCells();
        // The scope and preserveEffectiveTerrain stay independent: a dump preview keeps its selected terrain and
        // synthesizes no plane, while the cull still runs.
        ApplyParentLandRules(merged.Worldspaces, merged.Game,
            preserveEffectiveTerrain ? EngineDefaultLandScope.None : EngineDefaultLandScope.LoadOrder,
            preserveEffectiveTerrain);
    }

    /// <summary>
    ///     Oblivion's part of <see cref="ApplyParentLandRulesToMergedRecords" />: each gridded cell the plane pass may
    ///     write (one of a world whose WNAM does not resolve, without record heights or a runtime mesh) is copied without
    ///     the plane its plugin's parse laid down, as is any other gridded cell that holds one (a plugin parsed without the
    ///     parent of a WNAM child), and the plane pass runs again over the merged worlds. The merge shares cell instances
    ///     with the plugins' parses, so every other cell stays the merged instance; the WNAM rule is not re-run. The
    ///     remap cull follows (<see cref="ApplyOblivionRemapCullToMergedRecords" />).
    /// </summary>
    private static void ApplyEngineDefaultPlanesToMergedOblivion(RecordCollection merged)
    {
        var byFormId = WorldsByFormId(merged.Worldspaces);
        var planeWorlds = new HashSet<uint>();
        foreach (var ws in merged.Worldspaces)
        {
            if (!IsLandRemapped(ws, BethesdaGame.Oblivion, byFormId))
            {
                planeWorlds.Add(ws.FormId);
            }
        }

        for (var i = 0; i < merged.Cells.Count; i++)
        {
            var cell = merged.Cells[i];
            if (!IsGridCell(cell))
            {
                continue;
            }

            var passMayWrite = cell.WorldspaceFormId is { } worldId && planeWorlds.Contains(worldId) &&
                               EngineDefaultLandPlane.RecordHeights(cell.Heightmap) is null &&
                               cell.RuntimeTerrainMesh is null;
            if (passMayWrite || cell.Heightmap is { IsEngineDefault: true })
            {
                merged.Cells[i] = cell with { Heightmap = EngineDefaultLandPlane.RecordHeights(cell.Heightmap) };
            }
        }

        merged.RelinkWorldspaceCells();
        ApplyOblivionEngineDefaultPlanes(merged.Worldspaces, EngineDefaultLandScope.LoadOrder);
    }

    /// <summary>
    ///     A copy of <paramref name="cell" /> that draws its own LAND, sets none aside, holds no flat plane and hides no
    ///     quadrant (see <see cref="ApplyParentLandRulesToMergedRecords" />).
    /// </summary>
    private static CellRecord WithOwnLandDrawn(CellRecord cell, bool remappedWorld, byte? landHideFlags)
    {
        var heightmap = cell.Heightmap;
        var visualData = cell.LandVisualData;
        if (cell.OwnLandHeightmap is not null || cell.OwnLandVisualData is not null)
        {
            heightmap = cell.OwnLandHeightmap;
            visualData = cell.OwnLandVisualData;
        }
        else if (remappedWorld)
        {
            heightmap = heightmap?.SourceParentCellFormId == cell.FormId ? heightmap : null;
            visualData = visualData?.SourceParentCellFormId == cell.FormId ? visualData : null;
        }
        else
        {
            // A world that does not remap: a flat plane a plugin's parse laid down is the engine's, re-derived over the
            // merge (ApplyEngineDefaultPlanes); a LAND the master holds under an override without one already came
            // through MergeCellPair.
            heightmap = EngineDefaultLandPlane.RecordHeights(heightmap);
        }

        return cell with
        {
            Heightmap = heightmap,
            LandVisualData = visualData,
            OwnLandHeightmap = null,
            OwnLandVisualData = null,
            HiddenLandQuadrants = 0,
            LandShownAfterLoadingScreen = false,
            LandHideFlags = landHideFlags
        };
    }

    /// <summary>XCLC byte 8 of each cell of <paramref name="records" /> that stores one, by FormID.</summary>
    private static Dictionary<uint, byte>? LandHideFlagsByCell(RecordCollection? records)
    {
        if (records is null)
        {
            return null;
        }

        var byCell = new Dictionary<uint, byte>();
        foreach (var cell in records.Cells)
        {
            if (cell.LandHideFlags is { } flags)
            {
                byCell.TryAdd(cell.FormId, flags);
            }
        }

        return byCell;
    }

    /// <summary>
    ///     <paramref name="cell" />'s own XCLC byte 8, else the one <paramref name="recordHideFlags" /> holds for its
    ///     FormID.
    /// </summary>
    private static byte? LandHideFlagsOf(CellRecord cell, Dictionary<uint, byte>? recordHideFlags)
    {
        if (cell.LandHideFlags is not null || recordHideFlags is null)
        {
            return cell.LandHideFlags;
        }

        return recordHideFlags.TryGetValue(cell.FormId, out var flags) ? flags : null;
    }

    /// <summary>
    ///     Fallout 3, New Vegas and Skyrim: what a cell's LAND loads and which of its four quadrants the engine draws,
    ///     read in the New Vegas X360 MemDebug build (PDB), Skyrim's TESV.exe (.map) and the 2021 Fallout 3 PC build
    ///     (the same code shapes, unnamed).
    ///     <para>
    ///         TESObjectLAND::SetCell (New Vegas 0x82371DB8, Skyrim 0x00506610, Fallout 3 0x00728550) sets a LAND's
    ///         0x400 flag when its cell's worldspace has a parent AND PNAM bit 0
    ///         (TESWorldSpace::GetParentWorld(PU_LAND)), for every LAND: TESObjectCELL::GetLand creates one for a
    ///         LAND-less exterior cell. With the flag, TESObjectLAND::Load reads none of the record's VHGT, VNML, VCLR,
    ///         BTXT, ATXT or VTXT. LoadVertices runs CreateLandscape, a flat grid at the default land height
    ///         (<see cref="FlatGridHeight" />), then LoadVerticesIntoArrays reads all of them, and the DATA flags that
    ///         gate them, from the LAND that
    ///         TESWorldSpace::FindLandDataInFile finds at the cell's grid in the worldspace
    ///         <see cref="FindParentLandSource" /> names. When that finds none, LoadVerticesIntoArrays returns before
    ///         reading any record (New Vegas 0x8237877C, Skyrim 0x00507CEE, Fallout 3 0x0072643E) and the flat grid
    ///         stays. TESObjectLAND::Attach3D then builds all four quads and the cell's collision from those arrays.
    ///     </para>
    ///     <para>
    ///         Last, Attach3D culls quad q (New Vegas 0x8237804C..0x823780EC; Fallout 3 0x0071ED91..0x0071EDE4;
    ///         Skyrim TESObjectLAND::ShouldQuadBeCulled 0x005096A0) when the LAND is remapped and the cell's reference
    ///         list is empty (<see cref="ReferenceLists" />), or when TESObjectCELL::GetHideLand(q) holds: XCLC byte 8
    ///         bit q (<see cref="CellRecord.LandHideFlags" />), and in Skyrim also the cell's own worldspace's WRLD
    ///         DATA 0x10. Emulated from the three executables over every input combination with no disagreement
    ///         (TestOutput/pnam-terrain-review-20261022/round3/verify-cull). In Skyrim a cell whose empty list hides
    ///         it, whose water the has-water rule keeps and whose LAND the collection knows is drawn as after a
    ///         loading-screen arrival, whose first Attach3D finds the auto-water reference listed (Read and Emulated
    ///         in TESV.exe 2013-07-17; <see cref="CellRecord.LandShownAfterLoadingScreen" />).
    ///     </para>
    ///     So every exterior cell of a PNAM bit 0 child holds its source's same-grid heights and visual data, by
    ///     reference as the TES4 rule shares them (each keeps its parent-cell provenance stamp), or a flat default
    ///     heightmap with no visual data where the source has no LAND there (no retail master has such a cell); a
    ///     cell's own values move to <see cref="CellRecord.OwnLandHeightmap" /> and
    ///     <see cref="CellRecord.OwnLandVisualData" /> either way. Every exterior cell of these games gets its
    ///     <see cref="CellRecord.HiddenLandQuadrants" />. Last, every gridded cell of a world that does not remap its LAND
    ///     holds CreateLandscape's flat plane as <see cref="ApplyEngineDefaultPlanes" /> decides under
    ///     <paramref name="scope" />, which <paramref name="preserveEffectiveTerrain" /> does not change.
    /// </summary>
    private static void ApplyParentLandRules(List<WorldspaceRecord> worldspaces, BethesdaGame game,
        EngineDefaultLandScope scope, bool preserveEffectiveTerrain)
    {
        var byFormId = new Dictionary<uint, WorldspaceRecord>(worldspaces.Count);
        foreach (var ws in worldspaces)
        {
            byFormId.TryAdd(ws.FormId, ws);
        }

        var sourceGridCache = new Dictionary<uint, Dictionary<(int, int), CellRecord>>();
        var tally = new LandRuleTally();
        foreach (var ws in worldspaces)
        {
            if (ws.Cells.Count == 0)
            {
                continue;
            }

            var noLandscape = game == BethesdaGame.Skyrim &&
                              (ws.Flags.GetValueOrDefault() & SkyrimNoLandscapeFlag) != 0;
            if (FindParentLandSource(ws, byFormId) is not { } source)
            {
                // The LAND is not remapped: only GetHideLand culls.
                foreach (var cell in ws.Cells)
                {
                    if (IsGridCell(cell))
                    {
                        SetHiddenQuadrants(cell, noLandscape ? LandQuadrants.All : HideFlagsOf(cell), tally);
                    }
                }

                continue;
            }

            if (!sourceGridCache.TryGetValue(source.FormId, out var sourceByGrid))
            {
                sourceByGrid = LandCellsByGrid(source);
                sourceGridCache[source.FormId] = sourceByGrid;
            }

            ApplySourceLand(ws, source, sourceByGrid, game, noLandscape, byFormId, scope, tally,
                preserveEffectiveTerrain);
        }

        // CreateLandscape's flat plane, after every source world has been read so that no source map ever sees one.
        // The mask the loop above set stands: only XCLC byte 8 and Skyrim's WRLD DATA 0x10 hide a plane.
        foreach (var ws in worldspaces)
        {
            if (ws.Cells.Count > 0 && !IsLandRemapped(ws, game, byFormId))
            {
                ApplyEngineDefaultPlanes(ws, game, scope, byFormId, tally);
            }
        }

        if (tally.DrawnFromSource + tally.DrawnDefault + tally.AllHidden + tally.PartlyHidden > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] {tally.DrawnFromSource} child-worldspace cells hold their source worldspace's LAND " +
                $"and {tally.DrawnDefault} the engine's flat default (WRLD PNAM bit 0), {tally.OwnLandKept} own " +
                $"LAND(s) kept beside them; terrain hidden in {tally.AllHidden} cell(s), partly in " +
                $"{tally.PartlyHidden}; land shown as after a loading screen in {tally.ShownAfterLoadingScreen} " +
                "(Skyrim: empty list, water kept)");
        }

        LogEngineDefaultPlanes(tally);
    }

    /// <summary>
    ///     The remapped cells of <paramref name="world" />: each takes what its LAND loads from
    ///     <paramref name="source" /> (<see cref="DrawSourceLand" />) and hides all four quadrants when its reference
    ///     list is empty, unless in Skyrim its water is kept and its LAND is known (then, as after a loading-screen
    ///     arrival, only its hide flags), else its hide flags (all four for Skyrim's WRLD DATA 0x10). A dump preview
    ///     preserves its already-selected effective terrain instead of loading the source LAND again; culling still
    ///     applies.
    /// </summary>
    private static void ApplySourceLand(WorldspaceRecord world, WorldspaceRecord source,
        Dictionary<(int, int), CellRecord> sourceByGrid, BethesdaGame game, bool noLandscape,
        Dictionary<uint, WorldspaceRecord> byFormId, EngineDefaultLandScope scope, LandRuleTally tally,
        bool preserveEffectiveTerrain)
    {
        var (ownerCells, persistentGrids) = ReferenceLists(world, game);
        var flatHeight = FlatGridHeight(world, source, game);
        // Skyrim: on a loading-screen arrival (a door, fast travel, a save load) LoadVertices does not attach the
        // land while the loading menu is open, the auto-water reference joins the cell's list, and AttachAllLand3D
        // then makes the land's first Attach3D, whose cull finds the list non-empty: only GetHideLand hides (Read and
        // Emulated in TESV.exe 2013-07-17; exterior-cell-water section 7). A cell that streams in while walking is
        // culled before the reference is listed and stays hidden until the next loading screen; BMT draws every such
        // cell as after a loading screen, at the owner's request. Fallout 3 and New Vegas keep the first attach (0
        // retail cells keep water there; owner call O-1).
        (float Water, float Land)? waterDefaults = game == BethesdaGame.Skyrim && !noLandscape
            ? EngineCellWater.WorldDefaults(world, byFormId, game)
            : null;
        foreach (var cell in world.Cells)
        {
            if (!IsGridCell(cell))
            {
                continue;
            }

            var grid = (cell.GridX.GetValueOrDefault(), cell.GridY.GetValueOrDefault());
            if (!preserveEffectiveTerrain)
            {
                var sourceCell = sourceByGrid.GetValueOrDefault(grid);
                if (DrawSourceLand(cell, sourceCell, flatHeight))
                {
                    tally.OwnLandKept++;
                }

                if (EngineDefaultLandPlane.RecordHeights(sourceCell?.Heightmap) is null)
                {
                    tally.DrawnDefault++;
                }
                else
                {
                    tally.DrawnFromSource++;
                }
            }

            var hasReferences = ownerCells.Contains(cell.FormId) || persistentGrids.Contains(grid);
            // A cell whose XCLC byte 8 hides all four quads shows no land after a loading screen either: not flagged.
            var shownAfterLoadingScreen = !hasReferences && waterDefaults is { } defaults &&
                                          HideFlagsOf(cell) != LandQuadrants.All &&
                                          (scope.SourceLandComplete || HoldsLoadedHeights(cell)) &&
                                          EngineCellWater.KeepsWater(cell, defaults.Water, defaults.Land, game);
            var hidden = noLandscape || (!hasReferences && !shownAfterLoadingScreen)
                ? LandQuadrants.All
                : HideFlagsOf(cell);
            SetHiddenQuadrants(cell, hidden, tally, shownAfterLoadingScreen);
        }
    }

    private static bool IsGridCell(CellRecord cell)
    {
        return !cell.IsInterior && !cell.IsPersistentCell && cell.GridX.HasValue && cell.GridY.HasValue;
    }

    /// <summary>
    ///     Whether <paramref name="cell" /> holds heights a LAND gave it (a record's or a runtime capture's), not
    ///     CreateLandscape's stand-in: outside a complete load order the stand-in may sit where a missing file's LAND
    ///     loads.
    /// </summary>
    private static bool HoldsLoadedHeights(CellRecord cell)
    {
        return cell.Heightmap is { IsEngineDefault: false } ||
               (cell.Heightmap is null && cell.RuntimeTerrainMesh is not null);
    }

    /// <summary>
    ///     XCLC byte 8's quadrant bits: GetHideLand tests 1 &lt;&lt; q for q 0 to 3, so bits 4 to 7 are unused.
    /// </summary>
    private static byte HideFlagsOf(CellRecord cell)
    {
        return (byte)(cell.LandHideFlags.GetValueOrDefault() & LandQuadrants.All);
    }

    private static void SetHiddenQuadrants(CellRecord cell, byte hidden, LandRuleTally tally,
        bool shownAfterLoadingScreen = false)
    {
        cell.HiddenLandQuadrants = hidden;
        cell.LandShownAfterLoadingScreen = shownAfterLoadingScreen;
        if (shownAfterLoadingScreen)
        {
            tally.ShownAfterLoadingScreen++;
        }

        if (LandQuadrants.AllHidden(hidden))
        {
            tally.AllHidden++;
        }
        else if (hidden != 0)
        {
            tally.PartlyHidden++;
        }
    }

    /// <summary>
    ///     Points <paramref name="cell" /> at what its LAND loads: <paramref name="sourceCell" />'s heights and visual
    ///     data, or CreateLandscape's flat grid at <paramref name="flatHeight" /> where the source has no LAND heights
    ///     at the grid (no LAND: LoadVerticesIntoArrays returns at once; a LAND without VHGT: Inferred, VHGT being the
    ///     only height LoadVerticesIntoArrays writes). The cell's own values move aside first. A cell that already
    ///     holds that pair is left alone, so a second pass never overwrites the own LAND. Returns whether the own LAND
    ///     moved aside.
    /// </summary>
    private static bool DrawSourceLand(CellRecord cell, CellRecord? sourceCell, float flatHeight)
    {
        // The source's record heights only: a flat plane the source cell holds is the engine's, not a LAND the child
        // could load, so the child keeps its own flat default (near miss: drawing the source's plane at its height).
        var drawnHeightmap = EngineDefaultLandPlane.RecordHeights(sourceCell?.Heightmap)
                             ?? EngineDefaultLand(cell.Heightmap, flatHeight, LandHeightmapOrigin.EngineDefaultRemapped);
        var drawnVisualData = sourceCell?.LandVisualData;
        if (ReferenceEquals(cell.Heightmap, drawnHeightmap) && ReferenceEquals(cell.LandVisualData, drawnVisualData))
        {
            return false; // already drawn from the source, or the flat default and nothing of its own
        }

        // A flat grid an earlier pass laid down is the engine's, never the cell's own LAND.
        var ownHeightmap = EngineDefaultLandPlane.RecordHeights(cell.Heightmap);
        var movedAside = ownHeightmap is not null || cell.LandVisualData is not null;
        if (movedAside)
        {
            cell.OwnLandHeightmap = ownHeightmap;
            cell.OwnLandVisualData = cell.LandVisualData;
        }

        cell.Heightmap = drawnHeightmap;
        cell.LandVisualData = drawnVisualData;
        return movedAside;
    }

    /// <summary>Counts for the debug line <see cref="ApplyParentLandRules" /> logs.</summary>
    private sealed class LandRuleTally
    {
        public int DrawnFromSource { get; set; }
        public int DrawnDefault { get; set; }
        public int OwnLandKept { get; set; }
        public int AllHidden { get; set; }
        public int PartlyHidden { get; set; }
        public int ShownAfterLoadingScreen { get; set; }
        public int PlanesWithoutLand { get; set; }
        public int PlanesUnderLand { get; set; }
        public int Islands { get; set; }
        public int WorldsWithUnknownParent { get; set; }
    }

    /// <summary>
    ///     CreateLandscape's flat grid as BMT holds heights: VHGT offset = height / 8 with every delta 0, so each of
    ///     the 1,089 vertices sits at <paramref name="defaultLandHeight" /> (the division is exact for every retail
    ///     height). It carries no provenance stamp and its <see cref="LandHeightmap.Origin" /> names the case, so the
    ///     dmp-to-esm planner never emits it as the cell's LAND. <paramref name="current" /> is returned when it already
    ///     is that grid of that origin, which keeps the pass idempotent.
    /// </summary>
    private static LandHeightmap EngineDefaultLand(LandHeightmap? current, float defaultLandHeight,
        LandHeightmapOrigin origin)
    {
        var offset = defaultLandHeight / 8f;
        if (current is { SourceParentCellFormId: null, ExactHeights: null } &&
            current.Origin == origin &&
            BitConverter.SingleToInt32Bits(current.HeightOffset) == BitConverter.SingleToInt32Bits(offset) &&
            current.HeightDeltas.Length == TerrainConstants.LandVertexCount &&
            Array.TrueForAll(current.HeightDeltas, static delta => delta == 0))
        {
            return current;
        }

        return new LandHeightmap
        {
            HeightOffset = offset,
            HeightDeltas = new sbyte[TerrainConstants.LandVertexCount],
            Origin = origin
        };
    }

    /// <summary>
    ///     The height CreateLandscape gives a remapped cell's flat grid. Fallout 3 and New Vegas read the cell's own
    ///     worldspace (TESWorldSpace::GetDefaultLandHeight: Fallout 3 0x007CA400 reads +0xC8, New Vegas 0x823BF578
    ///     +0xD0); Skyrim's (0x005544F0) recurses into GetParentWorld(PU_LAND) while there is one, which is the chain
    ///     <see cref="FindParentLandSource" /> walks, so it reads <paramref name="source" />. Either is the DNAM
    ///     default land height, or TESWorldSpace::InitializeData's -2048.0 without a DNAM (all Read).
    /// </summary>
    private static float FlatGridHeight(WorldspaceRecord world, WorldspaceRecord source, BethesdaGame game)
    {
        var owner = game == BethesdaGame.Skyrim ? source : world;
        return owner.DefaultLandHeight ?? EngineDefaultLandHeight;
    }

    /// <summary>
    ///     The reference lists the engine has filled when a remapped world's cell attaches its LAND, both loaders
    ///     filling them before LoadVertices (Read): each cell's own temporary and persistent children
    ///     (TESObjectCELL::LoadTempDataFromFile, TESDataHandler::ConstructObject, TESObjectCELL::AddReference) and the
    ///     world's persistent references keyed to its grid by position (TESWorldSpace::AssignPersistentRefsToCell,
    ///     <see cref="TryGetPersistentGrid" />). Initially disabled references count; nothing filters them.
    ///     <para>
    ///         A reference that BMT's persistent-reference redistribution moved names its container in
    ///         <c>OriginCellFormId</c>: one from the world's persistent cell is keyed by its own position, wherever
    ///         BMT placed it, and any other counts for the cell it was loaded under. A cell's PlacedObjects holds the
    ///         REFR, ACHR and ACRE records (a dump's PGRE too) and every one of them, deleted or not: Skyrim adds
    ///         a deleted temporary child that has a NAME, Fallout 3 and New Vegas add none (their REFR Load fails), and
    ///         Skyrim also skips a deleted or Full-LOD persistent reference. BMT drops neither (a stated
    ///         approximation; 0 deleted references and 0 cells changed by Full-LOD in the retail bit 0 children,
    ///         Measured).
    ///     </para>
    ///     <para>
    ///         Three more stated approximations, none of which changes a retail cell (Measured over Skyrim.esm and
    ///         Fallout3.esm with their official DLCs, TestOutput/pnam-terrain-review-20261022/round4): the engine also
    ///         lists placed projectiles and hazards (New Vegas TESObjectCELL::LoadTempDataFromFile takes form types
    ///         0x3A to 0x40, Skyrim's cell-child test 0x3F to 0x48), which BMT keeps in PlacedHazards and does not
    ///         count here (167 PHZD in Skyrim's bit 0 children, none in Fallout 3's); BMT also maps a cell's type 10
    ///         child group, which LoadTempDataFromFile never reads (0 retail groups); and AddReference adds nothing
    ///         for a NAME naming no loaded form, which BMT keeps (0 retail references).
    ///     </para>
    ///     <para>
    ///         Oblivion 1.2.0416 (Read and Emulated; TestOutput/oblivion-remap-cull-20261026) holds the same two parts
    ///         at its cull. The own children: LoadTempDataFromFile (0x004D1340) hands a file's REFR, ACHR and ACRE to
    ///         the factory, from an ESM the type 9 group and a type 10 group only when it comes before the type 9 or
    ///         alone, never a type 8, and from an ESP every group at startup (the gates Read, that listing path
    ///         Inferred); AddReference (0x004D35D0) lists one whose Load returned true, so never a fresh deleted
    ///         reference or one whose NAME names no TESBoundObject, and an initially disabled one is listed. The
    ///         world's persistent references keyed to the grid: AddPersistentRef (0x004F0120) skips form flag 0x4000,
    ///         and 0x004F03F0, run from LoadCell only, lists them (<see cref="TryGetPersistentGrid" />). BMT maps
    ///         groups 8, 9 and 10 alike and in any order, keeps fresh deleted references, those whose NAME names no
    ///         bound object and those with form flag 0x4000, and keys every reference of the persistent cell, its type
    ///         9 group's included, which an ESM never loads: stated approximations that change no retail cell
    ///         (Measured over Oblivion.esm and the ten official plugins).
    ///     </para>
    /// </summary>
    private static (HashSet<uint> OwnerCells, HashSet<(int, int)> PersistentGrids) ReferenceLists(
        WorldspaceRecord world, BethesdaGame game)
    {
        var cellsByFormId = new Dictionary<uint, CellRecord>(world.Cells.Count);
        foreach (var cell in world.Cells)
        {
            cellsByFormId.TryAdd(cell.FormId, cell);
        }

        var ownerCells = new HashSet<uint>();
        var persistentGrids = new HashSet<(int, int)>();
        foreach (var cell in world.Cells)
        {
            foreach (var reference in cell.PlacedObjects)
            {
                var origin = reference.OriginCellFormId is { } originId &&
                             cellsByFormId.TryGetValue(originId, out var originCell)
                    ? originCell
                    : cell;
                if (!origin.IsPersistentCell)
                {
                    ownerCells.Add(origin.FormId);
                }
                else if (TryGetPersistentGrid(reference, game, out var grid))
                {
                    persistentGrids.Add(grid);
                }
            }
        }

        return (ownerCells, persistentGrids);
    }

    /// <summary>
    ///     The grid a worldspace keys a persistent reference to: (int)x &gt;&gt; 12, (int)y &gt;&gt; 12
    ///     (TESWorldSpace::GetKeyForWorldCoord and TESObjectCELL::IsPointInCellExterior, Read). New Vegas (0x823BF710,
    ///     fctiwz) and Skyrim (0x00554D40, __ftol2) truncate toward zero; Fallout 3 (0x007CAF70) converts with the x87
    ///     fistp, which rounds by the control word: round half to even, the x87 default (Assumed). Oblivion
    ///     (GetKeyForWorldCoord 0x004EFE40, IsPointInCell 0x004CC540) converts with fistp too, then shifts right 12:
    ///     round half to even under 0x027F, the one absolute control word its CRT loads (Read and Emulated over 205
    ///     edge points; the mode in play Inferred). False for a coordinate no int holds, NaN included.
    /// </summary>
    private static bool TryGetPersistentGrid(PlacedReference reference, BethesdaGame game, out (int, int) grid)
    {
        if (MathF.Abs(reference.X) < MaxKeyableCoordinate && MathF.Abs(reference.Y) < MaxKeyableCoordinate)
        {
            grid = (PersistentGridOf(reference.X, game), PersistentGridOf(reference.Y, game));
            return true;
        }

        grid = default;
        return false;
    }

    private static int PersistentGridOf(float coordinate, BethesdaGame game)
    {
        var whole = game is BethesdaGame.Fallout3 or BethesdaGame.Oblivion
            ? (int)MathF.Round(coordinate, MidpointRounding.ToEven)
            : (int)coordinate;
        return whole >> 12;
    }

    /// <summary>
    ///     The exterior cells of <paramref name="world" /> that carry LAND data, by grid: the first one with record
    ///     heights, else the first with visual data only. A flat plane is the engine's, never a LAND the source holds.
    ///     FindCellInFile finds one cell per grid in a file; no retail master repeats a grid in Wasteland or Tamriel.
    /// </summary>
    private static Dictionary<(int, int), CellRecord> LandCellsByGrid(WorldspaceRecord world)
    {
        var byGrid = new Dictionary<(int, int), CellRecord>();
        foreach (var cell in world.Cells)
        {
            var heights = EngineDefaultLandPlane.RecordHeights(cell.Heightmap);
            if (cell.IsInterior || cell.IsPersistentCell || cell.GridX is not { } gx || cell.GridY is not { } gy ||
                (heights is null && cell.LandVisualData is null))
            {
                continue;
            }

            if (!byGrid.TryGetValue((gx, gy), out var kept) ||
                (EngineDefaultLandPlane.RecordHeights(kept.Heightmap) is null && heights is not null))
            {
                byGrid[(gx, gy)] = cell;
            }
        }

        return byGrid;
    }

    /// <summary>
    ///     The worldspace whose LAND a cell of <paramref name="world" /> draws, or null when it draws its own. Null
    ///     unless <paramref name="world" /> has PNAM bit 0 and a parent (SetCell); then, as
    ///     TESWorldSpace::FindLandDataInFile recurses (New Vegas 0x823C3248, Skyrim 0x00554150, Fallout 3 0x007CA0D0),
    ///     it steps to the parent while the current worldspace also has bit 0 and a parent, and stops at the first one
    ///     that does not, whose own cells are searched even when it has none at the grid. A WNAM cycle, which the
    ///     engine would never leave, gives null.
    /// </summary>
    private static WorldspaceRecord? FindParentLandSource(
        WorldspaceRecord world, Dictionary<uint, WorldspaceRecord> byFormId)
    {
        var visited = new HashSet<uint> { world.FormId };
        var current = world;
        while (GetParentLandWorld(current, byFormId) is { } parent)
        {
            if (!visited.Add(parent.FormId))
            {
                return null;
            }

            current = parent;
        }

        return ReferenceEquals(current, world) ? null : current;
    }

    /// <summary>
    ///     TESWorldSpace::GetParentWorld(PU_LAND) (New Vegas 0x823BF668, Skyrim 0x00554790, Fallout 3 0x007CB820): the
    ///     WNAM parent when PNAM bit 0 is set and the parent resolves, else null.
    /// </summary>
    private static WorldspaceRecord? GetParentLandWorld(
        WorldspaceRecord world, Dictionary<uint, WorldspaceRecord> byFormId)
    {
        return (world.ParentUseFlags.GetValueOrDefault() & ParentUseLandFlag) != 0 &&
               world.ParentWorldspaceFormId is { } parentId &&
               byFormId.TryGetValue(parentId, out var parent)
            ? parent
            : null;
    }

    /// <summary>
    ///     TESObjectLAND::CreateLandscape's flat plane in the gridded exterior cells of <paramref name="world" />, a
    ///     worldspace whose LAND is not remapped (Fallout 3, New Vegas and Skyrim: no PNAM bit 0 parent; Oblivion: no
    ///     WNAM that resolves; <see cref="IsLandRemapped" />).
    ///     <para>
    ///         Read in all four engines and independently verified (TestOutput/flat-default-land-20261026; 80 of 86
    ///         claims CONFIRMED, none refuted): TESObjectCELL::GetLand makes a LAND for a CELL without one, and
    ///         LoadVertices runs CreateLandscape then Attach3D (FO3NV-B1, SK-B1, OB-B1); a LAND without VHGT loads over the
    ///         same flat grid and keeps its own VCLR, BTXT, ATXT and VTXT (SK-B2, OB-B2; Fallout 3 and New Vegas Inferred,
    ///         FO3NV-B6). The grid is four 17 x 17 quads at 128 units with normals (0, 0, 1) and vertex colors
    ///         (1, 1, 1, 0) (FO3NV-A1, A3, A4; SK-A2, A4; OB-A1 to A3) at <see cref="PlaneHeight" />, drawn with the
    ///         game's default land texture alone where the LAND has no layers (FO3NV-A8, SK-A5-binding, OB-A4). Only XCLC
    ///         byte 8 and Skyrim's WRLD DATA 0x10 hide it: the empty-reference cull needs the remap bit (FO3NV-B2,
    ///         SK-B4-cull), and Oblivion culls no plane (OB-B1).
    ///     </para>
    ///     <para>
    ///         A cell holds <see cref="LandHeightmapOrigin.EngineDefaultNoHeights" /> under a LAND record without
    ///         heights, and <see cref="LandHeightmapOrigin.EngineDefaultNoLand" /> without a LAND record when it holds a
    ///         reference (<see cref="ReferenceLists" />: its own children, or a persistent reference keyed to its grid) or
    ///         an authored grid (record heights, a LAND record or a reference) lies within
    ///         <see cref="LandlessCellPlaneRadius" />. <paramref name="scope" /> narrows both: a dump holds none, a plugin
    ///         alone holds a LAND-less plane only under the CELLs it owns and none in a world whose parent it lacks, and a
    ///         cell whose LAND the collection cannot determine holds none. A cell already holding a plane keeps the same
    ///         object (idempotent), and one no longer entitled to a plane loses it.
    ///     </para>
    /// </summary>
    private static void ApplyEngineDefaultPlanes(WorldspaceRecord world, BethesdaGame game,
        EngineDefaultLandScope scope, Dictionary<uint, WorldspaceRecord> byFormId, LandRuleTally tally)
    {
        if (!scope.Planes || game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
                or BethesdaGame.Skyrim or BethesdaGame.Oblivion))
        {
            return;
        }

        if (!scope.ParentWorldsComplete && HasUnresolvedParent(world, game, byFormId))
        {
            tally.WorldsWithUnknownParent++;
            return;
        }

        var (ownerCells, persistentGrids) = ReferenceLists(world, game);
        var authored = new HashSet<(int, int)>(persistentGrids);
        foreach (var cell in world.Cells)
        {
            if (IsPlaneCandidate(cell) && (HasLandTerrain(cell) || ownerCells.Contains(cell.FormId)))
            {
                authored.Add(GridOf(cell));
            }
        }

        var height = PlaneHeight(world, game);
        foreach (var cell in world.Cells)
        {
            if (!IsPlaneCandidate(cell) || EngineDefaultLandPlane.RecordHeights(cell.Heightmap) is not null ||
                cell.RuntimeTerrainMesh is not null)
            {
                continue;
            }

            var hasReference = ownerCells.Contains(cell.FormId) || persistentGrids.Contains(GridOf(cell));
            if (PlaneOrigin(cell, scope, hasReference, authored, tally) is { } origin)
            {
                cell.Heightmap = EngineDefaultLand(cell.Heightmap, height, origin);
                if (origin == LandHeightmapOrigin.EngineDefaultNoHeights)
                {
                    tally.PlanesUnderLand++;
                }
                else
                {
                    tally.PlanesWithoutLand++;
                }
            }
            else if (cell.Heightmap is { IsEngineDefault: true })
            {
                cell.Heightmap = null;
            }
        }
    }

    /// <summary>
    ///     The plane <paramref name="cell" /> holds under <paramref name="scope" />, or null: under a LAND record without
    ///     heights always (the LAND is known); without one, only under a CELL the scope lets it judge, and then when the
    ///     cell holds a reference or lies within <see cref="LandlessCellPlaneRadius" /> of authored content (an island
    ///     beyond the bound holds none).
    /// </summary>
    private static LandHeightmapOrigin? PlaneOrigin(CellRecord cell, EngineDefaultLandScope scope, bool hasReference,
        HashSet<(int, int)> authored, LandRuleTally tally)
    {
        if (scope.CellsWithUnknownLand?.Contains(cell.FormId) == true)
        {
            return null;
        }

        if (cell.HasLandRecord || cell.LandVisualData is not null)
        {
            return LandHeightmapOrigin.EngineDefaultNoHeights;
        }

        if (scope.LandlessOnlyUnderOwnCells && !IsOwnCell(cell, scope.OwnFileIndex))
        {
            return null;
        }

        if (hasReference || LandlessCellPlaneRadius is not { } radius ||
            NearAuthored(GridOf(cell), authored, radius))
        {
            return LandHeightmapOrigin.EngineDefaultNoLand;
        }

        tally.Islands++;
        return null;
    }

    /// <summary>
    ///     Whether the plugin parsed alone owns <paramref name="cell" />: its FormID's file index is the plugin's own
    ///     (the master count, or above it, which the loader also maps to the plugin itself).
    /// </summary>
    private static bool IsOwnCell(CellRecord cell, int? ownFileIndex)
    {
        return ownFileIndex is { } own && (cell.FormId >> 24) >= own;
    }

    /// <summary>A gridded exterior cell that is neither a dump's virtual tile nor an unresolved bucket.</summary>
    private static bool IsPlaneCandidate(CellRecord cell)
    {
        return IsGridCell(cell) && !cell.IsVirtual && !cell.IsUnresolvedBucket;
    }

    /// <summary>A cell with LAND terrain of its own: record heights, a LAND record, visual data or a runtime mesh.</summary>
    private static bool HasLandTerrain(CellRecord cell)
    {
        return EngineDefaultLandPlane.RecordHeights(cell.Heightmap) is not null || cell.HasLandRecord ||
               cell.LandVisualData is not null || cell.RuntimeTerrainMesh is not null;
    }

    /// <summary>Whether an authored grid lies within Chebyshev distance <paramref name="radius" /> of <paramref name="grid" />.</summary>
    private static bool NearAuthored((int X, int Y) grid, HashSet<(int, int)> authored, int radius)
    {
        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                if (authored.Contains((grid.X + dx, grid.Y + dy)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static (int X, int Y) GridOf(CellRecord cell)
    {
        return (cell.GridX.GetValueOrDefault(), cell.GridY.GetValueOrDefault());
    }

    /// <summary>
    ///     The plane's height. Fallout 3 and New Vegas take the cell's own worldspace's DNAM default land height, with no
    ///     parent recursion (FO3NV-A2, emulated: own 1000 under a parent of 500 gives 1000); Skyrim the same for a world
    ///     that does not remap (SK-A3-height); else TESWorldSpace::InitializeData's -2048.0. Oblivion has no DNAM and
    ///     draws -2048.0 always (OB-A0, OB-A1). A non-finite DNAM, which the engine would write as NaN, is drawn at
    ///     -2048.0 (no retail world has one).
    /// </summary>
    private static float PlaneHeight(WorldspaceRecord world, BethesdaGame game)
    {
        return game != BethesdaGame.Oblivion && world.DefaultLandHeight is { } height && float.IsFinite(height)
            ? height
            : EngineDefaultLandHeight;
    }

    /// <summary>
    ///     Whether the cells of <paramref name="world" /> load a remapped LAND and so hold no plane of their own:
    ///     TESObjectLAND::SetCell sets 0x400 when GetParentWorld(PU_LAND) returns a parent, PNAM bit 0 and a resolved WNAM
    ///     (FO3NV-B2, SK-B-remap), in Oblivion (SetCell 0x004BFDC0) when the WNAM resolves, whatever the parent holds
    ///     (OB-B0). The plane pass and Oblivion's remap cull (<see cref="ApplyOblivionRemapCull" />) read it. A WNAM
    ///     cycle counts as remapped.
    /// </summary>
    private static bool IsLandRemapped(WorldspaceRecord world, BethesdaGame game,
        Dictionary<uint, WorldspaceRecord> byFormId)
    {
        return game == BethesdaGame.Oblivion
            ? world.ParentWorldspaceFormId is { } parentId && byFormId.ContainsKey(parentId)
            : GetParentLandWorld(world, byFormId) is not null;
    }

    /// <summary>
    ///     Whether <paramref name="world" /> names a parent the collection lacks where that parent would remap its LAND
    ///     (Oblivion: any WNAM; the others: PNAM bit 0 and a WNAM). A plugin alone, or a load order missing a master,
    ///     cannot tell whether such a world remaps in game.
    /// </summary>
    private static bool HasUnresolvedParent(WorldspaceRecord world, BethesdaGame game,
        Dictionary<uint, WorldspaceRecord> byFormId)
    {
        if (world.ParentWorldspaceFormId is not { } parentId || parentId == 0 || byFormId.ContainsKey(parentId))
        {
            return false;
        }

        return game == BethesdaGame.Oblivion || (world.ParentUseFlags.GetValueOrDefault() & ParentUseLandFlag) != 0;
    }

    /// <summary>
    ///     Oblivion: the flat plane in every world whose WNAM does not resolve, after the WNAM rule has filled the WNAM
    ///     children. The WNAM rule reads record heights only, so it never borrows a plane.
    /// </summary>
    private static void ApplyOblivionEngineDefaultPlanes(List<WorldspaceRecord> worldspaces,
        EngineDefaultLandScope scope)
    {
        var byFormId = WorldsByFormId(worldspaces);
        var tally = new LandRuleTally();
        foreach (var ws in worldspaces)
        {
            if (ws.Cells.Count > 0 && !IsLandRemapped(ws, BethesdaGame.Oblivion, byFormId))
            {
                ApplyEngineDefaultPlanes(ws, BethesdaGame.Oblivion, scope, byFormId, tally);
            }
        }

        LogEngineDefaultPlanes(tally);
    }

    /// <summary>
    ///     Oblivion's cull of a remapped LAND (Oblivion 1.2.0416, read and emulated, independently verified;
    ///     TestOutput/oblivion-remap-cull-20261026). TESObjectLAND::SetCell (0x004BFDC0) sets 0x400 on every LAND of a
    ///     world whose WNAM resolves (<see cref="IsLandRemapped" />), its own record's included, and at the end of
    ///     every TESObjectLAND::Attach3D (0x004C5880..0x004C58C3) the engine ORs APP_CULLED into the Land node of all
    ///     four quadrants of such a LAND when the cell's object list is empty (<see cref="ReferenceLists" />) or the
    ///     exterior cell's DATA has 0x08 (<see cref="OblivionHideLandDataFlag" />). It never clears the bit and
    ///     touches neither the collision Attach3D built first, nor the Water node, nor the cell's other nodes.
    ///     Oblivion stores no per-quadrant hide data (its XCLC is 8 bytes), so the mask is all four or none, and every
    ///     gridded cell of a world that does not remap holds none. Writes the parse's own cells in place.
    /// </summary>
    private static void ApplyOblivionRemapCull(List<WorldspaceRecord> worldspaces)
    {
        var (masks, emptyList, byDataFlag) = OblivionRemapCullMasks(worldspaces);
        foreach (var (cell, hidden) in masks)
        {
            cell.HiddenLandQuadrants = hidden;
        }

        if (emptyList + byDataFlag > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] Oblivion remap cull: {emptyList + byDataFlag} WNAM-child cell(s) hidden whole " +
                $"({emptyList} with no reference, {byDataFlag} by CELL DATA 0x08)");
        }
    }

    /// <summary>
    ///     <see cref="ApplyOblivionRemapCull" /> over a <see cref="RecordCollection.MergeWith" /> fold. MergeCellPair
    ///     keeps the overriding cell's mask, while the engine culls by the merged references under the overriding CELL
    ///     record's DATA: it loads an ESP's records at startup, and LoadCell, which never reloads a CELL record already
    ///     loaded, adds the master's temporary children (V-4: the gates Read; the ESP startup listing and the
    ///     override-DATA rule Inferred). So the cull runs again over the merged records. The merge shares the cells
    ///     no later plugin overrides with that plugin's parse, so a cell whose mask changes is copied before it is
    ///     written, and the worlds are relinked to the copies.
    /// </summary>
    private static void ApplyOblivionRemapCullToMergedRecords(RecordCollection merged)
    {
        merged.RelinkWorldspaceCells();
        var (masks, _, _) = OblivionRemapCullMasks(merged.Worldspaces);
        var copied = false;
        for (var i = 0; i < merged.Cells.Count; i++)
        {
            var cell = merged.Cells[i];
            if (masks.TryGetValue(cell, out var hidden) && cell.HiddenLandQuadrants != hidden)
            {
                merged.Cells[i] = cell with { HiddenLandQuadrants = hidden };
                copied = true;
            }
        }

        if (copied)
        {
            merged.RelinkWorldspaceCells();
        }
    }

    /// <summary>
    ///     The mask <see cref="ApplyOblivionRemapCull" /> gives each gridded cell of <paramref name="worldspaces" />,
    ///     by cell instance, with how many cells it hides for an empty list and how many for DATA 0x08 alone.
    /// </summary>
    private static (Dictionary<CellRecord, byte> Masks, int EmptyList, int ByDataFlag) OblivionRemapCullMasks(
        List<WorldspaceRecord> worldspaces)
    {
        var byFormId = WorldsByFormId(worldspaces);
        // CellRecord compares by value, so the masks are keyed by instance.
        var masks = new Dictionary<CellRecord, byte>(ReferenceEqualityComparer.Instance);
        var emptyList = 0;
        var byDataFlag = 0;
        foreach (var ws in worldspaces)
        {
            if (ws.Cells.Count == 0)
            {
                continue;
            }

            if (!IsLandRemapped(ws, BethesdaGame.Oblivion, byFormId))
            {
                // SetCell leaves 0x400 clear, so Attach3D culls nothing.
                foreach (var cell in ws.Cells)
                {
                    if (IsGridCell(cell))
                    {
                        masks[cell] = 0;
                    }
                }

                continue;
            }

            var (ownerCells, persistentGrids) = ReferenceLists(ws, BethesdaGame.Oblivion);
            foreach (var cell in ws.Cells)
            {
                if (!IsGridCell(cell))
                {
                    continue;
                }

                var listed = ownerCells.Contains(cell.FormId) || persistentGrids.Contains(GridOf(cell));
                var hidden = !listed || (cell.Flags & OblivionHideLandDataFlag) != 0;
                if (!listed)
                {
                    emptyList++;
                }
                else if (hidden)
                {
                    byDataFlag++;
                }

                masks[cell] = hidden ? LandQuadrants.All : (byte)0;
            }
        }

        return (masks, emptyList, byDataFlag);
    }

    private static Dictionary<uint, WorldspaceRecord> WorldsByFormId(List<WorldspaceRecord> worldspaces)
    {
        var byFormId = new Dictionary<uint, WorldspaceRecord>(worldspaces.Count);
        foreach (var ws in worldspaces)
        {
            byFormId.TryAdd(ws.FormId, ws);
        }

        return byFormId;
    }

    private static void LogEngineDefaultPlanes(LandRuleTally tally)
    {
        if (tally.PlanesWithoutLand + tally.PlanesUnderLand + tally.Islands + tally.WorldsWithUnknownParent == 0)
        {
            return;
        }

        Logger.Instance.Debug(
            $"  [Semantic] CreateLandscape's flat plane: {tally.PlanesWithoutLand} cell(s) without a LAND record, " +
            $"{tally.PlanesUnderLand} under a LAND without VHGT; none in {tally.Islands} LAND-less cell(s) beyond the " +
            $"bound ({LandlessCellPlaneRadius} cells of authored content) and in {tally.WorldsWithUnknownParent} " +
            "world(s) whose parent did not resolve");
    }

    /// <summary>
    ///     DMP fallback: create virtual cells for orphan REFR/ACHR/ACRE records that were not
    ///     assigned to any real cell. Groups orphans by their XY-derived grid position and
    ///     creates synthetic CellRecord entries so they appear on the world map.
    ///     Interior cell refs are separated and grouped into interior cell stubs instead of
    ///     being placed on the exterior world map.
    /// </summary>
    internal static List<CellRecord> CreateVirtualCells(
        List<CellRecord> existingCells,
        IReadOnlyList<ExtractedRefrRecord> allRefrs,
        RecordParserContext context)
    {
        // Collect FormIDs of all refs already placed in cells
        var placedFormIds = new HashSet<uint>();
        foreach (var cell in existingCells)
        {
            foreach (var obj in cell.PlacedObjects)
            {
                placedFormIds.Add(obj.FormId);
            }
        }

        // Find orphan refs (have a valid position but not in any cell). A place within a unit of the origin is taken
        // for one never set, unless the game itself has the ref in an interior, where it is a place like any other.
        var orphans = allRefrs
            .Where(r => !placedFormIds.Contains(r.Header.FormId) && r.Position is { } position &&
                        (MathF.Abs(position.X) > 1f || MathF.Abs(position.Y) > 1f ||
                         (r.ParentCellIsInterior == true &&
                          (float.IsNormal(position.X) || float.IsNormal(position.Y)))))
            .ToList();

        if (orphans.Count == 0)
        {
            return [];
        }

        // Separate interior refs — these should not appear on the exterior world map.
        // Interior cell refs have local coordinates (often near origin), so they would
        // cluster at map center (0,0) if placed on the exterior map.
        var exteriorOrphans = new List<ExtractedRefrRecord>();
        var interiorOrphans = new List<ExtractedRefrRecord>();
        foreach (var orphan in orphans)
        {
            if (orphan.ParentCellIsInterior == true)
            {
                interiorOrphans.Add(orphan);
            }
            else
            {
                exteriorOrphans.Add(orphan);
            }
        }

        if (interiorOrphans.Count > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] CreateVirtualCells: {orphans.Count} orphans ({exteriorOrphans.Count} exterior, {interiorOrphans.Count} interior)");
        }

        var cellByFormId = new Dictionary<uint, CellRecord>();
        foreach (var cell in existingCells)
        {
            cellByFormId.TryAdd(cell.FormId, cell);
        }

        // Phase 0.5: Create stub cells from runtime cell maps for cells not yet parsed.
        // This gives Phase 1 (ParentCellFormId) and Phase 1.5 (grid lookup) real CellRecords
        // to assign orphans to, instead of falling through to virtual cells.
        var stubsCreated = PersistentRefRedistributor.CreateCellMapStubs(existingCells, cellByFormId, context);
        var parentSignalStubsCreated =
            PersistentRefRedistributor.CreateReferencedCellStubs(orphans, existingCells, cellByFormId, context);

        // Persistent-ref redistribution is hoisted to a separate top-level pass invoked from
        // RecordParser AFTER CreateVirtualCells returns. By then Phase 1 has already moved
        // persistent refs into their owning persistent cell containers via ParentCellFormId,
        // and the redistribution has refs to actually move. Calling it here would run before
        // those refs exist.

        // Phase Interior: Group interior orphans by their parent cell FormID.
        var interiorCellsCreated =
            PersistentRefRedistributor.AssignInteriorOrphans(interiorOrphans, existingCells, cellByFormId, context);
        if (interiorCellsCreated > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] CreateVirtualCells: created {interiorCellsCreated} interior cell stubs for {interiorOrphans.Count} interior refs");
        }

        if (exteriorOrphans.Count == 0)
        {
            if (stubsCreated > 0 || parentSignalStubsCreated > 0 || interiorCellsCreated > 0)
            {
                Logger.Instance.Debug(
                    "  [Semantic] CreateVirtualCells: all orphans resolved (stubs + interior), no virtual cells needed");
            }

            return [];
        }

        // Phase 1: Assign exterior orphans to existing cells using ParentCellFormId,
        // falling back to runtime ExtraPersistentCell when the direct parent-cell signal is absent.
        var reassigned = 0;
        var trueOrphans = new List<ExtractedRefrRecord>();
        foreach (var orphan in exteriorOrphans)
        {
            var assignmentCellFormId = orphan.ParentCellFormId ?? orphan.PersistentCellFormId;
            if (assignmentCellFormId.HasValue &&
                cellByFormId.TryGetValue(assignmentCellFormId.Value, out var parentCell))
            {
                parentCell.PlacedObjects.Add(ToPlacedReference(orphan, context, "ParentCell"));
                reassigned++;
            }
            else
            {
                trueOrphans.Add(orphan);
            }
        }

        if (reassigned > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] CreateVirtualCells: {reassigned}/{exteriorOrphans.Count} exterior orphans reassigned via parent/persistent cell");
        }

        if (trueOrphans.Count == 0)
        {
            Logger.Instance.Debug("  [Semantic] CreateVirtualCells: all orphans reassigned, no virtual cells needed");
            return [];
        }

        var virtualCells = new List<CellRecord>();

        // Phase 1.25: some DMP fragments preserve REFR runs immediately before the first
        // CELL record in the same authored worldspace fragment. The forward-only CELL offset
        // proximity fallback cannot attach those refs to a real cell because the owning CELL
        // record is missing from the dump. When a whole orphan offset cluster sits next to
        // exactly one worldspace's parsed cells, create a worldspace-scoped virtual tile at
        // the refs' actual grid instead of leaving them in the global unresolved bucket.
        var offsetClusterResolved = OffsetClusterOrphanResolver.ResolveOffsetClusteredExteriorOrphans(
            trueOrphans,
            existingCells,
            context,
            out var offsetClusterVirtualCells);
        if (offsetClusterResolved > 0)
        {
            virtualCells.AddRange(offsetClusterVirtualCells);
            var offsetClusterResolvedFormIds = offsetClusterVirtualCells
                .SelectMany(cell => cell.PlacedObjects)
                .Select(placed => placed.FormId)
                .ToHashSet();
            trueOrphans = trueOrphans
                .Where(orphan => !offsetClusterResolvedFormIds.Contains(orphan.Header.FormId))
                .ToList();

            Logger.Instance.Debug(
                $"  [Semantic] CreateVirtualCells: {offsetClusterResolved} orphan ref(s) resolved via offset-cluster worldspace adjacency");

            if (trueOrphans.Count == 0)
            {
                Logger.Instance.Debug(
                    "  [Semantic] CreateVirtualCells: all orphans resolved, no unresolved buckets needed");
                return virtualCells;
            }
        }

        // Phase 1.5: Use worldspace cell maps to resolve orphans by position -> grid -> real cell.
        // Uses per-worldspace grid maps to avoid cross-worldspace contamination when multiple
        // worldspaces have cells at the same grid coordinates.
        if (context.RuntimeWorldspaceCellMaps is { Count: > 0 })
        {
            // Build per-worldspace grid-to-cell maps
            var gridToCellByWorldspace = new Dictionary<uint, Dictionary<(int, int), uint>>();
            foreach (var (wsFormId, wsData) in context.RuntimeWorldspaceCellMaps)
            {
                var gridMap = new Dictionary<(int, int), uint>();
                foreach (var cellEntry in wsData.Cells)
                {
                    gridMap.TryAdd((cellEntry.GridX, cellEntry.GridY), cellEntry.CellFormId);
                }

                if (gridMap.Count > 0)
                {
                    gridToCellByWorldspace[wsFormId] = gridMap;
                }
            }

            if (gridToCellByWorldspace.Count > 0)
            {
                // Build bounding boxes from actual cell positions for worldspace disambiguation.
                var wsBounds = PersistentRefRedistributor.BuildWorldspaceBoundsFromCellMaps(gridToCellByWorldspace);

                var cellMapResolved = 0;
                var stillOrphans = new List<ExtractedRefrRecord>();
                foreach (var orphan in trueOrphans)
                {
                    var (gx, gy) = CellUtils.WorldToCellCoordinates(orphan.Position!.X, orphan.Position.Y);

                    var resolvedCell = PersistentRefRedistributor.TryResolveOrphanByGrid(
                        gx, gy, gridToCellByWorldspace, wsBounds, cellByFormId, context);
                    if (resolvedCell != null)
                    {
                        resolvedCell.PlacedObjects.Add(ToPlacedReference(orphan, context, "GridMap"));
                        cellMapResolved++;
                    }
                    else
                    {
                        stillOrphans.Add(orphan);
                    }
                }

                if (cellMapResolved > 0)
                {
                    Logger.Instance.Debug(
                        $"  [Semantic] CreateVirtualCells: {cellMapResolved}/{trueOrphans.Count} orphans resolved via worldspace cell maps");
                }

                trueOrphans = stillOrphans;

                if (trueOrphans.Count == 0)
                {
                    Logger.Instance.Debug(
                        "  [Semantic] CreateVirtualCells: all orphans resolved, no virtual cells needed");
                    return virtualCells;
                }
            }
        }

        // Diagnostic: count exterior refs near origin that weren't classified as interior.
        // These may be unloaded persistent refs or interior refs with unknown cell type.
        var nearOriginExterior = trueOrphans.Count(r =>
            MathF.Abs(r.Position!.X) < 100f && MathF.Abs(r.Position.Y) < 100f);
        if (nearOriginExterior > 0)
        {
            Logger.Instance.Debug(
                $"  [Semantic] CreateVirtualCells: {nearOriginExterior} exterior orphans near (0,0) — " +
                "may be unloaded persistent refs or interior refs with unknown cell type");
        }

        // Phase 2: Bin remaining orphans into worldspace-scoped virtual cells, but only when the
        // computed grid is plausible for that worldspace. Refs whose position doesn't fall within
        // any known worldspace's bounds go into per-worldspace (or null) Unresolved buckets so we
        // don't fabricate spurious tile assignments at [0,0] or wherever floor(pos/4096) lands.
        var wsBoundsForPhase2 = context.RuntimeWorldspaceCellMaps is { Count: > 0 }
            ? PersistentRefRedistributor.BuildWorldspaceBoundsFromCellMaps(
                context.RuntimeWorldspaceCellMaps.ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value.Cells.GroupBy(c => (c.GridX, c.GridY))
                        .ToDictionary(g => g.Key, g => g.First().CellFormId)))
            : [];

        var virtualByKey = new Dictionary<(uint WsFormId, int Gx, int Gy), CellRecord>();
        var unresolvedByWs = new Dictionary<uint, CellRecord>();
        var syntheticFormId = 0xFF000001u;
        var unresolvedFormId = 0xFE100001u;

        foreach (var orphan in trueOrphans)
        {
            var pos = orphan.Position!;
            var (gx, gy) = CellUtils.WorldToCellCoordinates(pos.X, pos.Y);

            // Find a worldspace whose grid bounds contain (gx, gy).
            // wsBounds is sorted by cell count ascending, so smallest (most specific) wins.
            uint? matchedWs = null;
            foreach (var (wsFormId, minGX, minGY, maxGX, maxGY, _) in wsBoundsForPhase2)
            {
                if (gx >= minGX && gx <= maxGX && gy >= minGY && gy <= maxGY)
                {
                    matchedWs = wsFormId;
                    break;
                }
            }

            if (matchedWs is uint wsId)
            {
                var key = (wsId, gx, gy);
                if (!virtualByKey.TryGetValue(key, out var vcell))
                {
                    var wsName = context.GetEditorId(wsId) ?? $"0x{wsId:X8}";
                    vcell = new CellRecord
                    {
                        FormId = syntheticFormId++,
                        EditorId = $"[Virtual {gx},{gy} {wsName}]",
                        GridX = gx,
                        GridY = gy,
                        WorldspaceFormId = wsId,
                        WorldspaceAssignmentSource = "Virtual",
                        PlacedObjects = [],
                        IsVirtual = true,
                        IsBigEndian = orphan.Header.IsBigEndian
                    };
                    virtualByKey[key] = vcell;
                    virtualCells.Add(vcell);
                }

                vcell.PlacedObjects.Add(ToPlacedReference(orphan, context, "Virtual"));
            }
            else
            {
                // Position doesn't fall within any known worldspace — true unresolved ref.
                var bucketWs = orphan.ParentCellFormId is uint pcid &&
                               cellByFormId.TryGetValue(pcid, out var pcell) &&
                               pcell.WorldspaceFormId is uint pcws
                    ? pcws
                    : 0u;

                if (!unresolvedByWs.TryGetValue(bucketWs, out var ucell))
                {
                    var wsName = bucketWs == 0
                        ? "Unknown"
                        : context.GetEditorId(bucketWs) ?? $"0x{bucketWs:X8}";
                    ucell = new CellRecord
                    {
                        FormId = unresolvedFormId++,
                        EditorId = $"[Unresolved {wsName}]",
                        GridX = null,
                        GridY = null,
                        WorldspaceFormId = bucketWs == 0 ? null : bucketWs,
                        PlacedObjects = [],
                        IsVirtual = true,
                        IsUnresolvedBucket = true,
                        IsBigEndian = orphan.Header.IsBigEndian
                    };
                    unresolvedByWs[bucketWs] = ucell;
                    virtualCells.Add(ucell);
                }

                ucell.PlacedObjects.Add(ToPlacedReference(orphan, context, "Unresolved"));
            }
        }

        Logger.Instance.Debug(
            $"  [Semantic] CreateVirtualCells: {trueOrphans.Count} true orphans -> " +
            $"{virtualByKey.Count} bounded virtual cells, {unresolvedByWs.Count} unresolved buckets");

        return virtualCells;
    }

    /// <summary>
    ///     Top-level pass invoked from RecordParser after CreateVirtualCells. Delegates to
    ///     <see cref="PersistentRefRedistributor" />.
    /// </summary>
    internal static int RedistributePersistentRefs(
        List<CellRecord> existingCells,
        RecordParserContext context)
    {
        return PersistentRefRedistributor.RedistributePersistentRefs(existingCells, context);
    }

    /// <summary>
    ///     Whether a reference's box belongs to a decal. Triggers, rooms and sounds have one too, which nothing reads and
    ///     which would cost memory. A base record of another file is not known here, so its box stays.
    /// </summary>
    private static bool KeepsDecalBox(ExtractedRefrRecord reference, RecordParserContext context)
    {
        return reference.DecalBox is not null &&
               (!context.RecordsByFormId.TryGetValue(reference.BaseFormId, out var record) ||
                record.RecordType is "TXST" or "PDCL");
    }

    internal static PlacedReference ToPlacedReference(
        ExtractedRefrRecord r, RecordParserContext context, string? assignmentSource = null)
    {
        // Construction-time Bounds/ModelPath enrichment: RecordParser builds the base-object
        // indexes BEFORE cell parsing and stashes them on the context, so the ref is born enriched
        // instead of being with-cloned by a post-parse sweep (5.1M clones on Fallout 76). Null
        // indexes (direct-parser callers, tests) just leave both fields null — the old pre-sweep
        // state.
        ObjectBounds? bounds = null;
        if (context.PlacedObjectBoundsIndex is { } boundsIndex)
        {
            boundsIndex.TryGetValue(r.BaseFormId, out bounds);
        }

        string? modelPath = null;
        if (context.PlacedObjectModelIndex is { } modelIndex &&
            !modelIndex.TryGetValue(r.BaseFormId, out modelPath) &&
            context.PlacedObjectLeveledModels?.For(r.BaseFormId, r.Header.FormId) is { } shown)
        {
            modelPath = shown.Path;
            bounds = shown.Bounds ?? bounds;
        }

        return new PlacedReference
        {
            Bounds = bounds,
            ModelPath = modelPath,
            FormId = r.Header.FormId,
            BaseFormId = r.BaseFormId,
            BaseEditorId = r.BaseEditorId ?? context.GetEditorId(r.BaseFormId),
            RecordType = r.Header.RecordType,
            X = r.Position?.X ?? 0,
            Y = r.Position?.Y ?? 0,
            Z = r.Position?.Z ?? 0,
            RotX = r.Position?.RotX ?? 0,
            RotY = r.Position?.RotY ?? 0,
            RotZ = r.Position?.RotZ ?? 0,
            Scale = r.Scale,
            Radius = r.Radius,
            RadioData = r.RadioData,
            Count = r.Count,
            OwnerFormId = r.OwnerFormId,
            EncounterZoneFormId = r.EncounterZoneFormId,
            MaterialSwapFormId = r.MaterialSwapFormId,
            EmittanceFormId = r.EmittanceFormId,
            LockLevel = r.LockLevel,
            LockKeyFormId = r.LockKeyFormId,
            LockFlags = r.LockFlags,
            LockNumTries = r.LockNumTries,
            LockTimesUnlocked = r.LockTimesUnlocked,
            EnableParentFormId = r.EnableParentFormId,
            EnableParentFlags = r.EnableParentFlags,
            SpecialRenderingFlags = r.SpecialRenderingFlags,
            PersistentCellFormId = r.PersistentCellFormId,
            StartingPosition = r.StartingPosition,
            StartingWorldOrCellFormId = r.StartingWorldOrCellFormId,
            PackageStartLocation = r.PackageStartLocation,
            MerchantContainerFormId = r.MerchantContainerFormId,
            LeveledCreatureOriginalBaseFormId = r.LeveledCreatureOriginalBaseFormId,
            LeveledCreatureTemplateFormId = r.LeveledCreatureTemplateFormId,
            IsPersistent = r.Header.IsPersistent,
            IsInitiallyDisabled = r.Header.IsInitiallyDisabled,
            DestinationDoorFormId = r.DestinationDoorFormId,
            TeleportPosRot = r.TeleportPosRot,
            TeleportFlags = r.TeleportFlags,
            IsMapMarker = r.IsMapMarker,
            MarkerType = r.MarkerType.HasValue ? (MapMarkerType)r.MarkerType.Value : null,
            // Resolve the marker's FULL through the localized .STRINGS table (the table isn't loaded during the
            // descriptor scan, so the eager MarkerName is a 4-byte string ID misread as garbage for Skyrim/FO4).
            // ReadFullName resolves the ID and falls back to inline text for non-localized FNV/Xbox plugins.
            MarkerName = r.MarkerNameRaw is { Length: > 0 } rawMarkerName
                ? context.ReadFullName(rawMarkerName)
                : r.MarkerName,
            LinkedRefKeywordFormId = r.LinkedRefKeywordFormId,
            LinkedRefFormId = r.LinkedRefFormId,
            LinkedRefChildrenFormIds = r.LinkedRefChildrenFormIds,
            BendableSpline = r.BendableSpline,
            DecalBox = KeepsDecalBox(r, context) ? r.DecalBox : null,
            StructuralData = r.StructuralData,
            EditorId = r.EditorId,
            Offset = r.Header.Offset,
            IsBigEndian = r.Header.IsBigEndian,
            AssignmentSource = assignmentSource,
            // Header bit 7: Oblivion's Turn Off Fire (design OB-FIRE2); consumed by the Oblivion world view only.
            TurnOffFire = (r.Header.Flags & 0x80) != 0
        };
    }
}
