namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     A world element's rotation in the XY plane (docs/formats/bos-level-worlds.md sections 5.2 and 5.3):
///     x' = <see cref="M11" /> x + <see cref="M12" /> y and y' = <see cref="M21" /> x + <see cref="M22" /> y; z is never
///     rotated. Built as stored: the cosine/sine form is NOT normalized (BAR's element 22 on the PS2 stores (20298,
///     -28988), length 1.08, and the engine applies it as it is, spec 5.4).
/// </summary>
/// <param name="M11">Row 1, column 1.</param>
/// <param name="M12">Row 1, column 2.</param>
/// <param name="M21">Row 2, column 1.</param>
/// <param name="M22">Row 2, column 2.</param>
internal readonly record struct BosElementRotation(double M11, double M12, double M21, double M22)
{
    /// <summary>The divisor of the stored cosine and sine words.</summary>
    public const double TrigScale = 32767.0;

    /// <summary>The determinant: -1 for the mirroring codes 1, 2, 4 and 7 (spec 5.3).</summary>
    public double Determinant => M11 * M22 - M12 * M21;

    /// <summary>The length of the first column: 1 for every code, (cosine, sine) / 32767 for the stored form.</summary>
    public double Scale => Math.Sqrt(M11 * M11 + M21 * M21);

    /// <summary>Rotates (x, y).</summary>
    public (double X, double Y) Apply(double x, double y)
    {
        return (M11 * x + M12 * y, M21 * x + M22 * y);
    }

    /// <summary>
    ///     The element's rotation. Flag 0x0001 set: code r = bits 0..2 of <c>+0x3E</c>, s0 = -1 when bit 0 is set,
    ///     s1 = -1 when bit 1 is set; bit 2 clear maps (x, y) to (s0 x, s1 y), bit 2 set to (s1 y, s0 x) (spec 5.3).
    ///     Clear: c = s16(<c>+0x3E</c>) / 32767 and s = s16(<c>+0x40</c>) / 32767 give (c x - s y, s x + c y), or
    ///     (c x + s y, s x - c y) with flag 0x0040, the mirror variant no retail element sets (spec 5.2).
    /// </summary>
    public static BosElementRotation Of(BosWorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.IsAxisAligned)
        {
            var code = element.RotationCode;
            double s0 = (code & 1) != 0 ? -1 : 1;
            double s1 = (code & 2) != 0 ? -1 : 1;
            return (code & 4) == 0 ? new BosElementRotation(s0, 0, 0, s1) : new BosElementRotation(0, s1, s0, 0);
        }

        var c = element.Cosine / TrigScale;
        var s = element.Sine / TrigScale;
        return (element.Flags & BosElementPlacement.MirrorFlag) == 0
            ? new BosElementRotation(c, -s, s, c)
            : new BosElementRotation(c, s, s, -c);
    }
}

/// <summary>A point in world units (double precision, so the placement rule's results are not rounded twice).</summary>
/// <param name="X">World x.</param>
/// <param name="Y">World y.</param>
/// <param name="Z">World z (up, spec 16).</param>
internal readonly record struct BosWorldPoint(double X, double Y, double Z);

/// <summary>
///     Where a world element's vertices land (docs/formats/bos-level-worlds.md section 5.1, both consoles): with the
///     stored local value v and the element position p, both integers in quarter units, first q = v + p, then q is
///     rotated in the XY plane by the element's <see cref="BosElementRotation" />, then all three components are divided
///     by 4 (the view matrix is the object matrix with its 3x3 scaled by 4.0 and VU1 converts with ITOF4). On the PS2
///     the VIF performs the addition itself: a world packet read with <see cref="BosVifRow.FromElement" /> holds q.
///     <para>
///         ⚑ Measured on the PS2 disc (scripts/census_placement.py, 2026-10-11): every vertex of 80,212 of the 80,213
///         drawable elements lies within 1 unit of the element's own stored box (78,387 within 0.25; the largest miss
///         among them 0.926), the one exception being BAR's element 22, whose stored cosine and sine are not a unit
///         vector. ⛔ Rivals (scripts/census_placement_rivals.py): rotating before adding, (R v + p) / 4, fits none of
///         the 59,914 rotated elements where it moves a vertex by more than 2 units; dividing by 16 fits none of the
///         59,893 rotated elements whose box leaves the world origin out (a shrink toward an origin inside the box
///         cannot leave it, so those 113 cannot tell).
///     </para>
/// </summary>
internal static class BosElementPlacement
{
    /// <summary>Flag 0x0040: the mirror variant of the cosine/sine rotation (unused on both discs).</summary>
    public const ushort MirrorFlag = 0x0040;

    /// <summary>World units per stored quarter unit.</summary>
    public const double QuarterUnit = 0.25;

    /// <summary>The stored cosine word of the identity's cosine/sine form.</summary>
    private const ushort IdentityCosine = 32767;

    /// <summary>
    ///     True unless the element's rotation is the identity: code 0, or the cosine/sine form storing 32767 and 0 without
    ///     the mirror flag. Read from the stored words, so no floating-point comparison decides it.
    /// </summary>
    public static bool IsRotated(BosWorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.IsAxisAligned)
        {
            return element.RotationCode != 0;
        }

        return element.Word3E != IdentityCosine || element.Word40 != 0 || (element.Flags & MirrorFlag) != 0;
    }

    /// <summary>
    ///     The world position of a vertex whose VIF-written position is <paramref name="offsetPosition" /> = v + p
    ///     (a packet read with <see cref="BosVifRow.FromElement" />): R q / 4, z divided only.
    /// </summary>
    public static BosWorldPoint WorldPosition(BosWorldElement element, BosVifInt3 offsetPosition)
    {
        var (x, y) = BosElementRotation.Of(element).Apply(offsetPosition.X, offsetPosition.Y);
        return new BosWorldPoint(x * QuarterUnit, y * QuarterUnit, offsetPosition.Z * QuarterUnit);
    }

    /// <summary>
    ///     The world position of a stored local position <paramref name="stored" /> (a packet read with
    ///     <see cref="BosVifRow.Zero" />): the element position is added first, then as <see cref="WorldPosition" />.
    /// </summary>
    public static BosWorldPoint WorldPositionOfStored(BosWorldElement element, BosVifInt3 stored)
    {
        ArgumentNullException.ThrowIfNull(element);
        var q = new BosVifInt3(stored.X + element.PositionX, stored.Y + element.PositionY,
            stored.Z + element.PositionZ);
        return WorldPosition(element, q);
    }
}
