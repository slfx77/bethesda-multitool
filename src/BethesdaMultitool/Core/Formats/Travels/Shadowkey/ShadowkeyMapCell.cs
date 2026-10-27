namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     One 6-byte cell of a Shadowkey zone grid (see <see cref="ShadowkeyZoneMap" />):
///     <c>u8 flags, u8 flags2, u16 light, u16 prototypeIndex</c>, little-endian.
///     <para>
///         ⚑ Read from <c>6R51.APP</c> (investigator and binding verifier 2026-10-26;
///         <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>). The u16 at +2 is the cell's 8.8 LIGHT: the
///         load step calc_lights (0x1000F130) zeroes it, casts 256 rays of +0x40 per half-tile step from the center of every
///         interior cell flagged <see cref="LightSourceFlag" /> until a blocked cell, adds the prototype's
///         <see cref="ShadowkeyCellPrototype.AmbientLight" /> shifted left 8 and clamps to [0, 0x3F00]; emulated over all 21
///         retail zones with the field poisoned first, it reproduces the stored value on 331,776 of 331,776 cells (controls:
///         the prototype ambient alone 91,120, zero 12,363). The zone drawer reads cell (i, j)'s light as the light of grid
///         CORNER (i, j) (0x1005D86C..0x1005D894), so a vertex at that corner takes it, whatever face it belongs to.
///     </para>
///     <para>
///         Flags [Read and emulated]: 0x01 light source (calc_lights), 0x02 blocked, 0x04 the floor is also drawn with the
///         eye below the prototype's reference floor, 0x08 the per-edge camera-side tests are skipped and visibility rays pass
///         a blocked cell, 0x10 and 0x20 the light-row offset k (the zone drawer adds k rows, 0x1005DF84..0x1005DF94), 0x40
///         the ceiling reference is ceiling corner 3. Flag 0x80 and <see cref="Flags2" /> are not read by the zone draw path
///         (their purpose is open).
///     </para>
/// </summary>
/// <param name="Flags">Byte +0 (see the type remarks).</param>
/// <param name="Flags2">Byte +1. Not read by the zone draw path; never holds a bit outside 0x02/0x04/0x20/0x40 on retail.</param>
/// <param name="Raw">The u16 at +2, the cell's 8.8 light (<see cref="Light" />), kept as the persisted field.</param>
/// <param name="PrototypeIndex">u16 at +4: an index into the zone's <c>.zcp</c> table.</param>
internal readonly record struct ShadowkeyMapCell(byte Flags, byte Flags2, ushort Raw, ushort PrototypeIndex)
{
    /// <summary>Bit of <see cref="Flags" /> that makes the cell a light source for calc_lights.</summary>
    public const byte LightSourceFlag = 0x01;

    /// <summary>Bit of <see cref="Flags" /> that marks a cell blocked/solid.</summary>
    public const byte BlockedFlag = 0x02;

    /// <summary>Bit of <see cref="Flags" /> that draws the floor with the eye below the reference floor too.</summary>
    public const byte FloorFromBelowFlag = 0x04;

    /// <summary>Bit of <see cref="Flags" /> that skips the camera-side edge tests (and lets visibility rays pass).</summary>
    public const byte SeeThroughFlag = 0x08;

    /// <summary>The two bits of <see cref="Flags" /> that hold the light-row offset k.</summary>
    public const byte LightRowOffsetMask = 0x30;

    /// <summary>Bit of <see cref="Flags" /> that takes ceiling corner 3 as the ceiling reference.</summary>
    public const byte CeilingReferenceCorner3Flag = 0x40;

    /// <summary>True when the cell is blocked/solid (<see cref="Flags" /> bit 0x02).</summary>
    public bool IsBlocked => (Flags & BlockedFlag) != 0;

    /// <summary>True when calc_lights casts its rays from this cell (<see cref="Flags" /> bit 0x01).</summary>
    public bool IsLightSource => (Flags & LightSourceFlag) != 0;

    /// <summary>True when the game also draws the floor with the eye below the reference floor (bit 0x04).</summary>
    public bool DrawsFloorFromBelow => (Flags & FloorFromBelowFlag) != 0;

    /// <summary>True when the game skips the camera-side edge tests for this cell's walls (bit 0x08).</summary>
    public bool IsSeeThrough => (Flags & SeeThroughFlag) != 0;

    /// <summary>True when the ceiling reference is ceiling corner 3 (bit 0x40).</summary>
    public bool CeilingReferenceIsCorner3 => (Flags & CeilingReferenceCorner3Flag) != 0;

    /// <summary>The light-row offset k, <c>(Flags &gt;&gt; 4) &amp; 3</c>: rows the zone drawer adds to a face this cell is passed for.</summary>
    public int LightRowOffset => (Flags >> 4) & 3;

    /// <summary>The cell's 8.8 light, the light of grid corner (x, y) (see the type remarks).</summary>
    public ushort Light => Raw;

    /// <summary>
    ///     True when the low 6 bits of <see cref="Raw" /> are clear, as on every retail cell: calc_lights adds 0x40 per ray
    ///     step and the ambient shifted left 8, so a light it computed never sets them.
    /// </summary>
    public bool RawLowBitsClear => (Raw & 0x3F) == 0;
}
