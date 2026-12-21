using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     R1 comparison columns from typed Fallout 3 and New Vegas records. The table reads these small scalar
///     fields without materializing the full, lazily built inspector of every record in the type.
/// </summary>
internal static class RecordComparisonFields
{
    internal static IReadOnlyList<string>? Columns(BethesdaGame game, object? record)
    {
        if (!Supports(game)) return null;
        return record switch
        {
            NpcRecord => ["Level", "Class", "Race", "Voice Type", "Factions"],
            CreatureRecord => ["Type", "Level", "Attack Damage", "Aggression", "Confidence"],
            WeaponRecord => ["Damage", "Clip Size", "Shots / Sec", "Value", "Weight", "Skill"],
            ArmorRecord => ["Equipment Type", game == BethesdaGame.FalloutNewVegas ? "Damage Threshold" : "Damage Resistance", "Value", "Weight", "Health"],
            AmmoRecord => ["Short Name", "Value", "Weight", "Clip Rounds"],
            ConsumableRecord => ["Value", "Weight", "Effects", "Addiction Chance"],
            ScriptRecord => ["Script Type", "Variable Count", "Ref Object Count", "Compiled Size"],
            GlobalRecord => ["Type Name", "Value"],
            TerminalRecord => ["Difficulty", "Menu Items", "World Placements"],
            QuestRecord => ["Priority", "Script", "Objectives", "Variables"],
            _ => null
        };
    }

    internal static Dictionary<string, string> Create(BethesdaGame game, object? record, FormIdResolver resolver,
        Func<uint, int?> placementCount)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!Supports(game)) return fields;

        void Add(string name, object? value)
        {
            if (value is not null && Convert.ToString(value, CultureInfo.InvariantCulture) is { Length: > 0 } text)
            {
                fields.Add(name, text);
            }
        }

        string? Reference(uint? formId) => formId is > 0
            ? resolver.GetBestName(formId.Value) ?? $"0x{formId.Value:X8}"
            : null;

        switch (record)
        {
            case NpcRecord npc:
                Add("Level", Level(npc.Stats));
                Add("Class", Reference(npc.Class));
                Add("Race", Reference(npc.Race));
                Add("Voice Type", Reference(npc.VoiceType));
                Add("Factions", npc.Factions.Count);
                Add("Height", npc.Height);
                Add("Weight", npc.Weight);
                Add("Base Health", npc.BaseHealth);
                break;
            case CreatureRecord creature:
                Add("Type", creature.CreatureTypeName);
                Add("Level", Level(creature.Stats));
                Add("Attack Damage", creature.AttackDamage);
                Add("Aggression", creature.AiData?.AggressionName);
                Add("Confidence", creature.AiData?.ConfidenceName);
                Add("Health", creature.Health);
                break;
            case WeaponRecord weapon:
                Add("Damage", weapon.Damage);
                Add("Clip Size", weapon.ClipSize);
                Add("Shots / Sec", weapon.ShotsPerSec);
                Add("Value", weapon.Value);
                Add("Weight", weapon.Weight);
                Add("Skill", resolver.GetActorValueName((int)weapon.Skill) ?? $"AV#{weapon.Skill}");
                Add("Health", weapon.Health);
                break;
            case ArmorRecord armor:
                Add("Equipment Type", armor.EquipmentTypeName);
                if (game == BethesdaGame.FalloutNewVegas) Add("Damage Threshold", armor.DamageThreshold);
                Add("Damage Resistance", armor.DamageResistance);
                Add("Value", armor.Value);
                Add("Weight", armor.Weight);
                Add("Health", armor.Health);
                break;
            case AmmoRecord ammo:
                Add("Short Name", ammo.ShortName);
                Add("Value", ammo.Value);
                if (game == BethesdaGame.FalloutNewVegas) Add("Weight", ammo.Weight);
                Add("Clip Rounds", ammo.ClipRounds);
                break;
            case ConsumableRecord consumable:
                Add("Value", consumable.Value);
                Add("Weight", consumable.Weight);
                Add("Effects", consumable.Effects.Count);
                Add("Addiction Chance", consumable.AddictionChance);
                break;
            case ScriptRecord script when script.HasSerializedHeader || script.ExecutableBundleFromRuntime:
                Add("Script Type", script.ScriptType);
                Add("Variable Count", script.VariableCount);
                Add("Ref Object Count", script.RefObjectCount);
                Add("Compiled Size", script.CompiledSize);
                break;
            case GlobalRecord global:
                Add("Type Name", global.TypeName);
                Add("Value", global.ValueType switch
                {
                    's' => (object)(short)global.Value,
                    'l' => (int)global.Value,
                    _ => global.Value
                });
                break;
            case TerminalRecord terminal:
                Add("Difficulty", terminal.DifficultyName);
                Add("Menu Items", terminal.MenuItems.Count);
                Add("World Placements", placementCount(terminal.FormId));
                break;
            case QuestRecord quest:
                Add("Priority", quest.Priority);
                Add("Script", Reference(quest.Script));
                Add("Objectives", quest.Objectives.Count);
                Add("Variables", quest.Variables.Count);
                break;
        }
        return fields;
    }

    private static bool Supports(BethesdaGame game) => game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;

    private static string? Level(ActorBaseSubrecord? stats)
    {
        if (stats is null) return null;
        // The Fallout 3/New Vegas PC-level-multiplier flag stores thousandths of the player's level in ACBS.
        return (stats.Flags & 0x80) != 0
            ? $"×{(stats.Level / 1000m).ToString(CultureInfo.InvariantCulture)} player"
            : stats.Level.ToString(CultureInfo.InvariantCulture);
    }
}
