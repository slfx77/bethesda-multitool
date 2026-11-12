namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     Which terrain LOD patches the distant terrain draws this frame, what it keeps resident, what it may evict and what
///     it builds next (FO76-TERRLOD 4.11, revision 2 S2, revision 2a R2-S1, R2-N3, R2-N4). Pure: no GPU type, no renderer
///     state; the renderer (<c>TerrainLodRenderer12</c>) hands in this frame's plan and the patches it holds, and reads
///     the answers back. One instance per world load (<see cref="Reset" /> on every load), render thread only.
///     <list type="bullet">
///         <item>
///             The drawn set (BMT's own streaming rule, not a claim about the game; the game fades between levels,
///             Inferred from Fallout 4 names only, and how is Open, SA-7): a planned patch that is resident is drawn. A
///             planned patch that is not resident is replaced, until it uploads, by the patches drawn last frame over its
///             area, which stay drawn and pinned. An area switches only when every new patch over it is resident, so old
///             and new patches never overlap and an area never shows a hole while its new patches upload. An area with
///             nothing resident (the first load, or after a render-distance decrease or a camera jump, R2-S1) is empty.
///         </item>
///         <item>
///             The near terrain is the other new piece (the exit margin's mirror, BMT's own): a patch drawn last frame
///             also stays drawn and pinned while a covered cell of it (<see cref="TerrainLodRingPlan.IsCovered" />) that
///             no planned patch inside it draws is not yet resident in the near terrain (the caller's near-residency
///             predicate, asked before this frame's near uploads). This holds a patch that no planned patch overlaps
///             (after a render-distance increase, at the leading edge of a move, or inside the new square after a camera
///             jump: its cells are now covered and the near terrain has not built them) and a split area whose finer
///             patches are resident. Such a patch counts as a fallback, never as pending, and is dropped once the near
///             terrain holds every such cell. Stated (BMT's own interim drawing; SA-7): until then it draws those cells
///             UNFOLDED at its own level's height, a coarse slab over admitted cells the camera's own included after a
///             jump (level 4 lies above level 2 by up to 3,697.0 at the world's worst cell, mean 13.8, Measured,
///             foldcheck.txt); a gap instead of the slab would show sky where ground was drawn the frame before.
///         </item>
///         <item>
///             Areas rely on nesting: every patch comes from one <c>.lod</c> quadtree through
///             <see cref="TerrainLodPatchKey.PatchesOf" />, so two patches either nest or are disjoint. A patch drawn
///             last frame that strictly contains planned patches is a split area; planned patches it does not contain
///             take last frame's patches inside them (a merge area, or the same patch).
///         </item>
///         <item>
///             Pinned: the plan's patches and the drawn set's. <see cref="SelectEvictions" /> evicts other resident
///             patches farthest first once the resident bytes pass the cap (<see cref="ResidentByteCap" />, Assumed:
///             about four rings of 64.6 MB, Measured in the design's band.txt; it sits on top of the near terrain's
///             planned share, N7). If the pinned patches alone pass the cap, nothing pinned is evicted and that is
///             reported once per world load (R2-N4).
///         </item>
///         <item>
///             Build order (<see cref="BuildOrder" />, BMT's own): planned patches not resident and not otherwise
///             unavailable, nearest patch center first, at most <see cref="MaxBuildsInFlight" /> in flight.
///         </item>
///     </list>
/// </summary>
internal sealed class TerrainLodDrawnSet
{
    /// <summary>
    ///     The resident bytes above which patches that are not pinned are evicted (256 MiB; Assumed, FO76-TERRLOD 4.11).
    /// </summary>
    public const long ResidentByteCap = 256L * 1024L * 1024L;

    /// <summary>Patch builds running at once (FO76-TERRLOD 4.11; BMT's own).</summary>
    public const int MaxBuildsInFlight = 2;

    private readonly List<TerrainLodPlannedPatch> _drawn = [];
    private readonly HashSet<TerrainLodPatchKey> _pinned = [];
    private TerrainLodRingPlan? _plan;
    private bool _pinnedOverflowReported;

