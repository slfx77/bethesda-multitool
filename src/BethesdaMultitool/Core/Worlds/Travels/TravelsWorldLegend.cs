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
///         return doorway (its return code), and the hub's four openings. Swatches follow the World tab's category
///         palette: OKLCH lightness 0.72 and chroma 0.22 on spaced hues (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />) name the source, not the category: the top byte is the
///         family (1 a map, 2 a doorway); a map's low bits are its id, a doorway's are <c>id &lt;&lt; 8 | kind &lt;&lt;
///         4 | edge code</c> (kind 0 onward, 1 return, 2 hub opening; edge code 1 to 4, N E S W). Identities are unique
///         within the document and stable across loads of the same tables.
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

    /// <summary>The family of a map's marker.</summary>
    public const int MapFamily = 1;

    /// <summary>The family of a doorway's marker.</summary>
    public const int DoorwayFamily = 2;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("travels.map", "Maps (one per geomin.dat row)", Swatch(250)),
        new MapCategory("travels.onward-doorway", "Onward doorways (a dungeon's exit code)", Swatch(140)),
        new MapCategory("travels.return-doorway", "Return doorways (a dungeon's return code)", Swatch(30)),
        new MapCategory("travels.hub-opening", "Hub openings (its middle row and column reach every edge)", Swatch(85))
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
        return family is MapFamily or DoorwayFamily;
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
