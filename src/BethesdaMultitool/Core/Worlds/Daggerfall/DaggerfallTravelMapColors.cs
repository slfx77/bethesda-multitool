using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The four filter groups of FALL.EXE's travel map, numbered by the bit each owns in the filter mask, which is also the
///     order of the four filter buttons (TRAV01I0.IMG and TRAV01I1.IMG: dungeons and homes above, temples and towns below;
///     drawn by sub_9D764, toggled by sub_9D8BD).
/// </summary>
internal enum DaggerfallTravelMapGroup
{
    /// <summary>Labyrinths, keeps, ruins, graveyards and covens (mask bit 0).</summary>
    Dungeons = 0,

    /// <summary>Farms, wealthy homes and poor homes (mask bit 1).</summary>
    Homes = 1,

    /// <summary>Temples and cults (mask bit 2).</summary>
    Temples = 2,

    /// <summary>Cities, hamlets, villages and taverns (mask bit 3).</summary>
    Towns = 3
}

/// <summary>
///     FALL.EXE's travel-map dots: the FMAP_PAL.COL entry each location type is plotted in and the filter group that shows
///     it. FMAP_PAL.COL as the travel map's DAC shows it is <see cref="DaggerfallTravelMapPalette" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Tables</b> (FALL.EXE 1.07, read and emulated by the map-marker investigation and its independent verifier,
///         2026-10-21, TestOutput/owner-notes-20261021/daggerfall-markers): the dot plotter sub_9B647 walks the loaded
///         region's MAPTABLE and takes a location's type from bits 25 to 29 of its +4 dword, its color index from the
///         14-byte table at 0x188774 (read at 0x9B7E1, the table's one reference; nothing writes it) and its filter bit from
///         the 14-byte table at 0x188782 (<see cref="PaletteIndex" />, <see cref="Group" />). A dot is drawn when that bit is
///         set in the filter mask, the byte at 0x1788E3, whose initial value in FALL.EXE's data is
///         <see cref="InitialFilterMask" />, every group on (<see cref="IsShown" />). Only the filter buttons' click handler
///         sub_9D8BD writes the mask, toggling one bit a button (0x9D919, 0x9D922, 0x9D939, 0x9D942) and redrawing the map;
///         nothing resets it when the travel map opens, so a later open keeps the session's choices. The 1.0 CD holds the
///         same 28 bytes at 0x1785E8 and an instruction-identical plotter (0x98BA9). A dot is one pixel, and only a
///         discovered location's is drawn, which this type does not model.
///     </para>
///     <para>
///         <b>Colors.</b> A dot is its FMAP_PAL.COL entry as the travel map's DAC shows it
///         (<see cref="DaggerfallTravelMapPalette" />: the game shifts every component right by 2), which on retail differs
///         from the stored bytes on all 14 dot colors.
///     </para>
///     <para>
///         <b>Past the tables.</b> The plotter bounds no type, so a type above 13 reads past both 14-byte tables into the
///         filter buttons' word tables (0x188790 on; the same bytes in 1.0). Type 14, the player's ships, takes the filter
///         byte 0x32 at 0x188790, which selects mask bit 18 (the shift at 0x9B75B counts modulo 32), a bit the byte-wide mask
///         never holds, so the game never draws a ship's dot (read and emulated). Types 15 to 31 are not modeled, as no
///         retail location holds one: from those bytes the game would plot the odd types under the dungeons filter and type
///         30 under the towns filter, and never the other even ones.
///     </para>
///     <para>
///         Not Daggerfall Unity's travel map (MIT, read for orientation only), which reads the same field but swaps the
///         towns' and the homes' color rows and gives cities 0x21, an index FALL.EXE does not use: 7 of its 14 indices
///         differ from FALL.EXE's. FALL.EXE decides.
///     </para>
/// </remarks>
internal static class DaggerfallTravelMapColors
{
    /// <summary>The location types the tables cover: 0 to 13.</summary>
    public const int TableLength = 14;

    /// <summary>
    ///     The filter mask's initial value, the byte at 0x1788E3 in FALL.EXE's data: all four groups on. Only the filter
    ///     buttons' click handler sub_9D8BD toggles it (0x9D919..0x9D942), so a later open keeps the session's choices.
    /// </summary>
    public const byte InitialFilterMask = 0x0F;

