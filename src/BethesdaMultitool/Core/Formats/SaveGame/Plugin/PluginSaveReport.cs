using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>Writes a Skyrim or Fallout 4 save as reports: file name to content.</summary>
internal static class PluginSaveReport
{
    /// <summary>The number of the actor value One-Handed; the other skills follow it.</summary>
    private const uint FirstSkill = 6;

    /// <summary>Skyrim's skills in the order of the NPC_ record's DNAM.</summary>
    private static readonly string[] SkillNames =
    [
        "One-Handed", "Two-Handed", "Archery", "Block", "Smithing", "Heavy Armor", "Light Armor", "Pickpocket",
        "Lockpicking", "Sneak", "Alchemy", "Speech", "Alteration", "Conjuration", "Destruction", "Illusion",
        "Restoration", "Enchanting"
    ];

    public static Dictionary<string, string> Generate(PluginSaveContents contents, PluginSaveNames names)
    {
        var reports = ClassicSaveReport.Generate(Describe(contents, names));
        reports["character.csv"] = Character(contents.ReadPlayer(), names);
        AddValues(reports, contents, names);
        reports["inventory.csv"] = Inventory(contents, names);
        reports["made_items.csv"] = Table("FormID,Kind,Uses,Effects", contents.MadeItems, item =>
            [Fmt.FId(contents.Resolve(item.Record)), item.Kind, Text(item.Uses), Effects(item, names)]);
        reports["favorites.csv"] = Table("FormID,Plugin,Name,FavoriteSlot", contents.Favorites, favorite =>
            [.. Record(contents, names, contents.Resolve(favorite.Record)), Text(favorite.Slot)]);
        reports["gameplay_stats.csv"] = Table("Category,Stat,Value", contents.Statistics, stat =>
            [Text(stat.Category), stat.Name, Text(stat.Value)]);
        reports["global_variables.csv"] = Table("FormID,Plugin,Name,Value", contents.Variables, variable =>
            [.. Record(contents, names, contents.Resolve(variable.RefId)), Text(variable.Value)]);
        reports["visited_worldspaces.csv"] = Table("FormID,Plugin,Name", contents.VisitedWorldspaces, world =>
            Record(contents, names, world));
        reports["changed_forms.csv"] = ChangedForms(contents, names);
        new PluginSaveQuestReport(contents, names).AddTo(reports);
        return reports;
    }

    /// <summary>The header's fields with what the contents add to them.</summary>
    public static ClassicSaveDetails Describe(PluginSaveContents contents, PluginSaveNames names)
    {
        var details = PluginSaveHeaderFields.Describe(contents.File);
        var fields = new List<ClassicSaveField>(details.Fields);
        if (contents.PlayerPlace is { } place)
        {
            fields.Add(new("Location", "World", names.Describe(place.WorldspaceRefId)));
            fields.Add(new("Location", "Cell", names.Describe(place.CellRefId)));
            fields.Add(new("Location", "Grid", FormattableString.Invariant($"{place.CoordX}, {place.CoordY}")));
            fields.Add(new("Location", "Position (X, Y, Z)",
                FormattableString.Invariant($"{place.PosX:F2}, {place.PosY:F2}, {place.PosZ:F2}")));
        }

        if (contents.ReadPlayerReference() is { Items: null } player)
        {
            fields.Add(new("Character", "Inventory", player.UnreadExtra is { } extra ? $"(not read: extra {extra:X2})" : "(not saved)"));
        }

        fields.AddRange(contents.Forms.GroupBy(form => form.Type).OrderByDescending(type => type.Count())
            .Select(type => new ClassicSaveField("Changed records",
                PluginSaveForm.TypeName(contents.File.Game, type.Key), Text(type.Count()), IsSourceName: true)));
        return details with { Fields = fields };
    }

