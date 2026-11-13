namespace BethesdaMultitool.Core.Formats.Esm.Models.World;

/// <summary>
///     VHGT heightmap data from a LAND record.
///     Contains 33×33 = 1089 height values.
/// </summary>
public record LandHeightmap : IReflectedEsmModel
{
    private readonly float[,]? _exactHeights;

    /// <summary>Base height offset for the cell.</summary>
    public float HeightOffset { get; init; }

    /// <summary>33×33 grid of height deltas (sbyte values).</summary>
    public required sbyte[] HeightDeltas { get; init; }

    /// <summary>
    ///     What these heights are: a record's (<see cref="LandHeightmapOrigin.Record" />, the default) or
    ///     TESObjectLAND::CreateLandscape's flat grid, which the engine builds where it reads no LAND heights
    ///     (<c>CellLinkageHandler.InheritTerrainFromParentWorldspaces</c>). No record stores an engine default: the
    ///     dmp-to-esm planner never emits one, and record reports and exports leave it out.
    /// </summary>
    public LandHeightmapOrigin Origin { get; init; }

    /// <summary>True when these heights are CreateLandscape's flat grid rather than a record's (<see cref="Origin" />).</summary>
    public bool IsEngineDefault => Origin != LandHeightmapOrigin.Record;

    /// <summary>Offset in the dump where VHGT was found.</summary>
    public long Offset { get; init; }

    /// <summary>
    ///     Parent CELL FormID from the recovered LAND hierarchy. Conversion planning uses this
    ///     provenance to avoid copying grid-matched terrain onto a different CELL at the same coordinates.
    /// </summary>
    internal uint? SourceParentCellFormId { get; set; }

    /// <summary>
    ///     Optional exact height grid (from runtime mesh data, or decoded on demand from an external
    ///     BTD via <see cref="ExactHeightsProvider" />). When present, CalculateHeights() returns this
    ///     directly, bypassing lossy delta decoding.
    /// </summary>
    public float[,]? ExactHeights
    {
        get => _exactHeights ?? ExactHeightsProvider?.Invoke();
        init => _exactHeights = value;
    }

    /// <summary>
    ///     Lazy source for <see cref="ExactHeights" /> — FO76/Starfield BTD terrain attaches a
    ///     per-cell decoder here instead of materializing every cell's grid at load (Appalachia's
    ///     ~40k cells ≈ 2.7 GB eager). The provider is expected to cache: repeated gets are cheap,
    ///     and callers may not hold the returned array across frames. Ignored when
    ///     <see cref="ExactHeights" /> was set directly.
    /// </summary>
    internal Func<float[,]>? ExactHeightsProvider { get; init; }

    /// <summary>
    ///     Strict companion for a lazy source whose ordinary provider can return a display fallback.
    ///     Shares its source lifetime and cache; failures must propagate instead of supplying substitute heights.
    /// </summary>
    internal Func<float[,]>? RequiredExactHeightsProvider { get; init; }

    /// <summary>Reads exact source heights for capture, preserving direct grids and refusing known lazy fallbacks.</summary>
    /// <returns>The exact grid, or null when no exact source was attached.</returns>
    /// <exception cref="InvalidDataException">An attached strict source cannot supply its decoded terrain.</exception>
    internal float[,]? GetRequiredExactHeights() =>
        _exactHeights ?? (RequiredExactHeightsProvider ?? ExactHeightsProvider)?.Invoke();

    /// <summary>Maximum absolute height error after encoding this heightmap to VHGT deltas and decoding it back.</summary>
    public float EncodedRoundTripMaxError { get; init; }

    /// <summary>
    ///     Calculate actual heights for visualization.
    ///     Heights are cumulative: each row starts from the previous row's end value.
    /// </summary>
    public float[,] CalculateHeights()
    {
        if (ExactHeights is { } exact)
        {
            return exact;
        }

        var heights = new float[33, 33];
        var rowStart = HeightOffset * 8;

        for (var y = 0; y < 33; y++)
        {
            var height = rowStart;
            for (var x = 0; x < 33; x++)
            {
                height += HeightDeltas[y * 33 + x] * 8; // Height scale factor
                heights[y, x] = height;
            }

            // Next row starts from the first column of current row
            rowStart = heights[y, 0];
        }

        return heights;
    }

    /// <summary>
    ///     The lowest of the heights <see cref="CalculateHeights" /> returns, with the same float accumulation and no
    ///     grid allocated: the minimum GetMinMaxLandHeight takes over a LAND's 33 x 33 vertices (the exterior water
    ///     rule, <c>EngineCellWater</c>). NegativeInfinity as soon as a height is not finite, or when the deltas do not
    ///     hold a whole grid: unknown, which keeps the water.
    /// </summary>
    internal float CalculateMinimumHeight()
    {
        if (ExactHeights is { } exact)
        {
            var lowestExact = float.PositiveInfinity;
            foreach (var value in exact)
            {
                if (!float.IsFinite(value))
                {
                    return float.NegativeInfinity;
                }

                if (value < lowestExact)
                {
                    lowestExact = value;
                }
            }

            return exact.Length == 0 ? float.NegativeInfinity : lowestExact;
        }

        if (HeightDeltas.Length < 33 * 33)
        {
            return float.NegativeInfinity;
        }

        var lowest = float.PositiveInfinity;
        var rowStart = HeightOffset * 8;
        for (var y = 0; y < 33; y++)
        {
            var height = rowStart;
            for (var x = 0; x < 33; x++)
            {
                height += HeightDeltas[y * 33 + x] * 8;
                if (!float.IsFinite(height))
                {
                    return float.NegativeInfinity;
                }

                if (height < lowest)
                {
                    lowest = height;
                }

                if (x == 0)
                {
                    // The next row starts from this row's first height, as in CalculateHeights.
                    rowStart = height;
                }
            }
        }

        return lowest;
    }
}
