// Ported from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/WoodsFile.cs. License
//   texts are collected centrally in THIRD_PARTY_LICENSES.

using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Daggerfall's <c>WOODS.WLD</c> — the whole-province heightmap behind the world map: one
///     byte of elevation for each of the 1,000 x 500 map pixels, plus a 5x5 sub-grid of finer
///     elevations behind every pixel for close-up terrain.
///     <para>
///         Layout, verified to tile the retail file exactly (26,001,168 bytes, 2026-09-02): a
///         144-byte header (eight u32 fields then 28 zero words), 500,000 u32 offsets to the
///         per-pixel cell records, the 500,000-byte heightmap at the header's heightmap offset
///         (2,001,168), then the 500,000 cell records of 47 bytes each. A cell's 5x5 sub-grid sits
///         22 bytes into its record — the header's second "unknown" field carries that 22, which
///         is how it was pinned. Offsets are absolute file positions.
///     </para>
///     <para>
///         What FALL.EXE reads (claims heights-2, heights-3, heights-20, verified 2026-10-27;
///         docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 1): the header, windows of the offset table, a
///         0x400-byte block of 256 four-byte threshold sets (<see cref="ThresholdSet" />) and, per map pixel, its 47-byte
///         record (<see cref="ReadRecord" />). It never reads the byte map at the header's u32[7] (<see cref="HeightMap" />,
///         which equals each record's first grid byte on 499,999 of the 500,000 retail pixels): that map is BMT's world-map
///         raster only. The grid accessors below (<see cref="GetCellGrid" />, <see cref="GetHeight" />) clamp as the reference
///         does and serve the world map; the terrain build reads <see cref="ReadRecord" />, which never clamps.
///     </para>
///     <para>
///         A declared size (DF-DEMO-DETECT): the header's u32[1] x u32[2] is the map's size. A file declaring
///         retail's 1,000 x 500 is checked as before; any other size is accepted only when the file tiles exactly under
///         the retail layout at that size (<see cref="TilingFailure" />), as the 1996 demos' 28 x 25 file does (37,568
///         bytes), and is otherwise refused naming the size and the failed equation. <see cref="Width" />,
///         <see cref="Height" /> and <see cref="PixelCount" /> are the file's own; the Retail constants stay the retail
///         map's, which the wilderness terrain build and <see cref="PixelIndex" /> keep (FALL.EXE 1.07's, never ported
///         to another size).
///     </para>
/// </summary>
internal sealed class DaggerfallWoodsFile
{
    /// <summary>The retail map's width in pixels.</summary>
    public const int RetailWidth = 1000;

    /// <summary>The retail map's height in pixels.</summary>
    public const int RetailHeight = 500;

    /// <summary>Pixels in the retail map.</summary>
    public const int RetailPixelCount = RetailWidth * RetailHeight;

    /// <summary>Edge length of a pixel's elevation sub-grid.</summary>
    public const int CellGridSize = 5;

    /// <summary>Bytes in the fixed header: 8 u32 fields plus 28 zero words.</summary>
    public const int HeaderLength = (8 + 28) * 4;

    /// <summary>Bytes from a cell record's start to its 5x5 sub-grid.</summary>
    public const int CellDataSkip = 22;

    /// <summary>Bytes in one pixel's record: the 22-byte header and the 25 grid bytes (sub_C3301 reads 0x16 + 0x19).</summary>
    public const int RecordLength = CellDataSkip + CellGridSize * CellGridSize;

    /// <summary>Bytes of the threshold block sub_C31AE reads: 256 sets of four bytes.</summary>
    public const int ThresholdBlockLength = 0x400;

    /// <summary>Threshold sets in the block.</summary>
    public const int ThresholdSetCount = 256;

    /// <summary>
    ///     Where the threshold block is read (claim heights-20, the DOS refusal Inferred): sub_C322D's last seek leaves the
    ///     file at the header's end plus the offset table, u32[0] + 0x90 = 2,000,144 (0xC3280..0xC32A4); sub_C31AE then asks
    ///     DOS to seek to u32[4] with AL holding the low byte of the file-name pointer (0x1C in 1.07, 0x58 in 1.0), an origin
    ///     above 2 that DOS refuses, and reads 0x400 bytes where the file stands. <see cref="Parse" /> requires u32[0] to be
    ///     the offset table's size, so this is the constant below for every retail-sized file BMT accepts (a file of
    ///     another declared size reads it at its own <see cref="ThresholdTableOffset" />); a DOS that masked AL would
    ///     read at <see cref="DeclaredThresholdOffset" /> instead, which retail sets to the same 2,000,144 (a stated
    ///     choice between the two readings, which no retail file separates).
    /// </summary>
    public const int RetailThresholdTableOffset = HeaderLength + RetailPixelCount * 4;

