namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's resident terrain memory: four consecutive 64 KiB maps (heights, scenery, tiles and an unread "wet" map)
///     that hold a 2 x 2 block of map pixels by parity, as sub_C2D00 carves them from one 0x40020-byte allocation (claims
///     heights-1, heights-10 and surface-1, read and emulated, verified 2026-10-27).
/// </summary>
/// <remarks>
///     <para>
///         Map pixel (column, row), row counted from the north, lives in slot (column &amp; 1) + 2 (row &amp; 1)
///         (<see cref="SlotOf" />), whose quadrant starts at map column 128 (column &amp; 1) and map row 128 (row &amp; 1)
///         (<see cref="QuadrantOffset" />). Its vertex (r, c) is map byte ((128 (row &amp; 1) + r) &lt;&lt; 8) + 128 (column
///         &amp; 1) + c, the north-west corner of its tile (r, c). Every pass addresses this memory exactly as FALL.EXE does,
///         edges included: a read or write past a quadrant reaches the neighboring quadrant, the next row or the next map.
///         ⛔ A 64 KiB torus per map is the refuted reading (P1 tiles 265 bytes off).
///     </para>
///     <para>
///         <see cref="Fresh" /> is a fresh process's memory (approximation A1): the height map 0xFF, as sub_C310F fills it
///         (Read), the other three maps 0, the allocator's content (Assumed).
///     </para>
/// </remarks>
internal sealed class DaggerfallTerrainMaps
{
    /// <summary>The height map's offset.</summary>
    public const int Heights = 0;

    /// <summary>The scenery map's offset.</summary>
    public const int Scenery = 0x10000;

    /// <summary>The tile map's offset.</summary>
    public const int Tiles = 0x20000;

    /// <summary>The wet map's offset (written by the copy-out, read by nothing).</summary>
    public const int Wet = 0x30000;

    /// <summary>The bytes of the four maps.</summary>
    public const int Length = 0x40000;

    /// <summary>The bytes of one map.</summary>
    public const int MapLength = 0x10000;

    /// <summary>Vertices a map side holds (two map pixels).</summary>
    public const int Side = 256;

    /// <summary>Vertices a map pixel's quadrant side holds.</summary>
    public const int QuadrantSide = 128;

    /// <summary>The slots of the resident block.</summary>
    public const int Slots = 4;

    /// <summary>The height byte sub_C310F fills the height map with.</summary>
    public const byte FreshHeight = 0xFF;

    private DaggerfallTerrainMaps(byte[] memory, int[] resident, int[] marks)
    {
        Memory = memory;
        Resident = resident;
        Marks = marks;
    }

    /// <summary>The four maps, in FALL.EXE's order (<see cref="Heights" />, <see cref="Scenery" />, <see cref="Tiles" />, <see cref="Wet" />).</summary>
    public byte[] Memory { get; }

    /// <summary>The resident pixel index of each slot (0xC2893), -1 for none.</summary>
    public int[] Resident { get; }

    /// <summary>The location pass's marks (0x1A94A0), one pixel index per slot; the full-reload callers zero them.</summary>
    public int[] Marks { get; }

    /// <summary>A fresh process's memory (see the type remarks): heights 0xFF, the rest 0, no pixel resident, marks 0.</summary>
    /// <returns>The maps.</returns>
    public static DaggerfallTerrainMaps Fresh()
    {
        var memory = new byte[Length];
        memory.AsSpan(Heights, MapLength).Fill(FreshHeight);
        return new DaggerfallTerrainMaps(memory, [-1, -1, -1, -1], [0, 0, 0, 0]);
    }

    /// <summary>The map offset of a slot's quadrant: 128 (slot &amp; 1) + 0x8000 (slot &gt;&gt; 1).</summary>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <returns>The offset inside a map.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot is not 0 to 3.</exception>
    public static int QuadrantOffset(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, Slots);
        return (slot & 1) * QuadrantSide + (slot >> 1) * QuadrantSide * Side;
    }

    /// <summary>The slot a map pixel lives in: (column &amp; 1) + 2 (row &amp; 1).</summary>
    /// <param name="column">The pixel column.</param>
    /// <param name="row">The pixel row (row 0 north).</param>
    /// <returns>The slot, 0 to 3.</returns>
    public static int SlotOf(int column, int row)
    {
        return (column & 1) + 2 * (row & 1);
    }

    /// <summary>A copy of the memory, the resident pixels and the marks.</summary>
    /// <returns>The copy.</returns>
    public DaggerfallTerrainMaps Clone()
    {
        return new DaggerfallTerrainMaps((byte[])Memory.Clone(), (int[])Resident.Clone(), (int[])Marks.Clone());
    }

    /// <summary>One map's 64 KiB.</summary>
    /// <param name="map">The map's offset (<see cref="Heights" />, <see cref="Scenery" />, <see cref="Tiles" /> or <see cref="Wet" />).</param>
    /// <returns>The bytes.</returns>
    public ReadOnlySpan<byte> Map(int map)
    {
        if (map is not (Heights or Scenery or Tiles or Wet))
        {
            throw new ArgumentOutOfRangeException(nameof(map), map, "Not a terrain map offset.");
        }

        return Memory.AsSpan(map, MapLength);
    }

    /// <summary>The raw height byte at a map vertex (bit 7 the planarity flag).</summary>
    /// <param name="mapRow">The map row, 0 to 255.</param>
    /// <param name="mapColumn">The map column, 0 to 255.</param>
    /// <returns>The byte.</returns>
    public byte RawHeight(int mapRow, int mapColumn)
    {
        return Memory[Heights + Vertex(mapRow, mapColumn)];
    }

    /// <summary>The height index at a map vertex: the raw byte &amp; 0x7F.</summary>
    /// <param name="mapRow">The map row, 0 to 255.</param>
    /// <param name="mapColumn">The map column, 0 to 255.</param>
    /// <returns>0 to 127.</returns>
    public int HeightIndex(int mapRow, int mapColumn)
    {
        return RawHeight(mapRow, mapColumn) & 0x7F;
    }

    /// <summary>The tile byte at a map vertex (record &amp; 0x3F, quarter turn &gt;&gt; 6).</summary>
    /// <param name="mapRow">The map row, 0 to 255.</param>
    /// <param name="mapColumn">The map column, 0 to 255.</param>
    /// <returns>The byte.</returns>
    public byte Tile(int mapRow, int mapColumn)
    {
        return Memory[Tiles + Vertex(mapRow, mapColumn)];
    }

    /// <summary>The scenery byte at a map vertex (bits 0 and 1 the tile's flips, bits 2 to 7 the nature record + 1).</summary>
    /// <param name="mapRow">The map row, 0 to 255.</param>
    /// <param name="mapColumn">The map column, 0 to 255.</param>
    /// <returns>The byte.</returns>
    public byte SceneryByte(int mapRow, int mapColumn)
    {
        return Memory[Scenery + Vertex(mapRow, mapColumn)];
    }

    private static int Vertex(int mapRow, int mapColumn)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(mapRow);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(mapRow, Side);
        ArgumentOutOfRangeException.ThrowIfNegative(mapColumn);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(mapColumn, Side);
        return (mapRow << 8) | mapColumn;
    }
}
