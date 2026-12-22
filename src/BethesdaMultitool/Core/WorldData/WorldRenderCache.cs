using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Per-loaded-world render cache. Keeps decoded LAND/runtime terrain, derived texture
///     grids, and the per-cell baked placement lists scoped to one
///     <see cref="WorldViewData" /> instance.
/// </summary>
internal sealed class WorldRenderCache : ITrackableResource
{
    internal WorldActorCatalog? ActorCatalog { get; set; }
    // Bake terrain neighbor lookups + per-quadrant CellLayerWeightTable
    // at LoadData (or lazily on first build). Inputs are worldspace-static (cell LAND +
    // cardinal neighbors' LAND); see TerrainRenderer12.BuildCellTextureSet. Moves
    // ~0.05 ms per cell out of TryBuildAndCache, smoothing the 16-cell-per-frame mesh
    // build burst when entering a new area.
    /// <summary>
    ///     Ceiling for each per-cell derived cache. Sized so a 33-grid worldspace (68 KB a cell)
    ///     never evicts at all - about 7,700 cells, more than any such worldspace holds - while a
    ///     129-grid one settles at a few hundred resident cells instead of tens of thousands.
    /// </summary>
    internal const long MaxDerivedCacheBytes = 512L * 1024L * 1024L;

    private readonly ConcurrentDictionary<CellRecord, IReadOnlyList<PlacedLight>> _placedLights =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<CellRecord, RenderableReference[]> _placements =
        new(ReferenceEqualityComparer.Instance);

    // A cell's list while its grass is left out (GetPlacementListGrassOptional). The full list replaces it, and the
    // cell is then in _placements only.
    private readonly ConcurrentDictionary<CellRecord, RenderableReference[]> _placementsWithoutGrass =
        new(ReferenceEqualityComparer.Instance);

    // GrassCellReach.OutsideCellMargin, kept with the game and grass records it was computed from.
    private GrassMargin? _grassMargin;

    // Per mesh, the largest resolved-bounds terms over every installed placement index (C.4); merged at install.
    private readonly ConcurrentDictionary<uint, ReferencePlacementMeshGroup> _meshBoundsTerms = new();
    private readonly ConcurrentDictionary<CellRecord, ReferencePlacementSpatialIndex> _placementSpatialIndexes =
        new(ReferenceEqualityComparer.Instance);

    private readonly ConcurrentDictionary<CellRecord, DecodedTerrainCell> _terrain =
        new(ReferenceEqualityComparer.Instance);

    private readonly BoundedDerivedCache<CellRecord, CellTerrainTextureSet> _terrainTextureSets =
        new(MaxDerivedCacheBytes);

    private readonly BoundedDerivedCache<CellRecord, TextureWinnerGrid> _textureWinners =
        new(MaxDerivedCacheBytes);

    // Fallout 4 only (design FO4-PRECOMBINE R4R-02): the bounds centers of the references a cell's bake hid under
    // its precombined art, installed with the cell's placement list (same lock, same generation, bytes counted in the
    // same TrackInstalled call) and removed with it by SetCombinedArt. Read by CollectFramingCenters.
    private readonly ConcurrentDictionary<CellRecord, Vector3[]> _combinedHiddenCenters =
        new(ReferenceEqualityComparer.Instance);

    // Guards the art source, its generation and every install or removal of a Fallout 4 cell WITH XCRI in
    // _placements, _placedLights, _combinedHiddenCenters and _placementSpatialIndexes. Cells without XCRI never take it.
    private readonly Lock _combinedArtLock = new();

    private ICombinedArtSource? _combinedArt;

    // Incremented by every change of the art source (under _combinedArtLock). A bake of a cell with XCRI reads it
    // before it starts and installs its list only when it is unchanged at install time.
    private long _combinedArtGeneration;

    // Running stats totals, maintained at the insertion sites so GetStats is O(1). Only two paths
    // subtract: the derived caches' evictions (TrackReleased) and SetCombinedArt's removal of the
    // Fallout 4 cells with XCRI (TrackRemoved), each subtracting exactly what its install added.
    private long _trackedBytes;
    private long _trackedEntries;

    /// <summary>
    ///     Base-FormID → <see cref="PlacedObjectCategory" /> index (the owning
    ///     <see cref="WorldViewData.CategoryIndex" />). Set once at LoadData, before any placement
    ///     list is baked, so each <see cref="RenderableReference" /> carries its category for the
    ///     renderer's per-category visibility filter (for example, user-hidden activators). Null until
    ///     set → placements bake with <see cref="PlacedObjectCategory.Unknown" />.
    /// </summary>
    internal IReadOnlyDictionary<uint, PlacedObjectCategory>? CategoryIndex { get; set; }

    /// <summary>
    ///     FO4-family BNDS base definitions and their TNAM texture sets. These are seeded before the
    ///     first cell bake because spline placements carry XBSD but deliberately have no ModelPath;
    ///     without the indexes the ordinary missing-model guard would correctly filter them out.
    /// </summary>
    internal IReadOnlyDictionary<uint, BendableSplineRecord>? BendableSplineIndex { get; set; }

    internal IReadOnlyDictionary<uint, TextureSetRecord>? TextureSetIndex { get; set; }

    /// <summary>Starfield's decals by FormID, set before the first cell is baked; null or empty for other games.</summary>
    internal IReadOnlyDictionary<uint, ProjectedDecalRecord>? ProjectedDecals { get; set; }

    /// <summary>Whether this world can have decals.</summary>
    internal bool HasDecalRecords => TextureSetIndex is { Count: > 0 } || ProjectedDecals is { Count: > 0 };

    // The decals of each cell that came near the camera. Unlike the placements they do not depend on combined art.
    private readonly ConcurrentDictionary<CellRecord, PlacedDecal[]> _placedDecals =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>The objects of Starfield's pack-ins, set before the first cell is baked; null when there are none.</summary>
    internal PackInCatalog? PackIns { get; set; }

    /// <summary>
    ///     Base-FormID → resolved alternate-texture set (the owning
    ///     <see cref="WorldViewData.AlternateTexturesByFormId" />). Set once at LoadData alongside
    ///     <see cref="CategoryIndex" />, before any placement list is baked, so each placement of a
    ///     re-skinned base (e.g. a billboard) carries its per-shape MODS override into its own
    ///     mesh-cache variant. Null → no alternate textures applied (the common case).
    /// </summary>
    internal IReadOnlyDictionary<uint, AlternateTextureSet>? AlternateTextureIndex { get; set; }

    /// <summary>
    ///     MSWP FormID → normalized material-swap table (the owning
    ///     <see cref="WorldViewData.MaterialSwapsByFormId" />). Set once at LoadData alongside
    ///     <see cref="AlternateTextureIndex" />. FO4/FO76 placements carrying an XMSP resolve through
    ///     this at bake time: the swaps merge into the placement's <see cref="AlternateTextureSet" />
    ///     so its mesh decodes as a distinct variant with the replacement <c>.bgsm</c> render state.
    ///     Null → no material swaps applied (every game before FO4).
    /// </summary>
    internal IReadOnlyDictionary<uint, MaterialSwapTable>? MaterialSwapIndex { get; set; }

    /// <summary>
    ///     Base-FormID → default MSWP FormID (the owning
    ///     <see cref="WorldViewData.BaseMaterialSwapsByFormId" /> — FO4-family base-record
    ///     <c>MODS</c>). The bake-time fallback for placements with no REFR <c>XMSP</c>; a
    ///     placement's own XMSP always wins. Null → no base-record swaps (every game before FO4).
    /// </summary>
    internal IReadOnlyDictionary<uint, uint>? BaseMaterialSwapIndex { get; set; }

    /// <summary>
    ///     Base-FormID → <c>MODC</c> color-remap index (the owning
    ///     <see cref="WorldViewData.BaseColorRemapsByFormId" />, FO4-family). Folded into the
    ///     placement's <see cref="AlternateTextureSet" /> at bake time so the decode overrides the
    ///     material's gradient-palette row and the mesh cache keys the colorway as its own variant.
    ///     Null → no color remaps (every game before FO4).
    /// </summary>
    internal IReadOnlyDictionary<uint, float>? BaseColorRemapIndex { get; set; }

    /// <summary>
    ///     Refs whose XESP enable-parent chain resolves to disabled in the initial world state
    ///     (WorldViewData.XespDisabledRefs). OR'd into each placement's initially-disabled flag at
    ///     bake time so parent-gated effect meshes don't always draw.
    /// </summary>
    internal IReadOnlyCollection<uint>? XespDisabledRefs { get; set; }

    /// <summary>
    ///     Fallout 4's bUseCombinedObjects (design FO4-PRECOMBINE R10; the engine's compiled default 1, H5). Read at
    ///     bake time: false bakes every Fallout 4 cell per reference. Set before SetCombinedArt; the 3D view reloads its
    ///     pipeline on a change (RefreshResidentAssets). Ignored for every other game.
    /// </summary>
    internal bool UseCombinedObjects { get; set; } = true;

    /// <summary>
    ///     Fallout 4's item-base set (the owning <see cref="WorldViewData.CombinedObjectItemBases" />, R6): a listed
    ///     reference whose base is in it keeps its own 3D. Set once at LoadData, before any placement list is baked.
    ///     Null exempts nothing.
    /// </summary>
    internal IReadOnlySet<uint>? CombinedObjectItemBases { get; set; }

    /// <summary>
    ///     The precombined art source the Fallout 4 bake gates its hide on (R6b), set through
    ///     <see cref="SetCombinedArt" />. Null: no reference pipeline, so every Fallout 4 cell bakes per reference.
    /// </summary>
    internal ICombinedArtSource? CombinedArt => Volatile.Read(ref _combinedArt);

    /// <summary>The R6b counters of this cache's Fallout 4 bakes; reset by every change of the art source.</summary>
    internal CombinedArtCounters CombinedArtCounters { get; } = new();

    /// <summary>
    ///     Base-FormID → LIGH record. Set from <see cref="WorldViewData.LightsByFormId" /> before
    ///     placement baking so a REFR can produce a local-light emitter independently of whether
    ///     its base record also carries a renderable model.
    /// </summary>
    internal IReadOnlyDictionary<uint, LightRecord>? LightIndex { get; set; }

    /// <summary>
    ///     REGN/LIGH runtime source lookup for placed-reference XEMI links. Kept on the world cache
    ///     so the renderer can sample weather-backed sources at draw time without turning every
    ///     time-of-day color into another decoded mesh variant.
    /// </summary>
    internal IReadOnlyDictionary<uint, ExternalEmittanceSource>? ExternalEmittanceIndex { get; set; }

    /// <summary>LTEX and GRAS lookup tables used by the lazy per-cell grass scatter bake.</summary>
    internal IReadOnlyDictionary<uint, LandscapeTextureRecord>? LandTextureIndex { get; set; }

    internal IReadOnlyDictionary<uint, GrassRecord>? GrassIndex { get; set; }

    /// <summary>
    ///     Exterior cells by (worldspace, grid X, grid Y), each grid's winner chosen as the 3D view's grid lookup
    ///     chooses it (<see cref="WorldSpatialIndex.PreferGridLookupCell" />). Oblivion's grass bake reads it: a
    ///     candidate CreateGrass jitters onto the west or south neighbor stands on that neighbor's LAND, as TES answers
    ///     it (OB-GRASS; <see cref="BuildExteriorCellIndex" />). Null drops such candidates (SA-5). Set once, before
    ///     the first cell bake.
    /// </summary>
    internal IReadOnlyDictionary<(uint World, int X, int Y), CellRecord>? ExteriorCellsByGrid { get; set; }

    /// <summary>Game profile and worldspace water plane used by the engine-family grass rules.</summary>
    internal BethesdaGame Game { get; set; }

    internal WorldWaterCatalog? WaterCatalog { get; set; }
    internal IReadOnlyDictionary<uint, WaterRecord>? WaterRecords { get; set; }
    internal BethesdaGame? WaterGame { get; set; }

