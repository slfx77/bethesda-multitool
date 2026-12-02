using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     The water over one output pixel of a cell tile: the mean of the pixel's k x k samples, each shaded by the
///     game's own formula at its own depth (anti-aliasing; a sample without water lets everything through).
/// </summary>
/// <param name="Coverage">The fraction of the pixel's samples where the water is drawn (0 to 1).</param>
/// <param name="Water">
///     The samples' mean <see cref="ZenithWaterPixel" />, a dry sample counting as no colour at transmission 1:
///     <c>Water.Over(under)</c> is the pixel with what the map draws under the water layer showing through.
/// </param>
internal readonly record struct TopDownWaterPixel(float Coverage, ZenithWaterPixel Water)
{
    /// <summary>No water anywhere in the pixel.</summary>
    internal static TopDownWaterPixel Dry => new(0f, new ZenithWaterPixel(Vector3.Zero, Vector3.One));
}

/// <summary>The drawn ground's height at a cell-local point (world units from the south-west corner); false: none.</summary>
internal delegate bool DrawnGroundHeight(float localX, float localY, out float z);

/// <summary>
///     The water at one sample (cell-local world units from the south-west corner): the game's
///     <see cref="ZenithWater" /> call at <paramref name="depth" />, which is <see cref="float.PositiveInfinity" />
///     where no ground is drawn under the water (the far plane, on which every depth lane saturates).
/// </summary>
internal delegate ZenithWaterPixel ZenithWaterAtSample(float localX, float localY, float depth);

/// <summary>
///     What <see cref="TopDownWaterField.Fill" /> needs of one cell.
/// </summary>
/// <param name="WaterHeight">The cell's water height (the caller has already decided the cell has water).</param>
/// <param name="CellWorldSize">The cell's width in world units.</param>
/// <param name="PixelsPerCell">The tile's side in pixels; row 0 is the cell's north edge.</param>
/// <param name="SamplesPerSide">k: the pixel is sampled k x k times (anti-aliasing).</param>
/// <param name="HiddenQuadrants">The cell's hidden-quadrant mask (<see cref="LandQuadrants" />).</param>
/// <param name="LandMinimum">The lowest height of the cell's whole LAND, hidden quadrants included.</param>
/// <param name="TieIsWater">Whether ground exactly at the water height is under water (Morrowind's LESSEQUAL sea).</param>
internal readonly record struct TopDownWaterCellInput(
    float WaterHeight,
    float CellWorldSize,
    int PixelsPerCell,
    int SamplesPerSide,
    byte HiddenQuadrants,
    float LandMinimum,
    bool TieIsWater);

