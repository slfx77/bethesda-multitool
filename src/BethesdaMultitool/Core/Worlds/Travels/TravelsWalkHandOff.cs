using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     One map of a scene as its walk joins it: the map's cell (0, 0) at scene layout cell (OriginX, OriginY), and its
///     walls' grid, whose size is the map's.
/// </summary>
/// <remarks>
///     Not <see cref="TravelsSnapshotPart" />, which carries the same place and grid plus the art's eye height and
///     background picture: the doorway hand-off table (<see cref="TravelsHandOffTable" />) does not depend on the art.
/// </remarks>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="OriginX">The scene layout column of the map's cell (0, 0).</param>
/// <param name="OriginY">The scene layout row of the map's cell (0, 0).</param>
/// <param name="Grid">The map's walls' grid.</param>
internal readonly record struct TravelsWalkedPart(int MapId, int OriginX, int OriginY, TravelsInteriorGrid Grid);

/// <summary>
///     A neighbor the shown map's scene walks, with the maps of the neighbor's OWN scene in that scene's frame (layout
///     cells): <c>OwnScene[0]</c> is the neighbor at its layout place
///     (<see cref="TravelsSceneNeighbor.LayoutOriginX" />, <see cref="TravelsSceneNeighbor.LayoutOriginY" />), then
///     the maps its own scene shows beyond its passages, each at its step-rule place.
/// </summary>
/// <param name="Neighbor">The neighbor as the shown map's scene places it.</param>
/// <param name="OwnScene">The maps of the neighbor's own scene, the neighbor first.</param>
internal sealed record TravelsHandOffNeighbor(TravelsSceneNeighbor Neighbor, IReadOnlyList<TravelsWalkedPart> OwnScene);

/// <summary>
///     A doorway hand-off: the map whose entry to open, and how far the camera moves into its scene's frame.
/// </summary>
/// <remarks>
///     The entry is a method (<see cref="EntryId" />), not a property: a record's printed form reads every public
///     property, and the default value's map 0 names no entry (<see cref="TravelsWorldIds.Map" /> refuses it), so a
///     property would make <c>default(TravelsHandOff).ToString()</c>, a debugger's display or an assertion's message
///     throw.
/// </remarks>
/// <param name="MapId">The map entered.</param>
/// <param name="Translation">
///     The move of the camera's eye and pivot from the scene left into the entered map's own scene (design d20 D25).
/// </param>
internal readonly record struct TravelsHandOff(int MapId, Vector3 Translation)
{
    /// <summary>
    ///     The entry the hand-off opens: the entered map's identity (<see cref="TravelsWorldIds.Map" />).
    /// </summary>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The map id is below 1 (the default value's).</exception>
    public string EntryId()
    {
        return TravelsWorldIds.Map(MapId);
    }
}

/// <summary>
///     One walked neighbor of a scene as the doorway hand-off reads it (design d20 D25): where the scene places it, the
///     move into its own scene's frame, which of its cells hand off, and which scene positions around it its own scene
///     walks. Immutable.
/// </summary>
internal sealed class TravelsHandOffTarget
{
    private readonly bool[] _triggers;
    private readonly bool[] _walked;

    /// <summary>Takes a target's place and bits (see <see cref="TravelsHandOffTable.Build" />).</summary>
    /// <param name="mapId">The neighbor's map id.</param>
    /// <param name="originX">The scene layout column of its cell (0, 0), by the step rule.</param>
    /// <param name="originY">The scene layout row of its cell (0, 0), by the step rule.</param>
    /// <param name="size">Its cells along each side.</param>
    /// <param name="translation">The move into its own scene's frame.</param>
    /// <param name="triggers">One bit per cell, byte <c>size * x + y</c> being cell (x, y).</param>
    /// <param name="walked">
    ///     One bit per position of the window from (originX - 1, originY - 1) to (originX + size, originY + size),
    ///     byte <c>(size + 2) * i + j</c> being position (originX - 1 + i, originY - 1 + j).
    /// </param>
    internal TravelsHandOffTarget(int mapId, int originX, int originY, int size, Vector3 translation, bool[] triggers,
        bool[] walked)
    {
        MapId = mapId;
        OriginX = originX;
        OriginY = originY;
        Size = size;
        Translation = translation;
        _triggers = triggers;
        _walked = walked;
        var count = 0;
        foreach (var trigger in triggers)
        {
            if (trigger)
            {
                count++;
            }
        }

        TriggerCount = count;
    }

