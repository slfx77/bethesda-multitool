using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The worldspace-scoped inputs of a background terrain cell build, captured on the render thread when the build
///     starts. <see cref="Generation" /> tags the worldspace, so a result built after a worldspace switch is dropped.
/// </summary>
/// <param name="Cells">The worldspace's cells, read for the neighbor seams.</param>
/// <param name="RenderCache">The thread-safe render cache, or null for the synchronous path.</param>
/// <param name="GridSize">The land grid size.</param>
/// <param name="Topology">The land triangulation.</param>
/// <param name="Generation">The worldspace load generation.</param>
internal readonly record struct TerrainCellBuildContext(
    Dictionary<(int gx, int gy), CellRecord>? Cells,
    WorldRenderCache? RenderCache,
    int GridSize,
    TerrainTriangleTopology Topology,
    int Generation);
