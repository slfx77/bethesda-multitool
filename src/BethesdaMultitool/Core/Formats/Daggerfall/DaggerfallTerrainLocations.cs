using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>A location's flattened rectangle in its slot (sub_88281), or why it was not flattened.</summary>
/// <param name="Slot">The slot, 0 to 3.</param>
/// <param name="Location">The location found in the region table.</param>
/// <param name="Variant">1 for a city (MAPTABLE byte 7 &amp; 0x3E is 0), else 2.</param>
/// <param name="Column">The rectangle's first column in the slot's quadrant.</param>
/// <param name="Row">The rectangle's first row in the slot's quadrant.</param>
/// <param name="Width">The rectangle's width in vertices after the clamp.</param>
/// <param name="Height">The rectangle's height in vertices after the clamp.</param>
/// <param name="Level">The height index written over the rectangle, or 0 when it was not flattened.</param>
/// <param name="RefusedReason">
///     Why the rectangle was not flattened (approximation A11: no positive side or a zero divisor; none on retail), or null.
/// </param>
internal sealed record DaggerfallTerrainPlateau(
    int Slot,
    DaggerfallLocation Location,
    int Variant,
    int Column,
    int Row,
    int Width,
    int Height,
    int Level,
    string? RefusedReason = null)
{
    /// <summary>Whether the rectangle was flattened.</summary>
    public bool IsFlattened => RefusedReason is null;

    /// <summary>The level in world units, T[level] (0 when not flattened).</summary>
    public int LevelUnits => IsFlattened ? DaggerfallTerrainTables.Units(Level) : 0;

    /// <summary>The rectangle's first map column (the slot's quadrant column added).</summary>
    public int MapColumn => Column + (Slot & 1) * DaggerfallTerrainMaps.QuadrantSide;

    /// <summary>The rectangle's first map row (the slot's quadrant row added).</summary>
    public int MapRow => Row + (Slot >> 1) * DaggerfallTerrainMaps.QuadrantSide;

    /// <summary>
    ///     Whether a map vertex's quad lies wholly on the plateau: its north-west vertex in columns <see cref="MapColumn" />
    ///     to <see cref="MapColumn" /> + width - 2 and rows <see cref="MapRow" /> to <see cref="MapRow" /> + height - 2, so all
    ///     four corners are plateau vertices and the height query returns -T[level] exactly anywhere in it (review WR-08).
    /// </summary>
    /// <param name="mapRow">The quad's north-west map row.</param>
    /// <param name="mapColumn">The quad's north-west map column.</param>
    /// <returns>True when the quad is flat at the level.</returns>
    public bool HoldsQuad(int mapRow, int mapColumn)
    {
        return IsFlattened && mapColumn >= MapColumn && mapColumn <= MapColumn + Width - 2 && mapRow >= MapRow &&
               mapRow <= MapRow + Height - 2;
    }
}

/// <summary>What the location pass did in one slot.</summary>
/// <param name="Slot">The slot, 0 to 3.</param>
/// <param name="Pixel">The slot's resident pixel index.</param>
/// <param name="Plateau">The flattened rectangle when the region table holds a location at the pixel, else null.</param>
/// <param name="Sprites">The vertices the slot's scenery pass gave a nature record.</param>
/// <param name="SearchReadPastEnd">
///     Whether sub_8649F's final compare read the entry one past the region table (lo reached the count), heap memory
///     BMT takes to hold no match (approximation A12; 148 block-mate searches on 71 retail arrivals, none of a location's
///     own pixel: measured by the design review, WR-02, not independently verified).
/// </param>
internal sealed record DaggerfallTerrainSlotPass(
    int Slot,
    int Pixel,
    DaggerfallTerrainPlateau? Plateau,
    int Sprites,
    bool SearchReadPastEnd);

/// <summary>What the city stamp sub_88551 wrote for one RMB block.</summary>
/// <param name="Slot">The slot holding the player's pixel, or -1 when none does (the stamp returns).</param>
/// <param name="Shifted">Whether (Z0 &amp; 0x7FFF) is 1, so 15 rows were written one row south.</param>
/// <param name="Tiles">The tile bytes written.</param>
/// <param name="Scenery">The scenery bytes written.</param>
/// <param name="Cleared">The scenery bytes ANDed with 3 (an RMB scenery byte of 0xFF).</param>
internal readonly record struct DaggerfallTerrainStampCount(int Slot, bool Shifted, int Tiles, int Scenery, int Cleared);