    /// <summary>The neighbor's map id.</summary>
    public int MapId { get; }

    /// <summary>
    ///     The scene layout column of its cell (0, 0), by the step rule (<see cref="TravelsSceneNeighbor.OriginX" />).
    /// </summary>
    public int OriginX { get; }

    /// <summary>
    ///     The scene layout row of its cell (0, 0), by the step rule (<see cref="TravelsSceneNeighbor.OriginY" />).
    /// </summary>
    public int OriginY { get; }

    /// <summary>Its cells along each side.</summary>
    public int Size { get; }

    /// <summary>
    ///     How far the camera's eye and pivot move into the neighbor's own scene: 144 x (layout place - step-rule
    ///     place) per axis, (0, 0, -1,152) across the hub's north edge, zero between flush dungeons (design d20 D25).
    /// </summary>
    public Vector3 Translation { get; }

    /// <summary>The number of its cells that hand off.</summary>
    public int TriggerCount { get; }

    /// <summary>
    ///     Whether an eye in a cell of the neighbor hands off there (see <see cref="TravelsHandOffTable.Build" />).
    /// </summary>
    /// <param name="x">The neighbor's own column, any value.</param>
    /// <param name="y">The neighbor's own row, any value.</param>
    /// <returns>False outside its cells.</returns>
    public bool IsTrigger(int x, int y)
    {
        return x >= 0 && y >= 0 && x < Size && y < Size && _triggers[(long)Size * x + y];
    }

    /// <summary>
    ///     Whether the neighbor's own scene walks a position of the shown scene (layout cells), read in the window one
    ///     cell around the neighbor's square.
    /// </summary>
    /// <param name="u">The scene layout column.</param>
    /// <param name="v">The scene layout row.</param>
    /// <returns>
    ///     False outside the window, from (OriginX - 1, OriginY - 1) to (OriginX + Size, OriginY + Size).
    /// </returns>
    public bool IsWalked(int u, int v)
    {
        return WalkedAt(u, v);
    }

    /// <summary><see cref="IsWalked" /> for a whole-numbered position held as a double (no overflow).</summary>
    /// <param name="u">The scene layout column, a whole number.</param>
    /// <param name="v">The scene layout row, a whole number.</param>
    /// <returns>False outside the window.</returns>
    internal bool WalkedAt(double u, double v)
    {
        var column = u - ((double)OriginX - 1);
        var row = v - ((double)OriginY - 1);
        var span = Size + 2;
        if (!(column >= 0 && row >= 0 && column < span && row < span))
        {
            return false;
        }

        return _walked[(long)span * (long)column + (long)row];
    }
}

/// <summary>
///     The doorway hand-off table of a Stormhold or Dawnstar map's scene (design d20 D25, D28): for each neighbor the
///     scene walks, the cells where the walk hands off to the neighbor's own scene, built off the UI thread with the
///     scene's snapshot and read on the UI thread with no lock.
/// </summary>
/// <remarks>
///     <para>
///         <b>Walked cells.</b> In a scene, a position (a layout cell) is walked when exactly one of the scene's maps
///         covers it by its square (rock or not, so a hub corner square two maps cover is walked by neither, as the
///         collision refuses it: <see cref="TravelsJoinedCollision" />) and that map's cell there has no rock bit
///         (people, monsters and the special cell are walked, as the 3D walk's rule: design d20 D17). A walked cell is
///         the triple of the position, the map and the map's own cell.
///     </para>
///     <para>
///         <b>Triggers.</b> The shown scene's walked cells are compared with each neighbor's own scene's, moved into
///         the shown scene's frame by the neighbor's step-rule place less its layout place. A position where the
///         neighbor's own scene walks a triple the shown scene does not (by map AND cell, never by position alone: a
///         one-way neighbor's own scene may put another map where the shown scene puts the shown map) lies where the
///         neighbor's own scene goes on and this one does not. A cell of the neighbor that only it covers in the shown
///         scene is a trigger when its 3 x 3 block of positions holds such a position: the eye nearing a passage of
///         the neighbor that leads where this scene does not walk. So the walk hands off lazily, near the onward
///         doorway, and a back-step into a map the entered scene shows as this one did gives nothing (hysteresis by
///         construction, D25).
///     </para>
///     <para>
///         <b>Walked bits.</b> Per target, one bit for each position of the window one cell around its square: whether
///         the neighbor's own scene walks it. <see cref="TravelsWalkHandOff.Next" /> reads them under the four corners
///         of the walker's body (D25's body guard), so the hand-off waits until the body stands only where the
///         entered scene walks. The window holds every bit the guard reads (a body is 24 units from its eye, a cell
///         144) and is no larger than 37 x 37 bits.
///     </para>
///     <para>
///         <b>Cost.</b> At most five maps of 35 x 35 cells a scene: one walked set for the shown scene, one per walked
///         neighbor, and one <see cref="TravelsSceneNeighbors.Find" /> per walked neighbor
///         (<see cref="ForScene" />), under the source's gate inside its scene load (D28).
///     </para>
/// </remarks>
internal sealed class TravelsHandOffTable
{
    private readonly TravelsHandOffTarget[] _targets;

