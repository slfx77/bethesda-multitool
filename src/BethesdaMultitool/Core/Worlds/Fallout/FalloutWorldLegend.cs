using System.Numerics;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Fallout;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>The marker categories of every Fallout map document, and the element identities its markers carry.</summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the player's start (the map header's start
///         hex, on the header's start elevation), exit grids (misc prototypes 0x05000010 to 0x05000017,
///         <see cref="FalloutMapObject.IsExitGrid" />), then the placed objects by the family their prototype id names
///         (<see cref="FalloutProType" />): critters, items, scenery, walls and everything else (misc objects that are not
///         exit grids, and tile-family objects, which no retail map places). Walls and the rest are off by default: they are
///         most of every map's objects (retail Fallout 1: 51,470 walls and 39,049 other misc of 130,925 objects) and their
///         art already draws the map's shape. Swatches follow the World tab's category palette: OKLCH lightness 0.72 and
///         chroma 0.22 on spaced hues (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />) name the source record, not the category: the top byte is the
///         family (1 a placed object, 2 the header's start), the next byte the elevation, the low 32 bits the object's
///         ordinal in its elevation's list as the file stores it (<see cref="FalloutMapElevation.Objects" />). They are unique
///         within a document and stable across loads of the same file.
///     </para>
/// </remarks>
internal static class FalloutWorldLegend
{
    /// <summary>The player's start, from the map header.</summary>
    public const int Start = 0;

    /// <summary>Exit grids.</summary>
    public const int ExitGrid = 1;

    /// <summary>Critters (family 1).</summary>
    public const int Critter = 2;

    /// <summary>Items (family 0).</summary>
    public const int Item = 3;

    /// <summary>Scenery (family 2).</summary>
    public const int Scenery = 4;

    /// <summary>Walls (family 3).</summary>
    public const int Wall = 5;

    /// <summary>Misc objects that are not exit grids, and tile-family objects.</summary>
    public const int Other = 6;

    /// <summary>The family of a placed object.</summary>
    public const int ObjectFamily = 1;

    /// <summary>The family of the header's start.</summary>
    public const int StartFamily = 2;

    private const ulong OrdinalMask = 0xFFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("fallout.start", "Player start (map header)", Swatch(145)),
        new MapCategory("fallout.exit", "Exit grids", Swatch(85)),
        new MapCategory("fallout.critter", "Critters", Swatch(25)),
        new MapCategory("fallout.item", "Items", Swatch(200)),
        new MapCategory("fallout.scenery", "Scenery", Swatch(285)),
        new MapCategory("fallout.wall", "Walls", Swatch(250), visibleByDefault: false),
        new MapCategory("fallout.other", "Other objects (misc, tiles)", Swatch(320), visibleByDefault: false)
    ]);

    /// <summary>The legend category of a placed object.</summary>
    /// <param name="item">The object.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(FalloutMapObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsExitGrid)
        {
            return ExitGrid;
        }

        return item.Type switch
        {
            FalloutProType.Critter => Critter,
            FalloutProType.Item => Item,
            FalloutProType.Scenery => Scenery,
            FalloutProType.Wall => Wall,
            _ => Other
        };
    }

    /// <summary>The element identity of a placed object.</summary>
    /// <param name="elevation">The elevation, 0 to 2.</param>
    /// <param name="ordinal">The object's ordinal in its elevation's list.</param>
    /// <returns>The identity.</returns>
    public static ulong ObjectElement(int elevation, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elevation);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(elevation, byte.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return ((ulong)ObjectFamily << 56) | ((ulong)(uint)elevation << 48) | (uint)ordinal;
    }

    /// <summary>The element identity of the header's start on an elevation.</summary>
    /// <param name="elevation">The elevation, 0 to 2.</param>
    /// <returns>The identity.</returns>
    public static ulong StartElement(int elevation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elevation);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(elevation, byte.MaxValue);
        return ((ulong)StartFamily << 56) | ((ulong)(uint)elevation << 48);
    }

    /// <summary>The family, elevation and ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="family">The family on success.</param>
    /// <param name="elevation">The elevation on success.</param>
    /// <param name="ordinal">The object ordinal on success (0 for the start).</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int family, out int elevation, out int ordinal)
    {
        family = (int)(elementId >> 56);
        elevation = (int)((elementId >> 48) & 0xFF);
        ordinal = (int)(elementId & OrdinalMask);
        return family is ObjectFamily or StartFamily && ((elementId >> 32) & 0xFFFF) == 0 && ordinal >= 0;
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
