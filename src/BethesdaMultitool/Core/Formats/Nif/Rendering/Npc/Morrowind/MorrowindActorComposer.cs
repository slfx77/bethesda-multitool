using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Composes a Morrowind actor from the TES3 record data (<see cref="Tes3RecordData" />): an NPC is its skeleton,
///     its BNAM head and KNAM hair, its race's skin BODY parts and the BODY parts its worn ARMO and CLOT name per INDX
///     slot; a creature is its one NIF. Morrowind never goes through a TES4-family planner, and no TES4 actor comes
///     here. Each rule carries its label in a comment: Measured (from the files or the program's data), Inferred, or
///     Ours (BMT's rule until Morrowind.exe is read; the design's reads R1 to R11). The same labels are printed in
///     the JSON's "rules" object (<see cref="MorrowindActorPlanJsonWriter" />).
/// </summary>
internal static class MorrowindActorComposer
{
    /// <summary>The skeleton of an NPC with an empty MODL (Inferred: Morrowind.exe holds the name, read R7).</summary>
    internal const string DefaultSkeletonPath = @"meshes\base_anim.nif";

    private const string MeshesPrefix = @"meshes\";
    private const string CreatureType = "CREA";
    private const string ArmorType = "ARMO";
    private const string LeveledItemType = "LEVI";
    private const string WeaponType = "WEAP";
    private const string LightType = "LIGH";
    private const uint FemaleFlag = 0x1;
    private const uint BootsArmorType = 5;
    private const int ShoesClothingType = 1;
    private const int RobeClothingType = 4;
    private const int SkirtClothingType = 7;
    private const int TailBodyPart = 14;
    private const int RobeAndSkirtRank = 3;
    private const int ArmorRank = 2;
    private const int ClothingRank = 1;

    /// <summary>
    ///     The record types an inventory id is looked up in (a subset of the NPCO targets, wbDefinitionsTES3.pas:793).
    /// </summary>
    private static readonly string[] InventoryTypes = [ArmorType, "CLOT", WeaponType, LightType, LeveledItemType];

    /// <summary>
    ///     Resolves a NAME id (NPC_ or CREA, the last loaded definition, case-insensitive) or "0x" + hex FormID of an
    ///     NPC_ or CREA record; null when neither names an actor.
    /// </summary>
    internal static uint? ResolveActor(RecordCollection records, string actorId)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(actorId);
        if (actorId.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(actorId.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var formId))
        {
            return MorrowindRaceSkinIndex.For(records).Record(formId)?.Tes3?.Actor is not null ? formId : null;
        }

