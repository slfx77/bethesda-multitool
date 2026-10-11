using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The composed lit scene's materials after <see cref="Bs6SceneLightBindings.Share" />, and what sharing did.
/// </summary>
/// <param name="Materials">The composed materials, each lit one bound to the first image row of its variant.</param>
/// <param name="VariantImageRows">Image rows of the composed scene that hold a lit variant (one per placed document).</param>
/// <param name="BoundVariantImages">Distinct variant image rows a material binds after sharing (one per variant).</param>
/// <param name="ReboundMaterials">Materials moved onto an earlier image row of the same variant.</param>
internal sealed record Bs6SceneLightSharing(
    IReadOnlyList<SceneMaterial> Materials,
    int VariantImageRows,
    int BoundVariantImages,
    int ReboundMaterials);
