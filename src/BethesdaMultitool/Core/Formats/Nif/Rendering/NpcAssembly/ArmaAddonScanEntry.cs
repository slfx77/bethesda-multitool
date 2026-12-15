using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Scanned ARMA record data used for skinned hand-to-hand weapon visuals.
/// </summary>
internal sealed class ArmaAddonScanEntry
{
    public string? EditorId { get; init; }
    public uint BipedFlags { get; init; }
    public string? MaleModelPath { get; init; }
    public string? FemaleModelPath { get; init; }
    public uint? RaceFormId { get; init; }
    public IReadOnlyList<uint> AdditionalRaceFormIds { get; init; } = [];
    public byte MalePriority { get; init; }
    public byte FemalePriority { get; init; }
    public byte MaleModelCount { get; init; }
    public byte FemaleModelCount { get; init; }
    public bool MaleWeightSlider { get; init; }
    public bool FemaleWeightSlider { get; init; }
    /// <summary>The finite original-Skyrim DNAM float at offset 8, only when its exact 12-byte field is unique.</summary>
    public float? WeaponAdjustment { get; init; }
    /// <summary>Missing, malformed, nonfinite or duplicate original-Skyrim DNAM evidence; never replaced by zero.</summary>
    public IReadOnlyList<string> WeaponAdjustmentIssues { get; init; } = [];
    public uint? MaleTextureSetFormId { get; init; }
    public uint? FemaleTextureSetFormId { get; init; }
    /// <summary>Fallout 4 and 76: the material swap record (MO2S) of the male worn model.</summary>
    public uint? MaleMaterialSwapFormId { get; init; }
    /// <summary>Fallout 4 and 76: the material swap record (MO3S) of the female worn model.</summary>
    public uint? FemaleMaterialSwapFormId { get; init; }
    /// <summary>Fallout 4 and 76: the palette row (MO2C) of the male worn model's palette materials.</summary>
    public float? MaleColorRemappingIndex { get; init; }
    /// <summary>Fallout 4 and 76: the palette row (MO3C) of the female worn model's palette materials.</summary>
    public float? FemaleColorRemappingIndex { get; init; }
    /// <summary>
    ///     Complete male declarations in authored order. Skyrim: MO2S, whose indices identify native geometry
    ///     traversal positions. Fallout 3 and New Vegas: MODS on MODL.
    /// </summary>
    public IReadOnlyList<AlternateTextureEntry> MaleAlternateTextures { get; init; } = [];
    /// <summary>
    ///     Complete female declarations in authored order. Skyrim: MO3S; Fallout 3 and New Vegas: MO3S on MOD3.
    /// </summary>
    public IReadOnlyList<AlternateTextureEntry> FemaleAlternateTextures { get; init; } = [];
    /// <summary>
    ///     Malformed or ambiguous male declarations (Skyrim MO2S; Fallout 3 and New Vegas MODS on MODL), retained
    ///     instead of accepting a partial texture list.
    /// </summary>
    public IReadOnlyList<string> MaleAlternateTextureIssues { get; init; } = [];
    /// <summary>
    ///     Malformed or ambiguous female declarations (Skyrim MO3S; Fallout 3 and New Vegas MO3S on MOD3), retained
    ///     for the effective model selection.
    /// </summary>
    public IReadOnlyList<string> FemaleAlternateTextureIssues { get; init; } = [];
}
