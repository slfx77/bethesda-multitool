namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>The order a full reload built its four pixels in, and the last record it read.</summary>
/// <param name="Order">The (slot, pixel index) pairs in build order; the arrival pixel first.</param>
/// <param name="Last">
///     The last record sub_C3301 read (the fourth pixel built), whose threshold set is the scenery pass's height window
///     (claim V-5).
/// </param>
/// <param name="UnknownDespeckleReads">
///     Despeckle reads past FALL.EXE's static bytes (index 80 or more), each leaving its tile (approximation A9; none in any
///     emulated block).
/// </param>
internal readonly record struct DaggerfallTerrainBuildOrder(
    IReadOnlyList<(int Slot, int Pixel)> Order,
    DaggerfallWoodsRecord Last,
    int UnknownDespeckleReads);

/// <summary>
///     FALL.EXE's wilderness terrain module, its passes in the engine's order (object 2, 0xC2D00..0xC406C; claims
///     heights-4, -5, -8, -9, -11, -21, surface-4 to -10 and V-2 to V-4, read and emulated, verified 2026-10-27;
///     docs/formats/daggerfall-fall-exe-wilderness-20261027.md sections 4 and 5). A model with these rules equals FALL.EXE
///     byte for byte on 5 retail blocks, 18 walks, 5 flattens and 3 synthetic states (the verifier), and on the two
///     synthetic arrivals of the default suite (design receipt d08).
/// </summary>
/// <remarks>
///     <para>
///         One pixel (<see cref="BuildPixel" />): a 129 x 256 work grid with the record's 25 control heights + 0x80 at rows and
///         columns 0, 32, 64, 96 and 128; a five-level midpoint subdivision (top, bottom, center as the mean of the two
///         diagonal means, left, right; each mean noised by r = next &amp; 7 halved while above the amplitude, minus the bias,
///         clamped to 0..255; a shared edge is computed again by the later square, whose write wins); the copy-out of work rows
///         and columns 0 to 127 (a value of 0x80 or more is height v - 0x80, else height 0 and wet v); base tiles by height
///         band with one dithered step down; the water flatten and despeckle; slope rock. The disabled road and river passes
///         (sub_C3E69, sub_C3DA8: a ret at their first byte in both builds) do nothing.
///     </para>
///     <para>
///         A full reload (<see cref="FullReload" />, sub_C2FF5): the arrival pixel's slot first, then its column partner, its
///         row partner and the diagonal, each built as above; then the autotiler (<see cref="Autotile" />) and the planarity
///         pass (<see cref="MarkNonPlanar" />) once.
///     </para>
/// </remarks>
internal static class DaggerfallTerrainBuilder
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.terrain-build/1";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read and emulated from FALL.EXE 1.07 (the 1.0 CD module instruction-identical; claims heights-1, -4, -5, -8, -9 in " +
        "part, -10, -11, -21, surface-1, -4 to -10, V-2 to V-4, verified 2026-10-27): sub_C3301 reads the record, sub_C343E " +
        "places the control points, sub_C355D seeds the generator and subdivides, the copy-out keeps work rows and columns " +
        "0 to 127, sub_C3B87 tiles by band with one dithered step, sub_C3C3C flattens water cells' 3 x 3 to t0 after a " +
        "stray write at origin + 4 x byte 8 and despeckles, sub_C3D14 turns slopes to rock, sub_C2FF5 builds the arrival " +
        "pixel first, sub_C3EFE autotiles and sub_C3FCB flags non-planar quads; near misses (bytes of the synthetic S-A " +
        "arrival after the pass, heights / scenery / tiles): center as a mean of four 7,899 / 31,678 / 30,858, edges once " +
        "40,529 / 31,741 / 55,872, no noise 55,093 / 30,901 / 53,032, no dither 5,980 / 33,084 / 55,237, no despeckle " +
        "4 / 1,236 / 11,790, no slope 62 / 30,854 / 30,809, autotile index reversed 6 / 2,322 / 44,563";

    /// <summary>The work grid's rows (sub_C343E zeroes 129 rows of 256 bytes).</summary>
    public const int WorkRows = 129;

    /// <summary>The work grid's row stride.</summary>
    public const int WorkStride = 256;

    /// <summary>The first subdivision step.</summary>
    private const int FirstStep = 32;

    /// <summary>The scenery draws' limit: x and y are drawn 0x7F halved while above 100.</summary>
    private const int SceneryDrawLimit = 100;

    /// <summary>The last scenery record value a pass writes (k &lt;&lt; 2 for k = 1 to 32).</summary>
    private const int SceneryRecords = 32;

    /// <summary>The bytes of a nature table (REGFLAT record bytes +2 to +130).</summary>
    public const int NatureTableLength = 129;

    /// <summary>
    ///     Builds one map pixel into its slot (see the type remarks): seed, control grid, subdivision, copy-out, base tiles,
    ///     water flatten and despeckle, slope rock.
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="slot">The pixel's slot, 0 to 3.</param>
    /// <param name="record">The pixel's record.</param>
    /// <param name="set">The record's threshold set.</param>
    /// <param name="random">The terrain generator (reseeded here with the record's seed).</param>
    /// <returns>The despeckle reads past FALL.EXE's static bytes (approximation A9).</returns>
    /// <exception cref="NotSupportedException">The record selects the 64 KiB explicit-height path.</exception>
    public static int BuildPixel(DaggerfallTerrainMaps maps, int slot, DaggerfallWoodsRecord record,
        DaggerfallTerrainThresholds set, DaggerfallTerrainRandom random)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(random);
        if (record.HasExplicitHeights)
        {
            throw new NotSupportedException(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"WOODS.WLD pixel {record.PixelIndex} sets byte 9's low bits (0x{record.NoiseByte:X2}): the 64 KiB explicit-record path is not implemented; no retail record uses it."));
        }

        var quadrant = DaggerfallTerrainMaps.QuadrantOffset(slot);
        var work = ControlGrid(record);
        random.Seed(record.Seed);
        Subdivide(work, record.Amplitude, record.Bias, random);
        CopyOut(maps.Memory, quadrant, work);
        BaseTiles(maps.Memory, quadrant, set, random);
        var unknown = WaterAndDespeckle(maps, slot, record.ThresholdSetIndex, set.T0);
        Slope(maps, slot, random);
        return unknown;
    }

    /// <summary>
    ///     The full reload sub_C2FF5 of the aligned 2 x 2 block around the arrival pixel (see the type remarks), then the
    ///     autotiler and the planarity pass.
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="woods">WOODS.WLD.</param>
    /// <param name="arrivalColumn">The arrival pixel's column.</param>
    /// <param name="arrivalRow">The arrival pixel's row (row 0 north).</param>
    /// <param name="random">The terrain generator.</param>
    /// <param name="cancellationToken">Cancels between pixels.</param>
    /// <returns>The build order and the last record read.</returns>
    public static DaggerfallTerrainBuildOrder FullReload(DaggerfallTerrainMaps maps, DaggerfallWoodsFile woods,
        int arrivalColumn, int arrivalRow, DaggerfallTerrainRandom random, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(woods);
        ArgumentNullException.ThrowIfNull(random);
        var order = Order(arrivalColumn, arrivalRow);
        DaggerfallWoodsRecord last = default;
        var unknown = 0;
        foreach (var (slot, pixel) in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            maps.Resident[slot] = pixel;
            last = woods.ReadRecord(pixel);
            unknown += BuildPixel(maps, slot, last, woods.ThresholdSet(last.ThresholdSetIndex), random);
        }

        cancellationToken.ThrowIfCancellationRequested();
        Autotile(maps);
        MarkNonPlanar(maps);
        return new DaggerfallTerrainBuildOrder(order, last, unknown);
    }

    /// <summary>
    ///     sub_C2FF5's build order around an arrival pixel P in slot s: (s, P), (s ^ 1, P ^ 1), then (s ^ 2, P - 1,000 when
    ///     (s ^ 2) &amp; 2 is 0, else P + 1,000) and (s ^ 3, that pixel ^ 1).
    /// </summary>
    /// <param name="arrivalColumn">The arrival pixel's column.</param>
    /// <param name="arrivalRow">The arrival pixel's row.</param>
    /// <returns>The four (slot, pixel index) pairs.</returns>
    public static IReadOnlyList<(int Slot, int Pixel)> Order(int arrivalColumn, int arrivalRow)
    {
        var pixel = DaggerfallWoodsFile.PixelIndex(arrivalColumn, arrivalRow);
        var slot = DaggerfallTerrainMaps.SlotOf(arrivalColumn, arrivalRow);
        var rowSlot = slot ^ 2;
        var rowPixel = pixel +
                       ((rowSlot & 2) == 0 ? -DaggerfallWoodsFile.RetailWidth : DaggerfallWoodsFile.RetailWidth);
        return [(slot, pixel), (slot ^ 1, pixel ^ 1), (rowSlot, rowPixel), (slot ^ 3, rowPixel ^ 1)];
    }

    /// <summary>
    ///     The autotiler sub_C3EFE over map rows and columns 0 to 254 in raster order (claims surface-9, surface-10): the
    ///     vertex's scenery byte loses its flip bits; the base classes s, b, r, d of the vertex and its south, east and
    ///     south-east neighbors index <see cref="DaggerfallTerrainTables.AutotileRecord" /> at 64 d + 16 s + 4 b + r, a class
    ///     of 0xFF leaving the vertex; 0xFF leaves it, 0xFE copies the east tile to the south-east and redoes the vertex,
    ///     anything else becomes the tile and its flip (<see cref="DaggerfallTerrainTables.AutotileFlip" />) the whole
    ///     scenery byte. No (s, b, r) has a retry entry of 0xFE after the copy (d becomes r), so a vertex retries at most
    ///     once.
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    public static void Autotile(DaggerfallTerrainMaps maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var memory = maps.Memory;
        var classes = DaggerfallTerrainTables.BaseClass;
        var records = DaggerfallTerrainTables.AutotileRecord;
        var flips = DaggerfallTerrainTables.AutotileFlip;
        const int tiles = DaggerfallTerrainMaps.Tiles;
        const int scenery = DaggerfallTerrainMaps.Scenery;
        for (var row = 0; row < DaggerfallTerrainMaps.Side - 1; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.Side - 1; column++)
            {
                var v = (row << 8) | column;
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    memory[scenery + v] &= 0xFC;
                    var s = classes[memory[tiles + v] & 0x3F];
                    var b = classes[memory[tiles + v + 0x100] & 0x3F];
                    var r = classes[memory[tiles + v + 1] & 0x3F];
                    var d = classes[memory[tiles + v + 0x101] & 0x3F];
                    if (s == 0xFF || b == 0xFF || r == 0xFF || d == 0xFF)
                    {
                        break;
                    }

                    var k = 64 * d + 16 * s + 4 * b + r;
                    var value = records[k];
                    if (value == 0xFE)
                    {
                        memory[tiles + v + 0x101] = memory[tiles + v + 1];
                        continue;
                    }

                    if (value != 0xFF)
                    {
                        memory[tiles + v] = value;
                        memory[scenery + v] = flips[k];
                    }

                    break;
                }
            }
        }
    }

    /// <summary>
    ///     The planarity pass sub_C3FCB over every map byte v (claim heights-11): when T[H[v]] - T[H[v + 1]] differs from
    ///     T[H[v + 0x100]] - T[H[v + 0x101]] (each &amp; 0x7F, read in flat memory: row 255 reads the scenery map's row 0 and
    ///     column 255 the next row, so those flags are junk), H[v] gains bit 7 (the second test FALL.EXE makes is implied by
    ///     the first). Bits are never cleared here.
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    public static void MarkNonPlanar(DaggerfallTerrainMaps maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var memory = maps.Memory;
        var units = DaggerfallTerrainTables.HeightUnits;
        for (var v = 0; v < DaggerfallTerrainMaps.MapLength; v++)
        {
            var north = units[memory[v] & 0x7F] - units[memory[v + 1] & 0x7F];
            var south = units[memory[v + 0x100] & 0x7F] - units[memory[v + 0x101] & 0x7F];
            if (north != south)
            {
                memory[v] |= 0x80;
            }
        }
    }

    /// <summary>
    ///     The scenery pass sub_C3A60 over a slot's vertices in raster order (claims surface-13, surface-14, V-5): the scenery
    ///     byte keeps bits 0 and 1; x = draw(0x7F, 100), the next vertex when x is not below the density (table byte 0); y =
    ///     draw(0x7F, 100); the next vertex when the height (&amp; 0x7F) is at or below the window's t0 or at or above its t3;
    ///     else the first k of 1 to 32 whose table byte at (height &amp; 0xE0) + k is not 0xFF and exceeds y places record k -
    ///     1 (scenery |= k &lt;&lt; 2). The generator is not reseeded: the draws continue from the build.
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <param name="natureTable">The 129-byte nature table (density clamped to 50 by sub_88A68).</param>
    /// <param name="window">The threshold set of the last record sub_C3301 read (V-5), not the slot's own.</param>
    /// <param name="random">The terrain generator.</param>
    /// <returns>The vertices given a nature record.</returns>
    public static int SceneryPass(DaggerfallTerrainMaps maps, int slot, ReadOnlySpan<byte> natureTable,
        DaggerfallTerrainThresholds window, DaggerfallTerrainRandom random)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(random);
        if (natureTable.Length < NatureTableLength)
        {
            throw new ArgumentException(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"A nature table holds {NatureTableLength} bytes; this one holds {natureTable.Length}."),
                nameof(natureTable));
        }

        var memory = maps.Memory;
        var quadrant = DaggerfallTerrainMaps.QuadrantOffset(slot);
        var density = S8(natureTable[0]);
        var low = S8(window.T0);
        var high = S8(window.T3);
        var placed = 0;
        for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
            {
                var a = quadrant + (row << 8) + column;
                memory[DaggerfallTerrainMaps.Scenery + a] &= 3;
                if (random.Draw(0x7F, SceneryDrawLimit) >= density)
                {
                    continue;
                }

                var y = random.Draw(0x7F, SceneryDrawLimit);
                var height = memory[DaggerfallTerrainMaps.Heights + a] & 0x7F;
                if (height <= low || height >= high)
                {
                    continue;
                }

                var band = height & 0xE0;
                for (var k = 1; k <= SceneryRecords; k++)
                {
                    var entry = natureTable[band + k];
                    if (entry == 0xFF)
                    {
                        continue;
                    }

                    if (y < S8(entry))
                    {
                        memory[DaggerfallTerrainMaps.Scenery + a] |= (byte)(k << 2);
                        placed++;
                        break;
                    }
                }
            }
        }

        return placed;
    }

    /// <summary>
    ///     The water flatten and despeckle sub_C3C3C over a slot's vertices in raster order (claims surface-5, surface-6,
    ///     heights-9 in part): a vertex whose tile has base class 0 first writes t0 at the slot's origin + 4 x byte 8 (the
    ///     stray write at 0xC3C94, the index register still holding byte 8 x 4) and then t0 over its 3 x 3 neighborhood (row
    ///     and column each wrapped to 8 bits from the slot's origin); then any vertex with a base class whose four neighbors'
    ///     tiles (same addressing) are equal takes the despeckle byte at 4 x neighbor + tile (an 8-bit add on the low byte),
    ///     read past the 16-byte table into the class table, and left as it is at index 80 or more (approximation A9).
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <param name="thresholdSetIndex">The record's byte 8.</param>
    /// <param name="waterLevel">The set's t0.</param>
    /// <returns>The despeckle reads past FALL.EXE's static bytes.</returns>
    internal static int WaterAndDespeckle(DaggerfallTerrainMaps maps, int slot, int thresholdSetIndex, byte waterLevel)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var memory = maps.Memory;
        var quadrant = DaggerfallTerrainMaps.QuadrantOffset(slot);
        var classes = DaggerfallTerrainTables.BaseClass;
        var unknown = 0;
        for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
            {
                var a = quadrant + (row << 8) + column;
                var tile = DaggerfallTerrainMaps.Tiles + a;
                var baseClass = classes[memory[tile] & 0x3F];
                if (baseClass == 0xFF)
                {
                    continue;
                }

                if (baseClass == 0)
                {
                    memory[DaggerfallTerrainMaps.Heights + quadrant + 4 * thresholdSetIndex] = waterLevel;
                    for (var dr = -1; dr <= 1; dr++)
                    {
                        for (var dc = -1; dc <= 1; dc++)
                        {
                            memory[DaggerfallTerrainMaps.Heights + Wrapped(quadrant, row + dr, column + dc)] = waterLevel;
                        }
                    }
                }

                var west = memory[DaggerfallTerrainMaps.Tiles + Wrapped(quadrant, row, column - 1)];
                if (west != memory[DaggerfallTerrainMaps.Tiles + Wrapped(quadrant, row, column + 1)] ||
                    west != memory[DaggerfallTerrainMaps.Tiles + Wrapped(quadrant, row - 1, column)] ||
                    west != memory[DaggerfallTerrainMaps.Tiles + Wrapped(quadrant, row + 1, column)])
                {
                    continue;
                }

                var shifted = west << 2;
                var index = (shifted & ~0xFF) | (((shifted & 0xFF) + memory[tile]) & 0xFF);
                var value = DaggerfallTerrainTables.DespeckleRead(index);
                if (value < 0)
                {
                    unknown++;
                }
                else
                {
                    memory[tile] = (byte)value;
                }
            }
        }

        return unknown;
    }

    /// <summary>
    ///     The slope pass sub_C3D14 over a slot's vertices in raster order (claim surface-7): with the raw height bytes v0 at
    ///     the vertex, its east neighbor and its south neighbor (flat memory), al = (v0 - east) &amp; 0xFF and dl = (south -
    ///     v0) &amp; 0xFF, each negated in 8 bits when bit 7 is set; s = al when it reads 2 or more as a signed byte, else dl
    ///     likewise, else no draw (a difference of exactly 0x80 reads -128 and is skipped); x = next &amp; 0xF, and a tile
    ///     other than 0 and 0x2E becomes rock (3) when x is below 4 s.
    /// </summary>
    /// <param name="maps">The resident memory.</param>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <param name="random">The terrain generator.</param>
    internal static void Slope(DaggerfallTerrainMaps maps, int slot, DaggerfallTerrainRandom random)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(random);
        var memory = maps.Memory;
        var quadrant = DaggerfallTerrainMaps.QuadrantOffset(slot);
        for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
            {
                var a = quadrant + (row << 8) + column;
                var here = memory[DaggerfallTerrainMaps.Heights + a];
                var east = memory[DaggerfallTerrainMaps.Heights + a + 1];
                var south = memory[DaggerfallTerrainMaps.Heights + a + 0x100];
                var across = Magnitude((here - east) & 0xFF);
                var down = Magnitude((south - here) & 0xFF);
                int step;
                if (S8(across) >= 2)
                {
                    step = across;
                }
                else if (S8(down) >= 2)
                {
                    step = down;
                }
                else
                {
                    continue;
                }

                if ((random.Next() & 0xF) < 4 * step)
                {
                    var tile = memory[DaggerfallTerrainMaps.Tiles + a];
                    if (tile != 0 && tile != 0x2E)
                    {
                        memory[DaggerfallTerrainMaps.Tiles + a] = 3;
                    }
                }
            }
        }
    }

    /// <summary>A signed byte's value (the module's 8-bit compares).</summary>
    internal static int S8(int value)
    {
        return unchecked((sbyte)(byte)(value & 0xFF));
    }

    /// <summary>
    ///     The 129 x 256 work grid with the control points (claim heights-4): (grid[5 j + i] + 0x80) &amp; 0xFF at row
    ///     <see cref="DaggerfallTerrainTables.ControlOffsets" />[j] and column <see cref="DaggerfallTerrainTables.ControlOffsets" />[i].
    /// </summary>
    private static byte[] ControlGrid(DaggerfallWoodsRecord record)
    {
        var grid = record.Grid.Span;
        if (grid.Length != DaggerfallWoodsFile.CellGridSize * DaggerfallWoodsFile.CellGridSize)
        {
            throw new ArgumentException("A WOODS.WLD record's grid holds 25 bytes.", nameof(record));
        }

        var offsets = DaggerfallTerrainTables.ControlOffsets;
        var work = new byte[WorkRows * WorkStride];
        for (var j = 0; j < DaggerfallWoodsFile.CellGridSize; j++)
        {
            for (var i = 0; i < DaggerfallWoodsFile.CellGridSize; i++)
            {
                work[offsets[j] * WorkStride + offsets[i]] =
                    (byte)((grid[DaggerfallWoodsFile.CellGridSize * j + i] + 0x80) & 0xFF);
            }
        }

        return work;
    }

    /// <summary>The five-level midpoint subdivision with noise (claim heights-5; see the type remarks).</summary>
    private static void Subdivide(byte[] work, int amplitude, int bias, DaggerfallTerrainRandom random)
    {
        for (int step = FirstStep, count = DaggerfallTerrainMaps.QuadrantSide / FirstStep; step != 1; step >>= 1, count <<= 1)
        {
            for (var sy = 0; sy < count; sy++)
            {
                var y0 = sy * step;
                var y1 = y0 + step;
                var ym = (y0 + y1) >> 1;
                for (var sx = 0; sx < count; sx++)
                {
                    var x0 = sx * step;
                    var x1 = x0 + step;
                    var xm = (x0 + x1) >> 1;
                    Set(work, y0, xm, Noise((At(work, y0, x1) + At(work, y0, x0)) >> 1, amplitude, bias, random));
                    Set(work, y1, xm, Noise((At(work, y1, x1) + At(work, y1, x0)) >> 1, amplitude, bias, random));
                    var first = (At(work, y1, x1) + At(work, y0, x0)) >> 1;
                    var second = (At(work, y0, x1) + At(work, y1, x0)) >> 1;
                    Set(work, ym, xm, Noise((second + first) >> 1, amplitude, bias, random));
                    Set(work, ym, x0, Noise((At(work, y1, x0) + At(work, y0, x0)) >> 1, amplitude, bias, random));
                    Set(work, ym, x1, Noise((At(work, y1, x1) + At(work, y0, x1)) >> 1, amplitude, bias, random));
                }
            }
        }
    }

    /// <summary>A mean noised as sub_C355D noises it: none at amplitude 0, else r = draw(7, amplitude) - bias, clamped.</summary>
    private static int Noise(int value, int amplitude, int bias, DaggerfallTerrainRandom random)
    {
        if (amplitude == 0)
        {
            return value;
        }

        return Math.Clamp(value + random.Draw(7, amplitude) - bias, 0, 255);
    }

    /// <summary>
    ///     The copy-out (claim heights-8): work rows and columns 0 to 127; a value of 0x80 or more is height v - 0x80 and wet
    ///     0, a smaller one height 0 and wet v.
    /// </summary>
    private static void CopyOut(byte[] memory, int quadrant, byte[] work)
    {
        for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
            {
                var value = work[row * WorkStride + column];
                var a = quadrant + (row << 8) + column;
                if (value < 0x80)
                {
                    memory[DaggerfallTerrainMaps.Wet + a] = value;
                    memory[DaggerfallTerrainMaps.Heights + a] = 0;
                }
                else
                {
                    memory[DaggerfallTerrainMaps.Wet + a] = 0;
                    memory[DaggerfallTerrainMaps.Heights + a] = (byte)(value - 0x80);
                }
            }
        }
    }

    /// <summary>
    ///     The base tiles sub_C3B87 (claims surface-4, V-2, V-3): b = the first of 0 to 2 whose threshold the height (&amp;
    ///     0x7F) does not exceed (signed bytes), else 3; when b is above 0, x = draw(0x7F, (t[b] - t[b - 1]) &amp; 0xFF) and b
    ///     steps down one when x is at most t[b] - h (a signed byte); the tile is b.
    /// </summary>
    private static void BaseTiles(byte[] memory, int quadrant, DaggerfallTerrainThresholds set,
        DaggerfallTerrainRandom random)
    {
        for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
        {
            for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
            {
                var a = quadrant + (row << 8) + column;
                var height = memory[DaggerfallTerrainMaps.Heights + a] & 0x7F;
                var band = 0;
                while (band < 3 && height > S8(set[band]))
                {
                    band++;
                }

                if (band != 0)
                {
                    var room = S8(set[band] - height);
                    var width = (set[band] - set[band - 1]) & 0xFF;
                    if (random.Draw(0x7F, width) <= room)
                    {
                        band--;
                    }
                }

                memory[DaggerfallTerrainMaps.Tiles + a] = (byte)band;
            }
        }
    }

    /// <summary>A vertex address from a slot's origin with the row and column each wrapped to 8 bits (sub_C3C3C).</summary>
    private static int Wrapped(int quadrant, int row, int column)
    {
        return quadrant + ((row & 0xFF) << 8) + (column & 0xFF);
    }

    /// <summary>An 8-bit difference negated in 8 bits when its bit 7 is set (sub_C3D14).</summary>
    private static int Magnitude(int difference)
    {
        return (difference & 0x80) != 0 ? -difference & 0xFF : difference;
    }

    private static byte At(byte[] work, int row, int column)
    {
        return work[row * WorkStride + column];
    }

    private static void Set(byte[] work, int row, int column, int value)
    {
        work[row * WorkStride + column] = (byte)value;
    }
}
