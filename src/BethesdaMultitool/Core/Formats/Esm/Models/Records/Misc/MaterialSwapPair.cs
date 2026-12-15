namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>One substitution of a material swap record (BNAM, SNAM, CNAM), with both paths normalized.</summary>
/// <param name="Original">The material a model names; it may hold <c>*</c> and <c>?</c>.</param>
/// <param name="Replacement">The material it gets instead, or null when the record names none.</param>
/// <param name="ColorRemappingIndex">The palette row the material gets, or null when the record stores none.</param>
public readonly record struct MaterialSwapPair(
    string Original, string? Replacement, float? ColorRemappingIndex = null) : IReflectedEsmModel;
