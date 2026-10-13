using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>A door of a generated city with what it opens, labeled for the map.</summary>
/// <param name="Column">The voxel column (0 is the east edge).</param>
/// <param name="Row">The voxel row (0 is the north edge).</param>
/// <param name="Action">What the city's handler for its MENU entry does (<see cref="ArenaCityDoors" />).</param>
/// <param name="Label">The label: the building kind, its name when the building tables name it, and the interior.</param>
internal sealed record ArenaWorldCityDoor(int Column, int Row, ArenaDoorAction Action, string Label);

/// <summary>
///     One loaded Arena world document: the planes every view of it reads, the world kind, the .INF the game textures it
///     with, and the placements the map shows.
/// </summary>
/// <param name="Document">The document.</param>
/// <param name="Planes">The voxel planes, file convention (<see cref="ArenaLevelPlanes" />).</param>
/// <param name="Kind">The world kind the scene reader assembles the level as.</param>
/// <param name="InfName">The .INF the level resolves its textures through (upper case, <c>.INF</c> appended).</param>
/// <param name="Inf">The parsed .INF, or null when it is unavailable.</param>
/// <param name="Textures">The voxel-texture index built from <paramref name="Inf" />, or null when it is unavailable.</param>
/// <param name="InfReason">Why the .INF is unavailable, or null.</param>
/// <param name="MifLevel">
///     The parsed map level (locks, triggers, targets), a generated random dungeon level in the same form, or null for any
///     other kind.
/// </param>
/// <param name="StartPoints">
///     The MHDR start points that place the player on this level, in A.EXE position units: a map's on its starting
///     level, a city's skeleton map's on the city, a random dungeon level's arrival south of its up stair; empty otherwise.
/// </param>
/// <param name="CityDoors">A generated city's doors, or empty.</param>
internal sealed record ArenaWorldLevel(
    ArenaWorldDocument Document,
    ArenaLevelPlanes Planes,
    ArenaMapKind Kind,
    string InfName,
    ArenaInfFile? Inf,
    ArenaInfVoxelTextures? Textures,
    string? InfReason,
    ArenaMifLevel? MifLevel,
    IReadOnlyList<ArenaMifStartPoint> StartPoints,
    IReadOnlyList<ArenaWorldCityDoor> CityDoors)
{
    /// <summary>
    ///     The water lines of the level's chasms (<see cref="ArenaLevelLibrary.WaterLinesFor" />), which the walk collision
    ///     keeps a swimming eye above; full depth when the source read none.
    /// </summary>
    public ArenaChasmWaterLines WaterLines { get; init; } = ArenaChasmWaterLines.FullDepth;
}
