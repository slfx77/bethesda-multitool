namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>What a terrain quad is: the faces 6r51.app's cell loop draws (<see cref="ShadowkeyTileQuads" />).</summary>
internal enum ShadowkeyTileQuadKind
{
    /// <summary>An open cell's floor (<c>.zcp</c> byte 32).</summary>
    Floor,

    /// <summary>An open cell's ceiling seen from below (byte 30).</summary>
    Underside,

    /// <summary>A cell's ceiling seen from above, open or blocked (byte 31).</summary>
    Top,

    /// <summary>A step where the neighbor's floor is higher at either shared corner (the neighbor's riser slot).</summary>
    Riser,

    /// <summary>A step down from this cell's ceiling to the higher of its floor and the neighbor's ceiling (the neighbor's downstand slot).</summary>
    Downstand
}

/// <summary>The edge of the drawn cell a wall stands on; the neighbor is the cell across it.</summary>
internal enum ShadowkeyWallEdge
{
    /// <summary>The edge at x + 1 (neighbor (x + 1, y)).</summary>
    East,

    /// <summary>The edge at x (neighbor (x - 1, y)).</summary>
    West,

    /// <summary>The edge at row y + 1 (neighbor (x, y + 1)).</summary>
    PlusRow,

    /// <summary>The edge at row y (neighbor (x, y - 1)).</summary>
    MinusRow
}

/// <summary>
///     One corner of a terrain quad on the tile grid: whole grid-corner coordinates and the raw 8.8 height of the
///     <c>.zcp</c> record (256 per tile), so a consumer converts to its own unit without rounding the rule.
/// </summary>
/// <param name="X">Grid-corner column, 0..width.</param>
/// <param name="Y">Grid-corner row, 0..height.</param>
/// <param name="Height">The raw 8.8 fixed-point height.</param>
internal readonly record struct ShadowkeyTileCorner(int X, int Y, short Height);

/// <summary>
///     One face of the cell loop: its kind, the wall edge (walls only), the drawn cell, the cell passed to the drawer
///     (the neighbor for a wall, the cell itself otherwise: its flags select the light-row offset), the <c>.sur</c> row,
///     the texture-coordinate mode and the four corners in the GAME's vertex order v0..v3. The game draws the triangles
///     (v0, v1, v2) and (v0, v2, v3).
/// </summary>
/// <param name="Kind">Floor, underside, top, riser or downstand.</param>
/// <param name="Edge">The wall edge, or null for a horizontal face.</param>
/// <param name="X">The drawn cell's column.</param>
/// <param name="Y">The drawn cell's row.</param>
/// <param name="PassedX">The column of the cell passed to the drawer.</param>
/// <param name="PassedY">The row of the cell passed to the drawer.</param>
/// <param name="Surface">The <c>.sur</c> row, or <see cref="ShadowkeyCellPrototype.NoSurface" />.</param>
/// <param name="UvMode">The texture-coordinate mode (<see cref="ShadowkeyTileQuads.WestWallMode" /> .. <see cref="ShadowkeyTileQuads.FloorMode" />).</param>
/// <param name="V0">Vertex 0.</param>
/// <param name="V1">Vertex 1.</param>
/// <param name="V2">Vertex 2.</param>
/// <param name="V3">Vertex 3.</param>
internal readonly record struct ShadowkeyTileQuad(
    ShadowkeyTileQuadKind Kind,
    ShadowkeyWallEdge? Edge,
    int X,
    int Y,
    int PassedX,
    int PassedY,
    byte Surface,
    int UvMode,
    ShadowkeyTileCorner V0,
    ShadowkeyTileCorner V1,
    ShadowkeyTileCorner V2,
    ShadowkeyTileCorner V3)
{
    /// <summary>True for a riser or a downstand.</summary>
    public bool IsWall => Kind is ShadowkeyTileQuadKind.Riser or ShadowkeyTileQuadKind.Downstand;

    /// <summary>Vertex <paramref name="index" /> (0..3) in the game's order.</summary>
    public ShadowkeyTileCorner Corner(int index)
    {
        return index switch
        {
            0 => V0,
            1 => V1,
            2 => V2,
            3 => V3,
            _ => throw new ArgumentOutOfRangeException(nameof(index), index, "A quad has four vertices.")
        };
    }
}

