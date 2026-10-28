namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     One rectangle of a zone's <c>.zon</c> trigger table: an axis-aligned span of whole map
///     tiles plus the script label the zone's Simkin <c>.s</c> file reacts to (<c>azra.s</c> uses
///     the names <c>ghasts</c>, <c>temple</c>, <c>queue</c>). Nothing here indexes a text table —
///     the join to script logic is by <see cref="Name" />.
///     <para>
///         Coordinates are WHOLE tiles, unlike <see cref="ShadowkeyEntity" /> and
///         <see cref="ShadowkeyPathPoint" />, which are 24.8 fixed point. Measured over all 256
///         retail rectangles: X0 is never past X1, Y0 never past Y1, and every rectangle stays
///         inside its zone's <c>.zmp</c> map (max 127 on the 128-tile zones, max column 53 and row
///         37 on ffarena's 64-tile map). The reader does not enforce that ordering — a degenerate
///         rectangle is data worth surfacing, not a reason to refuse the file.
///     </para>
///     <para>
///         ⚠ The fields are the STORED values. The game tests them in another frame (read 2026-10-28,
///         docs/formats/shadowkey-6r51-script-state-20261028.md): InitLevel stores the row as (x0, H - y0, x1, H - y1), H
///         the grid height, and tests x0 &lt;= column &lt; x1, H - y1 &lt;= row &lt; H - y0, so the world view draws a
///         rectangle half-open and flipped (<c>ShadowkeyWorldFrame.TriggerBounds</c>). <see cref="Width" /> and
///         <see cref="Height" /> keep their inclusive meaning for the record source, which shows the stored fields; the
///         world code does not use them.
///     </para>
/// </summary>
/// <param name="X0">The stored first column (the game's first tested column).</param>
/// <param name="Y0">The stored y0 (the game tests rows below H - y0).</param>
/// <param name="X1">The stored x1 (the game's first column past the rectangle).</param>
/// <param name="Y1">The stored y1 (the game's first tested row is H - y1).</param>
/// <param name="Name">
///     The script label, cut at the first NUL of the 64-byte field. Bytes after that NUL are
///     0xCC stack fill or stale text left by an earlier record of the same file — of the 256
///     retail rectangles, 72 have a tail of pure 0xCC, 184 have something else in it and 142 of
///     those carry printable stale text — and are discarded.
/// </param>
internal sealed record ShadowkeyTriggerZone(ushort X0, ushort Y0, ushort X1, ushort Y1, string Name)
{
    /// <summary>Tiles spanned horizontally, counting both stored edges (the record source's reading).</summary>
    public int Width => X1 - X0 + 1;

    /// <summary>Tiles spanned vertically, counting both stored edges (the record source's reading).</summary>
    public int Height => Y1 - Y0 + 1;
}
