using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind.MorrowindActorFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The composition of Morrowind actors (<see cref="MorrowindActorComposer" />) over the synthetic records of
///     <see cref="MorrowindActorFixtures" />. Every expected value is worked by hand from the fixture and the rules of
///     the MW-ACTORS-RULES design (section 4: the auto-equip, the three layers, the skeleton); each test names the
///     wrong implementation it catches. A fixture NPC rating armor without an NPDT and without GMST records also
///     carries the notes AutoCalculatedSkillsAssumed and GameSettingDefaulted: <see cref="ItemNotes" /> leaves them
///     out, and <see cref="RobePreCoverBaresWhatItsPartsDoNotName" /> pins them once.
/// </summary>
public sealed class MorrowindActorComposerTests
{
    /// <summary>The 21 slots of an unarmored man or woman of a race without a tail, by slot number.</summary>
    private static readonly MorrowindPartSlot[] UnarmoredSlots =
    [
        MorrowindPartSlot.Head,
        MorrowindPartSlot.Hair,
        MorrowindPartSlot.Neck,
        MorrowindPartSlot.Chest,
        MorrowindPartSlot.Groin,
        MorrowindPartSlot.RightHand,
        MorrowindPartSlot.LeftHand,
        MorrowindPartSlot.RightWrist,
        MorrowindPartSlot.LeftWrist,
        MorrowindPartSlot.RightForearm,
        MorrowindPartSlot.LeftForearm,
        MorrowindPartSlot.RightUpperArm,
        MorrowindPartSlot.LeftUpperArm,
        MorrowindPartSlot.RightFoot,
        MorrowindPartSlot.LeftFoot,
        MorrowindPartSlot.RightAnkle,
        MorrowindPartSlot.LeftAnkle,
        MorrowindPartSlot.RightKnee,
        MorrowindPartSlot.LeftKnee,
        MorrowindPartSlot.RightUpperLeg,
        MorrowindPartSlot.LeftUpperLeg
    ];

    /// <summary>The ten slots the monk of the robe test draws.</summary>
    private static readonly MorrowindPartSlot[] MonkSlots =
    [
        MorrowindPartSlot.Head,
        MorrowindPartSlot.Hair,
        MorrowindPartSlot.Neck,
        MorrowindPartSlot.Chest,
        MorrowindPartSlot.RightHand,
        MorrowindPartSlot.LeftHand,
        MorrowindPartSlot.RightWrist,
        MorrowindPartSlot.LeftWrist,
        MorrowindPartSlot.RightFoot,
        MorrowindPartSlot.LeftFoot
    ];

    private static readonly string[] BaseAnimFiles = [@"meshes\xbase_anim.nif", @"meshes\base_anim.nif"];

    private static readonly string[] MonkEquipment = ["cuirass", "boots", "robe"];

    private static readonly string[] OpenHelmetAndWraps = ["open helmet", "wraps"];

    private static readonly string[] ShirtA = ["A"];

    private static readonly string[] ShirtC = ["C"];

    private static readonly string[] LightCuirass = ["light cuirass"];

    private static readonly string[] Boots = ["boots"];

    private static readonly string[] Shoes = ["shoes"];

    private static readonly string[] ShirtSkirtRobe = ["shirt", "skirt", "robe"];

    private static readonly MorrowindActorNote[] FemaleShirtNotes =
    [
        new(MorrowindActorNoteKind.FemalePartFromMale, "RightForearm"),
        new(MorrowindActorNoteKind.FemalePartFromMale, "LeftForearm"),
        new(MorrowindActorNoteKind.FemalePartFromMale, "RightUpperArm"),
        new(MorrowindActorNoteKind.FemalePartFromMale, "LeftUpperArm")
    ];

    private static readonly MorrowindActorNote[] MonkNotes =
    [
        new(MorrowindActorNoteKind.AutoCalculatedSkillsAssumed, "monk"),
        new(MorrowindActorNoteKind.GameSettingDefaulted, "fLightMaxMod"),
        new(MorrowindActorNoteKind.GameSettingDefaulted, "fUnarmoredBase1"),
        new(MorrowindActorNoteKind.GameSettingDefaulted, "fUnarmoredBase2"),
        new(MorrowindActorNoteKind.GameSettingDefaulted, "iBaseArmorSkill"),
        new(MorrowindActorNoteKind.GameSettingDefaulted, "iBootsWeight"),
        new(MorrowindActorNoteKind.GameSettingDefaulted, "iCuirassWeight")
    ];

    private static readonly MorrowindActorNote[] BeastHelmetNotes =
    [
        new(MorrowindActorNoteKind.BeastCannotWear, "closed helmet"),
        new(MorrowindActorNoteKind.BeastCannotWear, "shoes")
    ];

    private static readonly MorrowindActorNote[] ThreeShirtsNotes =
    [
        new(MorrowindActorNoteKind.NotChosenByAutoEquip, "B"),
        new(MorrowindActorNoteKind.EvictedByLaterItem, "A by C")
    ];

    private static readonly MorrowindActorNote[] TwoShirtsNotes =
    [
        new(MorrowindActorNoteKind.NotChosenByAutoEquip, "B")
    ];

    private static readonly MorrowindActorNote[] MediumNotChosen =
    [
        new(MorrowindActorNoteKind.NotChosenByAutoEquip, "medium cuirass")
    ];

    private static readonly MorrowindActorNote[] BothNotChosen =
    [
        new(MorrowindActorNoteKind.NotChosenByAutoEquip, "light cuirass"),
        new(MorrowindActorNoteKind.NotChosenByAutoEquip, "medium cuirass")
    ];

    private static readonly string[] SecondCuirass = ["second cuirass"];

    private static readonly MorrowindActorNote[] FirstBySecond =
    [
        new(MorrowindActorNoteKind.EvictedByLaterItem, "first cuirass by second cuirass")
    ];

