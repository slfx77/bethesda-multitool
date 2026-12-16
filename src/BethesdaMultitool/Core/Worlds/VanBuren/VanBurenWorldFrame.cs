using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     The frames the Van Buren levels are drawn in. The prototype's world is left-handed with Y up. A plan with +X to
///     the right has +Z pointing UP the page: map x is stored X and map y, which grows downward, is the negated
///     stored Z. The 3D view is right-handed with Z up: a scene point is (stored X, stored Z, stored Y). The map's
///     coordinates and the 3D view's are the same space, so a place found in one is found in the other.
/// </summary>
/// <remarks>
///     <para>
///         The developers' own area map pictures (<c>_AM</c>) settle the plan's direction. They are green exactly where
///         the walk grid holds 47, with the grid's rows taken from the bottom up: measured December 15, 2026 on the 29
///         levels whose picture has the grid's size, the bottom-up reading wins on all 29 and is exact on 24.
///     </para>
///     <para>
///         The unit is taken as one foot: the human male model (<c>HumMNor.b3d</c>) stands from 0.04 to 6.09 units.
///     </para>
/// </remarks>
internal static class VanBurenWorldFrame
{
    /// <summary>The unit's id.</summary>
    public const string Units = "van-buren.world-unit";

    /// <summary>A unit's length, see the remarks.</summary>
    public const double MetersPerUnit = 0.3048;

    /// <summary>The up direction of the stored world, which the top view projects along.</summary>
    public static Vector3 StoredUp => Vector3.UnitY;

    /// <summary>The up direction of the 3D view and of the coordinates it shares with the map.</summary>
    public static Vector3 WorldUp => Vector3.UnitZ;

    /// <summary>The 3D direction of growing map y.</summary>
    public static Vector3 VerticalAxis { get; } = new(0, -1, 0);

    /// <summary>The units of the 3D documents.</summary>
    public static SceneUnits DocumentUnits { get; } = new(MetersPerUnit, SceneValueProvenance.Assumed,
        "One foot: the human male model HumMNor.b3d stands 6.05 units tall.");

    /// <summary>How the 3D documents' axes come from the stored ones.</summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.RightHanded,
        true, SceneValueProvenance.ReverseEngineered,
        "Stored left-handed with Y up; Y and Z are exchanged.", Vector3.UnitX);

    /// <summary>The coordinate space a level's map and its 3D view share.</summary>
    /// <param name="entryId">The level's entry id.</param>
    /// <returns>The space.</returns>
    public static MapCoordinateSpace Coordinates(string entryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return new MapCoordinateSpace(entryId, null, Units, Vector3.Zero, Vector3.UnitX, VerticalAxis);
    }

    /// <summary>The same map over stored positions, which the top view draws from.</summary>
    /// <param name="entryId">The level's entry id.</param>
    /// <returns>The space.</returns>
    public static MapCoordinateSpace StoredCoordinates(string entryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return new MapCoordinateSpace(entryId, null, Units, Vector3.Zero, Vector3.UnitX, -Vector3.UnitZ);
    }

    /// <summary>A stored position or direction in the 3D view.</summary>
    /// <param name="stored">The stored vector.</param>
    /// <returns>The vector.</returns>
    public static Vector3 ToScene(Vector3 stored)
    {
        return new Vector3(stored.X, stored.Z, stored.Y);
    }

    /// <summary>The map point of a stored position.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The point.</returns>
    public static MapPoint ToMap(VanBurenVector3 position)
    {
        return new MapPoint(position.X, -(double)position.Z);
    }

    /// <summary>The map rectangle between two stored corners.</summary>
    /// <param name="minimum">The lower corner.</param>
    /// <param name="maximum">The upper corner.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle Rectangle(Vector3 minimum, Vector3 maximum)
    {
        return new MapRectangle(minimum.X, -(double)maximum.Z, (double)maximum.X - minimum.X,
            (double)maximum.Z - minimum.Z);
    }
}
