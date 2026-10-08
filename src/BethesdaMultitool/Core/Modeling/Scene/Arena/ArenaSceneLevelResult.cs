using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>What the shared Arena scene read built for one level.</summary>
/// <param name="Level">The level.</param>
/// <param name="Inf">The .INF the level resolved its slots through.</param>
/// <param name="DefaultInf">True when the level names no .INF and the world's default was asked for.</param>
/// <param name="Census">The voxel assembly's census of the level.</param>
/// <param name="WallHeight">The wall height in voxels the assembly used (*CEILING / 128, 100 / 128 by default).</param>
/// <param name="SceneIndex">The level's scene.</param>
/// <param name="NodeIndex">The level's node.</param>
/// <param name="MeshIndex">The level's mesh, or null when it builds no face.</param>
/// <param name="Triangles">The triangles the level's primitives hold.</param>
internal sealed record ArenaSceneLevelResult(
    ArenaSceneLevel Level,
    ArenaSceneInf Inf,
    bool DefaultInf,
    ArenaSceneCensus Census,
    float WallHeight,
    int SceneIndex,
    int NodeIndex,
    int? MeshIndex,
    int Triangles);
