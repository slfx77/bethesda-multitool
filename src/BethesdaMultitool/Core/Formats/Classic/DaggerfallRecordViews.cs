using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Daggerfall's synthesized record types (<see cref="DaggerfallRecordSource" />), each
///     field the source stores under a label, in a value format, and a place linked to the record it names:
///     <list type="bullet">
///         <item>
///             <c>DREG</c>: its dungeon count and locations by type (in the travel map's group order,
///             <see cref="DaggerfallRecordWords.LocationTypesInListOrder" />); its locations, each a link to its
///             <c>DLOC</c> with its type; its index (Advanced).
///         </item>
///         <item>
///             <c>DLOC</c>: its region as a link to the <c>DREG</c>, its type and whether it is known at the start; its
///             map pixel (and a 1996 demo's world size), longitude and latitude; its exterior (blocks, doors,
///             buildings by type) and dungeon (type, blocks, doors); its location id, world pixel id, map table key
///             and exterior flags byte (Advanced).
///         </item>
///         <item>
///             <c>DTXT</c>, <c>DBOK</c>: the text's id, size and variants; the book's author, stored price, flag and
///             pages, and its minimum random-book tier (Advanced).
///         </item>
///         <item>
///             <c>DMSH</c>, <c>DBLK</c>: a mesh's object id, version, geometry counts, radius, size and textures (the
///             TEXTURE file and record); a block's kind, size, source and contents (RMB or RDB).
///         </item>
///         <item>
///             <c>DSND</c>, <c>DMUS</c>, <c>DVID</c>: a sound's id, length, samples and format; a song's length, loop,
///             tracks, tempo and names; a movie's frame size, frames, audio and header delay (in 185-sample units).
///         </item>
///         <item>
///             <c>DQST</c> (the Fields view of the quest page's switch): the program's size and record counts, opcodes,
///             diagnostics, references, messages and listing (as code); its header words (Advanced).
///         </item>
///     </list>
///     A 1995 demo's <c>DREG</c> and <c>DLOC</c> (they hold <c>RegionTables</c>,
///     <see cref="DaggerfallRecordSource.BuildDemoRegionRecord" />) take their own views: the region's Z.CFG keys, map
///     mode, authored world, location types as numbers and its locations as links; a location's table fields,
///     position, authored map pixel, footprint, buildings, RMB block names and, for the one over the dungeon, the
///     dungeon's blocks by their stored cells, each linked to its <c>DBLK</c>. Their words beyond the shared ones are
///     <see cref="DaggerfallRecordWords" />.
///     A creature (<c>DCRT</c>) and any other type take the fields list (<see cref="ClassicRecordViews.Generic" />).
///     A location type reads as its travel map group and its own word, "Town (City)", "Home (Farm)", "Temple"
///     (<see cref="DaggerfallRecordWords.LocationType" />); a building of type 23 as FALL.EXE's "City Wall"
///     (<see cref="DaggerfallRecordWords.BuildingType" />); other type names are the record's stored names in words
///     (<see cref="ClassicRecordViewBuilder.SpacedWords" />, "Human Stronghold", "House For Sale"), ours, as FALL.EXE's
///     own words for them were not read.
/// </summary>
internal static class DaggerfallRecordViews
{
    /// <summary>What joins a quest's reference summaries (DaggerfallRecordSource.BuildQuestRecord).</summary>
    private const string ReferenceSeparator = "; ";