    /// <summary>The terrain rule's evidence for the threshold block's place.</summary>
    public const string ThresholdEvidence =
        "read and emulated from FALL.EXE 1.07 (claim heights-20, verified 2026-10-27; the DOS refusal Inferred): sub_C322D " +
        "seeks to u32[0] + 0x90 = 2,000,144 with AL = 0; sub_C31AE seeks to u32[4] with AL the low byte of the file-name " +
        "pointer (0x1C), which DOS refuses, then reads 0x400 bytes where the file stands (the verifier's DOS stub: seek 0 " +
        "2000144, seek refused 28, read 2000144 1024); BMT reads the block at u32[0] + 0x90";

    private readonly byte[] _file;
    private readonly int _offsetTableStart;

    private DaggerfallWoodsFile(string name, byte[] file, DaggerfallWorldDimensions dimensions, int heightMapOffset,
        int offsetTableStart, uint declaredThresholdOffset)
    {
        Name = name;
        _file = file;
        _offsetTableStart = offsetTableStart;
        Dimensions = dimensions;
        HeightMapOffset = heightMapOffset;
        HeightMap = file.AsMemory(heightMapOffset, dimensions.PixelCount);
        DeclaredThresholdOffset = declaredThresholdOffset;
    }

    /// <summary>Logical file name.</summary>
    public string Name { get; }

    /// <summary>The map's size as the header declares it (retail's 1,000 x 500, the 1996 demos' 28 x 25).</summary>
    public DaggerfallWorldDimensions Dimensions { get; }

    /// <summary>Map width in pixels.</summary>
    public int Width => Dimensions.Width;

    /// <summary>Map height in pixels.</summary>
    public int Height => Dimensions.Height;

    /// <summary>Pixels in the map.</summary>
    public int PixelCount => Dimensions.PixelCount;

    /// <summary>
    ///     Where this file's threshold block is read: the header's end plus the offset table (see
    ///     <see cref="RetailThresholdTableOffset" />), 2,000,144 for a retail-sized file.
    /// </summary>
    public int ThresholdTableOffset => HeaderLength + PixelCount * 4;

    /// <summary>Byte offset of the heightmap, from the header.</summary>
    public int HeightMapOffset { get; }

    /// <summary>
    ///     The header's u32[4] as stored (2,000,144 on retail): the offset sub_C31AE asks DOS to seek to, which the refused
    ///     seek never reaches (<see cref="RetailThresholdTableOffset" />). Kept raw for the Inspection panel; never
    ///     validated.
    /// </summary>
    public uint DeclaredThresholdOffset { get; }

    /// <summary>The <see cref="Width" /> x <see cref="Height" /> elevation bytes, row-major.</summary>
    public ReadOnlyMemory<byte> HeightMap { get; }

