using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     One fixed outcome of the leveled lists of Skyrim, Fallout 4 and Fallout 76 for one person. The game rolls a
///     guard's helmet or a raider's armor anew for every guard and raider; a picture needs one answer that stays the
///     same, so the rolls start from the person's FormID. The lists' own rules hold: the entries for the person's level,
///     the chance of nothing, one roll for each item and "use all". A chance that a global variable sets (LVLG) is not
///     read.
/// </summary>
/// <param name="index">The scanned records.</param>
/// <param name="person">The person's FormID.</param>
/// <param name="level">The level the lists are asked for.</param>
internal sealed class LeveledPicks(NpcAppearanceIndex index, uint person, ushort level)
{
    private const int DeepestList = 16;
    private const int MostItems = 1024;
    private const int MostRolls = 64;

    /// <summary>Replaces every leveled entry by the items it gives; other entries stay as they are.</summary>
    internal List<InventoryItem> Items(IEnumerable<InventoryItem> items)
    {
        var random = new ActorInventoryRandom(person);
        var picked = new List<InventoryItem>();
        foreach (var item in items)
        {
            Add(item, isRolled: false, depth: 0, random, picked);
        }
        return picked;
    }

    /// <summary>Chooses one person from a leveled list of people, through lists within it; null when none fits.</summary>
    internal uint? Person(uint list)
    {
        var random = new ActorInventoryRandom(unchecked(person * 16777619u) ^ list);
        var current = list;
        for (var depth = 0; depth <= DeepestList; depth++)
        {
            if (!index.LeveledNpcRecords.TryGetValue(current, out var record))
            {
                return current;
            }
            var entries = LeveledItemEligibility.Select(record.Entries, record.Flags, level);
            if (entries.Count == 0)
            {
                // Every entry asks for a higher level. A template is still one of them.
                entries = record.Entries;
            }
            if (entries.Count == 0)
            {
                return null;
            }
            current = entries[random.Next(entries.Count)].FormId;
        }
        return null;
    }

    private void Add(InventoryItem item, bool isRolled, int depth, ActorInventoryRandom random, List<InventoryItem> picked)
    {
        if (!index.LeveledItemRecords.TryGetValue(item.ItemFormId, out var list))
        {
            Keep(item, isRolled, picked);
            return;
        }
        if (item.Count <= 0 || depth > DeepestList)
        {
            return;
        }
        var entries = LeveledItemEligibility.Select(list.Entries, list.Flags, level, useAll: true);
        var usesAll = (list.Flags & 4) != 0;
        var rollsEach = !usesAll && list.CalculateForEachItemInCount;
        var rolls = rollsEach ? Math.Min(item.Count, MostRolls) : 1;
        var count = rollsEach ? 1 : item.Count;
        for (var roll = 0; roll < rolls && entries.Count > 0 && picked.Count < MostItems; roll++)
        {
            if (random.ChanceNone(Math.Min(list.ChanceNone, (byte)100)))
            {
                continue;
            }
            foreach (var entry in usesAll ? entries : [entries[random.Next(entries.Count)]])
            {
                var total = (int)Math.Min((long)count * entry.Count, int.MaxValue);
                Add(item with { ItemFormId = entry.FormId, Count = total }, isRolled: true, depth + 1, random, picked);
            }
        }
    }

    /// <summary>Adds one item; rolled items of one kind form one stack.</summary>
    private static void Keep(InventoryItem item, bool isRolled, List<InventoryItem> picked)
    {
        var stack = isRolled ? picked.FindIndex(other => other.ItemFormId == item.ItemFormId && other.Count > 0) : -1;
        if (stack < 0)
        {
            picked.Add(item);
            return;
        }
        picked[stack] = picked[stack] with { Count = (int)Math.Min((long)picked[stack].Count + item.Count, int.MaxValue) };
    }
}
