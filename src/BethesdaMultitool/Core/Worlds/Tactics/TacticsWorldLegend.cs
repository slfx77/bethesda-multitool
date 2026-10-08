using System.Numerics;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>
///     The marker categories of every Fallout Tactics mission map, and the element identities its markers carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the placed entities by the class name the
///         mission's own class table gives them, grouped exactly as the classic 2D pane colors them
///         (<see cref="TacticsMissionLevel2DSource.MarkerColour" />, whose colors the swatches reuse): actors, containers,
///         doors (<c>Door</c> and <c>RotatingDoor</c>), spawn points, way points, lights (off by default: 4,417 of the
///         14,452 retail placements) and every other class; then the world zones (<c>&lt;world_zone&gt;</c> boxes) and the
///         regions of the mission's region grid. No class is given a meaning beyond its name.
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />) name the source record, not the category: the top byte is the
///         family (1 an entity, by its slot in the <c>&lt;entity_file&gt;</c> table; 2 a world zone, by its ordinal; 3 a
///         region, by its index), the low 56 bits the ordinal. They are unique within a document and stable across loads of
///         the same mission.
///     </para>
/// </remarks>
internal static class TacticsWorldLegend
{
    /// <summary>Placed <c>Actor</c> entities.</summary>
    public const int Actor = 0;

    /// <summary>Placed <c>Container</c> entities.</summary>
    public const int Container = 1;

    /// <summary>Placed <c>Door</c> and <c>RotatingDoor</c> entities.</summary>
    public const int Door = 2;

    /// <summary>Placed <c>SpawnPoint</c> entities.</summary>
    public const int SpawnPoint = 3;

    /// <summary>Placed <c>WayPoint</c> entities.</summary>
    public const int WayPoint = 4;

    /// <summary>Placed <c>Light</c> entities, off by default.</summary>
    public const int Light = 5;

    /// <summary>Placed entities of every other class.</summary>
    public const int OtherEntity = 6;

    /// <summary>The <c>&lt;world_zone&gt;</c> boxes.</summary>
    public const int Zone = 7;

    /// <summary>The regions of the region grid.</summary>
    public const int Region = 8;

    /// <summary>The family of a placed entity (ordinal: its slot).</summary>
    public const int EntityFamily = 1;

    /// <summary>The family of a world zone (ordinal: its position in the zone list).</summary>
    public const int ZoneFamily = 2;

    /// <summary>The family of a region (ordinal: its index).</summary>
    public const int RegionFamily = 3;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>
    ///     The color of the world zones' floor outlines and markers; declared before <see cref="Legend" />, whose initializer
    ///     reads it (static initializers run in textual order), as is <see cref="RegionColor" />.
    /// </summary>
    public static Vector4 ZoneColor { get; } = new(0.75f, 0.6f, 1f, 1f);

    /// <summary>The color of the region markers.</summary>
    public static Vector4 RegionColor { get; } = new(0.85f, 0.85f, 0.85f, 1f);

    /// <summary>The color of the region lattice lines.</summary>
    public static Vector4 RegionLineColor { get; } = new(1f, 1f, 1f, 0.35f);

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("tactics.actor", "Actors", Swatch("Actor")),
        new MapCategory("tactics.container", "Containers", Swatch("Container")),
        new MapCategory("tactics.door", "Doors and rotating doors", Swatch("Door")),
        new MapCategory("tactics.spawn", "Spawn points", Swatch("SpawnPoint")),
        new MapCategory("tactics.waypoint", "Way points", Swatch("WayPoint")),
        new MapCategory("tactics.light", "Lights", Swatch("Light"), visibleByDefault: false),
        new MapCategory("tactics.entity", "Other entity classes", Swatch(string.Empty)),
        new MapCategory("tactics.zone", "World zones", ZoneColor),
        new MapCategory("tactics.region", "Regions (256 x 256 tile units)", RegionColor)
    ]);

    /// <summary>The legend category of an entity class (see the type remarks).</summary>
    /// <param name="className">The class name from the mission's class table.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(string className)
    {
        ArgumentNullException.ThrowIfNull(className);
        return className switch
        {
            "Actor" => Actor,
            "Container" => Container,
            "Door" or "RotatingDoor" => Door,
            "SpawnPoint" => SpawnPoint,
            "WayPoint" => WayPoint,
            "Light" => Light,
            _ => OtherEntity
        };
    }

    /// <summary>The element identity of a record.</summary>
    /// <param name="family">The family (<see cref="EntityFamily" />, <see cref="ZoneFamily" />, <see cref="RegionFamily" />).</param>
    /// <param name="ordinal">The record's ordinal, below 2^56.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int family, long ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(family, EntityFamily);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(family, RegionFamily);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)ordinal, OrdinalMask);
        return ((ulong)(uint)family << 56) | (ulong)ordinal;
    }

    /// <summary>The family and ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="family">The family on success.</param>
    /// <param name="ordinal">The ordinal on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int family, out long ordinal)
    {
        family = (int)(elementId >> 56);
        ordinal = (long)(elementId & OrdinalMask);
        return family is >= EntityFamily and <= RegionFamily;
    }

    /// <summary>The classic pane's overlay color of a class, as a straight-alpha swatch.</summary>
    private static Vector4 Swatch(string className)
    {
        var (red, green, blue) = TacticsMissionLevel2DSource.MarkerColour(className);
        return new Vector4(red / 255f, green / 255f, blue / 255f, 1f);
    }
}