    private static readonly MorrowindActorNote[] ShoesByBoots =
    [
        new(MorrowindActorNoteKind.EvictedByLaterItem, "shoes by boots")
    ];

    private static readonly MorrowindActorNote[] BootsByShoes =
    [
        new(MorrowindActorNoteKind.EvictedByLaterItem, "boots by shoes")
    ];

    private static readonly MorrowindActorNote[] HelmetNotes =
    [
        new(MorrowindActorNoteKind.HairRemovedByHelmet, "closed helmet")
    ];

    private static readonly MorrowindActorNote[] WristRefusedNotes =
    [
        new(MorrowindActorNoteKind.PartRefusedByCover, "shirt_w@RightWrist")
    ];

    private static readonly MorrowindActorNote[] GhostGreavesNotes =
    [
        new(MorrowindActorNoteKind.BodyPartNotFound, "ghost greaves@Groin:no such body")
    ];

    private static readonly MorrowindActorNote[] LongGreavesNotes =
    [
        new(MorrowindActorNoteKind.PartBeyondSeventhIgnored, "long greaves@LeftUpperLeg")
    ];

    private static readonly MorrowindActorNote[] NotDrawnNotes =
    [
        new(MorrowindActorNoteKind.LeveledListNotRolled, "random helmet"),
        new(MorrowindActorNoteKind.WeaponNotDrawnAtRest, "sword"),
        new(MorrowindActorNoteKind.LightNotEquippedByRecordWalk, "torch")
    ];

    private static readonly MorrowindActorNote[] TorchNotes =
    [
        new(MorrowindActorNoteKind.LightNotEquippedByRecordWalk, "torch")
    ];

