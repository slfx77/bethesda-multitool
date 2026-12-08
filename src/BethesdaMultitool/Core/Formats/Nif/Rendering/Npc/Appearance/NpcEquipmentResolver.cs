using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Resolves the armor/clothing an NPC wears, from ESM inventory or runtime BipedAnim slots captured in a DMP.</summary>
internal sealed class NpcEquipmentResolver
{
    private readonly IReadOnlyDictionary<uint, ArmaAddonScanEntry> _armorAddons;
    private readonly IReadOnlyDictionary<uint, ArmoScanEntry> _armors;
    private readonly IReadOnlyDictionary<uint, List<uint>> _formLists;
    private readonly BethesdaGame _game;
    private readonly IReadOnlyDictionary<uint, List<uint>> _leveledItems;
    private readonly IReadOnlyDictionary<uint, TextureSetRecord> _textureSets;

    internal NpcEquipmentResolver(
        IReadOnlyDictionary<uint, ArmoScanEntry> armors,
        IReadOnlyDictionary<uint, ArmaAddonScanEntry> armorAddons,
        IReadOnlyDictionary<uint, List<uint>> formLists,
        IReadOnlyDictionary<uint, List<uint>> leveledItems,
        BethesdaGame game = BethesdaGame.Unknown,
        IReadOnlyDictionary<uint, TextureSetRecord>? textureSets = null)
    {
        _armors = armors;
        _armorAddons = armorAddons;
        _formLists = formLists;
        _leveledItems = leveledItems;
        _game = game;
        _textureSets = textureSets ?? new Dictionary<uint, TextureSetRecord>();
    }

    /// <summary>Selects renderable armor while optionally forbidding recursive expansion of generated inventory references.</summary>
    internal List<EquippedItem>? Resolve(
        List<InventoryItem>? inventoryItems,
        bool isFemale,
        ResolutionMode mode = ResolutionMode.StaticDefault,
        bool concreteInventoryOnly = false)
    {
        if (inventoryItems is not { Count: > 0 })
        {
            return null;
        }

        var useOblivionDefaultWornSelection =
            _game == BethesdaGame.Oblivion && mode == ResolutionMode.StaticDefault;
        var useFalloutDefaultWornSelection =
            (_game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) && mode == ResolutionMode.StaticDefault;
        // The Fallout engine chooses among every armor the actor holds, drawn or not, so there the
        // model check follows the choice instead of narrowing it.
        var armorChoices = ResolveArmorChoices(
            inventoryItems,
            isFemale,
            concreteInventoryOnly,
            requireVisual: !useFalloutDefaultWornSelection);
        if (useOblivionDefaultWornSelection)
        {
            armorChoices = SelectBestOblivionArmorChoices(armorChoices);
        }
        else if (useFalloutDefaultWornSelection)
        {
            armorChoices = SelectFalloutDefaultWornChoices(armorChoices)
                .Where(choice => HasRenderableVisual(choice.Armor, isFemale))
                .ToList();
        }

        var slotToArmor = new Dictionary<uint, ResolvedArmorChoice>();
        foreach (var choice in armorChoices)
        {
            for (var bit = 0; bit < 20; bit++)
            {
                var slot = 1u << bit;
                if ((choice.Armor.BipedFlags & slot) != 0)
                {
                    slotToArmor.TryAdd(slot, choice);
                }
            }
        }

        if (slotToArmor.Count == 0)
        {
            return null;
        }

        var seenMeshes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var equippedItems = new List<EquippedItem>();
        var emittedArmorFormIds = new HashSet<uint>();
        IEnumerable<ResolvedArmorChoice> choicesToEmit =
            useOblivionDefaultWornSelection || useFalloutDefaultWornSelection ||
            mode == ResolutionMode.AuthoritativeWorn
                ? armorChoices
                : slotToArmor.Values;

        foreach (var armorChoice in choicesToEmit)
        {
            if (!emittedArmorFormIds.Add(armorChoice.FormId))
            {
                continue;
            }

            AddArmorVisuals(
                armorChoice,
                isFemale,
                slotToArmor,
                seenMeshes,
                equippedItems);
        }

        return equippedItems.Count > 0 ? equippedItems : null;
    }

