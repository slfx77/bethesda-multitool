using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     A Redguard terrain shaded for a world view (<see cref="RedguardSceneTerrainShading.Build" />): either its primitives
///     grouped by texture variant, one unlit material and one image per distinct (record, row) the drawn triangles use, or,
///     drawn by palette light programs, one primitive per builder chunk with a per-triangle row stream and one programmed
///     material and raw index image per record (<see cref="PaletteLight" /> set); the one sampler, and the counts the scene
///     notes report.
/// </summary>
/// <param name="Primitives">The primitives, each drawing one material.</param>
/// <param name="Materials">One material per variant (or per record when programmed), material i drawing image i.</param>
/// <param name="Images">One indexed PNG per material over the world's palette.</param>
/// <param name="Samplers">The one repeat sampler every material binds.</param>
/// <param name="Variants">
///     Each variant's record and row (<see cref="RedguardScapeShading.UnshadedRow" /> for unshaded), in material order;
///     empty when programmed.
/// </param>
/// <param name="Census">The rows of the terrain's polygons, counted as RG.EXE draws them.</param>
/// <param name="TriangleRows">The drawn triangles per variant row (entry 63 the unshaded ones), BMT's two per cell.</param>
/// <param name="PaletteLight">The environment the programmed materials name, or null for the variants.</param>
internal sealed record RedguardSceneShadedTerrain(
    IReadOnlyList<ScenePrimitive> Primitives,
    IReadOnlyList<SceneMaterial> Materials,
    IReadOnlyList<SceneImage> Images,
    IReadOnlyList<SceneSampler> Samplers,
    IReadOnlyList<(int Record, int Row)> Variants,
    RedguardScapeShadeCensus Census,
    IReadOnlyList<int> TriangleRows,
    ScenePaletteLightEnvironment? PaletteLight = null);
