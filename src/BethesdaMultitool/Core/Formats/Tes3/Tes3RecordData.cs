namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Morrowind values a <see cref="Tes3RecordParser" /> reads from a record's stored subrecords (xEdit's TES3
///     layouts, Tes3Schema.g.cs and wbDefinitionsTES3.pas). Present on every TES3
///     <see cref="Esm.Models.Records.Misc.GenericEsmRecord" />; <see cref="Actor" />, <see cref="Weapon" /> or
///     <see cref="Armor" /> is set for NPC_ and CREA, WEAP, ARMO. Outside the model namespace on purpose: the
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
