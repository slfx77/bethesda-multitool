using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using static BethesdaMultitool.Core.Formats.SaveGame.Plugin.PluginSaveReport;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>Writes an Oblivion or Oblivion Remastered save as reports: file name to content.</summary>
internal sealed class OblivionSaveReport
{
    private const uint GameYear = 0x35;
    private const uint GameMonth = 0x36;
    private const uint GameDay = 0x37;

    private static readonly string[] Specializations = ["Combat", "Magic", "Stealth"];

    private readonly OblivionSaveContents _contents;
    private readonly OblivionSaveNames _names;
    private readonly OblivionSavedActorBase? _base;
    private readonly OblivionSavedPlayer? _player;
    private readonly string? _unreadPlayer;

    private OblivionSaveReport(OblivionSaveContents contents, OblivionSaveNames names)
    {
        (_contents, _names) = (contents, names);
        _base = contents.ReadPlayerBase();
        try
        {
            _player = contents.ReadPlayer();
        }
        catch (InvalidDataException error)
        {
            _unreadPlayer = error.Message;
        }
    }

    public static Dictionary<string, string> Generate(OblivionSaveContents contents, OblivionSaveNames names) =>
        new OblivionSaveReport(contents, names).Generate();

    /// <summary>The header's fields with what the contents add to them.</summary>
    public static ClassicSaveDetails Describe(OblivionSaveContents contents, OblivionSaveNames names) =>
        new OblivionSaveReport(contents, names).Describe();

    internal static ClassicSaveDetails? DescribeForRecords(string path)
    {
        var save = OblivionSaveFile.TryRead(path);
        if (save is null) return null;

        try
        {
            var contents = OblivionSaveContents.Read(save);
            return Describe(contents, new OblivionSaveNames(contents));
        }
        catch (InvalidDataException error)
        {
            var header = save.Describe();
            return header with { Fields = [.. header.Fields, new("Save", "Reader", error.Message)] };
        }
    }

    private Dictionary<string, string> Generate()
    {
        var reports = ClassicSaveReport.Generate(Describe());
        reports["character.csv"] = Table("Part,Saved", Character().Where(row => !string.IsNullOrEmpty(row.Value)),
            row => [row.Part, row.Value]);
        if (_contents.File.Remaster is { } remaster)
        {
            reports["look.csv"] = Table("Section,Name,Value", remaster.Look, row => [row.Section, row.Name, row.Value]);
        }

        reports["actor_values.csv"] = Table("Name,Base,Magic,Script,Damage",
            _player is null ? [] : Enumerable.Range(0, OblivionActorValues.Count), value =>
            [
                OblivionActorValues.Names[value], Text(Base(value)), Text(_player!.Magic[value]),
                Text(_player.Script[value]), Text(_player.Damage[value])
            ]);
        reports["skills.csv"] = Table("Skill,Base,UseSinceLastIncrease", _player?.SkillUse.Index() ?? [], skill =>
        [
            OblivionActorProfileFields.SkillNames[skill.Index], Text(_base?.Skills?[skill.Index]), Text(skill.Item)
        ]);
        reports["attribute_uses.csv"] = Table(
            "LevelsAhead," + string.Join(',', OblivionActorProfileFields.AttributeNames),
            _player?.AttributeUses.Index() ?? [], level => [Text(level.Index + 1), .. level.Item.Select(uses => Text(uses))]);
        reports["inventory.csv"] = Inventory(_player?.Actor.Items ?? []);
        reports["spells.csv"] = Records(_base?.Spells ?? []);
        reports["factions.csv"] = Table("FormID,Plugin,Name,Rank", _base?.Factions ?? [], row =>
            [.. Record(row.Faction), Text(row.Rank)]);
        reports["active_effects.csv"] = Table("FormID,Plugin,Name,Effect", _player?.Effects ?? [], effect =>
            [.. Record(effect.Source), Text(effect.Index + 1)]);
        reports["known_effects.csv"] = Table("Effect", _player?.KnownEffects ?? [], effect => [effect]);
        reports["topics.csv"] = Records(_player?.Topics ?? []);
        reports["gameplay_stats.csv"] = Table("Stat,Value", _player?.Statistics.Index() ?? [], stat =>
            [OblivionActorValues.Statistics[stat.Index], Text(stat.Item)]);
        reports["deaths.csv"] = Table("FormID,Plugin,Name,Count", _contents.Deaths, row =>
            [.. Record(row.Record), Text(row.Count)]);
        reports["made_items.csv"] = Table("FormID,Kind,Name,Enchantment,Effects", _contents.MadeRecords, made =>
        [
            Fmt.FId(made.FormId), made.Type, _names.Find(made.FormId), _names.Describe(made.Enchantment),
            string.Join("; ", made.Effects.Select(Describe))
        ]);
        reports["global_variables.csv"] = Table("FormID,Plugin,Name,Value", _contents.Variables, variable =>
            [.. Record(variable.Record), Text(variable.Value)]);
        reports["visited_worldspaces.csv"] = Records(_contents.VisitedWorldspaces);
        reports["changed_forms.csv"] = ChangedRecords();
        new OblivionSaveQuestReport(_contents, _names, _player?.Journal ?? []).AddTo(reports);
        return reports;
    }

