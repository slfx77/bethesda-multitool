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
    public uint? MaleTextureSetFormId { get; init; }
    public uint? FemaleTextureSetFormId { get; init; }
    public bool MaleAlternateTextures { get; init; }
    public bool FemaleAlternateTextures { get; init; }
}