    /// <summary>
    ///     The WATR appearance the cell's water draws with, as the 3D view binds it
    ///     (<see cref="WaterAppearance.FromWaterRecord" />: the DNAM colours, ANAM opacity and the FNAM reflective and
    ///     lava flags): the cell's XCWT, else the world's NAM2 route, else the Fallout 3 and New Vegas engine defaults
    ///     (<see cref="WaterAppearanceSelectionResolver.ResolveSelected" />). Null without a catalog, a resolved WATR
    ///     or usable colours: the map then draws no water there rather than a stand-in colour.
    /// </summary>
    internal WaterAppearance? GetWaterAppearance(CellRecord cell)
    {
        if (WaterCatalog is null || WaterRecords is null) return null;
        var selection = WaterAppearanceSelectionResolver.ResolveSelected(cell,
            WaterCatalog.Get(cell.IsInterior ? null : cell.WorldspaceFormId), WaterRecords, WaterGame ?? Game, cell.IsInterior);
        return WaterAppearance.FromWaterRecord(selection.Water);
    }

    internal float? GetWaterHeight(CellRecord cell, float? fallback = null, bool fallbackRequiresWater = false) =>
        WaterCatalog is { } catalog ? catalog.ResolveHeight(cell, fallback, fallbackRequiresWater)
            : ResolveEffectiveWaterHeight(cell, fallback, fallbackRequiresWater);

    /// <summary>
    ///     The water height the grass bake gates against: GetWaterHeight after the has-water recompute
    ///     (<see cref="WorldWaterCatalog.ResolveGrassWaterHeight" />: a dropped cell gates against -FLT_MAX, passed as
    ///     <see cref="float.MinValue" />; Oblivion keeps BMT's own route). Without a catalog, as
    ///     <see cref="GetWaterHeight" />.
    /// </summary>
    internal float? GetGrassWaterHeight(CellRecord cell, float? fallback = null, bool fallbackRequiresWater = false) =>
        WaterCatalog is { } catalog ? catalog.ResolveGrassWaterHeight(cell, fallback, fallbackRequiresWater)
            : ResolveEffectiveWaterHeight(cell, fallback, fallbackRequiresWater);

    internal float? DefaultWaterHeight { get; set; }

    /// <summary>
    ///     Mirrors <see cref="WorldspaceRecord.WaterFromParentWorldspace" /> for
    ///     the active worldspace: a WNAM-inherited default only waters cells flagging Has-Water.
    /// </summary>
    internal bool DefaultWaterRequiresCellHasWater { get; set; }

    public string ResourceName => nameof(WorldRenderCache);

    public ResourceCategory Category => ResourceCategory.CpuCache;

    /// <summary>
    ///     Tracking-only conformance (session-scoped; dropped wholesale with its
    ///     <see cref="WorldViewData" />, never trimmed — shedding derived grids mid-render would
    ///     just thrash rebuilds). Entries = decoded products across the six per-cell maps;
    ///     <see cref="Core.Diagnostics.ResourceStats.EstimatedBytes" /> sums their managed footprint.
    ///     The terrain texture sets dominate (~68 KB each at a 33-grid, ~1 MB at Fallout 76's
    ///     129-grid) and grow on demand as cells are visited, so this number is the single largest
    ///     managed consumer once a big worldspace is open.
    ///     <para>
    ///         O(1): running totals maintained at the insertion sites. The previous implementation
    ///         walked all six per-cell dictionaries per call — on a 40k-cell worldspace that is
    ///         O(cells × buckets) work, and the diagnostics tab calls GetStats every second, which
    ///         is exactly what the "cheap and lock-free" contract on
    ///         <see cref="Core.Diagnostics.ITrackableResource.GetStats" /> forbids.
    ///     </para>
    /// </summary>
    public ResourceStats GetStats()
    {
        return new ResourceStats
        {
            EntryCount = Volatile.Read(ref _trackedEntries),
            EstimatedBytes = Volatile.Read(ref _trackedBytes)
        };
    }

    /// <summary>
    ///     Counts one installed product. Every insertion site gates the call on
    ///     <c>ConcurrentDictionary.TryAdd</c>, which returns true for exactly one thread per key —
    ///     under a build race two threads construct, one installs, and only the installer counts.
    ///     Counting the loser would overstate the total by a whole product with nothing ever
    ///     subtracting it (these maps are append-only for the session, except the Fallout 4 cells
    ///     with XCRI that <see cref="SetCombinedArt" /> removes through <see cref="TrackRemoved" />, and a
    ///     list or index made without a cell's grass, which the one with its grass replaces the same way).
    /// </summary>
    private void TrackInstalled(long bytes)
    {
        Interlocked.Add(ref _trackedBytes, bytes);
        Interlocked.Increment(ref _trackedEntries);
    }

    /// <summary>
    ///     Counterpart to <see cref="TrackInstalled" /> for <see cref="SetCombinedArt" />'s removals: subtracts
    ///     exactly what one install added and ALWAYS decrements the entry count, because a zero-byte product (an
    ///     empty placed-light list) is one entry too (unlike <see cref="TrackReleased" />, which skips it).
    /// </summary>
    private void TrackRemoved(long bytes)
    {
        Interlocked.Add(ref _trackedBytes, -bytes);
        Interlocked.Decrement(ref _trackedEntries);
    }

    /// <summary>
    ///     Counterpart to <see cref="TrackInstalled" /> for the two DERIVED caches, which are the
    ///     only ones that evict. Without it the registry would keep reporting bytes that had already
    ///     been dropped, and a budget steered from that number would be steering from fiction.
    /// </summary>
    private void TrackReleased(long bytes)
    {
        if (bytes <= 0)
        {
            return;
        }

        Interlocked.Add(ref _trackedBytes, -bytes);
        Interlocked.Decrement(ref _trackedEntries);
    }

    internal DecodedTerrainCell GetTerrain(CellRecord cell)
    {
        if (_terrain.TryGetValue(cell, out var existing))
        {
            return existing;
        }

        // Same race semantics as GetOrAdd(factory): a concurrent caller may also decode, and one
        // result installs. The split form exists so the accounting can observe WHICH one did.
        var decoded = DecodedTerrainCell.Decode(cell);
        if (_terrain.TryAdd(cell, decoded))
        {
            TrackInstalled(decoded.EstimatedBytes);
            return decoded;
        }

        return _terrain[cell];
    }

    internal TextureWinnerGrid? GetTextureWinners(CellRecord cell)
    {
        if (_textureWinners.TryGet(cell, out var existing))
        {
            return existing;
        }

        var layers = cell.LandVisualData?.TextureLayers;
        TextureWinnerGrid? winners;
        if (layers is { Count: > 0 })
        {
            winners = TextureWinnerGrid.Build(layers);
        }
        else if (cell.LandVisualData?.VtexTextureFormIds is { Length: > 0 } vtex)
        {
            // Morrowind: build the region grid from the flat 16×16 VTEX grid (no BTXT/ATXT quadrants).
            winners = TextureWinnerGrid.BuildFromVtex(vtex);
        }
        else
        {
            winners = null;
        }

        var winnerBytes = winners?.EstimatedBytes ?? 0L;
        if (_textureWinners.TryAdd(cell, winners, winnerBytes, out var evictedBytes))
        {
            TrackInstalled(winnerBytes);
            TrackReleased(evictedBytes);
            return winners;
        }

        return _textureWinners.TryGet(cell, out var raced) ? raced : winners;
    }

    /// <summary>
    ///     Returns the cached <see cref="CellTerrainTextureSet" /> for this
    ///     cell, building it on first miss via <paramref name="builder" /> (which must call
    ///     <c>TerrainRenderer12.BuildCellTextureSet</c> or equivalent — the cache itself
    ///     doesn't know how to walk neighbor LAND records). Subsequent calls return the
    ///     cached set. Both the cell's own LAND data and the cardinal neighbors'
    ///     LAND data are worldspace-static, so a single bake per cell is sufficient.
    /// </summary>
    internal CellTerrainTextureSet? GetOrBuildTerrainTextureSet(
        CellRecord cell,
        Func<CellTerrainTextureSet?> builder)
    {
        if (_terrainTextureSets.TryGet(cell, out var existing))
        {
            return existing;
        }

        var built = builder();
        var builtBytes = built?.StorageBytes ?? 0L;
        if (_terrainTextureSets.TryAdd(cell, built, builtBytes, out var evictedBytes))
        {
            TrackInstalled(builtBytes);
            TrackReleased(evictedBytes);
            return built;
        }

        return _terrainTextureSets.TryGet(cell, out var raced) ? raced : built;
    }

    /// <summary>
    ///     Returns this cell's static-mesh placements with world transforms and
    ///     bounding spheres pre-computed. Actors require a selected appearance catalog;
    ///     ordinary refs require a resolved ModelPath. Result is cached per cell across frames;
    ///     <c>ReferenceRenderer12</c> iterates this directly in its per-frame loop.
    /// </summary>
    internal RenderableReference[] GetPlacementList(CellRecord cell)
    {
        if (_placements.TryGetValue(cell, out var existing))
        {
            return existing;
        }

        // A Fallout 4 cell with XCRI bakes against the art source, so it installs under the art source's generation.
        if (IsCombinedArtCell(cell))
        {
            return GetCombinedArtPlacementList(cell);
        }

        // A cell baked without its grass is baked again in full, around the grass made here. Its list is then the
        // one a first bake with the grass gives, entry for entry: two placements of one model in one bucket land in
        // the order the sort leaves them, and that depends on every entry of the list (ReferencePlacementOrder). A
        // cell that turns out to have no grass keeps the array it has, which holds what its full bake would.
        RenderableReference[] built;
        if (_placementsWithoutGrass.TryGetValue(cell, out var withoutGrass))
        {
            var grass = BuildGrassPlacements(cell);
            built = grass.Count == 0 ? withoutGrass : BuildPlacementList(cell, true, out _, grass);
        }
        else
        {
            built = BuildPlacementList(cell, true, out _);
        }

        if (!_placements.TryAdd(cell, built))
        {
            return _placements[cell];
        }

        TrackInstalled(PlacementBytes(built));
        ReleaseListWithoutGrass(cell);
        return built;
    }

    /// <summary>
    ///     <see cref="GetPlacementList" /> for a caller that reads no grass, or none of this cell's: every other
    ///     placement in the same order, and the cell's grass only when some caller has needed it before. Grass is by
    ///     far the largest part of an exterior cell's list and of the time its bake takes (in Skyrim Special Edition
    ///     583,000 of the placements of a 16-cell view, and 97% of the bake), and it is drawn only within the grass
    ///     distance, so the cells beyond it are baked without it. What such a cell returns here holds every entry of
    ///     its full list but the grass. Two placements of one model in one bucket may stand the other way round than
    ///     in the full list (<see cref="ReferencePlacementOrder" />).
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The cell's list, with or without its grass. It is never written after it is built.</returns>
    internal RenderableReference[] GetPlacementListGrassOptional(CellRecord cell)
    {
        if (_placements.TryGetValue(cell, out var full))
        {
            return full;
        }

        if (!CanDeferGrass(cell))
        {
            return GetPlacementList(cell);
        }

        if (_placementsWithoutGrass.TryGetValue(cell, out var existing))
        {
            return existing;
        }

        var built = BuildPlacementList(cell, false, out _);
        if (_placementsWithoutGrass.TryAdd(cell, built))
        {
            TrackInstalled(PlacementBytes(built));
            // The full list may have been installed since the first look, after its installer looked for a list to
            // release. Then this one is released here.
            if (_placements.TryGetValue(cell, out full))
            {
                ReleaseListWithoutGrass(cell);
                return full;
            }

            return built;
        }

        if (_placements.TryGetValue(cell, out full))
        {
            return full;
        }

        return _placementsWithoutGrass.TryGetValue(cell, out existing) ? existing : GetPlacementList(cell);
    }

    /// <summary>
    ///     Whether a query from this viewer needs the cell's grass baked: false only when no grass origin of the cell
    ///     can lie within the grass reach (<see cref="GrassCellReach" />).
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="centerX">The viewer's X.</param>
    /// <param name="centerY">The viewer's Y.</param>
    /// <param name="grassReachSquared">The squared horizontal distance beyond which the caller rejects every grass
    /// placement; positive infinity for a caller that reads all grass.</param>
    /// <returns>Whether the cell's list must hold its grass.</returns>
    internal bool WantsGrass(CellRecord cell, float centerX, float centerY, float grassReachSquared)
    {
        if (float.IsPositiveInfinity(grassReachSquared) || cell.GridX is not int gridX || cell.GridY is not int gridY)
        {
            return true;
        }

        var cellSize = cell.CellWorldSize > 0f ? cell.CellWorldSize : WorldGridConstants.CellSize;
        return GrassCellReach.MayReach(
            gridX, gridY, cellSize, GrassOutsideCellMargin(), centerX, centerY, grassReachSquared);
    }