    private static string Character(PluginSavedPerson? player, PluginSaveNames names)
    {
        var rows = new List<(string Part, string Value)>();
        if (player is not null)
        {
            Add("Name", player.Name);
            Add("Sex", player.IsFemale switch { null => null, true => "Female", false => "Male" });
            Add("Race", names.Describe(player.Race));
            Add("Original race", names.Describe(player.OriginalRace));
            Add("Class", names.Describe(player.Class));
            Add("Base skills", player.BaseSkills is { } skills
                ? string.Join("; ", skills.Select((skill, index) => $"{SkillNames[index]} {skill}"))
                : null);
            Add("Hair color", names.Describe(player.HairColor));
            Add("Facial hair color", names.Describe(player.FacialHairColor));
            Add("Skin tint", player.SkinTint is { } tint ? Color(tint) : null);
            Add("Face texture", names.Describe(player.FaceTexture));
            Add("Head parts", names.Describe(player.HeadParts));
            Add("Face sliders", Numbers(player.FaceSliders));
            Add("Face presets", string.Join(' ', player.FacePresets.Select(preset => preset is { } set ? Text(set) : "-")));
            Add("Face morphs", string.Join("; ", player.FaceMorphs.Select(morph =>
                FormattableString.Invariant($"{morph.Key:X8} {morph.Value:R}"))));
            Add("Face regions", string.Join("; ", player.FaceRegions.Select(region =>
                FormattableString.Invariant($"{region.Id:X8} {Numbers(region.Values)}"))));
            Add("Face tints", string.Join("; ", player.FaceTints.Select(layer =>
                FormattableString.Invariant($"{layer.Id} color {layer.Color} strength {layer.Strength:R}"))));
            Add("Body weight", player.BodyWeight is { } weight ? Numbers([weight.X, weight.Y, weight.Z]) : null);
            Add("Body regions", Numbers(player.BodyRegions));
            Add("Outfit", names.Describe(player.Outfit));
            Add("Sleep outfit", names.Describe(player.SleepOutfit));
        }

        return Table("Part,Saved", rows, row => [row.Part, row.Value]);

        void Add(string part, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                rows.Add((part, value));
            }
        }
    }

    /// <summary>The player's values, skills and perks. A skill's level is the actor value of the same place.</summary>
    private static void AddValues(Dictionary<string, string> reports, PluginSaveContents contents, PluginSaveNames names)
    {
        var player = contents.ReadPlayerValues();
        var values = player?.ActorValues ?? [];
        reports["actor_values.csv"] = Table("Name,FormID,Plugin,Base,Permanent,Temporary,Damage", values, value =>
        {
            string?[] record = value.Record is { } id ? Record(contents, names, contents.Resolve(id)) : ["", "", ""];
            return [value.Name ?? record[2], record[0], record[1], Text(value.Base), .. Place(value.Changes)];
        });
        reports["skills.csv"] = Table(
            "Skill,Level,ProgressLevel,Experience,NextLevelExperience,TimesLegendary",
            (player?.Skills ?? []).Select((skill, index) => (Skill: skill, Index: index)), row =>
            {
                var name = PluginActorValueNames.Find(isSkyrim: true, FirstSkill + (uint)row.Index);
                return
                [
                    SkillNames[row.Index], Text(values.FirstOrDefault(value => value.Name == name)?.Base),
                    Text(row.Skill.Level), Text(row.Skill.Experience), Text(row.Skill.NextLevelExperience),
                    Text(row.Skill.TimesLegendary)
                ];
            });
        reports["perks.csv"] = Table("FormID,Plugin,Name,Rank", player?.Perks ?? [], perk =>
            [.. Record(contents, names, contents.Resolve(perk.Record)), Text(perk.Rank)]);
    }

    /// <summary>One row for each stack; an entry without one has a row of its own.</summary>
    private static string Inventory(PluginSaveContents contents, PluginSaveNames names)
    {
        var rows = (contents.ReadPlayerReference()?.Items ?? []).SelectMany(item => item.Stacks.Count == 0
            ? [(Item: item, Stack: null)]
            : item.Stacks.Select(stack => (Item: item, Stack: (PluginSavedStack?)stack)));
        var made = contents.MadeItems.DistinctBy(item => item.Record).ToDictionary(item => item.Record);
        return Table("FormID,Plugin,Name,Count,StackCount,Equipped,GivenName,Health,Charge,Enchantment,Poison,Soul," +
                     "FavoriteSlot,Owner,Mods,Effects", rows, row =>
        [
            .. Record(contents, names, contents.Resolve(row.Item.Record)), Text(row.Item.Count),
            Text(row.Stack?.Count), row.Stack?.IsEquipped == true ? "yes" : "", row.Stack?.Name,
            Text(row.Stack?.Health), Text(row.Stack?.Charge), names.Describe(row.Stack?.Enchantment),
            names.Describe(row.Stack?.Poison), Text(row.Stack?.Soul), Text(row.Stack?.FavoriteSlot),
            names.Describe(row.Stack?.Owner), names.Describe(row.Stack?.Mods ?? []),
            Effects(made.GetValueOrDefault(row.Item.Record) ??
                    made.GetValueOrDefault(row.Stack?.Enchantment ?? default), names)
        ]);
    }

    /// <summary>What a potion or an enchantment made in play does: "Restore Health 25; Fear 3 for 30 s".</summary>
    private static string Effects(PluginMadeItem? item, PluginSaveNames names) =>
        string.Join("; ", (item?.Effects ?? []).Select(effect =>
            (names.Find(effect.Effect) ?? names.Describe(effect.Effect)) + $" {Text(effect.Magnitude)}" +
            (effect.Duration == 0 ? "" : $" for {Text(effect.Duration)} s") +
            (effect.Area == 0 ? "" : $" within {Text(effect.Area)} ft")));

    private static string ChangedForms(PluginSaveContents contents, PluginSaveNames names) =>
        Table("FormID,Plugin,Name,Type,Flags,DataSize,CellOrWorldspace,PosX,PosY,PosZ,RotX,RotY,RotZ,Base,Scale," +
              "Extras,UnreadExtra,Items", contents.Forms, form =>
        {
            var reference = form.IsPlaced(contents.File.Game) ? contents.ReadReference(form) : null;
            var place = reference?.Place;
            return
            [
                .. Record(contents, names, contents.Resolve(form.Id)),
                PluginSaveForm.TypeName(contents.File.Game, form.Type), $"0x{form.Flags:X8}",
                Text(form.IsCompressed ? form.Length : form.StoredLength), names.Describe(place?.WorldOrCell),
                .. Place(place?.Position), .. Place(place?.Rotation), names.Describe(reference?.Base),
                Text(reference?.Scale), string.Join(' ', reference?.Extras.Select(extra => extra.Name) ?? []),
                reference?.UnreadExtra?.ToString("X2", CultureInfo.InvariantCulture),
                Text(reference?.Items?.Count)
            ];
        });

    internal static string?[] Record(PluginSaveContents contents, PluginSaveNames names, uint formId) =>
        [Fmt.FId(formId), contents.Origin(formId)?.Plugin, names.Find(formId)];

    internal static string[] Place(Vector3? vector) => vector is { } set
        ? [Text(set.X), Text(set.Y), Text(set.Z)]
        : ["", "", ""];

    internal static string Color(uint tint) =>
        FormattableString.Invariant($"#{tint & 0xFF:X2}{(tint >> 8) & 0xFF:X2}{(tint >> 16) & 0xFF:X2}");

    internal static string Numbers(IEnumerable<float> numbers) => string.Join(' ', numbers.Select(number => Text(number)));

    internal static string Text(IFormattable? value) => value?.ToString(null, CultureInfo.InvariantCulture) ?? "";

    internal static string Table<T>(string header, IEnumerable<T> rows, Func<T, IReadOnlyList<string?>> cells)
    {
        var table = new StringBuilder(header).AppendLine();
        foreach (var row in rows)
        {
            table.AppendLine(string.Join(',', cells(row).Select(Fmt.CsvEscape)));
        }

        return table.ToString();
    }
}
