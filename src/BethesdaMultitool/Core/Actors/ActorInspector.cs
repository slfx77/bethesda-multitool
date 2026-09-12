using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;

namespace BethesdaMultitool.Core.Actors;

/// <summary>Indexes parsed actor data without requiring meshes, graphics devices, or game archives.</summary>
internal sealed class ActorInspector
{
    private const int MaximumDepth = 16;
    private const int MaximumRows = 2048;
    private readonly RecordCollection _records;
    private readonly Dictionary<uint, NpcRecord> _npcs;
    private readonly Dictionary<uint, CreatureRecord> _creatures;
    private readonly Dictionary<uint, LeveledListRecord> _lists;
    private ActorInventoryIndex? _generationIndex;

    /// <summary>Builds actor and leveled-list indexes in linear time, preserving the collection's final override.</summary>
    internal ActorInspector(RecordCollection records)
    {
        _records = records;
        _npcs = [];
        _creatures = [];
        _lists = [];
        foreach (var npc in records.Npcs) _npcs[npc.FormId] = npc;
        foreach (var creature in records.Creatures) _creatures[creature.FormId] = creature;
        foreach (var list in records.LeveledLists) _lists[list.FormId] = list;
    }

    /// <summary>Reads an actor's authored statistics and bounded inventory candidate tree.</summary>
    /// <param name="formId">The actor's resolved FormID.</param>
    /// <param name="creature">Whether the selected actor belongs to the creature family.</param>
    /// <param name="playerLevel">Optional level for leveled-list eligibility.</param>
    /// <param name="seed">Optional repeatable preview seed; requires an explicit nonzero level.</param>
    /// <param name="cancellationToken">Cancellation observed before inspection and during generation.</param>
    /// <returns>The actor detail, or null when the collection does not contain the selected actor.</returns>
    /// <exception cref="ArgumentException">A seed was supplied without a nonzero preview level.</exception>
    internal ActorInspection? Inspect(uint formId, bool creature, ushort? playerLevel = null,
        uint? seed = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (seed.HasValue && playerLevel is null or 0)
            throw new ArgumentException("Seeded inventory requires an explicit nonzero preview level.", nameof(playerLevel));
        var statistics = new List<ActorStatistic>();
        List<InventoryItem> inventory;
        var sourceActor = formId;
        string? notice = null;
        string name;
        if (!creature && _npcs.TryGetValue(formId, out var npc))
        {
            name = npc.FullName ?? npc.EditorId ?? Name(formId);
            AddBaseStats(statistics, npc.Stats);
            Add(statistics, "BaseHealth", npc.BaseHealth);
            Add(statistics, "Height", npc.Height);
            Add(statistics, "Weight", npc.Weight);
            AddReference(statistics, "Race", npc.Race);
            AddReference(statistics, "Class", npc.Class);
            AddReference(statistics, "Voice", npc.VoiceType);
            AddReference(statistics, "Template", npc.Template);
            AddReference(statistics, "CombatStyle", npc.CombatStyleFormId);
            var names = new[] { "Strength", "Perception", "Endurance", "Charisma", "Intelligence", "Agility", "Luck" };
            if (npc.SpecialStats is { } special)
                for (var index = 0; index < Math.Min(names.Length, special.Length); index++)
                    Add(statistics, names[index], special[index]);
            inventory = ResolveNpcInventory(npc, out sourceActor, out notice);
        }
        else if (creature && _creatures.TryGetValue(formId, out var actor))
        {
            name = actor.FullName ?? actor.EditorId ?? Name(formId);
            AddBaseStats(statistics, actor.Stats);
            Add(statistics, "CreatureType", actor.CreatureType);
            Add(statistics, "CombatSkill", actor.CombatSkill);
            Add(statistics, "MagicSkill", actor.MagicSkill);
            Add(statistics, "StealthSkill", actor.StealthSkill);
            Add(statistics, "AttackDamage", actor.AttackDamage);
            Add(statistics, "Scale", actor.BaseScale);
            AddReference(statistics, "Template", actor.Template);
            AddReference(statistics, "Voice", actor.VoiceType);
            inventory = actor.Inventory;
            if (inventory.Count == 0 && actor.Template.HasValue) notice = "TemplateUnresolved";
        }
        else return null;

        if (seed is { } selectedSeed)
        {
            var index = Volatile.Read(ref _generationIndex);
            if (index is null)
            {
                var created = new ActorInventoryIndex(_records, cancellationToken);
                index = Interlocked.CompareExchange(ref _generationIndex, created, null) ?? created;
            }
            var generator = new ActorInventoryGenerator(_records, _lists, index, formId, sourceActor,
                playerLevel!.Value, selectedSeed, cancellationToken);
            var generated = generator.Generate(inventory, notice);
            return new ActorInspection(formId, name, creature ? "CREA" : "NPC_", statistics,
                generated.Rows, generated.Notice) { Generation = generated.Generation };
        }

        var rows = new List<ActorInventoryEntry>();
        foreach (var item in inventory)
        {
            if (rows.Count >= MaximumRows) { notice = "Truncated"; break; }
            Expand(item.ItemFormId, item.Count, sourceActor, 0, playerLevel, null,
                sourceActor == formId ? "Authored" : "Inherited", item, [], rows, ref notice);
        }
        return new ActorInspection(formId, name, creature ? "CREA" : "NPC_", statistics, rows, notice);
    }

