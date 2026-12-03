using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Worlds.Battlespire;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Battlespire's synthesized record types (<see cref="BattlespireRecordSource" />),
///     each field the source stores under a label, in a value format, and every record it names linked by the form ID
///     the source stored (<see cref="BattlespireRecordSource.LinkTargets" />), never by a name:
///     <list type="bullet">
///         <item>
///             <c>BMSH</c>: its source, version, point, plane and triangle counts, radius and size; its textures, each
///             its stem linked to the <c>BIMG</c> of the BSI.BSA entry GAME.EXE's first-match rule takes, with the
///             planes that draw it (a longer entry name, a stem no entry matches and a solid color plane each said as
///             such); the levels that place it; its texture keys (Advanced).
///         </item>
///         <item>
///             <c>BLVL</c>: its counts, radius (the stored RADI, said to be half the stored box's diagonal where it is,
///             as on every retail level that has both), bounds and water level; each LEVELS.TXT line naming it (code,
///             name, far distance, flags, the sky sheet linked to its <c>BIMG</c>, haze table, ambient light, columns 8
///             to 11 with the collision cell size, the water plane it turns on, the line as stored); its start marker
///             and what chose it; its mesh list, each name linked to its <c>BMSH</c> with its placements and source;
///             its lights; its drawn flats linked to their sprite's <c>BIMG</c>, and its markers by kind
///             (<see cref="Bs6FlatRules" />), with a note on what a marker is; its talkers, each prefix linked to the
///             <c>BTXT</c> of the talk table it opens, and the objects that set talk flags. A flat or a placed object
///             is named by its IDNB as "flat 561" and "object 450".
///         </item>
///         <item>
///             <c>BTXT</c>: its size and lines; an item table's items as rows (each its stored keys); a talk table's
///             title and rows, each by the code and line its <c>BROW</c> is named by
///             (<see cref="BattlespireTalkRowRecords.NameOf" />) and linked to it, and the levels whose talkers open
///             it; a talkcheck file's starts in the game's order, each with what the game does with its code (a
///             talkcheck line no flag can make true marked as never passing, a status line quoted, a range number an
///             earlier row holds given to that row), linked to its table.
///         </item>
///         <item>
///             <c>BROW</c>: a talk row's cells by the column numbers GAME.EXE reads
///             (<see cref="BattlespireTalkTable" />), the file lines it spans, what a click on it runs where that
///             differs (the action and the flag set from another line, SET1's further names never set, SET2 and SET3
///             never read) and the rows its GoTo leads to.
///         </item>
///         <item>
///             <c>BIMG</c>: its file size and its images (size, frames, the frame period of an animated one, draw
///             scale), and the meshes and levels that use it.
///         </item>
///     </list>
///     The presentation and the words are ours (the stored header words of a talk or item table excepted): no
///     Battlespire program shows these records.
/// </summary>
internal static class BattlespireRecordViews
{
    /// <summary>
    ///     The key an item table stores an item's id under (BattlespireItemTable); the source keeps it as
    ///     <c>ItemNNNId</c>.
    /// </summary>
    private const string ItemIdKey = "ID#";

    /// <summary>What joins the parts of one list item's value.</summary>
    private const string PartSeparator = "; ";

    /// <summary>What joins a LEVELS.TXT line's fields when it is shown as stored.</summary>
    private const string FieldSeparator = " | ";

    /// <summary>What a line break inside a talk table's cell is shown as.</summary>
    private const string LineBreak = BattlespireTalkRowRecords.LineBreak;

    /// <summary>The stored owner tag of a talker or a talk flag under a FLAD (the other owner is OBJD).</summary>
    private const string FlatOwner = "FLAD";

    /// <summary>What separates the words of a SET1 cell (a space or a line end).</summary>
    private static readonly char[] WordBreaks = [' ', '\r', '\n'];

