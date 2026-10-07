using BethesdaMultitool.Core.Formats.Esm.Enums;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;

/// <summary>
///     Parsed Armor record.
///     Aggregates data from ARMO main record header, DATA (12 bytes), DNAM (12 bytes),
///     BMDT (8 bytes), ETYP (4 bytes).
/// </summary>
public record ArmorRecord : IReflectedEsmModel
{
    /// <summary>FormID of the armor record.</summary>
    public uint FormId { get; init; }

    /// <summary>Editor ID.</summary>
    public string? EditorId { get; init; }

    /// <summary>Display name.</summary>
    public string? FullName { get; init; }

    /// <summary>Explicit attached script FormID from the stored SCRI subrecord.</summary>
    public uint? ScriptFormId { get; init; }

    // DATA subrecord (12 bytes): Value, Health, Weight
    /// <summary>Base value in caps.</summary>
    public int Value { get; init; }

    /// <summary>Armor health/condition.</summary>
    public int Health { get; init; }

    /// <summary>Weight in units.</summary>
    public float Weight { get; init; }

    // DNAM subrecord (12 bytes): DR (int16), DT (float)
    /// <summary>Damage Threshold (DT) — the primary armor stat in Fallout New Vegas.</summary>
    public float DamageThreshold { get; init; }

    /// <summary>Damage Resistance (DR) — deprecated in FNV, typically 0.</summary>
    public int DamageResistance { get; init; }

    // BMDT subrecord (8 bytes): BipedFlags (uint32), GeneralFlags (uint8)
    /// <summary>Biped slot flags — which body slots the armor occupies (BMDT bytes 0-3).</summary>
    public uint BipedFlags { get; init; }

    /// <summary>General armor flags — Power Armor, Non-Playable, Heavy (BMDT byte 4).</summary>
    public byte GeneralFlags { get; init; }

    // ETYP subrecord (4 bytes): Equipment Type (int32)
    /// <summary>Equipment type — determines hotkey icon category.</summary>
    public EquipmentType EquipmentType { get; init; } = EquipmentType.None;

    /// <summary>Human-readable equipment type name.</summary>
    public string EquipmentTypeName => EquipmentType switch
    {
        EquipmentType.None => "None",
        EquipmentType.BigGuns => "Big Guns",
        EquipmentType.EnergyWeapons => "Energy Weapons",
        EquipmentType.SmallGuns => "Small Guns",
        EquipmentType.MeleeWeapons => "Melee Weapons",
        EquipmentType.UnarmedWeapon => "Unarmed Weapon",
        EquipmentType.ThrownWeapons => "Thrown Weapons",
        EquipmentType.Mine => "Mine",
        EquipmentType.BodyWear => "Body Wear",
        EquipmentType.HeadWear => "Head Wear",
        EquipmentType.HandWear => "Hand Wear",
        EquipmentType.Chems => "Chems",
        EquipmentType.Stimpack => "Stimpack",
        EquipmentType.Food => "Food",
        EquipmentType.Alcohol => "Alcohol",
        _ => $"Unknown ({(int)EquipmentType})"
    };

    /// <summary>
    ///     Worn/biped model file path from the legacy <c>MODL</c> subrecord. In Skyrim and the
    ///     Fallout 4-family formats, a four-byte ARMO <c>MODL</c> is an ARMA FormID instead and is
    ///     deliberately not stored here.
    /// </summary>
    public string? ModelPath { get; init; }

    /// <summary>
    ///     Preferred dropped/world model file path (<c>MOD2</c>, falling back to <c>MOD4</c>).
    ///     World rendering must prefer this over the worn/biped <see cref="ModelPath" />.
    /// </summary>
    public string? WorldModelPath { get; init; }

    /// <summary>Object bounds (OBND subrecord).</summary>
    public ObjectBounds? Bounds { get; init; }

    /// <summary>Inventory image path from ICON subrecord.</summary>
    public string? IconPath { get; init; }

    /// <summary>Message icon path from MICO subrecord.</summary>
    public string? MessageIconPath { get; init; }

    /// <summary>Texture hash data from MODT subrecord (opaque bytes — engine validates).</summary>
    public byte[]? TextureHashData { get; init; }

    /// <summary>Offset in the dump where this record was found.</summary>
    public long Offset { get; init; }

    /// <summary>Whether the record was detected as big-endian (Xbox 360).</summary>
    public bool IsBigEndian { get; init; }
}
