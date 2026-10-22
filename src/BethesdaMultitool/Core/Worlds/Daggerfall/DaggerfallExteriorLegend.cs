using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The marker categories of a Daggerfall exterior map, and the element identities its markers and scene instances carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the blocks whose name BLOCKS.BSA resolves,
///         the blocks it does not (never on retail), then the buildings, one marker per sub-block of a resolved block, in the
///         four color classes of FALL.EXE's town automap (<see cref="DaggerfallExteriorAutomap" />): shops and services,
///         guilds and temples, taverns, and houses with the palace. A building takes the class of the code the town automap
///         draws at its sub-block's origin (<see cref="OriginCode" />), the pixel under its marker, so the marker shows the
///         color the game shows there (<see cref="MarkerCategory" />). Where the town automap draws no class at the origin
///         (an undrawn code 0, 250 or 251, the sky code 117 or a code past the table) or the origin lies outside its block,
///         the building takes the class of the code its type gives, the type plus one (<see cref="BuildingCategory" />). A
///         building whose type gives no class either, which no retail block holds, falls in a fifth category.
///     </para>
///     <para>
///         Measured over the 920 retail RMBs (TestOutput/daggerfall-map-colors-20261021/receipts/review_building_classes.py,
///         with the automap verifier's own readers): of the 9,005 sub-blocks, 7,175 have an origin the town automap draws,
///         every one in a class, and their markers show that color on all 7,175 (near misses: the type plus one alone
///         7,172; the palace a class of its own 7,150; taverns grouped with guildhalls and temples 6,885; the origin pixel
///         read transposed 6,757, or with the automap's rows flipped 6,650); 1,805 origins lie on an undrawn code and 25
///         outside their block, and take their type's class. The type plus one gives another class than the drawn code at 3
///         origins, each inside a footprint its block's automap draws as a house (code 19): GEMSAL03.RMB's gem store
///         (sub-block 18; the block's code 9 is sub-block 17's footprint) and the temples of HAL.RMB and KRAVAL00.RMB
///         (sub-block 18 each; neither block holds code 15).
///     </para>
///     <para>
///         Colors: with PAL.RAW (<see cref="DaggerfallPalRaw" />), each building class is the game's own palette entry,
///         0xF0, 0x65, 0xC7 and 0x4D. The map builder passes PAL.RAW only where FALL.EXE opens a town automap
///         (<see cref="DaggerfallExteriorAutomap.IsShownInGame(DaggerfallLocation)" />), so elsewhere the classes keep BMT's
///         hues, as the automap does. Without PAL.RAW, and always for the block categories and the fifth category, BMT's own
///         hues from the World tab's category palette (<see cref="DaggerfallWorldLegend.Swatch" />).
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

    /// <summary>
    ///     Shops and services, PAL.RAW 0xF0: the alchemist, armorer, bank, bookseller, clothing, furniture, gem and general
    ///     stores, library, pawnshop and weaponsmith, and town type 4.
    /// </summary>
    public const int Shop = 2;

    /// <summary>Guildhalls and temples, PAL.RAW 0x65.</summary>
    public const int Guild = 3;

    /// <summary>Taverns, PAL.RAW 0xC7.</summary>
    public const int Tavern = 4;

    /// <summary>
    ///     Houses and the palace, PAL.RAW 0x4D: the six house types, houses for sale, the palace, town type 23 and ships.
    /// </summary>
    public const int House = 5;

    /// <summary>
    ///     A building whose origin code and type code the table draws in none of the four classes: a type whose code is the
    ///     sky entry's 117 (type 0x74), the undrawn 250 or 251, or past the table; no retail block holds one.
    /// </summary>
    public const int OtherBuilding = 6;

    private const int CategoryCount = 7;
    private const int SlotShift = 32;
    private const ulong SlotMask = 0x00FF_FFFF;
    private const ulong OrdinalMask = 0xFFFF_FFFF;

    /// <summary>Block units per automap pixel: 64 (a block's 4,096 units over its 64 automap pixels).</summary>
    private const int UnitsPerAutomapPixel = DaggerfallRmbBlock.UnitsPerBlock / DaggerfallRmbBlock.AutoMapSize;

    /// <summary>The PAL.RAW entry of each building class, <see cref="Shop" /> to <see cref="House" />: the table's four colors.</summary>
    private static readonly byte[] ClassIndices = [0xF0, 0x65, 0xC7, 0x4D];

    /// <summary>The categories' identities, by ordinal.</summary>
    private static readonly string[] Ids =
    [
        "daggerfall.exterior.block", "daggerfall.exterior.missing-block", "daggerfall.exterior.shop",
        "daggerfall.exterior.guild", "daggerfall.exterior.tavern", "daggerfall.exterior.house",
        "daggerfall.exterior.other-building"
    ];

    /// <summary>BMT's hue of each category, its color without PAL.RAW (the blocks' and the fifth category's always).</summary>
    private static readonly double[] Hues = [250, 0, 55, 145, 330, 200, 100];

    /// <summary>
    ///     The legend (see the type remarks): the building classes in PAL.RAW's entries when given PAL.RAW, else in BMT's
    ///     hues.
    /// </summary>
    /// <param name="gamePalette">PAL.RAW (<see cref="DaggerfallPalRaw.Parse" />), or null.</param>
    /// <returns>The legend.</returns>
    public static MapLegend Create(Palette? gamePalette)
    {
        var categories = new MapCategory[CategoryCount];
        for (var category = 0; category < CategoryCount; category++)
        {
            var color = gamePalette is not null && ClassPaletteIndex(category) is { } index
                ? DaggerfallWorldLegend.PaletteSwatch(gamePalette, index)
                : DaggerfallWorldLegend.Swatch(Hues[category]);
            categories[category] = new MapCategory(Ids[category], Label(category), color);
        }

        return new MapLegend(categories);
    }

    /// <summary>
    ///     A building marker's legend ordinal (see the type remarks): the class of the code FALL.EXE's town automap draws at
    ///     its sub-block's origin, else the class its type gives (<see cref="BuildingCategory" />).
    /// </summary>
    /// <param name="type">The building type the block states for the sub-block.</param>
    /// <param name="originCode">The automap code at the sub-block's origin (<see cref="OriginCode" />), or null outside the block.</param>
    /// <returns>One of <see cref="Shop" />, <see cref="Guild" />, <see cref="Tavern" />, <see cref="House" /> or <see cref="OtherBuilding" />.</returns>
    public static int MarkerCategory(DaggerfallBuildingType type, byte? originCode)
    {
        return (originCode is { } code ? ClassOf(code) : null) ?? BuildingCategory(type);
    }

    /// <summary>
    ///     The legend ordinal a building type gives alone: the class FALL.EXE's town automap table gives code type + 1
    ///     (<see cref="DaggerfallExteriorAutomap.GamePaletteIndex" />), or <see cref="OtherBuilding" /> where it gives none of
    ///     the four; a marker's class where the town automap draws none at its origin (<see cref="MarkerCategory" />).
    /// </summary>
    /// <param name="type">The building type.</param>
    /// <returns>One of <see cref="Shop" />, <see cref="Guild" />, <see cref="Tavern" />, <see cref="House" /> or <see cref="OtherBuilding" />.</returns>
    public static int BuildingCategory(DaggerfallBuildingType type)
    {
        return ClassOf(Code(type)) ?? OtherBuilding;
    }

    /// <summary>
    ///     The automap code at a sub-block's origin: its block's automap pixel at row z / 64 and column x / 64 of the stored
    ///     position, the pixel the composed automap draws under the building's marker; null when the origin lies outside the
    ///     block (25 retail sub-blocks).
    /// </summary>
    /// <param name="block">The block.</param>
    /// <param name="sub">One of its sub-blocks.</param>
    /// <returns>The code, or null.</returns>
    public static byte? OriginCode(DaggerfallRmbBlock block, DaggerfallRmbSubRecord sub)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(sub);
        if (sub.XPos is < 0 or >= DaggerfallRmbBlock.UnitsPerBlock || sub.ZPos is < 0 or >= DaggerfallRmbBlock.UnitsPerBlock)
        {
            return null;
        }

        return block.AutoMap.Span[sub.ZPos / UnitsPerAutomapPixel * DaggerfallRmbBlock.AutoMapSize +
                                  sub.XPos / UnitsPerAutomapPixel];
    }

    /// <summary>The PAL.RAW entry of a building class, or null for a block category and <see cref="OtherBuilding" />.</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <returns>The palette index, or null.</returns>
    public static byte? ClassPaletteIndex(int category)
    {
        return category is >= Shop and <= House ? ClassIndices[category - Shop] : null;
    }

    /// <summary>
    ///     What FALL.EXE's town automap draws for a building, for the Inspection panel: the class its marker takes and the
    ///     code that gives it (the one drawn at its sub-block's origin, else its type's) with that code's PAL.RAW entry, and
    ///     the other code; or why it has no class (see <see cref="MarkerCategory" />).
    /// </summary>
    /// <param name="type">The building type the block states for the sub-block.</param>
    /// <param name="originCode">The automap code at the sub-block's origin (<see cref="OriginCode" />), or null outside the block.</param>
    /// <returns>The text.</returns>
    public static string DescribeClass(DaggerfallBuildingType type, byte? originCode)
    {
        var culture = CultureInfo.InvariantCulture;
        var typeCode = Code(type);
        if (originCode is { } code && ClassOf(code) is { } drawn)
        {
            if (code == typeCode)
            {
                return string.Create(culture,
                    $"{Label(drawn)}: code {code} at the sub-block's origin, the building type plus one, is {Entry(drawn)}");
            }

            var typeClass = ClassOf(typeCode) is { } other
                ? string.Create(culture, $"{Label(other)}, PAL.RAW entry 0x{ClassIndices[other - Shop]:X2}")
                : "no class";
            return string.Create(culture,
                $"{Label(drawn)}: code {code} at the sub-block's origin is {Entry(drawn)}; the building type plus one, code {typeCode}, would give {typeClass}");
        }

        var origin = originCode is { } held
            ? string.Create(culture, $"the sub-block's origin holds code {held}, which {NoClass(held)}")
            : "the sub-block's origin lies outside its block";
        return ClassOf(typeCode) is { } category
            ? string.Create(culture, $"{Label(category)}: code {typeCode} (the building type plus one) is {Entry(category)}; {origin}")
            : string.Create(culture, $"none: code {typeCode} (the building type plus one) {NoClass(typeCode)}; {origin}");
    }

    /// <summary>The element identity of a block or building marker (see the type remarks).</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <param name="slot">The block slot, below 2^24.</param>
    /// <param name="ordinal">The sub-block index, or 0 for a block marker.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int category, int slot, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, CategoryCount);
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
        return category >= 0 && category < CategoryCount && ordinal >= 0;
    }

    /// <summary>A block category's color, which PAL.RAW never changes.</summary>
    /// <param name="category">The block's legend ordinal (<see cref="Block" /> or <see cref="MissingBlock" />).</param>
    /// <returns>The straight-alpha color.</returns>
    public static Vector4 BlockColor(int category)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(category, MissingBlock);
        return DaggerfallWorldLegend.Swatch(Hues[category]);
    }

    /// <summary>
    ///     The fill of a block square: its category's color, faint over a resolved block so its automap shows through, and
    ///     stronger over a block BLOCKS.BSA does not resolve, which has no automap.
    /// </summary>
    /// <param name="category">The block's legend ordinal.</param>
    /// <returns>The straight-alpha fill.</returns>
    public static Vector4 BlockFill(int category)
    {
        return BlockColor(category) with { W = category == Block ? 0.06f : 0.2f };
    }

    /// <summary>The legend ordinal of the class the town automap draws a code in, or null for a code it draws in none.</summary>
    private static int? ClassOf(byte code)
    {
        if (DaggerfallExteriorAutomap.GamePaletteIndex(code) is not { } index)
        {
            return null;
        }

        var at = Array.IndexOf(ClassIndices, index);
        return at < 0 ? null : Shop + at;
    }

    /// <summary>The town automap code a building type gives: the type plus one (measured, see the type remarks).</summary>
    private static byte Code(DaggerfallBuildingType type)
    {
        return (byte)((int)type + 1);
    }

    /// <summary>A building class's PAL.RAW entry in the table, as the Inspection names it.</summary>
    private static string Entry(int category)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"PAL.RAW entry 0x{ClassIndices[category - Shop]:X2} in FALL.EXE's town automap table (0x17A103)");
    }

    /// <summary>
    ///     What the town automap does with a code that is no class (sub_27E4F: it skips 0, 250 and 251 and draws any other
    ///     code v in the byte at 0x17A103 + v), as a predicate of that code.
    /// </summary>
    private static string NoClass(byte code)
    {
        if (DaggerfallExteriorAutomap.UndrawnCodes.Contains(code))
        {
            return "is skipped by the town automap (sub_27E4F skips 0, 250 and 251)";
        }

        return code == DaggerfallExteriorAutomap.SkyCode
            ? string.Create(CultureInfo.InvariantCulture,
                $"is PAL.RAW entry 0x{DaggerfallExteriorAutomap.SkyIndex:X2}, the sky entry, no building class")
            : string.Create(CultureInfo.InvariantCulture,
                $"lies past FALL.EXE's 26-byte table, where the town automap draws the byte at 0x17A103 + {code}, data the game keeps for other uses (not modeled; no retail block holds one)");
    }

    /// <summary>A category's label; a building class's is the game color key's (<see cref="DaggerfallExteriorAutomap.GameColorKey" />).</summary>
    private static string Label(int category)
    {
        return category switch
        {
            Block => "Blocks",
            MissingBlock => "Blocks not in BLOCKS.BSA",
            OtherBuilding => "Other buildings (no town automap class)",
            _ => DaggerfallExteriorAutomap.GameColorKey.First(key => key.PaletteIndex == ClassIndices[category - Shop]).Label
        };
    }
}
