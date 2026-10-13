namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>One level of a random dungeon vector (<see cref="ArenaRandomDungeonVectors" />).</summary>
/// <param name="TilesetRow">The tileset divided by 8.</param>
/// <param name="Chunks">The RANDOM1.MIF levels, row-major.</param>
/// <param name="Map1Sha256">SHA-256 of the live MAP1 (u16 little-endian, row-major).</param>
/// <param name="FloorSha256">SHA-256 of the live FLOR, file convention.</param>
/// <param name="Targets">TARG words in hexadecimal (low byte the column, high byte the row).</param>
/// <param name="Triggers">TRIG records as stored: column, row, text byte, sound byte.</param>
/// <param name="UpStair">The up stair (column, row), or null when the vector does not record the stairs.</param>
/// <param name="DownStair">The down stair (column, row), or null on the last level or when the vector does not record it.</param>
internal sealed record ArenaRandomDungeonLevelVector(
    int TilesetRow,
    int[] Chunks,
    string Map1Sha256,
    string FloorSha256,
    string[] Targets,
    int[][] Triggers,
    int[]? UpStair,
    int[]? DownStair);
