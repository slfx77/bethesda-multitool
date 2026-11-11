namespace BethesdaMultitool.Core.Formats.Esm.Terrain;

/// <summary>
///     The four quadrants of a LAND cell and the 4-bit mask of the ones the engine does not draw
///     (<c>CellRecord.HiddenLandQuadrants</c>, set by <c>CellLinkageHandler.InheritTerrainFromParentWorldspaces</c>).
///     <para>
///         Bit 0 of a quadrant number picks the cell's east half and bit 1 its north half, so 0 is south-west, 1
///         south-east, 2 north-west and 3 north-east, and bit q of the mask hides quadrant q. TESObjectLAND::Attach3D
///         places quad q at x + (q &amp; 1) * 2048, y + (q &gt;&gt; 1) * 2048 (New Vegas 0x82377E1C, Fallout 3
///         0x0071EB99..0x0071EC34, Skyrim 0x005091B5..0x005091F8; read in all three) and culls it by that bit. The
///         LAND BTXT/ATXT quadrant byte and TerrainMeshBuilder's index ranges count the quadrants the same way.
///         Oblivion's Attach3D culls the four together (0x004C58B0..0x004C58C3), so an Oblivion mask is 0 or
///         <see cref="All" />.
///     </para>
///     On an n-vertex grid the middle row and column belong to both halves: a vertex there is drawn while any
///     quadrant that holds it is.
/// </summary>
internal static class LandQuadrants
{
    /// <summary>Quadrants per LAND cell.</summary>
    internal const int Count = 4;

    /// <summary>Every quadrant hidden: none of the cell's terrain is drawn.</summary>
    internal const byte All = 0x0F;

    private static readonly string[] Names = ["SW", "SE", "NW", "NE"];

    /// <summary>Whether <paramref name="quadrant" /> (0 to 3) is hidden.</summary>
    internal static bool IsHidden(byte hiddenQuadrants, int quadrant)
    {
        return (hiddenQuadrants & (1 << quadrant)) != 0;
    }

    /// <summary>Whether every quadrant is hidden.</summary>
    internal static bool AllHidden(byte hiddenQuadrants)
    {
        return (hiddenQuadrants & All) == All;
    }

    /// <summary>
    ///     The quadrant holding grid square (<paramref name="x" />, <paramref name="y" />) of an
    ///     <paramref name="gridSize" />-vertex grid, x east and y north from the cell's south-west corner.
    /// </summary>
    internal static int OfSquare(int x, int y, int gridSize)
    {
        var half = (gridSize - 1) / 2;
        return (x >= half ? 1 : 0) | (y >= half ? 2 : 0);
    }

    /// <summary>
    ///     Whether vertex (<paramref name="x" />, <paramref name="y" />) of an <paramref name="gridSize" />-vertex grid
    ///     (x east, y north, 0 at the south-west corner) lies in no visible quadrant.
    /// </summary>
    internal static bool IsVertexHidden(byte hiddenQuadrants, int x, int y, int gridSize)
    {
        if ((hiddenQuadrants & All) == 0)
        {
            return false;
        }

        var half = (gridSize - 1) / 2;
        var west = x <= half;
        var east = x >= half;
        var south = y <= half;
        var north = y >= half;
        var drawn = (south && west && !IsHidden(hiddenQuadrants, 0)) ||
                    (south && east && !IsHidden(hiddenQuadrants, 1)) ||
                    (north && west && !IsHidden(hiddenQuadrants, 2)) ||
                    (north && east && !IsHidden(hiddenQuadrants, 3));
        return !drawn;
    }

    /// <summary>
    ///     Whether pixel (<paramref name="px" />, <paramref name="py" />) of a cell's square tile, row 0 at the cell's
    ///     north edge, lies in no visible quadrant. A tile of an odd size (33 pixels: one per LAND vertex) shares its
    ///     middle row and column as the vertices do; an even one splits at its half.
    /// </summary>
    internal static bool IsPixelHidden(byte hiddenQuadrants, int px, int py, int pixelsPerCell)
    {
        if ((hiddenQuadrants & All) == 0)
        {
            return false;
        }

        var fromSouth = pixelsPerCell - 1 - py;
        if (pixelsPerCell % 2 == 1)
        {
            return IsVertexHidden(hiddenQuadrants, px, fromSouth, pixelsPerCell);
        }

        var east = px * 2 >= pixelsPerCell;
        var north = fromSouth * 2 >= pixelsPerCell;
        return IsHidden(hiddenQuadrants, (east ? 1 : 0) | (north ? 2 : 0));
    }

    /// <summary>
    ///     Overwrites the hidden quadrants' pixels of one cell's tile inside an RGBA buffer
    ///     <paramref name="stridePixels" /> wide, the tile's top-left pixel at (<paramref name="originX" />,
    ///     <paramref name="originY" />) and its row 0 at the cell's north edge, with the four bytes of
    ///     <paramref name="fill" />.
    /// </summary>
    internal static void FillHiddenPixels(Span<byte> rgba, int stridePixels, int originX, int originY,
        int pixelsPerCell, byte hiddenQuadrants, ReadOnlySpan<byte> fill)
    {
        if ((hiddenQuadrants & All) == 0)
        {
            return;
        }

        for (var py = 0; py < pixelsPerCell; py++)
        {
            for (var px = 0; px < pixelsPerCell; px++)
            {
                if (IsPixelHidden(hiddenQuadrants, px, py, pixelsPerCell))
                {
                    fill[..4].CopyTo(rgba[(((originY + py) * stridePixels + originX + px) * 4)..]);
                }
            }
        }
    }