    /// <summary>
    ///     Whether the cell's bake has a grass scatter that can be left out: an exterior cell of a game whose grass
    ///     ends at a distance, with the land texture and grass records present. A game that draws its grass at any
    ///     distance (Fallout 4) bakes every cell in full, as does a Fallout 4 cell with XCRI, whose list installs
    ///     under the art source's generation.
    /// </summary>
    private bool CanDeferGrass(CellRecord cell)
    {
        return cell.GridX is not null && cell.GridY is not null && !IsCombinedArtCell(cell) &&
               LandTextureIndex is { Count: > 0 } && GrassIndex is { Count: > 0 } &&
               GrassScatterProfile.ForGame(Game) is { Supported: true, DistanceEnvelope.Enabled: true };
    }

    private float GrassOutsideCellMargin()
    {
        var grasses = GrassIndex;
        var game = Game;
        var margin = Volatile.Read(ref _grassMargin);
        if (margin is null || margin.Game != game || !ReferenceEquals(margin.Grasses, grasses))
        {
            margin = new GrassMargin(game, grasses, GrassCellReach.OutsideCellMargin(game, grasses));
            Volatile.Write(ref _grassMargin, margin);
        }

        return margin.Value;
    }

    private void ReleaseListWithoutGrass(CellRecord cell)
    {
        if (_placementsWithoutGrass.TryRemove(cell, out var replaced))
        {
            TrackRemoved(PlacementBytes(replaced));
        }
    }

    private static long PlacementBytes(RenderableReference[] placements)
    {
        return (long)placements.Length * Unsafe.SizeOf<RenderableReference>();
    }

    /// <summary>
    ///     Publishes the precombined art source the Fallout 4 bake gates its hide on (design FO4-PRECOMBINE R6b, R4-4).
    ///     A call with the instance already set does nothing. Otherwise, under one lock, it stores the instance,
    ///     resets <see cref="CombinedArtCounters" /> (counters and logged-once flags), removes the placement list,
    ///     emitters, hidden centers and spatial index of every cell with XCRI, then publishes the new generation. Removals
    ///     subtract exactly what installs added; those cells bake again under the new source on their next use. Cells
    ///     without XCRI keep their lists: nothing in them depends on the art source. Every caller is on the UI thread
    ///     today (the reference pipeline's init and dispose); the generation check guards a later caller that races a
    ///     bake.
    /// </summary>
    /// <param name="art">The new art source, or null (no reference pipeline).</param>
    internal void SetCombinedArt(ICombinedArtSource? art)
    {
        lock (_combinedArtLock)
        {
            if (ReferenceEquals(_combinedArt, art))
            {
                return;
            }

            Volatile.Write(ref _combinedArt, art);
            CombinedArtCounters.Reset();

            foreach (var cell in _placements.Keys)
            {
                if (!IsCombinedArtCell(cell) || !_placements.TryRemove(cell, out var list))
                {
                    continue;
                }

                var listBytes = (long)list.Length * Unsafe.SizeOf<RenderableReference>();
                if (_combinedHiddenCenters.TryRemove(cell, out var centers))
                {
                    listBytes += (long)centers.Length * Unsafe.SizeOf<Vector3>();
                }

                TrackRemoved(listBytes);
            }

            // Emitters may have been requested without ever baking mesh placements.
            foreach (var cell in _placedLights.Keys)
            {
                if (IsCombinedArtCell(cell) && _placedLights.TryRemove(cell, out var lights))
                {
                    TrackRemoved((long)lights.Count * Unsafe.SizeOf<PlacedLight>());
                }
            }

            foreach (var cell in _placementSpatialIndexes.Keys)
            {
                if (IsCombinedArtCell(cell) && _placementSpatialIndexes.TryRemove(cell, out var index))
                {
                    TrackRemoved(index.EstimatedBytes);
                }
            }

            // A reader cannot observe the new generation while an old placement list remains installed.
            Interlocked.Increment(ref _combinedArtGeneration);
        }
    }

    /// <summary>
    ///     The framing centers of a cell for the initial interior camera (design FO4-PRECOMBINE C-06, R4R-02): the bounds
    ///     center of every entry of <see cref="GetPlacementList" /> that is not precombined art, then the centers of the
    ///     references the bake hid under the art. The result is the set of centers the cell's per-reference bake has,
    ///     whatever <see cref="UseCombinedObjects" /> and the art source say. It probes no key, changes no counter and
    ///     logs nothing; a cell already baked costs one dictionary read (two with XCRI).
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <param name="destination">Receives the centers; not cleared.</param>
    internal void CollectFramingCenters(CellRecord cell, List<Vector3> destination)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(destination);
        var placements = GetPlacementList(cell);
        foreach (var placement in placements)
        {
            if (!placement.IsCombinedArt)
            {
                destination.Add(placement.BoundsCenter);
            }
        }

        if (!IsCombinedArtCell(cell))
        {
            return;
        }

