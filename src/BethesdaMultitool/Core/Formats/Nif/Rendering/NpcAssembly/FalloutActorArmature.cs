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
    /// <summary>The armature's priority for the selected physical sex.</summary>
    internal byte Priority { get; init; }
}