    private TravelsHandOffTable(TravelsHandOffTarget[] targets)
    {
        _targets = targets;
        Targets = Array.AsReadOnly(targets);
    }

    /// <summary>The table of a scene with no walked neighbor: no target.</summary>
    public static TravelsHandOffTable Empty { get; } = new(Array.Empty<TravelsHandOffTarget>());

    /// <summary>
    ///     The targets, one per walked neighbor, in the order the neighbors were given (the scene's edge order).
    /// </summary>
    public IReadOnlyList<TravelsHandOffTarget> Targets { get; }

    /// <summary>Builds the table of a scene (see the type remarks).</summary>
    /// <param name="scene">The shown scene's maps in its frame, the shown map first.</param>
    /// <param name="neighbors">Each walked neighbor with its own scene, in the scene's edge order.</param>
    /// <returns>The table, one target per neighbor.</returns>
    /// <exception cref="ArgumentNullException">
    ///     A list, a neighbor, its record or its own scene, or a grid is null.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     The scene is empty; a neighbor's own scene is empty or does not start with the neighbor at its layout place
    ///     with a grid of its size; or the scene holds no map at the neighbor's step-rule place with a grid of its
    ///     size.
    /// </exception>
    public static TravelsHandOffTable Build(IReadOnlyList<TravelsWalkedPart> scene,
        IReadOnlyList<TravelsHandOffNeighbor> neighbors)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(neighbors);
        var shown = Copy(scene, nameof(scene));
        if (shown.Length == 0)
        {
            throw new ArgumentException("A scene holds at least the shown map.", nameof(scene));
        }

