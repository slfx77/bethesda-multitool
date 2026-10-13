namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The two ways ACD.EXE reaches its random dungeon generator (0000:0DDD..0000:0E2C), which differ in the seed and in
///     the dungeon's depth: 0000:0E19 passes a width of one (two chunks after 0000:28BC's <c>inc ax</c>) and a depth of
///     <c>[05C8] &amp; 0x4000 ? 1 : 0</c> (one or two chunks after <c>inc bx</c>).
/// </summary>
internal enum ArenaRandomDungeonKind
{
    /// <summary>
    ///     A CITYDATA dungeon slot, locals 34 to 47 of provinces 0 to 7 (world-map travel sets [05E6] = 3 for a local
    ///     byte above 0x21, 26F7:00DD..00F5): 2 x 1 chunks, 64 x 32 voxels, seeded by 1194:3B0C.
    /// </summary>
    Named,

    /// <summary>
    ///     A wilderness door (the flat ITEM[15] of the wilderness .INF, entered through 1194:DDCE and 0000:08EC):
    ///     2 x 2 chunks, 64 x 64 voxels, seeded by 0000:0DF2 from the city record and the wilderness window.
    /// </summary>
    Wilderness
}