/// <summary>
///     The one zone face rule, read from <c>6R51.APP</c>'s cell loop 0x10016D50..0x10017B08 and quad drawer 0x1005D784
///     (investigator and binding verifier 2026-10-26; <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>), which
///     the zone reader's terrain document and the 2D floor plan both call, so the rule lives once.
/// </summary>
/// <remarks>
///     <para>
///         <b>Cells.</b> Interior cells only, 1..W-2 x 1..H-2, row by row with x fastest: the visibility caster never lists
///         a border cell (0x1000F694..0x1000FA78), so a border cell's own faces are never drawn, while an interior cell's
///         walls toward a border cell are (painted with the border cell's slots). Blocked interior cells emit their walls and
///         their top.
///     </para>
///     <para>
///         <b>Per cell</b>, in the game's order: the east, west, +row and -row walls (a riser, then a downstand), the
///         floor, the ceiling underside (open cells) and the ceiling top. A wall is a STEP toward the edge neighbor N, with
///         raw corner heights (no clamp): a riser where N's floor is higher at either shared corner, painted with N's riser
///         slot for the side facing the cell (<see cref="ShadowkeyCellPrototype.RiserSurface" />); a downstand where the higher
///         of the cell's floor and N's ceiling is below the cell's ceiling at either shared corner, painted with N's
///         downstand slot (<see cref="ShadowkeyCellPrototype.DownstandSurface" />). On the x edges both faces are skipped when
///         N's downstand slot is 0xFF, and flag 0x02 on that slot's <c>.sur</c> row swaps the u mode 1 and 0 for both
///         faces; the row edges have no skip. Controls in the claims: 789,548 retail drawer calls over 8 zones equal the
///         verifier's model; "walls from the cell's own slots" scores 18 of 1,748 to 10,840 of 13,308 wall calls.
///     </para>
///     <para>
///         <b>The static union.</b> The game picks the floor, the underside or the top per cell by the eye height against
///         the prototype's references, and submits a wall only from the drawn cell's side unless the cell carries flag
///         0x08. This rule returns them ALL (BMT's stated choice): every face is single-sided and the game culls by screen
///         winding, so back-face culling makes the game's choice for every flat face.
///     </para>
///     <para>
///         <b>Corners</b> (the measured <c>.zcp</c> slot table, <see cref="CornerOffset" />): slot 0 (x, y + 1), 1
///         (x + 1, y + 1), 2 (x + 1, y), 3 (x, y). The floor walks slots 0, 1, 2, 3, the underside 3, 2, 1, 0 and the top
///         0, 1, 2, 3, so the game splits floors and tops along slot 0 to slot 2 and undersides along slot 3 to slot 1.
///         Wall vertex orders: section 2 of the format document (the verifier's model, every vertex word equal on the
///         789,548 retail drawer calls).
///     </para>
///     <para>
///         A face is drawn only when its surface is not 0xFF and its <c>.sur</c> row lacks flag 0x20; the rule drops the
///         others unless <c>includeUndrawn</c> asks for the face records the drawer would refuse.
///     </para>
/// </remarks>
internal static class ShadowkeyTileQuads
{
    /// <summary>The u mode of a west wall: (row, height).</summary>
    public const int WestWallMode = 0;

    /// <summary>The u mode of an east wall: (-row, height).</summary>
    public const int EastWallMode = 1;

    /// <summary>The u mode of a +row wall: (x, height).</summary>
    public const int PlusRowWallMode = 2;

    /// <summary>The u mode of a -row wall: (-x, height).</summary>
    public const int MinusRowWallMode = 3;

    /// <summary>The u mode of a ceiling underside or top: (x, row).</summary>
    public const int CeilingMode = 4;