        lock (_combinedArtLock)
        {
            // The centers belong to the list just read only while that list is still the installed one.
            if (_placements.TryGetValue(cell, out var installed) && ReferenceEquals(installed, placements) &&
                _combinedHiddenCenters.TryGetValue(cell, out var hidden))
            {
                destination.AddRange(hidden);
            }
        }
    }

    private bool IsCombinedArtCell(CellRecord cell)
    {
        return Game == BethesdaGame.Fallout4 && cell.CombinedMeshKeys is not null;
    }

    /// <summary>
    ///     <see cref="GetPlacementList" /> for a Fallout 4 cell with XCRI: the bake reads the generation before it
    ///     starts, and installs its list (with its hidden centers) under the art lock only when the generation is
    ///     unchanged; otherwise it discards the list and bakes again, so a bake that raced a change of the art source
    ///     can never leave a stale list behind.
    /// </summary>
    private RenderableReference[] GetCombinedArtPlacementList(CellRecord cell)
    {
        while (true)
        {
            var generation = Interlocked.Read(ref _combinedArtGeneration);
            var built = BuildPlacementList(cell, true, out var hiddenCenters);
            lock (_combinedArtLock)
            {
                if (_placements.TryGetValue(cell, out var raced))
                {
                    return raced;
                }

                if (generation != Interlocked.Read(ref _combinedArtGeneration))
                {
                    continue;
                }

                _placements[cell] = built;
                var listBytes = (long)built.Length * Unsafe.SizeOf<RenderableReference>();
                if (hiddenCenters is not null)
                {
                    _combinedHiddenCenters[cell] = hiddenCenters;
                    listBytes += (long)hiddenCenters.Length * Unsafe.SizeOf<Vector3>();
                }

                TrackInstalled(listBytes);
                return built;
            }
        }
    }

    /// <summary>
    ///     Builds a Fallout 4 XCRI cell's index outside the art lock, then publishes it only while both its generation
    ///     and exact source placement array remain current. An invalidated array cannot become a current index.
    /// </summary>
    private ReferencePlacementSpatialIndex GetCombinedArtSpatialIndex(CellRecord cell)
    {
        while (true)
        {
            var generation = Interlocked.Read(ref _combinedArtGeneration);
            var placements = GetPlacementList(cell);
            var mine = ReferencePlacementSpatialIndex.Build(placements);
            if (TryPublishCombinedArtSpatialIndex(cell, generation, placements, mine) is { } published)
            {
                return published;
            }
        }
    }

    /// <summary>Publishes a completed index only if its borrowed placement array is still the installed generation.</summary>
    /// <param name="cell">The Fallout 4 cell with XCRI whose index was built.</param>
    /// <param name="generation">The generation observed before obtaining its placement list.</param>
    /// <param name="placements">The exact immutable placement array used to build the index.</param>
    /// <param name="built">The completed index over that array; no source ownership is transferred.</param>
    /// <returns>The installed current index, or null when the caller must discard its build and retry.</returns>
    internal ReferencePlacementSpatialIndex? TryPublishCombinedArtSpatialIndex(CellRecord cell, long generation,
        RenderableReference[] placements, ReferencePlacementSpatialIndex built)
    {
        lock (_combinedArtLock)
        {
            if (_placementSpatialIndexes.TryGetValue(cell, out var raced))
            {
                return raced;
            }

            if (generation != Interlocked.Read(ref _combinedArtGeneration) ||
                !_placements.TryGetValue(cell, out var installed) || !ReferenceEquals(installed, placements))
            {
                return null;
            }

            _placementSpatialIndexes[cell] = built;
            TrackInstalled(built.EstimatedBytes);
            MergeMeshBoundsTerms(built);
            return built;
        }
    }

    /// <summary>The cell's decals, found when they are first asked for.</summary>
    /// <param name="cell">A cell of this world.</param>
    /// <returns>The decals, including those that start disabled.</returns>
    internal PlacedDecal[] GetPlacedDecals(CellRecord cell)
    {
        return _placedDecals.GetOrAdd(cell, static (found, cache) => PlacedDecalReader.Read(
            found, cache.TextureSetIndex, cache.CategoryIndex, cache.PackIns, cache.XespDisabledRefs,
            cache.ProjectedDecals), this);
    }

    /// <summary>
    ///     Returns the cell's placed LIGH emitters without baking geometry, materials, actors or terrain.
    ///     Cold lookup visits each reference once, plus its light and enable-state lookup costs,
    ///     and retains O(emitters) space; a cache hit is O(1).
    ///     Fallout 4 XCRI cells publish under the existing art generation, so an invalidated build
    ///     retries rather than reinstalling a stale list. Only the winning insertion is counted.
    /// </summary>
    /// <param name="cell">The immutable cell snapshot belonging to this loaded world.</param>
    /// <returns>The cached emitter list, including meshless and initially disabled lights.</returns>
    internal IReadOnlyList<PlacedLight> GetPlacedLights(CellRecord cell)
    {
        if (_placedLights.TryGetValue(cell, out var existing))
        {
            return existing;
        }

        var combinedArtCell = IsCombinedArtCell(cell);
        while (true)
        {
            var generation = Interlocked.Read(ref _combinedArtGeneration);
            var built = BuildPlacedLights(cell);
            if (!combinedArtCell)
            {
                if (_placedLights.TryAdd(cell, built))
                {
                    TrackInstalled((long)built.Length * Unsafe.SizeOf<PlacedLight>());
                    return built;
                }

                return _placedLights[cell];
            }

            lock (_combinedArtLock)
            {
                if (_placedLights.TryGetValue(cell, out var raced))
                {
                    return raced;
                }

                if (generation != Interlocked.Read(ref _combinedArtGeneration))
                {
                    continue;
                }

                _placedLights[cell] = built;
                TrackInstalled((long)built.Length * Unsafe.SizeOf<PlacedLight>());
                return built;
            }
        }
    }

    /// <summary>
    ///     Builds only emitter metadata in one source-order pass plus light and enable-state lookups,
    ///     retaining O(emitters) space. It does not mutate the borrowed source records or indexes.
    /// </summary>
    /// <param name="cell">The immutable cell snapshot; its placements and source indexes are borrowed.</param>
    /// <returns>A newly owned emitter array, or the shared empty array when no valid lights exist.</returns>
    private PlacedLight[] BuildPlacedLights(CellRecord cell)
    {
        var lightIndex = LightIndex;
        List<PlacedLight>? lights = null;
        if (lightIndex is not null)
        {
            foreach (var (placement, group) in PackInCatalog.Pieces(cell, PackIns, XespDisabledRefs))
            {
                if (lightIndex.TryGetValue(placement.BaseFormId, out var light) &&
                    PlacedLight.TryBuild(placement, light,
                        XespDisabledRefs?.Contains(placement.FormId) == true, Game) is { } emitter)
                {
                    (lights ??= []).Add(emitter.In(group));
                }
            }
        }

        return lights is { Count: > 0 } ? lights.ToArray() : Array.Empty<PlacedLight>();
    }

    /// <summary>
    ///     Tests whether this cell's placement spatial index exists already, without building it. Every index,
    ///     combined-art cells included, is installed in the same table, so a false here means the next
    ///     <see cref="QueryPlacementCandidates" /> for the cell bakes one.
    /// </summary>
    /// <param name="cell">Cell to test.</param>
    /// <returns>Whether the cell's index exists.</returns>
    internal bool HasPlacementIndex(CellRecord cell) => _placementSpatialIndexes.ContainsKey(cell);

    /// <summary>Whether the cell's index exists and, where its grass is wanted, describes the list with its grass.</summary>
    private bool HasPlacementIndex(CellRecord cell, bool wantGrass)
    {
        return _placementSpatialIndexes.TryGetValue(cell, out var index) &&
               (!wantGrass || !CanDeferGrass(cell) ||
                (_placements.TryGetValue(cell, out var full) && ReferenceEquals(index.Placements, full)));
    }

    /// <summary>
    ///     Returns this cell's static-mesh references whose cached aggregate bucket bounds may
    ///     intersect the current reference visibility volume. The renderer still runs exact
    ///     per-reference sphere/frustum tests afterward; this only avoids visiting whole
    ///     sub-cell buckets that are definitely outside.
    ///     <para>
    ///         <paramref name="ringRadius" /> keeps buckets inside the sun-shadow caster ring even when
    ///         the frustum rejects them — see the <c>Query</c> overload it forwards to.
    ///     </para>
    ///     <para>
    ///         <paramref name="grassReachSquared" /> is the squared horizontal distance from the center beyond which
    ///         the caller rejects every grass placement. A cell with no grass within it may answer without its grass
    ///         (<see cref="WantsGrass" />); nothing else is left out. Positive infinity always gives the grass.
    ///     </para>
    /// </summary>
    internal int QueryPlacementCandidates(
        CellRecord cell,
        float centerX,
        float centerY,
        float radius,
        Frustum? frustum,
        float frustumMargin,
        List<RenderableReference> destination,
        float ringRadius = 0f,
        Dictionary<uint, float>? resolvedLocalRadius = null,
        float maxResolvedLocalRadius = 0f,
        ReferencePlacementQueryCounters? counters = null,
        float grassReachSquared = float.PositiveInfinity)
    {
        var index = GetPlacementIndex(cell, WantsGrass(cell, centerX, centerY, grassReachSquared));
        index.Query(centerX, centerY, radius, frustum, frustumMargin, destination, ringRadius, resolvedLocalRadius,
            maxResolvedLocalRadius, counters);
        return index.Count;
    }

    /// <summary>
    ///     The buckets <see cref="QueryPlacementCandidates" /> would copy out, as ranges over the cell's own placements
    ///     in the same order, for a caller that tests the placements where they are stored. The drawn cull looks at
    ///     about 600,000 candidates of some 150 bytes each in Skyrim Special Edition and keeps about 22,000: copying
    ///     every candidate into a list and again out of it moved far more memory than the tests read.
    /// </summary>
    /// <param name="cell">Cell to query.</param>
    /// <param name="centerX">Camera X.</param>
    /// <param name="centerY">Camera Y.</param>
    /// <param name="radius">Reach of the square footprint's broadphase.</param>
    /// <param name="frustum">Broadphase frustum, or null for none.</param>
    /// <param name="frustumMargin">Margin the bucket bounds grow by for the frustum test.</param>
    /// <param name="destination">Receives the ranges; not cleared here.</param>
    /// <param name="candidateCount">The number of placements in the ranges added.</param>
    /// <param name="ringRadius">The sun-shadow caster ring's half-extent, 0 for none.</param>
    /// <param name="resolvedLocalRadius">Known resolved local radii by mesh id, or null.</param>
    /// <param name="maxResolvedLocalRadius">The largest value that dictionary holds (or more).</param>
    /// <param name="counters">Optional counts of the resolved-bounds stage.</param>
    /// <param name="grassReachSquared">The squared horizontal distance beyond which the caller rejects every grass
    /// placement (<c>GrassDistanceCullPolicy.ReachSquared</c>); positive infinity leaves no grass out. A cell with
    /// no grass within it answers from its list without grass (<see cref="WantsGrass" />).</param>
    /// <returns>The cell's placement array; each range added points into it. It is never written after it is built,
    /// so a caller may keep it and must not change it.</returns>
    internal RenderableReference[] QueryPlacementRanges(
        CellRecord cell,
        float centerX,
        float centerY,
        float radius,
        Frustum? frustum,
        float frustumMargin,
        List<ReferencePlacementRange> destination,
        out int candidateCount,
        float ringRadius = 0f,
        Dictionary<uint, float>? resolvedLocalRadius = null,
        float maxResolvedLocalRadius = 0f,
        ReferencePlacementQueryCounters? counters = null,
        float grassReachSquared = float.PositiveInfinity)
    {
        var index = GetPlacementIndex(cell, WantsGrass(cell, centerX, centerY, grassReachSquared));
        candidateCount = index.QueryRanges(centerX, centerY, radius, frustum, frustumMargin, destination, ringRadius,
            resolvedLocalRadius, maxResolvedLocalRadius, counters, grassReachSquared);
        return index.Placements;
    }

    /// <summary>
    ///     Builds the placement list and spatial index of every cell here that has none, handing the cells out one at a
    ///     time. Building a dense cell takes many times longer than testing it: at a camera jump in Fallout 4's Boston 49
    ///     unvisited cells took 446 ms of one frame when the cull's two partitions built them as they reached them.
    ///     A cell's result does not depend on which thread builds it or in which order. The calling thread takes part,
    ///     and its join does not pump messages.
    ///     <para>
    ///         The three grass arguments are those of the queries that follow. A cell whose grass they want, and whose
    ///         index was made without it, counts as missing: its grass is baked and its index replaced here.
    ///     </para>
    /// </summary>
    /// <param name="cells">The cells about to be queried.</param>
    /// <param name="maxWorkers">The most threads to use, the caller's included.</param>
    /// <param name="centerX">The viewer's X in the queries that follow.</param>
    /// <param name="centerY">The viewer's Y in the queries that follow.</param>
    /// <param name="grassReachSquared">Their squared grass reach; positive infinity wants every cell's grass.</param>
    /// <returns>How many cells had no index, or none with the grass that is wanted.</returns>
    internal int BuildMissingPlacementIndexes(IReadOnlyList<CellRecord> cells, int maxWorkers, float centerX = 0f,
        float centerY = 0f, float grassReachSquared = float.PositiveInfinity)
    {
        List<(CellRecord Cell, bool WantGrass)>? missing = null;
        for (var i = 0; i < cells.Count; i++)
        {
            var wantGrass = WantsGrass(cells[i], centerX, centerY, grassReachSquared);
            if (!HasPlacementIndex(cells[i], wantGrass))
            {
                (missing ??= []).Add((cells[i], wantGrass));
            }
        }

        if (missing is null)
        {
            return 0;
        }

        var next = -1;
        NonPumpingParallel.For(0, Math.Clamp(maxWorkers, 1, missing.Count), _ =>
        {
            for (var i = Interlocked.Increment(ref next); i < missing.Count; i = Interlocked.Increment(ref next))
            {
                GetPlacementIndex(missing[i].Cell, missing[i].WantGrass);
            }
        });
        return missing.Count;
    }

    /// <summary>
    ///     The cell's index, built when it has none. With <paramref name="wantGrass" /> the index describes the cell's
    ///     full list; without it the index may describe the list without grass. An index always carries the exact
    ///     array its ranges point into (<see cref="ReferencePlacementSpatialIndex.Placements" />), so a reader has
    ///     list and index as one pair whichever of the two it gets.
    /// </summary>
    private ReferencePlacementSpatialIndex GetPlacementIndex(CellRecord cell, bool wantGrass)
    {
        while (true)
        {
            if (_placementSpatialIndexes.TryGetValue(cell, out var index))
            {
                if (!wantGrass || !CanDeferGrass(cell))
                {
                    return index;
                }

                // GetPlacementList bakes a cell in full that was baked without its grass. A cell that has no
                // grass keeps its array, and this index with it.
                var full = GetPlacementList(cell);
                if (ReferenceEquals(index.Placements, full))
                {
                    return index;
                }

                var withGrass = ReferencePlacementSpatialIndex.Build(full);
                if (_placementSpatialIndexes.TryUpdate(cell, withGrass, index))
                {
                    TrackRemoved(index.EstimatedBytes);
                    TrackInstalled(withGrass.EstimatedBytes);
                    MergeMeshBoundsTerms(withGrass);
                    return withGrass;
                }

                // Another thread replaced the index first: read it again.
                continue;
            }

            if (IsCombinedArtCell(cell))
            {
                // A Fallout 4 cell with XCRI: installed under the art source's generation, as its list is.
                return GetCombinedArtSpatialIndex(cell);
            }

            var mine = ReferencePlacementSpatialIndex.Build(
                wantGrass ? GetPlacementList(cell) : GetPlacementListGrassOptional(cell));
            if (_placementSpatialIndexes.TryAdd(cell, mine))
            {
                TrackInstalled(mine.EstimatedBytes);
                MergeMeshBoundsTerms(mine);
                return mine;
            }
        }
    }

    /// <summary>
    ///     The largest enlargement a resolved local radius can give a placement of this mesh over its stored sphere,
    ///     over every installed index of this world (FO76-REFS-MOTION C.4): L x scale + max(0, offset). A mesh with
    ///     no installed placement gives 0 (nothing tested it).
    /// </summary>
    /// <param name="meshId">The resolved mesh.</param>
    /// <param name="localRadius">Its resolved local radius.</param>
    /// <returns>The enlargement bound, never negative.</returns>
    internal float ResolvedBoundsEnlargement(uint meshId, float localRadius) =>
        _meshBoundsTerms.TryGetValue(meshId, out var terms)
            ? MathF.Max(0f, (localRadius * terms.MaxScale) + MathF.Max(0f, terms.MaxOffsetMinusRadius))
            : 0f;

    /// <summary>Folds an installed index's mesh groups into the world aggregate, componentwise max.</summary>
    /// <param name="index">The index just installed.</param>
    private void MergeMeshBoundsTerms(ReferencePlacementSpatialIndex index)
    {
        foreach (var group in index.MeshGroups)
        {
            _meshBoundsTerms.AddOrUpdate(
                group.MeshId,
                static (_, added) => added,
                static (_, existing, added) => new ReferencePlacementMeshGroup(
                    existing.MeshId,
                    MathF.Max(existing.MaxScale, added.MaxScale),
                    MathF.Max(existing.MaxOffsetMinusRadius, added.MaxOffsetMinusRadius)),
                group);
        }
    }

    private RenderableReference[] BuildPlacementList(
        CellRecord cell,
        bool includeGrass,
        out Vector3[]? hiddenCenters,
        IReadOnlyList<RenderableReference>? bakedGrass = null)
    {
        hiddenCenters = null;
        var categoryIndex = CategoryIndex;
        var alternateTextureIndex = AlternateTextureIndex;
        var materialSwapIndex = MaterialSwapIndex;
        var baseMaterialSwapIndex = BaseMaterialSwapIndex;
        var baseColorRemapIndex = BaseColorRemapIndex;
        var bendableSplineIndex = BendableSplineIndex;
        var textureSetIndex = TextureSetIndex;
        // Interns the merged base-MODS + MSWP + MODC set per (base, swap) pair for this cell's bake,
        // so the hundreds of placements sharing one colorway don't each rebuild an identical set
        // (and the mesh cache sees one shared VariantKey instance per combination). The MODC remap
        // is a function of the base FormID, so the (base, swap) key stays unique per combination.
        Dictionary<(uint BaseFormId, uint SwapFormId), AlternateTextureSet?>? mergedSwapSets = null;
        var built = new List<RenderableReference>(cell.PlacedObjects.Count + cell.PlacedHazards.Count);
        _ = GetPlacedLights(cell);
        // Fallout 4 precombined art (design FO4-PRECOMBINE R6, R6b, R8): null for every other game, for a cell
        // without XCRI, with the setting off, and where BMT's guards keep the per-reference bake (no art source, no
        // .csg, or art in an unmounted source).
        // The art source is read ONCE here, at the start of the bake.
        var combined = Game == BethesdaGame.Fallout4 && UseCombinedObjects
            ? Fallout4CombinedObjectPolicy.BeginCell(cell, CombinedObjectItemBases, CombinedArt, CombinedArtCounters)
            : null;
        List<Vector3>? combinedHiddenCenters = null;
        foreach (var (p, group) in PackInCatalog.Pieces(cell, PackIns, XespDisabledRefs))
        {
            var xespDisabled = XespDisabledRefs?.Contains(p.FormId) == true;
            var category = categoryIndex is not null && categoryIndex.TryGetValue(p.BaseFormId, out var c)
                ? c
                : PlacedObjectCategory.Unknown;
            var alternateTextures = alternateTextureIndex is not null &&
                                    alternateTextureIndex.TryGetValue(p.BaseFormId, out var alt)
                ? alt
                : null;

            if (p.RecordType is "ACHR" or "ACRE")
            {
                if (ActorCatalog?.Resolve(p) is { } actor)
                {
                    if (RenderableReference.TryBuildActor(p, actor, category, xespDisabled, Game) is
                        { } actorReference)
                        built.Add(actorReference.In(group));
                    continue;
                }

                // A Morrowind creature is its one model and takes the ordinary path below.
                if (!RenderableReference.DrawsOwnModel(p, Game)) continue;
            }

            // A reference the engine draws through its cell's precombined art (R6), whether or not its art exists
            // (R6b): it leaves the list. Its bounds feed its key's renderable (R8) and its center the interior framing.
            if (combined is not null && combined.Hides(p))
            {
                if (RenderableReference.TryBuild(p, category, null, xespDisabled, Game) is { } hiddenBounds)
                {
                    combined.AddHiddenBounds(p.FormId, hiddenBounds.BoundsCenter, hiddenBounds.BoundsRadius);
                    (combinedHiddenCenters ??= []).Add(hiddenBounds.BoundsCenter);
                }

                continue;
            }

            // FO4-family BNDS records have no MODL. XBSD supplies the per-placement endpoints,
            // thickness, and slack; resolve the BNDS/TNAM records and emit the recovered retail
            // tube before the ordinary model-path factory gets its chance to reject the null path.
            if (p.BendableSpline is not null &&
                bendableSplineIndex is not null &&
                bendableSplineIndex.TryGetValue(p.BaseFormId, out var splineDefinition))
            {
                TextureSetRecord? splineTextureSet = null;
                if (splineDefinition.TextureSetFormId is { } textureSetFormId &&
                    textureSetIndex is not null)
                {
                    textureSetIndex.TryGetValue(textureSetFormId, out splineTextureSet);
                }

                var splineRenderable = RenderableReference.TryBuildBendableSpline(
                    p, splineDefinition, splineTextureSet, category, xespDisabled);
                if (splineRenderable.HasValue)
                {
                    built.Add(splineRenderable.Value.In(group));
                }

                // XBSD identifies this as generated geometry. Falling through cannot recover a
                // missing/invalid spline because BNDS intentionally has no archive model.
                continue;
            }

            // FO4/FO76 material swap: the placement's own REFR XMSP wins; a base record's default
            // swap (FO4-family MODS = bare MSWP FormID) covers every placement without one. The
            // winning swap table folds into the base's alternate-texture set so the decode applies
            // the replacement .bgsm materials and the mesh cache keys this placement as its own
            // variant. The base's MODC color remap (gradient-palette row override — shipping-crate
            // colorways) rides the same set, and alone is enough to create one.
            var effectiveSwapFormId = p.MaterialSwapFormId;
            if (effectiveSwapFormId is null && baseMaterialSwapIndex is not null &&
                baseMaterialSwapIndex.TryGetValue(p.BaseFormId, out var baseSwapFormId))
            {
                effectiveSwapFormId = baseSwapFormId;
            }

            MaterialSwapTable? swaps = null;
            if (materialSwapIndex is not null && effectiveSwapFormId is { } swapFormId)
            {
                materialSwapIndex.TryGetValue(swapFormId, out swaps);
            }

            float? colorRemap = baseColorRemapIndex is not null &&
                                baseColorRemapIndex.TryGetValue(p.BaseFormId, out var remap)
                ? remap
                : null;

            if (swaps is not null || colorRemap is not null)
            {
                mergedSwapSets ??= [];
                var key = (p.BaseFormId, effectiveSwapFormId ?? 0u);
                if (!mergedSwapSets.TryGetValue(key, out var merged))
                {
                    merged = alternateTextures is null
                        ? AlternateTextureSet.Create([], swaps, colorRemap)
                        : AlternateTextureSet.Create(
                            alternateTextures.Overrides,
                            swaps ?? alternateTextures.MaterialSwaps,
                            colorRemap ?? alternateTextures.GradientMapVOverride);
                    mergedSwapSets[key] = merged;
                }

                alternateTextures = merged ?? alternateTextures;
            }

            var renderable = RenderableReference.TryBuild(
                p, category, alternateTextures, xespDisabled, Game);
            if (renderable.HasValue)
            {
                built.Add(renderable.Value.In(group));
            }
        }

        // One renderable per drawn mesh key, at its mesh origin (R8); the sort below places them.
        if (combined is not null)
        {
            combined.AppendRenderables(GameProfiles.CellWorldSizeOrDefault(Game), built);
            hiddenCenters = combinedHiddenCenters?.ToArray();
        }

        // LAND/GRAS is not represented by REFR records. Scatter it into the same instanced-reference
        // funnel so every shared grass NIF still resolves once and draws as one model batch. A caller
        // that has made the scatter already hands it in.
        if (includeGrass && (bakedGrass ?? BuildGrassPlacements(cell)) is { Count: > 0 } grassPlacements)
        {
            built.AddRange(grassPlacements);
        }

        // In list order (ReferencePlacementOrder): spatial bucket, then ModelPath. The
        // bucket half is what lets ReferencePlacementSpatialIndex describe each bucket as a RANGE over
        // this very array instead of copying every placement into a per-bucket array - the struct
        // payload of the whole worldspace was resident twice.
        //
        // Sorting HERE rather than inside the index is deliberate: the array is published to other
        // threads through a ConcurrentDictionary the moment it is cached, and two threads racing to
        // build the index would otherwise sort the same array concurrently.
        return ReferencePlacementOrder.Sort(CollectionsMarshal.AsSpan(built));
    }

    /// <summary>
    ///     The cell's grass scatter, in the order the scatter makes it; empty for a game without one, a cell without
    ///     terrain, and when the land texture or grass records are missing.
    /// </summary>
    private IReadOnlyList<RenderableReference> BuildGrassPlacements(CellRecord cell)
    {
        if (!GrassScatterProfile.ForGame(Game).Supported ||
            LandTextureIndex is not { Count: > 0 } landTextures || GrassIndex is not { Count: > 0 } grasses)
        {
            return [];
        }

        var terrain = GetTerrain(cell);
        if (!terrain.HasTerrain)
        {
            return [];
        }

        // Oblivion: a candidate the jitter moved onto a neighbor cell stands on that cell's LAND (OB-GRASS).
        Func<int, int, (CellRecord Cell, float[] Heights)?>? neighborCell = null;
        if (Game == BethesdaGame.Oblivion && ExteriorCellsByGrid is { } exteriorCells &&
            cell.WorldspaceFormId is { } worldFormId)
        {
            neighborCell = (neighborX, neighborY) =>
                exteriorCells.TryGetValue((worldFormId, neighborX, neighborY), out var neighbor) &&
                GetTerrain(neighbor) is { HasTerrain: true } neighborTerrain
                    ? (neighbor, neighborTerrain.Heights)
                    : null;
        }

        return GrassPlacementBuilder.Build(
            cell,
            terrain.Heights,
            landTextures,
            grasses,
            Game,
            GetGrassWaterHeight(cell, DefaultWaterHeight, DefaultWaterRequiresCellHasWater),
            neighborCell);
    }

    /// <summary><see cref="GrassCellReach.OutsideCellMargin" /> with the inputs it was computed from.</summary>
    private sealed record GrassMargin(BethesdaGame Game, IReadOnlyDictionary<uint, GrassRecord>? Grasses, float Value);

    /// <summary>
    ///     Every exterior cell of <paramref name="worlds" /> with a grid position and a worldspace, keyed by (worldspace,
    ///     X, Y); a grid two cells claim keeps <see cref="WorldSpatialIndex.PreferGridLookupCell" />'s winner, the 3D
    ///     view's grid-lookup rule. Feeds <see cref="ExteriorCellsByGrid" />.
    /// </summary>
    internal static IReadOnlyDictionary<(uint World, int X, int Y), CellRecord> BuildExteriorCellIndex(
        IEnumerable<WorldspaceRecord> worlds)
    {
        ArgumentNullException.ThrowIfNull(worlds);
        var index = new Dictionary<(uint World, int X, int Y), CellRecord>();
        foreach (var world in worlds)
        {
            foreach (var cell in world.Cells)
            {
                if (cell.IsInterior || cell.GridX is not int gridX || cell.GridY is not int gridY ||
                    cell.WorldspaceFormId is not uint worldFormId)
                {
                    continue;
                }

                var key = (worldFormId, gridX, gridY);
                if (!index.TryGetValue(key, out var existing) || WorldSpatialIndex.PreferGridLookupCell(cell, existing))
                {
                    index[key] = cell;
                }
            }
        }

        return index;
    }

    /// <summary>
    ///     The catalog-less water resolution (synthetic callers, the model viewer, interiors, unlinked cells and the
    ///     games without the rule). <see cref="WorldWaterCatalog" /> applies the engines' full has-water rule to the
    ///     exterior cells of Fallout 3, New Vegas, Skyrim and Oblivion (<see cref="EngineCellWater" />); this one keeps
    ///     BMT's earlier model: the authored or default height, tested against the land only for CreateLandscape's
    ///     plane.
    /// </summary>
    internal static float? ResolveEffectiveWaterHeight(
        CellRecord cell, float? defaultWaterHeight, bool defaultRequiresCellHasWater = false)
    {
        var height = ResolveAuthoredWaterHeight(cell, defaultWaterHeight, defaultRequiresCellHasWater);
        // A cell drawing CreateLandscape's flat plane keeps its water as the engine's first load leaves it: only when
        // the cell flags Has-Water and the water lies above the plane (EngineDefaultLandPlane.KeepsWater; FO3NV-B9,
        // SK-B4-water, OB-B4). Every other cell keeps the water resolved below, as before.
        return height is { } water && !EngineDefaultLandPlane.KeepsWater(cell, water) ? null : height;
    }

    private static float? ResolveAuthoredWaterHeight(
        CellRecord cell, float? defaultWaterHeight, bool defaultRequiresCellHasWater)
    {
        // Sentinel XCLW (float.MaxValue) on a cell means "no explicit override — use the
        // worldspace default," NOT "this cell has no water." Vanilla WastelandNV's Colorado
        // river cells follow exactly this pattern: HasWater flag is set, XCLW is the
        // sentinel, and the engine renders water at the worldspace DNAM level (-2300 in
        // WastelandNV). The range guard below naturally rejects the sentinel (~3.4e38) and
        // falls through to the worldspace fallback.
        if (cell.WaterHeight is { } cellWater && cellWater is > -1e6f and < 1e6f)
        {
            return cellWater;
        }

        // A default inherited from a WNAM parent worldspace (TES4 child worldspaces — BravilWorld
        // takes Tamriel's sea level) applies only to cells that flag Has-Water: the child's dry city
        // cells above the waterline must not gain a plane just because the parent has an ocean.
        // Authored defaults keep the legacy every-cell fallback (FNV Colorado-river pattern above).
        if (defaultRequiresCellHasWater && !cell.HasWater)
        {
            return null;
        }

        // Worldspace-level sentinel still means "no default water plane exists" — leave it
        // as the genuine no-water signal, since the worldspace author intent is the only
        // place that distinction can come from once the cell has no explicit override.
        return WorldHeightNormalizer.IsNoWaterSentinel(defaultWaterHeight)
            ? null
            : defaultWaterHeight;
    }
}