    /// <summary>
    ///     Resolves positive-count armor entries without expanding lists when the caller already generated concrete
    ///     items; with <paramref name="requireVisual" /> only armor with a model for this sex is kept.
    /// </summary>
    private List<ResolvedArmorChoice> ResolveArmorChoices(
        List<InventoryItem> inventoryItems,
        bool isFemale,
        bool concreteInventoryOnly,
        bool requireVisual)
    {
        var choices = new List<ResolvedArmorChoice>();

        for (var inventoryIndex = 0; inventoryIndex < inventoryItems.Count; inventoryIndex++)
        {
            var inventoryItem = inventoryItems[inventoryIndex];
            if (inventoryItem.Count <= 0)
            {
                continue;
            }

            var resolvedArmorId = inventoryItem.ItemFormId;
            var armor = concreteInventoryOnly
                ? _armors.GetValueOrDefault(inventoryItem.ItemFormId)
                : ResolveArmor(inventoryItem.ItemFormId, out resolvedArmorId);
            if (armor == null || armor.BipedFlags == 0 || (requireVisual && !HasRenderableVisual(armor, isFemale)))
            {
                continue;
            }

            choices.Add(new ResolvedArmorChoice(
                inventoryItem.ItemFormId,
                armor,
                inventoryIndex,
                resolvedArmorId));
        }

        return choices;
    }

    private static List<ResolvedArmorChoice> SelectBestOblivionArmorChoices(
        List<ResolvedArmorChoice> candidates)
    {
        uint claimedBipedFlags = 0;
        var selected = new List<ResolvedArmorChoice>();
        // The classic engine initializes worn items in ascending biped-slot order.
        // This is significant for an upper-body garment that also owns the lower
        // slot: it must claim both before a separately authored pair of pants is
        // considered. Selecting candidates globally reverses that outcome for
        // Reynald Jemane because his pants precede his two-slot outfit in CNTO.
        for (var bit = 0; bit < 20; bit++)
        {
            var slot = 1u << bit;
            if ((claimedBipedFlags & slot) != 0)
            {
                continue;
            }

            ResolvedArmorChoice? best = null;
            foreach (var candidate in candidates)
            {
                if ((candidate.Armor.BipedFlags & slot) == 0 ||
                    (candidate.Armor.BipedFlags & claimedBipedFlags) != 0)
                {
                    continue;
                }

                if (!best.HasValue || CompareOblivionCandidates(candidate, best.Value) < 0)
                {
                    best = candidate;
                }
            }

            if (!best.HasValue)
            {
                continue;
            }

            selected.Add(best.Value);
            claimedBipedFlags |= best.Value.Armor.BipedFlags;
        }

        selected.Sort(static (left, right) => left.InventoryIndex.CompareTo(right.InventoryIndex));
        return selected;
    }

