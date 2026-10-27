namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     A zone vertex in the GAME's frame, as the quad drawer forms it: x and row in mesh units (256 a tile) with the
///     corner nudge applied, and the raw 8.8 height.
/// </summary>
/// <param name="X">The x, 256 per tile.</param>
/// <param name="Height">The raw 8.8 height.</param>
/// <param name="Row">The row coordinate, 256 per tile.</param>
internal readonly record struct ShadowkeyZonePoint(int X, int Height, int Row);

/// <summary>How a triangle of a face lies against the face's front (<see cref="ShadowkeyZoneShading.Orientation" />).</summary>
internal enum ShadowkeyTriangleOrientation
{
    /// <summary>Wound toward the face's front, as a proper face is.</summary>
    Front,

    /// <summary>A real triangle whose normal is perpendicular to the front axis (a sliver nudges stand on end).</summary>
    EdgeOn,

    /// <summary>Wound against the face's front (the face folds through itself).</summary>
    Inverted,

    /// <summary>Zero area: its cross product is zero.</summary>
    Degenerate
}

/// <summary>
///     The per-vertex terms of 6r51.app's zone drawer 0x1005D784 the documents use, in one place for the 3D terrain and
///     the 2D floor plan (<c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>): the corner nudge, the corner
///     light, the light row, the generated texture coordinates and their half-texel quantization, and the orientation of a
///     triangle against its face.
/// </summary>
/// <remarks>
///     <para>
///         <b>Light</b> [Read and emulated, C8]: per vertex <c>L = W+0x484 + light(cell under the UN-nudged vertex) - view
///         depth / 2</c>, clamped to [0x400, 0x3F00], W+0x484 = 0 (no writer; Inferred); the pixel shows the <c>.zlu</c> entry
///         of its texel in row <c>(L &gt;&gt; 8) + k</c>, k the light-row offset of the cell passed to the drawer. BMT takes
///         the static terms: zero view depth, no player light, entity flicker, full-bright or quarter-light state.
///     </para>
///     <para>
///         <b>Rows inside a triangle</b> (Read by the design review in the verifier's listing of the four rasterizers, NOT
///         emulated): a scanline span whose two end lights differ by at most 0x800 is drawn at ONE row,
///         <c>(L_left + L_right) &gt;&gt; 9</c> (0x10059EF8..0x10059F04, 0x1005A460..0x1005A47C in the near rasterizer, the same
///         threshold in the other three); a steeper span steps a light accumulator per pixel, affinely in screen space,
///         row <c>acc &gt;&gt; 8</c>. So the game's rows depend on the view. BMT draws each triangle at the row of its
///         centroid light, <see cref="TriangleRow" /> (a stated approximation).
///     </para>
///     <para>
///         <b>Texture coordinates</b> [Read and emulated, C5, V4, V5]: <c>u = (a + OffsetU) &lt;&lt; Log2U</c>,
///         <c>v = (b + OffsetV) &lt;&lt; Log2V</c> in 32-bit registers, (a, b) per mode, u negated under flag 0x02 and v under
///         0x01; the rasterizers take <c>u &gt;&gt; 7</c> and <c>v &gt;&gt; 7</c> per vertex (half a texel) before the
///         perspective divide.
///     </para>
/// </remarks>
internal static class ShadowkeyZoneShading
{
    /// <summary>The lowest vertex light the drawer passes on (0x1005DC84..0x1005DCA0).</summary>
    public const int MinimumLight = 0x400;

    /// <summary>The highest vertex light the drawer passes on.</summary>
    public const int MaximumLight = 0x3F00;

    /// <summary>Mesh units per tile: the drawer's 8.8 tile coordinates.</summary>
    public const int UnitsPerTile = 256;

    /// <summary>The face rule's identity, as the documents state it.</summary>
    public const string FaceRuleId = "shadowkey.zone.face-rule/1";

    /// <summary>The texture-coordinate rule's identity.</summary>
    public const string UvRuleId = "shadowkey.zone.generated-uv/1";

    /// <summary>The light stand-in's identity: one row per triangle, its centroid light.</summary>
    public const string LightRuleId = "shadowkey.zone.light-per-triangle/1";