        var owns = new TravelsWalkedPart[neighbors.Count][];
        for (var index = 0; index < neighbors.Count; index++)
        {
            var entry = neighbors[index];
            ArgumentNullException.ThrowIfNull(entry, nameof(neighbors));
            ArgumentNullException.ThrowIfNull(entry.Neighbor, nameof(neighbors));
            ArgumentNullException.ThrowIfNull(entry.OwnScene, nameof(neighbors));
            var neighbor = entry.Neighbor;
            var own = Copy(entry.OwnScene, nameof(neighbors));
            if (own.Length == 0 || own[0].MapId != neighbor.MapId || own[0].OriginX != neighbor.LayoutOriginX ||
                own[0].OriginY != neighbor.LayoutOriginY || own[0].Grid.Size != neighbor.Size)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {neighbor.MapId}'s own scene must start with map {neighbor.MapId} at its layout place " +
                    $"({neighbor.LayoutOriginX}, {neighbor.LayoutOriginY}) with a grid of {neighbor.Size} cells " +
                    $"a side."), nameof(neighbors));
            }

            if (!Holds(shown, neighbor))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"The scene holds no map {neighbor.MapId} at ({neighbor.OriginX}, {neighbor.OriginY}) with a " +
                    $"grid of {neighbor.Size} cells a side."), nameof(neighbors));
            }

            owns[index] = own;
        }

        var walkedShown = WalkedCells(shown, 0, 0);
        var targets = new TravelsHandOffTarget[owns.Length];
        for (var index = 0; index < owns.Length; index++)
        {
            targets[index] = Target(shown, walkedShown, neighbors[index].Neighbor, owns[index]);
        }

        return new TravelsHandOffTable(targets);
    }

    /// <summary>
    ///     The table of a map's scene from what the source holds (design d20 D28): the shown map and the scene's parts,
    ///     and, for each part, the maps its own scene shows (<see cref="TravelsSceneNeighbors.Find" /> over the part's
    ///     grid and the engine's cell sampler, as the source finds the shown map's), each with its grid.
    /// </summary>
    /// <param name="placed">The shown map, placed in the layout.</param>
    /// <param name="grid">The shown map's walls' grid.</param>
    /// <param name="parts">The scene's parts, in edge order.</param>
    /// <param name="layout">The placed layout.</param>
    /// <param name="gridOf">A map's walls' grid by id.</param>
    /// <param name="sampler">The engine's cell sampler over every map.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentNullException">An argument or a part is null.</exception>
    /// <exception cref="ArgumentException">The layout does not place a part's map.</exception>
    public static TravelsHandOffTable ForScene(TravelsPlacedMap placed, TravelsInteriorGrid grid,
        IReadOnlyList<TravelsScenePart> parts, TravelsDungeonLayout layout, Func<int, TravelsInteriorGrid> gridOf,
        TravelsCellSampler sampler)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(gridOf);
        ArgumentNullException.ThrowIfNull(sampler);
        var scene = new List<TravelsWalkedPart>(parts.Count + 1)
        {
            new(placed.Id, placed.OriginX, placed.OriginY, grid)
        };
        foreach (var part in parts)
        {
            ArgumentNullException.ThrowIfNull(part, nameof(parts));
            scene.Add(new TravelsWalkedPart(part.Neighbor.MapId, part.Neighbor.OriginX, part.Neighbor.OriginY,
                part.Grid));
        }

        var neighbors = new List<TravelsHandOffNeighbor>(parts.Count);
        foreach (var part in parts)
        {
            if (layout.Map(part.Neighbor.MapId) is not { } beyond)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"The layout does not place map {part.Neighbor.MapId}."), nameof(parts));
            }

            var id = beyond.Id;
            var own = new List<TravelsWalkedPart> { new(id, beyond.OriginX, beyond.OriginY, part.Grid) };
            foreach (var onward in TravelsSceneNeighbors.Find(beyond, part.Grid, layout,
                         (x, y) => sampler.Sample(id, x, y)))
            {
                own.Add(new TravelsWalkedPart(onward.MapId, onward.OriginX, onward.OriginY, gridOf(onward.MapId)));
            }

            neighbors.Add(new TravelsHandOffNeighbor(part.Neighbor, own.AsReadOnly()));
        }

        return Build(scene, neighbors);
    }

    /// <summary>
    ///     The target whose cell holds a scene position and hands off there: the first whose square holds it and whose
    ///     <see cref="TravelsHandOffTarget.IsTrigger" /> is true for it; compared in double, so a far eye never
    ///     overflows. Allocates nothing.
    /// </summary>
    /// <param name="u">The scene layout column, a whole number.</param>
    /// <param name="v">The scene layout row, a whole number.</param>
    /// <returns>The target, or null.</returns>
    public TravelsHandOffTarget? TriggerAt(double u, double v)
    {
        for (var index = 0; index < _targets.Length; index++)
        {
            var target = _targets[index];
            if (u >= target.OriginX && u < (double)target.OriginX + target.Size && v >= target.OriginY &&
                v < (double)target.OriginY + target.Size &&
                target.IsTrigger((int)(u - target.OriginX), (int)(v - target.OriginY)))
            {
                return target;
            }
        }

        return null;
    }

    /// <summary>
    ///     A neighbor's target: its trigger cells and walked bits against the shown scene's walked cells.
    /// </summary>
    private static TravelsHandOffTarget Target(TravelsWalkedPart[] shown,
        Dictionary<(long U, long V), (int MapId, int X, int Y)> walkedShown, TravelsSceneNeighbor neighbor,
        TravelsWalkedPart[] own)
    {
        // The neighbor's own scene in the shown scene's frame: moved by its step-rule place less its layout place.
        var walkedOwn = WalkedCells(own, (long)neighbor.OriginX - neighbor.LayoutOriginX,
            (long)neighbor.OriginY - neighbor.LayoutOriginY);

        // Where the neighbor's own scene walks what this one does not, compared by map and cell (design d20 D25).
        var difference = new HashSet<(long U, long V)>();
        foreach (var (position, cell) in walkedOwn)
        {
            if (!walkedShown.TryGetValue(position, out var held) || held != cell)
            {
                difference.Add(position);
            }
        }

        var size = neighbor.Size;
        var triggers = new bool[size * size];
        if (difference.Count > 0)
        {
            for (var x = 0; x < size; x++)
            {
                for (var y = 0; y < size; y++)
                {
                    var u = (long)neighbor.OriginX + x;
                    var v = (long)neighbor.OriginY + y;
                    triggers[size * x + y] = Cover(shown, u, v) == 1 && NearDifference(difference, u, v);
                }
            }
        }

        var span = size + 2;
        var walked = new bool[span * span];
        for (var i = 0; i < span; i++)
        {
            for (var j = 0; j < span; j++)
            {
                walked[span * i + j] = walkedOwn.ContainsKey(((long)neighbor.OriginX - 1 + i,
                    (long)neighbor.OriginY - 1 + j));
            }
        }

        var translation = new Vector3(
            (float)((long)TravelsSceneUnits.CellUnits * ((long)neighbor.LayoutOriginX - neighbor.OriginX)), 0f,
            (float)((long)TravelsSceneUnits.CellUnits * ((long)neighbor.LayoutOriginY - neighbor.OriginY)));
        return new TravelsHandOffTarget(neighbor.MapId, neighbor.OriginX, neighbor.OriginY, size, translation,
            triggers, walked);
    }

    /// <summary>
    ///     The walked cells of a scene's maps (see the type remarks), keyed by position moved by (dx, dy): each
    ///     position one map alone covers, whose cell there has no rock bit, with that map and cell.
    /// </summary>
    private static Dictionary<(long U, long V), (int MapId, int X, int Y)> WalkedCells(TravelsWalkedPart[] parts,
        long dx, long dy)
    {
        var walked = new Dictionary<(long U, long V), (int MapId, int X, int Y)>();
        foreach (var part in parts)
        {
            var grid = part.Grid;
            for (var x = 0; x < grid.Size; x++)
            {
                for (var y = 0; y < grid.Size; y++)
                {
                    var u = (long)part.OriginX + x;
                    var v = (long)part.OriginY + y;
                    if ((grid[x, y] & TravelsCellBits.Rock) == 0 && Cover(parts, u, v) == 1)
                    {
                        walked[(u + dx, v + dy)] = (part.MapId, x, y);
                    }
                }
            }
        }

        return walked;
    }

    /// <summary>The number of a scene's maps whose square holds a position (by bounds, rock or not).</summary>
    private static int Cover(TravelsWalkedPart[] parts, long u, long v)
    {
        var count = 0;
        foreach (var part in parts)
        {
            if (u >= part.OriginX && u < (long)part.OriginX + part.Grid.Size && v >= part.OriginY &&
                v < (long)part.OriginY + part.Grid.Size)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Whether the 3 x 3 block of positions around a position holds one of a set.</summary>
    private static bool NearDifference(HashSet<(long U, long V)> difference, long u, long v)
    {
        for (var i = -1; i <= 1; i++)
        {
            for (var j = -1; j <= 1; j++)
            {
                if (difference.Contains((u + i, v + j)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether the scene holds a map at a neighbor's step-rule place with a grid of its size.</summary>
    private static bool Holds(TravelsWalkedPart[] scene, TravelsSceneNeighbor neighbor)
    {
        foreach (var part in scene)
        {
            if (part.MapId == neighbor.MapId && part.OriginX == neighbor.OriginX && part.OriginY == neighbor.OriginY &&
                part.Grid.Size == neighbor.Size)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A copy of a list of maps, each with its grid.</summary>
    private static TravelsWalkedPart[] Copy(IReadOnlyList<TravelsWalkedPart> parts, string name)
    {
        var copy = new TravelsWalkedPart[parts.Count];
        for (var index = 0; index < copy.Length; index++)
        {
            var part = parts[index];
            ArgumentNullException.ThrowIfNull(part.Grid, name);
            copy[index] = part;
        }

        return copy;
    }
}

/// <summary>
///     The doorway hand-off planner of the free 3D walk (design d20 D25; the owner's "wall (but not door) collision in
///     walk mode", 2026-11-30): on each camera move, which map's entry to open so that the walk goes on through a
///     doorway past the scene's own ring, read from the presented scene's table (<see cref="TravelsHandOffTable" />).
///     Not thread-safe: the UI thread's, one per source.
/// </summary>
/// <remarks>
///     <para>
///         <b>When.</b> In Walk mode only (a flight across many maps would open each one, and Fly has no collision),
///         while Original Art is not shown (its walk opens entries itself) and while no hand-off or carry is pending
///         (one at a time). The eye's layout cell is read as <see cref="TravelsScreenPlaces.Locate" /> reads it,
///         floor(eye / 144) per axis in double; it must be a trigger cell of a target, and the four corners of the
///         walker's body (<see cref="TravelsGridCollision.BodyRadius" /> out, computed in float as the collision
///         computes them) must each lie on a position the target's own scene walks, else the planner waits for a later
///         move (the body guard: a body handed off half inside the map left could start inside rock in the entered
///         scene).
///     </para>
///     <para>
///         <b>A failed hand-off</b> (<see cref="Failed" />) silences its map until the eye has left that map's trigger
///         cells once, so a map whose scene does not show is not reloaded in a loop.
///     </para>
///     <para>
///         <b>An instance</b>, not a static rule (a stated choice; D25 writes <c>TravelsWalkHandOff.Next</c> as if
///         static): the failure's silence must survive the presentation change from the map left to the failed map
///         and back. <see cref="Next" /> allocates nothing.
///     </para>
/// </remarks>
internal sealed class TravelsWalkHandOff
{
    private int? _suppressed;

    /// <summary>The hand-off a camera move asks for now (see the type remarks), or null.</summary>
    /// <param name="table">The presented scene's table, or null when none is known.</param>
    /// <param name="eye">The camera's eye in world units.</param>
    /// <param name="walking">Whether the 3D view is shown and its camera walks.</param>
    /// <param name="coverShown">Whether Original Art is shown.</param>
    /// <param name="busy">Whether a hand-off or a carry is pending.</param>
    /// <returns>The map to open and the camera's move into its scene, or null.</returns>
    public TravelsHandOff? Next(TravelsHandOffTable? table, Vector3 eye, bool walking, bool coverShown, bool busy)
    {
        if (table is null || !float.IsFinite(eye.X) || !float.IsFinite(eye.Z))
        {
            return null;
        }

        var target = table.TriggerAt(Math.Floor((double)eye.X / TravelsSceneUnits.CellUnits),
            Math.Floor((double)eye.Z / TravelsSceneUnits.CellUnits));

        // The eye has left the silenced map's trigger cells: it may hand off there again (D25's failure rule).
        if (_suppressed is { } silenced && (target is null || target.MapId != silenced))
        {
            _suppressed = null;
        }

        if (!walking || coverShown || busy || target is null || target.MapId == _suppressed)
        {
            return null;
        }

        // The body guard: each corner of the body on a position the entered map's own scene walks.
        var radius = TravelsGridCollision.BodyRadius;
        var west = eye.X - radius;
        var east = eye.X + radius;
        var north = eye.Z - radius;
        var south = eye.Z + radius;
        if (!Walked(target, west, north) || !Walked(target, east, north) || !Walked(target, west, south) ||
            !Walked(target, east, south))
        {
            return null;
        }

        return new TravelsHandOff(target.MapId, target.Translation);
    }

    /// <summary>
    ///     Silences a map after its hand-off failed, until the eye has left its trigger cells once (a later failure
    ///     replaces it: one map at a time).
    /// </summary>
    /// <param name="mapId">The map whose scene did not show.</param>
    public void Failed(int mapId)
    {
        _suppressed = mapId;
    }

    /// <summary>Whether a target's own scene walks the position under a world point.</summary>
    private static bool Walked(TravelsHandOffTarget target, float x, float z)
    {
        return target.WalkedAt(Math.Floor((double)x / TravelsSceneUnits.CellUnits),
            Math.Floor((double)z / TravelsSceneUnits.CellUnits));
    }
}
