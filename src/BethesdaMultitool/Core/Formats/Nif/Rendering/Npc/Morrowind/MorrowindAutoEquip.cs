using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The worn set of an NPC built from its record: the program's auto-equip (0x4d9a20, read: A rule 1, A R3.15 to
///     R3.19), one CLOT per type by value, one ARMO per type by rating and the Unarmored floor, the evictions between
///     kinds, then the skirt and the robe last. Read for the Steam executable only; the Xbox executable is not read.
///     <para>
///         Ours where the reads stop: the gate that runs it for every NPC (A R3.15, A open 3); the NPCO stored order
///         as the walk order (A open 1); leveled lists not rolled (owner decision O1); the skills of an
///         autocalculated NPC (A open 2, owner decision O5).
///     </para>
/// </summary>
internal static class MorrowindAutoEquip
{
    private const string ArmorType = "ARMO";
    private const string ClothingType = "CLOT";
    private const string WeaponType = "WEAP";
    private const string LightType = "LIGH";
    private const string LeveledItemType = "LEVI";
    private const int ClothingDataLength = 12;
    private const int ArmorDataLength = 24;
    private const uint ArmorTypeCount = 11;
    private const int SkillCount = 27;
    private const int PartsConsidered = 7;
    private const int ShoesClothingType = 1;
    private const int RobeClothingType = 4;
    private const int RightGloveClothingType = 5;
    private const int LeftGloveClothingType = 6;
    private const int SkirtClothingType = 7;
    private const int BootsArmorType = 5;
    private const int LeftGauntletArmorType = 6;
    private const int RightGauntletArmorType = 7;
    private const int LeftBracerArmorType = 9;
    private const int RightBracerArmorType = 10;
    private const int HeadPart = 0;
    private const int RightFootPart = 15;
    private const int LeftFootPart = 16;

    /// <summary>The record types an inventory id is looked up in (the staged set, wbDefinitionsTES3.pas:793).</summary>
    private static readonly string[] InventoryTypes = [ArmorType, ClothingType, WeaponType, LightType, LeveledItemType];