    /// <summary>The face rule, as the documents state it.</summary>
    public const string FaceRule =
        "6R51.APP cell loop 0x10016D50..0x10017B08 and quad drawer 0x1005D784 (read and emulated, binding verifier " +
        "2026-10-26): interior cells only (the caster 0x1000F694 never lists a border cell); per cell the east, west, +row " +
        "and -row steps toward the neighbor N painted with N's band slot (riser where N's floor is higher at either shared " +
        "corner, downstand where max(floor, N ceiling) < ceiling), then the floor (byte 32), the ceiling underside (byte 30, " +
        "open cells) and the ceiling top (byte 31); x edges skipped when N's downstand slot is 0xFF; a surface of 0xFF or " +
        ".sur flag 0x20 is not drawn; corners nudged by the grid corner's cell byte 35; the static union of the faces the " +
        "game picks by eye height and camera side, every face single-sided";

    /// <summary>The texture-coordinate rule, as the documents state it.</summary>
    public const string UvRule =
        "generated (0x1005DE44..0x1005DF44): u = (a + offU) << s0, v = (b + offV) << s1 (32-bit), (a, b) = (x, row) " +
        "floors and ceilings, (row, h) mode 0, (-row, h) mode 1, (x, h) mode 2, (-x, h) mode 3, on the nudged vertex; u " +
        "negated under .sur flag 0x02, v under 0x01; quantized u >> 7, v >> 7 per vertex (0x10059A3C..0x10059A6C); " +
        "texture (sbyte)byte 7 clamped to 0 (V5); texel (v >> 8) & 127, (u >> 8) & 127, sampled nearest, wrapped";

    /// <summary>The light stand-in, as the documents state it.</summary>
    public const string LightRule =
        "per vertex the cell light of its UN-nudged grid corner, clamped to [0x400, 0x3F00], at zero view distance (no " +
        "depth falloff, fog, player light, flicker, full-bright or quarter-light state); each game triangle drawn through " +
        ".zlu row (L0 + L1 + L2) / 768 + k (its centroid light; k = (flags >> 4) & 3 of the cell passed to the drawer). The " +
        "game draws a scanline span at one row (L_left + L_right) >> 9 when its end lights differ by at most 0x800 and " +
        "steps the row per pixel otherwise (read by the design review, not emulated), so its rows depend on the view";

