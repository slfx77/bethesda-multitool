namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Morrowind values a <see cref="Tes3RecordParser" /> reads from a record's stored subrecords (xEdit's TES3
///     layouts, Tes3Schema.g.cs and wbDefinitionsTES3.pas). Present on every TES3
///     <see cref="Esm.Models.Records.Misc.GenericEsmRecord" />; <see cref="Actor" />, <see cref="Weapon" /> or
///     <see cref="Armor" />, <see cref="BodyPart" />, <see cref="Race" />, <see cref="Clothing" /> or
///     <see cref="GameSetting" /> is set for NPC_ and CREA, WEAP, ARMO, BODY, RACE, CLOT, GMST. Outside the model
///     namespace on purpose: the
///     reflective walks (the FormID rebaser, the asset-path collector) share it as a value and never descend into
///     it, so it carries no reflection marker and is read only by the TES3 views.
/// </summary>
public sealed record Tes3RecordData
{
    /// <summary>The shared instance of a type without curated values (and of an unreadable record).</summary>
    internal static readonly Tes3RecordData Empty = new();

    /// <summary>The NPC_ or CREA values; null for every other type.</summary>
    public Tes3ActorData? Actor { get; init; }

    /// <summary>The WEAP values; null for every other type.</summary>
    public Tes3WeaponData? Weapon { get; init; }

    /// <summary>The ARMO values; null for every other type.</summary>
    public Tes3ArmorData? Armor { get; init; }

    /// <summary>The BODY values; null for every other type.</summary>
    public Tes3BodyPartData? BodyPart { get; init; }

    /// <summary>The RACE values; null for every other type.</summary>
    public Tes3RaceData? Race { get; init; }

    /// <summary>The CLOT values; null for every other type.</summary>
    public Tes3ClothingData? Clothing { get; init; }

    /// <summary>The stored REGN WEAT payload, in original weather-index order.</summary>
    public byte[]? RegionWeatherChances { get; init; }

    /// <summary>The GMST values; null for every other type.</summary>
    public Tes3GameSettingData? GameSetting { get; init; }

    /// <summary>
    ///     A DELE subrecord or the record's deleted flag (0x20): the id index never links this definition.
    /// </summary>
    public bool Deleted { get; init; }
}

/// <summary>An NPC_ or CREA as stored (NPDT, AIDT, NPCO, NPCS, DODT and the string subrecords).</summary>
public sealed record Tes3ActorData
{
    /// <summary>MODL.</summary>
    public string? Model { get; init; }

    /// <summary>NPC_ RNAM.</summary>
    public string? Race { get; init; }

    /// <summary>NPC_ CNAM.</summary>
    public string? Class { get; init; }

    /// <summary>NPC_ ANAM (Morrowind.esm stores it empty on an NPC without a faction).</summary>
    public string? Faction { get; init; }

    /// <summary>NPC_ BNAM.</summary>
    public string? HeadBodyPart { get; init; }

    /// <summary>NPC_ KNAM.</summary>
    public string? HairBodyPart { get; init; }

    /// <summary>CREA CNAM.</summary>
    public string? SoundGeneratorCreature { get; init; }

    /// <summary>SCRI.</summary>
    public string? Script { get; init; }

    /// <summary>FLAG (4 bytes).</summary>
    public uint? Flags { get; init; }

    /// <summary>XSCL (4 bytes).</summary>
    public float? Scale { get; init; }

    /// <summary>The NPDT length as stored (0 = none).</summary>
    public int NpcDataLength { get; init; }

    /// <summary>
    ///     An NPC_ NPDT of 12 bytes: the plugin stores level, disposition, reputation, rank and gold only.
    /// </summary>
    public bool IsAutoCalculated { get; init; }

    /// <summary>CREA NPDT +0.</summary>
    public int? CreatureType { get; init; }

    /// <summary>NPDT level.</summary>
    public int? Level { get; init; }

    /// <summary>The eight attributes in xEdit's order; empty when not stored.</summary>
    public IReadOnlyList<int> Attributes { get; init; } = [];

