namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>One random dungeon vector (<see cref="ArenaRandomDungeonVectors" />): its inputs, layout and levels.</summary>
/// <param name="Kind"><c>named</c>, <c>quest</c> (the named dungeon forced to four levels, no chest) or <c>wild</c>.</param>
/// <param name="Province">The province (of the dungeon slot, or of the wilderness dungeon's city).</param>
/// <param name="Local">The local (the dungeon slot, or the city).</param>
/// <param name="Position">A named or quest dungeon's CITYDATA (x, y), or null.</param>
/// <param name="Seed">The seed, eight hexadecimal digits.</param>
/// <param name="Levels">The level count.</param>
/// <param name="Width">The width in voxels.</param>
/// <param name="Depth">The depth in voxels.</param>
/// <param name="BaseSeed">The base seed, eight hexadecimal digits.</param>
/// <param name="Stairs">The stair list.</param>
/// <param name="Start">The level-0 start, native (x, z).</param>
/// <param name="CityWord">A wilderness dungeon's city record +0x34 dword, eight hexadecimal digits, when recorded.</param>
/// <param name="Window">A wilderness dungeon's window corner, or null.</param>
/// <param name="DoorChunk">A wilderness door's grid chunk, when the vector names a real door.</param>
/// <param name="DoorLocal">A wilderness door's voxel in its chunk, when the vector names a real door.</param>
/// <param name="PerLevel">The levels.</param>
internal sealed record ArenaRandomDungeonVector(
    string Kind,
    int Province,
    int Local,
    (int X, int Y)? Position,
    string Seed,
    int Levels,
    int Width,
    int Depth,
    string BaseSeed,
    int[] Stairs,
    int[] Start,
    string? CityWord,
    int[]? Window,
    int[]? DoorChunk,
    int[]? DoorLocal,
    IReadOnlyList<ArenaRandomDungeonLevelVector> PerLevel)
{
    /// <summary>A label for messages.</summary>
    public string Id => $"{Kind} {Province}:{Local}" + (Window is { } window ? $" window {window[0]},{window[1]}" : string.Empty);
}
