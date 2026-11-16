using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tes3;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.RecordDetailHelpers;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;

/// <summary>
///     The Morrowind view of an NPC_ or CREA: its stored values with xEdit's labels, every reference a link in the
///     record types its field names. An NPC_ of 12 NPDT bytes is auto-calculated: the plugin stores level,
///     disposition, reputation, rank and gold only, and the view says so instead of showing absent stats.
/// </summary>
internal static class Tes3ActorView
{
    internal static RecordDetailModel Build(GenericEsmRecord record, Tes3IdIndex ids)
    {
        var identity = Tes3ViewEntries.Identity(record, ids);
        var actor = record.Tes3?.Actor;
        if (actor is null)
        {
            return Model(record.RecordType, record.FormId, record.EditorId, record.FullName,
                [Section("Identity", identity)]);
        }

        var isNpc = record.RecordType == "NPC_";
        var flagNames = isNpc ? Tes3RecordLabels.NpcFlags : Tes3RecordLabels.CreatureFlags;
        if (isNpc)
        {
            identity.Add(Tes3ViewEntries.Link("Race", actor.Race, Tes3ReferenceFields.Races, ids));
            identity.Add(Tes3ViewEntries.Link("Class", actor.Class, Tes3ReferenceFields.Classes, ids));
            identity.Add(Tes3ViewEntries.Link("Faction", actor.Faction, Tes3ReferenceFields.Factions, ids));
            if (!string.IsNullOrEmpty(actor.Faction))
            {
                identity.Add(Scalar("Rank", Tes3ViewEntries.Number(actor.Rank)));
            }

            identity.Add(Scalar("Female", BoolText(actor.Flags is { } stored ? (stored & 1) != 0 : null)));
        }
        else
        {
            identity.Add(Scalar("Creature Type",
                actor.CreatureType is { } creatureType ? Tes3RecordLabels.CreatureType(creatureType) : null));
        }

        identity.Add(Scalar("Level", Tes3ViewEntries.Number(actor.Level)));
        identity.Add(Scalar("Flags", actor.Flags is { } flags ? Tes3RecordLabels.Flags(flags, flagNames) : null));
        identity.Add(Tes3ViewEntries.Link("Script", actor.Script, Tes3ReferenceFields.Scripts, ids));

        var appearance = new List<RecordDetailEntry>
        {
            Scalar("Model", actor.Model),
            Scalar("Scale", Tes3ViewEntries.TwoDecimals(actor.Scale))
        };
        if (isNpc)
        {
            appearance.Add(Tes3ViewEntries.Link("Head Body Part", actor.HeadBodyPart, Tes3ReferenceFields.BodyParts,
                ids));
            appearance.Add(Tes3ViewEntries.Link("Hair Body Part", actor.HairBodyPart, Tes3ReferenceFields.BodyParts,
                ids));
        }
        else
        {
            appearance.Add(Tes3ViewEntries.Link("Sound Generator Creature", actor.SoundGeneratorCreature,
                Tes3ReferenceFields.Creatures, ids));
        }

        return Model(record.RecordType, record.FormId, record.EditorId, record.FullName,
        [
            Section("Identity", identity),
            Section("Appearance", appearance),
            Section("Stats", Stats(actor, isNpc)),
            ListSection("Attributes", Named(Tes3RecordLabels.Attributes, actor.Attributes)),
            ListSection("Skills", Named(isNpc ? Tes3RecordLabels.Skills : Tes3RecordLabels.CreatureSkills,
                actor.Skills)),
            ListSection("Attacks", Attacks(actor)),
            Section("AI", Ai(actor)),
            ListSection("Inventory", Inventory(actor, ids)),
            ListSection("Spells", Spells(actor, ids)),
            ListSection("Travel Destinations", Travel(actor, ids))
        ]);
    }

