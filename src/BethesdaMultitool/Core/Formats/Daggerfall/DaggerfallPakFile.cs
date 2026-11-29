// Ported from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/PakFile.cs. License
//   texts are collected centrally in THIRD_PARTY_LICENSES.

using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A Daggerfall <c>.PAK</c> world-map overlay: <c>CLIMATE.PAK</c> stores each map pixel's climate value (223 to 232 on
///     retail, which FALL.EXE's climate lookup sub_2010f maps), <c>POLITIC.PAK</c> a value whose low seven bits FALL.EXE's
///     region lookup sub_20089 takes as the region (0x40, the sea, as region 31). A 500-entry table of u32 row offsets
///     opens the file; each row is run-length coded as (u16 count, u8 value) pairs that must sum to exactly 1,001 values.
///     <para>
///         The width is 1,001, one more than WOODS.WLD's 1,000-pixel heightmap, and stored column c holds map pixel column
///         c - 1: both lookups (sub_2010f and sub_20089, FALL.EXE 1.07) pass the 1-based column (X &gt;&gt; 15) + 2 to the
///         run walk sub_201b8, so map pixel column x reads the 0-based stored column x + 1, and stored column 0 is never
///         read for a location. Measured on retail: POLITIC.PAK holds a location's own region at column x + 1 of its map
///         pixel x on 15,248 of 15,251 locations (14,960 at column x). The edge columns cannot say which column is the
///         extra one (columns 0 to 2 hold the sea on every row of both files). The indexer reads a stored column; the world
///         map places it (<c>DaggerfallWorldFrame.OverlayBounds</c>).
///     </para>
///     <para>
///         Sized by the file (DF-DEMO-DETECT): a file whose first row offset is 2,000 (500 rows) is walked as it always
///         was, 500 rows of 1,001 values. Any other file is sized by its own table: as many rows as the table ending
///         exactly where row 0 begins holds (first offset / 4), every row's runs summing to row 0's, each row ending
///         exactly where the next begins and the last at the end of the file; the 1996 demos' PAKs hold 25 rows of 29
///         values (measured), their 28 x 25 world plus the extra column. Anything else is refused with the rule it
///         breaks.
///     </para>
/// </summary>
internal sealed class DaggerfallPakFile
{
    /// <summary>The retail overlay's values per row.</summary>
    public const int RetailWidth = 1001;

    /// <summary>The retail overlay's rows.</summary>
    public const int RetailHeight = 500;

    /// <summary>Bytes in the retail overlay's leading row-offset table.</summary>
    private const int RetailOffsetTableLength = RetailHeight * 4;

    /// <summary>Bytes of one (u16 count, u8 value) run.</summary>
    private const int RunLength = 3;

    private DaggerfallPakFile(string name, int width, int height, byte[] values)
    {
        Name = name;
        Width = width;
        Height = height;
        Values = values;
    }

    /// <summary>Logical file name this overlay was parsed from.</summary>
    public string Name { get; }

    /// <summary>Values per row: 1,001 on retail, 29 in the 1996 demos.</summary>
    public int Width { get; }

    /// <summary>Rows: 500 on retail, 25 in the 1996 demos.</summary>
    public int Height { get; }

    /// <summary>The decoded overlay, row-major, <see cref="Width" /> x <see cref="Height" />.</summary>
    public byte[] Values { get; }

    /// <summary>The value at a stored column and row (stored column c holds map pixel column c - 1; see the type remarks).</summary>
    public byte this[int x, int y]
    {
        get
        {
            if ((uint)x >= Width || (uint)y >= Height)
            {
                throw new ArgumentOutOfRangeException(nameof(x), $"({x}, {y}) is outside the {Width}x{Height} map.");
            }

            return Values[y * Width + x];
        }
    }

    /// <summary>Whether a file name is one of the two overlays.</summary>
    public static bool IsPakFileName(string fileName)
    {
        return fileName.Equals("CLIMATE.PAK", StringComparison.OrdinalIgnoreCase)
               || fileName.Equals("POLITIC.PAK", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses a .PAK overlay (see the type remarks for how it is sized).</summary>
    public static DaggerfallPakFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == RetailOffsetTableLength)
        {
            return ParseRetail(bytes, name);
        }

        return ParseDeclared(bytes, name);
    }