    private ClassicSaveDetails Describe()
    {
        var details = _contents.File.Describe();
        var fields = new List<ClassicSaveField>(details.Fields)
        {
            new("Save", "Game date", GameDate()),
            new("Location", "World", _names.Describe(_contents.World)),
            new("Location", "Cell", _names.Describe(_contents.Cell)),
            new("Location", "Grid", FormattableString.Invariant($"{_contents.GridX}, {_contents.GridY}")),
            new("Location", "Position (X, Y, Z)", FormattableString.Invariant(
                $"{_contents.Position.X:F2}, {_contents.Position.Y:F2}, {_contents.Position.Z:F2}"))
        };
        if (_unreadPlayer is not null)
        {
            fields.Add(new("Character", "Inventory", $"(not read: {_unreadPlayer})"));
        }

        fields.AddRange(_contents.Changes.GroupBy(change => change.TypeName).OrderByDescending(type => type.Count())
            .Select(type => new ClassicSaveField("Changed records", type.Key, Text(type.Count()), IsSourceName: true)));
        return details with { Fields = fields };
    }

    /// <summary>The date of the game's own variables, which count the months from 0.</summary>
    private string GameDate()
    {
        var variables = _contents.Variables.Where(variable => variable.Record is GameYear or GameMonth or GameDay)
            .DistinctBy(variable => variable.Record).ToDictionary(variable => variable.Record, variable => (int)variable.Value);
        return variables.Count == 3
            ? OblivionCalendar.Describe(variables[GameYear], variables[GameMonth], variables[GameDay])
            : FormattableString.Invariant($"{_contents.File.Header.Days:F2}");
    }

    private IEnumerable<(string Part, string? Value)> Character()
    {
        yield return ("Name", _contents.File.Words(_contents.File.Header.PlayerName));
        if (_player is { } player)
        {
            yield return ("Sex", player.IsFemale ? "Female" : "Male");
            yield return ("Race", _names.Describe(player.Race));
            yield return ("Birthsign", _names.Describe(player.Birthsign));
            yield return ("Class", player.CustomClass is { } made
                ? _contents.File.Words(made.Name)
                : _names.Describe(player.Class));
            if (player.CustomClass is { } custom)
            {
                yield return ("Class description", _contents.File.Words(custom.Description));
                yield return ("Specialization", custom.Specialization < Specializations.Length
                    ? Specializations[custom.Specialization]
                    : Text(custom.Specialization));
                yield return ("Favored attributes", string.Join("; ", custom.Attributes.Select(OblivionActorValues.Find)));
                yield return ("Major skills", string.Join("; ", custom.Skills.Select(OblivionActorValues.Find)));
            }

            yield return ("Fame", Text(player.Fame));
            yield return ("Infamy", Text(player.Infamy));
            yield return ("Bounty", Text(player.Actor.Extras
                .Where(extra => extra.Kind == OblivionExtra.CrimeGold).Sum(extra => extra.Number)));
            yield return ("Level progress", Text(player.LevelProgress));
            yield return ("Hair", _names.Describe(player.Hair));
            yield return ("Hair length", Text(player.HairLength));
            yield return ("Hair color", Color(player.HairColor));
            yield return ("Eyes", _names.Describe(player.Eyes));
            yield return ("Face shape", Numbers(player.Face[..80]));
            yield return ("Face skin", Numbers(player.Face[80..]));
        }

        yield return ("Base health", Text(_base?.Health));
        yield return ("Base magicka", Text(_base?.General?.Magicka));
        yield return ("Base fatigue", Text(_base?.General?.Fatigue));
        yield return ("Body kind", Text(_contents.File.Remaster?.BodyKind));
    }

    /// <summary>An attribute or skill without any change; the game computes the others.</summary>
    private byte? Base(int value) => value switch
    {
        < OblivionActorValues.AttributeCount => _base?.Attributes?[value],
        >= OblivionActorValues.FirstSkill and < OblivionActorValues.FirstSkill + OblivionActorValues.SkillCount =>
            _base?.Skills?[value - OblivionActorValues.FirstSkill],
        _ => null
    };

