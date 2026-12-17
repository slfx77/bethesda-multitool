using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Arena's four synthesized record types (<see cref="ArenaRecordSource" />), each field
///     the source stores under a label, in a value format, and a place linked to the record it names:
///     <list type="bullet">
///         <item>
///             <c>APRV</c>, a province of CITYDATA: its rectangle on the world map; its named locations, each a link
///             to its <c>ALOC</c> with its kind; how many of each kind; its index (Advanced).
///         </item>
///         <item>
///             <c>ALOC</c>, a named location slot: its province as a link to the <c>APRV</c>, its kind, its position on
///             the province map, whether a dungeon is shown on the map; its slot (Advanced).
///         </item>
///         <item>
///             <c>AINF</c>, a level's <c>.INF</c>: its texture, flat, text and riddle counts, its menu ids and its
///             ceiling as loaded; its sounds (the id the level data uses, the .VOC), texts (by *TEXT id) and door keys.
///         </item>
///         <item>
///             <c>ATPL</c>, a TEMPLATE.DAT entry: its variant letter and tileset copy, the % codes its strings use in
///             first-use order ('%' then letters, then digits: <see cref="TemplateCodes" />), each with what it stands
///             for as ACD.EXE v1.07 reads it (<see cref="ArenaTemplateCodes.MeaningKey" />), its strings; its key
///             (Advanced).
///         </item>
///     </list>
///     Kind names are the record's stored names in words (<see cref="ClassicRecordViewBuilder.SpacedWords" />,
///     "City State"), ours, as ACD.EXE's own words for them were not read. The views read only what the records store;
///     A.EXE's item and creature tables are not records (owner question Q13).
/// </summary>
internal static class ArenaRecordViews
{
    /// <summary>The view of an Arena record, or null for a type this class does not know.</summary>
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
            ArenaRecordSource.ProvinceRecordType when domain == ArenaRecordSource.ProvinceDomain
                => Province(record, links),
            ArenaRecordSource.LocationRecordType when domain == ArenaRecordSource.LocationDomain
                => Location(record, links),
            ArenaRecordSource.InfRecordType when domain == ArenaRecordSource.InfDomain => Level(record),
            ArenaRecordSource.TemplateRecordType when domain == ArenaRecordSource.TemplateDomain => Template(record),
            _ => null
        };
    }

    /// <summary>
    ///     The % codes of TEMPLATE.DAT strings in first-use order, each once: a '%' followed by one or more ASCII
    ///     letters, then any ASCII digits ("%cn", "%cn2", "%g3"). The rule is ours, measured on the CD's and Steam's
    ///     TEMPLATE.DAT (byte-identical): every one of its 3,475 '%' signs is followed by a letter, every letter run
    ///     ends at a character that is no letter, and three codes carry a digit (%cn2 66 times, %g2 32, %g3 21). What
    ///     a code stands for: <see cref="ArenaTemplateCodes" />. A '%' followed by no letter is not a code.
    /// </summary>
    /// <param name="texts">The strings.</param>
    /// <returns>The codes.</returns>
    internal static IReadOnlyList<string> TemplateCodes(IEnumerable<string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var codes = new List<string>();
        foreach (var text in texts)
        {
            var i = 0;
            while (i < text.Length)
            {
                if (text[i] != '%')
                {
                    i++;
                    continue;
                }

                var end = i + 1;
                while (end < text.Length && char.IsAsciiLetter(text[end]))
                {
                    end++;
                }

                if (end == i + 1)
                {
                    i++;
                    continue;
                }

                while (end < text.Length && char.IsAsciiDigit(text[end]))
                {
                    end++;
                }

                var code = text[i..end];
                if (!codes.Contains(code, StringComparer.Ordinal))
                {
                    codes.Add(code);
                }

                i = end;
            }
        }

        return codes;
    }

    private static RecordDetailModel Province(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Province);
        view.Pair(ClassicRecordWords.WorldMapPosition, ClassicRecordWords.PointValue, "MapX", "MapY");
        view.Pair(ClassicRecordWords.WorldMapSize, ClassicRecordWords.SizeValue, "MapWidth", "MapHeight");
        view.Number(ClassicRecordWords.Index, "ProvinceIndex", true);
        var kinds = new List<RecordDetailListItem>();
        foreach (var kind in Enum.GetNames<ArenaLocationKind>())
        {
            if (ClassicRecordViewBuilder.CountText(view.Read(kind)) is { } count)
            {
                kinds.Add(ClassicRecordViewBuilder.Item(ClassicRecordViewBuilder.SpacedWords(kind), count));
            }
        }

        view.List(ClassicRecordWords.ByKind, kinds);
        view.Section(ClassicRecordWords.Locations);
        view.ListCount(ClassicRecordWords.Locations, "NamedLocations");
        view.List(ClassicRecordWords.Locations, links.ChildrenOf(record.FormId)
            .Select(location => ClassicRecordViewBuilder.Item(location.FullName ?? location.EditorId ?? string.Empty,
                location.Fields.GetValueOrDefault("Kind") is string kind
                    ? ClassicRecordViewBuilder.SpacedWords(kind)
                    : string.Empty,
                location.FormId))
            .ToList());
        return view.Build();
    }

    private static RecordDetailModel Location(GenericEsmRecord record, ClassicRecordLinks links)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Location);
        var province = ClassicRecordLinks.ParentOf(BethesdaGame.Arena, record);
        view.Link(ClassicRecordWords.Province, "Province",
            province is { } provinceId && links.Contains(provinceId) ? provinceId : null);
        view.Words(ClassicRecordWords.Kind, "Kind");
        view.Pair(ClassicRecordWords.ProvinceMapPosition, ClassicRecordWords.PointValue, "MapX", "MapY");
        view.YesNo(ClassicRecordWords.ShownOnMap, "Visible");
        view.Number(ClassicRecordWords.Slot, "Slot", true);
        return view.Build();
    }

    private static RecordDetailModel Level(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.Level);
        view.Count(ClassicRecordWords.FloorTextures, "FloorTextures");
        view.Count(ClassicRecordWords.WallTextures, "WallTextures");
        view.Count(ClassicRecordWords.Flats, "Flats");
        view.YesNo(ClassicRecordWords.FlatsNoShow, "FlatsNoShow");
        view.Count(ClassicRecordWords.TextEntries, "Texts");
        view.Count(ClassicRecordWords.Riddles, "Riddles");
        view.Text(ClassicRecordWords.MenuIds, "MenuIds");

        view.Section(ClassicRecordWords.Ceiling);
        view.Number(ClassicRecordWords.Height, "CeilingHeight");
        view.Text(ClassicRecordWords.BoxScales, "CeilingBoxScale");
        view.YesNo(ClassicRecordWords.FogInterior, "FogInterior");
        view.Count(ClassicRecordWords.CeilingLines, "CeilingDirectives");

        view.Section(ClassicRecordWords.Sounds);
        view.ListCount(ClassicRecordWords.Sounds, "Sounds");
        view.List(ClassicRecordWords.Sounds, ClassicRecordViewBuilder.Pairs(view.Read("SoundFiles"))
            .Select(sound => ClassicRecordViewBuilder.Item(sound.Name, sound.Value))
            .ToList());

        view.Section(ClassicRecordWords.Texts);
        view.List(ClassicRecordWords.Texts, view.ReadNumbered("Text")
            .Select(text => ClassicRecordViewBuilder.Item(text.Number.ToString(CultureInfo.InvariantCulture),
                text.Text))
            .ToList());
        view.List(ClassicRecordWords.DoorKeys, DoorKeys(view.Read("DoorKeys")));
        return view.Build();
    }

    /// <summary>
    ///     The door keys the source stores as "3:+123, 4:+5" (a *TEXT id, then the key id its '+' line gives): each the
    ///     text id with "Key 123". A part of another shape is kept as it is.
    /// </summary>
    private static List<RecordDetailListItem> DoorKeys(object? value)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var (part, _) in ClassicRecordViewBuilder.Pairs(value))
        {
            var colon = part.IndexOf(":+", StringComparison.Ordinal);
            items.Add(colon > 0 && colon + 2 < part.Length
                ? ClassicRecordViewBuilder.Item(part[..colon],
                    ClassicRecordWords.Format(ClassicRecordWords.KeyValue, part[(colon + 2)..]))
                : ClassicRecordViewBuilder.Item(string.Empty, part));
        }

        return items;
    }

    private static RecordDetailModel Template(GenericEsmRecord record)
    {
        var view = new ClassicRecordViewBuilder(record);
        view.Section(ClassicRecordWords.TemplateEntry);
        view.Row(ClassicRecordWords.Key, view.Read("Key") is int key
            ? "#" + key.ToString("D4", CultureInfo.InvariantCulture)
            : null, true);
        view.Text(ClassicRecordWords.Variant, "Variant");
        view.Number(ClassicRecordWords.TilesetCopy, "TilesetCopy");
        var strings = view.ReadNumbered("Value");
        var entryKey = view.Read("Key") as int?;
        view.List(ClassicRecordWords.Codes, TemplateCodes(strings.Select(text => text.Text))
            .Select(code => ClassicRecordViewBuilder.Item(code,
                ClassicRecordWords.Get(ArenaTemplateCodes.MeaningKey(code, entryKey))))
            .ToList());

        view.Section(ClassicRecordWords.Strings);
        view.ListCount(ClassicRecordWords.Strings, "Values");
        view.List(ClassicRecordWords.Strings, strings
            .Select(text => ClassicRecordViewBuilder.Item((text.Number + 1).ToString(CultureInfo.InvariantCulture),
                text.Text))
            .ToList());
        return view.Build();
    }
}
