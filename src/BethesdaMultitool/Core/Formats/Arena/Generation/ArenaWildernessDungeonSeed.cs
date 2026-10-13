using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The seed of a wilderness dungeon and the window it is entered from (verified 2026-10-12 against ACD.EXE v1.07 run in
///     emulation; TestOutput/arena-random-dungeon-re-verify-20261012, claims 1 and 5).
///     <list type="bullet">
///         <item>
///             The door: the flat the wilderness .INF declares as <c>*ITEM 15</c>. 1194:DDCE enters a dungeon when the
///             activated entity's flat index equals DGROUP:C943 (ITEM[15]) and 1194:E702 puts it within two voxels; then
///             0000:08EC sets [05C8] |= 0x80 and [05E6] = 3.
///         </item>
///         <item>
///             The window: the 2 x 2 chunk window DGROUP:0608/060A at activation. 217B:0434 shifts it to keep the player in
///             its middle quarters, so a door in grid chunk (cx, cy) at chunk-local (lx, ly) is entered with
///             <c>(cx - (lx &lt; 32), cy - (ly &lt; 32))</c>; walks to every activation cell from eight directions agree
///             5,400 of 5,400 times, the door's own chunk 0 times.
///         </item>
///         <item>
///             The seed (0000:0DF2..0000:0E04): <c>movzx eax, [060A]; shl ax, 6; add ax, [0608]; add eax, [0A56]</c>, the
///             city record's +0x34 dword plus a 16-bit window word.
///         </item>
///     </list>
///     ⚠ Neither 217B:0434 nor 217B:03C0 bounds the window, so a door in the west half of grid column 0 (or the north half
///     of row 0) is entered with a corner of -1, the 16-bit 0xFFFF the arithmetic takes as it is: the census finds 1,366
///     such edge doors around the 256 cities. Whether a player can walk the ~31 chunks out there is not established.
/// </summary>
internal static class ArenaWildernessDungeonSeed
{
    /// <summary>The ITEM entry of the door flat (DGROUP:C943, the ITEM table at DGROUP:C934).</summary>
    public const int DoorItem = 15;

    /// <summary>Half a chunk: a door this far into its chunk or more keeps the chunk as the window corner.</summary>
    public const int HalfChunk = ArenaRmdFile.Width / 2;

    /// <summary>The window corner on one axis for a door in chunk <paramref name="chunk" /> at <paramref name="local" />.</summary>
    /// <param name="chunk">The door's chunk in the wilderness grid, 0 to 63.</param>
    /// <param name="local">The door's voxel in its chunk, 0 to 63.</param>
    /// <returns>The window's corner chunk, -1 for a door in the first half of chunk 0.</returns>
    public static int WindowCorner(int chunk, int local)
    {
        return local < HalfChunk ? chunk - 1 : chunk;
    }

    /// <summary>
    ///     The city record's +0x34 dword (1194:3CB9..1194:3CC9): <c>(gy * p) &amp; 0xFFFF</c> in the low word and
    ///     <c>((gx &amp; 0xFF) * p) &amp; 0xFFFF</c> in the high word, so 0 for every province-0 city.
    /// </summary>
    /// <param name="record">The city's location record (1194:3B84).</param>
    /// <returns>The dword.</returns>
    public static uint CityWord(ArenaLocationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return BinaryPrimitives.ReadUInt32LittleEndian(record.Bytes[0x34..]);
    }

    /// <summary>The seed (see the type remarks): <c>city + (((wy &lt;&lt; 6) + wx) &amp; 0xFFFF)</c>, modulo 2^32.</summary>
    /// <param name="cityWord">The city record's +0x34 dword (<see cref="CityWord" />).</param>
    /// <param name="windowX">The window's corner column (-1 is 0xFFFF).</param>
    /// <param name="windowY">The window's corner row (-1 is 0xFFFF).</param>
    /// <returns>The dungeon seed.</returns>
    public static uint Seed(uint cityWord, int windowX, int windowY)
    {
        var window = (((windowY << 6) & 0xFFFF) + (windowX & 0xFFFF)) & 0xFFFF;
        return unchecked(cityWord + (uint)window);
    }

    /// <summary>The MAP1 word of the door flat: <c>0x8000 | ITEM[15]</c> of the wilderness .INF (0x8025 in the retail files).</summary>
    /// <param name="item">ITEM[15] of the wilderness .INF.</param>
    /// <returns>The word.</returns>
    public static ushort DoorWord(byte item)
    {
        return (ushort)(ArenaRandomDungeonGenerator.FlatWordBit | item);
    }
}