internal sealed class ReferencePlacementSpatialIndex
{
    private const float BucketSize = WorldGridConstants.CellSize / 4f;
    private static readonly ReferencePlacementSpatialIndex Empty = new([], [], [], [], 0);

    private readonly ReferencePlacementBucket[] _buckets;

    private readonly ReferencePlacementMeshGroup[] _groups;

    // Each bucket's runs of consecutive grass placements, in placement order.
    private readonly ReferencePlacementRange[] _grassRuns;

    private readonly RenderableReference[] _placements;

    private ReferencePlacementSpatialIndex(
        RenderableReference[] placements, ReferencePlacementBucket[] buckets, ReferencePlacementMeshGroup[] groups,
        ReferencePlacementRange[] grassRuns, int count)
    {
        _placements = placements;
        _buckets = buckets;
        _groups = groups;
        _grassRuns = grassRuns;
        Count = count;
    }

    internal int Count { get; }

    /// <summary>Per bucket and mesh, the largest placement scale and stored-sphere offset (C.7).</summary>
    internal ReadOnlySpan<ReferencePlacementMeshGroup> MeshGroups => _groups;

    /// <summary>The cell's placements in bucket order; a range from <see cref="QueryRanges" /> points into it.
    /// The array is the cell's own list and is never written after it is built.</summary>
    internal RenderableReference[] Placements => _placements;