    /// <summary>The view of a Battlespire record, or null for a type this class does not know.</summary>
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
            BattlespireRecordSource.MeshRecordType when domain == BattlespireRecordSource.MeshDomain
                => Mesh(record, links),
            BattlespireRecordSource.LevelRecordType when domain == BattlespireRecordSource.LevelDomain
                => Level(record, links),
            BattlespireRecordSource.TextRecordType when domain == BattlespireRecordSource.TextDomain
                => Text(record, links),
            BattlespireTalkRowRecords.RecordType when domain == BattlespireTalkRowRecords.Domain
                => TalkRow(record, links),
            BattlespireRecordSource.ImageRecordType when domain == BattlespireRecordSource.ImageDomain
                => Image(record, links),
            _ => null
        };
    }

    private static RecordDetailModel Mesh(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Mesh);
        var source = view.Read("Source");
        view.Row(ClassicRecordWords.Source, source is BattlespireRecordSource.LooseSource
            ? ClassicRecordWords.Get(ClassicRecordWords.LooseFile)
            : ClassicRecordViewBuilder.ValueText(source));
        view.Text(ClassicRecordWords.Version, "Version");
        view.Count(ClassicRecordWords.Points, "Points");
        view.Count(ClassicRecordWords.Planes, "Planes");
        view.Count(ClassicRecordWords.Triangles, "Triangles");
        view.Text(ClassicRecordWords.Radius, "Radius");
        view.Triple(ClassicRecordWords.Size, ClassicRecordWords.Size3Value, "SizeX", "SizeY", "SizeZ");

        view.Section(ClassicRecordWords.Textures);
        view.ListCount(ClassicRecordWords.Textures, "Textures");
        var imagesRead = view.Read("ImagesRead") is true;
        var textures = new List<RecordDetailListItem>();
        var keys = new List<string>();
        foreach (var number in Numbers(record, "Texture"))
        {
            var prefix = Prefix("Texture", number, 3);
            var keyValue = view.Read(prefix + "Key");
            var planes = ClassicRecordViewBuilder.CountText(view.Read(prefix + "Planes")) ?? "0";
            var stem = view.Read(prefix) as string;
            var entry = view.Read(prefix + "Entry") as string;
            var image = view.Read(prefix + BattlespireRecordSource.ImageSuffix) as uint?;
            if (keyValue is uint key)
            {
                keys.Add(ClassicRecordViewBuilder.Hex(key));
            }

            textures.Add(TextureItem(keyValue as uint?, stem, entry, Linked(links, image), planes, imagesRead));
        }

        view.List(ClassicRecordWords.Textures, textures);
        view.Row(ClassicRecordWords.TextureKeys, keys.Count == 0 ? null : string.Join(", ", keys), true);

        view.Section(ClassicRecordWords.ListedIn);
        view.List(ClassicRecordWords.Levels, links.UsersOf(record.FormId)
            .Where(static user => user.RecordType == BattlespireRecordSource.LevelRecordType)
            .Select(level => ClassicRecordViewBuilder.Item(level.EditorId ?? string.Empty,
                ClassicRecordWords.Format(ClassicRecordWords.PlacedValue,
                    PlacementsOf(level, record.FormId).ToString("N0", CultureInfo.InvariantCulture)),
                level.FormId))
            .ToList());
        return view.Build();
    }

    /// <summary>
    ///     One texture of a mesh: a named key by its stem, linked to its BIMG when the load holds it; its entry, or why
    ///     it has none; and the planes that draw it. A solid color plane by the x555 channels GAME.EXE draws, each 0
    ///     to 31 (its fill word shifted right one: <see cref="BattlespireTextureName.SolidColor" />), a key that
    ///     decodes to no name by its hex.
    /// </summary>
    private static RecordDetailListItem TextureItem(uint? key, string? stem, string? entry, uint? image,
        string planes, bool imagesRead)
    {
        if (stem is null)
        {
            if (key is { } solid && BattlespireTextureName.IsSolidColor(solid))
            {
                // The game's five-bit channels, not BMT's 8-bit widening of them (bit replication, Assumed:
                // BsiDisplayPalette.Widen5), whose top five bits are the channel itself.
                var (red, green, blue) = BattlespireTextureName.SolidColor(solid);
                return ClassicRecordViewBuilder.Item(ClassicRecordWords.Get(ClassicRecordWords.SolidColor),
                    ClassicRecordWords.Format(ClassicRecordWords.SolidColorValue, red >> 3, green >> 3, blue >> 3,
                        planes));
            }

            return ClassicRecordViewBuilder.Item(key is { } other ? ClassicRecordViewBuilder.Hex(other) : string.Empty,
                ClassicRecordWords.Format(ClassicRecordWords.NoTextureNameValue, planes));
        }

        if (!imagesRead)
        {
            return ClassicRecordViewBuilder.Item(stem,
                ClassicRecordWords.Format(ClassicRecordWords.TextureNotReadValue, planes));
        }

        if (entry is null)
        {
            return ClassicRecordViewBuilder.Item(stem, ClassicRecordWords.Format(
                ClassicRecordWords.TextureUnresolvedValue, BattlespireBsiLookup.PatternFor(stem), planes));
        }

        var value = BattlespireBsiLookup.Classify(stem, entry) == BattlespireBsiMatch.Exact
            ? ClassicRecordWords.Format(ClassicRecordWords.TextureEntryValue, entry, planes)
            : ClassicRecordWords.Format(ClassicRecordWords.TexturePrefixValue, entry,
                BattlespireBsiLookup.PatternFor(stem), planes);
        return ClassicRecordViewBuilder.Item(stem, value, image);
    }

    /// <summary>
    ///     How many placements a level's record stores for the mesh of <paramref name="mesh" />, over its mesh list.
    /// </summary>
    private static long PlacementsOf(GenericEsmRecord level, uint mesh)
    {
        long placed = 0;
        foreach (var number in Numbers(level, "Mesh"))
        {
            var prefix = Prefix("Mesh", number, 3);
            if (level.Fields.GetValueOrDefault(prefix + BattlespireRecordSource.RecordSuffix) is uint target &&
                target == mesh &&
                ClassicRecordViewBuilder.TryInteger(level.Fields.GetValueOrDefault(prefix + "Placed"), out var count))
            {
                placed += count;
            }
        }

        return placed;
    }

    private static RecordDetailModel Level(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Level);
        view.Count(ClassicRecordWords.Meshes, "MeshesListed");
        view.Count(ClassicRecordWords.Placements, "MeshesPlaced");
        view.Count(ClassicRecordWords.Unlisted, "Unlisted");
        view.ListCount(ClassicRecordWords.Lights, "Lights");
        view.Count(ClassicRecordWords.Flats, "Flats");
        view.ListCount(ClassicRecordWords.DrawnFlats, "DrawnFlats");
        view.ListCount(ClassicRecordWords.Markers, "Markers");
        var radius = ClassicRecordViewBuilder.NumberText(view.Read("Radius"));
        var halfDiagonal = view.Read("RadiusHalfDiagonal") is true;
        var min = ClassicRecordViewBuilder.ValueText(view.Read("BoundsMin"));
        var max = ClassicRecordViewBuilder.ValueText(view.Read("BoundsMax"));
        var bounded = min is not null && max is not null;

        // RADI is one 32-bit number, half the diagonal of the stored BBOX (and CENT its midpoint) on all 43 retail
        // levels that store the three (measure/m1_bounds.py of package BS-RECORDS-POLISH): L1's 393233 is 0x00060011
        // only by chance. The source stores RadiusHalfDiagonal only where the level's own numbers hold that. The box is
        // the level's as stored and bounds neither way: on all 43 a face lies more than 10,000 units past every
        // placement (L1's y to -784814), and on 15 some OBJDs lie outside it (L1's by up to 1,314; m6_fixpass.py).
        view.Row(ClassicRecordWords.Radius, halfDiagonal && radius is not null
            ? ClassicRecordWords.Format(ClassicRecordWords.LevelRadiusValue, radius)
            : radius);
        view.Row(ClassicRecordWords.Bounds, bounded
            ? ClassicRecordWords.Format(ClassicRecordWords.BoundsValue, min, max)
            : null);
        view.Number(ClassicRecordWords.WaterLevel, "WaterLevel");
        view.Text(ClassicRecordWords.AuthoredIn, "AuthoredIn");
        view.Count(ClassicRecordWords.Views, "Views", true);
        view.Count(ClassicRecordWords.SnapGrids, "SnapGrids", true);
        view.Text(ClassicRecordWords.Bits, "Bits", true);

        view.Section(ClassicRecordWords.LevelsTable);
        AddTableLines(view, record, links);

        view.Section(ClassicRecordWords.Start);
        AddStart(view);

        // The list repeats its section's word, as Lights' does, so both are folding headings (look 114, ticket B8); the
        // count row above folds into it by the same word.
        view.Section(ClassicRecordWords.Meshes);
        view.List(ClassicRecordWords.Meshes, Numbers(record, "Mesh")
            .Select(number => MeshItem(view, Prefix("Mesh", number, 3), links))
            .ToList());

        view.Section(ClassicRecordWords.Lights);
        view.List(ClassicRecordWords.Lights, Numbers(record, "Light")
            .Select(number => LightItem(view, Prefix("Light", number, 3)))
            .ToList());

        view.Section(ClassicRecordWords.Flats);
        var drawn = new List<RecordDetailListItem>();
        var markers = new List<RecordDetailListItem>();
        foreach (var number in Numbers(record, "Flat"))
        {
            var prefix = Prefix("Flat", number, 3);
            var name = ClassicRecordViewBuilder.ValueText(view.Read(prefix)) ?? string.Empty;
            var id = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Id")) ?? string.Empty;
            var position = ClassicRecordViewBuilder.ValueText(view.Read(prefix + "Position")) ?? string.Empty;
            var image = view.Read(prefix + BattlespireRecordSource.ImageSuffix) as uint?;
            if (view.Read(prefix + "Kind") is string kind)
            {
                markers.Add(ClassicRecordViewBuilder.Item(kind,
                    ClassicRecordWords.Format(ClassicRecordWords.MarkerFlatValue, name, id, position)));
                continue;
            }

            drawn.Add(ClassicRecordViewBuilder.Item(name,
                ClassicRecordWords.Format(ClassicRecordWords.FlatAtValue, id, position), Linked(links, image)));
        }

        view.List(ClassicRecordWords.DrawnFlats, drawn);
        var kinds = ClassicRecordViewBuilder.Pairs(view.Read("MarkerKinds"));
        if (kinds.Count > 0)
        {
            view.Row(ClassicRecordWords.Note, ClassicRecordWords.Get(ClassicRecordWords.MarkersNote), true);
        }

        view.List(ClassicRecordWords.ByKind, kinds
            .Select(pair => ClassicRecordViewBuilder.Item(pair.Name, pair.Value))
            .ToList());
        view.List(ClassicRecordWords.Markers, markers);

        view.Section(ClassicRecordWords.Talkers);
        AddTalkers(view, record, links);
        return view.Build();
    }

    /// <summary>
    ///     Each LEVELS.TXT line naming the level as a list of its settings (<see cref="BattlespireLevelRow" />, rebuilt
    ///     from the stored fields): code, name, far distance, flags, sky sheet (linked), haze table, ambient light, the
    ///     water plane and the line as stored; "No line names this level" when the table was read and names none;
    ///     nothing when no table was read. The water is on, at the level's WATR, exactly when GAME.EXE's rule holds
    ///     (<see cref="BattlespireWaterPlane.Level" />): the line turns it on
    ///     (<see cref="BattlespireWaterPlane.IsOn" />) and the level holds a WATR other than
    ///     <see cref="BattlespireWaterPlane.NoWater" />.
    /// </summary>
    private static void AddTableLines(ClassicRecordViewBuilder view, GenericEsmRecord record, ClassicRecordLinks links)
    {
        var stored = view.Read("TableLines");
        if (!ClassicRecordViewBuilder.TryInteger(stored, out var count))
        {
            return;
        }

        if (count == 0)
        {
            view.Row(ClassicRecordWords.LevelsTable, ClassicRecordWords.Get(ClassicRecordWords.NoTableLine));
            return;
        }

        var water = ClassicRecordViewBuilder.TryInteger(record.Fields.GetValueOrDefault("WaterLevel"), out var level)
            ? level
            : (long?)null;
        foreach (var number in Numbers(record, "TableLine"))
        {
            var prefix = Prefix("TableLine", number, 1);
            if (!ClassicRecordViewBuilder.TryInteger(view.Read(prefix), out var line) ||
                view.Read(prefix + "Fields") is not string text)
            {
                continue;
            }

            var image = view.Read(prefix + BattlespireRecordSource.ImageSuffix) as uint?;
            var row = new BattlespireLevelRow((int)line, text.Split('\t'));
            List<RecordDetailListItem> items =
            [
                Setting(ClassicRecordWords.LineNumber, line.ToString(CultureInfo.InvariantCulture)),
                Setting(ClassicRecordWords.Code, row.Column(2)),
                Setting(ClassicRecordWords.Name, row.Name),
                Setting(ClassicRecordWords.Far, row.Column(BattlespireLevelRow.FarColumn)),
                Setting(ClassicRecordWords.Flags, row.Column(BattlespireLevelRow.FlagsColumn)),
                row.SkySheet is { } sky
                    ? ClassicRecordViewBuilder.Item(ClassicRecordWords.Get(ClassicRecordWords.SkySheet), sky,
                        Linked(links, image))
                    : Setting(ClassicRecordWords.SkySheet, row.Column(BattlespireLevelRow.SkyColumn) is { } none
                        ? ClassicRecordWords.Format(ClassicRecordWords.NoSkySheetValue, none)
                        : null),
                Setting(ClassicRecordWords.Haze, row.Column(BattlespireLevelRow.HazeColumn)),
                Setting(ClassicRecordWords.Ambient, row.Column(BattlespireLevelRow.AmbientColumn)),
                .. StoredColumns(row),
                Setting(ClassicRecordWords.Water,
                    BattlespireWaterPlane.IsOn(row) && water is { } on && on != BattlespireWaterPlane.NoWater
                        ? ClassicRecordWords.Format(ClassicRecordWords.WaterOnValue,
                            on.ToString(CultureInfo.InvariantCulture))
                        : ClassicRecordWords.Get(ClassicRecordWords.WaterOffValue)),
                Setting(ClassicRecordWords.AsStored, string.Join(FieldSeparator, row.Fields))
            ];
            view.List(ClassicRecordWords.TableLine, items.Where(static item => item.Value.Length > 0).ToList());
        }
    }

    /// <summary>
    ///     A LEVELS.TXT line's columns 8 to 11, between the ambient and the display name (<c>nodes.l1</c>, 1500,
    ///     4096, 80 on line 1), which "As stored" alone showed (look 114, ticket B6): column 10 by what GAME.EXE does
    ///     with it, the collision cell size (<see cref="BattlespireLevelRow.CellSizeColumn" />); the others by their
    ///     column number, as what reads them is not traced (<see cref="BattlespireLevelRow.NodesColumn" />). A column
    ///     the line lacks leaves an empty item, which the list drops.
    /// </summary>
    private static IEnumerable<RecordDetailListItem> StoredColumns(BattlespireLevelRow row)
    {
        for (var column = BattlespireLevelRow.NodesColumn; column < BattlespireLevelRow.NameColumn; column++)
        {
            var value = row.Column(column) ?? string.Empty;
            yield return column == BattlespireLevelRow.CellSizeColumn
                ? Setting(ClassicRecordWords.CellSize, value)
                : ClassicRecordViewBuilder.Item(ClassicRecordWords.Format(ClassicRecordWords.ColumnLabel,
                    column.ToString(CultureInfo.InvariantCulture)), value);
        }
    }

    /// <summary>
    ///     The start marker GAME.EXE's LoadMap takes (<see cref="Bs6StartMarker" />): its FILN, IDNB and position, and
    ///     whether the level's first <c>start</c> marker or a STRU record chose it; "None" when the source stored none.
    /// </summary>
    private static void AddStart(ClassicRecordViewBuilder view)
    {
        var name = ClassicRecordViewBuilder.ValueText(view.Read("StartName"));
        var id = ClassicRecordViewBuilder.NumberText(view.Read("StartId"));
        var position = ClassicRecordViewBuilder.ValueText(view.Read("StartPosition"));
        var chosen = view.Read("StartRecord");
        var ordinal = ClassicRecordViewBuilder.NumberText(view.Read("StartFlat"));
        if (name is null || id is null || position is null)
        {
            view.Row(ClassicRecordWords.StartMarker, ClassicRecordWords.Get(ClassicRecordWords.None));
            return;
        }

        view.Row(ClassicRecordWords.StartMarker,
            ClassicRecordWords.Format(ClassicRecordWords.MarkerFlatValue, name, id, position));
        view.Row(ClassicRecordWords.ChosenBy, ClassicRecordViewBuilder.NumberText(chosen) is { } value
            ? ClassicRecordWords.Format(ClassicRecordWords.StartRecordValue, value)
            : ClassicRecordWords.Get(ClassicRecordWords.FirstStart));
        view.Row(ClassicRecordWords.FlatOrdinal, ordinal, true);
    }

    /// <summary>A mesh-list name: its placements and source, linked to its BMSH when the load holds it.</summary>
    private static RecordDetailListItem MeshItem(ClassicRecordViewBuilder view, string prefix, ClassicRecordLinks links)
    {
        var name = ClassicRecordViewBuilder.ValueText(view.Read(prefix)) ?? string.Empty;
        var placed = ClassicRecordViewBuilder.CountText(view.Read(prefix + "Placed")) ?? "0";
        var source = view.Read(prefix + "Source") as string;
        var record = view.Read(prefix + BattlespireRecordSource.RecordSuffix) as uint?;
        var value = source is null
            ? ClassicRecordWords.Format(ClassicRecordWords.PlacedNowhereValue, placed)
            : ClassicRecordWords.Format(ClassicRecordWords.PlacedFromValue, placed,
                source == BattlespireRecordSource.LooseSource
                    ? ClassicRecordWords.Get(ClassicRecordWords.LooseFile)
                    : source);
        return ClassicRecordViewBuilder.Item(name, value, Linked(links, record));
    }

    /// <summary>A light: its IDNB, then its position, brightness and radius as stored.</summary>
    private static RecordDetailListItem LightItem(ClassicRecordViewBuilder view, string prefix)
    {
        var id = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Id")) ?? string.Empty;
        return ClassicRecordViewBuilder.Item(id, ClassicRecordWords.Format(ClassicRecordWords.LightValue,
            ClassicRecordViewBuilder.ValueText(view.Read(prefix + "Position")) ?? string.Empty,
            ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Brightness")) ?? string.Empty,
            ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Radius")) ?? string.Empty));
    }

    private static RecordDetailModel Text(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Text);
        view.Bytes(ClassicRecordWords.Size, "Bytes");
        view.ListCount(ClassicRecordWords.Lines, "Lines");

        view.Section(ClassicRecordWords.Items);
        view.ListCount(ClassicRecordWords.Items, "Items");
        var itemKeys = ItemKeys(record);
        view.List(ClassicRecordWords.Items, Numbers(record, "Item")
            .Select(number => ItemRow(view, number, itemKeys))
            .ToList());

        view.Section(ClassicRecordWords.TalkTable);
        AddTalk(view, record, links);
        AddTalkUsers(view, record, links);

        view.Section(ClassicRecordWords.TalkStarts);
        AddStarts(view, record, links);

        view.Section(ClassicRecordWords.Lines);
        view.List(ClassicRecordWords.Lines, view.ReadNumbered("Line")
            .Select(line => ClassicRecordViewBuilder.Item((line.Number + 1).ToString(CultureInfo.InvariantCulture),
                line.Text))
            .ToList());
        return view.Build();
    }

    /// <summary>
    ///     The keys each item of an item table stores besides its Name (<c>ItemNNN</c>) and ID# (<c>ItemNNNId</c>), by
    ///     item number: each field's name and its key word (<c>Item000Spell</c>, <c>Spell</c>), in stored order. One
    ///     pass over the record's fields, not one per item (MG2_SPC holds 232 items).
    /// </summary>
    private static Dictionary<int, List<(string Field, string Key)>> ItemKeys(GenericEsmRecord record)
    {
        var keys = new Dictionary<int, List<(string Field, string Key)>>();
        foreach (var field in record.Fields.Keys)
        {
            if (!ClassicRecordViewBuilder.TrySplitNumbered(field, out var stem, out var number, out var key) ||
                stem != "Item" || key.Length == 0 || key == "Id")
            {
                continue;
            }

            if (!keys.TryGetValue(number, out var item))
            {
                item = [];
                keys[number] = item;
            }

            item.Add((field, key));
        }

        return keys;
    }

    /// <summary>
    ///     One item of an item table: its Name, then its ID# and each other key it stores (<see cref="ItemKeys" />), in
    ///     stored order, each "key: value" with the table's own key word.
    /// </summary>
    private static RecordDetailListItem ItemRow(ClassicRecordViewBuilder view, int number,
        Dictionary<int, List<(string Field, string Key)>> itemKeys)
    {
        var prefix = Prefix("Item", number, 3);
        var name = ClassicRecordViewBuilder.ValueText(view.Read(prefix)) ?? string.Empty;
        var parts = new List<string>();
        if (ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Id")) is { } id)
        {
            parts.Add(ClassicRecordWords.Format(ClassicRecordWords.PairValue, ItemIdKey, id));
        }

        if (itemKeys.TryGetValue(number, out var keys))
        {
            foreach (var (field, key) in keys)
            {
                parts.Add(ClassicRecordWords.Format(ClassicRecordWords.PairValue, key,
                    ClassicRecordViewBuilder.ValueText(view.Read(field)) ?? string.Empty));
            }
        }

        return ClassicRecordViewBuilder.Item(name, string.Join(PartSeparator, parts));
    }

    /// <summary>
    ///     A table's drawn title and each row by the code and line its <c>BROW</c> is named by
    ///     (<see cref="BattlespireTalkRowRecords.NameOf" />), linked to it. Older or standalone records without a row
    ///     target show the stored columns, the lines a row spans and its click details inline.
    /// </summary>
    private static void AddTalk(ClassicRecordViewBuilder view, GenericEsmRecord record, ClassicRecordLinks links)
    {
        if (view.Read("TalkColumns") is not string header)
        {
            return;
        }

        view.Text(ClassicRecordWords.Title, "TalkTitle");
        view.ListCount(ClassicRecordWords.Rows, "TalkRows");
        var columns = header.Split('\t');
        view.Row(ClassicRecordWords.Columns,
            string.Join(FieldSeparator, columns.Where(static column => column.Length > 0)), true);
        var rows = new List<RecordDetailListItem>();
        foreach (var number in Numbers(record, "TalkRow"))
        {
            var prefix = Prefix("TalkRow", number, 4);
            if (view.Read(prefix) is not string stored)
            {
                continue;
            }

            var cells = stored.Split('\t');
            var target = Linked(links, view.Read(prefix + BattlespireRecordSource.RecordSuffix) as uint?);
            var span = SpanText(view, prefix);
            var details = ClickDetails(view, prefix, cells);
            if (target is null)
            {
                // A standalone or older table can still be inspected without separate row records.
                var values = Columns(cells).Select(static item => ClassicRecordWords.Format(
                    ClassicRecordWords.PairValue, item.Label, item.Value)).ToList();
                if (span is not null)
                {
                    values.Add(ClassicRecordWords.Format(ClassicRecordWords.PairValue,
                        ClassicRecordWords.Get(ClassicRecordWords.Lines), span));
                }

                values.AddRange(details);
                rows.Add(ClassicRecordViewBuilder.Item(cells.Length > 1 ? cells[1] : string.Empty,
                    string.Join(PartSeparator, values)));
                continue;
            }

            var (code, line) = BattlespireTalkRowRecords.NameOf(columns, cells);
            if (code.Length == 0 && links.Record(target)?.EditorId is { } location)
            {
                code = location;
            }

            rows.Add(ClassicRecordViewBuilder.Item(code, line, target));
        }

        view.List(ClassicRecordWords.Rows, rows);
    }

    private static List<RecordDetailListItem> Columns(string[] cells)
    {
        var parts = new List<RecordDetailListItem>();
        for (var c = 0; c < cells.Length; c++)
        {
            if (c == 1 || cells[c].Length == 0)
            {
                continue;
            }

            var shown = cells[c].Replace("\r\n", LineBreak, StringComparison.Ordinal);
            var word = c < BattlespireTalkTable.ColumnNames.Count && c > 0
                ? BattlespireTalkTable.ColumnNames[c]
                : ClassicRecordWords.Format(ClassicRecordWords.ColumnValue,
                    c.ToString(CultureInfo.InvariantCulture));
            var value = c is 0 or > BattlespireTalkTable.LastColumnRead
                ? ClassicRecordWords.Format(ClassicRecordWords.NeverReadValue, shown)
                : shown;
            parts.Add(ClassicRecordViewBuilder.Item(word, value));
        }

        return parts;
    }

    /// <summary>
    ///     The file lines a talk row's cells span, "11 to 16"; null for a row on one line. Reads both fields always.
    /// </summary>
    private static string? SpanText(ClassicRecordViewBuilder view, string prefix)
    {
        var line = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Line"));
        var last = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "LastLine"));
        return line is null || last is null
            ? null
            : ClassicRecordWords.Format(ClassicRecordWords.TalkSpanValue, line, last);
    }

    private static List<string> ClickDetails(ClassicRecordViewBuilder view, string prefix, string[] cells)
    {
        var parts = new List<string>();
        AddClickParts(view, prefix, cells, parts);
        return parts;
    }

    /// <summary>
    ///     A talk row: its table, its line (or "Lines" for a row over several, WR1A2D's "11 to 16"), its cells by the
    ///     game's column numbers, what a click runs where that differs and where its GoTo leads.
    /// </summary>
    private static RecordDetailModel TalkRow(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.TalkRow);
        var parent = links.Record(view.Read("TalkTableRecord") as uint?);
        view.Link(ClassicRecordWords.TalkTable, "TalkTable", parent?.FormId);
        var table = parent is null ? null : new ClassicRecordViewBuilder(parent);
        var prefix = view.Read("RowIndex") is int index ? Prefix("TalkRow", index, 4) : null;
        if (table is not null && prefix is not null && SpanText(table, prefix) is { } span)
        {
            _ = view.Read("Line");
            view.Row(ClassicRecordWords.Lines, span);
        }
        else
        {
            view.Number(ClassicRecordWords.LineNumber, "Line");
        }

        var cells = ((string?)view.Read("Cells") ?? string.Empty).Split('\t');
        view.List(ClassicRecordWords.Fields, Columns(cells));
        if (table is not null && prefix is not null)
        {
            view.Row(ClassicRecordWords.Actions, string.Join("\n", ClickDetails(table, prefix, cells)));
        }

        var destinations = new List<RecordDetailListItem>();
        foreach (var number in Numbers(record, "GoTo"))
        {
            var key = Prefix("GoTo", number, 3);
            var code = view.Read(key) as string ?? string.Empty;
            var range = view.Read(key + "Range") as string ?? string.Empty;
            destinations.Add(ClassicRecordViewBuilder.Item(code, range,
                Linked(links, view.Read(key + BattlespireRecordSource.RecordSuffix) as uint?)));
        }

        view.List(ClassicRecordWords.TalkDestinations, destinations);
        return view.Build();
    }

    /// <summary>
    ///     What a click on a reply row reads where it differs from the row's own cells, said as what the click does
    ///     (look 118, tickets N1 and N2): the action it runs instead of the row's DO THIS ACTION cell, and the flag it
    ///     sets, named by a word of another line (DN1A9A's click sets a flag named DN1A9B, line 22's first word, not a
    ///     reply).
    /// </summary>
    private static void AddClickParts(ClassicRecordViewBuilder view, string prefix, string[] cells, List<string> parts)
    {
        if (view.Read(prefix + "PastFile") is true)
        {
            parts.Add(ClassicRecordWords.Get(ClassicRecordWords.TalkPastFileValue));
        }

        if (view.Read(prefix + "Action") is string action)
        {
            var line = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "ActionLine")) ?? string.Empty;
            var noVerb = view.Read(prefix + "ActionNoVerb") is true;
            if (action.Length == 0)
            {
                parts.Add(ClassicRecordWords.Format(ClassicRecordWords.TalkClickNoActionValue, line));
            }
            else
            {
                // WR1A2D's click reads "TRUE" from line 17, which no verb of the game takes: nothing happens
                // (VERIFY 2.2), so the view says only that, not the word or the line.
                parts.Add(noVerb
                    ? ClassicRecordWords.Get(ClassicRecordWords.TalkClickNoVerbValue)
                    : ClassicRecordWords.Format(ClassicRecordWords.TalkClickActionValue, line, action));
            }
        }

        if (view.Read(prefix + "Set") is string set)
        {
            var line = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "SetLine")) ?? string.Empty;
            parts.Add(set.Length > 0
                ? ClassicRecordWords.Format(ClassicRecordWords.TalkClickSetValue, set, line)
                : ClassicRecordWords.Get(ClassicRecordWords.TalkClickNoSetValue));
        }

        var setCell = cells.Length > BattlespireTalkTable.LastColumnRead ? cells[BattlespireTalkTable.LastColumnRead] : string.Empty;
        var ignored = setCell.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Where(static word => word.StartsWith('&'))
            .Select(static word => word[1..])
            .ToList();
        if (ignored.Count > 0)
        {
            parts.Add(ClassicRecordWords.Format(ClassicRecordWords.TalkIgnoredValue, string.Join(", ", ignored)));
        }
    }

    /// <summary>
    ///     The records that open a talk table: each level whose talkers' prefixes open it (its talkers as "flat 579
    ///     (scamp)") and each talkcheck file read with it, linked.
    /// </summary>
    private static void AddTalkUsers(ClassicRecordViewBuilder view, GenericEsmRecord record, ClassicRecordLinks links)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var user in links.UsersOf(record.FormId))
        {
            if (user.RecordType == BattlespireRecordSource.TextRecordType)
            {
                if (!record.Fields.ContainsKey("TalkColumns"))
                {
                    continue;
                }

                items.Add(ClassicRecordViewBuilder.Item(user.EditorId ?? string.Empty,
                    ClassicRecordWords.Get(ClassicRecordWords.TalkStarts), user.FormId));
                continue;
            }

            if (user.RecordType != BattlespireRecordSource.LevelRecordType)
            {
                continue;
            }

            var talkers = Numbers(user, "Talker")
                .Where(number => user.Fields.GetValueOrDefault(Prefix("Talker", number, 3) +
                                                               BattlespireRecordSource.RecordSuffix) is uint target &&
                                 target == record.FormId)
                .Select(number => TalkerText(user.Fields, Prefix("Talker", number, 3)))
                .ToList();
            items.Add(ClassicRecordViewBuilder.Item(user.EditorId ?? string.Empty, string.Join(PartSeparator, talkers),
                user.FormId));
        }

        view.List(ClassicRecordWords.Talkers, items);
    }

    /// <summary>
    ///     Starts in game order, labeled by their destination code. Status lines and random ranges use the same
    ///     table-row lookup as conversational starts. A talkcheck line no flag can make true says only that it never
    ///     passes (its kind and words already name the flag), a status line is quoted as the game shows it, and a range
    ///     number an earlier row holds names the row it goes to.
    /// </summary>
    private static void AddStarts(ClassicRecordViewBuilder view, GenericEsmRecord record, ClassicRecordLinks links)
    {
        if (record.Fields.ContainsKey("TalkNeverRead"))
        {
            view.Link(ClassicRecordWords.TalkUsedFile, "TalkNeverRead",
                Linked(links, view.Read("TalkInsteadRecord") as uint?));
            return;
        }

        if (view.Read("TalkStarts") is null)
        {
            return;
        }

        view.Link(ClassicRecordWords.TalkTable, "TalkTable", Linked(links, view.Read("TalkTableRecord") as uint?));
        view.Text(ClassicRecordWords.TalkLocals, "TalkLocals");
        var items = new List<RecordDetailListItem>();
        foreach (var number in Numbers(record, "TalkStart"))
        {
            var prefix = Prefix("TalkStart", number, 3);
            var label = ClassicRecordViewBuilder.ValueText(view.Read(prefix)) ?? string.Empty;
            var kind = ClassicRecordViewBuilder.ValueText(view.Read(prefix + "Kind")) ?? string.Empty;
            var code = ClassicRecordViewBuilder.ValueText(view.Read(prefix + "Code")) ?? string.Empty;
            _ = view.Read(prefix + "Line");
            var status = ClassicRecordViewBuilder.ValueText(view.Read(prefix + "Status")) ?? string.Empty;
            var parts = new List<string> { kind + " " + label };
            if (view.Read(prefix + "Never") is string)
            {
                parts.Add(ClassicRecordWords.Get(ClassicRecordWords.TalkNever));
            }

            switch (view.Read(prefix + "Outcome"))
            {
                case "status":
                    parts.Add(ClassicRecordWords.Format(ClassicRecordWords.TalkStatus, status));
                    break;
                case "missing":
                    parts.Add(ClassicRecordWords.Get(ClassicRecordWords.TalkMissing));
                    break;
                default:
                    break;
            }

            if (view.Read(prefix + "Shared") is string shared && view.Read(prefix + "SharedWith") is string holders)
            {
                parts.Add(ClassicRecordWords.Format(ClassicRecordWords.TalkShared, shared, holders));
            }

            var target = Linked(links, view.Read(prefix + BattlespireRecordSource.RecordSuffix) as uint?);
            items.Add(ClassicRecordViewBuilder.Item(code, string.Join("\n", parts), target));
        }

        view.List(ClassicRecordWords.TalkStarts, items);
    }

    /// <summary>A level's talkers, each prefix linked to its table's BTXT, then the objects that set talk flags.</summary>
    private static void AddTalkers(ClassicRecordViewBuilder view, GenericEsmRecord record, ClassicRecordLinks links)
    {
        view.ListCount(ClassicRecordWords.Talkers, "Talkers");
        var talkers = new List<RecordDetailListItem>();
        foreach (var number in Numbers(record, "Talker"))
        {
            var prefix = Prefix("Talker", number, 3);
            var name = ClassicRecordViewBuilder.ValueText(view.Read(prefix)) ?? string.Empty;
            _ = view.Read(prefix + "Owner");
            _ = view.Read(prefix + "Id");
            _ = view.Read(prefix + "Sprite");
            var target = view.Read(prefix + BattlespireRecordSource.RecordSuffix) as uint?;
            var table = links.Record(target);
            var label = table?.Fields.GetValueOrDefault("TalkTitle") is string { Length: > 0 } title
                ? ClassicRecordWords.Format(ClassicRecordWords.TalkerNamedValue, title, name)
                : name;
            talkers.Add(ClassicRecordViewBuilder.Item(label, TalkerText(record.Fields, prefix), table?.FormId));
        }

        view.List(ClassicRecordWords.Talkers, talkers);
        view.ListCount(ClassicRecordWords.TalkFlags, "TalkFlags");
        var flags = new List<RecordDetailListItem>();
        foreach (var number in Numbers(record, "TalkFlag"))
        {
            var prefix = Prefix("TalkFlag", number, 3);
            var flag = ClassicRecordViewBuilder.ValueText(view.Read(prefix)) ?? string.Empty;
            var owner = ClassicRecordViewBuilder.ValueText(view.Read(prefix + "Owner")) ?? string.Empty;
            var id = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Id")) ?? string.Empty;
            flags.Add(ClassicRecordViewBuilder.Item(flag,
                ClassicRecordWords.Format(ClassicRecordWords.TalkFlagSetterValue, OwnerText(owner, id))));
        }

        view.List(ClassicRecordWords.TalkFlags, flags);
    }

    /// <summary>A talker as "flat 579 (scamp)", or "object 13" with no sprite, from a level's stored fields.</summary>
    private static string TalkerText(IReadOnlyDictionary<string, object?> fields, string prefix)
    {
        var owner = ClassicRecordViewBuilder.ValueText(fields.GetValueOrDefault(prefix + "Owner")) ?? string.Empty;
        var id = ClassicRecordViewBuilder.NumberText(fields.GetValueOrDefault(prefix + "Id")) ?? string.Empty;
        var named = OwnerText(owner, id);
        return ClassicRecordViewBuilder.ValueText(fields.GetValueOrDefault(prefix + "Sprite")) is { } sprite
            ? ClassicRecordWords.Format(ClassicRecordWords.TalkerNamedValue, named, sprite)
            : named;
    }

    /// <summary>
    ///     The record a STRU record stands under, by its IDNB, as the drawn flats and markers name theirs (look 114,
    ///     ticket B5: no IDNB, FLAD or OBJD in a value): a FLAD "flat 579", an OBJD "object 13"
    ///     (<see cref="BattlespireTalkInstall.RecordsOf" /> reads STRU records under these two only).
    /// </summary>
    private static string OwnerText(string owner, string id)
    {
        return ClassicRecordWords.Format(owner == FlatOwner
            ? ClassicRecordWords.FlatNumberValue
            : ClassicRecordWords.ObjectNumberValue, id);
    }

    private static RecordDetailModel Image(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Image);
        view.Text(ClassicRecordWords.Source, "Source");

        // The stored count is the whole .BSI file as BSI.BSA unpacks it (577 entries are LZSS in the archive), its
        // headers, palettes and tables included, and its frames may be line-table compressed: FIRE10's 22,054 bytes
        // hold a DATA of 12,712 for 12 frames of 32 x 64 (look 114, ticket B9; measure/m2_bsi.py of package
        // BS-RECORDS-POLISH). It is no count of pixels.
        view.Row(ClassicRecordWords.FileSize, ClassicRecordViewBuilder.TryInteger(view.Read("Bytes"), out var bytes)
            ? ClassicRecordWords.Format(ClassicRecordWords.BsiFileBytesValue,
                bytes.ToString("N0", CultureInfo.InvariantCulture))
            : null);
        var numbers = Numbers(record, "Image");
        if (numbers.Count == 1)
        {
            var prefix = Prefix("Image", numbers[0], 2);
            view.Read("Images");
            view.Pair(ClassicRecordWords.ImageSize, ClassicRecordWords.SizeValue, prefix + "Width", prefix + "Height");
            var frames = view.Read(prefix + "Frames");
            view.Row(ClassicRecordWords.Frames, ClassicRecordViewBuilder.CountText(frames));
            var period = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Period"));
            view.Row(ClassicRecordWords.FramePeriod, IsAnimated(frames) && period is not null
                ? ClassicRecordWords.Format(ClassicRecordWords.PeriodValue, period)
                : null);
            view.Number(ClassicRecordWords.DrawScale, prefix + "DrawScale", true);
        }
        else
        {
            view.ListCount(ClassicRecordWords.Images, "Images");
            view.List(ClassicRecordWords.Images, numbers.Select(number => ImageItem(view, number)).ToList());
        }

        view.Section(ClassicRecordWords.UsedBy);
        var users = links.UsersOf(record.FormId);
        view.List(ClassicRecordWords.Meshes, users
            .Where(static user => user.RecordType == BattlespireRecordSource.MeshRecordType)
            .Select(mesh => ClassicRecordViewBuilder.Item(mesh.EditorId ?? string.Empty,
                ClassicRecordWords.Format(ClassicRecordWords.PlanesOnValue,
                    PlanesOf(mesh, record.FormId).ToString("N0", CultureInfo.InvariantCulture)),
                mesh.FormId))
            .ToList());
        view.List(ClassicRecordWords.Levels, users
            .Where(static user => user.RecordType == BattlespireRecordSource.LevelRecordType)
            .Select(level => ClassicRecordViewBuilder.Item(level.EditorId ?? string.Empty,
                LevelUse(level, record.FormId), level.FormId))
            .ToList());
        return view.Build();
    }

    /// <summary>
    ///     One image of an entry that holds several: its size, frames and draw scale, and its frame period only when it
    ///     has more than one frame, as the single image's view shows it (a still shows its one frame whatever its
    ///     period; retail: the 34 images of SPMENU, SPMENU00, RACEPICK and PANEL are all stills).
    /// </summary>
    private static RecordDetailListItem ImageItem(ClassicRecordViewBuilder view, int number)
    {
        var prefix = Prefix("Image", number, 2);
        var width = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Width")) ?? string.Empty;
        var height = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Height")) ?? string.Empty;
        var frames = view.Read(prefix + "Frames");
        var framesText = ClassicRecordViewBuilder.CountText(frames) ?? string.Empty;
        var period = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "Period"));
        var scale = ClassicRecordViewBuilder.NumberText(view.Read(prefix + "DrawScale")) ?? string.Empty;
        var value = IsAnimated(frames) && period is not null
            ? ClassicRecordWords.Format(ClassicRecordWords.ImageValue, width, height, framesText, period, scale)
            : ClassicRecordWords.Format(ClassicRecordWords.ImageStillValue, width, height, framesText, scale);
        return ClassicRecordViewBuilder.Item((number + 1).ToString(CultureInfo.InvariantCulture), value);
    }

    /// <summary>Whether a stored frame count is more than one frame.</summary>
    private static bool IsAnimated(object? frames)
    {
        return ClassicRecordViewBuilder.TryInteger(frames, out var count) && count > 1;
    }

    /// <summary>
    ///     How many of a mesh's planes draw the image of <paramref name="image" />, over its stored textures.
    /// </summary>
    private static long PlanesOf(GenericEsmRecord mesh, uint image)
    {
        long planes = 0;
        foreach (var number in Numbers(mesh, "Texture"))
        {
            var prefix = Prefix("Texture", number, 3);
            if (mesh.Fields.GetValueOrDefault(prefix + BattlespireRecordSource.ImageSuffix) is uint target &&
                target == image &&
                ClassicRecordViewBuilder.TryInteger(mesh.Fields.GetValueOrDefault(prefix + "Planes"), out var count))
            {
                planes += count;
            }
        }

        return planes;
    }

    /// <summary>What a level draws with an image: its sky sheet, and how many of its flats.</summary>
    private static string LevelUse(GenericEsmRecord level, uint image)
    {
        var parts = new List<string>();
        if (Numbers(level, "TableLine").Any(number =>
                level.Fields.GetValueOrDefault(Prefix("TableLine", number, 1) + BattlespireRecordSource.ImageSuffix)
                    is uint target && target == image))
        {
            parts.Add(ClassicRecordWords.Get(ClassicRecordWords.SkySheet));
        }

        var flats = Numbers(level, "Flat").Count(number => level.Fields.GetValueOrDefault(
            Prefix("Flat", number, 3) + BattlespireRecordSource.ImageSuffix) is uint target && target == image);
        if (flats > 0)
        {
            parts.Add(ClassicRecordWords.Format(ClassicRecordWords.FlatsDrawnValue,
                flats.ToString("N0", CultureInfo.InvariantCulture)));
        }

        return string.Join(PartSeparator, parts);
    }

    /// <summary>A setting of a LEVELS.TXT line; an absent value leaves an empty item, which the list drops.</summary>
    private static RecordDetailListItem Setting(string labelKey, string? value)
    {
        return ClassicRecordViewBuilder.Item(ClassicRecordWords.Get(labelKey), value ?? string.Empty);
    }

    /// <summary>A target the load holds, else null (a link to a record the load lacks stays text).</summary>
    private static uint? Linked(ClassicRecordLinks links, uint? target)
    {
        return target is { } formId && links.Contains(formId) ? formId : null;
    }

    /// <summary>
    ///     The numbers of a record's fields named <paramref name="prefix" />, then digits, then any suffix
    ///     (<c>Texture000Key</c>, <c>Light004Id</c>, <c>TableLine1</c>), each once, ascending: the entries a numbered
    ///     run of the source stores, whichever of their fields each entry holds (a solid color texture stores no
    ///     <c>TextureNNN</c>).
    /// </summary>
    private static List<int> Numbers(GenericEsmRecord record, string prefix)
    {
        var numbers = new SortedSet<int>();
        foreach (var key in record.Fields.Keys)
        {
            if (ClassicRecordViewBuilder.TrySplitNumbered(key, out var name, out var number, out _) && name == prefix)
            {
                numbers.Add(number);
            }
        }

        return [.. numbers];
    }

    /// <summary>
    ///     A numbered field's name as the source writes it: the prefix and the number in <paramref name="digits" />
    ///     digits.
    /// </summary>
    private static string Prefix(string prefix, int number, int digits)
    {
        return prefix + number.ToString("D" + digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture);
    }
}