    /// <summary>NPC_ 27 skills; CREA 3 (Combat, Magic, Stealth); empty when not stored.</summary>
    public IReadOnlyList<int> Skills { get; init; } = [];

    /// <summary>NPDT health.</summary>
    public int? Health { get; init; }

    /// <summary>NPDT magicka.</summary>
    public int? Magicka { get; init; }

    /// <summary>NPDT fatigue.</summary>
    public int? Fatigue { get; init; }

    /// <summary>CREA soul.</summary>
    public int? Soul { get; init; }

    /// <summary>NPC_ disposition.</summary>
    public int? Disposition { get; init; }

    /// <summary>NPC_ reputation.</summary>
    public int? Reputation { get; init; }

    /// <summary>NPC_ faction rank.</summary>
    public int? Rank { get; init; }

    /// <summary>NPC_ gold, CREA barter gold.</summary>
    public int? Gold { get; init; }

    /// <summary>CREA attacks, three (minimum, maximum) pairs.</summary>
    public IReadOnlyList<Tes3AttackRange> Attacks { get; init; } = [];

    /// <summary>AIDT hello.</summary>
    public int? Hello { get; init; }

    /// <summary>AIDT fight.</summary>
    public int? Fight { get; init; }

    /// <summary>AIDT flee.</summary>
    public int? Flee { get; init; }

    /// <summary>AIDT alarm.</summary>
    public int? Alarm { get; init; }

    /// <summary>AIDT service flags.</summary>
    public uint? ServiceFlags { get; init; }

    /// <summary>NPCO entries in stored order.</summary>
    public IReadOnlyList<Tes3InventoryItem> Inventory { get; init; } = [];

    /// <summary>NPCS entries in stored order.</summary>
    public IReadOnlyList<string> Spells { get; init; } = [];

    /// <summary>DODT entries (with the DNAM after each) in stored order.</summary>
    public IReadOnlyList<Tes3TravelDestination> Travel { get; init; } = [];
}

/// <summary>One CREA attack: minimum and maximum damage.</summary>
public sealed record Tes3AttackRange
{
    /// <summary>Minimum damage.</summary>
    public int Minimum { get; init; }

    /// <summary>Maximum damage.</summary>
    public int Maximum { get; init; }
}

/// <summary>One NPCO entry. The count is signed: Morrowind.esm stores 2,329 negative counts of 21,847.</summary>
public sealed record Tes3InventoryItem
{
    /// <summary>The stored count (signed).</summary>
    public int Count { get; init; }

    /// <summary>The item's editor id.</summary>
    public string Item { get; init; } = "";
}

/// <summary>One DODT travel destination and the DNAM that names its cell.</summary>
public sealed record Tes3TravelDestination
{
    /// <summary>Position X.</summary>
    public float X { get; init; }

    /// <summary>Position Y.</summary>
    public float Y { get; init; }

    /// <summary>Position Z.</summary>
    public float Z { get; init; }

    /// <summary>The DNAM after the DODT; null for an exterior destination.</summary>
    public string? Cell { get; init; }
}

/// <summary>A WEAP as stored (WPDT and the string subrecords).</summary>
public sealed record Tes3WeaponData
{
    /// <summary>MODL.</summary>
    public string? Model { get; init; }

    /// <summary>SCRI.</summary>
    public string? Script { get; init; }

    /// <summary>ITEX.</summary>
    public string? Icon { get; init; }

    /// <summary>ENAM.</summary>
    public string? Enchantment { get; init; }

    /// <summary>The WPDT length; the values below are set only when it is 32.</summary>
    public int DataLength { get; init; }

    /// <summary>Weight.</summary>
    public float? Weight { get; init; }

    /// <summary>Value.</summary>
    public uint? Value { get; init; }

    /// <summary>Weapon type (u16).</summary>
    public int? Type { get; init; }

    /// <summary>Health (u16).</summary>
    public int? Health { get; init; }

    /// <summary>Speed.</summary>
    public float? Speed { get; init; }

    /// <summary>Reach.</summary>
    public float? Reach { get; init; }