    /// <summary>
    ///     Approximate managed footprint: two bounds vectors and a range per bucket, plus the
    ///     resolved-bounds terms (16 bytes per bucket, 12 per mesh group), the grass terms (24 bytes
    ///     per bucket, 8 per run of grass), and nothing
    ///     more. The placements are deliberately NOT counted, because this index does not own them
    ///     - it describes ranges over the cell's own placement array, which
    ///     <c>GetPlacementList</c> has already charged for. It used to copy every placement into a
    ///     per-bucket array, so the struct payload of an entire worldspace was resident twice.
    /// </summary>
    internal long EstimatedBytes =>
        ((long)_buckets.Length * (2 * 12 + 2 * sizeof(int) + 16 + 24)) + ((long)_groups.Length * 12) +
        ((long)_grassRuns.Length * 8);

    /// <summary>The bucket a placement belongs to. Shared with the sort that groups them.</summary>
    internal static (int bx, int by) BucketKeyOf(in RenderableReference placement)
    {
        return BucketKey(placement.BoundsCenter.X, placement.BoundsCenter.Y);
    }

    /// <summary>
    ///     Describes <paramref name="placements" /> as bucket ranges.
    ///     <para>
    ///         <b>Requires the array to be grouped by bucket already.</b> <c>BuildPlacementList</c>
    ///         sorts it that way (<see cref="ReferencePlacementOrder" />). This detects runs rather than grouping, so an ungrouped array does
    ///         not fail - it silently yields many small buckets with repeated keys, which is slower
    ///         but still correct. That is why the ordering lives with the sort comparer, next to a
    ///         comment saying so, rather than being assumed here.
    ///     </para>
    /// </summary>
    internal static ReferencePlacementSpatialIndex Build(RenderableReference[] placements)
    {
        if (placements.Length == 0)
        {
            return Empty;
        }

        var buckets = new List<ReferencePlacementBucket>();
        var groups = new List<ReferencePlacementMeshGroup>();
        var grassRuns = new List<ReferencePlacementRange>();
        // MeshId to its group's position in `groups`, for the bucket being built; cleared per bucket.
        var groupOfMesh = new Dictionary<uint, int>();
        var start = 0;
        var groupStart = 0;
        var grassRunStart = 0;
        // Start of the run of grass being read, or -1 between runs.
        var openGrassRun = -1;
        var currentKey = BucketKeyOf(placements[0]);
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        var grassMin = new Vector2(float.PositiveInfinity);
        var grassMax = new Vector2(float.NegativeInfinity);
        var bucketScale = 0f;
        var bucketOffset = float.NegativeInfinity;

        for (var i = 0; i < placements.Length; i++)
        {
            var key = BucketKeyOf(placements[i]);
            if (key != currentKey)
            {
                if (openGrassRun >= 0)
                {
                    grassRuns.Add(new ReferencePlacementRange(openGrassRun, i - openGrassRun));
                    openGrassRun = -1;
                }

                buckets.Add(new ReferencePlacementBucket(start, i - start, min, max, bucketScale, bucketOffset,
                    groupStart, groups.Count - groupStart, grassMin, grassMax, grassRunStart,
                    grassRuns.Count - grassRunStart));
                start = i;
                groupStart = groups.Count;
                grassRunStart = grassRuns.Count;
                groupOfMesh.Clear();
                currentKey = key;
                min = new Vector3(float.PositiveInfinity);
                max = new Vector3(float.NegativeInfinity);
                grassMin = new Vector2(float.PositiveInfinity);
                grassMax = new Vector2(float.NegativeInfinity);
                bucketScale = 0f;
                bucketOffset = float.NegativeInfinity;
            }

            if (placements[i].IsGrass)
            {
                if (openGrassRun < 0)
                {
                    openGrassRun = i;
                }

                // The grass hard end measures from the placement origin. An origin that is not finite never passes
                // it (GrassDistanceCullPolicy.Passes), so it needs no place in the box.
                var origin = placements[i].WorldMatrix.Translation;
                if (float.IsFinite(origin.X) && float.IsFinite(origin.Y))
                {
                    grassMin = new Vector2(MathF.Min(grassMin.X, origin.X), MathF.Min(grassMin.Y, origin.Y));
                    grassMax = new Vector2(MathF.Max(grassMax.X, origin.X), MathF.Max(grassMax.Y, origin.Y));
                }
            }
            else if (openGrassRun >= 0)
            {
                grassRuns.Add(new ReferencePlacementRange(openGrassRun, i - openGrassRun));
                openGrassRun = -1;
            }

            var radius = placements[i].BoundsRadius;
            min = Vector3.Min(min, placements[i].BoundsCenter - new Vector3(radius));
            max = Vector3.Max(max, placements[i].BoundsCenter + new Vector3(radius));

            // Resolved-bounds terms (C.7): a resolved sphere of local radius L lies inside the stored sphere
            // grown by |Translation - BoundsCenter| + L x scale - BoundsRadius <= L x scale + offset.
            var world = placements[i].WorldMatrix;
            var scale = new Vector3(world.M11, world.M12, world.M13).Length();
            var offset = Vector3.Distance(world.Translation, placements[i].BoundsCenter) - radius;
            bucketScale = MathF.Max(bucketScale, scale);
            bucketOffset = MathF.Max(bucketOffset, offset);
            var meshId = placements[i].MeshId;
            if (groupOfMesh.TryGetValue(meshId, out var groupIndex))
            {
                var group = groups[groupIndex];
                groups[groupIndex] = new ReferencePlacementMeshGroup(
                    meshId, MathF.Max(group.MaxScale, scale), MathF.Max(group.MaxOffsetMinusRadius, offset));
            }
            else
            {
                groupOfMesh.Add(meshId, groups.Count);
                groups.Add(new ReferencePlacementMeshGroup(meshId, scale, offset));
            }
        }

        if (openGrassRun >= 0)
        {
            grassRuns.Add(new ReferencePlacementRange(openGrassRun, placements.Length - openGrassRun));
        }

        buckets.Add(new ReferencePlacementBucket(start, placements.Length - start, min, max, bucketScale,
            bucketOffset, groupStart, groups.Count - groupStart, grassMin, grassMax, grassRunStart,
            grassRuns.Count - grassRunStart));
        return new ReferencePlacementSpatialIndex(
            placements, [.. buckets], [.. groups], [.. grassRuns], placements.Length);
    }

    /// <summary>
    ///     Collects this index's placements whose bucket bounds may intersect the visibility volume.
    ///     <para>
    ///         <paramref name="ringRadius" /> admits buckets the frustum rejects but which lie inside a
    ///         camera-centred Chebyshev square of that half-extent — the sun-shadow caster ring, whose
    ///         off-screen occupants still cast into view. Callers previously had to pass a NULL frustum
    ///         whenever the ring was active, because a frustum-rejected bucket could hold a ring caster;
    ///         that disabled the broadphase entirely and pushed the full ~540k candidate set through the
    ///         per-reference loop. The ring cannot be expressed as a frustum margin (it is a 360° region),
    ///         hence a disjunction rather than a wider <paramref name="frustumMargin" />.
    ///     </para>
    ///     <para>
    ///         <paramref name="resolvedLocalRadius" /> (FO76-REFS-MOTION C.7): a bucket the stored bounds
    ///         reject is still admitted when the same test passes with the margin grown by the largest
    ///         enlargement its placements' known resolved spheres can have over their stored spheres. Without
    ///         it the method is exactly the stored-bounds test.
    ///     </para>
    /// </summary>
    internal void Query(
        float centerX,
        float centerY,
        float radius,
        Frustum? frustum,
        float frustumMargin,
        List<RenderableReference> destination,
        float ringRadius = 0f,
        Dictionary<uint, float>? resolvedLocalRadius = null,
        float maxResolvedLocalRadius = 0f,
        ReferencePlacementQueryCounters? counters = null)
    {
        var radiusSq = radius * radius;
        var margin = frustumMargin > 0f ? new Vector3(frustumMargin) : Vector3.Zero;
        foreach (var bucket in _buckets)
        {
            if (!Admits(in bucket, centerX, centerY, radiusSq, frustum, margin, ringRadius, resolvedLocalRadius,
                    maxResolvedLocalRadius, counters))
            {
                continue;
            }

            var end = bucket.Start + bucket.Count;
            for (var i = bucket.Start; i < end; i++)
            {
                destination.Add(_placements[i]);
            }
        }
    }

    /// <summary>
    ///     The buckets <see cref="Query" /> admits, in the same order, as ranges over <see cref="Placements" /> instead
    ///     of copies of their placements.
    ///     <para>
    ///         With <paramref name="grassReachSquared" />, an admitted bucket whose grass origins all lie further than
    ///         that from the centre gives the ranges between its runs of grass. The drawn cull rejects each of those
    ///         placements by the grass hard end, and in Skyrim Special Edition they were about 580,000 of its 620,000
    ///         candidates: every loaded cell carries its grass, and the hard end is 4,500 units.
    ///     </para>
    /// </summary>
    /// <param name="centerX">Camera X.</param>
    /// <param name="centerY">Camera Y.</param>
    /// <param name="radius">Reach of the square footprint's broadphase.</param>
    /// <param name="frustum">Broadphase frustum, or null for none.</param>
    /// <param name="frustumMargin">Margin the bucket bounds grow by for the frustum test.</param>
    /// <param name="destination">Receives the ranges; not cleared here.</param>
    /// <param name="ringRadius">The caster ring's half-extent, 0 for none.</param>
    /// <param name="resolvedLocalRadius">Known resolved local radii by mesh id, or null.</param>
    /// <param name="maxResolvedLocalRadius">The largest value that dictionary holds (or more).</param>
    /// <param name="counters">Optional exact-stage and admission counts.</param>
    /// <param name="grassReachSquared">The squared horizontal distance beyond which the caller rejects every grass
    /// placement; positive infinity leaves no grass out.</param>
    /// <returns>The number of placements in the ranges added.</returns>
    internal int QueryRanges(
        float centerX,
        float centerY,
        float radius,
        Frustum? frustum,
        float frustumMargin,
        List<ReferencePlacementRange> destination,
        float ringRadius = 0f,
        Dictionary<uint, float>? resolvedLocalRadius = null,
        float maxResolvedLocalRadius = 0f,
        ReferencePlacementQueryCounters? counters = null,
        float grassReachSquared = float.PositiveInfinity)
    {
        var radiusSq = radius * radius;
        var margin = frustumMargin > 0f ? new Vector3(frustumMargin) : Vector3.Zero;
        var count = 0;
        foreach (var bucket in _buckets)
        {
            if (bucket.Count == 0 ||
                !Admits(in bucket, centerX, centerY, radiusSq, frustum, margin, ringRadius, resolvedLocalRadius,
                    maxResolvedLocalRadius, counters))
            {
                continue;
            }

            if (bucket.GrassRunCount > 0 &&
                NearestGrassOriginSquared(in bucket, centerX, centerY) > grassReachSquared)
            {
                count += AddRangesBetweenGrassRuns(in bucket, destination);
                continue;
            }

            destination.Add(new ReferencePlacementRange(bucket.Start, bucket.Count));
            count += bucket.Count;
        }

        return count;
    }

