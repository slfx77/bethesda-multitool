using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Composes a Morrowind actor from the TES3 record data (<see cref="Tes3RecordData" />) in the program's order:
///     the worn set by the auto-equip (<see cref="MorrowindAutoEquip" />), then the three layers per slot
///     (<see cref="MorrowindSlotLayers" />): the race skin, the head and hair, then the equipment with its covers,
///     pre-covers and the helmet's hair removal; per slot the highest layer holding a part is drawn. A missing part
///     leaves a slot empty and never refuses. A creature is its one model. Morrowind never goes through a TES4-family
///     planner, and no TES4 actor comes here.
///     <para>
///         Each rule names its source: a read of Morrowind.exe (claim ids "A R3.6", "B R7-3": the investigators'
///         reads, confirmed by independent readers), inferred from those reads, or ours (BMT's rule, with the read
///         that would settle it). Every read is of the Steam executable of 2026-6-15; none is read for the Xbox
///         executable, whose row inherits these rules as inferred, and nothing here branches on the platform. The
///         same labels are printed in the JSON's "rules" object (<see cref="MorrowindActorPlanJsonWriter" />).
///     </para>
/// </summary>
internal static class MorrowindActorComposer
{
    private const string MeshesPrefix = @"meshes\";
    private const string CreatureType = "CREA";
    private const string ArmorType = "ARMO";
    private const string WeaponType = "WEAP";
    private const string BeastSkeleton = "base_animKnA.nif";
    private const string FemaleSkeleton = "base_anim_female.nif";
    private const string DefaultSkeleton = "base_anim.nif";
    private const uint FemaleFlag = 0x1;
    private const int PartsPlaced = 7;
    private const int NoPartIndex = 0xFF;
    private const int BodyPartDataLength = 4;
    private const int RaceDataLength = 140;
    private const int HeightMaleOffset = 120;
    private const int HeightFemaleOffset = 124;
    private const int WeightMaleOffset = 128;
    private const int WeightFemaleOffset = 132;
    private const int BeltClothingType = 3;
    private const int RingClothingType = 8;
    private const int AmuletClothingType = 9;

    /// <summary>
    ///     The record types a creature's inventory id is looked up in (a subset of the NPCO targets,
    ///     wbDefinitionsTES3.pas:793).
    /// </summary>
    private static readonly string[] InventoryTypes = [ArmorType, "CLOT", WeaponType, "LIGH", "LEVI"];

    /// <summary>The stored skeleton names the program treats as empty (read, B R7-2).</summary>
    private static readonly string[] ClearedSkeletonNames = ["man_size_test.nif", DefaultSkeleton, FemaleSkeleton];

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

