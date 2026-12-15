using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     The player's side of a Daggerfall save as <see cref="ClassicTesSaveFields" /> lists it: statistics, skills,
///     reputations, status effects, guilds, equipment, spells, belongings and quests.
///     <para>
///         ⚠ Only records under the Character record are the player's. A tree also holds the Spell and Item records
///         of corpses and treasure piles, and items a quest keeps aside, so every record of a type is not a list.
///     </para>
/// </summary>
internal static class DaggerfallSaveCharacterFields
{
    private const string None = "none";

    /// <summary>The stored fatigue counts 64ths of a point; the most is strength and endurance together.</summary>
    private const int FatigueUnits = 64;

    private const int StrengthIndex = 0;
    private const int EnduranceIndex = 4;

    /// <summary>A Quest record's body names its quest file here, at most eight characters and a NUL.</summary>
    private const int QuestNameOffset = 6;

    private const int QuestNameLength = 9;

    /// <summary>The Container records of the character by kind, which is the record's sprite index.</summary>
    private static readonly string[] ContainerSections =
    [
        "Inventory: weapons and armor", "Inventory: magic items", "Inventory: clothing and miscellaneous",
        "Inventory: ingredients", "Wagon", "House", "Ship", "Tavern rooms", "Items left for repair"
    ];

    /// <summary>
    ///     The 27 equipment slots by index, as FALL.EXE fills them when an item is put on (the function near 0x96080).
    ///     Slots 22 and 25 are never filled there.
    /// </summary>
    private static readonly string?[] EquipmentSlots =
    [
        "Amulet 1", "Amulet 2", "Bracelet 1", "Bracelet 2", "Ring 1", "Ring 2", "Bracer 1", "Bracer 2", "Mark 1",
        "Mark 2", "Gem 1", "Gem 2", "Head", "Right arm", "Cloak 1", "Left arm", "Cloak 2", "Upper body clothing",
        "Body armor", "Right hand", "Gloves", "Left hand", null, "Leg armor", "Lower body clothing", null, "Boots"
    ];

    public static void AddTo(List<ClassicSaveField> fields, DaggerfallSaveTree tree, DaggerfallSaveVars? vars)
    {
        if (tree.Character is not { } player ||
            tree.RecordsOfType(DaggerfallSaveRecordType.Character).FirstOrDefault() is not { } owner)
        {
            return;
        }

        var containers = owner.Children.Where(child => child.Type == DaggerfallSaveRecordType.Container)
            .OrderBy(container => container.SpriteIndex).ToArray();
        AddStatistics(fields, player);
        AddSkills(fields, player);
        AddReputations(fields, player);
        AddStatus(fields, player, owner, vars);
        AddEquipment(fields, player, containers);
        AddSpells(fields, containers);
        AddInventory(fields, player, containers);
        AddQuests(fields, owner);
    }

    private static void AddStatistics(List<ClassicSaveField> fields, DaggerfallSaveCharacter player)
    {
        var attributes = player.CurrentAttributes;
        fields.Add(new("Character", "Sex", player.IsFemale ? "Female" : "Male"));
        fields.Add(new("Character", "Reflexes", player.ReflexesName));
        fields.Add(new("Character", "Fatigue",
            Pair(player.Fatigue / FatigueUnits, attributes[StrengthIndex] + attributes[EnduranceIndex])));
        fields.Add(new("Character", "Spell points", Pair(player.SpellPoints, player.MaxSpellPoints)));
        for (var i = 0; i < attributes.Count; i++)
        {
            var (current, own) = (attributes[i], player.BaseAttributes[i]);
            fields.Add(new("Attributes", DaggerfallSaveCharacter.AttributeNames[i],
                current == own ? Number(current) : $"{Number(current)} (base {Number(own)})"));
        }
    }

    private static void AddSkills(List<ClassicSaveField> fields, DaggerfallSaveCharacter player)
    {
        var career = player.Career;
        var listed = new HashSet<int>();
        Add("Primary skills", career.PrimarySkillIds.Select(id => (int)id));
        Add("Major skills", career.MajorSkillIds.Select(id => (int)id));
        Add("Minor skills", career.MinorSkillIds.Select(id => (int)id));
        Add("Miscellaneous skills", Enumerable.Range(0, player.Skills.Count));
        return;

        void Add(string section, IEnumerable<int> ids)
        {
            foreach (var id in ids)
            {
                // A class names no skill twice; whatever it leaves out is miscellaneous.
                if (id < player.Skills.Count && listed.Add(id))
                {
                    fields.Add(new(section, player.Skills[id].Name, $"{Number(player.Skills[id].Value)}%"));
                }
            }
        }
    }

    private static void AddReputations(List<ClassicSaveField> fields, DaggerfallSaveCharacter player)
    {
        fields.Add(new("Reputation", "Commoners", Number(player.ReputationCommoners)));
        fields.Add(new("Reputation", "Merchants", Number(player.ReputationMerchants)));
        fields.Add(new("Reputation", "Scholars", Number(player.ReputationScholars)));
        fields.Add(new("Reputation", "Nobility", Number(player.ReputationNobility)));
        fields.Add(new("Reputation", "Underworld", Number(player.ReputationUnderworld)));
    }

