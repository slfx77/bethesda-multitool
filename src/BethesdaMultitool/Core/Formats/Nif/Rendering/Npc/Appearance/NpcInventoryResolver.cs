using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Resolves an NPC's inventory items, expanding leveled-list references into concrete item FormIDs.</summary>
internal sealed class NpcInventoryResolver
{
    private readonly IReadOnlyDictionary<uint, List<uint>> _leveledNpcs;
    private readonly IReadOnlyDictionary<uint, NpcScanEntry> _npcs;
    private readonly BethesdaGame _game;

    internal NpcInventoryResolver(
        IReadOnlyDictionary<uint, NpcScanEntry> npcs,
        IReadOnlyDictionary<uint, List<uint>> leveledNpcs, BethesdaGame game)
    {
        _npcs = npcs;
        _leveledNpcs = leveledNpcs;
        _game = game;
    }

    internal List<InventoryItem>? ResolveInventoryItems(NpcScanEntry npc)
    {
        if (_game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
        {
            return InheritsInventory(npc) ? ResolveFalloutTemplate(npc.TemplateFormId) : npc.InventoryItems;
        }

        if (npc.InventoryItems is { Count: > 0 })
        {
            return npc.InventoryItems;
        }

        if (npc.TemplateFormId == null || !InheritsInventory(npc))
        {
            return null;
        }

        return ResolveInventoryFromTemplate(npc.TemplateFormId.Value, 0);
    }

    // Fallout's Use Inventory flag replaces the whole container, including an empty one.
    // A static preview takes the first resolvable LVLN candidate in authored order.
    private List<InventoryItem>? ResolveFalloutTemplate(uint? templateId)
    {
        if (templateId is null or 0)
        {
            return null;
        }

        var pending = new Stack<uint>();
        var visited = new HashSet<uint>();
        pending.Push(templateId.Value);
        while (pending.TryPop(out var id))
        {
            if (!visited.Add(id))
            {
                continue;
            }

            if (_npcs.TryGetValue(id, out var npc))
            {
                if (!InheritsInventory(npc))
                {
                    return npc.InventoryItems;
                }

                if (npc.TemplateFormId is uint next && next != 0)
                {
                    pending.Push(next);
                }
            }
            else if (_leveledNpcs.TryGetValue(id, out var entries))
            {
                for (var i = entries.Count - 1; i >= 0; i--)
                {
                    pending.Push(entries[i]);
                }
            }
        }

        return null;
    }

    private static bool InheritsInventory(NpcScanEntry npc) =>
        (npc.TemplateFlags & (ushort)ActorTemplateGroup.UseInventory) != 0;

    private List<InventoryItem>? ResolveInventoryFromTemplate(uint templateId, int depth)
    {
        if (depth > 5)
        {
            return null;
        }

        if (_npcs.TryGetValue(templateId, out var templateNpc))
        {
            if (templateNpc.InventoryItems is { Count: > 0 })
            {
                return templateNpc.InventoryItems;
            }

            if (templateNpc.TemplateFormId != null && InheritsInventory(templateNpc))
            {
                return ResolveInventoryFromTemplate(
                    templateNpc.TemplateFormId.Value,
                    depth + 1);
            }

            return null;
        }

        if (!_leveledNpcs.TryGetValue(templateId, out var leveledNpcEntries))
        {
            return null;
        }

        foreach (var entryId in leveledNpcEntries)
        {
            if (_npcs.TryGetValue(entryId, out var leveledNpc))
            {
                var inventory = ResolveInventoryItems(leveledNpc);
                if (inventory != null)
                {
                    return inventory;
                }
            }
        }

        return null;
    }
}
