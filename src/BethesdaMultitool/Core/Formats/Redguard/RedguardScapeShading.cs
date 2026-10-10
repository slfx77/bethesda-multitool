namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     RG.EXE's scape (WLD terrain) shading, read from the code, emulated and independently verified (B6, 2026-10-10,
///     docs/formats/redguard-rg-exe-scape-shading-20261010.md): one light row per polygon from the WORLD.INI world's
///     ambient and sun (<see cref="RedguardScapeLight" />), each texel drawn through that row of the world's SHADE table
///     (<see cref="RedguardShadeTable" />), or raw at row 63 and beyond.
/// </summary>
/// <remarks>
///     <para>
///         <b>Polygons.</b> RG.EXE draws a flagged quad as the triangles (a, d, c) and (a, c, b) on its (cx, cz)-(cx+1, cz+1)
///         diagonal and an unflagged quad as one planar polygon (a, d, c, b) (RG-F2; the flag is the stored bit ORed with
///         the loader's nonplanar rule, <see cref="IsSplit" />), with a = (cx, cz), b = (cx+1, cz), c = (cx+1, cz+1) and
///         d = (cx, cz+1). A planar quad's two triangles have the same normal, so shading BMT's two triangles per cell one by
///         one gives every drawn pixel its polygon's row; <see cref="RedguardScapeShadeCensus" /> counts polygons RG.EXE's
///         way.
///     </para>
///     <para>
///         <b>Normal.</b> n = (P1 - P0) x (P2 - P1) of the polygon's first three corners (0x35FC2F..0x35FCDF and
///         0x35FD30..0x35FDE0 keep the high dword of edge products, the world-unit cross product / 256 in view space), in
///         world units with Y down and 256 units per cell (<see cref="Corner" />), unnormalized: n.y is -65,536 for every
///         cell and a steeper cell has a longer normal. One averaged normal per split quad is a near miss: the verifier
///         scored it on 6,969 of 14,144 split polygons against the rule's 13,724.
///     </para>
///     <para>
///         <b>Row.</b> The handler 0x364EC6 adds <c>((dot x -b) &gt;&gt; 15) &amp; ~0xFF</c> to the row pointer
///         (<c>world_ambient &lt;&lt; 8</c>) when dot = L.n is negative, L the sun and b its brightness, so in world units
///         the row is <c>ambient + floor(-(sun . n) b / 2^31)</c> when sun . n &lt; 0, else <c>ambient</c>; a row at or past
///         63 draws the raw texel (0x36C060). Verified on 29,058 emulated polygons in six configurations: 27,778 exact and
///         28,926 within one row, because the engine's view-space fixed point moves a sloped polygon by one row with the
///         camera; flat ground lands exactly on the closed form in every world (ISLAND world 1: 36 + 25 = 61, world 28:
///         22 + 4 = 26). Rounding instead of the floor scores 11,964 and a normalized-Lambert reading 23,491.
///     </para>
///     <para>
///         <b>Wrap.</b> The product <c>imul eax,[esi+0x10]</c> at 0x364EE1 is 32-bit: when -(sun . n) b reaches 2^39 in
///         world units it wraps, the engine picks a negative row and reads memory below the SHADE table (131 sampled
///         HIDEOUT world 17 polygons got rows -116 to -200). Over every cell, 107 polygons wrap on ISLAND world 1 and 107
///         on HIDEOUT world 17 and none anywhere else, all on the cx = 0 border wall but one at (4, 0). BMT cannot
///         reproduce that memory, so it evaluates the product without the wrap (Int128), which puts every wrapped polygon
///         at row 256 or more: they draw unshaded, and <see cref="RedguardScapeShade.Wrapped" /> reports them (a stated
///         choice).
///     </para>
///     <para>
///         <b>Not modeled.</b> Haze: RG.EXE remaps every span afterwards through the world's HAZE.nnn by view-space depth,
///         linear within the span, from 3,032 to 3,800 world units (0x35A13C, 0x35CF40, 0x353F94), a view-dependent pass
///         a static document cannot carry. No point light reaches the terrain, so there is nothing else to model.
///     </para>
/// </remarks>
internal static class RedguardScapeShading
{
    /// <summary>The first row RG.EXE draws with the raw texel (0x36C060) instead of a SHADE table row.</summary>
    public const int UnshadedRow = 63;

    /// <summary>The closed form's shift: rows = floor(-(sun . n) brightness / 2^31), n in world units.</summary>
    public const int RowShift = 31;

    /// <summary>-(sun . n) brightness at or past 2^39 (world units) wraps RG.EXE's 32-bit product (0x364EE1).</summary>
    public const int WrapShift = 39;

    /// <summary>The rule identity the scene documents and notes name.</summary>
    public const string RuleId = "bmt.redguard.scape-shade/1";