/// <summary>
///     Per output pixel of a cell tile, the water the game draws over it seen straight down. Water shows wherever the
///     drawn ground is below its plane, with a hard per-sample depth edge and no shore band (Morrowind: the sea is a
///     plane drawn LESSEQUAL after the land, water/NOTES.md sections 2.1-2.4; the other games' depth feathers are in
///     their own formulas). Each pixel is sampled k x k times on a regular grid, k chosen so a sample falls at least
///     every native vertex spacing; each sample is shaded at its own depth and the shaded samples are averaged, which
///     is anti-aliasing, not a look of its own (a mean depth is never shaded). Sample positions are the pixel's own
///     area, <c>(px + (s + 0.5) / k) * cell / ppc</c>, so a tile drawn over the whole cell registers with it (the old
///     masks sampled <c>px * cell / (ppc - 1)</c>, map-2.md section 6). No band, no blur, no fixed coverage.
///     <para>
///         Hidden quadrants follow <see cref="LandQuadrants" />: the engine keeps one water surface a cell, decided over
///         the whole LAND, so a hidden quadrant is open water when the cell's lowest vertex lies under the water and
///         dry otherwise (the old masks' rule, map-2.md section 1); a point on a middle line is drawn while either
///         quadrant holding it is. A cell with no land drawn at all is open water over the whole tile
///         (<see cref="BuildWithoutLand" />): Morrowind's sea continues past the last cells. Which cells have water at
///         all is the caller's decision (WorldWaterCatalog).
///     </para>
/// </summary>
internal static class TopDownWaterField
{
    /// <summary>
    ///     k, the samples along each side of a pixel: the smallest that puts a sample at least every native vertex
    ///     spacing, <c>ceil((edge - 1) / pixelsPerCell)</c>, and at least 1.
    /// </summary>
    internal static int SamplesPerPixelSide(int nativeEdge, int pixelsPerCell)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerCell);
        return Math.Max(1, (nativeEdge - 1 + pixelsPerCell - 1) / pixelsPerCell);
    }

    /// <summary>
    ///     Whether ground exactly at the water height is under water: Morrowind draws its sea after the land with
    ///     depth test LESSEQUAL (0x51d790, 0x6b7d70; water/NOTES.md 2.1-2.2), so a tie goes to the sea. For the other
    ///     games the water's depth test is not read here; a tie stays dry, as the old masks had it.
    /// </summary>
    internal static bool TieIsWater(BethesdaGame game)
    {
        return game == BethesdaGame.Morrowind;
    }

    /// <summary>
    ///     The water field of a cell whose drawn ground is <paramref name="surface" />, its pixels row-major with row 0
    ///     at the north edge, each sample shaded by <paramref name="water" />. <paramref name="landMinimum" /> is the
    ///     lowest height of the cell's LAND (the analysis grid's <c>MinHeight</c>), which decides its hidden quadrants.
    /// </summary>
    internal static TopDownWaterPixel[] Build(DrawnTerrainSurface surface, float waterHeight, float landMinimum,
        int pixelsPerCell, BethesdaGame game, ZenithWaterAtSample water)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerCell);
        var input = new TopDownWaterCellInput(waterHeight, surface.CellWorldSize, pixelsPerCell,
            SamplesPerPixelSide(surface.Edge, pixelsPerCell), surface.HiddenQuadrants, landMinimum, TieIsWater(game));
        var pixels = new TopDownWaterPixel[pixelsPerCell * pixelsPerCell];
        Fill(pixels, input, surface.TryHeightAt, water);
        return pixels;
    }

    /// <summary>
    ///     The water field of a cell that draws no land: open water over every sample, shaded at infinite depth by
    ///     <paramref name="water" />, k x k a pixel.
    /// </summary>
    internal static TopDownWaterPixel[] BuildWithoutLand(float cellWorldSize, int pixelsPerCell, int samplesPerSide,
        ZenithWaterAtSample water)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelsPerCell);
        var input = new TopDownWaterCellInput(0f, cellWorldSize, pixelsPerCell, samplesPerSide, 0,
            float.NegativeInfinity, false);
        var pixels = new TopDownWaterPixel[pixelsPerCell * pixelsPerCell];
        Fill(pixels, input, null, water);
        return pixels;
    }

    /// <summary>
    ///     Fills <paramref name="output" /> (<c>PixelsPerCell</c> squared, row 0 north) for one cell.
    ///     <paramref name="ground" /> gives the drawn ground at a local point; null, or false at a point, means no
    ///     ground is drawn there, so the water there is open. <paramref name="water" /> shades each wet sample.
    /// </summary>
    internal static void Fill(Span<TopDownWaterPixel> output, in TopDownWaterCellInput cell, DrawnGroundHeight? ground,
        ZenithWaterAtSample water)
    {
        var ppc = cell.PixelsPerCell;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ppc);
        if (output.Length < ppc * ppc)
        {
            throw new ArgumentException($"The output holds {output.Length} pixels, not {ppc * ppc}.", nameof(output));
        }

        FillRows(output, cell, 0, ppc, ground, water);
    }

    /// <summary>
    ///     <see cref="Fill" /> for the pixel rows <paramref name="firstRow" /> to <paramref name="firstRow" /> +
    ///     <paramref name="rowCount" /> - 1 alone (row 0 north), written to <paramref name="output" /> from its start:
    ///     each pixel is the one Fill writes, so a large tile can be built a band of rows at a time.
    /// </summary>
    internal static void FillRows(Span<TopDownWaterPixel> output, in TopDownWaterCellInput cell, int firstRow,
        int rowCount, DrawnGroundHeight? ground, ZenithWaterAtSample water)
    {
        ArgumentNullException.ThrowIfNull(water);
        var ppc = cell.PixelsPerCell;
        var k = cell.SamplesPerSide;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ppc);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        ArgumentOutOfRangeException.ThrowIfNegative(firstRow);
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(firstRow + rowCount, ppc, nameof(rowCount));
        if (output.Length < rowCount * ppc)
        {
            throw new ArgumentException($"The output holds {output.Length} pixels, not {rowCount * ppc}.",
                nameof(output));
        }

        var size = cell.CellWorldSize;
        var half = size * 0.5f;
        var hiddenAreWater = UnderWater(cell.LandMinimum, cell.WaterHeight, cell.TieIsWater);
        var samplesAcross = (float)k * ppc;
        var sampleCount = k * k;
        for (var py = firstRow; py < firstRow + rowCount; py++)
        {
            for (var px = 0; px < ppc; px++)
            {
                var wet = 0;
                var premultiplied = Vector3.Zero;
                var transmission = Vector3.Zero;
                for (var sy = 0; sy < k; sy++)
                {
                    // Sample rows count from the north edge; local Y counts from the south edge.
                    var localY = size - (py * k + sy + 0.5f) / samplesAcross * size;
                    for (var sx = 0; sx < k; sx++)
                    {
                        var localX = (px * k + sx + 0.5f) / samplesAcross * size;
                        if (!TryWaterDepth(cell, ground, hiddenAreWater, localX, localY, half, out var depth))
                        {
                            continue;
                        }

                        var sample = water(localX, localY, depth);
                        premultiplied += sample.Premultiplied;
                        transmission += sample.GroundTransmission;
                        wet++;
                    }
                }

                // A dry sample adds no colour and transmits the whole of what lies under the water layer.
                var count = (float)sampleCount;
                output[(py - firstRow) * ppc + px] = new TopDownWaterPixel(wet / count,
                    new ZenithWaterPixel(premultiplied / count,
                        (transmission + new Vector3(sampleCount - wet)) / count));
            }
        }
    }

    // The water's depth at a sample: infinite where no ground is drawn under it; false where the sample is dry.
    private static bool TryWaterDepth(in TopDownWaterCellInput cell, DrawnGroundHeight? ground, bool hiddenAreWater,
        float localX, float localY, float half, out float depth)
    {
        depth = float.PositiveInfinity;
        if (IsHidden(cell.HiddenQuadrants, localX, localY, half))
        {
            return hiddenAreWater;
        }

        if (ground is null || !ground(localX, localY, out var z) || !float.IsFinite(z))
        {
            return true;
        }

        if (!UnderWater(z, cell.WaterHeight, cell.TieIsWater))
        {
            return false;
        }

        depth = cell.WaterHeight - z;
        return true;
    }

    private static bool UnderWater(float ground, float waterHeight, bool tieIsWater)
    {
        return tieIsWater ? ground <= waterHeight : ground < waterHeight;
    }

    // LandQuadrants.IsVertexHidden's rule at a continuous point (as DrawnTerrainSurface.IsHidden applies it): bit q
    // hides quadrant q (0 SW, 1 SE, 2 NW, 3 NE), and a point on a middle line is drawn while either side is.
    private static bool IsHidden(byte hiddenQuadrants, float localX, float localY, float half)
    {
        if ((hiddenQuadrants & LandQuadrants.All) == 0)
        {
            return false;
        }

        var west = localX <= half;
        var east = localX >= half;
        var south = localY <= half;
        var north = localY >= half;
        var drawn = (south && west && !LandQuadrants.IsHidden(hiddenQuadrants, 0)) ||
                    (south && east && !LandQuadrants.IsHidden(hiddenQuadrants, 1)) ||
                    (north && west && !LandQuadrants.IsHidden(hiddenQuadrants, 2)) ||
                    (north && east && !LandQuadrants.IsHidden(hiddenQuadrants, 3));
        return !drawn;
    }
}
