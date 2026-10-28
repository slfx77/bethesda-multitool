namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The floor height <c>6r51.app</c> reads at a point of a zone cell (0x1001BD50; read and emulated 2026-10-27,
///     docs/formats/shadowkey-6r51-entity-composite-20261027.md).
/// </summary>
/// <remarks>
///     <para>
///         Cell flag 0x04 (<see cref="ShadowkeyMapCell.FloorFromBelowFlag" />, byte 0 of the 6-byte <c>.zmp</c> cell) makes
///         the floor an integer bilinear over the <c>.zcp</c> floor corners (slot 0 at +6, (x, y + 1); 1 at +8, (x + 1,
///         y + 1); 2 at +10, (x + 1, y); 3 at +12, (x, y)) with fx = x &amp; 0xFF and fy = y &amp; 0xFF and every product
///         arithmetic-shifted right 8: b = c3 + ((c2 - c3) fx &gt;&gt; 8), a = c0 + ((c1 - c0) fx &gt;&gt; 8),
///         h = b + ((a - b) fy &gt;&gt; 8); without the flag the floor is the flat s16 at prototype +2
///         (<see cref="ShadowkeyCellPrototype.ReferenceFloor" />). Emulated 4,000 of 4,000 against the shipped routine;
///         the rivals score float bilinear 2,560, highest corner 2,383, triangle plane 2,405, flag ignored 2,442.
///     </para>
///     <para>
///         With it 1,467 of the 1,531 kind-2 placements on open cells and 9 of 9 kind-7 are stored exactly 128 above the
///         floor, the height the mob move clamp keeps (0x10001690, applied only while a mob moves). The deck rule
///         0x1001BEAC (a bridge cell, flags2 0x02) is Read only and not modeled.
///     </para>
/// </remarks>
internal static class ShadowkeyFloorQuery
{
    /// <summary>The floor height at mesh-unit point (<paramref name="x" />, <paramref name="y" />) of a cell.</summary>
    /// <param name="cell">The <c>.zmp</c> cell the point lies in.</param>
    /// <param name="prototype">The <c>.zcp</c> record the cell names.</param>
    /// <param name="x">The x coordinate in mesh units (24.8 tiles); only its low 8 bits enter.</param>
    /// <param name="y">The row coordinate in mesh units; only its low 8 bits enter.</param>
    /// <returns>The floor height, 8.8 tiles (mesh units).</returns>
    public static int Floor(ShadowkeyMapCell cell, ShadowkeyCellPrototype prototype, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        if (!cell.DrawsFloorFromBelow)
        {
            return prototype.ReferenceFloor;
        }

        var corners = prototype.FloorCorners;
        int c0 = corners[0], c1 = corners[1], c2 = corners[2], c3 = corners[3];
        var fx = x & 0xFF;
        var fy = y & 0xFF;
        var b = c3 + (((c2 - c3) * fx) >> 8);
        var a = c0 + (((c1 - c0) * fx) >> 8);
        return b + (((a - b) * fy) >> 8);
    }
}
