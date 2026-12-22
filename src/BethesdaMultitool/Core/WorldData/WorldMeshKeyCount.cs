using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Procedural;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     How many different meshes a world's placements ask the 3D view's mesh cache for: the number the cache is sized to
///     (<see cref="Resources.ReferenceMeshCapacityPlanner" />), so the whole world stays resident. Counted short, a view
///     of much of the world evicts meshes it is drawing, decodes them again and draws frames with no meshes at all.
/// </summary>
internal static class WorldMeshKeyCount
{
    /// <summary>
    ///     Counts the distinct cache KEYS of <paramref name="cells" />, not model paths: a re-skinned placement (REFR XMSP,
    ///     base-record default swap, FNV alternate textures) is its own `path#variant` entry, on Fallout 4 well past the
    ///     path count. A person or creature is one entry per base (<see cref="WorldActorDefinition.CacheKey" />): its
    ///     placement names no model, or its skeleton. A placement with no model may still draw a mesh made for its base (a
    ///     placed decal's box), so each such base counts once.
    ///     <para>
    ///         It may only OVER-count (two swaps with the same table, bases that draw nothing), which costs a few bytes of
    ///         unused capacity. O(placements), once per world load.
    ///     </para>
    /// </summary>
    internal static int Count(WorldRenderCache renderCache, IReadOnlyCollection<CellRecord> cells)
    {
        ArgumentNullException.ThrowIfNull(renderCache);
        ArgumentNullException.ThrowIfNull(cells);
        var altTextureIndex = renderCache.AlternateTextureIndex;
        var swapIndex = renderCache.MaterialSwapIndex;
        var baseSwapIndex = renderCache.BaseMaterialSwapIndex;
        var bendableSplineIndex = renderCache.BendableSplineIndex;
        var actors = renderCache.ActorCatalog;
        var seen = new HashSet<(string Path, uint AltBase, uint Swap)>();
        foreach (var cell in cells)
        {
            foreach (var (placed, _) in PackInCatalog.Pieces(cell, renderCache.PackIns, null))
            {
                if (actors?.Resolve(placed) is { } actor)
                {
                    seen.Add((actor.CacheKey, 0u, 0u));
                    continue;
                }

                if (placed.BendableSpline is not null &&
                    bendableSplineIndex is not null &&
                    bendableSplineIndex.ContainsKey(placed.BaseFormId))
                {
                    seen.Add((BendableSplineGeometry.BuildCacheKey(placed.FormId), 0u, 0u));
                    continue;
                }

                if (string.IsNullOrEmpty(placed.ModelPath))
                {
                    seen.Add((string.Empty, placed.BaseFormId, 0u));
                    continue;
                }

                var altBase = altTextureIndex is not null && altTextureIndex.ContainsKey(placed.BaseFormId)
                    ? placed.BaseFormId
                    : 0u;
                var swapFormId = placed.MaterialSwapFormId ?? 0u;
                if (swapFormId == 0 && baseSwapIndex is not null &&
                    baseSwapIndex.TryGetValue(placed.BaseFormId, out var baseSwap))
                {
                    swapFormId = baseSwap;
                }

                // A swap FormID only creates a variant when it resolves to a real MSWP table.
                if (swapFormId != 0 && (swapIndex is null || !swapIndex.ContainsKey(swapFormId)))
                {
                    swapFormId = 0;
                }

                // Lower case matches the mesh cache's OrdinalIgnoreCase keys.
                seen.Add((placed.ModelPath.ToLowerInvariant(), altBase, swapFormId));
            }
        }

        // Fallout 4 precombined art (FO4-PRECOMBINE 3.23): the bake adds one renderable per drawn XCRI mesh key, each
        // its own cache key. Counted as an integer per cell (no path is built). The references they hide stay counted
        // above: the over-count this method accepts.
        var combinedMeshKeys = 0;
        if (renderCache.Game == BethesdaGame.Fallout4 && renderCache.UseCombinedObjects)
        {
            foreach (var cell in cells)
            {
                combinedMeshKeys += Fallout4CombinedObjectPolicy.CountMeshKeys(cell);
            }
        }

        // The terrain's grass models are no placements.
        return seen.Count + combinedMeshKeys + (renderCache.GrassIndex?.Count ?? 0);
    }
}
