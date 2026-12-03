using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The words of the Daggerfall record views beyond the shared ones (<see cref="DaggerfallRecordViews" />): those
///     the 1995 demos' region tables need (DF95-REGION-TABLES), and a location type's words, building type 23's name
///     and a book's tier word (DF-PLACE-TYPE-WORDS). Every constant here is a resource key of
///     Strings/en-US/Resources.resw, all of them named "DaggerfallRecord_" and the constant's name, read from the
///     English catalog through <see cref="ClassicRecordWords.Get" /> and <see cref="ClassicRecordWords.Format" /> as
///     every classic record view's words are (the Records model is English throughout). The views also use the shared
///     words of <see cref="ClassicRecordWords" /> (Region, Index, Location, Locations, Dungeon, Dungeons, Type,
///     Location ID, Map, Exterior, Size in blocks, Doors, Buildings, Blocks, Name, By type). FALL.EXE shows none of
///     these records; the words are ours, except "City Wall", which is FALL.EXE's own name for a building of type 23,
///     and the four travel map groups, which are FALL.EXE's filter buttons' words (Dungeons, Homes, Temples, Towns) in
///     the singular.
/// </summary>
internal static class DaggerfallRecordWords
{
    internal const string AuthoredPixel = "DaggerfallRecord_AuthoredPixel";
    internal const string AuthoredPixelValue = "DaggerfallRecord_AuthoredPixelValue";
    internal const string AuthoredWorld = "DaggerfallRecord_AuthoredWorld";
    internal const string AuthoredWorldValue = "DaggerfallRecord_AuthoredWorldValue";
    internal const string BookTier = "DaggerfallRecord_BookTier";
    internal const string CityWall = "DaggerfallRecord_CityWall";
    internal const string Config = "DaggerfallRecord_Config";
    internal const string ConfigValue = "DaggerfallRecord_ConfigValue";
    internal const string DungeonModeValue = "DaggerfallRecord_DungeonModeValue";
    internal const string ExteriorModeValue = "DaggerfallRecord_ExteriorModeValue";
    internal const string Footprint = "DaggerfallRecord_Footprint";
    internal const string FootprintValue = "DaggerfallRecord_FootprintValue";
    internal const string LocationGroupDungeon = "DaggerfallRecord_LocationGroupDungeon";
    internal const string LocationGroupHome = "DaggerfallRecord_LocationGroupHome";
    internal const string LocationGroupTemple = "DaggerfallRecord_LocationGroupTemple";
    internal const string LocationGroupTown = "DaggerfallRecord_LocationGroupTown";
    internal const string LocationTypeCity = "DaggerfallRecord_LocationTypeCity";
    internal const string LocationTypeCoven = "DaggerfallRecord_LocationTypeCoven";
    internal const string LocationTypeCult = "DaggerfallRecord_LocationTypeCult";
    internal const string LocationTypeFarm = "DaggerfallRecord_LocationTypeFarm";
    internal const string LocationTypeGraveyard = "DaggerfallRecord_LocationTypeGraveyard";
    internal const string LocationTypeHamlet = "DaggerfallRecord_LocationTypeHamlet";
    internal const string LocationTypeKeep = "DaggerfallRecord_LocationTypeKeep";
    internal const string LocationTypeLabyrinth = "DaggerfallRecord_LocationTypeLabyrinth";
    internal const string LocationTypePoor = "DaggerfallRecord_LocationTypePoor";
    internal const string LocationTypeRuin = "DaggerfallRecord_LocationTypeRuin";
    internal const string LocationTypeTavern = "DaggerfallRecord_LocationTypeTavern";
    internal const string LocationTypeTemple = "DaggerfallRecord_LocationTypeTemple";
    internal const string LocationTypeValue = "DaggerfallRecord_LocationTypeValue";
    internal const string LocationTypeVillage = "DaggerfallRecord_LocationTypeVillage";
    internal const string LocationTypeWealthy = "DaggerfallRecord_LocationTypeWealthy";
    internal const string LocationTypeYourShip = "DaggerfallRecord_LocationTypeYourShip";
    internal const string MapIndexKey = "DaggerfallRecord_MapIndexKey";
    internal const string MapMode = "DaggerfallRecord_MapMode";
    internal const string MapTablePosition = "DaggerfallRecord_MapTablePosition";
    internal const string NameLetter = "DaggerfallRecord_NameLetter";
    internal const string NamedByProgramValue = "DaggerfallRecord_NamedByProgramValue";
    internal const string NoRegionNameValue = "DaggerfallRecord_NoRegionNameValue";
    internal const string NotShippedValue = "DaggerfallRecord_NotShippedValue";
    internal const string Position = "DaggerfallRecord_Position";
    internal const string RegionTables = "DaggerfallRecord_RegionTables";
    internal const string RmbBlocks = "DaggerfallRecord_RmbBlocks";
    internal const string Serial = "DaggerfallRecord_Serial";
    internal const string StartBlockValue = "DaggerfallRecord_StartBlockValue";
    internal const string TableBit25 = "DaggerfallRecord_TableBit25";
    internal const string TableIndex = "DaggerfallRecord_TableIndex";
    internal const string TypeValue = "DaggerfallRecord_TypeValue";
    internal const string UnknownModeValue = "DaggerfallRecord_UnknownModeValue";
    internal const string UnnamedValue = "DaggerfallRecord_UnnamedValue";