    /// <summary>
    ///     The patches drawn this frame, BTD level first (finest first), then south to north, then west to east. Planned
    ///     patches and fallback patches from last frame; no two overlap.
    /// </summary>
    public IReadOnlyList<TerrainLodPlannedPatch> Drawn => _drawn;

    /// <summary>The patches eviction never takes: this frame's plan and drawn set.</summary>
    public IReadOnlySet<TerrainLodPatchKey> Pinned => _pinned;

    /// <summary>
    ///     The planned patches that are not resident and have not failed to build: the work the capture gate waits for
    ///     (<c>WorldRenderStats.TerrainLodPatchesPending</c>). An area still drawn from fallback patches counts until its
    ///     own patches upload.
    /// </summary>
    public int PendingCount { get; private set; }

    /// <summary>The drawn patches that are last frame's fallbacks rather than planned patches.</summary>
    public int FallbackCount { get; private set; }

    /// <summary>
    ///     The distance in the XY plane from the camera point to the farthest corner of a DRAWN patch, fallback patches
    ///     included (T7, revision 2a R2-N3), so the far plane covers a fallback patch lying beyond the plan. 0 when nothing
    ///     is drawn.
    /// </summary>
    public float Reach { get; private set; }

    /// <summary>The plan of the last <see cref="Update" />, or null before the first one and after <see cref="Reset" />.</summary>
    public TerrainLodRingPlan? Plan => _plan;

