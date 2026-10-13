namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The RANDOM1.MIF levels one random dungeon level is built from (0000:299F): the tileset, <c>(Next() &amp; 3) * 8</c>,
///     then one chunk per chunk slot in row-major order, <c>k = (Next() &amp; 7) + tileset</c>, all drawn from the level's
///     own generator state <c>base + level</c>. Built by <see cref="ArenaRandomDungeonGenerator.Picks" /> from the seed
///     alone.
/// </summary>
/// <param name="Tileset">The first RANDOM1.MIF level of the level's eight (0, 8, 16 or 24; DGROUP:6596).</param>
/// <param name="Chunks">The RANDOM1.MIF level of each chunk slot, row-major (slot = row * 2 + column).</param>
internal sealed record ArenaRandomDungeonPicks(int Tileset, IReadOnlyList<int> Chunks);