    /// <summary>
    ///     The location types in the order a region lists them: FALL.EXE's travel map groups in its filter buttons'
    ///     order (dungeons, homes, temples, towns), each group's types in type order, then the player's ships, which
    ///     the tables leave out (<see cref="DaggerfallWorldLegend.Category" />, the world map legend's order).
    /// </summary>
    internal static IReadOnlyList<DaggerfallLocationType> LocationTypesInListOrder { get; } =
        [.. Enum.GetValues<DaggerfallLocationType>().OrderBy(DaggerfallWorldLegend.Category)];

    /// <summary>
    ///     A location type in words: its travel map group's word in the singular, then the type's own word in
    ///     parentheses, "Town (City)", "Home (Farm)", "Dungeon (Graveyard)"; the type's word alone for the temple type
    ///     (5, the temples group's own type, "Temple", never "Temple (Temple)"; decided by the type, so a translation
    ///     of either word cannot change the shape) and where FALL.EXE's 14-entry tables give the type no group (type
    ///     14, the player's ships, "Your ship"); "Type" and the number for a value the enum does not name ("Type 20").
    ///     The group is the filter group of FALL.EXE's travel map (<see cref="DaggerfallTravelMapColors.Group" />, the
    ///     table at 0x188782).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The words.</returns>
    internal static string LocationType(DaggerfallLocationType type)
    {
        if (TypeKey(type) is not { } typeKey)
        {
            return ClassicRecordWords.Format(TypeValue, ((int)type).ToString(CultureInfo.InvariantCulture));
        }

        var word = ClassicRecordWords.Get(typeKey);
        if (type == DaggerfallLocationType.ReligionTemple || DaggerfallTravelMapColors.Group(type) is not { } group)
        {
            return word;
        }

        return ClassicRecordWords.Format(LocationTypeValue, ClassicRecordWords.Get(GroupKey(group)), word);
    }

    /// <summary>
    ///     A location type as <see cref="DaggerfallRecordSource" /> stores it (the enum's name, "TownCity", or the
    ///     number of a value the enum does not name, "20") in words (<see cref="LocationType" />); any other text in
    ///     spaced words (<see cref="ClassicRecordViewBuilder.SpacedWords" />), and null for no value.
    /// </summary>
    /// <param name="stored">The stored value.</param>
    /// <returns>The words, or null.</returns>
    internal static string? LocationTypeText(object? stored)
    {
        if (stored is not string { Length: > 0 } name)
        {
            return ClassicRecordViewBuilder.ValueText(stored);
        }

        return Enum.TryParse<DaggerfallLocationType>(name, out var type) &&
               string.Equals(type.ToString(), name, StringComparison.Ordinal)
            ? LocationType(type)
            : ClassicRecordViewBuilder.SpacedWords(name);
    }

    /// <summary>
    ///     A building type as <see cref="DaggerfallRecordSource" /> stores it in a count summary (the enum's name,
    ///     "Tavern=2, Town23=1") in words: type 23 (<c>Town23</c>, byte +0x18 of the 26-byte building record = 0x17) is
    ///     FALL.EXE's own "City Wall" (1.07's building namer at 0x8BD50 sends exactly 0x17 to the literal at 0x176DE7;
    ///     the 1.0 CD and the October 1996 demo the same; read 2026-12-02, record-labels/classic/DAGGERFALL.md), every
    ///     other type its stored name in words (<see cref="ClassicRecordViewBuilder.SpacedWords" />, "House For Sale",
    ///     "Town 4"). The game names some particular buildings before it reaches that literal; these views show
    ///     building types only, never a building's own name, so nothing here overrides one.
    /// </summary>
    /// <param name="stored">The stored name.</param>
    /// <returns>The words.</returns>
    internal static string BuildingType(string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return string.Equals(stored, nameof(DaggerfallBuildingType.Town23), StringComparison.Ordinal)
            ? ClassicRecordWords.Get(CityWall)
            : ClassicRecordViewBuilder.SpacedWords(stored);
    }

    /// <summary>The resource key of a type's own word, or null for a value the enum does not name.</summary>
    private static string? TypeKey(DaggerfallLocationType type)
    {
        return type switch
        {
            DaggerfallLocationType.TownCity => LocationTypeCity,
            DaggerfallLocationType.TownHamlet => LocationTypeHamlet,
            DaggerfallLocationType.TownVillage => LocationTypeVillage,
            DaggerfallLocationType.HomeFarms => LocationTypeFarm,
            DaggerfallLocationType.DungeonLabyrinth => LocationTypeLabyrinth,
            DaggerfallLocationType.ReligionTemple => LocationTypeTemple,
            DaggerfallLocationType.Tavern => LocationTypeTavern,
            DaggerfallLocationType.DungeonKeep => LocationTypeKeep,
            DaggerfallLocationType.HomeWealthy => LocationTypeWealthy,
            DaggerfallLocationType.ReligionCult => LocationTypeCult,
            DaggerfallLocationType.DungeonRuin => LocationTypeRuin,
            DaggerfallLocationType.HomePoor => LocationTypePoor,
            DaggerfallLocationType.Graveyard => LocationTypeGraveyard,
            DaggerfallLocationType.Coven => LocationTypeCoven,
            DaggerfallLocationType.HomeYourShips => LocationTypeYourShip,
            _ => null
        };
    }

    /// <summary>The resource key of a travel map group's word in the singular.</summary>
    private static string GroupKey(DaggerfallTravelMapGroup group)
    {
        return group switch
        {
            DaggerfallTravelMapGroup.Dungeons => LocationGroupDungeon,
            DaggerfallTravelMapGroup.Homes => LocationGroupHome,
            DaggerfallTravelMapGroup.Temples => LocationGroupTemple,
            DaggerfallTravelMapGroup.Towns => LocationGroupTown,
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Not a travel map filter group.")
        };
    }
}
