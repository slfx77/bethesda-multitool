namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>One scape polygon's shade under a light (<see cref="RedguardScapeShading.Shade" />).</summary>
/// <param name="Row">
///     The light row: <c>world_ambient</c> plus the sun term, evaluated without RG.EXE's 32-bit wrap (capped at
///     <see cref="int.MaxValue" />).
/// </param>
/// <param name="FacesSun">Whether the sun term applies: the polygon faces the sun and the sun's brightness is positive.</param>
/// <param name="Wrapped">
///     Whether RG.EXE's 32-bit product wraps for this polygon (<see cref="RedguardScapeShading.WrapShift" />), so the
///     engine picks a negative row and reads memory below its SHADE table, which BMT cannot reproduce; BMT draws the
///     polygon unshaded instead, the value the product has without the wrap (always past row 63).
/// </param>
internal readonly record struct RedguardScapeShade(int Row, bool FacesSun, bool Wrapped)
{
    /// <summary>Whether the polygon draws its raw texels (a row at or past <see cref="RedguardScapeShading.UnshadedRow" />).</summary>
    public bool IsUnshaded => Row >= RedguardScapeShading.UnshadedRow;

    /// <summary>
    ///     The row a texture variant is keyed by: the row itself below <see cref="RedguardScapeShading.UnshadedRow" />,
    ///     else <see cref="RedguardScapeShading.UnshadedRow" /> for every unshaded polygon.
    /// </summary>
    public int VariantRow => Math.Min(Row, RedguardScapeShading.UnshadedRow);
}
