using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The parse-time Morrowind values (<see cref="Tes3RecordDataReader" />) read from synthetic subrecords laid out
///     as xEdit's TES3 definitions say. The NPC_ NPDT is the stored 52 bytes of Morrowind.esm's caius cosades (hex
///     from the design's census.json, decoded independently by a script: level 25, health 201, fatigue 310).
/// </summary>
public sealed class Tes3RecordDataReaderTests
{
    private const string CaiusCosadesNpdt =
        "19005a3b426464364028270707072c110707360707070707072707461342423813330a464600c900760036013214090000000000";

    private static readonly int[] CaiusAttributes = [90, 59, 66, 100, 100, 54, 64, 40];
    private static readonly int[] MudcrabAttributes = [15, 15, 0, 15, 6, 15, 75, 30];
    private static readonly int[] MudcrabSkills = [30, 90, 20];

    /// <summary>
    ///     Near miss: the legacy decoder's reading of reputation at byte 37 (the unused byte) gives 0, and a u8
    ///     health would give 201 by luck, so fatigue 310 (a u16 at 42) is pinned too.
    /// </summary>
    [Fact]
    public void NpcFullNpdtReadsLevelAttributesSkillsAndStats()
    {
        var actor = Tes3RecordDataReader.Read("NPC_", [Sub("NPDT", Convert.FromHexString(CaiusCosadesNpdt))]).Actor;

        Assert.NotNull(actor);
        Assert.Equal(52, actor.NpcDataLength);
        Assert.False(actor.IsAutoCalculated);
        Assert.Equal(25, actor.Level);
        Assert.Equal(CaiusAttributes, actor.Attributes);
        Assert.Equal(27, actor.Skills.Count);
        Assert.Equal(39, actor.Skills[0]);
        Assert.Equal(70, actor.Skills[26]);
        Assert.Equal(201, actor.Health);
        Assert.Equal(118, actor.Magicka);
        Assert.Equal(310, actor.Fatigue);
        Assert.Equal(50, actor.Disposition);
        Assert.Equal(20, actor.Reputation);
        Assert.Equal(9, actor.Rank);
        Assert.Equal(0, actor.Gold);
    }

    /// <summary>
    ///     Near miss: the 52-byte layout read on 12 bytes (it would run past the end or read gold as stats).
    /// </summary>
    [Fact]
    public void NpcTwelveByteNpdtIsAutoCalculated()
    {
        var actor = Tes3RecordDataReader.Read("NPC_",
            [Sub("NPDT", Convert.FromHexString("020032000000000009000000"))]).Actor;

        Assert.NotNull(actor);
        Assert.True(actor.IsAutoCalculated);
        Assert.Equal(12, actor.NpcDataLength);
        Assert.Equal(2, actor.Level);
        Assert.Equal(50, actor.Disposition);
        Assert.Equal(9, actor.Gold);
        Assert.Empty(actor.Attributes);
        Assert.Null(actor.Health);
    }

    /// <summary>
    ///     The mudcrab's NPDT values (the design's expected.txt) as 24 s32. Near miss: reading the creature layout as
    ///     the NPC_ bytes would give attribute 15 at byte 2, not the u32 sequence.
    /// </summary>
    [Fact]
    public void CreatureNpdtReadsInt32s()
    {
        var npdt = Join(
            S32(0), S32(1),
            S32(15), S32(15), S32(0), S32(15), S32(6), S32(15), S32(75), S32(30),
            S32(15), S32(5), S32(400), S32(5),
            S32(30), S32(90), S32(20),
            S32(1), S32(1), S32(1), S32(1), S32(1), S32(1),
            S32(0));

        var actor = Tes3RecordDataReader.Read("CREA", [Sub("NPDT", npdt)]).Actor;

        Assert.NotNull(actor);
        Assert.Equal(96, npdt.Length);
        Assert.Equal(0, actor.CreatureType);
        Assert.Equal(1, actor.Level);
        Assert.Equal(MudcrabAttributes, actor.Attributes);
        Assert.Equal(15, actor.Health);
        Assert.Equal(400, actor.Fatigue);
        Assert.Equal(5, actor.Soul);
        Assert.Equal(MudcrabSkills, actor.Skills);
        Assert.Equal(3, actor.Attacks.Count);
        Assert.All(actor.Attacks, attack => Assert.Equal((1, 1), (attack.Minimum, attack.Maximum)));
        Assert.Equal(0, actor.Gold);
    }

    /// <summary>Near miss: a byte read of Hello gives 30 (0x1E), not 286 (u16 0x011E).</summary>
    [Fact]
    public void AidtHelloIsU16()
    {
        var actor = Tes3RecordDataReader.Read("NPC_",
            [Sub("AIDT", Convert.FromHexString("1E011E1E5A00000000400000"))]).Actor;

        Assert.NotNull(actor);
        Assert.Equal(286, actor.Hello);
        Assert.Equal(30, actor.Fight);
        Assert.Equal(30, actor.Flee);
        Assert.Equal(90, actor.Alarm);
        Assert.Equal(0x4000u, actor.ServiceFlags);
    }

