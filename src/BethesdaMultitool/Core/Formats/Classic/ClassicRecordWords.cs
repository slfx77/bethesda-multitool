using System.Globalization;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The words of the classic record views (<see cref="ClassicRecordViews" />): every constant here is a resource key
///     of Strings/en-US/Resources.resw, all of them named "ClassicRecord_" and the constant's name, one key per English
///     text whatever its role (a section's title, a row's label, a record's kind, a value's format). They are read
///     from the English catalog, as the Records model is English throughout (QuestStageFlagNames,
///     WeatherColorCategoryNames). The words are ours: no classic game shows these records.
/// </summary>
internal static class ClassicRecordWords
{
    internal const string Actions = "ClassicRecord_Actions";
    internal const string Ambient = "ClassicRecord_Ambient";
    internal const string AsStored = "ClassicRecord_AsStored";
    internal const string AudioLength = "ClassicRecord_AudioLength";
    internal const string Author = "ClassicRecord_Author";
    internal const string AuthoredIn = "ClassicRecord_AuthoredIn";
    internal const string Bits = "ClassicRecord_Bits";
    internal const string Block = "ClassicRecord_Block";
    internal const string Blocks = "ClassicRecord_Blocks";
    internal const string Book = "ClassicRecord_Book";
    internal const string Bounds = "ClassicRecord_Bounds";
    internal const string BoundsValue = "ClassicRecord_BoundsValue";
    internal const string BoxScales = "ClassicRecord_BoxScales";
    internal const string BpmValue = "ClassicRecord_BpmValue";
    internal const string BsiFileBytesValue = "ClassicRecord_BsiFileBytesValue";
    internal const string Buildings = "ClassicRecord_Buildings";
    internal const string ByKind = "ClassicRecord_ByKind";
    internal const string ByType = "ClassicRecord_ByType";
    internal const string BytesValue = "ClassicRecord_BytesValue";
    internal const string Ceiling = "ClassicRecord_Ceiling";
    internal const string CeilingLines = "ClassicRecord_CeilingLines";
    internal const string CellSize = "ClassicRecord_CellSize";
    internal const string ChosenBy = "ClassicRecord_ChosenBy";
    internal const string Clocks = "ClassicRecord_Clocks";
    internal const string Code = "ClassicRecord_Code";
    internal const string Codes = "ClassicRecord_Codes";
    internal const string ColumnLabel = "ClassicRecord_ColumnLabel";
    internal const string ColumnValue = "ClassicRecord_ColumnValue";
    internal const string Columns = "ClassicRecord_Columns";
    internal const string Creature = "ClassicRecord_Creature";
    internal const string DeclaredFrames = "ClassicRecord_DeclaredFrames";
    internal const string DelayValue = "ClassicRecord_DelayValue";
    internal const string Diagnostics = "ClassicRecord_Diagnostics";
    internal const string Discovered = "ClassicRecord_Discovered";
    internal const string DistinctModels = "ClassicRecord_DistinctModels";
    internal const string DoorKeys = "ClassicRecord_DoorKeys";
    internal const string Doors = "ClassicRecord_Doors";
    internal const string DrawScale = "ClassicRecord_DrawScale";
    internal const string DrawnFlats = "ClassicRecord_DrawnFlats";
    internal const string Dungeon = "ClassicRecord_Dungeon";
    internal const string DungeonType = "ClassicRecord_DungeonType";
    internal const string Dungeons = "ClassicRecord_Dungeons";
    internal const string EditorId = "ClassicRecord_EditorId";
    internal const string EndBlock = "ClassicRecord_EndBlock";
    internal const string EndTick = "ClassicRecord_EndTick";
    internal const string Exterior = "ClassicRecord_Exterior";
    internal const string ExteriorFlags = "ClassicRecord_ExteriorFlags";
    internal const string Far = "ClassicRecord_Far";
    internal const string Fields = "ClassicRecord_Fields";
    internal const string FileSize = "ClassicRecord_FileSize";
    internal const string FirstStart = "ClassicRecord_FirstStart";
    internal const string Flags = "ClassicRecord_Flags";
    internal const string FlatAtValue = "ClassicRecord_FlatAtValue";
    internal const string FlatNumberValue = "ClassicRecord_FlatNumberValue";
    internal const string FlatOrdinal = "ClassicRecord_FlatOrdinal";
    internal const string Flats = "ClassicRecord_Flats";
    internal const string FlatsDrawnValue = "ClassicRecord_FlatsDrawnValue";
    internal const string FlatsNoShow = "ClassicRecord_FlatsNoShow";
    internal const string FloorTextures = "ClassicRecord_FloorTextures";
    internal const string Foes = "ClassicRecord_Foes";
    internal const string FogInterior = "ClassicRecord_FogInterior";
    internal const string FormId = "ClassicRecord_FormId";
    internal const string FramePeriod = "ClassicRecord_FramePeriod";
    internal const string FrameSize = "ClassicRecord_FrameSize";
    internal const string Frames = "ClassicRecord_Frames";
    internal const string GroundTextures = "ClassicRecord_GroundTextures";
    internal const string Haze = "ClassicRecord_Haze";
    internal const string HeaderDelay = "ClassicRecord_HeaderDelay";
    internal const string HeaderWords = "ClassicRecord_HeaderWords";
    internal const string Height = "ClassicRecord_Height";
    internal const string Id = "ClassicRecord_Id";
    internal const string Identity = "ClassicRecord_Identity";
    internal const string Image = "ClassicRecord_Image";
    internal const string ImageSize = "ClassicRecord_ImageSize";
    internal const string ImageStillValue = "ClassicRecord_ImageStillValue";
    internal const string ImageValue = "ClassicRecord_ImageValue";
    internal const string Images = "ClassicRecord_Images";
    internal const string Index = "ClassicRecord_Index";
    internal const string InputCursor = "ClassicRecord_InputCursor";
    internal const string Items = "ClassicRecord_Items";
    internal const string Key = "ClassicRecord_Key";
    internal const string KeyValue = "ClassicRecord_KeyValue";
    internal const string Kind = "ClassicRecord_Kind";
    internal const string LargestTrack = "ClassicRecord_LargestTrack";
    internal const string Latitude = "ClassicRecord_Latitude";
    internal const string Length = "ClassicRecord_Length";
    internal const string Level = "ClassicRecord_Level";
    internal const string LevelRadiusValue = "ClassicRecord_LevelRadiusValue";
    internal const string Levels = "ClassicRecord_Levels";
    internal const string LevelsTable = "ClassicRecord_LevelsTable";
    internal const string LightValue = "ClassicRecord_LightValue";
    internal const string Lights = "ClassicRecord_Lights";
    internal const string LineNumber = "ClassicRecord_LineNumber";
    internal const string Lines = "ClassicRecord_Lines";
    internal const string ListedIn = "ClassicRecord_ListedIn";
    internal const string Listing = "ClassicRecord_Listing";
    internal const string Location = "ClassicRecord_Location";
    internal const string LocationId = "ClassicRecord_LocationId";
    internal const string Locations = "ClassicRecord_Locations";
    internal const string Longitude = "ClassicRecord_Longitude";
    internal const string Loop = "ClassicRecord_Loop";
    internal const string LoopValue = "ClassicRecord_LoopValue";
    internal const string LooseFile = "ClassicRecord_LooseFile";
    internal const string Map = "ClassicRecord_Map";
    internal const string MapPixel = "ClassicRecord_MapPixel";
    internal const string MapTableKey = "ClassicRecord_MapTableKey";
    internal const string MarkerFlatValue = "ClassicRecord_MarkerFlatValue";
    internal const string Markers = "ClassicRecord_Markers";
    internal const string MarkersNote = "ClassicRecord_MarkersNote";
    internal const string MenuIds = "ClassicRecord_MenuIds";
    internal const string Mesh = "ClassicRecord_Mesh";
    internal const string Meshes = "ClassicRecord_Meshes";
    internal const string MessageRecords = "ClassicRecord_MessageRecords";
    internal const string Messages = "ClassicRecord_Messages";
    internal const string Models = "ClassicRecord_Models";
    internal const string Movie = "ClassicRecord_Movie";
    internal const string Name = "ClassicRecord_Name";
    internal const string Naughty = "ClassicRecord_Naughty";
    internal const string NeverReadValue = "ClassicRecord_NeverReadValue";
    internal const string No = "ClassicRecord_No";
    internal const string NoSkySheetValue = "ClassicRecord_NoSkySheetValue";
    internal const string NoTableLine = "ClassicRecord_NoTableLine";
    internal const string NoTextureNameValue = "ClassicRecord_NoTextureNameValue";
    internal const string None = "ClassicRecord_None";
    internal const string NotDecoded = "ClassicRecord_NotDecoded";
    internal const string Note = "ClassicRecord_Note";
    internal const string NoteOns = "ClassicRecord_NoteOns";
    internal const string Npcs = "ClassicRecord_Npcs";
    internal const string ObjectData = "ClassicRecord_ObjectData";
    internal const string ObjectId = "ClassicRecord_ObjectId";
    internal const string ObjectLists = "ClassicRecord_ObjectLists";
    internal const string ObjectListsUsed = "ClassicRecord_ObjectListsUsed";
    internal const string ObjectNumberValue = "ClassicRecord_ObjectNumberValue";
    internal const string Objects = "ClassicRecord_Objects";
    internal const string Opcodes = "ClassicRecord_Opcodes";
    internal const string Pages = "ClassicRecord_Pages";
    internal const string PairValue = "ClassicRecord_PairValue";
    internal const string People = "ClassicRecord_People";
    internal const string PeriodValue = "ClassicRecord_PeriodValue";
    internal const string PlacedFromValue = "ClassicRecord_PlacedFromValue";
    internal const string PlacedNowhereValue = "ClassicRecord_PlacedNowhereValue";
    internal const string PlacedValue = "ClassicRecord_PlacedValue";
    internal const string Placements = "ClassicRecord_Placements";
    internal const string Places = "ClassicRecord_Places";
    internal const string Planes = "ClassicRecord_Planes";
    internal const string PlanesOnValue = "ClassicRecord_PlanesOnValue";
    internal const string PointValue = "ClassicRecord_PointValue";
    internal const string Points = "ClassicRecord_Points";
    internal const string ProbableText = "ClassicRecord_ProbableText";
    internal const string Program = "ClassicRecord_Program";
    internal const string ProgramSize = "ClassicRecord_ProgramSize";
    internal const string Province = "ClassicRecord_Province";
    internal const string ProvinceMapPosition = "ClassicRecord_ProvinceMapPosition";
    internal const string Quest = "ClassicRecord_Quest";
    internal const string Radius = "ClassicRecord_Radius";
    internal const string RecordType = "ClassicRecord_RecordType";
    internal const string References = "ClassicRecord_References";
    internal const string Region = "ClassicRecord_Region";
    internal const string Riddles = "ClassicRecord_Riddles";
    internal const string Rows = "ClassicRecord_Rows";
    internal const string SampleFormat = "ClassicRecord_SampleFormat";
    internal const string Samples = "ClassicRecord_Samples";
    internal const string ScatteredTasks = "ClassicRecord_ScatteredTasks";
    internal const string Scenery = "ClassicRecord_Scenery";
    internal const string SecondsValue = "ClassicRecord_SecondsValue";
    internal const string Section3 = "ClassicRecord_Section3";
    internal const string ShownOnMap = "ClassicRecord_ShownOnMap";
    internal const string Size = "ClassicRecord_Size";
    internal const string Size3Value = "ClassicRecord_Size3Value";
    internal const string SizeInBlocks = "ClassicRecord_SizeInBlocks";
    internal const string SizeValue = "ClassicRecord_SizeValue";
    internal const string SkySheet = "ClassicRecord_SkySheet";
    internal const string Slot = "ClassicRecord_Slot";
    internal const string SnapGrids = "ClassicRecord_SnapGrids";
    internal const string SolidColor = "ClassicRecord_SolidColor";
    internal const string SolidColorValue = "ClassicRecord_SolidColorValue";
    internal const string Song = "ClassicRecord_Song";
    internal const string Sound = "ClassicRecord_Sound";
    internal const string SoundId = "ClassicRecord_SoundId";
    internal const string Sounds = "ClassicRecord_Sounds";
    internal const string Source = "ClassicRecord_Source";
    internal const string SourceName = "ClassicRecord_SourceName";
    internal const string Start = "ClassicRecord_Start";
    internal const string StartMarker = "ClassicRecord_StartMarker";
    internal const string StartRecordValue = "ClassicRecord_StartRecordValue";
    internal const string States = "ClassicRecord_States";
    internal const string StoredPrice = "ClassicRecord_StoredPrice";
    internal const string Strings = "ClassicRecord_Strings";
    internal const string SubBlocks = "ClassicRecord_SubBlocks";
    internal const string Symbols = "ClassicRecord_Symbols";
    internal const string TableLine = "ClassicRecord_TableLine";
    internal const string Tag = "ClassicRecord_Tag";
    internal const string TalkClickActionValue = "ClassicRecord_TalkClickActionValue";
    internal const string TalkClickNoActionValue = "ClassicRecord_TalkClickNoActionValue";
    internal const string TalkClickNoSetValue = "ClassicRecord_TalkClickNoSetValue";
    internal const string TalkClickNoVerbValue = "ClassicRecord_TalkClickNoVerbValue";
    internal const string TalkClickSetValue = "ClassicRecord_TalkClickSetValue";
    internal const string TalkFlagSetterValue = "ClassicRecord_TalkFlagSetterValue";
    internal const string TalkFlags = "ClassicRecord_TalkFlags";
    internal const string TalkIgnoredValue = "ClassicRecord_TalkIgnoredValue";
    internal const string TalkLocals = "ClassicRecord_TalkLocals";
    internal const string TalkMissingValue = "ClassicRecord_TalkMissingValue";
    internal const string TalkNeverFiresValue = "ClassicRecord_TalkNeverFiresValue";
    internal const string TalkNeverReadValue = "ClassicRecord_TalkNeverReadValue";
    internal const string TalkNeverTrueValue = "ClassicRecord_TalkNeverTrueValue";
    internal const string TalkPastFileValue = "ClassicRecord_TalkPastFileValue";
    internal const string TalkReadNote = "ClassicRecord_TalkReadNote";
    internal const string TalkSharedValue = "ClassicRecord_TalkSharedValue";
    internal const string TalkSpanValue = "ClassicRecord_TalkSpanValue";
    internal const string TalkStarts = "ClassicRecord_TalkStarts";
    internal const string TalkStartsNote = "ClassicRecord_TalkStartsNote";
    internal const string TalkStatusValue = "ClassicRecord_TalkStatusValue";
    internal const string TalkTable = "ClassicRecord_TalkTable";
    internal const string TalkerNamedValue = "ClassicRecord_TalkerNamedValue";
    internal const string Talkers = "ClassicRecord_Talkers";
    internal const string Tasks = "ClassicRecord_Tasks";
    internal const string TemplateEntry = "ClassicRecord_TemplateEntry";
    internal const string Tempo = "ClassicRecord_Tempo";
    internal const string Text = "ClassicRecord_Text";
    internal const string TextEntries = "ClassicRecord_TextEntries";
    internal const string Texts = "ClassicRecord_Texts";
    internal const string TextureEntryValue = "ClassicRecord_TextureEntryValue";
    internal const string TextureFileValue = "ClassicRecord_TextureFileValue";
    internal const string TextureKeys = "ClassicRecord_TextureKeys";
    internal const string TextureNotReadValue = "ClassicRecord_TextureNotReadValue";
    internal const string TexturePrefixValue = "ClassicRecord_TexturePrefixValue";
    internal const string TextureRecordValue = "ClassicRecord_TextureRecordValue";
    internal const string TextureUnresolvedValue = "ClassicRecord_TextureUnresolvedValue";
    internal const string Textures = "ClassicRecord_Textures";
    internal const string TilesetCopy = "ClassicRecord_TilesetCopy";
    internal const string Title = "ClassicRecord_Title";
    internal const string Tracks = "ClassicRecord_Tracks";
    internal const string Triangles = "ClassicRecord_Triangles";
    internal const string Type = "ClassicRecord_Type";
    internal const string UnknownWord = "ClassicRecord_UnknownWord";
    internal const string Unlisted = "ClassicRecord_Unlisted";
    internal const string UsedBy = "ClassicRecord_UsedBy";
    internal const string Variant = "ClassicRecord_Variant";
    internal const string Variants = "ClassicRecord_Variants";
    internal const string Version = "ClassicRecord_Version";
    internal const string Views = "ClassicRecord_Views";
    internal const string WallTextures = "ClassicRecord_WallTextures";
    internal const string Water = "ClassicRecord_Water";
    internal const string WaterLevel = "ClassicRecord_WaterLevel";
    internal const string WaterOffValue = "ClassicRecord_WaterOffValue";
    internal const string WaterOnValue = "ClassicRecord_WaterOnValue";
    internal const string WorldMapPosition = "ClassicRecord_WorldMapPosition";
    internal const string WorldMapSize = "ClassicRecord_WorldMapSize";
    internal const string WorldPixelId = "ClassicRecord_WorldPixelId";
    internal const string WorldSize = "ClassicRecord_WorldSize";
    internal const string Yes = "ClassicRecord_Yes";

    // The English catalog the Records model's words come from (it is English throughout), as `show` resolves English
    // with no preference (CliText).
    private static readonly Lazy<IStringCatalog> RecordModelWords =
        new(() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    /// <summary>The English text of <paramref name="key" /> (the key itself when the catalog lacks it).</summary>
    /// <param name="key">One of this class's keys.</param>
    /// <returns>The text.</returns>
    internal static string Get(string key)
    {
        return RecordModelWords.Value.GetString(key);
    }

    /// <summary>The English text of <paramref name="key" /> formatted with <paramref name="arguments" />.</summary>
    /// <param name="key">One of this class's value keys ("{0} x {1}").</param>
    /// <param name="arguments">The values, already formatted.</param>
    /// <returns>The text.</returns>
    internal static string Format(string key, params object?[] arguments)
    {
        return RecordModelWords.Value.Format(key, arguments);
    }
}
