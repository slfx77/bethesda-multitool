using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>Everything one Redguard scene read resolved, handed from the reader to its re-statement step.</summary>
/// <param name="Source">The prepared map.</param>
/// <param name="StaticMeshes">Per MPSO row, its mesh resolution.</param>
/// <param name="ObjectMeshes">Per MPOB row, its mesh resolution, or null for a row that names no mesh.</param>
/// <param name="FlatQuads">Per MPSF row, its key resolution.</param>
/// <param name="Meshes">Every distinct mesh name, in first-use order.</param>
/// <param name="Flats">Every distinct flat key, in first-use order.</param>
/// <param name="Terrain">The terrain outcome.</param>
/// <param name="Archive">The map's ROB outcome.</param>
/// <param name="Companions">The companion outcomes the map row records.</param>
internal sealed record RedguardSceneParts(
    RedguardSceneSource Source,
    IReadOnlyList<RedguardSceneMesh> StaticMeshes,
    IReadOnlyList<RedguardSceneMesh?> ObjectMeshes,
    IReadOnlyList<RedguardSceneFlat> FlatQuads,
    IReadOnlyList<RedguardSceneMesh> Meshes,
    IReadOnlyList<RedguardSceneFlat> Flats,
    RedguardSceneTerrainResult Terrain,
    RedguardSceneArchive Archive,
    JsonObject Companions);