    /// <summary>Near miss: xEdit's U32 would read 4,294,967,291.</summary>
    [Fact]
    public void NpcoCountsAreSigned()
    {
        var actor = Tes3RecordDataReader.Read("NPC_",
            [Sub("NPCO", Join(Convert.FromHexString("FBFFFFFF"), Z("Gold_001")))]).Actor;

        Assert.NotNull(actor);
        var item = Assert.Single(actor.Inventory);
        Assert.Equal(-5, item.Count);
        Assert.Equal("Gold_001", item.Item);
    }

    /// <summary>
    ///     The iron dagger's WPDT built from its stored values (expected.txt). Near miss: any shifted offset (the
    ///     u16 type and health between the u32 value and the float speed) moves every later value.
    /// </summary>
    [Fact]
    public void WeaponWpdt()
    {
        var wpdt = Join(F32(3f), U32(10), U16(0), U16(400), F32(2.5f), F32(1f), U16(20),
            [4, 5], [4, 5], [5, 5], U32(0));

        var weapon = Tes3RecordDataReader.Read("WEAP", [Sub("WPDT", wpdt)]).Weapon;

        Assert.NotNull(weapon);
        Assert.Equal(32, weapon.DataLength);
        Assert.Equal(3f, weapon.Weight);
        Assert.Equal(10u, weapon.Value);
        Assert.Equal(0, weapon.Type);
        Assert.Equal(400, weapon.Health);
        Assert.Equal(2.5f, weapon.Speed);
        Assert.Equal(1f, weapon.Reach);
        Assert.Equal(20, weapon.EnchantingCharge);
        Assert.Equal(4, weapon.ChopMinimum);
        Assert.Equal(5, weapon.ChopMaximum);
        Assert.Equal(4, weapon.SlashMinimum);
        Assert.Equal(5, weapon.SlashMaximum);
        Assert.Equal(5, weapon.ThrustMinimum);
        Assert.Equal(5, weapon.ThrustMaximum);
        Assert.Equal(0u, weapon.Flags);
    }

    /// <summary>Near miss: a CNAM starting a new part, or a BNAM before any INDX making a part of its own.</summary>
    [Fact]
    public void ArmorPartsGroupCnamWithItsIndx()
    {
        var armor = Tes3RecordDataReader.Read("ARMO",
        [
            Sub("BNAM", Z("stray")),
            Sub("INDX", [0x10]),
            Sub("BNAM", Z("a")),
            Sub("INDX", [0x12]),
            Sub("BNAM", Z("b")),
            Sub("CNAM", Z("c"))
        ]).Armor;

        Assert.NotNull(armor);
        Assert.Equal(2, armor.Parts.Count);
        Assert.Equal(16, armor.Parts[0].BodyPart);
        Assert.Equal("a", armor.Parts[0].Male);
        Assert.Null(armor.Parts[0].Female);
        Assert.Equal(18, armor.Parts[1].BodyPart);
        Assert.Equal("b", armor.Parts[1].Male);
        Assert.Equal("c", armor.Parts[1].Female);
    }

    /// <summary>
    ///     A DELE subrecord or the record flag 0x20 marks a definition deleted; neither leaves it undeleted.
    /// </summary>
    [Fact]
    public void DeleAndTheDeletedFlagMarkTheDefinitionDeleted()
    {
        Assert.True(Tes3RecordDataReader.Read("CLOT", [Sub("DELE", S32(0))]).Deleted);
        Assert.True(Tes3RecordDataReader.Read("NPC_", [Sub("NAME", Z("x"))], Tes3RecordDataReader.DeletedRecordFlag)
            .Deleted);
        Assert.False(Tes3RecordDataReader.Read("NPC_", [Sub("NAME", Z("x"))]).Deleted);
    }

    /// <summary>
    ///     A type without a curated view carries the shared empty data, not null. (MW-ACTORS-PLAN: CLOT has data of
    ///     its own now, so the type without one is MISC.)
    /// </summary>
    [Fact]
    public void OtherTypesCarryTheEmptyData()
    {
        var data = Tes3RecordDataReader.Read("MISC", [Sub("MODL", Z("m\\x.nif"))]);

        Assert.Same(Tes3RecordData.Empty, data);
    }

    /// <summary>
    ///     BYDT 05 00 01 00 is a female (flags byte 2) skin (type byte 3) hand (part byte 0), not a vampire. Near
    ///     miss: bytes 2 and 3 swapped (flags read from +3) gives a male clothing part.
    /// </summary>
    [Fact]
    public void BodyReadsPartVampireFlagsTypeAndSkinRace()
    {
        var body = Tes3RecordDataReader.Read("BODY",
        [
            Sub("NAME", Z("b_n_dark elf_f_hand")),
            Sub("MODL", Z("b\\x.nif")),
            Sub("FNAM", Z("Dark Elf")),
            Sub("BYDT", [0x05, 0x00, 0x01, 0x00])
        ]).BodyPart;

        Assert.NotNull(body);
        Assert.Equal(4, body.DataLength);
        Assert.Equal(5, body.Part);
        Assert.False(body.Vampire);
        Assert.Equal(1, body.Flags);
        Assert.True(body.IsFemale);
        Assert.Equal(0, body.PartType);
        Assert.Equal("Dark Elf", body.SkinRace);
        Assert.Equal("b\\x.nif", body.Model);
    }

