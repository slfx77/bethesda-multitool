using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>An original fBodyMorphWeaponAdjustMult definition with its unmerged source identity.</summary>
/// <param name="SourceIndex">Position in the retained explicit load order.</param>
/// <param name="SourcePath">Original plugin path supplied by the selected source view.</param>
/// <param name="Record">The original, unrevised GMST record, including local FormID and offset.</param>
internal sealed record OriginalSkyrimWeaponAdjustmentMultiplierCandidate(
    int SourceIndex, string SourcePath, GameSettingRecord Record);
