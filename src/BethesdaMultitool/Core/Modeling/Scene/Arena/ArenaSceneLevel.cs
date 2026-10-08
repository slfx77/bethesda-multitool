using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>One level the shared Arena scene read builds: a MIF level or the one plane set of an RMD chunk.</summary>
/// <param name="Index">The level's index in its file (0 for an RMD chunk).</param>
/// <param name="Label">The scene and node name: the file's stem, or <c>STEM_Lnn</c> when the map has several levels.</param>
/// <param name="Planes">The voxel planes.</param>
/// <param name="Kind">The world kind, which picks the platform tables, chasm depths and default .INF.</param>
/// <param name="InfoName">The .INF the level's INFO chunk names, or null.</param>
/// <param name="MifLevel">The parsed MIF level (its locks, triggers, targets and raw chunks), or null for an RMD chunk.</param>
internal sealed record ArenaSceneLevel(
    int Index,
    string Label,
    ArenaLevelPlanes Planes,
    ArenaMapKind Kind,
    string? InfoName,
    ArenaMifLevel? MifLevel);