    /// <summary>
    ///     RADT of 140 bytes with the Argonian's stored values: heights 1.03 and 1.0 at +120 and +124, weights 1.1
    ///     and 1.0 at +128 and +132, flags 3 at +136. Near miss: the flags read at +72 (a 76-byte layout, the
    ///     census's first wrong guess) give 0 here, so the race would not be a beast.
    /// </summary>
    [Fact]
    public void RaceReadsFlagsAtOffset136AndHeights()
    {
        var radt = Join(new byte[120], F32(1.03f), F32(1f), F32(1.1f), F32(1f), U32(3));

        var race = Tes3RecordDataReader.Read("RACE", [Sub("NAME", Z("Argonian")), Sub("RADT", radt)]).Race;

        Assert.NotNull(race);
        Assert.Equal(140, radt.Length);
        Assert.Equal(140, race.DataLength);
        Assert.Equal(3u, race.Flags);
        Assert.True(race.IsBeast);
        Assert.Equal(1.03f, race.HeightMale);
        Assert.Equal(1f, race.HeightFemale);
        Assert.Equal(1.1f, race.WeightMale);
        Assert.Equal(1f, race.WeightFemale);
    }

    /// <summary>
    ///     CTDT type 4 (a robe), its value (the u16 at +8: 1) and its parts grouped as ARMO's are. Near misses: the
    ///     BNAM stored before the first INDX attached to part 0 (it would give part 3 the male "stray"); the value
    ///     read at +10 (100, the enchanting points).
    /// </summary>
    [Fact]
    public void ClothingReadsTypeAndPartsLikeArmor()
    {
        var clothing = Tes3RecordDataReader.Read("CLOT",
        [
            Sub("MODL", Z("c\\robe.nif")),
            Sub("CTDT", Join(S32(4), F32(1f), U16(1), U16(100))),
            Sub("BNAM", Z("stray")),
            Sub("INDX", [3]),
            Sub("BNAM", Z("c_m_robe")),
            Sub("INDX", [17])
        ]).Clothing;

        Assert.NotNull(clothing);
        Assert.Equal(12, clothing.DataLength);
        Assert.Equal(4, clothing.Type);
        Assert.Equal(1, clothing.Value);
        Assert.Equal("c\\robe.nif", clothing.Model);
        Assert.Equal(2, clothing.Parts.Count);
        Assert.Equal(3, clothing.Parts[0].BodyPart);
        Assert.Equal("c_m_robe", clothing.Parts[0].Male);
        Assert.Null(clothing.Parts[0].Female);
        Assert.Equal(17, clothing.Parts[1].BodyPart);
        Assert.Null(clothing.Parts[1].Male);
        Assert.Null(clothing.Parts[1].Female);
    }

    /// <summary>
    ///     GMST: INTV 30 reads as an int, FLTV 0.6 as a float, STRV "Bah" (stored without a zero, as on retail) as a
    ///     string, NAME alone as no value, and an INTV of 2 bytes is skipped (no value). Near misses: an FLTV read
    ///     as int bits; a STRV cut by one character; a short INTV read past its end.
    /// </summary>
    [Fact]
    public void GameSettingReadsIntFloatStringAndNone()
    {
        var intSetting = Tes3RecordDataReader.Read("GMST", [Sub("NAME", Z("iX")), Sub("INTV", S32(30))]).GameSetting;
        var floatSetting = Tes3RecordDataReader.Read("GMST", [Sub("NAME", Z("fX")), Sub("FLTV", F32(0.6f))])
            .GameSetting;
        var stringSetting = Tes3RecordDataReader.Read("GMST",
            [Sub("NAME", Z("sX")), Sub("STRV", "Bah"u8.ToArray())]).GameSetting;
        var nameOnly = Tes3RecordDataReader.Read("GMST", [Sub("NAME", Z("sY"))]).GameSetting;
        var shortInt = Tes3RecordDataReader.Read("GMST", [Sub("NAME", Z("iY")), Sub("INTV", U16(30))]).GameSetting;

        Assert.NotNull(intSetting);
        Assert.Equal(Tes3GameSettingKind.Int, intSetting.Kind);
        Assert.Equal(30, intSetting.IntValue);
        Assert.NotNull(floatSetting);
        Assert.Equal(Tes3GameSettingKind.Float, floatSetting.Kind);
        Assert.Equal(0.6f, floatSetting.FloatValue);
        Assert.NotNull(stringSetting);
        Assert.Equal(Tes3GameSettingKind.String, stringSetting.Kind);
        Assert.Equal("Bah", stringSetting.StringValue);
        Assert.NotNull(nameOnly);
        Assert.Equal(Tes3GameSettingKind.None, nameOnly.Kind);
        Assert.NotNull(shortInt);
        Assert.Equal(Tes3GameSettingKind.None, shortInt.Kind);
        Assert.Null(shortInt.IntValue);
    }
}
