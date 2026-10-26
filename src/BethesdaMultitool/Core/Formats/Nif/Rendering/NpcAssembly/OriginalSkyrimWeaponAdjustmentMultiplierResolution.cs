namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The original Skyrim pose multiplier, its source proof, or an explicit unavailable result.</summary>
internal sealed class OriginalSkyrimWeaponAdjustmentMultiplierResolution
{
    /// <summary>Owns the resolver's candidate and diagnostic arrays without altering the original GMST records.</summary>
    internal OriginalSkyrimWeaponAdjustmentMultiplierResolution(float? value, bool usesNativeDefault,
        OriginalSkyrimWeaponAdjustmentMultiplierCandidate? winner,
        OriginalSkyrimWeaponAdjustmentMultiplierCandidate[] candidates, string[] diagnostics, string reason)
    {
        Value = value;
        UsesNativeDefault = usesNativeDefault;
        Winner = winner;
        Candidates = Array.AsReadOnly(candidates);
        Diagnostics = Array.AsReadOnly(diagnostics);
        Reason = reason;
    }

    /// <summary>The finite authored value or proved native default; null when source evidence is unavailable.</summary>
    public float? Value { get; }
    /// <summary>True only when a complete valid original-Skyrim source set has no definition of the setting.</summary>
    public bool UsesNativeDefault { get; }
    /// <summary>The selected source definition, or null for a native default or unavailable result.</summary>
    public OriginalSkyrimWeaponAdjustmentMultiplierCandidate? Winner { get; }
    /// <summary>All matching definitions in original source order, including overridden and invalid candidates.</summary>
    public IReadOnlyList<OriginalSkyrimWeaponAdjustmentMultiplierCandidate> Candidates { get; }
    /// <summary>Malformed or ambiguous source definitions, including those overridden by a valid later source.</summary>
    public IReadOnlyList<string> Diagnostics { get; }
    /// <summary>Explains the distinction between an authored override, the native default and unavailable evidence.</summary>
    public string Reason { get; }
}
