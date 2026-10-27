namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     A side of a zone cell, the order of its band slots (<see cref="ShadowkeyCellPrototype.DownstandSurface" />,
///     <see cref="ShadowkeyCellPrototype.RiserSurface" />): the -x, +x, -row and +row edges.
/// </summary>
internal enum ShadowkeyCellSide
{
    /// <summary>The edge at the cell's minimum x.</summary>
    MinusX,

    /// <summary>The edge at the cell's maximum x.</summary>
    PlusX,

    /// <summary>The edge at the cell's minimum row.</summary>
    MinusRow,

    /// <summary>The edge at the cell's maximum row.</summary>
    PlusRow
}

/// <summary>
///     One 36-byte record of a Shadowkey <c>.zcp</c> cell-prototype table
///     (<see cref="ShadowkeyCellPrototypes" />): the floor/ceiling geometry and surface assignment
///     a grid cell points at. The table is de-duplicated, so a prototype is shared by every cell
///     that looks the same.
///     <code>
///     +0   s8       ambient light      calc_lights adds it shifted left 8 to every cell using the record
///     +1   u8       padding            0xCD on 66,829/66,829 retail records: MSVC heap fill after a lone u8
///     +2   i16      reference floor    the eye height above which the floor is drawn (8.8)
///     +4   i16      reference ceiling  the eye height below which the underside, else the top, is drawn (8.8)
///     +6   i16[4]   floor corner heights   8.8 fixed point, slot order
///     +14  i16[4]   ceiling corner heights 8.8 fixed point, slot order
///     +22  u8[4]    downstand surfaces of the -x, +x, -row, +row sides (0xFF = none)
///     +26  u8[4]    riser surfaces of the -x, +x, -row, +row sides (0xFF = none)
///     +30  u8       ceiling underside surface
///     +31  u8       ceiling top surface
///     +32  u8       floor surface
///     +33  u8       not read by the zone draw path (not a surface: 106 values past the .sur count in 10 zones)
///     +34  u8       not read by the zone draw path
///     +35  u8       corner nudge of the cell's minimum grid corner (codes 1..8, half a tile)
///     </code>
///     <para>
///         ⚑ Read from <c>6R51.APP</c> (investigator and binding verifier 2026-10-26;
///         <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>): the cell loop 0x10016D50..0x10017B08 draws an
///         interior cell's floor with byte 32, its ceiling underside with byte 30 and its ceiling top with byte 31 (each a
///         <c>.sur</c> row: 0 out of range on 66,829 of 66,829 records), and every wall as a STEP toward an edge neighbor N
///         painted with N's band slot for the side facing the cell: N's riser surface when N's floor is higher at either
///         shared corner, N's downstand surface when the higher of the cell's floor and N's ceiling is below the cell's
///         ceiling at either shared corner. The verifier's model equals 789,548 retail drawer calls over 8 zones (controls:
///         "walls from the cell's own slots" 18 of 1,748 to 10,840 of 13,308 wall calls, "bands swapped" 58 of 13,308 to
///         6,210 of 13,356, "floor and ceiling from the band slots" 0 of 88,860 to 53,297 of 120,014). BMT's 2026-09-07
///         measurement of the slots (four edge directions x two bands, 0.9425) agrees.
///     </para>
///     <para>
///         Byte 35 [Read and emulated]: the drawer moves every vertex at grid corner (i, j) by cell (i, j)'s prototype
///         byte 35, half a tile: 1 (+x, +row), 2 (-x, +row), 3 (-x, -row), 4 (+x, -row), 5 +x, 6 -x, 7 +row, 8 -row;
///         0 and 9..255 move nothing (table 0x1005D8FC). Position and texture coordinates follow, the light does not.
///     </para>
///     <para>
///         Solidity is encoded as "floor meets ceiling": every one of the 83,775 retail grid cells
///         flagged blocked references a record whose lowest ceiling corner is at or below its
///         highest floor corner, which is what <see cref="IsSolid" /> tests. The converse is nearly
///         but not quite true — 253 of 248,001 open cells reference a solid-looking record, all in
///         five outdoor/cave zones — so blocking is read from the cell flag, never from here.
///     </para>
/// </summary>
internal sealed class ShadowkeyCellPrototype
{
    /// <summary>Bytes in one record.</summary>
    public const int RecordLength = 36;

    /// <summary>Floor and ceiling corners per record.</summary>
    public const int CornerCount = 4;

    /// <summary>Band slots per record (bytes 22..29): four downstand surfaces, then four riser surfaces.</summary>
    public const int SurfaceSlotCount = 8;

    /// <summary>Surface value meaning "no surface".</summary>
    public const byte NoSurface = 0xFF;

    /// <summary>The record offset of the first downstand slot (side <see cref="ShadowkeyCellSide.MinusX" />).</summary>
    public const int DownstandSlotOffset = 22;

    /// <summary>The record offset of the first riser slot (side <see cref="ShadowkeyCellSide.MinusX" />).</summary>
    public const int RiserSlotOffset = 26;

    /// <summary>The record offset of the ceiling underside surface.</summary>
    public const int UndersideOffset = 30;

    /// <summary>The record offset of the ceiling top surface.</summary>
    public const int TopOffset = 31;

    /// <summary>The record offset of the floor surface.</summary>
    public const int FloorOffset = 32;

    /// <summary>The record offset of the corner nudge.</summary>
    public const int NudgeOffsetInRecord = 35;

    /// <summary>Half a tile in mesh units, the length of a nudge along each axis it moves.</summary>
    public const int NudgeStep = 128;

    private readonly short[] _ceilingCorners;
    private readonly short[] _floorCorners;
    private readonly byte[] _surfaceSlots;

    internal ShadowkeyCellPrototype(
        sbyte ambientLight,
        byte padding,
        short referenceFloor,
        short referenceCeiling,
        short[] floorCorners,
        short[] ceilingCorners,
        byte[] surfaceSlots,
        byte undersideSurface,
        byte topSurface,
        byte floorSurface,
        byte byte33,
        byte byte34,
        byte nudge)
    {
        AmbientLight = ambientLight;
        Padding = padding;
        ReferenceFloor = referenceFloor;
        ReferenceCeiling = referenceCeiling;
        _floorCorners = floorCorners;
        _ceilingCorners = ceilingCorners;
        _surfaceSlots = surfaceSlots;
        UndersideSurface = undersideSurface;
        TopSurface = topSurface;
        FloorSurface = floorSurface;
        Byte33 = byte33;
        Byte34 = byte34;
        Nudge = nudge;
    }

    /// <summary>
    ///     Byte +0 read as signed: the ambient light calc_lights adds to every cell using the record, shifted left 8
    ///     (0x1000F130; reproduced on 331,776 of 331,776 retail cells together with the light-source rays).
    /// </summary>
    public sbyte AmbientLight { get; }

    /// <summary>
    ///     Byte +1, exposed for diagnostics only. It is 0xCD heap fill on every retail record, so
    ///     it is not treated as a contract and never rejected.
    /// </summary>
    public byte Padding { get; }

    /// <summary>
    ///     i16 at +2, 8.8: the eye height the game compares with before drawing the floor (drawn when the eye is above it,
    ///     or with cell flag 0x04 below it too; 0x100176A0..0x10017790).
    /// </summary>
    public short ReferenceFloor { get; }

    /// <summary>
    ///     i16 at +4, 8.8: the eye height below which the game draws the ceiling underside and at or above which it draws
    ///     the ceiling top (ceiling corner 3 instead under cell flag 0x40; 0x10017794..0x10017A4C).
    /// </summary>
    public short ReferenceCeiling { get; }

    /// <summary>The four floor corner heights, 8.8 fixed point.</summary>
    public IReadOnlyList<short> FloorCorners => _floorCorners;

    /// <summary>The four ceiling corner heights, 8.8 fixed point.</summary>
    public IReadOnlyList<short> CeilingCorners => _ceilingCorners;

    /// <summary>
    ///     Bytes 22..29: the downstand surfaces of the -x, +x, -row and +row sides, then their riser surfaces (each
    ///     <see cref="NoSurface" /> or a <c>.sur</c> row). A neighbor drawing a wall toward this cell paints it with the
    ///     slot of the side facing it (<see cref="DownstandSurface" />, <see cref="RiserSurface" />).
    /// </summary>
    public IReadOnlyList<byte> SurfaceSlots => _surfaceSlots;

    /// <summary>Byte 30: the ceiling underside surface (<see cref="NoSurface" /> or a <c>.sur</c> row).</summary>
    public byte UndersideSurface { get; }

    /// <summary>Byte 31: the ceiling top surface (<see cref="NoSurface" /> or a <c>.sur</c> row).</summary>
    public byte TopSurface { get; }

    /// <summary>Byte 32: the floor surface (<see cref="NoSurface" /> or a <c>.sur</c> row).</summary>
    public byte FloorSurface { get; }

    /// <summary>Byte 33. Not read by the zone draw path, and not a surface (106 values past the .sur count in 10 zones).</summary>
    public byte Byte33 { get; }

    /// <summary>Byte 34. Not read by the zone draw path.</summary>
    public byte Byte34 { get; }

    /// <summary>Byte 35: the corner nudge of the cell's minimum grid corner (<see cref="NudgeOffset" />).</summary>
    public byte Nudge { get; }

    /// <summary>
    ///     True when the lowest ceiling corner is at or below the highest floor corner — the
    ///     "floor meets ceiling" encoding of a solid cell.
    /// </summary>
    public bool IsSolid
    {
        get
        {
            var lowestCeiling = _ceilingCorners[0];
            var highestFloor = _floorCorners[0];
            for (var i = 1; i < CornerCount; i++)
            {
                if (_ceilingCorners[i] < lowestCeiling)
                {
                    lowestCeiling = _ceilingCorners[i];
                }

                if (_floorCorners[i] > highestFloor)
                {
                    highestFloor = _floorCorners[i];
                }
            }

            return lowestCeiling <= highestFloor;
        }
    }

    /// <summary>The downstand surface this cell's <paramref name="side" /> shows when the neighbor there draws it (byte 22 + side).</summary>
    public byte DownstandSurface(ShadowkeyCellSide side)
    {
        return _surfaceSlots[SideIndex(side)];
    }

    /// <summary>The riser surface this cell's <paramref name="side" /> shows when the neighbor there draws it (byte 26 + side).</summary>
    public byte RiserSurface(ShadowkeyCellSide side)
    {
        return _surfaceSlots[4 + SideIndex(side)];
    }

    /// <summary>
    ///     The (dX, dRow) a nudge code moves a vertex, in mesh units (256 a tile): 1 (+128, +128), 2 (-128, +128),
    ///     3 (-128, -128), 4 (+128, -128), 5 (+128, 0), 6 (-128, 0), 7 (0, +128), 8 (0, -128); 0 and 9..255 none.
    /// </summary>
    public static (int Dx, int Dr) NudgeOffset(byte code)
    {
        return code switch
        {
            1 => (NudgeStep, NudgeStep),
            2 => (-NudgeStep, NudgeStep),
            3 => (-NudgeStep, -NudgeStep),
            4 => (NudgeStep, -NudgeStep),
            5 => (NudgeStep, 0),
            6 => (-NudgeStep, 0),
            7 => (0, NudgeStep),
            8 => (0, -NudgeStep),
            _ => (0, 0)
        };
    }

    /// <summary>Converts one of this record's 8.8 fixed-point heights to world units.</summary>
    public static float ToUnits(short fixed88)
    {
        return fixed88 / 256f;
    }

    private static int SideIndex(ShadowkeyCellSide side)
    {
        return side switch
        {
            ShadowkeyCellSide.MinusX => 0,
            ShadowkeyCellSide.PlusX => 1,
            ShadowkeyCellSide.MinusRow => 2,
            ShadowkeyCellSide.PlusRow => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "A cell has four sides.")
        };
    }
}
