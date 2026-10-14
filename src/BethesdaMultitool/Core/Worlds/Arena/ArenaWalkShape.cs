namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The shape a voxel stamps into ACD.EXE's body grid (0000:FB3A..FC5B; <see cref="ArenaVoxelCollision.ShapeAt" />): one
///     of the four 16 x 16 masks of 8-unit cells at DGROUP:E3A2, E4A2, E5A2 and E6A2, or nothing. A cell (cx, cz) is counted
///     in the NATIVE frame, cx = (x mod 128) / 8 with x running west and cz = (z mod 128) / 8 with z running south, both
///     rounded down; a mask built in the document frame would mirror the two bands
///     (<see cref="ArenaVoxelCollision.Contains" />).
/// </summary>
internal enum ArenaWalkShape
{
    /// <summary>Stamps nothing: the walker passes.</summary>
    None,

    /// <summary>E3A2, every cell: a wall, a blocking platform, a transparent wall or an edge plate that blocks.</summary>
    Full,

    /// <summary>
    ///     E4A2, the 40 cells with |2 cx - 15| + |2 cz - 15| &lt;= 8 (32 units from the center to each tip): a MAP1 flat whose
    ///     @FLATS entry carries F bit 0.
    /// </summary>
    Diamond,

    /// <summary>
    ///     E5A2, the 100 cells with |cx - cz| &lt;= 3, from the (low x, low z) corner to the (high x, high z) corner: a
    ///     diagonal with bit 0x100 clear.
    /// </summary>
    BandMain,

    /// <summary>E6A2, the 100 cells with |cx + cz - 15| &lt;= 3: a diagonal with bit 0x100 set.</summary>
    BandAnti
}
