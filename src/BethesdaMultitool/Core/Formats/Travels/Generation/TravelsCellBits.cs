namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The value of one cell of a Stormhold or Dawnstar map grid: one signed byte the engine reads as a set of bits.
/// </summary>
/// <remarks>
///     <para>
///         <b>After the walls</b> every cell holds exactly 0, 1, 8 or 32: the wall generator fills with 1, carves 0 and
///         writes at most one special cell (8, or 32 in four Dawnstar maps), and the hub pattern writes 1, 0 and 32. The
///         wall port writes those four values only. Bits 2 and 16 are written by the engine's object step, which
///         <see cref="TravelsObjectGenerator" /> reproduces on a copy of the grid (S3-objects); bit 4 is written while
///         the game runs, which no port reproduces; 64 is never stored. Only bit 1 is geometry: a cell is solid exactly
///         when its bit 1 is set. Read from the games' classes with <c>javap</c> as a behavior oracle (clean room:
///         nothing is transliterated).
///     </para>
/// </remarks>
[Flags]
internal enum TravelsCellBits : byte
{
    /// <summary>Value 0: open floor; every carve writes it.</summary>
    Open = 0,

    /// <summary>Value 1: rock, a solid wall; the fill writes it.</summary>
    Rock = 1,

    /// <summary>Bit 2: a monster stands here; the engine's object step writes it (TravelsObjectGenerator).</summary>
    Monster = 2,

    /// <summary>Bit 4: a dropped bag; written while the game runs, not by this port.</summary>
    Bag = 4,

    /// <summary>
    ///     Value 8: the special cell of a dungeon (at most one a map); a step onto it sends the player to the hub, in
    ///     Dawnstar to the town's (13, 6) facing west, in Stormhold to the camp's (12, 14) facing north (TRAVELS-3D S7
    ///     3.3).
    /// </summary>
    Warp = 8,

    /// <summary>Bit 16: a closed chest; the engine's object step writes it (TravelsObjectGenerator).</summary>
    Chest = 16,

    /// <summary>
    ///     Value 32: a person's cell: the special cell of Dawnstar's maps 3, 12, 21 and 30, and the people the hub's
    ///     constructor marks.
    /// </summary>
    Person = 32,

    /// <summary>Bit 64: a gate; never stored (Dawnstar's view makes it up at a town edge).</summary>
    Gate = 64
}