    /// <summary>One row for each stack; an item without extra data has a row of its own.</summary>
    private string Inventory(List<OblivionSavedItem> items) => Table(
        "FormID,Plugin,Name,Count,StackCount,Equipped,Health,Uses,TimeLeft,Charge,Soul,Poison,Owner,QuickKey,OtherExtras",
        items.SelectMany(item => item.Stacks.Count == 0
            ? [(Item: item, Extras: (List<OblivionExtra>)[])]
            : item.Stacks.Select(stack => (Item: item, Extras: stack))), row =>
        {
            return
            [
                .. Record(row.Item.Record), Text(row.Item.Count), Number(OblivionExtra.Count),
                row.Extras.Any(extra => extra.Kind is OblivionExtra.Worn or OblivionExtra.WornLeft) ? "yes" : "",
                Number(OblivionExtra.Health), Number(OblivionExtra.Uses), Number(OblivionExtra.TimeLeft),
                Number(OblivionExtra.Charge), Soul(), Found(OblivionExtra.Poison), Found(OblivionExtra.Owner),
                Number(OblivionExtra.QuickKey),
                string.Join(' ', row.Extras.Where(extra => extra.Kind is not (OblivionExtra.Count or OblivionExtra.Worn or
                    OblivionExtra.WornLeft or OblivionExtra.Health or OblivionExtra.Uses or OblivionExtra.TimeLeft or
                    OblivionExtra.Charge or OblivionExtra.Soul or OblivionExtra.Poison or OblivionExtra.Owner or
                    OblivionExtra.QuickKey)).Select(extra => extra.Name))
            ];

            OblivionExtra? Find(byte kind) => row.Extras.Where(extra => extra.Kind == kind).Cast<OblivionExtra?>().FirstOrDefault();

            string Number(byte kind) => Text(Find(kind)?.Number);

            string Found(byte kind) => _names.Describe(Find(kind)?.Record ?? 0);

            string Soul() => Find(OblivionExtra.Soul) is not { } soul ? ""
                : (int)soul.Number is var size && size < OblivionActorProfileFields.SoulNames.Length
                    ? OblivionActorProfileFields.SoulNames[size]
                    : Text(size);
        });

    private string ChangedRecords() =>
        Table("FormID,Plugin,Name,Type,Flags,DataSize,CellOrWorldspace,PosX,PosY,PosZ,RotX,RotY,RotZ,Base,Scale," +
              "Extras,Items,Flight,ShotOrCastBy,Unread", _contents.Changes, change =>
        {
            var reference = ReadReference(change);
            return
            [
                .. Record(change.FormId), change.TypeName, $"0x{change.Flags:X8}", Text(change.Length),
                _names.Describe(reference?.Place?.WorldOrCell ?? 0), .. Place(reference?.Place?.Position),
                .. Place(reference?.Place?.Rotation), _names.Describe(reference?.Place?.Base ?? 0),
                Text(reference?.Scale), string.Join(' ', reference?.Extras.Select(extra => extra.Name) ?? []),
                Text(reference?.Items?.Count), Flight(reference), _names.Describe(reference?.Flight?.Source ?? 0),
                reference?.Unread
            ];
        });

    private string Flight(OblivionSavedReference? reference) => reference?.Place switch
    {
        { Kind: OblivionObjectKind.Arrow } => reference.Flight is { HasHit: true } ? "Arrow that has hit" : "Arrow in flight",
        { Kind: OblivionObjectKind.Spell, Shape: var shape } =>
            $"Spell ({shape}) {_names.Describe(reference.Flight?.Spell ?? 0)}".TrimEnd(),
        _ => ""
    };

    private OblivionSavedReference? ReadReference(OblivionChange change)
    {
        if (!change.IsPlaced)
        {
            return null;
        }

        return change.FormId == OblivionSavedPlayer.Reference && _player is not null
            ? _player.Actor
            : _contents.ReadReference(change);
    }

    private static string Describe(OblivionMadeEffect effect) => string.Create(CultureInfo.InvariantCulture,
        $"{effect.Code} {effect.Magnitude}") + (effect.Duration == 0 ? "" : $" for {effect.Duration} s") +
        (effect.Area == 0 ? "" : $" within {effect.Area} ft");

    private string Records(List<uint> records) => Table("FormID,Plugin,Name", records, Record);

    private string?[] Record(uint formId) => Record(_contents, _names, formId);

    internal static string?[] Record(OblivionSaveContents contents, OblivionSaveNames names, uint formId) =>
        [Fmt.FId(formId), contents.Origin(formId)?.Plugin, names.Find(formId)];
}
