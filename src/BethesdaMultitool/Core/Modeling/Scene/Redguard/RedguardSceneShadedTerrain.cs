using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     A Redguard terrain shaded for a world view (<see cref="RedguardSceneTerrainShading.Build" />): its primitives grouped
///     by texture variant, one unlit material and one image per distinct (record, row) the drawn triangles use, the one
///     sampler, and the counts the scene notes report.
/// </summary>
/// <param name="Primitives">The primitives, each drawing one variant's material, in variant order.</param>
/// <param name="Materials">One unlit material per variant, material i drawing image i.</param>
/// <param name="Images">One indexed PNG per variant over the world's palette.</param>
/// <param name="Samplers">The one repeat sampler every material binds.</param>
/// <param name="Variants">Each variant's record and row (<see cref="RedguardScapeShading.UnshadedRow" /> for unshaded), in material order.</param>
/// <param name="Census">The rows of the terrain's polygons, counted as RG.EXE draws them.</param>
/// <param name="TriangleRows">The drawn triangles per variant row (entry 63 the unshaded ones), BMT's two per cell.</param>
internal sealed record RedguardSceneShadedTerrain(
    IReadOnlyList<ScenePrimitive> Primitives,
    IReadOnlyList<SceneMaterial> Materials,
    IReadOnlyList<SceneImage> Images,
    IReadOnlyList<SceneSampler> Samplers,
    IReadOnlyList<(int Record, int Row)> Variants,
    RedguardScapeShadeCensus Census,
    IReadOnlyList<int> TriangleRows);
