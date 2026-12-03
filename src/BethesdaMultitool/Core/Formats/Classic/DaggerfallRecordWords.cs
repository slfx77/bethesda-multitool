namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The words of the Daggerfall record views that the 1995 demos' region tables need beyond the shared ones
///     (<see cref="DaggerfallRecordViews" />, DF95-REGION-TABLES): every constant here is a resource key of
///     Strings/en-US/Resources.resw, all of them named "DaggerfallRecord_" and the constant's name, read from the
///     English catalog through <see cref="ClassicRecordWords.Get" /> and <see cref="ClassicRecordWords.Format" /> as
///     every classic record view's words are (the Records model is English throughout). The views also use the shared
///     words of <see cref="ClassicRecordWords" /> (Region, Index, Location, Locations, Dungeon, Dungeons, Type,
///     Location ID, Map, Exterior, Size in blocks, Doors, Buildings, Blocks, Name, By type). The words are ours:
///     FALL.EXE shows none of these records.
/// </summary>
internal static class DaggerfallRecordWords
{
    internal const string AuthoredPixel = "DaggerfallRecord_AuthoredPixel";
    internal const string AuthoredPixelValue = "DaggerfallRecord_AuthoredPixelValue";
    internal const string AuthoredWorld = "DaggerfallRecord_AuthoredWorld";
    internal const string AuthoredWorldValue = "DaggerfallRecord_AuthoredWorldValue";
    internal const string Config = "DaggerfallRecord_Config";
    internal const string ConfigValue = "DaggerfallRecord_ConfigValue";
    internal const string DungeonModeValue = "DaggerfallRecord_DungeonModeValue";
    internal const string ExteriorModeValue = "DaggerfallRecord_ExteriorModeValue";
    internal const string Footprint = "DaggerfallRecord_Footprint";
    internal const string FootprintValue = "DaggerfallRecord_FootprintValue";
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
}