/// <summary>
///     FALL.EXE's location pass over the resident terrain (sub_88732, sub_8649F, sub_88281; claims heights-16, -17, -18,
///     surface-13, -14, -19, V-5, V-6, read and emulated, verified 2026-10-27) and the city stamp of a block's RMB ground
///     (sub_88551, RE-31; docs/formats/daggerfall-fall-exe-wilderness-20261027.md sections 6 and 8).
/// </summary>
internal static class DaggerfallTerrainLocations
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.terrain-locations/1";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read and emulated from FALL.EXE 1.07 (claims heights-16 to -18, surface-13, -14, -19, V-5, V-6, verified " +
        "2026-10-27): sub_88732 visits slots 0 to 3; a slot whose mark differs from its resident pixel is marked, looked up " +
        "by sub_8649F's binary search (key dword +0 & 0xFFFFF, lo = 0, hi = count, mid = (lo + hi) >> 1, equal found, " +
        "greater hi = mid - 1, else lo = mid + 1, then entry lo compared once more with no bound check), flattened by " +
        "sub_88281 and re-flagged by sub_C3FCB when found, then given its scenery pass; the flatten writes floor(border " +
        "mean) + 1 (unsigned division) over 16 (n - v) + 8 vertices a side, clamped to 0x80 - start - 4, from column " +
        "((X + 0x600) & 0x7FFF) >> 8 and row 128 - (((n_h << 12) + Z - 0x601) & 0x7FFF) >> 8 for a city (v = 1), " +
        "((X + 0xE00) & 0x7FFF) >> 8 and 128 - ((((n_h - 1) << 12) + Z + 0x1FF) & 0x7FFF) >> 8 otherwise (v = 2), and " +
        "zeroes the rectangle's scenery; near misses (cells of 16,384 equal over five locations): no + 1 6,000 to 15,808, " +
        "the footprint 7,625 to 15,257, symmetric margins 13,086 to 16,263";

    /// <summary>The evidence of the stamp (<see cref="StampBlock" />).</summary>
    public const string StampEvidence =
        "read from FALL.EXE 1.07 (RE-31; the listing 0x88551..0x88731): the slot whose resident pixel equals the player's " +
        "(the last match of slots 0 to 3; none returns); when (Z0 & 0x7FFF) == 1, Z0 -= 2 and 0xF0 cells, else 0x100; " +
        "row0 = 0x80 - ((Z0 & 0x7FFF) >> 8), col0 = (X0 & 0x7FFF) >> 8; cell i at (row0 + i / 16, col0 + i % 16) of the " +
        "slot's quadrant: the tile byte t written when t != 0xFF and (t & 0x3F) < 0x38, the scenery byte s written when " +
        "s != 0xFF and (s >> 2) < 0x21, and the map's scenery byte ANDed with 3 when s == 0xFF; the autotiler does not run " +
        "after it";

    /// <summary>The ground records the stamp accepts: t &amp; 0x3F below 0x38 (as DaggerfallRmbSceneGround.GroundRecordLimit).</summary>
    public const int GroundRecordLimit = 0x38;

    /// <summary>The scenery values the stamp accepts: s &gt;&gt; 2 below 0x21 (as DaggerfallRmbSceneGround.SceneryValueLimit).</summary>
    public const int SceneryValueLimit = 0x21;

    /// <summary>
    ///     sub_8649F's binary search of a region's MAPTABLE for a pixel (see <see cref="Evidence" />), over the region's
    ///     locations in table order.
    /// </summary>
    /// <param name="regionTable">The region's locations in MAPTABLE order.</param>
    /// <param name="pixelIndex">The pixel index searched for.</param>
    /// <param name="readPastEnd">
    ///     True when the final compare read the entry one past the table (approximation A12: heap memory, taken to hold no
    ///     match).
    /// </param>
    /// <returns>The location found, or null.</returns>
    public static DaggerfallLocation? Find(IReadOnlyList<DaggerfallLocation> regionTable, int pixelIndex,
        out bool readPastEnd)
    {
        ArgumentNullException.ThrowIfNull(regionTable);
        readPastEnd = false;
        int low = 0, high = regionTable.Count;
        while (high > low)
        {
            var middle = (high + low) >> 1;
            var key = (uint)regionTable[middle].WorldPixelId;
            if (key == (uint)pixelIndex)
            {
                return regionTable[middle];
            }

            if (key > (uint)pixelIndex)
            {
                high = middle - 1;
            }
            else
            {
                low = middle + 1;
            }
        }

        if (low >= regionTable.Count)
        {
            readPastEnd = true;
            return null;
        }

        return (uint)regionTable[low].WorldPixelId == (uint)pixelIndex ? regionTable[low] : null;
    }

    /// <summary>
    ///     sub_88281's flatten of a location's rectangle in a slot (see <see cref="Evidence" />): every height of the
    ///     rectangle becomes floor(border sum / (2 W + 2 H - 4)) + 1, at most 127, and every scenery byte 0. A rectangle with
    ///     no positive side or a zero divisor (none on retail, the smallest is 8 x 8) is not flattened and is reported
    ///     (approximation A11).
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <param name="location">The location (its MAPTABLE entry).</param>
    /// <returns>The plateau.</returns>
    public static DaggerfallTerrainPlateau Flatten(DaggerfallTerrainMaps maps, int slot, DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(location);
        var (variant, column, row, width, height) = Rectangle(location);
        var divisor = 2 * width + 2 * height - 4;
        if (width <= 0 || height <= 0 || divisor == 0)
        {
            return new DaggerfallTerrainPlateau(slot, location, variant, column, row, width, height, 0,
                string.Create(CultureInfo.InvariantCulture,
                    $"the MAPTABLE rectangle {width} x {height} at ({column}, {row}) has no positive side or a zero divisor, which FALL.EXE's loops do not define (approximation A11)"));
        }

        var memory = maps.Memory;
        var start = DaggerfallTerrainMaps.QuadrantOffset(slot) + (row << 8) + column;
        long sum = 0;
        for (var i = 0; i < width; i++)
        {
            sum += memory[DaggerfallTerrainMaps.Heights + start + i] & 0x7F;
        }

        var p = start + 0x100;
        for (var i = 0; i < height - 2; i++)
        {
            sum += memory[DaggerfallTerrainMaps.Heights + p] & 0x7F;
            sum += memory[DaggerfallTerrainMaps.Heights + p + width - 1] & 0x7F;
            p += 0x100;
        }

        for (var i = 0; i < width; i++)
        {
            sum += memory[DaggerfallTerrainMaps.Heights + p + i] & 0x7F;
        }

        var level = (int)Math.Min(sum / (uint)divisor + 1, 0x7F);
        for (var r = 0; r < height; r++)
        {
            for (var i = 0; i < width; i++)
            {
                memory[DaggerfallTerrainMaps.Heights + start + (r << 8) + i] = (byte)level;
                memory[DaggerfallTerrainMaps.Scenery + start + (r << 8) + i] = 0;
            }
        }

        return new DaggerfallTerrainPlateau(slot, location, variant, column, row, width, height, level);
    }

    /// <summary>
    ///     sub_88281's rectangle of a location in its slot's quadrant (see <see cref="Evidence" />), before any flatten:
    ///     the variant, the first column and row, and the clamped width and height.
    /// </summary>
    /// <param name="location">The location.</param>
    /// <returns>The rectangle.</returns>
    public static (int Variant, int Column, int Row, int Width, int Height) Rectangle(DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        var x = location.MapTableX;
        var z = location.MapTableZ;
        var blocksWide = location.MapTableWidthNibble;
        var blocksHigh = location.MapTableHeightNibble;
        int variant, column, row;
        if ((location.MapTableTypeByte & 0x3E) == 0)
        {
            variant = 1;
            column = ((x + 0x600) & 0x7FFF) >> 8;
            row = 0x80 - ((((blocksHigh << 12) + z - 0x601) & 0x7FFF) >> 8);
        }
        else
        {
            variant = 2;
            column = ((x + 0xE00) & 0x7FFF) >> 8;
            row = 0x80 - (((((blocksHigh - 1) << 12) + z + 0x1FF) & 0x7FFF) >> 8);
        }

        var width = Math.Min(16 * (blocksWide - variant) + 8, 0x80 - column - 4);
        var height = Math.Min(16 * (blocksHigh - variant) + 8, 0x80 - row - 4);
        return (variant, column, row, width, height);
    }

    /// <summary>
    ///     sub_88732's location pass over slots 0 to 3 (see <see cref="Evidence" />): a slot whose mark equals its resident
    ///     pixel is skipped; else it is marked, searched for in the region table, flattened and re-flagged when found, and
    ///     given its scenery pass (found or not). The calls FALL.EXE makes for location types 4, 7, 10 and 12 on the player's
    ///     own pixel (sub_4A6B5, sub_7CBA1) hold no reference to the maps (V-6), and their only static path to the generator
    ///     needs environment 3, which an arrival does not set (Inferred, review WR-11): not modeled.
    /// </summary>
    /// <param name="maps">The resident memory (its marks are updated).</param>
    /// <param name="regionTable">The MAPTABLE in memory: the travel target's region's locations in table order.</param>
    /// <param name="natureTable">The nature table sub_88A68 last copied.</param>
    /// <param name="window">The scenery window: the threshold set of the last record read.</param>
    /// <param name="random">The terrain generator, continuing from the reload.</param>
    /// <returns>One entry per slot the pass visited.</returns>
    public static IReadOnlyList<DaggerfallTerrainSlotPass> LocationPass(DaggerfallTerrainMaps maps,
        IReadOnlyList<DaggerfallLocation> regionTable, ReadOnlySpan<byte> natureTable,
        DaggerfallTerrainThresholds window, DaggerfallTerrainRandom random)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(regionTable);
        ArgumentNullException.ThrowIfNull(random);
        var passes = new List<DaggerfallTerrainSlotPass>(DaggerfallTerrainMaps.Slots);
        for (var slot = 0; slot < DaggerfallTerrainMaps.Slots; slot++)
        {
            if (maps.Marks[slot] == maps.Resident[slot])
            {
                continue;
            }

            var pixel = maps.Resident[slot];
            maps.Marks[slot] = pixel;
            var location = Find(regionTable, pixel, out var pastEnd);
            DaggerfallTerrainPlateau? plateau = null;
            if (location is not null)
            {
                plateau = Flatten(maps, slot, location);
                DaggerfallTerrainBuilder.MarkNonPlanar(maps);
            }

            var sprites = DaggerfallTerrainBuilder.SceneryPass(maps, slot, natureTable, window, random);
            passes.Add(new DaggerfallTerrainSlotPass(slot, pixel, plateau, sprites, pastEnd));
        }

        return passes;
    }

    /// <summary>
    ///     The city stamp sub_88551 of one RMB block's ground (see <see cref="StampEvidence" />), at the block's placement
    ///     origin (X0, Z0) = (X + 4,096 column, Z + 4,096 (row + 1)).
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="playerPixel">The player's pixel index ([0x1A94C4]).</param>
    /// <param name="x0">The block's X0.</param>
    /// <param name="z0">The block's Z0.</param>
    /// <param name="tiles">The block's 256 ground tiles, row 0 north.</param>
    /// <param name="scenery">The block's 256 scenery bytes, row 0 north.</param>
    /// <returns>What was written.</returns>
    public static DaggerfallTerrainStampCount StampBlock(DaggerfallTerrainMaps maps, int playerPixel, long x0, long z0,
        IReadOnlyList<DaggerfallRmbGroundTile> tiles, IReadOnlyList<DaggerfallRmbGroundScenery> scenery)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(scenery);
        const int cells = DaggerfallRmbBlock.TilesPerSide * DaggerfallRmbBlock.TilesPerSide;
        if (tiles.Count != cells || scenery.Count != cells)
        {
            throw new ArgumentException("An RMB block's ground holds 256 tiles and 256 scenery bytes.", nameof(tiles));
        }

        var slot = -1;
        for (var k = 0; k < DaggerfallTerrainMaps.Slots; k++)
        {
            if (maps.Resident[k] == playerPixel)
            {
                slot = k;
            }
        }

        if (slot < 0)
        {
            return new DaggerfallTerrainStampCount(-1, false, 0, 0, 0);
        }

        var shifted = (z0 & 0x7FFF) == 1;
        var count = cells;
        if (shifted)
        {
            z0 -= 2;
            count = cells - DaggerfallRmbBlock.TilesPerSide;
        }

        var row0 = 0x80 - (int)((z0 & 0x7FFF) >> 8);
        var column0 = (int)((x0 & 0x7FFF) >> 8);
        var origin = DaggerfallTerrainMaps.QuadrantOffset(slot) + (row0 << 8) + column0;
        var memory = maps.Memory;
        int writtenTiles = 0, writtenScenery = 0, cleared = 0;
        for (var i = 0; i < count; i++)
        {
            var a = origin + ((i / DaggerfallRmbBlock.TilesPerSide) << 8) + i % DaggerfallRmbBlock.TilesPerSide;
            var tile = tiles[i].Raw;
            if (tile != 0xFF && (tile & 0x3F) < GroundRecordLimit)
            {
                memory[DaggerfallTerrainMaps.Tiles + a] = tile;
                writtenTiles++;
            }

            var value = scenery[i].Raw;
            if (value == 0xFF)
            {
                memory[DaggerfallTerrainMaps.Scenery + a] &= 3;
                cleared++;
            }
            else if (value >> 2 < SceneryValueLimit)
            {
                memory[DaggerfallTerrainMaps.Scenery + a] = value;
                writtenScenery++;
            }
        }

        return new DaggerfallTerrainStampCount(slot, shifted, writtenTiles, writtenScenery, cleared);
    }
}