    /// <summary>Follows explicit NPC inventory inheritance without choosing arbitrary leveled templates.</summary>
    private List<InventoryItem> ResolveNpcInventory(NpcRecord npc, out uint source, out string? notice)
    {
        var visited = new HashSet<uint>();
        notice = null;
        while (true)
        {
            source = npc.FormId;
            if (!visited.Add(source)) { notice = "TemplateCycle"; return []; }
            if (npc.Inventory.Count > 0) return npc.Inventory;
            if (npc.Template is not { } template || (npc.Stats?.TemplateFlags & 0x100) != 0x100) return [];
            if (visited.Count >= MaximumDepth) { notice = "Truncated"; return []; }
            if (!_npcs.TryGetValue(template, out npc!)) { notice = "TemplateUnresolved"; return []; }
        }
    }

    /// <summary>Expands eligible branches with cycle, depth, row-count, and count-overflow bounds.</summary>
    private void Expand(uint itemId, long count, uint source, int depth, ushort? playerLevel,
        ushort? requiredLevel, string status, InventoryItem ownership, HashSet<uint> ancestors,
        List<ActorInventoryEntry> rows, ref string? notice)
    {
        if (rows.Count >= MaximumRows) { notice = "Truncated"; return; }
        var isList = _lists.TryGetValue(itemId, out var list);
        var cycle = isList && ancestors.Contains(itemId);
        rows.Add(new ActorInventoryEntry(itemId, Name(itemId), count, source, depth,
            cycle ? "Cycle" : status, requiredLevel, list?.ChanceNone, list?.Flags, list?.GlobalFormId,
            ownership.OwnerFormId, ownership.ItemCondition));
        if (!isList || cycle || count <= 0) return;
        if (depth >= MaximumDepth) { notice = "Truncated"; return; }
        if (playerLevel is null) { notice ??= "LevelRequired"; return; }
        if (list!.ListType != "LVLI") { notice ??= "TemplateUnresolved"; return; }
        ancestors.Add(itemId);
        var eligible = LeveledItemEligibility.Select(list.Entries, list.Flags, playerLevel.Value);
        foreach (var entry in eligible)
        {
            if (rows.Count >= MaximumRows) { notice = "Truncated"; break; }
            if (count > long.MaxValue / entry.Count) { notice = "CountOverflow"; continue; }
            Expand(entry.FormId, count * entry.Count, source, depth + 1, playerLevel, entry.Level,
                "Candidate", ownership, ancestors, rows, ref notice);
        }
        ancestors.Remove(itemId);
    }

    /// <summary>Returns a source-supplied item name or its explicit unresolved FormID.</summary>
    private string Name(uint formId) => _records.FormIdToDisplayName.GetValueOrDefault(formId)
        ?? _records.FormIdToEditorId.GetValueOrDefault(formId) ?? $"0x{formId:X8}";

    /// <summary>Appends a present scalar using invariant formatting for GUI and CLI consumers.</summary>
    private static void Add(List<ActorStatistic> statistics, string key, object? value)
    {
        if (value is not null) statistics.Add(new ActorStatistic(key, Convert.ToString(value, CultureInfo.InvariantCulture)!));
    }

    /// <summary>Appends a record reference with its name while retaining the navigable FormID.</summary>
    private void AddReference(List<ActorStatistic> statistics, string key, uint? value)
    {
        if (value is { } formId) statistics.Add(new ActorStatistic(key, Name(formId), formId));
    }

    /// <summary>Copies authored ACBS values without claiming calculated game-time statistics.</summary>
    private static void AddBaseStats(List<ActorStatistic> statistics, ActorBaseSubrecord? stats)
    {
        if (stats is null) return;
        Add(statistics, "Flags", $"0x{stats.Flags:X8}");
        Add(statistics, "Level", stats.Level);
        Add(statistics, "MinimumLevel", stats.CalcMin);
        Add(statistics, "MaximumLevel", stats.CalcMax);
        Add(statistics, "Fatigue", stats.FatigueBase);
        Add(statistics, "BarterGold", stats.BarterGold);
        Add(statistics, "Speed", stats.SpeedMultiplier);
        Add(statistics, "Karma", stats.KarmaAlignment);
        Add(statistics, "Disposition", stats.DispositionBase);
        Add(statistics, "TemplateFlags", $"0x{stats.TemplateFlags:X4}");
    }
}