    /// <summary>The u mode of a floor: (x, row).</summary>
    public const int FloorMode = 5;

    /// <summary>Corner slot to tile-corner offset, two bytes per slot (dx then dy).</summary>
    private static ReadOnlySpan<byte> CornerOffsets => [0, 1, 1, 1, 1, 0, 0, 0];

    /// <summary>The tile-corner offset of one <c>.zcp</c> corner slot.</summary>
    public static (int Dx, int Dy) CornerOffset(int slot)
    {
        if ((uint)slot >= ShadowkeyCellPrototype.CornerCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(slot), slot, $"A corner slot must be 0..{ShadowkeyCellPrototype.CornerCount - 1}.");
        }

        return (CornerOffsets[slot * 2], CornerOffsets[slot * 2 + 1]);
    }

    /// <summary>True when a face with <paramref name="surface" /> is drawn: not 0xFF, a row of the table, not flag 0x20.</summary>
    public static bool IsDrawn(byte surface, IReadOnlyList<ShadowkeySurface> surfaces)
    {
        ArgumentNullException.ThrowIfNull(surfaces);
        return surface != ShadowkeyCellPrototype.NoSurface && surface < surfaces.Count && !surfaces[surface].IsHidden;
    }

    /// <summary>
    ///     Enumerates the zone's faces in the game's order (see the type remarks). The grid and the surface bytes are
    ///     validated first, so a cell naming a missing prototype or a prototype naming a missing surface throws
    ///     <see cref="InvalidDataException" /> before any face is returned.
    /// </summary>
    /// <param name="map">The grid.</param>
    /// <param name="prototypes">Its prototypes.</param>
    /// <param name="surfaces">The zone's <c>.sur</c> rows.</param>
    /// <param name="includeUndrawn">Also return the face records whose surface is 0xFF or hidden (the drawer refuses them).</param>
    /// <exception cref="InvalidDataException">A cell indexes a missing prototype, or a prototype a missing surface.</exception>
    public static IEnumerable<ShadowkeyTileQuad> Enumerate(
        ShadowkeyZoneMap map,
        ShadowkeyCellPrototypes prototypes,
        IReadOnlyList<ShadowkeySurface> surfaces,
        bool includeUndrawn = false)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(surfaces);
        prototypes.ValidateAgainst(map, prototypes.Name);
        prototypes.ValidateSurfaces(surfaces.Count, prototypes.Name);
        return EnumerateCore(map, prototypes, surfaces, includeUndrawn);
    }

    private static IEnumerable<ShadowkeyTileQuad> EnumerateCore(
        ShadowkeyZoneMap map,
        ShadowkeyCellPrototypes prototypes,
        IReadOnlyList<ShadowkeySurface> surfaces,
        bool includeUndrawn)
    {
        var faces = new List<ShadowkeyTileQuad>(16);
        for (var y = 1; y < map.Height - 1; y++)
        {
            for (var x = 1; x < map.Width - 1; x++)
            {
                faces.Clear();
                Cell(map, prototypes, surfaces, x, y, faces);
                foreach (var face in faces)
                {
                    if (includeUndrawn || IsDrawn(face.Surface, surfaces))
                    {
                        yield return face;
                    }
                }
            }
        }
    }

    /// <summary>Every face record of one interior cell, in the game's order (see the type remarks).</summary>
    private static void Cell(
        ShadowkeyZoneMap map,
        ShadowkeyCellPrototypes prototypes,
        IReadOnlyList<ShadowkeySurface> surfaces,
        int x,
        int y,
        List<ShadowkeyTileQuad> faces)
    {
        var cell = map.Cell(x, y);
        var prototype = prototypes.Records[cell.PrototypeIndex];
        var f = prototype.FloorCorners;
        var c = prototype.CeilingCorners;

        // East: N = (x + 1, y), its -x side faces this cell.
        var east = prototypes.Records[map.Cell(x + 1, y).PrototypeIndex];
        var eastDownstand = east.DownstandSurface(ShadowkeyCellSide.MinusX);
        if (eastDownstand != ShadowkeyCellPrototype.NoSurface)
        {
            var mode = surfaces[eastDownstand].NegatesU ? WestWallMode : EastWallMode;
            var nf = east.FloorCorners;
            var nc = east.CeilingCorners;
            if (f[2] < nf[3] || f[1] < nf[0])
            {
                faces.Add(Wall(ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.East, x, y, x + 1, y,
                    east.RiserSurface(ShadowkeyCellSide.MinusX), mode,
                    new ShadowkeyTileCorner(x + 1, y, nf[3]), new ShadowkeyTileCorner(x + 1, y, f[2]),
                    new ShadowkeyTileCorner(x + 1, y + 1, f[1]), new ShadowkeyTileCorner(x + 1, y + 1, nf[0])));
            }

            if (Math.Max(f[2], nc[3]) < c[2] || Math.Max(f[1], nc[0]) < c[1])
            {
                faces.Add(Wall(ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.East, x, y, x + 1, y, eastDownstand,
                    mode, new ShadowkeyTileCorner(x + 1, y, c[2]), new ShadowkeyTileCorner(x + 1, y, Math.Max(f[2], nc[3])),
                    new ShadowkeyTileCorner(x + 1, y + 1, Math.Max(f[1], nc[0])),
                    new ShadowkeyTileCorner(x + 1, y + 1, c[1])));
            }
        }

        // West: N = (x - 1, y), its +x side faces this cell.
        var west = prototypes.Records[map.Cell(x - 1, y).PrototypeIndex];
        var westDownstand = west.DownstandSurface(ShadowkeyCellSide.PlusX);
        if (westDownstand != ShadowkeyCellPrototype.NoSurface)
        {
            var mode = surfaces[westDownstand].NegatesU ? EastWallMode : WestWallMode;
            var nf = west.FloorCorners;
            var nc = west.CeilingCorners;
            if (f[0] < nf[1] || f[3] < nf[2])
            {
                faces.Add(Wall(ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.West, x, y, x - 1, y,
                    west.RiserSurface(ShadowkeyCellSide.PlusX), mode,
                    new ShadowkeyTileCorner(x, y + 1, nf[1]), new ShadowkeyTileCorner(x, y + 1, f[0]),
                    new ShadowkeyTileCorner(x, y, f[3]), new ShadowkeyTileCorner(x, y, nf[2])));
            }

            if (Math.Max(f[0], nc[1]) < c[0] || Math.Max(f[3], nc[2]) < c[3])
            {
                faces.Add(Wall(ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.West, x, y, x - 1, y, westDownstand,
                    mode, new ShadowkeyTileCorner(x, y + 1, c[0]), new ShadowkeyTileCorner(x, y + 1, Math.Max(f[0], nc[1])),
                    new ShadowkeyTileCorner(x, y, Math.Max(f[3], nc[2])), new ShadowkeyTileCorner(x, y, c[3])));
            }
        }

        // +row: N = (x, y + 1), its -row side faces this cell; no skip on a row edge.
        var plusRow = prototypes.Records[map.Cell(x, y + 1).PrototypeIndex];
        var pf = plusRow.FloorCorners;
        var pc = plusRow.CeilingCorners;
        if (f[1] < pf[2] || f[0] < pf[3])
        {
            faces.Add(Wall(ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.PlusRow, x, y, x, y + 1,
                plusRow.RiserSurface(ShadowkeyCellSide.MinusRow), PlusRowWallMode,
                new ShadowkeyTileCorner(x + 1, y + 1, pf[2]), new ShadowkeyTileCorner(x + 1, y + 1, f[1]),
                new ShadowkeyTileCorner(x, y + 1, f[0]), new ShadowkeyTileCorner(x, y + 1, pf[3])));
        }

        if (Math.Max(f[1], pc[2]) < c[1] || Math.Max(f[0], pc[3]) < c[0])
        {
            faces.Add(Wall(ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.PlusRow, x, y, x, y + 1,
                plusRow.DownstandSurface(ShadowkeyCellSide.MinusRow), PlusRowWallMode,
                new ShadowkeyTileCorner(x + 1, y + 1, c[1]), new ShadowkeyTileCorner(x + 1, y + 1, Math.Max(f[1], pc[2])),
                new ShadowkeyTileCorner(x, y + 1, Math.Max(f[0], pc[3])), new ShadowkeyTileCorner(x, y + 1, c[0])));
        }

        // -row: N = (x, y - 1), its +row side faces this cell; no skip on a row edge.
        var minusRow = prototypes.Records[map.Cell(x, y - 1).PrototypeIndex];
        var mf = minusRow.FloorCorners;
        var mc = minusRow.CeilingCorners;
        if (f[3] < mf[0] || f[2] < mf[1])
        {
            faces.Add(Wall(ShadowkeyTileQuadKind.Riser, ShadowkeyWallEdge.MinusRow, x, y, x, y - 1,
                minusRow.RiserSurface(ShadowkeyCellSide.PlusRow), MinusRowWallMode,
                new ShadowkeyTileCorner(x, y, mf[0]), new ShadowkeyTileCorner(x, y, f[3]),
                new ShadowkeyTileCorner(x + 1, y, f[2]), new ShadowkeyTileCorner(x + 1, y, mf[1])));
        }

        if (Math.Max(f[3], mc[0]) < c[3] || Math.Max(f[2], mc[1]) < c[2])
        {
            faces.Add(Wall(ShadowkeyTileQuadKind.Downstand, ShadowkeyWallEdge.MinusRow, x, y, x, y - 1,
                minusRow.DownstandSurface(ShadowkeyCellSide.PlusRow), MinusRowWallMode,
                new ShadowkeyTileCorner(x, y, c[3]), new ShadowkeyTileCorner(x, y, Math.Max(f[3], mc[0])),
                new ShadowkeyTileCorner(x + 1, y, Math.Max(f[2], mc[1])), new ShadowkeyTileCorner(x + 1, y, c[2])));
        }

        if (!cell.IsBlocked)
        {
            faces.Add(new ShadowkeyTileQuad(ShadowkeyTileQuadKind.Floor, null, x, y, x, y, prototype.FloorSurface,
                FloorMode, Slot(x, y, 0, f[0]), Slot(x, y, 1, f[1]), Slot(x, y, 2, f[2]), Slot(x, y, 3, f[3])));
            faces.Add(new ShadowkeyTileQuad(ShadowkeyTileQuadKind.Underside, null, x, y, x, y,
                prototype.UndersideSurface, CeilingMode, Slot(x, y, 3, c[3]), Slot(x, y, 2, c[2]), Slot(x, y, 1, c[1]),
                Slot(x, y, 0, c[0])));
        }

        faces.Add(new ShadowkeyTileQuad(ShadowkeyTileQuadKind.Top, null, x, y, x, y, prototype.TopSurface, CeilingMode,
            Slot(x, y, 0, c[0]), Slot(x, y, 1, c[1]), Slot(x, y, 2, c[2]), Slot(x, y, 3, c[3])));
    }

    private static ShadowkeyTileQuad Wall(ShadowkeyTileQuadKind kind, ShadowkeyWallEdge edge, int x, int y, int passedX,
        int passedY, byte surface, int mode, ShadowkeyTileCorner v0, ShadowkeyTileCorner v1, ShadowkeyTileCorner v2,
        ShadowkeyTileCorner v3)
    {
        return new ShadowkeyTileQuad(kind, edge, x, y, passedX, passedY, surface, mode, v0, v1, v2, v3);
    }

    /// <summary>The grid corner of one corner slot of cell (x, y), at a raw height.</summary>
    private static ShadowkeyTileCorner Slot(int x, int y, int slot, short height)
    {
        var (dx, dy) = CornerOffset(slot);
        return new ShadowkeyTileCorner(x + dx, y + dy, height);
    }
}
