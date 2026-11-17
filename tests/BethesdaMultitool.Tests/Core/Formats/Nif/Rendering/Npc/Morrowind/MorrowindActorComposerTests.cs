using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind.MorrowindActorFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The composition of Morrowind actors (<see cref="MorrowindActorComposer" />) over the synthetic records of
///     <see cref="MorrowindActorFixtures" />. Every expected value is worked by hand from the fixture and the rules
///     the composer's comments label; each test names the wrong implementation it catches.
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

    private static readonly MorrowindActorNote[] FemaleShirtNotes =
    [
        new(MorrowindActorNoteKind.FemalePartFromMale, "RightUpperArm, LeftUpperArm"),
        new(MorrowindActorNoteKind.FemalePartFromMale, "RightForearm"),
        new(MorrowindActorNoteKind.FemalePartFromMale, "LeftForearm")
    ];

    private static readonly MorrowindActorNote[] RobeNotes =
    [
        new(MorrowindActorNoteKind.SlotTakenByEarlierItem, "cuirass@Chest"),
        new(MorrowindActorNoteKind.SlotTakenByEarlierItem, "boots@RightAnkle"),
        new(MorrowindActorNoteKind.SlotTakenByEarlierItem, "boots@LeftAnkle"),
        new(MorrowindActorNoteKind.SlotCoveredWithoutPart, "robe@RightAnkle"),
        new(MorrowindActorNoteKind.SlotCoveredWithoutPart, "robe@LeftAnkle")
    ];

    private static readonly MorrowindActorNote[] NotDrawnNotes =
    [
        new(MorrowindActorNoteKind.LeveledListNotChosen, "random helmet"),
        new(MorrowindActorNoteKind.WeaponNotDrawn, "sword"),
        new(MorrowindActorNoteKind.LightNotDrawn, "torch")
    ];

    private static readonly MorrowindActorNote[] ShirtLosesChest =
    [
        new(MorrowindActorNoteKind.SlotTakenByEarlierItem, "shirt@Chest")
    ];

    /// <summary>
    ///     A man of a race without a tail and no items: head and hair from BNAM and KNAM, and the 19 skin rows the
    ///     race has (the tail row is skipped: no Dark Elf tail part). Chest, hands and feet carry the shared "Skins"
    ///     model. Near misses: the ".1st" hand chosen (it is the later FormID); the skin taken by BODY part number
    ///     as the slot (part 5, the hand, would fill slot 5, the skirt).
    /// </summary>
    [Fact]
    public void UnarmoredDunmerTakesRaceSkinHeadAndHair()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair);

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.Equal(MorrowindActorComposer.DefaultSkeletonPath, plan.SkeletonPath);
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
        Assert.All(plan.Parts.Skip(2), part => Assert.Equal(MorrowindPartSource.RaceSkin, part.Source));
        Assert.Empty(plan.Notes);
    }

    /// <summary>
    ///     Shirt and pants take their slots; the rest stays skin. Near miss: the skin drawn under the clothing on the
    ///     same slot (two parts on the chest).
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
        Assert.Empty(plan.Notes);
    }

    /// <summary>
    ///     A Dark Elf woman (no female forearm in the fixture) in the shirt: the forearms take the male skin parts
    ///     and say so; the chest takes the shirt's CNAM; the upper arms take its BNAM (no CNAM) and say so in one
    ///     note. Near misses: a refusal (the actor would be lost where a part exists); a silent swap (no note).
    /// </summary>
    [Fact]
    public void FemaleWithoutFemalePartTakesMaleAndSaysSo()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("elone", DarkElf, true, DarkElfFemaleHead, DarkElfFemaleHair, null, "shirt");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        Assert.True(plan.IsFemale);
        Assert.Equal(UnarmoredSlots, plan.Parts.Select(part => part.Slot));
        Assert.Equal("b_n_dark elf_m_forearm", Part(plan, MorrowindPartSlot.RightForearm).BodyPartId);
        Assert.Equal("b_n_dark elf_m_forearm", Part(plan, MorrowindPartSlot.LeftForearm).BodyPartId);
        Assert.Equal("b_n_dark elf_f_hand", Part(plan, MorrowindPartSlot.RightHand).BodyPartId);
        AssertItemPart(plan, MorrowindPartSlot.Chest, "c_f_shirt", "shirt", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.RightUpperArm, "c_m_shirt_ua", "shirt", MorrowindPartSource.Clothing);
        Assert.Equal(FemaleShirtNotes, plan.Notes);
    }

    /// <summary>
    ///     Cuirass, boots, then robe: the robe (rank 3) takes the chest from the earlier cuirass (rank 2) and the
    ///     ankles from the boots, and covers the ankles with nothing (its INDX 17 and 18 name no BODY); the boots
    ///     keep the feet. Near miss: the stored order deciding (the cuirass, first, would keep the chest).
    /// </summary>
    [Fact]
    public void RobeOutranksCuirassAndCoversAnklesWithNothing()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("monk", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair, null,
            "cuirass", "boots", "robe");

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.None, plan.Refusal);
        AssertItemPart(plan, MorrowindPartSlot.Chest, "c_m_robe", "robe", MorrowindPartSource.Clothing);
        AssertItemPart(plan, MorrowindPartSlot.RightFoot, "a_m_boot_foot", "boots", MorrowindPartSource.Armor);
        AssertItemPart(plan, MorrowindPartSlot.LeftFoot, "a_m_boot_foot", "boots", MorrowindPartSource.Armor);
        Assert.DoesNotContain(plan.Parts, part => part.Slot is MorrowindPartSlot.RightAnkle or
            MorrowindPartSlot.LeftAnkle);
        Assert.Equal(19, plan.Parts.Count);
        Assert.Equal(RobeNotes, plan.Notes);
    }

    /// <summary>
    ///     Armor (rank 2) takes the chest from a shirt (rank 1) whether it is stored before or after it; the shirt
    ///     keeps the upper arms. Near miss: the stored order deciding between ranks.
    /// </summary>
    [Fact]
    public void ArmorOutranksShirtWhateverTheOrder()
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
            AssertItemPart(plan, MorrowindPartSlot.RightUpperArm, "c_m_shirt_ua", "shirt",
                MorrowindPartSource.Clothing);
            Assert.Equal(ShirtLosesChest, plan.Notes);
        }
    }

    /// <summary>
    ///     An Argonian man whose MODL names base_animKnA.nif: that skeleton, a tail from the race skin, the boots
    ///     skipped with a note and the feet left skin. The same man without a MODL takes base_anim.nif. Near miss:
    ///     the beast skeleton chosen by the race's beast flag (the data names it).
    /// </summary>
    [Fact]
    public void BeastSkeletonFromModelAndNoFootwear()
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
        Assert.Equal(MorrowindActorComposer.DefaultSkeletonPath, plainPlan.SkeletonPath);
    }

    /// <summary>
    ///     An Argonian woman (the fixture's Argonian has a man's tail and no woman's parts at all) takes the man's
    ///     tail and says so for "Tail"; the fixture's Argonian head and hair are the man's (the composer does not
    ///     check a head's sex). Near miss: a broad "skip any missing tail", which would leave her without a tail and
    ///     without the note.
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
    ///     A man of a race that has only a woman's tail is refused with "race/14": the tail row is skipped only when
    ///     neither sex has a tail. Near miss: a broad "skip any missing tail", which would compose him.
    /// </summary>
    [Fact]
    public void AManOfARaceWithOnlyAFemaleTailIsRefused()
    {
        var fixtures = Standard();
        fixtures.AddRaceWithFemaleTailOnly("Tailed Folk", "tailed folk");
        var npc = fixtures.Npc("tailed man", "Tailed Folk", false, DarkElfMaleHead, DarkElfMaleHair);

        var plan = MorrowindActorComposer.Compose(fixtures.Build(), npc);

        Assert.Equal(MorrowindActorRefusal.RaceSkinPartNotFound, plan.Refusal);
        Assert.Equal("Tailed Folk/14", plan.RefusalSubject);
    }

    /// <summary>Near miss: a leveled list, weapon or light refusing the actor, or drawn as a part.</summary>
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
    ///     Without the Dark Elf man's ankle the actor is refused with "race/part". Near miss: the ankle silently
    ///     skipped (a gap would be drawn).
    /// </summary>
    [Fact]
    public void MissingSkinPartRefusesWithSubject()
    {
        var fixtures = Standard();
        var npc = fixtures.Npc("braynas", DarkElf, false, DarkElfMaleHead, DarkElfMaleHair);

        var plan = MorrowindActorComposer.Compose(fixtures.Build("b_n_dark elf_m_ankle"), npc);

        Assert.Equal(MorrowindActorRefusal.RaceSkinPartNotFound, plan.Refusal);
        Assert.Equal("Dark Elf/10", plan.RefusalSubject);
    }

    /// <summary>
    ///     A creature is its MODL; its weapon is a note. Near miss: the creature sent through the race path (it has
    ///     no RNAM: a RaceNotFound refusal).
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
        Assert.Empty(plan.Parts);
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