        return Tes3IdIndex.For(records).Resolve(actorId, Tes3ReferenceFields.Actors).FormId;
    }

    /// <summary>Composes the actor <paramref name="formId" /> of TES3 <paramref name="records" />.</summary>
    internal static MorrowindActorPlan Compose(RecordCollection records, uint formId)
    {
        ArgumentNullException.ThrowIfNull(records);
        var index = MorrowindRaceSkinIndex.For(records);
        var record = index.Record(formId);

        // Step 1: the NPC_ or CREA definition of the FormID, not deleted.
        if (record is null || record.Tes3 is not { Deleted: false, Actor: { } actor })
        {
            return new MorrowindActorPlan
            {
                ActorId = record?.EditorId ?? "",
                FormId = formId,
                IsCreature = false,
                Refusal = MorrowindActorRefusal.ActorNotFound,
                RefusalSubject = string.Create(CultureInfo.InvariantCulture, $"0x{formId:X8}")
            };
        }

        var plan = new MorrowindActorPlan
        {
            ActorId = record.EditorId ?? "",
            FormId = formId,
            IsCreature = record.RecordType == CreatureType,
            Name = record.FullName
        };
        var ids = Tes3IdIndex.For(records);
        return plan.IsCreature
            ? ComposeCreature(plan, actor, ids)
            : ComposeNpc(plan, actor, ids, index);
    }

    /// <summary>"meshes\" + a stored model path with '/' turned to '\'.</summary>
    internal static string MeshPath(string storedModel)
    {
        ArgumentNullException.ThrowIfNull(storedModel);
        return MeshesPrefix + storedModel.Replace('/', '\\');
    }

    /// <summary>
    ///     Step 2: a creature is its MODL (Measured: every CREA of Morrowind.esm names one, census_mw.json
    ///     creaModelTop); its weapons and armor are notes, never parts.
    /// </summary>
    private static MorrowindActorPlan ComposeCreature(MorrowindActorPlan plan, Tes3ActorData actor, Tes3IdIndex ids)
    {
        var notes = new List<MorrowindActorNote>();
        foreach (var entry in actor.Inventory)
        {
            if (entry.Count == 0)
            {
                continue;
            }

            var type = ids.Resolve(entry.Item, InventoryTypes) is { FormId: not null } resolved
                ? resolved.RecordType
                : null;
            if (type is WeaponType or ArmorType)
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.CreatureEquipmentNotDrawn, entry.Item));
            }
        }

        if (string.IsNullOrEmpty(actor.Model))
        {
            return plan with
            {
                Notes = notes,
                Refusal = MorrowindActorRefusal.PartModelNotFound,
                RefusalSubject = ""
            };
        }

        return plan with { SkeletonPath = MeshPath(actor.Model), Notes = notes };
    }

    private static MorrowindActorPlan ComposeNpc(MorrowindActorPlan plan, Tes3ActorData actor, Tes3IdIndex ids,
        MorrowindRaceSkinIndex index)
    {
        var parts = new List<MorrowindPlannedPart>();
        var notes = new List<MorrowindActorNote>();

        // Step 3: the race (Measured: every NPC's RNAM names one of the 10 races) and the skeleton. The skeleton is
        // the NPC's MODL as stored (Measured: every beast NPC names base_animKnA.nif, census_mw.json npcModelSetTop);
        // an empty MODL takes base_anim.nif (Inferred, read R7), for women too (ours: base_anim_female.nif holds no
        // Idle group, read R7). XSCL and the race height and weight are not applied (ours, read R10).
        var raceId = actor.Race ?? "";
        var race = ids.Resolve(raceId, Tes3ReferenceFields.Races).FormId is { } raceFormId
            ? index.Record(raceFormId)?.Tes3?.Race
            : null;
        if (race is null)
        {
            return Refuse(plan, parts, notes, MorrowindActorRefusal.RaceNotFound, raceId);
        }

        var isFemale = (actor.Flags.GetValueOrDefault() & FemaleFlag) != 0;
        plan = plan with
        {
            RaceId = actor.Race,
            IsFemale = isFemale,
            IsBeast = race.IsBeast,
            SkeletonPath = string.IsNullOrEmpty(actor.Model) ? DefaultSkeletonPath : MeshPath(actor.Model)
        };

        // Step 4: the worn items claim their slots (ours, read R3).
        var claims = ClaimSlots(actor, ids, index, plan.IsBeast, notes);

        // Step 5: the BODY of each claimed slot.
        var femaleFromMale = new List<MorrowindPartSlot>();
        foreach (var (slot, claim) in claims.OrderBy(pair => pair.Key))
        {
            var part = claim.Part;

            // A female takes CNAM, and the BNAM when CNAM is empty (ours, read R4; Measured: ARMO CNAM is empty on
            // 457 of 457 parts with a BNAM, census_mw.json itemPartResolution).
            var bodyId = isFemale && !string.IsNullOrEmpty(part.Female) ? part.Female : part.Male;
            if (isFemale && string.IsNullOrEmpty(part.Female) && !string.IsNullOrEmpty(part.Male))
            {
                femaleFromMale.Add(slot);
            }

            // An INDX naming no BODY covers its slot with nothing: the race skin is not drawn there (Inferred from
            // the data, read R3).
            if (string.IsNullOrEmpty(bodyId))
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.SlotCoveredWithoutPart,
                    Subject(claim.ItemId, slot)));
                continue;
            }

            if (BodyModel(ids, index, bodyId) is not { } model)
            {
                return Refuse(plan, parts, notes, MorrowindActorRefusal.ItemBodyPartNotFound, bodyId);
            }

            parts.Add(Part(slot, bodyId, model,
                claim.IsArmor ? MorrowindPartSource.Armor : MorrowindPartSource.Clothing, claim.ItemId));
        }

        if (femaleFromMale.Count > 0)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.FemalePartFromMale,
                string.Join(", ", femaleFromMale)));
        }

        // Step 6: head and hair from BNAM and KNAM unless an item holds their slot (Measured: every NPC's BNAM is a
        // part-0 and KNAM a part-1 BODY of its own race and sex, 2,675 of 2,675).
        if (!claims.ContainsKey(MorrowindPartSlot.Head))
        {
            if (actor.HeadBodyPart is not { Length: > 0 } headId || BodyModel(ids, index, headId) is not { } head)
            {
                return Refuse(plan, parts, notes, MorrowindActorRefusal.HeadNotFound, actor.HeadBodyPart ?? "");
            }

            parts.Add(Part(MorrowindPartSlot.Head, headId, head, MorrowindPartSource.Head, null));
        }

        if (!claims.ContainsKey(MorrowindPartSlot.Hair))
        {
            if (actor.HairBodyPart is not { Length: > 0 } hairId || BodyModel(ids, index, hairId) is not { } hair)
            {
                return Refuse(plan, parts, notes, MorrowindActorRefusal.HairNotFound, actor.HairBodyPart ?? "");
            }

            parts.Add(Part(MorrowindPartSlot.Hair, hairId, hair, MorrowindPartSource.Hair, null));
        }

        // Step 7: the race skin on every skin-row slot no item holds. The rows are Morrowind.exe's table (Measured,
        // program data; its use Inferred, read R5); the candidate selection is ours (read R5).
        foreach (var row in MorrowindSlotTable.SkinRows)
        {
            if (claims.ContainsKey(row.Slot))
            {
                continue;
            }

            var skin = index.Find(raceId, isFemale, row.BodyPart);
            if (skin is null && isFemale)
            {
                // A female slot without a female part takes the male part (ours, read R5; Measured: the Argonian
                // woman has no forearm, census_mw.json skinPartsByRaceSexPart).
                skin = index.Find(raceId, false, row.BodyPart);
                if (skin is not null)
                {
                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.FemalePartFromMale,
                        row.Slot.ToString()));
                }
            }

            if (skin is not { } found)
            {
                // A race with no tail part in either sex has no tail (ours, read R5: the table's tail row has no
                // race condition; only Argonian and Khajiit store part 14, census_mw.json). Any other missing part
                // refuses the actor.
                if (row.BodyPart == TailBodyPart && index.Find(raceId, !isFemale, row.BodyPart) is null)
                {
                    continue;
                }

                return Refuse(plan, parts, notes, MorrowindActorRefusal.RaceSkinPartNotFound,
                    string.Create(CultureInfo.InvariantCulture, $"{raceId}/{row.BodyPart}"));
            }

            parts.Add(Part(row.Slot, found.BodyPartId, found.Model, MorrowindPartSource.RaceSkin, null));
        }

        // Step 8: parts by slot number, then source.
        return plan with { Parts = Ordered(parts), Notes = notes };
    }

    /// <summary>
    ///     Step 4 (ours, read R3; measured: the worn items of 992 of 2,675 NPCs claim one INDX twice, the design's
    ///     precedence_mw.json): the inventory
    ///     in stored order (count non-zero, either sign). A leveled list, a weapon and a light are notes (ours, owner
    ///     decisions O1 and O2); an id no ARMO, CLOT, WEAP, LIGH or LEVI defines is silent; an item without parts
    ///     is a note; boots (ARMO type 5) and shoes (CLOT type 1) on a beast race are skipped (ours, read R6). Ranks:
    ///     robe and skirt 3, armor 2, other clothing 1; a slot held by a higher rank, or by an equal rank from an
    ///     earlier item, stays; a higher rank replaces a lower one, and the loser of a slot gets a note either way.
    /// </summary>
    private static Dictionary<MorrowindPartSlot, SlotClaim> ClaimSlots(Tes3ActorData actor, Tes3IdIndex ids,
        MorrowindRaceSkinIndex index, bool isBeast, List<MorrowindActorNote> notes)
    {
        var claims = new Dictionary<MorrowindPartSlot, SlotClaim>();
        var itemOrder = 0;
        foreach (var entry in actor.Inventory)
        {
            if (entry.Count == 0 ||
                ids.Resolve(entry.Item, InventoryTypes) is not { FormId: { } itemFormId } resolved)
            {
                continue;
            }

            var noteKind = NotDrawnKind(resolved.RecordType);
            if (noteKind is { } kind)
            {
                notes.Add(new MorrowindActorNote(kind, entry.Item));
                continue;
            }

            var data = index.Record(itemFormId)?.Tes3;
            var isArmor = resolved.RecordType == ArmorType;
            var itemParts = isArmor ? data?.Armor?.Parts : data?.Clothing?.Parts;
            if (itemParts is not { Count: > 0 })
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, entry.Item));
                continue;
            }

            if (isBeast && IsFootwear(isArmor, data))
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.BeastCannotWear, entry.Item));
                continue;
            }

            var rank = Rank(isArmor, data);
            var order = itemOrder++;
            foreach (var part in itemParts)
            {
                if (part.BodyPart is < 0 or >= MorrowindSlotTable.SlotCount)
                {
                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts,
                        string.Create(CultureInfo.InvariantCulture, $"{entry.Item}@{part.BodyPart}")));
                    continue;
                }

                var slot = (MorrowindPartSlot)part.BodyPart;
                if (claims.TryGetValue(slot, out var held))
                {
                    // One item naming a slot twice keeps its first part there (ours).
                    if (held.Order == order)
                    {
                        continue;
                    }

                    if (held.Rank >= rank)
                    {
                        notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.SlotTakenByEarlierItem,
                            Subject(entry.Item, slot)));
                        continue;
                    }

                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.SlotTakenByEarlierItem,
                        Subject(held.ItemId, slot)));
                }

                claims[slot] = new SlotClaim(order, rank, entry.Item, isArmor, part);
            }
        }

        return claims;
    }

    private static MorrowindActorNoteKind? NotDrawnKind(string? recordType)
    {
        return recordType switch
        {
            LeveledItemType => MorrowindActorNoteKind.LeveledListNotChosen,
            WeaponType => MorrowindActorNoteKind.WeaponNotDrawn,
            LightType => MorrowindActorNoteKind.LightNotDrawn,
            _ => null
        };
    }

    private static bool IsFootwear(bool isArmor, Tes3RecordData? data)
    {
        return isArmor
            ? data?.Armor?.Type == BootsArmorType
            : data?.Clothing?.Type == ShoesClothingType;
    }

    private static int Rank(bool isArmor, Tes3RecordData? data)
    {
        if (isArmor)
        {
            return ArmorRank;
        }

        return data?.Clothing?.Type is RobeClothingType or SkirtClothingType ? RobeAndSkirtRank : ClothingRank;
    }

    /// <summary>The model of the BODY <paramref name="bodyId" /> names (the last loaded definition), or null.</summary>
    private static string? BodyModel(Tes3IdIndex ids, MorrowindRaceSkinIndex index, string bodyId)
    {
        var model = ids.Resolve(bodyId, Tes3ReferenceFields.BodyParts).FormId is { } bodyFormId
            ? index.Record(bodyFormId)?.Tes3?.BodyPart?.Model
            : null;
        return string.IsNullOrEmpty(model) ? null : model;
    }

    private static MorrowindPlannedPart Part(MorrowindPartSlot slot, string bodyId, string model,
        MorrowindPartSource source, string? itemId)
    {
        return new MorrowindPlannedPart(slot, MorrowindSlotTable.NodeName(slot), MorrowindSlotTable.Side(slot), bodyId,
            MeshPath(model), source, itemId);
    }

    private static string Subject(string itemId, MorrowindPartSlot slot)
    {
        return itemId + "@" + slot;
    }

    private static List<MorrowindPlannedPart> Ordered(List<MorrowindPlannedPart> parts)
    {
        return [.. parts.OrderBy(part => part.Slot).ThenBy(part => part.Source)];
    }

    /// <summary>Step 8: a refusal keeps the parts and notes found so far; callers draw nothing for it.</summary>
    private static MorrowindActorPlan Refuse(MorrowindActorPlan plan, List<MorrowindPlannedPart> parts,
        List<MorrowindActorNote> notes, MorrowindActorRefusal refusal, string subject)
    {
        return plan with { Parts = Ordered(parts), Notes = notes, Refusal = refusal, RefusalSubject = subject };
    }

    /// <summary>One slot's holder: the item's claim order, its rank, its id and the part it names.</summary>
    private readonly record struct SlotClaim(int Order, int Rank, string ItemId, bool IsArmor, Tes3ArmorPart Part);
}