    /// <summary>
    ///     A man of a race without a tail and no items: head and hair from BNAM and KNAM, and the 19 skin rows the
    ///     race has; the tail row finds no part and leaves its slot empty, without a refusal. Chest, hands and feet
    ///     carry the shared "Skins" model. The skeleton files are the x file, then base_anim.nif; the race scale is
    ///     the fixture's 1.0 floats with the male offsets. Near misses: the ".1st" hand chosen (it is the later
    ///     FormID); MW-ACTORS-PLAN's EndsWith(".1st") filter (it keeps "b_n_dark elf_m_hand.1st_b", the latest hand,
    ///     which would then fill both hand slots); the skin taken by BODY part number as the slot (part 5, the hand,
    ///     would fill slot 5, the skirt).
    /// </summary>
    [Fact]
    public void UnarmoredDunmerTakesRaceSkinHeadAndHair()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair);

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(@"meshes\base_anim.nif", plan.SkeletonPath);
        Assert.Equal(BaseAnimFiles, plan.SkeletonFiles);
        Assert.Equal(new MorrowindRaceScale(1f, 1f, 128, 120), plan.RaceScale);
        Assert.Equal(UnarmoredSlots, plan.Parts.Select(part => part.Slot));
        Assert.Equal(DarkElfMaleHead, Part(plan, MorrowindPartSlot.Head).BodyPartId);
        Assert.Equal(MorrowindPartSource.Hair, Part(plan, MorrowindPartSlot.Hair).Source);
        Assert.Equal("b_n_dark elf_m_hand", Part(plan, MorrowindPartSlot.RightHand).BodyPartId);
        Assert.Equal("b_n_dark elf_m_hand", Part(plan, MorrowindPartSlot.LeftHand).BodyPartId);
        var skins = MorrowindActorComposer.MeshPath(DarkElfMaleSkins);
        Assert.Equal(skins, Part(plan, MorrowindPartSlot.Chest).ModelPath);
        Assert.Equal(skins, Part(plan, MorrowindPartSlot.LeftHand).ModelPath);
        Assert.Equal(skins, Part(plan, MorrowindPartSlot.RightFoot).ModelPath);
        Assert.Equal("Left Hand", Part(plan, MorrowindPartSlot.LeftHand).NodeName);
        Assert.Equal(1, Part(plan, MorrowindPartSlot.LeftHand).Side);
        Assert.Equal("Tri Left Hand", Part(plan, MorrowindPartSlot.LeftHand).ShapeName);
        Assert.All(plan.Parts, part => Assert.Equal(MorrowindPartLayer.Skin, part.Layer));
        Assert.All(plan.Parts.Skip(2), part => Assert.Equal(MorrowindPartSource.RaceSkin, part.Source));
        Assert.Equal(27, plan.Slots.Count);
        var tail = plan.Slots[(int)MorrowindPartSlot.Tail];
        Assert.Null(tail.DrawnLayer);
        Assert.Equal(MorrowindSlotEntryState.Empty, tail.Layers[0].State);
        Assert.Empty(plan.Notes);
    }

    /// <summary>
    ///     Shirt and pants draw on their slots from layer 1; the skin stays in layer 0 beneath (the chest's layer 0
    ///     still holds the skin chest). Near miss: the item replacing the skin entry (one layer per slot).
    /// </summary>
    [Fact]
    public void ShirtAndPantsReplaceSkinOnTheirSlots()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "shirt", "pants");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(UnarmoredSlots, plan.Parts.Select(part => part.Slot));
        AssertItemPart(plan, MorrowindPartSlot.Chest, "c_m_shirt", "shirt", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.RightUpperArm, "c_m_shirt_ua", "shirt", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.LeftUpperArm, "c_m_shirt_ua", "shirt", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.Groin, "c_m_pants_groin", "pants", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.LeftAnkle, "c_m_pants_ankle", "pants", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.RightKnee, "c_m_pants_knee", "pants", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.LeftUpperLeg, "c_m_pants_upper_leg", "pants",
            MorrowindPartSource.Clothing);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.RightHand).Source);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.LeftWrist).Source);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.RightForearm).Source);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.LeftFoot).Source);
        Assert.Equal(@"meshes\c\c_m_shirt.nif", Part(plan, MorrowindPartSlot.Chest).ModelPath);
        var chest = plan.Slots[(int)MorrowindPartSlot.Chest];
        Assert.Equal(MorrowindPartLayer.Clothing, chest.DrawnLayer);
        Assert.Equal("b_n_dark elf_m_chest", chest.Layers[0].BodyPartId);
        Assert.Empty(plan.Notes);
    }

    /// <summary>
    ///     A Dark Elf woman (no female forearm in the fixture) in the shirt: base_anim_female.nif; the forearms take
    ///     the male skin parts; the chest takes the shirt's CNAM; the upper arms take its BNAM (no CNAM). The notes,
    ///     in order: the skin rows 11 and 12, then the shirt's INDX 13 and 14. Near miss: base_anim.nif for a woman
    ///     (MW-ACTORS-PLAN's rule).
    /// </summary>
    [Fact]
    public void FemaleTakesTheFemaleSkeletonAndMaleFallbacks()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("elone", DarkElf, true, DarkElfFemaleHead, DarkElfFemaleHair, null, "shirt");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.True(plan.IsFemale);
        Assert.Equal(@"meshes\base_anim_female.nif", plan.SkeletonPath);
        Assert.Equal(UnarmoredSlots, plan.Parts.Select(part => part.Slot));
        Assert.Equal("b_n_dark elf_m_forearm", Part(plan, MorrowindPartSlot.RightForearm).BodyPartId);
        Assert.Equal("b_n_dark elf_m_forearm", Part(plan, MorrowindPartSlot.LeftForearm).BodyPartId);
        Assert.Equal("b_n_dark elf_f_hand", Part(plan, MorrowindPartSlot.RightHand).BodyPartId);
        AssertItemPart(plan, MorrowindPartSlot.Chest, "c_f_shirt", "shirt", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.RightUpperArm, "c_m_shirt_ua", "shirt", MorrowindPartSource.Clothing);
        Assert.Equal(FemaleShirtNotes, plan.Notes);
    }

    /// <summary>
    ///     Cuirass, boots, then robe (all three worn: one per type). The robe's pre-cover overwrites the cuirass's
    ///     layer-2 chest with Covered and covers groin, forearms, upper arms, knees and upper legs in every layer; its
    ///     chest goes into layer 1 (emptied by the pre-cover); its INDX 17 and 18 name no BODY and cover the ankles
    ///     in layers 1, 0 and 2 (over the boots). Drawn: head, hair, neck, the robe's chest, hands and wrists (skin),
    ///     feet (boots): 10 parts. The full notes are pinned here once: the assumed skills, then the six settings
    ///     read with their defaults, ordinal order (fMedMaxMod is never read: weight 1 is light). Near miss: the
    ///     MW-ACTORS-PLAN rank rule (19 parts: the skin kept on groin, arms and knees).
    /// </summary>
    [Fact]
    public void RobePreCoverBaresWhatItsPartsDoNotName()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("monk", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "cuirass", "boots", "robe");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(MonkEquipment, plan.Equipment.Select(item => item.ItemId));
        Assert.Equal(MonkSlots, plan.Parts.Select(part => part.Slot));
        AssertItemPart(plan, MorrowindPartSlot.Chest, "c_m_robe", "robe", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.RightFoot, "a_m_boot_foot", "boots", MorrowindPartSource.Armor);
        AssertItemPart(plan, MorrowindPartSlot.LeftFoot, "a_m_boot_foot", "boots", MorrowindPartSource.Armor);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.RightWrist).Source);
        Assert.Equal(MorrowindSlotEntryState.Covered,
            plan.Slots[(int)MorrowindPartSlot.Chest].Layers[(int)MorrowindPartLayer.Armor].State);
        Assert.Null(plan.Slots[(int)MorrowindPartSlot.RightAnkle].DrawnLayer);
        Assert.Empty(ItemNotes(plan));
        Assert.Equal(MonkNotes, plan.Notes);
    }

    /// <summary>
    ///     A shirt and a cuirass, in either stored order: the chest draws the cuirass from layer 2 with the shirt in
    ///     layer 1 beneath; the shirt keeps the upper arms. Near miss: the first stored item winning (the shirt's
    ///     chest in the first order).
    /// </summary>
    [Fact]
    public void ArmorLayerWinsTheChestWhateverTheOrder()
    {
        var fixtures = Standard();
        var shirtFirst = fixtures.Npc("a", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "shirt", "cuirass");
        var cuirassFirst = fixtures.Npc("b", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "cuirass", "shirt");
        var records = fixtures.Build();

        foreach (var npc in new[] { shirtFirst, cuirassFirst })
        {
            var plan = MorrowindActorComposer.Compose(records, npc);

            AssertItemPart(plan, MorrowindPartSlot.Chest, "a_m_cuirass", "cuirass", MorrowindPartSource.Armor);
            Assert.Equal(MorrowindPartLayer.Armor, Part(plan, MorrowindPartSlot.Chest).Layer);
            Assert.Equal("c_m_shirt", plan.Slots[(int)MorrowindPartSlot.Chest].Layers[1].BodyPartId);
            AssertItemPart(plan, MorrowindPartSlot.RightUpperArm, "c_m_shirt_ua", "shirt",
                MorrowindPartSource.Clothing);
            Assert.Empty(ItemNotes(plan));
        }
    }

    /// <summary>
    ///     An Argonian man whose MODL names base_animKnA.nif: that skeleton, a tail from the race skin, the boots
    ///     refused (their INDX 15 and 16) with a note and the feet left skin: 22 parts. The same man without a MODL
    ///     takes base_animKnA.nif by the race's beast flag. Near miss: base_anim.nif for an empty MODL
    ///     (MW-ACTORS-PLAN's rule).
    /// </summary>
    [Fact]
    public void BeastSkeletonWithoutModelIsKnA()
    {
        var fixtures = Standard();
        var huleeya = fixtures.Npc("huleeya", Argonian, false, ArgonianMaleHead, ArgonianMaleHair, "base_animKnA.nif",
            "boots");
        var plain = fixtures.Npc("plain", Argonian, false, ArgonianMaleHead, ArgonianMaleHair);
        var records = fixtures.Build();

        var plan = MorrowindActorComposer.Compose(records, huleeya);
        var plainPlan = MorrowindActorComposer.Compose(records, plain);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.True(plan.IsBeast);
        Assert.Equal(@"meshes\base_animKnA.nif", plan.SkeletonPath);
        var tail = Part(plan, MorrowindPartSlot.Tail);
        Assert.Equal("b_n_argonian_m_tail", tail.BodyPartId);
        Assert.Equal("Tail", tail.NodeName);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.RightFoot).Source);
        Assert.Equal(22, plan.Parts.Count);
        var note = Assert.Single(plan.Notes);
        Assert.Equal(new MorrowindActorNote(MorrowindActorNoteKind.BeastCannotWear, "boots"), note);
        Assert.Equal(@"meshes\base_animKnA.nif", plainPlan.SkeletonPath);
    }

    /// <summary>
    ///     An Argonian with, in order, a closed helmet (ARMO 0, INDX 0), an open helmet (ARMO 0, INDX 1), shoes (CLOT
    ///     1, INDX 15 and 16) and wraps (ARMO 5, INDX 17 and 18). The closed helmet and the shoes are refused by
    ///     their INDX; no ARMO 0 is equipped when the open helmet is rated, so it is worn; the wraps are worn though
    ///     they are boots by type. Drawn: the open helmet on the hair slot (layer 2), the BNAM head, the wraps on the
    ///     ankles, the skin feet. Near miss: the refusal by item type (MW-ACTORS-PLAN: the wraps refused, the closed
    ///     helmet worn).
    /// </summary>
    [Fact]
    public void BeastRefusalsAreByIndx()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("closed helmet", 0, 1f, 5, (0, "a_m_helmet", null));
        fixtures.ArmorItem("open helmet", 0, 1f, 5, (1, "a_m_open_helm", null));
        fixtures.ArmorItem("wraps", 5, 1f, 5, (17, "a_m_boot_ankle", null), (18, "a_m_boot_ankle", null));
        var npc = fixtures.Npc("beast", Argonian, false, ArgonianMaleHead, ArgonianMaleHair, null,
            "closed helmet", "open helmet", "shoes", "wraps");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(BeastHelmetNotes, ItemNotes(plan));
        Assert.Equal(OpenHelmetAndWraps, plan.Equipment.Select(item => item.ItemId));
        AssertItemPart(plan, MorrowindPartSlot.Hair, "a_m_open_helm", "open helmet", MorrowindPartSource.Armor);
        Assert.Equal(MorrowindPartLayer.Armor, Part(plan, MorrowindPartSlot.Hair).Layer);
        Assert.Equal(ArgonianMaleHead, Part(plan, MorrowindPartSlot.Head).BodyPartId);
        Assert.Equal(MorrowindPartLayer.Skin, Part(plan, MorrowindPartSlot.Head).Layer);
        AssertItemPart(plan, MorrowindPartSlot.RightAnkle, "a_m_boot_ankle", "wraps", MorrowindPartSource.Armor);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.RightFoot).Source);
    }

    /// <summary>
    ///     Three shirts of type 2, values 5, 5 and 6, in that order: A is equipped, B (5, not above 5) is not chosen,
    ///     C (6) is and evicts A. A second NPC with A and B keeps A. Near misses: `>=` (B would evict A), the last
    ///     stored item winning.
    /// </summary>
    [Fact]
    public void ClothingValueStrictlyGreater()
    {
        var fixtures = Standard();
        fixtures.ClothingItem("A", 2, 5, (3, "c_m_shirt", null));
        fixtures.ClothingItem("B", 2, 5, (3, "c_m_shirt", null));
        fixtures.ClothingItem("C", 2, 6, (3, "c_m_shirt", null));
        var three = fixtures.Npc("three", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "A", "B", "C");
        var two = fixtures.Npc("two", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "A", "B");
        var records = fixtures.Build();

        var threePlan = MorrowindActorComposer.Compose(records, three);
        var twoPlan = MorrowindActorComposer.Compose(records, two);

        Assert.Equal(ShirtC, threePlan.Equipment.Select(item => item.ItemId));
        Assert.Equal(ThreeShirtsNotes, threePlan.Notes);
        Assert.Equal(ShirtA, twoPlan.Equipment.Select(item => item.ItemId));
        Assert.Equal(TwoShirtsNotes, twoPlan.Notes);
    }

    /// <summary>
    ///     GMST iCuirassWeight 30, fLightMaxMod 0.6, fMedMaxMod 0.9, iBaseArmorSkill 30, fUnarmoredBase1 0.1,
    ///     fUnarmoredBase2 0.065. The light cuirass (weight 18, AR 30): 18 &lt;= 30 x 0.6 + 0.0005, so r = 30 x 30 /
    ///     30 = 30, above 0 and above the floor 0: worn. The medium cuirass (weight 20, AR 40): above 18.0005, at most
    ///     27.0005, so r = 40 x 15 / 30 = 20, not above 30: not chosen. A second NPC with Unarmored 100: floor =
    ///     (100 x 0.1) x (100 x 0.065), about 65: neither 30 nor 20 is above it, the chest stays skin. No setting
    ///     takes its default. Near misses: AR alone (the medium cuirass, AR 40, would win); no floor (the second NPC
    ///     would wear the light cuirass).
    /// </summary>
    [Fact]
    public void ArmorRatingUsesClassSkillAndFloor()
    {
        var fixtures = Standard();
        fixtures.GameSetting("iCuirassWeight", 30);
        fixtures.GameSetting("fLightMaxMod", 0.6f);
        fixtures.GameSetting("fMedMaxMod", 0.9f);
        fixtures.GameSetting("iBaseArmorSkill", 30);
        fixtures.GameSetting("fUnarmoredBase1", 0.1f);
        fixtures.GameSetting("fUnarmoredBase2", 0.065f);
        fixtures.ArmorItem("light cuirass", 1, 18f, 30, (3, "a_m_cuirass", null));
        fixtures.ArmorItem("medium cuirass", 1, 20f, 40, (3, "a_m_cuirass", null));
        var trained = fixtures.NpcWithSkills("trained", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, 30, 15, 5,
            0, "light cuirass", "medium cuirass");
        var unarmored = fixtures.NpcWithSkills("unarmored", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, 30, 15,
            5, 100, "light cuirass", "medium cuirass");
        var records = fixtures.Build();

        var trainedPlan = MorrowindActorComposer.Compose(records, trained);
        var unarmoredPlan = MorrowindActorComposer.Compose(records, unarmored);

        Assert.Equal(LightCuirass, trainedPlan.Equipment.Select(item => item.ItemId));
        Assert.Equal(MediumNotChosen, trainedPlan.Notes);
        AssertItemPart(trainedPlan, MorrowindPartSlot.Chest, "a_m_cuirass", "light cuirass",
            MorrowindPartSource.Armor);
        Assert.Empty(unarmoredPlan.Equipment);
        Assert.Equal(BothNotChosen, unarmoredPlan.Notes);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(unarmoredPlan, MorrowindPartSlot.Chest).Source);
    }

    /// <summary>
    ///     Pins an INFERRED rounding (design 4.1.6), not a read rule: two light cuirasses of AR 1 (weight 1, light
    ///     under the default bounds), Light Armor 1, Unarmored 0, iBaseArmorSkill 30 (default). The held cuirass's
    ///     rating is recomputed unrounded, 1 / 30 = 0.0333333333; the candidate's is rounded to float, 0.0333333351,
    ///     which is strictly above it, so the later cuirass is equipped and evicts the earlier: the exact tie does not
    ///     keep the earlier item here. No retail NPC meets this case (measured by the review's rv_check.py). Near
    ///     miss: both ratings compared in double (or both in float), which keeps the earlier cuirass.
    /// </summary>
    [Fact]
    public void AnExactArmorTieLiftedByFloatRoundingTakesTheLaterItem()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("first cuirass", 1, 1f, 1, (3, "a_m_cuirass", null));
        fixtures.ArmorItem("second cuirass", 1, 1f, 1, (3, "a_m_cuirass", null));
        var npc = fixtures.NpcWithSkills("tied", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, 1, 0, 0, 0,
            "first cuirass", "second cuirass");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(SecondCuirass, plan.Equipment.Select(item => item.ItemId));
        Assert.Equal(FirstBySecond, ItemNotes(plan));
        Assert.Equal("second cuirass", Part(plan, MorrowindPartSlot.Chest).ItemId);
    }

    /// <summary>
    ///     Shoes then boots: the boots evict the shoes (ARMO 5 removes CLOT 1) and draw on feet and ankles. Boots
    ///     then shoes: the shoes evict the boots (CLOT 1 removes ARMO 5); the ankles stay skin. Near misses: both
    ///     kept (MW-ACTORS-PLAN), the earlier item kept.
    /// </summary>
    [Fact]
    public void EvictionsBetweenKinds()
    {
        var fixtures = Standard();
        var shoesFirst = fixtures.Npc("a", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "shoes", "boots");
        var bootsFirst = fixtures.Npc("b", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "boots", "shoes");
        var records = fixtures.Build();

        var bootsPlan = MorrowindActorComposer.Compose(records, shoesFirst);
        var shoesPlan = MorrowindActorComposer.Compose(records, bootsFirst);

        Assert.Equal(Boots, bootsPlan.Equipment.Select(item => item.ItemId));
        Assert.Equal(ShoesByBoots, ItemNotes(bootsPlan));
        Assert.Equal("a_m_boot_foot", Part(bootsPlan, MorrowindPartSlot.RightFoot).BodyPartId);
        Assert.Equal("a_m_boot_ankle", Part(bootsPlan, MorrowindPartSlot.RightAnkle).BodyPartId);
        Assert.Equal(Shoes, shoesPlan.Equipment.Select(item => item.ItemId));
        Assert.Equal(BootsByShoes, ItemNotes(shoesPlan));
        Assert.Equal("c_m_shoes", Part(shoesPlan, MorrowindPartSlot.RightFoot).BodyPartId);
        Assert.Equal(MorrowindPartSource.RaceSkin, Part(shoesPlan, MorrowindPartSlot.RightAnkle).Source);
    }

    /// <summary>
    ///     Robe, skirt (CLOT 7, INDX 5) and shirt in that order: the equipment is shirt, skirt, robe; the robe,
    ///     placed last, empties the shirt's layer-1 chest and takes it, and its pre-cover covers the skirt's slot in
    ///     layer 1 over the skirt's part; the groin draws nothing. Near miss: the stored order (the shirt, placed
    ///     after the robe, would take the chest).
    /// </summary>
    [Fact]
    public void SkirtThenRobeLast()
    {
        var fixtures = Standard();
        fixtures.ClothingItem("skirt", 7, 1, (5, "c_skirt", null));
        var npc = fixtures.Npc("dancer", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "robe", "skirt", "shirt");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(ShirtSkirtRobe, plan.Equipment.Select(item => item.ItemId));
        AssertItemPart(plan, MorrowindPartSlot.Chest, "c_m_robe", "robe", MorrowindPartSource.Clothing);
        var skirt = plan.Slots[(int)MorrowindPartSlot.Skirt];
        Assert.Equal(MorrowindSlotEntryState.Covered, skirt.Layers[(int)MorrowindPartLayer.Clothing].State);
        Assert.Null(skirt.DrawnLayer);
        Assert.Null(plan.Slots[(int)MorrowindPartSlot.Groin].DrawnLayer);
    }

    /// <summary>
    ///     A closed helmet (ARMO, INDX 0) empties the hair slot in layer 0 and says so; the head draws the helmet.
    ///     A hood (CLOT 2, INDX 0) does not: the head draws the hood from layer 1 and the KNAM hair stays. Near miss:
    ///     the hair kept under the helmet (MW-ACTORS-PLAN).
    /// </summary>
    [Fact]
    public void HelmetRemovesHairHoodDoesNot()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("closed helmet", 0, 1f, 5, (0, "a_m_helmet", null));
        fixtures.ClothingItem("hood", 2, 1, (0, "c_m_hood", null));
        var helmeted = fixtures.Npc("helmeted", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "closed helmet");
        var hooded = fixtures.Npc("hooded", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "hood");
        var records = fixtures.Build();

        var helmetPlan = MorrowindActorComposer.Compose(records, helmeted);
        var hoodPlan = MorrowindActorComposer.Compose(records, hooded);

        AssertItemPart(helmetPlan, MorrowindPartSlot.Head, "a_m_helmet", "closed helmet", MorrowindPartSource.Armor);
        var hair = helmetPlan.Slots[(int)MorrowindPartSlot.Hair];
        Assert.All(hair.Layers, entry => Assert.Equal(MorrowindSlotEntryState.Empty, entry.State));
        Assert.Null(hair.DrawnLayer);
        Assert.Equal(HelmetNotes, ItemNotes(helmetPlan));
        AssertItemPart(hoodPlan, MorrowindPartSlot.Head, "c_m_hood", "hood", MorrowindPartSource.Clothing);
        Assert.Equal(MorrowindPartLayer.Clothing, Part(hoodPlan, MorrowindPartSlot.Head).Layer);
        Assert.Equal(DarkElfMaleHair, Part(hoodPlan, MorrowindPartSlot.Hair).BodyPartId);
        Assert.Equal(MorrowindPartLayer.Skin, Part(hoodPlan, MorrowindPartSlot.Hair).Layer);
    }

    /// <summary>
    ///     A gauntlet (ARMO 7: INDX 6 a_m_gauntlet, INDX 8 without a BODY) and shirt_w (CLOT 2: INDX 8). Gauntlet
    ///     first: its empty wrist covers layers 2, 1 and 0, so the shirt's wrist is refused (a note) and the wrist
    ///     draws nothing. Shirt first: the gauntlet's cover overwrites the shirt's wrist in layer 1, without a note.
    ///     Near miss: a cover that hides only the lower layers (the shirt's wrist drawn).
    /// </summary>
    [Fact]
    public void CoverRefusesALaterPartAndOverwritesAnEarlierOne()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("gauntlet", 7, 1f, 5, (6, "a_m_gauntlet", null), (8, null, null));
        fixtures.ClothingItem("shirt_w", 2, 1, (8, "c_m_shirt_w", null));
        var gauntletFirst = fixtures.Npc("a", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "gauntlet", "shirt_w");
        var shirtFirst = fixtures.Npc("b", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "shirt_w", "gauntlet");
        var records = fixtures.Build();

        var refused = MorrowindActorComposer.Compose(records, gauntletFirst);
        var overwritten = MorrowindActorComposer.Compose(records, shirtFirst);

        AssertItemPart(refused, MorrowindPartSlot.RightHand, "a_m_gauntlet", "gauntlet", MorrowindPartSource.Armor);
        Assert.Null(refused.Slots[(int)MorrowindPartSlot.RightWrist].DrawnLayer);
        Assert.Equal(WristRefusedNotes, ItemNotes(refused));
        var wrist = overwritten.Slots[(int)MorrowindPartSlot.RightWrist];
        Assert.Null(wrist.DrawnLayer);
        Assert.Equal(MorrowindSlotEntryState.Covered, wrist.Layers[(int)MorrowindPartLayer.Clothing].State);
        Assert.Empty(ItemNotes(overwritten));
    }

    /// <summary>
    ///     Without the Dark Elf man's ankle the actor still composes: 19 parts, the ankles empty. Near miss: a
    ///     refusal (MW-ACTORS-PLAN's RaceSkinPartNotFound).
    /// </summary>
    [Fact]
    public void MissingSkinPartLeavesTheSlotEmpty()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair);

        var plan = MorrowindActorComposer.Compose(fixtures.Build("b_n_dark elf_m_ankle"), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(19, plan.Parts.Count);
        Assert.DoesNotContain(plan.Parts, part => part.Slot is MorrowindPartSlot.RightAnkle or
            MorrowindPartSlot.LeftAnkle);
    }

    /// <summary>
    ///     A man of a race that has only a woman's tail composes with 21 parts and an empty tail slot (a man never
    ///     takes a woman's part). Near miss: MW-ACTORS-PLAN's refusal.
    /// </summary>
    [Fact]
    public void AManOfARaceWithOnlyAFemaleTailComposes()
    {
        var fixtures = Standard();
        fixtures.AddRaceWithFemaleTailOnly("Tailed Folk", "tailed folk");
        var npc = fixtures.Npc("tailed man", "Tailed Folk", false, DarkElfMaleHead, DarkElfMaleHair);

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(21, plan.Parts.Count);
        Assert.Null(plan.Slots[(int)MorrowindPartSlot.Tail].DrawnLayer);
    }

    /// <summary>
    ///     An Argonian woman (the fixture's Argonian has a man's tail and no woman's parts at all) takes the man's
    ///     tail and says so for "Tail" (read, A R4.4); the fixture's Argonian head and hair are the man's (the
    ///     composer does not check a head's sex). Near miss: no tail and no note.
    /// </summary>
    [Fact]
    public void ABeastWomanWithoutAFemaleTailTakesTheMaleTail()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("shotherra", Argonian, true, ArgonianMaleHead, ArgonianMaleHair, "base_animKnA.nif");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        var tail = Part(plan, MorrowindPartSlot.Tail);
        Assert.Equal("b_n_argonian_m_tail", tail.BodyPartId);
        Assert.Equal(MorrowindPartSource.RaceSkin, tail.Source);
        Assert.Contains(new MorrowindActorNote(MorrowindActorNoteKind.FemalePartFromMale, "Tail"), plan.Notes);
    }

    /// <summary>
    ///     Greaves (ARMO 4) whose INDX 4 BNAM names no BODY: the groin is covered in layers 2, 1 and 0 and draws
    ///     nothing, with a note. Near misses: MW-ACTORS-PLAN's ItemBodyPartNotFound refusal; the part ignored (the
    ///     skin groin drawn).
    /// </summary>
    [Fact]
    public void AnItemPartNamingNoBodyCovers()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("ghost greaves", 4, 1f, 5, (4, "no such body", null));
        var npc = fixtures.Npc("ghost", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "ghost greaves");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        var groin = plan.Slots[(int)MorrowindPartSlot.Groin];
        Assert.Null(groin.DrawnLayer);
        Assert.All(groin.Layers, entry => Assert.Equal(MorrowindSlotEntryState.Covered, entry.State));
        Assert.Equal(GhostGreavesNotes, ItemNotes(plan));
    }

    /// <summary>
    ///     Greaves with eight parts, INDX 15 to 22, each a_m_boot_foot: the first seven are placed (15 to 21); the
    ///     eighth (22, the left upper leg) is ignored with a note and that slot draws its skin. Near miss: all parts
    ///     placed.
    /// </summary>
    [Fact]
    public void OnlyTheFirstSevenParts()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("long greaves", 4, 1f, 5,
            (15, "a_m_boot_foot", null),
            (16, "a_m_boot_foot", null),
            (17, "a_m_boot_foot", null),
            (18, "a_m_boot_foot", null),
            (19, "a_m_boot_foot", null),
            (20, "a_m_boot_foot", null),
            (21, "a_m_boot_foot", null),
            (22, "a_m_boot_foot", null));
        var npc = fixtures.Npc("long", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "long greaves");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindPartSource.RaceSkin, Part(plan, MorrowindPartSlot.LeftUpperLeg).Source);
        Assert.Equal(MorrowindPartSource.Armor, Part(plan, MorrowindPartSlot.RightUpperLeg).Source);
        Assert.Equal(LongGreavesNotes, ItemNotes(plan));
    }

    /// <summary>
    ///     A leveled list, a weapon and a light are notes, not parts; an id no item type defines is silent. Near
    ///     miss: MW-ACTORS-PLAN's note kinds.
    /// </summary>
    [Fact]
    public void LeveledWeaponAndLightAreNotesNotParts()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("guard", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "random helmet", "sword", "torch", "an unknown ingredient");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(UnarmoredSlots, plan.Parts.Select(part => part.Slot));
        Assert.Equal(NotDrawnNotes, plan.Notes);
    }

    /// <summary>
    ///     A shield (ARMO 8, INDX 10, a BODY of part 6) and a torch: the record walk equips no light, so the shield
    ///     slot draws the shield, whose skinned shape is "Tri Right Wrist" (the BODY's part name, the Shield Bone's
    ///     side 0). Near miss: the light drawn over the shield.
    /// </summary>
    [Fact]
    public void ShieldStaysWhenATorchIsCarried()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("shield", 8, 1f, 5, (10, "a_m_shield", null));
        var npc = fixtures.Npc("guard", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null, "shield", "torch");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        var shield = Part(plan, MorrowindPartSlot.Shield);
        Assert.Equal("a_m_shield", shield.BodyPartId);
        Assert.Equal(MorrowindPartLayer.Armor, shield.Layer);
        Assert.Equal("Tri Right Wrist", shield.ShapeName);
        Assert.Equal(TorchNotes, ItemNotes(plan));
    }

    /// <summary>
    ///     <see cref="MorrowindActorComposer.PlaceEquipment" /> with hand-built lists (owner decision O4 (b) would
    ///     equip a light): a light written after the shield replaces it (the unconditional writer); a shield placed
    ///     after the light replaces it (the part writer drops only on Covered). Near miss: "the light always wins".
    /// </summary>
    [Fact]
    public void ALaterWriterWinsSlotTen()
    {
        var fixtures = Standard();
        fixtures.ArmorItem("shield", 8, 1f, 5, (10, "a_m_shield", null));
        var records = fixtures.Build();
        var ids = Tes3IdIndex.For(records);
        var index = MorrowindRaceSkinIndex.For(records);
        var shield = new MorrowindEquippedItem("shield", ids.Resolve("shield", ["ARMO"]).FormId.GetValueOrDefault(),
            MorrowindEquipmentKind.Armor, 8);
        var torch = new MorrowindEquippedItem("torch", ids.Resolve("torch", ["LIGH"]).FormId.GetValueOrDefault(),
            MorrowindEquipmentKind.Light, -1);
        var lightLast = new MorrowindSlotLayers();
        var shieldLast = new MorrowindSlotLayers();

        MorrowindActorComposer.PlaceEquipment(lightLast, [shield, torch], false, ids, index, []);
        MorrowindActorComposer.PlaceEquipment(shieldLast, [torch, shield], false, ids, index, []);

        var light = lightLast.Get(MorrowindPartLayer.Armor, MorrowindPartSlot.Shield);
        Assert.Equal(MorrowindSlotEntryState.Light, light.State);
        Assert.Equal("torch", light.ItemId);
        var part = shieldLast.Get(MorrowindPartLayer.Armor, MorrowindPartSlot.Shield);
        Assert.Equal(MorrowindSlotEntryState.BodyPart, part.State);
        Assert.Equal("a_m_shield", part.BodyPartId);
    }

    /// <summary>
    ///     A woman whose MODL is "BASE_ANIM.NIF" takes base_anim_female.nif (the stored name is cleared); a MODL of
    ///     another file is kept; the x file is "meshes\" + the path with "x" after its last backslash. Near miss: the
    ///     stored name used as it is.
    /// </summary>
    [Fact]
    public void StoredSkeletonNamesAreCleared()
    {
        var fixtures = Standard();
        var cleared = fixtures.Npc("cleared", DarkElf, true, DarkElfFemaleHead, DarkElfFemaleHair, "BASE_ANIM.NIF");
        var kept = fixtures.Npc("kept", DarkElf, true, DarkElfFemaleHead, DarkElfFemaleHair, "anim_dancinggirl.nif");
        var records = fixtures.Build();

        Assert.Equal(@"meshes\base_anim_female.nif", MorrowindActorComposer.Compose(records, cleared).SkeletonPath);
        Assert.Equal(@"meshes\anim_dancinggirl.nif", MorrowindActorComposer.Compose(records, kept).SkeletonPath);
        Assert.Equal(@"meshes\r\xfoo.nif", MorrowindActorComposer.XMeshPath(@"r\foo.nif"));
    }

    /// <summary>
    ///     A race with heights 1.02 (man) and 0.95 (woman) and weights 1.1 and 0.9: a man's scale is width 1.1,
    ///     height 1.02 at +128 and +120; a woman's 0.9 and 0.95 at +132 and +124. Near misses: width and height
    ///     swapped, or the sexes swapped.
    /// </summary>
    [Fact]
    public void RaceScaleBySex()
    {
        var fixtures = Standard();
        fixtures.RaceScaled("Scaled", 1, 1.02f, 0.95f, 1.1f, 0.9f);
        var man = fixtures.Npc("man", "Scaled", false, DarkElfMaleHead, DarkElfMaleHair);
        var woman = fixtures.Npc("woman", "Scaled", true, DarkElfFemaleHead, DarkElfFemaleHair);
        var records = fixtures.Build();

        Assert.Equal(new MorrowindRaceScale(1.1f, 1.02f, 128, 120),
            MorrowindActorComposer.Compose(records, man).RaceScale);
        Assert.Equal(new MorrowindRaceScale(0.9f, 0.95f, 132, 124),
            MorrowindActorComposer.Compose(records, woman).RaceScale);
    }

    /// <summary>
    ///     A creature is its MODL, the x file first; its weapon is a note. Near misses: the creature sent through the
    ///     race path (it has no RNAM: a RaceNotFound refusal); the plain file alone, which the Xbox discs lack.
    /// </summary>
    [Fact]
    public void CreatureIsItsModel()
    {
        var fixtures = Standard();
        var crab = fixtures.Creature("mudcrab", @"r\Mudcrab.NIF", "sword");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), crab);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.True(plan.IsCreature);
        Assert.Equal(@"meshes\r\Mudcrab.NIF", plan.SkeletonPath);
        Assert.Equal([@"meshes\r\xMudcrab.NIF", @"meshes\r\Mudcrab.NIF"], plan.SkeletonFiles);
        Assert.Empty(plan.Parts);
        Assert.Empty(plan.Slots);
        Assert.Equal(new MorrowindActorNote(MorrowindActorNoteKind.CreatureEquipmentNotDrawn, "sword"),
            Assert.Single(plan.Notes));
    }

    /// <summary>
    ///     Two definitions of one NAME id (the expansion's stamped FormID is higher): the later one is the actor.
    ///     A "0x" FormID names the record itself; an id nothing defines resolves to null. Near miss: the first
    ///     definition winning.
    /// </summary>
    [Fact]
    public void OverriddenIdTakesTheLastPlugin()
    {
        var fixtures = Standard();
        fixtures.NpcAt(0x00000005, "fargoth", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null);
        fixtures.NpcAt(0x01000003, "fargoth", DarkElf, false, DarkElfMaleHead, DarkElfMaleOtherHair, null);
        var records = fixtures.Build();

        var actor = MorrowindActorComposer.ResolveActor(records, "FARGOTH");

        Assert.Equal(0x01000003u, actor);
        Assert.Equal(DarkElfMaleOtherHair,
            Part(MorrowindActorComposer.Compose(records, 0x01000003), MorrowindPartSlot.Hair).BodyPartId);
        Assert.Equal(0x00000005u, MorrowindActorComposer.ResolveActor(records, "0x00000005"));
        Assert.Null(MorrowindActorComposer.ResolveActor(records, "nobody"));
        Assert.Null(MorrowindActorComposer.ResolveActor(records, "0x00000999"));
        Assert.Equal(MorrowindActorRefusal.ActorNotFound, MorrowindActorComposer.Compose(records, 0x999).Refusal);
    }

    /// <summary>The plan's notes without AutoCalculatedSkillsAssumed and GameSettingDefaulted.</summary>
    private static List<MorrowindActorNote> ItemNotes(MorrowindActorPlan plan)
    {
        return
        [
            .. plan.Notes.Where(note => note.Kind is not (MorrowindActorNoteKind.AutoCalculatedSkillsAssumed or
                MorrowindActorNoteKind.GameSettingDefaulted))
        ];
    }

    private static MorrowindPlannedPart Part(MorrowindActorPlan plan, MorrowindPartSlot slot)
    {
        return Assert.Single(plan.Parts, part => part.Slot == slot);
    }

    private static void AssertItemPart(MorrowindActorPlan plan, MorrowindPartSlot slot, string bodyPartId,
        string itemId, MorrowindPartSource source)
    {
        var part = Part(plan, slot);
        Assert.Equal(bodyPartId, part.BodyPartId);
        Assert.Equal(itemId, part.ItemId);
        Assert.Equal(source, part.Source);
    }
}