    /// <summary>Enchanting charge (u16).</summary>
    public int? EnchantingCharge { get; init; }

    /// <summary>Chop minimum.</summary>
    public int? ChopMinimum { get; init; }

    /// <summary>Chop maximum.</summary>
    public int? ChopMaximum { get; init; }

    /// <summary>Slash minimum.</summary>
    public int? SlashMinimum { get; init; }

    /// <summary>Slash maximum.</summary>
    public int? SlashMaximum { get; init; }

    /// <summary>Thrust minimum.</summary>
    public int? ThrustMinimum { get; init; }

    /// <summary>Thrust maximum.</summary>
    public int? ThrustMaximum { get; init; }

    /// <summary>Weapon flags.</summary>
    public uint? Flags { get; init; }
}

/// <summary>An ARMO as stored (AODT, the INDX/BNAM/CNAM parts and the string subrecords).</summary>
public sealed record Tes3ArmorData
{
    /// <summary>MODL.</summary>
    public string? Model { get; init; }

    /// <summary>SCRI.</summary>
    public string? Script { get; init; }

    /// <summary>ITEX.</summary>
    public string? Icon { get; init; }

    /// <summary>ENAM.</summary>
    public string? Enchantment { get; init; }

    /// <summary>The AODT length; the values below are set only when it is 24.</summary>
    public int DataLength { get; init; }

    /// <summary>Armor type.</summary>
    public uint? Type { get; init; }

    /// <summary>Weight.</summary>
    public float? Weight { get; init; }

    /// <summary>Value.</summary>
    public uint? Value { get; init; }

    /// <summary>Health.</summary>
    public uint? Health { get; init; }

    /// <summary>Enchanting charge.</summary>
    public uint? EnchantingCharge { get; init; }

    /// <summary>Armor rating.</summary>
    public uint? ArmorRating { get; init; }

    /// <summary>The body parts in stored order.</summary>
    public IReadOnlyList<Tes3ArmorPart> Parts { get; init; } = [];
}

/// <summary>One ARMO (or CLOT) body part: the INDX byte and the BNAM / CNAM after it.</summary>
public sealed record Tes3ArmorPart
{
    /// <summary>The INDX byte.</summary>
    public int BodyPart { get; init; }

    /// <summary>BNAM, the male part.</summary>
    public string? Male { get; init; }

    /// <summary>CNAM, the female part.</summary>
    public string? Female { get; init; }
}

/// <summary>
///     A BODY as stored (MODL, FNAM, BYDT; xEdit's layout, Tes3Schema.g.cs:183-197). The four BYDT bytes and the
///     FNAM skin race are xEdit's layout, measured to hold on every BODY of Morrowind.esm (1,125 of 1,125 BYDT of 4
///     bytes; part, vampire, flag and type values as the design's census_mw.json counts them).
/// </summary>
public sealed record Tes3BodyPartData
{
    /// <summary>BYDT +2 bit 0: the female part.</summary>
    public const int FemaleFlag = 0x1;

    /// <summary>BYDT +2 bit 1: not playable.</summary>
    public const int NotPlayableFlag = 0x2;

    /// <summary>MODL.</summary>
    public string? Model { get; init; }

    /// <summary>FNAM: the race whose skin this part is (wbDefinitionsTES3.pas:980).</summary>
    public string? SkinRace { get; init; }

    /// <summary>The BYDT length; the values below are set only when it is 4 (1,125 of 1,125 retail).</summary>
    public int DataLength { get; init; }

    /// <summary>BYDT +0: the part (0 head .. 14 tail).</summary>
    public int? Part { get; init; }

    /// <summary>BYDT +1 non-zero: the vampire variant.</summary>
    public bool Vampire { get; init; }

    /// <summary>BYDT +2: 0x1 female, 0x2 not playable.</summary>
    public int? Flags { get; init; }

    /// <summary>BYDT +3: 0 skin, 1 clothing, 2 armor.</summary>
    public int? PartType { get; init; }

