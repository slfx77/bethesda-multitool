// Ported from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/PakFile.cs. License
//   texts are collected centrally in THIRD_PARTY_LICENSES.

using System.Buffers.Binary;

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
/// </summary>
internal sealed class DaggerfallPakFile
{
    /// <summary>Values per row.</summary>
    public const int Width = 1001;

    /// <summary>Rows in the map.</summary>
    public const int Height = 500;

    /// <summary>Bytes in the leading row-offset table.</summary>
    private const int OffsetTableLength = Height * 4;

    private DaggerfallPakFile(string name, byte[] values)
    {
        Name = name;
        Values = values;
    }

    /// <summary>Logical file name this overlay was parsed from.</summary>
    public string Name { get; }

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

    /// <summary>Parses a .PAK overlay.</summary>
    public static DaggerfallPakFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length < OffsetTableLength)
        {
            throw new InvalidDataException(
                $"'{name}' is too small for a PAK row table ({bytes.Length} bytes; {OffsetTableLength} needed).");
        }

        var values = new byte[Width * Height];
        for (var row = 0; row < Height; row++)
        {
            var position = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(row * 4)..]);
            if (position < 0 || position >= bytes.Length)
            {
                throw new InvalidDataException($"'{name}' row {row} starts outside the file ({position}).");
            }

            var written = 0;
            var rowStart = row * Width;
            while (written < Width)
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

                if (written + count > Width)
                {
                    // The reference would write past the row into the next; retail rows always sum
                    // to exactly 1,001, so an overrun is corruption here rather than a feature.
                    throw new InvalidDataException(
                        $"'{name}' row {row} overruns its {Width} values (run of {count} at {written}).");
                }

                values.AsSpan(rowStart + written, count).Fill(value);
                written += count;
            }
        }

        return new DaggerfallPakFile(name, values);
    }
}
