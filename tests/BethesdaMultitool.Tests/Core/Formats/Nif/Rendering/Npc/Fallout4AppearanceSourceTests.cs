using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class Fallout4AppearanceSourceTests
{
    [Fact]
    public void NpcReadsTwentyByteFlagsAndExplicitSkinOutfit()
    {
        var index = CreateIndex();
        var acbs = new byte[20];
        acbs[0] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(14), 0x101);
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("WNAM", U32(3)), ("DOFT", U32(4)));
        var npc = index.Npcs[1];
        Assert.True(npc.IsFemale);
        Assert.Equal(0x101, npc.TemplateFlags);
        Assert.Equal(2u, npc.RaceFormId);
        Assert.Equal(3u, npc.SkinFormId);
        Assert.Equal(4u, npc.DefaultOutfitFormId);
        Assert.Empty(index.FalloutActorIssues);
    }

    [Fact]
    public void RaceKeepsSexSelectedSkeletonBeforeBodyAndBehaviorSections()
    {
        var index = CreateIndex();
        Read(index, "RACE", 2, ("WNAM", U32(3)), ("MNAM", []), ("ANAM", Text("male.nif")),
            ("FNAM", []), ("ANAM", Text("female.nif")), ("NAM1", []), ("MNAM", []),
            ("MODL", Text("body.nif")), ("NAM3", []), ("FNAM", []), ("MODL", Text("project.hkx")));
        var race = index.Races[2];
        Assert.Equal("male.nif", race.MaleSkeletonModelPath);
        Assert.Equal("female.nif", race.FemaleSkeletonModelPath);
        Assert.Equal(3u, race.SkinFormId);
        Assert.Null(race.MaleUpperBodyPath);
        Assert.Null(race.MaleBehaviorProjectPath);
        Assert.Equal("project.hkx", race.FemaleBehaviorProjectPath);
        Assert.Empty(index.FalloutActorIssues);
    }

    /// <summary>
    ///     The race's behavior project (NAM3) follows the animation sex: the person's sex, flipped by the opposite-gender
    ///     flag (ACBS 0x80000), and always the man's in an ungendered race (DATA offset 88, flag 0x200).
    /// </summary>
    [Theory]
    [InlineData(0u, 0u, "Male")]
    [InlineData(1u, 0u, "Female")]
    [InlineData(0x80001u, 0u, "Male")]
    [InlineData(0x80000u, 0u, "Female")]
    [InlineData(1u, 0x200u, "Male")]
    public void TheBehaviorProjectFollowsTheAnimationSex(uint flags, uint flags2, string project)
    {
        var index = Actor();
        var acbs = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(acbs, flags);
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("WNAM", U32(3)), ("DOFT", U32(4)));
        var data = new byte[128];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(32), 0x2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(88), flags2);
        Read(index, "RACE", 2, ("WNAM", U32(3)), ("DATA", data), ("MNAM", []), ("ANAM", Text("male-skeleton.nif")),
            ("FNAM", []), ("ANAM", Text("female-skeleton.nif")), ("NAM1", []), ("MNAM", []), ("MODL", Text("body.nif")),
            ("NAM3", []), ("MNAM", []), ("MODL", Text(@"Actors\Male\MaleProject.hkx")), ("FNAM", []),
            ("MODL", Text(@"Actors\Female\FemaleProject.hkx")), ("NAM4", U32(5)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal($@"meshes\Actors\{project}\{project}Project.hkx", appearance.BehaviorProjectPath);
    }

    [Fact]
    public void ArmatureUsesThirdPersonSlotsAndPreservesRaceTextureAndPriority()
    {
        var index = CreateIndex();
        var dnam = new byte[12];
        dnam[0] = 3;
        dnam[1] = 10;
        Read(index, "ARMA", 5, ("BOD2", U32(0x00200030)), ("RNAM", U32(2)), ("DNAM", dnam),
            ("MOD2", Text("male.nif")), ("MOD3", Text("female.nif")),
            ("MOD4", Text("first-male.nif")), ("MOD5", Text("first-female.nif")),
            ("MODL", U32(9)), ("NAM0", U32(20)), ("NAM1", U32(21)));
        var addon = index.ArmorAddons[5];
        Assert.Equal("male.nif", addon.MaleModelPath);
        Assert.Equal("female.nif", addon.FemaleModelPath);
        Assert.Equal(0x00200030u, addon.BipedFlags);
        Assert.Equal(new uint[] { 9 }, addon.AdditionalRaceFormIds);
        Assert.Equal(3, addon.MalePriority);
        Assert.Equal(10, addon.FemalePriority);
        Assert.Equal(20u, addon.MaleTextureSetFormId);
        Assert.Equal(21u, addon.FemaleTextureSetFormId);
        Assert.False(addon.FemaleWeightSlider);
        Assert.Empty(index.FalloutActorIssues);
    }

    [Fact]
    public void ArmorRetainsEveryBaseArmatureAndNeverUsesGroundModels()
    {
        var index = CreateIndex();
        Read(index, "ARMO", 3, ("BOD2", U32(0xFFF8)), ("MOD2", Text("ground.nif")),
            ("MOD4", Text("female-ground.nif")), ("INDX", new byte[2]), ("MODL", U32(5)),
            ("INDX", new byte[2]), ("MODL", U32(6)), ("FNAM", new byte[8]));
        var armor = index.Armors[3];
        Assert.Equal(new uint[] { 5, 6 }, armor.AddonFormIds);
        Assert.Equal(new ushort[] { 0, 0 }, armor.AddonIndices);
        Assert.Null(armor.MaleBipedModelPath);
        Assert.Null(armor.FemaleBipedModelPath);
        Assert.Empty(index.FalloutActorIssues);
    }

    [Fact]
    public void UnpairedArmatureRemainsExplicitAndTheArmorKeepsItsOwnIndex()
    {
        var index = CreateIndex();
        var fnam = new byte[8];
        fnam[2] = 1;
        Read(index, "ARMO", 3, ("BOD2", U32(8)), ("MODL", U32(5)), ("FNAM", fnam));
        Assert.Empty(index.Armors[3].AddonFormIds);
        Assert.Equal(1, index.Armors[3].BaseAddonIndex);
        Assert.Contains(index.FalloutActorIssues[3], issue => issue.Contains("paired INDX/MODL", StringComparison.Ordinal));
        Assert.DoesNotContain(index.FalloutActorIssues[3], issue => issue.Contains("nonzero", StringComparison.Ordinal));
    }

    /// <summary>
    ///     An armor of index 2 is worn with its armatures of index 0 and, while none of index 2 fits the race, with those
    ///     of the highest index below it; one of index 3 never goes on (TESObjectARMO::AddToBiped).
    /// </summary>
    [Fact]
    public void AnArmorIsWornWithTheArmaturesOfItsOwnIndex()
    {
        var index = Actor();
        var fnam = new byte[8];
        fnam[2] = 2;
        Read(index, "ARMO", 7, ("BOD2", U32(0xFFF8)), ("INDX", U16(0)), ("MODL", U32(6)), ("INDX", U16(1)),
            ("MODL", U32(8)), ("INDX", U16(3)), ("MODL", U32(9)), ("INDX", U16(2)), ("MODL", U32(10)), ("FNAM", fnam));
        foreach (var (id, slot, race) in new[] { (8u, 0x10u, 2u), (9u, 0x20u, 2u), (10u, 0x40u, 99u) })
        {
            Read(index, "ARMA", id, ("BOD2", U32(slot)), ("RNAM", U32(race)), ("DNAM", new byte[12]),
                ("MOD2", Text($"male-{id}.nif")), ("MOD3", Text($"female-{id}.nif")));
        }
        var below = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(below.SourcePreparationIssues);
        Assert.Equal(new uint[] { 6, 8 }, below.EquippedItems!.Select(static part => part.FalloutArmature!.AddonFormId));
        Read(index, "ARMA", 10, ("BOD2", U32(0x40)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-10.nif")), ("MOD3", Text("female-10.nif")));
        var own = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Equal(new uint[] { 6, 10 }, own.EquippedItems!.Select(static part => part.FalloutArmature!.AddonFormId));
    }

    [Fact]
    public void MaterialSwapIsNotSkyrimAlternateTextureData()
    {
        var index = CreateIndex();
        Read(index, "ARMA", 5, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male.nif")), ("MOD3", Text("female.nif")), ("MO3S", U32(0x1234)));
        Assert.Empty(index.ArmorAddons[5].FemaleAlternateTextures);
        Assert.Equal(0x1234u, index.ArmorAddons[5].FemaleMaterialSwapFormId);
        Assert.Null(index.ArmorAddons[5].MaleMaterialSwapFormId);
        Assert.Empty(index.FalloutActorIssues);
    }

    [Fact]
    public void WornClothesTakeTheMaterialSwapAndPaletteRowOfTheSelectedSex()
    {
        var index = Actor();
        ReadSwappedClothes(index);
        Read(index, "MSWP", 0x50, ("BNAM", Text("clothes/male.bgsm")), ("SNAM", Text("clothes/wrong.bgsm")));
        Read(index, "MSWP", 0x51, ("BNAM", Text("Clothes\\Suit111.BGSM")), ("SNAM", Text("Clothes\\Suit81.BGSM")),
            ("CNAM", U32(BitConverter.SingleToUInt32Bits(0.25f))));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        var clothes = Assert.Single(appearance.EquippedItems!).FalloutArmature!;
        Assert.Equal(0x51u, clothes.MaterialSwapFormId);
        Assert.Equal(@"materials\clothes\suit81.bgsm", clothes.MaterialSwap!.Replace(@"materials\clothes\suit111.bgsm"));
        Assert.Equal(0.25f, clothes.MaterialSwap.ColorRemappingIndex(@"materials\clothes\suit111.bgsm"));
        Assert.Equal(0.75f, clothes.ColorRemappingIndex);
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "material-swap-pairs" &&
            node.Owner is { Signature: "MSWP", LoadOrderFormId: 0x51 });
    }

    [Fact]
    public void TheSetOfAnArmorGoesOverTheSwapOfItsClothesModel()
    {
        var index = Actor();
        ReadSwappedClothes(index);
        Read(index, "MSWP", 0x51, ("BNAM", Text("suit111.bgsm")), ("SNAM", Text("suit81.bgsm")),
            ("BNAM", Text("belt.bgsm")), ("SNAM", Text("belt81.bgsm")));
        Read(index, "MSWP", 0x52, ("BNAM", Text("suit111.bgsm")), ("SNAM", Text("suit75.bgsm")));
        Read(index, "ARMO", 7, ("BOD2", U32(0xFFF8)), ("FNAM", new byte[8]), ("INDX", new byte[2]), ("MODL", U32(6)),
            ("OBTS", Set(isDefault: true, (2, 0x52))));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");

        Assert.Empty(appearance.SourcePreparationIssues);
        var clothes = Assert.Single(appearance.EquippedItems!).FalloutArmature!;
        Assert.Equal([0x52u], clothes.ArmorMaterialSwapFormIds);
        Assert.Equal(@"materials\suit75.bgsm", clothes.MaterialSwap!.Replace(@"materials\suit111.bgsm"));
        Assert.Equal(@"materials\belt81.bgsm", clothes.MaterialSwap.Replace(@"materials\belt.bgsm"));
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "material-swap-pairs" &&
            node.Owner is { Signature: "MSWP", LoadOrderFormId: 0x52 });
    }

    [Fact]
    public void ASetThatIsNotTheDefaultComesFirstAndItsOperationsRunInOrder()
    {
        static IReadOnlyList<uint> Swaps(params byte[][] sets) => Fallout4ArmorSetReader.ReadMaterialSwaps(
            [.. sets.Select(static set => new AnalyzerSubrecordInfo { Signature = "OBTS", Data = set, Offset = 0 })], false);

        Assert.Empty(Swaps());
        Assert.Equal([0x11u], Swaps(Set(true, (2, 0x10)), Set(false, (2, 0x11)), Set(false, (2, 0x12))));
        Assert.Equal([0x12u, 0x13u], Swaps(Set(true, (2, 0x10), (0, 0x11), (2, 0x12), (1, 0x11), (2, 0x13))));
        var variant = Set(true, (2, 0x10));
        variant[12] = 3;
        variant[13] = 0;
        Assert.Empty(Swaps(variant));
        Assert.Empty(Swaps(Set(true, (2, 0x10))[..^1]));
    }

    /// <summary>One object template set (OBTS) with a keyword, a mod and material swap properties.</summary>
    /// <param name="isDefault">Whether the set is marked as the default.</param>
    /// <param name="swaps">Operation (0 replaces, 1 removes, 2 adds) and MSWP form id.</param>
    /// <returns>The stored bytes.</returns>
    private static byte[] Set(bool isDefault, params (byte Operation, uint Swap)[] swaps)
    {
        List<byte> data =
        [
            .. U32(1), .. U32((uint)swaps.Length), 0, 0, 0, 0, 0xFF, 0xFF, isDefault ? (byte)1 : (byte)0, 1,
            .. U32(0x99), 0, 0, .. U32(0x98), 0, 0, 1
        ];
        foreach (var (operation, swap) in swaps)
        {
            data.AddRange([.. U32(4), .. U32(operation), .. U32(13), .. U32(swap), .. U32(1), .. U32(0)]);
        }
        return [.. data];
    }

    [Fact]
    public void AMissingSwapRecordStaysExplicitAndASwapMayStandBesideASkinTexture()
    {
        var index = Actor();
        ReadSwappedClothes(index);
        var missing = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Contains("00000051", Assert.Single(missing.SourcePreparationIssues), StringComparison.Ordinal);

        Read(index, "MSWP", 0x51, ("BNAM", Text("a.bgsm")), ("SNAM", Text("b.bgsm")));
        ReadSwappedClothes(index, ("NAM1", U32(0x20)));
        var both = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(both.SourcePreparationIssues);
        var clothes = Assert.Single(both.EquippedItems!).FalloutArmature!;
        Assert.Equal(0x51u, clothes.MaterialSwapFormId);
        Assert.Equal(0x20u, clothes.TextureSetFormId);
    }

    [Fact]
    public void ASwapKeepsItsPairsThroughTheLoadOrder()
    {
        var source = Actor();
        ReadSwappedClothes(source);
        Read(source, "MSWP", 0x51, ("BNAM", Text("a.bgsm")), ("SNAM", Text("b.bgsm")));
        var target = CreateIndex();
        static uint Map(uint value) => value == 0 ? 0 : value | 0x03000000;
        NpcAppearanceSelection.Append(target, source, Map);
        var appearance = new NpcAppearanceFactory(target).Build(Map(1), target.Npcs[Map(1)], "Other.esp");
        Assert.Empty(appearance.SourcePreparationIssues);
        var clothes = Assert.Single(appearance.EquippedItems!).FalloutArmature!;
        Assert.Equal(Map(0x51), clothes.MaterialSwapFormId);
        Assert.Equal(@"materials\b.bgsm", clothes.MaterialSwap!.Replace(@"materials\a.bgsm"));
        Assert.Equal(0.75f, clothes.ColorRemappingIndex);
    }

    /// <summary>The fixture's clothes with a swap per sex and a palette row for the female model.</summary>
    private static void ReadSwappedClothes(NpcAppearanceIndex index, params (string Signature, byte[] Data)[] more)
    {
        Read(index, "ARMA", 6,
        [
            ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-clothes.nif")), ("MO2S", U32(0x50)), ("MOD3", Text("female-clothes.nif")),
            ("MO3S", U32(0x51)), ("MO3C", U32(BitConverter.SingleToUInt32Bits(0.75f))), .. more
        ]);
    }

    [Fact]
    public void FactoryConnectsSkinOutfitGenderAndBakedFaceIdentity()
    {
        var index = Actor();
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Fallout4.esm\00000001.nif", appearance.FaceGenNifPath);
        Assert.Equal(@"meshes\female-skeleton.nif", appearance.SkeletonNifPath);
        Assert.Equal(@"meshes\female-skin.nif", Assert.Single(appearance.SkinParts).MeshPath);
        var clothes = Assert.Single(appearance.EquippedItems!);
        Assert.Equal(@"meshes\female-clothes.nif", clothes.MeshPath);
        Assert.Equal(8u, clothes.BipedFlags); // The ARMA slots, not ARMO's broad selection mask.
        Assert.Equal(6u, clothes.FalloutArmature!.AddonFormId);
        Assert.Equal(0x20u, appearance.SkinParts[0].FalloutArmature!.TextureSetFormId);
        Assert.Equal("skin.bgsm", appearance.SkinParts[0].FalloutArmature!.TextureSet!.MaterialPath);
        Assert.Null(appearance.BaseHeadTriPath);
    }

    /// <summary>A race without a FaceGen head (DATA flag 0x2), such as a dog's, gives its people no face file.</summary>
    [Theory]
    [InlineData(0x3u, true)]
    [InlineData(0x1u, false)]
    public void TheFaceFileFollowsTheFaceGenHeadOfTheRace(uint flags, bool face)
    {
        var index = Actor();
        var data = new byte[68];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(32), flags);
        Read(index, "RACE", 2, ("WNAM", U32(3)), ("DATA", data), ("MNAM", []), ("ANAM", Text("male-skeleton.nif")),
            ("FNAM", []), ("ANAM", Text("female-skeleton.nif")));
        Assert.Equal(face, index.Races[2].FaceGenHead);
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(face, appearance.FaceGenNifPath is not null);
    }

    /// <summary>Traits bring the face, sex and race of one person and the inventory group the outfit of another.</summary>
    [Fact]
    public void FaceAndOutfitComeFromTheirOwnTemplates()
    {
        var index = Actor();
        Read(index, "OTFT", 9, ("INAM", U32(3)));
        Read(index, "NPC_", 12, ("ACBS", Acbs(0)), ("RNAM", U32(99)), ("DOFT", U32(9)));
        Read(index, "NPC_", 11, ("ACBS", Acbs(1)), ("RNAM", U32(99)), ("TPLT", U32(1)));
        Read(index, "NPC_", 10, ("ACBS", Acbs(0x101)), ("RNAM", U32(98)), ("TPLT", U32(11)), ("TPTA", Groups((8, 12))));
        var appearance = new NpcAppearanceFactory(index).Build(10, index.Npcs[10], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.True(appearance.IsFemale);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Fallout4.esm\00000001.nif", appearance.FaceGenNifPath);
        Assert.Equal(@"meshes\female-skin.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
        Assert.Equal(9u, appearance.DefaultOutfitFormId);
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "facegen" &&
            node.Owner is { LoadOrderFormId: 1 });
    }

    [Fact]
    public void GroupsWithoutALookLeaveThePersonAsItIs()
    {
        var index = Actor();
        Read(index, "NPC_", 1, ("ACBS", Acbs(0x1E9A, 1)), ("RNAM", U32(2)), ("DOFT", U32(4)), ("TPLT", U32(77)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\female-clothes.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
    }

    [Theory]
    [InlineData(0x21u, "unavailable")]
    [InlineData(10u, "no usable person")]
    [InlineData(0u, "no usable person")]
    public void ATemplateWithoutOnePersonStaysExplicit(uint template, string reason)
    {
        var index = Actor();
        Read(index, "NPC_", 10, ("ACBS", Acbs(1)), ("RNAM", U32(2)), ("DOFT", U32(4)), ("TPLT", U32(template)));
        var appearance = new NpcAppearanceFactory(index).Build(10, index.Npcs[10], "Fallout4.esm");
        Assert.Contains(reason, Assert.Single(appearance.SourcePreparationIssues), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A leveled list of people as a template gives one of them at the player's level, the same one for the face and
    ///     the outfit (TESActorBaseData::CalcTemplateForRef).
    /// </summary>
    [Theory]
    [InlineData((ushort)1, (ushort)5, 11u)]
    [InlineData((ushort)5, (ushort)5, 12u)]
    [InlineData((ushort)1, (ushort)1, 0u)]
    public void ALeveledTemplateGivesOnePersonForEveryGroup(ushort playerLevel, ushort secondLevel, uint chosen)
    {
        var index = Actor();
        Read(index, "OTFT", 9, ("INAM", U32(3)));
        Read(index, "NPC_", 11, ("ACBS", Acbs(0, 1)), ("RNAM", U32(2)), ("DOFT", U32(4)));
        Read(index, "NPC_", 12, ("ACBS", Acbs(0, 1)), ("RNAM", U32(2)), ("DOFT", U32(9)));
        index.LeveledNpcRecords[0x20] = new LeveledListScanEntry
        {
            Entries = [new LeveledEntry(1, 11, 1), new LeveledEntry(secondLevel, 12, 1)]
        };
        Read(index, "NPC_", 10, ("ACBS", Acbs(0x101)), ("RNAM", U32(98)), ("TPLT", U32(0x20)));
        var appearance = new NpcAppearanceFactory(index).Build(10, index.Npcs[10], "Fallout4.esm", playerLevel);
        Assert.Empty(appearance.SourcePreparationIssues);
        var outfits = new Dictionary<uint, uint> { [11] = 4, [12] = 9 };
        var face = appearance.FaceGenNifPath!.EndsWith("0000000B.nif", StringComparison.Ordinal) ? 11u : 12u;
        Assert.True(chosen == 0 || chosen == face);
        Assert.Equal(outfits[face], appearance.DefaultOutfitFormId);
    }

    [Fact]
    public void TemplatesKeepTheirPeopleThroughTheLoadOrder()
    {
        var source = Actor();
        Read(source, "NPC_", 10, ("ACBS", Acbs(0x101)), ("TPTA", Groups((0, 1), (8, 1))));
        var target = CreateIndex();
        static uint Map(uint value) => value == 0 ? 0 : value | 0x03000000;
        NpcAppearanceSelection.Append(target, source, Map);
        var appearance = new NpcAppearanceFactory(target).Build(Map(10), target.Npcs[Map(10)], "Other.esp");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(Map(4), appearance.DefaultOutfitFormId);
        Assert.Equal(0u, target.Npcs[Map(10)].TemplateGroupFormIds![1]);
    }

    /// <summary>
    ///     A leveled list in the outfit gives the armor of the person's level: the stored one, or under flag 0x80 the
    ///     player's (1 here) times the stored thousandths, held at the lowest and highest values.
    /// </summary>
    [Theory]
    [InlineData(0x1u, (ushort)1, (ushort)0, (ushort)0, "female-clothes.nif")]
    [InlineData(0x1u, (ushort)10, (ushort)0, (ushort)0, "female-coat.nif")]
    [InlineData(0x81u, (ushort)10000, (ushort)0, (ushort)0, "female-coat.nif")]
    [InlineData(0x81u, (ushort)1000, (ushort)10, (ushort)0, "female-coat.nif")]
    [InlineData(0x81u, (ushort)20000, (ushort)0, (ushort)5, "female-clothes.nif")]
    public void AnOutfitListGivesTheArmorOfThePersonsLevel(uint flags, ushort level, ushort lowest, ushort highest,
        string model)
    {
        var index = Coats();
        Read(index, "NPC_", 1, ("ACBS", Stats(flags, level, lowest, highest)), ("RNAM", U32(2)), ("WNAM", U32(3)),
            ("DOFT", U32(4)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\" + model, Assert.Single(appearance.EquippedItems!).MeshPath);
    }

    /// <summary>The stats template gives the level (TESNPC::CopyFromTemplateForms), and Fallout 76 is read alike.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void TheStatsTemplateGivesTheLevel(BethesdaGame game)
    {
        var index = Coats(game);
        Read(index, "NPC_", 12, ("ACBS", Stats(0, 10, 0, 0)), ("RNAM", U32(2)));
        Read(index, "NPC_", 10, ("ACBS", Stats(1, 1, 0, 0, templateFlags: 0x2)), ("RNAM", U32(2)), ("WNAM", U32(3)),
            ("DOFT", U32(4)), ("TPLT", U32(12)));
        Assert.Equal(10, Fallout4TemplateSource.Level(index, 10, index.Npcs[10],
            Fallout4TemplateSource.People(index, 10, 1), 1));
        var appearance = new NpcAppearanceFactory(index).Build(10, index.Npcs[10], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\female-coat.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
    }

    [Fact]
    public void AnOutfitItemThatIsNeitherArmorNorListStaysExplicit()
    {
        var index = Actor();
        Read(index, "OTFT", 4, ("INAM", [.. U32(7), .. U32(0x41)]));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Contains("00000041 is neither an armor nor a leveled list",
            Assert.Single(appearance.SourcePreparationIssues), StringComparison.Ordinal);
        Assert.Equal(@"meshes\female-clothes.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
    }

    /// <summary>The person of <see cref="Actor" />, whose outfit is a leveled list of clothes (level 1) and a coat (10).</summary>
    private static NpcAppearanceIndex Coats(BethesdaGame game = BethesdaGame.Fallout4)
    {
        var index = Actor(game);
        Read(index, "ARMA", 9, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-coat.nif")), ("MOD3", Text("female-coat.nif")));
        Read(index, "ARMO", 8, ("BOD2", U32(0xFFF8)), ("INDX", new byte[2]), ("MODL", U32(9)),
            ("FNAM", new byte[game == BethesdaGame.Fallout76 ? 12 : 8]));
        index.LeveledItemRecords[0x40] = new LeveledListScanEntry
        {
            Entries = [new LeveledEntry(1, 7, 1), new LeveledEntry(10, 8, 1)]
        };
        Read(index, "OTFT", 4, ("INAM", U32(0x40)));
        return index;
    }

    private static byte[] Stats(uint flags, ushort level, ushort lowest, ushort highest, ushort templateFlags = 0)
    {
        var bytes = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), level);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), lowest);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), highest);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), templateFlags);
        return bytes;
    }

    private static byte[] Acbs(ushort templateFlags, byte flags = 0)
    {
        var bytes = new byte[20];
        bytes[0] = flags;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), templateFlags);
        return bytes;
    }

    private static byte[] Groups(params (int Group, uint FormId)[] templates)
    {
        var bytes = new byte[52];
        foreach (var (group, formId) in templates)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(group * 4), formId);
        }
        return bytes;
    }

    [Fact]
    public void AWomanWearsTheMaleModelWhereAnArmatureHasNoFemaleOne()
    {
        var index = Actor();
        Read(index, "MSWP", 0x50, ("BNAM", Text("a.bgsm")), ("SNAM", Text("b.bgsm")));
        Read(index, "ARMA", 6, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-only.nif")), ("MO2S", U32(0x50)), ("MOD5", Text("first-female.nif")), ("NAM0", U32(0x20)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        var clothes = Assert.Single(appearance.EquippedItems!);
        Assert.Equal(@"meshes\male-only.nif", clothes.MeshPath);
        Assert.Equal(0x20u, clothes.FalloutArmature!.TextureSetFormId);
        Assert.Equal(0x50u, clothes.FalloutArmature.MaterialSwapFormId);
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "skin-texture-set" &&
            node.Field == "NAM0" && node.Owner is { LoadOrderFormId: 6 });
    }

    [Fact]
    public void APieceWithoutAnyThirdPersonModelStaysExplicit()
    {
        var index = Actor();
        Read(index, "ARMA", 6, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD5", Text("first-female.nif")));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.EquippedItems!);
        Assert.Contains(appearance.SourcePreparationIssues, issue => issue.Contains("selected sex", StringComparison.Ordinal));
    }

    /// <summary>Ghouls wear human clothes: their race names the human one (RNAM).</summary>
    [Fact]
    public void ARaceWearsTheClothesOfItsArmorRace()
    {
        var index = Actor();
        Read(index, "RACE", 0x30, ("RNAM", U32(2)), ("WNAM", U32(3)), ("FNAM", []), ("ANAM", Text("female-skeleton.nif")));
        Read(index, "NPC_", 1, ("ACBS", Acbs(0, 1)), ("RNAM", U32(0x30)), ("DOFT", U32(4)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\female-clothes.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
        Assert.Single(appearance.SkinParts);
    }

    [Fact]
    public void APieceForAnotherRaceIsLeftOff()
    {
        var index = Actor();
        Read(index, "ARMA", 6, ("BOD2", U32(8)), ("RNAM", U32(0x31)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-clothes.nif")), ("MOD3", Text("female-clothes.nif")));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Empty(appearance.EquippedItems!);

        Read(index, "ARMA", 5, ("BOD2", U32(8)), ("RNAM", U32(0x31)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-skin.nif")), ("MOD3", Text("female-skin.nif")));
        var bodiless = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Contains("no part", Assert.Single(bodiless.SourcePreparationIssues), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLaterRecordOfAnOutfitWins()
    {
        var index = Actor();
        Read(index, "OTFT", 4, ("INAM", [.. U32(3), .. U32(7)]));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\female-clothes.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
    }

    [Fact]
    public void RaceSkinFallbackAndUnavailableOutfitDoNotGuessInventory()
    {
        var index = Actor();
        var acbs = new byte[20];
        acbs[0] = 1;
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("DOFT", U32(99)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Equal(3u, appearance.SkinFormId);
        Assert.Single(appearance.SkinParts);
        Assert.Empty(appearance.EquippedItems!);
        Assert.Contains(appearance.SourcePreparationIssues, issue => issue.Contains("00000063", StringComparison.Ordinal));
    }

    [Fact]
    public void DuplicateOrTruncatedFieldsCannotBecomeSilentAppearance()
    {
        var index = Actor();
        Read(index, "NPC_", 1, ("ACBS", new byte[19]), ("RNAM", U32(2)), ("RNAM", U32(7)));
        Assert.Contains(index.FalloutActorIssues[1], issue => issue.Contains("ACBS", StringComparison.Ordinal));
        Assert.Contains(index.FalloutActorIssues[1], issue => issue.Contains("RNAM", StringComparison.Ordinal));
        Read(index, "OTFT", 4, ("INAM", new byte[5]));
        Assert.Contains(index.FalloutActorIssues[4], issue => issue.Contains("INAM", StringComparison.Ordinal));
        Read(index, "OTFT", 4, ("INAM", U32(7)));
        Assert.False(index.FalloutActorIssues.ContainsKey(4));
        Assert.Equal(new uint[] { 7 }, index.Outfits[4]);
    }

    [Fact]
    public void GeneratedSelectionCannotSilentlyDisplayAuthoredOutfit()
    {
        var index = Actor();
        var generation = new ActorInventoryGeneration(42, 10, [], true)
        {
            SourceActorFormId = 1, DefaultOutfitFormId = 4, DefaultOutfitItems = []
        };
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm", generation: generation);
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("Generated Fallout 4 inventory", StringComparison.Ordinal));
    }

    [Fact]
    public void HeadPartsRetainSourceRolesNamesAndExtraPartsWithoutAddingDuplicateMeshes()
    {
        var index = Actor();
        var acbs = new byte[20];
        acbs[0] = 1;
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("DOFT", U32(4)), ("PNAM", U32(40)));
        Read(index, "HDPT", 40, ("EDID", Text("AuthoredHair")), ("PNAM", U32(3)),
            ("MODL", Text("hair.nif")), ("HNAM", U32(41)), ("NAM0", U32(1)), ("NAM1", Text("hair.tri")));
        Read(index, "HDPT", 41, ("EDID", Text("AuthoredExtra")), ("PNAM", U32(8)), ("MODL", Text("extra.nif")));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(new uint[] { 40, 41 }, appearance.HeadParts.Select(part => part.FormId));
        Assert.Equal(SkyrimHeadPartType.Hair, appearance.HeadParts[0].Definition.PartType);
        Assert.Equal("AuthoredHair", appearance.HeadParts[0].Definition.EditorId);
        Assert.Equal(@"meshes\hair.nif", appearance.HeadParts[0].MeshPath);
        Assert.Equal(8u, (uint)appearance.HeadParts[1].Definition.PartType!);
        Assert.Null(appearance.HeadPartNifPaths); // The composer uses the complete baked head only.
    }

    /// <summary>Nat's record names no hair: the head holds the standard hair of her race for her sex.</summary>
    [Fact]
    public void AnAppearanceKnowsTheStandardHeadPartsOfItsRace()
    {
        var index = Actor();
        Read(index, "HDPT", 0x40, ("EDID", Text("OwnEyes")), ("PNAM", U32(2)));
        Read(index, "HDPT", 0x41, ("EDID", Text("MaleHair")), ("PNAM", U32(3)));
        Read(index, "HDPT", 0x42, ("EDID", Text("FemaleHair")), ("PNAM", U32(3)), ("HNAM", U32(0x43)));
        Read(index, "HDPT", 0x43, ("EDID", Text("FemaleHairline")), ("PNAM", U32(0)));
        Read(index, "CLFM", 0x50, ("EDID", Text("Black")), ("CNAM", U32(BitConverter.SingleToUInt32Bits(0.25f))), ("FNAM", U32(3)));
        Read(index, "CLFM", 0x51, ("EDID", Text("Brown")), ("CNAM", U32(BitConverter.SingleToUInt32Bits(0.75f))), ("FNAM", U32(3)));
        Read(index, "RACE", 2, ("WNAM", U32(3)), ("MNAM", []), ("ANAM", Text("male-skeleton.nif")),
            ("FNAM", []), ("ANAM", Text("female-skeleton.nif")), ("HCLF", [.. U32(0x50), .. U32(0x51)]),
            ("NAM1", []), ("MNAM", []), ("INDX", U32(0)),
            ("NAM0", []), ("MNAM", []), ("INDX", U32(0)), ("HEAD", U32(0x41)),
            ("NAM0", []), ("FNAM", []), ("INDX", U32(0)), ("HEAD", U32(0x42)));
        Read(index, "NPC_", 1, ("ACBS", Acbs(0, 1)), ("RNAM", U32(2)), ("DOFT", U32(4)), ("PNAM", U32(0x40)));
        var appearance = new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal([("OwnEyes", false), ("FemaleHair", true), ("FemaleHairline", true)],
            appearance.HeadParts.Select(static part => (part.Definition.EditorId, part.IsRaceDefaultOnly)));
        Assert.Equal(["FemaleHair", "FemaleHairline"], Fallout4ActorHair.PartNames(appearance));
        Assert.Equal(0.75f, appearance.Fallout4HairColor!.RemappingIndex);

        Read(index, "NPC_", 1, ("ACBS", Acbs(0, 1)), ("RNAM", U32(2)), ("DOFT", U32(4)), ("HCLF", U32(0x50)));
        Assert.Equal(0.25f, new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm").Fallout4HairColor!.RemappingIndex);
    }

    [Fact]
    public void SelectedSourcePreservesMappedLinksButUsesFileLocalFaceGenIdentity()
    {
        var source = Actor();
        var target = CreateIndex();
        static uint Map(uint value) => value == 0 ? 0 : value | 0x03000000;
        NpcAppearanceSelection.Append(target, source, Map);
        target.Sources[Map(1)] = new LoadOrderRecordVersion("Faces.esp", @"C:\Game\Faces.esp", 1,
            Map(1), "NPC_", "Actor", 0, 24);
        var appearance = new NpcAppearanceFactory(target).Build(Map(1), target.Npcs[Map(1)], "Wrong.esm");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Faces.esp\00000001.nif", appearance.FaceGenNifPath);
        Assert.Equal(Map(5), Assert.Single(appearance.SkinParts).FalloutArmature!.AddonFormId);
        Assert.Equal(Map(0x20), appearance.SkinParts[0].FalloutArmature!.TextureSetFormId);
        source.FalloutActorIssues[6] = ["unresolved swap"];
        NpcAppearanceSelection.Append(target, source, Map);
        var refused = new NpcAppearanceFactory(target).Build(Map(1), target.Npcs[Map(1)], "Faces.esp");
        Assert.Contains(refused.SourcePreparationIssues, issue => issue.Contains("unresolved swap", StringComparison.Ordinal));
    }

    internal static NpcAppearanceIndex Actor(BethesdaGame game = BethesdaGame.Fallout4)
    {
        var index = new NpcAppearanceIndex { Game = game };
        var acbs = new byte[20];
        acbs[0] = 1;
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("WNAM", U32(3)), ("DOFT", U32(4)));
        Read(index, "RACE", 2, ("WNAM", U32(3)), ("MNAM", []), ("ANAM", Text("male-skeleton.nif")),
            ("FNAM", []), ("ANAM", Text("female-skeleton.nif")));
        Read(index, "ARMO", 3, ("BOD2", U32(0x38)), ("INDX", new byte[2]), ("MODL", U32(5)), ("FNAM", new byte[game == BethesdaGame.Fallout76 ? 12 : 8]));
        Read(index, "ARMA", 5, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-skin.nif")), ("MOD3", Text("female-skin.nif")), ("NAM1", U32(0x20)));
        Read(index, "ARMA", 6, ("BOD2", U32(8)), ("RNAM", U32(2)), ("DNAM", new byte[12]),
            ("MOD2", Text("male-clothes.nif")), ("MOD3", Text("female-clothes.nif")));
        Read(index, "ARMO", 7, ("BOD2", U32(0xFFF8)), ("INDX", new byte[2]), ("MODL", U32(6)), ("FNAM", new byte[game == BethesdaGame.Fallout76 ? 12 : 8]));
        Read(index, "OTFT", 4, ("INAM", U32(7)));
        Read(index, "TXST", 0x20, ("TX00", Text("skin_d.dds")), ("TX01", Text("skin_n.dds")),
            ("TX07", Text("skin_s.dds")), ("MNAM", Text("skin.bgsm")));
        return index;
    }

    private static NpcAppearanceIndex CreateIndex() => new() { Game = BethesdaGame.Fallout4 };

    private static byte[] Text(string value) => Encoding.ASCII.GetBytes(value + '\0');

    private static byte[] U16(ushort value) => BitConverter.GetBytes(value);

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    internal static void Read(NpcAppearanceIndex index, string signature, uint formId,
        params (string Signature, byte[] Data)[] fields)
    {
        var bytes = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE(signature, formId, fields);
        var record = new AnalyzerRecordInfo
        {
            Signature = signature, FormId = formId, Flags = 0, DataSize = (uint)bytes.Length - 24,
            Offset = 0, TotalSize = (uint)bytes.Length
        };
        Assert.True(FalloutActorAppearanceRecordScanner.Process(index, bytes, false, record, null, false));
    }
}