    /// <summary>Whether the female flag is set.</summary>
    public bool IsFemale => Flags is { } flags && (flags & FemaleFlag) != 0;
}

/// <summary>
///     A RACE's RADT, 140 bytes (xEdit's layout, Tes3Schema.g.cs:1197-1278: seven skill bonuses, eight attribute
///     pairs, then the height pair at +120, the weight pair at +128 and the flags at +136). The offsets are measured
///     on all 10 races of Morrowind.esm (the design's census_mw.json: RADT 140 bytes, flags 1, or 3 for Argonian and
///     Khajiit).
/// </summary>
public sealed record Tes3RaceData
{
    /// <summary>RADT flags bit 0: playable.</summary>
    public const uint PlayableFlag = 0x1;

    /// <summary>RADT flags bit 1: beast race.</summary>
    public const uint BeastFlag = 0x2;

    /// <summary>The RADT length; the values below are set only when it is 140.</summary>
    public int DataLength { get; init; }

    /// <summary>RADT +136: the race flags.</summary>
    public uint? Flags { get; init; }

    /// <summary>RADT +120: the male height.</summary>
    public float? HeightMale { get; init; }

    /// <summary>RADT +124: the female height.</summary>
    public float? HeightFemale { get; init; }

    /// <summary>RADT +128: the male weight.</summary>
    public float? WeightMale { get; init; }

    /// <summary>RADT +132: the female weight.</summary>
    public float? WeightFemale { get; init; }

    /// <summary>Whether the beast flag is set (Argonian and Khajiit: flags 3).</summary>
    public bool IsBeast => Flags is { } flags && (flags & BeastFlag) != 0;
}

/// <summary>
///     A CLOT as stored (CTDT and the INDX/BNAM/CNAM parts; xEdit's layout, Tes3Schema.g.cs:325-353). The parts are
///     read exactly as ARMO's are.
/// </summary>
public sealed record Tes3ClothingData
{
    /// <summary>MODL.</summary>
    public string? Model { get; init; }

    /// <summary>The CTDT length; <see cref="Type" /> is set only when it is 12.</summary>
    public int DataLength { get; init; }

    /// <summary>
    ///     CTDT +0: 0 pants, 1 shoes, 2 shirt, 3 belt, 4 robe, 5 right glove, 6 left glove, 7 skirt, 8 ring,
    ///     9 amulet (xEdit's wbClothingTypeEnum).
    /// </summary>
    public int? Type { get; init; }

    /// <summary>
    ///     CTDT +8, u16: the value the auto-equip compares (A R3.16); set only when CTDT is 12 bytes (510 of 510
    ///     retail).
    /// </summary>
    public int? Value { get; init; }

    /// <summary>The body parts in stored order.</summary>
    public IReadOnlyList<Tes3ArmorPart> Parts { get; init; } = [];
}

/// <summary>Which value subrecord a GMST stores (measured: NAME then at most one of INTV, FLTV, STRV).</summary>
public enum Tes3GameSettingKind
{
    /// <summary>No value subrecord (some string settings store NAME only).</summary>
    None,

    /// <summary>INTV, 4 bytes, s32.</summary>
    Int,

    /// <summary>FLTV, 4 bytes, float.</summary>
    Float,

    /// <summary>STRV, any length.</summary>
    String
}

/// <summary>A GMST as stored: its value subrecord (the last INTV, FLTV or STRV of a readable length).</summary>
public sealed record Tes3GameSettingData
{
    /// <summary>Which value subrecord the setting stores.</summary>
    public Tes3GameSettingKind Kind { get; init; }

    /// <summary>INTV as an s32; set only for <see cref="Tes3GameSettingKind.Int" />.</summary>
    public int? IntValue { get; init; }

    /// <summary>FLTV as a float; set only for <see cref="Tes3GameSettingKind.Float" />.</summary>
    public float? FloatValue { get; init; }

    /// <summary>
    ///     STRV to its first zero byte (or its end); set only for <see cref="Tes3GameSettingKind.String" />.
    /// </summary>
    public string? StringValue { get; init; }
}