    /// <summary>The (dX, dRow) the vertex at grid corner (i, j) moves: cell (i, j)'s prototype byte 35 (C13).</summary>
    public static (int Dx, int Dr) Nudge(ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes, int i, int j)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        return ShadowkeyCellPrototype.NudgeOffset(prototypes.Records[map.Cell(i, j).PrototypeIndex].Nudge);
    }

    /// <summary>A face corner as the drawer places it: (256 i + dX, height, 256 j + dRow) with the grid corner's nudge.</summary>
    public static ShadowkeyZonePoint Vertex(ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes,
        ShadowkeyTileCorner corner)
    {
        var (dx, dr) = Nudge(map, prototypes, corner.X, corner.Y);
        return new ShadowkeyZonePoint(corner.X * UnitsPerTile + dx, corner.Height, corner.Y * UnitsPerTile + dr);
    }

    /// <summary>
    ///     The light of the vertex at grid corner (i, j) at zero view distance: cell (i, j)'s stored light (V10), clamped
    ///     to [<see cref="MinimumLight" />, <see cref="MaximumLight" />]. A nudge does not move it (C13).
    /// </summary>
    public static int CornerLight(ShadowkeyZoneMap map, int i, int j)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Math.Clamp((int)map.Cell(i, j).Light, MinimumLight, MaximumLight);
    }

    /// <summary>The <c>.zlu</c> row of a light: <c>(L &gt;&gt; 8) + k</c>.</summary>
    public static int Row(int light, int k)
    {
        return (light >> 8) + k;
    }

    /// <summary>The row BMT draws a whole triangle at: its centroid light, <c>(L0 + L1 + L2) / 768 + k</c> (stated approximation).</summary>
    public static int TriangleRow(int light0, int light1, int light2, int k)
    {
        return (light0 + light1 + light2) / 768 + k;
    }

    /// <summary>
    ///     The game's u and v of a vertex (in 1/256 texel, before the half-texel step) on a face of
    ///     <paramref name="uvMode" /> (see the type remarks): 32-bit arithmetic, a shift of 32 or more giving 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The mode is not 0..5.</exception>
    public static (int U, int V) TexelCoordinates(ShadowkeySurface surface, int uvMode, ShadowkeyZonePoint point)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var (a, b) = uvMode switch
        {
            ShadowkeyTileQuads.WestWallMode => (point.Row, point.Height),
            ShadowkeyTileQuads.EastWallMode => (unchecked(-point.Row), point.Height),
            ShadowkeyTileQuads.PlusRowWallMode => (point.X, point.Height),
            ShadowkeyTileQuads.MinusRowWallMode => (unchecked(-point.X), point.Height),
            ShadowkeyTileQuads.CeilingMode or ShadowkeyTileQuads.FloorMode => (point.X, point.Row),
            _ => throw new ArgumentOutOfRangeException(nameof(uvMode), uvMode, "A zone face's texture mode is 0..5.")
        };
        var u = ShiftLeft(unchecked(a + surface.OffsetU), surface.Log2U);
        var v = ShiftLeft(unchecked(b + surface.OffsetV), surface.Log2V);
        if (surface.NegatesU)
        {
            u = unchecked(-u);
        }

        if (surface.NegatesV)
        {
            v = unchecked(-v);
        }

        return (u, v);
    }

    /// <summary>An ARM left shift by a register: the 32-bit value shifted, 0 for an amount of 32 or more.</summary>
    public static int ShiftLeft(int value, byte amount)
    {
        return amount >= 32 ? 0 : unchecked(value << amount);
    }

    /// <summary>The rasterizers' half-texel step (V4): an arithmetic shift right by 7.</summary>
    public static int HalfTexel(int value)
    {
        return value >> 7;
    }

    /// <summary>
    ///     The front of a face kind in the game's frame (x, height, row): floors and tops up, undersides down, walls into
    ///     the drawn cell. A proper face's <c>cross(v1 - v0, v2 - v0)</c> in the game's vertex order points along it.
    /// </summary>
    public static (int X, int Height, int Row) Front(ShadowkeyTileQuadKind kind, ShadowkeyWallEdge? edge)
    {
        return kind switch
        {
            ShadowkeyTileQuadKind.Floor or ShadowkeyTileQuadKind.Top => (0, 1, 0),
            ShadowkeyTileQuadKind.Underside => (0, -1, 0),
            _ => edge switch
            {
                ShadowkeyWallEdge.East => (-1, 0, 0),
                ShadowkeyWallEdge.West => (1, 0, 0),
                ShadowkeyWallEdge.PlusRow => (0, 0, -1),
                ShadowkeyWallEdge.MinusRow => (0, 0, 1),
                _ => throw new ArgumentException("A wall names its edge.", nameof(edge))
            }
        };
    }

    /// <summary>
    ///     How the game triangle (a, b, c) lies against its face's front: <see cref="ShadowkeyTriangleOrientation.Degenerate" />
    ///     when its cross product is zero, else by the sign of the cross product along the front axis (zero is
    ///     <see cref="ShadowkeyTriangleOrientation.EdgeOn" />, a real triangle seen edge-on along that axis).
    /// </summary>
    public static ShadowkeyTriangleOrientation Orientation(ShadowkeyTileQuadKind kind, ShadowkeyWallEdge? edge,
        ShadowkeyZonePoint a, ShadowkeyZonePoint b, ShadowkeyZonePoint c)
    {
        long ux = b.X - a.X, uh = b.Height - a.Height, ur = b.Row - a.Row;
        long wx = c.X - a.X, wh = c.Height - a.Height, wr = c.Row - a.Row;
        var nx = uh * wr - ur * wh;
        var nh = ur * wx - ux * wr;
        var nr = ux * wh - uh * wx;
        if (nx == 0 && nh == 0 && nr == 0)
        {
            return ShadowkeyTriangleOrientation.Degenerate;
        }

        var (fx, fh, fr) = Front(kind, edge);
        var along = nx * fx + nh * fh + nr * fr;
        if (along > 0)
        {
            return ShadowkeyTriangleOrientation.Front;
        }

        return along == 0 ? ShadowkeyTriangleOrientation.EdgeOn : ShadowkeyTriangleOrientation.Inverted;
    }
}
