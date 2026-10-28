namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's static terrain tables, restated from the executable (as <see cref="DaggerfallTextureVariants" /> restates
///     the digit and class tables): each table's bytes are equal in FALL.EXE 1.07 and the 1.0 CD, with no relocation fixup
///     inside any range, and each is pinned by its SHA-256 (<see cref="Evidence" />;
///     docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 13).
/// </summary>
internal static class DaggerfallTerrainTables
{
    /// <summary>World units a map pixel spans on each axis (128 tiles of 256 units; X &gt;&gt; 15 is its column).</summary>
    public const int PixelUnits = 32_768;

    /// <summary>World units a terrain tile spans (a map pixel is 128 tiles).</summary>
    public const int TileUnits = 256;

    /// <summary>Terrain tiles a map pixel spans on each axis.</summary>
    public const int TilesPerPixel = 128;

    /// <summary>The world's northern edge in engine Z: 500 &lt;&lt; 15 (rows count south from it).</summary>
    public const int Ztop = 500 << 15;

    /// <summary>
    ///     The water level the flatten writes, t0 of the pixel's threshold set (3 in every retail set; read from the set at
    ///     run time, this is only the retail value).
    /// </summary>
    public const int RetailWaterLevel = 3;

    /// <summary>
    ///     The streaming bounds sub_C2E05 tests a local column or row against (0xC28AB and 0xC28AF): documented, not used
    ///     (BMT shows the arrival state and streams nothing).
    /// </summary>
    public const int StreamLow = 17;

    /// <summary>The upper streaming bound (0xC28AF).</summary>
    public const int StreamHigh = 111;

    /// <summary>The evidence of every table.</summary>
    public const string Evidence =
        "restated from FALL.EXE 1.07 and the 1.0 CD (claims heights-1, heights-11, surface-4, surface-6, surface-9, " +
        "surface-11, surface-21, verified 2026-10-27; design receipt d05): HeightUnits 0xC29B8 (128 LE dwords, sha256 " +
        "a40ab0c2...8ab7), BaseClass 0xC2362 (64 bytes, ed84496a...c521), Despeckle 0xC2352 (16 bytes, 72beea9b...06e8), " +
        "AutotileRecord 0x153A00, 1.0 0x151F00 (256 bytes, c43254a2...8b05), AutotileFlip 0x153B00, 1.0 0x152000 (256 bytes, " +
        "af103543...952f), MonthSeason 0x17A288, 1.0 0x16A15C (12 bytes, a63875fa...a066), ControlOffsets 0xC2918 and " +
        "0xC2968 (0, 32, 64, 96, 128)";

    private static readonly int[] HeightUnitTable =
    [
        0, 40, 40, 40, 80, 80, 80, 120, 120, 120, 160, 160, 160, 200, 200, 200,
        240, 240, 240, 280, 280, 320, 320, 320, 360, 360, 400, 400, 400, 440, 440, 480,
        480, 480, 520, 520, 560, 560, 600, 600, 600, 640, 640, 680, 680, 720, 720, 760,
        760, 800, 800, 840, 840, 880, 880, 920, 920, 960, 1000, 1000, 1040, 1040, 1080, 1120,
        1120, 1160, 1160, 1200, 1240, 1240, 1280, 1320, 1320, 1360, 1400, 1440, 1440, 1480, 1520, 1560,
        1600, 1600, 1640, 1680, 1720, 1760, 1800, 1840, 1880, 1920, 1960, 2000, 2040, 2080, 2120, 2200,
        2240, 2280, 2320, 2400, 2440, 2520, 2560, 2640, 2680, 2760, 2840, 2920, 3000, 3080, 3160, 3240,
        3360, 3440, 3560, 3680, 3800, 3960, 4080, 4280, 4440, 4680, 4920, 5200, 5560, 6040, 6680, 7760
    ];

    private static readonly byte[] BaseClassTable =
    [
        0, 1, 2, 3, 0, 255, 255, 255, 1, 1, 255, 255, 255, 2, 2, 255,
        255, 255, 3, 0, 255, 255, 255, 2, 1, 255, 255, 255, 3, 0, 255, 255,
        255, 3, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255,
        255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255
    ];

    private static readonly byte[] DespeckleTable = [0, 4, 19, 29, 8, 1, 9, 28, 23, 13, 2, 14, 33, 28, 18, 3];