    /// <summary>The retail walk: 500 rows of exactly 1,001 values, each from its table offset.</summary>
    private static DaggerfallPakFile ParseRetail(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length < RetailOffsetTableLength)
        {
            throw new InvalidDataException(
                $"'{name}' is too small for a PAK row table ({bytes.Length} bytes; {RetailOffsetTableLength} needed).");
        }

        var values = new byte[RetailWidth * RetailHeight];
        for (var row = 0; row < RetailHeight; row++)
        {
            var position = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(row * 4)..]);
            if (position < 0 || position >= bytes.Length)
            {
                throw new InvalidDataException($"'{name}' row {row} starts outside the file ({position}).");
            }

            var written = 0;
            var rowStart = row * RetailWidth;
            while (written < RetailWidth)
            {
                if (position + 3 > bytes.Length)
                {
                    throw new InvalidDataException($"'{name}' row {row} runs past end of file.");
                }

                int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes[position..]);
                var value = bytes[position + 2];
                position += 3;

                if (count == 0)
                {
                    throw new InvalidDataException($"'{name}' row {row} has a zero-length run.");
                }

                if (written + count > RetailWidth)
                {
                    // The reference would write past the row into the next; retail rows always sum
                    // to exactly 1,001, so an overrun is corruption here rather than a feature.
                    throw new InvalidDataException(
                        $"'{name}' row {row} overruns its {RetailWidth} values (run of {count} at {written}).");
                }

                values.AsSpan(rowStart + written, count).Fill(value);
                written += count;
            }
        }

        return new DaggerfallPakFile(name, RetailWidth, RetailHeight, values);
    }

    /// <summary>A file sized by its own table (see the type remarks).</summary>
    private static DaggerfallPakFile ParseDeclared(ReadOnlySpan<byte> bytes, string name)
    {
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < 4)
        {
            throw new InvalidDataException(string.Create(culture,
                $"'{name}' is too small for a PAK row table ({bytes.Length} bytes)."));
        }

        var first = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (first == 0 || first % 4 != 0 || first > (uint)bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"'{name}' row 0 starts at {first}, which ends no row table of whole u32 offsets inside its " +
                $"{bytes.Length} bytes."));
        }

        var height = (int)(first / 4);
        var ends = new int[height];
        for (var row = 0; row < height; row++)
        {
            var start = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(row * 4)..]);
            var end = row + 1 < height
                ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[((row + 1) * 4)..])
                : (uint)bytes.Length;
            if (start < first || end < start || end > (uint)bytes.Length || (end - start) % RunLength != 0)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"'{name}' row {row} spans {start} to {end}, which is no whole run of 3-byte runs after the " +
                    $"{first}-byte row table."));
            }

            ends[row] = (int)end;
        }

        var width = RowSum(bytes, name, 0, (int)first, ends[0]);
        if (width == 0 || width * height > int.MaxValue)
        {
            throw new InvalidDataException(string.Create(culture,
                $"'{name}' declares {height} rows of {width} values, which no overlay holds."));
        }

        var values = new byte[(int)width * height];
        for (var row = 0; row < height; row++)
        {
            var start = row == 0 ? (int)first : ends[row - 1];
            var sum = RowSum(bytes, name, row, start, ends[row]);
            if (sum != width)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"'{name}' row {row} sums to {sum} values, row 0 to {width}: an overlay's rows are one width."));
            }

            var written = row * (int)width;
            for (var position = start; position < ends[row]; position += RunLength)
            {
                int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes[position..]);
                values.AsSpan(written, count).Fill(bytes[position + 2]);
                written += count;
            }
        }

        return new DaggerfallPakFile(name, (int)width, height, values);
    }

    /// <summary>The values a row's runs add up to; a zero-length run is refused.</summary>
    private static long RowSum(ReadOnlySpan<byte> bytes, string name, int row, int start, int end)
    {
        var sum = 0L;
        for (var position = start; position < end; position += RunLength)
        {
            int count = BinaryPrimitives.ReadUInt16LittleEndian(bytes[position..]);
            if (count == 0)
            {
                throw new InvalidDataException($"'{name}' row {row} has a zero-length run.");
            }

            sum += count;
        }

        return sum;
    }
}
