// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Resolves default ammunition for the qualified unchanged base-inventory bow preview.</summary>
internal static class OriginalSkyrimAmmunitionResolver
{
    /// <summary>Selects the first positive AMMO in native container order after the existing weapon decision.</summary>
    /// <param name="index">Borrowed selected record index; no source owner is transferred.</param>
    /// <param name="inventory">Borrowed ordered base CNTO entries, including their signed counts.</param>
    /// <param name="weapon">Existing selected weapon; this method never changes its ranking.</param>
    /// <param name="generatedInventory">Whether entries came from tool generation rather than the unchanged base container.</param>
    /// <param name="issues">Caller-owned ammunition-only issues; hidden equipment and head-only views need not consume them.</param>
    /// <returns>An owned selection snapshot, or null for no selected ammunition or an explicit preparation issue.</returns>
    /// <exception cref="ArgumentNullException">The index or issue sink is null.</exception>
    /// <remarks>TESV GetBestAmmo gives TESAmmo equal desirability and replaces only on a strict improvement.
    /// Work is linear in inventory, quiver settings, selected swaps and copied preparation issues;
    /// allocation is bounded by those swaps and appended issue strings.
    /// Generated, leveled and duplicated selected stacks remain explicit gaps rather than inferred live inventory.</remarks>
    internal static OriginalSkyrimAmmunitionVisual? Resolve(NpcAppearanceIndex index,
        IReadOnlyList<InventoryItem>? inventory, WeaponVisual? weapon, bool generatedInventory, List<string> issues)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(issues);
        if (index.Game != BethesdaGame.Skyrim || weapon is not { IsVisible: true, SkyrimWeaponType: OriginalSkyrimWeaponType.Bow })
            return null;
        if (generatedInventory)
        {
            issues.Add("Original Skyrim ammunition selection for generated inventory is not prepared.");
            return null;
        }
        if (inventory is null) return null;
        if (inventory.Any(item => item.Count > 0 && index.LeveledItems.ContainsKey(item.ItemFormId)))
        {
            issues.Add("Original Skyrim ammunition selection requires unresolved leveled inventory.");
            return null;
        }
        foreach (var item in inventory)
        {
            if (item.Count <= 0 || !index.Ammunition.TryGetValue(item.ItemFormId, out var ammo)) continue;
            var before = issues.Count;
            foreach (var setting in index.QuiverSettings.Values)
            {
                issues.AddRange(setting.PreparationIssues);
                if (setting.MaximumArrows != 20)
                    issues.Add("Original Skyrim quiver visibility requires the qualified iMaxArrowsInQuiver value 20.");
            }
            issues.AddRange(ammo.PreparationIssues.Select(issue => $"Skyrim AMMO {item.ItemFormId:X8}: {issue}"));
            if (inventory.Count(other => other.ItemFormId == item.ItemFormId && other.Count > 0) != 1)
                issues.Add("Original Skyrim ammunition count for duplicated inventory stacks is not prepared.");
            var path = string.IsNullOrWhiteSpace(ammo.ModelPath) ? null : NpcAppearancePathDeriver.AsMeshPath(ammo.ModelPath);
            if (string.IsNullOrWhiteSpace(path)) issues.Add($"Skyrim AMMO {item.ItemFormId:X8} has no authored model.");
            var swaps = new List<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>>();
            foreach (var entry in ammo.AlternateTextures)
            {
                if (entry.TextureSetFormId == 0) continue;
                TextureSetRecord? texture = null;
                if (entry.TextureSetFormId != 0x28 && !index.TextureSets.TryGetValue(entry.TextureSetFormId, out texture))
                    issues.Add($"Skyrim AMMO {item.ItemFormId:X8} references unavailable TXST {entry.TextureSetFormId:X8}.");
                swaps.Add(new(entry, texture));
            }
            // A malformed selected candidate is not replaced with a later, better-looking arrow.
            return issues.Count == before
                ? new OriginalSkyrimAmmunitionVisual(item.ItemFormId, item.Count, path!, index.Owner(item.ItemFormId, "AMMO"), swaps.AsReadOnly())
                : null;
        }
        return null;
    }
}
