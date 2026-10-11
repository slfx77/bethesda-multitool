using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Binds every lit material of a composed scene to ONE image row per texture variant (<see cref="Share" />).
/// </summary>
/// <remarks>
///     <para>
///         Why: point lights give the placements of one mesh different rows, so a lit read places one document per distinct
///         set of rows (<see cref="Bs6SceneLighting" />), and Shared's composer copies a document's images once per
///         document. A variant used by several documents then has several image rows, every one carrying the same encoded
///         PNG (the read produces each variant once), and the native view decodes and uploads every image a material binds
///         (retail L6 would bind 6,960 rows for 1,374 variants).
///     </para>
///     <para>
///         What: each unlit material bound to a lit variant (an image whose derivation is <see cref="Bs6SceneLighting.RecipeId" />)
///         is rebound to the first image row whose derivation carries the same PNG payload object, every other property
///         kept (<see cref="Bs6SceneLitMaterials" />). No image row is removed or moved, so every index the scene's native
///         rows and composition maps name keeps its meaning; the rows no material binds any more are not decoded.
///     </para>
/// </remarks>
internal static class Bs6SceneLightBindings
{
    /// <summary>Shares the variant image rows of a composed lit scene (see the type remarks).</summary>
    /// <param name="composed">The composed scene.</param>
    /// <returns>The materials and the counts.</returns>
    public static Bs6SceneLightSharing Share(ModelDocument composed)
    {
        ArgumentNullException.ThrowIfNull(composed);
        var first = new Dictionary<SceneImagePayload, int>(ReferenceEqualityComparer.Instance);
        var rows = 0;
        for (var i = 0; i < composed.Images.Count; i++)
        {
            if (VariantPayload(composed.Images[i]) is { } payload)
            {
                rows++;
                first.TryAdd(payload, i);
            }
        }

        var materials = new SceneMaterial[composed.Materials.Count];
        var bound = new HashSet<int>();
        var rebound = 0;
        for (var m = 0; m < materials.Length; m++)
        {
            var material = composed.Materials[m];
            materials[m] = material;
            if (material is not { Unlit: true, Source: null, Texture: { } texture } || texture.ImageIndex < 0 ||
                texture.ImageIndex >= composed.Images.Count ||
                VariantPayload(composed.Images[texture.ImageIndex]) is not { } payload)
            {
                continue;
            }

            var shared = first[payload];
            bound.Add(shared);
            if (shared == texture.ImageIndex)
            {
                continue;
            }

            materials[m] = Bs6SceneLitMaterials.With(material, material.Name, texture with { ImageIndex = shared }, true);
            rebound++;
        }

        return new Bs6SceneLightSharing(materials, rows, bound.Count, rebound);
    }

    /// <summary>The encoded variant an image row holds, or null when it is not a lit variant.</summary>
    private static SceneImagePayload? VariantPayload(SceneImage image)
    {
        return image.Source is
            { Origin: SceneImageOrigin.Derived, Derivation: { Recipe: Bs6SceneLighting.RecipeId, Payload: { } payload } }
            ? payload
            : null;
    }
}