        // The NPC_ or CREA definition of the FormID, not deleted.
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
            : ComposeNpc(plan, actor, records, ids, index);
    }

    /// <summary>"meshes\" + a stored model path with '/' turned to '\'.</summary>
    internal static string MeshPath(string storedModel)
    {
        ArgumentNullException.ThrowIfNull(storedModel);
        return MeshesPrefix + storedModel.Replace('/', '\\');
    }

    /// <summary>
    ///     B rules 1 and 2 (design 4.3): the file name the program's GetModel gives. A MODL that is absent or equals,
    ///     ignoring case, "man_size_test.nif", "base_anim.nif" or "base_anim_female.nif" counts as empty (read,
    ///     B R7-2); a non-empty MODL is that file; else a beast race (RADT flags 0x2) takes "base_animKnA.nif" for
    ///     either sex, a woman (FLAG 0x1) "base_anim_female.nif", anyone else "base_anim.nif" (read, B R7-3 to R7-5).
    /// </summary>
    internal static string SkeletonFile(Tes3ActorData actor, Tes3RaceData race)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(race);
        var model = actor.Model ?? "";
        if (Array.Exists(ClearedSkeletonNames,
                name => string.Equals(model, name, StringComparison.OrdinalIgnoreCase)))
        {
            model = "";
        }

        if (model.Length > 0)
        {
            return model;
        }

        if (race.IsBeast)
        {
            return BeastSkeleton;
        }

        return (actor.Flags.GetValueOrDefault() & FemaleFlag) != 0 ? FemaleSkeleton : DefaultSkeleton;
    }

    /// <summary>
    ///     "meshes\" + the path with "x" inserted after its last backslash ("meshes\xbase_anim.nif",
    ///     "meshes\r\xfoo.nif"): the x file the plan lists first. The program writes an upper-case X and cuts the
    ///     extension (B R7-7); the archive lookup ignores case, so the plan writes "x".
    ///     <para>
    ///         Read in Morrowind.exe: an NPC and a creature load through the same function (0x4f0400). When
    ///         <c>X&lt;stem&gt;.KF</c> is there (0x47d640; the plain NIF must be too, unless Morrowind.ini sets
    ///         SkipKFExtraction) the model is <c>X&lt;stem&gt;.NIF</c>, else the plain file. Listing the x NIF first
    ///         gives the same file in the archives of the Steam release and of both Xbox discs: no creature there has
    ///         an x NIF without its KF. The Xbox discs hold only the x file of every animated creature.
    ///     </para>
    /// </summary>
    internal static string XMeshPath(string storedModel)
    {
        var path = MeshPath(storedModel);
        var cut = path.LastIndexOf('\\') + 1;
        return string.Concat(path.AsSpan(0, cut), "x", path.AsSpan(cut));
    }

    /// <summary>
    ///     Design 4.2 step 5 (read, A R3.6): places the equipment, head to tail, into the layers. A belt, ring or
    ///     amulet places nothing (A R3.11); a robe or a skirt pre-covers first (A R3.9, R3.10); then the first seven
    ///     parts (A R3.12) in stored order, an ARMO part of INDX 0 emptying the hair first (A R3.13); a part with a
    ///     BODY goes into its BYDT type's layer unless that entry is Covered (A R3.4); a part without one covers its
    ///     slot (A R3.5). An equipped light is written at layer 2 of the Shield slot (B R9-8).
    /// </summary>
    internal static void PlaceEquipment(MorrowindSlotLayers layers, IReadOnlyList<MorrowindEquippedItem> equipment,
        bool isFemale, Tes3IdIndex ids, MorrowindRaceSkinIndex index, List<MorrowindActorNote> notes)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(notes);
        foreach (var item in equipment)
        {
            var record = index.Record(item.FormId);
            if (item.Kind == MorrowindEquipmentKind.Light)
            {
                // Read, B R9-8: 0x47394b..0x473960 writes layer 2, slot 10 with flag 1 (unconditionally). Reached
                // only through owner decision O4 (b); the record walk equips no light.
                layers.Set(MorrowindPartLayer.Armor, MorrowindPartSlot.Shield,
                    new MorrowindSlotEntry(MorrowindSlotEntryState.Light, null, -1, record?.ModelPath,
                        MorrowindPartSource.Light, item.ItemId));
                continue;
            }

            var isArmor = item.Kind == MorrowindEquipmentKind.Armor;
            if (!isArmor && item.Type is BeltClothingType or RingClothingType or AmuletClothingType)
            {
                // Read, A R3.11: a belt, a ring and an amulet place nothing.
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, item.ItemId));
                continue;
            }

            if (!isArmor)
            {
                layers.PreCover(item.Type);
            }

            var parts = (isArmor ? record?.Tes3?.Armor?.Parts : record?.Tes3?.Clothing?.Parts) ?? [];
            if (parts.Count == 0)
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, item.ItemId));
                continue;
            }

            for (var i = 0; i < parts.Count; i++)
            {
                PlacePart(layers, item, parts[i], i, isFemale, ids, index, notes);
            }
        }
    }

    /// <summary>
    ///     A creature is its MODL, the x file first (<see cref="XMeshPath" />); its equipment is a note, XSCL not
    ///     applied, and an empty MODL is refused (ours).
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
                Refusal = MorrowindActorRefusal.CreatureModelMissing,
                RefusalSubject = ""
            };
        }

        var model = MeshPath(actor.Model);
        return plan with { SkeletonPath = model, SkeletonFiles = [XMeshPath(actor.Model), model], Notes = notes };
    }

    private static MorrowindActorPlan ComposeNpc(MorrowindActorPlan plan, Tes3ActorData actor,
        RecordCollection records, Tes3IdIndex ids, MorrowindRaceSkinIndex index)
    {
        var notes = new List<MorrowindActorNote>();

        // The race through its RNAM; an NPC whose RNAM names no race is refused (ours).
        var raceId = actor.Race ?? "";
        var race = ids.Resolve(raceId, Tes3ReferenceFields.Races).FormId is { } raceFormId
            ? index.Record(raceFormId)?.Tes3?.Race
            : null;
        if (race is null)
        {
            return plan with { Refusal = MorrowindActorRefusal.RaceNotFound, RefusalSubject = raceId };
        }

        var isFemale = (actor.Flags.GetValueOrDefault() & FemaleFlag) != 0;
        var skeleton = SkeletonFile(actor, race);
        plan = plan with
        {
            RaceId = actor.Race,
            IsFemale = isFemale,
            IsBeast = race.IsBeast,
            SkeletonPath = MeshPath(skeleton),
            SkeletonFiles = [XMeshPath(skeleton), MeshPath(skeleton)],
            RaceScale = ScaleOf(race, isFemale)
        };

        // Design 4.1: the worn set.
        var equipment = MorrowindAutoEquip.Choose(plan.ActorId, actor, race.IsBeast, ids, index,
            MorrowindGameSettings.For(records), notes);

        // Design 4.2 steps 1 and 2: layer 0 cleared, then the race skin rows (read, A R5.1 to R5.5, R4.4).
        var layers = new MorrowindSlotLayers();
        layers.ClearLayer(MorrowindPartLayer.Skin);
        PlaceRaceSkin(layers, raceId, isFemale, index, notes);

        // Step 3 (read, A R3.6): BNAM into the head slot, KNAM into the hair slot, each in its BYDT type's layer.
        PlaceHeadOrHair(layers, MorrowindPartSlot.Head, actor.HeadBodyPart, MorrowindPartSource.Head, ids, index,
            notes);
        PlaceHeadOrHair(layers, MorrowindPartSlot.Hair, actor.HairBodyPart, MorrowindPartSource.Hair, ids, index,
            notes);

        // Steps 4 and 5 (read, A R3.6): layers 1 and 2 cleared, then the equipment head to tail.
        layers.ClearLayer(MorrowindPartLayer.Clothing);
        layers.ClearLayer(MorrowindPartLayer.Armor);
        PlaceEquipment(layers, equipment, isFemale, ids, index, notes);

        // Step 6 (read, A R3.2, B R9-1, A rule 6): per slot the highest layer holding a part is drawn.
        var slots = layers.Snapshot();
        return plan with
        {
            Equipment = equipment,
            Slots = slots,
            Parts = DrawnParts(slots),
            Notes = notes
        };
    }

    /// <summary>
    ///     Design 4.2 step 2 (read, A R5.1 to R5.5, R4.4): for each of the 20 skin rows in order, the race's skin
    ///     BODY of the actor's sex, else the man's (a woman's fallback says so); found, it is placed in layer 0;
    ///     none, the slot stays empty, without a refusal or a note (A R5.5). A row whose node the skeleton lacks is
    ///     skipped by the program (A R5.4); the plan lists it and the view drops it (design D3).
    /// </summary>
    private static void PlaceRaceSkin(MorrowindSlotLayers layers, string raceId, bool isFemale,
        MorrowindRaceSkinIndex index, List<MorrowindActorNote> notes)
    {
        foreach (var row in MorrowindSlotTable.SkinRows)
        {
            var skin = index.Find(raceId, isFemale, row.BodyPart);
            if (skin is null && isFemale)
            {
                skin = index.Find(raceId, false, row.BodyPart);
                if (skin is not null)
                {
                    notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.FemalePartFromMale,
                        row.Slot.ToString()));
                }
            }

            if (skin is { } found)
            {
                layers.PlaceBodyPart(MorrowindPartLayer.Skin, row.Slot,
                    new MorrowindSlotEntry(MorrowindSlotEntryState.BodyPart, found.BodyPartId, row.BodyPart,
                        found.Model, MorrowindPartSource.RaceSkin, null));
            }
        }
    }

    /// <summary>
    ///     Design 4.2 step 3: a BNAM or KNAM BODY placed in its BYDT type's layer (read, A R3.6); one naming no BODY
    ///     places nothing and says so (inferred from A R3.5, R5.5; the text to BODY resolution is A open 5).
    /// </summary>
    private static void PlaceHeadOrHair(MorrowindSlotLayers layers, MorrowindPartSlot slot, string? bodyId,
        MorrowindPartSource source, Tes3IdIndex ids, MorrowindRaceSkinIndex index, List<MorrowindActorNote> notes)
    {
        if (string.IsNullOrEmpty(bodyId) || Body(ids, index, bodyId) is not { } body)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.HeadOrHairNotFound, bodyId ?? ""));
            return;
        }

        if (Layer(body) is not { } layer)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemDataMissing, bodyId));
            return;
        }

        layers.PlaceBodyPart(layer, slot, BodyEntry(bodyId, body, source, null));
    }

    /// <summary>
    ///     One part of an equipped CLOT or ARMO (design 4.2 step 5). Only the first seven parts are placed (read,
    ///     A R3.12); an INDX of 0xFF is no part (read); an INDX above 26 is skipped (ours: the program has no bound).
    ///     The BODY is the female one when the NPC is female and CNAM names a BODY, else BNAM's (read, A R4.1, R4.2;
    ///     the program's CLOT-only -1 test has no record form, so CLOT and ARMO are treated alike: inferred from
    ///     A open 5). A non-empty BNAM or CNAM naming no BODY counts as no BODY (inferred, A open 5).
    /// </summary>
    private static void PlacePart(MorrowindSlotLayers layers, MorrowindEquippedItem item, Tes3ArmorPart part,
        int position, bool isFemale, Tes3IdIndex ids, MorrowindRaceSkinIndex index, List<MorrowindActorNote> notes)
    {
        if (position >= PartsPlaced)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.PartBeyondSeventhIgnored,
                item.ItemId + "@" + IndexName(part.BodyPart)));
            return;
        }

        if (part.BodyPart == NoPartIndex)
        {
            return;
        }

        if (part.BodyPart is < 0 or >= MorrowindSlotTable.SlotCount)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.PartIndexOutOfRange,
                string.Create(CultureInfo.InvariantCulture, $"{item.ItemId}@{part.BodyPart}")));
            return;
        }

        var slot = (MorrowindPartSlot)part.BodyPart;
        var isArmor = item.Kind == MorrowindEquipmentKind.Armor;
        if (isArmor && slot == MorrowindPartSlot.Head)
        {
            // Read, A R3.13: an ARMO part of INDX 0 first empties the hair in layer 0 (a CLOT's does not).
            if (layers.Get(MorrowindPartLayer.Skin, MorrowindPartSlot.Hair).State == MorrowindSlotEntryState.BodyPart)
            {
                notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.HairRemovedByHelmet, item.ItemId));
            }

            layers.Set(MorrowindPartLayer.Skin, MorrowindPartSlot.Hair, MorrowindSlotEntry.Empty);
        }

        var (bodyId, body) = ItemBody(item, slot, part, isFemale, ids, index, notes);
        if (body is null || bodyId is null)
        {
            // Read, A R3.5: a part without a BODY covers its slot.
            layers.CoverWithoutBodyPart(slot, item.Kind, item.Type);
            return;
        }

        if (Layer(body) is not { } layer)
        {
            // Ours: a BODY whose BYDT is not 4 bytes (or names no layer 0..2) has no layer; none on retail.
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.ItemDataMissing, bodyId));
            return;
        }

        var source = isArmor ? MorrowindPartSource.Armor : MorrowindPartSource.Clothing;
        if (!layers.PlaceBodyPart(layer, slot, BodyEntry(bodyId, body, source, item.ItemId)))
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.PartRefusedByCover, item.ItemId + "@" + slot));
        }
    }

    /// <summary>
    ///     The BODY of an item part for the NPC's sex (read, A R4.1, R4.2): CNAM's when the NPC is female and it
    ///     names a BODY, else BNAM's; a woman taking BNAM because CNAM is empty says so (A R4.1, R4.4). A non-empty
    ///     id naming no BODY says so (inferred, A open 5; none on retail).
    /// </summary>
    private static (string? BodyId, Tes3BodyPartData? Body) ItemBody(MorrowindEquippedItem item,
        MorrowindPartSlot slot, Tes3ArmorPart part, bool isFemale, Tes3IdIndex ids, MorrowindRaceSkinIndex index,
        List<MorrowindActorNote> notes)
    {
        if (isFemale && !string.IsNullOrEmpty(part.Female))
        {
            if (Body(ids, index, part.Female) is { } female)
            {
                return (part.Female, female);
            }

            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.BodyPartNotFound,
                item.ItemId + "@" + slot + ":" + part.Female));
        }

        if (string.IsNullOrEmpty(part.Male))
        {
            return (null, null);
        }

        if (Body(ids, index, part.Male) is not { } male)
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.BodyPartNotFound,
                item.ItemId + "@" + slot + ":" + part.Male));
            return (null, null);
        }

        if (isFemale && string.IsNullOrEmpty(part.Female))
        {
            notes.Add(new MorrowindActorNote(MorrowindActorNoteKind.FemalePartFromMale, slot.ToString()));
        }

        return (part.Male, male);
    }

    /// <summary>The BODY data of the winning definition of <paramref name="bodyId" />, or null.</summary>
    private static Tes3BodyPartData? Body(Tes3IdIndex ids, MorrowindRaceSkinIndex index, string bodyId)
    {
        return ids.Resolve(bodyId, Tes3ReferenceFields.BodyParts).FormId is { } bodyFormId
            ? index.Record(bodyFormId)?.Tes3?.BodyPart
            : null;
    }

    /// <summary>The layer of a BODY: its BYDT type (read, A R3.1); null when BYDT is not 4 bytes or not 0..2.</summary>
    private static MorrowindPartLayer? Layer(Tes3BodyPartData body)
    {
        return body.DataLength == BodyPartDataLength && body.PartType is >= 0 and <= (int)MorrowindPartLayer.Armor
            ? (MorrowindPartLayer)body.PartType.GetValueOrDefault()
            : null;
    }

    private static MorrowindSlotEntry BodyEntry(string bodyId, Tes3BodyPartData body, MorrowindPartSource source,
        string? itemId)
    {
        return new MorrowindSlotEntry(MorrowindSlotEntryState.BodyPart, bodyId, body.Part ?? -1, body.Model, source,
            itemId);
    }

    /// <summary>
    ///     The race scale (read, B R10-1, R10-2): width = RADT +128 (male) or +132 (female), height = +120 (male) or
    ///     +124 (female); null when the RADT was not 140 bytes. The view applies it (B R10-3, R10-5).
    /// </summary>
    private static MorrowindRaceScale? ScaleOf(Tes3RaceData race, bool isFemale)
    {
        if (race.DataLength != RaceDataLength)
        {
            return null;
        }

        return isFemale
            ? new MorrowindRaceScale(race.WeightFemale.GetValueOrDefault(), race.HeightFemale.GetValueOrDefault(),
                WeightFemaleOffset, HeightFemaleOffset)
            : new MorrowindRaceScale(race.WeightMale.GetValueOrDefault(), race.HeightMale.GetValueOrDefault(),
                WeightMaleOffset, HeightMaleOffset);
    }

    /// <summary>The drawn entry of every slot that draws one, by slot number (design 4.4).</summary>
    private static List<MorrowindPlannedPart> DrawnParts(IReadOnlyList<MorrowindSlotState> slots)
    {
        var parts = new List<MorrowindPlannedPart>();
        foreach (var state in slots)
        {
            if (state.DrawnLayer is not { } layer)
            {
                continue;
            }

            var entry = state.Layers[(int)layer];
            var model = string.IsNullOrEmpty(entry.ModelPath) ? "" : MeshPath(entry.ModelPath);
            var isLight = entry.State == MorrowindSlotEntryState.Light;
            parts.Add(new MorrowindPlannedPart(
                state.Slot,
                MorrowindSlotTable.NodeName(state.Slot),
                MorrowindSlotTable.Side(state.Slot),
                layer,
                isLight ? "" : entry.BodyPartId ?? "",
                isLight ? -1 : entry.BodyPartIndex,
                model,
                isLight ? "" : MorrowindSlotTable.ShapeBaseName(state.Slot, entry.BodyPartIndex),
                entry.Source ?? MorrowindPartSource.RaceSkin,
                entry.ItemId));
        }

        return parts;
    }

    /// <summary>The slot name of an INDX in 0..26, else the number.</summary>
    private static string IndexName(int bodyPart)
    {
        return bodyPart is >= 0 and < MorrowindSlotTable.SlotCount
            ? ((MorrowindPartSlot)bodyPart).ToString()
            : bodyPart.ToString(CultureInfo.InvariantCulture);
    }
}