    /// <summary>The rule, in one sentence, for scene notes.</summary>
    public const string RuleText =
        "one row per polygon, ambient + floor(-(sun . n) x brightness / 2^31) when sun . n < 0 and ambient otherwise, n " +
        "the polygon's unnormalized right-hand normal (P1 - P0) x (P2 - P1) in world units (Y down, 256 per cell), each " +
        "texel drawn through that row of the world's SHADE.nnn and raw at row 63 or more (RG.EXE 0x364EC6, 0x36C440, " +
        "0x36C060; verified 27,778 of 29,058 emulated polygons exact, 28,926 within one row)";

    /// <summary>The right-hand normal (P1 - P0) x (P2 - P1) of three corners, exactly.</summary>
    /// <param name="p0">The first corner.</param>
    /// <param name="p1">The second corner.</param>
    /// <param name="p2">The third corner.</param>
    /// <returns>The unnormalized normal.</returns>
    public static (long X, long Y, long Z) Normal((long X, long Y, long Z) p0, (long X, long Y, long Z) p1,
        (long X, long Y, long Z) p2)
    {
        var (ax, ay, az) = (p1.X - p0.X, p1.Y - p0.Y, p1.Z - p0.Z);
        var (bx, by, bz) = (p2.X - p1.X, p2.Y - p1.Y, p2.Z - p1.Z);
        return (ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx);
    }

    /// <summary>A polygon's shade under a light (see the type remarks).</summary>
    /// <param name="light">The world's light.</param>
    /// <param name="normal">The polygon's unnormalized normal in world units (<see cref="Normal" />).</param>
    /// <returns>The shade.</returns>
    public static RedguardScapeShade Shade(RedguardScapeLight light, (long X, long Y, long Z) normal)
    {
        ArgumentNullException.ThrowIfNull(light);
        var dot = (Int128)light.SunX * normal.X + (Int128)light.SunY * normal.Y + (Int128)light.SunZ * normal.Z;
        if (dot >= 0 || light.Brightness <= 0)
        {
            return new RedguardScapeShade(light.Ambient, false, false);
        }

        var product = -dot * light.Brightness;
        var row = light.Ambient + (product >> RowShift);
        return new RedguardScapeShade(row > int.MaxValue ? int.MaxValue : (int)row, true,
            product >= Int128.One << WrapShift);
    }

    /// <summary>A cell corner in world units, Y down, as RG.EXE's scape window places it (FUN_0035F9D6).</summary>
    /// <param name="world">The terrain.</param>
    /// <param name="cellX">The corner's column, 0 to 255.</param>
    /// <param name="cellZ">The corner's row, 0 to 255.</param>
    /// <returns>(256 cx, minus the height, 65,536 - 256 cz).</returns>
    public static (long X, long Y, long Z) Corner(RedguardWldFile world, int cellX, int cellZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        return ((long)RedguardWldFile.WorldUnitsPerCell * cellX, world.WorldHeightAt(cellX, cellZ),
            RedguardWldFile.WorldExtent - (long)RedguardWldFile.WorldUnitsPerCell * cellZ);
    }

    /// <summary>The normal of cell (cx, cz)'s triangle (a, d, c), which is also its planar polygon's normal.</summary>
    /// <param name="world">The terrain.</param>
    /// <param name="cellX">The cell's column, 0 to 254.</param>
    /// <param name="cellZ">The cell's row, 0 to 254.</param>
    /// <returns>The normal.</returns>
    public static (long X, long Y, long Z) NormalAdc(RedguardWldFile world, int cellX, int cellZ)
    {
        return Normal(Corner(world, cellX, cellZ), Corner(world, cellX, cellZ + 1), Corner(world, cellX + 1, cellZ + 1));
    }

    /// <summary>The normal of cell (cx, cz)'s triangle (a, c, b).</summary>
    /// <param name="world">The terrain.</param>
    /// <param name="cellX">The cell's column, 0 to 254.</param>
    /// <param name="cellZ">The cell's row, 0 to 254.</param>
    /// <returns>The normal.</returns>
    public static (long X, long Y, long Z) NormalAcb(RedguardWldFile world, int cellX, int cellZ)
    {
        return Normal(Corner(world, cellX, cellZ), Corner(world, cellX + 1, cellZ + 1), Corner(world, cellX + 1, cellZ));
    }

    /// <summary>
    ///     Whether RG.EXE draws cell (cx, cz) as two triangles: its stored flag (WLD layer 0 bit 7) or the loader's
    ///     nonplanar rule, which the loader ORs into it and never clears (0x34FD63); otherwise one planar polygon.
    /// </summary>
    /// <param name="world">The terrain.</param>
    /// <param name="cellX">The cell's column, 0 to 254.</param>
    /// <param name="cellZ">The cell's row, 0 to 254.</param>
    /// <returns>True for two triangles.</returns>
    public static bool IsSplit(RedguardWldFile world, int cellX, int cellZ)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.StoredQuadSplitAt(cellX, cellZ) || world.ComputedQuadSplitAt(cellX, cellZ);
    }
}
