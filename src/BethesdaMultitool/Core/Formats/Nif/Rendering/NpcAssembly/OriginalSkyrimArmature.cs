using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Authored ARMA selection retained until actual partition/material assembly.</summary>
internal sealed record OriginalSkyrimArmature(
    uint ArmorFormId,
    uint AddonFormId,
    uint Slots,
    byte Priority,
    byte ModelCount,
    string AuthoredModelPath,
    string? RequiredCompanionPath,
    bool IsSkin,
    bool EffectiveFemale,
    TextureSetRecord? TextureSet);
