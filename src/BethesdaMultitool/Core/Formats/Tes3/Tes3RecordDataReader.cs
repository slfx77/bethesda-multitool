using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Reads <see cref="Tes3RecordData" /> from a TES3 record's stored subrecords, by the xEdit layouts of
///     Tes3Schema.g.cs (NPC_ :946-1154, CREA :376-547, WEAP :1607-1650, ARMO :151-181, BODY :183-197, CLOT :325-353,
///     RACE :1197-1278) and the NPDT decider of
///     wbDefinitionsTES3.pas:378-384 (12 bytes is the auto-calculated form). TES3 is little-endian; each record is
///     walked once in stored order, and a subrecord shorter than its layout is skipped, so its values stay null.
/// </summary>
internal static class Tes3RecordDataReader
{
    private const int NpcFullDataLength = 52;
    private const int NpcAutoDataLength = 12;
    private const int CreatureDataLength = 96;
    private const int AiDataLength = 12;
    private const int TravelDataLength = 24;
    private const int WeaponDataLength = 32;
    private const int ArmorDataLength = 24;
    private const int BodyPartDataLength = 4;
    private const int RaceDataLength = 140;
    private const int ClothingDataLength = 12;

    /// <summary>The NPCO item name ends at byte 36 (a 4-byte count, then 32 bytes).</summary>
    private const int InventoryEntryLength = 36;

    /// <summary>The TES3 record header flag of a deleted record.</summary>
    internal const uint DeletedRecordFlag = 0x20;

    private static readonly Tes3RecordData DeletedEmpty = new() { Deleted = true };

    /// <summary>Reads one TES3 record's stored subrecords into its data object.</summary>
    /// <param name="recordType">The record's signature.</param>
    /// <param name="subrecords">The stored subrecords in order.</param>
    /// <param name="recordFlags">
    ///     The record header's flags (<see cref="DeletedRecordFlag" /> marks a deleted record).
    /// </param>
    internal static Tes3RecordData Read(string recordType, List<RawSubrecord> subrecords, uint recordFlags = 0)
    {
        var deleted = (recordFlags & DeletedRecordFlag) != 0 || subrecords.Exists(sub => sub.Signature == "DELE");
        return recordType switch
        {
            "NPC_" => new Tes3RecordData { Actor = ReadActor(true, subrecords), Deleted = deleted },
            "CREA" => new Tes3RecordData { Actor = ReadActor(false, subrecords), Deleted = deleted },
            "WEAP" => new Tes3RecordData { Weapon = ReadWeapon(subrecords), Deleted = deleted },
            "ARMO" => new Tes3RecordData { Armor = ReadArmor(subrecords), Deleted = deleted },
            "BODY" => new Tes3RecordData { BodyPart = ReadBodyPart(subrecords), Deleted = deleted },
            "RACE" => new Tes3RecordData { Race = ReadRace(subrecords), Deleted = deleted },
            "CLOT" => new Tes3RecordData { Clothing = ReadClothing(subrecords), Deleted = deleted },
            "GMST" => new Tes3RecordData { GameSetting = ReadGameSetting(subrecords), Deleted = deleted },
            "REGN" => new Tes3RecordData
            {
                RegionWeatherChances = subrecords.FindLast(sub => sub.Signature == "WEAT").Data,
                Deleted = deleted
            },
            _ when deleted => DeletedEmpty,
            _ => Tes3RecordData.Empty
        };
    }