    private static List<RecordDetailEntry> Stats(Tes3ActorData actor, bool isNpc)
    {
        if (isNpc && actor.IsAutoCalculated)
        {
            return
            [
                Scalar("Stored Stats",
                    "Auto-calculated: the plugin stores level, disposition, reputation, rank and gold only"),
                Scalar("Disposition", Tes3ViewEntries.Number(actor.Disposition)),
                Scalar("Reputation", Tes3ViewEntries.Number(actor.Reputation)),
                Scalar("Gold", Tes3ViewEntries.Number(actor.Gold))
            ];
        }

        var stats = new List<RecordDetailEntry>
        {
            Scalar("Health", Tes3ViewEntries.Number(actor.Health)),
            Scalar("Magicka", Tes3ViewEntries.Number(actor.Magicka)),
            Scalar("Fatigue", Tes3ViewEntries.Number(actor.Fatigue))
        };
        if (isNpc)
        {
            stats.Add(Scalar("Disposition", Tes3ViewEntries.Number(actor.Disposition)));
            stats.Add(Scalar("Reputation", Tes3ViewEntries.Number(actor.Reputation)));
            stats.Add(Scalar("Gold", Tes3ViewEntries.Number(actor.Gold)));
        }
        else
        {
            stats.Add(Scalar("Soul", Tes3ViewEntries.Number(actor.Soul)));
            stats.Add(Scalar("Barter Gold", Tes3ViewEntries.Number(actor.Gold)));
        }

        return stats;
    }

    private static List<RecordDetailEntry> Ai(Tes3ActorData actor)
    {
        return
        [
            Scalar("Hello", Tes3ViewEntries.Number(actor.Hello)),
            Scalar("Fight", Tes3ViewEntries.Number(actor.Fight)),
            Scalar("Flee", Tes3ViewEntries.Number(actor.Flee)),
            Scalar("Alarm", Tes3ViewEntries.Number(actor.Alarm)),
            Scalar("Services", actor.ServiceFlags is { } services
                ? Tes3RecordLabels.Flags(services, Tes3RecordLabels.ServiceFlags)
                : null)
        ];
    }

    /// <summary>The stored values beside their names, when the record stores exactly one value per name.</summary>
    private static List<RecordDetailListItem> Named(string[] names, IReadOnlyList<int> values)
    {
        if (values.Count != names.Length)
        {
            return [];
        }

        var items = new List<RecordDetailListItem>(names.Length);
        for (var i = 0; i < names.Length; i++)
        {
            items.Add(new RecordDetailListItem
            {
                Label = names[i],
                Value = values[i].ToString(CultureInfo.InvariantCulture)
            });
        }

        return items;
    }

    private static List<RecordDetailListItem> Attacks(Tes3ActorData actor)
    {
        var items = new List<RecordDetailListItem>(actor.Attacks.Count);
        for (var i = 0; i < actor.Attacks.Count; i++)
        {
            items.Add(new RecordDetailListItem
            {
                Label = string.Create(CultureInfo.InvariantCulture, $"Attack {i + 1}"),
                Value = Tes3ViewEntries.Range(actor.Attacks[i].Minimum, actor.Attacks[i].Maximum) ?? ""
            });
        }

        return items;
    }

    private static List<RecordDetailListItem> Inventory(Tes3ActorData actor, Tes3IdIndex ids)
    {
        return actor.Inventory
            .Select(item => Tes3ViewEntries.ListTarget(item.Item, Tes3ReferenceFields.Items, ids,
                item.Count.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    private static List<RecordDetailListItem> Spells(Tes3ActorData actor, Tes3IdIndex ids)
    {
        return actor.Spells
            .Select(spell => Tes3ViewEntries.ListTarget(spell, Tes3ReferenceFields.Spells, ids, ""))
            .ToList();
    }

    private static List<RecordDetailListItem> Travel(Tes3ActorData actor, Tes3IdIndex ids)
    {
        var items = new List<RecordDetailListItem>(actor.Travel.Count);
        foreach (var destination in actor.Travel)
        {
            var position = string.Create(CultureInfo.InvariantCulture,
                $"{destination.X:F0}, {destination.Y:F0}, {destination.Z:F0}");
            items.Add(string.IsNullOrEmpty(destination.Cell)
                ? new RecordDetailListItem { Label = "Exterior", Value = position }
                : Tes3ViewEntries.ListTarget(destination.Cell, Tes3ReferenceFields.Cells, ids, position));
        }

        return items;
    }
}