    /// <summary>
    ///     The worn set of design 4.1, in equipment order (A R3.7, R3.8: equip order, then the skirt, then the robe);
    ///     notes are appended in walk order, then <see cref="MorrowindActorNoteKind.AutoCalculatedSkillsAssumed" />
    ///     (once, when an ARMO was rated with assumed skills) and one
    ///     <see cref="MorrowindActorNoteKind.GameSettingDefaulted" /> per setting that took its default (ordinal
    ///     order).
    /// </summary>
    internal static IReadOnlyList<MorrowindEquippedItem> Choose(string actorId, Tes3ActorData actor, bool isBeast,
        Tes3IdIndex ids, MorrowindRaceSkinIndex index, MorrowindGameSettings settings,
        List<MorrowindActorNote> notes)
    {
        ArgumentNullException.ThrowIfNull(actorId);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(notes);

        var equipment = new List<Equipped>();
        var defaulted = new SortedSet<string>(StringComparer.Ordinal);
        var skillsAssumed = actor.Skills.Count != SkillCount;
        IReadOnlyList<int>? skills = null;
        float? floor = null;
        var ratedWithAssumedSkills = false;

        // 4.1.1 and 4.1.3: every NPC's NPCO entries in stored order (gate and order ours: A open 3, A open 1); a
        // count of 0 is skipped and a negative count is taken (ours, as staged).
        foreach (var entry in actor.Inventory)
        {
            if (entry.Count == 0 ||
                ids.Resolve(entry.Item, InventoryTypes) is not { FormId: { } itemFormId } resolved)
            {
                continue;
            }

            switch (resolved.RecordType)
            {
                case LeveledItemType:
                    // 4.1.2: the program rolls leveled lists first (read, A R3.15); a plan does not (ours, O1).
                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.LeveledListNotRolled, entry.Item));
                    continue;
                case WeaponType:
                    // Read, B R9-4, R9-6: a weapon is never attached at rest.
                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.WeaponNotDrawnAtRest, entry.Item));
                    continue;
                case LightType:
                    // Inferred: the walk sends every type but CLOT and ARMO to the next item (A R3.16, R3.17;
                    // 0x4d9ae9..0x4d9af9), so it equips no light (owner decision O4).
                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.LightNotEquippedByRecordWalk,
                        entry.Item));
                    continue;
            }

            var data = index.Record(itemFormId)?.Tes3;
            if (resolved.RecordType == ClothingType)
            {
                ConsiderClothing(entry.Item, itemFormId, data?.Clothing, isBeast, equipment, notes);
                continue;
            }

            if (data?.Armor is not { DataLength: ArmorDataLength, Type: < ArmorTypeCount } armor)
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemDataMissing, entry.Item));
                continue;
            }

            // 4.1.4: a beast race skips an ARMO with INDX 0, 15 or 16 among its first seven parts (read, A R6.2).
            if (isBeast && IsRefusedForBeast(true, armor.Parts))
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.BeastCannotWear, entry.Item));
                continue;
            }

            // 4.1.6: the settings and the floor are read once, when the first ARMO is rated.
            skills ??= skillsAssumed ? AssumedSkills(settings, defaulted) : actor.Skills;
            floor ??= MorrowindArmorRating.UnarmoredFloor(skills[MorrowindArmorRating.UnarmoredSkill], settings,
                defaulted);
            ratedWithAssumedSkills |= skillsAssumed;

            var type = (int)armor.Type.GetValueOrDefault();
            var candidate = (float)MorrowindArmorRating.Rating(armor, skills, settings, defaulted);
            var held = equipment.Find(item => item.Item.Kind == MorrowindEquipmentKind.Armor && item.Item.Type == type);
            var heldRating = held?.Armor is { } heldArmor
                ? MorrowindArmorRating.Rating(heldArmor, skills, settings, defaulted)
                : 0.0;

            // Read, A R3.17: both comparisons strict. An exact tie keeps the earlier item unless the candidate's
            // float rounding lifts it above the held rating (computed unrounded): the rounding is INFERRED (design
            // 4.1.6); no retail NPC meets that case (measured by the review, review/behavior/scratch/rv_check.py).
            if (candidate > heldRating && candidate > floor.GetValueOrDefault())
            {
                Equip(new Equipped(new MorrowindEquippedItem(entry.Item, itemFormId, MorrowindEquipmentKind.Armor,
                    type), armor), equipment, notes);
            }
            else
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.NotChosenByAutoEquip, entry.Item));
            }
        }

        if (ratedWithAssumedSkills)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.AutoCalculatedSkillsAssumed, actorId));
        }

        foreach (var name in defaulted)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.GameSettingDefaulted, name));
        }

        return [.. equipment.Select(item => item.Item)];
    }

    /// <summary>
    ///     A beast race's refusal (read, A R6.2, R6.3) over the first seven parts: a CLOT with an INDX of 15 or 16
    ///     (the feet), an ARMO with an INDX of 0 (the head), 15 or 16.
    /// </summary>
    internal static bool IsRefusedForBeast(bool isArmor, IReadOnlyList<Tes3ArmorPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        foreach (var part in parts.Take(PartsConsidered))
        {
            if (part.BodyPart is RightFootPart or LeftFootPart || (isArmor && part.BodyPart == HeadPart))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     4.1.5: a CLOT is equipped when no CLOT of its type is, or when its CTDT value is strictly greater than the
    ///     equipped one's (read, A R3.16); a tie keeps the earlier item. The program compares 32-bit registers a
    ///     16-bit load fills (0x4adfb0, 0x4d9b72): no effect on retail, where every value is at most 32,000.
    /// </summary>
    private static void ConsiderClothing(string itemId, uint formId, Tes3ClothingData? clothing, bool isBeast,
        List<Equipped> equipment, List<MorrowindActorNote> notes)
    {
        if (clothing is not { DataLength: ClothingDataLength, Type: { } type, Value: { } value })
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemDataMissing, itemId));
            return;
        }

        // 4.1.4: a beast race skips a CLOT with INDX 15 or 16 among its first seven parts (read, A R6.3).
        if (isBeast && IsRefusedForBeast(false, clothing.Parts))
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.BeastCannotWear, itemId));
            return;
        }

        var held = equipment.Find(item => item.Item.Kind == MorrowindEquipmentKind.Clothing && item.Item.Type == type);
        if (held is null || value > held.ClothingValue)
        {
            Equip(new Equipped(new MorrowindEquippedItem(itemId, formId, MorrowindEquipmentKind.Clothing, type), null,
                value), equipment, notes);
        }
        else
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.NotChosenByAutoEquip, itemId));
        }
    }

    /// <summary>
    ///     4.1.7 and 4.1.8: removes what the new item evicts (read, A R3.18), appends it, then orders the list as the
    ///     program keeps it: the others in equip order, the skirt (CLOT 7), the robe (CLOT 4) at the end (A R3.7,
    ///     R3.8). The shield's arm of Equip (0x495eff) is not tabulated: it removes nothing here.
    /// </summary>
    private static void Equip(Equipped item, List<Equipped> equipment, List<MorrowindActorNote> notes)
    {
        var type = item.Item.Type;
        if (item.Item.Kind == MorrowindEquipmentKind.Clothing)
        {
            Evict(MorrowindEquipmentKind.Clothing, type, item, equipment, notes);
            switch (type)
            {
                case ShoesClothingType:
                    Evict(MorrowindEquipmentKind.Armor, BootsArmorType, item, equipment, notes);
                    break;
                case RightGloveClothingType:
                    Evict(MorrowindEquipmentKind.Armor, RightGauntletArmorType, item, equipment, notes);
                    Evict(MorrowindEquipmentKind.Armor, RightBracerArmorType, item, equipment, notes);
                    break;
                case LeftGloveClothingType:
                    Evict(MorrowindEquipmentKind.Armor, LeftGauntletArmorType, item, equipment, notes);
                    Evict(MorrowindEquipmentKind.Armor, LeftBracerArmorType, item, equipment, notes);
                    break;
            }
        }
        else
        {
            Evict(MorrowindEquipmentKind.Armor, type, item, equipment, notes);
            switch (type)
            {
                case BootsArmorType:
                    Evict(MorrowindEquipmentKind.Clothing, ShoesClothingType, item, equipment, notes);
                    break;
                case LeftGauntletArmorType or LeftBracerArmorType:
                    Evict(MorrowindEquipmentKind.Clothing, LeftGloveClothingType, item, equipment, notes);
                    Evict(MorrowindEquipmentKind.Armor, LeftGauntletArmorType, item, equipment, notes);
                    Evict(MorrowindEquipmentKind.Armor, LeftBracerArmorType, item, equipment, notes);
                    break;
                case RightGauntletArmorType or RightBracerArmorType:
                    Evict(MorrowindEquipmentKind.Clothing, RightGloveClothingType, item, equipment, notes);
                    Evict(MorrowindEquipmentKind.Armor, RightGauntletArmorType, item, equipment, notes);
                    Evict(MorrowindEquipmentKind.Armor, RightBracerArmorType, item, equipment, notes);
                    break;
            }
        }

        equipment.Add(item);
        List<Equipped> ordered =
        [
            .. equipment.Where(held => !IsClothing(held, SkirtClothingType) && !IsClothing(held, RobeClothingType)),
            .. equipment.Where(held => IsClothing(held, SkirtClothingType)),
            .. equipment.Where(held => IsClothing(held, RobeClothingType))
        ];
        equipment.Clear();
        equipment.AddRange(ordered);
    }

    private static void Evict(MorrowindEquipmentKind kind, int type, Equipped by, List<Equipped> equipment,
        List<MorrowindActorNote> notes)
    {
        for (var i = 0; i < equipment.Count; i++)
        {
            var held = equipment[i];
            if (held.Item.Kind != kind || held.Item.Type != type)
            {
                continue;
            }

            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.EvictedByLaterItem,
                held.Item.ItemId + " by " + by.Item.ItemId));
            equipment.RemoveAt(i);
            i--;
        }
    }

    private static bool IsClothing(Equipped item, int type)
    {
        return item.Item.Kind == MorrowindEquipmentKind.Clothing && item.Item.Type == type;
    }

    /// <summary>
    ///     The skills of an autocalculated NPC (12-byte NPDT) or of one with no readable NPDT: where the program
    ///     takes them is not read (A open 2). Ours (owner decision O5, default): Light, Medium and Heavy Armor =
    ///     iBaseArmorSkill and Unarmored = 0, so an armor rates at its AR and the floor is 0.
    /// </summary>
    private static int[] AssumedSkills(MorrowindGameSettings settings, SortedSet<string> defaulted)
    {
        var baseSkill = settings.Int(MorrowindGameSettings.BaseArmorSkill, out var wasDefaulted);
        if (wasDefaulted)
        {
            defaulted.Add(MorrowindGameSettings.BaseArmorSkill);
        }

        var skills = new int[SkillCount];
        skills[MorrowindArmorRating.LightArmorSkill] = baseSkill;
        skills[MorrowindArmorRating.MediumArmorSkill] = baseSkill;
        skills[MorrowindArmorRating.HeavyArmorSkill] = baseSkill;
        return skills;
    }

    /// <summary>An equipped item with what its comparison needs: the ARMO data, or the CLOT's CTDT value.</summary>
    private sealed record Equipped(MorrowindEquippedItem Item, Tes3ArmorData? Armor, int ClothingValue = 0);
}