    private static void AddStatus(List<ClassicSaveField> fields, DaggerfallSaveCharacter player,
        DaggerfallSaveTreeRecord owner, DaggerfallSaveVars? vars)
    {
        var conditions = owner.Children.Where(child => child.Type == DaggerfallSaveRecordType.Condition)
            .Select(record => DaggerfallSaveCondition.Parse(record.Data.Span)).ToArray();
        var guilds = owner.Children.Where(child => child.Type == DaggerfallSaveRecordType.Guild)
            .Select(record => DaggerfallSaveGuild.Parse(record.Data.Span))
            .Select(guild => $"{GuildName(guild, vars)} (rank {Number(guild.Rank)})");
        fields.Add(new("Status effects", "Magic effects",
            Joined(DaggerfallSpellText.ActiveEffects(player.MagicEffectFlags))));
        fields.Add(new("Status effects", "Diseases",
            Joined(conditions.Where(condition => !condition.IsPoison).Select(condition => condition.Describe()))));
        fields.Add(new("Status effects", "Poisons",
            Joined(conditions.Where(condition => condition.IsPoison).Select(condition => condition.Describe()))));
        fields.Add(new("Character", "Guilds", Joined(guilds)));
    }

    private static void AddEquipment(List<ClassicSaveField> fields, DaggerfallSaveCharacter player,
        DaggerfallSaveTreeRecord[] containers)
    {
        var owned = ItemsIn(containers).ToLookup(record => record.RecordId);
        var start = fields.Count;
        for (var slot = 0; slot < player.EquippedItemIds.Count; slot++)
        {
            var id = player.EquippedItemIds[slot];
            if (id == 0)
            {
                continue;
            }

            var text = owned[id].FirstOrDefault() is { } record
                ? DaggerfallItemText.Title(DaggerfallSaveItem.Parse(record.Data.Span))
                : string.Create(CultureInfo.InvariantCulture, $"item 0x{id:X8}, not among the character's");
            fields.Add(EquipmentSlots.ElementAtOrDefault(slot) is { } name
                ? new ClassicSaveField("Equipment", name, text)
                : new ClassicSaveField("Equipment", $"Slot {Number(slot)}", text, IsSourceName: true));
        }

        if (fields.Count == start)
        {
            fields.Add(new("Equipment", "Equipped items", None));
        }
    }

    private static void AddSpells(List<ClassicSaveField> fields, DaggerfallSaveTreeRecord[] containers)
    {
        // The player's spells hang off the spellbook item.
        var spells = ItemsIn(containers)
            .Where(record => DaggerfallItemText.IsSpellbook(DaggerfallSaveItem.Parse(record.Data.Span)))
            .SelectMany(record => record.Children)
            .Where(child => child.Type == DaggerfallSaveRecordType.Spell)
            .Select(record => DaggerfallSaveSpell.Parse(record.Data.Span)).ToArray();
        if (spells.Length == 0)
        {
            fields.Add(new("Spells", "Known spells", None));
            return;
        }

        fields.AddRange(spells.Select(spell =>
            new ClassicSaveField("Spells", spell.Name, DaggerfallSpellText.Describe(spell), IsSourceName: true)));
    }

    private static void AddInventory(List<ClassicSaveField> fields, DaggerfallSaveCharacter player,
        DaggerfallSaveTreeRecord[] containers)
    {
        var equipped = player.EquippedItemIds.Where(id => id != 0).ToHashSet();
        foreach (var container in containers)
        {
            var section = container.SpriteIndex < ContainerSections.Length
                ? ContainerSections[container.SpriteIndex]
                : $"Container {Number(container.SpriteIndex)}";
            foreach (var record in ItemsIn([container]))
            {
                var item = DaggerfallSaveItem.Parse(record.Data.Span);
                var details = DaggerfallItemText.Details(item);
                fields.Add(new(section, DaggerfallItemText.Title(item),
                    equipped.Contains(record.RecordId) ? details + ", equipped" : details, IsSourceName: true));
            }
        }
    }

    private static void AddQuests(List<ClassicSaveField> fields, DaggerfallSaveTreeRecord owner)
    {
        var quests = owner.Children.Where(child => child.Type == DaggerfallSaveRecordType.QuestHolder)
            .SelectMany(holder => holder.Children)
            .Where(child => child.Type == DaggerfallSaveRecordType.Quest &&
                            child.Data.Length >= QuestNameOffset + QuestNameLength);
        foreach (var quest in quests)
        {
            var name = quest.Data.Span.Slice(QuestNameOffset, QuestNameLength);
            var end = name.IndexOf((byte)0);
            fields.Add(new("Quests", Number(quest.Data.Span[0]),
                Encoding.ASCII.GetString(end < 0 ? name : name[..end]), IsSourceName: true));
        }
    }

    private static IEnumerable<DaggerfallSaveTreeRecord> ItemsIn(IEnumerable<DaggerfallSaveTreeRecord> containers) =>
        containers.SelectMany(container => container.Children)
            .Where(child => child.Type == DaggerfallSaveRecordType.Item);

    private static string GuildName(DaggerfallSaveGuild guild, DaggerfallSaveVars? vars) =>
        vars?.FindFaction(guild.FactionId)?.Name is { Length: > 0 } name ? name : $"faction {Number(guild.FactionId)}";

    private static string Joined(IEnumerable<string> parts)
    {
        var text = string.Join(", ", parts);
        return text.Length == 0 ? None : text;
    }

    private static string Pair(int current, int most) =>
        string.Create(CultureInfo.InvariantCulture, $"{current} / {most}");

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