    private static Tes3ActorData ReadActor(bool isNpc, List<RawSubrecord> subrecords)
    {
        var stats = new Tes3ActorData();
        string? model = null;
        string? race = null;
        string? actorClass = null;
        string? faction = null;
        string? head = null;
        string? hair = null;
        string? soundCreature = null;
        string? script = null;
        uint? flags = null;
        float? scale = null;
        int? hello = null;
        int? fight = null;
        int? flee = null;
        int? alarm = null;
        uint? services = null;
        var inventory = new List<Tes3InventoryItem>();
        var spells = new List<string>();
        var travel = new List<Tes3TravelDestination>();

        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "MODL":
                    model = Text(data);
                    break;
                case "SCRI":
                    script = Text(data);
                    break;
                case "FLAG" when data.Length >= 4:
                    flags = U32(data, 0);
                    break;
                case "XSCL" when data.Length >= 4:
                    scale = F32(data, 0);
                    break;
                case "RNAM" when isNpc:
                    race = Text(data);
                    break;
                case "CNAM" when isNpc:
                    actorClass = Text(data);
                    break;
                case "CNAM":
                    soundCreature = Text(data);
                    break;
                case "ANAM" when isNpc:
                    faction = Text(data);
                    break;
                case "BNAM" when isNpc:
                    head = Text(data);
                    break;
                case "KNAM" when isNpc:
                    hair = Text(data);
                    break;
                case "NPDT":
                    stats = isNpc ? ReadNpcData(data) : ReadCreatureData(data);
                    break;
                case "AIDT" when data.Length >= AiDataLength:
                    hello = U16(data, 0);
                    fight = data[2];
                    flee = data[3];
                    alarm = data[4];
                    services = U32(data, 8);
                    break;
                case "NPCO" when data.Length >= 4:
                    inventory.Add(new Tes3InventoryItem
                    {
                        Count = S32(data, 0),
                        Item = EsmStringUtils.ReadNullTermString(
                            data.AsSpan(4, Math.Min(data.Length, InventoryEntryLength) - 4))
                    });
                    break;
                case "NPCS":
                    spells.Add(Text(data));
                    break;
                case "DODT" when data.Length >= TravelDataLength:
                    travel.Add(new Tes3TravelDestination
                    {
                        X = F32(data, 0),
                        Y = F32(data, 4),
                        Z = F32(data, 8)
                    });
                    break;
                case "DNAM" when travel.Count > 0 && travel[^1].Cell is null:
                    travel[^1] = travel[^1] with { Cell = Text(data) };
                    break;
            }
        }

        return stats with
        {
            Model = model,
            Race = race,
            Class = actorClass,
            Faction = faction,
            HeadBodyPart = head,
            HairBodyPart = hair,
            SoundGeneratorCreature = soundCreature,
            Script = script,
            Flags = flags,
            Scale = scale,
            Hello = hello,
            Fight = fight,
            Flee = flee,
            Alarm = alarm,
            ServiceFlags = services,
            Inventory = inventory,
            Spells = spells,
            Travel = travel
        };
    }

    /// <summary>
    ///     NPC_ NPDT: 52 bytes (Tes3Schema.g.cs:956-1015: level u16, 8 attribute bytes, 27 skill bytes, one unused
    ///     byte, health, magicka and fatigue u16, disposition, reputation and rank bytes, one unused byte, gold) or 12
    ///     bytes, the auto-calculated form (:1017-1027: level u16, disposition, reputation, rank, three unused bytes,
    ///     gold). Any other length keeps only its length.
    /// </summary>
    private static Tes3ActorData ReadNpcData(byte[] data)
    {
        return data.Length switch
        {
            NpcFullDataLength => new Tes3ActorData
            {
                NpcDataLength = data.Length,
                Level = U16(data, 0),
                Attributes = Bytes(data, 2, 8),
                Skills = Bytes(data, 10, 27),
                Health = U16(data, 38),
                Magicka = U16(data, 40),
                Fatigue = U16(data, 42),
                Disposition = data[44],
                Reputation = data[45],
                Rank = data[46],
                Gold = S32(data, 48)
            },
            NpcAutoDataLength => new Tes3ActorData
            {
                NpcDataLength = data.Length,
                IsAutoCalculated = true,
                Level = U16(data, 0),
                Disposition = data[2],
                Reputation = data[3],
                Rank = data[4],
                Gold = S32(data, 8)
            },
            _ => new Tes3ActorData { NpcDataLength = data.Length }
        };
    }

    /// <summary>
    ///     CREA NPDT, 96 bytes of 24 s32 (Tes3Schema.g.cs:384-418): type, level, 8 attributes, health, magicka,
    ///     fatigue, soul, the skills Combat, Magic and Stealth, three attack pairs, barter gold.
    /// </summary>
    private static Tes3ActorData ReadCreatureData(byte[] data)
    {
        if (data.Length != CreatureDataLength)
        {
            return new Tes3ActorData { NpcDataLength = data.Length };
        }

        var attacks = new List<Tes3AttackRange>(3);
        for (var i = 0; i < 3; i++)
        {
            attacks.Add(new Tes3AttackRange { Minimum = S32(data, 68 + (i * 8)), Maximum = S32(data, 72 + (i * 8)) });
        }

        return new Tes3ActorData
        {
            NpcDataLength = data.Length,
            CreatureType = S32(data, 0),
            Level = S32(data, 4),
            Attributes = Int32s(data, 8, 8),
            Health = S32(data, 40),
            Magicka = S32(data, 44),
            Fatigue = S32(data, 48),
            Soul = S32(data, 52),
            Skills = Int32s(data, 56, 3),
            Attacks = attacks,
            Gold = S32(data, 92)
        };
    }

    private static Tes3WeaponData ReadWeapon(List<RawSubrecord> subrecords)
    {
        var weapon = new Tes3WeaponData();
        string? model = null;
        string? script = null;
        string? icon = null;
        string? enchantment = null;
        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "MODL":
                    model = Text(data);
                    break;
                case "SCRI":
                    script = Text(data);
                    break;
                case "ITEX":
                    icon = Text(data);
                    break;
                case "ENAM":
                    enchantment = Text(data);
                    break;
                case "WPDT":
                    weapon = ReadWeaponData(data);
                    break;
            }
        }

        return weapon with { Model = model, Script = script, Icon = icon, Enchantment = enchantment };
    }

    /// <summary>WPDT, 32 bytes (Tes3Schema.g.cs:1613-1645).</summary>
    private static Tes3WeaponData ReadWeaponData(byte[] data)
    {
        if (data.Length != WeaponDataLength)
        {
            return new Tes3WeaponData { DataLength = data.Length };
        }

        return new Tes3WeaponData
        {
            DataLength = data.Length,
            Weight = F32(data, 0),
            Value = U32(data, 4),
            Type = U16(data, 8),
            Health = U16(data, 10),
            Speed = F32(data, 12),
            Reach = F32(data, 16),
            EnchantingCharge = U16(data, 20),
            ChopMinimum = data[22],
            ChopMaximum = data[23],
            SlashMinimum = data[24],
            SlashMaximum = data[25],
            ThrustMinimum = data[26],
            ThrustMaximum = data[27],
            Flags = U32(data, 28)
        };
    }

    /// <summary>
    ///     ARMO: AODT, 24 bytes (Tes3Schema.g.cs:157-168), and the body parts (:170-178): an INDX starts a part, the
    ///     BNAM and CNAM after it are that part's male and female models; a BNAM or CNAM before any INDX is ignored.
    /// </summary>
    private static Tes3ArmorData ReadArmor(List<RawSubrecord> subrecords)
    {
        var armor = new Tes3ArmorData();
        string? model = null;
        string? script = null;
        string? icon = null;
        string? enchantment = null;
        var parts = new List<Tes3ArmorPart>();
        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "MODL":
                    model = Text(data);
                    break;
                case "SCRI":
                    script = Text(data);
                    break;
                case "ITEX":
                    icon = Text(data);
                    break;
                case "ENAM":
                    enchantment = Text(data);
                    break;
                case "AODT":
                    armor = ReadArmorData(data);
                    break;
                default:
                    ReadPart(sub, parts);
                    break;
            }
        }

        return armor with { Model = model, Script = script, Icon = icon, Enchantment = enchantment, Parts = parts };
    }

    /// <summary>
    ///     One step of the ARMO and CLOT body-part sequence (Tes3Schema.g.cs:170-178, :341-349): an INDX starts a
    ///     part, the BNAM and CNAM after it are that part's male and female models; a BNAM or CNAM before any INDX,
    ///     and every other subrecord, is ignored.
    /// </summary>
    private static void ReadPart(RawSubrecord sub, List<Tes3ArmorPart> parts)
    {
        var data = sub.Data;
        switch (sub.Signature)
        {
            case "INDX" when data.Length >= 1:
                parts.Add(new Tes3ArmorPart { BodyPart = data[0] });
                break;
            case "BNAM" when parts.Count > 0:
                parts[^1] = parts[^1] with { Male = Text(data) };
                break;
            case "CNAM" when parts.Count > 0:
                parts[^1] = parts[^1] with { Female = Text(data) };
                break;
        }
    }

    /// <summary>
    ///     BODY: MODL, FNAM (the skin race) and BYDT, 4 bytes (Tes3Schema.g.cs:183-197): part, vampire, flags, part
    ///     type. Any other BYDT length keeps only its length.
    /// </summary>
    private static Tes3BodyPartData ReadBodyPart(List<RawSubrecord> subrecords)
    {
        var body = new Tes3BodyPartData();
        string? model = null;
        string? skinRace = null;
        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "MODL":
                    model = Text(data);
                    break;
                case "FNAM":
                    skinRace = Text(data);
                    break;
                case "BYDT" when data.Length == BodyPartDataLength:
                    body = new Tes3BodyPartData
                    {
                        DataLength = data.Length,
                        Part = data[0],
                        Vampire = data[1] != 0,
                        Flags = data[2],
                        PartType = data[3]
                    };
                    break;
                case "BYDT":
                    body = new Tes3BodyPartData { DataLength = data.Length };
                    break;
            }
        }

        return body with { Model = model, SkinRace = skinRace };
    }

    /// <summary>
    ///     RACE: RADT, 140 bytes (Tes3Schema.g.cs:1197-1278): the heights at +120 and +124, the weights at +128 and
    ///     +132, the flags at +136. Any other length keeps only its length.
    /// </summary>
    private static Tes3RaceData ReadRace(List<RawSubrecord> subrecords)
    {
        var race = new Tes3RaceData();
        foreach (var sub in subrecords)
        {
            if (sub.Signature != "RADT")
            {
                continue;
            }

            var data = sub.Data;
            race = data.Length != RaceDataLength
                ? new Tes3RaceData { DataLength = data.Length }
                : new Tes3RaceData
                {
                    DataLength = data.Length,
                    HeightMale = F32(data, 120),
                    HeightFemale = F32(data, 124),
                    WeightMale = F32(data, 128),
                    WeightFemale = F32(data, 132),
                    Flags = U32(data, 136)
                };
        }

        return race;
    }

    /// <summary>
    ///     CLOT: MODL, CTDT, 12 bytes (Tes3Schema.g.cs:325-353: the type is its first s32, the value the u16 at +8),
    ///     and the body parts read by <see cref="ReadPart" /> exactly as ARMO's. Any other CTDT length keeps only its
    ///     length.
    /// </summary>
    private static Tes3ClothingData ReadClothing(List<RawSubrecord> subrecords)
    {
        string? model = null;
        var length = 0;
        int? type = null;
        int? value = null;
        var parts = new List<Tes3ArmorPart>();
        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "MODL":
                    model = Text(data);
                    break;
                case "CTDT":
                    length = data.Length;
                    type = data.Length == ClothingDataLength ? S32(data, 0) : null;
                    value = data.Length == ClothingDataLength ? U16(data, 8) : null;
                    break;
                default:
                    ReadPart(sub, parts);
                    break;
            }
        }

        return new Tes3ClothingData { Model = model, DataLength = length, Type = type, Value = value, Parts = parts };
    }

    /// <summary>GMST: INTV (4 bytes), FLTV (4 bytes) or STRV; the last readable one wins.</summary>
    private static Tes3GameSettingData ReadGameSetting(List<RawSubrecord> subrecords)
    {
        var setting = new Tes3GameSettingData();
        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            setting = sub.Signature switch
            {
                "INTV" when data.Length == 4 => new Tes3GameSettingData
                {
                    Kind = Tes3GameSettingKind.Int,
                    IntValue = S32(data, 0)
                },
                "FLTV" when data.Length == 4 => new Tes3GameSettingData
                {
                    Kind = Tes3GameSettingKind.Float,
                    FloatValue = F32(data, 0)
                },
                "STRV" => new Tes3GameSettingData { Kind = Tes3GameSettingKind.String, StringValue = Text(data) },
                _ => setting
            };
        }

        return setting;
    }

    private static Tes3ArmorData ReadArmorData(byte[] data)
    {
        if (data.Length != ArmorDataLength)
        {
            return new Tes3ArmorData { DataLength = data.Length };
        }

        return new Tes3ArmorData
        {
            DataLength = data.Length,
            Type = U32(data, 0),
            Weight = F32(data, 4),
            Value = U32(data, 8),
            Health = U32(data, 12),
            EnchantingCharge = U32(data, 16),
            ArmorRating = U32(data, 20)
        };
    }

    private static string Text(byte[] data)
    {
        return EsmStringUtils.ReadNullTermString(data.AsSpan());
    }

    private static int U16(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2));
    }

    private static uint U32(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
    }

    private static int S32(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
    }

    private static float F32(byte[] data, int offset)
    {
        return BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset, 4));
    }

    private static int[] Bytes(byte[] data, int offset, int count)
    {
        var values = new int[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = data[offset + i];
        }

        return values;
    }

    private static int[] Int32s(byte[] data, int offset, int count)
    {
        var values = new int[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = S32(data, offset + (i * 4));
        }

        return values;
    }
}
