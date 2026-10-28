// Ported from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/WoodsFile.cs. License
//   texts are collected centrally in THIRD_PARTY_LICENSES.

using System.Buffers.Binary;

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
/// </summary>
internal sealed class DaggerfallWoodsFile
{
    /// <summary>Map width in pixels.</summary>
    public const int Width = 1000;

    /// <summary>Map height in pixels.</summary>
    public const int Height = 500;

    /// <summary>Pixels in the map.</summary>
    public const int PixelCount = Width * Height;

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
    ///     the offset table's size, so this is the constant below for every file BMT accepts; a DOS that masked AL would read
    ///     at <see cref="DeclaredThresholdOffset" /> instead, which retail sets to the same 2,000,144 (a stated choice
    ///     between the two readings, which no retail file separates).
    /// </summary>
    public const int ThresholdTableOffset = HeaderLength + PixelCount * 4;

    /// <summary>The terrain rule's evidence for the threshold block's place.</summary>
    public const string ThresholdEvidence =
        "read and emulated from FALL.EXE 1.07 (claim heights-20, verified 2026-10-27; the DOS refusal Inferred): sub_C322D " +
        "seeks to u32[0] + 0x90 = 2,000,144 with AL = 0; sub_C31AE seeks to u32[4] with AL the low byte of the file-name " +
        "pointer (0x1C), which DOS refuses, then reads 0x400 bytes where the file stands (the verifier's DOS stub: seek 0 " +
        "2000144, seek refused 28, read 2000144 1024); BMT reads the block at u32[0] + 0x90";

    private readonly byte[] _file;
    private readonly int _offsetTableStart;

    private DaggerfallWoodsFile(string name, byte[] file, int heightMapOffset, int offsetTableStart,
        uint declaredThresholdOffset)
    {
        Name = name;
        _file = file;
        _offsetTableStart = offsetTableStart;
        HeightMapOffset = heightMapOffset;
        HeightMap = file.AsMemory(heightMapOffset, PixelCount);
        DeclaredThresholdOffset = declaredThresholdOffset;
    }

    /// <summary>Logical file name.</summary>
    public string Name { get; }

    /// <summary>Byte offset of the heightmap, from the header.</summary>
    public int HeightMapOffset { get; }

    /// <summary>
    ///     The header's u32[4] as stored (2,000,144 on retail): the offset sub_C31AE asks DOS to seek to, which the refused
    ///     seek never reaches (<see cref="ThresholdTableOffset" />). Kept raw for the Inspection panel; never validated.
    /// </summary>
    public uint DeclaredThresholdOffset { get; }

    /// <summary>The 1,000 x 500 elevation bytes, row-major.</summary>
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

    /// <summary>The map pixel index FALL.EXE keys a pixel by: row x 1,000 + column, row 0 north.</summary>
    /// <param name="column">The pixel column, 0 to 999.</param>
    /// <param name="row">The pixel row, 0 to 499.</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is outside the map.</exception>
    public static int PixelIndex(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Width);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
        return row * Width + column;
    }

    /// <summary>
    ///     One threshold set as FALL.EXE reads it: the four bytes at <see cref="ThresholdTableOffset" /> + 4 set (see its
    ///     remarks for why the header's u32[4] is not the place).
    /// </summary>
    /// <param name="set">The set, a record's byte 8 (0 to 255).</param>
    /// <returns>The four thresholds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The set is not 0 to 255.</exception>
    /// <exception cref="InvalidDataException">The threshold block does not lie in the file.</exception>
    public DaggerfallTerrainThresholds ThresholdSet(int set)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(set);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(set, ThresholdSetCount);
        if (ThresholdTableOffset + ThresholdBlockLength > _file.Length)
        {
            throw new InvalidDataException(
                $"'{Name}' ends at {_file.Length} bytes, before the threshold block at {ThresholdTableOffset} ({ThresholdBlockLength} bytes).");
        }

        var bytes = _file.AsSpan(ThresholdTableOffset + 4 * set, 4);
        return new DaggerfallTerrainThresholds(bytes[0], bytes[1], bytes[2], bytes[3]);
    }

    /// <summary>
    ///     One map pixel's record as sub_C3301 reads it (<see cref="DaggerfallWoodsRecord" />): the offset table entry at
    ///     the header's end plus 4 x the pixel index, and the 47 bytes it points at. Never clamped.
    /// </summary>
    /// <param name="pixelIndex">The pixel index (<see cref="PixelIndex" />), 0 to 499,999.</param>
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
    ///     Parses the heightmap. The whole file is retained, because the per-pixel cell grids
    ///     are read on demand through the offset table rather than copied up front.
    /// </summary>
    public static DaggerfallWoodsFile Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (bytes.Length < HeaderLength + PixelCount * 4)
        {
            throw new InvalidDataException(
                $"'{name}' is too small for the WOODS header and offset table ({bytes.Length} bytes).");
        }

        var span = bytes.AsSpan();
        var offsetSize = BinaryPrimitives.ReadUInt32LittleEndian(span);
        var width = BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
        var height = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);
        var declaredThresholdOffset = BinaryPrimitives.ReadUInt32LittleEndian(span[16..]);
        var heightMapOffset = BinaryPrimitives.ReadUInt32LittleEndian(span[28..]);

        if (width != Width || height != Height)
        {
            throw new InvalidDataException(
                $"'{name}' declares a {width}x{height} map; WOODS.WLD is always {Width}x{Height}.");
        }

        if (offsetSize != PixelCount * 4)
        {
            throw new InvalidDataException(
                $"'{name}' declares an offset table of {offsetSize} bytes; {PixelCount * 4} expected.");
        }

        if (heightMapOffset > int.MaxValue || heightMapOffset + PixelCount > (uint)bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}' places the heightmap at {heightMapOffset}, past the end of a {bytes.Length}-byte file.");
        }

        return new DaggerfallWoodsFile(name, bytes, (int)heightMapOffset, HeaderLength, declaredThresholdOffset);
    }
}
