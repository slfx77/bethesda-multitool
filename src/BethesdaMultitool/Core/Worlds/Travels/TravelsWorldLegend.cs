using System.Numerics;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Travels;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The marker categories of the Stormhold and Dawnstar layout map, and the element identities its markers carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the maps (one marker per
///         <c>geomin.dat</c> row, at the middle of its footprint), a dungeon's onward doorway (its exit code), its
///         return doorway (its return code), the hub's four openings, and three kinds of object
///         (<see cref="TravelsWorldObjects" />): the monsters and chests the games' object step places, and the
///         people (the hub's people, placed by the hub's code, and Dawnstar's champions, placed by its champion
///         rule), each its own category and shown by default. Swatches follow the World tab's
///         category palette: OKLCH lightness 0.72 and chroma 0.22 on spaced hues
///         (<see cref="FormatRegistry.OklchToArgb" />); the object hues (330, 200 and 55) are this app's choice,
///         spaced from the other four.
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />) name the source, not the category: the top byte is the
///         family (1 a map, 2 a doorway, 3 an object); a map's low bits are its id, a doorway's are <c>id &lt;&lt; 8 |
///         kind &lt;&lt; 4 | edge code</c> (kind 0 onward, 1 return, 2 hub opening; edge code 1 to 4, N E S W), an
///         object's <c>id &lt;&lt; 16 | kind &lt;&lt; 8 | index</c> (kind 1 a monster, its room index; 2 a chest, its
///         position in the game's order; 3 a person, its people-table row). Identities are unique within the document
///         and stable across loads of the same tables.
///     </para>
/// </remarks>
internal static class TravelsWorldLegend
{
    /// <summary>The maps.</summary>
    public const int Map = 0;

    /// <summary>The onward doorways.</summary>
    public const int OnwardDoorway = 1;

    /// <summary>The return doorways.</summary>
    public const int ReturnDoorway = 2;

    /// <summary>The hub's openings.</summary>
    public const int HubOpening = 3;

    /// <summary>The monsters the games' object step places.</summary>
    public const int Monster = 4;

    /// <summary>The chests the games' object step places.</summary>
    public const int Chest = 5;

    /// <summary>The people: the hub's people and Dawnstar's champions.</summary>
    public const int Person = 6;

    /// <summary>The family of a map's marker.</summary>
    public const int MapFamily = 1;

    /// <summary>The family of a doorway's marker.</summary>
    public const int DoorwayFamily = 2;

    /// <summary>The family of an object's marker.</summary>
    public const int ObjectFamily = 3;

    /// <summary>The kind of a monster in an object's identity; its index is the monster's room.</summary>
    public const int MonsterKind = 1;

    /// <summary>The kind of a chest in an object's identity; its index is the chest's position 0 to 4.</summary>
    public const int ChestKind = 2;

    /// <summary>The kind of a person in an object's identity; its index is the person's people-table row.</summary>
    public const int PersonKind = 3;

    /// <summary>The largest index an object's identity carries (one byte).</summary>
    private const int MaximumObjectIndex = 255;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("travels.map", "Maps (one per geomin.dat row)", Swatch(250)),
        new MapCategory("travels.onward-doorway", "Onward doorways (a dungeon's exit code)", Swatch(140)),
        new MapCategory("travels.return-doorway", "Return doorways (a dungeon's return code)", Swatch(30)),
        new MapCategory("travels.hub-opening", "Hub openings (its middle row and column reach every edge)", Swatch(85)),
        new MapCategory("travels.monster",
            "Monsters (where the game puts them at the start; they move in play)", Swatch(330)),
        new MapCategory("travels.chest",
            "Chests (where the game puts them at the start; they can be emptied in play)", Swatch(200)),
        new MapCategory("travels.person", "People (the hub's people and Dawnstar's champions)", Swatch(55))
    ]);

    /// <summary>The category of a doorway.</summary>
    /// <param name="kind">What opens it.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(TravelsDoorwayKind kind)
    {
        return kind switch
        {
            TravelsDoorwayKind.Onward => OnwardDoorway,
            TravelsDoorwayKind.Return => ReturnDoorway,
            TravelsDoorwayKind.HubOpening => HubOpening,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    /// <summary>The element identity of a map's marker.</summary>
    /// <param name="mapId">The 1-based map id.</param>
    /// <returns>The identity.</returns>
    public static ulong MapElement(int mapId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        return ((ulong)MapFamily << 56) | (uint)mapId;
    }

    /// <summary>The element identity of a doorway's marker.</summary>
    /// <param name="doorway">The doorway.</param>
    /// <returns>The identity.</returns>
    public static ulong DoorwayElement(TravelsDoorway doorway)
    {
        ArgumentNullException.ThrowIfNull(doorway);
        ArgumentOutOfRangeException.ThrowIfLessThan(doorway.MapId, 1);
        return ((ulong)DoorwayFamily << 56) | ((ulong)(uint)doorway.MapId << 8) | ((ulong)doorway.Kind << 4) |
               (uint)doorway.Edge;
    }

    /// <summary>
    ///     The family and the low bits an identity carries, or false for one no marker of this legend carries.
    /// </summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="family">The family on success.</param>
    /// <param name="ordinal">The low bits on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int family, out ulong ordinal)
    {
        family = (int)(elementId >> 56);
        ordinal = elementId & OrdinalMask;
        return family is MapFamily or DoorwayFamily or ObjectFamily;
    }

    /// <summary>
    ///     The element identity of an object's marker: family 3, the map id, the kind (<see cref="MonsterKind" />,
    ///     <see cref="ChestKind" /> or <see cref="PersonKind" />) and the index (see the type remarks).
    /// </summary>
    /// <param name="mapId">The 1-based map id.</param>
    /// <param name="kind">1 a monster, 2 a chest, 3 a person.</param>
    /// <param name="index">The monster's room, the chest's position or the person's people-table row, 0 to 255.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The map id, the kind or the index is out of range.</exception>
    public static ulong ObjectElement(int mapId, int kind, int index)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(kind, MonsterKind);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(kind, PersonKind);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, MaximumObjectIndex);
        return ((ulong)ObjectFamily << 56) | ((ulong)(uint)mapId << 16) | ((ulong)(uint)kind << 8) | (uint)index;
    }

    /// <summary>The map id, the kind and the index an object's identity carries, or false for any other identity.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="mapId">The 1-based map id on success.</param>
    /// <param name="kind">The kind on success: 1 a monster, 2 a chest, 3 a person.</param>
    /// <param name="index">The room, the position or the people-table row on success.</param>
    /// <returns>True for an object's identity.</returns>
    public static bool TryDecodeObject(ulong elementId, out int mapId, out int kind, out int index)
    {
        mapId = 0;
        kind = 0;
        index = 0;
        var ordinal = elementId & OrdinalMask;
        var high = ordinal >> 16;
        var decodedKind = (int)((ordinal >> 8) & 0xFF);
        if ((int)(elementId >> 56) != ObjectFamily || high == 0 || high > int.MaxValue ||
            decodedKind < MonsterKind || decodedKind > PersonKind)
        {
            return false;
        }

        mapId = (int)high;
        kind = decodedKind;
        index = (int)(ordinal & 0xFF);
        return true;
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
