namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned ARMO/CLOT record data (biped model paths for rendering).
/// </summary>
internal sealed class ArmoScanEntry
{
    public string? EditorId { get; init; }
    public bool IsClothing { get; init; }
    public ushort BaseArmorRating { get; init; }
    public uint BaseValue { get; init; }
    public uint BipedFlags { get; init; }
    public byte GeneralFlags { get; init; }
    public string? MaleBipedModelPath { get; init; }
    public string? FemaleBipedModelPath { get; init; }
    public uint? BipedModelListFormId { get; init; }
    public IReadOnlyList<uint> AddonFormIds { get; init; } = [];
    public uint? TemplateArmorFormId { get; init; }
    /// <summary>Original Skyrim ETYP proof; null means this source was not qualified.</summary>
    public OriginalSkyrimEquipmentType? EquipmentType { get; init; }

    public bool IsPowerArmor => (GeneralFlags & 0x20) != 0;
}