    /// <summary>
    ///     Zeroes the hidden quadrants' entries of a one-byte-per-pixel cell tile (a water coverage mask),
    ///     <paramref name="pixelsPerCell" /> square with row 0 at the cell's north edge.
    /// </summary>
    internal static void ClearHiddenPixels(Span<byte> mask, int pixelsPerCell, byte hiddenQuadrants)
    {
        SetHiddenPixels(mask, pixelsPerCell, hiddenQuadrants, 0);
    }

    /// <summary>
    ///     Writes <paramref name="value" /> into the hidden quadrants' entries of a one-byte-per-pixel cell tile laid
    ///     out as for <see cref="ClearHiddenPixels" />: a water coverage mask whose cell keeps its water covers its
    ///     hidden quadrants (the engine keeps one water surface a cell, decided over the whole LAND).
    /// </summary>
    internal static void SetHiddenPixels(Span<byte> mask, int pixelsPerCell, byte hiddenQuadrants, byte value)
    {
        if ((hiddenQuadrants & All) == 0)
        {
            return;
        }

        for (var py = 0; py < pixelsPerCell; py++)
        {
            for (var px = 0; px < pixelsPerCell; px++)
            {
                if (IsPixelHidden(hiddenQuadrants, px, py, pixelsPerCell))
                {
                    mask[py * pixelsPerCell + px] = value;
                }
            }
        }
    }

    /// <summary>
    ///     Copies the four bytes of each hidden pixel of one square RGBA cell tile,
    ///     <paramref name="pixelsPerCell" /> on a side with row 0 at the cell's north edge, from
    ///     <paramref name="sourceRgba" /> into
    ///     <paramref name="destinationRgba" />: a cell's water tile over its hidden quadrants.
    /// </summary>
    internal static void CopyHiddenPixels(ReadOnlySpan<byte> sourceRgba, Span<byte> destinationRgba, int pixelsPerCell,
        byte hiddenQuadrants)
    {
        if ((hiddenQuadrants & All) == 0)
        {
            return;
        }

        for (var py = 0; py < pixelsPerCell; py++)
        {
            for (var px = 0; px < pixelsPerCell; px++)
            {
                if (IsPixelHidden(hiddenQuadrants, px, py, pixelsPerCell))
                {
                    var offset = (py * pixelsPerCell + px) * 4;
                    sourceRgba.Slice(offset, 4).CopyTo(destinationRgba[offset..]);
                }
            }
        }
    }

    /// <summary>
    ///     The index ranges to draw of a cell mesh whose index buffer holds the four quadrants as equal contiguous
    ///     ranges in quadrant order (TerrainMeshBuilder's shared index buffer). The visible quadrants form at most two
    ///     runs; returns how many of <paramref name="first" /> and <paramref name="second" /> are set, 0 when every
    ///     quadrant is hidden and one range over the whole buffer when none is.
    /// </summary>
    internal static int VisibleIndexRanges(byte hiddenQuadrants, int indexCount, out (int Start, int Count) first,
        out (int Start, int Count) second)
    {
        first = default;
        second = default;
        var perQuadrant = indexCount / Count;
        var ranges = 0;
        var runStart = -1;
        for (var quadrant = 0; quadrant <= Count; quadrant++)
        {
            if (quadrant < Count && !IsHidden(hiddenQuadrants, quadrant))
            {
                if (runStart < 0)
                {
                    runStart = quadrant;
                }

                continue;
            }

            if (runStart < 0)
            {
                continue;
            }

            var range = (runStart * perQuadrant, (quadrant - runStart) * perQuadrant);
            if (ranges == 0)
            {
                first = range;
            }
            else
            {
                second = range;
            }

            ranges++;
            runStart = -1;
        }

        return ranges;
    }

    /// <summary>The hidden quadrants by compass name, for example "SW, NE"; "none" or "all".</summary>
    internal static string Describe(byte hiddenQuadrants)
    {
        if ((hiddenQuadrants & All) == 0)
        {
            return "none";
        }

        if (AllHidden(hiddenQuadrants))
        {
            return "all";
        }

        var names = new List<string>(Count);
        for (var quadrant = 0; quadrant < Count; quadrant++)
        {
            if (IsHidden(hiddenQuadrants, quadrant))
            {
                names.Add(Names[quadrant]);
            }
        }

        return string.Join(", ", names);
    }

    /// <summary>The cell panel row for <c>CellRecord.LandShownAfterLoadingScreen</c>.</summary>
    internal const string ShownAfterLoadingScreenLabel = "Land After Loading Screen";

    /// <summary>The cell panel value when loading-screen terrain is shown.</summary>
    internal const string ShownAfterLoadingScreenValue = "Shown";
}
