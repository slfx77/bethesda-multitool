using System.Numerics;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The world light grid of Fallout: Brotherhood of Steel (slice S11, V-LIGHT 2026-10-12/13): 60 x 60 cells of 128 world
///     units from (-3840, -3840), each a list of the lights registered in it, and the query the light packet builder runs
///     per drawn element.
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Registration (SLUS_205.39 0x0016EFF8, read and emulated): a light lands in cell ((int)x + 0xF00) &gt;&gt; 7,
///         ((int)y + 0xF00) &gt;&gt; 7, the conversion truncating toward zero (cvt.w.s) and the shift arithmetic; outside 0..59
///         on either axis it goes to the overflow list 0x0020B128, which no query reads. A cell's list is head-inserted
///         (0x00170E80), so it lists its lights most recently registered first. Heads at 0x0036E3E0, a row y of 240 bytes.
///     </para>
///     <para>
///         ⚑ Query (0x0016E500; the verifier's mirror equals the shipped function on 83,769 of 83,769 elements, list order
///         included): rows from ((int)min.y + 0xDD4) &gt;&gt; 7 to ((int)max.y + 0x102C) &gt;&gt; 7 and columns likewise from x,
///         clamped to 0..59 (0x0016E554..0x0016E594): the element box padded by 300 units on every side; rows (y) outer,
///         columns (x) inner, each cell's list in order. A light is listed unless its radius is 0, its sphere misses the
///         UNPADDED box on an axis (p + r below min or max below p - r, float32, 0x0016E5F0..0x0016E6A0), 31 lights are
///         already listed (the builder's capacity 0x20, the test at 0x0016E6A4), or its group byte is not the level-load
///         global 0x0020A8B8, which is 0 on every level (0x0016E2E8). The Xbox's query 0x00073640 is the same.
///     </para>
/// </remarks>
internal sealed class BosWorldLightGrid
{
    /// <summary>Cells per axis.</summary>
    public const int Size = 60;

    /// <summary>World units per cell, as a shift.</summary>
    public const int CellShift = 7;

    /// <summary>The bias a registered position takes before the shift: 3840 units, the grid's origin.</summary>
    public const int RegisterBias = 0xF00;

    /// <summary>The bias of a box minimum in the query: the origin less 300 units of padding.</summary>
    public const int QueryLowBias = 0xDD4;

    /// <summary>The bias of a box maximum in the query: the origin plus 300 units of padding.</summary>
    public const int QueryHighBias = 0x102C;

    /// <summary>The builder's list capacity: the query lists fewer than <see cref="QueryCapacity" /> - 1 lights.</summary>
    public const int QueryCapacity = 0x20;

    private readonly List<int>[] _cells;
    private readonly IReadOnlyList<BosWorldLight> _lights;

    /// <summary>Registers <paramref name="lights" /> in their order, each at the head of its cell's list.</summary>
    /// <param name="lights">The registered lights, in construction order; a light outside the grid is skipped.</param>
    public BosWorldLightGrid(IReadOnlyList<BosWorldLight> lights)
    {
        ArgumentNullException.ThrowIfNull(lights);
        _lights = lights;
        _cells = new List<int>[Size * Size];
        for (var i = 0; i < lights.Count; i++)
        {
            if (lights[i].Cell is not { } cell)
            {
                continue;
            }

            var list = _cells[cell.Y * Size + cell.X] ??= [];
            list.Insert(0, i);
        }
    }

    /// <summary>The registered lights (the indices the lists and the query name).</summary>
    public IReadOnlyList<BosWorldLight> Lights => _lights;

    /// <summary>A position's cell, or null outside the grid (see the type remarks).</summary>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <returns>The cell.</returns>
    public static (int X, int Y)? CellOf(float x, float y)
    {
        var column = unchecked(Truncate(x) + RegisterBias) >> CellShift;
        var row = unchecked(Truncate(y) + RegisterBias) >> CellShift;
        return column is >= 0 and < Size && row is >= 0 and < Size ? (column, row) : null;
    }

    /// <summary>The lights of one cell, most recently registered first.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>Indices into <see cref="Lights" />.</returns>
    public IReadOnlyList<int> Cell(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Size);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Size);
        return _cells[y * Size + x] ?? (IReadOnlyList<int>)[];
    }

    /// <summary>The lights the query lists for an element box, in list order (see the type remarks).</summary>
    /// <param name="minimum">The element box's minimum (element <c>+0x10</c>).</param>
    /// <param name="maximum">The element box's maximum (element <c>+0x20</c>).</param>
    /// <param name="arithmetic">How the EE rounds p + r and p - r.</param>
    /// <returns>Indices into <see cref="Lights" />.</returns>
    public List<int> Query(Vector3 minimum, Vector3 maximum, BosGroundArithmetic arithmetic)
    {
        var found = new List<int>();
        var rowFirst = Math.Max(0, unchecked(Truncate(minimum.Y) + QueryLowBias) >> CellShift);
        var columnFirst = Math.Max(0, unchecked(Truncate(minimum.X) + QueryLowBias) >> CellShift);
        var rowLast = Math.Min(Size - 1, unchecked(Truncate(maximum.Y) + QueryHighBias) >> CellShift);
        var columnLast = Math.Min(Size - 1, unchecked(Truncate(maximum.X) + QueryHighBias) >> CellShift);
        for (var row = rowFirst; row <= rowLast; row++)
        {
            for (var column = columnFirst; column <= columnLast; column++)
            {
                if (_cells[row * Size + column] is not { } list)
                {
                    continue;
                }

                foreach (var index in list)
                {
                    if (Lists(_lights[index], minimum, maximum, arithmetic) && found.Count < QueryCapacity - 1)
                    {
                        found.Add(index);
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    ///     Whether the query lists one light of a visited cell, before the capacity test: radius not 0, the sphere overlaps
    ///     the unpadded box on every axis, group 0.
    /// </summary>
    private static bool Lists(BosWorldLight light, Vector3 minimum, Vector3 maximum, BosGroundArithmetic arithmetic)
    {
        var radius = light.Radius;
        if (radius.CompareTo(0f) == 0 || light.Group != 0)
        {
            return false;
        }

        return Overlaps(light.X, radius, minimum.X, maximum.X, arithmetic) &&
               Overlaps(light.Y, radius, minimum.Y, maximum.Y, arithmetic) &&
               Overlaps(light.Z, radius, minimum.Z, maximum.Z, arithmetic);
    }

    /// <summary>The per-axis test: not (p + r below min, or max below p - r).</summary>
    private static bool Overlaps(float position, float radius, float minimum, float maximum,
        BosGroundArithmetic arithmetic)
    {
        return !(BosFloat32.Add(position, radius, arithmetic) < minimum ||
                 maximum < BosFloat32.Subtract(position, radius, arithmetic));
    }

    /// <summary>
    ///     cvt.w.s: truncation toward zero, saturating at the int range (a NaN reads as the largest int; neither is
    ///     reached by a retail position or box).
    /// </summary>
    internal static int Truncate(float value)
    {
        if (float.IsNaN(value) || value >= 2147483648f)
        {
            return int.MaxValue;
        }

        return value <= -2147483648f ? int.MinValue : (int)value;
    }
}