    private static readonly byte[] AutotileRecordTable =
    [
        255, 197, 212, 222, 69, 112, 254, 254, 84, 254, 22, 254, 94, 254, 254, 114,
        5, 198, 34, 36, 6, 7, 11, 38, 98, 11, 254, 254, 36, 26, 254, 254,
        20, 40, 213, 41, 34, 254, 40, 254, 85, 11, 22, 16, 41, 254, 16, 254,
        30, 228, 227, 223, 36, 254, 254, 27, 35, 254, 254, 236, 31, 26, 16, 32,
        133, 134, 213, 164, 70, 135, 34, 102, 21, 34, 254, 254, 100, 166, 254, 254,
        48, 199, 254, 254, 71, 255, 202, 217, 254, 74, 115, 254, 254, 89, 254, 116,
        254, 37, 21, 254, 34, 10, 203, 103, 21, 11, 12, 42, 254, 167, 106, 254,
        254, 38, 254, 235, 36, 25, 103, 218, 254, 39, 254, 109, 43, 26, 45, 27,
        148, 226, 213, 227, 34, 254, 85, 254, 149, 40, 150, 35, 31, 254, 35, 254,
        254, 229, 37, 254, 70, 138, 139, 39, 34, 75, 140, 106, 254, 103, 170, 254,
        49, 254, 214, 254, 254, 51, 204, 254, 86, 76, 255, 207, 254, 254, 79, 117,
        254, 254, 41, 236, 254, 254, 42, 237, 105, 106, 15, 208, 44, 45, 16, 17,
        158, 36, 35, 159, 100, 254, 254, 171, 99, 254, 254, 172, 95, 107, 108, 160,
        254, 230, 254, 43, 38, 153, 39, 154, 254, 231, 254, 173, 107, 90, 109, 155,
        254, 254, 233, 44, 254, 254, 234, 45, 41, 42, 143, 144, 108, 109, 80, 145,
        50, 254, 254, 224, 254, 52, 254, 219, 254, 254, 53, 209, 96, 91, 81, 255
    ];

    private static readonly byte[] AutotileFlipTable =
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 2, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 1, 0,
        0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 2, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 2, 2, 0, 0,
        0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 2, 0,
        0, 0, 0, 1, 2, 0, 2, 0, 0, 0, 0, 0, 0, 0, 2, 0,
        0, 0, 0, 1, 0, 0, 0, 1, 2, 2, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
    ];

    private static readonly byte[] MonthSeasonTable = [0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 0];

    private static readonly int[] ControlOffsetTable = [0, 32, 64, 96, 128];

    /// <summary>
    ///     The height table 0xC29B8: T[i] world units for a height index i (0 to 127), 0, 40, 40, 40, 80 to 6,680, 7,760. The
    ///     renderer and the height query read a raw height byte &amp; 0x7F through it (claims heights-12 and heights-13).
    /// </summary>
    public static ReadOnlySpan<int> HeightUnits => HeightUnitTable;

    /// <summary>
    ///     The base class of a tile record (0xC2362, indexed by tile &amp; 0x3F): 0 water, 1 dirt or sand, 2 grass, 3 rock, 0xFF
    ///     none (claim surface-4).
    /// </summary>
    public static ReadOnlySpan<byte> BaseClass => BaseClassTable;

    /// <summary>The despeckle table 0xC2352, indexed 4 x neighbor + tile with an 8-bit add (claim surface-6).</summary>
    public static ReadOnlySpan<byte> Despeckle => DespeckleTable;

    /// <summary>
    ///     The autotiler's record table 0x153A00, indexed 64 d + 16 s + 4 b + r by the base classes of a vertex and its south,
    ///     east and south-east neighbors: 0xFF leaves the vertex, 0xFE copies the east tile to the south-east and retries,
    ///     anything else is the new tile (record &amp; 0x3F, quarter turn &gt;&gt; 6) (claim surface-9).
    /// </summary>
    public static ReadOnlySpan<byte> AutotileRecord => AutotileRecordTable;

    /// <summary>The autotiler's flip table 0x153B00, written whole into the vertex's scenery byte (0 to 2).</summary>
    public static ReadOnlySpan<byte> AutotileFlip => AutotileFlipTable;

    /// <summary>The season of each month (0x17A288): 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 0; season 0 is winter.</summary>
    public static ReadOnlySpan<byte> MonthSeason => MonthSeasonTable;

    /// <summary>
    ///     The work grid rows and columns of the 5 x 5 control points (0xC2968 rows, 0xC2918 columns): 0, 32, 64, 96, 128
    ///     (claim heights-4).
    /// </summary>
    public static ReadOnlySpan<int> ControlOffsets => ControlOffsetTable;

    /// <summary>The world units of a height index (<see cref="HeightUnits" />).</summary>
    /// <param name="index">The index, 0 to 127 (a raw byte with bit 7 must be masked first).</param>
    /// <returns>The units.</returns>
    public static int Units(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, 127);
        return HeightUnitTable[index];
    }

    /// <summary>
    ///     The 80 static bytes the despeckle reads at 0xC2352 + index: <see cref="Despeckle" /> then <see cref="BaseClass" />,
    ///     or -1 at index 80 and beyond, where FALL.EXE reads memory BMT does not restate (sub_C3B1D's direction tables at
    ///     0xC23A3 and 0xC23AB, then other module data; approximation A9: BMT leaves the tile and counts the read).
    /// </summary>
    /// <param name="index">The despeckle index (0 to 1,023).</param>
    /// <returns>The byte, or -1.</returns>
    public static int DespeckleRead(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (index < DespeckleTable.Length)
        {
            return DespeckleTable[index];
        }

        var past = index - DespeckleTable.Length;
        return past < BaseClassTable.Length ? BaseClassTable[past] : -1;
    }
}
