using BethesdaMultitool.Core.Formats.Esm.Models;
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
    ///     fargoth wears common_shirt_04 on the chest (its INDX 3 BNAM c_m_shirt_c_commonl04); his leveled gold, his
    ///     torch and his ring are notes. Near miss: the ring (CLOT type 8, no parts) refusing him.
    /// </summary>
    [Fact]
    public async Task FargothWearsHisShirt()
    {
        var records = await MasterAsync();

        var plan = Plan(records, "fargoth");

        var chest = Part(plan, MorrowindPartSlot.Chest);
        Assert.Equal("common_shirt_04", chest.ItemId);
        Assert.Equal("c_m_shirt_c_commonl04", chest.BodyPartId);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.LeveledListNotChosen, "random gold"),
            plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.LightNotDrawn, "torch_infinite_time"),
            plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, "common_ring_04"),
            plan.Notes);
    }

    /// <summary>
    ///     The ordinator's Indoril armor: helmet, cuirass, both pauldrons on the clavicle nodes, the shield on Shield
    ///     Bone, the gauntlets (their empty wrist INDX covering the wrists), the boots taking the ankles from
    ///     expensive_pants_02. Near miss: a pauldron hung from a "Right Pauldron" node, or the pants (stored before
    ///     the boots) keeping the ankles.
    /// </summary>
    [Fact]
    public async Task OrdinatorWearsTheIndorilArmor()
    {
        var records = await MasterAsync();

        var plan = Plan(records, "ordinator wander");

        Assert.Equal("indoril helmet", Part(plan, MorrowindPartSlot.Head).ItemId);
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
        Assert.Equal("expensive_pants_02", Part(plan, MorrowindPartSlot.Groin).ItemId);
        Assert.DoesNotContain(plan.Parts, part => part.Slot == MorrowindPartSlot.RightWrist);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.SlotTakenByEarlierItem,
            "expensive_pants_02@RightAnkle"), plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.SlotCoveredWithoutPart,
            "indoril right gauntlet@RightWrist"), plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.WeaponNotDrawn, "ebony mace"), plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.LightNotDrawn, "torch_infinite_time"),
            plan.Notes);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.ItemWithoutParts, "indoril_belt"),
            plan.Notes);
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

    private static async Task<RecordCollection> MasterAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        return result.Records;
    }
}