    /// <summary>
    ///     A lower bound of the squared horizontal distance from the centre to each grass origin in the bucket, taken
    ///     to the box of those origins. It subtracts, squares and adds as the grass hard end does for one placement
    ///     (origin minus centre per axis, then x squared plus y squared), and each of those steps keeps the order of
    ///     its operands when rounded, so no origin in the box measures less. A bucket whose grass origins are all
    ///     not finite has an empty box and gives positive infinity.
    /// </summary>
    /// <param name="bucket">A bucket with grass.</param>
    /// <param name="centerX">Camera X.</param>
    /// <param name="centerY">Camera Y.</param>
    /// <returns>The squared distance to the nearest point of the box.</returns>
    private static float NearestGrassOriginSquared(in ReferencePlacementBucket bucket, float centerX, float centerY)
    {
        var dx = 0f;
        if (centerX < bucket.GrassMin.X)
        {
            dx = bucket.GrassMin.X - centerX;
        }
        else if (centerX > bucket.GrassMax.X)
        {
            dx = bucket.GrassMax.X - centerX;
        }

        var dy = 0f;
        if (centerY < bucket.GrassMin.Y)
        {
            dy = bucket.GrassMin.Y - centerY;
        }
        else if (centerY > bucket.GrassMax.Y)
        {
            dy = bucket.GrassMax.Y - centerY;
        }

        return (dx * dx) + (dy * dy);
    }

    /// <summary>Adds the bucket's placements that are not grass, as the ranges between its runs of grass.</summary>
    /// <param name="bucket">A bucket with grass.</param>
    /// <param name="destination">Receives the ranges, in placement order.</param>
    /// <returns>The number of placements in the ranges added.</returns>
    private int AddRangesBetweenGrassRuns(in ReferencePlacementBucket bucket, List<ReferencePlacementRange> destination)
    {
        var added = 0;
        var cursor = bucket.Start;
        var lastRun = bucket.GrassRunStart + bucket.GrassRunCount;
        for (var r = bucket.GrassRunStart; r < lastRun; r++)
        {
            var run = _grassRuns[r];
            if (run.Start > cursor)
            {
                destination.Add(new ReferencePlacementRange(cursor, run.Start - cursor));
                added += run.Start - cursor;
            }

            cursor = run.Start + run.Count;
        }

        var end = bucket.Start + bucket.Count;
        if (cursor < end)
        {
            destination.Add(new ReferencePlacementRange(cursor, end - cursor));
            added += end - cursor;
        }

        return added;
    }

    /// <summary>Whether a bucket's bounds may intersect the visibility volume: the test both queries share.</summary>
    /// <param name="bucket">The bucket.</param>
    /// <param name="centerX">Camera X.</param>
    /// <param name="centerY">Camera Y.</param>
    /// <param name="radiusSq">The broadphase reach, squared.</param>
    /// <param name="frustum">Broadphase frustum, or null for none.</param>
    /// <param name="margin">The frustum margin on each axis.</param>
    /// <param name="ringRadius">The caster ring's half-extent, 0 for none.</param>
    /// <param name="resolvedLocalRadius">Known resolved local radii by mesh id, or null.</param>
    /// <param name="maxResolvedLocalRadius">The largest value that dictionary holds (or more).</param>
    /// <param name="counters">Optional exact-stage and admission counts.</param>
    /// <returns>Whether the bucket's placements are candidates.</returns>
    private bool Admits(in ReferencePlacementBucket bucket, float centerX, float centerY, float radiusSq,
        Frustum? frustum, Vector3 margin, float ringRadius, Dictionary<uint, float>? resolvedLocalRadius,
        float maxResolvedLocalRadius, ReferencePlacementQueryCounters? counters)
    {
        if (!IntersectsCylinder(bucket.Min, bucket.Max, centerX, centerY, radiusSq))
        {
            return false;
        }

        if (!frustum.HasValue)
        {
            return true;
        }

        var min = bucket.Min - margin;
        var max = bucket.Max + margin;
        return frustum.Value.IntersectsAabb(min, max) ||
               OverlapsChebyshevSquare(min, max, centerX, centerY, ringRadius) ||
               (resolvedLocalRadius is not null &&
                AdmitsResolvedBounds(bucket, frustum.Value, min, max, centerX, centerY, ringRadius,
                    resolvedLocalRadius, maxResolvedLocalRadius, counters));
    }

    /// <summary>
    ///     Two stages (C.7): an upper bound from the largest known local radius and the bucket's largest scale and
    ///     offset, then the exact largest enlargement over the bucket's mesh groups with a known finite radius. The
    ///     bucket is admitted only when the frustum or ring test passes with the stored bounds grown by that
    ///     enlargement.
    /// </summary>
    /// <param name="bucket">A bucket the stored-bounds test rejected.</param>
    /// <param name="frustum">The broadphase frustum.</param>
    /// <param name="min">The bucket's minimum corner, already grown by the frustum margin.</param>
    /// <param name="max">The bucket's maximum corner, already grown by the frustum margin.</param>
    /// <param name="centerX">Camera X, for the ring.</param>
    /// <param name="centerY">Camera Y, for the ring.</param>
    /// <param name="ringRadius">The caster ring's half-extent, 0 for none.</param>
    /// <param name="resolvedLocalRadius">Known resolved local radii by mesh id; read only.</param>
    /// <param name="maxResolvedLocalRadius">The largest value the dictionary holds (or more).</param>
    /// <param name="counters">Optional exact-stage and admission counts.</param>
    /// <returns>Whether a placement's resolved sphere may reach the frustum or the ring.</returns>
    private bool AdmitsResolvedBounds(in ReferencePlacementBucket bucket, in Frustum frustum, Vector3 min,
        Vector3 max, float centerX, float centerY, float ringRadius, Dictionary<uint, float> resolvedLocalRadius,
        float maxResolvedLocalRadius, ReferencePlacementQueryCounters? counters)
    {
        var upper = (maxResolvedLocalRadius * bucket.MaxScale) + bucket.MaxOffsetMinusRadius;
        if (!(upper > 0f) || !PassesGrown(frustum, min, max, upper, centerX, centerY, ringRadius))
        {
            return false;
        }
        if (counters is not null)
        {
            counters.ResolvedChecks++;
        }
        var enlargement = 0f;
        var end = bucket.GroupStart + bucket.GroupCount;
        for (var g = bucket.GroupStart; g < end; g++)
        {
            var group = _groups[g];
            // A radius that is not finite skips its group (FB-6): MathF.Max would carry a NaN over every group.
            if (resolvedLocalRadius.TryGetValue(group.MeshId, out var localRadius) && float.IsFinite(localRadius))
            {
                enlargement = MathF.Max(enlargement, (localRadius * group.MaxScale) + group.MaxOffsetMinusRadius);
            }
        }
        if (!(enlargement > 0f) || !PassesGrown(frustum, min, max, enlargement, centerX, centerY, ringRadius))
        {
            return false;
        }
        if (counters is not null)
        {
            counters.ResolvedAdmissions++;
        }
        return true;
    }

    private static bool PassesGrown(in Frustum frustum, Vector3 min, Vector3 max, float grow, float centerX,
        float centerY, float ringRadius)
    {
        var grownMin = min - new Vector3(grow);
        var grownMax = max + new Vector3(grow);
        return frustum.IntersectsAabb(grownMin, grownMax) ||
               OverlapsChebyshevSquare(grownMin, grownMax, centerX, centerY, ringRadius);
    }

    /// <summary>
    ///     XY overlap between an AABB and a centred square of half-extent <paramref name="half" />.
    ///     A non-positive half-extent means "no ring", which never admits.
    /// </summary>
    private static bool OverlapsChebyshevSquare(
        Vector3 min, Vector3 max, float centerX, float centerY, float half)
    {
        return half > 0f &&
               min.X <= centerX + half && max.X >= centerX - half &&
               min.Y <= centerY + half && max.Y >= centerY - half;
    }

    private static bool IntersectsCylinder(Vector3 min, Vector3 max, float centerX, float centerY, float radiusSq)
    {
        var closestX = Math.Clamp(centerX, min.X, max.X);
        var closestY = Math.Clamp(centerY, min.Y, max.Y);
        var dx = centerX - closestX;
        var dy = centerY - closestY;
        return dx * dx + dy * dy <= radiusSq;
    }

    private static (int bx, int by) BucketKey(float x, float y)
    {
        return ((int)MathF.Floor(x / BucketSize), (int)MathF.Floor(y / BucketSize));
    }

    /// <summary>
    ///     A half-open range over the cell's placement array, plus that range's bounds, its largest placement scale
    ///     and stored-sphere offset, its range of mesh groups, the box of its finite grass origins (empty, minimum
    ///     above maximum, when it has none) and its range of grass runs.
    /// </summary>
    private readonly record struct ReferencePlacementBucket(
        int Start,
        int Count,
        Vector3 Min,
        Vector3 Max,
        float MaxScale,
        float MaxOffsetMinusRadius,
        int GroupStart,
        int GroupCount,
        Vector2 GrassMin,
        Vector2 GrassMax,
        int GrassRunStart,
        int GrassRunCount);
}

/// <summary>Per mesh in one bucket: the largest |basis X| and |Translation - BoundsCenter| - radius.</summary>
/// <param name="MeshId">The placements' mesh id.</param>
/// <param name="MaxScale">The largest uniform scale of the mesh's placements in the bucket.</param>
/// <param name="MaxOffsetMinusRadius">The largest offset of the placement origin, less the stored radius.</param>
internal readonly record struct ReferencePlacementMeshGroup(uint MeshId, float MaxScale, float MaxOffsetMinusRadius);

/// <summary>A run of one cell's placements that a broadphase query admitted.</summary>
/// <param name="Start">Index of the first placement in the cell's placements.</param>
/// <param name="Count">Number of placements in the run.</param>
internal readonly record struct ReferencePlacementRange(int Start, int Count);

/// <summary>Counts of the drawn broadphase's resolved-bounds stage (C.7); one instance per thread of a cull.</summary>
internal sealed class ReferencePlacementQueryCounters
{
    /// <summary>Buckets that reached the exact stage.</summary>
    internal int ResolvedChecks;

    /// <summary>Buckets admitted by their resolved bounds.</summary>
    internal int ResolvedAdmissions;

    /// <summary>Zeroes both counts.</summary>
    internal void Reset()
    {
        ResolvedChecks = 0;
        ResolvedAdmissions = 0;
    }
}

/// <summary>
///     The 33-vertex analysis grid of one cell: the record's own heights for the 33-vertex VHGT games, and every
///     second (Morrowind's 65) or fourth (the Fallout 76 and Starfield BTD 129) native vertex otherwise, point-sampled.
///     The decimated grids are for the analysis layers (heightmap, slope, hill shade, the analysis water tint); a
///     layer showing the game's ground samples <see cref="DrawnTerrainSurface" />, which reads this grid only where
///     it is native. The 3D walk (<c>TerrainHeightSampler</c>) still samples the decimated grid.
/// </summary>
internal sealed class DecodedTerrainCell
{
    internal const int GridSize = 33;
    internal const int HeightCount = GridSize * GridSize;

    /// <summary>
    ///     The coverage the analysis water tint plants below the water, before its blur
    ///     (<see cref="GetLowResWaterMask" />): an analysis value, not any game's water opacity. The game-look water
    ///     (<c>MapWaterLook</c>) takes its coverage and opacity from each game's own formula.
    /// </summary>
    internal const byte FullWaterCoverage = 180;

    private readonly Dictionary<int, byte[]> _waterMaskByHeightBits = new();

    private DecodedTerrainCell(
        float[] heights,
        bool fromEsmHeightmap,
        bool fromRuntimeTerrain,
        bool missingTerrain,
        byte hiddenQuadrants)
    {
        Heights = heights;
        HiddenQuadrants = hiddenQuadrants;
        FromEsmHeightmap = fromEsmHeightmap;
        FromRuntimeTerrain = fromRuntimeTerrain;
        MissingTerrain = missingTerrain;
        // Lowest vertex on the SAME 33×33 grid the water masks sample (Morrowind's native 65×65 is
        // already downsampled by then), so the dry-cell early-outs below are exact rather than
        // conservative. Non-finite heights appear in runtime-DMP terrain; treat any as "unknown" by
        // falling to NegativeInfinity, which disables the early-out instead of silently dropping water.
        var minHeight = float.PositiveInfinity;
        foreach (var h in heights)
        {
            if (!float.IsFinite(h))
            {
                minHeight = float.NegativeInfinity;
                break;
            }

            if (h < minHeight) minHeight = h;
        }

        MinHeight = heights.Length == 0 ? float.NegativeInfinity : minHeight;
    }

    internal float[] Heights { get; }

