using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     The frame the Van Buren maps are drawn in. The prototype's world is left-handed with Y up, so a plan with +X to
///     the right has +Z pointing UP the page: map x is world X and map y, which grows downward, is the negated world Z.
/// </summary>
/// <remarks>
///     The developers' own area map pictures (<c>_AM</c>) settle the direction. They are green exactly where the walk
///     grid holds 47, with the grid's rows taken from the bottom up: measured December 15, 2026 on the 29 levels whose
///     picture has the grid's size, the bottom-up reading wins on all 29 and is exact on 24.
/// </remarks>
internal static class VanBurenWorldFrame
{
    /// <summary>The unit's id; its length in meters is not measured.</summary>
    public const string Units = "van-buren.world-unit";

    /// <summary>The world's up direction.</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The world direction of growing map y.</summary>
    public static Vector3 VerticalAxis { get; } = new(0, 0, -1);

    /// <summary>The coordinate space of one level.</summary>
    /// <param name="entryId">The level's entry id.</param>
    /// <returns>The space.</returns>
    public static MapCoordinateSpace Coordinates(string entryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return new MapCoordinateSpace(entryId, null, Units, Vector3.Zero, Vector3.UnitX, VerticalAxis);
    }

    /// <summary>The map point of a world position.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The point.</returns>
    public static MapPoint ToMap(VanBurenVector3 position)
    {
        return new MapPoint(position.X, -(double)position.Z);
    }

    /// <summary>The map rectangle between two world corners.</summary>
    /// <param name="minimum">The lower corner.</param>
    /// <param name="maximum">The upper corner.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle Rectangle(Vector3 minimum, Vector3 maximum)
    {
        return new MapRectangle(minimum.X, -(double)maximum.Z, (double)maximum.X - minimum.X,
            (double)maximum.Z - minimum.Z);
    }
}