    /// <summary>
    ///     Fallout 3 / New Vegas default worn armor, as TESNPC::InitDefaultWorn sets it. Slots 0 to 19 are visited in
    ///     order; for each, InventoryChanges::GetBestArmor returns the highest-scoring item that fills the slot,
    ///     looking at the base container's armor in CNTO order first and then at the items leveled lists added.
    ///     Only a higher score replaces the pick, so the earlier item keeps a tie. The upper-body pick (slot 2) is
    ///     remembered: a later slot it fills is left to it, and a pick from any other slot that fills the upper body
    ///     is not worn. An item already worn is not equipped again, and equipping takes off worn items sharing a slot.
    /// </summary>
    private static List<ResolvedArmorChoice> SelectFalloutDefaultWornChoices(
        List<ResolvedArmorChoice> candidates)
    {
        const int upperBodyBit = 2;
        var ordered = new List<ResolvedArmorChoice>();
        var orderedArmorIds = new HashSet<uint>();
        // A leveled list's armor joins the inventory changes; one the base container also lists directly is
        // scored there instead (TESContainer::HasObject), so each armor is looked at once.
        foreach (var candidate in candidates.Where(static choice => choice.FormId == choice.SourceFormId)
                     .Concat(candidates.Where(static choice => choice.FormId != choice.SourceFormId)))
        {
            if (orderedArmorIds.Add(candidate.SourceFormId))
            {
                ordered.Add(candidate);
            }
        }

        var worn = new List<ResolvedArmorChoice>();
        uint upperBodyPickFlags = 0;
        for (var bit = 0; bit < 20; bit++)
        {
            var slot = 1u << bit;
            ResolvedArmorChoice? best = null;
            var bestScore = float.MinValue;
            foreach (var candidate in ordered)
            {
                if ((candidate.Armor.BipedFlags & slot) == 0)
                {
                    continue;
                }

                var score = FalloutBestArmorScore(candidate.Armor);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            if (best is not { } pick ||
                (upperBodyPickFlags & slot) != 0 ||
                worn.Exists(item => item.SourceFormId == pick.SourceFormId))
            {
                continue;
            }

            if (bit == upperBodyBit)
            {
                upperBodyPickFlags = pick.Armor.BipedFlags;
            }
            else if ((pick.Armor.BipedFlags & (1u << upperBodyBit)) != 0)
            {
                continue;
            }

            worn.RemoveAll(item => (item.Armor.BipedFlags & pick.Armor.BipedFlags) != 0);
            worn.Add(pick);
        }

        worn.Sort(static (left, right) => left.InventoryIndex.CompareTo(right.InventoryIndex));
        return worn;
    }

    /// <summary>
    ///     GetBestArmor's score for an unchanged item: the stored rating times 0.01 (a float widened to double, then
    ///     truncated, so 3200 counts as 31), which CombatFormulas::CalcArmorRating scales by 1 - (0.5 - health) only
    ///     when the form's health is at most 0.5 (a health of 0 halves it), plus the damage threshold.
    /// </summary>
    internal static float FalloutBestArmorScore(ArmoScanEntry armor)
    {
        var rating = (ushort)(long)(armor.BaseArmorRating * (double)0.01f);
        double health = (uint)armor.Health;
        var factor = health <= 0.5 ? 1.0f - (float)(0.5 - health) : 1.0f;
        return (float)(armor.DamageThreshold + (double)(rating * factor));
    }

    private static int CompareOblivionCandidates(
        ResolvedArmorChoice left,
        ResolvedArmorChoice right)
    {
        var comparison = left.Armor.IsClothing.CompareTo(right.Armor.IsClothing);
        if (comparison != 0)
        {
            return comparison;
        }

        if (left.Armor.IsClothing)
        {
            comparison = right.Armor.BaseValue.CompareTo(left.Armor.BaseValue);
            if (comparison != 0)
            {
                return comparison;
            }
        }
        else
        {
            comparison = right.Armor.BaseArmorRating.CompareTo(left.Armor.BaseArmorRating);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        return left.InventoryIndex.CompareTo(right.InventoryIndex);
    }

    private ArmoScanEntry? ResolveArmor(uint formId, out uint resolvedFormId, int depth = 0)
    {
        resolvedFormId = formId;
        if (_armors.TryGetValue(formId, out var armor))
        {
            return armor;
        }

        if (depth > 5 || !_leveledItems.TryGetValue(formId, out var entries))
        {
            return null;
        }

        foreach (var entryFormId in entries)
        {
            var resolved = ResolveArmor(entryFormId, out var resolvedId, depth + 1);
            if (resolved != null)
            {
                resolvedFormId = resolvedId;
                return resolved;
            }
        }

        return null;
    }

    private void AddArmorVisuals(
        ResolvedArmorChoice armorChoice,
        bool isFemale,
        Dictionary<uint, ResolvedArmorChoice> slotToArmor,
        HashSet<string> seenMeshes,
        List<EquippedItem> equippedItems)
    {
        var armor = armorChoice.Armor;
        AddEquippedItem(
            SelectMeshPath(armor, isFemale),
            armor.BipedFlags,
            armor.IsPowerArmor,
            new EquipmentAssetOwner(armorChoice.SourceFormId, null,
                isFemale && armor.FemaleBipedModelPath is not null ? "FemaleBipedModelPath" : "MaleBipedModelPath", armorChoice.FormId),
            seenMeshes,
            equippedItems,
            SelectArmorAlternateTextures(armor, isFemale));

        if (!armor.BipedModelListFormId.HasValue ||
            !_formLists.TryGetValue(armor.BipedModelListFormId.Value, out var addonFormIds))
        {
            return;
        }

        foreach (var addonFormId in addonFormIds)
        {
            if (!_armorAddons.TryGetValue(addonFormId, out var addon))
            {
                continue;
            }

            // BipedModelList addons are fill-in visuals (e.g. an outfit's bare hands).
            // A dedicated armor equipped on the same biped slot supersedes them — the
            // vault suit's lefthand.nif must not render under the Pip-Boy glove.
            if (IsAddonSlotOwnedByOtherArmor(addon.BipedFlags, armorChoice.FormId, slotToArmor))
            {
                continue;
            }

            AddEquippedItem(
                SelectAddonMeshPath(addon, isFemale),
                addon.BipedFlags,
                armor.IsPowerArmor,
                new EquipmentAssetOwner(armorChoice.SourceFormId, addonFormId,
                    isFemale && addon.FemaleModelPath is not null ? "FemaleModelPath" : "MaleModelPath", armorChoice.FormId, armor.BipedModelListFormId),
                seenMeshes,
                equippedItems,
                SelectAddonAlternateTextures(addon, isFemale));
        }
    }

    private static bool IsAddonSlotOwnedByOtherArmor(
        uint addonBipedFlags,
        uint armorFormId,
        Dictionary<uint, ResolvedArmorChoice> slotToArmor)
    {
        for (var bit = 0; bit < 20; bit++)
        {
            var slot = 1u << bit;
            if ((addonBipedFlags & slot) != 0 &&
                slotToArmor.TryGetValue(slot, out var owner) &&
                owner.FormId != armorFormId)
            {
                return true;
            }
        }

        return false;
    }

    private void AddEquippedItem(
        string? meshPath,
        uint bipedFlags,
        bool isPowerArmor,
        EquipmentAssetOwner owner,
        HashSet<string> seenMeshes,
        List<EquippedItem> equippedItems,
        (IReadOnlyList<AlternateTextureEntry> Entries, string? Field) alternateTextures)
    {
        if (meshPath == null)
        {
            return;
        }

        var normalizedPath = NpcAppearancePathDeriver.AsMeshPath(meshPath);
        if (normalizedPath == null)
        {
            return;
        }

        if (!seenMeshes.Add(meshPath))
        {
            var existing = equippedItems.FirstOrDefault(item =>
                string.Equals(item.MeshPath, normalizedPath, StringComparison.OrdinalIgnoreCase));
            if (existing is not null && !existing.AssetOwners.Contains(owner)) existing.AssetOwners.Add(owner);
            return;
        }

        var item = new EquippedItem
        {
            BipedFlags = bipedFlags,
            IsPowerArmor = isPowerArmor,
            AttachmentMode = ResolveAttachmentMode(bipedFlags, _game),
            MeshPath = normalizedPath,
            FalloutAlternateTextures = alternateTextures.Entries
                .Select(entry => new KeyValuePair<AlternateTextureEntry, TextureSetRecord?>(entry,
                    entry.TextureSetFormId != 0 && _textureSets.TryGetValue(entry.TextureSetFormId, out var set)
                        ? set : null))
                .ToArray(),
            FalloutAlternateTextureField = alternateTextures.Entries.Count > 0 ? alternateTextures.Field : null
        };
        item.AssetOwners.Add(owner);
        equippedItems.Add(item);
    }

    private static EquipmentAttachmentMode ResolveAttachmentMode(uint bipedFlags, BethesdaGame game)
    {
        // Oblivion BMDT bit 13 is the shield slot. Shields are rigid world models;
        // The original engine resolves the model root's Prn, not the FO3 wrist fallback.
        if (game == BethesdaGame.Oblivion && (bipedFlags & 0x2000) != 0)
        {
            return EquipmentAttachmentMode.AuthoredParentRigid;
        }

        // Only classify as wrist-rigid when the item covers exclusively hand/wrist
        // slots. Items that also cover body slots (chest, legs, etc.) get None.
        const uint handSlotsMask = 0x08 | 0x10 | 0x40; // left hand, right hand, Pip-Boy
        var nonHandSlots = bipedFlags & ~handSlotsMask;
        if (nonHandSlots != 0)
        {
            return EquipmentAttachmentMode.None;
        }

        if ((bipedFlags & 0x40) != 0)
        {
            return EquipmentAttachmentMode.LeftWristRigid;
        }

        var hasLeftHand = (bipedFlags & 0x08) != 0;
        var hasRightHand = (bipedFlags & 0x10) != 0;

        if (hasLeftHand && !hasRightHand)
        {
            return EquipmentAttachmentMode.LeftWristRigid;
        }

        if (hasRightHand && !hasLeftHand)
        {
            return EquipmentAttachmentMode.RightWristRigid;
        }

        return EquipmentAttachmentMode.None;
    }

    private bool HasRenderableVisual(ArmoScanEntry armor, bool isFemale)
    {
        if (SelectMeshPath(armor, isFemale) != null)
        {
            return true;
        }

        if (!armor.BipedModelListFormId.HasValue ||
            !_formLists.TryGetValue(armor.BipedModelListFormId.Value, out var addonFormIds))
        {
            return false;
        }

        foreach (var addonFormId in addonFormIds)
        {
            if (_armorAddons.TryGetValue(addonFormId, out var addon) &&
                SelectAddonMeshPath(addon, isFemale) != null)
            {
                return true;
            }
        }

        return false;
    }

    private static string? SelectMeshPath(ArmoScanEntry armor, bool isFemale)
    {
        if (!isFemale)
        {
            return armor.MaleBipedModelPath;
        }

        return armor.FemaleBipedModelPath ?? armor.MaleBipedModelPath;
    }

    private static string? SelectAddonMeshPath(ArmaAddonScanEntry addon, bool isFemale)
    {
        if (!isFemale)
        {
            return addon.MaleModelPath;
        }

        return addon.FemaleModelPath ?? addon.MaleModelPath;
    }

    /// <summary>
    ///     Fallout 3 / New Vegas: the list of the model <see cref="SelectMeshPath" /> picks (the female model's MO3S,
    ///     else the male model's MODS); world-model lists are never read. Empty for every other game.
    /// </summary>
    private (IReadOnlyList<AlternateTextureEntry> Entries, string? Field) SelectArmorAlternateTextures(
        ArmoScanEntry armor, bool isFemale)
    {
        if (_game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return ([], null);
        }

        return isFemale && armor.FemaleBipedModelPath is not null
            ? (armor.FemaleBipedAlternateTextures, "MO3S")
            : (armor.MaleBipedAlternateTextures, "MODS");
    }

    /// <summary>
    ///     The list that belongs to the model <see cref="SelectAddonMeshPath" /> picks (Fallout 3 / New Vegas).
    /// </summary>
    private (IReadOnlyList<AlternateTextureEntry> Entries, string? Field) SelectAddonAlternateTextures(
        ArmaAddonScanEntry addon, bool isFemale)
    {
        if (_game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return ([], null);
        }

        return isFemale && addon.FemaleModelPath is not null
            ? (addon.FemaleAlternateTextures, "MO3S")
            : (addon.MaleAlternateTextures, "MODS");
    }

    /// <summary>
    ///     Worn-armor FormIDs read from a memory dump's runtime BipedAnim slots
    ///     for a specific actor instance. Mirrors
    ///     <see cref="NpcWeaponResolver.RuntimeWeaponSelection" />.
    /// </summary>
    internal readonly record struct RuntimeEquipmentSelection(
        bool HasRuntimeTarget,
        uint? ActorRefFormId,
        IReadOnlyList<uint>? WornArmorFormIds);

    internal enum ResolutionMode
    {
        StaticDefault,
        AuthoritativeWorn
    }

    private readonly record struct ResolvedArmorChoice(
        uint FormId,
        ArmoScanEntry Armor,
        int InventoryIndex, uint SourceFormId);
}
