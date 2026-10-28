namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's height of a point on the resident terrain, sub_14B45B with its plane solver sub_14C021 (claim heights-12,
///     read and emulated on 15,000 of 15,000 points over six states, verified 2026-10-27;
///     docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 10): the north-west / south-east triangle of the
///     point's quad, in exact integers.
/// </summary>
/// <remarks>
///     column = (X &gt;&gt; 8) &amp; 0xFF, row = ((Ztop - Z) &gt;&gt; 8) &amp; 0xFF, fx = X &amp; 0xFF, fz = (Ztop - Z) &amp; 0xFF, and
///     y(r, c) = T[H[(r &amp; 0xFF) &lt;&lt; 8 | (c &amp; 0xFF)] &amp; 0x7F] &lt;&lt; 8. When fz - fx is above 0 the triangle is
///     (0, y(row, col), 0), (0, y(row + 1, col), 0x10000), (0x10000, y(row + 1, col + 1), 0x10000); else (0, y(row, col), 0),
///     (0x10000, y(row + 1, col + 1), 0x10000), (0x10000, y(row, col + 1), 0). The plane: d1 = v1 - v0, d2 = v2 - v1,
///     p = ((fx &lt;&lt; 8) - x0, y0, (fz &lt;&lt; 8) - z0); with 64-bit products and low32(a) the low 32 bits of a &gt;&gt; 8 (the
///     shrd), D = -low32(d1.z d2.x - d1.x d2.z) (0 gives the result 0), A = -low32(d1.z p.x - d1.x p.z), B = -low32(p.z
///     d2.x - p.x d2.z), y = trunc((B d1.y + A d2.y) / D) + p.y; the height is -((y + 0x80) &gt;&gt; 8), FALL.EXE's Y (down).
///     Near misses (points of 15,000 agreeing): the other diagonal 6,465, bilinear 7,061, no rounding 9,956, Z counted
///     northward 593, bit 7 kept 2,256.
/// </remarks>
internal static class DaggerfallTerrainQuery
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.terrain-height/1";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read and emulated from FALL.EXE 1.07 (claim heights-12, verified 2026-10-27): sub_14B45B picks the quad's north-west " +
        "/ south-east triangle by fz - fx and sub_14C021 solves its plane in 64-bit integer products with shrd 8; 15,000 of " +
        "15,000 emulated points agree (the other diagonal 6,465, bilinear 7,061, no rounding 9,956)";

    private const int Corner = 0x10000;

    /// <summary>FALL.EXE's Y of the terrain at an engine position (positive down; see the type remarks).</summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <returns>The Y.</returns>
    public static int EngineY(DaggerfallTerrainMaps maps, int x, int z)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var fromTop = unchecked(DaggerfallTerrainTables.Ztop - z);
        var column = (x >> 8) & 0xFF;
        var row = (fromTop >> 8) & 0xFF;
        var fx = x & 0xFF;
        var fz = fromTop & 0xFF;
        var y0 = Y(maps, row, column);
        long x1, y1, z1, x2, y2, z2;
        if (fz - fx > 0)
        {
            (x1, y1, z1) = (0, Y(maps, row + 1, column), Corner);
            (x2, y2, z2) = (Corner, Y(maps, row + 1, column + 1), Corner);
        }
        else
        {
            (x1, y1, z1) = (Corner, Y(maps, row + 1, column + 1), Corner);
            (x2, y2, z2) = (Corner, Y(maps, row, column + 1), 0);
        }

        return -((Plane(y0, x1, y1, z1, x2, y2, z2, fx << 8, fz << 8) + 0x80) >> 8);
    }

    /// <summary>The terrain's height at an engine position in world units, positive up: -<see cref="EngineY" />.</summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <returns>The height.</returns>
    public static int Height(DaggerfallTerrainMaps maps, int x, int z)
    {
        return -EngineY(maps, x, z);
    }

    /// <summary>sub_14C021's plane value at (px, pz) through v0 = (0, y0, 0), v1 and v2 (see the type remarks).</summary>
    private static int Plane(long y0, long x1, long y1, long z1, long x2, long y2, long z2, long px, long pz)
    {
        var d1x = x1;
        var d1y = y1 - y0;
        var d1z = z1;
        var d2x = x2 - x1;
        var d2y = y2 - y1;
        var d2z = z2 - z1;
        var denominator = Negate(Low32(d1z * d2x - d1x * d2z));
        if (denominator == 0)
        {
            return 0;
        }

        var a = Negate(Low32(d1z * px - d1x * pz));
        var b = Negate(Low32(pz * d2x - px * d2z));
        var numerator = (long)b * d1y + (long)a * d2y;
        return unchecked((int)(numerator / denominator + y0));
    }

    /// <summary>The low 32 bits of a 64-bit value shifted right by 8 (shrd eax, edx, 8), as a signed 32-bit value.</summary>
    private static int Low32(long value)
    {
        return unchecked((int)(value >> 8));
    }

    /// <summary>A 32-bit negation (neg).</summary>
    private static int Negate(int value)
    {
        return unchecked(-value);
    }

    /// <summary>y(r, c) = T[H[(r &amp; 0xFF) &lt;&lt; 8 | (c &amp; 0xFF)] &amp; 0x7F] &lt;&lt; 8.</summary>
    private static long Y(DaggerfallTerrainMaps maps, int row, int column)
    {
        var raw = maps.Memory[DaggerfallTerrainMaps.Heights + (((row & 0xFF) << 8) | (column & 0xFF))];
        return (long)DaggerfallTerrainTables.HeightUnits[raw & 0x7F] << 8;
    }
}