    /// <summary>The table at 0x188774: the FMAP_PAL.COL entry of each type's dot, types 0 to 13.</summary>
    private static readonly byte[] PaletteIndices =
        [0x31, 0x33, 0x35, 0x25, 0xED, 0x60, 0x37, 0xF0, 0x23, 0x65, 0xF3, 0x27, 0xF6, 0x00];

    /// <summary>The table at 0x188782: the filter mask bit of each type, types 0 to 13.</summary>
    private static readonly byte[] FilterBits = [3, 3, 3, 1, 0, 2, 3, 0, 1, 2, 0, 1, 0, 0];

    /// <summary>The filter groups in the buttons' order, which is their bits' order.</summary>
    public static IReadOnlyList<DaggerfallTravelMapGroup> GroupOrder { get; } =
    [
        DaggerfallTravelMapGroup.Dungeons, DaggerfallTravelMapGroup.Homes, DaggerfallTravelMapGroup.Temples,
        DaggerfallTravelMapGroup.Towns
    ];

    /// <summary>
    ///     Whether both 14-byte tables cover a location type: types 0 to 13. The game reads past them for a higher type (see
    ///     the type remarks), which this type does not model.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>True for a type both tables cover.</returns>
    public static bool IsInTables(DaggerfallLocationType type)
    {
        return (int)type < TableLength;
    }

    /// <summary>
    ///     The FMAP_PAL.COL entry a type's dot is plotted in (the table at 0x188774), or null for a type past the tables.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The palette index, or null.</returns>
    public static byte? PaletteIndex(DaggerfallLocationType type)
    {
        return IsInTables(type) ? PaletteIndices[(int)type] : null;
    }

    /// <summary>The filter group that shows a type's dot (the table at 0x188782), or null for a type past the tables.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The group, or null.</returns>
    public static DaggerfallTravelMapGroup? Group(DaggerfallLocationType type)
    {
        return IsInTables(type) ? (DaggerfallTravelMapGroup)FilterBits[(int)type] : null;
    }

    /// <summary>Whether a filter mask shows a group's dots: the plotter's test, the group's bit set in the mask.</summary>
    /// <param name="group">The group.</param>
    /// <param name="filterMask">The filter mask (<see cref="InitialFilterMask" /> when the game starts).</param>
    /// <returns>True when the mask holds the group's bit.</returns>
    public static bool IsShown(DaggerfallTravelMapGroup group, byte filterMask)
    {
        return (filterMask & (1 << (int)group)) != 0;
    }

    /// <summary>A filter group's name, as its button names it: Dungeons, Homes, Temples or Towns.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value names no group.</exception>
    public static string GroupLabel(DaggerfallTravelMapGroup group)
    {
        return group switch
        {
            DaggerfallTravelMapGroup.Dungeons => "Dungeons",
            DaggerfallTravelMapGroup.Homes => "Homes",
            DaggerfallTravelMapGroup.Temples => "Temples",
            DaggerfallTravelMapGroup.Towns => "Towns",
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Not a travel map filter group.")
        };
    }

    /// <summary>
    ///     What the travel map draws of a location type, for the Inspection panel: the FMAP_PAL.COL entry and the filter of
    ///     its dot, or why it draws none or is not modeled (see the type remarks).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The text.</returns>
    public static string Describe(DaggerfallLocationType type)
    {
        if (PaletteIndex(type) is { } index && Group(type) is { } group)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"a dot of FMAP_PAL.COL entry 0x{index:X2} under the {GroupLabel(group)} filter (FALL.EXE's tables at 0x188774 and 0x188782)");
        }

        return type == DaggerfallLocationType.HomeYourShips
            ? "never drawn: a ship's filter byte reads past FALL.EXE's 14-entry tables (0x32 at 0x188790), which selects mask bit 18, a bit the byte-wide filter mask never holds"
            : string.Create(CultureInfo.InvariantCulture,
                $"not modeled: type {(int)type} reads past FALL.EXE's 14-entry tables into the filter buttons' tables, where the game would plot the odd types and type 30 and never the other even ones; no retail location holds one");
    }
}