    /// <summary>The view of a Daggerfall record, or null for a type this class does not know.</summary>
    /// <param name="record">The record.</param>
    /// <param name="links">The links of the record's collection.</param>
    /// <returns>The view, or null.</returns>
    internal static RecordDetailModel? Build(GenericEsmRecord record, ClassicRecordLinks links)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(links);
        var domain = ClassicFormIdScheme.DomainOf(record.FormId);
        return record.RecordType switch
        {
            DaggerfallRecordSource.RegionRecordType when domain == DaggerfallRecordSource.RegionDomain
                => IsDemo(record) ? DemoRegion(record, links) : Region(record, links),
            DaggerfallRecordSource.LocationRecordType when domain == DaggerfallRecordSource.LocationDomain
                => IsDemo(record) ? DemoLocation(record, links) : Location(record, links),
            DaggerfallRecordSource.TextRecordType when domain == DaggerfallRecordSource.TextDomain => Text(record),
            DaggerfallRecordSource.BookRecordType when domain == DaggerfallRecordSource.BookDomain => Book(record),
            DaggerfallRecordSource.MeshRecordType when domain == DaggerfallRecordSource.MeshDomain => Mesh(record),
            DaggerfallRecordSource.BlockRecordType when domain == DaggerfallRecordSource.BlockDomain => Block(record),
            DaggerfallRecordSource.QuestRecordType when domain == DaggerfallRecordSource.QuestDomain => Quest(record),
            DaggerfallRecordSource.SoundRecordType when domain == DaggerfallRecordSource.SoundDomain => Sound(record),
            DaggerfallRecordSource.MusicRecordType when domain == DaggerfallRecordSource.MusicDomain => Song(record),
            DaggerfallRecordSource.VideoRecordType when domain == DaggerfallRecordSource.VideoDomain => Movie(record),
            _ => null
        };
    }

    private static RecordDetailModel Region(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Region);
        view.Count(ClassicRecordWords.Dungeons, "Dungeons");
        view.Number(ClassicRecordWords.Index, "RegionIndex", true);
        var types = new List<RecordDetailListItem>();
        foreach (var type in DaggerfallRecordWords.LocationTypesInListOrder)
        {
            if (ClassicRecordViewBuilder.CountText(view.Read(type.ToString())) is { } count)
            {
                types.Add(ClassicRecordViewBuilder.Item(DaggerfallRecordWords.LocationType(type), count));
            }
        }

        view.List(ClassicRecordWords.ByType, types);
        view.Section(ClassicRecordWords.Locations);
        view.ListCount(ClassicRecordWords.Locations, "Locations");
        view.List(ClassicRecordWords.Locations, links.ChildrenOf(record.FormId)
            .Select(location => ClassicRecordViewBuilder.Item(location.FullName ?? location.EditorId ?? string.Empty,
                DaggerfallRecordWords.LocationTypeText(location.Fields.GetValueOrDefault("Type")) ?? string.Empty,
                location.FormId))
            .ToList());
        return view.Build();
    }

    private static RecordDetailModel Location(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Location);
        var region = ClassicRecordLinks.ParentOf(BethesdaGame.Daggerfall, record);
        view.Link(ClassicRecordWords.Region, "Region",
            region is { } regionId && links.Contains(regionId) ? regionId : null);
        view.Row(ClassicRecordWords.Type, DaggerfallRecordWords.LocationTypeText(view.Read("Type")));
        view.YesNo(ClassicRecordWords.Discovered, "Discovered");
        view.Number(ClassicRecordWords.LocationId, "LocationId", true);
        view.Number(ClassicRecordWords.WorldPixelId, "WorldPixelId", true);
        view.Text(ClassicRecordWords.MapTableKey, "Key", true);
        view.Text(ClassicRecordWords.ExteriorFlags, "ExteriorFlags", true);

        view.Section(ClassicRecordWords.Map);
        view.Pair(ClassicRecordWords.MapPixel, ClassicRecordWords.PointValue, "MapX", "MapY");
        view.Text(ClassicRecordWords.WorldSize, "WorldSize");
        view.Number(ClassicRecordWords.Longitude, "Longitude");
        view.Number(ClassicRecordWords.Latitude, "Latitude");

        view.Section(ClassicRecordWords.Exterior);
        view.Pair(ClassicRecordWords.SizeInBlocks, ClassicRecordWords.SizeValue, "BlocksWide", "BlocksHigh");
        view.Count(ClassicRecordWords.Doors, "Doors");
        view.Count(ClassicRecordWords.Buildings, "Buildings");
        view.List(ClassicRecordWords.Buildings, BuildingItems(view.Read("BuildingTypes")));

        view.Section(ClassicRecordWords.Dungeon);
        view.Words(ClassicRecordWords.DungeonType, "DungeonType");
        view.Count(ClassicRecordWords.Blocks, "DungeonBlocks");
        view.Count(ClassicRecordWords.Doors, "DungeonDoors");
        return view.Build();
    }

    /// <summary>Whether a region or location record came from a 1995 demo's region tables.</summary>
    private static bool IsDemo(GenericEsmRecord record)
    {
        return record.Fields.ContainsKey("RegionTables");
    }

    /// <summary>
    ///     A 1995 demo's region: its index, a name row saying the tables hold none, the four tables, Z.CFG's keys, the
    ///     map mode the mapfile key sets, the authored world, its dungeons and its locations by raw type number; then
    ///     its locations, each linked to its <c>DLOC</c> under its name (or "Location" and its id) with its type.
    /// </summary>
    private static RecordDetailModel DemoRegion(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Region);
        view.Number(ClassicRecordWords.Index, "RegionIndex");
        view.Row(ClassicRecordWords.Name, ClassicRecordWords.Get(DaggerfallRecordWords.NoRegionNameValue));
        view.Text(DaggerfallRecordWords.RegionTables, "RegionTables");
        var region = ClassicRecordViewBuilder.NumberText(view.Read("ConfigRegion"));
        var startMap = ClassicRecordViewBuilder.NumberText(view.Read("ConfigStartMap"));
        var mapFile = view.Read("ConfigMapFile") as string;
        view.Row(DaggerfallRecordWords.Config, region is null || startMap is null
            ? null
            : ClassicRecordWords.Format(DaggerfallRecordWords.ConfigValue, region, startMap,
                mapFile ?? ClassicRecordWords.Get(ClassicRecordWords.None)));
        view.Row(DaggerfallRecordWords.MapMode, mapFile switch
        {
            null => ClassicRecordWords.Get(DaggerfallRecordWords.ExteriorModeValue),
            "d" => ClassicRecordWords.Get(DaggerfallRecordWords.DungeonModeValue),
            _ => ClassicRecordWords.Format(DaggerfallRecordWords.UnknownModeValue, mapFile)
        });
        var width = ClassicRecordViewBuilder.NumberText(view.Read("AuthoredWidth"));
        var height = ClassicRecordViewBuilder.NumberText(view.Read("AuthoredHeight"));
        view.Row(DaggerfallRecordWords.AuthoredWorld, width is null || height is null
            ? null
            : ClassicRecordWords.Format(DaggerfallRecordWords.AuthoredWorldValue, width, height));
        view.Count(ClassicRecordWords.Dungeons, "Dungeons");
        view.List(ClassicRecordWords.ByType, TypeItems(view.Read("Types")));
        view.Section(ClassicRecordWords.Locations);
        view.ListCount(ClassicRecordWords.Locations, "Locations");
        view.List(ClassicRecordWords.Locations, links.ChildrenOf(record.FormId)
            .Select(location => ClassicRecordViewBuilder.Item(DemoLocationLabel(location),
                location.Fields.GetValueOrDefault("TypeNumber") is { } type
                    ? ClassicRecordWords.Format(DaggerfallRecordWords.TypeValue,
                        ClassicRecordViewBuilder.NumberText(type))
                    : string.Empty,
                location.FormId))
            .ToList());
        return view.Build();
    }

    /// <summary>
    ///     A 1995 demo's location: its region (linked), type number, location id and tables, with its table index,
    ///     serial, MAPTABLE bit 25 and name letter for Advanced; its position (and MAPTABLE's, stored only when it
    ///     differs from the header's), authored map pixel and MAPINDEX key; its exterior (size, the footprint FALL.EXE
    ///     enters it within, doors, buildings, building types and the RMB block each slot names, labeled "column,
    ///     row"); and, over the dungeon, the dungeon (FALL.EXE's name, location id, position, blocks and doors) and its
    ///     blocks, labeled by their stored cells and linked to their <c>DBLK</c>.
    /// </summary>
    private static RecordDetailModel DemoLocation(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Location);
        var region = ClassicRecordLinks.ParentOf(BethesdaGame.Daggerfall, record);
        view.Link(ClassicRecordWords.Region, "Region",
            region is { } regionId && links.Contains(regionId) ? regionId : null);
        var type = ClassicRecordViewBuilder.NumberText(view.Read("TypeNumber"));
        view.Row(ClassicRecordWords.Type, type is null
            ? null
            : ClassicRecordWords.Format(DaggerfallRecordWords.TypeValue, type));
        view.Number(ClassicRecordWords.LocationId, "LocationId");
        view.Text(DaggerfallRecordWords.RegionTables, "RegionTables");
        view.Number(DaggerfallRecordWords.TableIndex, "TableIndex", true);
        view.Number(DaggerfallRecordWords.Serial, "Serial", true);
        view.Number(DaggerfallRecordWords.TableBit25, "TableBit25", true);
        view.Text(DaggerfallRecordWords.NameLetter, "NameLetter", true);

        view.Section(ClassicRecordWords.Map);
        view.Pair(DaggerfallRecordWords.Position, ClassicRecordWords.PointValue, "X", "Z");
        view.Pair(DaggerfallRecordWords.MapTablePosition, ClassicRecordWords.PointValue, "MapTableX", "MapTableZ");
        var column = ClassicRecordViewBuilder.NumberText(view.Read("PixelColumn"));
        var row = ClassicRecordViewBuilder.NumberText(view.Read("PixelRow"));
        var width = ClassicRecordViewBuilder.NumberText(view.Read("AuthoredWidth"));
        var height = ClassicRecordViewBuilder.NumberText(view.Read("AuthoredHeight"));
        view.Row(DaggerfallRecordWords.AuthoredPixel, column is null || row is null || width is null || height is null
            ? null
            : ClassicRecordWords.Format(DaggerfallRecordWords.AuthoredPixelValue, column, row, width, height));
        view.Number(DaggerfallRecordWords.MapIndexKey, "MapIndexKey");

        view.Section(ClassicRecordWords.Exterior);
        view.Pair(ClassicRecordWords.SizeInBlocks, ClassicRecordWords.SizeValue, "BlocksWide", "BlocksHigh");
        var x0 = ClassicRecordViewBuilder.NumberText(view.Read("FootprintX0"));
        var x1 = ClassicRecordViewBuilder.NumberText(view.Read("FootprintX1"));
        var z0 = ClassicRecordViewBuilder.NumberText(view.Read("FootprintZ0"));
        var z1 = ClassicRecordViewBuilder.NumberText(view.Read("FootprintZ1"));
        view.Row(DaggerfallRecordWords.Footprint, x0 is null || x1 is null || z0 is null || z1 is null
            ? null
            : ClassicRecordWords.Format(DaggerfallRecordWords.FootprintValue, x0, x1, z0, z1));
        view.Count(ClassicRecordWords.Doors, "Doors");
        view.Count(ClassicRecordWords.Buildings, "Buildings");
        view.List(ClassicRecordWords.ByType, TypeItems(view.Read("BuildingTypes")));
        _ = view.Read("RmbBlocksShipped");
        view.List(DaggerfallRecordWords.RmbBlocks, RmbItems(view, record));

        view.Section(ClassicRecordWords.Dungeon);
        var dungeonName = view.Read("DungeonName") as string;
        _ = view.Read("DungeonNameStored");
        view.Row(ClassicRecordWords.Name, dungeonName is null
            ? null
            : ClassicRecordWords.Format(DaggerfallRecordWords.NamedByProgramValue, dungeonName));
        view.Number(ClassicRecordWords.LocationId, "DungeonLocationId");
        view.Pair(DaggerfallRecordWords.Position, ClassicRecordWords.PointValue, "DungeonX", "DungeonZ");
        view.Count(ClassicRecordWords.Blocks, "DungeonBlocks");
        view.Count(ClassicRecordWords.Doors, "DungeonDoors");
        view.List(ClassicRecordWords.Blocks, DungeonBlockItems(view, links));
        return view.Build();
    }

    /// <summary>A 1995 location's label in its region's list: its name, else "Location" and its location id.</summary>
    private static string DemoLocationLabel(GenericEsmRecord location)
    {
        if (!string.IsNullOrEmpty(location.FullName))
        {
            return location.FullName;
        }

        return location.Fields.GetValueOrDefault("LocationId") is { } id
            ? ClassicRecordWords.Format(DaggerfallRecordWords.UnnamedValue, ClassicRecordViewBuilder.NumberText(id))
            : location.EditorId ?? string.Empty;
    }

    /// <summary>A stored raw type summary, "0=19, 6=3": each "Type 0" with its count.</summary>
    private static List<RecordDetailListItem> TypeItems(object? value)
    {
        return ClassicRecordViewBuilder.Pairs(value)
            .Select(pair => ClassicRecordViewBuilder.Item(
                ClassicRecordWords.Format(DaggerfallRecordWords.TypeValue, pair.Name), pair.Value))
            .ToList();
    }

    /// <summary>
    ///     A 1995 location's RMB slots (<c>RmbBlock{k}</c>, <c>RmbBlockReason{k}</c>, <c>RmbBlockShipped{k}</c>), each
    ///     labeled "column, row" (k = row x width + column) and valued with its name, the name "not in this install"
    ///     when the install does not hold it, or why no name forms.
    /// </summary>
    private static List<RecordDetailListItem> RmbItems(ClassicRecordViewBuilder view, GenericEsmRecord record)
    {
        var names = view.ReadNumbered("RmbBlock").ToDictionary(static slot => slot.Number, static slot => slot.Text);
        var reasons = view.ReadNumbered("RmbBlockReason")
            .ToDictionary(static slot => slot.Number, static slot => slot.Text);
        var shipped = view.ReadNumbered("RmbBlockShipped").Select(static slot => slot.Number).ToHashSet();
        var stored = record.Fields.GetValueOrDefault("BlocksWide");
        var width = ClassicRecordViewBuilder.TryInteger(stored, out var wide) && wide > 0 ? wide : 1;
        var items = new List<RecordDetailListItem>();
        foreach (var slot in names.Keys.Concat(reasons.Keys).Distinct().Order())
        {
            var label = ClassicRecordWords.Format(ClassicRecordWords.PointValue,
                (slot % width).ToString(CultureInfo.InvariantCulture),
                (slot / width).ToString(CultureInfo.InvariantCulture));
            string value;
            if (!names.TryGetValue(slot, out var name))
            {
                value = reasons[slot];
            }
            else
            {
                value = shipped.Contains(slot)
                    ? name
                    : ClassicRecordWords.Format(DaggerfallRecordWords.NotShippedValue, name);
            }

            items.Add(ClassicRecordViewBuilder.Item(label, value));
        }

        return items;
    }

    /// <summary>
    ///     A 1995 dungeon's blocks (<c>DungeonBlock{k}</c> and its cell, start and record fields), each labeled by its
    ///     stored cell "x, z", valued with its name (or "name, start block"), and linked to its <c>DBLK</c> when the
    ///     load holds it.
    /// </summary>
    private static List<RecordDetailListItem> DungeonBlockItems(ClassicRecordViewBuilder view, ClassicRecordLinks links)
    {
        var cells = view.ReadNumbered("DungeonBlockCell").ToDictionary(static block => block.Number,
            static block => block.Text);
        var starts = view.ReadNumbered("DungeonBlockStart").Select(static block => block.Number).ToHashSet();
        var targets = new Dictionary<int, uint>();
        foreach (var (number, _) in view.ReadNumbered("DungeonBlockRecord"))
        {
            if (view.Read(string.Create(CultureInfo.InvariantCulture, $"DungeonBlockRecord{number:D2}")) is uint formId)
            {
                targets[number] = formId;
            }
        }

        var items = new List<RecordDetailListItem>();
        foreach (var (number, name) in view.ReadNumbered("DungeonBlock"))
        {
            var value = starts.Contains(number)
                ? ClassicRecordWords.Format(DaggerfallRecordWords.StartBlockValue, name)
                : name;
            uint? target = targets.TryGetValue(number, out var formId) && links.Contains(formId) ? formId : null;
            items.Add(ClassicRecordViewBuilder.Item(cells.GetValueOrDefault(number, string.Empty), value, target));
        }

        return items;
    }

    private static RecordDetailModel Text(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Text);
        view.Number(ClassicRecordWords.Id, "Id");
        view.Bytes(ClassicRecordWords.Size, "Bytes");
        view.YesNo(ClassicRecordWords.InputCursor, "InputCursor");
        view.Section(ClassicRecordWords.Variants);
        view.ListCount(ClassicRecordWords.Variants, "Variants");
        view.List(ClassicRecordWords.Variants, Positional(view.ReadNumbered("Text")));
        return view.Build();
    }

    private static RecordDetailModel Book(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Book);
        view.Text(ClassicRecordWords.Author, "Author");
        view.Count(ClassicRecordWords.StoredPrice, "Price");
        view.YesNo(ClassicRecordWords.Naughty, "Naughty");
        view.Number(DaggerfallRecordWords.BookTier, "Unknown1", true);
        view.Section(ClassicRecordWords.Pages);
        view.ListCount(ClassicRecordWords.Pages, "Pages");
        view.List(ClassicRecordWords.Pages, Positional(view.ReadNumbered("Page")));
        return view.Build();
    }

    private static RecordDetailModel Mesh(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Mesh);
        view.Number(ClassicRecordWords.ObjectId, "ObjectId");
        view.Text(ClassicRecordWords.Version, "Version");
        view.Count(ClassicRecordWords.Points, "Points");
        view.Count(ClassicRecordWords.Planes, "Planes");
        view.Count(ClassicRecordWords.Triangles, "Triangles");
        view.Text(ClassicRecordWords.Radius, "Radius");
        view.Triple(ClassicRecordWords.Size, ClassicRecordWords.Size3Value, "SizeX", "SizeY", "SizeZ");
        view.Count(ClassicRecordWords.ObjectData, "ObjectData");
        view.Section(ClassicRecordWords.Textures);
        view.List(ClassicRecordWords.Textures, Textures(view.Read("Textures")));
        return view.Build();
    }

    /// <summary>
    ///     A mesh's textures as the source stores them, "024:3, 210:0" (TEXTURE archive in three digits, record): each
    ///     "TEXTURE.024" with "record 3". A part of another shape is kept as it is.
    /// </summary>
    private static List<RecordDetailListItem> Textures(object? value)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var (part, _) in ClassicRecordViewBuilder.Pairs(value))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            items.Add(colon > 0 && colon < part.Length - 1
                ? ClassicRecordViewBuilder.Item(
                    ClassicRecordWords.Format(ClassicRecordWords.TextureFileValue, part[..colon]),
                    ClassicRecordWords.Format(ClassicRecordWords.TextureRecordValue, part[(colon + 1)..]))
                : ClassicRecordViewBuilder.Item(string.Empty, part));
        }

        return items;
    }

    private static RecordDetailModel Block(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Block);
        view.Text(ClassicRecordWords.Kind, "Kind");
        view.Bytes(ClassicRecordWords.Size, "Bytes");
        var source = view.Read("Source");
        view.Row(ClassicRecordWords.Source, source is "loose"
            ? ClassicRecordWords.Get(ClassicRecordWords.LooseFile)
            : ClassicRecordViewBuilder.ValueText(source));
        view.Text(ClassicRecordWords.NotDecoded, "DecodeError");
        view.Words(ClassicRecordWords.DungeonType, "DungeonType");
        view.Pair(ClassicRecordWords.ObjectLists, ClassicRecordWords.SizeValue, "Width", "Height");
        view.Count(ClassicRecordWords.ObjectListsUsed, "ListsUsed");
        view.Count(ClassicRecordWords.SubBlocks, "SubBlocks");
        view.Count(ClassicRecordWords.Objects, "Objects");
        view.Count(ClassicRecordWords.Models, "Models");
        view.Count(ClassicRecordWords.DistinctModels, "ModelIds");
        view.Count(ClassicRecordWords.Flats, "Flats");
        view.Count(ClassicRecordWords.People, "People");
        view.Count(ClassicRecordWords.Lights, "Lights");
        view.Count(ClassicRecordWords.Doors, "Doors");
        view.Count(ClassicRecordWords.Actions, "Actions");
        view.Count(ClassicRecordWords.GroundTextures, "GroundTextures");
        view.Count(ClassicRecordWords.Scenery, "Scenery");
        view.Count(ClassicRecordWords.Section3, "Section3", true);
        view.List(ClassicRecordWords.Buildings, BuildingItems(view.Read("BuildingTypes")));
        return view.Build();
    }

    private static RecordDetailModel Sound(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Sound);
        view.Number(ClassicRecordWords.SoundId, "SoundId");
        view.Seconds(ClassicRecordWords.Length, "Seconds");
        view.Count(ClassicRecordWords.Samples, "Samples");
        view.Text(ClassicRecordWords.SampleFormat, "Format");
        return view.Build();
    }

    private static RecordDetailModel Song(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Song);
        view.Seconds(ClassicRecordWords.Length, "Seconds");
        var loopStart = ClassicRecordViewBuilder.SecondsText(view.Read("LoopStartSeconds"));
        var loopEnd = ClassicRecordViewBuilder.SecondsText(view.Read("LoopEndSeconds"));
        view.Row(ClassicRecordWords.Loop, loopStart is null || loopEnd is null
            ? null
            : ClassicRecordWords.Format(ClassicRecordWords.LoopValue, loopStart, loopEnd));
        view.Count(ClassicRecordWords.Tracks, "Tracks");
        view.Bytes(ClassicRecordWords.LargestTrack, "LargestTrack");
        view.Count(ClassicRecordWords.NoteOns, "NoteOns");
        view.Count(ClassicRecordWords.EndTick, "EndTick");
        var tempo = ClassicRecordViewBuilder.NumberText(view.Read("DeclaredBpm"));
        view.Row(ClassicRecordWords.Tempo, tempo is null
            ? null
            : ClassicRecordWords.Format(ClassicRecordWords.BpmValue, tempo));
        view.Text(ClassicRecordWords.SourceName, "SourceName");
        view.Text(ClassicRecordWords.Tag, "Tag");
        view.Bytes(ClassicRecordWords.Size, "Bytes");
        view.Text(ClassicRecordWords.NotDecoded, "DecodeError");
        return view.Build();
    }

    private static RecordDetailModel Movie(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Movie);
        view.Pair(ClassicRecordWords.FrameSize, ClassicRecordWords.SizeValue, "Width", "Height");
        view.Count(ClassicRecordWords.Frames, "Frames");
        view.Count(ClassicRecordWords.DeclaredFrames, "DeclaredFrames");
        view.Seconds(ClassicRecordWords.AudioLength, "AudioSeconds");
        view.Count(ClassicRecordWords.Samples, "AudioSamples");
        var delay = ClassicRecordViewBuilder.NumberText(view.Read("HeaderDelay"));
        view.Row(ClassicRecordWords.HeaderDelay, delay is null
            ? null
            : ClassicRecordWords.Format(ClassicRecordWords.DelayValue, delay));
        view.YesNo(ClassicRecordWords.EndBlock, "EndsCleanly");
        return view.Build();
    }

    private static RecordDetailModel Quest(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Quest);
        view.Bytes(ClassicRecordWords.ProgramSize, "CompiledBytes");
        view.Text(ClassicRecordWords.HeaderWords, "CompiledHeader", true);
        view.Text(ClassicRecordWords.NotDecoded, "ProgramError");
        view.Count(ClassicRecordWords.Items, "Items");
        view.Count(ClassicRecordWords.Npcs, "Npcs");
        view.Count(ClassicRecordWords.Places, "Places");
        view.Count(ClassicRecordWords.Clocks, "Clocks");
        view.Count(ClassicRecordWords.Foes, "Foes");
        view.Count(ClassicRecordWords.States, "States");
        view.Count(ClassicRecordWords.Actions, "Actions");
        view.Count(ClassicRecordWords.Tasks, "Tasks");
        view.Count(ClassicRecordWords.ScatteredTasks, "ScatteredTasks");
        view.Count(ClassicRecordWords.Symbols, "Symbols");
        view.Text(ClassicRecordWords.ProbableText, "ProbableText");
        view.List(ClassicRecordWords.Opcodes, ClassicRecordViewBuilder.Pairs(view.Read("Opcodes"))
            .Select(opcode => ClassicRecordViewBuilder.Item(opcode.Name, opcode.Value))
            .ToList());
        view.ListCount(ClassicRecordWords.Diagnostics, "Diagnostics");
        view.List(ClassicRecordWords.Diagnostics, CountItems(view.Read("DiagnosticKinds")));
        view.List(ClassicRecordWords.References, References(view.Read("References")));

        // The list's total is what it lists: the source keeps a message only when it has text, and a repeated id once
        // (DaggerfallRecordSource.BuildQuestRecord), so the text file's own record count is a row of its own when it
        // differs.
        view.Section(ClassicRecordWords.Messages);
        var messages = view.ReadNumbered("Message")
            .Select(message => ClassicRecordViewBuilder.Item(message.Number.ToString(CultureInfo.InvariantCulture),
                message.Text))
            .ToList();
        view.Row(ClassicRecordWords.Messages,
            messages.Count > 0 ? ClassicRecordViewBuilder.CountText(messages.Count) : null);
        var stored = view.Read("Messages");
        if (ClassicRecordViewBuilder.TryInteger(stored, out var storedCount) && storedCount != messages.Count)
        {
            view.Row(ClassicRecordWords.MessageRecords, ClassicRecordViewBuilder.CountText(stored));
        }

        view.List(ClassicRecordWords.Messages, messages);

        view.Section(ClassicRecordWords.Program);
        view.Code(ClassicRecordWords.Listing, "Program");
        return view.Build();
    }

    /// <summary>
    ///     A quest's references as the source stores them, one summary per value joined by "; "
    ///     (<see cref="DaggerfallQuestReference.Summary" />): each summary one item, its text the value. A summary's
    ///     own text can hold "; " (an ambiguous place's candidates, a missing sound's reason, a repeated sound id's
    ///     other entries: DaggerfallQuestReferenceIndex), so the text is split only where a summary's lead follows
    ///     (<see cref="StartsReference" />); any other "; " stays inside the summary before it.
    /// </summary>
    private static List<RecordDetailListItem> References(object? value)
    {
        if (value is not string { Length: > 0 } text)
        {
            return [];
        }

        var summaries = new List<string>();
        foreach (var part in text.Split(ReferenceSeparator))
        {
            if (summaries.Count > 0 && !StartsReference(part))
            {
                summaries[^1] += ReferenceSeparator + part;
                continue;
            }

            summaries.Add(part);
        }

        return summaries
            .Select(summary => summary.Trim())
            .Where(summary => summary.Length > 0)
            .Select(summary => ClassicRecordViewBuilder.Item(string.Empty, summary))
            .ToList();
    }

    /// <summary>
    ///     Whether <paramref name="text" /> starts as a reference summary does
    ///     (<see cref="DaggerfallQuestReference.Summary" />): where the value sits (<c>#61</c> for an action, else a
    ///     section's capital letters and a record number, <c>L0</c>, <c>U10</c>), a space, its kind's name in lower
    ///     case (<see cref="DaggerfallQuestReferenceKind" />: place, faction, individual, sound, movie, quest, foe,
    ///     item, building, person; a faction type's "faction type" leads with faction's) and a space. "the id is also
    ///     entry 18" and "Daggerfall (exterior, Daggerfall region)" do not.
    /// </summary>
    private static bool StartsReference(string text)
    {
        var i = 0;
        if (text.StartsWith('#'))
        {
            i = 1;
        }
        else
        {
            while (i < text.Length && char.IsAsciiLetterUpper(text[i]))
            {
                i++;
            }

            if (i == 0)
            {
                return false;
            }
        }

        var digits = i;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            i++;
        }

        if (i == digits || i >= text.Length || text[i] != ' ')
        {
            return false;
        }

        var wordEnd = text.IndexOf(' ', i + 1);
        if (wordEnd <= i + 1)
        {
            return false;
        }

        var word = text[(i + 1)..wordEnd];
        return word.All(char.IsAsciiLetterLower) &&
               Enum.GetNames<DaggerfallQuestReferenceKind>().Contains(word, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     A stored count summary, "Tavern=2, Palace=1": each name in words
    ///     (<see cref="ClassicRecordViewBuilder.SpacedWords" />) with its count.
    /// </summary>
    private static List<RecordDetailListItem> CountItems(object? value)
    {
        return ClassicRecordViewBuilder.Pairs(value)
            .Select(pair => ClassicRecordViewBuilder.Item(ClassicRecordViewBuilder.SpacedWords(pair.Name), pair.Value))
            .ToList();
    }

    /// <summary>
    ///     A stored building type summary, "Town23=2, Tavern=1": each type in words
    ///     (<see cref="DaggerfallRecordWords.BuildingType" />, "City Wall", "Tavern") with its count, in the stored
    ///     order of the counts (largest first) and, within a count, in the order of the shown words. The source orders
    ///     equal counts by stored name, which would leave "City Wall" where "Town23" sorts (after "Tavern").
    /// </summary>
    private static List<RecordDetailListItem> BuildingItems(object? value)
    {
        return ClassicRecordViewBuilder.Pairs(value)
            .GroupBy(pair => pair.Value, StringComparer.Ordinal)
            .SelectMany(sameCount => sameCount
                .Select(pair => DaggerfallRecordWords.BuildingType(pair.Name))
                .Order(StringComparer.Ordinal)
                .Select(word => ClassicRecordViewBuilder.Item(word, sameCount.Key)))
            .ToList();
    }

    /// <summary>Numbered texts of no id of their own (variants, pages): each by its position from 1.</summary>
    private static List<RecordDetailListItem> Positional(IReadOnlyList<(int Number, string Text)> texts)
    {
        return texts
            .Select(text => ClassicRecordViewBuilder.Item((text.Number + 1).ToString(CultureInfo.InvariantCulture),
                text.Text))
            .ToList();
    }
}