    /// <summary>
    ///     The squared XY distance from a plan's camera point to the center of a patch, in double: the measure of
    ///     "nearest" and "farthest" for builds, uploads and evictions (BMT's own).
    /// </summary>
    /// <param name="plan">The plan whose camera point and cell size are used.</param>
    /// <param name="key">The patch.</param>
    /// <returns>The squared distance in world units.</returns>
    public static double DistanceSquared(TerrainLodRingPlan plan, TerrainLodPatchKey key)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var half = key.CellsPerSide * 0.5;
        var dx = (key.SwCellX + half) * plan.CellSize - plan.Camera.X;
        var dy = (key.SwCellY + half) * plan.CellSize - plan.Camera.Y;
        return dx * dx + dy * dy;
    }

    /// <summary>Forgets the drawn set and re-arms the pinned-overflow report: call on every world load and unload.</summary>
    public void Reset()
    {
        _drawn.Clear();
        _pinned.Clear();
        _plan = null;
        PendingCount = 0;
        FallbackCount = 0;
        Reach = 0f;
        _pinnedOverflowReported = false;
    }

    /// <summary>
    ///     Computes this frame's drawn set, pinned set, pending count and reach from this frame's plan, the patches resident
    ///     after this frame's uploads, and last frame's drawn set.
    /// </summary>
    /// <param name="plan">This frame's plan.</param>
    /// <param name="resident">The resident patches and their GPU bytes.</param>
    /// <param name="isFailed">True for a patch whose build failed in this world load (never pending, never drawn).</param>
    /// <param name="isNearResident">
    ///     True when the near terrain holds the cell's mesh (the renderer passes the near terrain's
    ///     <c>IsCellResident</c>, as of last frame); asked only for covered cells of last frame's patches.
    /// </param>
    public void Update(TerrainLodRingPlan plan, IReadOnlyDictionary<TerrainLodPatchKey, long> resident,
        Func<TerrainLodPatchKey, bool> isFailed, Func<int, int, bool> isNearResident)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(resident);
        ArgumentNullException.ThrowIfNull(isFailed);
        ArgumentNullException.ThrowIfNull(isNearResident);

        // Last frame's patches are fallbacks only while they are still resident (they are pinned, so only a world
        // reload or a cache that dropped an abandoned upload removes one).
        var previous = new List<TerrainLodPlannedPatch>(_drawn.Count);
        foreach (var patch in _drawn)
        {
            if (resident.ContainsKey(patch.Key))
            {
                previous.Add(patch);
            }
        }

        var planned = plan.Patches;
        var handled = new bool[planned.Count];
        var previousUsed = new bool[previous.Count];
        var drawn = new List<TerrainLodPlannedPatch>(planned.Count);
        var fallbacks = 0;
        var pending = 0;
        _pinned.Clear();
        foreach (var patch in planned)
        {
            _pinned.Add(patch.Key);
            if (!resident.ContainsKey(patch.Key) && !isFailed(patch.Key))
            {
                pending++;
            }
        }

        // Split areas: a patch drawn last frame that strictly contains planned patches keeps the area until every one
        // of them is resident and the near terrain holds every covered cell of it that none of them draws.
        for (var q = 0; q < previous.Count; q++)
        {
            var outer = previous[q].Key;
            var inside = 0;
            var allResident = true;
            for (var i = 0; i < planned.Count; i++)
            {
                if (handled[i] || !StrictlyContains(outer, planned[i].Key))
                {
                    continue;
                }

                inside++;
                allResident &= resident.ContainsKey(planned[i].Key);
            }

            if (inside == 0)
            {
                continue;
            }

            var ready = allResident && NearTerrainHoldsCoveredCells(previous[q], plan, planned, isNearResident);
            previousUsed[q] = true;
            for (var i = 0; i < planned.Count; i++)
            {
                if (handled[i] || !StrictlyContains(outer, planned[i].Key))
                {
                    continue;
                }

                handled[i] = true;
                if (ready)
                {
                    drawn.Add(planned[i]);
                }
            }

            if (!ready)
            {
                drawn.Add(previous[q]);
                _pinned.Add(outer);
                fallbacks++;
            }
        }

        // Every other planned patch: drawn when resident, else replaced by last frame's patches inside it (a merge
        // area); with none, its area is empty.
        for (var i = 0; i < planned.Count; i++)
        {
            if (handled[i])
            {
                continue;
            }

            var patch = planned[i];
            if (resident.ContainsKey(patch.Key))
            {
                drawn.Add(patch);
                continue;
            }

            for (var q = 0; q < previous.Count; q++)
            {
                if (previousUsed[q] || !Contains(patch.Key, previous[q].Key))
                {
                    continue;
                }

                previousUsed[q] = true;
                drawn.Add(previous[q]);
                _pinned.Add(previous[q].Key);
                fallbacks++;
            }
        }

        // Last frame's patches that no planned patch overlaps: kept while the near terrain does not yet hold a covered
        // cell of them (the exit margin's mirror), else dropped. Nesting makes "overlaps" "contains or is contained".
        for (var q = 0; q < previous.Count; q++)
        {
            if (previousUsed[q] || OverlapsAny(previous[q].Key, planned) ||
                NearTerrainHoldsCoveredCells(previous[q], plan, planned, isNearResident))
            {
                continue;
            }

            previousUsed[q] = true;
            drawn.Add(previous[q]);
            _pinned.Add(previous[q].Key);
            fallbacks++;
        }

        drawn.Sort(static (a, b) => CompareKeys(a.Key, b.Key));
        _drawn.Clear();
        _drawn.AddRange(drawn);
        _plan = plan;
        PendingCount = pending;
        FallbackCount = fallbacks;
        Reach = DrawnReach(plan);
    }

    /// <summary>
    ///     True when a patch of the drawn set draws this cell: the cell lies in the BTD and inside a drawn patch's square
    ///     (a drawn patch draws every in-BTD cell it holds, folded or not, T6). The near terrain asks it for the cells of
    ///     its one-cell exit margin (revision 2 S2, revision 2a R2-M2); false for a cell of a planned patch still uploading
    ///     with nothing drawn over it, so the margin keeps drawing it.
    /// </summary>
    /// <param name="x">The cell X.</param>
    /// <param name="y">The cell Y.</param>
    /// <returns>True when the distant terrain draws the cell this frame.</returns>
    public bool DrawsCell(int x, int y)
    {
        if (_plan is null || !_plan.Extent.Contains(x, y))
        {
            return false;
        }

        foreach (var patch in _drawn)
        {
            var key = patch.Key;
            var side = key.CellsPerSide;
            if (x >= key.SwCellX && x < key.SwCellX + side && y >= key.SwCellY && y < key.SwCellY + side)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The drawn patches of one BTD level (for the HUD).</summary>
    /// <param name="btdLevel">A BTD level (1 to 4).</param>
    /// <returns>The count.</returns>
    public int DrawnCountAt(int btdLevel)
    {
        var count = 0;
        foreach (var patch in _drawn)
        {
            if (patch.Key.BtdLevel == btdLevel)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     The resident patches to evict, farthest patch center first, until the resident bytes are at or below
    ///     <paramref name="byteCap" />. Pinned patches (<see cref="Pinned" />) are never returned. Nothing is returned
    ///     before the first <see cref="Update" />.
    /// </summary>
    /// <param name="resident">The resident patches and their GPU bytes.</param>
    /// <param name="byteCap">The cap (the renderer passes <see cref="ResidentByteCap" />).</param>
    /// <param name="firstPinnedOverflow">
    ///     True only the first time, per <see cref="Reset" />, that the pinned patches alone stay above the cap after every
    ///     other resident patch is evicted; the renderer logs it then (R2-N4).
    /// </param>
    /// <returns>The patches to evict, in eviction order.</returns>
    public IReadOnlyList<TerrainLodPatchKey> SelectEvictions(IReadOnlyDictionary<TerrainLodPatchKey, long> resident,
        long byteCap, out bool firstPinnedOverflow)
    {
        ArgumentNullException.ThrowIfNull(resident);
        firstPinnedOverflow = false;
        if (_plan is null)
        {
            return [];
        }

        long total = 0;
        foreach (var bytes in resident.Values)
        {
            total += bytes;
        }

        if (total <= byteCap)
        {
            return [];
        }

        var plan = _plan;
        var candidates = new List<(TerrainLodPatchKey Key, double DistanceSquared)>();
        foreach (var key in resident.Keys)
        {
            if (!_pinned.Contains(key))
            {
                candidates.Add((key, DistanceSquared(plan, key)));
            }
        }

        candidates.Sort(static (a, b) =>
        {
            var byDistance = b.DistanceSquared.CompareTo(a.DistanceSquared);
            return byDistance != 0 ? byDistance : CompareKeys(a.Key, b.Key);
        });

        var evictions = new List<TerrainLodPatchKey>();
        foreach (var (key, _) in candidates)
        {
            if (total <= byteCap)
            {
                break;
            }

            evictions.Add(key);
            total -= resident[key];
        }

        if (total > byteCap && !_pinnedOverflowReported)
        {
            _pinnedOverflowReported = true;
            firstPinnedOverflow = true;
        }

        return evictions;
    }

    /// <summary>
    ///     The planned patches to start building now: not resident, not unavailable (building, built and waiting to
    ///     upload, or failed), nearest patch center first, as many as <see cref="MaxBuildsInFlight" /> less
    ///     <paramref name="inFlight" /> allows. Empty before the first <see cref="Update" />.
    /// </summary>
    /// <param name="resident">The resident patches.</param>
    /// <param name="isUnavailable">True for a patch that must not be started again.</param>
    /// <param name="inFlight">Builds running now.</param>
    /// <returns>The patches to start, nearest first.</returns>
    public IReadOnlyList<TerrainLodPatchKey> BuildOrder(IReadOnlyDictionary<TerrainLodPatchKey, long> resident,
        Func<TerrainLodPatchKey, bool> isUnavailable, int inFlight)
    {
        ArgumentNullException.ThrowIfNull(resident);
        ArgumentNullException.ThrowIfNull(isUnavailable);
        var slots = MaxBuildsInFlight - inFlight;
        if (_plan is null || slots <= 0)
        {
            return [];
        }

        var plan = _plan;
        var candidates = new List<(TerrainLodPatchKey Key, double DistanceSquared)>();
        foreach (var patch in plan.Patches)
        {
            if (!resident.ContainsKey(patch.Key) && !isUnavailable(patch.Key))
            {
                candidates.Add((patch.Key, DistanceSquared(plan, patch.Key)));
            }
        }

        candidates.Sort(static (a, b) =>
        {
            var byDistance = a.DistanceSquared.CompareTo(b.DistanceSquared);
            return byDistance != 0 ? byDistance : CompareKeys(a.Key, b.Key);
        });

        var starts = new List<TerrainLodPatchKey>(Math.Min(slots, candidates.Count));
        for (var i = 0; i < candidates.Count && starts.Count < slots; i++)
        {
            starts.Add(candidates[i].Key);
        }

        return starts;
    }

    /// <summary>True when <paramref name="inner" />'s square lies inside <paramref name="outer" />'s (equal included).</summary>
    private static bool Contains(TerrainLodPatchKey outer, TerrainLodPatchKey inner)
    {
        return inner.SwCellX >= outer.SwCellX &&
               (long)inner.SwCellX + inner.CellsPerSide <= (long)outer.SwCellX + outer.CellsPerSide &&
               inner.SwCellY >= outer.SwCellY &&
               (long)inner.SwCellY + inner.CellsPerSide <= (long)outer.SwCellY + outer.CellsPerSide;
    }

    /// <summary>True when <paramref name="inner" />'s square lies inside <paramref name="outer" />'s and is smaller.</summary>
    private static bool StrictlyContains(TerrainLodPatchKey outer, TerrainLodPatchKey inner)
    {
        return outer.CellsPerSide > inner.CellsPerSide && Contains(outer, inner);
    }

    /// <summary>True when a planned patch contains <paramref name="key" /> or lies inside it (nested squares overlap so).</summary>
    private static bool OverlapsAny(TerrainLodPatchKey key, IReadOnlyList<TerrainLodPlannedPatch> planned)
    {
        foreach (var patch in planned)
        {
            if (Contains(key, patch.Key) || Contains(patch.Key, key))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     True when the near terrain holds every covered in-BTD cell of <paramref name="area" /> that no planned patch
    ///     inside the area draws: the cells the area hands to the near terrain when it is dropped or split (the exit
    ///     margin's mirror, BMT's own). Cells that are not covered are ring cells, which the plan's patches draw.
    /// </summary>
    private static bool NearTerrainHoldsCoveredCells(TerrainLodPlannedPatch area, TerrainLodRingPlan plan,
        IReadOnlyList<TerrainLodPlannedPatch> planned, Func<int, int, bool> isNearResident)
    {
        foreach (var (x, y) in area.InBtdCells)
        {
            if (!plan.IsCovered(x, y) || isNearResident(x, y) || DrawnByPlannedInside(area.Key, planned, x, y))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    /// <summary>True when a planned patch lying inside <paramref name="area" /> holds the cell.</summary>
    private static bool DrawnByPlannedInside(TerrainLodPatchKey area, IReadOnlyList<TerrainLodPlannedPatch> planned,
        int x, int y)
    {
        foreach (var patch in planned)
        {
            var key = patch.Key;
            if (Contains(area, key) && x >= key.SwCellX && x < key.SwCellX + key.CellsPerSide && y >= key.SwCellY &&
                y < key.SwCellY + key.CellsPerSide)
            {
                return true;
            }
        }

        return false;
    }

    private static int CompareKeys(TerrainLodPatchKey a, TerrainLodPatchKey b)
    {
        var byLevel = a.BtdLevel.CompareTo(b.BtdLevel);
        if (byLevel != 0)
        {
            return byLevel;
        }

        var byRow = a.SwCellY.CompareTo(b.SwCellY);
        return byRow != 0 ? byRow : a.SwCellX.CompareTo(b.SwCellX);
    }

    /// <summary>The farthest corner of the drawn set from the plan's camera point, as the plan measures its own (T7).</summary>
    private float DrawnReach(TerrainLodRingPlan plan)
    {
        var reach = 0.0;
        foreach (var patch in _drawn)
        {
            var key = patch.Key;
            var west = key.SwCellX;
            var east = key.SwCellX + key.CellsPerSide;
            var south = key.SwCellY;
            var north = key.SwCellY + key.CellsPerSide;
            reach = Math.Max(reach, Math.Max(CornerDistance(plan, west, south), CornerDistance(plan, east, south)));
            reach = Math.Max(reach, Math.Max(CornerDistance(plan, west, north), CornerDistance(plan, east, north)));
        }

        return (float)reach;
    }

    private static double CornerDistance(TerrainLodRingPlan plan, int cornerX, int cornerY)
    {
        var dx = (double)cornerX * plan.CellSize - plan.Camera.X;
        var dy = (double)cornerY * plan.CellSize - plan.Camera.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
