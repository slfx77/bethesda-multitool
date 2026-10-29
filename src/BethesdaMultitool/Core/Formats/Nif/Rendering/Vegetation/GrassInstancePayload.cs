using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     The per-instance grass record FO3/FNV and Oblivion placements carry in their world matrix's w-lanes
///     (M14, M24, M34, M44: HLSL world[3]; FnvGrassLighting, Tes4GrassPlacementBuilder). A transform the renderer
///     derives from the placement (a camera-facing billboard, a rigid-node or physics-lite delta multiplied in front
///     of it) would otherwise drop or mix those lanes: a billboard rebuilds them as (0, 0, 0, 1), and delta x
///     placement rotates the normal lanes and adds the delta's translation into M44. Every affine placement carries
///     (0, 0, 0, 1) there, which every such derived transform also yields, so carrying the lanes over changes nothing
///     for it.
/// </summary>
internal static class GrassInstancePayload
{
    /// <summary>Returns <paramref name="derived" /> with the w-lanes of <paramref name="placement" />.</summary>
    internal static Matrix4x4 CarryFrom(Matrix4x4 derived, Matrix4x4 placement)
    {
        derived.M14 = placement.M14;
        derived.M24 = placement.M24;
        derived.M34 = placement.M34;
        derived.M44 = placement.M44;
        return derived;
    }
}
