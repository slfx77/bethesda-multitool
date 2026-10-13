namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>One city of the verifier's wilderness door census (<see cref="ArenaRandomDungeonVectors.Census" />).</summary>
/// <param name="Province">The city's province.</param>
/// <param name="Local">The city's local slot.</param>
/// <param name="Name">The city's name.</param>
/// <param name="CityWord">The city record's +0x34 dword, eight hexadecimal digits (the game's own 1194:3B84, emulated).</param>
/// <param name="Doors">The doors in the city's grid.</param>
/// <param name="EdgeDoors">The doors entered with a window corner of -1.</param>
/// <param name="Nearest">The four nearest doors, each [chunk x, chunk y, local x, local y, block].</param>
internal sealed record ArenaRandomDungeonCensusCity(
    int Province,
    int Local,
    string Name,
    string CityWord,
    int Doors,
    int EdgeDoors,
    int[][] Nearest);
