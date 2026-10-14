using System.Numerics;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Where the game puts a level's automap (<see cref="BosAutomap" />) in the world: spec 13.4 [C 0x001B2910, 0x001B07B8,
///     0x001B05C0] and 16 (V-HAND 2026-10-12): texel column = (x - cx) x 0.12 + trunc(w / 2), stored row = (y - cy) x 0.12 +
///     trunc(h / 2), so 0.12 texels per world unit, texel column k spanning [k, k + 1), stored row 0 the SOUTH edge (the
///     draw shows stored rows bottom-up with world +y up and +x right), and (cx, cy) the center of the union of every
///     element's box and the world origin (the draw's min and max accumulators start at 0).
/// </summary>
/// <remarks>
///     <para>
///         <b>Arithmetic.</b> 0.12 is the float the draw loads (0x3DF5C28F), trunc(w / 2) its <c>cvt.w.s</c> of w x 0.5; the
///         center is computed in float32 here, as the accumulators are floats. The EE's toward-zero rounding is not
///         reproduced (its effect is below a thousandth of a texel).
///     </para>
///     <para>
///         <b>Measured</b> (this package's scratch/scripts, an independent Python decoder over the 54 PS2 levels): every
///         Player1 placement lands on a drawn texel (At &gt;= 2), 112 of 112 on 54 levels, against 55 of 112 with the stored
///         rows read top-down; on 7 levels (CRB_1B, BRDG_1, DCKS_1, DCKS_2, DCKS_3, PIT, LAB_2B) the drawn texels' bounding box
///         equals the element union projected by this rule within 2.6 texels on every side, which pins the scale and the
///         offset. Two levels' element union leaves out the origin, where the origin term matters: CRB_3 keeps its drawn
///         texels inside the projected union and its start on a drawn texel only with the origin (without it the drawing
///         reaches 36 texels east of every element and the start misses); LAB_3B's drawing reaches 9.6 texels west of its
///         westmost element under the rule and 2.0 east without the origin, its start drawn either way: the one level the
///         rule fits worse, kept as the game's code reads (open).
///     </para>
/// </remarks>
/// <param name="CenterX">cx, world units.</param>
/// <param name="CenterY">cy, world units.</param>
/// <param name="Width">The automap's width in texels.</param>
/// <param name="Height">The automap's height in texels.</param>
internal readonly record struct BosAutomapPlacement(float CenterX, float CenterY, int Width, int Height)
{
    /// <summary>Automap texels per world unit: the float 0.12 the draw loads.</summary>
    public const float TexelsPerUnit = 0.12f;

    /// <summary>World units per texel, 1 / 0.12 in double precision over the float the draw loads.</summary>
    public const double UnitsPerTexel = 1.0 / TexelsPerUnit;

    /// <summary>trunc(w / 2): the texel column of the center.</summary>
    public int CenterColumn => Width / 2;

    /// <summary>trunc(h / 2): the stored row of the center.</summary>
    public int CenterRow => Height / 2;

    /// <summary>The world x of the automap's west edge (texel column 0's left edge).</summary>
    public double West => CenterX - CenterColumn * UnitsPerTexel;

    /// <summary>The world x of the automap's east edge.</summary>
    public double East => West + Width * UnitsPerTexel;

    /// <summary>The world y of the automap's south edge (stored row 0's lower edge).</summary>
    public double South => CenterY - CenterRow * UnitsPerTexel;

    /// <summary>The world y of the automap's north edge.</summary>
    public double North => South + Height * UnitsPerTexel;

    /// <summary>The placement of an automap of the given size in a world (see the type summary).</summary>
    /// <param name="world">The parsed world.</param>
    /// <param name="width">The automap's width in texels.</param>
    /// <param name="height">The automap's height in texels.</param>
    /// <returns>The placement.</returns>
    public static BosAutomapPlacement For(BosWorldFile world, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var (x, y) = Center(world);
        return new BosAutomapPlacement(x, y, width, height);
    }

    /// <summary>
    ///     The center of the union of every element's stored box (minimum corner at <c>+0x10</c>, maximum at <c>+0x20</c>,
    ///     water included) and the world origin, x and y: the accumulators start at 0.
    /// </summary>
    /// <param name="world">The parsed world.</param>
    /// <returns>(cx, cy).</returns>
    public static (float X, float Y) Center(BosWorldFile world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var minimum = Vector2.Zero;
        var maximum = Vector2.Zero;
        foreach (var element in world.Elements)
        {
            minimum = Vector2.Min(minimum, new Vector2(element.BoundsMin.X, element.BoundsMin.Y));
            maximum = Vector2.Max(maximum, new Vector2(element.BoundsMax.X, element.BoundsMax.Y));
        }

        return ((minimum.X + maximum.X) * 0.5f, (minimum.Y + maximum.Y) * 0.5f);
    }

    /// <summary>The texel column (continuous, texel k spanning [k, k + 1)) of a world x.</summary>
    /// <param name="x">World x.</param>
    /// <returns>(x - cx) x 0.12 + trunc(w / 2).</returns>
    public float Column(float x)
    {
        return (x - CenterX) * TexelsPerUnit + CenterColumn;
    }

    /// <summary>The stored row (continuous, row 0 the south edge) of a world y.</summary>
    /// <param name="y">World y.</param>
    /// <returns>(y - cy) x 0.12 + trunc(h / 2).</returns>
    public float Row(float y)
    {
        return (y - CenterY) * TexelsPerUnit + CenterRow;
    }
}