    /// <summary>Elevation at a map pixel, clamped to the map like the reference's accessor.</summary>
    public byte GetHeight(int x, int y)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);
        return HeightMap.Span[y * Width + x];
    }

    /// <summary>
    ///     The 5x5 elevation sub-grid behind a map pixel, row-major (index = gy * 5 + gx).
    ///     Coordinates clamp to the map, as the reference's accessor does.
    /// </summary>
    public byte[] GetCellGrid(int x, int y)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);

        var entry = _offsetTableStart + (y * Width + x) * 4;
        var cellOffset = (long)BinaryPrimitives.ReadUInt32LittleEndian(_file.AsSpan(entry)) + CellDataSkip;
        var gridLength = CellGridSize * CellGridSize;
        if (cellOffset < 0 || cellOffset + gridLength > _file.Length)
        {
            throw new InvalidDataException(
                $"'{Name}' cell ({x}, {y}) points outside the file ({cellOffset}).");
        }

        return _file.AsSpan((int)cellOffset, gridLength).ToArray();
    }

    /// <summary>The retail map pixel index FALL.EXE keys a pixel by: row x 1,000 + column, row 0 north.</summary>
    /// <param name="column">The pixel column, 0 to 999.</param>
    /// <param name="row">The pixel row, 0 to 499.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside the retail map.</exception>
    public static int PixelIndex(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, RetailWidth);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RetailHeight);
        return row * RetailWidth + column;
    }

    /// <summary>
    ///     One threshold set as FALL.EXE reads it: the four bytes at <see cref="ThresholdTableOffset" /> + 4 set (see
    ///     <see cref="RetailThresholdTableOffset" />'s remarks for why the header's u32[4] is not the place).
    /// </summary>
    /// <param name="set">The set, a record's byte 8 (0 to 255).</param>
    /// <returns>The four thresholds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The set is not 0 to 255.</exception>
    /// <exception cref="InvalidDataException">The threshold block does not lie in the file.</exception>
    public DaggerfallTerrainThresholds ThresholdSet(int set)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(set);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(set, ThresholdSetCount);
        var offset = ThresholdTableOffset;
        if (offset + ThresholdBlockLength > _file.Length)
        {
            throw new InvalidDataException(
                $"'{Name}' ends at {_file.Length} bytes, before the threshold block at {offset} " +
                $"({ThresholdBlockLength} bytes).");
        }

        var bytes = _file.AsSpan(offset + 4 * set, 4);
        return new DaggerfallTerrainThresholds(bytes[0], bytes[1], bytes[2], bytes[3]);
    }

    /// <summary>
    ///     One map pixel's record as sub_C3301 reads it (<see cref="DaggerfallWoodsRecord" />): the offset table entry at
    ///     the header's end plus 4 x the pixel index, and the 47 bytes it points at. Never clamped.
    /// </summary>
    /// <param name="pixelIndex">
    ///     The pixel index (<see cref="PixelIndex" /> on retail), 0 to <see cref="PixelCount" /> - 1.
    /// </param>
    /// <returns>The record, its byte ranges borrowed from the retained file.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the map.</exception>
    /// <exception cref="InvalidDataException">The record does not lie in the file.</exception>
    public DaggerfallWoodsRecord ReadRecord(int pixelIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pixelIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pixelIndex, PixelCount);
        var entry = _offsetTableStart + pixelIndex * 4;
        var offset = (long)BinaryPrimitives.ReadUInt32LittleEndian(_file.AsSpan(entry));
        if (offset + RecordLength > _file.Length)
        {
            throw new InvalidDataException(
                $"'{Name}' pixel {pixelIndex} points at {offset}, so its {RecordLength}-byte record leaves the {_file.Length}-byte file.");
        }

        var start = (int)offset;
        var record = _file.AsSpan(start, RecordLength);
        return new DaggerfallWoodsRecord(pixelIndex,
            BinaryPrimitives.ReadUInt32LittleEndian(record),
            BinaryPrimitives.ReadUInt16LittleEndian(record[4..]),
            BinaryPrimitives.ReadUInt16LittleEndian(record[6..]),
            record[8],
            record[9],
            _file.AsMemory(start + 10, CellDataSkip - 10),
            _file.AsMemory(start + CellDataSkip, CellGridSize * CellGridSize));
    }

    /// <summary>Whether a name is the world heightmap.</summary>
    public static bool IsWoodsFileName(string fileName)
    {
        return fileName.Equals("WOODS.WLD", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Why a file whose header is <paramref name="header" /> and whose length is <paramref name="length" /> does
    ///     not tile exactly under the retail layout at its declared size w x h, or null when it does: u32[1] and u32[2]
    ///     at least 1, u32[0] = 4wh (the offset table), u32[4] = 144 + 4wh (the threshold block, where the table ends),
    ///     u32[7] = u32[4] + 0x400 (the heightmap, after the threshold block) and the length
    ///     144 + 4wh + 0x400 + wh + 47wh (the heightmap and one 47-byte record per pixel). Retail's file and the 1996
    ///     demos' meet all five (measured, DF-DEMO-DETECT).
    /// </summary>
    /// <param name="header">At least the first 32 bytes of the file.</param>
    /// <param name="length">The file's length.</param>
    /// <returns>The failed equation, or null.</returns>
    internal static string? TilingFailure(ReadOnlySpan<byte> header, long length)
    {
        if (header.Length < 32)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"its {header.Length} header bytes hold no size (32 needed)");
        }

        var offsetTable = (long)BinaryPrimitives.ReadUInt32LittleEndian(header);
        var width = (long)BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var height = (long)BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        var threshold = (long)BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
        var heightMap = (long)BinaryPrimitives.ReadUInt32LittleEndian(header[28..]);
        var culture = CultureInfo.InvariantCulture;
        if (width == 0 || height == 0)
        {
            return string.Create(culture, $"it declares a {width} x {height} map, which has no pixel");
        }

        var pixels = width * height;
        if (pixels > int.MaxValue / (4 + 1 + RecordLength))
        {
            return string.Create(culture, $"it declares a {width} x {height} map, more pixels than one file can hold");
        }

        var expectedThreshold = HeaderLength + 4 * pixels;
        var expectedLength = expectedThreshold + ThresholdBlockLength + pixels + RecordLength * pixels;
        if (offsetTable != 4 * pixels)
        {
            return string.Create(culture,
                $"it declares a {width} x {height} map but an offset table of {offsetTable} bytes, " +
                $"not 4wh = {4 * pixels}");
        }

        if (threshold != expectedThreshold)
        {
            return string.Create(culture,
                $"it declares a {width} x {height} map but u32[4] = {threshold}, " +
                $"not 144 + 4wh = {expectedThreshold}");
        }

        if (heightMap != threshold + ThresholdBlockLength)
        {
            return string.Create(culture,
                $"it declares a {width} x {height} map but its heightmap at {heightMap}, " +
                $"not u32[4] + 0x400 = {threshold + ThresholdBlockLength}");
        }

        return length == expectedLength
            ? null
            : string.Create(culture,
                $"it declares a {width} x {height} map but is {length} bytes, " +
                $"not 144 + 4wh + 0x400 + 48wh = {expectedLength}");
    }

    /// <summary>
    ///     Parses the heightmap. The whole file is retained, because the per-pixel cell grids
    ///     are read on demand through the offset table rather than copied up front. A file declaring
    ///     1,000 x 500 is checked as it always was; any other declared size must tile exactly
    ///     (<see cref="TilingFailure" />).
    /// </summary>
    public static DaggerfallWoodsFile Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        var span = bytes.AsSpan();
        if (bytes.Length >= HeaderLength && !DeclaresRetailSize(span))
        {
            return ParseDeclared(bytes, name);
        }

        if (bytes.Length < HeaderLength + RetailPixelCount * 4)
        {
            throw new InvalidDataException(
                $"'{name}' is too small for the WOODS header and offset table ({bytes.Length} bytes).");
        }

        var offsetSize = BinaryPrimitives.ReadUInt32LittleEndian(span);
        var declaredThresholdOffset = BinaryPrimitives.ReadUInt32LittleEndian(span[16..]);
        var heightMapOffset = BinaryPrimitives.ReadUInt32LittleEndian(span[28..]);

        if (offsetSize != RetailPixelCount * 4)
        {
            throw new InvalidDataException(
                $"'{name}' declares an offset table of {offsetSize} bytes; {RetailPixelCount * 4} expected.");
        }

        if (heightMapOffset > int.MaxValue || heightMapOffset + RetailPixelCount > (uint)bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}' places the heightmap at {heightMapOffset}, past the end of a {bytes.Length}-byte file.");
        }

        return new DaggerfallWoodsFile(name, bytes, DaggerfallWorldDimensions.Retail, (int)heightMapOffset,
            HeaderLength, declaredThresholdOffset);
    }

    /// <summary>Whether the header declares retail's 1,000 x 500 map.</summary>
    private static bool DeclaresRetailSize(ReadOnlySpan<byte> header)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) == RetailWidth &&
               BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) == RetailHeight;
    }

    /// <summary>A file of another declared size: accepted only when it tiles (<see cref="TilingFailure" />).</summary>
    private static DaggerfallWoodsFile ParseDeclared(byte[] bytes, string name)
    {
        var span = bytes.AsSpan();
        if (TilingFailure(span[..HeaderLength], bytes.Length) is { } failure)
        {
            throw new InvalidDataException("'" + name + "' does not tile as a WOODS.WLD: " + failure + ".");
        }

        var dimensions = new DaggerfallWorldDimensions((int)BinaryPrimitives.ReadUInt32LittleEndian(span[4..]),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(span[8..]));
        var heightMapOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(span[28..]);
        return new DaggerfallWoodsFile(name, bytes, dimensions, heightMapOffset, HeaderLength,
            BinaryPrimitives.ReadUInt32LittleEndian(span[16..]));
    }
}
