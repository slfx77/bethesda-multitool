using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The source ARMO/ARMA identities and selected sex's authored skin texture set.</summary>
/// <param name="ArmorFormId">The selected armor record.</param>
/// <param name="AddonFormId">Its selected third-person armature.</param>
/// <param name="TextureSetFormId">The selected NAM0/NAM1 texture-set reference, if authored.</param>
/// <param name="TextureSet">The resolved record, preserving material and inline texture inputs.</param>
internal sealed record FalloutActorArmature(
    uint ArmorFormId,
    uint AddonFormId,
    uint? TextureSetFormId,
    TextureSetRecord? TextureSet)
{
    /// <summary>Whether the female model, texture set and material swap are the ones worn.</summary>
    internal bool IsFemaleModel { get; init; }

    /// <summary>The armature's priority for the selected physical sex.</summary>
    internal byte Priority { get; init; }

    /// <summary>The armor record's own slots, which decide what it hides; its meshes may store fewer.</summary>
    internal uint ArmorBipedFlags { get; init; }

    /// <summary>The selected sex's material swap record (MO2S or MO3S), if authored.</summary>
    internal uint? MaterialSwapFormId { get; init; }

    /// <summary>The material swap records of the armor's own set, which go over that one.</summary>
    internal IReadOnlyList<uint> ArmorMaterialSwapFormIds { get; init; } = [];

    /// <summary>The substitutions of all these records; null when there is none or nothing changes.</summary>
    internal MaterialSwapTable? MaterialSwap { get; init; }

    /// <summary>The palette row of the worn model's palette materials, where the swap stores none of its own.</summary>
    internal float? ColorRemappingIndex { get; init; }
}
