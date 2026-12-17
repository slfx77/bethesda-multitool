using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned NPC_ record data.
/// </summary>
internal sealed class NpcScanEntry
{
    public string? EditorId { get; init; }
    public string? FullName { get; init; }
    public uint? RaceFormId { get; init; }
    public uint? VoiceTypeFormId { get; init; }
    public uint? SkinFormId { get; init; }
    public uint? DefaultOutfitFormId { get; init; }
    public float? Weight { get; init; }
    public Vector3? BodyTint { get; init; }
    /// <summary>The stored body tint of Fallout 4 and 76 (QNAM), as <see cref="Fallout4ActorSkinTint.FromRecord" /> reads it.</summary>
    public Vector4? Fallout4BodyTint { get; init; }
    /// <summary>How a Fallout 4 or 76 record changes the bones of the face; null when it changes none.</summary>
    public Fallout4FaceShape? Fallout4Face { get; init; }
    public bool IsFemale { get; init; }
    /// <summary>
    ///     The raw ACBS flags (offset 0). Fallout 3 and New Vegas read the all-races preset bit 0x00400000 from it to
    ///     name the facemod.
    /// </summary>
    public uint AcbsFlags { get; init; }
    /// <summary>Original Skyrim ACBS flag 0x80000; changes the animation project, never the skeletal model sex.</summary>
    public bool UsesOppositeGenderAnimations { get; init; }
    public uint? HairFormId { get; init; }
    public uint? EyesFormId { get; init; }
    public List<uint>? HeadPartFormIds { get; init; }
    public uint? HairColor { get; init; }
    public float? HairLength { get; init; }
    public float[]? FaceGenSymmetric { get; init; }
    public float[]? FaceGenAsymmetric { get; init; }
    public float[]? FaceGenTexture { get; init; }
    public byte[]? SpecialStats { get; init; }
    public byte[]? Skills { get; init; }
    public List<InventoryItem>? InventoryItems { get; init; }
    public List<uint>? PackageFormIds { get; init; }

    /// <summary>Skyrim: the spells and abilities that the record gives (SPLO).</summary>
    public IReadOnlyList<uint> AbilityFormIds { get; init; } = [];

    /// <summary>Skyrim: the scripts of the record (VMAD).</summary>
    internal IReadOnlyList<SkyrimEffectScript> Scripts { get; init; } = [];

    public uint? TemplateFormId { get; init; }
    public ushort TemplateFlags { get; init; }

    /// <summary>Skyrim's stored level (ACBS offset 8): the level, or thousandths of the player's under ACBS flag 0x80.</summary>
    public ushort Level { get; init; }

    /// <summary>The lowest level of a Skyrim person that grows with the player (ACBS offset 10).</summary>
    public ushort LowestLevel { get; init; }

    /// <summary>The highest level of such a person, 0 for no limit (ACBS offset 12).</summary>
    public ushort HighestLevel { get; init; }

    /// <summary>Fallout 4: the template of each flagged group (TPTA), 0 where <see cref="TemplateFormId" /> applies.</summary>
    public IReadOnlyList<uint>? TemplateGroupFormIds { get; init; }

    /// <summary>Fallout 4 and 76: the person's own keywords (KWDA).</summary>
    public IReadOnlyList<uint> KeywordFormIds { get; init; } = [];
    public uint? CombatStyleFormId { get; init; }
}
