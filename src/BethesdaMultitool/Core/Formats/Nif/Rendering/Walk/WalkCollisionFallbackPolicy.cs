using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Walk;

/// <summary>
///     Decides when placed-reference collision may use speculative object bounds or visual triangle
///     soup. Presentation-only geometry is never solid merely because it lacks authored Havok.
/// </summary>
internal static class WalkCollisionFallbackPolicy
{
    public static bool AllowsObjectBoundsFallback(
        string? modelPath, PlacedObjectCategory category = PlacedObjectCategory.Unknown)
    {
        return !IsEffectModel(modelPath, category) &&
               !IsVegetation(category) &&
               !IsSpeedTreeModel(modelPath);
    }

    /// <summary>
    ///     Source-aware gate used when a cached mesh is resolved for a particular placement. Authored
    ///     Havok and authoritative no-collision results are never rejected here; only synthesized
    ///     visual soup is subject to placement/path policy.
    /// </summary>
    public static bool AllowsResolvedCollisionMesh(
        CollisionMeshSource source,
        string? modelPath,
        PlacedObjectCategory category)
    {
        return source != CollisionMeshSource.VisualFallback ||
               AllowsVisualMeshFallback(modelPath, category);
    }

    /// <summary>
    ///     True for a Gamebryo SpeedTree recipe (<c>.spt</c>). Its geometry is generated entirely from
    ///     billboard leaf cards and frond strips — presentation, never a walk surface — and the
    ///     placement's ESM category cannot be relied on to say so (a .spt may be placed as a plain
    ///     static). Path-gated so it holds for every placement of the model.
    /// </summary>
    public static bool IsSpeedTreeModel(string? modelPath)
    {
        return modelPath is not null &&
               modelPath.EndsWith(".spt", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Viewer policy treats Plants and Tree placements as walk-through UNLESS they ship authored
    ///     Havok — a shrub/cactus/tree without collision in its NIF must not become an invisible wall.
    ///     Our synthesized fallbacks (render-mesh triangle soup + speculative OBND box) would otherwise
    ///     turn a plant's alpha-tested foliage cards and trunk into collision, so vegetation is excluded
    ///     from BOTH. Authored Havok is checked first by the collision cache and stays
    ///     authoritative, so a plant that genuinely ships collision is still solid.
    /// </summary>
    public static bool IsVegetation(PlacedObjectCategory category)
    {
        return category is PlacedObjectCategory.Plants or PlacedObjectCategory.Tree;
    }

    /// <summary>
    ///     Visual geometry under the effects folder is presentation, not an inferred walk surface.
    ///     Authored Havok is checked before this policy and remains authoritative. A Fallout 4
    ///     precombined model (<see cref="IsPrecombinedModel" />) builds no visual soup either.
    /// </summary>
    public static bool AllowsVisualMeshFallback(
        string? modelPath,
        PlacedObjectCategory category = PlacedObjectCategory.Unknown)
    {
        return !IsEffectModel(modelPath, category) &&
               !IsVegetation(category) &&
               !IsSpeedTreeModel(modelPath) &&
               !IsPrecombinedModel(modelPath);
    }

    /// <summary>
    ///     True for a Fallout 4 precombined model, a path under the <c>precombined\</c> folder (a leading
    ///     <c>meshes\</c> is ignored, as in <see cref="IsEffectModel" />; ordinal-ignore-case). Such a mesh merges
    ///     the art of many hidden references (design FO4-PRECOMBINE R8), and its only collision blocks are
    ///     bhkNPCollisionObject, which BMT does not decode. No collision query asks for its path: the walk, the
    ///     collision overlay and picking resolve the hidden references' own models, which keep their collision
    ///     (SA-5). A visual soup of it (about 13 MB for one dense cell) would only push those entries out of the
    ///     collision LRU, so it resolves to the authoritative no-collision entry.
    /// </summary>
    public static bool IsPrecombinedModel(string? modelPath)
    {
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            return false;
        }

        var normalized = modelPath.Replace('/', '\\').TrimStart('\\');
        if (normalized.StartsWith("meshes\\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[7..];
        }

        return normalized.StartsWith("precombined\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     True for an explicit effect-category placement, a missing model path, or a model stored
    ///     beneath the effects folder. Missing paths cannot provide a safe speculative fallback.
    /// </summary>
    public static bool IsEffectModel(
        string? modelPath,
        PlacedObjectCategory category = PlacedObjectCategory.Unknown)
    {
        if (category == PlacedObjectCategory.Effects || string.IsNullOrWhiteSpace(modelPath))
        {
            return true;
        }

        var normalized = modelPath.Replace('/', '\\').TrimStart('\\');
        if (normalized.StartsWith("meshes\\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[7..];
        }

        return normalized.StartsWith("effects\\", StringComparison.OrdinalIgnoreCase);
    }
}
