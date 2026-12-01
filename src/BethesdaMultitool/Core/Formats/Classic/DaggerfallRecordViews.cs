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
///             <c>DREG</c>: its dungeon count and locations by type; its locations, each a link to its <c>DLOC</c> with
///             its type; its index (Advanced).
///         </item>
///         <item>
///             <c>DLOC</c>: its region as a link to the <c>DREG</c>, its type and whether it is known at the start; its
///             map pixel (and a 1996 demo's world size), longitude and latitude; its exterior (blocks, doors,
///             buildings by type) and dungeon (type, blocks, doors); its location id, world pixel id, map table key
///             and exterior flags byte (Advanced).
///         </item>
///         <item>
///             <c>DTXT</c>, <c>DBOK</c>: the text's id, size and variants; the book's author, stored price, flag and
///             pages.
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
///     A creature (<c>DCRT</c>) and any other type take the fields list (<see cref="ClassicRecordViews.Generic" />).
///     Type names are the record's stored names in words (<see cref="ClassicRecordViewBuilder.SpacedWords" />,
///     "Town City"), ours, as FALL.EXE's own words for them were not read.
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
                => Region(record, links),
            DaggerfallRecordSource.LocationRecordType when domain == DaggerfallRecordSource.LocationDomain
                => Location(record, links),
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
        foreach (var type in Enum.GetNames<DaggerfallLocationType>())
        {
            if (ClassicRecordViewBuilder.CountText(view.Read(type)) is { } count)
            {
                types.Add(ClassicRecordViewBuilder.Item(ClassicRecordViewBuilder.SpacedWords(type), count));
            }
        }

        view.List(ClassicRecordWords.ByType, types);
        view.Section(ClassicRecordWords.Locations);
        view.ListCount(ClassicRecordWords.Locations, "Locations");
        view.List(ClassicRecordWords.Locations, links.ChildrenOf(record.FormId)
            .Select(location => ClassicRecordViewBuilder.Item(location.FullName ?? location.EditorId ?? string.Empty,
                location.Fields.GetValueOrDefault("Type") is string type
                    ? ClassicRecordViewBuilder.SpacedWords(type)
                    : string.Empty,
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
        view.Words(ClassicRecordWords.Type, "Type");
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
        view.List(ClassicRecordWords.Buildings, CountItems(view.Read("BuildingTypes")));

        view.Section(ClassicRecordWords.Dungeon);
        view.Words(ClassicRecordWords.DungeonType, "DungeonType");
        view.Count(ClassicRecordWords.Blocks, "DungeonBlocks");
        view.Count(ClassicRecordWords.Doors, "DungeonDoors");
        return view.Build();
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
        view.Number(ClassicRecordWords.UnknownWord, "Unknown1", true);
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
        view.List(ClassicRecordWords.Buildings, CountItems(view.Read("BuildingTypes")));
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

    /// <summary>Numbered texts of no id of their own (variants, pages): each by its position from 1.</summary>
    private static List<RecordDetailListItem> Positional(IReadOnlyList<(int Number, string Text)> texts)
    {
        return texts
            .Select(text => ClassicRecordViewBuilder.Item((text.Number + 1).ToString(CultureInfo.InvariantCulture),
                text.Text))
            .ToList();
    }
}
