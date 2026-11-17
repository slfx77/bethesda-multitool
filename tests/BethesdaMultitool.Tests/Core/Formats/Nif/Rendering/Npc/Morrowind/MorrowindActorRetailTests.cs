using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The composition over the retail Morrowind.esm (opt-in: RUN_BUCKET_B=1). The counts are the ACTORS-MW-BODYPARTS
///     design's measured counts (design/scripts/census_mw.json "counts": NPC_ 2,675, CREA 260; "npcHeadResolves" and
///     "npcHairResolves" 2,675 ok; "skinPartsByRaceSexPart" one skin part per race, sex and part); the named actors'
///     inventories are the design's evidence_actors.json, and their items' stored parts were read by MW-ACTORS-PLAN's
///     design/scripts/mw_item_parts.py (output mw_item_parts_out.txt beside it).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MorrowindActorRetailTests
{
    private static readonly string[] FargothEquipment =
    [
        "common_ring_04",
        "common_shirt_04",
        "common_shoes_04",
        "common_pants_04"
    ];

    private static readonly string[] CaiusEquipment =
    [
        "common_belt_01",
        "common_shoes_04",
        "common_pants_02"
    ];

    /// <summary>Near miss: a regression in any rule over the whole master (one refused actor fails it).</summary>
    [Fact]
    public async Task EveryActorOfTheMasterComposes()
    {
        var records = await MasterAsync();
        var actors = records.GenericRecords
            .Where(record => record.Tes3 is { Deleted: false, Actor: not null })
            .ToList();

        var npcs = actors.Where(record => record.RecordType == "NPC_").ToList();
        var creatures = actors.Where(record => record.RecordType == "CREA").ToList();
        var refused = actors
            .Select(record => MorrowindActorComposer.Compose(records, record.FormId))
            .Where(plan => plan.Refusal != MorrowindActorRefusal.None)
            .Select(plan => $"{plan.ActorId}: {plan.Refusal} {plan.RefusalSubject}")
            .Take(20)
            .ToList();

        Assert.Equal(2_675, npcs.Count);
        Assert.Equal(260, creatures.Count);
        Assert.Empty(refused);
    }

    /// <summary>
    ///     fargoth (Wood Elf, a 12-byte NPDT) wears his ring, shirt, shoes and pants, in stored order; common_shirt_04
    ///     on the chest (its INDX 3 BNAM c_m_shirt_c_commonl04); his leveled gold and his torch are notes, his ring
    ///     places no part; base_anim.nif; the Wood Elf man's scale, weight 0.95 and height 0.9 (MW-ACTORS-RULES
    ///     design/scripts/mr_compose_out.json, evidence "fargoth"). Near misses: the ring (CLOT type 8, no parts)
    ///     refusing him; the race scale's width and height swapped.
    /// </summary>
    [Fact]
    public async Task FargothWearsHisShirt()
    {
        var records = await MasterAsync();

        var plan = Plan(records, "fargoth");

        Assert.Equal(FargothEquipment, plan.Equipment.Select(item => item.ItemId));
        var chest = Part(plan, MorrowindPartSlot.Chest);
        Assert.Equal("common_shirt_04", chest.ItemId);
        Assert.Equal("c_m_shirt_c_commonl04", chest.BodyPartId);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.LeveledListNotRolled, "random gold"),
            plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.LightNotEquippedByRecordWalk,
            "torch_infinite_time"), plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, "common_ring_04"),
            plan.Notes);
        Assert.Equal(@"meshes\base_anim.nif", plan.SkeletonPath, ignoreCase: true);
        Assert.Equal(0.95f, plan.RaceScale.GetValueOrDefault().Width);
        Assert.Equal(0.9f, plan.RaceScale.GetValueOrDefault().Height);
    }

    /// <summary>
    ///     The ordinator's Indoril armor (stored skills: light 12, medium 48, heavy 64, Unarmored 7, so the floor is
    ///     0.7 x 0.455 = 0.3185 and every piece passes): helmet, cuirass, both pauldrons on the clavicle nodes, the
    ///     shield on Shield Bone, the gauntlets (their empty wrist INDX covering the wrists), the boots on the ankles
    ///     in layer 2 with expensive_pants_02's ankle beneath in layer 1; the helmet's INDX 0 removes the hair. Near
    ///     misses: a pauldron hung from a "Right Pauldron" node; the hair kept under the helmet; the pants' ankle
    ///     drawn.
    /// </summary>
    [Fact]
    public async Task OrdinatorWearsTheIndorilArmor()
    {
        var records = await MasterAsync();

        var plan = Plan(records, "ordinator wander");

        Assert.Equal("indoril helmet", Part(plan, MorrowindPartSlot.Head).ItemId);
        Assert.DoesNotContain(plan.Parts, part => part.Slot == MorrowindPartSlot.Hair);
        Assert.Equal("indoril cuirass", Part(plan, MorrowindPartSlot.Chest).ItemId);
        var right = Part(plan, MorrowindPartSlot.RightPauldron);
        Assert.Equal("indoril pauldron right", right.ItemId);
        Assert.Equal("Right Clavicle", right.NodeName);
        var left = Part(plan, MorrowindPartSlot.LeftPauldron);
        Assert.Equal("indoril pauldron left", left.ItemId);
        Assert.Equal("Left Clavicle", left.NodeName);
        Assert.Equal(1, left.Side);
        var shield = Part(plan, MorrowindPartSlot.Shield);
        Assert.Equal("indoril shield", shield.ItemId);
        Assert.Equal("Shield Bone", shield.NodeName);
        Assert.Equal("indoril right gauntlet", Part(plan, MorrowindPartSlot.RightHand).ItemId);
        Assert.Equal("indoril boots", Part(plan, MorrowindPartSlot.LeftAnkle).ItemId);
        var rightAnkle = Part(plan, MorrowindPartSlot.RightAnkle);
        Assert.Equal("a_indoril_m_a_boot", rightAnkle.BodyPartId);
        Assert.Equal(MorrowindPartLayer.Armor, rightAnkle.Layer);
        Assert.Equal("c_m_pants_expensive_2_a",
            plan.Slots[(int)MorrowindPartSlot.RightAnkle].Layers[(int)MorrowindPartLayer.Clothing].BodyPartId);
        Assert.Equal("expensive_pants_02", Part(plan, MorrowindPartSlot.Groin).ItemId);
        Assert.DoesNotContain(plan.Parts, part => part.Slot == MorrowindPartSlot.RightWrist);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.WeaponNotDrawnAtRest, "ebony mace"),
            plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.LightNotEquippedByRecordWalk,
            "torch_infinite_time"), plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, "indoril_belt"),
            plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.HairRemovedByHelmet, "indoril helmet"),
            plan.Notes);
        Assert.DoesNotContain(plan.Notes, note => note.Kind == MorrowindActorNoteKind.NotChosenByAutoEquip);
    }

    /// <summary>
    ///     caius cosades (Imperial, stored skills) wears his belt, shoes and pants; his chest is the Imperial man's
    ///     skin; his scale is the Imperial man's, weight 1.25 and height 1.0; the belt places no part
    ///     (mr_compose_out.json, evidence "caius cosades"). Near miss: the race scale's width and height swapped.
    /// </summary>
    [Fact]
    public async Task CaiusWearsBeltShoesPants()
    {
        var records = await MasterAsync();

        var plan = Plan(records, "caius cosades");

        Assert.Equal(CaiusEquipment, plan.Equipment.Select(item => item.ItemId));
        var chest = Part(plan, MorrowindPartSlot.Chest);
        Assert.Equal(MorrowindPartLayer.Skin, chest.Layer);
        Assert.Equal("b_n_imperial_m_chest", chest.BodyPartId);
        Assert.Equal(1.25f, plan.RaceScale.GetValueOrDefault().Width);
        Assert.Equal(1.0f, plan.RaceScale.GetValueOrDefault().Height);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, "common_belt_01"),
            plan.Notes);
    }

    /// <summary>
    ///     The verifiers' data controls (A-verify R6.6, B-verify R7-9), reproduced by MW-ACTORS-RULES's second
    ///     implementation (design R-M4): over the 790 winning ARMO and CLOT, the beast refusal by INDX holds for 79,
    ///     40 of them helmets (ARMO type 0) with an INDX 0 part, and 18 helmets are allowed (their part is INDX 1);
    ///     over the 2,675 NPCs, 969 plans take another skeleton than "meshes\" + (MODL or base_anim.nif), every one
    ///     a woman of a non-beast race with an empty MODL. Near misses: MW-ACTORS-PLAN's beast rule by type (39
    ///     items) and its skeleton rule (0 changes).
    /// </summary>
    [Fact]
    public async Task TheVerifiersDataControlsHold()
    {
        var records = await MasterAsync();
        var ids = Tes3IdIndex.For(records);
        var items = records.GenericRecords
            .Where(record => record.RecordType is "ARMO" or "CLOT" && record.Tes3 is { Deleted: false } &&
                             ids.Resolve(record.EditorId, [record.RecordType]).FormId == record.FormId)
            .ToList();
        var refused = items
            .Where(record => MorrowindAutoEquip.IsRefusedForBeast(record.RecordType == "ARMO",
                (record.RecordType == "ARMO" ? record.Tes3?.Armor?.Parts : record.Tes3?.Clothing?.Parts) ?? []))
            .ToList();
        var helmets = items.Where(record => record.Tes3?.Armor?.Type == 0).ToList();
        var npcs = records.GenericRecords
            .Where(record => record.RecordType == "NPC_" && record.Tes3 is { Deleted: false, Actor: not null })
            .ToList();
        var changed = npcs
            .Select(record => (Record: record, Plan: MorrowindActorComposer.Compose(records, record.FormId)))
            .Where(pair => !string.Equals(pair.Plan.SkeletonPath, StagedSkeletonPath(pair.Record),
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(790, items.Count);
        Assert.Equal(79, refused.Count);
        Assert.Equal(40, refused.Count(record => record.Tes3?.Armor?.Type == 0));
        Assert.Equal(18, helmets.Count - refused.Count(record => record.Tes3?.Armor?.Type == 0));
        Assert.Equal(969, changed.Count);
        Assert.All(changed, pair =>
        {
            Assert.True(pair.Plan.IsFemale, pair.Plan.ActorId);
            Assert.False(pair.Plan.IsBeast, pair.Plan.ActorId);
            Assert.True(string.IsNullOrEmpty(pair.Record.Tes3?.Actor?.Model), pair.Plan.ActorId);
        });
    }

    /// <summary>
    ///     The counts of the design's second implementation (mr_compose.py over the same master, R-M5): 102 NPCs
    ///     carry at least one NotChosenByAutoEquip note, 147 in all; 163 NPCs carry HairRemovedByHelmet; 939 carry
    ///     AutoCalculatedSkillsAssumed (every autocalculated owner of armor rates one); no BodyPartNotFound. A
    ///     difference is a finding either way, in the build or in the mirror. Near miss: any drift in the rating's
    ///     rounding, the value or rating comparisons, or the hair removal.
    /// </summary>
    [Fact]
    public async Task TheSecondImplementationAgrees()
    {
        var records = await MasterAsync();
        var plans = records.GenericRecords
            .Where(record => record.RecordType == "NPC_" && record.Tes3 is { Deleted: false, Actor: not null })
            .Select(record => MorrowindActorComposer.Compose(records, record.FormId))
            .ToList();

        var notChosen = plans.Select(plan => plan.Notes.Count(note =>
            note.Kind == MorrowindActorNoteKind.NotChosenByAutoEquip)).ToList();

        Assert.Equal(102, notChosen.Count(count => count > 0));
        Assert.Equal(147, notChosen.Sum());
        Assert.Equal(163, plans.Count(plan => HasNote(plan, MorrowindActorNoteKind.HairRemovedByHelmet)));
        Assert.Equal(939, plans.Count(plan => HasNote(plan, MorrowindActorNoteKind.AutoCalculatedSkillsAssumed)));
        Assert.DoesNotContain(plans, plan => HasNote(plan, MorrowindActorNoteKind.BodyPartNotFound));
    }

    /// <summary>huleeya, an Argonian: his MODL's beast skeleton and a tail. Near miss: base_anim.nif.</summary>
    [Fact]
    public async Task HuleeyaHasTheBeastSkeletonAndATail()
    {
        var records = await MasterAsync();

        var plan = Plan(records, "huleeya");

        Assert.Equal(@"meshes\base_animKnA.nif", plan.SkeletonPath, ignoreCase: true);
        Assert.True(plan.IsBeast);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.Tail).Source);
    }

    /// <summary>
    ///     Script ids (found by the look of November 16): every SCPT of the installed Morrowind.esm takes its id from
    ///     its SCHD (632 SCPT, 632 distinct non-empty ids: MW-ACTORS-PLAN design/scripts/mw_scpt_ids_out.txt), and
    ///     Caius Cosades's SCRI links to SpyMasterScript. Near miss: the id read from NAME only (no SCPT has one: the
    ///     view's "SpyMasterScript (not found)").
    /// </summary>
    [Fact]
    public async Task EveryScriptHasItsSchdIdAndCaiusLinksToHis()
    {
        var records = await MasterAsync();
        var scripts = records.GenericRecords.Where(record => record.RecordType == "SCPT").ToList();
        var ids = Tes3IdIndex.For(records);
        var caius = records.GenericRecords.Single(record => record.RecordType == "NPC_" &&
                                                            string.Equals(record.EditorId, "caius cosades",
                                                                StringComparison.OrdinalIgnoreCase));

        var resolution = ids.Resolve(caius.Tes3?.Actor?.Script, Tes3ReferenceFields.Scripts);

        Assert.Equal(632, scripts.Count);
        Assert.All(scripts, script => Assert.False(string.IsNullOrEmpty(script.EditorId)));
        Assert.Equal(632, scripts.Select(script => script.EditorId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("SCPT", resolution.RecordType);
        Assert.NotNull(resolution.FormId);
        Assert.Equal("SpyMasterScript", ids.Display(resolution));
    }

    private static MorrowindActorPlan Plan(RecordCollection records, string actorId)
    {
        var formId = MorrowindActorComposer.ResolveActor(records, actorId);
        Assert.True(formId.HasValue, actorId);
        var plan = MorrowindActorComposer.Compose(records, formId.GetValueOrDefault());
        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        return plan;
    }

    private static MorrowindPlannedPart Part(MorrowindActorPlan plan, MorrowindPartSlot slot)
    {
        return Assert.Single(plan.Parts, part => part.Slot == slot);
    }

    private static bool HasNote(MorrowindActorPlan plan, MorrowindActorNoteKind kind)
    {
        return plan.Notes.Any(note => note.Kind == kind);
    }

    /// <summary>MW-ACTORS-PLAN's skeleton rule: "meshes\" + the MODL as stored, or base_anim.nif when empty.</summary>
    private static string StagedSkeletonPath(GenericEsmRecord record)
    {
        var model = record.Tes3?.Actor?.Model;
        return MorrowindActorComposer.MeshPath(string.IsNullOrEmpty(model) ? "base_anim.nif" : model);
    }

    private static async Task<RecordCollection> MasterAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        return result.Records;
    }
}
