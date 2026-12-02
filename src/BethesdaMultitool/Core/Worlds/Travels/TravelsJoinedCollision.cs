using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The walk collision of a Stormhold or Dawnstar map's scene with the maps beyond its passages: the grids of the
///     shown map and of each map shown beyond a passage, flush where the game's step joins them, so the walk crosses an
///     edge where the step does.
/// </summary>
/// <remarks>
///     <para>
///         <b>Parts.</b> Each part is one map's <see cref="TravelsGridCollision" /> at its scene instance's
///         world place. A world point belongs to the parts whose bounds hold it, half open as a cell is (the minimum
///         included, the maximum not); the shown map is part 0. In a dungeon's scene no two parts overlap (its
///         neighbors stand on different edges, and a hub neighbor spans 19 cells inside the 35-cell edge); in the hub's
///         scene two neighbors on neighboring edges cover the same 8 x 8 cells at a corner, and a point two parts hold
///         is no place to stand (design d20 D17), so the walk never stands where the parts disagree. The ground and the
///         ceiling come from the first part that holds the eye (<see cref="PartAt" />).
///     </para>
///     <para>
///         <b>Rules.</b> A body stands clear when each corner of its square
///         (<see cref="TravelsGridCollision.BodyRadius" /> out) lies in exactly one part, whose cell there is walkable
///         (the committed rule of each grid, per corner); the ground and the ceiling are those of the first part under
///         the eye; a move is taken whole, else along X, else along Z, else not at all (Arena's axis-separated slide,
///         as each grid's own). A cell of a neighbor beyond its edge facing the map shown is entered exactly where the
///         game's step enters it (S5 2.1), and nothing teleports. The corner squares are cells of the neighbors beside
///         the hub's corners; the doorway hand-off (<c>TravelsWalkHandOff</c>, design d20 D25) opens the neighbor's own
///         scene, which has no overlap, before the body meets the refusal. Written from the clean-room specification of
///         the games' movement (TRAVELS-3D S5), itself read from the games' classes with <c>javap</c> as a behavior
///         oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsJoinedCollision : ICameraCollisionProvider
{
    private readonly TravelsGridCollision[] _parts;

    /// <summary>Takes the parts, the shown map first.</summary>
    /// <param name="parts">The shown map's collision, then each walked neighbor's.</param>
    /// <exception cref="ArgumentNullException">The list or a part is null.</exception>
    /// <exception cref="ArgumentException">The list is empty.</exception>
    public TravelsJoinedCollision(IReadOnlyList<TravelsGridCollision> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            throw new ArgumentException("A joined collision holds at least the shown map.", nameof(parts));
        }

        var copy = new TravelsGridCollision[parts.Count];
        for (var index = 0; index < parts.Count; index++)
        {
            ArgumentNullException.ThrowIfNull(parts[index], nameof(parts));
            copy[index] = parts[index];
        }

        var bounds = copy[0].Bounds;
        for (var index = 1; index < copy.Length; index++)
        {
            bounds = Union(bounds, copy[index].Bounds);
        }

        _parts = copy;
        Parts = Array.AsReadOnly(copy);
        Bounds = bounds;
    }

    /// <summary>The parts, the shown map first.</summary>
    public IReadOnlyList<TravelsGridCollision> Parts { get; }

    /// <summary>The union of the parts' bounds.</summary>
    public Bounds3 Bounds { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => true;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <summary>
    ///     The first part whose bounds hold a world point on the ground plane (half open), or null; the ground and the
    ///     ceiling read it. Where two parts hold the point the body stands nowhere (<see cref="IsClear" />).
    /// </summary>
    /// <param name="x">The world X.</param>
    /// <param name="z">The world Z.</param>
    /// <returns>The part, or null outside every part.</returns>
    public TravelsGridCollision? PartAt(float x, float z)
    {
        foreach (var part in _parts)
        {
            if (Holds(part, x, z))
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>Whether a body centered at a world point stands in walkable cells only.</summary>
    /// <param name="x">The world X.</param>
    /// <param name="z">The world Z.</param>
    /// <returns>
    ///     True when each of the four corners of the body's square lies in exactly one part, whose cell there is
    ///     walkable.
    /// </returns>
    public bool IsClear(float x, float z)
    {
        var radius = TravelsGridCollision.BodyRadius;
        return IsWalkableAt(x - radius, z - radius) && IsWalkableAt(x + radius, z - radius) &&
               IsWalkableAt(x - radius, z + radius) && IsWalkableAt(x + radius, z + radius);
    }

    /// <inheritdoc />
    public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return PartAt(eye.X, eye.Z)?.SampleGround(eye, worldUp, cancellationToken);
    }

    /// <inheritdoc />
    public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return PartAt(eye.X, eye.Z)?.SampleCeiling(eye, worldUp, cancellationToken);
    }

    /// <inheritdoc />
    public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var move = new Vector3(requestedDisplacement.X, 0f, requestedDisplacement.Z);
        if (IsClear(eye.X + move.X, eye.Z + move.Z))
        {
            return move;
        }

        if (IsClear(eye.X + move.X, eye.Z))
        {
            return new Vector3(move.X, 0f, 0f);
        }

        if (IsClear(eye.X, eye.Z + move.Z))
        {
            return new Vector3(0f, 0f, move.Z);
        }

        return Vector3.Zero;
    }

    /// <summary>The smallest bounds that hold two bounds.</summary>
    /// <param name="first">The first bounds.</param>
    /// <param name="second">The second bounds.</param>
    /// <returns>The union.</returns>
    /// <exception cref="ArgumentNullException">A bounds is null.</exception>
    public static Bounds3 Union(Bounds3 first, Bounds3 second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return new Bounds3(Vector3.Min(first.Minimum, second.Minimum), Vector3.Max(first.Maximum, second.Maximum));
    }

    /// <summary>Whether a part's bounds hold a world point on the ground plane, half open as a cell is.</summary>
    /// <param name="part">The part.</param>
    /// <param name="x">The world X.</param>
    /// <param name="z">The world Z.</param>
    /// <returns>True for a point from the minimum (included) to the maximum (not) on X and on Z.</returns>
    private static bool Holds(TravelsGridCollision part, float x, float z)
    {
        var minimum = part.Bounds.Minimum;
        var maximum = part.Bounds.Maximum;
        return x >= minimum.X && x < maximum.X && z >= minimum.Z && z < maximum.Z;
    }

    /// <summary>
    ///     Whether the cell under a world point is walkable: exactly one part holds the point, and that part's cell
    ///     there is walkable (design d20 D17: a point two joined parts hold is no place to stand).
    /// </summary>
    /// <param name="x">The world X.</param>
    /// <param name="z">The world Z.</param>
    /// <returns>False outside every part and where two or more parts hold the point.</returns>
    private bool IsWalkableAt(float x, float z)
    {
        TravelsGridCollision? holder = null;
        foreach (var part in _parts)
        {
            if (!Holds(part, x, z))
            {
                continue;
            }

            if (holder is not null)
            {
                return false;
            }

            holder = part;
        }

        if (holder is null)
        {
            return false;
        }

        var column = (int)MathF.Floor((x - holder.Origin.X) / TravelsSceneUnits.CellUnits);
        var row = (int)MathF.Floor((z - holder.Origin.Z) / TravelsSceneUnits.CellUnits);
        return holder.IsWalkable(column, row);
    }
}
