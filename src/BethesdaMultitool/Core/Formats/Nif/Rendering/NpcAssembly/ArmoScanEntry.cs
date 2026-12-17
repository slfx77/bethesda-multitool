using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned ARMO/CLOT record data (biped model paths for rendering).
/// </summary>
internal sealed class ArmoScanEntry
{
    public string? EditorId { get; init; }
    public bool IsClothing { get; init; }
    /// <summary>The record's armor rating as stored, in hundredths: Oblivion DATA, Fallout 3 / New Vegas DNAM.</summary>
    public ushort BaseArmorRating { get; init; }
    public uint BaseValue { get; init; }
    /// <summary>New Vegas DNAM damage threshold; zero for Fallout 3 and for a four-byte DNAM.</summary>
    public float DamageThreshold { get; init; }
    /// <summary>Fallout 3 / New Vegas DATA health: the item's condition when fully repaired.</summary>
    public int Health { get; init; }
    public uint BipedFlags { get; init; }
    public byte GeneralFlags { get; init; }
    public string? MaleBipedModelPath { get; init; }
    public string? FemaleBipedModelPath { get; init; }
    public uint? BipedModelListFormId { get; init; }
    public IReadOnlyList<uint> AddonFormIds { get; init; } = [];
    /// <summary>Fallout 4 / 76: the index (INDX) of each armature of <see cref="AddonFormIds" />, in the same order.</summary>
    public IReadOnlyList<ushort> AddonIndices { get; init; } = [];
    /// <summary>Fallout 4 / 76: the armor's own armature index (FNAM), which picks the armatures it is worn with.</summary>
    public ushort BaseAddonIndex { get; init; }
    public uint? TemplateArmorFormId { get; init; }
    /// <summary>Fallout 4: the material swaps of the armor's own set, put on after those of its armatures.</summary>
    public IReadOnlyList<uint> MaterialSwapFormIds { get; init; } = [];
    /// <summary>Original Skyrim ETYP proof; null means this source was not qualified.</summary>
    public OriginalSkyrimEquipmentType? EquipmentType { get; init; }
    /// <summary>Fallout 3 / New Vegas: the male biped model's (MODL) complete MODS list, stored order.</summary>
    public IReadOnlyList<AlternateTextureEntry> MaleBipedAlternateTextures { get; init; } = [];
    /// <summary>Fallout 3 / New Vegas: the female biped model's (MOD3) complete MO3S list in stored order.</summary>
    public IReadOnlyList<AlternateTextureEntry> FemaleBipedAlternateTextures { get; init; } = [];
    /// <summary>Duplicate or malformed MODS declarations; the list is then empty, never a decoded prefix.</summary>
    public IReadOnlyList<string> MaleBipedAlternateTextureIssues { get; init; } = [];
    /// <summary>Duplicate or malformed MO3S declarations.</summary>
    public IReadOnlyList<string> FemaleBipedAlternateTextureIssues { get; init; } = [];

    public bool IsPowerArmor => (GeneralFlags & 0x20) != 0;
}
