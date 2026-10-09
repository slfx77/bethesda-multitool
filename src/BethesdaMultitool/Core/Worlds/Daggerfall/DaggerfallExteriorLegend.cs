using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The marker categories of a Daggerfall exterior map, and the element identities its markers and scene instances carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the blocks whose name BLOCKS.BSA resolves,
///         the blocks it does not (never on retail), then the buildings, one marker per sub-block of a resolved block, in
///         five groups of the building type the block's own record states for the sub-block (its FLD header building entry;
///         a presentation grouping of <see cref="DaggerfallBuildingType" />'s values): shops and services, guildhalls,
///         temples and taverns, palaces, houses, and the rest. Colors follow the World tab's category palette
///         (<see cref="DaggerfallWorldLegend.Swatch" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />, <c>WorldSceneInstance.Id</c>): the top byte is the category
///         ordinal plus one, bits 32 to 55 the block slot (row x width + column), the low 32 bits the sub-block index (0 for
///         a block marker), the packing the dungeon legend uses. A block's 3D instance carries its 2D block marker's
///         identity, so the two name the same block. Identities are unique within a document and stable across loads.
///     </para>
/// </remarks>
internal static class DaggerfallExteriorLegend
{
    /// <summary>A block whose name BLOCKS.BSA resolves.</summary>
    public const int Block = 0;

    /// <summary>A block whose name BLOCKS.BSA does not resolve.</summary>
    public const int MissingBlock = 1;

    /// <summary>Shops and services (alchemist, armorer, bank, bookseller, clothing, furniture, gems, general store, library, pawnshop, weaponsmith).</summary>
    public const int Shop = 2;

    /// <summary>Guildhalls, temples and taverns.</summary>
    public const int Hall = 3;

    /// <summary>Palaces.</summary>
    public const int Palace = 4;

    /// <summary>Houses (the six house types and houses for sale).</summary>
    public const int House = 5;

    /// <summary>Every other building type (town types 4 and 23, ships, the special values, and values the enum does not name).</summary>
    public const int OtherBuilding = 6;

    private const int SlotShift = 32;
    private const ulong SlotMask = 0x00FF_FFFF;
    private const ulong OrdinalMask = 0xFFFF_FFFF;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("daggerfall.exterior.block", "Blocks", DaggerfallWorldLegend.Swatch(250)),
        new MapCategory("daggerfall.exterior.missing-block", "Blocks not in BLOCKS.BSA", DaggerfallWorldLegend.Swatch(0)),
        new MapCategory("daggerfall.exterior.shop", "Shops and services", DaggerfallWorldLegend.Swatch(55)),
        new MapCategory("daggerfall.exterior.hall", "Guildhalls, temples and taverns", DaggerfallWorldLegend.Swatch(145)),
        new MapCategory("daggerfall.exterior.palace", "Palaces", DaggerfallWorldLegend.Swatch(330)),
        new MapCategory("daggerfall.exterior.house", "Houses", DaggerfallWorldLegend.Swatch(200)),
        new MapCategory("daggerfall.exterior.other-building", "Other buildings", DaggerfallWorldLegend.Swatch(100))
    ]);

    /// <summary>The legend ordinal of a building type (see the type remarks).</summary>
    /// <param name="type">The building type.</param>
    /// <returns>One of <see cref="Shop" />, <see cref="Hall" />, <see cref="Palace" />, <see cref="House" /> or <see cref="OtherBuilding" />.</returns>
    public static int BuildingCategory(DaggerfallBuildingType type)
    {
        return type switch
        {
            DaggerfallBuildingType.Alchemist or DaggerfallBuildingType.Armorer or DaggerfallBuildingType.Bank or
                DaggerfallBuildingType.Bookseller or DaggerfallBuildingType.ClothingStore or
                DaggerfallBuildingType.FurnitureStore or DaggerfallBuildingType.GemStore or
                DaggerfallBuildingType.GeneralStore or DaggerfallBuildingType.Library or DaggerfallBuildingType.PawnShop or
                DaggerfallBuildingType.WeaponSmith => Shop,
            DaggerfallBuildingType.Guildhall or DaggerfallBuildingType.Temple or DaggerfallBuildingType.Tavern => Hall,
            DaggerfallBuildingType.Palace => Palace,
            DaggerfallBuildingType.HouseForSale or DaggerfallBuildingType.House1 or DaggerfallBuildingType.House2 or
                DaggerfallBuildingType.House3 or DaggerfallBuildingType.House4 or DaggerfallBuildingType.House5 or
                DaggerfallBuildingType.House6 => House,
            _ => OtherBuilding
        };
    }

    /// <summary>The element identity of a block or building marker (see the type remarks).</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <param name="slot">The block slot, below 2^24.</param>
    /// <param name="ordinal">The sub-block index, or 0 for a block marker.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int category, int slot, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, Legend.Categories.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)slot, SlotMask);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return ((ulong)(uint)(category + 1) << 56) | ((ulong)(uint)slot << SlotShift) | (uint)ordinal;
    }

    /// <summary>The category, slot and ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="category">The legend ordinal on success.</param>
    /// <param name="slot">The block slot on success.</param>
    /// <param name="ordinal">The sub-block index on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int category, out int slot, out int ordinal)
    {
        category = (int)(elementId >> 56) - 1;
        slot = (int)((elementId >> SlotShift) & SlotMask);
        ordinal = (int)(elementId & OrdinalMask);
        return category >= 0 && category < Legend.Categories.Count && ordinal >= 0;
    }

    /// <summary>
    ///     The fill of a block square: its category's color, faint over a resolved block so its automap shows through, and
    ///     stronger over a block BLOCKS.BSA does not resolve, which has no automap.
    /// </summary>
    /// <param name="category">The block's legend ordinal.</param>
    /// <returns>The straight-alpha fill.</returns>
    public static Vector4 BlockFill(int category)
    {
        return Legend.Categories[category].Color with { W = category == Block ? 0.06f : 0.2f };
    }
}