    /// <summary>
    ///     Lowest height on the 33×33 grid, or <see cref="float.NegativeInfinity" /> when there is no
    ///     terrain or any vertex is non-finite. Lets the water-mask builders reject a cell that lies
    ///     entirely above the waterline without touching a single output pixel — the dominant cost of
    ///     the 2D map's terrain-textures layer, which samples up to 1,056² per cell.
    /// </summary>
    internal float MinHeight { get; }

    internal byte[]? LowResWaterMask { get; private set; }
    internal bool FromEsmHeightmap { get; }
    internal bool FromRuntimeTerrain { get; }
    internal bool MissingTerrain { get; }

    /// <summary>
    ///     The cell's <c>CellRecord.HiddenLandQuadrants</c> when decoded. The heights stay whole (the engine loads and
    ///     collides with them, and decides the cell's water over them). A hidden quadrant draws no terrain, as the 2D
    ///     map's terrain layers leave it out; the water masks below cover it with the cell's water when the cell keeps
    ///     its water (one water surface a cell, <see cref="EngineCellWater" />) and stay dry over it when it drops it.
    /// </summary>
    internal byte HiddenQuadrants { get; }
    internal bool HasTerrain => Heights.Length == HeightCount;

    /// <summary>
    ///     Approximate managed footprint: the 33×33 height grid plus the most recent low-res
    ///     water mask. The per-height-bits water-mask dictionary is deliberately not walked (it
    ///     would need its lock on the render thread's hot path and is tiny — 1089 B per cached
    ///     height — next to the 68 KB terrain texture sets that dominate this cache).
    /// </summary>
    internal long EstimatedBytes => (long)Heights.Length * sizeof(float) + (LowResWaterMask?.Length ?? 0);

    internal static DecodedTerrainCell Decode(CellRecord cell)
    {
        var source = cell.Heightmap;
        var fromEsm = source is not null;
        var fromRuntime = false;
        if (source is null)
        {
            source = cell.RuntimeTerrainMesh?.ToLandHeightmap();
            fromRuntime = source is not null;
        }

        if (source is null)
        {
            return new DecodedTerrainCell([], false, false, true, cell.HiddenLandQuadrants);
        }

        var calculated = source.CalculateHeights();

        // This analysis grid is fixed at 33×33. Most games are 33×33 already; Morrowind's native 65×65 LAND and the
        // BTD's 129×129 are point-sampled here by an integer step, a decimation meant for the analysis layers. The
        // drawn surface keeps the native grid (DrawnTerrainSurface), as the 3D viewer does (TerrainMeshBuilder
        // bypasses this cache for grids larger than 33×33).
        var nativeEdge = calculated.GetLength(0);
        var step = nativeEdge > GridSize ? (nativeEdge - 1) / (GridSize - 1) : 1;
        var flat = new float[HeightCount];
        for (var y = 0; y < GridSize; y++)
        {
            for (var x = 0; x < GridSize; x++)
            {
                flat[y * GridSize + x] = calculated[y * step, x * step];
            }
        }

        return new DecodedTerrainCell(flat, fromEsm, fromRuntime, false, cell.HiddenLandQuadrants);
    }

    internal float HeightAt(int x, int y)
    {
        return Heights[y * GridSize + x];
    }

    /// <summary>
    ///     The analysis water tint's mask at the 33-vertex grid (the Heightmap layer and the CLI world preview): 180
    ///     where a vertex lies below the water, box-blurred, hidden quadrants covered when the cell keeps its water. An
    ///     analysis tint, not the game's water: the fade its blur draws, the fixed 180 and the decimated Morrowind and
    ///     BTD grids are no game's look. The map's game-look water is <c>MapWaterLook</c>.
    /// </summary>
    internal byte[]? GetLowResWaterMask(float? effectiveWaterHeight)
    {
        if (effectiveWaterHeight is not (> -1e6f and < 1e6f))
        {
            return null;
        }

        if (!HasTerrain)
        {
            return HiddenLandWaterMask(GridSize);
        }

        // Dry-cell early-out against this path's STRICT `<`
        // test: no vertex can satisfy HeightAt < waterH, so the mask is all-zero and the box blur of an
        // all-zero mask is all-zero — equivalent to null for every consumer. Skips the allocation and
        // the cache entry; the only observable difference is that LowResWaterMask (and therefore
        // EstimatedBytes) stays null for dry cells, which is the more accurate figure anyway.
        if (MinHeight >= effectiveWaterHeight.Value) return null;

        var key = BitConverter.SingleToInt32Bits(effectiveWaterHeight.Value);
        lock (_waterMaskByHeightBits)
        {
            if (_waterMaskByHeightBits.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var mask = new byte[HeightCount];
            for (var py = 0; py < GridSize; py++)
            {
                var srcY = GridSize - 1 - py;
                for (var px = 0; px < GridSize; px++)
                {
                    if (HeightAt(px, srcY) < effectiveWaterHeight.Value)
                    {
                        mask[py * GridSize + px] = FullWaterCoverage;
                    }
                }
            }

            BlurWaterMask(mask, GridSize, GridSize);
            // Reaching here the cell keeps its water (its lowest vertex lies below it): the one water surface covers
            // its hidden quadrants.
            LandQuadrants.SetHiddenPixels(mask, GridSize, HiddenQuadrants, FullWaterCoverage);
            _waterMaskByHeightBits[key] = mask;
            LowResWaterMask = mask;
            return mask;
        }
    }

    /// <summary>
    ///     The water mask of a cell with no terrain (BMT holds no heights in it) whose four quadrants the engine hides,
    ///     whose water a resolver has kept: full coverage over the whole cell (one water surface a cell). Null for any
    ///     other cell without terrain, which shows no water (SA-11 of exterior-cell-water-20261027.md).
    /// </summary>
    private byte[]? HiddenLandWaterMask(int pixelsPerCell)
    {
        if (!LandQuadrants.AllHidden(HiddenQuadrants))
        {
            return null;
        }

        var mask = new byte[pixelsPerCell * pixelsPerCell];
        Array.Fill(mask, FullWaterCoverage);
        return mask;
    }

    private static void BlurWaterMask(byte[] mask, int width, int height)
    {
        var blurred = new byte[mask.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = 0;
                var count = 0;
                var y0 = Math.Max(0, y - 1);
                var y1 = Math.Min(height - 1, y + 1);
                var x0 = Math.Max(0, x - 1);
                var x1 = Math.Min(width - 1, x + 1);

                for (var ny = y0; ny <= y1; ny++)
                {
                    for (var nx = x0; nx <= x1; nx++)
                    {
                        sum += mask[ny * width + nx];
                        count++;
                    }
                }

                blurred[y * width + x] = (byte)(sum / count);
            }
        }

        Array.Copy(blurred, mask, mask.Length);
    }
}

internal sealed class TextureWinnerGrid
{
    private const int QuadSize = 17;
    private const int QuadVertexCount = QuadSize * QuadSize;
    private const float AtxtOpacityThreshold = 0.5f;

    /// <summary>
    ///     "No winner at this vertex".
    ///     <para>
    ///         <b>Not zero.</b> Zero is <see cref="CellLayerWeightTable.EngineDefaultSentinelFormId" />
    ///         and is a MEANINGFUL value here — Morrowind's VTEX grid uses it for the engine-default
    ///         land texture — so a zero sentinel would silently erase every engine-default vertex.
    ///         <c>uint.MaxValue</c> is safe instead: it encodes plugin index 255, which the engine
    ///         reserves and no LTEX can occupy.
    ///     </para>
    /// </summary>
    private const uint NoWinner = uint.MaxValue;

    private readonly uint[] _winners;

    private TextureWinnerGrid(uint[] winners)
    {
        _winners = winners;
    }

    /// <summary>
    ///     Bytes this grid retains — the accounting the cache charges for it. Tracks the element
    ///     width rather than restating it, so a future format change cannot leave the registry
    ///     reporting the old size.
    /// </summary>
    internal long EstimatedBytes => (long)_winners.Length * sizeof(uint);

    /// <summary>Allocates a grid with every vertex unassigned.</summary>
    private static uint[] NewWinnerArray()
    {
        // uint[] rather than uint?[]: Nullable<uint> is 8 bytes after padding, so the nullable form
        // cost 9,248 bytes per cell against 4,624 — and one of these is retained for every cell in
        // the worldspace (41,219 on Fallout 76's Appalachia).
        var winners = new uint[4 * QuadVertexCount];
        Array.Fill(winners, NoWinner);
        return winners;
    }

    internal static TextureWinnerGrid? Build(List<LandTextureLayer> layers)
    {
        var winners = NewWinnerArray();
        var any = false;

        foreach (var layer in layers)
        {
            if (layer.Kind != LandTextureLayerKind.Base || layer.Quadrant >= 4)
            {
                continue;
            }

            var quadStart = layer.Quadrant * QuadVertexCount;
            for (var i = 0; i < QuadVertexCount; i++)
            {
                winners[quadStart + i] = layer.TextureFormId;
            }

            any = true;
        }

        var alphaLayers = new List<LandTextureLayer>();
        foreach (var layer in layers)
        {
            if (layer.Kind == LandTextureLayerKind.Alpha && layer.Quadrant < 4)
            {
                alphaLayers.Add(layer);
            }
        }

        alphaLayers.Sort(static (a, b) =>
        {
            var q = a.Quadrant.CompareTo(b.Quadrant);
            return q != 0 ? q : a.Layer.CompareTo(b.Layer);
        });

        foreach (var layer in alphaLayers)
        {
            var quadStart = layer.Quadrant * QuadVertexCount;
            // EnumerateVtxt17Entries, not BlendEntries: BTD-injected Starfield layers encode positions
            // on the native 65 grid, which this fixed 17-grid winner map would otherwise drop entirely.
            foreach (var entry in layer.EnumerateVtxt17Entries())
            {
                if (entry.Opacity < AtxtOpacityThreshold || entry.Position >= QuadVertexCount)
                {
                    continue;
                }

                winners[quadStart + entry.Position] = layer.TextureFormId;
                any = true;
            }
        }

        return any ? new TextureWinnerGrid(winners) : null;
    }

    /// <summary>
    ///     Builds a winner grid from Morrowind's flat <paramref name="vtexSize" />×<paramref name="vtexSize" />
    ///     VTEX land-texture grid (resolved to LTEX FormIds; 0 = engine-default). Each 33-grid vertex is
    ///     assigned its VTEX cell's texture using the SAME row/col mapping as
    ///     <c>CellLayerWeightTable.BuildFromVtexGrid</c> so the regions layer agrees with the textured
    ///     layer. Populated via <see cref="Lookup" />'s quadrant addressing so lookups round-trip.
    /// </summary>
    internal static TextureWinnerGrid? BuildFromVtex(uint[] vtex, int vtexSize = 16)
    {
        if (vtex.Length < vtexSize * vtexSize) return null;

        var winners = NewWinnerArray();
        var any = false;
        for (var py = 0; py <= 32; py++)
        {
            var isNorth = py <= 16;
            var qy = isNorth ? 16 - py : 32 - py;
            var row = Math.Min(vtexSize - 1, (32 - py) * vtexSize / 32); // py=0 north → top VTEX row
            for (var px = 0; px <= 32; px++)
            {
                var isEast = px > 16;
                var qx = isEast ? px - 16 : px;
                if (qx < 0 || qx >= QuadSize || qy < 0 || qy >= QuadSize) continue;
                var quad = (isNorth, isEast) switch
                {
                    (true, false) => 2,
                    (true, true) => 3,
                    (false, false) => 0,
                    (false, true) => 1
                };
                var col = Math.Min(vtexSize - 1, px * vtexSize / 32);
                winners[quad * QuadVertexCount + qy * QuadSize + qx] = vtex[row * vtexSize + col];
                any = true;
            }
        }

        return any ? new TextureWinnerGrid(winners) : null;
    }

    internal uint? Lookup(int px, int py)
    {
        var isNorth = py <= 16;
        var isEast = px > 16;
        var quad = (isNorth, isEast) switch
        {
            (true, false) => 2,
            (true, true) => 3,
            (false, false) => 0,
            (false, true) => 1
        };

        var qx = isEast ? px - 16 : px;
        var qy = isNorth ? 16 - py : 32 - py;

        if (qx < 0 || qx >= QuadSize || qy < 0 || qy >= QuadSize)
        {
            return null;
        }

        var winner = _winners[quad * QuadVertexCount + qy * QuadSize + qx];
        return winner == NoWinner ? null : winner;
    }
}
