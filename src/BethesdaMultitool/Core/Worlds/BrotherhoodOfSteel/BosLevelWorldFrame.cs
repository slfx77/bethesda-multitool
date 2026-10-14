using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The frame of a Brotherhood of Steel level's scene document: the scene reader's own (<c>bmt.bos.level</c>,
///     <see cref="BosLevelSceneUnits" />), so the one composed instance is placed with the identity transform.
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> The stored frame as the scene reader writes it: world units (element vertices divided by 4,
///         placements and ground heights as stored, spec 5.1, 14.1 and 12), +Z up, right-handed with x East and y North by
///         the game's own compass (spec 16, V-HAND). The ground tables (<c>BosGroundFloorSearch</c>, <c>BosGroundSweep</c>)
///         and the placement list use these same numbers, so the collision and the start pose need no conversion.
///     </para>
///     <para>
///         <b>Map.</b> No level offers a 2D map yet (the PS2 automap is not decoded, spec 13.4), but the scene document
///         needs a coordinate space and a later map must share it: a map point (x, y) is the document point (x, -y, 0),
///         <c>MapCoordinateSpace(level, null, Units, (0, 0, 0), (1, 0, 0), (0, -1, 0))</c>, whose plane normal is +Z, world
///         up, so the map's top is the compass North, as the stored automap's (rows drawn bottom-up, spec 13.4 and 16).
///     </para>
/// </remarks>
internal static class BosLevelWorldFrame
{
    /// <summary>The map-unit identifier: the BoS world unit, whose metric scale is not established (spec 16).</summary>
    public const string Units = "bos.world-unit";

    /// <summary>The binary angle's units per turn (spec 14.2).</summary>
    public const double AngleUnitsPerTurn = 65_536;

    /// <summary>World up: document +Z.</summary>
    public static Vector3 WorldUp => Vector3.UnitZ;

    /// <summary>The ground-plane direction toward the map's top: document +Y, the compass North.</summary>
    public static Vector3 MapUp => Vector3.UnitY;

    /// <summary>The map's vertical axis in the document: one map unit down the map is one unit along document -Y.</summary>
    public static Vector3 VerticalAxis { get; } = new(0, -1, 0);

    /// <summary>The coordinate space of a level's documents (see the type remarks).</summary>
    /// <param name="levelId">The level's identity (<see cref="BosLevelWorldIds.Level" />).</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string levelId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        return new MapCoordinateSpace(levelId, null, Units, Vector3.Zero, Vector3.UnitX, VerticalAxis);
    }

    /// <summary>
    ///     The ground-plane direction a placement's stored angle faces: (cos a, sin a, 0) with a = angle x 2 pi / 65,536, the
    ///     engine's heading, which actors face (spec 14.2: model -y under the placement's turn, read at 0x0013CD90).
    /// </summary>
    /// <param name="angle">The stored s16 binary angle.</param>
    /// <returns>The unit direction.</returns>
    public static Vector3 Heading(short angle)
    {
        var turn = angle * (2 * Math.PI / AngleUnitsPerTurn);
        return new Vector3((float)Math.Cos(turn), (float)Math.Sin(turn), 0);
    }
}
